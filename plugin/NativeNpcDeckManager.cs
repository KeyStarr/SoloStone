using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using BepInEx.Logging;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using UnityEngine;
using static MatchOverlay;
using EngineCard = SabberStoneCore.Model.Card;

// The in-game AI opponent deck manager, opened from Options > SoloStone Options > AI Opponent Decks.
//
// Layering matches NativeStatsScreen: full-screen IMGUI over the hub with a CameraUtils input blocker so no click reaches
// the box behind it. The deck list is read from the same embedded base catalogs the NPC world boots from, with the saved
// profile's NpcDeckBook applied on top (NpcDeckOverlay). Both that load and the pre-save validation + profile write run
// off the main thread; Tick polls them. Every committed action (Done in the editor, confirmed Delete, Restore) builds a
// new book from the saved one, validates it through NpcWorldBoot.ValidateBookForSave, writes it through the prepared
// commit API and then calls NpcWorldBoot.ReloadCurrentProfile. Cancel discards the editor's working state and never
// touches the book. A broken screen closes with one warning; a failed save leaves the saved state untouched.
internal static class NativeNpcDeckManager
{
    private static ManualLogSource log;
    private static bool open;
    private static GameObject blocker;
    private static LocalProfile profile;

    // ---- Loaded catalogs and indices.
    private sealed class Loaded
    {
        internal NpcDeckBaseCatalogs Baselines;
        internal NpcDeckBook Book;
        internal NpcDeckEffectiveCatalogs Effective;
        internal string ParseError;
        internal List<NpcDeckEditIssue> Issues;
        internal List<CardChoice> Cards;
        internal Dictionary<string, CardInfo> Info;
        internal string CardIndexError;
        internal string Error;
        internal bool WildEnabled, ClassicEnabled;
    }
    private sealed class CardInfo
    {
        internal string Id, Name;
        internal int Cost;
        internal bool Legendary, SideboardOwner;
    }
    private sealed class CardChoice
    {
        internal CardInfo Info;
        internal string Id, Name;
        internal int Cost;
        internal Rarity Rarity;
        internal EngineCard Engine;
        internal bool Standard, Wild, Classic, SideboardOwner;
        internal uint BaseMask, TouristMask;
    }
    private static readonly CardClass[] HeroClasses = {
        CardClass.DEATHKNIGHT, CardClass.DRUID, CardClass.HUNTER, CardClass.MAGE, CardClass.PALADIN, CardClass.PRIEST,
        CardClass.ROGUE, CardClass.SHAMAN, CardClass.WARLOCK, CardClass.WARRIOR, CardClass.DEMONHUNTER
    };
    private static readonly DeckArchetype[] StyleOrder = {
        DeckArchetype.Aggro, DeckArchetype.Tempo, DeckArchetype.Midrange, DeckArchetype.Control, DeckArchetype.Combo
    };
    private sealed class HeroChoice { internal string ClassName, Hero; internal CardClass Class; }
    private sealed class HeroMap
    {
        internal readonly List<string> Classes = new List<string>();
        internal readonly Dictionary<string, List<HeroChoice>> ByClass = new Dictionary<string, List<HeroChoice>>(StringComparer.Ordinal);
    }

    private static bool loading;
    private static Task<Loaded> loadTask;
    private static string loadError, loadWarning;
    private static NpcDeckBaseCatalogs baselines;
    private static NpcDeckBook savedBook;
    private static NpcDeckEffectiveCatalogs effective;
    private static List<CardChoice> cardIndex;
    private static Dictionary<string, CardInfo> cardInfo;
    private static readonly Dictionary<string, List<CardChoice>> pickerCandidates = new Dictionary<string, List<CardChoice>>(StringComparer.Ordinal);
    private static HeroMap[] heroMaps;
    private static bool wildAvailable, classicAvailable;

    // ---- Screen state.
    private enum View { List, New, Edit }
    private enum Tone { None, Success, Error, Warning }
    private sealed class DeckRow
    {
        internal string Id, Name, ClassName, Hero, Admission, Status, Subtitle;
        internal NpcDeckFormat Format;
        internal DeckArchetype Style;
        internal int Weight, CardTotal, DeckTarget;
        internal bool IsCustom, Deleted, IsEdited, Invalid;
        internal NpcDeckEntry Entry, BaseEntry;
        internal NpcDeckChange Change;
    }
    private sealed class EditCard
    {
        internal string Id, Name;
        internal int Cost, Count;
        internal bool Legendary, SideboardOwner;
    }
    private sealed class EditState
    {
        internal string Id, ClassName, Hero, Admission, Name, WeightText, PickerSearch;
        internal NpcDeckFormat Format;
        internal DeckArchetype Style;
        internal int Weight, TotalCards, TargetSize;
        internal bool IsNew, IsCopy, IsCustom;
        internal CardClass HeroClass, TouristClass;
        internal NpcDeckEntry BaseEntry, SourceEntry;
        internal NpcDeckChange Existing;
        internal NpcDeckTagRow Tags;
        internal List<EditCard> Cards;
        internal List<NpcDeckSideboardRow> Sideboards;
        internal string Notice;
        internal string SideboardOwnersKey;
        internal List<CardChoice> PickerResults;
        internal string PickerResultsFor, PickerResultsQuery, PickerResultsSide;
        internal int PickerPage;
        internal Vector2 CardScroll, PickerScroll;
    }
    private sealed class NewState
    {
        internal NpcDeckFormat Format;
        internal string ClassName, Hero, Admission, Name, WeightText;
        internal DeckArchetype Style;
        internal int Weight;
    }

    private static View view;
    private static NpcDeckFormat tab;
    private static string deckSearch = "";
    private static List<DeckRow> rows;
    private static List<int> filtered;
    private static int selectedIndex = -1;
    private static string selectedId, preferSelectId, confirmDeleteId;
    private static Vector2 listScroll;
    private static string listMessage;
    private static Tone listTone;
    private static EditState edit;
    private static NewState newState;
    private static string editorMessage;
    private static Tone editorTone;
    private static Action pendingAction;

    // ---- Save workflow.
    private enum SavePhase { None, Validating, Writing }
    private sealed class ValidationResult
    {
        internal bool Ok;
        internal string Detail;
        internal NpcDeckEffectiveCatalogs Effective;
    }
    private static SavePhase savePhase;
    private static Task<ValidationResult> validationTask;
    private static NpcDeckBook savingBook;
    private static string savingXml, savingPreferId;
    private static bool savingFromEditor;
    private static LocalProfile savingProfile;
    private static LocalProfile.PreparedNpcDeckBook preparedBook;
    private static Task<LocalProfile.CommitWriteResult> writeTask;
    private static NpcDeckEffectiveCatalogs savingEffective;
    private static bool Saving => savePhase != SavePhase.None;

