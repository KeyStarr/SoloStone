#if ENGINE_SOURCE
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using EngineCard = SabberStoneCore.Model.Card;

// Builds decks nobody wrote down, from the cards of one era. A brew picks a theme its class can support (a tribe, a
// mechanic, or plain good cards), then adds the best card for the deck so far until it has 30: printed strength, what the
// era's known decks play, the theme, the mana curve, and enough removal and card draw.
// Pure and deterministic per seed; reads card definitions only.
public static class EraBrewer
{
    private sealed class Theme
    {
        public string Name;
        public DeckArchetype Archetype;
        public Func<Facts, bool> Member;
        public Regex Payoff;              // text that rewards playing members; null = no synergy
    }

    private sealed class Facts
    {
        public EngineCard Card;
        public string Text;               // plain lower case
        public int Bucket;                // mana cost, 7 and up together
        public bool Removal, Draw, Clear;  // Clear: wipes its own side too
        public bool Dead;                 // a printed deck condition the brewer never builds for
        public double Strength;
        public HashSet<string> Rewards;   // names of the themes this card pays off
    }

    private const RegexOptions Options = RegexOptions.CultureInvariant;
    private static Regex Words(string pattern) => new Regex(@"\b(?:" + pattern + @")\b", Options);

    private static Theme Tribe(string name, DeckArchetype archetype, Race race, string words) =>
        new Theme { Name = name, Archetype = archetype, Member = f => f.Card.IsRace(race), Payoff = Words(words) };
    private static Theme Mechanic(string name, DeckArchetype archetype, Func<Facts, bool> member, string payoff) =>
        new Theme { Name = name, Archetype = archetype, Member = member, Payoff = Words(payoff) };
    private static bool Has(Facts f, GameTag tag) => f.Card[tag] > 0;
    private static bool Minion(Facts f) => f.Card.Type == CardType.MINION;

    private static readonly Theme[] Themes =
    {
        Tribe("Murloc", DeckArchetype.Aggro, Race.MURLOC, "murlocs?"),
        Tribe("Pirate", DeckArchetype.Aggro, Race.PIRATE, "pirates?"),
        Tribe("Beast", DeckArchetype.Midrange, Race.BEAST, "beasts?"),
        Tribe("Mech", DeckArchetype.Tempo, Race.MECHANICAL, "mechs?"),
        Tribe("Dragon", DeckArchetype.Midrange, Race.DRAGON, "dragons?"),
        Tribe("Demon", DeckArchetype.Midrange, Race.DEMON, "demons?"),
        Tribe("Elemental", DeckArchetype.Midrange, Race.ELEMENTAL, "elementals?"),
        Tribe("Totem", DeckArchetype.Tempo, Race.TOTEM, "totems?"),
        Mechanic("Deathrattle", DeckArchetype.Midrange, f => Minion(f) && Has(f, GameTag.DEATHRATTLE), "deathrattles|deathrattle minions?|minions? with deathrattle|deathrattle cards?"),
        Mechanic("Battlecry", DeckArchetype.Midrange, f => Minion(f) && Has(f, GameTag.BATTLECRY), "battlecries|battlecry minions?|minions? with battlecry|battlecry cards?"),
        Mechanic("Secret", DeckArchetype.Tempo, f => Has(f, GameTag.SECRET), "secrets?"),
        Mechanic("Divine Shield", DeckArchetype.Tempo, f => Minion(f) && Has(f, GameTag.DIVINE_SHIELD), "divine shields?|loses? divine shield"),
        Mechanic("Taunt", DeckArchetype.Control, f => Minion(f) && Has(f, GameTag.TAUNT), "taunt minions?|minions? with taunt|taunts"),
        Mechanic("Rush", DeckArchetype.Tempo, f => Minion(f) && Has(f, GameTag.RUSH), "rush minions?|minions? with rush"),
        Mechanic("Overload", DeckArchetype.Midrange, f => Has(f, GameTag.OVERLOAD), "overloaded|mana crystals? locked|cards? with overload|overload cards?"),
        Mechanic("Armor", DeckArchetype.Control, f => Regex.IsMatch(f.Text, @"gain \d+ armor", Options), "you have armor|your armor|armor you have|for each armor|whenever you gain armor|have \\d+ or more armor"),
        Mechanic("Jade", DeckArchetype.Midrange, f => f.Text.Contains("jade golem"), "jade golems?"),
        Mechanic("Recruit", DeckArchetype.Aggro, f => f.Text.Contains("silver hand recruit"), "silver hand recruits?"),
        Mechanic("Spell", DeckArchetype.Tempo, f => f.Card.Type == CardType.SPELL && f.Card.Cost <= 4,
            "(?:after|whenever|each time) you cast a spell|you cast a spell|spell damage \\+\\d|your spells cost|for each spell|spells you(?:'ve| have) cast|your spells"),
        Mechanic("Handbuff", DeckArchetype.Midrange, f => Minion(f) && f.Card.Cost <= 5, "minions? in your hand"),
        Mechanic("Token", DeckArchetype.Aggro, f => Regex.IsMatch(f.Text, @"\bsummon (?:two|three|four|five|2|3|4|5|an?)\b", Options) && f.Card.Cost <= 5,
            "your minions (?:have|gain)|give your (?:other )?minions|your other minions|all friendly minions|for each (?:other )?friendly minion"),
        Mechanic("Healing", DeckArchetype.Control, f => Regex.IsMatch(f.Text, @"restore #?\d+ health|lifesteal", Options), "is healed|you(?:'ve| have)? restored?|overheal|healing|healed"),
        Mechanic("Hero Attack", DeckArchetype.Aggro, f => f.Card.Type == CardType.WEAPON || Regex.IsMatch(f.Text, @"your hero (?:has )?\+\d+ attack|give your hero", Options),
            "your hero attack(?:s|ed)?|your hero has attacked|your weapon|you have a weapon|weapon equipped"),
        new Theme { Name = "Aggro", Archetype = DeckArchetype.Aggro }, new Theme { Name = "Midrange", Archetype = DeckArchetype.Midrange },
        new Theme { Name = "Control", Archetype = DeckArchetype.Control }
    };

