using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static int DamagedCharacters(Controller owner)
        {
            return Effects.Characters(owner).Count(target => target.Damage > 0);
        }

        private static void Warrior()
        {
            Play("RLK_600", (g, c, s, t) =>
            {
                Effects.Run(new WeaponTask("RLK_600t"), c, s);
                var minion = Effects.Pick(g, c.HandZone.OfType<Minion>());
                if (minion != null) Buff(s, minion, "RLK_600e");
            });
            Printed("RLK_600t");
            BuffDefinition("RLK_600e", 4, 2);

            Play("RLK_601", (g, c, s, t) =>
            {
                var drawn = Effects.Draw(c, item => item is Minion && item.Card[GameTag.TAUNT] != 0) as Minion;
                if (drawn != null && drawn.Zone == c.HandZone && Effects.Manathirst(s))
                    Mechanics.DoubleStats(s, drawn, "RLK_601e");
            });
            Printed("RLK_601e");
            Printed("RLK_602");

            Play("RLK_603", (g, c, s, t) => Effects.Draw(c, 2));
            Adaptive("RLK_603", p => DamagedCharacters(p.Controller));

            RegisterPhoenix("RLK_604", "RLK_604t");
            RegisterPhoenix("RLK_604a", "RLK_604t2");
            Printed("RLK_604b", "RLK_604t", "RLK_604t2");

            Play("RLK_605", (g, c, s, t) =>
            {
                int count = 1 + DamagedCharacters(c);
                for (int i = 0; i < count; i++) Buff(s, t, "RLK_605e");
            }, Target, MinionTarget);
            BuffDefinition("RLK_605e", 1, 1);

            Trigger("RLK_607", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                var spell = Effects.Pick(g, c.Opponent.HandZone.OfType<Spell>());
                if (spell != null) SabberStoneCore.Actions.Generic.DiscardBlock(c.Opponent, spell);
            });

            Play("RLK_608", (g, c, s, t) =>
            {
                var last = g.HistoryFacts.Query.Plays().LastOrDefault(f => f.ControllerId == c.Opponent.Id &&
                    f.CardType == CardType.SPELL && f.DefinitionKnown);
                if (last != null) Effects.Cast(c, last.Definition.Materialize(), s);
            });

            Printed("RLK_609"); // The Fire spell reaction is attached to cast completion.
            Play("RLK_960", (g, c, s, t) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var minion = Effects.Summon(c, "RLK_960t", s);
                    if (minion != null && Effects.Manathirst(s)) Buff(s, minion, "RLK_960e");
                }
            });
            Printed("RLK_960t");
            BuffDefinition("RLK_960e", 1, 2);

            Play("NX2_027", (g, c, s, t) =>
            {
                if (Conditions.FiveArmor(s)) Effects.CopyTo(c, s, s, Zone.PLAY);
            });
            Trigger("NX2_028", TriggerType.AFTER_ATTACK, TriggerSource.HERO, (g, c, s, t) =>
            {
                c.Hero.GainArmor(s, 4);
                Effects.Draw(c);
            });
            Discover("NX2_029", false, Training.Offers, Training.Taken);
            Training.Register();
            Printed("NX2_029e");
        }

        private static void RegisterPhoenix(string minionId, string eggId)
        {
            Death(minionId, (g, c, s, t) => Effects.Summon(c, eggId, s, egg =>
            {
                egg[GameTag.DORMANT] = 1;
            }));
        }
    }
}
