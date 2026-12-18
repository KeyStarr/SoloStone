using System;
using System.Collections.Generic;
using System.Linq;

using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

namespace SoloStoneMods.Duels.Content
{
    using Card = SabberStoneCore.Model.Card;
    using Zone = SabberStoneCore.Enums.Zone;
    using Game = SabberStoneCore.Model.Game;

    public sealed class ContentEntry
    {
        public string Id;
        public string Kind;                 // Hero, HeroPower, Signature, Passive, Active, Support
        public string Pool = "";            // treasure pool for Passive/Active
        public Action<Card> Configure;      // null: data only (hero portraits need no script)
        public string[] Requires = new string[0];   // support cards (enchantments, tokens) registered with it
        public string Notes = "";
        /// <summary>Passive Treasures: what happens at the start of every match of the run (player enchantment or one-time
        /// effect). Arguments: the owner and the passive's own card entity (the Start of Game source, which also sources
        /// the enchantment it attaches).</summary>
        public Action<SabberStoneCore.Model.Entities.Controller, SabberStoneCore.Model.Entities.IPlayable> GameStart;
        /// <summary>0.20: the client player enchantment the passive attaches (null: none, e.g. a trigger on the passive card).</summary>
        public string PlayerEnchantment;
        /// <summary>0.20: the passive's effect is a trigger or aura for the whole match (activating it mid-match is the same
        /// engine change as at Start of Game); false for one-time openers (draws, deck changes, Spell Damage set at the start).
        /// Read by the DebugToolkit's "Activate now".</summary>
        public bool MatchLong;
        /// <summary>"(Improves during run)": the card reads its @ from TAG_SCRIPT_DATA_NUM_1, which the match sets from the
        /// run's completed matches (DuelsTreasureUpgradeService). Upgrade = the value at each level (level 0 = the client's own
        /// value); null = DuelsTreasureUpgradeService.Ladder(1): 1..8.</summary>
        public bool ImprovesDuringRun;
        public int[] Upgrade;
        public string UpgradeMeaning = "";
        /// <summary>A "Passive." Hero Power (never usable): its Trigger is switched on at the start of each match
        /// (ActivatePassiveHeroPowers), because the engine only activates the triggers of its own passive powers.</summary>
        public bool PassiveHeroPower;
        /// <summary>SoloStone-custom name/text of a Duels-only card (user-approved redesigns, 0.12: Savage Instincts, Stalking
        /// Pride). Applied to the catalog (plugin screens, engine card) and shown by the client for this card id only
        /// (Plugin\DuelsCardText); null keeps the client's own.</summary>
        public string CustomName, CustomText;
        /// <summary>SoloStone-custom Hero Power that takes the slot of an original one (0.13: Forbidden Bargain on the client
        /// card EVIL Grasp replaces Willow's Soulcial Studies). The original stays in the catalog as an inactive power of that
        /// hero (CatalogHero.InactivePowers); the native Hero Power screen shows this card in its place.</summary>
        public string ReplacesPower, ForHero;
        /// <summary>Custom cost of a custom Hero Power (null: the client card's own cost).</summary>
        public int? CustomCost;
    }

    /// <summary>
    /// Every Duels card the plugin scripts. A card is PLAYABLE (offered to the player or an AI opponent) only when it is
    /// registered here AND listed as passing in the embedded test status (data\duels-content-status.tsv, written by the
    /// headless test suite). Implemented-but-untested content therefore never reaches a reward pool.
    /// </summary>
    public sealed class ContentRegistry : IDuelsContent
    {
        private readonly Dictionary<string, ContentEntry> entries = new Dictionary<string, ContentEntry>(StringComparer.Ordinal);
        private readonly HashSet<string> tested = new HashSet<string>(StringComparer.Ordinal);
        private readonly DuelsCatalog catalog;
        public readonly List<string> Log = new List<string>();
        /// <summary>"(Improves during run)" values, built from the entries that declare an Upgrade.</summary>
        public readonly DuelsTreasureUpgradeService Upgrades = new DuelsTreasureUpgradeService();