    // Cards that do little without a deck built for them. Galakrond, C'Thun and quest decks are left to the period lists.
    private static readonly Regex Conditions = new Regex(@"no duplicates|only (?:even|odd)|your (?:starting )?deck|start of (?:the )?game|quest|galakrond|invoke|c'thun|whizbang|"
        + @"if you(?:'ve| have) (?:played|cast|spent|drawn|summoned|restored|discarded)|for the rest of the game|can't attack|both players|your opponent(?: draws| gains|'s side| gets)|"
        + @"discard|destroy your|lose \d+ (?:health|mana)|deal \$?\d+ damage to your hero|all minions in your hand, deck|cards? in your deck|secret agent", Options);
    private static readonly Regex WipesBoard = new Regex(@"(?:destroy|damage to) all (?:other )?minions|damage to all characters|return all minions", Options);
    private static readonly Regex HurtsItself = new Regex(@"damage to (?:this minion|itself|himself|herself)", Options);

    // Copies wanted per mana cost (0, 1, ... 6, 7 and up), 30 in all.
    private static int[] Curve(DeckArchetype archetype) =>
        archetype == DeckArchetype.Aggro ? new[] { 1, 7, 9, 6, 4, 2, 1, 0 }
        : archetype == DeckArchetype.Tempo ? new[] { 1, 5, 8, 6, 5, 3, 1, 1 }
        : archetype == DeckArchetype.Control ? new[] { 0, 3, 7, 5, 5, 4, 3, 3 }
        : new[] { 0, 4, 8, 6, 5, 4, 2, 1 };

    // How often the known decks play each card, counting decks of nearby eras less: the best evidence for a card's power.
    public static IReadOnlyDictionary<string, double> Staples(string json, string eraId)
    {
        int index = EraCatalog.Required(eraId).Index;
        var uses = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (object value in NpcWorldJson.List(NpcWorldJson.Object(NpcWorldJson.Parse(json)), "decks"))
        {
            var row = NpcWorldJson.Object(value);
            int distance = NpcWorldJson.Strings(row, "eras", true).Min(id => Math.Abs(EraCatalog.Required(id).Index - index));
            foreach (string card in NpcWorldJson.Object(row["cards"]).Keys)
            {
                uses.TryGetValue(card, out double sum);
                uses[card] = sum + 1.0 / (1 + distance);
            }
        }
        return uses;
    }

