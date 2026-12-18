using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

namespace SoloStoneMods.Duels.Content
{
    using Card = SabberStoneCore.Model.Card;
    using Game = SabberStoneCore.Model.Game;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Spell = SabberStoneCore.Model.Entities.Spell;
    using Playable = SabberStoneCore.Model.Entities.Playable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using EffectOperator = SabberStoneCore.Enchants.EffectOperator;

    /// <summary>
    /// 0.28: the user's 24 expansion-themed custom ACTIVE treasures (data\custom-active-treasures.json, English text verbatim,
    /// design ids TLV-DUELS-ACTIVE-V2-01..24). Like the custom passives (CustomTreasures) each one is shown on an unused Duels
    /// host spell, renamed/re-texted/re-costed, joins its active pool (Active1 / Active2 / Active2UltraRare) only when it is
    /// implemented here, its behaviour test passed (duels-content-status.tsv) and its eligibility rule allows it for the run.
    /// Effects are the card's own spell power: they happen when the treasure is PLAYED. "For the rest of the game" effects are
    /// player state of the current match only (enchantments / controller tags), never run state.
    /// Choices use the engine's own flows: the legacy Discover choice (Generic.CreateChoiceCards, marked as a real Discover),
    /// the native Dark Gift choice (DarkGifts.Open), decision recipes (Elise the Navigator's crafting, Deathwing's
    /// Cataclysms, Assemble), the native Choose One (option cards) and Old God abilities.
    /// </summary>
    public static class CustomActiveTreasures
    {
        public static readonly List<CustomTreasureDef> Defs = new List<CustomTreasureDef>();
        public static readonly Dictionary<string, int> Costs = new Dictionary<string, int>(StringComparer.Ordinal);
        public static readonly Dictionary<string, string> ExpansionOf = new Dictionary<string, string>(StringComparer.Ordinal);
        public static readonly List<string> Log = new List<string>();
        public static bool Enabled = true;
        /// <summary>Choose One option hosts of Eclipse of the Dream: (host, name, text).</summary>
        public static readonly List<string[]> EclipseOptions = new List<string[]>();
        public static string EclipseHost;

        // engine-private tags (persist through clones/snapshots like the engine's own private tags)
        internal const GameTag TrailMap = (GameTag)33961, ForceKindred = (GameTag)33962, UniformTurn = (GameTag)33963,
            EclipsePower = (GameTag)33964, EclipseGift = (GameTag)33965, HiddenCity = (GameTag)33966, WhispersCount = (GameTag)33967,
            EclipseGiftTurn = (GameTag)33968;
        // enchantments (unused Duels cards of heroes this installation does not have), renamed for the client
        internal const string EclipsePowerEnchant = "PVPDR_AV_Neutralp3e1", WhispersEnchant = "PVPDR_Scarlet_T6e", TitanforgeEnchant = "PVPDR_Finley_T3e";
        internal const string Tentacle = "DRG_091t";
        internal static readonly string[] OldGods = { "BE_009", "BE_013", "BE_017", "BE_784" };
        internal static readonly string[] Cataclysms = { "CATA_190t10", "CATA_190t11", "CATA_190t12", "CATA_190t13" };
        internal const int DeathwingDbf = 125467;

        private static CustomTask Do(Action<Game, Controller, IEntity, IPlayable> body) { return new CustomTask((g, c, s, t, stack) => body(g, c, s, t)); }
        private static CustomTask DoStack(Action<Game, Controller, IEntity, IPlayable, TaskStack> body) { return new CustomTask((g, c, s, t, stack) => body(g, c, s, t, stack)); }

        // ---- data -----------------------------------------------------------------------------------------------------------
        public static void Load(string json)
        {
            Defs.Clear(); Costs.Clear(); ExpansionOf.Clear(); EclipseOptions.Clear();
            if (string.IsNullOrEmpty(json)) return;
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return;
            object en; if (root.TryGetValue("enabled", out en) && en is bool) Enabled = (bool)en;
            foreach (var o in (root["treasures"] as List<object>) ?? new List<object>())
            {
                var d = o as Dictionary<string, object>; if (d == null) continue;
                Func<string, string> str = k => { object v; return d.TryGetValue(k, out v) && v is string ? (string)v : null; };
                var def = new CustomTreasureDef { Design = str("design"), Name = str("name"), Expansion = str("expansion"), Pool = str("pool"), Text = str("text"),
                    Host = str("host"), Status = str("status"), Question = str("interpretation") };
                object cv; if (d.TryGetValue("cost", out cv) && cv != null && !(cv is string) && def.Host != null) Costs[def.Host] = Convert.ToInt32(cv);
                if (def.Host != null && def.Expansion != null) ExpansionOf[def.Host] = def.Expansion;
                object rule; var rd = d.TryGetValue("rule", out rule) ? rule as Dictionary<string, object> : null;
                def.Rule = new TreasureRule { Id = def.Host, Name = def.Name, Origin = "custom-active", Gate = "DISABLED" };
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
            object co; var cod = root.TryGetValue("chooseOneOptions", out co) ? co as Dictionary<string, object> : null;
            if (cod != null)
                foreach (var kv in cod)
                {
                    var list = kv.Value as List<object>; if (list == null) continue;
                    foreach (var item in list.OfType<Dictionary<string, object>>())
                    {
                        object h, n, t; item.TryGetValue("host", out h); item.TryGetValue("name", out n); item.TryGetValue("text", out t);
                        EclipseOptions.Add(new[] { h as string, n as string, t as string });
                    }
                }
        }

        public static void Add(ContentRegistry r)
        {
            if (!Enabled) { Log.Add("custom active treasures disabled"); return; }
            foreach (var def in Defs)
            {
                if (string.IsNullOrEmpty(def.Host)) { Log.Add(def.Design + " " + def.Name + ": no host card"); continue; }
                def.Rule.Id = def.Host;
                TreasureEligibility.Rules[def.Host] = def.Status == "implemented" && def.Implemented ? def.Rule
                    : new TreasureRule { Id = def.Host, Name = def.Name, Origin = "custom-active", Gate = "DISABLED", Notes = def.Status };
                if (def.Status != "implemented" || !def.Implemented) continue;
                if (r.Entry(def.Host) != null) { Log.Add(def.Design + ": host " + def.Host + " is already used; skipped"); continue; }
                try { Scripts[def.Design](r, def.Host); }
                catch (Exception e) { Log.Add(def.Design + ": " + e.GetBaseException().Message); continue; }
                var entry = r.Entry(def.Host);
                if (entry == null) continue;
                entry.Pool = def.Pool;
                entry.CustomName = def.Name;
                entry.CustomText = def.Text;
                int cost; if (Costs.TryGetValue(def.Host, out cost)) entry.CustomCost = cost;
                CustomTreasures.Pools[def.Host] = def.Pool;
            }
            FinalTreasures.Support(r, TitanforgeEnchant, card =>
                card.Power = new Power { Enchant = new Enchant(EngineCards.Effect("Attack_N", 2), EngineCards.Effect("Health_N", 2), new Effect(GameTag.TAUNT, EffectOperator.SET, 1)) });
            FinalTreasures.Support(r, WhispersEnchant, card =>
            {
                card.Tags[GameTag.DEATHRATTLE] = 1;
                card.Power = new Power { DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var e = t as IEntity; int n = e == null ? 2 : Math.Max(2, e[WhispersCount]);   // t = the enchantment (engine enqueues source = minion, target = enchantment)
                    for (int i = 0; i < n; i++)
                    {
                        if (c.BoardZone.IsFull) break;
                        var m = FinalTreasures.Summon(c, Tentacle, s);
                        Rush(m as Minion);
                    }
                }) };
            });
            // renamed support cards (enchantments / Choose One options) for the client
            ContentRegistry.CustomNames[EclipsePowerEnchant] = "Eclipse of the Dream";
            ContentRegistry.CustomTexts[EclipsePowerEnchant] = "Your Hero Power costs (0) and can be used twice each turn.";
            ContentRegistry.CustomNames[WhispersEnchant] = "Whispers Beneath";
            ContentRegistry.CustomTexts[WhispersEnchant] = "<b>Deathrattle:</b> Summon Tentacles with <b>Rush</b>.";
            ContentRegistry.CustomNames[TitanforgeEnchant] = "Titanforged";
            ContentRegistry.CustomTexts[TitanforgeEnchant] = "+2/+2 and <b>Taunt</b>.";
        }

