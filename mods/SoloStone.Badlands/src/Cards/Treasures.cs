using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Triggers;

namespace SoloStone.Badlands
{
    internal static partial class CardScripts
    {
        private static void ZeroCost(IPlayable p) { Engine.Cost(p, 0, true); }

        private static Card[] CostOffers(Game g, Controller c, int cost) { return PoolOffers(g, c, x => x.Cost == cost); }

        private static void Treasures()
        {
            // WW_001t Rock is a native engine definition (kept as is).
            Play("WW_001t2", (g, c, s, t) => { Engine.Heal(s, c.Hero, 3); Engine.Draw(c); });
            Discover("WW_001t3", (g, c, s) => CostOffers(g, c, 2), (g, c, s, p) => { var h = Take(c, p); if (h != null) ZeroCost(h); }, false);
            X.Keyword("WW_001t4", "WW_001t13", "WW_001t17");
            Play("WW_001t5", (g, c, s, t) => { Engine.Damage(s, Ch(t), 3, true); Engine.Damage(s, c.Opponent.Hero, 3, true); }, Target, MinionTarget);
            Play("WW_001t7", (g, c, s, t) =>
            {
                var m = M(t);
                if (m != null && Engine.Live(m)) Generic.ReturnToHandBlock(m.Controller, m);
            }, IfAvailable, MinionTarget, Enemy);
            Play("WW_001t8", (g, c, s, t) =>
            {
                var m = M(t);
                if (m == null) return;
                foreach (var x in new[] { m }.Concat(Engine.Neighbors(m)).ToArray()) Engine.Enchant(s, x, "WW_001t8e");
            }, Target, MinionTarget);
            P("WW_001t8e").Enchant = new SabberStoneCore.Enchants.Enchant(Engine.Fx("Attack_N", 1), Engine.Fx("Health_N", 2));
            Discover("WW_001t9", (g, c, s) => CostOffers(g, c, 3), (g, c, s, p) => { var h = Take(c, p); if (h != null) ZeroCost(h); }, false);
            Location("WW_001t11", LocationTargetKind.Minion, null, (g, c, s, t) => { var m = M(t); if (m != null) { Engine.Enchant(s, m, "WW_001t11e"); Engine.SetStats(m, 6, 7); } });
            X.Keyword("WW_001t11e", "WW_001t14e", "WW_001t23e", "WW_001t25e", "WW_001t25e2", "WW_001t26e", "WW_001t8e");
            Play("WW_001t12", (g, c, s, t) => { foreach (var x in Engine.Characters(c.Opponent)) Engine.Damage(s, x, 3, true); });
            Discover("WW_001t14", (g, c, s) => CostOffers(g, c, 5), (g, c, s, p) => { var h = Take(c, p); if (h != null) ZeroCost(h); }, false);
            Death("WW_001t16", (g, c, s, t) => Engine.Summon(c, Engine.Pick(g, Engine.Pool(g, x => Minion(x) && x.Cost == 2)), s));
            Play("WW_001t18", (g, c, s, t) => { Engine.Hand(c, "GAME_005", s); Engine.Hand(c, "GAME_005", s); });

            // Legendary treasures.
            Play("WW_001t23", (g, c, s, t) =>
            {
                int less = Excavate.Count(c);
                for (int i = 0; i < 4 && !c.HandZone.IsFull; i++)
                {
                    var spell = Engine.Hand(c, Engine.Pick(g, Engine.Pool(g, Spell)), s);
                    if (spell == null) continue;
                    Engine.Enchant(s, spell, "WW_001t23e");
                    int cost = Math.Max(1, spell.Cost - less);
                    if (cost < spell.Cost) Engine.Cost(spell, cost, true);
                }
            });
            Play("WW_001t24", (g, c, s, t) =>
            {
                // "Get a random Titan": collectible TITAN (2772) cards the engine can play. This explicitly bypasses the random-pool
                // ban on Titans. They exist only when a plugin registers them (SoloStone.Titans); otherwise nothing can be made.
                var titans = Engine.Titans();
                var pick = Engine.Pick(g, titans);
                var titan = pick == null ? null : Engine.Hand(c, pick, s);
                if (titan != null) Engine.Cost(titan, 1, true);
                Diag.Log("Azerite Hawk #" + s.Id + " P" + c.PlayerId + ": " + titans.Length + " playable Titans registered; "
                    + (pick == null ? "NONE available (is SoloStone.Titans installed and enabled?)" : pick.Id + (titan == null ? " NOT added (hand full)" : " added at cost " + titan.Cost)));
            });
            Play("WW_001t25", (g, c, s, t) =>
            {
                Engine.Enchant(s, c.Opponent.Hero, "WW_001t25e");
                Engine.Stats(c.Opponent.Hero, 0, -10);
                Engine.Enchant(s, c.Hero, "WW_001t25e2");
                Engine.Stats(c.Hero, 0, 10);
                Engine.Heal(s, c.Hero, 10);
                Engine.Settle(g);
            });
            Play("WW_001t26", (g, c, s, t) =>
            {
                var dead = History.DeadFriendly(c, Minion);
                if (dead.Length == 0) return;
                int top = dead.Max(x => x.Cost);
                var m = Engine.Summon(c, Engine.Pick(g, dead.Where(x => x.Cost == top)), s);
                if (m == null) return;
                Engine.Enchant(s, m, "WW_001t26e");
                Engine.Stats(m, 2, 2); Engine.Reborn(m); Engine.Lifesteal(m);
            });
            X.Script("WW_001t27", new Power { PowerTask = Chain("WW_001t27", true,
                Offer((g, c, s) => PoolOffers(g, c, x => Minion(x) && x.Cost == 8)), Picked((g, c, s, p) => SummonPick(c, p, s)),
                Offer((g, c, s) => PoolOffers(g, c, x => Minion(x) && x.Cost == 8)), Picked((g, c, s, p) => SummonPick(c, p, s))) });

            // Deepholm treasures.
            Play("DEEP_999t1", (g, c, s, t) =>
            {
                var m = M(t);
                if (m != null) { Engine.Enchant(s, m, "DEEP_999t1e"); }
                var enemy = RandomEnemyMinion(c);
                Engine.Damage(s, enemy, 2, true);
            }, Target, MinionTarget, Friendly);
            P("DEEP_999t1e").Enchant = new SabberStoneCore.Enchants.Enchant(Engine.Fx("Attack_N", 2), Engine.Fx("Health_N", 2));
            Watch("DEEP_999t2", On(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                foreach (var x in Engine.Characters(c.Opponent)) Engine.Damage(s, x, 2);
            }));
            X.Script("DEEP_999t3", new Power { PowerTask = ElementalSummonDiscover("DEEP_999t3", false) });
            Play("DEEP_999t4", (g, c, s, t) =>
            {
                foreach (var m in c.HandZone.Concat(c.DeckZone).Concat(c.BoardZone).Where(x => x is Minion && x != s).ToArray())
                    Engine.Enchant(s, m, "DEEP_999t4e");
            });
            P("DEEP_999t4e").Enchant = new SabberStoneCore.Enchants.Enchant(Engine.Fx("Attack_N", 3), Engine.Fx("Health_N", 3));
            Play("DEEP_999t5", (g, c, s, t) =>
            {
                foreach (var m in Engine.Board(c).Where(x => x != s).ToArray())
                {
                    var into = Engine.Pick(g, Engine.Pool(g, x => Minion(x) && x.Cost == m.Card.Cost + 3));
                    if (into != null) Generic.TransformBlock(c, into, m);
                }
                foreach (var p in c.HandZone.Concat(c.DeckZone).Where(x => x is Minion && x != s).ToArray())
                {
                    int cost = p.Card.Cost;
                    var into = Engine.Pick(g, Engine.Pool(g, x => Minion(x) && x.Cost == cost + 3));
                    if (into == null) continue;
                    var changed = Generic.ChangeEntityBlock(c, p, into, false);
                    if (changed != null) { Engine.Enchant(s, changed, "DEEP_999t5e"); Engine.Cost(changed, cost, true); }
                }
            });
            X.Keyword("DEEP_999t5e");

