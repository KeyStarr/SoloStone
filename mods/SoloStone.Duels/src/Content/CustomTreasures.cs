using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

namespace SoloStoneMods.Duels.Content
{
    using Card = SabberStoneCore.Model.Card;
    using Game = SabberStoneCore.Model.Game;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using Playable = SabberStoneCore.Model.Entities.Playable;
    using Trigger = SabberStoneCore.Triggers.Trigger;
    using MultiTrigger = SabberStoneCore.Triggers.MultiTrigger;
    using Aura = SabberStoneCore.Auras.Aura;
    using AuraType = SabberStoneCore.Auras.AuraType;
    using IAura = SabberStoneCore.Auras.IAura;
    using EffectOperator = SabberStoneCore.Enchants.EffectOperator;

    /// <summary>One custom passive treasure of data\custom-treasures.json.</summary>
    public sealed class CustomTreasureDef
    {
        public string Design, Name, Expansion, Pool, Text, Host, Status, Question;
        public TreasureRule Rule;
        public bool Implemented;   // a script exists in this version (CustomTreasures.Scripts)
    }

    /// <summary>
    /// 0.26: the user's 42 custom passive treasures (data\custom-treasures.json, English text verbatim). Each is shown on a HOST
    /// card - an unused client treasure card renamed and re-texted for it (ContentEntry.CustomName/CustomText) - and joins its
    /// pool only when (1) its status is "implemented" here, (2) its behaviour test passed (duels-content-status.tsv, as every
    /// treasure), (3) its eligibility rule allows it for the run. Ambiguous / unsupported designs are never offered.
    /// Effects use the engine's own mechanic entry points (DuelsTreasureHooks: Imbue, Prepare, Herald, Old God abilities,
    /// Kindred, Discover with its options) or ordinary triggers; "first ... each turn" = FinalTreasures.FirstThisTurn.
    /// </summary>
    public static class CustomTreasures
    {
        public static readonly List<CustomTreasureDef> Defs = new List<CustomTreasureDef>();
        /// <summary>Host card id -> pool key, for the treasures registered (implemented) in this build.</summary>
        public static readonly Dictionary<string, string> Pools = new Dictionary<string, string>(StringComparer.Ordinal);
        public static bool Enabled = true;
        public static readonly List<string> Log = new List<string>();
        public static string TentacleToken;

        private static CustomTask Do(Action<Game, Controller, IEntity, IPlayable> body) { return new CustomTask((g, c, s, t, stack) => body(g, c, s, t)); }
        private static Trigger After(TriggerType type, TriggerSource src, Action<Game, Controller, IEntity, IPlayable> body) { return new Trigger(type) { TriggerSource = src, SingleTask = Do(body) }; }
        private static IEffect Fx(string name, int n) { return EngineCards.Effect(name, n); }
        private static bool First(IEntity s) { return FinalTreasures.FirstThisTurn(s); }
        private static void Draw(Controller c) { SabberStoneCore.Actions.Generic.Draw(c); }
        private static void Buff(IPlayable p, int atk, int hp)
        {
            var m = p as Minion; if (m == null) return;
            m.AttackDamage += atk; m.BaseHealth += hp;
        }
        private static bool Assembled(IPlayable p) { return p != null && p[SabberStoneCore.Actions.AssembleRules.FirstHalf] != 0; }
        private static void AddCopyToHand(Game g, Controller c, IEntity s, Card card, int cut, int floor)
        {
            if (card == null || c.HandZone.IsFull) return;
            int before = c.HandZone.Count;
            TaskRunner.Run(new AddCardTo(card.Id, EntityType.HAND), g, c, s, null);
            if (c.HandZone.Count <= before) return;
            var e = c.HandZone[c.HandZone.Count - 1] as Playable;
            if (e == null) return;
            int n = Math.Min(cut, Math.Max(0, e.Cost - floor));
            if (n > 0) SabberStoneCore.Actions.CostRules.AddModifier(e, EffectOperator.SUB, n);
        }

