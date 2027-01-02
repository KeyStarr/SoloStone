using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using EngineCard = SabberStoneCore.Model.Card;

// Player-authored overrides for the constructed NPC deck catalogs. The embedded catalogs stay immutable: this book is
// applied on top of them at startup and before a runtime rebuild.
public enum NpcDeckFormat { Standard, Wild, Classic }

public static class NpcDeckFormats
{
    public const string Standard = "Standard";
    public const string Wild = "Wild";
    public const string Classic = "Classic";

    public static bool TryParse(string text, out NpcDeckFormat format)
    {
        if (text == Standard) { format = NpcDeckFormat.Standard; return true; }
        if (text == Wild) { format = NpcDeckFormat.Wild; return true; }
        if (text == Classic) { format = NpcDeckFormat.Classic; return true; }
        format = NpcDeckFormat.Standard;
        return false;
    }

    public static string Name(NpcDeckFormat format) =>
        format == NpcDeckFormat.Wild ? Wild : format == NpcDeckFormat.Classic ? Classic : Standard;

    public static NpcDeckFormat FormatOf(string deckId) =>
        deckId != null && deckId.StartsWith("npc-classic-", StringComparison.Ordinal) ? NpcDeckFormat.Classic
        : deckId != null && deckId.StartsWith("npc-wild-", StringComparison.Ordinal) ? NpcDeckFormat.Wild
        : NpcDeckFormat.Standard;

    public static bool IsCustomId(string id)
    {
        return id != null && (id.StartsWith("npc-user-", StringComparison.Ordinal)
            || id.StartsWith("npc-wild-user-", StringComparison.Ordinal)
            || id.StartsWith("npc-classic-user-", StringComparison.Ordinal));
    }

    public static string NewCustomId(NpcDeckFormat format)
    {
        // A GUID-derived suffix never collides with an embedded id and is never reused.
        string suffix = Guid.NewGuid().ToString("N").Substring(0, 16);
        return format == NpcDeckFormat.Wild ? "npc-wild-user-" + suffix
            : format == NpcDeckFormat.Classic ? "npc-classic-user-" + suffix
            : "npc-user-" + suffix;
    }
}

public static class NpcDeckEditKinds
{
    public const string Edit = "edit";
    public const string Delete = "delete";
    public const string Custom = "custom";
}

public sealed class NpcDeckCardRow
{
    public string Id;
    public int Count;

    public NpcDeckCardRow() { }
    public NpcDeckCardRow(string id, int count) { Id = id; Count = count; }
}

public sealed class NpcDeckSideboardRow
{
    public string Owner;
    [XmlArray("Cards"), XmlArrayItem("Card")]
    public List<NpcDeckCardRow> Cards = new List<NpcDeckCardRow>();

    public bool ShouldSerializeCards() => Cards != null;
}

public sealed class NpcDeckTagRow
{
    public string Archetype;
    public int PowerTier;
    public int PilotDifficulty;
    public int Annoyance;
    public int Fun;
    public string MinBand;
    public string MaxBand;

    public static NpcDeckTagRow Defaults() => new NpcDeckTagRow {
        Archetype = DeckArchetype.Midrange.ToString(), PowerTier = 3, PilotDifficulty = 3, Annoyance = 1, Fun = 3,
        MinBand = LadderBand.Bronze.ToString(), MaxBand = LadderBand.Legend.ToString()
    };

    public static NpcDeckTagRow From(NpcDeckTags tags) => new NpcDeckTagRow {
        Archetype = tags.Archetype.ToString(), PowerTier = tags.PowerTier, PilotDifficulty = tags.PilotDifficulty,
        Annoyance = tags.Annoyance, Fun = tags.Fun, MinBand = tags.MinBand.ToString(), MaxBand = tags.MaxBand.ToString()
    };

    public NpcDeckTagRow Copy() => new NpcDeckTagRow {
        Archetype = Archetype, PowerTier = PowerTier, PilotDifficulty = PilotDifficulty, Annoyance = Annoyance, Fun = Fun,
        MinBand = MinBand, MaxBand = MaxBand
    };
}

