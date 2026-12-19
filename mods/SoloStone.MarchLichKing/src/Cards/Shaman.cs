using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Triggers;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static void Shaman()
        {
            Play("RLK_550", (g, c, s, t) =>
            {
                foreach (var minion in Effects.Board(c).Where(m => m != s)) Buff(s, minion, "RLK_550e");
            });
            Death("RLK_550e", (g, c, s, t) =>
            {
                foreach (var minion in Effects.Board(c)) Buff(s, minion, "RLK_550e2");
            });
            BuffDefinition("RLK_550e2", 1, 1);

            Death("RLK_551", (g, c, s, t) => RandomEnemyDamage(s, 3));
            Play("RLK_552", (g, c, s, t) =>
            {
                if (Effects.UndeadDied(c)) Effects.Summon(c, "RLK_909t", s, 2);
            });

            Play("RLK_553", (g, c, s, t) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var card = Effects.Pick(g, c.DeckZone.OfType<Minion>());
                    if (card == null) break;
                    int cost = card.Cost;
                    Effects.Draw(c, card);
                    if (cost >= 5) Effects.Summon(c, "RLK_553t", s);
                }
            });
            Printed("RLK_553t");

            DeathSummon("RLK_554", "RLK_554t");
            Play("RLK_909", (g, c, s, t) => Buff(s, t, "RLK_909e"), Target, MinionTarget);
            DeathSummon("RLK_909e", "RLK_909t", 2);
            Play("RLK_910", (g, c, s, t) =>
            {
                foreach (var minion in Effects.Board(c)) Buff(s, minion, "RLK_910e");
            });
            Death("RLK_910e", (g, c, s, t) => RandomEnemyDamage(s, 3));

            Play("RLK_911", (g, c, s, t) =>
            {
                var copies = c.HandZone.OfType<Minion>().Take(c.BoardZone.FreeSpace)
                    .Select(m => Effects.CopyTo(c, s, m, Zone.PLAY) as Minion).Where(Effects.Live).ToArray();
                foreach (var minion in copies)
                    if (Effects.Live(minion)) Effects.ForceAttack(minion, Effects.EnemyMinion(c));
                foreach (var minion in copies.Where(Effects.Live)) minion.Destroy();
            });
            Printed("RLK_912"); // DeathrattleRules reads the minion's active print when counting repetitions.

            Trigger("RLK_913", TriggerType.AFTER_ATTACK, TriggerSource.SELF, (g, c, s, t) =>
            {
                var victim = (Effects.Event(g, "EventTarget") ?? t) as Minion;
                if (victim != null && (victim.IsDead || victim.ToBeDestroyed)) Effects.Summon(c, victim.Card, s);
            });

            Play("NX2_007", (g, c, s, t) =>
            {
                if (Conditions.ElementalLastTurn(s))
                    Effects.Summon(c, "NX2_007t", s, 3);
            });
            Printed("NX2_007t");

            Discover("NX2_008", false, (c, s) =>
            {
                IPlayable old;
                if (!c.Game.IdEntityDic.TryGetValue(s.CardTarget, out old) || !Effects.Live(old as Minion))
                    return new SabberStoneCore.Model.Card[0];
                return Effects.Offers(c, d => Effects.Minion(d) && d.Cost == old.Card.Cost + 1 && d[(GameTag)2247] == 0, s, false);
            }, (g, c, s, choice) =>
            {
                IPlayable old;
                if (g.IdEntityDic.TryGetValue(s.CardTarget, out old) && Effects.Live(old as Minion))
                    Generic.ChangeEntityBlock(old.Controller, old, choice.Card, true);
            }, Target, MinionTarget);

            Play("NX2_009", (g, c, s, t) =>
            {
                Effects.Freeze(Effects.Character(t));
                Effects.CopyTo(c, s, t, Zone.HAND);
            }, Target, MinionTarget);
        }
    }
}
