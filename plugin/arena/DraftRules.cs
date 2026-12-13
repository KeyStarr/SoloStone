using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using MiniJSON;
using EngineCard = SabberStoneCore.Model.Card;

public enum ArenaDraftCurve { Aggro, Midrange, Control }

public sealed record LegendaryGroupSynergy
{
    public IReadOnlyList<Race> Races { get; }
    public IReadOnlyList<string> Keywords { get; }
    public CardType? CardType { get; }
    public ArenaDraftCurve Curve { get; }

    internal LegendaryGroupSynergy(IEnumerable<Race> races, IEnumerable<string> keywords, CardType? cardType, ArenaDraftCurve curve)
    {
        Races = Array.AsReadOnly(races.ToArray());
        Keywords = Array.AsReadOnly(keywords.ToArray());
        CardType = cardType;
        Curve = curve;
    }
}

public sealed record LegendaryGroup
{
    public string Legendary { get; }
    public string Hero { get; }
    public string Theme { get; }
    public IReadOnlyList<string> Cards { get; }
    public LegendaryGroupSynergy Synergy { get; }

    internal LegendaryGroup(string legendary, string hero, string theme, IEnumerable<string> cards, LegendaryGroupSynergy synergy)
    {
        Legendary = legendary;
        Hero = hero;
        Theme = theme;
        Cards = Array.AsReadOnly(cards.ToArray());
        Synergy = synergy;
    }
}

// Versioned inputs and stable integer draws keep every offer reproducible across runtimes and save reloads.
public sealed class DraftRules
{
    public const int CurrentVersion = 2;
    public static DraftRules Arena(int version = CurrentVersion) => version == CurrentVersion ? arena.Value : version == 1 ? legacy.Value
        : throw new InvalidOperationException("Unknown Arena rules version.");
    private static readonly Lazy<DraftRules> arena = new Lazy<DraftRules>(() => new DraftRules(CurrentVersion));
    private static readonly Lazy<DraftRules> legacy = new Lazy<DraftRules>(() => new DraftRules(1));
    public int Version { get; }
    public int EntryGold { get; }
    public int DeckSize { get; }
    public int OfferSize { get; }
    public int MaxWins { get; }
    public int MaxLosses { get; }
    public int ClassWeight { get; }
    public int LegendaryPackageSize { get; }
    public int MaxSlot => DeckSize - LegendaryPackageSize;
    private readonly string[] heroes;
    private readonly KeyValuePair<Rarity, int>[] rarities;
    private readonly HashSet<string> denyIds;
    private readonly int[][] rewards;
    // Built on the first offer only: reading the rules (View with no run, validation) never touches the card pool.
    private readonly Lazy<EngineCard[]> pool;
    private readonly Lazy<IReadOnlyDictionary<string, LegendaryGroup>> staticGroups;
    private readonly Lazy<IReadOnlyDictionary<string, LegendaryGroup>> legendaryGroups;

    // Tests only: the same rules over a fixed card list (a tiny pool exercises the offer fallback).
    internal static DraftRules WithPool(IEnumerable<EngineCard> cards, int version = 1) => new DraftRules(version, cards.ToArray());
    // Called once with a message when an offer had to fall back (the plugin logs it); never throws.
    internal static Action<string> FallbackLog;
    internal static bool fallbackLogged;