        public ContentRegistry(DuelsCatalog catalog)
        {
            this.catalog = catalog;
            TuralyonContent.Add(this);
            StelinaContent.Add(this);
            MozakiContent.Add(this);
            IlluciaContent.Add(this);
            OmuContent.Add(this);
            LilianContent.Add(this);
            SlateContent.Add(this);
            WillowContent.Add(this);
            FireheartContent.Add(this);
            SaiContent.Add(this);
            RattlegoreContent.Add(this);
            RenoContent.Add(this);                   // 0.35: Reno Jackson (dual-class Mage + Rogue)
            TreasureContent.Add(this);
            FinalTreasures.Add(this);                // 0.20: the rest of the final-season treasure pools
            FinalTreasureActives.Add(this);
            FinalTreasures2.Add(this);               // 0.21
            FinalTreasures3.Add(this);               // 0.22
            CustomTreasures.Add(this);               // 0.26: the user's custom passives (implemented + hosted ones)
            CustomActiveTreasures.Add(this);         // 0.28: the user's 24 custom actives
            foreach (var id in entries.Keys) DuelsEngineHooks.DuelsCards.Add(id);
            foreach (var e in entries.Values) if (e.PassiveHeroPower) DuelsPassivePowers.Ids.Add(e.Id);
            DuelsOverload.PreventingPowers.Add(FireheartContent.Stormcatcher);   // 0.14: "You can't be Overloaded."
            foreach (var e in entries.Values.Where(x => x.ReplacesPower != null && x.ForHero != null))
            {
                var hero = catalog == null ? null : catalog.Hero(e.ForHero);
                int at = hero == null ? -1 : hero.Powers.IndexOf(e.ReplacesPower);
                if (at < 0) continue;
                hero.Powers[at] = e.Id;
                if (!hero.InactivePowers.Contains(e.ReplacesPower)) hero.InactivePowers.Add(e.ReplacesPower);
                PowerReplacements[e.ReplacesPower] = e.Id;
            }
            foreach (var e in entries.Values)
            {
                var card = catalog == null ? null : catalog.Card(e.Id);
                if (e.CustomCost != null && card != null) card.Tags[48] = e.CustomCost.Value;
                if (e.CustomName != null) { CustomNames[e.Id] = e.CustomName; if (card != null) card.Name = e.CustomName; }
                if (e.CustomText != null) { CustomTexts[e.Id] = e.CustomText; if (card != null) card.Text = e.CustomText; }
            }
            foreach (var e in entries.Values.Where(x => x.ImprovesDuringRun || x.Upgrade != null))
            {
                e.ImprovesDuringRun = true;
                Upgrades.Define(e.Id, e.UpgradeMeaning, e.Upgrade ?? DuelsTreasureUpgradeService.Ladder(1));
            }
            Active = this;
        }

        /// <summary>0.35: the registry the running Duels build uses (in-match effects that read treasure pools: Uldum Treasure Cache).</summary>
        public static ContentRegistry Active;

        /// <summary>Card id -> SoloStone-custom name / raw text (see ContentEntry.CustomName/CustomText).</summary>
        public static readonly Dictionary<string, string> CustomNames = new Dictionary<string, string>(StringComparer.Ordinal);
        public static readonly Dictionary<string, string> CustomTexts = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Original Hero Power id -> the custom power shown in its place (ContentEntry.ReplacesPower).</summary>
        public static readonly Dictionary<string, string> PowerReplacements = new Dictionary<string, string>(StringComparer.Ordinal);

        public void Add(ContentEntry entry) { entries[entry.Id] = entry; }

        public IEnumerable<ContentEntry> Entries { get { return entries.Values; } }

        public ContentEntry Entry(string id)
        {
            ContentEntry e;
            return id != null && entries.TryGetValue(id, out e) ? e : null;
        }

        /// <summary>Status TSV: cardId TAB tested(yes/no) ...; only "yes" rows unlock content.</summary>
        public void LoadTestStatus(string tsv)
        {
            tested.Clear();
            foreach (var raw in (tsv ?? "").Split('\n'))
            {
                var cols = raw.TrimEnd('\r').Split('\t');
                if (cols.Length < 2 || cols[0] == "cardId" || cols[0].StartsWith("#")) continue;
                if (cols[1].Trim() == "yes") tested.Add(cols[0].Trim());
            }
        }

        /// <summary>Test harness only: marks content as verified for this process.</summary>
        public void MarkTested(string id) { tested.Add(id); }

        public bool IsImplemented(string id) { return entries.ContainsKey(id); }
        public bool IsTested(string id) { return tested.Contains(id); }

        public bool IsPlayable(string cardId)
        {
            var e = Entry(cardId);
            // 0.20: a requirement is met by a Duels-registered card or by a card the engine already scripts (tokens such as
            // Patches the Pirate are never re-registered: that would replace the engine's own script).
            return e != null && tested.Contains(cardId) && e.Requires.All(r => entries.ContainsKey(r) || EngineCards.Has(r));
        }