            // Badlands coin printings: same effect as The Coin.
            foreach (var coin in new[] { "WW_COIN1", "WW_COIN2" })
                X.Script(coin, Cards.FromId("GAME_005").Power);
        }

        private static readonly GameTag[] OfferSlots = { (GameTag)39440, (GameTag)39441, (GameTag)39442, (GameTag)39443 };

        /// <summary>Remembers the offered definitions on the source so a continuation can use the unchosen ones.</summary>
        internal static Card[] Remember(IEntity source, Card[] offers)
        {
            for (int i = 0; i < OfferSlots.Length; i++) source[OfferSlots[i]] = i < offers.Length ? offers[i].AssetId : 0;
            return offers;
        }

        internal static Card[] Others(IEntity source, IPlayable pick)
        {
            var result = new System.Collections.Generic.List<Card>();
            bool skipped = false;
            foreach (var slot in OfferSlots)
            {
                int dbf = source[slot];
                if (dbf == 0) continue;
                var card = Cards.FromAssetId(dbf);
                if (!skipped && pick != null && card.Id == pick.Card.Id) { skipped = true; continue; }
                result.Add(card);
            }
            return result.ToArray();
        }

        /// <summary>"Discover an Elemental to summon. Add the others to your hand."</summary>
        private static SabberStoneCore.Tasks.ISimpleTask ElementalSummonDiscover(string key, bool battlecry)
        {
            return Chain(key, battlecry,
                new SabberStoneCore.Tasks.SimpleTasks.DiscoverThenContinueTask((g, c, s, stack) =>
                    Remember(s, PoolOffers(g, c, x => IsA(x, SabberStoneCore.Enums.Race.ELEMENTAL)))),
                new SabberStoneCore.Tasks.SimpleTasks.CustomTask((g, c, s, t, stack) =>
                {
                    var pick = stack.Playables.LastOrDefault();
                    var others = Others(s, pick);
                    if (pick != null) SummonPick(c, pick, s as IPlayable);
                    foreach (var other in others) Engine.Hand(c, other, s as IPlayable);
                }));
        }
    }
}
