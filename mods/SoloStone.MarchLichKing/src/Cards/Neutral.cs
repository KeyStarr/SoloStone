using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static void Neutral()
        {
            Death("RLK_029", (g, c, s, t) => RandomEnemyDamage(s, 4));
            DeathSummon("RLK_070", "RLK_070t");
            Play("RLK_104", (g, c, s, t) => Effects.DealTo(s, Effects.Board(c).Where(m => m != s).Concat(Effects.Board(c.Opponent)), 2));
            Death("RLK_113", (g, c, s, t) =>
            {
                if (g.CurrentPlayer == c.Opponent) Effects.Deal(s, c.Opponent.Hero, 3);
            });
            Trigger("RLK_117", TriggerType.AFTER_ATTACK, TriggerSource.SELF, (g, c, s, t) =>
            {
                if (Effects.Live(s as Minion)) ((Minion)s).Destroy();
            });
            var embalmer = Play("RLK_119", (g, c, s, t) => Effects.Reborn(t), Optional, MinionTarget, Friendly);
            RequirementArgument(embalmer, UndeadTarget, (int)Race.UNDEAD);
            var flinger = Play("RLK_123", (g, c, s, t) =>
            {
                if (Effects.UndeadDied(c)) Deal(s, t, 2);
            }, Optional);
            Mechanics.TargetOnlyWhen(flinger, (c, s) => Effects.UndeadDied(c));

            Play("RLK_218", (g, c, s, t) =>
            {
                c[Mechanics.ArcanistUntil] = g.Turn + 1;
                Buff(s, c.Hero, "RLK_218e3");
            });
            Printed("RLK_218e3");

            Play("RLK_219", (g, c, s, t) =>
                HealingRules.Heal(s, Effects.Characters(c), Effects.Manathirst(s) ? 6 : 3));

            Trigger("RLK_220", TriggerType.ATTACK, TriggerSource.SELF, (g, c, s, t) => Effects.Deal(s, c.Opponent.Hero, 2));
            Power("RLK_220").Trigger.FastExecution = true;

            Play("RLK_221", (g, c, s, t) =>
            {
                if (!Effects.Manathirst(c, 5)) return;
                int cost = Effects.Manathirst(c, 10) ? 8 : 3;
                RandomSummon(c, s, definition => definition.Cost == cost);
            });
            var astalor = Play("RLK_222", (g, c, s, t) =>
            {
                Effects.Give(c, "RLK_222t1", s);
                if (Effects.Manathirst(s)) Deal(s, t, 2);
            }, Optional);
            Mechanics.TargetOnlyWhen(astalor, (c, card) => Effects.Manathirst(c, card[Effects.ManathirstThreshold]));
            Play("RLK_222t1", (g, c, s, t) =>
            {
                Effects.Give(c, "RLK_222t2", s);
                if (Effects.Manathirst(s)) c.Hero.GainArmor(s, 5);
            });
            Play("RLK_222t2", (g, c, s, t) => Effects.Split(s, Effects.Manathirst(s) ? 14 : 7, c.Opponent));

            Play("RLK_518", (g, c, s, t) =>
            {
                if (!Effects.Manathirst(s)) return;
                Buff(s, s, "RLK_518e");
                ((Minion)s).HasDivineShield = true;
            });
            BuffDefinition("RLK_518e", 2, 2);

            Play("RLK_590", (g, c, s, t) =>
            {
                var spells = Effects.Pool(c, Effects.Spell, s);
                while (!c.HandZone.IsFull && g.State != State.COMPLETE)
                    if (Effects.Give(c, Effects.Pick(g, spells), s) == null) break;
            });
            Adaptive("RLK_590", p => p.Zone == p.Controller.HandZone ? p.Controller.HandZone.Count - 1 : 0);
            Death("RLK_591", (g, c, s, t) => Bonelord.Grant(c, s));
            Printed("RLK_591e", "RLK_591e1", "RLK_591e2");

            CardEffect invincible = (g, c, s, t) =>
            {
                var minion = Effects.Pick(g, Effects.Board(c).Where(m => m != s && Effects.Is(m.Card, Race.UNDEAD)));
                if (minion != null) Buff(s, minion, "RLK_592e");
            };
            Play("RLK_592", invincible);
            Death("RLK_592", invincible);
            Power("RLK_592e").Enchant = new Enchant(Effects.Stat("Attack_N", 5), Effects.Stat("Health_N", 5),
                new Effect(GameTag.TAUNT, EffectOperator.SET, 1));

            Play("RLK_593", (g, c, s, t) =>
            {
                foreach (var minion in c.DeckZone.OfType<Minion>().ToArray()) Mechanics.DoubleStats(s, minion, "RLK_593e");
            });
            Printed("RLK_593e");

            Death("RLK_653", (g, c, s, t) =>
            {
                var ally = Effects.Pick(g, Effects.Board(c));
                if (ally != null) Buff(s, ally, "RLK_653e");
            });
            DeathSummon("RLK_653e", "RLK_653");

            Printed("RLK_677"); // Redirection occurs in the shared spell resolution path.
            Trigger("RLK_824", TriggerType.AFTER_SUMMON, TriggerSource.MINIONS_EXCEPT_SELF, (g, c, s, t) =>
            {
                var minion = t as Minion ?? Effects.Event(g, "EventTarget") as Minion;
                if (Effects.Live(minion) && minion != s && Effects.Is(minion.Card, Race.UNDEAD)) Buff(s, minion, "RLK_824e");
            });
            BuffDefinition("RLK_824e", 1, 0);

            Death("RLK_830", (g, c, s, t) =>
            {
                var minion = Effects.Pick(g, c.DeckZone.OfType<Minion>().Where(p => p.Card.Id != s.Card.Id && Effects.Is(p.Card, Race.UNDEAD)));
                if (minion == null) return;
                Effects.Draw(c, minion);
                Effects.CopyTo(c, s, minion, Zone.PLAY);
            });

            Death("RLK_831", (g, c, s, t) =>
            {
                var minion = Effects.Pick(g, c.Opponent.HandZone.OfType<Minion>());
                if (minion != null) Generic.ChangeEntityBlock(c.Opponent, minion, Cards.FromId("RLK_831"), true);
            });

            DeathSummon("RLK_833", "RLK_833t");
            Discover("RLK_834", true, (c, s) => Effects.Offers(c, Effects.Spell, s), (g, c, s, choice) =>
            {
                var spell = Effects.Receive(c, choice);
                if (spell != null && Effects.UndeadDied(c)) Effects.ChangeCost(spell, -2);
            });

            Play("RLK_867", (g, c, s, t) => Buff(s, t, "RLK_867e"), Optional, Friendly, MinionTarget);
            DeathSummon("RLK_867e", "RLK_018t");
            Play("RLK_900", (g, c, s, t) =>
            {
                var minion = s as Minion;
                if (Effects.Live(minion)) minion.Destroy();
            });

            Death("RLK_914", (g, c, s, t) => Effects.Give(c,
                Effects.Pick(g, Effects.Pool(c, d => Effects.School(d, Effects.Shadow), s)), s));
            var amber = Play("RLK_915", (g, c, s, t) =>
            {
                if (Conditions.HoldsDragon(s)) Deal(s, t, 3);
            }, Optional);
            Mechanics.TargetOnlyWhen(amber, (c, s) => Conditions.AnyHeld(c, s, Conditions.HoldsDragon));

            Trigger("RLK_926", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => Effects.Deal(s, c.Hero, 2));
            Play("RLK_950", (g, c, s, t) =>
            {
                var minion = t as Minion;
                if (!Effects.Live(minion)) return;
                var enemy = minion.Controller;
                var fromDeck = Effects.Pick(g, enemy.DeckZone.OfType<Minion>());
                if (fromDeck == null) return;
                int boardPosition = minion.ZonePosition;
                int deckPosition = fromDeck.ZonePosition;
                enemy.DeckZone.Remove(fromDeck);
                enemy.DeckZone.Add(enemy.BoardZone.Remove(minion), deckPosition);
                Generic.SummonBlock(g, fromDeck, boardPosition, s);
            }, Optional, Enemy, MinionTarget);
            Play("RLK_951", (g, c, s, t) =>
            {
                if (t == null) return;
                if (Effects.Manathirst(s)) Effects.Run(new SilenceTask(EntityType.TARGET), c, s, t);
                Effects.Freeze(Effects.Character(t));
            }, Optional, Enemy, MinionTarget);

            Printed("RLK_952"); // Uses the engine damage hook for every damage source.
            Play("RLK_955", (g, c, s, t) =>
            {
                if (Effects.Manathirst(s)) Buff(s, s, "RLK_955e");
            });
            BuffDefinition("RLK_955e", 2, 2);

            Death("RLK_957", (g, c, s, t) =>
            {
                var target = Effects.Pick(g, Effects.Board(c).Where(m => Effects.Is(m.Card, Race.UNDEAD)));
                if (target != null) Buff(s, target, "RLK_957e");
            });
            BuffDefinition("RLK_957e", 2, 1);

            Printed("RLK_970"); // Modifies the minion in the engine's play sequence.
            BuffDefinition("RLK_970e", 1, 1);
            DeathSummon("RLK_970e", "RLK_970t");

            Death("NX2_032", (g, c, s, t) =>
            {
                int mana = c.RemainingMana;
                if (mana <= 0) return;
                Mechanics.SpendAvailableMana(c, s, mana);
                // The client links the Exarch to RLK_018t (tag 1452); NX2_032t has no card art in the installed bundles.
                Effects.Summon(c, "RLK_018t", s, mana);
            });
            Printed("NX2_032t", "NX2_033", "NX2_033e", "NX2_033e2"); // Dynamic parity lives in the shared cost hook.
            Death("NX2_034", (g, c, s, t) =>
            {
                foreach (string id in Horsemen.Skip(1)) Effects.Shuffle(c, Cards.FromId(id), s, true);
            });
            foreach (string id in Horsemen.Skip(1))
                Death(id, (g, c, s, t) =>
                {
                    var dead = Effects.FriendlyDeaths(c, death => true).Select(death => death.Definition.Materialize().Id);
                    if (Horsemen.All(dead.Contains))
                        Visuals.SubSpell(g, s, Visuals.HorsemenEnd, new[] { c.Opponent.Hero }, () => c.Opponent.Hero.Destroy());
                });

            Printed("NX2_050");
            Play("NX2_051", (g, c, s, t) =>
            {
                if (Effects.Manathirst(s)) Effects.Reborn(s);
            });
        }

        private static readonly string[] Horsemen = { "NX2_034", "NX2_034t", "NX2_034t1", "NX2_034t2" };
    }
}