    internal static bool IsOpen => open;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        harmony.Patch(AccessTools.Method(typeof(BnetBar), "HandleEscapeKey") ?? throw new MissingMethodException("BnetBar", "HandleEscapeKey"),
            prefix: new HarmonyMethod(typeof(NativeNpcDeckManager), nameof(BeforeEscape)));
    }

    // HarmonyX runs every prefix: a key an earlier one took is not handled again. Escape backs out of the editor first;
    // a save in flight keeps the screen (and consumes the key) until the main-thread poll finishes it.
    private static bool BeforeEscape(ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal) return false;
        if (!open) return true;
        if (Saving) { __result = true; return false; }
        if (view != View.List) { CancelEditor(); __result = true; return false; }
        Close("escape");
        __result = true;
        return false;
    }

    internal static bool Open()
    {
        if (open) return true;
        try
        {
            LocalProfile current = LocalLadder.Profile;
            if (current == null) { log?.LogWarning("AI_DECKS can't open: no profile"); return false; }
            profile = current;
            if (blocker == null)
            {
                Box box = Box.Get();
                Camera viewCam = box == null ? null : NativeUiTree.PhoneOrLayerCameraOf(box.gameObject);
                if (viewCam != null)
                {
                    blocker = CameraUtils.CreateInputBlocker(viewCam, "SoloStoneAiDecksInputBlocker", box, box, 10f);
                    if (blocker != null) blocker.layer = box.gameObject.layer;
                }
            }
            if (blocker == null) throw new InvalidOperationException("no input blocker");
            open = true;
            view = View.List; tab = NpcDeckFormat.Standard; deckSearch = ""; rows = null; filtered = null;
            selectedIndex = -1; selectedId = null; preferSelectId = null; confirmDeleteId = null;
            listMessage = null; listTone = Tone.None; editorMessage = null; editorTone = Tone.None;
            listScroll = Vector2.zero; edit = null; newState = null; loadWarning = null; loadError = null; pendingAction = null;
            ResetSaveFields();
            ClearKeyboard();
            StartLoad();
            log?.LogInfo("AI_DECKS_SCREEN open");
            return true;
        }
        catch (Exception error)
        {
            log?.LogWarning("AI_DECKS can't open: " + error);
            Close("error", false);
            return false;
        }
    }

    internal static void Close(string why, bool restoreOptions = true)
    {
        if (Saving) return;
        bool wasOpen = open;
        open = false; loading = false; loadTask = null;
        profile = null; baselines = null; savedBook = null; effective = null; cardIndex = null; cardInfo = null;
        pickerCandidates.Clear(); heroMaps = null;
        rows = null; filtered = null; selectedIndex = -1; selectedId = null; preferSelectId = null; confirmDeleteId = null;
        edit = null; newState = null; pendingAction = null; loadWarning = null; loadError = null;
        listMessage = null; listTone = Tone.None; editorMessage = null; editorTone = Tone.None;
        ResetSaveFields();
        if (blocker != null) { UnityEngine.Object.Destroy(blocker); blocker = null; }
        ClearKeyboard();
        if (wasOpen && restoreOptions) NativeNpcDecksOption.ReturnToOptions();
        log?.LogInfo("AI_DECKS_SCREEN closed (" + why + ")");
    }

    private static void ClearKeyboard()
    {
        try { GUIUtility.keyboardControl = 0; } catch (Exception) { }
    }

    // Called from OfflineProbe.Update. Polls background work before checking the scene so a save that is in flight when the
    // hub goes away still completes and is applied on the main thread.
    internal static void Tick()
    {
        if (!open) return;
        try
        {
            PollLoad();
            PollSave();
            if (!open || Saving) return;
            if (SceneMgr.IsInitialized())
            {
                SceneMgr scenes = SceneMgr.Get();
                if (scenes == null || scenes.GetMode() != SceneMgr.Mode.HUB) Close("left the main screen", false);
            }
        }
        catch (Exception error) { log?.LogWarning("AI_DECKS tick: " + error); }
    }

    // ---- Loading the embedded catalogs, the profile book and the card picker index off the main thread.

    private static void StartLoad()
    {
        loadError = null; loadWarning = null; loading = false; loadTask = null;
        if (profile == null || LocalLadder.Profile == null)
        {
            loadError = NativeNpcDeckText.Get("aiDecks.no-profile", "Open a profile to edit AI decks.");
            return;
        }
        string xml = profile.NpcDeckBookXml ?? "";
        loading = true;
        try { loadTask = Task.Run(() => LoadWorker(xml)); }
        catch (Exception error)
        {
            loading = false; loadTask = null;
            loadError = error.GetBaseException().Message;
        }
    }

    private static Loaded LoadWorker(string xml)
    {
        var loaded = new Loaded();
        try
        {
            loaded.Baselines = NpcWorldBoot.LoadBaseCatalogs();
            NpcDeckBook book = NpcDeckBook.Parse(xml, out string parseError);
            if (book == null) { book = new NpcDeckBook(); loaded.ParseError = parseError; }
            loaded.Book = book;
            loaded.Effective = NpcDeckOverlay.Apply(loaded.Baselines, book);
            loaded.Issues = loaded.Effective.Issues == null ? new List<NpcDeckEditIssue>() : new List<NpcDeckEditIssue>(loaded.Effective.Issues);
            try { BuildCardIndex(loaded); }
            catch (Exception error) when (!(error is OutOfMemoryException))
            {
                loaded.CardIndexError = error.Message;
                loaded.Cards = new List<CardChoice>();
                loaded.Info = new Dictionary<string, CardInfo>(StringComparer.Ordinal);
            }
            loaded.WildEnabled = LocalDecks.WildEnabled;
            loaded.ClassicEnabled = ClassicCompatibility.Enabled && LocalDecks.ClassicStarters.Count != 0;
            return loaded;
        }
        catch (Exception error) when (!(error is OutOfMemoryException))
        {
            loaded.Error = error.GetBaseException().Message;
            return loaded;
        }
    }

    private static void BuildCardIndex(Loaded loaded)
    {
        var cards = new List<CardChoice>();
        var info = new Dictionary<string, CardInfo>(StringComparer.Ordinal);
        foreach (EngineCard card in Cards.All)
        {
            try
            {
                if (card == null || !card.Implemented || !card.Collectible) continue;
                string id = card.Id;
                if (string.IsNullOrEmpty(id) || info.ContainsKey(id)) continue;
                var ci = new CardInfo {
                    Id = id, Name = card.Name ?? id, Cost = card.Cost, Legendary = card.Rarity == Rarity.LEGENDARY,
                    SideboardOwner = DeckbuildingRules.HasSideboard(id)
                };
                info[id] = ci;
                var choice = new CardChoice {
                    Info = ci, Id = id, Name = ci.Name, Cost = ci.Cost, Rarity = card.Rarity, Engine = card,
                    SideboardOwner = ci.SideboardOwner, Standard = LocalCardCatalog.IsStandardId(id),
                    Wild = LocalDecks.IsLegalWildCard(id), Classic = LocalDecks.IsLegalClassicCard(id)
                };
                uint baseMask = 0, touristMask = 0;
                foreach (CardClass cls in HeroClasses)
                {
                    if (LocalDecks.IsAllowedInDeck(card, cls)) baseMask |= 1u << (int)cls;
                    // The three-argument rule allows the visited class's Tourist-era cards once the Tourist is in the deck.
                    if ((int)card.Set == CardClassRules.TouristCardSet && !CardClassRules.IsTourist(card) && CardClassRules.IsClassCard(card, cls))
                        touristMask |= 1u << (int)cls;
                }
                choice.BaseMask = baseMask; choice.TouristMask = touristMask;
                cards.Add(choice);
            }
            catch (Exception error) when (!(error is OutOfMemoryException)) { }
        }
        cards.Sort(CompareCardChoices);
        loaded.Cards = cards; loaded.Info = info;
    }

    private static int CompareCardChoices(CardChoice a, CardChoice b)
    {
        int byCost = a.Cost.CompareTo(b.Cost);
        if (byCost != 0) return byCost;
        int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        if (byName != 0) return byName;
        return string.Compare(a.Id, b.Id, StringComparison.Ordinal);
    }

    private static void PollLoad()
    {
        if (!loading || loadTask == null || !loadTask.IsCompleted) return;
        Task<Loaded> task = loadTask; loadTask = null;
        Loaded loaded;
        try { loaded = task.GetAwaiter().GetResult(); }
        catch (Exception error) { loaded = new Loaded { Error = error.GetBaseException().Message }; }
        if (!open) return;
        loading = false;
        if (loaded == null || !string.IsNullOrEmpty(loaded.Error))
        {
            loadError = string.IsNullOrEmpty(loaded?.Error) ? "unknown error" : loaded.Error;
            log?.LogWarning("AI_DECKS load failed: " + loadError);
            return;
        }
        try { ApplyLoaded(loaded); }
        catch (Exception error)
        {
            loadError = error.GetBaseException().Message;
            log?.LogWarning("AI_DECKS apply failed: " + error);
        }
    }

    private static void ApplyLoaded(Loaded loaded)
    {
        baselines = loaded.Baselines;
        savedBook = loaded.Book ?? new NpcDeckBook();
        effective = loaded.Effective;
        cardIndex = loaded.Cards ?? new List<CardChoice>();
        cardInfo = loaded.Info ?? new Dictionary<string, CardInfo>(StringComparer.Ordinal);
        pickerCandidates.Clear();
        wildAvailable = loaded.WildEnabled; classicAvailable = loaded.ClassicEnabled;
        heroMaps = new HeroMap[3];
        heroMaps[(int)NpcDeckFormat.Standard] = BuildHeroMap(NpcDeckFormat.Standard, baselines);
        heroMaps[(int)NpcDeckFormat.Wild] = BuildHeroMap(NpcDeckFormat.Wild, baselines);
        heroMaps[(int)NpcDeckFormat.Classic] = BuildHeroMap(NpcDeckFormat.Classic, baselines);
        loadWarning = FormatLoadWarning(loaded);
        if (!string.IsNullOrEmpty(loaded.CardIndexError))
        {
            log?.LogWarning("AI_DECKS card picker index: " + loaded.CardIndexError);
            string cardWarning = NativeNpcDeckText.Format("aiDecks.load-warning", "Saved AI deck edits could not be applied: {0}", loaded.CardIndexError);
            loadWarning = string.IsNullOrEmpty(loadWarning) ? cardWarning : loadWarning + "  " + cardWarning;
        }
        if (!AvailableTabs().Contains(tab)) tab = NpcDeckFormat.Standard;
        selectedId = null; preferSelectId = null; confirmDeleteId = null; selectedIndex = -1;
        listMessage = null; listTone = Tone.None;
        RebuildRows();
        RebuildFilter();
        loading = false;
        log?.LogInfo("AI_DECKS loaded rows=" + (rows?.Count ?? 0) + " warning=" + (loadWarning != null));
    }

    private static string FormatLoadWarning(Loaded loaded)
    {
        if (!string.IsNullOrEmpty(loaded.ParseError))
            return NativeNpcDeckText.Format("aiDecks.load-warning", "Saved AI deck edits could not be applied: {0}", loaded.ParseError);
        if (loaded.Issues != null && loaded.Issues.Count > 0)
        {
            string text = IssueText(loaded.Issues[0].Code, loaded.Issues[0].Detail);
            if (loaded.Issues.Count > 1) text += " (+" + (loaded.Issues.Count - 1).ToString(CultureInfo.InvariantCulture) + ")";
            return NativeNpcDeckText.Format("aiDecks.load-warning", "Saved AI deck edits could not be applied: {0}", text);
        }
        return null;
    }

    private static HeroMap BuildHeroMap(NpcDeckFormat format, NpcDeckBaseCatalogs baseCatalogs)
    {
        var map = new HeroMap();
        if (baseCatalogs == null) return map;
        IEnumerable<NpcDeckEntry> decks;
        switch (format)
        {
            case NpcDeckFormat.Wild: decks = baseCatalogs.Wild.Decks; break;
            case NpcDeckFormat.Classic: decks = baseCatalogs.Classic.Decks; break;
            default: decks = baseCatalogs.StandardRanked.Decks.Concat(baseCatalogs.StandardCasual.Decks); break;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (NpcDeckEntry deck in decks)
        {
            if (deck == null || string.IsNullOrEmpty(deck.Class) || string.IsNullOrEmpty(deck.Hero)) continue;
            CardClass cls;
            if (!Enum.TryParse(deck.Class, true, out cls) || cls == CardClass.INVALID || cls == CardClass.NEUTRAL) continue;
            if (LocalDecks.TryHeroClass(deck.Hero) != cls) continue;
            List<HeroChoice> heroes;
            if (!map.ByClass.TryGetValue(deck.Class, out heroes))
            {
                heroes = new List<HeroChoice>();
                map.ByClass[deck.Class] = heroes;
                map.Classes.Add(deck.Class);
            }
            if (seen.Add(deck.Class + "|" + deck.Hero))
                heroes.Add(new HeroChoice { ClassName = deck.Class, Hero = deck.Hero, Class = cls });
        }
        map.Classes.Sort(StringComparer.Ordinal);
        foreach (List<HeroChoice> heroes in map.ByClass.Values)
            heroes.Sort((a, b) => string.Compare(a.Hero, b.Hero, StringComparison.Ordinal));
        return map;
    }

    private static HeroMap HeroMapFor(NpcDeckFormat format)
    {
        if (heroMaps == null) return new HeroMap();
        HeroMap map = heroMaps[(int)format];
        return map ?? new HeroMap();
    }

    private static List<NpcDeckFormat> AvailableTabs()
    {
        var list = new List<NpcDeckFormat> { NpcDeckFormat.Standard };
        if (wildAvailable) list.Add(NpcDeckFormat.Wild);
        if (classicAvailable) list.Add(NpcDeckFormat.Classic);
        return list;
    }

    private static void RetryLoad()
    {
        if (Saving) return;
        loadError = null; loadWarning = null; loading = false; loadTask = null;
        StartLoad();
    }

    // ---- Deck rows: base catalogs (editable built-ins) plus the book's customs and the overlay's effective values.

    private static bool EditableBase(NpcDeckEntry entry) =>
        entry != null && (entry.Admission == "admitted" || entry.Admission == "casual")
        && entry.Origin != NpcCoreDecks.Origin && entry.Origin != NpcBeginnerDecks.Origin && entry.Origin != "core-starter";

    private static void RebuildRows()
    {
        rows = new List<DeckRow>();
        if (baselines == null || effective == null || savedBook == null) return;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (tab == NpcDeckFormat.Standard)
        {
            AddBuiltinRows(baselines.StandardRanked.Decks, effective.StandardRanked, seen);
            AddBuiltinRows(baselines.StandardCasual.Decks, effective.StandardCasual.Library, seen);
        }
        else if (tab == NpcDeckFormat.Wild) AddBuiltinRows(baselines.Wild.Decks, effective.Wild, seen);
        else AddBuiltinRows(baselines.Classic.Decks, effective.Classic, seen);
        AddCustomRows();
    }

    private static void AddBuiltinRows(IReadOnlyList<NpcDeckEntry> baseDecks, NpcDeckLibrary effectiveLibrary, HashSet<string> seen)
    {
        if (baseDecks == null) return;
        foreach (NpcDeckEntry baseEntry in baseDecks)
        {
            if (!EditableBase(baseEntry) || !seen.Add(baseEntry.Id)) continue;
            rows.Add(BuildBuiltinRow(baseEntry, effectiveLibrary));
        }
    }

    private static DeckRow BuildBuiltinRow(NpcDeckEntry baseEntry, NpcDeckLibrary effectiveLibrary)
    {
        NpcDeckChange change = savedBook.Find(tab, baseEntry.Id);
        bool deleted = change != null && change.Kind == NpcDeckEditKinds.Delete;
        bool edited = change != null && change.Kind == NpcDeckEditKinds.Edit;
        NpcDeckEntry eff = deleted ? null : effectiveLibrary?.Find(baseEntry.Id);
        NpcDeckEntry shown = eff ?? baseEntry;
        NpcDeckEntry entry = deleted ? baseEntry : (eff ?? baseEntry);
        var row = new DeckRow {
            Id = baseEntry.Id, Format = tab, Name = deleted ? baseEntry.Name : shown.Name, ClassName = shown.Class, Hero = shown.Hero,
            Admission = shown.Admission, Style = shown.Tags != null ? shown.Tags.Archetype : DeckArchetype.Midrange,
            Weight = shown.MatchWeight, IsCustom = false, Deleted = deleted, IsEdited = edited,
            Status = deleted ? "deleted" : edited ? "edited" : "builtin", Entry = entry, BaseEntry = baseEntry, Change = change
        };
        FillCounts(row, deleted ? baseEntry : shown);
        FinishRow(row);
        return row;
    }

    private static void AddCustomRows()
    {
        if (savedBook?.Changes == null) return;
        string formatName = NpcDeckFormats.Name(tab);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (NpcDeckChange change in savedBook.Changes)
        {
            if (change == null || change.Format != formatName || change.Kind != NpcDeckEditKinds.Custom) continue;
            if (string.IsNullOrEmpty(change.Id) || !seen.Add(change.Id)) continue;
            NpcDeckEntry eff = FindCustomEffective(change);
            DeckRow row;
            if (eff != null)
            {
                row = new DeckRow {
                    Id = eff.Id, Format = tab, Name = eff.Name, ClassName = eff.Class, Hero = eff.Hero, Admission = eff.Admission,
                    Style = eff.Tags != null ? eff.Tags.Archetype : DeckArchetype.Midrange, Weight = eff.MatchWeight,
                    IsCustom = true, Status = "custom", Entry = eff, BaseEntry = null, Change = change
                };
                FillCounts(row, eff);
            }
            else
            {
                // An invalid custom record is still shown so it can be deleted; it cannot be edited until it validates.
                DeckArchetype style = change.Tags != null ? ParseStyle(change.Tags.Archetype, DeckArchetype.Midrange) : DeckArchetype.Midrange;
                row = new DeckRow {
                    Id = change.Id, Format = tab, Name = change.Name ?? change.Id, ClassName = change.ClassName ?? "", Hero = change.Hero ?? "",
                    Admission = change.Admission, Style = style, Weight = change.MatchWeight ?? 1, IsCustom = true, Invalid = true,
                    Status = "custom", Entry = null, BaseEntry = null, Change = change
                };
                int total = 0; var ids = new List<string>();
                if (change.Cards != null)
                    foreach (NpcDeckCardRow card in change.Cards)
                    {
                        if (card == null || card.Count < 1) continue;
                        total += card.Count;
                        for (int i = 0; i < card.Count; i++) ids.Add(card.Id);
                    }
                row.CardTotal = total; row.DeckTarget = SafeDeckSize(ids);
            }
            FinishRow(row);
            rows.Add(row);
        }
    }

    private static NpcDeckEntry FindCustomEffective(NpcDeckChange change)
    {
        if (effective == null || change == null) return null;
        if (tab == NpcDeckFormat.Wild) return effective.Wild.Find(change.Id);
        if (tab == NpcDeckFormat.Classic) return effective.Classic.Find(change.Id);
        NpcDeckEntry ranked = effective.StandardRanked.Find(change.Id);
        NpcDeckEntry casual = effective.StandardCasual.Library.Find(change.Id);
        return change.Admission == "casual" ? (casual ?? ranked) : (ranked ?? casual);
    }

    private static void FillCounts(DeckRow row, NpcDeckEntry entry)
    {
        int total = 0; var ids = new List<string>();
        if (entry != null && entry.Cards != null)
            foreach (NpcDeckCard card in entry.Cards)
            {
                total += card.Count;
                for (int i = 0; i < card.Count; i++) ids.Add(card.Id);
            }
        row.CardTotal = total;
        row.DeckTarget = SafeDeckSize(ids);
    }

    private static void FinishRow(DeckRow row)
    {
        if (string.IsNullOrEmpty(row.Name)) row.Name = row.Id ?? "";
        var parts = new List<string>(6);
        string cls = NativeNpcDeckText.ClassLabel(row.ClassName);
        if (!string.IsNullOrEmpty(cls)) parts.Add(cls);
        if (!string.IsNullOrEmpty(row.Hero)) parts.Add(row.Hero);
        parts.Add(NativeNpcDeckText.Mode(row.Admission));
        parts.Add(NativeNpcDeckText.Style(row.Style));
        parts.Add(NativeNpcDeckText.Get("aiDecks.weight", "Weight") + " " + row.Weight.ToString(CultureInfo.InvariantCulture));
        parts.Add(NativeNpcDeckText.StatusLabel(row.Status));
        row.Subtitle = string.Join("  ·  ", parts.ToArray());
    }

    private static DeckArchetype ParseStyle(string text, DeckArchetype fallback)
    {
        DeckArchetype style;
        if (!string.IsNullOrEmpty(text) && Enum.TryParse(text, true, out style) && Enum.IsDefined(typeof(DeckArchetype), style)) return style;
        return fallback;
    }

    private static int SafeDeckSize(IEnumerable<string> ids)
    {
        try
        {
            int size = LocalDecks.DeckSize(ids ?? Enumerable.Empty<string>());
            return size > 0 ? size : 30;
        }
        catch (Exception) { return 30; }
    }

    private static string RowKey(DeckRow row) => ((int)row.Format).ToString(CultureInfo.InvariantCulture) + "|" + (row.Id ?? "");

    // ---- Filtering and selection.

    private static void RebuildFilter()
    {
        if (rows == null) rows = new List<DeckRow>();
        string query = (deckSearch ?? "").Trim();
        filtered = new List<int>(rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            string name = rows[i].Name ?? "";
            if (query.Length == 0 || name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) filtered.Add(i);
        }
        if (filtered.Count == 0) { selectedIndex = -1; selectedId = null; confirmDeleteId = null; return; }
        int found = -1;
        if (!string.IsNullOrEmpty(selectedId))
            for (int k = 0; k < filtered.Count; k++) if (rows[filtered[k]].Id == selectedId) { found = k; break; }
        if (found < 0 && !string.IsNullOrEmpty(preferSelectId))
            for (int k = 0; k < filtered.Count; k++) if (rows[filtered[k]].Id == preferSelectId) { found = k; break; }
        if (found < 0) found = 0;
        selectedIndex = filtered[found];
        selectedId = rows[selectedIndex].Id;
        preferSelectId = null;
        if (confirmDeleteId != null && confirmDeleteId != RowKey(rows[selectedIndex])) confirmDeleteId = null;
    }

    private static DeckRow SelectedRow()
    {
        if (rows == null || selectedIndex < 0 || selectedIndex >= rows.Count) return null;
        return rows[selectedIndex];
    }

    private static void SelectRow(int rowIndex)
    {
        if (rows == null || rowIndex < 0 || rowIndex >= rows.Count) return;
        selectedIndex = rowIndex;
        selectedId = rows[rowIndex].Id;
        confirmDeleteId = null;
        ClearKeyboard();
    }

    private static void SwitchTab(NpcDeckFormat target)
    {
        if (tab == target) return;
        tab = target; deckSearch = ""; selectedId = null; preferSelectId = null; confirmDeleteId = null;
        listScroll = Vector2.zero; listMessage = null; listTone = Tone.None;
        RebuildRows();
        RebuildFilter();
        ClearKeyboard();
    }

    // ---- Actions. Every committed action builds a fresh book, then enters the shared validate/write/reload flow.

    private static bool CanMutateNow(out string hint)
    {
        string reason = MutateHint();
        hint = reason;
        return reason == null;
    }

    private static string MutateHint()
    {
        LocalProfile current = LocalLadder.Profile;
        if (profile == null || current == null) return NativeNpcDeckText.Get("aiDecks.no-profile", "Open a profile to edit AI decks.");
        if (!ReferenceEquals(current, profile)) return NativeNpcDeckText.Get("aiDecks.profile-changed", "The profile changed. Close and reopen this screen.");
        if (profile.HasPendingMatch) return NativeNpcDeckText.Get("aiDecks.disabled", "AI decks can't be changed during a match or while a match is pending.");
        if (NpcWorldRuntime.Active != null) return NativeNpcDeckText.Get("aiDecks.disabled", "AI decks can't be changed during a match or while a match is pending.");
        return null;
    }

    private static void OpenNew()
    {
        if (Saving) return;
        if (!CanMutateNow(out string hint)) { SetListMessage(hint, Tone.Warning); return; }
        if (savedBook != null && savedBook.CustomCount >= NpcDeckBook.MaximumCustom)
        {
            SetListMessage(NativeNpcDeckText.Get("aiDecks.issue.book.custom-limit", "Too many custom decks (limit 200)."), Tone.Error);
            return;
        }
        HeroMap map = HeroMapFor(tab);
        if (map.Classes.Count == 0)
        {
            SetListMessage(NativeNpcDeckText.Get("aiDecks.no-heroes", "No heroes are available for this format."), Tone.Error);
            return;
        }
        DeckRow selected = SelectedRow();
        string className = null;
        string hero = null;
        if (selected != null && map.ByClass.TryGetValue(selected.ClassName ?? "", out List<HeroChoice> selectedHeroes) && selectedHeroes.Count > 0)
        {
            className = selected.ClassName;
            hero = selected.Hero;
            if (selectedHeroes.Find(choice => choice.Hero == hero) == null) hero = selectedHeroes[0].Hero;
        }
        if (className == null)
        {
            className = map.Classes[0];
            List<HeroChoice> heroes = map.ByClass[className];
            hero = heroes.Count > 0 ? heroes[0].Hero : "";
        }
        newState = new NewState {
            Format = tab, ClassName = className, Hero = hero, Admission = "admitted",
            Name = NativeNpcDeckText.Get("aiDecks.default-name", "New AI Deck"), Style = DeckArchetype.Midrange, WeightText = "1", Weight = 1
        };
        view = View.New;
        editorMessage = null; editorTone = Tone.None; listMessage = null; listTone = Tone.None; confirmDeleteId = null;
        ClearKeyboard();
    }

    private static void OpenCopy(DeckRow row)
    {
        if (Saving || row == null) return;
        if (!CanMutateNow(out string hint)) { SetListMessage(hint, Tone.Warning); return; }
        if (savedBook != null && savedBook.CustomCount >= NpcDeckBook.MaximumCustom)
        {
            SetListMessage(NativeNpcDeckText.Get("aiDecks.issue.book.custom-limit", "Too many custom decks (limit 200)."), Tone.Error);
            return;
        }
        NpcDeckEntry source = row.Entry ?? row.BaseEntry;
        if (source == null) { SetListMessage(NativeNpcDeckText.Get("aiDecks.issue.edit.unknown-deck", "The edited deck no longer exists."), Tone.Error); return; }
        CardClass heroClass = LocalDecks.TryHeroClass(source.Hero);
        var state = new EditState {
            Id = NpcDeckFormats.NewCustomId(row.Format), Format = row.Format, IsCustom = true, IsNew = false, IsCopy = true,
            ClassName = source.Class, Hero = source.Hero, Admission = source.Admission == "casual" ? "casual" : "admitted",
            Name = CopyDeckName(source.Name), Style = source.Tags != null ? source.Tags.Archetype : DeckArchetype.Midrange,
            Weight = source.MatchWeight, WeightText = source.MatchWeight.ToString(CultureInfo.InvariantCulture),
            HeroClass = heroClass, Cards = CloneCards(source.Cards), Sideboards = CloneSideboards(source.Sideboards),
            Tags = source.Tags != null ? NpcDeckTagRow.From(source.Tags) : NpcDeckTagRow.Defaults(),
            BaseEntry = null, SourceEntry = source, Existing = null, PickerSearch = "", PickerPage = 0
        };
        SyncWorkingTags(state);
        RefreshCardSummary(state);
        edit = state; newState = null; view = View.Edit;
        editorMessage = null; editorTone = Tone.None; listMessage = null; listTone = Tone.None; confirmDeleteId = null;
        ClearKeyboard();
    }

    private static void OpenEdit(DeckRow row)
    {
        if (Saving || row == null) return;
        if (!CanMutateNow(out string hint)) { SetListMessage(hint, Tone.Warning); return; }
        if (row.Deleted) return;
        NpcDeckEntry source = row.Entry ?? row.BaseEntry;
        if (source == null) { SetListMessage(NativeNpcDeckText.Get("aiDecks.issue.edit.unknown-deck", "The edited deck no longer exists."), Tone.Error); return; }
        if (row.IsCustom && row.Entry == null) return; // An invalid custom record can only be removed from this screen.
        NpcDeckChange existing = savedBook?.Find(row.Format, row.Id);
        CardClass heroClass = LocalDecks.TryHeroClass(source.Hero);
        var state = new EditState {
            Id = row.Id, Format = row.Format, IsNew = false, IsCopy = false, IsCustom = row.IsCustom,
            BaseEntry = row.IsCustom ? null : (row.BaseEntry ?? source), SourceEntry = source, Existing = existing,
            ClassName = source.Class, Hero = source.Hero, Admission = source.Admission == "casual" ? "casual" : "admitted",
            Name = source.Name, Style = source.Tags != null ? source.Tags.Archetype : DeckArchetype.Midrange,
            Weight = source.MatchWeight, WeightText = source.MatchWeight.ToString(CultureInfo.InvariantCulture),
            HeroClass = heroClass, Cards = CloneCards(source.Cards), Sideboards = CloneSideboards(source.Sideboards),
            Tags = source.Tags != null ? NpcDeckTagRow.From(source.Tags) : NpcDeckTagRow.Defaults(),
            PickerSearch = "", PickerPage = 0
        };
        SyncWorkingTags(state);
        RefreshCardSummary(state);
        edit = state; newState = null; view = View.Edit;
        editorMessage = null; editorTone = Tone.None; listMessage = null; listTone = Tone.None; confirmDeleteId = null;
        ClearKeyboard();
    }

    // Keep the working tags' style in step with the editor's style selector.
    private static void SyncWorkingTags(EditState state)
    {
        if (state.Tags == null) state.Tags = NpcDeckTagRow.Defaults();
        state.Tags.Archetype = state.Style.ToString();
    }

    private static string CopyDeckName(string source)
    {
        string baseName = string.IsNullOrWhiteSpace(source) ? NativeNpcDeckText.Get("aiDecks.default-name", "New AI Deck") : source.Trim();
        string suffix = " " + NativeNpcDeckText.Get("aiDecks.copy", "Copy");
        int room = 64 - suffix.Length;
        if (room < 1) room = 1;
        if (baseName.Length > room) baseName = baseName.Substring(0, room).TrimEnd();
        if (baseName.Length == 0) baseName = "AI";
        return baseName + suffix;
    }

    private static List<EditCard> CloneCards(IReadOnlyList<NpcDeckCard> cards)
    {
        var list = new List<EditCard>();
        if (cards == null) return list;
        foreach (NpcDeckCard card in cards)
        {
            if (card == null || string.IsNullOrEmpty(card.Id) || card.Count < 1) continue;
            CardInfo info = CardInfoFor(card.Id);
            list.Add(new EditCard { Id = card.Id, Count = card.Count, Name = info.Name, Cost = info.Cost, Legendary = info.Legendary, SideboardOwner = info.SideboardOwner });
        }
        return list;
    }

    private static List<NpcDeckSideboardRow> CloneSideboards(IReadOnlyList<NpcDeckSideboard> sideboards)
    {
        var list = new List<NpcDeckSideboardRow>();
        if (sideboards == null) return list;
        foreach (NpcDeckSideboard board in sideboards)
        {
            if (board == null || string.IsNullOrEmpty(board.Owner)) continue;
            var row = new NpcDeckSideboardRow { Owner = board.Owner, Cards = new List<NpcDeckCardRow>() };
            if (board.Cards != null)
                foreach (NpcDeckCard card in board.Cards)
                    if (card != null && !string.IsNullOrEmpty(card.Id) && card.Count > 0) row.Cards.Add(new NpcDeckCardRow(card.Id, card.Count));
            list.Add(row);
        }
        return list;
    }

    private static CardInfo CardInfoFor(string id)
    {
        if (cardInfo != null && cardInfo.TryGetValue(id, out CardInfo known)) return known;
        var info = new CardInfo { Id = id, Name = id, Cost = 0, Legendary = false, SideboardOwner = DeckbuildingRules.HasSideboard(id) };
        try
        {
            EngineCard card = Cards.FromId(id);
            if (card != null)
            {
                info.Name = card.Name ?? id;
                info.Cost = card.Cost;
                info.Legendary = card.Rarity == Rarity.LEGENDARY;
            }
        }
        catch (Exception) { }
        if (cardInfo == null) cardInfo = new Dictionary<string, CardInfo>(StringComparer.Ordinal);
        cardInfo[id] = info;
        return info;
    }

    private static void CancelEditor()
    {
        if (Saving) return;
        if (view == View.New || view == View.Edit)
        {
            view = View.List; edit = null; newState = null; editorMessage = null; editorTone = Tone.None; confirmDeleteId = null;
            ClearKeyboard();
        }
    }

    private static void AskDelete(DeckRow row)
    {
        if (row == null || Saving) return;
        if (!CanMutateNow(out string hint)) { SetListMessage(hint, Tone.Warning); return; }
        confirmDeleteId = RowKey(row);
        listMessage = null; listTone = Tone.None;
    }

    private static void ConfirmDelete(DeckRow row)
    {
        if (row == null || Saving) return;
        confirmDeleteId = null;
        if (!CanMutateNow(out string hint)) { SetListMessage(hint, Tone.Warning); return; }
        NpcDeckBook book = savedBook != null ? savedBook.Copy() : new NpcDeckBook();
        if (row.IsCustom) book.Remove(row.Format, row.Id);
        else book.Upsert(new NpcDeckChange { Id = row.Id, Format = NpcDeckFormats.Name(row.Format), Kind = NpcDeckEditKinds.Delete });
        BeginSave(book, row.Id, false);
    }

    private static void RestoreBuiltin(DeckRow row)
    {
        if (row == null || Saving) return;
        if (!CanMutateNow(out string hint)) { SetListMessage(hint, Tone.Warning); return; }
        NpcDeckBook book = savedBook != null ? savedBook.Copy() : new NpcDeckBook();
        if (!book.Remove(row.Format, row.Id)) return;
        BeginSave(book, row.Id, false);
    }

    private static bool ValidateNameAndWeight(string rawName, string rawWeight, out string name, out int weight, out string error)
    {
        error = null; weight = 0;
        name = (rawName ?? "").Trim();
        if (name.Length == 0) { error = NativeNpcDeckText.Get("aiDecks.name-required", "The deck needs a name."); return false; }
        if (name.Length > 64) { error = NativeNpcDeckText.Get("aiDecks.name-too-long", "The deck name is too long."); return false; }
        if (!TryParseWeight(rawWeight, out weight)) { error = NativeNpcDeckText.Get("aiDecks.weight-invalid", "Weight must be a number from 1 to 100."); return false; }
        return true;
    }

    private static bool TryParseWeight(string text, out int weight)
    {
        weight = 0;
        string trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0) return false;
        if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out weight)) return false;
        return weight >= 1 && weight <= 100;
    }

    // Validates the weight text and keeps the last valid value on the edit state.
    private static bool SetWeight(EditState state, string text)
    {
        int weight;
        if (state == null || !TryParseWeight(text, out weight)) return false;
        state.Weight = weight;
        return true;
    }

    private static void CommitNew()
    {
        if (newState == null || Saving) return;
        if (!CanMutateNow(out string hint)) { SetEditorMessage(hint, Tone.Warning); return; }
        if (!ValidateNameAndWeight(newState.Name, newState.WeightText, out string name, out int weight, out string error))
        {
            SetEditorMessage(error, Tone.Error);
            return;
        }
        HeroMap map = HeroMapFor(newState.Format);
        List<HeroChoice> heroes;
        if (!map.ByClass.TryGetValue(newState.ClassName ?? "", out heroes) || heroes.Count == 0 || string.IsNullOrEmpty(newState.Hero))
        {
            SetEditorMessage(NativeNpcDeckText.Get("aiDecks.no-heroes", "No heroes are available for this format."), Tone.Error);
            return;
        }
        if (heroes.Find(choice => choice.Hero == newState.Hero) == null || LocalDecks.TryHeroClass(newState.Hero) == CardClass.INVALID)
        {
            SetEditorMessage(NativeNpcDeckText.Get("aiDecks.no-heroes", "No heroes are available for this format."), Tone.Error);
            return;
        }
        if (savedBook != null && savedBook.CustomCount >= NpcDeckBook.MaximumCustom)
        {
            SetEditorMessage(NativeNpcDeckText.Get("aiDecks.issue.book.custom-limit", "Too many custom decks (limit 200)."), Tone.Error);
            return;
        }
        DeckArchetype style = newState.Style;
        NpcDeckTagRow tags = NpcDeckTagRow.Defaults();
        tags.Archetype = style.ToString();
        var state = new EditState {
            Id = NpcDeckFormats.NewCustomId(newState.Format), Format = newState.Format, IsCustom = true, IsNew = true, IsCopy = false,
            ClassName = newState.ClassName, Hero = newState.Hero, Admission = newState.Admission == "casual" ? "casual" : "admitted",
            Name = name, Style = style, Weight = weight, WeightText = weight.ToString(CultureInfo.InvariantCulture),
            HeroClass = LocalDecks.TryHeroClass(newState.Hero), BaseEntry = null, SourceEntry = null, Existing = null,
            Tags = tags, Cards = new List<EditCard>(), Sideboards = new List<NpcDeckSideboardRow>(), PickerSearch = "", PickerPage = 0
        };
        RefreshCardSummary(state);
        edit = state; newState = null; view = View.Edit;
        editorMessage = null; editorTone = Tone.None;
        ClearKeyboard();
    }

    private static void CommitEditor()
    {
        if (edit == null || Saving) return;
        if (!CanMutateNow(out string hint)) { SetEditorMessage(hint, Tone.Warning); return; }
        if (!PrepareEditorSave(out NpcDeckBook book, out string preferId, out bool hasChanges, out string error))
        {
            SetEditorMessage(error, Tone.Error);
            return;
        }
        if (!hasChanges)
        {
            // The working deck equals the built-in base and there was no saved record to remove: nothing to write.
            view = View.List; edit = null; newState = null; editorMessage = null; editorTone = Tone.None;
            ClearKeyboard();
            return;
        }
        BeginSave(book, preferId, true);
    }

    private static bool PrepareEditorSave(out NpcDeckBook newBook, out string preferId, out bool hasChanges, out string error)
    {
        newBook = null; preferId = null; hasChanges = false; error = null;
        EditState state = edit;
        if (state == null) { error = NativeNpcDeckText.Format("aiDecks.issue.generic", "The change was rejected: {0}", "no deck"); return false; }
        if (!ValidateNameAndWeight(state.Name, state.WeightText, out string name, out int weight, out error)) return false;
        NpcDeckBook book = savedBook != null ? savedBook.Copy() : new NpcDeckBook();
        string formatName = NpcDeckFormats.Name(state.Format);
        if (state.IsCustom)
        {
            NpcDeckChange existing = savedBook?.Find(state.Format, state.Id);
            bool alreadyCustom = existing != null && existing.Kind == NpcDeckEditKinds.Custom;
            if (!alreadyCustom && book.CustomCount >= NpcDeckBook.MaximumCustom)
            {
                error = NativeNpcDeckText.Get("aiDecks.issue.book.custom-limit", "Too many custom decks (limit 200).");
                return false;
            }
            NpcDeckTagRow tags = state.Tags != null ? state.Tags.Copy() : NpcDeckTagRow.Defaults();
            tags.Archetype = state.Style.ToString();
            var change = new NpcDeckChange {
                Id = state.Id, Format = formatName, Kind = NpcDeckEditKinds.Custom, Name = name, ClassName = state.ClassName, Hero = state.Hero,
                Admission = state.Admission == "casual" ? "casual" : "admitted", MatchWeight = weight, Tags = tags,
                Cards = BuildCardRows(state), Sideboards = FilterSideboards(state)
            };
            book.Upsert(change);
            newBook = book; preferId = state.Id; hasChanges = true;
            return true;
        }
        NpcDeckEntry baseEntry = state.BaseEntry;
        if (baseEntry == null) { error = NativeNpcDeckText.Get("aiDecks.issue.edit.unknown-deck", "The edited deck no longer exists."); return false; }
        DeckArchetype baseStyle = baseEntry.Tags != null ? baseEntry.Tags.Archetype : DeckArchetype.Midrange;
        bool nameChanged = !string.Equals(name, baseEntry.Name, StringComparison.Ordinal);
        bool weightChanged = weight != baseEntry.MatchWeight;
        bool styleChanged = state.Style != baseStyle;
        bool cardsChanged = !SameCards(state.Cards, baseEntry.Cards);
        if (!nameChanged && !weightChanged && !styleChanged && !cardsChanged)
        {
            NpcDeckChange existing = book.Find(state.Format, baseEntry.Id);
            if (existing != null)
            {
                book.Remove(state.Format, baseEntry.Id);
                newBook = book; preferId = baseEntry.Id; hasChanges = true;
            }
            return true;
        }
        var changeEdit = new NpcDeckChange {
            Id = baseEntry.Id, Format = formatName, Kind = NpcDeckEditKinds.Edit,
            Name = nameChanged ? name : null,
            MatchWeight = weightChanged ? (int?)weight : null,
            Archetype = styleChanged ? state.Style.ToString() : null
        };
        if (cardsChanged)
        {
            // A card edit always writes the full list and explicitly declares the remaining sideboards (possibly none).
            changeEdit.Cards = BuildCardRows(state);
            changeEdit.Sideboards = FilterSideboards(state);
        }
        book.Upsert(changeEdit);
        newBook = book; preferId = baseEntry.Id; hasChanges = true;
        return true;
    }

    private static List<NpcDeckCardRow> BuildCardRows(EditState state)
    {
        var list = new List<NpcDeckCardRow>();
        if (state.Cards != null)
            foreach (EditCard card in state.Cards)
                if (card != null && !string.IsNullOrEmpty(card.Id) && card.Count > 0) list.Add(new NpcDeckCardRow(card.Id, card.Count));
        return list;
    }

    private static List<NpcDeckSideboardRow> FilterSideboards(EditState state)
    {
        var owners = new HashSet<string>(StringComparer.Ordinal);
        if (state.Cards != null)
            foreach (EditCard card in state.Cards) if (card != null && card.Count > 0) owners.Add(card.Id);
        var list = new List<NpcDeckSideboardRow>();
        if (state.Sideboards == null) return list;
        foreach (NpcDeckSideboardRow board in state.Sideboards)
        {
            if (board == null || string.IsNullOrEmpty(board.Owner) || !owners.Contains(board.Owner)) continue;
            var row = new NpcDeckSideboardRow { Owner = board.Owner, Cards = new List<NpcDeckCardRow>() };
            if (board.Cards != null)
                foreach (NpcDeckCardRow card in board.Cards)
                    if (card != null && !string.IsNullOrEmpty(card.Id) && card.Count > 0) row.Cards.Add(new NpcDeckCardRow(card.Id, card.Count));
            list.Add(row);
        }
        return list;
    }

    private static bool SameCards(List<EditCard> working, IReadOnlyList<NpcDeckCard> baseCards)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (baseCards != null)
            foreach (NpcDeckCard card in baseCards)
            {
                if (card == null) continue;
                counts.TryGetValue(card.Id, out int n);
                counts[card.Id] = n + card.Count;
            }
        if (working != null)
            foreach (EditCard card in working)
            {
                if (card == null || card.Count <= 0) continue;
                counts.TryGetValue(card.Id, out int n);
                if (n < card.Count) return false;
                counts[card.Id] = n - card.Count;
            }
        foreach (KeyValuePair<string, int> pair in counts) if (pair.Value != 0) return false;
        return true;
    }

    // ---- Save flow: validate on a worker, then prepare + background commit and poll the write in Tick.

    private static void BeginSave(NpcDeckBook newBook, string preferId, bool fromEditor)
    {
        if (Saving) return;
        if (!CanMutateNow(out string hint)) { SetCurrentMessage(hint, Tone.Warning); return; }
        string xml;
        try { xml = NpcDeckBook.Serialize(newBook); }
        catch (Exception error)
        {
            SetCurrentMessage(NativeNpcDeckText.Format("aiDecks.save-failed", "Not saved: {0}", error.GetBaseException().Message), Tone.Error);
            return;
        }
        ResetSaveFields();
        savingBook = newBook; savingXml = xml; savingPreferId = preferId; savingFromEditor = fromEditor; savingProfile = profile;
        editorMessage = null; editorTone = Tone.None; listMessage = null; listTone = Tone.None;
        savePhase = SavePhase.Validating;
        try
        {
            validationTask = Task.Run(() =>
            {
                try
                {
                    bool ok = NpcWorldBoot.ValidateBookForSave(newBook, out string detail, out NpcDeckEffectiveCatalogs resultEffective);
                    return new ValidationResult { Ok = ok, Detail = detail ?? "", Effective = resultEffective };
                }
                catch (Exception error) when (!(error is OutOfMemoryException))
                {
                    return new ValidationResult { Ok = false, Detail = error.GetBaseException().Message, Effective = null };
                }
            });
        }
        catch (Exception error)
        {
            ResetSaveFields();
            SetCurrentMessage(NativeNpcDeckText.Format("aiDecks.save-failed", "Not saved: {0}", error.GetBaseException().Message), Tone.Error);
        }
    }

    private static void PollSave()
    {
        if (savePhase == SavePhase.Validating)
        {
            if (validationTask == null || !validationTask.IsCompleted) return;
            Task<ValidationResult> task = validationTask; validationTask = null;
            ValidationResult result;
            try { result = task.GetAwaiter().GetResult(); }
            catch (Exception error) { result = new ValidationResult { Ok = false, Detail = error.GetBaseException().Message }; }
            if (result == null || !result.Ok)
            {
                string message = FormatValidationFailure(result);
                log?.LogInfo("AI_DECKS save rejected: " + (result?.Detail ?? ""));
                ResetSaveFields();
                SetCurrentMessage(message, Tone.Error);
                return;
            }
            if (!CanMutateNow(out string hint))
            {
                ResetSaveFields();
                SetCurrentMessage(hint, Tone.Warning);
                return;
            }
            LocalProfile owner = profile;
            if (owner == null || !ReferenceEquals(LocalLadder.Profile, owner))
            {
                ResetSaveFields();
                SetCurrentMessage(NativeNpcDeckText.Get("aiDecks.profile-changed", "The profile changed. Close and reopen this screen."), Tone.Error);
                return;
            }
            savingEffective = result.Effective;
            try
            {
                preparedBook = owner.PrepareNpcDeckBook(savingXml);
                savingProfile = owner;
                writeTask = owner.BeginPreparedNpcDeckBookCommit(preparedBook);
                savePhase = SavePhase.Writing;
            }
            catch (Exception error)
            {
                LocalProfile.PreparedNpcDeckBook prepared = preparedBook;
                preparedBook = null; writeTask = null;
                if (prepared != null) { try { owner.AbortPreparedNpcDeckBook(prepared); } catch (Exception) { } }
                ResetSaveFields();
                SetCurrentMessage(NativeNpcDeckText.Format("aiDecks.write-failed", "Could not write the save: {0}", error.GetBaseException().Message), Tone.Error);
                log?.LogWarning("AI_DECKS prepare/write start: " + error);
            }
            return;
        }
        if (savePhase == SavePhase.Writing)
        {
            if (writeTask == null || !writeTask.IsCompleted) return;
            Task<LocalProfile.CommitWriteResult> task = writeTask; writeTask = null;
            LocalProfile.PreparedNpcDeckBook prepared = preparedBook; preparedBook = null;
            LocalProfile owner = savingProfile ?? profile;
            LocalProfile.CommitWriteResult written;
            try { written = task.GetAwaiter().GetResult(); }
            catch (Exception error)
            {
                if (owner != null && prepared != null) { try { owner.AbortPreparedNpcDeckBook(prepared); } catch (Exception) { } }
                string message = NativeNpcDeckText.Format("aiDecks.write-failed", "Could not write the save: {0}", error.GetBaseException().Message);
                ResetSaveFields();
                SetCurrentMessage(message, Tone.Error);
                log?.LogWarning("AI_DECKS write: " + error);
                return;
            }
            try
            {
                if (owner == null || prepared == null) throw new InvalidOperationException("no prepared save");
                owner.CompletePreparedNpcDeckBook(prepared, written);
            }
            catch (Exception error)
            {
                if (owner != null && prepared != null) { try { owner.AbortPreparedNpcDeckBook(prepared); } catch (Exception) { } }
                string message = NativeNpcDeckText.Format("aiDecks.write-failed", "Could not write the save: {0}", error.GetBaseException().Message);
                ResetSaveFields();
                SetCurrentMessage(message, Tone.Error);
                log?.LogWarning("AI_DECKS complete: " + error);
                return;
            }
            NpcDeckBook saved = savingBook;
            NpcDeckEffectiveCatalogs savedEffective = savingEffective;
            string preferId = savingPreferId;
            bool fromEditor = savingFromEditor;
            savedBook = saved ?? savedBook;
            effective = savedEffective ?? effective;
            loadWarning = null;
            bool reloaded = false;
            try
            {
                if (owner != null && ReferenceEquals(LocalLadder.Profile, owner))
                    reloaded = NpcWorldBoot.ReloadCurrentProfile(message => Debug.Log(message));
            }
            catch (Exception error) { log?.LogWarning("AI_DECKS reload: " + error); reloaded = false; }
            ResetSaveFields();
            if (fromEditor) { view = View.List; edit = null; newState = null; editorMessage = null; editorTone = Tone.None; }
            confirmDeleteId = null;
            if (!AvailableTabs().Contains(tab)) tab = NpcDeckFormat.Standard;
            selectedId = preferId; preferSelectId = null;
            try
            {
                RebuildRows();
                RebuildFilter();
                if (!string.IsNullOrEmpty(preferId) && selectedId != preferId && rows.Any(row => row.Id == preferId))
                {
                    // The saved deck is hidden by the current name search: clear the search so the result is visible.
                    deckSearch = "";
                    selectedId = preferId;
                    RebuildFilter();
                }
            }
            catch (Exception error)
            {
                log?.LogWarning("AI_DECKS rebuild after save: " + error);
                filtered = new List<int>();
            }
            selectedId = selectedIndex >= 0 && rows != null && selectedIndex < rows.Count ? rows[selectedIndex].Id : null;
            listMessage = reloaded
                ? NativeNpcDeckText.Get("aiDecks.saved", "Saved.")
                : NativeNpcDeckText.Get("aiDecks.saved-restart", "Saved. Restart SoloStone to apply the change.");
            listTone = reloaded ? Tone.Success : Tone.Warning;
            editorMessage = null; editorTone = Tone.None;
            log?.LogInfo("AI_DECKS saved reloaded=" + reloaded + " rows=" + (rows?.Count ?? 0));
        }
    }

    private static void ResetSaveFields()
    {
        savePhase = SavePhase.None;
        validationTask = null; writeTask = null; preparedBook = null;
        savingBook = null; savingXml = null; savingEffective = null; savingPreferId = null;
        savingProfile = null; savingFromEditor = false;
    }

    // ---- Validation failure text. Structured overlay issues map to localized sentences; unknown codes keep the raw detail.

    private static string FormatValidationFailure(ValidationResult result)
    {
        if (result != null && result.Effective != null && result.Effective.Issues != null && result.Effective.Issues.Count > 0)
        {
            NpcDeckEditIssue first = result.Effective.Issues[0];
            string text = IssueText(first.Code, first.Detail);
            if (result.Effective.Issues.Count > 1)
                text += " (+" + (result.Effective.Issues.Count - 1).ToString(CultureInfo.InvariantCulture) + ")";
            return text;
        }
        string detail = (result?.Detail ?? "").Trim();
        const string losePrefix = "standard would lose classes ";
        if (detail.StartsWith(losePrefix, StringComparison.Ordinal))
        {
            string missing = detail.Substring(losePrefix.Length).Trim();
            var names = new List<string>();
            foreach (string raw in missing.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string engineClass = raw.Trim();
                if (engineClass.Length == 0) continue;
                names.Add(NativeNpcDeckText.ClassLabel(engineClass));
            }
            return NativeNpcDeckText.Format("aiDecks.issue.standard-classes", "Standard would lose a class: {0}", string.Join(", ", names.ToArray()));
        }
        if (detail.Equals("Wild is unavailable on this client.", StringComparison.Ordinal))
            return NativeNpcDeckText.Get("aiDecks.issue.wild-unavailable", "Wild is not available on this client.");
        if (detail.Equals("Classic is unavailable on this client.", StringComparison.Ordinal))
            return NativeNpcDeckText.Get("aiDecks.issue.classic-unavailable", "Classic is not available on this client.");
        return NativeNpcDeckText.Format("aiDecks.save-failed", "Not saved: {0}", detail.Length > 0 ? detail : "error");
    }

    private static string IssueText(string code, string detail)
    {
        bool hasDetail = !string.IsNullOrWhiteSpace(detail);
        switch (code)
        {
            case "edit.invalid":
                if (!hasDetail) break;
                return NativeNpcDeckText.Format("aiDecks.issue.edit.invalid", "Invalid deck edit: {0}", detail);
            case "custom.invalid":
                if (!hasDetail) break;
                return NativeNpcDeckText.Format("aiDecks.issue.custom.invalid", "Invalid custom deck: {0}", detail);
            case "edit.unknown-deck": return NativeNpcDeckText.Get("aiDecks.issue.edit.unknown-deck", "The edited deck no longer exists.");
            case "edit.read-only-deck": return NativeNpcDeckText.Get("aiDecks.issue.edit.read-only-deck", "That deck can't be edited.");
            case "custom.id-prefix": return NativeNpcDeckText.Get("aiDecks.issue.custom.id-prefix", "The custom deck id is invalid.");
            case "book.duplicate-change": return NativeNpcDeckText.Get("aiDecks.issue.book.duplicate-change", "A deck has more than one saved change.");
            case "book.custom-limit": return NativeNpcDeckText.Get("aiDecks.issue.book.custom-limit", "Too many custom decks (limit 200).");
            case "casual.empty": return NativeNpcDeckText.Get("aiDecks.issue.casual.empty", "Standard Casual would have no decks.");
        }
        string raw = string.IsNullOrEmpty(code) ? (detail ?? "") : (string.IsNullOrEmpty(detail) ? code : code + ": " + detail);
        if (string.IsNullOrEmpty(raw)) raw = "error";
        return NativeNpcDeckText.Format("aiDecks.issue.generic", "The change was rejected: {0}", raw);
    }

    // ---- Working card list and picker state.

    private static void RefreshCardSummary(EditState state)
    {
        if (state == null) return;
        if (state.Cards == null) state.Cards = new List<EditCard>();
        state.Cards.Sort(CompareEditCards);
        var ids = new List<string>();
        int total = 0;
        var owners = new List<string>();
        foreach (EditCard card in state.Cards)
        {
            if (card == null || card.Count <= 0) continue;
            total += card.Count;
            for (int i = 0; i < card.Count; i++) ids.Add(card.Id);
            if (card.SideboardOwner) owners.Add(card.Id);
        }
        state.TotalCards = total;
        state.TargetSize = SafeDeckSize(ids);
        owners.Sort(StringComparer.Ordinal);
        state.SideboardOwnersKey = string.Join(",", owners.Distinct(StringComparer.Ordinal).ToArray());
        CardClass tourist = CardClass.INVALID;
        try { tourist = LocalDecks.TouristClass(ids, state.HeroClass); }
        catch (Exception) { tourist = CardClass.INVALID; }
        state.TouristClass = tourist;
    }

    private static int CompareEditCards(EditCard a, EditCard b)
    {
        if (ReferenceEquals(a, b)) return 0;
        if (a == null) return 1;
        if (b == null) return -1;
        int byCost = a.Cost.CompareTo(b.Cost);
        if (byCost != 0) return byCost;
        int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        if (byName != 0) return byName;
        return string.Compare(a.Id, b.Id, StringComparison.Ordinal);
    }

    private static EditCard FindCard(EditState state, string id)
    {
        if (state?.Cards == null || id == null) return null;
        foreach (EditCard card in state.Cards) if (card.Id == id) return card;
        return null;
    }

    private static bool OwnerPresent(EditState state, string ownerId)
    {
        EditCard card = FindCard(state, ownerId);
        return card != null && card.Count > 0;
    }

    private static int MaxCopies(EditCard card) => card.Legendary ? 1 : 2;

    private static int MaxCopies(CardChoice card) => card.Rarity == Rarity.LEGENDARY ? 1 : 2;

    private static void ChangeCardCount(EditState state, int index, int delta)
    {
        if (state?.Cards == null || index < 0 || index >= state.Cards.Count) return;
        EditCard card = state.Cards[index];
        int max = MaxCopies(card);
        if (delta > 0)
        {
            if (card.Count >= max) return;
            card.Count++;
        }
        else if (delta < 0)
        {
            if (card.Count > 1) card.Count--;
            else
            {
                state.Cards.RemoveAt(index);
                if (card.SideboardOwner)
                {
                    if (state.Sideboards != null) state.Sideboards.RemoveAll(board => board != null && string.Equals(board.Owner, card.Id, StringComparison.Ordinal));
                    state.Notice = NativeNpcDeckText.Format("aiDecks.sideboard-removed", "Sideboard removed for {0}.", card.Name ?? card.Id);
                }
            }
        }
        else return;
        editorMessage = null; editorTone = Tone.None;
        RefreshCardSummary(state);
    }

    private static void AddCard(EditState state, CardChoice choice)
    {
        if (state == null || choice == null) return;
        if (state.Cards == null) state.Cards = new List<EditCard>();
        EditCard row = FindCard(state, choice.Id);
        if (row != null)
        {
            if (row.Count >= MaxCopies(choice)) return;
            row.Count++;
        }
        else
        {
            if (choice.SideboardOwner && !OwnerPresent(state, choice.Id)) return;
            state.Cards.Add(new EditCard {
                Id = choice.Id, Count = 1, Name = choice.Name, Cost = choice.Cost,
                Legendary = choice.Rarity == Rarity.LEGENDARY, SideboardOwner = choice.SideboardOwner
            });
        }
        state.Notice = null;
        editorMessage = null; editorTone = Tone.None;
        RefreshCardSummary(state);
    }

    private static List<CardChoice> PickerCandidatesFor(EditState state)
    {
        uint heroMask = state.HeroClass == CardClass.INVALID ? 0u : 1u << (int)state.HeroClass;
        uint touristMask = state.TouristClass == CardClass.INVALID || state.TouristClass == CardClass.NEUTRAL ? 0u : 1u << (int)state.TouristClass;
        string key = ((int)state.Format).ToString(CultureInfo.InvariantCulture) + "|" + (int)state.HeroClass + "|" + (int)state.TouristClass;
        if (pickerCandidates.TryGetValue(key, out List<CardChoice> cached)) return cached;
        var list = new List<CardChoice>();
        if (cardIndex != null)
        {
            foreach (CardChoice card in cardIndex)
            {
                bool legal = state.Format == NpcDeckFormat.Standard ? card.Standard : state.Format == NpcDeckFormat.Wild ? card.Wild : card.Classic;
                if (!legal) continue;
                bool allowed = heroMask != 0u && (card.BaseMask & heroMask) != 0u;
                if (!allowed && touristMask != 0u) allowed = (card.TouristMask & touristMask) != 0u;
                if (allowed) list.Add(card);
            }
        }
        pickerCandidates[key] = list;
        return list;
    }

    private static void InvalidatePickerResults(EditState state)
    {
        if (state == null) return;
        state.PickerResults = null; state.PickerResultsFor = null; state.PickerResultsQuery = null; state.PickerResultsSide = null;
    }

    private static void EnsurePicker(EditState state)
    {
        if (state == null) return;
        string key = ((int)state.Format).ToString(CultureInfo.InvariantCulture) + "|" + (int)state.HeroClass + "|" + (int)state.TouristClass;
        string query = (state.PickerSearch ?? "").Trim();
        string side = state.SideboardOwnersKey ?? "";
        if (state.PickerResults == null || state.PickerResultsFor != key || state.PickerResultsQuery != query || state.PickerResultsSide != side)
        {
            bool keyChanged = state.PickerResultsFor != key;
            bool queryChanged = state.PickerResultsQuery != query;
            List<CardChoice> candidates = PickerCandidatesFor(state);
            var results = new List<CardChoice>();
            foreach (CardChoice card in candidates)
            {
                if (card.SideboardOwner && !OwnerPresent(state, card.Id)) continue;
                if (query.Length == 0
                    || (card.Name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    || card.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) results.Add(card);
            }
            state.PickerResults = results;
            state.PickerResultsFor = key; state.PickerResultsQuery = query; state.PickerResultsSide = side;
            if (keyChanged || queryChanged) { state.PickerPage = 0; state.PickerScroll = Vector2.zero; }
        }
        int pages = PickerPageCount(state);
        if (state.PickerPage < 0) state.PickerPage = 0;
        if (state.PickerPage >= pages) state.PickerPage = pages - 1;
    }

    private const int PickerPageSize = 12;

    private static int PickerPageCount(EditState state)
    {
        int count = state?.PickerResults?.Count ?? 0;
        return Mathf.Max(1, (count + PickerPageSize - 1) / PickerPageSize);
    }

    private static void ChangeNewClass(int delta)
    {
        if (newState == null || delta == 0) return;
        HeroMap map = HeroMapFor(newState.Format);
        if (map.Classes.Count == 0) return;
        int index = map.Classes.IndexOf(newState.ClassName ?? "");
        if (index < 0) index = 0;
        index = (index + delta + map.Classes.Count) % map.Classes.Count;
        newState.ClassName = map.Classes[index];
        List<HeroChoice> heroes = map.ByClass[newState.ClassName];
        newState.Hero = heroes.Count > 0 ? heroes[0].Hero : "";
        editorMessage = null; editorTone = Tone.None;
    }

    private static void ChangeNewHero(int delta)
    {
        if (newState == null || delta == 0) return;
        HeroMap map = HeroMapFor(newState.Format);
        List<HeroChoice> heroes;
        if (!map.ByClass.TryGetValue(newState.ClassName ?? "", out heroes) || heroes.Count == 0) return;
        int index = heroes.FindIndex(choice => choice.Hero == newState.Hero);
        if (index < 0) index = 0;
        index = (index + delta + heroes.Count) % heroes.Count;
        newState.Hero = heroes[index].Hero;
        editorMessage = null; editorTone = Tone.None;
    }

    private static void ChangeNewStyle(int delta)
    {
        if (newState == null || delta == 0) return;
        newState.Style = NextStyle(newState.Style, delta);
        editorMessage = null; editorTone = Tone.None;
    }

    private static void ChangeEditStyle(int delta)
    {
        if (edit == null || delta == 0) return;
        edit.Style = NextStyle(edit.Style, delta);
        if (edit.Tags != null) edit.Tags.Archetype = edit.Style.ToString();
        editorMessage = null; editorTone = Tone.None;
    }

    private static DeckArchetype NextStyle(DeckArchetype style, int delta)
    {
        int index = Array.IndexOf(StyleOrder, style);
        if (index < 0) index = 0;
        index = (index + delta + StyleOrder.Length) % StyleOrder.Length;
        return StyleOrder[index];
    }

    private static void SetListMessage(string text, Tone tone)
    {
        listMessage = text; listTone = tone;
    }

    private static void SetEditorMessage(string text, Tone tone)
    {
        editorMessage = text; editorTone = tone;
    }

    private static void SetCurrentMessage(string text, Tone tone)
    {
        if (view == View.List) { listMessage = text; listTone = tone; }
        else { editorMessage = text; editorTone = tone; }
    }

    // ====================================================================================================================
    // Drawing. Sizes are shares of the screen height, like NativeStatsScreen.

    private static bool repainting;
    private static GUIStyle title, heading, headingWarning, body, small, button, buttonDisabled, field, hidden;
    private static GUIStyle messageError, messageSuccess, messageWarning;
    private static int styleLine, styleFontVersion;
    private static Texture2D backdrop, panel, border, rowFill, rowSelected, chip, accent, disabledFill, errorFill;
    private static readonly Color Gold = new Color(.86f, .7f, .36f);
    private const float ScrollAllowance = 18f;

    private static void Styles(int line)
    {
        int fontVersion = MatchOverlay.FontVersion();
        if (title != null && styleLine == line && styleFontVersion == fontVersion) return;
        backdrop = backdrop ?? Solid(new Color(0f, 0f, 0f, .68f));
        panel = panel ?? Solid(new Color(.06f, .07f, .1f, .97f));
        border = border ?? Solid(Gold);
        rowFill = rowFill ?? Solid(new Color(.1f, .11f, .15f, 1f));
        rowSelected = rowSelected ?? Solid(new Color(.2f, .25f, .38f, 1f));
        chip = chip ?? Solid(new Color(.1f, .11f, .15f, 1f));
        accent = accent ?? Solid(new Color(.33f, .39f, .57f, 1f));
        disabledFill = disabledFill ?? Solid(new Color(.08f, .085f, .11f, 1f));
        errorFill = errorFill ?? Solid(new Color(.33f, .13f, .12f, 1f));
        title = Label(Mathf.RoundToInt(line * 1.1f), new Color(1f, .9f, .65f));
        heading = Label(Mathf.RoundToInt(line * .78f), Gold);
        headingWarning = Label(Mathf.RoundToInt(line * .78f), new Color(1f, .64f, .42f));
        body = Label(Mathf.RoundToInt(line * .66f), new Color(.93f, .93f, .95f));
        small = Label(Mathf.RoundToInt(line * .55f), new Color(.75f, .78f, .84f));
        button = Label(Mathf.RoundToInt(line * .66f), Color.white);
        buttonDisabled = Label(Mathf.RoundToInt(line * .66f), new Color(.5f, .52f, .58f));
        messageError = Label(Mathf.RoundToInt(line * .58f), new Color(1f, .55f, .5f));
        messageSuccess = Label(Mathf.RoundToInt(line * .58f), new Color(.6f, .92f, .62f));
        messageWarning = Label(Mathf.RoundToInt(line * .58f), new Color(1f, .85f, .55f));
        hidden = new GUIStyle();
        GUIStyle source = GUI.skin != null && GUI.skin.textField != null ? GUI.skin.textField
            : GUI.skin != null && GUI.skin.label != null ? GUI.skin.label : new GUIStyle();
        field = new GUIStyle(source) {
            fontSize = Mathf.Max(8, Mathf.RoundToInt(line * .66f)), wordWrap = false, clipping = TextClipping.Clip,
            padding = new RectOffset(Mathf.RoundToInt(line * .35f), Mathf.RoundToInt(line * .35f), Mathf.RoundToInt(line * .28f), 0)
        };
        field.normal.background = null;
        field.normal.textColor = new Color(.93f, .93f, .95f);
        styleLine = line; styleFontVersion = fontVersion;
    }

    internal static void Draw()
    {
        if (!open) return;
        GUISkin skin = null;
        GUIStyle previousTextField = null;
        bool swappedTextField = false;
        try
        {
            Event current = Event.current;
            repainting = current != null && current.type == EventType.Repaint;
            MatchOverlay.WithLocalizedFont(() =>
            {
                float h = Screen.height, w = Screen.width, line = h * NativeMatchTracker.TextShare;
                int lineInt = Mathf.Max(8, Mathf.RoundToInt(line));
                Styles(lineInt);
                float l = lineInt;
                skin = GUI.skin;
                if (skin != null && field != null)
                {
                    previousTextField = skin.textField;
                    skin.textField = field;
                    swappedTextField = true;
                }
                float pw = Mathf.Min(w * .95f, h * 1.85f), ph = h * .9f, px = (w - pw) / 2f, py = (h - ph) / 2f, pad = l * .8f;
                if (repainting) GUI.DrawTexture(new Rect(0, 0, w, h), backdrop);
                Rect frame = new Rect(px, py, pw, ph);
                if (repainting)
                {
                    GUI.DrawTexture(frame, panel);
                    Outline(frame, Mathf.Max(2f, l * .08f));
                }
                string hint = MutateHint();
                bool canMutate = hint == null;
                if (Saving) DrawBusy(px, py, pw, ph, l, pad);
                else if (loading) DrawLoading(px, py, pw, ph, l, pad);
                else if (loadError != null) DrawLoadError(px, py, pw, ph, l, pad);
                else
                {
                    switch (view)
                    {
                        case View.New: DrawNew(px, py, pw, ph, l, pad, canMutate, hint); break;
                        case View.Edit: DrawEdit(px, py, pw, ph, l, pad, canMutate, hint); break;
                        default: DrawList(px, py, pw, ph, l, pad, canMutate, hint); break;
                    }
                }
            });
            Action action = pendingAction; pendingAction = null;
            if (action != null)
            {
                try { action(); }
                catch (Exception error)
                {
                    log?.LogWarning("AI_DECKS action: " + error);
                    if (!Saving) SetCurrentMessage(NativeNpcDeckText.Format("aiDecks.save-failed", "Not saved: {0}", error.GetBaseException().Message), Tone.Error);
                }
            }
        }
        catch (Exception error)
        {
            log?.LogWarning("AI_DECKS draw: " + error);
            pendingAction = null;
            if (!Saving) Close("error");
        }
        finally
        {
            if (swappedTextField && skin != null)
            {
                try { skin.textField = previousTextField; } catch (Exception) { }
            }
        }
    }

    private static void Defer(Action action)
    {
        if (action != null) pendingAction = action;
    }

    private static void DrawBusy(float px, float py, float pw, float ph, float line, float pad)
    {
        if (!repainting) return;
        Text(new Rect(px + pad, py + pad * .6f, pw - pad * 2f, line * 1.8f), NativeNpcDeckText.Get("aiDecks.title", "AI Opponent Decks"), title, Align.Left);
        string busy = savePhase == SavePhase.Writing
            ? NativeNpcDeckText.Get("aiDecks.saving", "Saving...")
            : NativeNpcDeckText.Get("aiDecks.validating", "Checking decks...");
        string[] spin = { "|", "/", "-", "\\" };
        string mark = spin[((int)(Time.realtimeSinceStartup * 8f) & 3)];
        Text(new Rect(px + pad, py + ph * .42f, pw - pad * 2f, line * 1.8f), mark + "  " + busy, heading, Align.Center);
    }

    private static void DrawLoading(float px, float py, float pw, float ph, float line, float pad)
    {
        float contentX = px + pad, contentW = pw - pad * 2f;
        if (repainting)
        {
            Text(new Rect(contentX, py + pad * .6f, contentW * .7f, line * 1.8f), NativeNpcDeckText.Get("aiDecks.title", "AI Opponent Decks"), title, Align.Left);
            string[] spin = { "|", "/", "-", "\\" };
            string mark = spin[((int)(Time.realtimeSinceStartup * 8f) & 3)];
            Text(new Rect(contentX, py + ph * .42f, contentW, line * 1.8f), mark + "  " + NativeNpcDeckText.Get("aiDecks.loading", "Loading..."), heading, Align.Center);
        }
        float bw = line * 5.2f, bh = line * 1.4f;
        if (Button(new Rect(contentX + contentW - bw, py + pad * .65f, bw, bh), NativeNpcDeckText.Get("aiDecks.close", "Close"), true, false, false))
            Defer(() => Close("close button"));
    }

    private static void DrawLoadError(float px, float py, float pw, float ph, float line, float pad)
    {
        float contentX = px + pad, contentW = pw - pad * 2f;
        if (repainting)
        {
            Text(new Rect(contentX, py + pad * .6f, contentW * .7f, line * 1.8f), NativeNpcDeckText.Get("aiDecks.title", "AI Opponent Decks"), title, Align.Left);
            string text = NativeNpcDeckText.Format("aiDecks.load-error", "Could not load AI decks: {0}", loadError ?? "error");
            Text(new Rect(contentX, py + ph * .32f, contentW, line * 1.4f), text, messageError, Align.Left);
        }
        float bw = line * 5.2f, bh = line * 1.4f;
        if (Button(new Rect(contentX + contentW - bw, py + pad * .65f, bw, bh), NativeNpcDeckText.Get("aiDecks.close", "Close"), true, false, false))
            Defer(() => Close("close button"));
        if (Button(new Rect(contentX, py + ph * .32f + line * 2f, line * 7f, bh), NativeNpcDeckText.Get("aiDecks.retry", "Retry"), true, true, false))
            Defer(RetryLoad);
    }

    private static void DrawList(float px, float py, float pw, float ph, float line, float pad, bool canMutate, string hint)
    {
        float x = px + pad, w = pw - pad * 2f;
        float headerY = py + pad * .6f, headerH = line * 1.9f;
        if (repainting) Text(new Rect(x, headerY, w * .55f, headerH), NativeNpcDeckText.Get("aiDecks.title", "AI Opponent Decks"), title, Align.Left);
        float btnH = line * 1.4f, closeW = line * 5.4f, newW = line * 7.4f;
        float closeX = x + w - closeW, btnY = headerY + (headerH - btnH) / 2f;
        if (Button(new Rect(closeX, btnY, closeW, btnH), NativeNpcDeckText.Get("aiDecks.close", "Close"), true, false, false))
            Defer(() => Close("close button"));
        if (Button(new Rect(closeX - line * .45f - newW, btnY, newW, btnH), NativeNpcDeckText.Get("aiDecks.new", "New Deck"), canMutate, true, false))
            Defer(OpenNew);

        float y = headerY + headerH + line * .15f;
        List<NpcDeckFormat> tabs = AvailableTabs();
        float tabH = line * 1.4f, tabW = line * 7.2f, tx = x;
        foreach (NpcDeckFormat format in tabs)
        {
            bool active = format == tab;
            if (Button(new Rect(tx, y, tabW, tabH), NativeNpcDeckText.FormatName(format), true, active, false))
            {
                NpcDeckFormat target = format;
                Defer(() => SwitchTab(target));
            }
            tx += tabW + line * .35f;
        }
        y += tabH + line * .4f;

        float searchW = Mathf.Min(w * .48f, line * 21f);
        string search = deckSearch ?? "";
        string updated = TextInput(new Rect(x, y, searchW, line * 1.35f), search, NativeNpcDeckText.Get("aiDecks.search-decks", "Search decks"), false);
        if (!string.Equals(updated, search, StringComparison.Ordinal))
        {
            deckSearch = updated;
            RebuildFilter();
            listScroll = Vector2.zero;
            confirmDeleteId = null;
        }
        y += line * 1.35f + line * .4f;
        if (!string.IsNullOrEmpty(hint))
        {
            if (repainting) Text(new Rect(x, y, w, line * 1.25f), hint, messageWarning, Align.Left);
            y += line * 1.35f;
        }
        if (!string.IsNullOrEmpty(loadWarning))
        {
            if (repainting) Text(new Rect(x, y, w, line * 1.25f), loadWarning, messageError, Align.Left);
            y += line * 1.35f;
        }

        float bottom = py + ph - pad;
        float messageH = line * 1.5f;
        Rect left = new Rect(x, y, w * .35f, Mathf.Max(line * 5f, bottom - messageH - y));
        Rect right = new Rect(left.xMax + pad, y, w - left.width - pad, left.height);
        if (repainting)
        {
            GUI.DrawTexture(left, rowFill);
            GUI.DrawTexture(right, rowFill);
        }
        DrawDeckListPane(left, line);
        DrawDetailPane(right, line, canMutate);
        if (repainting && !string.IsNullOrEmpty(listMessage))
            Text(new Rect(x, bottom - messageH + line * .18f, w, line * 1.25f), listMessage, ToneStyle(listTone), Align.Left);
    }

    private static void DrawDeckListPane(Rect area, float line)
    {
        if (filtered == null) RebuildFilter();
        if (filtered.Count == 0)
        {
            if (repainting) Text(new Rect(area.x + line * .5f, area.y + line * .6f, area.width - line, line * 1.4f), NativeNpcDeckText.Get("aiDecks.no-decks", "No AI decks match."), body, Align.Left);
            return;
        }
        float rowH = line * 2.25f;
        float viewW = area.width - ScrollAllowance;
        float contentH = Mathf.Max(rowH, filtered.Count * rowH + line * .2f);
        Vector2 scroll = GUI.BeginScrollView(area, listScroll, new Rect(0, 0, viewW, contentH), false, false);
        try
        {
            for (int k = 0; k < filtered.Count; k++)
            {
                int index = filtered[k];
                DeckRow row = rows[index];
                float rowY = k * rowH;
                Rect rect = new Rect(0, rowY, viewW, rowH - line * .18f);
                if (repainting)
                {
                    GUI.DrawTexture(rect, index == selectedIndex ? rowSelected : rowFill);
                    Text(new Rect(rect.x + line * .5f, rect.y + line * .14f, rect.width - line, line * 1.08f), row.Name, body, Align.Left);
                    Text(new Rect(rect.x + line * .5f, rect.y + line * 1.06f, rect.width - line, line * .9f), row.Subtitle ?? "", small, Align.Left);
                }
                if (GUI.Button(rect, "", hidden))
                {
                    int target = index;
                    Defer(() => SelectRow(target));
                }
            }
        }
        finally { GUI.EndScrollView(); }
        listScroll = scroll;
    }

    private static void InfoLine(float x, ref float y, float w, float line, string labelKey, string fallback, string value)
    {
        if (repainting)
        {
            Text(new Rect(x, y, line * 6.2f, line * 1.25f), NativeNpcDeckText.Get(labelKey, fallback), small, Align.Left);
            Text(new Rect(x + line * 6.4f, y, w - line * 6.4f, line * 1.25f), value ?? "", body, Align.Left);
        }
        y += line * 1.3f;
    }

    private static void DrawDetailPane(Rect area, float line, bool canMutate)
    {
        float x = area.x + line * .5f, y = area.y + line * .4f, w = area.width - line;
        DeckRow row = SelectedRow();
        if (row == null)
        {
            if (repainting) Text(new Rect(x, y, w, line * 1.3f), NativeNpcDeckText.Get("aiDecks.select-deck", "Select a deck."), body, Align.Left);
            return;
        }
        if (repainting) Text(new Rect(x, y, w, line * 1.45f), row.Name, heading, Align.Left);
        y += line * 1.55f;
        InfoLine(x, ref y, w, line, "aiDecks.class", "Class", NativeNpcDeckText.ClassLabel(row.ClassName));
        InfoLine(x, ref y, w, line, "aiDecks.hero", "Hero", row.Hero);
        InfoLine(x, ref y, w, line, "aiDecks.mode", "Mode", NativeNpcDeckText.Mode(row.Admission));
        InfoLine(x, ref y, w, line, "aiDecks.style", "Style", NativeNpcDeckText.Style(row.Style));
        InfoLine(x, ref y, w, line, "aiDecks.weight", "Weight", row.Weight.ToString(CultureInfo.InvariantCulture));
        InfoLine(x, ref y, w, line, "aiDecks.status", "Status", NativeNpcDeckText.StatusLabel(row.Status));
        InfoLine(x, ref y, w, line, "aiDecks.cards", "Cards", row.CardTotal.ToString(CultureInfo.InvariantCulture) + "/" + row.DeckTarget.ToString(CultureInfo.InvariantCulture));
        y += line * .6f;
        float bw = line * 7f, bh = line * 1.45f, gap = line * .4f;
        bool confirming = confirmDeleteId == RowKey(row);
        if (confirming)
        {
            if (repainting) Text(new Rect(x, y, w, bh), NativeNpcDeckText.Get("aiDecks.delete-confirm", "Delete this deck?"), body, Align.Left);
            y += line * 1.65f;
            if (Button(new Rect(x, y, bw, bh), NativeNpcDeckText.Get("aiDecks.confirm", "Confirm"), canMutate, true, true))
            {
                DeckRow target = row;
                Defer(() => ConfirmDelete(target));
            }
            if (Button(new Rect(x + bw + gap, y, bw, bh), NativeNpcDeckText.Get("aiDecks.cancel", "Cancel"), true, false, false))
                Defer(() => { confirmDeleteId = null; });
            return;
        }
        if (row.IsCustom)
        {
            float bx = x;
            if (row.Entry != null)
            {
                if (Button(new Rect(bx, y, bw, bh), NativeNpcDeckText.Get("aiDecks.edit", "Edit"), canMutate, true, false))
                {
                    DeckRow target = row;
                    Defer(() => OpenEdit(target));
                }
                bx += bw + gap;
                if (Button(new Rect(bx, y, bw, bh), NativeNpcDeckText.Get("aiDecks.copy", "Copy"), canMutate, false, false))
                {
                    DeckRow target = row;
                    Defer(() => OpenCopy(target));
                }
                bx += bw + gap;
            }
            if (Button(new Rect(bx, y, bw, bh), NativeNpcDeckText.Get("aiDecks.delete", "Delete"), canMutate, false, true))
            {
                DeckRow target = row;
                Defer(() => AskDelete(target));
            }
        }
        else if (row.Deleted)
        {
            if (Button(new Rect(x, y, bw, bh), NativeNpcDeckText.Get("aiDecks.restore", "Restore"), canMutate, true, false))
            {
                DeckRow target = row;
                Defer(() => RestoreBuiltin(target));
            }
        }
        else
        {
            float bx = x;
            if (Button(new Rect(bx, y, bw, bh), NativeNpcDeckText.Get("aiDecks.edit", "Edit"), canMutate, true, false))
            {
                DeckRow target = row;
                Defer(() => OpenEdit(target));
            }
            bx += bw + gap;
            if (Button(new Rect(bx, y, bw, bh), NativeNpcDeckText.Get("aiDecks.copy", "Copy"), canMutate, false, false))
            {
                DeckRow target = row;
                Defer(() => OpenCopy(target));
            }
            bx += bw + gap;
            if (row.IsEdited)
            {
                if (Button(new Rect(bx, y, bw, bh), NativeNpcDeckText.Get("aiDecks.restore", "Restore"), canMutate, false, false))
                {
                    DeckRow target = row;
                    Defer(() => RestoreBuiltin(target));
                }
                bx += bw + gap;
            }
            if (Button(new Rect(bx, y, bw, bh), NativeNpcDeckText.Get("aiDecks.delete", "Delete"), canMutate, false, true))
            {
                DeckRow target = row;
                Defer(() => AskDelete(target));
            }
        }
    }

    private static void DrawNew(float px, float py, float pw, float ph, float line, float pad, bool canMutate, string hint)
    {
        NewState state = newState;
        if (state == null) { Defer(CancelEditor); return; }
        float x = px + pad, w = pw - pad * 2f;
        float headerY = py + pad * .6f, headerH = line * 1.9f;
        if (repainting) Text(new Rect(x, headerY, w * .55f, headerH), NativeNpcDeckText.Get("aiDecks.new-title", "New AI Deck"), title, Align.Left);
        float btnH = line * 1.4f, cancelW = line * 5.4f, createW = line * 6.4f;
        float btnY = headerY + (headerH - btnH) / 2f;
        if (Button(new Rect(x + w - cancelW, btnY, cancelW, btnH), NativeNpcDeckText.Get("aiDecks.cancel", "Cancel"), true, false, false))
            Defer(CancelEditor);
        if (Button(new Rect(x + w - cancelW - line * .45f - createW, btnY, createW, btnH), NativeNpcDeckText.Get("aiDecks.create", "Create"), canMutate, true, false))
            Defer(CommitNew);

        float y = headerY + headerH + line * .3f;
        if (!string.IsNullOrEmpty(hint))
        {
            if (repainting) Text(new Rect(x, y, w, line * 1.25f), hint, messageWarning, Align.Left);
            y += line * 1.4f;
        }
        HeroMap map = HeroMapFor(state.Format);
        float rowH = line * 1.9f, gap = line * .8f;
        float colW = (w - gap * 2f) / 3f;
        DrawClassControl(new Rect(x, y, colW, rowH), line, state, map);
        DrawHeroControl(new Rect(x + colW + gap, y, colW, rowH), line, state, map);
        DrawModeControl(new Rect(x + (colW + gap) * 2f, y, colW, rowH), line, state);
        y += rowH + line * .35f;
        float nameW = w * .42f, styleW = w * .3f, weightW = w - nameW - styleW - gap * 2f;
        DrawNameField(new Rect(x, y, nameW, rowH), line, state.Name, value => state.Name = value);
        DrawStyleControl(new Rect(x + nameW + gap, y, styleW, rowH), line, state.Style, ChangeNewStyle);
        DrawWeightField(new Rect(x + nameW + gap + styleW + gap, y, weightW, rowH), line, state.WeightText, value => { state.WeightText = value; int parsed; if (TryParseWeight(value, out parsed)) state.Weight = parsed; });
        y += rowH + line * .45f;
        if (repainting)
        {
            Text(new Rect(x, y, line * 5f, line * 1.3f), NativeNpcDeckText.Get("aiDecks.format", "Format"), small, Align.Left);
            Text(new Rect(x + line * 5.2f, y, w - line * 5.2f, line * 1.3f), NativeNpcDeckText.FormatName(state.Format), body, Align.Left);
        }
        y += line * 1.5f;
        DrawEditorMessage(x, y, w, line);
    }

    private static void DrawEdit(float px, float py, float pw, float ph, float line, float pad, bool canMutate, string hint)
    {
        EditState state = edit;
        if (state == null) { Defer(CancelEditor); return; }
        float x = px + pad, w = pw - pad * 2f;
        float headerY = py + pad * .6f, headerH = line * 1.9f;
        string titleText = state.IsNew
            ? NativeNpcDeckText.Get("aiDecks.new-title", "New AI Deck")
            : state.IsCopy ? NativeNpcDeckText.Get("aiDecks.copy-title", "Copy AI Deck")
            : NativeNpcDeckText.Get("aiDecks.edit-title", "Edit AI Deck");
        if (repainting) Text(new Rect(x, headerY, w * .55f, headerH), titleText, title, Align.Left);
        float btnH = line * 1.4f, cancelW = line * 5.4f, doneW = line * 6.2f;
        float btnY = headerY + (headerH - btnH) / 2f;
        if (Button(new Rect(x + w - cancelW, btnY, cancelW, btnH), NativeNpcDeckText.Get("aiDecks.cancel", "Cancel"), true, false, false))
            Defer(CancelEditor);
        if (Button(new Rect(x + w - cancelW - line * .45f - doneW, btnY, doneW, btnH), NativeNpcDeckText.Get("aiDecks.done", "Done"), canMutate, true, false))
            Defer(CommitEditor);

        float y = headerY + headerH + line * .3f;
        if (!string.IsNullOrEmpty(hint))
        {
            if (repainting) Text(new Rect(x, y, w, line * 1.25f), hint, messageWarning, Align.Left);
            y += line * 1.4f;
        }
        float rowH = line * 1.9f, gap = line * .8f;
        float nameW = w * .42f, styleW = w * .3f, weightW = w - nameW - styleW - gap * 2f;
        DrawNameField(new Rect(x, y, nameW, rowH), line, state.Name, value => state.Name = value);
        DrawStyleControl(new Rect(x + nameW + gap, y, styleW, rowH), line, state.Style, ChangeEditStyle);
        DrawWeightField(new Rect(x + nameW + gap + styleW + gap, y, weightW, rowH), line, state.WeightText, value => { state.WeightText = value; SetWeight(state, value); });
        y += rowH + line * .3f;
        if (repainting)
        {
            string summary = NativeNpcDeckText.Get("aiDecks.class", "Class") + ": " + NativeNpcDeckText.ClassLabel(state.ClassName)
                + "   ·   " + NativeNpcDeckText.Get("aiDecks.hero", "Hero") + ": " + state.Hero
                + "   ·   " + NativeNpcDeckText.Get("aiDecks.mode", "Mode") + ": " + NativeNpcDeckText.Mode(state.Admission)
                + "   ·   " + NativeNpcDeckText.Get("aiDecks.format", "Format") + ": " + NativeNpcDeckText.FormatName(state.Format);
            Text(new Rect(x, y, w, line * 1.3f), summary, small, Align.Left);
        }
        y += line * 1.5f;

        float bottom = py + ph - pad;
        float messageH = line * 1.55f;
        float panesBottom = bottom - messageH;
        float leftW = w * .5f;
        Rect left = new Rect(x, y, leftW, panesBottom - y);
        Rect right = new Rect(left.xMax + pad, y, w - leftW - pad, panesBottom - y);
        if (repainting)
        {
            GUI.DrawTexture(left, rowFill);
            GUI.DrawTexture(right, rowFill);
        }
        DrawCurrentDeckPane(left, line, state, canMutate);
        DrawPickerPane(right, line, state, canMutate);
        DrawEditorMessage(x, bottom - messageH + line * .15f, w, line, state);
    }

    private static void DrawEditorMessage(float x, float y, float w, float line) =>
        DrawEditorMessage(x, y, w, line, edit);

    private static void DrawEditorMessage(float x, float y, float w, float line, EditState state)
    {
        if (!repainting) return;
        if (!string.IsNullOrEmpty(editorMessage))
        {
            Text(new Rect(x, y, w, line * 1.3f), editorMessage, ToneStyle(editorTone), Align.Left);
            return;
        }
        if (state != null && !string.IsNullOrEmpty(state.Notice))
            Text(new Rect(x, y, w, line * 1.3f), state.Notice, messageWarning, Align.Left);
    }

    private static void DrawClassControl(Rect area, float line, NewState state, HeroMap map)
    {
        float labelW = line * 4.6f, navW = line * 1.7f, btnH = line * 1.35f;
        if (repainting) Text(new Rect(area.x, area.y, labelW, area.height), NativeNpcDeckText.Get("aiDecks.class", "Class"), small, Align.Left);
        float navY = area.y + (area.height - btnH) / 2f;
        if (Button(new Rect(area.x + labelW, navY, navW, btnH), "<", map.Classes.Count > 1, false, false)) Defer(() => ChangeNewClass(-1));
        float valueX = area.x + labelW + navW + line * .2f, valueW = area.width - labelW - navW * 2f - line * .4f;
        if (repainting) Text(new Rect(valueX, area.y, valueW, area.height), NativeNpcDeckText.ClassLabel(state.ClassName), body, Align.Center);
        if (Button(new Rect(valueX + valueW + line * .2f, navY, navW, btnH), ">", map.Classes.Count > 1, false, false)) Defer(() => ChangeNewClass(1));
    }

    private static void DrawHeroControl(Rect area, float line, NewState state, HeroMap map)
    {
        float labelW = line * 4.2f, navW = line * 1.7f, btnH = line * 1.35f;
        if (repainting) Text(new Rect(area.x, area.y, labelW, area.height), NativeNpcDeckText.Get("aiDecks.hero", "Hero"), small, Align.Left);
        List<HeroChoice> heroes;
        bool hasHeroes = map.ByClass.TryGetValue(state.ClassName ?? "", out heroes) && heroes.Count > 1;
        float navY = area.y + (area.height - btnH) / 2f;
        if (Button(new Rect(area.x + labelW, navY, navW, btnH), "<", hasHeroes && canMutateNow(), false, false)) Defer(() => ChangeNewHero(-1));
        float valueX = area.x + labelW + navW + line * .2f, valueW = area.width - labelW - navW * 2f - line * .4f;
        if (repainting) Text(new Rect(valueX, area.y, valueW, area.height), state.Hero ?? "", body, Align.Center);
        if (Button(new Rect(valueX + valueW + line * .2f, navY, navW, btnH), ">", hasHeroes && canMutateNow(), false, false)) Defer(() => ChangeNewHero(1));
    }

    private static bool canMutateNow()
    {
        // The drawing pass already computed the hint; hero cycling is harmless as long as the screen is not saving.
        return !Saving;
    }

    private static void DrawModeControl(Rect area, float line, NewState state)
    {
        float labelW = line * 3.8f, btnH = line * 1.35f;
        if (repainting) Text(new Rect(area.x, area.y, labelW, area.height), NativeNpcDeckText.Get("aiDecks.mode", "Mode"), small, Align.Left);
        float bx = area.x + labelW, available = area.width - labelW, bw = (available - line * .3f) / 2f;
        float navY = area.y + (area.height - btnH) / 2f;
        if (Button(new Rect(bx, navY, bw, btnH), NativeNpcDeckText.Get("aiDecks.mode.ranked", "Ranked"), true, state.Admission != "casual", false))
            Defer(() => { if (newState != null) { newState.Admission = "admitted"; editorMessage = null; editorTone = Tone.None; } });
        if (Button(new Rect(bx + bw + line * .3f, navY, bw, btnH), NativeNpcDeckText.Get("aiDecks.mode.casual", "Casual"), true, state.Admission == "casual", false))
            Defer(() => { if (newState != null) { newState.Admission = "casual"; editorMessage = null; editorTone = Tone.None; } });
    }

    private static void DrawNameField(Rect area, float line, string value, Action<string> set)
    {
        float labelW = line * 3.6f, fieldH = line * 1.35f;
        if (repainting) Text(new Rect(area.x, area.y, labelW, area.height), NativeNpcDeckText.Get("aiDecks.name", "Name"), small, Align.Left);
        Rect fieldRect = new Rect(area.x + labelW, area.y + (area.height - fieldH) / 2f, Mathf.Max(line * 4f, area.width - labelW), fieldH);
        bool invalid = string.IsNullOrWhiteSpace(value);
        string updated = TextInput(fieldRect, value ?? "", "", invalid);
        if (!string.Equals(updated, value, StringComparison.Ordinal)) { set(updated); editorMessage = null; editorTone = Tone.None; }
    }

    private static void DrawWeightField(Rect area, float line, string value, Action<string> set)
    {
        float labelW = line * 4.2f, fieldH = line * 1.35f;
        if (repainting) Text(new Rect(area.x, area.y, labelW, area.height), NativeNpcDeckText.Get("aiDecks.weight", "Weight"), small, Align.Left);
        int parsed;
        bool invalid = !TryParseWeight(value, out parsed);
        Rect fieldRect = new Rect(area.x + labelW, area.y + (area.height - fieldH) / 2f, Mathf.Max(line * 3.5f, Mathf.Min(area.width - labelW, line * 5.5f)), fieldH);
        string updated = TextInput(fieldRect, value ?? "", "", invalid);
        if (!string.Equals(updated, value, StringComparison.Ordinal)) { set(updated); editorMessage = null; editorTone = Tone.None; }
    }

    private static void DrawStyleControl(Rect area, float line, DeckArchetype style, Action<int> change)
    {
        float labelW = line * 4f, navW = line * 1.7f, btnH = line * 1.35f;
        if (repainting) Text(new Rect(area.x, area.y, labelW, area.height), NativeNpcDeckText.Get("aiDecks.style", "Style"), small, Align.Left);
        float navY = area.y + (area.height - btnH) / 2f;
        if (Button(new Rect(area.x + labelW, navY, navW, btnH), "<", true, false, false)) Defer(() => change(-1));
        float valueX = area.x + labelW + navW + line * .2f, valueW = area.width - labelW - navW * 2f - line * .4f;
        if (repainting) Text(new Rect(valueX, area.y, valueW, area.height), NativeNpcDeckText.Style(style), body, Align.Center);
        if (Button(new Rect(valueX + valueW + line * .2f, navY, navW, btnH), ">", true, false, false)) Defer(() => change(1));
    }

    private static void DrawCurrentDeckPane(Rect area, float line, EditState state, bool canMutate)
    {
        float padX = line * .35f, padY = line * .3f;
        bool countOk = state.TotalCards == state.TargetSize;
        string countText = NativeNpcDeckText.Format("aiDecks.card-count", "Cards {0}/{1}", state.TotalCards, state.TargetSize);
        if (repainting) Text(new Rect(area.x + padX, area.y + padY, area.width - padX * 2f, line * 1.35f), countText, countOk ? heading : headingWarning, Align.Left);
        float listTop = area.y + padY + line * 1.5f;
        Rect listArea = new Rect(area.x + padX, listTop, area.width - padX * 2f, Mathf.Max(line * 2f, area.yMax - padY - listTop));
        if (state.Cards == null || state.Cards.Count == 0)
        {
            if (repainting) Text(new Rect(listArea.x, listArea.y + line * .3f, listArea.width, line * 1.3f), NativeNpcDeckText.Get("aiDecks.no-cards", "No cards in this deck yet."), small, Align.Left);
            return;
        }
        float rowH = line * 1.55f;
        float viewW = listArea.width - ScrollAllowance;
        float contentH = Mathf.Max(rowH, state.Cards.Count * rowH + line * .15f);
        Vector2 scroll = GUI.BeginScrollView(listArea, state.CardScroll, new Rect(0, 0, viewW, contentH), false, false);
        try
        {
            float costW = line * 1.5f, btnW = line * 1.55f, countW = line * 2.1f, btnH = line * 1.15f;
            for (int i = 0; i < state.Cards.Count; i++)
            {
                EditCard card = state.Cards[i];
                float rowY = i * rowH;
                Rect rect = new Rect(0, rowY, viewW, rowH - line * .12f);
                if (repainting)
                {
                    GUI.DrawTexture(rect, rowFill);
                    Text(new Rect(rect.x + line * .25f, rect.y, costW, rect.height), card.Cost.ToString(CultureInfo.InvariantCulture), body, Align.Center);
                }
                float plusX = viewW - btnW - line * .15f, minusX = plusX - btnW - line * .2f, countX = minusX - countW;
                float nameX = costW + line * .35f, nameW = Mathf.Max(line * 3f, countX - nameX - line * .2f);
                if (repainting) Text(new Rect(rect.x + nameX, rect.y, nameW, rect.height), card.Name ?? card.Id, body, Align.Left);
                int max = MaxCopies(card);
                if (repainting) Text(new Rect(rect.x + countX, rect.y, countW, rect.height), card.Count.ToString(CultureInfo.InvariantCulture) + "/" + max.ToString(CultureInfo.InvariantCulture), small, Align.Center);
                float btnY = rect.y + (rect.height - btnH) / 2f;
                if (Button(new Rect(rect.x + minusX, btnY, btnW, btnH), "-", canMutate, false, false))
                {
                    int target = i;
                    Defer(() => ChangeCardCount(state, target, -1));
                }
                if (Button(new Rect(rect.x + plusX, btnY, btnW, btnH), "+", canMutate && card.Count < max, false, false))
                {
                    int target = i;
                    Defer(() => ChangeCardCount(state, target, 1));
                }
            }
        }
        finally { GUI.EndScrollView(); }
        state.CardScroll = scroll;
    }

    private static void DrawPickerPane(Rect area, float line, EditState state, bool canMutate)
    {
        float padX = line * .35f, padY = line * .3f;
        if (repainting) Text(new Rect(area.x + padX, area.y + padY, area.width - padX * 2f, line * 1.35f), NativeNpcDeckText.Get("aiDecks.add-cards", "Add cards"), heading, Align.Left);
        float searchY = area.y + padY + line * 1.5f;
        Rect searchRect = new Rect(area.x + padX, searchY, area.width - padX * 2f, line * 1.35f);
        string search = state.PickerSearch ?? "";
        string updated = TextInput(searchRect, search, NativeNpcDeckText.Get("aiDecks.search-cards", "Search cards"), false);
        if (!string.Equals(updated, search, StringComparison.Ordinal)) { state.PickerSearch = updated; editorMessage = null; editorTone = Tone.None; }
        EnsurePicker(state);
        int pages = PickerPageCount(state);
        float pageY = searchY + line * 1.35f + line * .3f;
        float navW = line * 4.8f, navH = line * 1.3f;
        if (Button(new Rect(area.x + padX, pageY, navW, navH), NativeNpcDeckText.Get("aiDecks.prev", "Prev"), state.PickerPage > 0, false, false))
            Defer(() => { if (edit != null) { edit.PickerPage = Mathf.Max(0, edit.PickerPage - 1); edit.PickerScroll = Vector2.zero; } });
        if (Button(new Rect(area.xMax - padX - navW, pageY, navW, navH), NativeNpcDeckText.Get("aiDecks.next", "Next"), state.PickerPage < pages - 1, false, false))
            Defer(() => { if (edit != null) { edit.PickerPage = Mathf.Min(PickerPageCount(edit) - 1, edit.PickerPage + 1); edit.PickerScroll = Vector2.zero; } });
        if (repainting)
        {
            string pageText = NativeNpcDeckText.Format("aiDecks.page", "Page {0} of {1}", state.PickerPage + 1, pages);
            Text(new Rect(area.x + padX + navW + line * .3f, pageY, area.width - padX * 2f - navW * 2f - line * .6f, navH), pageText, small, Align.Center);
        }
        float listTop = pageY + navH + line * .3f;
        Rect listArea = new Rect(area.x + padX, listTop, area.width - padX * 2f, Mathf.Max(line * 2f, area.yMax - padY - listTop));
        List<CardChoice> results = state.PickerResults;
        int start = state.PickerPage * PickerPageSize;
        if (results == null || results.Count == 0 || start >= results.Count)
        {
            if (repainting) Text(new Rect(listArea.x, listArea.y + line * .3f, listArea.width, line * 1.3f), NativeNpcDeckText.Get("aiDecks.no-cards-match", "No cards match."), small, Align.Left);
            return;
        }
        int end = Mathf.Min(results.Count, start + PickerPageSize);
        float rowH = line * 1.7f;
        float viewW = listArea.width - ScrollAllowance;
        float contentH = Mathf.Max(rowH, (end - start) * rowH + line * .15f);
        Vector2 scroll = GUI.BeginScrollView(listArea, state.PickerScroll, new Rect(0, 0, viewW, contentH), false, false);
        try
        {
            float costW = line * 1.4f, addW = line * 3.8f, countW = line * 2.1f, btnH = line * 1.25f;
            for (int k = start; k < end; k++)
            {
                CardChoice card = results[k];
                float rowY = (k - start) * rowH;
                Rect rect = new Rect(0, rowY, viewW, rowH - line * .12f);
                EditCard current = FindCard(state, card.Id);
                int count = current != null ? current.Count : 0;
                int max = MaxCopies(card);
                if (repainting)
                {
                    GUI.DrawTexture(rect, rowFill);
                    Text(new Rect(rect.x + line * .25f, rect.y, costW, rect.height), card.Cost.ToString(CultureInfo.InvariantCulture), body, Align.Center);
                }
                float addX = viewW - addW - line * .15f, countX = addX - countW;
                float nameX = costW + line * .3f, nameW = Mathf.Max(line * 3f, (countX - nameX) * .56f);
                float idX = nameX + nameW + line * .2f, idW = Mathf.Max(line * 2f, countX - idX - line * .2f);
                if (repainting)
                {
                    Text(new Rect(rect.x + nameX, rect.y, nameW, rect.height), card.Name ?? card.Id, body, Align.Left);
                    Text(new Rect(rect.x + idX, rect.y, idW, rect.height), card.Id, small, Align.Left);
                    Text(new Rect(rect.x + countX, rect.y, countW, rect.height), count.ToString(CultureInfo.InvariantCulture) + "/" + max.ToString(CultureInfo.InvariantCulture), small, Align.Center);
                }
                float btnY = rect.y + (rect.height - btnH) / 2f;
                if (Button(new Rect(rect.x + addX, btnY, addW, btnH), NativeNpcDeckText.Get("aiDecks.add", "Add"), canMutate && count < max, false, false))
                {
                    CardChoice target = card;
                    Defer(() => AddCard(state, target));
                }
            }
        }
        finally { GUI.EndScrollView(); }
        state.PickerScroll = scroll;
    }

    private static GUIStyle ToneStyle(Tone tone)
    {
        switch (tone)
        {
            case Tone.Error: return messageError;
            case Tone.Warning: return messageWarning;
            default: return messageSuccess;
        }
    }

    private static string TextInput(Rect area, string value, string placeholder, bool invalid)
    {
        if (repainting)
        {
            GUI.DrawTexture(area, invalid ? errorFill : disabledFill);
            Outline(area, Mathf.Max(1f, styleLine * .07f));
            if (string.IsNullOrEmpty(value) && !string.IsNullOrEmpty(placeholder))
                Text(new Rect(area.x + styleLine * .45f, area.y, area.width - styleLine * .9f, area.height), placeholder, small, Align.Left);
        }
        return GUI.TextField(area, value ?? "");
    }

    private static bool Button(Rect area, string text, bool enabled, bool highlighted, bool danger)
    {
        if (repainting)
        {
            GUI.DrawTexture(area, !enabled ? disabledFill : highlighted ? accent : danger ? errorFill : rowSelected);
            Outline(area, Mathf.Max(1f, styleLine * .07f));
            Text(area, text, enabled ? button : buttonDisabled, Align.Center);
        }
        if (!enabled) return false;
        return GUI.Button(area, "", hidden);
    }

    private static void Outline(Rect area, float thick)
    {
        GUI.DrawTexture(new Rect(area.x, area.y, area.width, thick), border);
        GUI.DrawTexture(new Rect(area.x, area.yMax - thick, area.width, thick), border);
        GUI.DrawTexture(new Rect(area.x, area.y, thick, area.height), border);
        GUI.DrawTexture(new Rect(area.xMax - thick, area.y, thick, area.height), border);
    }
}