public sealed class NpcDeckChange
{
    public string Id;
    public string Format;
    public string Kind;
    public string Name;
    public string ClassName;
    public string Hero;
    public string Admission;
    public string Archetype;
    public int? MatchWeight;
    public NpcDeckTagRow Tags;
    [XmlArray("Cards"), XmlArrayItem("Card")]
    public List<NpcDeckCardRow> Cards;
    [XmlArray("Sideboards"), XmlArrayItem("Sideboard")]
    public List<NpcDeckSideboardRow> Sideboards;

    public bool ShouldSerializeName() => Name != null;
    public bool ShouldSerializeClassName() => ClassName != null;
    public bool ShouldSerializeHero() => Hero != null;
    public bool ShouldSerializeAdmission() => Admission != null;
    public bool ShouldSerializeArchetype() => Archetype != null;
    public bool ShouldSerializeMatchWeight() => MatchWeight.HasValue;
    public bool ShouldSerializeTags() => Tags != null;
    public bool ShouldSerializeCards() => Cards != null;
    public bool ShouldSerializeSideboards() => Sideboards != null;

    public NpcDeckChange Copy()
    {
        return new NpcDeckChange {
            Id = Id, Format = Format, Kind = Kind, Name = Name, ClassName = ClassName, Hero = Hero, Admission = Admission,
            Archetype = Archetype, MatchWeight = MatchWeight, Tags = Tags?.Copy(),
            Cards = Cards?.Select(row => new NpcDeckCardRow(row.Id, row.Count)).ToList(),
            Sideboards = Sideboards?.Select(board => new NpcDeckSideboardRow {
                Owner = board.Owner, Cards = board.Cards?.Select(row => new NpcDeckCardRow(row.Id, row.Count)).ToList()
            }).ToList()
        };
    }
}

[XmlRoot("NpcDeckBook")]
public sealed class NpcDeckBook
{
    public const int CurrentVersion = 1;
    public const int MaximumCustom = 200;

    public int Version = CurrentVersion;
    [XmlArray("Changes"), XmlArrayItem("Change")]
    public List<NpcDeckChange> Changes = new List<NpcDeckChange>();

    public bool ShouldSerializeChanges() => Changes != null && Changes.Count != 0;

    public NpcDeckChange Find(NpcDeckFormat format, string id)
    {
        string name = NpcDeckFormats.Name(format);
        return Changes.FirstOrDefault(change => change != null && change.Format == name && change.Id == id);
    }

    public NpcDeckChange FindAny(string id) => Changes.FirstOrDefault(change => change != null && change.Id == id);

    public bool Remove(NpcDeckFormat format, string id)
    {
        string name = NpcDeckFormats.Name(format);
        return Changes.RemoveAll(change => change != null && change.Format == name && change.Id == id) != 0;
    }

    public void Upsert(NpcDeckChange change)
    {
        if (change == null) throw new ArgumentNullException(nameof(change));
        Remove(format: ParseFormatOrThrow(change.Format), id: change.Id);
        Changes.Add(change);
    }

    public int CustomCount => (Changes ?? new List<NpcDeckChange>())
        .Count(change => change != null && change.Kind == NpcDeckEditKinds.Custom);

    public NpcDeckBook Copy() => new NpcDeckBook {
        Version = Version, Changes = Changes == null ? new List<NpcDeckChange>() : Changes.Select(change => change?.Copy()).ToList()
    };

    private static NpcDeckFormat ParseFormatOrThrow(string format)
    {
        NpcDeckFormat parsed;
        if (!NpcDeckFormats.TryParse(format, out parsed)) throw new InvalidOperationException("Unknown NPC deck format: " + format);
        return parsed;
    }

    public static string Serialize(NpcDeckBook book)
    {
        if (book == null) throw new ArgumentNullException(nameof(book));
        var serializer = new XmlSerializer(typeof(NpcDeckBook));
        using (var text = new StringWriter())
        {
            serializer.Serialize(text, book);
            return text.ToString();
        }
    }