        public static CustomTreasureDef ByDesign(string design) { return Defs.FirstOrDefault(d => d.Design == design); }
        public static CustomTreasureDef ByHost(string host) { return Defs.FirstOrDefault(d => d.Host == host); }

        // ---- shared helpers ---------------------------------------------------------------------------------------------------
        private static void Active(ContentRegistry r, string id, Action<Card> configure, string notes, params string[] requires)
        {
            FinalTreasures.Active(r, id, card => { Sanitize(card); configure(card); }, notes, requires);
        }

        /// <summary>A host is an unused Duels card: its own keywords (Twinspell copy, Tradeable, Overload, Choose One, Secret ...)
        /// must not leak into the custom treasure; only the designed effect stays.</summary>
        private static readonly string[] Stripped = { "TWINSPELL", "TWINSPELL_COPY", "TRADEABLE", "OVERLOAD", "OVERLOAD_OWED", "CHOOSE_ONE", "SECRET", "QUEST",
            "SIDE_QUEST", "SIDEQUEST", "COMBO", "OUTCAST", "ECHO", "TOPDECK", "CASTSWHENDRAWN", "SPELLPOWER", "DISCOVER", "BATTLECRY", "DEATHRATTLE",
            "FORGE", "FORGETFUL", "INFUSE", "CORRUPT", "DREDGE", "CHOOSE_BOTH", "TAUNT", "RUSH", "CHARGE", "LIFESTEAL", "POISONOUS", "WINDFURY",
            "DIVINE_SHIELD", "STEALTH", "ELUSIVE", "TWINSPELLPENDING", "SPELLBURST", "FRENZY", "OVERHEAL", "INFUSED", "MANATHIRST", "HONORABLEKILL", "REWIND", "PREPARE" };
        private static void Sanitize(Card card)
        {
            foreach (var name in Stripped)
            {
                GameTag tag;
                if (Enum.TryParse(name, out tag) && card.Tags.ContainsKey(tag)) card.Tags.Remove(tag);
            }
            try { if (card.HasOverload) EngineCards.SetOverload(card, 0); } catch (Exception) { }
            try { if (card.ChooseOne) typeof(Card).GetProperty("ChooseOne").GetSetMethod(true).Invoke(card, new object[] { false }); } catch (Exception) { }
            // cached keyword flags read by the engine instead of the tags (Spell.IsTwinSpell -> Card.TwinSpell, ...)
            foreach (var flag in new[] { "TwinSpell", "Echo", "Combo", "Outcast", "Tradeable", "IsSecret", "IsQuest", "Deathrattle", "Discover" })
            {
                try
                {
                    var prop = typeof(Card).GetProperty(flag);
                    if (prop == null || prop.PropertyType != typeof(bool) || !(bool)prop.GetValue(card, null)) continue;
                    var setter = prop.GetSetMethod(true);
                    if (setter != null) { setter.Invoke(card, new object[] { false }); continue; }
                    var field = typeof(Card).GetField("<" + flag + ">k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (field != null) field.SetValue(card, false);
                }
                catch (Exception) { }
            }
        }

        private static void Requirements(Card card, params PlayReq[] reqs)
        {
            var d = new Dictionary<PlayReq, int>();
            // 0.30 (client report: Elise's Field Workshop "in hand but unusable"): REQ_HAND_NOT_FULL is dropped. These treasures
            // are played FROM the hand, so playing one always frees its own slot; with the requirement the engine refused them
            // whenever the hand held 10 cards (the treasure included), e.g. a whole Duels match at 9-10 cards. Retail spells that
            // add cards have no such requirement: a card that does not fit burns through the engine's normal full-hand rule.
            foreach (var q in reqs) if (q != PlayReq.REQ_HAND_NOT_FULL) d[q] = q == PlayReq.REQ_MINIMUM_ENEMY_MINIONS ? 1 : 0;
            if (d.Count == 0) return;
            EngineCards.SetPlayRequirements(card, d);
        }

        /// <summary>Up to n distinct random cards of the list (by id).</summary>
        internal static List<Card> Sample(Game g, IEnumerable<Card> source, int n)
        {
            var left = source.Where(x => x != null).GroupBy(x => x.Id).Select(x => x.First()).ToList();
            var result = new List<Card>();
            while (result.Count < n && left.Count > 0) { int i = TaskRunner.Next(g, left.Count); result.Add(left[i]); left.RemoveAt(i); }
            return result;
        }

        /// <summary>A Discover through the engine's choice (Generic.CreateChoiceCards), marked as a real Discover (Discover passives
        /// see it). 'after' runs with the chosen entity once the choice action is done (HAND: already in hand).</summary>
        internal static bool Discover(Game g, Controller c, IEntity s, IList<Card> cards, ChoiceAction action, Action<Game, Controller, IEntity, IPlayable> after)
        {
            if (cards == null || cards.Count == 0) return false;
            var task = after == null ? null : new CustomTask((gg, cc, ss, chosen, st) => { if (chosen != null) after(gg, cc, ss, chosen); });
            if (!Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, action, cards.ToArray(), task)) return false;
            var choice = c.Choice;
            while (choice != null && choice.NextChoice != null) choice = choice.NextChoice;
            if (choice != null)
                foreach (var id in choice.Choices)
                {
                    IPlayable offer;
                    if (g.IdEntityDic.TryGetValue(id, out offer)) { try { DiscoverRealRules.PrepareDiscover(s, offer); } catch (Exception) { } }
                }
            return true;
        }

