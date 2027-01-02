using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;

// Plugin-only (not linked into tests/harness). Loads data/npc/*.json from embedded resources with the strict
// Unity-Mono-safe EmbeddedJson parser and installs NpcWorldRuntime. Called once from ClientBridge.Initialize (seam S11).
internal static class NpcWorldBoot
{
    private static Action<string> worldLog;
    private static string appliedBookXml;
    private sealed class PreparedSave
    {
        internal string Xml;
        internal NpcDeckEffectiveCatalogs Effective;
        internal NpcWorld StandardWorld;
        internal ArenaDeckCatalog Arena;
    }
    private static readonly object preparedGate = new object();
    private static PreparedSave preparedSave;

    internal static string Read(string resourceName)
    {
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException("Missing embedded resource: " + resourceName))
        using (var reader = new StreamReader(stream))
            return reader.ReadToEnd();
    }

    internal static NpcWorldCatalogs LoadCatalogs() => LoadCatalogs(null, null);

    // casual: its decks join the ranked library (admission "casual": never generated, matched or inferred on the ladder).
    // arena (#6): its drafted decks join the library too (admission "arena": likewise never served by the ladder or Casual).
    internal static NpcWorldCatalogs LoadCatalogs(CasualDeckCatalog casual, ArenaDeckCatalog arena)
        => BuildCatalogs(NpcDeckLibrary.Parse(Read(NpcDeckLibrary.ResourceName)), casual, arena);

    private static NpcWorldCatalogs BuildCatalogs(NpcDeckLibrary ranked, CasualDeckCatalog casual, ArenaDeckCatalog arena)
    {
        NpcWorldJson.Parser = EmbeddedJson.Parse;
        var withCasual = casual == null ? ranked : casual.MergeInto(ranked);
        return new NpcWorldCatalogs(arena == null ? withCasual : arena.MergeInto(withCasual),
            SkillCatalog.Parse(Read(SkillCatalog.ResourceName)), PersonalityCatalog.Parse(Read(PersonalityCatalog.ResourceName)),
            NpcNotables.Parse(Read(NpcNotables.ResourceName)), NpcNameTables.Parse(Read(NpcNameTables.ResourceName)),
            NpcCosmeticPool.Parse(Read(NpcCosmeticPool.ResourceName)));
    }

    internal static NpcDeckBaseCatalogs LoadBaseCatalogs()
    {
        NpcWorldJson.Parser = EmbeddedJson.Parse;
        return new NpcDeckBaseCatalogs(
            NpcDeckLibrary.Parse(Read(NpcDeckLibrary.ResourceName)),
            CasualDeckCatalog.Parse(Read(CasualDeckCatalog.ResourceName)),
            NpcDeckLibrary.Parse(Read("SoloStone.Npc.wild-decks-v1.json")),
            NpcDeckLibrary.Parse(Read("SoloStone.Npc.classic-decks-v1.json")));
    }

    private static NpcDeckEffectiveCatalogs ApplyBook(NpcDeckBaseCatalogs baselines, string xml, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(xml)) return NpcDeckOverlay.Apply(baselines, new NpcDeckBook());
        NpcDeckBook book = NpcDeckBook.Parse(xml, out string parseError);
        if (book == null)
        {
            log?.Invoke("npc-decks ignored: " + parseError);
            return NpcDeckOverlay.Apply(baselines, new NpcDeckBook());
        }
        var effective = NpcDeckOverlay.Apply(baselines, book);
        foreach (NpcDeckEditIssue issue in effective.Issues) log?.Invoke("npc-decks ignored: " + issue);
        return effective;
    }

    private static bool StandardClassesPreserved(NpcDeckBaseCatalogs baselines, NpcDeckLibrary effective, out string detail)
    {
        detail = string.Join(", ", NpcDeckWorldRules.MissingStandardClasses(baselines, effective));
        return detail.Length == 0;
    }

    // Seam S11 startup entry (ClientBridge.Initialize, before a save is chosen so the first Legend field is stable).
    // Points every world diagnostics sink at the plugin log (rate limited), then generates and installs the world with its
    // client seams. The save-bound book is applied once by OnProfileSelected; a failed boot logs once and leaves every hook
    // null, so ladder play keeps today's opponents (LocalDecks.NextOpponent).
    internal static bool TryInstall(Action<string> log)
    {
        var limited = NpcWorldRuntime.RateLimited(log);
        worldLog = log;
        NpcCatalog.ProfileHookFailed = error => limited?.Invoke("NpcCatalog.ForDeck hook failed: " + error.GetType().Name + ": " + error.Message);
        NpcPopulationRules.Log = limited;
        DeckPlans.SeamLog = limited;
#if ENGINE_SOURCE
        FairBotState.HistoryLimitLog = limited;
#endif
        LocalDecks.ExternalDecksLog = limited;
        NpcDeckBaseCatalogs baselines = null;
        try { baselines = LoadBaseCatalogs(); }
        catch (Exception failure) { limited?.Invoke("npc-world catalog unavailable: " + failure.Message); }
        if (baselines == null) return false;
        ArenaDeckCatalog arena = null;
        try { NpcWorldJson.Parser = EmbeddedJson.Parse; arena = ArenaDeckCatalog.Parse(Read(ArenaDeckCatalog.ResourceName)); }
        catch (Exception failure) { limited?.Invoke("npc-world arena catalog unavailable: " + failure.Message); }

        string profileBook = LocalLadder.Profile?.NpcDeckBookXml;
        PreparedSave cached = null;
        lock (preparedGate)
        {
            if (preparedSave != null && preparedSave.Xml == profileBook) { cached = preparedSave; preparedSave = null; }
        }
        // The prepared world already contains this exact arena catalog. Reinstalling a different instance would make
        // InstallArena's reference check drop every arena deck.
        if (cached != null) arena = cached.Arena;
        NpcDeckEffectiveCatalogs effective = cached != null ? cached.Effective : ApplyBook(baselines, profileBook, limited);
        if (!StandardClassesPreserved(baselines, effective.StandardRanked, out string missing))
        {
            limited?.Invoke("npc-decks ignored: standard would lose classes " + missing);
            cached = null;
            effective = ApplyBook(baselines, null, limited);
        }
        bool installed = InstallStandard(effective, arena, limited, cached?.StandardWorld);
        if (!installed && !string.IsNullOrWhiteSpace(profileBook))
        {
            limited?.Invoke("npc-decks not applied: the edited world did not build; using the built-in catalogs");
            effective = ApplyBook(baselines, null, limited);
            installed = InstallStandard(effective, arena, limited, null);
        }
        if (!installed) return false;
        appliedBookXml = profileBook;
        InstallClassicFor(effective.Classic, baselines.Classic, !string.IsNullOrWhiteSpace(profileBook), limited);
        InstallWildFor(effective.Wild, baselines.Wild, !string.IsNullOrWhiteSpace(profileBook), limited);
        return installed;
    }

    private static bool InstallStandard(NpcDeckEffectiveCatalogs effective, ArenaDeckCatalog arena, Action<string> log, NpcWorld prepared)
    {
        try
        {
            NpcWorld world = prepared ?? NpcWorld.Generate(BuildCatalogs(effective.StandardRanked, effective.StandardCasual, arena));
            return NpcWorldRuntime.TryInstallClient(() => world, PendingNpcForDeck, log, effective.StandardCasual, arena);
        }
        catch (Exception failure) when (!(failure is OutOfMemoryException))
        {
            log?.Invoke("npc-decks standard world failed: " + failure.Message);
            return false;
        }
    }

    private static void InstallWildFor(NpcDeckLibrary library, NpcDeckLibrary baseline, bool editedBook, Action<string> log)
    {
        if (!LocalDecks.WildEnabled) return;
        try { NpcWorldRuntime.InstallWild(library); }
        catch (Exception failure) when (!(failure is OutOfMemoryException))
        {
            log?.Invoke("npc-world Wild catalog unavailable: " + failure.Message);
            if (!editedBook) return;
            try { NpcWorldRuntime.InstallWild(baseline); }
            catch (Exception fallback) when (!(fallback is OutOfMemoryException))
            { log?.Invoke("npc-world Wild fallback unavailable: " + fallback.Message); }
        }
    }

    private static void InstallClassicFor(NpcDeckLibrary library, NpcDeckLibrary baseline, bool editedBook, Action<string> log)
    {
        if (!(ClassicCompatibility.Enabled && LocalDecks.ClassicStarters.Count != 0)) return;
        try { InstallClassic(log, library); }
        catch (Exception failure) when (!(failure is OutOfMemoryException))
        {
            log?.Invoke("npc-world Classic catalog unavailable: " + failure.Message);
            if (!editedBook) return;
            try { InstallClassic(log, baseline); }
            catch (Exception fallback) when (!(fallback is OutOfMemoryException))
            { log?.Invoke("npc-world Classic fallback unavailable: " + fallback.Message); }
        }
    }

    private static void InstallClassic(Action<string> log, NpcDeckLibrary library)
    {
        // Classic Arena drafts (npc-arena-classic-*) join the Classic library; a catalog that cannot be read only costs
        // Classic Arena opponents, never the Classic ladder.
        ArenaDeckCatalog arenaClassic = null;
        try { NpcWorldJson.Parser = EmbeddedJson.Parse; arenaClassic = ArenaDeckCatalog.Parse(Read(ArenaDeckCatalog.ClassicResourceName)); }
        catch (Exception failure) when (!(failure is OutOfMemoryException)) {
            log?.Invoke("npc-world Classic arena catalog unavailable: " + failure.Message);
        }
        try { NpcWorldRuntime.InstallClassic(WithClassicRecipes(library), arenaClassic); return; }
        catch (Exception failure) when (!(failure is OutOfMemoryException)) {
            log?.Invoke("npc-world Classic recipe adaptation unavailable: " + failure.Message);
        }
        NpcWorldRuntime.InstallClassic(library, arenaClassic);
    }

    // Called after a save binds. The world may have been installed before the save existed (base catalogs only), so
    // apply the save's book once here; a later try install will read the same book and reach the same state.
    internal static void OnProfileSelected(LocalProfile profile)
    {
        try
        {
            if (profile == null || !NpcWorldRuntime.Installed || NpcWorldRuntime.Active != null || profile.Pending != null) return;
            if (profile.NpcDeckBookXml == appliedBookXml) return;
            TryInstall(worldLog);
            LocalLadder.ForgetRematchOffer();
        }
        catch (Exception failure) when (!(failure is OutOfMemoryException))
        {
            worldLog?.Invoke("npc-decks profile apply failed: " + failure.Message);
        }
    }

    // Runtime apply after a book save. The manager validates first and refuses while a match is active/pending.
    internal static bool ReloadCurrentProfile(Action<string> log)
    {
        if (LocalLadder.Profile == null || LocalLadder.Profile.Pending != null || NpcWorldRuntime.Active != null) return false;
        bool installed = TryInstall(log);
        if (installed) LocalLadder.ForgetRematchOffer();
        return installed;
    }

    // Worker-safe check used by the editor before it commits a book. It builds the standard world once and applies the
    // same wild/classic structural checks installation uses, so a save never introduces a world that cannot install.
    internal static bool ValidateBookForSave(NpcDeckBook book, out string detail, out NpcDeckEffectiveCatalogs effective)
    {
        detail = "";
        effective = null;
        try
        {
            NpcDeckBaseCatalogs baselines = LoadBaseCatalogs();
            effective = NpcDeckOverlay.Apply(baselines, book ?? new NpcDeckBook());
            if (effective.Issues.Count != 0) { detail = effective.Issues[0].ToString(); return false; }
            if (!StandardClassesPreserved(baselines, effective.StandardRanked, out string missing))
            { detail = "standard would lose classes " + missing; return false; }
            bool wildEdited = book != null && book.Changes.Any(change => change != null && change.Format == NpcDeckFormats.Wild);
            bool classicEdited = book != null && book.Changes.Any(change => change != null && change.Format == NpcDeckFormats.Classic);
            if (wildEdited && !LocalDecks.WildEnabled) { detail = "Wild is unavailable on this client."; return false; }
            if (classicEdited && !(ClassicCompatibility.Enabled && LocalDecks.ClassicStarters.Count != 0))
            { detail = "Classic is unavailable on this client."; return false; }
            if (LocalDecks.WildEnabled) NpcWorldRuntime.ValidateWildLibrary(effective.Wild);
            if (ClassicCompatibility.Enabled && LocalDecks.ClassicStarters.Count != 0) NpcWorldRuntime.ValidateClassicLibrary(effective.Classic);
            ArenaDeckCatalog arena = null;
            try { NpcWorldJson.Parser = EmbeddedJson.Parse; arena = ArenaDeckCatalog.Parse(Read(ArenaDeckCatalog.ResourceName)); }
            catch (Exception failure) when (!(failure is OutOfMemoryException)) { /* Standard world validation still runs without Arena decks. */ }
            NpcWorld prepared = NpcWorld.Generate(BuildCatalogs(effective.StandardRanked, effective.StandardCasual, arena));
            string key = book == null ? null : NpcDeckBook.Serialize(book);
            if (key != null)
                lock (preparedGate) preparedSave = new PreparedSave {
                    Xml = key, Effective = effective, StandardWorld = prepared, Arena = arena
                };
            return true;
        }
        catch (Exception failure) when (!(failure is OutOfMemoryException))
        {
            detail = failure.Message;
            return false;
        }
    }

    private static NpcDeckLibrary WithClassicRecipes(NpcDeckLibrary library)
    {
        var adapted = library.Decks.Where(d => d.Id == "npc-classic-beast-tracker" || d.Id == "npc-classic-apprentice-burn"
            || d.Id == "npc-classic-recruit-captain").Select(budget => {
                var templates = NativeClassicRecipes.ForClass((TAG_CLASS)LocalDecks.HeroClass(budget.Hero));
                // Pick the closest native theme to the budget list; stable template IDs break ties in every language.
                var ids = new HashSet<string>(budget.Cards.Select(c => c.Id));
                var template = templates.OrderByDescending(t => t.m_cardIds.Where(p => ids.Contains(p.Key)).Sum(p => p.Value))
                    .ThenBy(t => t.m_deckTemplateId).FirstOrDefault();
                if (template == null) return null;
                return NpcDeckLibrary.BudgetRecipe(budget, template.m_cardIds.OrderBy(p => p.Key, StringComparer.Ordinal)
                    .SelectMany(p => Enumerable.Repeat(p.Key, p.Value)));
            });
        return new NpcDeckLibrary(library.Schema, library.LibraryVersion, library.ActiveMeta, library.Decks.Concat(adapted.Where(d => d != null)));
    }

    // The saved, unsettled match's NPC when it plays this deck (pins and names the deck while NpcWorldRuntime.Active is
    // unset). Normal builds settle an interrupted pending match as Abandoned at profile open, before this boot runs.
    private static string PendingNpcForDeck(string deckId)
    {
        var pending = LocalLadder.Profile?.Pending;
        return pending != null && pending.NpcId != null && (pending.NpcDeckId ?? pending.Opponent) == deckId ? pending.NpcId : null;
    }
}
