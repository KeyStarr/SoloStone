// SPDX-License-Identifier: AGPL-3.0-only
// Run progression and save subkeys adapted from OpenHS Server, Lobby/HeistRuns.cs and HeistTavern.cs.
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
    /// <summary>The five chapters of the Dalaran Heist with separate Normal and Heroic runs.
    /// Tombs of Terror's keys (318, 380) are answered by <see cref="TombsRunService"/>, whose state travels inside this one's.</summary>
    public sealed class DungeonRunService : IDungeonRunService
    {
        private const int Normal = 55, Heroic = 344;
        private static readonly int[] Scenarios = { 3005, 3188, 3189, 3190, 3191 };
        private static readonly int[] HeroicScenarios = { 3328, 3329, 3330, 3331, 3332 };
        private static readonly string[] Twists = { "DALA_829", "DALA_832", "DALA_833", "DALA_831", "DALA_830" };
        private static int ChapterOf(long key, long scenario) => scenario >= 0 && scenario <= int.MaxValue
            ? Array.IndexOf(key == Heroic ? HeroicScenarios : Scenarios, (int)scenario) + 1 : 0;
        private static int TavernFor(long key) => key == Heroic ? 3359 : 3236;
        private static int EncounterCount(int chapter) => chapter == 5 ? 12 : 8;
        private const int Defeated = 13, Deck = 14, Class = 15, Fought = 18, Next = 19, LootA = 23, LootB = 24, LootC = 25,
            Treasure = 26, LootHistory = 80, Active = 81, LostTo = 100, PickLoot = 101, PickTreasure = 102,
            BossHealth = 123, Health = 130, HeroId = 155, PowerId = 156, SeenComplete = 168, FirstTavern = 227,
            SecondTavern = 228, SelectPower = 236, SelectDeck = 237, SelectScenario = 238, SelectClass = 239,
            Anomaly = 243, SelectAnomaly = 246, BossWins = 248, RunWins = 249, Override = 266, PowerWingWins = 299,
            DeckWingWins = 304, HeroWingWins = 309, EnchantSlots = 368, EnchantIds = 369, Food = 370,
            Scenario = 375, Power = 376, AnomalyMode = 377, RunCounter = 409, Retired = 662;
        private static readonly int[] BossLives = { 10, 15, 20, 30, 40, 50, 60, 70, 75, 80, 90, 100 };
        private static readonly Dictionary<CardClass, (string hero, int wins)> Heroes =
            new Dictionary<CardClass, (string, int)>
            {
                [CardClass.MAGE] = ("DALA_Rakanishu", 98), [CardClass.HUNTER] = ("DALA_Barkeye", 96),
                [CardClass.DRUID] = ("DALA_Squeamlish", 86), [CardClass.PALADIN] = ("DALA_George", 82),
                [CardClass.PRIEST] = ("DALA_Kriziki", 92), [CardClass.ROGUE] = ("DALA_Eudora", 88),
                [CardClass.SHAMAN] = ("DALA_Vessina", 90), [CardClass.WARLOCK] = ("DALA_Tekahn", 94),
                [CardClass.WARRIOR] = ("DALA_Chu", 84)
            };

        [DataContract]
        private sealed class Save
        {
            [DataMember] public int Version = 1;
            [DataMember] public int Seed;
            [DataMember] public Dictionary<long, Run> Modes = new Dictionary<long, Run>();
            /// <summary>The Tombs of Terror service's own state (absent in saves made before it existed).</summary>
            [DataMember(EmitDefaultValue = false)] public string Tombs;
        }

        [DataContract]
        private sealed class Run
        {
            [DataMember] public Dictionary<long, long[]> Keys = new Dictionary<long, long[]>();
            [DataMember] public int Seed;
            [DataMember] public string[] Bosses = Array.Empty<string>();
            [DataMember] public bool Prepared;
            [DataMember] public HashSet<string> Settled = new HashSet<string>();

            public long[] Many(long key) => Keys.TryGetValue(key, out var array) ? array : Array.Empty<long>();
            public long One(long key) => Many(key).FirstOrDefault();
            public void Put(long key, params long[] values) => Keys[key] = values;
            public void Append(long key, params long[] values) => Put(key, Many(key).Concat(values).ToArray());
            public Run Copy() => new Run { Keys = new Dictionary<long, long[]>(Keys), Seed = Seed, Bosses = Bosses,
                Prepared = Prepared, Settled = new HashSet<string>(Settled) };
        }

        private readonly IRunStore store;
        private readonly IAdventureClientData client;
        private readonly HeistCatalog catalog;
        private readonly object sync = new object();
        private readonly TombsRunService tombs;
        private Save state;

        public DungeonRunService(IRunStore store, IAdventureClientData client, string dataDirectory)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.client = client ?? throw new ArgumentNullException(nameof(client));
            catalog = new HeistCatalog(dataDirectory ?? throw new ArgumentNullException(nameof(dataDirectory)));
            string input = store.Load();
            if (!string.IsNullOrWhiteSpace(input))
            {
                try
                {
                    state = ReadSave(input);
                    if (state?.Version != 1 || state.Modes == null || state.Modes.Any(pair =>
                        !Known(pair.Key) || !Valid(pair.Key, pair.Value))) throw new SerializationException("Invalid Heist save layout.");
                }
                catch (Exception ex) when (ex is SerializationException || ex is System.Xml.XmlException ||
                    ex is ArgumentException || ex is FormatException || ex is OverflowException)
                {
                    Console.Error.WriteLine("[adventure] Resetting unreadable run save: " + ex.Message);
                    state = null;
                }
            }
            state ??= new Save { Seed = Guid.NewGuid().GetHashCode() };
            try { tombs = new TombsRunService(state.Tombs, SaveTombs, client, dataDirectory); }
            catch (Exception ex) when (ex is IOException || ex is SerializationException || ex is FormatException ||
                ex is ArgumentException || ex is KeyNotFoundException || ex is InvalidOperationException)
            {
                // Without its data Tombs of Terror stays off; the Dalaran Heist is unaffected.
                Console.Error.WriteLine("[adventure] Tombs of Terror is unavailable: " + ex.Message);
            }
        }

        /// <summary>The Tombs of Terror service stores its state through this one's save: the whole save is written, and the
        /// in-memory state changes only once the store has accepted it.</summary>
        private void SaveTombs(string text)
        {
            var next = new Save { Seed = state.Seed, Modes = state.Modes, Tombs = text };
            store.Save(WriteSave(next));
            state = next;
        }

        private static bool Valid(long key, Run run)
        {
            if (run?.Keys == null || run.Settled == null || run.Bosses == null || run.Keys.Values.Any(v => v == null))
                return false;
            if (run.One(Active) == 0) return !run.Prepared;
            int wins = run.Many(Defeated).Length;
            int chapter = ChapterOf(key, run.One(Scenario));
            if (run.One(Active) != 1 || chapter == 0 || run.Bosses.Length != EncounterCount(chapter) ||
                wins >= run.Bosses.Length || !Heroes.TryGetValue((CardClass)run.One(Class), out var selected) ||
                CardAt(run.One(HeroId))?.Id != selected.hero || CardAt(run.One(PowerId))?.Type != CardType.HERO_POWER ||
                run.Many(Deck).Any(id => id < 0 || id > int.MaxValue) ||
                run.One(Health) < int.MinValue || run.One(Health) > int.MaxValue ||
                run.Many(EnchantSlots).Any(slot => slot <= 0 || slot > run.Many(Deck).Length) ||
                run.Many(EnchantIds).Any(id => id <= 0 || id > int.MaxValue) ||
                run.Many(EnchantSlots).Length != run.Many(EnchantIds).Length ||
                run.Bosses.Any(id => !Cards.TryGetById(id, out var boss) || boss.Type != CardType.HERO))
                return false;
            string next = CardAt(run.One(Next))?.Id;
            return run.One(Override) == TavernFor(key) ? (wins == 3 || wins == 5) && (next == "DALA_BOSS_99h" || next == "DALA_BOSS_98h")
                : run.One(Override) == 0 && next == run.Bosses[wins];
        }

        // The run save in the shape DataContractJsonSerializer gave it (members in name order, dictionaries as Key/Value
        // rows), written and read by AdventureJson: the game's Mono cannot run that serializer (see AdventureJson).
        private static string WriteSave(Save save) => AdventureJson.ObjectOf(
            ("Modes", AdventureJson.ArrayOf(save.Modes.OrderBy(p => p.Key).Select(p => AdventureJson.ObjectOf(
                ("Key", AdventureJson.Number(p.Key)), ("Value", WriteRun(p.Value)))))),
            ("Seed", AdventureJson.Number(save.Seed)),
            ("Tombs", AdventureJson.Quote(save.Tombs)),
            ("Version", AdventureJson.Number(save.Version)));

        private static string WriteRun(Run run) => AdventureJson.ObjectOf(
            ("Bosses", AdventureJson.ArrayOf(run.Bosses.Select(AdventureJson.Quote))),
            ("Keys", AdventureJson.ArrayOf(run.Keys.OrderBy(p => p.Key).Select(p => AdventureJson.ObjectOf(
                ("Key", AdventureJson.Number(p.Key)), ("Value", AdventureJson.ArrayOf(p.Value.Select(AdventureJson.Number))))))),
            ("Prepared", AdventureJson.Bool(run.Prepared)),
            ("Seed", AdventureJson.Number(run.Seed)),
            ("Settled", AdventureJson.ArrayOf(run.Settled.OrderBy(id => id, StringComparer.Ordinal).Select(AdventureJson.Quote))));

        private static Save ReadSave(string json)
        {
            var root = AdventureJson.Object(AdventureJson.Parse(json));
            var save = new Save { Version = AdventureJson.IntOr(root, "Version"), Seed = AdventureJson.IntOr(root, "Seed"),
                Tombs = AdventureJson.String(AdventureJson.Member(root, "Tombs")) };
            foreach (var row in AdventureJson.ArrayOr(root, "Modes").Select(AdventureJson.Object))
            {
                long key = AdventureJson.Long(AdventureJson.Member(row, "Key"));
                if (save.Modes.ContainsKey(key)) throw new SerializationException("Duplicate Heist mode.");
                save.Modes.Add(key, ReadRun(AdventureJson.Object(AdventureJson.Member(row, "Value"))));
            }
            return save;
        }

        private static Run ReadRun(Dictionary<string, object> obj)
        {
            var run = new Run
            {
                Seed = AdventureJson.IntOr(obj, "Seed"),
                Prepared = AdventureJson.BoolOr(obj, "Prepared"),
                Bosses = AdventureJson.ArrayOr(obj, "Bosses").Select(AdventureJson.String).ToArray(),
                Settled = new HashSet<string>(AdventureJson.ArrayOr(obj, "Settled").Select(AdventureJson.String))
            };
            foreach (var row in AdventureJson.ArrayOr(obj, "Keys").Select(AdventureJson.Object))
            {
                long key = AdventureJson.Long(AdventureJson.Member(row, "Key"));
                if (run.Keys.ContainsKey(key)) throw new SerializationException("Duplicate Heist subkey.");
                run.Keys.Add(key, AdventureJson.Array(AdventureJson.Member(row, "Value")).Select(AdventureJson.Long).ToArray());
            }
            return run;
        }
        private static bool Known(long key) => key == Normal || key == Heroic;
        private static long Dbf(string id) => Cards.FromId(id).AssetId;
        private static Card CardAt(long id) => id > 0 && id <= int.MaxValue ? Cards.FromAssetId((int)id) : null;
        private static Random RandomFor(int seed, long stage, int purpose) =>
            new Random(unchecked(seed * 397 ^ (int)stage * 7919 ^ purpose * 104729));
        private static SubkeyChanges Empty(long key) => new SubkeyChanges { AdventureDataKey = key,
            Changed = new Dictionary<long, long[]>(), Removed = Array.Empty<long>() };

        private void Previews(Run run, long key)
        {
            var random = RandomFor(state.Seed, run.One(RunCounter), (int)key);
            run.Put(Next, Enumerable.Range(1, 5).Select(chapter =>
            {
                string id = catalog.Pools.Preview(chapter, key == Heroic, random);
                return id == null ? 0L : Dbf(id);
            }).ToArray());
        }

        private Run Begin(long key)
        {
            if (state.Modes.TryGetValue(key, out var run)) return run.Copy();
            run = new Run();
            Previews(run, key);
            return run;
        }

        // All mutation takes place on the draft. Publish it only after the store accepts the complete JSON.
        private SubkeyChanges Commit(long key, Run draft)
        {
            state.Modes.TryGetValue(key, out var old);
            var diff = Empty(key);
            diff.Changed = draft.Keys.Where(p => old == null || !old.Keys.TryGetValue(p.Key, out var before) ||
                !before.SequenceEqual(p.Value)).ToDictionary(p => p.Key, p => (long[])p.Value.Clone());
            if (old != null && diff.Changed.Count == 0 && draft.Prepared == old.Prepared && draft.Seed == old.Seed &&
                draft.Bosses == old.Bosses && draft.Settled.SetEquals(old.Settled)) return diff;
            var next = new Save { Seed = state.Seed, Modes = new Dictionary<long, Run>(state.Modes) { [key] = draft }, Tombs = state.Tombs };
            store.Save(WriteSave(next));
            state = next;
            return diff;
        }

        public IReadOnlyDictionary<long, long[]> ServerSubkeys(long adventureDataKey)
        {
            lock (sync)
            {
                if (TombsRunService.Known(adventureDataKey))
                    return tombs?.ServerSubkeys(adventureDataKey) ?? new Dictionary<long, long[]>();
                if (!Known(adventureDataKey)) return new Dictionary<long, long[]>();
                if (!state.Modes.ContainsKey(adventureDataKey)) Commit(adventureDataKey, Begin(adventureDataKey));
                return state.Modes[adventureDataKey].Keys.ToDictionary(p => p.Key, p => (long[])p.Value.Clone());
            }
        }

        public SubkeyChanges ClientWrote(long gameSaveKey, long subkey, long[] values)
        {
            lock (sync)
            {
                if (TombsRunService.Known(gameSaveKey)) return tombs?.ClientWrote(gameSaveKey, subkey, values) ?? Empty(gameSaveKey);
                if (!Known(gameSaveKey)) return Empty(gameSaveKey);
                var run = Begin(gameSaveKey);
                run.Put(subkey, (long[])(values ?? Array.Empty<long>()).Clone());
                long pick = run.One(subkey);
                if (run.One(Active) == 1)
                {
                    if (subkey == Retired && pick == 1) End(run, gameSaveKey, 0, true);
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
                    }
                }
                return Commit(gameSaveKey, run);
            }
        }

        private static MatchStart Unavailable(string message)
        {
            Console.Error.WriteLine("[adventure] Cannot prepare match: " + message);
            return null;
        }

        private string Start(Run run, long key, int scenarioId)
        {
            var cls = (CardClass)run.One(SelectClass);
            if (!Heroes.TryGetValue(cls, out var selected)) return "unknown class " + cls;
            if (!catalog.HasLoot(cls)) return "fewer than three eligible loot bundles for " + cls;
            int chapter = ChapterOf(key, scenarioId);
            if (key == Heroic && (!state.Modes.TryGetValue(Normal, out var normal)
                || normal.Many(HeroWingWins + chapter - 1).Length == 0)) return "complete this chapter on Normal first";
            if (run.One(SelectScenario) != 0 && run.One(SelectScenario) != scenarioId) return "chapter selection differs from queue";
            if (run.One(SelectAnomaly) != 0) return "anomaly mode is unavailable";
            var hero = Cards.FromId(selected.hero);
            var power = CardAt(run.One(SelectPower));
            if (power == null || power.Type != CardType.HERO_POWER ||
                !(power.AssetId == hero[GameTag.HERO_POWER] || power.Class == cls &&
                (power.Id.EndsWith("_HP1", StringComparison.Ordinal) || power.Id.EndsWith("_HP2", StringComparison.Ordinal)) &&
                power.Id.StartsWith("DALA_", StringComparison.Ordinal))) return "invalid selected power " + run.One(SelectPower);

            long deckId = run.One(SelectDeck);
            if (deckId <= 0 || deckId > int.MaxValue) return "no starting deck selected";
            var chosen = client.DeckCards((int)deckId);
            if (chosen == null || chosen.Count == 0) return "client has no cards for deck " + deckId;
            long counter = checked(run.One(RunCounter) + 1);
            run.Seed = RandomFor(state.Seed, counter, scenarioId).Next();
            var random = RandomFor(run.Seed, 0, 1);
            var marker = chosen.Count == 1 ? CardAt(chosen[0]) : null;
            bool randomDeck = marker != null && marker.Class == cls && marker.Id.Length == 8 &&
                marker.Id.StartsWith("DALA_80", StringComparison.Ordinal) && marker.Id[7] >= '0' && marker.Id[7] <= '8';
            var deck = randomDeck ? HeistCatalog.RandomStart(cls, random) : chosen.ToArray();
            if ((!randomDeck && chosen.Count == 1) || deck.Any(id => CardAt(id) == null)) return "invalid starting deck " + deckId;
            var preview = CardAt(run.Many(Next).ElementAtOrDefault(chapter - 1));
            run.Bosses = catalog.Pools.BossSequence(chapter, key == Heroic, random, preview?.Id).ToArray();
            if (run.Bosses.Length != EncounterCount(chapter)) return "no complete boss sequence for chapter " + chapter;
            run.Put(Active, 1); run.Put(RunCounter, counter); run.Put(Scenario, scenarioId);
            run.Put(HeroId, hero.AssetId); run.Put(PowerId, power.AssetId); run.Put(Power, power.AssetId);
            run.Put(Class, (int)cls); run.Put(Deck, deck); run.Put(Health, 15);
            SetOpponent(run, Dbf(run.Bosses[0]), BossLives[0]);
            foreach (int k in new[] { Defeated, Fought, LootA, LootB, LootC, Treasure, LootHistory, PickLoot, PickTreasure, EnchantSlots, EnchantIds })
                run.Put(k);
            foreach (int k in new[] { Override, LostTo, SeenComplete, Retired, Food, FirstTavern, SecondTavern, Anomaly, AnomalyMode })
                run.Put(k, 0);
            return null;
        }

        private static void SetOpponent(Run run, long dbf, int health)
        {
            run.Put(Next, Enumerable.Repeat(dbf, 5).ToArray());
            run.Put(BossHealth, health);
        }

        public MatchStart PrepareMatch(long adventureDataKey, int scenarioId)
        {
            lock (sync)
            {
                if (TombsRunService.Known(adventureDataKey)) return tombs?.PrepareMatch(adventureDataKey, scenarioId);
                int tavernScenario = TavernFor(adventureDataKey);
                if (!Known(adventureDataKey) || (ChapterOf(adventureDataKey, scenarioId) == 0 && scenarioId != tavernScenario))
                    return Unavailable($"unsupported key/scenario {adventureDataKey}/{scenarioId}");
                var run = Begin(adventureDataKey);
                if (run.One(Active) != 1)
                {
                    if (scenarioId == tavernScenario) return Unavailable("tavern requested outside a run");
                    string error = Start(run, adventureDataKey, scenarioId);
                    if (error != null) return Unavailable(error);
                }
                bool tavern = run.One(Override) == tavernScenario;
                if (scenarioId != (tavern ? tavernScenario : run.One(Scenario))) return Unavailable("unexpected encounter for current progress");
                int chapter = ChapterOf(adventureDataKey, run.One(Scenario));
                bool heroic = adventureDataKey == Heroic;
                int level = run.Many(Defeated).Length + 1;
                var random = RandomFor(run.Seed, level, tavern ? 2 : 3);
                var boss = CardAt(run.One(Next));
                if (boss == null) return Unavailable("missing opponent");
                var bossPower = tavern ? null : HeistPools.BossPower(boss.Id, heroic);
                if (!tavern && bossPower?.Implemented != true) return Unavailable("unimplemented boss power for " + boss.Id);
                var setup = new MatchSetup { ScenarioId = scenarioId, IsTavern = tavern, PlayerHeroCardId = CardAt(run.One(HeroId)).Id,
                    PlayerHeroPowerCardId = CardAt(run.One(PowerId)).Id, BossHeroCardId = boss.Id, BossHealth = (int)run.One(BossHealth),
                    BossHeroPowerCardId = bossPower?.Id,
                    Chapter = chapter, BossesDefeated = level - 1,
                    BossBonusMana = tavern ? 0 : Math.Min(3, Math.Max(0, level - 5)), PlotTwistCardId = tavern ? null : Twists[chapter - 1],
                    BossDeck = tavern ? new List<string>() : catalog.OpponentDeck(boss.Id, chapter, level, random, heroic) };
                HeistDeckSave.Read(run.Keys, setup);
                if (tavern)
                {
                    setup.PlayerStartHealth = Cards.FromId(setup.PlayerHeroCardId).Health;
                    setup.PlayerPassives = Array.Empty<string>();
                    setup.PlayerPassiveSlots = Array.Empty<int>();
                }
                run.Prepared = true;
                return new MatchStart { Setup = setup, Changes = Commit(adventureDataKey, run) };
            }
        }

        public SubkeyChanges Settle(long adventureDataKey, string matchId, MatchResult result)
        {
            lock (sync)
            {
                if (TombsRunService.Known(adventureDataKey)) return tombs?.Settle(adventureDataKey, matchId, result) ?? Empty(adventureDataKey);
                if (!Known(adventureDataKey) || string.IsNullOrWhiteSpace(matchId) || result == null) return Empty(adventureDataKey);
                var run = Begin(adventureDataKey);
                if (!run.Prepared || run.One(Active) != 1 || !run.Settled.Add(matchId)) return Empty(adventureDataKey);
                run.Prepared = false;
                bool tavern = run.One(Override) == TavernFor(adventureDataKey);
                long opponent = run.One(Next);
                if (result.Outcome == MatchOutcomeKind.Tied) return Commit(adventureDataKey, run);
                run.Append(Fought, opponent);
                if (result.Outcome != MatchOutcomeKind.Won)
                    End(run, adventureDataKey, opponent, false);
                else
                {
                    foreach (var replacement in HeistDeckSave.Settle(run.Keys, result)) run.Put(replacement.Key, replacement.Value);
                    if (tavern) FinishTavern(run);
                    else FinishBoss(run, adventureDataKey, opponent);
                }
                return Commit(adventureDataKey, run);
            }
        }

        private static void FinishTavern(Run run)
        {
            int wins = run.Many(Defeated).Length;
            run.Put(wins == 3 ? FirstTavern : SecondTavern, 1);
            run.Put(Override, 0);
            SetOpponent(run, Dbf(run.Bosses[wins]), BossLives[wins]);
            foreach (int k in new[] { LootA, LootB, LootC, Treasure, PickLoot, PickTreasure }) run.Put(k);
        }

        private void FinishBoss(Run run, long key, long opponent)
        {
            run.Append(Defeated, opponent);
            var fought = run.Many(Fought);
            if (fought.Length > 1 && (CardAt(fought[fought.Length - 2])?.Id == "DALA_BOSS_99h" ||
                CardAt(fought[fought.Length - 2])?.Id == "DALA_BOSS_98h")) run.Append(LootHistory, 0);
            var cls = (CardClass)run.One(Class);
            int stat = Heroes[cls].wins, count = run.Many(Defeated).Length;
            run.Put(stat, run.One(stat) + 1); run.Put(BossWins, run.One(BossWins) + 1);
            if (count == run.Bosses.Length)
            {
                run.Put(stat + 1, run.One(stat + 1) + 1); run.Put(RunWins, run.One(RunWins) + 1);
                int wing = ChapterOf(key, run.One(Scenario)) - 1;
                run.Append(PowerWingWins + wing, run.One(Power)); run.Append(DeckWingWins + wing, run.One(SelectDeck));
                run.Append(HeroWingWins + wing, run.One(HeroId));
                End(run, key, 0, false);
                return;
            }
            run.Put(Health, run.One(Health) + 5);
            var random = RandomFor(run.Seed, count, 4);
            var loot = catalog.Loot(cls, random);
            for (int i = 0; i < 3; i++) run.Put(LootA + i, loot[i]);
            var owned = run.Many(Deck).Select(id => CardAt(id)?.Id);
            run.Put(Treasure, catalog.Pools.TreasureOffer(count, owned, random).Select(Dbf).ToArray());
            run.Put(PickLoot); run.Put(PickTreasure);
            if (count == 3 || count == 5)
            {
                bool mechs = run.Many(Deck).Count(id => CardAt(id)?.IsRace(Race.MECHANICAL) == true) >= 4;
                var host = Cards.FromId(mechs && random.Next(20) == 0 ? "DALA_BOSS_98h" : "DALA_BOSS_99h");
                run.Put(Override, TavernFor(key));
                SetOpponent(run, host.AssetId, host.Health);
            }
            else SetOpponent(run, Dbf(run.Bosses[count]), BossLives[count]);
        }

        private void End(Run run, long key, long lostTo, bool retired)
        {
            run.Prepared = false;
            run.Put(Active, 0); run.Put(LostTo, lostTo); run.Put(Retired, retired ? 1 : 0);
            foreach (int k in new[] { SelectPower, SelectDeck, SelectScenario, SelectClass, SelectAnomaly, Override, SeenComplete }) run.Put(k, 0);
            foreach (int k in new[] { Fought, LootA, LootB, LootC, Treasure, LootHistory, PickLoot, PickTreasure }) run.Put(k);
            Previews(run, key);
        }
    }
}
