using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static void Priest()
        {
            Play("RLK_812", (g, c, s, t) =>
                Effects.Resurrect(c, Effects.Pick(g, Effects.FriendlyDeaths(c, d => d.Definition.Materialize().Cost <= 3)), s));
            Death("RLK_813", (g, c, s, t) =>
                Effects.Resurrect(c, Effects.Pick(g, Effects.FriendlyDeaths(c, d => Effects.Is(d.Definition.Materialize(), Race.UNDEAD))), s));
            Play("RLK_814", (g, c, s, t) =>
            {
                if (Conditions.HoldsShadow(s)) Buff(s, s, "RLK_814e");
            });
            BuffDefinition("RLK_814e", 1, 1);

            Play("RLK_815", (g, c, s, t) => Effects.DealTo(s, Effects.Characters(c.Opponent), Effects.UndeadDied(c) ? 4 : 2, true));
            Play("RLK_816", (g, c, s, t) => Effects.Give(c, "RLK_816t3", s));
            Play("RLK_816t3", Decision("RLK_816t3", false,
                Effects.Task((g, c, s, t) =>
                {
                    if (s[Mechanics.VisionFromHand] == 0) return;
                    s[Mechanics.VisionFromHand] = 0;
                    Effects.Give(c, s.Card, s);
                }),
                Offer((c, s) => Effects.Offers(c, d => Effects.School(d, Effects.Shadow), s)),
                Chosen(IntoHand)));

            Death("RLK_822", (g, c, s, t) =>
            {
                var haunted = Effects.Pick(g, c.HandZone.Cast<IPlayable>());
                if (haunted == null) return;
                Buff(s, haunted, "RLK_822e2");
                Mechanics.ShowHaunt(haunted);
            });
            Printed("RLK_822e2", "RLK_822t");

            Play("RLK_823", (g, c, s, t) => Buff(s, c.Hero, "RLK_823e"));
            Printed("RLK_823e");

            Play("RLK_829", (g, c, s, t) => Effects.Draw(c, 2));
            Adaptive("RLK_829", p => Effects.UndeadDied(p.Controller) ? 3 : 0);

            Play("RLK_832", (g, c, s, t) =>
            {
                var deaths = Effects.FriendlyDeaths(c, d => Effects.Is(d.Definition.Materialize(), Race.UNDEAD), true);
                foreach (var death in Effects.Sample(g, deaths, c.BoardZone.FreeSpace)) Effects.Resurrect(c, death, s);
            });

            Death("RLK_845", (g, c, s, t) =>
                Effects.CopyTo(c, s, Effects.Pick(g, c.Opponent.DeckZone.Cast<IPlayable>()), Zone.HAND));

            Play("NX2_018", Decision("NX2_018", true, DredgeRules.Choose(),
                Chosen((g, c, s, choice) =>
                {
                    if (Effects.Is(choice.Card, Race.UNDEAD)) Effects.Deal(s, c.Opponent.Hero, 5);
                }), DredgeRules.PutOnTop()));
            Play("NX2_019", (g, c, s, t) =>
            {
                var victim = t as Minion;
                if (!Effects.Live(victim)) return;
                Deal(s, t, 2);
                if (victim.ToBeDestroyed) Effects.Deal(s, c.Opponent.Hero, 3, true);
            }, Target, MinionTarget);
            Play("NX2_020", (g, c, s, t) =>
            {
                var victim = t as Minion;
                if (!Effects.Live(victim)) return;
                int health = victim.Health;
                victim.Destroy();
                // The play effect devours every power target of its block (it hides the actor it was played on). Healing in the same
                // block adds the healed characters as targets, and the hero's portrait went the same way: the heal gets its own block.
                Visuals.Block(g, s, () => HealingRules.Heal(s, Effects.Characters(c), health));
            }, Target, MinionTarget);
        }
    }
}