    private DraftRules(int version, EngineCard[] poolOverride = null)
    {
        Version = version;
        using (var stream = typeof(DraftRules).Assembly.GetManifestResourceStream("SoloStone.Arena.arena-rules-v1.json"))
        {
            var root = EmbeddedJson.Object(EmbeddedJson.Read(stream));
            if (Required(root, "version") != CurrentVersion) throw new InvalidOperationException("Invalid Arena rules version.");
            EntryGold = Required(root, "entryGold");
            DeckSize = Required(root, "deckSize"); OfferSize = Required(root, "offerSize");
            MaxWins = Required(root, "maxWins"); MaxLosses = Required(root, "maxLosses");
            ClassWeight = Required(root, "classWeight");
            LegendaryPackageSize = version == 1 ? 0 : Required(root, "legendaryPackageSize");
            heroes = EmbeddedJson.Array(root["heroes"]).Cast<string>().ToArray();
            denyIds = new HashSet<string>(EmbeddedJson.Array(root["denyIds"]).Cast<string>(), StringComparer.Ordinal);
            rarities = EmbeddedJson.Array(root["rarities"]).Select(value => {
                var row = EmbeddedJson.Object(value);
                return new KeyValuePair<Rarity, int>((Rarity)Enum.Parse(typeof(Rarity), EmbeddedJson.Text(row, "rarity")), Required(row, "weight"));
            }).ToArray();
            rewards = EmbeddedJson.Array(root["rewards"]).Select((value, index) => {
                var row = EmbeddedJson.Object(value);
                if (Required(row, "wins") != index) throw new InvalidOperationException("Invalid Arena reward order.");
                return new[] { Required(row, "packs"), Required(row, "gold"), Required(row, "dust") };
            }).ToArray();
        }
        if (EntryGold <= 0 || DeckSize <= 0 || OfferSize < 2 || MaxWins <= 0 || MaxLosses <= 0
            || LegendaryPackageSize >= DeckSize || version == CurrentVersion && LegendaryPackageSize != 3
            || ClassWeight <= 0 || heroes.Distinct().Count() != heroes.Length || heroes.Length < OfferSize
            || rarities.Length == 0 || rarities.Any(row => row.Value <= 0 || row.Key == Rarity.LEGENDARY)
            || rewards.Length != MaxWins + 1 || rewards.Any(row => row.Any(value => value < 0)))
            throw new InvalidOperationException("Invalid Arena rules.");
        pool = new Lazy<EngineCard[]>(() => poolOverride ?? LocalCardCatalog.ActivePoolIds().Select(Cards.FromId).Where(LocalCardCatalog.IsStandard).Where(Eligible)
            .OrderBy(card => card.Id, StringComparer.Ordinal).ToArray());
        staticGroups = new Lazy<IReadOnlyDictionary<string, LegendaryGroup>>(() => LegendaryPackageSize == 0
            ? new Dictionary<string, LegendaryGroup>() : LoadLegendaryGroups());
        legendaryGroups = new Lazy<IReadOnlyDictionary<string, LegendaryGroup>>(EligibleGroups);
    }

    private IReadOnlyDictionary<string, LegendaryGroup> LoadLegendaryGroups()
    {
        using var stream = typeof(DraftRules).Assembly.GetManifestResourceStream("SoloStone.Arena.legendary-groups-v1.json")
            ?? throw new InvalidOperationException("Missing Arena legendary groups.");
        var root = EmbeddedJson.Object(EmbeddedJson.Read(stream));
        if (Required(root, "version") != 1 || Required(root, "packageSize") != LegendaryPackageSize)
            throw new InvalidOperationException("Invalid Arena legendary groups version or size.");

        var groups = new Dictionary<string, LegendaryGroup>(StringComparer.Ordinal);
        foreach (var value in EmbeddedJson.Array(root["groups"]))
        {
            var row = EmbeddedJson.Object(value);
            string legendary = EmbeddedJson.Text(row, "legendary");
            string hero = EmbeddedJson.Text(row, "hero");
            string theme = EmbeddedJson.Text(row, "theme");
            var supports = EmbeddedJson.Array(row["cards"]).Cast<string>().ToList();
            if (!ArenaRun.ValidOffer(new List<string> { legendary }, 1) || groups.ContainsKey(legendary)
                || !ArenaRun.ValidOffer(supports, LegendaryPackageSize) || supports.Contains(legendary)
                || hero != null && !heroes.Contains(hero) || string.IsNullOrWhiteSpace(theme))
                throw new InvalidOperationException("Invalid Arena legendary group: " + legendary);

            var synergy = EmbeddedJson.Object(row["synergy"]);
            string type = EmbeddedJson.Text(synergy, "cardType");
            var traits = new LegendaryGroupSynergy(
                EmbeddedJson.Array(synergy["races"]).Cast<string>().Select(race => (Race)Enum.Parse(typeof(Race), race)),
                EmbeddedJson.Array(synergy["keywords"]).Cast<string>(),
                type == "ANY" ? (CardType?)null : (CardType)Enum.Parse(typeof(CardType), type),
                (ArenaDraftCurve)Enum.Parse(typeof(ArenaDraftCurve), EmbeddedJson.Text(synergy, "curve"), true));

            groups.Add(legendary, new LegendaryGroup(legendary, hero, theme, supports, traits));
        }
        return groups;
    }

