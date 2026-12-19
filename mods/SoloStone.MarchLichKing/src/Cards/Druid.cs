using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static void Druid()
        {
            DeathSummon("RLK_650", "RLK_650t");
            DeathSummon("RLK_650t", "RLK_650t2");
            Printed("RLK_651"); // Live Armor is read by the effective-cost hook.
            Play("RLK_652", (g, c, s, t) =>
            {
                foreach (var death in Effects.Sample(g, Effects.FriendlyDeaths(c, d => d.Definition.Materialize().Cost <= 2), c.BoardZone.FreeSpace))
                    Effects.Resurrect(c, death, s);
            });

            Printed("RLK_654");
            Play("RLK_654a", (g, c, s, t) => c.Hero.GainArmor(s, 12));
            PlaySummon("RLK_654b", "RLK_654t", 2);
            Mechanics.DeclareChooseOne(expansion.Edit("RLK_654"), "RLK_654a", "RLK_654b");

            Play("RLK_655", (g, c, s, t) =>
            {
                var undead = Effects.Board(c).Where(m => Effects.Is(m.Card, Race.UNDEAD)).ToArray();
                if (undead.Length == 0) return;
                var victim = t as Minion;
                if (victim == null) return;
                // A steal takes at most what the victim still has; its -Health lowers the maximum, so nothing deals damage and the
                // engine has to be told when the Health is gone.
                foreach (var minion in undead)
                {
                    bool attack = victim.AttackDamage > 0, health = victim.Health > 0;
                    if (!attack && !health) break;
                    string part = attack && health ? "" : attack ? "a" : "b";
                    Buff(s, victim, "RLK_655e" + part);
                    Buff(s, minion, "RLK_655e2" + part);
                }
                if (victim.Health <= 0) victim.Destroy();
            }, Target, MinionTarget);
            BuffDefinition("RLK_655e2", 1, 1);
            BuffDefinition("RLK_655e2a", 1, 0);
            BuffDefinition("RLK_655e2b", 0, 1);
            BuffDefinition("RLK_655e", -1, -1);
            BuffDefinition("RLK_655ea", -1, 0);
            BuffDefinition("RLK_655eb", 0, -1);

            Play("RLK_656", (g, c, s, t) =>
            {
                c.Hero.GainArmor(s, 4);
                Buff(s, c.Hero, "RLK_656e");
            });
            Trigger("RLK_656e", TriggerType.TURN_START, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                c.Hero.GainArmor(s, 4);
                var actor = s as Enchantment;
                if (actor != null) actor.Remove();
                else Mechanics.RemoveOne(c.Hero, "RLK_656e");
            });

            Play("RLK_657", (g, c, s, t) => c.Hero.GainArmor(s, 6));
            Death("RLK_657", (g, c, s, t) => c.Hero.GainArmor(s, 6));

            var nadox = Play("RLK_658", (g, c, s, t) =>
            {
                var undead = t as Minion;
                if (!Effects.Live(undead)) return;
                int attack = undead.AttackDamage;
                undead.Destroy();
                foreach (var minion in Effects.Board(c).Where(m => m != undead)) Effects.Stats(minion, attack, 0);
            }, Optional, Friendly, MinionTarget);
            RequirementArgument(nadox, UndeadTarget, (int)Race.UNDEAD);
            Play("RLK_659", (g, c, s, t) =>
            {
                c.Hero.GainArmor(s, 5);
                Mechanics.GrantArmorMinions(c, s);
            });

            Printed("RLK_659e", "RLK_659e2");
            Play("RLK_956", (g, c, s, t) =>
            {
                if (Effects.UndeadDied(c)) Effects.Summon(c, "RLK_956t", s);
            });
            Printed("RLK_956t");

            Play("NX2_010", (g, c, s, t) =>
            {
                if (!Effects.Manathirst(s)) return;
                Buff(s, s, "NX2_010e");
                var minion = s as Minion;
                if (minion != null)
                {
                    minion[GameTag.CHARGE] = 1;
                    if (minion.NumAttacksThisTurn == 0) minion.IsExhausted = false;
                }
            });
            BuffDefinition("NX2_010e", 4, 4);
            Play("NX2_011", (g, c, s, t) => Effects.Draw(c, 3));
            Play("NX2_011t", (g, c, s, t) => Effects.Draw(c, 3));
            Play("NX2_012", (g, c, s, t) =>
            {
                Buff(s, c.Hero, "NX2_012e");
                Deal(s, t, c.Hero.AttackDamage);
            }, Target, MinionTarget);
            Mechanics.TemporaryAttack(Power("NX2_012e"), 2);
        }
    }
}
