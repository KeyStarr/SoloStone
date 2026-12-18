using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static void Paladin()
        {
            Play("RLK_527", (g, c, s, t) => Mechanics.WatchDragons(c, s));
            Printed("RLK_527e2");
            Play("RLK_916", (g, c, s, t) =>
            {
                if (Conditions.HoldsDragon(s)) Buff(s, s, "RLK_916e");
            });
            BuffDefinition("RLK_916e", 1, 1);

            Play("RLK_917", Decision("RLK_917", false,
                Offer((c, s) => Effects.Offers(c, d => Effects.Is(d, Race.DRAGON), s)),
                Chosen(IntoHand),
                Effects.Task((g, c, s, t) =>
                {
                    if (Effects.Manathirst(s)) Effects.Summon(c, "RLK_917t", s);
                })));
            Printed("RLK_917t");

            Play("RLK_918", (g, c, s, t) =>
            {
                Buff(s, t, "RLK_918e");
                Buff(s, c.Hero, "RLK_918e2");
            }, Target, MinionTarget, Friendly);
            BuffDefinition("RLK_918e", 3, 0);
            Mechanics.TemporaryAttack(Power("RLK_918e2"), 2);

            Play("RLK_919", (g, c, s, t) => Mechanics.SendToFuture(s));
            Printed("RLK_919e");

            Play("RLK_921", (g, c, s, t) => Effects.Deal(s, c.Hero, 2));
            Play("RLK_922", (g, c, s, t) =>
            {
                Buff(s, t, "RLK_922e");
                var minion = t as Minion;
                if (minion != null) minion.HasDivineShield = true;
                Effects.Deal(s, c.Hero, 3, true);
            }, Target, MinionTarget);
            BuffDefinition("RLK_922e", 3, 3);

            Play("RLK_923", (g, c, s, t) =>
            {
                Buff(s, c.Hero, "RLK_923e1");
                if (Effects.Manathirst(s)) Buff(s, c.Hero, "RLK_923e3");
            });
            Mechanics.TemporaryAttack(Power("RLK_923e1"), 3);
            Power("RLK_923e3").Enchant = new Enchant(new Effect(GameTag.LIFESTEAL, EffectOperator.SET, 1)) { IsOneTurnEffect = true };

            Trigger("RLK_924", TriggerType.AFTER_SUMMON, TriggerSource.MINIONS, (g, c, s, t) =>
            {
                var minion = t as Minion ?? Effects.Event(g, "EventTarget") as Minion;
                var liadrin = s as Minion;
                if (minion == null || !Effects.Live(liadrin) || minion == liadrin ||
                    minion.AttackDamage >= liadrin.AttackDamage) return;
                Buff(s, minion, "RLK_924e");
                minion.HasDivineShield = true;
                Effects.Rush(minion);
            });
            Printed("RLK_924e");

            Play("RLK_927", (g, c, s, t) => Mechanics.GrantPaladinHealth(c, s));
            Printed("RLK_927e");

            Play("NX2_021", (g, c, s, t) =>
            {
                if (Effects.Manathirst(s)) Effects.Heal(s, c.Hero, 5);
                else Effects.Deal(s, c.Hero, 5);
            });
            // Goldwing is registered natively and enters the expansion pool by its original ID.
            Play("NX2_023", (g, c, s, t) =>
            {
                if (!Conditions.NoNeutralInDeck(s)) return;
                var races = new[] { Race.UNDEAD, Race.MURLOC, Race.DEMON, Race.MECHANICAL, Race.ELEMENTAL,
                    Race.BEAST, Race.TOTEM, Race.PIRATE, Race.DRAGON, Race.QUILBOAR, Race.NAGA, Race.DRAENEI };
                var candidates = c.DeckZone.OfType<Minion>().ToList();
                var order = Effects.Sample(g, races.Where(r => candidates.Any(p => Effects.Is(p.Card, r))), races.Length);
                foreach (var race in order)
                {
                    var minion = Effects.Pick(g, candidates.Where(p => Effects.Is(p.Card, race)));
                    if (minion == null) continue;
                    candidates.Remove(minion);
                    Effects.Draw(c, minion);
                }
            });
        }
    }
}