        /// <summary>Script per design id: (registry, host id) -> registers the ContentEntry. Missing = not implemented in this version.</summary>
        public static readonly Dictionary<string, Action<ContentRegistry, string>> Scripts = new Dictionary<string, Action<ContentRegistry, string>>(StringComparer.Ordinal)
        {
            // Wisdom of the Ancients: The first time you play a Choose One card each turn, draw a card.
            { "TLV-DUELS-PASSIVE-02", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                { if (t != null && t.Card[GameTag.CHOOSE_ONE] > 0 && First(s)) Draw(c); }), "Choose One = the card's CHOOSE_ONE tag.") },
            // Ysera's Blessing: The first time you Imbue your Hero Power each turn, Imbue it again.
            { "TLV-DUELS-PASSIVE-03", (r, id) => { DuelsTreasureHooks.OnImbue[id] = (c, p, src) => { if (First(p)) SabberStoneCore.Actions.ImbueRules.Imbue(c, p, 1); };
                Hook(r, id, "The extra Imbue does not trigger this again (hook re-entry guard)."); } },
            // Nature's Unity: Your Choose One cards have both effects combined.
            { "TLV-DUELS-PASSIVE-05", (r, id) => r.Add(new ContentEntry { Id = id, Kind = "Passive", MatchLong = true, Notes = "The engine's Choose Both state (Controller.ChooseBoth, as Fandral Staghelm).",
                GameStart = (c, src) => { c.ChooseBoth = true; } }) },
            // Primal Instinct: Your Kindred triggers twice.
            { "TLV-DUELS-PASSIVE-07", (r, id) => { DuelsTreasureHooks.KindredTwice.Add(id); Hook(r, id, "Every matched Kindred clause runs twice (KindredRules.BeginMatchedClause / HandDiscount)."); } },
            // Explorer's Compass: The first time you Discover a card each turn, it costs (1) less this turn.
            { "TLV-DUELS-PASSIVE-08", (r, id) => { DuelsTreasureHooks.OnDiscover[id] = (c, p, chosen) =>
                { if (chosen is Playable && First(p)) DuelsTreasureHooks.WhenInHand(c, chosen, card => SabberStoneCore.Actions.CostRules.AddModifier((Playable)card, EffectOperator.SUB, 1, c.Game.Turn)); };
                Hook(r, id, "A cost modifier that ends with the turn (engine CostRules), given once the Discovered card is in hand."); } },
            // Call of the Ancestors: Your Kindred effects always activate, even if their requirements aren't met.
            { "TLV-DUELS-PASSIVE-10", (r, id) => { DuelsTreasureHooks.KindredAlways.Add(id); Hook(r, id, "KindredRules.Match is true for this player; nothing else becomes automatic."); } },
            // Two Paths: The first time you Discover a card each turn, also get a random unchosen option.
            { "TLV-DUELS-PASSIVE-11", (r, id) => { DuelsTreasureHooks.OnDiscoverOptions[id] = (c, p, pick) =>
                {
                    if (pick.Value.Count == 0 || !First(p)) return;
                    var other = FinalTreasures.Pick(c.Game, pick.Value);
                    if (other == null) return;
                    AddCopyToHand(c.Game, c, p, other.Card, 0, 0);
                };
                Hook(r, id, "A new card of a random option that was not chosen (needs at least one unchosen option)."); } },
            // Chromie's Sands: The first card with Rewind you play each turn costs (2) less.
            { "TLV-DUELS-PASSIVE-14", (r, id) => AuraPassive(r, id, () => new IAura[] { new Aura(AuraType.HAND, Fx("ReduceCost", 2))
                {
                    Condition = new SelfCondition(p => p.Card[GameTag.REWIND] > 0 && !p.Controller.CardsPlayedThisTurn.Any(x => x != null && x[GameTag.REWIND] > 0)),
                    Restless = true
                } }, "Rewind cards in hand cost (2) less until a Rewind card has been played this turn.") },
            // Endless Retry: Your Rewinds keep BOTH potential outcomes.
            { "TLV-DUELS-PASSIVE-17", (r, id) => AuraPassive(r, id, () => new IAura[] { new Aura(AuraType.CONTROLLER, "END_036e") },
                "The engine's own 'keep both outcomes' state: Morchie's player aura END_036e, owned by the passive.") },
            // Heroes of Every Era: Your Fabled cards and the two cards bundled with each of them cost (2) less.
            { "TLV-DUELS-PASSIVE-18", (r, id) => AuraPassive(r, id, () => new IAura[] { new Aura(AuraType.HAND, Fx("ReduceCost", 2))
                {
                    Condition = new SelfCondition(p => SabberStoneCore.Actions.FabledRules.IsFabled(p.Card.Id) || SabberStoneCore.Actions.FabledRules.IsCompanion(p.Card.Id))
                } }, "Fabled cards and their companions (engine FabledRules) in hand.") },
            // Split Timeline: The first time you play a Legendary minion each turn, summon a 1/1 copy of it.
            { "TLV-DUELS-PASSIVE-19", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    if (!(t is Minion) || t.Card.Rarity != Rarity.LEGENDARY || !First(s)) return;
                    var m = FinalTreasures.Summon(c, t.Card.Id, s);
                    if (m != null) { m.AttackDamage = 1; m.BaseHealth = 1; m.Damage = 0; }
                }), "A new 1/1 minion of the same card (summoned: no Battlecry).") },
            // Murozond's Paradox: At the end of your turn, add a copy of the last non-Fabled card you played this turn to your hand.
            // It costs (2) less, but not less than (1).
            { "TLV-DUELS-PASSIVE-20", (r, id) => FinalTreasures.Passive(r, id, null, new MultiTrigger(
                After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    if (t == null || SabberStoneCore.Actions.FabledRules.IsFabled(t.Card.Id)) return;
                    s[GameTag.TAG_SCRIPT_DATA_ENT_1] = t.Card.AssetId; s[GameTag.TAG_SCRIPT_DATA_ENT_2] = g.Turn;
                }),
                new Trigger(TriggerType.TURN_END) { SingleTask = Do((g, c, s, t) =>
                {
                    if (s[GameTag.TAG_SCRIPT_DATA_ENT_2] != g.Turn || s[GameTag.TAG_SCRIPT_DATA_ENT_1] == 0) return;
                    AddCopyToHand(g, c, s, Cards.FromAssetId(s[GameTag.TAG_SCRIPT_DATA_ENT_1]), 2, 1);
                }) }), "A new card of the last non-Fabled card played this turn; (2) less but not below (1).") },
            // Omen of Ruin: The first time you play a card with Herald each turn, give the Soldier it summons +1/+1.
            { "TLV-DUELS-PASSIVE-21", (r, id) => { DuelsTreasureHooks.OnHeraldSoldier[id] = (c, p, soldier) => { if (First(p)) Buff(soldier, 1, 1); };
                Hook(r, id, "The Soldier of the turn's first Herald (HeraldRules.Resolve)."); } },
            // Scales of the Aspects: The first Dragon you play each turn gains +2/+2.
            { "TLV-DUELS-PASSIVE-23", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                { if (t is Minion && t.Card.IsRace(Race.DRAGON) && First(s)) Buff(t, 2, 2); }), null) },
            // Echo of the Cataclysm: The first time you play a card with Herald each turn, summon an additional Soldier of your Colossal.
            { "TLV-DUELS-PASSIVE-24", (r, id) => { DuelsTreasureHooks.OnHeraldSoldier[id] = (c, p, soldier) =>
                {
                    if (!First(p) || soldier == null) return;
                    var m = FinalTreasures.Summon(c, soldier.Card.Id, p);
                    if (m != null) { m[GameTag.TAG_SCRIPT_DATA_NUM_1] = soldier[GameTag.TAG_SCRIPT_DATA_NUM_1]; m.AttackDamage = ((Minion)soldier).AttackDamage; m.BaseHealth = ((Minion)soldier).BaseHealth; }
                };
                Hook(r, id, "A second Soldier with the same stats; it does not advance the Herald count."); } },
            // Unstoppable Colossi: Your Colossal minions and their appendages gain +2/+2 when summoned.
            { "TLV-DUELS-PASSIVE-26", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_SUMMON, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    var m = t as Minion; if (m == null) return;
                    bool colossal = (m.Card.Text ?? "").IndexOf("<b>Colossal", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool appendage = SabberStoneCore.Actions.ColossalRules.BodyOf(m) != null;
                    if (colossal || appendage) Buff(m, 2, 2);
                }), "Colossal = the card's Colossal keyword; appendage = engine ColossalRules.BodyOf.") },
            // Hour of Cataclysm: The first time you play a card that costs (5) or more each turn, summon a random Dragon that costs
            // (5) or less. Give it Rush.
            { "TLV-DUELS-PASSIVE-27", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    if (t == null || t.Card.Cost < 5 || !First(s)) return;
                    var pick = DuelsGenerationPool.Pick(g, DuelsGenerationPool.Query(CardType.MINION, -1, Race.DRAGON, x => x.Cost <= 5));
                    if (pick == null) return;
                    var m = FinalTreasures.Summon(c, pick.Id, s);
                    if (m != null) m[GameTag.RUSH] = 1;
                }), "'Costs (5) or more' = the card's printed Cost; the Dragon comes from the Duels generation pool.") },
            // Hidden Stash: The first time you Prepare a card each turn, draw a card.
            { "TLV-DUELS-PASSIVE-28", (r, id) => { DuelsTreasureHooks.OnPrepare[id] = (c, p, card) => { if (First(p)) Draw(c); };
                Hook(r, id, "Prepare = the engine's PrepareRules.Prepare."); } },
            // Flawless Plan: Whenever you Prepare a card, reduce its Cost by an additional (3).
            { "TLV-DUELS-PASSIVE-31", (r, id) => { DuelsTreasureHooks.OnPrepare[id] = (c, p, card) => { var pc = card as Playable; if (pc != null) SabberStoneCore.Actions.CostRules.AddModifier(pc, EffectOperator.SUB, 3); };
                Hook(r, id, "An additional cost modifier on the Prepared card; costs never go below (0)."); } },
            // Escape of the Century: At the end of your turn, reduce the Cost of the two highest-Cost cards in your hand by your unspent Mana.
            { "TLV-DUELS-PASSIVE-34", (r, id) => FinalTreasures.Passive(r, id, null, new Trigger(TriggerType.TURN_END) { SingleTask = Do((g, c, s, t) =>
                {
                    int mana = c.RemainingMana;
                    if (mana <= 0) return;
                    foreach (var card in c.HandZone.OrderByDescending(x => x.Cost).ThenBy(x => x.ZonePosition).Take(2).ToList())
                    {
                        int n = Math.Min(mana, card.Cost);
                        if (n > 0 && card is Playable) SabberStoneCore.Actions.CostRules.AddModifier((Playable)card, EffectOperator.SUB, n);
                    }
                }) }, "Ties: the left-most card first. Costs never go below (0).") },
            // Sculptor's Mark: The first Assembled minion you play each turn gains Rush.
            { "TLV-DUELS-PASSIVE-35", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                { if (t is Minion && Assembled(t) && First(s)) t[GameTag.RUSH] = 1; }), "Assembled = the engine's Assemble state (AssembleRules.FirstHalf).") },
            // Whisper of the Void: The first time one of your Old Gods uses an ability each turn, summon a 3/3 Tentacle with Taunt.
            { "TLV-DUELS-PASSIVE-36", (r, id) => { DuelsTreasureHooks.OnOldGodAbility[id] = (c, p, god) =>
                {
                    if (TentacleToken == null || !First(p)) return;
                    var m = FinalTreasures.Summon(c, TentacleToken, p);
                    if (m != null) { m.AttackDamage = 3; m.BaseHealth = 3; m.Damage = 0; m[GameTag.TAUNT] = 1; }
                };
                Hook(r, id, "Old God ability = the engine's OldGodRules.Activate; Tentacle token: " + (TentacleToken ?? "none found")); } },
            // Reclaimed Materials: The first time a friendly Assembled minion dies each turn, draw a card.
            { "TLV-DUELS-PASSIVE-37", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.DEATH, TriggerSource.FRIENDLY, (g, c, s, t) =>
                { if (t is Minion && t.Controller == c && Assembled(t) && First(s)) Draw(c); }), null) },
            // ---- 0.26.1 ----------------------------------------------------------------------------------------------------
            // Whisper of the Nightmare: The first time you Discover a minion each turn, give it a random Dark Gift.
            { "TLV-DUELS-PASSIVE-00", (r, id) => { DuelsTreasureHooks.OnDiscover[id] = (c, p, chosen) =>
                { if (chosen is Minion && First(p)) DuelsTreasureHooks.WhenInHand(c, chosen, card => { if (card is Minion) SabberStoneCore.Model.DarkGifts.Give(card, p); }); };
                Hook(r, id, "The engine's own Dark Gift grant (DarkGifts.Give: a random gift the minion can take), once the picked minion is in hand."); } },
            // World Tree Sprouts: The first time you Imbue your Hero Power each turn, use your hero power.
            { "TLV-DUELS-PASSIVE-01", (r, id) => { DuelsTreasureHooks.OnImbue[id] = (c, p, src) => { if (First(p)) UseHeroPower(c, p); };
                Hook(r, id, "'Use your Hero Power' = its effect resolves once for free (no Mana, the Hero Power stays usable); a targeted one picks a random legal target."); } },
            // Contagious Nightmare: The first time you play a minion with a Dark Gift each turn, summon a 1/1 copy of it with active dark gift.
            { "TLV-DUELS-PASSIVE-04", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    if (!(t is Minion) || t.Zone != c.BoardZone || !SabberStoneCore.Model.DarkGifts.Has(t) || !First(s)) return;
                    var copy = FinalTreasures.Summon(c, t.Card.Id, s);
                    if (copy == null) return;
                    copy.AttackDamage = 1; copy.BaseHealth = 1; copy.Damage = 0;   // a 1/1 copy ...
                    foreach (var gift in SabberStoneCore.Model.DarkGifts.GiftsOf(t)) RegrantGift(copy, gift, s);   // ... with the same Dark Gifts on top
                }), "A new 1/1 minion of the same card; each Dark Gift of the played minion is granted again (engine DarkGifts), so its stats and keywords apply on top.") },
            // Eternal Emerald Nightmare: At the start of your turn, Discover a minion with Dark Gift. It costs (1) less.
            { "TLV-DUELS-PASSIVE-06", (r, id) => {
                FinalTreasures.Passive(r, id, null, new Trigger(TriggerType.TURN_START) { SingleTask = Do((g, c, s, t) =>
                {
                    if (c.HandZone.IsFull) return;
                    OpenDarkGiftDiscover(g, c, s);
                }) }, "Start of turn: a choice of 3 minions (Duels pool, your class or neutral) offered by the engine's own Dark Gift choice (DarkGifts.Open: each offer shows its gift); the pick goes to hand with its gift, then costs (1) less.");
            } },
            // Pathfinder's Reward: When you complete a Quest, draw 2 cards. They cost (1) less.
            { "TLV-DUELS-PASSIVE-09", (r, id) => { DuelsTreasureHooks.OnQuestComplete[id] = (c, p, q) =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var d = SabberStoneCore.Actions.Generic.Draw(c) as Playable;
                        if (d != null && d.Zone == c.HandZone) SabberStoneCore.Actions.CostRules.AddModifier(d, EffectOperator.SUB, 1);
                    }
                };
                Hook(r, id, "Quest completion = the engine granting the Quest's reward (QuestRules.GrantReward), not progress."); } },
            // Greatest Discovery: When you complete a Quest, add a copy of its reward to your hand. It costs (2) less.
            { "TLV-DUELS-PASSIVE-12", (r, id) => { DuelsTreasureHooks.OnQuestComplete[id] = (c, p, q) =>
                {
                    if (string.IsNullOrEmpty(q.Value) || q.Key == null) return;
                    var copy = DuelsTreasureHooks.GrantQuestRewardCard(c, q.Value, q.Key.Id) as Playable;
                    if (copy != null && copy.Cost > 0) SabberStoneCore.Actions.CostRules.AddModifier(copy, EffectOperator.SUB, Math.Min(2, copy.Cost));
                };
                Hook(r, id, "Only Quests whose reward is a card (QuestDefinition.RewardKind = CardToHand); a player-effect reward has no card to copy. The copy is delivered as the engine delivers the reward itself (QuestRules.GrantCardReward)."); } },
            // Heart of the Lost City: At the start of your turn, add a random Map card from The Lost City of Un'Goro to your hand. It costs (1) less this turn.
            { "TLV-DUELS-PASSIVE-13", (r, id) => FinalTreasures.Passive(r, id, null, new Trigger(TriggerType.TURN_START) { SingleTask = Do((g, c, s, t) =>
                {
                    if (MapCards.Count == 0 || c.HandZone.IsFull) return;
                    var pick = FinalTreasures.Pick(g, MapCards);
                    int before = c.HandZone.Count;
                    TaskRunner.Run(new AddCardTo(pick, EntityType.HAND), g, c, s, null);
                    if (c.HandZone.Count > before) { var e = c.HandZone[c.HandZone.Count - 1] as Playable; if (e != null && e.Cost > 0) SabberStoneCore.Actions.CostRules.AddModifier(e, EffectOperator.SUB, 1, g.Turn); }
                }) }, "Map cards = the Lost City of Un'Goro cards named '... Map' (any class, as 'a random X card' without a class limit).") },
            // Corrected Mistake: When you play card with Fabled draw a card with Fabled.
            { "TLV-DUELS-PASSIVE-15", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    if (t == null || !SabberStoneCore.Actions.FabledRules.IsFabled(t.Card.Id)) return;
                    var next = c.DeckZone.Where(x => SabberStoneCore.Actions.FabledRules.IsFabled(x.Card.Id)).ToList();
                    var n2 = FinalTreasures.Pick(g, next); if (n2 != null) SabberStoneCore.Actions.Generic.Draw(c, n2);
                }), "Follows the card text (Fabled), not the Rewind tag; draws a random Fabled card from your deck; nothing when none is left.") },
            // Legends of the Past: Your Legendary minions have +1/+1 and cost (1) less.
            { "TLV-DUELS-PASSIVE-16", (r, id) => AuraPassive(r, id, () => new IAura[]
                {
                    new Aura(AuraType.HAND, Fx("ReduceCost", 1)) { Condition = new SelfCondition(p => p.Card.Type == CardType.MINION && p.Card.Rarity == Rarity.LEGENDARY) },
                    new Aura(AuraType.HAND_AND_BOARD, Fx("Attack_N", 1), Fx("Health_N", 1)) { Condition = new SelfCondition(p => p.Card.Type == CardType.MINION && p.Card.Rarity == Rarity.LEGENDARY) },
                }, "'Your X minions have +1/+1' = in hand and on the board (as Meek Mastery); cost (1) less in hand, no floor beyond (0).") },
            // Azeroth's Integrity: When you draw a card with Shatter, immediately reassemble it.
            { "TLV-DUELS-PASSIVE-22", (r, id) => { DuelsTreasureHooks.ShatterStaysWhole.Add(id);
                Hook(r, id, "A Shatter card you DRAW stays whole (marked combined, so it never splits); other ways into the hand are unchanged."); } },
            // World Restoration: Whenever two Shatter fragments combine in your hand, reduce the resulting card's Cost by (3). You get a copy combined Card
            { "TLV-DUELS-PASSIVE-25", (r, id) => { DuelsTreasureHooks.OnShatterCombine[id] = (c, p, combined) =>
                {
                    var pc = combined as Playable;
                    if (pc != null) SabberStoneCore.Actions.CostRules.AddModifier(pc, EffectOperator.SUB, Math.Min(3, pc.Cost));
                    var copy = SabberStoneCore.Actions.ShatterRules.GiveCombined(c, combined.Card.Id, p) as Playable;
                    if (copy != null) SabberStoneCore.Actions.CostRules.AddModifier(copy, EffectOperator.SUB, Math.Min(3, copy.Cost));
                };
                Hook(r, id, "The combined card costs (3) less, and you also get a copy of the combined card that costs (3) less too (user ruling 2026-11-18)."); } },
            // Among the Enemy: When you play a copy of an opponent's card for the first time in a turn, steal the original.
            { "TLV-DUELS-PASSIVE-30", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                { if (t != null && Original(g, c, t) != null && First(s)) Steal(g, c, s, Original(g, c, t), t); }), StealNotes) },
            // Double Agent: When you play a copy of an opponent's card, steal the original.
            { "TLV-DUELS-PASSIVE-32", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                { var o = t == null ? null : Original(g, c, t); if (o != null) Steal(g, c, s, o, t); }), StealNotes) },
            // Double Incarnation: The first time you play an Assembled minion each turn, summon a copy of it.
            { "TLV-DUELS-PASSIVE-38", (r, id) => FinalTreasures.Passive(r, id, null, After(TriggerType.AFTER_PLAY_CARD, TriggerSource.FRIENDLY, (g, c, s, t) =>
                { if (t is Minion && t.Zone == c.BoardZone && Assembled(t) && First(s)) TaskRunner.Run(new SummonCopyTask(EntityType.TARGET), g, c, s, t); }),
                "'Summon a copy of it' = a full copy (engine SummonCopyTask: current stats and enchantments), as Disks of Legend.") },
            // Inevitable Prophecy: The first Old God ability you use each turn triggers twice.
            { "TLV-DUELS-PASSIVE-39", (r, id) => { DuelsTreasureHooks.OldGodTwice.Add(id);
                Hook(r, id, "The chosen ability's effect runs a second time with the same target, at no extra cost (OldGodRules.Power)."); } },
            // Perfect Mutation: Whenever you Assemble a minion, also give it a random bonus: Rush, Lifesteal, or Divine Shield.
            { "TLV-DUELS-PASSIVE-40", (r, id) => { DuelsTreasureHooks.OnAssemble[id] = (c, p, card) =>
                {
                    var options = new[] { GameTag.RUSH, GameTag.LIFESTEAL, GameTag.DIVINE_SHIELD }.Where(k => card[k] == 0).ToList();
                    if (options.Count == 0) return;
                    card[options[TaskRunner.Next(c.Game, options.Count)]] = 1;
                };
                Hook(r, id, "Assemble = the engine finishing an Assemble (AssembleRules.Finish); a bonus the minion already has is not chosen."); } },
            // Flesh Architect: At the start of your turn, Assemble a minion. It costs (2) less.
            { "TLV-DUELS-PASSIVE-41", (r, id) => FinalTreasures.Passive(r, id, null, new Trigger(TriggerType.TURN_START) { SingleTask = Do((g, c, s, t) =>
                {
                    if (c.HandZone.IsFull) return;
                    var recipe = Cards.FromId("BE_114");   // Shadow Sculpt: "Assemble a minion. It costs (2) less."
                    if (recipe == null || recipe.Power == null || recipe.Power.PowerTask == null) return;
                    TaskRunner.Run(recipe.Power.PowerTask, g, c, s, null);
                }) }, "Runs the engine's own 'Assemble a minion. It costs (2) less.' recipe (Shadow Sculpt, BE_114) at the start of your turn.") },
        };

        /// <summary>0.26.1 Heart of the Lost City: Map card ids (set by the content registry from the engine pool).</summary>
        public static List<string> MapCards = new List<string>();

        private const string StealNotes = "'Copy of an opponent's card' = a card the engine copied from an entity the opponent controls (Generic.Copy). The original is "
            + "stolen where it is: on the board you take control of it (engine ControlTask; destroyed when your board is full); in hand or deck it leaves the "
            + "opponent and the same card goes to your hand; when it is gone nothing happens.";

        /// <summary>The opponent's original of a copy the player played (null: not a copy of an opponent's card, or the original is gone).</summary>
        private static IPlayable Original(Game g, Controller c, IPlayable copy)
        {
            int id; if (!copy.NativeTags.TryGetValue(DuelsTreasureHooks.CopyOf, out id) || id == 0) return null;
            IPlayable o; if (!g.IdEntityDic.TryGetValue(id, out o) || o == null || o.Controller != c.Opponent) return null;
            var zone = o.Zone == null ? SabberStoneCore.Enums.Zone.INVALID : o.Zone.Type;
            return zone == SabberStoneCore.Enums.Zone.HAND || zone == SabberStoneCore.Enums.Zone.DECK || zone == SabberStoneCore.Enums.Zone.PLAY ? o : null;
        }

        private static void Steal(Game g, Controller c, IEntity source, IPlayable original, IPlayable copy)
        {
            copy.NativeTags.Remove(DuelsTreasureHooks.CopyOf);   // one steal per copy (Among the Enemy + Double Agent together)
            if (original.Zone.Type == SabberStoneCore.Enums.Zone.PLAY)
            {
                if (original is Minion) TaskRunner.Run(new ControlTask(EntityType.TARGET), g, c, source, original);
                return;
            }
            if (c.HandZone.IsFull) return;
            var opp = original.Controller;
            original.Zone.Remove(original);
            opp.SetasideZone.Add(original);
            original[GameTag.ZONE] = (int)SabberStoneCore.Enums.Zone.REMOVEDFROMGAME;
            TaskRunner.Run(new AddCardTo(original.Card.Id, EntityType.HAND), g, c, source, null);
        }

        /// <summary>World Tree Sprouts: the Hero Power's effect resolves once for free (no Mana, not exhausted); a targeted Hero Power
        /// picks a random legal target, a Choose One one its first option; none when it has no effect to run.</summary>
        public static void UseHeroPower(Controller c, IEntity source)
        {
            var hp = c.Hero.HeroPower;
            if (hp == null || hp.Card.Power == null || hp.Card.Power.PowerTask == null) return;
            ICharacter target = null;
            if (hp.Card.RequiresTarget || hp.Card.RequiresTargetIfAvailable)
            {
                var all = new List<ICharacter> { c.Hero, c.Opponent.Hero };
                all.AddRange(c.BoardZone); all.AddRange(c.Opponent.BoardZone);
                var legal = all.Where(x => x != null && hp.IsValidPlayTarget(x)).ToList();
                if (legal.Count == 0 && hp.Card.RequiresTarget) return;
                if (legal.Count > 0) target = FinalTreasures.Pick(c.Game, legal);
            }
            TaskRunner.Run(hp.Card.Power.PowerTask, c.Game, c, hp, target);
            c.Game.DeathProcessingAndAuraUpdate();
        }

        private static System.Reflection.MethodInfo openGiftChoice;
        /// <summary>Eternal Emerald Nightmare: three different minions of the Duels pool (the player's class or neutral) offered through
        /// the engine's Dark Gift choice (DarkGifts.Open - the same choice Treacherous Tormentor uses, each offer previews its gift).
        /// The pick stays on the choice stack; the after-choose step moves it to the hand as Cremate does (gift kept), then (1) less.</summary>
        public static bool OpenDarkGiftDiscover(Game g, Controller c, IEntity source)
        {
            var cards = DuelsGenerationPool.Query(CardType.MINION, -1, Race.INVALID, x => DuelsClasses.Has(c, x.Class) || x.Class == CardClass.NEUTRAL).ToList();
            var offers = new List<IPlayable>();
            for (int i = 0; i < 3 && cards.Count > 0; i++)
            {
                var pick = FinalTreasures.Pick(g, cards);
                cards.RemoveAll(x => x.Id == pick.Id);
                var e = NewEntity(c, pick, c.SetasideZone);
                if (e != null) offers.Add(e);
            }
            if (offers.Count == 0) return false;
            var after = new CustomTask((gg, cc, ss, chosen, stack) =>
            {
                if (chosen == null) return;
                if (chosen.Zone != cc.HandZone)
                {
                    SabberStoneCore.Actions.Generic.RemoveFromZone(cc, chosen);
                    if (!SabberStoneCore.Actions.Generic.AddHandPhase(cc, chosen)) return;
                }
                SabberStoneCore.Model.DarkGifts.ResolveSweetDreams(chosen);
                var pc = chosen as Playable;
                if (pc != null && pc.Cost > 0) SabberStoneCore.Actions.CostRules.AddModifier(pc, EffectOperator.SUB, 1);
            });
            if (openGiftChoice == null) openGiftChoice = typeof(SabberStoneCore.Model.DarkGifts).GetMethod("Open", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            return (bool)openGiftChoice.Invoke(null, new object[] { c, source, (IReadOnlyList<IPlayable>)offers, ChoiceAction.STACK, (SabberStoneCore.Tasks.ISimpleTask)after });
        }

        /// <summary>A new entity of a card in a zone (engine Entity.FromCard, whose tag parameter type is internal).</summary>
        private static IPlayable NewEntity(Controller c, Card card, object zone)
        {
            if (fromCardMethod == null) fromCardMethod = typeof(SabberStoneCore.Model.Entities.Entity).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
                .Where(m => m.Name == "FromCard").OrderByDescending(m => m.GetParameters().Length).First();
            var ps = fromCardMethod.GetParameters();
            var args = new object[ps.Length];
            args[0] = c; args[1] = card;
            for (int i = 2; i < ps.Length; i++) args[i] = ps[i].Name == "zone" ? zone : (ps[i].HasDefaultValue ? ps[i].DefaultValue : null);
            return fromCardMethod.Invoke(null, args) as IPlayable;
        }

        private static System.Reflection.MethodInfo grantMethod, fromCardMethod;
        /// <summary>Grants the same Dark Gift (by its enchantment) to another minion through the engine's own grant (DarkGifts.Grant).</summary>
        private static void RegrantGift(IPlayable target, SabberStoneCore.Model.Entities.Enchantment gift, IEntity source)
        {
            try
            {
                var entry = SabberStoneCore.Model.DarkGifts.Registry.FirstOrDefault(x => x.EnchantmentId == gift.Card.Id);
                if (entry == null) { SabberStoneCore.Model.DarkGifts.Give(target, (IPlayable)source); return; }
                if (grantMethod == null) grantMethod = typeof(SabberStoneCore.Model.DarkGifts).GetMethod("Grant", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                if (fromCardMethod == null) fromCardMethod = typeof(SabberStoneCore.Model.Entities.Entity).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
                    .Where(m => m.Name == "FromCard").OrderByDescending(m => m.GetParameters().Length).First();
                var ps = fromCardMethod.GetParameters();
                var args = new object[ps.Length];
                args[0] = target.Controller; args[1] = Cards.FromId(entry.SpellId);
                for (int i = 2; i < ps.Length; i++) args[i] = ps[i].Name == "zone" ? (object)target.Controller.SetasideZone : (ps[i].HasDefaultValue ? ps[i].DefaultValue : null);
                var spell = fromCardMethod.Invoke(null, args) as IPlayable;
                grantMethod.Invoke(null, new object[] { target, spell, false });
            }
            catch (Exception) { try { SabberStoneCore.Model.DarkGifts.Give(target, (IPlayable)source); } catch (Exception) { } }
        }

        private static void Hook(ContentRegistry r, string id, string notes)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Passive", MatchLong = true, Notes = notes ?? "", GameStart = (c, src) => { } });
        }

        private static void AuraPassive(ContentRegistry r, string id, Func<IAura[]> auras, string notes)
        {
            r.Add(new ContentEntry { Id = id, Kind = "Passive", MatchLong = true, Notes = notes ?? "",
                GameStart = (c, src) => { var a = auras(); if (src.OngoingEffect == null) (a.Length == 1 ? a[0] : new SabberStoneCore.Auras.MultiAura(a)).Activate(src); } });
        }

        /// <summary>Reads data\custom-treasures.json (embedded / override).</summary>
        public static void Load(string json)
        {
            Defs.Clear();
            if (string.IsNullOrEmpty(json)) return;
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return;
            object en; if (root.TryGetValue("enabled", out en) && en is bool) Enabled = (bool)en;
            foreach (var o in (root["treasures"] as List<object>) ?? new List<object>())
            {
                var d = o as Dictionary<string, object>; if (d == null) continue;
                Func<string, string> str = k => { object v; return d.TryGetValue(k, out v) && v is string ? (string)v : null; };
                var def = new CustomTreasureDef { Design = str("design"), Name = str("name"), Expansion = str("expansion"), Pool = str("pool"), Text = str("text"),
                    Host = str("host"), Status = str("status"), Question = str("question") };
                object rule; var rd = d.TryGetValue("rule", out rule) ? rule as Dictionary<string, object> : null;
                def.Rule = new TreasureRule { Id = def.Host, Name = def.Name, Origin = "custom", Gate = "DISABLED" };
                if (rd != null)
                {
                    object v;
                    if (rd.TryGetValue("gate", out v) && v is string) def.Rule.Gate = (string)v;
                    if (rd.TryGetValue("needs", out v) && v is List<object>) def.Rule.Needs = ((List<object>)v).Select(x => Convert.ToString(x)).ToList();
                    if (rd.TryGetValue("selfPool", out v) && v is string) def.Rule.SelfPool = (string)v;
                    if (rd.TryGetValue("heroPower", out v) && v is string) def.Rule.HeroPower = (string)v;
                    if (rd.TryGetValue("minActivators", out v) && v != null && !(v is string)) def.Rule.MinActivators = Convert.ToInt32(v);
                }
                def.Implemented = def.Design != null && Scripts.ContainsKey(def.Design);
                Defs.Add(def);
            }
        }

        /// <summary>Registers the implemented custom treasures that have a host card: script, custom name/text, pool, rule.</summary>
        public static void Add(ContentRegistry r)
        {
            Pools.Clear();
            if (MapCards.Count == 0)
                MapCards = Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Set.ToString() == "THE_LOST_CITY" && (c.Name ?? "").EndsWith(" Map", StringComparison.Ordinal))
                    .Select(c => c.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (TentacleToken == null)
            {
                var tentacles = Cards.All.Where(c => c != null && !c.Collectible && c.Type == CardType.MINION && (c.Name ?? "").IndexOf("Tentacle", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                var exact = tentacles.FirstOrDefault(c => c.ATK == 3 && c.Health == 3 && c[GameTag.TAUNT] > 0);
                TentacleToken = exact != null ? exact.Id : tentacles.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => c.Id).FirstOrDefault();
            }
            if (!Enabled) { Log.Add("custom treasures disabled (custom-treasures.json enabled=false)"); return; }
            foreach (var def in Defs)
            {
                if (string.IsNullOrEmpty(def.Host)) { if (def.Status == "implemented") Log.Add(def.Design + " " + def.Name + ": no host card"); continue; }
                if (def.Rule != null) { def.Rule.Id = def.Host; TreasureEligibility.Rules[def.Host] = def.Status == "implemented" && def.Implemented ? def.Rule
                    : new TreasureRule { Id = def.Host, Name = def.Name, Origin = "custom", Gate = "DISABLED", Notes = def.Status + (string.IsNullOrEmpty(def.Question) ? "" : ": " + def.Question) }; }
                if (def.Status != "implemented" || !def.Implemented) continue;
                if (r.Entry(def.Host) != null) { Log.Add(def.Design + ": host " + def.Host + " is already used; skipped"); continue; }
                try { Scripts[def.Design](r, def.Host); }
                catch (Exception e) { Log.Add(def.Design + ": " + e.GetBaseException().Message); continue; }
                var entry = r.Entry(def.Host);
                if (entry == null) continue;
                entry.Pool = def.Pool;
                entry.CustomName = def.Name;
                entry.CustomText = "<b>Passive</b>\n" + def.Text;
                Pools[def.Host] = def.Pool;
            }
        }

        public static CustomTreasureDef ByDesign(string design) { return Defs.FirstOrDefault(d => d.Design == design); }
        public static CustomTreasureDef ByHost(string host) { return Defs.FirstOrDefault(d => d.Host == host); }
    }
}