        /// <summary>The distinct definitions of the deck cards matching the filter (a Discover "from your deck" offers them).</summary>
        internal static List<Card> DeckDefinitions(Controller c, Func<IPlayable, bool> filter)
        {
            return c.DeckZone.Where(x => filter(x)).Select(x => x.Card).GroupBy(x => x.Id).Select(x => x.First()).ToList();
        }

        /// <summary>Discover from your deck: offers deck definitions; the pick DRAWS that deck card (the offered entity is only
        /// the display), then 'after' runs with the drawn card.</summary>
        internal static bool DiscoverFromDeck(Game g, Controller c, IEntity s, Func<IPlayable, bool> filter, Action<Game, Controller, IEntity, IPlayable> after)
        {
            var offers = Sample(g, DeckDefinitions(c, filter), 3);
            return Discover(g, c, s, offers, ChoiceAction.STACK, (gg, cc, ss, chosen) =>
            {
                var original = cc.DeckZone.FirstOrDefault(x => x.Card.Id == chosen.Card.Id && filter(x));
                if (original == null || cc.HandZone.IsFull) return;
                var drawn = Generic.Draw(cc, original);
                if (drawn != null && drawn.Zone == cc.HandZone && after != null) after(gg, cc, ss, drawn);
            });
        }

        internal static void Discount(IPlayable p, int n, bool thisTurn)
        {
            var pc = p as Playable;
            if (pc == null || n <= 0) return;
            if (thisTurn) CostRules.AddModifier(pc, EffectOperator.SUB, n, p.Game.Turn);
            else CostRules.AddModifier(pc, EffectOperator.SUB, n);
        }

        internal static void CostZeroThisTurn(IPlayable p)
        {
            var pc = p as Playable;
            if (pc != null) CostRules.AddModifier(pc, EffectOperator.SET, 0, p.Game.Turn);
        }

        private static System.Reflection.MethodInfo openGift, prepare, retire, fromCard;