    public static NpcDeckBook Parse(string xml, out string error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(xml)) return new NpcDeckBook();
        try
        {
            if (xml.Length > 1000000) throw new InvalidDataException("The AI deck book is too large.");
            var serializer = new XmlSerializer(typeof(NpcDeckBook));
            var settings = new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1000000
            };
            using (var text = new StringReader(xml))
            using (var reader = XmlReader.Create(text, settings))
            {
                var book = serializer.Deserialize(reader) as NpcDeckBook;
                if (book == null) throw new InvalidDataException("The AI deck book is empty.");
                if (book.Version != CurrentVersion)
                    throw new InvalidDataException("Unsupported AI deck book version " + book.Version + ".");
                if (book.Changes == null) book.Changes = new List<NpcDeckChange>();
                return book;
            }
        }
        catch (Exception failure) when (!(failure is OutOfMemoryException))
        {
            error = failure.Message;
            return null;
        }
    }
}

public sealed class NpcDeckEditIssue
{
    public string ChangeId { get; }
    public string Code { get; }
    public string Detail { get; }

    public NpcDeckEditIssue(string changeId, string code, string detail = null)
    {
        ChangeId = changeId ?? "";
        Code = code ?? "";
        Detail = detail ?? "";
    }

    public override string ToString() => (ChangeId.Length == 0 ? "" : ChangeId + ": ") + Code
        + (Detail.Length == 0 ? "" : " (" + Detail + ")");
}

public sealed class NpcDeckBaseCatalogs
{
    public NpcDeckLibrary StandardRanked { get; }
    public CasualDeckCatalog StandardCasual { get; }
    public NpcDeckLibrary Wild { get; }
    public NpcDeckLibrary Classic { get; }

    public NpcDeckBaseCatalogs(NpcDeckLibrary standardRanked, CasualDeckCatalog standardCasual, NpcDeckLibrary wild, NpcDeckLibrary classic)
    {
        StandardRanked = standardRanked ?? throw new ArgumentNullException(nameof(standardRanked));
        StandardCasual = standardCasual ?? throw new ArgumentNullException(nameof(standardCasual));
        Wild = wild ?? throw new ArgumentNullException(nameof(wild));
        Classic = classic ?? throw new ArgumentNullException(nameof(classic));
    }
}

public sealed class NpcDeckEffectiveCatalogs
{
    public NpcDeckLibrary StandardRanked { get; }
    public CasualDeckCatalog StandardCasual { get; }
    public NpcDeckLibrary Wild { get; }
    public NpcDeckLibrary Classic { get; }
    public IReadOnlyList<NpcDeckEditIssue> Issues { get; }

    public NpcDeckEffectiveCatalogs(NpcDeckLibrary standardRanked, CasualDeckCatalog standardCasual, NpcDeckLibrary wild,
        NpcDeckLibrary classic, IEnumerable<NpcDeckEditIssue> issues)
    {
        StandardRanked = standardRanked;
        StandardCasual = standardCasual;
        Wild = wild;
        Classic = classic;
        Issues = GoldenData.Copy(issues ?? Enumerable.Empty<NpcDeckEditIssue>());
    }
}

public static class NpcDeckOverlay
{
    private enum Slot { StandardRanked, StandardCasual, Wild, Classic }

    private sealed class Routed
    {
        internal NpcDeckChange Change;
        internal Slot Slot;
        internal NpcDeckEntry Base;
    }