    private IReadOnlyDictionary<string, LegendaryGroup> EligibleGroups()
    {
        var groups = new Dictionary<string, LegendaryGroup>(StringComparer.Ordinal);
        if (staticGroups.Value.Count == 0) return groups;
        var eligible = Pool.ToDictionary(card => card.Id, StringComparer.Ordinal);
        foreach (var group in staticGroups.Value.Values)
        {
            // A card can rotate or lose eligibility. Drop the whole group from new offers.
            if (!eligible.TryGetValue(group.Legendary, out var leader) || leader.Rarity != Rarity.LEGENDARY
                || group.Cards.Any(id => !eligible.TryGetValue(id, out var card) || card.Rarity == Rarity.LEGENDARY)) continue;
            var cards = new[] { leader }.Concat(group.Cards.Select(id => eligible[id])).ToArray();
            if (group.Hero == null ? cards.Any(card => WeightFor(card) != 1) : !LegalGroup(cards, group.Hero)) continue;
            groups.Add(group.Legendary, group);
        }
        return groups;
    }

    private static bool LegalGroup(EngineCard[] cards, string hero) =>
        cards.All(card => LocalDecks.IsAllowedInDeck(card, LocalDecks.HeroClass(hero)))
        && (hero != "HERO_11" || LocalDecks.RuneCounts(cards).Sum() <= 3);

    public IEnumerable<LegendaryGroup> LegendaryGroups => legendaryGroups.Value.Values;
    public LegendaryGroup GroupFor(string legendary) => legendaryGroups.Value.TryGetValue(legendary, out var group) ? group : null;
    public IReadOnlyList<string> PackageFor(string legendary) => GroupFor(legendary)?.Cards ?? Array.Empty<string>();
    // Validate saved packages against their versioned table even after cards rotate out of the live pool.
    internal bool MatchesStaticPackage(string legendary, string hero, IReadOnlyList<string> cards) =>
        cards != null && staticGroups.Value.TryGetValue(legendary, out var group)
        && (group.Hero == null || group.Hero == hero) && cards.SequenceEqual(group.Cards, StringComparer.Ordinal);

    private static int Required(JsonNode row, string key) =>
        EmbeddedJson.Integer(row, key) ?? throw new InvalidOperationException("Missing Arena rule: " + key);

    public bool Eligible(EngineCard card)
    {
        if (card == null || !card.Collectible || !card.Implemented || denyIds.Contains(card.Id)
            || LocalDecks.FabledBundle(card.Id).Count != 0 || LocalDecks.IsFabledCompanion(card.Id)
            || card[(GameTag)2931] > 0 || card[(GameTag)997] > 0 || card[(GameTag)1048] > 0) return false;
#if ENGINE_SOURCE
        if (SabberStoneCore.Actions.DeckbuildingRules.HasSideboard(card.Id)) return false;
#endif
        // #481: retail-banned groups (quests, Fabled, Old Gods, Titans, three-rune, the hard-coded wiki ids) and the
        // conditional groups (Herald, Imbue, C'Thun, Galakrond/Invoke) never enter an Arena draft: no deck exists yet
        // to unlock a conditional group. Standalone Colossal minions stay draftable.
        if (SabberStoneCore.Model.GenerationBans.DraftExcluded(card)) return false;
        string text = card.Text ?? "";
        // Printed deck conditions have no single engine tag (highlander, parity, starting-deck replacements).
        string plain = System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", ""), @"[\s_]+", " ").ToLowerInvariant();
        if (plain.Contains("your deck has") || plain.Contains("your deck contains") || plain.Contains("your deck had")
            || plain.Contains("your starting deck") || plain.Contains("start of game:") || plain.Contains("start of game,")
            || plain.Contains("you started the game with") || plain.Contains("whizbang")) return false;
        return card.Cost <= 10 || !string.IsNullOrWhiteSpace(text);
    }

