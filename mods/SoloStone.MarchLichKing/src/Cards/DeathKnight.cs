using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Triggers;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static void DeathKnight()
        {
            Trigger("RLK_012", TriggerType.AFTER_ATTACK, TriggerSource.HERO, (g, c, s, t) =>
            {
                var victim = Effects.Event(g, "EventTarget") as Minion ?? t as Minion;
                if (victim != null && (victim.IsDead || victim.ToBeDestroyed)) CorpseRules.Gain(c, 2);
            });

            Play("RLK_035", (g, c, s, t) =>
            {
                while (g.State != State.COMPLETE)
                {
                    var victims = Effects.Board(c).Concat(Effects.Board(c.Opponent)).ToArray();
                    if (victims.Length == 0 || !CorpseRules.TrySpend(c, 1, s)) return;
                    Effects.DealTo(s, victims, 1, true);
                    g.DeathProcessingAndAuraUpdate();
                }
            });

            Play("RLK_051", (g, c, s, t) =>
            {
                Buff(s, c.Hero, "RLK_051e");
                if (CorpseRules.TrySpend(c, 3, s))
                {
                    Buff(s, c.Hero, "RLK_051e");
                    Effects.Draw(c);
                }
            });
            BuffDefinition("RLK_051e", 0, 5);

            // The rune names the pool, whatever class the player is.
            Discover("RLK_116", true, (c, s) => Effects.UndeadDied(c)
                ? Effects.Offers(c, d => d.Class == CardClass.DEATHKNIGHT && d[GameTag.COST_UNHOLY] > 0, s, false)
                : new SabberStoneCore.Model.Card[0], IntoHand);

            Play("RLK_120", (g, c, s, t) =>
            {
                var food = Effects.Pick(g, c.DeckZone.OfType<Minion>());
                if (food == null) return;
                Effects.RemoveFromDeck(food);
                CorpseRules.Gain(c, 4);
            });

            Trigger("RLK_121", TriggerType.DEATH, TriggerSource.MINIONS, (g, c, s, t) =>
            {
                var victim = Effects.Event(g, "EventSource") ?? t;
                if (victim != null && victim != s && Effects.Is(victim.Card, Race.UNDEAD)) Effects.Draw(c);
            });

            Play("RLK_225", (g, c, s, t) =>
            {
                foreach (var enemy in Effects.Board(c.Opponent)) Buff(s, enemy, "RLK_225e");
            });
            Death("RLK_225e", (g, c, s, t) => Effects.Summon(c.Opponent, "RLK_118t3", s));
            Printed("RLK_118t3");

            Play("RLK_506", (g, c, s, t) =>
            {
                const int maximum = 6;
                int amount = System.Math.Min(maximum, c.BoardZone.FreeSpace);
                for (int i = 0; i < amount && CorpseRules.TrySpend(c, 1, s); i++) Effects.Summon(c, "RLK_061t", s);
            });
            Printed("RLK_061t");

            Play("RLK_706", (g, c, s, t) => Buff(s, c.Hero, "RLK_706e3"));
            Trigger("RLK_706e3", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) =>
                Effects.Deal(s, c.Opponent.Hero, 3));

            Play("RLK_741", (g, c, s, t) =>
            {
                var enemies = Effects.Board(c.Opponent);
                foreach (var minion in Effects.Board(c).Where(m => m != s).Concat(enemies)) minion.Destroy();
                CorpseRules.Gain(c, enemies.Length);
            });

            Play("NX2_035", (g, c, s, t) =>
            {
                if (Mechanics.SpellsWhileHeld(s) < 3) return;
                foreach (var minion in Effects.Sample(g, Effects.Board(c.Opponent), 3)) Effects.Freeze(minion);
            });

            Power("NX2_036").LocationActivation = new LocationActivation
            {
                Target = LocationTargetKind.Minion,
                TargetCondition = (c, t) => t.Controller == c,
                Task = Effects.Task((g, c, s, t) =>
                {
                    var victim = t as Minion;
                    if (!Effects.Live(victim)) return;
                    int position = victim.ZonePosition;
                    victim.Destroy();
                    g.DeathProcessingAndAuraUpdate();
                    Effects.Summon(c, SabberStoneCore.Model.Cards.FromId("RLK_057t"), s, position: position);
                })
            };
            Printed("RLK_057t");
            // NX2_037 and both wings are already covered by the engine's Colossal module.
        }
    }
}