    public static NpcDeckEffectiveCatalogs Apply(NpcDeckBaseCatalogs baselines, NpcDeckBook book)
    {
        if (baselines == null) throw new ArgumentNullException(nameof(baselines));
        book = book ?? new NpcDeckBook();
        var issues = new List<NpcDeckEditIssue>();
        var routed = new Dictionary<Slot, List<Routed>>();
        foreach (Slot slot in Enum.GetValues(typeof(Slot))) routed[slot] = new List<Routed>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int customs = 0;
        foreach (NpcDeckChange change in book.Changes ?? Enumerable.Empty<NpcDeckChange>())
        {
            if (change == null) { issues.Add(new NpcDeckEditIssue("", "book.invalid-change")); continue; }
            NpcDeckFormat format;
            if (!NpcDeckFormats.TryParse(change.Format, out format))
            {
                issues.Add(new NpcDeckEditIssue(change.Id, "book.invalid-format", change.Format));
                continue;
            }
            if (string.IsNullOrWhiteSpace(change.Id))
            {
                issues.Add(new NpcDeckEditIssue("", "book.missing-id"));
                continue;
            }
            string key = change.Format + "|" + change.Id;
            if (!seen.Add(key))
            {
                issues.Add(new NpcDeckEditIssue(change.Id, "book.duplicate-change"));
                continue;
            }
            NpcDeckEntry target;
            Slot slot;
            if (change.Kind == NpcDeckEditKinds.Custom)
            {
                if (++customs > NpcDeckBook.MaximumCustom)
                {
                    issues.Add(new NpcDeckEditIssue(change.Id, "book.custom-limit"));
                    continue;
                }
                if (!NpcDeckFormats.IsCustomId(change.Id))
                {
                    issues.Add(new NpcDeckEditIssue(change.Id, "custom.id-prefix"));
                    continue;
                }
                if (!CustomSlot(format, change.Admission, out slot))
                {
                    issues.Add(new NpcDeckEditIssue(change.Id, "custom.admission"));
                    continue;
                }
                if (FindBase(baselines, change.Id, out target, out _) != null)
                {
                    issues.Add(new NpcDeckEditIssue(change.Id, "custom.duplicate-id"));
                    continue;
                }
                if (!CustomIdMatches(format, change.Id))
                {
                    issues.Add(new NpcDeckEditIssue(change.Id, "custom.id-prefix"));
                    continue;
                }
            }
            else if (change.Kind == NpcDeckEditKinds.Edit || change.Kind == NpcDeckEditKinds.Delete)
            {
                Slot? found = FindBase(baselines, change.Id, out target, out slot);
                if (!found.HasValue)
                {
                    issues.Add(new NpcDeckEditIssue(change.Id, "edit.unknown-deck"));
                    continue;
                }
                if (!FormatOf(slot).Equals(format))
                {
                    issues.Add(new NpcDeckEditIssue(change.Id, "edit.wrong-format"));
                    continue;
                }
                if (!EditableBase(target))
                {
                    issues.Add(new NpcDeckEditIssue(change.Id, "edit.read-only-deck"));
                    continue;
                }
            }
            else
            {
                issues.Add(new NpcDeckEditIssue(change.Id, "book.unknown-kind", change.Kind));
                continue;
            }
            routed[slot].Add(new Routed { Change = change, Slot = slot, Base = target });
        }

        var standardHeroes = Heroes(baselines.StandardRanked, baselines.StandardCasual.Library);
        var wildHeroes = Heroes(baselines.Wild);
        var classicHeroes = Heroes(baselines.Classic);
        var standardCards = CardsOf(baselines.StandardRanked, baselines.StandardCasual.Library);
        var wildCards = CardsOf(baselines.Wild);
        var classicCards = CardsOf(baselines.Classic);
        NpcDeckLibrary standardRanked = ApplyLibrary(baselines.StandardRanked, routed[Slot.StandardRanked],
            NpcDeckFormat.Standard, standardHeroes, standardCards, issues);
        NpcDeckLibrary wild = ApplyLibrary(baselines.Wild, routed[Slot.Wild], NpcDeckFormat.Wild, wildHeroes, wildCards, issues);
        NpcDeckLibrary classic = ApplyLibrary(baselines.Classic, routed[Slot.Classic], NpcDeckFormat.Classic, classicHeroes, classicCards, issues);
        NpcDeckLibrary standardCasual = ApplyLibrary(baselines.StandardCasual.Library, routed[Slot.StandardCasual],
            NpcDeckFormat.Standard, standardHeroes, standardCards, issues);
        var hosts = baselines.StandardCasual.HostDeck
            .Where(pair => standardCasual.Find(pair.Value)?.Admission == "casual")
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var families = baselines.StandardCasual.Family
            .Where(pair => standardCasual.Find(pair.Key) != null)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        CasualDeckCatalog effectiveCasual;
        if (standardCasual.Decks.Count == 0)
        {
            issues.Add(new NpcDeckEditIssue("", "casual.empty"));
            effectiveCasual = baselines.StandardCasual;
        }
        else effectiveCasual = new CasualDeckCatalog(standardCasual, hosts, families);
        return new NpcDeckEffectiveCatalogs(standardRanked,
            effectiveCasual, wild, classic, issues);
    }