    internal IReadOnlyList<EngineCard> Pool => pool.Value;
    public IReadOnlyList<string> Heroes => heroes;
    public IReadOnlyList<string> HeroOffers(long seed) => Draw(heroes.ToList(), seed, 0);

    private static EngineCard KnownCard(string id) { try { return Cards.FromId(id); } catch (KeyNotFoundException) { return null; } }

    public IReadOnlyList<string> Offers(long seed, int slot, string hero, IEnumerable<string> deck)
    {
        var ids = deck.ToArray();
        if (!heroes.Contains(hero) || slot < 1 || slot > MaxSlot || ids.Length != (slot == 1 ? 0 : slot - 1 + LegendaryPackageSize))
            throw new InvalidOperationException("Invalid draft slot or hero.");
        int decision = StableSeed.Derive(seed, Version, slot, Hash(hero), Hash(string.Join("|", ids)));
        if (slot == 1 && LegendaryPackageSize > 0) return GroupOffers(hero, decision);
        var heroClass = LocalDecks.HeroClass(hero);
        // Runes matter for Death Knight only; a drafted card a later card-data update no longer knows adds none instead of throwing.
        var runes = hero == "HERO_11" ? LocalDecks.RuneCounts(ids.Select(KnownCard).Where(card => card != null)) : new int[3];
        var allowed = pool.Value.Where(card => LocalDecks.IsAllowedInDeck(card, heroClass)
            && (LegendaryPackageSize == 0 || card.Rarity != Rarity.LEGENDARY)
            && (hero != "HERO_11" || Enumerable.Range(0, 3).Sum(i => Math.Max(runes[i], card[(GameTag)(2196 + i)])) <= 3)).ToArray();
        Rarity rarity = Rarity.LEGENDARY;
        if (slot != 1)
        {
            int roll = StableSeed.Index(decision, rarities.Sum(row => row.Value));
            foreach (var row in rarities) { roll -= row.Value; if (roll < 0) { rarity = row.Key; break; } }
        }
        var candidates = allowed.Where(card => card.Rarity == rarity || rarity == Rarity.COMMON && card.Rarity == Rarity.FREE).ToList();
        if (candidates.Count < OfferSize) candidates = Fallback(allowed, rarity, slot);
        var result = new List<string>();
        for (int i = 0; i < OfferSize; i++)
        {
            int roll = StableSeed.Index(StableSeed.Derive(decision, i), candidates.Sum(WeightFor));
            var chosen = candidates[0];
            foreach (var card in candidates) { roll -= WeightFor(card); if (roll < 0) { chosen = card; break; } }
            result.Add(chosen.Id); candidates.Remove(chosen);
        }
        return result.AsReadOnly();
    }

    private IReadOnlyList<string> GroupOffers(string hero, int decision)
    {
        var candidates = LegendaryGroups.Where(group => group.Hero == null || group.Hero == hero)
            .OrderBy(group => group.Legendary, StringComparer.Ordinal).ToList();
        if (candidates.Count < OfferSize) throw new InvalidOperationException("Arena cannot fill a legendary group offer for " + hero + ".");
        int Weight(LegendaryGroup group) => group.Hero == null ? 1 : ClassWeight;
        var offer = new List<string>();
        for (int i = 0; i < OfferSize; i++)
        {
            int roll = StableSeed.Index(StableSeed.Derive(decision, i), candidates.Sum(Weight));
            var chosen = candidates.First(group => (roll -= Weight(group)) < 0);
            offer.Add(chosen.Legendary);
            candidates.Remove(chosen);
        }
        return offer.AsReadOnly();
    }

