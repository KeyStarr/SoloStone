using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>
    /// The Duels run state machine: hero → Hero Power → Signature Treasure → 15-card deck → matches → rewards,
    /// until 12 wins or 3 losses. Engine- and Unity-free so it runs headless; every change is saved immediately.
    /// </summary>
    public sealed class RunManager
    {
        public readonly DuelsCatalog Catalog;
        public readonly DuelsRules Rules;
        public readonly CardPool Pool;
        public readonly IDuelsContent Content;
        public readonly SaveStore Store;
        public readonly RewardGenerator Rewards;
        public readonly OpponentGenerator Opponents;
        private readonly Func<string, IList<string>> heroClasses;
        public readonly List<string> Log = new List<string>();

        public RunState Current { get; private set; }

        public RunManager(DuelsCatalog catalog, DuelsRules rules, CardPool pool, IDuelsContent content, SaveStore store,
            Func<string, IList<string>> heroClasses)
        {
            Catalog = catalog; Rules = rules; Pool = pool; Content = content; Store = store; this.heroClasses = heroClasses;
            Rewards = new RewardGenerator(pool, rules, content);
            Opponents = new OpponentGenerator(catalog, pool, rules, content, heroClasses);
        }

        // ---- availability ---------------------------------------------------------------------------------------------

        public IList<string> HeroClasses(string heroCardId) { return heroClasses(heroCardId); }

        /// <summary>A hero is offered only when its card, at least one power and one treasure are playable.</summary>
        public List<CatalogHero> PlayableHeroes()
        {
            return Catalog.Heroes.Where(h => Content.IsPlayable(h.HeroCardId) && h.Powers.Any(Content.IsPlayable)
                && h.Treasures.Any(Content.IsPlayable) && Pool.Eligible(heroClasses(h.HeroCardId)).Count >= Rules.StartingDeckSize).ToList();
        }

        /// <summary>0.15: the heroes the player may pick when a run starts: every playable hero, once each, in the registry's
        /// order. Grows by itself when a hero becomes playable (no fixed count).</summary>
        public List<string> HeroRoster()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return PlayableHeroes().Select(h => h.HeroCardId).Where(id => seen.Add(id)).ToList();
        }

        // ---- load / new run ------------------------------------------------------------------------------------------

        public RunState LoadCurrent()
        {
            LoadRecentTreasures();   // 0.35.1
            Current = Store.Load(Validate);
            if (Current == null) Current = Store.RestoreHeld(Validate);   // 0.31.1: a run whose expansion is enabled again
            foreach (var line in Store.Log) Log.Add(line);
            Store.Log.Clear();
            CapRunHealth();
            // A loot offer saved with fewer buckets than the screen needs (0.6.0 generator bug) is rebuilt from its seed.
            if (Current != null && Current.Phase == RunPhase.Reward)
                for (int i = 0; i < Current.PendingOffers.Count; i++)
                {
                    var o = Current.PendingOffers[i];
                    if (o.Kind != "Bucket" || o.Buckets.Count >= Rules.BucketCount) continue;
                    ForgetOffer(o);   // 0.31.1: the incomplete offer is replaced, not a second one (history, counters, Fabled)
                    var rebuilt = Rewards.Buckets(Current, o.Round, o.Seed);
                    rebuilt.RerollsUsed = o.RerollsUsed; rebuilt.RerollLimit = o.RerollLimit; rebuilt.OriginalBuckets = o.OriginalBuckets;   // a spent reroll stays spent
                    if (rebuilt.Buckets.Count < Rules.BucketCount) { Current.PendingOffers.RemoveAt(i); i--; Log.Add("round " + o.Round + ": incomplete loot offer dropped (pool too small)"); }
                    else { Current.PendingOffers[i] = rebuilt; Log.Add("round " + o.Round + ": incomplete loot offer (" + o.Buckets.Count + " buckets) rebuilt with 3"); }
                    if (Current.PendingOffers.Count == 0) { Current.Phase = RunPhase.Ready; Current.NextOpponent = GenerateOpponent(Current, Current.MatchNumber + 1); }
                    Save();
                }
            if (Current != null && Current.Phase == RunPhase.InMatch)
            {
                // No result was recorded: the game or plugin stopped mid-match. A technical failure is never a defeat:
                // the same match (same opponent, deck and seed) is offered again and no reward is granted twice.
                MarkInterrupted("game closed or crashed during the match");
            }
            return Current;
        }

        /// <summary>0.33.1: a run saved before the health limit (or with another limit) continues with it; the opponent already drawn for the next
        /// match too. Only the starting health of matches still to come changes. Finished runs keep what they were.</summary>
        private void CapRunHealth()
        {
            if (Current == null || Current.IsOver) return;
            int own = Rules.CapHealth(Current.MaxHealth);
            if (own != Current.MaxHealth) { Log.Add("starting health " + Current.MaxHealth + " -> " + own + " (limit " + Rules.MaxStartingHealth + ")"); Current.MaxHealth = own; }
            if (Current.NextOpponent != null) Current.NextOpponent.Health = Rules.CapHealth(Current.NextOpponent.Health);
        }

        /// <summary>0.31.1: takes an offer that is about to be rebuilt out of the run's offer history and counters.</summary>
        private void ForgetOffer(RewardOffer o)
        {
            foreach (var b in o.Buckets)
            {
                if (RewardGenerator.IsEmptyBucket(b)) { if (Current.EmptyBucketsOffered > 0) Current.EmptyBucketsOffered--; continue; }
                int at = Current.BucketHistory.LastIndexOf(b.Theme);
                if (at >= 0 && b.Theme == b.Category + ":" + (b.Archetype ?? "")) Current.BucketHistory.RemoveAt(at);
                if (b.Category == "LegendaryBoom" && Current.LegendaryBoomOffers > 0) Current.LegendaryBoomOffers--;
                if (b.Category == "Fabled" && Current.FabledBucketRound == o.Round) { Current.FabledBucketOffered = false; Current.FabledBucketRound = 0; }
            }
        }

        // card id prefix -> the expansion plugin whose cards Duels decks can hold
        private static readonly Dictionary<string, string> Expansions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "RLK_", "March of the Lich King" }, { "NX2_", "March of the Lich King" }, { "TTN_", "TITANS" }, { "YOG_", "TITANS" },
            { "WW_", "Showdown in the Badlands" }, { "DEEP_", "Showdown in the Badlands" }
        };

        private static string ExpansionOf(string cardId)
        {
            foreach (var kv in Expansions) if (cardId != null && cardId.StartsWith(kv.Key, StringComparison.Ordinal)) return kv.Value;
            return null;
        }

        /// <summary>Error text for a state that cannot be continued, or null. A text that starts with SaveStore.Hold is not an error of
        /// the save: the run waits (its file is kept aside) until the named expansion is enabled again.</summary>
        public string Validate(RunState run)
        {
            if (run.SchemaVersion != 1) return "unsupported schema version " + run.SchemaVersion;
            if (string.IsNullOrEmpty(run.RunId)) return "missing run id";
            var phases = new[] { RunPhase.HeroSelect, RunPhase.PowerSelect, RunPhase.TreasureSelect, RunPhase.DeckBuild, RunPhase.Ready,
                RunPhase.InMatch, RunPhase.Reward, RunPhase.Complete, RunPhase.Abandoned };
            if (!phases.Contains(run.Phase)) return "unknown phase " + run.Phase;
            if (run.Wins < 0 || run.Losses < 0 || run.Wins > Rules.MaxWins || run.Losses > Rules.MaxLosses) return "invalid record";
            if (run.Phase != RunPhase.HeroSelect && Catalog.Hero(run.HeroCardId) == null) return "unknown hero " + run.HeroCardId;
            // 0.25: a Fabled card's companions (non-collectible, so not in the pool) are legal beside it (Fabled bucket, Fabled starting decks)
            var companions = Pool.CompanionsIn(run.Deck);
            var gone = run.Deck.Where(id => Pool.Get(id) == null && !companions.Contains(id)).ToList();
            if (gone.Count > 0 && gone.All(id => ExpansionOf(id) != null))   // 0.31.1: an expansion plugin is switched off or missing
                return SaveStore.Hold + "this run has cards of " + string.Join(" and ", gone.Select(ExpansionOf).Distinct().ToArray()) + ", which is not enabled";
            foreach (var id in gone) if (ExpansionOf(id) == null) return "deck card " + id + " is not in the card pool";
            // 0.21: engine-scripted treasures (Deathcharger FP1_006, Golden Kobold LOOT_998k) are not in the Duels catalog;
            // before this check accepted them, a run that picked one was rejected (quarantined) on the next load.
            foreach (var id in run.PassiveTreasures.Concat(run.ActiveTreasures))
                if (Catalog.Card(id) == null && (Content == null || !Content.IsPlayable(id))) return "unknown treasure " + id;
            if (run.Phase == RunPhase.Reward && run.PendingOffers.Count == 0) return "reward phase without offers";
            return null;
        }

        public RunState NewRun(long seed)
        {
            LoadRecentTreasures();   // 0.35.1
            if (Current != null && !Current.IsOver) throw new InvalidOperationException("A run is already active; abandon it first.");
            var run = new RunState
            {
                RunId = "duels-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + (seed & 0xFFFF).ToString("x4"),
                Seed = seed,
                FormatVersion = Pool.Format.Version,
                RulesVersion = Rules.Describe(),
                CreatedUtc = RunState.Now(),
                Phase = RunPhase.HeroSelect,
                MaxHealth = Rules.CapHealth(Rules.StartingHealth)
            };
            // 0.15 (user ruling): the player chooses freely from EVERY playable hero; no random subset. The list is the
            // registry's own order (catalog order), recorded for the run's history only (ChooseHero checks the live roster).
            // The old draw (Rules.HeroesOffered = 6, client m_maxHeroesDrafted) is gone; AI opponents never used it.
            run.HeroOffer = HeroRoster();
            if (run.HeroOffer.Count == 0) throw new InvalidOperationException("No playable Duels hero is available.");
            Current = run;
            Save();
            return run;
        }

        // ---- loadout --------------------------------------------------------------------------------------------------

        public void ChooseHero(string heroCardId)
        {
            Require(RunPhase.HeroSelect);
            // 0.15: any playable hero (also for a run saved by 0.14 or earlier with a 6-hero offer; its file is left as it is
            // until the player picks). Unfinished heroes stay out: PlayableHeroes() needs the hero, a power and a treasure tested.
            if (!HeroRoster().Contains(heroCardId)) throw new ArgumentException("hero not playable: " + heroCardId);
            var hero = Catalog.Hero(heroCardId);
            Current.HeroCardId = heroCardId;
            Current.HeroName = hero.Name;
            Current.HeroClasses = new List<string>(heroClasses(heroCardId));
            Current.PowerOffer = hero.Powers.Where(Content.IsPlayable).ToList();
            Current.Phase = RunPhase.PowerSelect;
            Save();
        }

        public void ChoosePower(string powerId)
        {
            Require(RunPhase.PowerSelect);
            if (!Current.PowerOffer.Contains(powerId)) throw new ArgumentException("hero power not offered: " + powerId);
            Current.HeroPowerId = powerId;
            Current.TreasureOffer = Catalog.Hero(Current.HeroCardId).Treasures.Where(Content.IsPlayable).ToList();
            Current.Phase = RunPhase.TreasureSelect;
            Save();
        }

        public void ChooseSignatureTreasure(string treasureId)
        {
            Require(RunPhase.TreasureSelect);
            if (!Current.TreasureOffer.Contains(treasureId)) throw new ArgumentException("treasure not offered: " + treasureId);
            Current.SignatureTreasureId = treasureId;
            Current.Phase = RunPhase.DeckBuild;
            Save();
        }

        /// <summary>Back one loadout step (the original screens had a back button until the deck was confirmed).</summary>
        public void Back()
        {
            if (Current == null) return;
            if (Current.Phase == RunPhase.DeckBuild) { Current.SignatureTreasureId = null; Current.Phase = RunPhase.TreasureSelect; }
            else if (Current.Phase == RunPhase.TreasureSelect) { Current.HeroPowerId = null; Current.Phase = RunPhase.PowerSelect; }
            else if (Current.Phase == RunPhase.PowerSelect) { Current.HeroCardId = null; Current.HeroClasses.Clear(); Current.Phase = RunPhase.HeroSelect; }
            else return;
            Save();
        }

        public List<string> ValidateDeck(IList<string> deck)
        {
            return Pool.ValidateStartingDeck(deck, Current.HeroClasses, Rules.StartingDeckSize);
        }

        public void ConfirmDeck(IList<string> deck)
        {
            ConfirmDeck(deck, null);
        }

        public void ConfirmDeck(IList<string> deck, IList<int> premiums)
        {
            Require(RunPhase.DeckBuild);
            var problems = ValidateDeck(deck);
            if (problems.Count > 0) throw new InvalidOperationException("Invalid Duels deck: " + string.Join("; ", problems.ToArray()));
            if (premiums != null && (premiums.Count != deck.Count || premiums.Any(p => p < 0 || p > 3)))
                throw new ArgumentException("Card versions must match the starting deck.");
            Current.StartingDeck = new List<string>(deck);
            Current.StartingDeckPremiums = premiums == null ? null : new List<int>(premiums);
            Current.Deck = new List<string>(deck);
            Current.DeckRunes = CardPool.UsesRunes(Current.HeroClasses) ? CardPool.Describe(Pool.Runes(Current.Deck)) : "";
            // 0.31: what the rewards will protect, and a condition the deck (with its Signature Treasure) does not meet
            var met = DeckConditions.Met(Current, Pool);
            if (met.Count > 0) Log.Add("deck condition met: " + DeckConditions.Describe(met));
            Log.AddRange(DeckConditions.Unmet(Current, Pool));
            Current.Phase = RunPhase.Ready;
            Current.NextOpponent = GenerateOpponent(Current, Current.MatchNumber + 1);
            Save();
        }

        // ---- matches --------------------------------------------------------------------------------------------------

        /// <summary>0.25: the next opponent (virtual matchmaking or the legacy generator); its log lines go to Log.</summary>
        private OpponentSetup GenerateOpponent(RunState run, int matchNumber)
        {
            // 0.25: virtual matchmaking simulates whole runs (seconds at high records). The client sets AsyncOpponents: the
            // work runs on a background thread over a private copy of the run, and PollOpponent (called every frame) stores the
            // result and saves. Nothing else touches the opponent generator meanwhile (it owns its own reward generators), and
            // PrepareMatch waits for a pending generation. Tests and the legacy generator stay synchronous.
            if (AsyncOpponents && ReferenceEquals(run, Current) && Opponents.Matchmaker != null)
            {
                StartOpponentThread(run, matchNumber);
                return null;
            }
            var o = Opponents.Generate(run, matchNumber);
            Log.AddRange(Opponents.Log); Opponents.Log.Clear();
            return o;
        }

        /// <summary>0.25: generate the next opponent off the main thread (the plugin sets this; see GenerateOpponent).</summary>
        public bool AsyncOpponents;
        private readonly object opponentGate = new object();
        private System.Threading.Thread opponentThread;
        private string opponentRunId; private int opponentMatch;
        private OpponentSetup opponentResult; private Exception opponentError; private List<string> opponentLog = new List<string>();
        public double LastOpponentMs;
        public bool OpponentPending { get { lock (opponentGate) return opponentThread != null; } }

        private void StartOpponentThread(RunState run, int matchNumber)
        {
            WaitForOpponent();   // never two at once
            var copy = MiniJson.ToObject<RunState>(MiniJson.ToTree(run));
            lock (opponentGate)
            {
                opponentRunId = run.RunId; opponentMatch = matchNumber; opponentResult = null; opponentError = null;
                opponentThread = new System.Threading.Thread(() =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    OpponentSetup result = null; Exception error = null; List<string> lines;
                    try { result = Opponents.Generate(copy, matchNumber); } catch (Exception e) { error = e; }
                    lines = new List<string>(Opponents.Log); Opponents.Log.Clear();
                    lock (opponentGate) { opponentResult = result; opponentError = error; opponentLog = lines; LastOpponentMs = sw.Elapsed.TotalMilliseconds; }
                }) { IsBackground = true, Name = "Duels opponent" };
                opponentThread.Start();
            }
        }

        /// <summary>Blocks until a pending background generation has finished (at most a few seconds), then stores it.</summary>
        public void WaitForOpponent()
        {
            System.Threading.Thread t;
            lock (opponentGate) t = opponentThread;
            if (t != null) t.Join();
            PollOpponent();
        }

        /// <summary>Main thread: stores a finished background opponent in the current run (if it still belongs to it) and saves.
        /// Returns true when something was stored.</summary>
        public bool PollOpponent()
        {
            OpponentSetup result; Exception error; List<string> lines; string runId; int match;
            lock (opponentGate)
            {
                if (opponentThread == null || opponentThread.IsAlive) return false;
                opponentThread = null;
                result = opponentResult; error = opponentError; lines = opponentLog; runId = opponentRunId; match = opponentMatch;
                opponentResult = null; opponentError = null; opponentLog = new List<string>();
            }
            Log.AddRange(lines);
            if (Current == null || Current.RunId != runId || Current.MatchNumber + 1 != match || Current.Phase != RunPhase.Ready || Current.NextOpponent != null) return false;
            if (error != null || result == null)
            {
                Log.Add("background opponent failed (" + (error == null ? "no result" : error.GetBaseException().Message) + "); generating on the main thread");
                result = Opponents.Generate(Current, match);
                Log.AddRange(Opponents.Log); Opponents.Log.Clear();
            }
            Current.NextOpponent = result;
            Log.Add("next opponent ready (" + LastOpponentMs.ToString("0") + " ms in the background)");
            Save();
            return true;
        }

        public MatchSetup PrepareMatch()
        {
            Require(RunPhase.Ready);
            if (Current.NextOpponent == null) WaitForOpponent();
            if (Current.NextOpponent == null) { bool was = AsyncOpponents; AsyncOpponents = false; try { Current.NextOpponent = GenerateOpponent(Current, Current.MatchNumber + 1); } finally { AsyncOpponents = was; } }
            CapRunHealth();
            var setup = new MatchSetup
            {
                RunId = Current.RunId,
                MatchNumber = Current.MatchNumber + 1,
                Seed = DuelsRandom.For(Current.Seed, "match", Current.MatchNumber + 1).Next(int.MaxValue),
                PlayerHeroCardId = Current.HeroCardId,
                PlayerHeroPowerId = Current.HeroPowerId,
                PlayerHealth = Current.MaxHealth,
                PlayerWins = Current.Wins,
                PlayerMatches = DuelsTreasureUpgradeService.CompletedMatches(Current),
                Opponent = Current.NextOpponent
            };
            setup.PlayerDeck.AddRange(Current.Deck);
            setup.PlayerDeck.Add(Current.SignatureTreasureId);
            setup.PlayerDeck.AddRange(Current.ActiveTreasures);
            setup.PlayerPassives.AddRange(Current.PassiveTreasures);
            return setup;
        }

        /// <summary>Called when the engine game for this setup really started.</summary>
        public void MarkMatchStarted(MatchSetup setup)
        {
            Require(RunPhase.Ready);
            if (setup.MatchNumber != Current.MatchNumber + 1) throw new InvalidOperationException("Stale match setup " + setup.MatchNumber);
            Current.MatchNumber = setup.MatchNumber;
            Current.InMatchSince = RunState.Now();
            Current.Phase = RunPhase.InMatch;
            Save();
        }

        /// <summary>
        /// The current match ended without a result (crash, plugin exception, match torn down). Nothing is counted: the run
        /// returns to Ready with the SAME match number, opponent and seed, so the replay is the identical match. Rewards are
        /// only ever granted by RecordResult, so an interruption can never duplicate them.
        /// </summary>
        public void MarkInterrupted(string reason)
        {
            Require(RunPhase.InMatch);
            var opponent = Current.NextOpponent;
            Current.Matches.Add(new MatchRecord
            {
                Number = Current.MatchNumber,
                OpponentHero = opponent == null ? null : opponent.HeroCardId,
                OpponentClass = opponent == null ? null : opponent.Class,
                OpponentPlayer = opponent == null ? null : opponent.VirtualPlayerId,
                OpponentArchetype = opponent == null ? null : opponent.ArchetypeId,
                OpponentStyle = opponent == null ? null : opponent.Style,
                Result = "INTERRUPTED",
                Reason = reason ?? "",
                Utc = RunState.Now()
            });
            Current.Interruptions++;
            Current.MatchNumber = Math.Max(0, Current.MatchNumber - 1);   // the replay reuses this match's number and seed
            Current.InMatchSince = null;
            Current.Phase = RunPhase.Ready;
            Log.Add("match " + (Current.MatchNumber + 1) + " interrupted (" + reason + "): not counted; the same match can be replayed");
            Save();
        }

        /// <summary>Result is WON, LOST, TIED or CONCEDED (concede counts as a loss).</summary>
        public void RecordResult(string result)
        {
            Require(RunPhase.InMatch);
            bool won = result == "WON";
            bool lost = result == "LOST" || result == "CONCEDED" || (result == "TIED" && Rules.TieCountsAsLoss);
            var opponent = Current.NextOpponent;
            Current.Matches.Add(new MatchRecord
            {
                Number = Current.MatchNumber,
                OpponentHero = opponent == null ? null : opponent.HeroCardId,
                OpponentClass = opponent == null ? null : opponent.Class,
                OpponentPlayer = opponent == null ? null : opponent.VirtualPlayerId,
                OpponentArchetype = opponent == null ? null : opponent.ArchetypeId,
                OpponentStyle = opponent == null ? null : opponent.Style,
                Result = won ? "WON" : result == "CONCEDED" ? "CONCEDED" : lost ? "LOST" : "TIED",
                Utc = RunState.Now()
            });
            if (won) Current.Wins++;
            else if (lost) Current.Losses++;
            int round = Current.RoundsPlayed;
            Current.MaxHealth = Rules.MaxHealthAfterRounds(round);
            Current.NextOpponent = null;
            Current.InMatchSince = null;
            if (Current.Wins >= Rules.MaxWins || Current.Losses >= Rules.MaxLosses)
            {
                Current.Phase = RunPhase.Complete;
                Current.EndKind = Current.Wins >= Rules.MaxWins ? RunEndKind.MaxWins : RunEndKind.MaxLosses;
                Current.EndReason = Current.Wins >= Rules.MaxWins ? Rules.MaxWins + " wins" : Rules.MaxLosses + " losses";
                Current.EndedUtc = RunState.Now();
                Save();
                Store.Archive(Current);
                Log.Add("run " + Current.RunId + " complete: " + Current.Wins + "-" + Current.Losses);
                NotifyEnded();
                return;
            }
            // Rewards after every round, win or loss (wiki): the scheduled treasure first, then a card bucket.
            Current.PendingOffers.Clear();
            Current.BucketDue = 0;
            long seed = RewardSeed(round);
            if (Rules.PassiveRounds.Contains(round)) AddTreasureOffer("Passive", round, seed);
            if (Rules.ActiveRounds.Contains(round)) AddTreasureOffer("Active", round, seed);
            // 0.31.1: with a treasure this round the buckets are built after it is chosen (they used to ignore it); the simulated
            // runs of virtual opponents always did it in this order.
            if (Current.PendingOffers.Count > 0) Current.BucketDue = round;
            else AddBucketOffer(round);
            Current.Phase = Current.PendingOffers.Count > 0 ? RunPhase.Reward : RunPhase.Ready;
            if (Current.Phase == RunPhase.Ready) Current.NextOpponent = GenerateOpponent(Current, Current.MatchNumber + 1);
            Save();
        }

        private long RewardSeed(int round) { return DuelsRandom.For(Current.Seed, "reward", round).Next(int.MaxValue); }

        private void AddBucketOffer(int round)
        {
            RewardOffer buckets = null;
            try { buckets = Rewards.Buckets(Current, round, RewardSeed(round)); }
            catch (Exception e) { Log.Add("round " + round + ": bucket offer failed: " + e.GetBaseException().Message); }
            // The client's loot screen needs exactly BucketCount buckets (with fewer it waits forever: 0.6.0 freeze).
            if (buckets != null && buckets.Buckets.Count >= Rules.BucketCount) Current.PendingOffers.Add(buckets);
            else Log.Add("round " + round + ": only " + (buckets == null ? 0 : buckets.Buckets.Count) + " bucket(s) could be built from the eligible pool; loot skipped this round");
        }

        private void AddTreasureOffer(string kind, int round, long seed)
        {
            var offer = Rewards.Treasures(Current, kind, round, seed);
            if (TreasureEligibility.Diagnostics) foreach (var e in Rewards.LastEligibility) Log.Add("treasure round " + round + " " + kind + ": " + e.Describe() + (offer != null && offer.Treasures.Contains(e.Id) ? " -> OFFERED" : ""));
            if (offer != null)
            {
                Current.PendingOffers.Add(offer);
                RecordTreasureOffer(offer, false);
                if (offer.Note != null) Log.Add("round " + round + ": " + kind + " offer: " + offer.Note);
                if (Rewards.LastVariety.Length > 0) Log.Add("round " + round + " " + kind + " treasures: " + Rewards.LastVariety);
            }
            else Log.Add("round " + round + ": no playable " + kind + " Treasure yet; offer skipped (content not implemented)");
        }

        /// <summary>0.29: called once when a run ends (completed or retired), after it is saved and archived; the plugin
        /// records the run's reward transaction here (before any screen can clear the finished run).</summary>
        public Action<RunState> RunEnded;

        /// <summary>0.35.1: the screen joins the run's treasure history (recency) and the cross-run counts.</summary>
        private void RecordTreasureOffer(RewardOffer offer, bool reroll)
        {
            if (Current == null || offer == null) return;
            if (Current.TreasureOffers == null) Current.TreasureOffers = new List<TreasureOfferRecord>();
            Current.TreasureOffers.Add(new TreasureOfferRecord { Round = offer.Round, Kind = offer.Kind, Pool = offer.Pool, Reroll = reroll, Ids = new List<string>(offer.Treasures) });
        }

        /// <summary>0.35.1: treasures shown in the last few FINISHED runs (read-only from history.jsonl; runs saved before 0.35.1 have
        /// no treasure screens and add nothing). Bounded: RecentRunsForTreasures runs.</summary>
        public static int RecentRunsForTreasures = 3;
        public void LoadRecentTreasures()
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            try
            {
                foreach (var run in Store.History().OrderByDescending(r => r.EndedUtc ?? r.UpdatedUtc ?? "", StringComparer.Ordinal).Take(RecentRunsForTreasures))
                    foreach (var o in run.TreasureOffers ?? new List<TreasureOfferRecord>())
                        foreach (var id in o.Ids.Distinct()) { int n; counts.TryGetValue(id, out n); counts[id] = n + 1; }
            }
            catch (Exception e) { Log.Add("recent treasure history unavailable: " + e.GetBaseException().Message); }
            Rewards.RecentRunTreasures = counts;
        }

        private void NotifyEnded()
        {
            var handler = RunEnded;
            if (handler == null) return;
            try { handler(Current); } catch (Exception e) { Log.Add("run end handler failed: " + e.GetBaseException().Message); }
        }

        public RewardOffer CurrentOffer { get { return Current != null && Current.PendingOffers.Count > 0 ? Current.PendingOffers[0] : null; } }

        /// <summary>0.29: rerolls left on the current offer (0 for a bucket offer or when the limit is spent).</summary>
        public int RerollsLeft
        {
            get
            {
                var o = CurrentOffer;
                if (o == null || Current.Phase != RunPhase.Reward) return 0;
                return Math.Max(0, RerollLimitOf(o) - o.RerollsUsed);
            }
        }

        private int RerollLimitOf(RewardOffer o) { return o.RerollsUsed == 0 ? (o.Kind == "Bucket" ? Rules.BucketRerolls : Rules.TreasureRerolls) : o.RerollLimit; }

        /// <summary>
        /// 0.29.1: replaces the current card bucket offer with a new one built by the same generator (RewardGenerator.Buckets:
        /// the run's classes, runes, deck, archetypes and synergy, Fabled and empty-bucket rules) from a derived seed. Up to four
        /// seeds are tried for a set that differs from the current one. The Fabled bucket stays "offered" once it has been
        /// shown (a reroll never brings a once-per-run Fabled bucket back). Spends one reroll of THIS offer and saves the run
        /// before returning; adds no cards. Returns null when rerolled, else why not (nothing changed).
        /// </summary>
        public string RerollBuckets(int round)
        {
            if (Current == null || Current.Phase != RunPhase.Reward) return "no reward screen is open";
            var offer = CurrentOffer;
            if (offer == null || offer.Kind != "Bucket") return "only a card bucket offer can be rerolled here";
            if (offer.Round != round) return "the offer on screen changed (round " + offer.Round + ")";
            if (RerollsLeft <= 0) return "no rerolls left on this offer";
            int limit = RerollLimitOf(offer);
            int n = offer.RerollsUsed + 1;
            Func<RewardOffer, string> key = o => string.Join("/", o.Buckets.Select(b => string.Join("|", b.Cards.OrderBy(c => c, StringComparer.Ordinal).ToArray())).OrderBy(s => s, StringComparer.Ordinal).ToArray());
            string before = key(offer);
            var records = Current.BucketOffers.Where(r => r.Round == offer.Round).ToList();
            // 0.29.3: several candidates, keep the one that shares the fewest cards and titles with the screen it replaces
            // (client 2026-11-21: a reroll kept two of three bucket titles). Ties keep the earliest seed (deterministic).
            var oldCards = new HashSet<string>(offer.Buckets.SelectMany(b => b.Cards), StringComparer.Ordinal);
            var oldTitles = new HashSet<string>(offer.Buckets.Where(b => b.Cards.Count > 0).Select(b => b.Title ?? ""), StringComparer.Ordinal);
            RewardOffer fresh = null; int bestOverlap = int.MaxValue; long keptSeed = 0;
            var fabledBefore = Current.FabledBucketOffered;
            // the generator records every offer it builds (history, Legendary Boom count, Fabled/empty counters): only the
            // kept candidate may count, so the run's counters are restored after each try and the kept seed is rebuilt once
            var history = new List<string>(Current.BucketHistory); int boom = Current.LegendaryBoomOffers, empties = Current.EmptyBucketsOffered, fabledRound = Current.FabledBucketRound;
            Action restore = () => { Current.BucketHistory.Clear(); Current.BucketHistory.AddRange(history); Current.LegendaryBoomOffers = boom; Current.EmptyBucketsOffered = empties;
                Current.FabledBucketRound = fabledRound; Current.FabledBucketOffered = fabledBefore || offer.Buckets.Any(b => b.Category == "Fabled"); };
            for (int attempt = 0; attempt < 6; attempt++)
            {
                long seed = DuelsRandom.For(offer.Seed, "bucket-reroll", n * 8 + attempt).Next(int.MaxValue);
                restore();                                                         // a shown Fabled bucket stays used
                var candidate = Rewards.Buckets(Current, offer.Round, seed);
                if (candidate == null || candidate.Buckets.Count < Rules.BucketCount || key(candidate) == before) continue;
                int overlap = candidate.Buckets.SelectMany(b => b.Cards).Count(oldCards.Contains) * 2
                    + candidate.Buckets.Count(b => b.Cards.Count > 0 && oldTitles.Contains(b.Title ?? "")) * 3;
                if (overlap < bestOverlap) { bestOverlap = overlap; fresh = candidate; keptSeed = seed; }
                if (overlap == 0) break;
            }
            restore();
            if (fresh != null) fresh = Rewards.Buckets(Current, offer.Round, keptSeed);   // deterministic: the same offer, counted once
            if (fresh == null)
            {
                Current.BucketOffers.RemoveAll(r => r.Round == offer.Round);       // the generator's history records of the failed tries
                Current.BucketOffers.AddRange(records);
                return "no different legal bucket set exists for this round";
            }
            fresh.RerollLimit = limit;
            fresh.RerollsUsed = n;
            fresh.OriginalBuckets = offer.OriginalBuckets ?? offer.Buckets;
            fresh.Seed = offer.Seed;
            Current.PendingOffers[0] = fresh;
            Log.Add("round " + round + " buckets rerolled (" + n + "/" + limit + "): [" + string.Join(", ", offer.Buckets.Select(b => b.Title).ToArray()) + "] -> [" + string.Join(", ", fresh.Buckets.Select(b => b.Title).ToArray()) + "]");
            Save();
            return null;
        }

        /// <summary>
        /// 0.29: replaces the current treasure offer with a new draw under the SAME rules (RewardGenerator.Treasures with the
        /// previous choices excluded; if that leaves fewer choices, a draw without the exclusion that differs from the current
        /// set). Spends one reroll and saves the run before returning, so the new choices survive a restart. It grants, removes
        /// or activates nothing. 'round'/'kind' must match the offer on screen (a stale click is refused). Returns null when
        /// rerolled, else why not (then nothing changed and no reroll is spent).
        /// </summary>
        public string RerollTreasures(int round, string kind)
        {
            if (Current == null || Current.Phase != RunPhase.Reward) return "no reward screen is open";
            var offer = CurrentOffer;
            if (offer == null || offer.Kind == "Bucket") return "only a treasure offer can be rerolled";
            if (offer.Round != round || offer.Kind != kind) return "the offer on screen changed (round " + offer.Round + " " + offer.Kind + ")";
            if (RerollsLeft <= 0) return "no rerolls left on this offer";
            int limit = RerollLimitOf(offer);
            int n = offer.RerollsUsed + 1;
            long seed = DuelsRandom.For(offer.Seed, "reroll", n).Next(int.MaxValue);
            var previous = new HashSet<string>(offer.Treasures, StringComparer.Ordinal);
            var fresh = Rewards.Treasures(Current, offer.Kind, offer.Round, seed, previous);
            if (fresh == null || fresh.Treasures.Count < offer.Treasures.Count)
            {
                var plain = Rewards.Treasures(Current, offer.Kind, offer.Round, seed);
                if (plain != null && plain.Treasures.Count >= offer.Treasures.Count && !new HashSet<string>(plain.Treasures).SetEquals(previous)) fresh = plain;
            }
            if (fresh == null || fresh.Treasures.Count == 0 || new HashSet<string>(fresh.Treasures).SetEquals(previous))
                return "no other eligible treasures exist for this offer";
            fresh.RerollLimit = limit;
            fresh.RerollsUsed = n;
            fresh.OriginalTreasures = offer.OriginalTreasures ?? new List<string>(offer.Treasures);
            fresh.Seed = offer.Seed;   // the offer's identity; each reroll's seed is derived from it and n
            if (fresh.Note == null) fresh.Note = offer.Note;
            Current.PendingOffers[0] = fresh;
            RecordTreasureOffer(fresh, true);
            Log.Add("round " + round + " " + kind + " treasures rerolled (" + n + "/" + limit + "): [" + string.Join(",", offer.Treasures.ToArray()) + "] -> [" + string.Join(",", fresh.Treasures.ToArray()) + "]");
            Save();
            return null;
        }

        /// <summary>0.29: a choice from the screen, accepted only for the offer it was made on (kind and round), so a
        /// duplicate click or a save that arrives after the offer moved on never picks from the next offer.</summary>
        public bool ChooseReward(int index, string expectedKind, int expectedRound, out string why)
        {
            why = null;
            var offer = Current == null || Current.Phase != RunPhase.Reward ? null : CurrentOffer;
            if (offer == null) { why = "no reward is pending"; return false; }
            if (offer.Kind != expectedKind || offer.Round != expectedRound) { why = "stale choice for round " + expectedRound + " " + expectedKind + " (pending: round " + offer.Round + " " + offer.Kind + ")"; return false; }
            ChooseReward(index);
            return true;
        }

        /// <summary>Picks option index (treasure or bucket) of the first pending offer.</summary>
        public void ChooseReward(int index)
        {
            Require(RunPhase.Reward);
            var offer = Current.PendingOffers[0];
            var record = new RewardRecord { Round = offer.Round, Kind = offer.Kind, Seed = offer.Seed, Utc = RunState.Now() };
            if (offer.Kind == "Bucket")
            {
                if (index < 0 || index >= offer.Buckets.Count) throw new ArgumentOutOfRangeException("index");
                var bucket = offer.Buckets[index];
                Current.MarkBucketChosen(offer, index);                       // 0.25 reward history
                Current.Deck.AddRange(bucket.Cards);                          // an empty bucket (0.25) adds nothing
                if (CardPool.UsesRunes(Current.HeroClasses)) Current.DeckRunes = CardPool.Describe(Pool.Runes(Current.Deck));
                record.Chosen = bucket.Theme;
                record.CardsAdded.AddRange(bucket.Cards);
                Current.RecentThemes.Add(bucket.Theme);
                foreach (var b in offer.Buckets) if (!Current.RecentThemes.Contains(b.Theme)) Current.RecentThemes.Add(b.Theme);
                while (Current.RecentThemes.Count > 6) Current.RecentThemes.RemoveAt(0);
            }
            else
            {
                if (index < 0 || index >= offer.Treasures.Count) throw new ArgumentOutOfRangeException("index");
                string id = offer.Treasures[index];
                if (offer.Kind == "Passive") Current.PassiveTreasures.Add(id); else Current.ActiveTreasures.Add(id);
                record.Chosen = id;
                // 0.20: Blade + Hilt of Quel'Delar are forged into Quel'Delar (one card replaces both, once).
                if (QuelDelar.Assemble(Current.ActiveTreasures)) { record.CardsAdded.Add(QuelDelar.Sword); Log.Add("Quel'Delar forged from the Blade and the Hilt"); }
            }
            Current.RewardHistory.Add(record);
            Current.PendingOffers.RemoveAt(0);
            if (Current.PendingOffers.Count == 0 && Current.BucketDue > 0)
            {
                int due = Current.BucketDue;
                Current.BucketDue = 0;
                AddBucketOffer(due);
            }
            if (Current.PendingOffers.Count == 0)
            {
                Current.Phase = RunPhase.Ready;
                Current.NextOpponent = GenerateOpponent(Current, Current.MatchNumber + 1);
            }
            Save();
        }

        /// <summary>
        /// Voluntary retirement. Only an explicit, confirmed player action may retire a run: the caller passes the verified
        /// origin (RetireOrigin). Navigation, scene changes, animations, timeouts and client saves are never origins.
        /// Idempotent: a second call (duplicate callback) changes nothing and returns false.
        /// </summary>
        public bool Abandon(string origin)
        {
            if (!RetireOrigin.IsValid(origin)) throw new InvalidOperationException("Retirement refused: no verified player action (origin '" + origin + "').");
            if (Current == null || Current.IsOver) return false;
            Current.Phase = RunPhase.Abandoned;
            Current.EndKind = RunEndKind.Retired;
            Current.RetiredBy = origin;
            Current.EndReason = "retired at " + Current.Wins + "-" + Current.Losses;
            Current.EndedUtc = RunState.Now();
            Save();
            Store.Archive(Current);
            Log.Add("run " + Current.RunId + " retired by " + origin + " at " + Current.Wins + "-" + Current.Losses);
            NotifyEnded();
            return true;
        }

        /// <summary>
        /// Opt-in recovery (config Recovery.RestoreRetiredRun) of a run that 0.5 or earlier retired without a verified
        /// player action. Only when no run is in progress; the archived files are kept untouched (a copy becomes the
        /// current run). Returns null when restored, else why not.
        /// </summary>
        public string RecoverRetired(string runId)
        {
            if (string.IsNullOrEmpty(runId)) return "no run id";
            if (Current != null && !Current.IsOver) return "a run is in progress (" + Current.RunId + "); finish or retire it first";
            var archived = Store.History().FirstOrDefault(h => h.RunId == runId);
            if (archived == null) return "run " + runId + " is not in the Duels history";
            if (archived.Phase != RunPhase.Abandoned) return "run " + runId + " ended normally (" + archived.Phase + "); only retired runs can be restored";
            if (!string.IsNullOrEmpty(archived.RetiredBy)) return "run " + runId + " was retired by a confirmed player action (" + archived.RetiredBy + ")";
            if (string.IsNullOrEmpty(archived.HeroCardId) || archived.Deck.Count == 0) return "run " + runId + " never got past the loadout; nothing to restore";
            var run = archived;
            run.Phase = run.PendingOffers.Count > 0 ? RunPhase.Reward : RunPhase.Ready;
            run.EndKind = null; run.EndReason = null; run.EndedUtc = null; run.RetiredBy = null;
            run.InMatchSince = null;
            run.RecoveredUtc = RunState.Now();
            if (run.Phase == RunPhase.Ready && run.NextOpponent == null) run.NextOpponent = GenerateOpponent(run, run.MatchNumber + 1);
            Current = run;
            Save();
            Log.Add("run " + runId + " restored at " + run.Wins + "-" + run.Losses + " (phase " + run.Phase + "); its archived files were kept");
            return null;
        }

        public void ClearFinished()
        {
            if (Current != null && Current.IsOver) Current = null;
        }

        private void Require(string phase)
        {
            if (Current == null) throw new InvalidOperationException("No active Duels run.");
            if (Current.Phase != phase) throw new InvalidOperationException("Run is in phase " + Current.Phase + ", expected " + phase + ".");
        }

        private void Save() { Store.Save(Current); }
    }
}
