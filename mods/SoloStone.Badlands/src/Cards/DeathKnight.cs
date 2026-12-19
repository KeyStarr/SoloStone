using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Triggers;

namespace SoloStone.Badlands
{
    internal static partial class CardScripts
    {
        private static void DeathKnight()
        {
            // Prosthetic Hand: Magnetic to Mechs or Undead (engine MagneticTask accepts Mechs only).
            Play("DEEP_015", (g, c, s, t) =>
            {
                var hand = s as Minion;
                if (hand == null || !Engine.OnBoard(hand)) return;
                var board = c.BoardZone;
                int pos = hand.ZonePosition;
                Minion right = null;
                foreach (var m in board) if (m.ZonePosition == pos + 1) right = m;
                if (right == null || !Engine.Live(right) || !(right.Card.IsRace(Race.MECHANICAL) || right.Card.IsRace(Race.UNDEAD) || right.Card.IsRace(Race.ALL))) return;
                Engine.Enchant(hand, right, "DEEP_015e");
                Engine.Stats(right, hand.AttackDamage, hand.BaseHealth);
                if (hand[GameTag.REBORN] != 0) Engine.Reborn(right);
                c.SetasideZone.Add(hand.Zone.Remove(hand));
            });
            X.Keyword("DEEP_015e");

            // Quartzite Crusher: Freeze any character damaged by your hero.
            X.Script("DEEP_016", new Power { Trigger = new Trigger(TriggerType.DEAL_DAMAGE)
            {
                TriggerSource = TriggerSource.HERO,
                SingleTask = T((g, c, s, t) => { var hit = Engine.EventTarget(g) as ICharacter ?? Ch(t); if (hit != null && hit != c.Hero) Engine.Freeze(hit); })
            } });

            Play("DEEP_017", (g, c, s, t) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var r = Engine.Summon(c, "CS2_101t", s);
                    if (r != null) Engine.Enchant(s, r, "DEEP_017e");
                }
            });
            P("DEEP_017e").DeathrattleTask = T((g, c, s, t) => Engine.Summon(c, "HERO_11bpt", s));

            Play("WW_322", (g, c, s, t) => Excavate.Dig(c, s, ZeroCost));
            Death("WW_324", (g, c, s, t) => { c[Tags.PileOfBones] = c[Tags.PileOfBones] + 1; });
            X.Keyword("WW_324e");
            Play("WW_352", (g, c, s, t) => { Engine.Damage(s, Ch(t), 3, true); Excavate.Dig(c, s); }, Target);
            Play("WW_354", (g, c, s, t) => Engine.Damage(s, Ch(t), Engine.SpellAmount(s, CorpseRules.Available(c)), false), Target, MinionTarget);
            Play("WW_356", (g, c, s, t) => { if (Excavate.Twice(c)) c[Tags.OxNextCard] = g.Turn + 1; });
            X.Keyword("WW_356e");
            X.Script("WW_357", new Power { Trigger = new MultiTrigger(
                On(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => CorpseRules.Gain(c, 5)),
                On(TriggerType.TURN_START, TriggerSource.FRIENDLY, (g, c, s, t) =>
                {
                    if (!CorpseRules.TrySpend(c, 5, s)) return;
                    Engine.Enchant(s, c.Hero, "WW_357e");
                    Engine.Stats(c.Hero, 0, 5);
                })) });
            X.Keyword("WW_357e");
            Discover("WW_358", (g, c, s) => PoolOffers(g, c, x => IsA(x, Race.UNDEAD)), (g, c, s, p) =>
            {
                bool quick = Quickdraw.Played(s);
                var h = Take(c, p);
                if (h != null && quick) { Engine.Enchant(s, h, "WW_358e"); Engine.Cost(h, -2); }
            }, true);
            X.Keyword("WW_358e");
            Play("WW_368", (g, c, s, t) => Engine.Summon(c, "WW_368t", s, 4));
            X.Script("WW_368t", new Power { Trigger = new Trigger(TriggerType.TURN_END) { TriggerSource = TriggerSource.ALL, EitherTurn = true,
                SingleTask = T((g, c, s, t) => { var m = s as Minion; if (m != null && Engine.OnBoard(m)) m.Destroy(); }) } });

            // Reska: costs (1) less for each minion that died this game; Deathrattle steals a random enemy minion.
            var reska = Death("WW_373", (g, c, s, t) =>
            {
                var victim = RandomEnemyMinion(c);
                if (victim != null && !c.BoardZone.IsFull) Engine.Run(new ControlTask(EntityType.TARGET), g, c, s, victim);
            });
            reska.Power.Aura = new SabberStoneCore.Auras.AdaptiveCostEffect(p => History.MinionsDied(p.Game));

            CopyNative("WW_374", "CORE_WW_374");
        }

        /// <summary>Uses an existing engine script for a reprint pair with identical text (Core vs original printing).</summary>
        private static void CopyNative(string id, string engineId)
        {
            var native = Cards.FromId(engineId);
            if (!native.Implemented) throw new InvalidOperationException("Native script missing for " + engineId);
            var card = X.Script(id, native.Power);
            typeof(Card).GetMethod("SetPlayRequirements", Expansion.Any).Invoke(card,
                new object[] { new System.Collections.Generic.Dictionary<PlayReq, int>(native.PlayRequirements) });
        }
    }
}