    // Widen a thin rarity bucket in table order, then by card id. The caller limits which cards can enter the fallback.
    private List<EngineCard> Fallback(EngineCard[] allowed, Rarity rarity, int slot)
    {
        var order = new List<Rarity> { rarity };
        order.AddRange(rarities.Select(row => row.Key).Where(key => key != rarity));
        if (!order.Contains(Rarity.LEGENDARY)) order.Add(Rarity.LEGENDARY);
        var result = new List<EngineCard>();
        foreach (var next in order) {
            result.AddRange(allowed.Where(card => (card.Rarity == next || next == Rarity.COMMON && card.Rarity == Rarity.FREE) && !result.Contains(card)));
            if (result.Count >= OfferSize) break;
        }
        if (result.Count < OfferSize) result = allowed.OrderBy(card => card.Id, StringComparer.Ordinal).ToList();
        if (result.Count < OfferSize) throw new InvalidOperationException("Draft pool cannot fill an offer.");
        if (!fallbackLogged) { fallbackLogged = true; FallbackLog?.Invoke("Arena offer for slot " + slot + " fell back: fewer than " + OfferSize + " " + rarity + " cards in the pool."); }
        return result;
    }

    private int WeightFor(EngineCard card) => card.Class == CardClass.NEUTRAL && card.MultiClassGroup == 0
        && card[(GameTag)476] == 0 ? 1 : ClassWeight;
    private IReadOnlyList<string> Draw(List<string> choices, long seed, int slot)
    {
        var result = new List<string>();
        for (int i = 0; i < OfferSize; i++) {
            int index = StableSeed.Index(StableSeed.Derive(seed, Version, slot, i), choices.Count);
            result.Add(choices[index]); choices.RemoveAt(index);
        }
        return result.AsReadOnly();
    }
    private static long Hash(string value)
    {
        unchecked { ulong hash = 14695981039346656037UL; foreach (char c in value) { hash ^= c; hash *= 1099511628211UL; } return (long)hash; }
    }

    // The reward for every win count at one pace, for the native rewards list (season reward levels). Preview only: the paid
    // reward is computed at the end of the run with the run's own pack set.
    public IReadOnlyList<ArenaReward> RewardTable(string tierId, string packType)
    {
        string key = tierId + "|" + packType;
        lock (rewardTables)
        {
            if (!rewardTables.TryGetValue(key, out var table))
                rewardTables[key] = table = Enumerable.Range(0, MaxWins + 1).Select(wins => Reward(null, wins, tierId, packType)).ToList().AsReadOnly();
            return table;
        }
    }
    private readonly Dictionary<string, IReadOnlyList<ArenaReward>> rewardTables = new Dictionary<string, IReadOnlyList<ArenaReward>>();
    internal static string PreviewPackType => FairPackRules.PackTypes.Contains(FairPackRules.Standard) ? FairPackRules.Standard : FairPackRules.PackTypes.FirstOrDefault();

    public ArenaReward Reward(string runId, int wins, string tierId, string packType)
    {
        if (wins < 0 || wins > MaxWins || !FairPackRules.PackTypes.Contains(packType))
            throw new InvalidOperationException("Invalid Arena reward inputs.");
        var row = rewards[wins]; var tier = GrindTiers.Find(tierId);
        return new ArenaReward { RunId = runId, Wins = wins, Gold = tier.Gold(row[1]), Dust = tier.Dust(row[2]),
            PackTypes = Enumerable.Repeat(packType, row[0]).ToList() };
    }
}

public sealed class DraftBotResult
{
    public string Hero;
    public LegendaryGroup LegendaryGroup;
    public List<string> Deck = new List<string>();
    public double Quality;
    public double Synergy;
}

public static class DraftBot
{
    private static readonly int[] AggroCurve = { 1, 5, 8, 7, 4, 3, 1, 1 };
    private static readonly int[] MidrangeCurve = { 1, 3, 6, 6, 5, 4, 2, 3 };
    private static readonly int[] ControlCurve = { 1, 2, 5, 5, 5, 4, 3, 5 };
    private static readonly string[] ValueKeywords = { "draw", "discover", "damage", "destroy", "rush", "taunt", "divine shield", "lifesteal", "summon" };

    public static DraftBotResult Draft(long seed, double skill) => Draft(seed, skill, DraftRules.Arena().HeroOffers(seed)[0]);