    // count decks of different themes for one class. Fewer only if the era cannot fill a deck.
    // The first `ranked` decks play the ladder, the next `casual` ones only the Casual queue.
    public static IReadOnlyList<NpcDeckEntry> Brew(string eraId, string hero, int ranked, int casual, int seed, IReadOnlyDictionary<string, double> staples)
    {
        var heroClass = LocalDecks.HeroClass(hero);
        var pool = EraCatalog.CardsOf(eraId).Where(card => card.Implemented && LocalDecks.IsAllowedInDeck(card, heroClass))
            .Select(Read).Where(facts => !facts.Dead).OrderBy(facts => facts.Card.Id, StringComparer.Ordinal).ToList();
        var rng = new NpcPopulationRandom(seed);
        var open = Themes.Select(theme => (theme, weight: Support(theme, pool, staples))).Where(row => row.weight > 0).ToList();
        var decks = new List<NpcDeckEntry>();
        while (decks.Count < ranked + casual && open.Count != 0)
        {
            int pick = rng.Weighted(open.Select(row => row.weight).ToArray());
            var theme = open[pick].theme;
            open.RemoveAt(pick);
            var cards = Build(theme, pool, StableSeed.Derive(seed, decks.Count, 0x42524557 /* BREW */), staples);
            if (cards == null) continue;
            string title = char.ToUpperInvariant(heroClass.ToString()[0]) + heroClass.ToString().Substring(1).ToLowerInvariant();
            if (heroClass == CardClass.DEMONHUNTER) title = "Demon Hunter";
            string name = "Homebrew " + theme.Name + " " + title;
            // The seed is part of the id: a later brew of the same theme is another deck, never this one changed.
            string slug = "brew-" + EraDecks.Slug(theme.Name + " " + title) + "-" + (seed & 0xffff).ToString("x4");
            decks.Add(new NpcDeckEntry(EraDecks.IdPrefix(eraId) + slug, 1, name, heroClass.ToString(), hero, "candidate:era-" + slug,
                decks.Count < ranked ? "admitted" : "casual", null,
                new NpcDeckTags(theme.Archetype, 4, 2, 0, 4, LadderBand.Bronze, LadderBand.Platinum), null, cards, Array.Empty<NpcDeckSideboard>()));
        }
        return decks;
    }

    // A theme needs enough members and rewards to come up every game. Plain decks always work.
    private static double Support(Theme theme, List<Facts> pool, IReadOnlyDictionary<string, double> staples)
    {
        if (theme.Payoff == null) return 1;
        int members = pool.Where(theme.Member).Sum(Copies), rewards = pool.Where(facts => facts.Rewards.Contains(theme.Name)).Sum(Copies);
        if (members < 12 || rewards < 4) return 0;
        // Class cards and cards the known decks play say the class really has this theme (a Beast Priest does not).
        int proven = pool.Count(facts => (theme.Member(facts) || facts.Rewards.Contains(theme.Name))
            && facts.Card.Class != CardClass.NEUTRAL && staples.ContainsKey(facts.Card.Id));
        return 0.1 + Math.Min(4, proven);
    }

    private static int Copies(Facts facts) => facts.Card.Rarity == Rarity.LEGENDARY ? 1 : 2;