    private static NpcDeckLibrary ApplyLibrary(NpcDeckLibrary library, List<Routed> changes, NpcDeckFormat format,
        HashSet<string> heroes, HashSet<string> knownCards, List<NpcDeckEditIssue> issues)
    {
        var edited = new List<NpcDeckEntry>();
        var byId = changes.ToDictionary(change => change.Change.Id, change => change, StringComparer.Ordinal);
        foreach (NpcDeckEntry entry in library.Decks)
        {
            Routed changed;
            if (!byId.TryGetValue(entry.Id, out changed))
            {
                edited.Add(entry);
                continue;
            }
            if (changed.Change.Kind == NpcDeckEditKinds.Delete) continue;
            NpcDeckEntry replacement;
            string error;
            if (TryEditEntry(entry, changed.Change, format, heroes, knownCards, out replacement, out error))
                edited.Add(replacement);
            else
            {
                issues.Add(new NpcDeckEditIssue(changed.Change.Id, "edit.invalid", error));
                edited.Add(entry);
            }
        }
        foreach (Routed change in changes.Where(change => change.Change.Kind == NpcDeckEditKinds.Custom))
        {
            NpcDeckEntry entry;
            string error;
            if (TryCustomEntry(change.Change, format, heroes, knownCards, out entry, out error)) edited.Add(entry);
            else issues.Add(new NpcDeckEditIssue(change.Change.Id, "custom.invalid", error));
        }
        return new NpcDeckLibrary(library.Schema, library.LibraryVersion, library.ActiveMeta, edited);
    }

    private static bool TryEditEntry(NpcDeckEntry source, NpcDeckChange change, NpcDeckFormat format, HashSet<string> heroes,
        HashSet<string> knownCards, out NpcDeckEntry entry, out string error)
    {
        entry = null;
        error = null;
        if (change.Name != null && !ValidName(change.Name, out error)) return false;
        if (change.MatchWeight.HasValue && (change.MatchWeight.Value < 1 || change.MatchWeight.Value > 100))
        { error = "Match weight must be between 1 and 100."; return false; }
        if (change.Name == null && !change.MatchWeight.HasValue && change.Cards == null && change.Sideboards == null
            && change.Archetype == null)
        { error = "The edit does not change anything."; return false; }
        DeckArchetype archetype = source.Tags.Archetype;
        bool styleChanged = false;
        if (change.Archetype != null)
        {
            if (!Enum.TryParse(change.Archetype, true, out archetype) || !Enum.IsDefined(typeof(DeckArchetype), archetype))
            { error = "Unknown deck style " + change.Archetype + "."; return false; }
            styleChanged = archetype != source.Tags.Archetype;
        }
        bool substantive = change.Cards != null || styleChanged;
        List<NpcDeckCard> cards;
        if (!TryCards(change.Cards, out cards, out error)) return false;
        if (cards == null) cards = source.Cards.ToList();
        List<NpcDeckSideboard> sideboards;
        if (change.Sideboards != null || change.Cards != null)
        {
            if (!TrySideboards(change.Sideboards == null ? source.Sideboards : ConvertSideboards(change.Sideboards), out sideboards, out error))
                return false;
            sideboards = KeepSideboardOwners(sideboards, cards);
        }
        else sideboards = source.Sideboards.ToList();
        NpcDeckTags tags = source.Tags;
        if (styleChanged)
        {
            tags = new NpcDeckTags(archetype, source.Tags.PowerTier, source.Tags.PilotDifficulty, source.Tags.Annoyance,
                source.Tags.Fun, source.Tags.MinBand, source.Tags.MaxBand);
        }
        entry = new NpcDeckEntry(source.Id, source.Version + 1, change.Name ?? source.Name, source.Class, source.Hero,
            substantive ? "custom" : source.Origin, source.Admission, substantive ? null : source.PlanId, tags,
            substantive ? null : source.Source, cards, sideboards, change.MatchWeight ?? source.MatchWeight,
            substantive ? NpcPlanSource.Auto : source.PlanSource);
        if (!ValidEntry(entry, format, heroes, knownCards, true, substantive || change.Cards != null, out error)) { entry = null; return false; }
        return true;
    }

