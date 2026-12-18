using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Triggers;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private const string ArcaneModifier = "RLK_826e";

        private static void Hunter()
        {
            Play("RLK_804", (g, c, s, t) =>
            {
                int damage = SpellDamageRules.Amount(s, 2);
                Effects.Deal(s, Effects.Character(t), damage);
                if (Effects.Manathirst(s)) Effects.Draw(c, damage);
            }, Target, MinionTarget);

            Discover("RLK_817", false, (c, s) => Effects.DeckOffers(c, p => p is Spell), (g, c, s, choice) =>
            {
                var item = Effects.DeckChoice(c, choice, p => p is Spell);
                if (item == null) return;
                if (Effects.School(item.Card, Effects.Arcane)) Buff(s, item, ArcaneModifier);
                Effects.Draw(c, item);
            });

            Play("RLK_818", (g, c, s, t) =>
                Effects.DealTo(s, Effects.Sample(g, Effects.Characters(c.Opponent), 3), 1, true));
            Play("RLK_819", (g, c, s, t) => Effects.Summon(c, "RLK_819t", s, SpellDamageRules.Amount(s, 1)));
            Printed("RLK_819t");

            Play("RLK_820", (g, c, s, t) =>
            {
                foreach (var item in c.HandZone.Concat(c.DeckZone).Where(p => Effects.School(p.Card, Effects.Arcane)).ToArray())
                    Buff(s, item, ArcaneModifier);
            });
            Power(ArcaneModifier).Enchant = new SabberStoneCore.Enchants.Enchant(
                new SabberStoneCore.Enchants.Effect(GameTag.SPELLPOWER, SabberStoneCore.Enchants.EffectOperator.ADD, 1));

            CopyNative("RLK_821", "ICC_828p");

            Play("RLK_825", (g, c, s, t) =>
            {
                if (t == null) return;
                // The number the card shows is the number it deals.
                Visuals.SubSpell(g, s, Visuals.LightningBolt, new[] { t }, () => Deal(s, t, Displays.ShockDamage(s)));
            }, Optional);

            Play("RLK_826", (g, c, s, t) =>
            {
                foreach (var item in c.HandZone.Where(p => Effects.School(p.Card, Effects.Arcane)).ToArray())
                    Buff(s, item, ArcaneModifier);
            });

            Trigger("RLK_827", TriggerType.ATTACK, TriggerSource.HERO, (g, c, s, t) =>
            {
                var defender = Effects.Event(g, "EventTarget") as Minion ?? t as Minion;
                if (Effects.Live(defender)) Buff(s, defender, "RLK_827e");
            });
            Power("RLK_827").Trigger.FastExecution = true;
            Power("RLK_827e").Enchant = new SabberStoneCore.Enchants.Enchant(Effects.Stat("SetMaxHealth", 1));

            Trigger("RLK_828", TriggerType.AFTER_ATTACK, TriggerSource.HERO, (g, c, s, t) =>
            {
                foreach (var minion in c.BoardZone.Cast<IPlayable>().Concat(c.HandZone).Concat(c.DeckZone).OfType<Minion>().ToArray())
                    Buff(s, minion, "RLK_828e");
            });
            BuffDefinition("RLK_828e", 1, 1);

            Zombees("NX2_013", "NX2_013t");
            Zombees("NX2_013t2", "NX2_013t3");
            Play("NX2_014", (g, c, s, t) => Effects.Draw(c, p => p is Spell && p.Card.Cost == 1));

            Discover("NX2_015", false,
                (c, s) => c.BoardZone.IsFull ? new Card[0] : Effects.DeckOffers(c, p => Effects.Is(p.Card, Race.BEAST)),
                (g, c, s, choice) =>
                {
                    var beast = Effects.DeckChoice(c, choice, p => Effects.Is(p.Card, Race.BEAST)) as Minion;
                    if (beast == null || c.BoardZone.IsFull) return;
                    Generic.SummonBlock(g, (Minion)c.DeckZone.Remove(beast), -1, s);
                    if (Effects.Manathirst(s) && Effects.Live(beast)) Effects.CopyTo(c, s, beast, Zone.PLAY);
                });
        }

        private static void Zombees(string id, string token)
        {
            Printed(token);
            Trigger(id, TriggerType.AFTER_PLAY_MINION, TriggerSource.ALL, (g, c, s, t) =>
            {
                var victim = t as Minion ?? Effects.Event(g, "EventTarget") as Minion;
                if (!Effects.Live(victim) || victim.Controller == c || c.BoardZone.IsFull) return;
                Effects.Run(new SetGameTagTask(GameTag.REVEALED, 1, EntityType.SOURCE), c, s);
                Effects.Run(new MoveToGraveYard(EntityType.SOURCE), c, s);
                var attackers = new System.Collections.Generic.List<Minion>();
                for (int i = 0; i < 4 && !c.BoardZone.IsFull; i++)
                {
                    var created = Effects.Summon(c, token, s);
                    if (created != null) attackers.Add(created);
                }
                foreach (var attacker in attackers)
                    if (Effects.Live(victim) && Effects.Live(attacker)) Effects.ForceAttack(attacker, victim);
            });
            var trigger = Power(id).Trigger;
            trigger.Condition = new SelfCondition(source => !source.Controller.BoardZone.IsFull);
        }
    }
}