    private static IReadOnlyList<NpcDeckCard> Build(Theme theme, List<Facts> pool, int seed, IReadOnlyDictionary<string, double> staples)
    {
        var curve = Curve(theme.Archetype);
        var counts = new int[curve.Length];
        int removalWanted = theme.Archetype == DeckArchetype.Control ? 10 : theme.Archetype == DeckArchetype.Aggro ? 5 : 7;
        int total = 0, legendaries = 0, removal = 0, draw = 0, members = 0, rewards = 0;
        var left = new List<(Facts facts, double value)>();
        for (int i = 0; i < pool.Count; i++)
        {
            var facts = pool[i];
            staples.TryGetValue(facts.Card.Id, out double uses);
            double taste = (StableSeed.Index(StableSeed.Derive(seed, i), 1000) / 1000.0 - 0.5) * 1.0;   // why two brewers differ
            double value = facts.Strength + (uses > 0 ? 1.0 + 0.5 * Math.Log(1 + uses, 2) : 0) + taste
                + (facts.Card.Class == CardClass.NEUTRAL ? 0 : 0.4);
            // A reward for something else this deck does not do.
            if (facts.Rewards.Any(name => name != theme.Name)) value -= 1.4;
            if (facts.Clear && curve[1] + curve[2] >= 13) value -= 1.5;   // a deck that wants its own early board
            left.Add((facts, value));
        }
        var cards = new List<NpcDeckCard>();
        while (total < 30)
        {
            int best = -1;
            double bestScore = double.NegativeInfinity;
            for (int i = 0; i < left.Count; i++)
            {
                var facts = left[i].facts;
                if (facts.Card.Rarity == Rarity.LEGENDARY && legendaries == 4) continue;
                double score = left[i].value;
                double room = curve[facts.Bucket] - counts[facts.Bucket];
                score += room > 0 ? 0.5 * Math.Min(1, room / 4) : -0.7 * (1 - room / 2);
                if (facts.Removal) score += removal < removalWanted ? 0.7 : -0.5;
                if (facts.Draw) score += draw < 4 ? 0.6 : -0.3;
                if (theme.Payoff != null)
                {
                    if (theme.Member(facts)) score += members < 14 ? 1.3 : 0.5;
                    if (facts.Rewards.Contains(theme.Name)) score += rewards < 6 ? 1.5 : 0.6;
                }
                if (score > bestScore) { bestScore = score; best = i; }
            }
            if (best < 0) return null;
            var chosen = left[best].facts;
            left.RemoveAt(best);
            int copies = Math.Min(Copies(chosen), 30 - total);
            cards.Add(new NpcDeckCard(chosen.Card.Id, copies));
            total += copies; counts[chosen.Bucket] += copies;
            if (chosen.Card.Rarity == Rarity.LEGENDARY) legendaries++;
            if (chosen.Removal) removal += copies;
            if (chosen.Draw) draw += copies;
            if (theme.Payoff != null && theme.Member(chosen)) members += copies;
            if (theme.Payoff != null && chosen.Rewards.Contains(theme.Name)) rewards += copies;
        }
        return cards.OrderBy(row => Cards.FromId(row.Id).Cost).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
    }

    private static readonly Dictionary<string, Facts> read = new Dictionary<string, Facts>(StringComparer.Ordinal);
    private static Facts Read(EngineCard card)
    {
        lock (read)
        {
            if (read.TryGetValue(card.Id, out var known)) return known;
            string text = Regex.Replace(Regex.Replace(card.Text ?? "", @"<[^>]+>|\[x\]|[$#]", ""), @"[\s_\u00a0]+", " ").ToLowerInvariant().Replace('\u2019', '\'');
            var roles = CardRoleClassifier.Classify(card.Id);
            var facts = new Facts {
                Card = card, Text = text, Bucket = Math.Max(0, Math.Min(7, card.Cost)),
                Removal = (roles.Auto & (AutoRole.Removal | AutoRole.Aoe | AutoRole.ImmediateClear)) != 0,
                Draw = (roles.Auto & AutoRole.Draw) != 0, Clear = WipesBoard.IsMatch(text), Dead = Conditions.IsMatch(text),
                Rewards = new HashSet<string>(StringComparer.Ordinal)
            };
            foreach (var theme in Themes)
                if (theme.Payoff != null && theme.Payoff.IsMatch(text)) facts.Rewards.Add(theme.Name);
            facts.Strength = Strength(facts);
            read.Add(card.Id, facts);
            return facts;
        }
    }

    // Printed strength around 0: a minion against the plain body of its cost, with text allowed to pay for missing stats.
    private static double Strength(Facts facts)
    {
        var card = facts.Card;
        bool text = facts.Text.Length != 0;
        if (card.Type == CardType.MINION)
        {
            double gap = card.ATK + card.Health - (2 * card.Cost + 1);
            if (card.ATK == 0) gap -= 2;
            double value = gap >= 0 ? 0.35 * Math.Min(3, gap) : (text ? 0.15 : 0.5) * Math.Max(-5, gap);
            if (text) value += 0.3;
            if (HurtsItself.IsMatch(facts.Text)) value -= 1.2;
            foreach (var tag in new[] { GameTag.DIVINE_SHIELD, GameTag.CHARGE, GameTag.RUSH, GameTag.LIFESTEAL, GameTag.TAUNT, GameTag.POISONOUS, GameTag.REBORN })
                if (card[tag] > 0) value += 0.2;
            return value;
        }
        if (card.Type == CardType.WEAPON) return 0.2 + 0.2 * (card.ATK * card[GameTag.DURABILITY] - card.Cost * 1.5);
        return card.Type == CardType.HERO || facts.Removal || facts.Draw ? 0.3 : -0.3;
    }
}
#endif