    private static bool TryCustomEntry(NpcDeckChange change, NpcDeckFormat format, HashSet<string> heroes,
        HashSet<string> knownCards, out NpcDeckEntry entry, out string error)
    {
        entry = null;
        error = null;
        if (!ValidName(change.Name, out error)) return false;
        if (change.MatchWeight.HasValue && (change.MatchWeight.Value < 1 || change.MatchWeight.Value > 100))
        { error = "Match weight must be between 1 and 100."; return false; }
        if (change.Admission != "admitted" && change.Admission != "casual")
        { error = "Admission must be admitted or casual."; return false; }
        if (!CustomIdMatches(format, change.Id)) { error = "The custom id does not match its format."; return false; }
        NpcDeckTags tags;
        if (!TryTags(change.Tags, out tags, out error)) return false;
        List<NpcDeckCard> cards;
        if (!TryCards(change.Cards, out cards, out error)) return false;
        if (cards == null || cards.Count == 0) { error = "A deck needs cards."; return false; }
        List<NpcDeckSideboard> boards;
        if (!TrySideboards(change.Sideboards == null ? new List<NpcDeckSideboard>() : ConvertSideboards(change.Sideboards),
            out boards, out error)) return false;
        boards = KeepSideboardOwners(boards, cards);
        entry = new NpcDeckEntry(change.Id, 1, change.Name, change.ClassName, change.Hero, "custom", change.Admission,
            null, tags, null, cards, boards, change.MatchWeight ?? 1, NpcPlanSource.Auto);
        if (!ValidEntry(entry, format, heroes, knownCards, true, true, out error)) { entry = null; return false; }
        return true;
    }

    private static bool ValidEntry(NpcDeckEntry entry, NpcDeckFormat format, HashSet<string> heroes, HashSet<string> knownCards,
        bool checkHero, bool checkCards, out string error)
    {
        error = null;
        if (entry.Name == null || !ValidName(entry.Name, out error)) return false;
        CardClass declared;
        if (!Enum.TryParse(entry.Class, true, out declared) || !Enum.IsDefined(typeof(CardClass), declared))
        { error = "Unknown class " + entry.Class + "."; return false; }
        if (LocalDecks.TryHeroClass(entry.Hero) != declared)
        { error = "Hero " + entry.Hero + " does not match class " + entry.Class + "."; return false; }
        if (checkHero && (entry.Hero == null || !heroes.Contains(entry.Hero)))
        { error = "The selected hero is not available in this format."; return false; }
        var library = new NpcDeckLibrary(1, 1, format == NpcDeckFormat.Wild ? "wild" : format == NpcDeckFormat.Classic ? "classic" : "standard",
            new[] { entry });
        var structural = library.Validate();
        if (structural.Count != 0) { error = string.Join("; ", structural); return false; }
        if (checkCards)
        {
            foreach (NpcDeckCard row in entry.Cards)
            {
                // Shipped AI lists contain a few generated/prebuilt companions that are not collectible. Keep those known
                // cards valid when a deck is copied or edited; newly added cards must be normal collectible cards.
                if (knownCards.Contains(row.Id)) continue;
                EngineCard card;
                try { card = Cards.FromId(row.Id); }
                catch (KeyNotFoundException) { error = "Unknown card " + row.Id + "."; return false; }
                if (card == null || !card.Implemented || !card.Collectible)
                { error = "Card " + row.Id + " is not playable."; return false; }
                if (format == NpcDeckFormat.Classic && !LocalDecks.IsLegalClassicCard(row.Id))
                { error = "Card " + row.Id + " is not legal in Classic."; return false; }
                if (format == NpcDeckFormat.Wild && !LocalDecks.IsLegalWildCard(row.Id))
                { error = "Card " + row.Id + " is not legal in Wild."; return false; }
                if (format == NpcDeckFormat.Standard && !LocalCardCatalog.IsStandardId(row.Id))
                { error = "Card " + row.Id + " is not legal in Standard."; return false; }
            }
        }
        try { NpcDeckLibrary.ToLocalDeck(entry, entry.Name).Build(); }
        catch (Exception failure) when (!(failure is OutOfMemoryException))
        { error = failure.Message; return false; }
        if (entry.PlanSource == NpcPlanSource.Auto)
        {
            try { AutoDeckPlan.Derive(entry); }
            catch (Exception failure) when (!(failure is OutOfMemoryException))
            { error = "The automatic strategy could not be built: " + failure.Message; return false; }
        }
        return true;
    }