        /// <summary>0.20: the treasure manifest (data\duels-treasures-master.json). When set, it alone decides pool membership
        /// (final-season pools; removed treasures never), so there is one list for every reward path.</summary>
        public TreasureManifest Manifest;

        public IList<string> TreasurePool(string pool)
        {
            if (Manifest != null)
                return Manifest.Pool(pool).Where(id => { var e = Entry(id); return e != null && (e.Kind == "Passive" || e.Kind == "Active"); })
                    .Concat(CustomTreasures.Pools.Where(kv => kv.Value == pool && Entry(kv.Key) != null).Select(kv => kv.Key))   // 0.26 custom passives
                    .Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
            return entries.Values.Where(e => (e.Kind == "Passive" || e.Kind == "Active") && e.Pool == pool).Select(e => e.Id)
                .OrderBy(id => id, StringComparer.Ordinal).ToList();
        }

        private static System.Reflection.MethodInfo processTasks;

        /// <summary>
        /// Start of Game for one player of a Duels match: every Passive Treasure becomes its own card entity (the passive
        /// card itself, in the owner's SETASIDE zone) marked as a pending Start of Game source. The engine resolves it in
        /// MainBegin (StartOfGameRules.Resolve: after both mulligans, before the first turn, first player first) in a
        /// TRIGGER block sourced by that card, and SoloStone presents such blocks with the client's own Start of Game
        /// reveal (TriggerKeyword 968, history tile, OVERRIDE_HISTORY). Call before MainBegin. Returns the sources; unknown,
        /// unscripted or unplayable ids are skipped and reported (nothing is invented for a player without passives).
        /// </summary>
        public List<SabberStoneCore.Model.Entities.IPlayable> AddPassiveSources(SabberStoneCore.Model.Entities.Controller player,
            IEnumerable<string> passives, bool requirePlayable = true)
        {
            var sources = new List<SabberStoneCore.Model.Entities.IPlayable>();
            if (player == null || passives == null) return sources;
            foreach (var id in passives)
            {
                var e = Entry(id);
                if (e == null || e.Kind != "Passive" || e.GameStart == null || (requirePlayable && !IsPlayable(id))) { Log.Add("passive " + id + " skipped (not playable)"); continue; }
                Card card;
                try { card = SabberStoneCore.Model.Cards.FromId(id); } catch (KeyNotFoundException) { card = null; }
                if (card == null || !SabberStoneCore.Actions.StartOfGameRules.HasEffect(card)) { Log.Add("passive " + id + " skipped (not registered as a Start of Game card)"); continue; }
                var owner = player;
                var zone = (SabberStoneCore.Model.Zones.IZone)player.SetasideZone;
                int eid = -1, pos = -1; SabberStoneCore.Model.Entities.IEntity creator = null;
                var source = SabberStoneCore.Model.Entities.Entity.FromCard(ref owner, ref card, null, ref zone, ref eid, ref pos, ref creator);
                source[SabberStoneCore.Actions.StartOfGameRules.Pending] = 1;
                sources.Add(source);
                SoloStoneMods.Duels.Engine.Ai.AiPassiveView.Passives.Add(id);   // 0.33: public to both players, also in the AI's view
            }
            return sources;
        }

        /// <summary>
        /// Headless tests only: creates the sources and resolves them at once, exactly as StartOfGameRules.Resolve does
        /// (TRIGGER block sourced by the passive card, effect, tasks processed). Returns what was applied.
        /// </summary>
        public List<string> ApplyPassivesNow(SabberStoneCore.Model.Entities.Controller player, IEnumerable<string> passives, bool requirePlayable = true)
        {
            var applied = new List<string>();
            if (player == null) return applied;
            var game = player.Game;
            if (processTasks == null) processTasks = typeof(Game).GetMethod("ProcessTasks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            foreach (var source in AddPassiveSources(player, passives, requirePlayable))
            {
                source[SabberStoneCore.Actions.StartOfGameRules.Pending] = -1;
                if (game.History) game.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.BlockStart(SabberStoneCore.Enums.BlockType.TRIGGER, source.Id, "", -1, 0, -1));
                Entry(source.Card.Id).GameStart(player, source);
                processTasks.Invoke(game, null);
                if (game.History) game.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.BlockEnd());
                applied.Add(source.Card.Id);
            }
            return applied;
        }