    internal static DraftBotResult Draft(long seed, double skill, string hero)
    {
        if (double.IsNaN(skill) || skill < 0 || skill > 1) throw new ArgumentOutOfRangeException(nameof(skill));
        var rules = DraftRules.Arena();
        if (!rules.HeroOffers(seed).Contains(hero)) throw new ArgumentException("Hero was not offered.", nameof(hero));

        var offers = rules.Offers(seed, 1, hero, Array.Empty<string>());
        // Sample the weighted offer uniformly so every curated group can anchor a draft at every skill.
        string legendary = offers[StableSeed.Index(StableSeed.Derive(seed, 1, 0x424f54), offers.Count)];
        var group = rules.GroupFor(legendary);
        var result = new DraftBotResult { Hero = hero, LegendaryGroup = group };
        result.Deck.Add(legendary);
        result.Deck.AddRange(group.Cards);
        result.Quality = result.Deck.Select(Cards.FromId).Sum(CardValue);
        for (int slot = 2; slot <= rules.MaxSlot; slot++)
        {
            var cards = result.Deck.Select(Cards.FromId).ToArray();
            var choices = rules.Offers(seed, slot, result.Hero, result.Deck)
                .Select(Cards.FromId).OrderByDescending(card => Score(card, cards, group, skill))
                .ThenBy(card => card.Id, StringComparer.Ordinal).ToArray();
            int index = StableSeed.Index(StableSeed.Derive(seed, slot, 0x424f54), 10000) < (1 - skill) * 8000 ? 1 : 0;
            var chosen = choices[index];
            result.Deck.Add(chosen.Id);
            // Use the same rubric for every draft, regardless of the skill that made the picks.
            result.Quality += Score(chosen, cards, group, 1);
            result.Synergy += SynergyScore(chosen, group.Synergy);
        }
        result.Quality /= rules.DeckSize;
        result.Synergy /= rules.MaxSlot - 1;
        return result;
    }

    internal static double Score(EngineCard card, IReadOnlyList<EngineCard> deck, LegendaryGroup group, double skill)
    {
        var synergy = group.Synergy;
        int[] target = synergy.Curve == ArenaDraftCurve.Aggro ? AggroCurve
            : synergy.Curve == ArenaDraftCurve.Control ? ControlCurve : MidrangeCurve;
        int bucket = ManaBucket(card);
        double pressure = deck.Count(c => ManaBucket(c) == bucket) - target[bucket] * (deck.Count + 1) / 30.0;
        return CardValue(card) + skill * SynergyScore(card, synergy) - (0.25 + 0.25 * skill) * pressure;
    }

    internal static double SynergyScore(EngineCard card, LegendaryGroupSynergy synergy)
    {
        double value = synergy.CardType == card.Type ? 0.35 : 0;
        if (synergy.Races.Any(card.IsRace)) value += 1.2;
        string cardText = card.Text ?? "";
        // Some keywords have engine tags. The printed wording covers mechanics without a shared tag.
        if (synergy.Keywords.Any(keyword => HasKeyword(card, cardText, keyword))) value += 0.85;
        return value;
    }

    private static bool HasKeyword(EngineCard card, string cardText, string keyword)
    {
        // The curated file splits "Choose One" into two tokens.
        if (keyword == "One") return false;
        if (keyword == "Choose") keyword = "Choose One";
        if (Enum.TryParse(keyword.Replace(' ', '_'), true, out GameTag tag) && card[tag] > 0) return true;
        return Regex.IsMatch(cardText, @"\b" + Regex.Escape(keyword) + @"\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static int ManaBucket(EngineCard card) => Math.Max(0, Math.Min(7, card.Cost));

    private static double CardValue(EngineCard card)
    {
        double value = card.Type == CardType.MINION ? (card.ATK + card.Health) / (double)(card.Cost + 1)
            : card.Type == CardType.WEAPON ? (card.ATK * card[GameTag.DURABILITY] + 1.0) / (card.Cost + 1) : 1.5 + ManaBucket(card) * 0.08;
        string text = (card.Text ?? "").ToLowerInvariant();
        foreach (string keyword in ValueKeywords)
            if (text.Contains(keyword)) value += 0.35;
        return value;
    }
}