    private static bool ValidName(string name, out string error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(name)) { error = "The deck needs a name."; return false; }
        if (name.Trim().Length > 64) { error = "The deck name is too long."; return false; }
        return true;
    }

    private static bool TryCards(List<NpcDeckCardRow> rows, out List<NpcDeckCard> cards, out string error)
    {
        cards = null;
        error = null;
        if (rows == null) return true;
        var result = new List<NpcDeckCard>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (NpcDeckCardRow row in rows)
        {
            if (row == null || string.IsNullOrEmpty(row.Id)) { error = "A card row is missing its id."; return false; }
            if (row.Count < 1 || row.Count > 2) { error = "Card counts must be 1 or 2."; return false; }
            if (!seen.Add(row.Id)) { error = "Duplicate card row " + row.Id + "."; return false; }
            result.Add(new NpcDeckCard(row.Id, row.Count));
        }
        cards = result;
        return true;
    }

    private static bool TrySideboards(IEnumerable<NpcDeckSideboard> rows, out List<NpcDeckSideboard> sideboards, out string error)
    {
        sideboards = new List<NpcDeckSideboard>();
        error = null;
        foreach (NpcDeckSideboard board in rows ?? Enumerable.Empty<NpcDeckSideboard>())
        {
            if (board == null || string.IsNullOrEmpty(board.Owner)) { error = "A sideboard is missing its owner."; return false; }
            var cards = new List<NpcDeckCard>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (NpcDeckCard card in board.Cards ?? Enumerable.Empty<NpcDeckCard>())
            {
                if (card == null || string.IsNullOrEmpty(card.Id) || card.Count < 1)
                { error = "A sideboard card row is invalid."; return false; }
                if (!seen.Add(card.Id)) { error = "Duplicate sideboard card row " + card.Id + "."; return false; }
                cards.Add(new NpcDeckCard(card.Id, card.Count));
            }
            sideboards.Add(new NpcDeckSideboard(board.Owner, cards));
        }
        return true;
    }

    private static List<NpcDeckSideboard> ConvertSideboards(IEnumerable<NpcDeckSideboardRow> rows)
    {
        return (rows ?? Enumerable.Empty<NpcDeckSideboardRow>()).Select(row => new NpcDeckSideboard(row.Owner,
            (row.Cards ?? new List<NpcDeckCardRow>()).Select(card => new NpcDeckCard(card.Id, card.Count)))).ToList();
    }

    private static List<NpcDeckSideboard> KeepSideboardOwners(IEnumerable<NpcDeckSideboard> boards, IEnumerable<NpcDeckCard> main)
    {
        var owners = new HashSet<string>(main.Select(card => card.Id), StringComparer.Ordinal);
        return boards.Where(board => owners.Contains(board.Owner)).ToList();
    }

    private static bool TryTags(NpcDeckTagRow row, out NpcDeckTags tags, out string error)
    {
        tags = null;
        error = null;
        if (row == null) { error = "The custom deck needs AI tags."; return false; }
        DeckArchetype archetype;
        LadderBand min, max;
        if (!Enum.TryParse(row.Archetype, true, out archetype) || !Enum.IsDefined(typeof(DeckArchetype), archetype)
            || !Enum.TryParse(row.MinBand, true, out min) || !Enum.IsDefined(typeof(LadderBand), min)
            || !Enum.TryParse(row.MaxBand, true, out max) || !Enum.IsDefined(typeof(LadderBand), max))
        { error = "Unknown archetype or band."; return false; }
        if (row.PowerTier < 1 || row.PowerTier > 5 || row.PilotDifficulty < 1 || row.PilotDifficulty > 5
            || row.Annoyance < 0 || row.Annoyance > 3 || row.Fun < 1 || row.Fun > 5 || min > max)
        { error = "AI tags are out of range."; return false; }
        tags = new NpcDeckTags(archetype, row.PowerTier, row.PilotDifficulty, row.Annoyance, row.Fun, min, max);
        return true;
    }

    private static bool EditableBase(NpcDeckEntry entry) =>
        entry != null && (entry.Admission == "admitted" || entry.Admission == "casual")
        && entry.Origin != NpcCoreDecks.Origin && entry.Origin != NpcBeginnerDecks.Origin
        && entry.Origin != "core-starter";

    private static bool CustomSlot(NpcDeckFormat format, string admission, out Slot slot)
    {
        slot = Slot.StandardRanked;
        if (admission != "admitted" && admission != "casual") return false;
        if (format == NpcDeckFormat.Wild) { slot = Slot.Wild; return true; }
        if (format == NpcDeckFormat.Classic) { slot = Slot.Classic; return true; }
        slot = admission == "casual" ? Slot.StandardCasual : Slot.StandardRanked;
        return true;
    }

    private static bool CustomIdMatches(NpcDeckFormat format, string id)
    {
        return format == NpcDeckFormat.Wild ? id.StartsWith("npc-wild-user-", StringComparison.Ordinal)
            : format == NpcDeckFormat.Classic ? id.StartsWith("npc-classic-user-", StringComparison.Ordinal)
            : id.StartsWith("npc-user-", StringComparison.Ordinal);
    }

    private static Slot? FindBase(NpcDeckBaseCatalogs baselines, string id, out NpcDeckEntry entry, out Slot slot)
    {
        entry = baselines.StandardRanked.Find(id);
        if (entry != null) { slot = Slot.StandardRanked; return slot; }
        entry = baselines.StandardCasual.Library.Find(id);
        if (entry != null) { slot = Slot.StandardCasual; return slot; }
        entry = baselines.Wild.Find(id);
        if (entry != null) { slot = Slot.Wild; return slot; }
        entry = baselines.Classic.Find(id);
        if (entry != null) { slot = Slot.Classic; return slot; }
        slot = Slot.StandardRanked;
        return null;
    }

    private static NpcDeckFormat FormatOf(Slot slot) =>
        slot == Slot.Wild ? NpcDeckFormat.Wild : slot == Slot.Classic ? NpcDeckFormat.Classic : NpcDeckFormat.Standard;

    private static HashSet<string> Heroes(params NpcDeckLibrary[] libraries)
    {
        return new HashSet<string>(libraries.SelectMany(library => library.Decks)
            .Where(deck => !string.IsNullOrEmpty(deck.Hero)).Select(deck => deck.Hero), StringComparer.Ordinal);
    }

    private static HashSet<string> CardsOf(params NpcDeckLibrary[] libraries)
    {
        return new HashSet<string>(libraries.SelectMany(library => library.Decks)
            .SelectMany(deck => deck.Cards).Select(card => card.Id), StringComparer.Ordinal);
    }
}

public static class NpcDeckWorldRules
{
    // A save may not remove the last standard opponent of a class. The embedded list represents every current class;
    // keeping each represented keeps NPC class variety and the tier shaping's assumptions intact.
    public static IReadOnlyList<string> MissingStandardClasses(NpcDeckBaseCatalogs baselines, NpcDeckLibrary effective)
    {
        if (baselines == null) throw new ArgumentNullException(nameof(baselines));
        if (effective == null) throw new ArgumentNullException(nameof(effective));
        var have = new HashSet<string>(effective.Admitted.Select(deck => deck.Class), StringComparer.Ordinal);
        return baselines.StandardRanked.Admitted.Select(deck => deck.Class).Distinct(StringComparer.Ordinal)
            .Where(name => !have.Contains(name)).OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }
}
