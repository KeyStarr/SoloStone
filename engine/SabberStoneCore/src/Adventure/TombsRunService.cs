// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: the run (save subkeys, loadout, eight bosses with two taverns, rewards, the Plague Lords' persistent Health, the
// unlock counters). Written for SoloStone on the Dalaran Heist's run service (DungeonRunService, whose save subkeys and settlement
// order it follows) and the public wiki's rules (hearthstone.wiki.gg: Tombs of Terror, Plague Lords, Bazaar Bob). OpenHS Server has
// no run rules for this adventure.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SabberStoneCore.Adventure
{
    /// <summary>The four Plague Lords and the explorers' final stand, with separate normal and heroic saves.</summary>
    internal sealed class TombsRunService
    {
        internal const int Normal = 318, Heroic = 380;
        // The client's Scenario ids: chapters one to five, and Bazaar Bob's tavern.
        private const int FirstChapterScenario = 3428, FirstHeroicScenario = 3433, Chapters = 4, TavernScenario = 3438, HeroicTavernScenario = 3439;
        private const int Defeated = 13, Deck = 14, Class = 15, Fought = 18, Next = 19, LootA = 23, LootB = 24, LootC = 25,
            Treasure = 26, LootHistory = 80, Active = 81, LostTo = 100, PickLoot = 101, PickTreasure = 102,
            BossHealth = 123, Health = 130, HeroId = 155, PowerId = 156, SeenComplete = 168, FirstTavern = 227,
            SecondTavern = 228, SelectPower = 236, SelectDeck = 237, SelectScenario = 238, SelectClass = 239,
            Anomaly = 243, SelectAnomaly = 246, BossWins = 248, RunWins = 249, Override = 266, PowerWingWins = 299,
            DeckWingWins = 304, HeroWingWins = 309, EnchantSlots = 368, EnchantIds = 369, Food = 370,
            Scenario = 375, Power = 376, AnomalyMode = 377, RunCounter = 409, FinalBossHealth = 439, SelectTreasure = 443,
            TreasureWingWins = 478, Retired = 662;
        private const string Host = "ULDA_BOSS_99h", VipMembership = "ULDA_011", StolenTitanSecrets = "ULDA_306", TeaTime = "ULDA_504";
        private const string BonusMana = "bonusMana", BonusDraws = "bonusDraws", LordDamage = "lordDamage", Escaped = "escaped";
        private static readonly string[] Twists = { "ULDA_801", "ULDA_802", "ULDA_804", "ULDA_803" }; // Murlocs, Madness, Death, Wrath
        // AdventureHeroPower's unlock counter and required value for each explorer's second and third power.
        private static readonly Dictionary<int, int> PowerUnlockValues = new Dictionary<int, int> {
            [314] = 100, [315] = 100, [316] = 300, [317] = 50, [318] = 30, [319] = 250, [320] = 50, [321] = 50 };
        /// <summary>Bosses whose Hero Power cannot be copied: with Stolen Titan Secrets in the deck they are not met (wiki).</summary>
        private static readonly HashSet<string> NoCopyBosses =
            new HashSet<string> { "ULDA_BOSS_62h", "ULDA_BOSS_58h", "ULDA_BOSS_20h", "ULDA_BOSS_14h", "ULDA_BOSS_52h" };

        /// <summary>An explorer: the hero card, the class's boss-win subkey (run wins are the next one), the two unlock counters of
        /// the second and third Hero Power, the Plague Lord damage and "different Plague Lords" subkeys, the signature treasures
        /// (wiki Tombs of Terror, Heroes and Signature Treasures) and the "random deck" marker card.</summary>
        private sealed class Explorer
        {
            public string Hero, RandomDeck;
            public int Wins, PlagueDamage, PlagueLords;
            public (int Subkey, AdventureCounter Counter)[] Counters;
            public string[] Treasures;
            public string[] Powers => new[] { Hero + "_HP1", Hero + "_HP2", Hero + "_HP3" };
        }

        private static readonly Dictionary<CardClass, Explorer> Explorers = new Dictionary<CardClass, Explorer>
        {
            [CardClass.MAGE] = new Explorer { Hero = "ULDA_Reno", RandomDeck = "ULDA_901", Wins = 98, PlagueDamage = 487, PlagueLords = 491,
                Counters = new[] { (318, AdventureCounter.CombosActivated), (319, AdventureCounter.SpellDamageDealt) },
                Treasures = new[] { "ULDA_203", "ULDA_201", "ULDA_204", "ULDA_016", "ULDA_021", "ULDA_206", "ULDA_207" } },
            [CardClass.PALADIN] = new Explorer { Hero = "ULDA_Finley", RandomDeck = "ULDA_902", Wins = 82, PlagueDamage = 489, PlagueLords = 493,
                Counters = new[] { (320, AdventureCounter.OneHealthMinionsSummoned), (321, AdventureCounter.ManaCrystalsOverloaded) },
                Treasures = new[] { "ULDA_502", "ULDA_501", "ULDA_505", "ULDA_015", "ULDA_020", "ULDA_507", "ULDA_010" } },
            [CardClass.DRUID] = new Explorer { Hero = "ULDA_Elise", RandomDeck = "ULDA_900", Wins = 86, PlagueDamage = 488, PlagueLords = 492,
                Counters = new[] { (314, AdventureCounter.SpellsCast), (315, AdventureCounter.ArmorGained) },
                Treasures = new[] { "ULDA_303", "ULDA_305", "ULDA_003", "ULDA_017", "ULDA_022", "ULDA_302", "ULDA_304" } },
            [CardClass.HUNTER] = new Explorer { Hero = "ULDA_Brann", RandomDeck = "ULDA_903", Wins = 96, PlagueDamage = 486, PlagueLords = 490,
                Counters = new[] { (316, AdventureCounter.DamageToEnemyHero), (317, AdventureCounter.WeaponAttacks) },
                Treasures = new[] { "ULDA_401", "ULDA_402", "ULDA_404", "ULDA_018", "ULDA_023", "ULDA_002", "ULDA_405" } },
        };

        private sealed class Save
        {
            public int Version = 1;
            public int Seed;
            public Dictionary<long, Run> Modes = new Dictionary<long, Run>();
        }

        private sealed class Run
        {
            public Dictionary<long, long[]> Keys = new Dictionary<long, long[]>();
            public int Seed;
            public string[] Bosses = Array.Empty<string>();
            public bool Prepared;
            public HashSet<string> Settled = new HashSet<string>();
            /// <summary>Run state the client has no subkey for: the next boss's bonuses, damage waiting for the Plague Lord, …</summary>
            public Dictionary<string, long> Extra = new Dictionary<string, long>();
            /// <summary>Bosses already met in this run (a boss left with the Hearthstone is not met again).</summary>
            public HashSet<string> Met = new HashSet<string>();

            public long[] Many(long key) => Keys.TryGetValue(key, out var array) ? array : Array.Empty<long>();
            public long One(long key) => Many(key).FirstOrDefault();
            public void Put(long key, params long[] values) => Keys[key] = values;
            public void Append(long key, params long[] values) => Put(key, Many(key).Concat(values).ToArray());
            public long Get(string name) => Extra.TryGetValue(name, out long value) ? value : 0;
            public Run Copy() => new Run { Keys = new Dictionary<long, long[]>(Keys), Seed = Seed, Bosses = (string[])Bosses.Clone(),
                Prepared = Prepared, Settled = new HashSet<string>(Settled), Extra = new Dictionary<string, long>(Extra),
                Met = new HashSet<string>(Met) };
            public bool SameState(Run other) => Prepared == other.Prepared && Seed == other.Seed && Bosses.SequenceEqual(other.Bosses) &&
                Settled.SetEquals(other.Settled) && Met.SetEquals(other.Met) && Extra.Count == other.Extra.Count &&
                Extra.All(p => other.Extra.TryGetValue(p.Key, out long value) && value == p.Value);
        }

        private readonly IAdventureClientData client;
        private readonly TombsCatalog catalog;
        private readonly Action<string> persist;
        private Save state;

        /// <param name="saved">this service's own state as it last handed it to <paramref name="persist"/> (null or empty: none)</param>
        /// <param name="persist">stores the complete state; throws when it cannot (the change is then not made)</param>
        internal TombsRunService(string saved, Action<string> persist, IAdventureClientData client, string dataDirectory)
        {
            this.persist = persist ?? throw new ArgumentNullException(nameof(persist));
            this.client = client ?? throw new ArgumentNullException(nameof(client));
            catalog = new TombsCatalog(dataDirectory ?? throw new ArgumentNullException(nameof(dataDirectory)));
            if (!string.IsNullOrWhiteSpace(saved))
            {
                try
                {
                    state = ReadSave(saved);
                    if (state?.Version != 1 || state.Modes == null || state.Modes.Any(pair => !Known(pair.Key) || !Valid(pair.Value)))
                        throw new SerializationException("Invalid Tombs of Terror save layout.");
                }
                catch (Exception ex) when (ex is SerializationException || ex is System.Xml.XmlException ||
                    ex is ArgumentException || ex is FormatException || ex is OverflowException)
                {
                    Console.Error.WriteLine("[adventure] Resetting unreadable Tombs of Terror run save: " + ex.Message);
                    state = null;
                }
            }
            state ??= new Save { Seed = Guid.NewGuid().GetHashCode() };
        }

        // The save through AdventureJson: the game's Mono cannot run DataContractJsonSerializer (see AdventureJson).
        private static string WriteSave(Save save) => AdventureJson.ObjectOf(
            ("Modes", AdventureJson.ArrayOf(save.Modes.OrderBy(p => p.Key).Select(p => AdventureJson.ObjectOf(
                ("Key", AdventureJson.Number(p.Key)), ("Value", WriteRun(p.Value)))))),
            ("Seed", AdventureJson.Number(save.Seed)),
            ("Version", AdventureJson.Number(save.Version)));

        private static string WriteRun(Run run) => AdventureJson.ObjectOf(
            ("Bosses", AdventureJson.ArrayOf(run.Bosses.Select(AdventureJson.Quote))),
            ("Extra", AdventureJson.ArrayOf(run.Extra.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => AdventureJson.ObjectOf(
                ("Key", AdventureJson.Quote(p.Key)), ("Value", AdventureJson.Number(p.Value)))))),
            ("Keys", AdventureJson.ArrayOf(run.Keys.OrderBy(p => p.Key).Select(p => AdventureJson.ObjectOf(
                ("Key", AdventureJson.Number(p.Key)), ("Value", AdventureJson.ArrayOf(p.Value.Select(AdventureJson.Number))))))),
            ("Met", AdventureJson.ArrayOf(run.Met.OrderBy(id => id, StringComparer.Ordinal).Select(AdventureJson.Quote))),
            ("Prepared", AdventureJson.Bool(run.Prepared)),
            ("Seed", AdventureJson.Number(run.Seed)),
            ("Settled", AdventureJson.ArrayOf(run.Settled.OrderBy(id => id, StringComparer.Ordinal).Select(AdventureJson.Quote))));

        private static Save ReadSave(string json)
        {
            var root = AdventureJson.Object(AdventureJson.Parse(json));
            var save = new Save { Version = AdventureJson.IntOr(root, "Version"), Seed = AdventureJson.IntOr(root, "Seed") };
            foreach (var row in AdventureJson.ArrayOr(root, "Modes").Select(AdventureJson.Object))
            {
                var obj = AdventureJson.Object(AdventureJson.Member(row, "Value"));
                var run = new Run
                {
                    Seed = AdventureJson.IntOr(obj, "Seed"),
                    Prepared = AdventureJson.BoolOr(obj, "Prepared"),
                    Bosses = AdventureJson.ArrayOr(obj, "Bosses").Select(AdventureJson.String).ToArray(),
                    Settled = new HashSet<string>(AdventureJson.ArrayOr(obj, "Settled").Select(AdventureJson.String)),
                    Met = new HashSet<string>(AdventureJson.ArrayOr(obj, "Met").Select(AdventureJson.String))
                };
                foreach (var pair in AdventureJson.ArrayOr(obj, "Keys").Select(AdventureJson.Object))
                    run.Keys[AdventureJson.Long(AdventureJson.Member(pair, "Key"))] =
                        AdventureJson.Array(AdventureJson.Member(pair, "Value")).Select(AdventureJson.Long).ToArray();
                foreach (var pair in AdventureJson.ArrayOr(obj, "Extra").Select(AdventureJson.Object))
                    run.Extra[AdventureJson.String(AdventureJson.Member(pair, "Key")) ?? throw new SerializationException("Unnamed run value.")] =
                        AdventureJson.Long(AdventureJson.Member(pair, "Value"));
                save.Modes[AdventureJson.Long(AdventureJson.Member(row, "Key"))] = run;
            }
            return save;
        }

        internal static bool Known(long key) => key == Normal || key == Heroic;
        private static long Dbf(string id) => Cards.FromId(id).AssetId;
        private static Card CardAt(long id) => id > 0 && id <= int.MaxValue ? Cards.FromAssetId((int)id) : null;
        private static Random RandomFor(int seed, long stage, int purpose) =>
            new Random(unchecked(seed * 397 ^ (int)stage * 7919 ^ purpose * 104729));
        private static SubkeyChanges Empty(long key) => new SubkeyChanges { AdventureDataKey = key,
            Changed = new Dictionary<long, long[]>(), Removed = Array.Empty<long>() };
        private static int ChapterOf(long scenario)
        {
            int first = scenario >= FirstHeroicScenario ? FirstHeroicScenario : FirstChapterScenario;
            return scenario >= first && scenario < first + Chapters ? (int)(scenario - first) + 1 : 0;
        }

        private static int TavernFor(long key) => key == Heroic ? HeroicTavernScenario : TavernScenario;

        private static bool Valid(Run run)
        {
            if (run?.Keys == null || run.Settled == null || run.Bosses == null || run.Keys.Values.Any(v => v == null)) return false;
            run.Extra ??= new Dictionary<string, long>();
            run.Met ??= new HashSet<string>();
            if (run.One(Active) == 0) return !run.Prepared;
            if (TombsFinale.IsScenario(run.One(Scenario)))
                return run.One(Active) == 1 && run.Bosses.SequenceEqual(new[] { TombsFinale.BossId })
                    && run.One(Next) == Dbf(TombsFinale.BossId) && run.Many(Defeated).Length == 0;
            int wins = run.Many(Defeated).Length;
            return run.One(Active) == 1 && ChapterOf(run.One(Scenario)) != 0 && run.Bosses.Length == TombsCatalog.Levels &&
                wins < TombsCatalog.Levels && Explorers.TryGetValue((CardClass)run.One(Class), out var explorer) &&
                CardAt(run.One(HeroId))?.Id == explorer.Hero && CardAt(run.One(PowerId))?.Type == CardType.HERO_POWER &&
                run.Many(Deck).All(id => id >= 0 && id <= int.MaxValue) &&
                run.One(Health) >= int.MinValue && run.One(Health) <= int.MaxValue &&
                run.Many(EnchantSlots).All(slot => slot > 0 && slot <= run.Many(Deck).Length) &&
                run.Many(EnchantIds).All(id => id > 0 && id <= int.MaxValue) &&
                run.Many(EnchantSlots).Length == run.Many(EnchantIds).Length &&
                run.Bosses.All(id => Cards.TryGetById(id, out var boss) && boss.Type == CardType.HERO) &&
                CardAt(run.One(Next))?.Type == CardType.HERO;
        }

        // ---------------------------------------------------------------- state

        private static int[] CompletedWings(Run run) => Enumerable.Range(1, Chapters)
            .Where(chapter => run.Many(HeroWingWins + chapter - 1).Length > 0).ToArray();

        private void Previews(Run run, long key)
        {
            var random = RandomFor(state.Seed, run.One(RunCounter), (int)key);
            var completed = CompletedWings(run);
            run.Put(Next, Enumerable.Range(1, 5).Select(chapter =>
            {
                string id = catalog.Preview(chapter, key == Heroic, random, completed);
                return id == null ? 0L : Dbf(id);
            }).ToArray());
        }

        private static long[] LordHealth(Run run)
        {
            var saved = run.Many(FinalBossHealth);
            return Enumerable.Range(0, 5).Select(i => i < saved.Length && saved[i] > 0 && saved[i] <= TombsCatalog.PlagueLordHealth
                ? saved[i] : TombsCatalog.PlagueLordHealth).ToArray();
        }

        private Run Begin(long key)
        {
            if (state.Modes.TryGetValue(key, out var run)) return run.Copy();
            run = new Run();
            Previews(run, key);
            run.Put(FinalBossHealth, LordHealth(run));
            return run;
        }

        // All mutation takes place on the draft. It is published only after the store accepts the complete state.
        private SubkeyChanges Commit(long key, Run draft)
        {
            state.Modes.TryGetValue(key, out var old);
            var diff = Empty(key);
            diff.Changed = draft.Keys.Where(p => old == null || !old.Keys.TryGetValue(p.Key, out var before) ||
                !before.SequenceEqual(p.Value)).ToDictionary(p => p.Key, p => (long[])p.Value.Clone());
            if (old != null && diff.Changed.Count == 0 && draft.SameState(old)) return diff;
            var next = new Save { Seed = state.Seed, Modes = new Dictionary<long, Run>(state.Modes) { [key] = draft } };
            persist(WriteSave(next));
            state = next;
            return diff;
        }

        internal IReadOnlyDictionary<long, long[]> ServerSubkeys(long key)
        {
            if (!Known(key)) return new Dictionary<long, long[]>();
            if (!state.Modes.ContainsKey(key)) Commit(key, Begin(key));
            return state.Modes[key].Keys.ToDictionary(p => p.Key, p => (long[])p.Value.Clone());
        }

        internal SubkeyChanges ClientWrote(long key, long subkey, long[] values)
        {
            if (!Known(key)) return Empty(key);
            var run = Begin(key);
            run.Put(subkey, (long[])(values ?? Array.Empty<long>()).Clone());
            long pick = run.One(subkey);
            if (run.One(Active) == 1)
            {
                if (subkey == Retired && pick == 1) End(run, key, 0, true);
                else if (subkey == PickLoot && pick >= 1 && pick <= 3)
                {
                    var bundle = run.Many(LootA + pick - 1);
                    if (bundle.Length == 4)
                    {
                        run.Append(Deck, bundle.Skip(1).ToArray());
                        run.Append(LootHistory, bundle[0]);
                        foreach (int k in new[] { LootA, LootB, LootC }) run.Put(k);
                    }
                }
                else if (subkey == PickTreasure && pick >= 1 && pick <= run.Many(Treasure).Length)
                {
                    run.Append(Deck, run.Many(Treasure)[(int)pick - 1]);
                    run.Put(Treasure);
                    AvoidNoCopyBoss(run, key);
                }
            }
            return Commit(key, run);
        }

        // ---------------------------------------------------------------- the next opponent

        private bool Owns(Run run, string cardId)
        {
            long dbf = Dbf(cardId);
            return run.Many(Deck).Contains(dbf);
        }

        private static void Show(Run run, long dbf, int health)
        {
            run.Put(Next, Enumerable.Repeat(dbf, 5).ToArray());
            run.Put(BossHealth, health);
        }

        /// <summary>The boss of the level after <paramref name="wins"/> wins becomes the next opponent: an ordinary boss at the
        /// level's Health, or on the last level the chapter's Plague Lord in the phase of the Health it has left.</summary>
        private void SetBoss(Run run, long key, int wins)
        {
            int chapter = ChapterOf(run.One(Scenario));
            if (wins < TombsCatalog.Levels - 1)
            {
                Show(run, Dbf(run.Bosses[wins]), catalog.BossHealth(wins + 1, key == Heroic));
                AvoidNoCopyBoss(run, key);
                return;
            }
            var all = LordHealth(run);
            // "Gnomebliterator": each cast of the run also hits the Plague Lord when it is fought (it cannot kill it outright).
            long waiting = run.Get(LordDamage);
            if (waiting > 0)
            {
                all[chapter - 1] = Math.Max(1, all[chapter - 1] - waiting);
                run.Extra.Remove(LordDamage);
                run.Put(FinalBossHealth, all);
            }
            int health = (int)all[chapter - 1];
            Show(run, Dbf(TombsCatalog.PhaseHero(catalog.PlagueLord(chapter), TombsCatalog.PhaseOf(health))), health);
        }

        /// <summary>With Stolen Titan Secrets in the deck the bosses whose Hero Power cannot be copied are not met: when one of
        /// them is next, another boss of the level takes its place (none left: it stays).</summary>
        private void AvoidNoCopyBoss(Run run, long key)
        {
            int wins = run.Many(Defeated).Length;
            if (run.One(Active) != 1 || run.One(Override) != 0 || wins >= TombsCatalog.Levels - 1 || wins >= run.Bosses.Length ||
                !NoCopyBosses.Contains(run.Bosses[wins]) || !Owns(run, StolenTitanSecrets)) return;
            Replace(run, key, wins, NoCopyBosses);
        }

        /// <summary>Another boss for the level after <paramref name="wins"/> wins, none met or scheduled in this run.</summary>
        private bool Replace(Run run, long key, int wins, IEnumerable<string> alsoAvoid = null)
        {
            var used = new HashSet<string>(run.Bosses.Concat(run.Met).Concat(alsoAvoid ?? Array.Empty<string>()));
            var random = RandomFor(run.Seed, wins * 31 + run.Met.Count, 7);
            string other = catalog.Replacement(ChapterOf(run.One(Scenario)), wins + 1, key == Heroic, random, used, CompletedWings(run));
            if (other == null) return false;
            run.Bosses[wins] = other;
            Show(run, Dbf(other), catalog.BossHealth(wins + 1, key == Heroic));
            return true;
        }

        private void SetTavern(Run run, long key)
        {
            var host = Cards.FromId(Host);
            run.Put(Override, TavernFor(key));
            Show(run, host.AssetId, host.Health);
        }

        // ---------------------------------------------------------------- starting a run

        private static MatchStart Unavailable(string message)
        {
            Console.Error.WriteLine("[adventure] Cannot prepare Tombs of Terror match: " + message);
            return null;
        }

        private string Start(Run run, long key, int scenarioId)
        {
            var cls = (CardClass)run.One(SelectClass);
            if (!Explorers.TryGetValue(cls, out var explorer)) return "unknown explorer class " + cls;
            if (!catalog.HasLoot(cls)) return "fewer than three eligible loot buckets for " + cls;
            int chapter = ChapterOf(scenarioId);
            if (chapter == 0 || !catalog.HasChapter(chapter)) return "chapter of scenario " + scenarioId + " is not playable";
            if (run.One(SelectScenario) != 0 && run.One(SelectScenario) != scenarioId) return "chapter selection differs from queue";
            if (run.One(SelectAnomaly) != 0) return "Anomaly Mode is a later stage";
            var hero = Cards.FromId(explorer.Hero);
            var power = CardAt(run.One(SelectPower));
            if (power == null || power.Type != CardType.HERO_POWER || !explorer.Powers.Contains(power.Id))
                return "invalid selected power " + run.One(SelectPower);
            if (!power.Implemented) return "the Hero Power " + power.Id + " has no working script";
            var treasure = CardAt(run.One(SelectTreasure));
            if (run.One(SelectTreasure) != 0 && (treasure == null || !explorer.Treasures.Contains(treasure.Id)))
                return "invalid signature treasure " + run.One(SelectTreasure);
            if (treasure != null && !treasure.Implemented) return "the signature treasure " + treasure.Id + " has no working script";

            long deckId = run.One(SelectDeck);
            if (deckId <= 0 || deckId > int.MaxValue) return "no starting deck selected";
            var chosen = client.DeckCards((int)deckId);
            if (chosen == null || chosen.Count == 0) return "client has no cards for deck " + deckId;
            long counter = checked(run.One(RunCounter) + 1);
            run.Seed = RandomFor(state.Seed, counter, scenarioId).Next();
            var random = RandomFor(run.Seed, 0, 1);
            bool randomDeck = chosen.Count == 1 && CardAt(chosen[0])?.Id == explorer.RandomDeck;
            var classes = new List<CardClass>();
            for (int value = 1, mask = hero[GameTag.MULTIPLE_CLASSES]; value <= 14; value++)
                if ((mask & (1 << (value - 1))) != 0) classes.Add((CardClass)value);
            if (classes.Count == 0) classes.Add(cls);
            var deck = randomDeck ? TombsCatalog.RandomStart(classes, random) : chosen.ToArray();
            if ((!randomDeck && chosen.Count == 1) || deck.Any(id => CardAt(id) == null)) return "invalid starting deck " + deckId;
            if (treasure != null) deck = deck.Concat(new[] { (long)treasure.AssetId }).ToArray();

            string preview = null;
            var previews = run.Many(Next);
            if (previews.Length >= chapter) preview = CardAt(previews[chapter - 1])?.Id;
            run.Bosses = catalog.BossSequence(chapter, key == Heroic, random, preview, CompletedWings(run)).ToArray();
            if (run.Bosses.Length != TombsCatalog.Levels) return "no complete implemented boss sequence for chapter " + chapter;
            run.Met = new HashSet<string>();
            run.Extra = new Dictionary<string, long>();
            run.Put(Active, 1); run.Put(RunCounter, counter); run.Put(Scenario, scenarioId);
            run.Put(HeroId, hero.AssetId); run.Put(PowerId, power.AssetId); run.Put(Power, power.AssetId);
            run.Put(Class, (int)cls); run.Put(Deck, deck); run.Put(Health, catalog.HeroStartHealth);
            foreach (int k in new[] { Defeated, Fought, LootA, LootB, LootC, Treasure, LootHistory, PickLoot, PickTreasure, EnchantSlots, EnchantIds })
                run.Put(k);
            foreach (int k in new[] { Override, LostTo, SeenComplete, Retired, Food, FirstTavern, SecondTavern, Anomaly, AnomalyMode })
                run.Put(k, 0);
            SetBoss(run, key, 0);
            return null;
        }

        private TombsFinaleExplorer FinaleExplorer(Run run, Explorer explorer, int deckId, Random random)
        {
            var powers = new List<string> { explorer.Powers[0] };
            for (int i = 0; i < explorer.Counters.Length; i++)
            {
                int counter = explorer.Counters[i].Subkey;
                if (run.One(counter) >= PowerUnlockValues[counter]) powers.Add(explorer.Powers[i + 1]);
            }
            var original = client.DeckCards(deckId + random.Next(3));
            var deck = original?.Select(id => CardAt(id)?.Id).Where(id => id != null).ToList();
            if (deck == null || deck.Count == 0) deck = catalog.FinaleDeck(explorer.Hero);
            var treasures = explorer.Treasures;
            deck.Add(treasures[0]);
            if (run.One(explorer.Wins) >= 5) deck.Add(treasures[1]);
            if (run.One(explorer.PlagueDamage) >= 50) deck.Add(treasures[2]);
            long chapterWins = run.One(explorer.Wins + 1);
            if (chapterWins >= 1) deck.Add(treasures[run.One(explorer.PlagueLords) >= 4 ? 4 : 3]);
            if (chapterWins >= 2) deck.Add(treasures[5]);
            if (chapterWins >= 3) deck.Add(treasures[6]);
            return new TombsFinaleExplorer { Hero = explorer.Hero, Powers = powers, Deck = deck };
        }

        private MatchStart PrepareFinale(Run run, long key, int scenarioId)
        {
            if (run.One(Active) == 1 && run.One(Scenario) != scenarioId)
                return Unavailable("finish the active chapter before entering the Sanctum");
            if (!Enumerable.Range(0, Chapters).All(wing => run.Many(HeroWingWins + wing).Length > 0))
                return Unavailable("defeat all four plague lords before entering the Sanctum");
            if (run.One(Active) == 0)
            {
                long counter = checked(run.One(RunCounter) + 1);
                run.Seed = RandomFor(state.Seed, counter, scenarioId).Next();
                run.Put(RunCounter, counter);
                run.Put(Active, 1);
                run.Put(Scenario, scenarioId);
                run.Put(Defeated);
                run.Put(Fought);
                run.Put(LostTo, 0);
                run.Put(SeenComplete, 0);
                run.Put(Retired, 0);
                run.Put(Override, 0);
                run.Bosses = new[] { TombsFinale.BossId };
                Show(run, Dbf(TombsFinale.BossId), TombsCatalog.PlagueLordHealth);
            }
            var random = RandomFor(run.Seed, 0, 8);
            var phases = Enumerable.Range(1, 2).Select(i =>
            {
                var (deck, extra) = catalog.PhaseDeck(TombsFinale.BossId, i, key == Heroic, random);
                return new BossPhase { HealthAtOrBelow = TombsCatalog.PhaseThresholds[i - 1],
                    HeroPowerCardId = "ULDA_BOSS_67p" + (i + 1), Deck = deck, ExtraCards = extra };
            }).ToArray();
            var setup = new MatchSetup { ScenarioId = scenarioId, Chapter = 5,
                PlayerHeroCardId = "ULDA_Explorers", PlayerHeroPowerCardId = "ULDA_Reno_HP1", PlayerStartHealth = 200,
                PlayerDeck = Array.Empty<string>(), BossHeroCardId = TombsFinale.BossId, BossHealth = TombsCatalog.PlagueLordHealth,
                BossHeroPowerCardId = "ULDA_BOSS_67p1", BossDeck = catalog.PhaseDeck(TombsFinale.BossId, 0, key == Heroic, random).Deck,
                BossPhases = phases, TombsFinaleParty = new[] { FinaleExplorer(run, Explorers[CardClass.MAGE], 2572, random),
                    FinaleExplorer(run, Explorers[CardClass.PALADIN], 2578, random), FinaleExplorer(run, Explorers[CardClass.DRUID], 2569, random),
                    FinaleExplorer(run, Explorers[CardClass.HUNTER], 2575, random) } };
            run.Prepared = true;
            return new MatchStart { Setup = setup, Changes = Commit(key, run) };
        }

        internal MatchStart PrepareMatch(long key, int scenarioId)
        {
            if (!Known(key)) return Unavailable($"unsupported key {key}");
            bool heroic = key == Heroic;
            int first = heroic ? FirstHeroicScenario : FirstChapterScenario;
            int finale = heroic ? TombsFinale.HeroicScenario : TombsFinale.Scenario;
            int tavernId = TavernFor(key);
            if (scenarioId != tavernId && (scenarioId < first || scenarioId > finale)) return Unavailable("scenario belongs to another adventure or difficulty");
            if (heroic && scenarioId != tavernId && Begin(Normal).Many(HeroWingWins + scenarioId - first).Length == 0)
                return Unavailable("complete this wing on normal before entering its heroic mission");
            var run = Begin(key);
            if (scenarioId == finale) return PrepareFinale(run, key, scenarioId);
            if (run.One(Active) != 1)
            {
                if (scenarioId == tavernId) return Unavailable("tavern requested outside a run");
                string error = Start(run, key, scenarioId);
                if (error != null) return Unavailable(error);
            }
            bool tavern = run.One(Override) == tavernId;
            if (scenarioId != (tavern ? tavernId : run.One(Scenario))) return Unavailable("unexpected encounter for current progress");
            int chapter = ChapterOf(run.One(Scenario));
            int wins = run.Many(Defeated).Length, level = wins + 1;
            var random = RandomFor(run.Seed, level * 13 + run.Met.Count, tavern ? 2 : 3);
            var boss = CardAt(run.One(Next));
            if (boss == null) return Unavailable("missing opponent");
            var setup = new MatchSetup { ScenarioId = scenarioId, IsTavern = tavern, PlayerHeroCardId = CardAt(run.One(HeroId)).Id,
                PlayerHeroPowerCardId = CardAt(run.One(PowerId)).Id, BossHeroCardId = boss.Id, BossHealth = (int)run.One(BossHealth),
                Chapter = chapter, BossesDefeated = wins, TavernUpgraded = Owns(run, VipMembership) };
            if (tavern) setup.BossDeck = new List<string>();
            else
            {
                var power = HeistPools.BossPower(boss.Id, heroic);
                if (power?.Implemented != true) return Unavailable("unimplemented boss power for " + boss.Id);
                setup.BossHeroPowerCardId = power.Id;
                if (Cards.TryGetById(Twists[chapter - 1], out var twist) && twist.Implemented) setup.PlotTwistCardId = twist.Id;
                setup.CountStats = true;
                setup.PlayerBonusMana = (int)run.Get(BonusMana);
                setup.PlayerExtraDraws = (int)run.Get(BonusDraws);
                if (level < TombsCatalog.Levels) setup.BossDeck = catalog.OpponentDeck(boss.Id, level, heroic, random);
                else
                {
                    string lord = catalog.PlagueLord(chapter);
                    int phase = TombsCatalog.PhaseOf(setup.BossHealth);
                    setup.BossDeck = catalog.PhaseDeck(lord, phase, heroic, random).Deck;
                    var later = new List<BossPhase>();
                    for (int next = phase + 1; next <= TombsCatalog.PhaseThresholds.Length; next++)
                    {
                        var (deck, extra) = catalog.PhaseDeck(lord, next, heroic, random);
                        later.Add(new BossPhase { HealthAtOrBelow = TombsCatalog.PhaseThresholds[next - 1], Deck = deck, ExtraCards = extra,
                            HeroPowerCardId = HeistPools.BossPower(TombsCatalog.PhaseHero(lord, next), heroic)?.Id });
                    }
                    setup.BossPhases = later;
                }
            }
            HeistDeckSave.Read(run.Keys, setup);
            if (tavern)
            {
                setup.PlayerStartHealth = Cards.FromId(setup.PlayerHeroCardId).Health;
                setup.PlayerPassives = Array.Empty<string>();
                setup.PlayerPassiveSlots = Array.Empty<int>();
            }
            run.Prepared = true;
            return new MatchStart { Setup = setup, Changes = Commit(key, run) };
        }

        // ---------------------------------------------------------------- settling a game

        internal SubkeyChanges Settle(long key, string matchId, MatchResult result)
        {
            if (!Known(key) || string.IsNullOrWhiteSpace(matchId) || result == null) return Empty(key);
            var run = Begin(key);
            if (!run.Prepared || run.One(Active) != 1 || !run.Settled.Add(matchId)) return Empty(key);
            run.Prepared = false;
            if (TombsFinale.IsScenario(run.One(Scenario)))
            {
                long boss = Dbf(TombsFinale.BossId);
                bool won = result.Outcome == MatchOutcomeKind.Won &&
                    !(result.DeckEdits ?? Array.Empty<DeckEdit>()).Any(e => e.Kind == DeckEditKind.EscapeToTavern);
                if (won)
                {
                    run.Put(Defeated, boss);
                    run.Put(HeroWingWins + Chapters, Dbf("ULDA_Explorers"));
                    run.Put(RunWins, run.One(RunWins) + 1);
                }
                End(run, key, won ? 0 : boss, false);
                return Commit(key, run);
            }
            bool tavern = run.One(Override) == TavernFor(key);
            int chapter = ChapterOf(run.One(Scenario)), wins = run.Many(Defeated).Length;
            bool lord = !tavern && wins == TombsCatalog.Levels - 1;
            long opponent = run.One(Next);
            var explorer = Explorers[(CardClass)run.One(Class)];
            var edits = result.DeckEdits ?? Array.Empty<DeckEdit>();
            var escape = result.Outcome == MatchOutcomeKind.Won ? edits.FirstOrDefault(e => e.Kind == DeckEditKind.EscapeToTavern) : null;
            if (!tavern) Count(run, explorer, result.Stats, lord);

            if (result.Outcome == MatchOutcomeKind.Tied)
            {
                // "Should a game end in a tie, the player will be given the chance to try the round again" (wiki): nothing but the
                // Plague Lord's Health changes.
                if (lord)
                {
                    KeepLordHealth(run, chapter, result.Stats?.BossHealth);
                    SetBoss(run, key, wins);
                }
                return Commit(key, run);
            }
            if (!tavern && escape == null) { run.Extra.Remove(BonusMana); run.Extra.Remove(BonusDraws); }
            if (result.Outcome != MatchOutcomeKind.Won)
            {
                run.Append(Fought, opponent);
                if (lord) KeepLordHealth(run, chapter, result.Stats?.BossHealth);
                End(run, key, opponent, false);
                return Commit(key, run);
            }

            ApplyEdits(run, result, edits);
            if (escape != null && !tavern)
            {
                // The Hearthstone: the fight is left for a tavern; afterwards another boss of this level is met (the Plague Lord
                // stays, with the Health it had).
                if (lord) KeepLordHealth(run, chapter, escape.Amount);
                else run.Met.Add(run.Bosses[wins]);
                run.Extra[Escaped] = 1;
                SetTavern(run, key);
            }
            else if (tavern) FinishTavern(run, key);
            else
            {
                run.Append(Fought, opponent);
                FinishBoss(run, key, opponent, explorer, chapter);
            }
            return Commit(key, run);
        }

        /// <summary>The run's deck changes go through the Dalaran Heist's deck settlement; the kinds that came with Tombs of Terror
        /// are the run's own.</summary>
        private static void ApplyEdits(Run run, MatchResult result, IReadOnlyList<DeckEdit> edits)
        {
            var deckEdits = edits.Where(e => e.Kind <= DeckEditKind.AddStartingHealth).ToArray();
            var deckResult = new MatchResult { Outcome = result.Outcome, DeckEdits = deckEdits };
            foreach (var replacement in HeistDeckSave.Settle(run.Keys, deckResult)) run.Put(replacement.Key, replacement.Value);
            foreach (var edit in edits)
                switch (edit.Kind)
                {
                    case DeckEditKind.SetHeroPower:
                        if (Cards.TryGetById(edit.CardId ?? "", out var power) && power.Type == CardType.HERO_POWER)
                        {
                            run.Put(PowerId, power.AssetId);
                            run.Put(Power, power.AssetId);
                        }
                        break;
                    case DeckEditKind.PlagueLordDamage:
                        if (edit.Amount > 0) run.Extra[LordDamage] = run.Get(LordDamage) + edit.Amount;
                        break;
                    case DeckEditKind.NextBossBonus:
                        if (edit.CardId == TeaTime) // "Gain 4 Mana Crystals and draw 2 extra cards for the next boss only."
                        {
                            run.Extra[BonusMana] = run.Get(BonusMana) + 4;
                            run.Extra[BonusDraws] = run.Get(BonusDraws) + 2;
                        }
                        break;
                }
        }

        /// <summary>The unlock counters: the explorer's two Hero Power conditions, and damage dealt to a Plague Lord.</summary>
        private static void Count(Run run, Explorer explorer, MatchStats stats, bool lord)
        {
            if (stats == null) return;
            foreach (var (subkey, counter) in explorer.Counters)
                if (stats.Counters != null && stats.Counters.TryGetValue((int)counter, out int amount) && amount > 0)
                    run.Put(subkey, run.One(subkey) + amount);
            if (lord && stats.BossDamageTaken > 0)
                run.Put(explorer.PlagueDamage, run.One(explorer.PlagueDamage) + Math.Min(stats.BossDamageTaken, (int)run.One(BossHealth)));
        }

        /// <summary>A Plague Lord keeps the damage it took: the Health it has left is what it starts the next fight with.</summary>
        private static void KeepLordHealth(Run run, int chapter, int? left)
        {
            if (left == null) return;
            var all = LordHealth(run);
            all[chapter - 1] = Math.Max(1, Math.Min(all[chapter - 1], left.Value));
            run.Put(FinalBossHealth, all);
            run.Put(BossHealth, all[chapter - 1]);
        }

        private void FinishTavern(Run run, long key)
        {
            int wins = run.Many(Defeated).Length;
            bool escaped = run.Get(Escaped) != 0;
            run.Extra.Remove(Escaped);
            if (!escaped) run.Put(wins == 3 ? FirstTavern : SecondTavern, 1);
            run.Put(Override, 0);
            foreach (int k in new[] { LootA, LootB, LootC, Treasure, PickLoot, PickTreasure }) run.Put(k);
            // After the Hearthstone a different boss of the level is met; with no other boss left, the same one.
            if (escaped && wins < TombsCatalog.Levels - 1 && Replace(run, key, wins)) return;
            SetBoss(run, key, wins);
        }

        private void FinishBoss(Run run, long key, long opponent, Explorer explorer, int chapter)
        {
            run.Append(Defeated, opponent);
            var fought = run.Many(Fought);
            if (fought.Length > 1 && CardAt(fought[fought.Length - 2])?.Id == Host) run.Append(LootHistory, 0);
            int count = run.Many(Defeated).Length;
            run.Met.Add(run.Bosses[count - 1]);
            run.Put(explorer.Wins, run.One(explorer.Wins) + 1); run.Put(BossWins, run.One(BossWins) + 1);
            if (count == TombsCatalog.Levels)
            {
                // The Plague Lord is beaten: the chapter is complete, and the next visit meets it at full Health again.
                int wing = chapter - 1;
                run.Put(explorer.Wins + 1, run.One(explorer.Wins + 1) + 1); run.Put(RunWins, run.One(RunWins) + 1);
                run.Append(PowerWingWins + wing, run.One(Power)); run.Append(DeckWingWins + wing, run.One(SelectDeck));
                run.Append(HeroWingWins + wing, run.One(HeroId));
                if (run.One(SelectTreasure) != 0) run.Append(TreasureWingWins + wing, run.One(SelectTreasure));
                long hero = run.One(HeroId);
                run.Put(explorer.PlagueLords, Enumerable.Range(0, Chapters).Count(w => run.Many(HeroWingWins + w).Contains(hero)));
                var all = LordHealth(run);
                all[wing] = TombsCatalog.PlagueLordHealth;
                run.Put(FinalBossHealth, all);
                End(run, key, 0, false);
                return;
            }
            run.Put(Health, run.One(Health) + catalog.HeroHealthPerWin);
            var cls = (CardClass)run.One(Class);
            var random = RandomFor(run.Seed, count, 4);
            var loot = catalog.Loot(cls, random);
            for (int i = 0; i < 3; i++) run.Put(LootA + i, loot[i]);
            var owned = run.Many(Deck).Select(id => CardAt(id)?.Id);
            run.Put(Treasure, catalog.TreasureOffer(count, owned, random).Select(Dbf).ToArray());
            run.Put(PickLoot); run.Put(PickTreasure);
            // "Between rounds 3 and 4 and rounds 5 and 6, the player will enter a Friendly Encounter with Bazaar Bob" (wiki).
            if ((count == 3 || count == 5) && Cards.TryGetById(Host, out var host) && host.Implemented) SetTavern(run, key);
            else SetBoss(run, key, count);
        }

        private void End(Run run, long key, long lostTo, bool retired)
        {
            run.Prepared = false;
            run.Extra = new Dictionary<string, long>();
            run.Met = new HashSet<string>();
            run.Put(Active, 0); run.Put(LostTo, lostTo); run.Put(Retired, retired ? 1 : 0);
            foreach (int k in new[] { SelectPower, SelectDeck, SelectScenario, SelectClass, SelectAnomaly, SelectTreasure, Override, SeenComplete })
                run.Put(k, 0);
            foreach (int k in new[] { Fought, LootA, LootB, LootC, Treasure, LootHistory, PickLoot, PickTreasure }) run.Put(k);
            run.Put(FinalBossHealth, LordHealth(run));
            Previews(run, key);
        }
    }
}