        /// <summary>Declares every scripted Passive Treasure as an engine Start of Game card (once per process). The engine
        /// only resolves sources that are marked pending, so normal SoloStone games are unaffected (passive cards never
        /// reach a deck).</summary>
        private int DeclareStartOfGame()
        {
            int count = 0;
            foreach (var e in entries.Values.Where(x => x.Kind == "Passive" && x.GameStart != null))
            {
                Card card;
                try { card = SabberStoneCore.Model.Cards.FromId(e.Id); } catch (KeyNotFoundException) { continue; }
                if (card == null || SabberStoneCore.Actions.StartOfGameRules.HasEffect(card)) continue;
                var entry = e;
                SabberStoneCore.Actions.StartOfGameRules.Declare(card, source => entry.GameStart(source.Controller, source), null, 0, false);
                count++;
            }
            return count;
        }

        /// <summary>"(Improves during run)" for one match: each player's run values (from that player's COMPLETED MATCHES,
        /// 0.34.0) on this game only - existing deck/hand cards now, cards created later as they appear (DuelsUpgradeHooks).
        /// The run wins are kept for the cards that count wins (Loyal Sidekick). Returns how many existing entities were set.</summary>
        public int ApplyRunUpgrades(Game game, int player1Wins, int player2Wins, int player1Matches, int player2Matches)
        {
            DuelsRunWins.Set(game, player1Wins, player2Wins);   // 0.21: Loyal Sidekick
            return DuelsUpgradeHooks.Apply(game, Upgrades, player1Matches, player2Matches);
        }

        /// <summary>Tests and tools: the same number as wins and as completed matches.</summary>
        public int ApplyRunUpgrades(Game game, int player1Record, int player2Record)
        {
            return ApplyRunUpgrades(game, player1Record, player2Record, player1Record, player2Record);
        }

        /// <summary>One match of a Duels run: wins and completed matches of both runs from the setup.</summary>
        public int ApplyRunUpgrades(Game game, MatchSetup setup)
        {
            int p1Matches = setup.PlayerMatches;
            int p2Matches = DuelsTreasureUpgradeService.CompletedMatches(setup.Opponent, p1Matches);
            int p2Wins = setup.Opponent == null ? setup.PlayerWins : setup.Opponent.Difficulty;
            return ApplyRunUpgrades(game, setup.PlayerWins, p2Wins, p1Matches, p2Matches);
        }

        /// <summary>Start of a Duels match: switches on the trigger of each player's passive Hero Power (Mind Tether).
        /// Returns how many were switched on. Safe to call twice.</summary>
        /// <summary>0.35: the Imbue branch of the next match's AI Reno ("wisp"/"bronze"; null: from its deck), set by the match bridge.</summary>
        public static string OpponentImbuePreference;

        public int ActivatePassiveHeroPowers(Game game)
        {
            int n = 0;
            foreach (var p in new[] { game.Player1, game.Player2 })
            {
                var power = p.Hero == null ? null : p.Hero.HeroPower;
                var e = power == null ? null : Entry(power.Card.Id);
                if (e == null || !e.PassiveHeroPower) continue;
                if (DuelsPassivePowers.Activate(power)) n++;
            }
            RenoImbue.MarkSeats(game, OpponentImbuePreference);   // 0.35: Reno's seats (AI flag, the opponent archetype's Imbue branch)
            OpponentImbuePreference = null;
            return n;
        }

        /// <summary>0.7 name: both players at the same record.</summary>
        public int SetImprovingCounts(Game game, int wins) { return ApplyRunUpgrades(game, wins, wins); }

        /// <summary>Registers every scripted card (and its support cards) in the engine. Safe to call more than once.</summary>
        public int RegisterAll()
        {
            int count = 0;
            foreach (var e in entries.Values.OrderBy(e => e.Kind == "Support" ? 0 : 1))
            {
                var source = catalog.Card(e.Id);
                if (source == null) { Log.Add("catalog has no card " + e.Id + "; skipped"); continue; }
                try
                {
                    // SoloStone 0.7 shares Dungeon Run passives with Duels. Their registered
                    // start callbacks use the original card's Power.Aura by asset ID.
                    // Replacing that card with a scriptless Duels source breaks both modes.
                    if (e.Kind == "Passive" && e.Id.StartsWith("LOOTA_", StringComparison.Ordinal))
                    {
                        var native = EngineCards.Get(e.Id);
                        if (native != null && SabberStoneCore.Actions.StartOfGameRules.HasEffect(native))
                        {
                            count++;
                            continue;
                        }
                    }
                    var card = EngineCards.Register(source, e.Configure);
                    card.Implemented = true;
                    count++;
                }
                catch (Exception error) { Log.Add("register " + e.Id + " failed: " + error.GetBaseException().Message); }
            }
            try { DeclareStartOfGame(); }
            catch (Exception error) { Log.Add("Start of Game declaration failed: " + error.GetBaseException().Message); }
            return count;
        }
    }
}