        /// <summary>The engine's own Dark Gift choice (DarkGifts.Open: each offer previews its gift) over these cards; the pick goes
        /// to hand with its gift, then 'after' runs on it (discount etc.).</summary>
        internal static bool DarkGiftDiscover(Game g, Controller c, IEntity s, IList<Card> cards, Action<IPlayable> after)
        {
            var offers = new List<IPlayable>();
            foreach (var card in cards) { var e = NewEntity(c, card, c.SetasideZone); if (e != null) offers.Add(e); }
            if (offers.Count == 0) return false;
            var task = new CustomTask((gg, cc, ss, chosen, stack) =>
            {
                if (chosen == null) return;
                if (chosen.Zone != cc.HandZone)
                {
                    Generic.RemoveFromZone(cc, chosen);
                    if (!Generic.AddHandPhase(cc, chosen)) return;
                }
                DarkGifts.ResolveSweetDreams(chosen);
                if (after != null) after(chosen);
            });
            if (openGift == null) openGift = typeof(DarkGifts).GetMethod("Open", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            return (bool)openGift.Invoke(null, new object[] { c, s, (IReadOnlyList<IPlayable>)offers, ChoiceAction.STACK, (ISimpleTask)task });
        }

        internal static IPlayable NewEntity(Controller c, Card card, object zone)
        {
            if (fromCard == null) fromCard = typeof(SabberStoneCore.Model.Entities.Entity).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
                .Where(m => m.Name == "FromCard").OrderByDescending(m => m.GetParameters().Length).First();
            var ps = fromCard.GetParameters();
            var args = new object[ps.Length];
            args[0] = c; args[1] = card;
            for (int i = 2; i < ps.Length; i++) args[i] = ps[i].Name == "zone" ? zone : (ps[i].HasDefaultValue ? ps[i].DefaultValue : null);
            return fromCard.Invoke(null, args) as IPlayable;
        }

        /// <summary>The native Prepare with this much virtual mana (no mana spent): discount = spent + 1, spent capped as a real
        /// Prepare is (PrepareRules.ManaToSpend: at most Cost - 1).</summary>
        internal static void PrepareVirtually(IPlayable card, int mana)
        {
            if (card == null || card.Cost < 1) return;
            int spent = Math.Min(mana, Math.Max(0, card.Cost - 1));
            if (prepare == null) prepare = typeof(PrepareRules).GetMethod("Prepare", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            prepare.Invoke(null, new object[] { card, spent + 1 });
        }

        internal static bool HasPrepare(IPlayable p) { return p != null && (p.Card[GameTag.PREPARE] > 0 || p[GameTag.PREPARE] > 0); }
        internal static bool IsDisguised(Card card) { return card != null && EitherSideRules.Supports(card); }
        internal static bool IsKindred(Card card) { return card != null && (card.Text ?? "").IndexOf("Kindred", StringComparison.Ordinal) >= 0; }
        internal static bool HasRandom(Card card)
        {
            return card != null && System.Text.RegularExpressions.Regex.IsMatch(card.Text ?? "", @"\brandom(ly)?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
        internal static bool IsShatterParent(Card card) { return card != null && card.Shatter != null && card.Shatter.ParentId == card.Id; }
        internal static bool IsShatterPiece(Card card) { return card != null && card.Shatter != null && card.Shatter.ParentId != card.Id; }

        private static List<string> mapCards;
        internal static List<string> Maps()
        {
            if (mapCards == null || mapCards.Count == 0)
                mapCards = Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Set.ToString() == "THE_LOST_CITY" && (c.Name ?? "").EndsWith(" Map", StringComparison.Ordinal))
                    .Select(c => c.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
            return mapCards;
        }

        internal static List<Card> FabledLegendaries()
        {
            return Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Rarity == Rarity.LEGENDARY && FabledRules.IsFabled(c.Id))
                .GroupBy(c => c.Id).Select(x => x.First()).ToList();
        }

        /// <summary>"Rulebreaker" (documented interpretation, no such keyword in the client): a collectible Legendary minion from
        /// Escape from Violet Hold (JAIL_), your class first, neutral to complete the offer.</summary>
        internal static List<Card> Rulebreakers(CardClass cls)
        {
            var all = Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Type == CardType.MINION && c.Rarity == Rarity.LEGENDARY
                && c.Id.StartsWith("JAIL_", StringComparison.Ordinal)).ToList();
            return all.Where(c => c.Class == cls).Concat(all.Where(c => c.Class == CardClass.NEUTRAL)).ToList();
        }

        internal static void Retire(IPlayable piece)
        {
            if (retire == null) retire = typeof(ShatterRules).GetMethod("Retire", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            retire.Invoke(null, new object[] { piece });
        }

        /// <summary>Draws a random Shatter card from the deck (it splits on entry as a real draw); returns the hand cards of its
        /// family it produced (two pieces, or the whole card if something kept it whole).</summary>
        internal static List<IPlayable> DrawShatter(Game g, Controller c)
        {
            var result = new List<IPlayable>();
            var candidates = c.DeckZone.Where(x => IsShatterParent(x.Card)).ToList();
            if (candidates.Count == 0 || c.HandZone.IsFull) return result;
            var pick = candidates[TaskRunner.Next(g, candidates.Count)];
            string parent = pick.Card.Id;
            var before = new HashSet<int>(c.HandZone.Select(x => x.Id));
            Generic.Draw(c, pick);
            result.AddRange(c.HandZone.Where(x => !before.Contains(x.Id) && x.Card.Shatter != null && x.Card.Shatter.ParentId == parent));
            return result;
        }

        private static void Rush(Minion m)
        {
            if (m == null) return;
            m[GameTag.RUSH] = 1;
            if (m.Controller == m.Game.CurrentPlayer && m.NumAttacksThisTurn == 0)
            {
                m.AttackableByRush = true;
                if (!m.Game.RushMinions.Contains(m.Id)) m.Game.RushMinions.Add(m.Id);
            }
        }

        // ---- the 24 scripts -----------------------------------------------------------------------------------------------
        public static readonly Dictionary<string, Action<ContentRegistry, string>> Scripts = new Dictionary<string, Action<ContentRegistry, string>>(StringComparer.Ordinal)
        {
            // 01 Nightmare Seedbank (3): Discover a copy of a minion in your deck. Give it a Dark Gift. It costs (1) less.
            { "TLV-DUELS-ACTIVE-V2-01", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var cards = Sample(g, DeckDefinitions(c, x => x is Minion), 3);
                        DarkGiftDiscover(g, c, s, cards, chosen => Discount(chosen, 1, false));
                    }) };
                }, "Offers copies of up to 3 different minions of your deck through the engine's Dark Gift choice (each offer previews its gift); the copy goes to hand with the gift and costs (1) less. The deck card is untouched.") },

            // 02 Worldtree's Double Blessing (4): Imbue your Hero Power twice.
            { "TLV-DUELS-ACTIVE-V2-02", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) => ImbueRules.Imbue(c, s, 2)) };
                }, "Two native Imbues (ImbueRules.Imbue, times 2): the Hero Power upgrade path of an Imbue class. Ysera's Blessing / World Tree Sprouts react as to any Imbue.") },

            // 03 Nightmare Harvest (5): Deal 4 damage to two different random enemy minions. For each that dies, Discover a minion with a Dark Gift. It costs (2) less.
            { "TLV-DUELS-ACTIVE-V2-03", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_MINIMUM_ENEMY_MINIONS);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var enemies = c.Opponent.BoardZone.Where(m => !m.IsDead && !m.Untouchable).ToList();
                        var hit = new List<Minion>();
                        while (hit.Count < 2 && enemies.Count > 0) { int i = TaskRunner.Next(g, enemies.Count); hit.Add(enemies[i]); enemies.RemoveAt(i); }
                        int amount = SpellDamageRules.Amount((IPlayable)s, 4);
                        foreach (var m in hit) Generic.DamageCharFunc((IPlayable)s, m, amount, false);
                        g.DeathProcessingAndAuraUpdate();
                        int kills = hit.Count(m => m.IsDead || m.Zone == null || m.Zone.Type != SabberStoneCore.Enums.Zone.PLAY);
                        HarvestDiscover(g, c, s, kills);
                    }) };
                }, "Two different enemy minions when there are two (Spell Damage applies). Each death is counted once after the damage; one Dark Gift Discover (Duels pool, your class or neutral) per death, chained; each pick costs (2) less.") },

            // 04 Eclipse of the Dream (8): Choose One - Hero Power (0) and twice each turn; or first minion Discovered each turn gains a Dark Gift and costs (2) less.
            { "TLV-DUELS-ACTIVE-V2-04", (r, id) => { EclipseHost = id; Active(r, id, card =>
                {
                    card.Tags[GameTag.CHOOSE_ONE] = 1;
                    typeof(Card).GetProperty("ChooseOne").GetSetMethod(true).Invoke(card, new object[] { true });
                    card.Power = new Power();
                }, "The engine's Choose One with two option cards (World Tree's Might / Nightmare's Bounty). Both under Choose Both (Nature's Unity). Effects last for this game only (player enchantment / player tags).",
                EclipseOptions.Select(o => o[0]).ToArray()); EclipseSupport(r); } },

            // 05 Trail of Six Maps (2): Discover a Map. The first card you Discover with it this turn costs (2) less.
            { "TLV-DUELS-ACTIVE-V2-05", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var maps = Sample(g, Maps().Select(Cards.FromId), 3);
                        Discover(g, c, s, maps, ChoiceAction.HAND, (gg, cc, ss, map) => { map[TrailMap] = gg.Turn; });
                    }) };
                }, "Map = the Lost City of Un'Goro cards named '... Map' (their real ids). The Discovered Map is tagged for this turn; the first Discover that Map makes this turn gives its pick (2) less once the pick is in hand. Map bonus Discovers stay native.") },

            // 06 Kindred Catalyst (3): Discover a Kindred card from your deck. It costs (2) less this turn, and its Kindred effect is guaranteed to activate.
            { "TLV-DUELS-ACTIVE-V2-06", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                        DiscoverFromDeck(g, c, s, x => IsKindred(x.Card), (gg, cc, ss, drawn) => { Discount(drawn, 2, true); drawn[ForceKindred] = 1; })) };
                }, "Draws the chosen Kindred card from your deck (a real draw). Only that card's Kindred check is forced (KindredRules.Match for that entity); no other card is affected.") },

            // 07 Elise's Field Workshop (5): Craft a custom Location using Elise the Navigator's choices. It costs (2) less.
            { "TLV-DUELS-ACTIVE-V2-07", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = EliseCraft("duels/active/V2-07/v1", false) };
                }, "Elise the Navigator's own crafting (base -> first effect -> second, different effect; CompositeLocationRules) without her deckbuilding condition; the crafted Location costs (2) less.") },

            // 08 Hidden City Awakened (8): Craft a custom Location and summon it. Double its Durability. For the rest of this game, after you use a Location, Discover a card that costs (3) less.
            { "TLV-DUELS-ACTIVE-V2-08", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = EliseCraft("duels/active/V2-08/v1", true) };
                }, "Same crafting; the Location is summoned without its play trigger (PlayCard.PlayLocation automatic), Durability doubled once. Then for this game: after you activate a Location (LocationRules.Activate), Discover a card (Duels pool, your class or neutral) that costs (3) less.") },

            // 09 Chromie's Rewind Lens (2): Choose a card in your hand with a random effect. Its next play gains Rewind. Draw a card.
            { "TLV-DUELS-ACTIVE-V2-09", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var random = c.HandZone.Where(x => x != s && HasRandom(x.Card) && ((SabberStoneCore.Model.Entities.Entity)x).GetNativeGameTag(GameTag.REWIND) != 1).ToList();
                        var offers = random.Select(x => x.Card).GroupBy(x => x.Id).Select(x => x.First()).Take(4).ToList();
                        Action draw = () => Generic.Draw(c);
                        if (offers.Count == 0) { draw(); return; }
                        Discover(g, c, s, offers, ChoiceAction.STACK, (gg, cc, ss, chosen) =>
                        {
                            var target = cc.HandZone.FirstOrDefault(x => x.Card.Id == chosen.Card.Id && HasRandom(x.Card) && ((SabberStoneCore.Model.Entities.Entity)x).GetNativeGameTag(GameTag.REWIND) != 1);
                            if (target != null) target.NativeTags[GameTag.REWIND] = 1;
                            Generic.Draw(cc);
                        });
                    }) };
                }, "Random effect = the card's text says random. The chosen hand card gets the native Rewind tag (RewindRules: its next play offers the native Rewind, budget 1 per card); then draw. No such card: just draw.") },

            // 10 Borrowed Tomorrow (2): Discover a copy of a card in your deck. It costs (0) this turn. Overload: (3).
            { "TLV-DUELS-ACTIVE-V2-10", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    EngineCards.SetOverload(card, 3);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var offers = Sample(g, DeckDefinitions(c, x => true), 3);
                        Discover(g, c, s, offers, ChoiceAction.HAND, (gg, cc, ss, copy) => CostZeroThisTurn(copy));
                    }) };
                }, "Copies of up to 3 different deck cards; the copy costs (0) this turn (a cost modifier that ends with the turn). Overload (3) is the treasure's own Overload, applied once by the engine when it is played.") },

            // 11 Temporal Divergence (5): Choose a minion in your hand. Replace it with two copies: a 1-Cost 1/1 and a 6-Cost 6/6. Both keep its card text.
            { "TLV-DUELS-ACTIVE-V2-11", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var minions = c.HandZone.Where(x => x is Minion && x != s).ToList();
                        var offers = minions.Select(x => x.Card).GroupBy(x => x.Id).Select(x => x.First()).Take(4).ToList();
                        Discover(g, c, s, offers, ChoiceAction.STACK, (gg, cc, ss, chosen) =>
                        {
                            var original = cc.HandZone.FirstOrDefault(x => x is Minion && x.Card.Id == chosen.Card.Id);
                            if (original == null) return;
                            Generic.RemoveFromZone(cc, original);
                            cc.GraveyardZone.Add(original);
                            foreach (var shape in new[] { 1, 6 })
                            {
                                if (cc.HandZone.IsFull) break;
                                var copy = FinalTreasures.AddToHand(cc, original.Card, ss) as Minion;
                                if (copy == null) continue;
                                CostRules.AddModifier(copy, EffectOperator.SET, shape);
                                copy.AttackDamage = shape; copy.BaseHealth = shape;
                            }
                        });
                    }) };
                }, "Choice among the minion cards in your hand (no choice when there is none). The chosen hand card leaves; two new copies of the same card (its text and effects) arrive: (1) 1/1 and (6) 6/6. With one free hand slot only the 1/1 arrives.") },

            // 12 Convergence of Legends (9): Discover a Fabled Legendary from any class. Add it and its associated Legendary cards to your hand. They cost (3) less.
            { "TLV-DUELS-ACTIVE-V2-12", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var offers = Sample(g, FabledLegendaries(), 3);
                        Discover(g, c, s, offers, ChoiceAction.HAND, (gg, cc, ss, fabled) =>
                        {
                            Discount(fabled, 3, false);
                            foreach (var companion in FabledRules.Bundle(fabled.Card.Id))
                            {
                                if (cc.HandZone.IsFull) break;
                                var e = FinalTreasures.AddToHand(cc, Cards.FromId(companion), ss);
                                Discount(e, 3, false);
                            }
                        });
                    }) };
                }, "Fabled = the engine's Fabled registry (FabledRules), any class; its companions are the registry's bundle. Cards past the hand limit are not created. Unrelated to the once-per-run Fabled reward bucket.") },

            // 13 Herald's Warhorn (3): Trigger your class's Herald effect. Give the summoned Soldier Rush.
            { "TLV-DUELS-ACTIVE-V2-13", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        int soldier = HeraldRules.Resolve(c, s);
                        IPlayable m;
                        if (soldier != 0 && g.IdEntityDic.TryGetValue(soldier, out m)) Rush(m as Minion);
                    }) };
                }, "The engine's Herald (HeraldRules.Resolve): your class's Soldier at your current Herald tier, Herald progress +1 (Colossal upgrades count it). The Soldier gains Rush. A full board summons no Soldier but still counts the Herald, as a real Herald.") },

            // 14 Fragment Survey (2): Draw a Shatter card from your deck. Its two pieces cost (1) less this turn.
            { "TLV-DUELS-ACTIVE-V2-14", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        foreach (var piece in DrawShatter(g, c)) Discount(piece, 1, true);
                    }) };
                }, "A real draw: the card Shatters as it enters the hand; the cards of its family that the draw produced (its two pieces) cost (1) less this turn.") },

            // 15 Dragon Soul Crucible (5): Recombine a pair of Shatter pieces in your hand. The combined card costs (4) less. If you have no pair, draw a Shatter card instead.
            { "TLV-DUELS-ACTIVE-V2-15", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var pieces = c.HandZone.Where(x => IsShatterPiece(x.Card)).ToList();
                        var pair = pieces.GroupBy(x => x.Card.Shatter.ParentId)
                            .Where(x => x.Any(p => p.Card.Id == p.Card.Shatter.FirstHalfId) && x.Any(p => p.Card.Id == p.Card.Shatter.SecondHalfId)).FirstOrDefault();
                        if (pair == null) { DrawShatter(g, c); return; }
                        var first = pair.First(p => p.Card.Id == p.Card.Shatter.FirstHalfId);
                        var second = pair.First(p => p.Card.Id == p.Card.Shatter.SecondHalfId);
                        Retire(first); Retire(second);
                        var combined = ShatterRules.GiveCombined(c, pair.Key, s);
                        // the play restabilizes the combined card's cost (ShatterRules): discount it once the play is over
                        string parentId = pair.Key;
                        DuelsTreasureHooks.AfterAction(g, () =>
                        {
                            var whole = c.HandZone.LastOrDefault(x => x.Card.Id == parentId && x[ShatterRules.AlreadyCombined] != 0);
                            if (whole != null) Discount(whole, 4, false);
                        });
                    }) };
                }, "A pair = the two different pieces of the same Shatter card (same parent). Both retire and the engine gives the combined card (ShatterRules.GiveCombined, as a natural combine), which costs (4) less. No pair: a real Shatter draw instead.") },

            // 16 Worldbreaker's Choice (10): Unleash one of Deathwing's Cataclysms. Heralded twice: two different ones. Four times: all four.
            { "TLV-DUELS-ACTIVE-V2-16", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = WorldbreakerRecipe() };
                }, "Deathwing, Worldbreaker's own four Cataclysm cards and effects (CATA_190t10..13), offered as his Battlecry offers them; count = his Herald tiers (1, 2 after two Heralds, 4 after four); each pick is different.") },

            // 17 Improvised Escape Plan (2): Discover a Prepare card from your deck. Prepare it with 2 mana without spending that mana.
            { "TLV-DUELS-ACTIVE-V2-17", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                        DiscoverFromDeck(g, c, s, HasPrepare, (gg, cc, ss, drawn) => PrepareVirtually(drawn, 2))) };
                }, "Prepare card = a card with Prepare itself (PREPARE tag), not one that grants Prepare. Drawn for real, then the native Prepare with 2 virtual mana (discount 3, capped as a real Prepare). No mana is spent.") },

            // 18 Borrowed Uniform (3): Discover a Disguised minion from your deck. It costs (2) less this turn. If you play it on your opponent's side this turn, draw 2 cards.
            { "TLV-DUELS-ACTIVE-V2-18", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                        DiscoverFromDeck(g, c, s, x => x is Minion && IsDisguised(x.Card), (gg, cc, ss, drawn) => { Discount(drawn, 2, true); drawn[UniformTurn] = gg.Turn; })) };
                }, "Disguised = 'Can be played on either side' (engine EitherSideRules). Only this card instance, only this turn: placing it on the opponent's side (EitherSideRules.Place, the native placement) draws 2.") },

            // 19 Contraband Rehearsal (5): Discover a Prepare card from your deck. Create a copy that costs (0) this turn. Prepare the original with 3 mana without spending that mana.
            { "TLV-DUELS-ACTIVE-V2-19", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                        DiscoverFromDeck(g, c, s, HasPrepare, (gg, cc, ss, drawn) =>
                        {
                            var copy = FinalTreasures.AddToHand(cc, drawn.Card, ss);
                            if (copy != null) CostZeroThisTurn(copy);
                            PrepareVirtually(drawn, 3);
                        })) };
                }, "The original is drawn for real and Prepared natively with 3 virtual mana (discount 4, capped); a separate copy (its own state) costs (0) this turn.") },

            // 20 Violet Hold Master Key (9): Discover a Rulebreaker minion from your class and summon it. Discover two Disguised minions. They cost (0) this turn.
            { "TLV-DUELS-ACTIVE-V2-20", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var breakers = DuelsClasses.Of(c).SelectMany(Rulebreakers).GroupBy(x => x.Id).Select(x => x.First()).ToList();   // 0.35: dual-class
                        var classOnes = breakers.Where(x => DuelsClasses.Has(c, x.Class)).ToList();
                        var offers = Sample(g, classOnes, 3);
                        if (offers.Count < 3) offers.AddRange(Sample(g, breakers.Where(x => x.Class == CardClass.NEUTRAL && !offers.Any(o => o.Id == x.Id)), 3 - offers.Count));
                        // every follow-up uses the game objects it is called with (the AI resolves choices on cloned games)
                        if (!Discover(g, c, s, offers, c.BoardZone.IsFull ? ChoiceAction.HAND : ChoiceAction.SUMMON, (gg, cc, ss, pick) => DisguisedDiscovers(gg, cc, ss, 2)))
                            DisguisedDiscovers(g, c, s, 2);
                    }) };
                }, "Rulebreaker: see the documented interpretation (Escape from Violet Hold Legendary minions, your class first). Summoned when the board has room (else to hand). Then two Disguised Discovers (Duels pool), each (0) this turn.") },

            // 21 Titanforge Blueprint (2): Assemble a minion. Give it +2/+2 and Taunt.
            { "TLV-DUELS-ACTIVE-V2-21", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = AssembleThen("titanforge", (g, c, s, built) =>
                    {
                        var pc = built as Playable; if (pc != null) CostRules.AddModifier(pc, EffectOperator.ADD, 2);   // the shared recipe's (2) discount is not part of this card
                        TaskRunner.Run(new AddEnchantmentTask(TitanforgeEnchant, EntityType.TARGET), g, c, s, built);
                    }) };
                }, "The engine's own Assemble choice (the Assemble recipe of Shadow Sculpt, whose (2) discount is given back); the Assembled hand card gets +2/+2 and Taunt (one enchantment), no other card.", TitanforgeEnchant) },

            // 22 Whispers Beneath (3): Give a friendly minion 'Deathrattle: Summon two 1/1 Tentacles with Rush.' If it was Assembled, summon four instead.
            { "TLV-DUELS-ACTIVE-V2-22", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_FRIENDLY_TARGET);
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        if (!(t is Minion)) return;
                        int n = t[AssembleRules.FirstHalf] != 0 ? 4 : 2;   // Assembled status snapshot at attachment
                        TaskRunner.Run(new AddEnchantmentTask(WhispersEnchant, EntityType.TARGET), g, c, s, t);
                        var enchant = t.AppliedEnchantments == null ? null : t.AppliedEnchantments.LastOrDefault(e => e.Card.Id == WhispersEnchant);
                        if (enchant != null) enchant[WhispersCount] = n;
                    }) };
                }, "One Deathrattle enchantment; its count (2, or 4 if the minion was Assembled - checked when attached) is stored on the enchantment, so it fires once. Tentacles = the engine's 1/1 Tentacle (DRG_091t) given Rush.", WhispersEnchant) },

            // 23 Forbidden Splicing (5): Assemble a minion. Add a copy of it to your hand with a different assembled ability. Both cost (2) less.
            { "TLV-DUELS-ACTIVE-V2-23", (r, id) => Active(r, id, card =>
                {
                    Requirements(card, PlayReq.REQ_HAND_NOT_FULL);
                    card.Power = new Power { PowerTask = AssembleThen("splicing", (g, c, s, built) =>
                    {
                        // the recipe's own (2) discount is the "(2) less" of the Assembled card
                        var copy = SplicedCopy(g, c, built);
                        if (copy == null || c.HandZone.IsFull) return;
                        var e = NewEntity(c, copy, null);   // the generated Assembled definition itself (not a card id)
                        if (e == null) return;
                        e[GameTag.CREATOR] = s.Id; e[GameTag.DISPLAYED_CREATOR] = s.Id;
                        if (Generic.AddHandPhase(c, e)) Discount(e, 2, false);
                    }) };
                }, "The engine's own Assemble choice; then a second Assembled card from the same body with a different ability (another legal donor of the engine's Assemble pool, Card.CreateAssembledCard). Both cost (2) less; no copy of the copy.") },

            // 24 Throne of Four Whispers (9): Discover an Old God from Reign of the Black Empire. Summon it, then activate up to two different abilities of it that you haven't used this game.
            { "TLV-DUELS-ACTIVE-V2-24", (r, id) => Active(r, id, card =>
                {
                    card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                    {
                        var gods = OldGods.Select(Cards.FromId).Where(x => x != null && x.Implemented).ToList();
                        Discover(g, c, s, Sample(g, gods, 3), c.BoardZone.IsFull ? ChoiceAction.HAND : ChoiceAction.SUMMON, (gg, cc, ss, god) =>
                        {
                            var m = god as Minion;
                            if (m != null && m.Zone == cc.BoardZone) m.NumAttacksThisTurn = 0;
                        });
                    }) };
                }, "The four Old Gods of Reign of the Black Empire (OldGodRules catalog). Summoned (to hand when the board is full). Their abilities are then used through the native Old God ability UI: two different, unused abilities on this turn (the native rule: one free, one with its attack); once-per-game flags stay native.") },
        };

        // ---- per-treasure support -------------------------------------------------------------------------------------------

        /// <summary>Nightmare Harvest's Dark Gift Discovers, one after another. The next one is opened from the picked card's own
        /// game and controller (never captured objects: the AI resolves choices on cloned games).</summary>
        private static void HarvestDiscover(Game g, Controller c, IEntity s, int left)
        {
            if (left <= 0 || c.HandZone.IsFull) return;
            var pool = DuelsGenerationPool.Query(CardType.MINION, -1, Race.INVALID, x => DuelsClasses.Has(c, x.Class) || x.Class == CardClass.NEUTRAL);
            int sourceId = s.Id;
            DarkGiftDiscover(g, c, s, Sample(g, pool, 3), chosen =>
            {
                Discount(chosen, 2, false);
                IPlayable src; var game = chosen.Game;
                HarvestDiscover(game, chosen.Controller, game.IdEntityDic.TryGetValue(sourceId, out src) ? (IEntity)src : chosen.Controller.Hero, left - 1);
            });
        }

        private static void DisguisedDiscovers(Game g, Controller c, IEntity s, int left)
        {
            if (left <= 0 || c.HandZone.IsFull) return;
            var pool = DuelsGenerationPool.Query(CardType.MINION, -1, Race.INVALID, x => IsDisguised(x));
            Discover(g, c, s, Sample(g, pool, 3), ChoiceAction.HAND, (gg, cc, ss, pick) => { CostZeroThisTurn(pick); DisguisedDiscovers(gg, cc, ss, left - 1); });
        }

        private static void EclipseSupport(ContentRegistry r)
        {
            if (EclipseOptions.Count < 2) return;
            var power = EclipseOptions[0]; var gift = EclipseOptions[1];
            FinalTreasures.Support(r, power[0], card =>
            {
                card.Power = new Power { PowerTask = Do((g, c, s, t) =>
                {
                    if (c[EclipsePower] != 0) return;
                    c[EclipsePower] = 1;
                    TaskRunner.Run(new AddEnchantmentTask(EclipsePowerEnchant, EntityType.CONTROLLER), g, c, s as IPlayable ?? c.Hero, null);
                    g.DeathProcessingAndAuraUpdate();
                }) };
            });
            FinalTreasures.Support(r, gift[0], card =>
            {
                card.Power = new Power { PowerTask = Do((g, c, s, t) => { c[EclipseGift] = 1; }) };
            });
            FinalTreasures.Support(r, EclipsePowerEnchant, card => { card.Power = new Power { Aura = new Aura(AuraType.HEROPOWER, EngineCards.Effect("SetCost", 0)) }; });
            ContentRegistry.CustomNames[power[0]] = power[1]; ContentRegistry.CustomTexts[power[0]] = power[2];
            ContentRegistry.CustomNames[gift[0]] = gift[1]; ContentRegistry.CustomTexts[gift[0]] = gift[2];
        }

        /// <summary>Elise the Navigator's crafting as a spell recipe: base, first effect, second different effect, composed by the
        /// engine (CompositeLocationRules.Compose). summon=false: to hand, (2) less; summon=true: to the board, Durability x2,
        /// and the Hidden City discovery for the rest of the game.</summary>
        private static ISimpleTask EliseCraft(string key, bool summon)
        {
            return new DecisionSpellTask(key,
                new DiscoverThenContinueTask((g, c, s, stack) =>
                {
                    stack.Number = stack.Number1 = 0;
                    return new[] { Cards.FromId("TLC_100t1"), Cards.FromId("TLC_100t2"), Cards.FromId("TLC_100t3") };
                }),
                DoStack((g, c, s, t, stack) => { var last = stack.Playables == null ? null : stack.Playables.LastOrDefault(); stack.Number = last == null ? 0 : last.Id; }),
                new DiscoverThenContinueTask((g, c, s, stack) => EliseAbilities(g, stack, false)),
                DoStack((g, c, s, t, stack) => { var last = stack.Playables == null ? null : stack.Playables.LastOrDefault(); stack.Number1 = last == null ? 0 : last.Id; }),
                new DiscoverThenContinueTask((g, c, s, stack) => EliseAbilities(g, stack, true)),
                DoStack((g, c, s, t, stack) =>
                {
                    var last = stack.Playables == null ? null : stack.Playables.LastOrDefault();
                    if (stack.Number == 0 || stack.Number1 == 0 || last == null) return;
                    var definition = CompositeLocationRules.Compose(g.IdEntityDic[stack.Number].Card, g.IdEntityDic[stack.Number1].Card, last.Card);
                    if (!summon)
                    {
                        if (c.HandZone.IsFull) return;
                        var loc = NewEntity(c, definition, null);
                        if (loc == null) return;
                        loc[GameTag.CREATOR] = s.Id; loc[GameTag.DISPLAYED_CREATOR] = s.Id;
                        Generic.AddHandPhase(c, loc);
                        Discount(loc, 2, false);
                        return;
                    }
                    c[HiddenCity] = 1;
                    if (c.BoardZone.IsFull) return;
                    var board = NewEntity(c, definition, null) as BoardObject;
                    if (board == null) return;
                    board[GameTag.CREATOR] = s.Id; board[GameTag.DISPLAYED_CREATOR] = s.Id;
                    Generic.PlayLocation(c, g, board, -1, true);
                    board[GameTag.HEALTH] = board.Card.Health * 2;
                }));
        }

        private static Card[] EliseAbilities(Game g, TaskStack stack, bool second)
        {
            if (stack.Number == 0) return new Card[0];
            string body = g.IdEntityDic[stack.Number].Card.Id;
            string excluded = second && stack.Number1 != 0 ? g.IdEntityDic[stack.Number1].Card.Id : null;
            var options = CompositeLocationRules.Components(body[body.Length - 1] - '0').Where(x => x != excluded).Select(Cards.FromId).Where(x => x != null).ToList();
            return Sample(g, options, 3).ToArray();
        }

        /// <summary>Hidden City Awakened: after you use a Location (this game), Discover a card that costs (3) less.</summary>
        internal const GameTag HiddenCityPending = (GameTag)33969;
        public static void AfterLocationUsed(Controller c, IEntity location)
        {
            if (c == null || c[HiddenCity] == 0) return;
            var g = c.Game;
            if (g.Player1.Choice != null || g.Player2.Choice != null || g.Resolution.HasSuspendedEffect) { c[HiddenCityPending] = c[HiddenCityPending] + 1; return; }
            HiddenCityDiscover(c, location);
        }

        /// <summary>Runs a deferred Hidden City discovery once no choice or suspended effect is open (called after each pick).</summary>
        public static void SettleHiddenCity(Controller c)
        {
            if (c == null || c[HiddenCityPending] == 0) return;
            var g = c.Game;
            if (g.Player1.Choice != null || g.Player2.Choice != null || g.Resolution.HasSuspendedEffect) return;
            c[HiddenCityPending] = c[HiddenCityPending] - 1;
            HiddenCityDiscover(c, c.Hero);
        }

        private static void HiddenCityDiscover(Controller c, IEntity location)
        {
            if (c.HandZone.IsFull) return;
            var g = c.Game;
            var pool = DuelsGenerationPool.All().Where(x => DuelsClasses.Has(c, x.Class) || x.Class == CardClass.NEUTRAL).ToList();
            Discover(g, c, location, Sample(g, pool, 3), ChoiceAction.HAND, (gg, cc, ss, pick) => Discount(pick, 3, false));
        }

        private static ISimpleTask WorldbreakerRecipe()
        {
            var steps = new List<ISimpleTask> { DoStack((g, c, s, t, k) => { k.Number = 1 << HeraldRules.Tier(c); k.Number1 = 0; }) };
            for (int i = 0; i < 4; i++)
            {
                steps.Add(new DiscoverThenContinueTask((g, c, s, k) => (k.Number > 0 && g.State != State.COMPLETE ? Cataclysms : new string[0])
                    .Where((x, index) => (k.Number1 & (1 << index)) == 0).Select(Cards.FromId).ToArray()));
                steps.Add(DoStack((g, c, s, t, k) =>
                {
                    var chosen = k.Playables == null ? null : k.Playables.SingleOrDefault();
                    if (chosen == null) { k.Number = 0; return; }
                    int index = Array.IndexOf(Cataclysms, chosen.Card.Id); if (index < 0) return;
                    k.Number1 |= 1 << index; k.Number--;
                    switch (index)
                    {
                        case 0:
                            TaskRunner.Run(new SummonTask("CATA_190t14"), g, c, s, null); break;
                        case 1:
                        {
                            var enemies = c.Opponent.BoardZone.Where(m => !m.IsDead && !m.Untouchable).ToArray();
                            if (enemies.Length != 0)
                            {
                                int max = enemies.Max(m => m.Health);
                                var ties = enemies.Where(m => m.Health == max).ToArray();
                                ties[TaskRunner.Next(g, ties.Length)].Destroy();
                            }
                            break;
                        }
                        case 2:
                            foreach (var enemy in c.Opponent.BoardZone.Where(m => !m.Untouchable).ToArray()) enemy.TakeDamage((IPlayable)s, 4);
                            break;
                        case 3:
                        {
                            var ctx = new SabberStoneCore.EffectSystem.EffectContext(g, c.Id, s.Id, null, new TaskStack());
                            var filter = OfflinePoolFilter.Random(type: CardType.MINION, race: Race.DRAGON, rarity: Rarity.LEGENDARY);   // Deathwing, Worldbreaker's declared pool
                            for (int j = 0; j < 5; j++)
                            {
                                var pick = ctx.PickRandomCard(filter, PoolCostBinding.None, DeathwingDbf); if (pick == null) break;
                                var dragon = NewEntity(c, pick, null);
                                if (dragon == null) break;
                                dragon[GameTag.DISPLAYED_CREATOR] = s.Id;
                                CostRules.AddModifier((Playable)dragon, EffectOperator.SET, 1);
                                Generic.ShuffleIntoDeck(c, s, dragon);
                            }
                            break;
                        }
                    }
                    g.DeathProcessingAndAuraUpdate();
                }));
            }
            return new DecisionSpellTask("duels/active/V2-16/v1", steps.ToArray());
        }

        /// <summary>Runs the engine's own "Assemble a minion" recipe (Shadow Sculpt BE_114) and, once the Assembled card is in hand,
        /// 'then' on it (DuelsTreasureHooks.WhenAssembled).</summary>
        private static ISimpleTask AssembleThen(string tag, Action<Game, Controller, IEntity, IPlayable> then)
        {
            return Do((g, c, s, t) =>
            {
                var recipe = Cards.FromId("BE_114");
                if (recipe == null || recipe.Power == null || recipe.Power.PowerTask == null) return;
                DuelsTreasureHooks.WhenAssembled(c, built => then(g, c, s, built));
                TaskRunner.Run(recipe.Power.PowerTask, g, c, s, null);
            });
        }

        /// <summary>A second Assembled definition of the same body with a different legal donor half (Assemble pool rules).</summary>
        private static Card SplicedCopy(Game g, Controller c, IPlayable built)
        {
            // An Assembled card keeps its body's card id; FirstHalf / SecondHalf name the top and bottom halves' cards. The
            // half that is not the body's came from the donor (Card.CreateAssembledCard(body, top, bottom)).
            var body = Cards.FromId(built.Card.Id);
            if (body == null) return null;
            int top = built.Card[AssembleRules.FirstHalf], bottom = built.Card[AssembleRules.SecondHalf];
            bool topChanged = top != 0 && top != body.AssetId;
            int usedDbf = topChanged ? top : bottom;
            Card[] candidates;
            try { candidates = AssembleRules.Candidates(g, c, "BE_114", Cards.FromId("BE_114").AssetId); } catch (Exception) { return null; }
            var donors = candidates.Where(d => d.Id != body.Id && d.AssetId != usedDbf && AssembleRules.DonorMatches(body, d, "BE_114", c.HeroClass)).ToList();
            while (donors.Count > 0)
            {
                var donor = donors[TaskRunner.Next(g, donors.Count)];
                donors.Remove(donor);
                var copy = topChanged ? Card.CreateAssembledCard(body, donor, body) : Card.CreateAssembledCard(body, body, donor);
                if (copy != null && copy.Text != built.Card.Text) return copy;   // a genuinely different ability
            }
            return null;
        }
    }
}
