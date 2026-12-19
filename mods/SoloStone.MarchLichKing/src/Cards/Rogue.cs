using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Triggers;

namespace SoloStone.MarchLichKing
{
    internal static partial class Scripts
    {
        private static void Rogue()
        {
            Play("RLK_216", (g, c, s, t) =>
            {
                foreach (var card in c.DeckZone.Where(p => p.Card[GameTag.DEATHRATTLE] != 0 || p.Power != null && p.Power.DeathrattleTask != null).ToArray())
                {
                    Buff(s, card, "RLK_216e");
                    Effects.ChangeCost(card, -1);
                }
            });
            Printed("RLK_216e");
            Death("RLK_217", (g, c, s, t) =>
            {
                var victim = Effects.Pick(g, c.DeckZone.OfType<Minion>().Where(m => m.Card.Id != s.Card.Id &&
                    (m.HasDeathrattle || m.Power != null && m.Power.DeathrattleTask != null)));
                Effects.CopyTo(c, s, victim, Zone.HAND, copy =>
                {
                    Buff(s, copy, "RLK_217e");
                    Buff(s, copy, "RLK_217e2");
                    Effects.SetStats(copy, 4, 4);
                    Effects.ChangeCost(copy, -4);
                });
            });
            Printed("RLK_217e", "RLK_217e2");

            var infiltrator = Play("RLK_529", (g, c, s, t) =>
            {
                if (Effects.UndeadDied(c)) Deal(s, t, 1);
            }, Optional, MinionTarget);
            Mechanics.TargetOnlyWhen(infiltrator, (c, s) => Effects.UndeadDied(c));

            Printed("RLK_567", "RLK_567e", "RLK_567e2"); // Hand transformation listens to successful casts.
            Play("RLK_568", (g, c, s, t) => GiveConcoction(c, s));
            Play("RLK_569", Decision("RLK_569", false,
                Offer(ConcoctionOffers), Chosen(IntoHand), Offer(ConcoctionOffers), Chosen(IntoHand)));
            Play("RLK_570", (g, c, s, t) => Buff(s, c.Hero, "RLK_570e4"));
            Printed("RLK_570e4");

            Trigger("RLK_571", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => GiveConcoction(c, s));
            Trigger("RLK_572", TriggerType.DEATH, TriggerSource.ALL_MINIONS_EXCEPT_SELF, (g, c, s, t) => GiveConcoction(c, s));

            Play("RLK_573", (g, c, s, t) => Deal(s, t, 1), Target);
            Combo("RLK_573", (g, c, s, t) =>
            {
                Deal(s, t, 1);
                Effects.Draw(c);
            });

            Play("NX2_004", (g, c, s, t) =>
            {
                Deal(s, t, Conditions.OtherClassThisTurn(s) ? 4 : 1);
            }, Target, MinionTarget);

            StitchedCreation("NX2_005");
            StitchedCreation("NX2_005t");
            BuffDefinition("NX2_005e", 2, 2);
            BuffDefinition("NX2_005e2", 4, 4);

            Trigger("NX2_006", TriggerType.AFTER_ATTACK, TriggerSource.HERO, (g, c, s, t) => Effects.Summon(c, "NX2_006t", s));
            Printed("NX2_006t");
            RegisterConcoctions();
        }

        private static void StitchedCreation(string id)
        {
            Play(id, (g, c, s, t) =>
            {
                if (Effects.Manathirst(s)) Buff(s, s, "NX2_005e2");
            });
            Combo(id, (g, c, s, t) =>
            {
                Buff(s, s, "NX2_005e");
                if (Effects.Manathirst(s)) Buff(s, s, "NX2_005e2");
            });
        }

        private static readonly string[] Ingredients = { "RLK_570t1", "RLK_570t2", "RLK_570t3", "RLK_570t4", "RLK_570t5" };
        private static readonly string[,] Mixtures =
        {
            { "RLK_570t1t4", "RLK_570t1t2", "RLK_570t1t3", "RLK_570t1t1", "RLK_570tt1" },
            { null, "RLK_570t2t2", "RLK_570t2t1", "RLK_570t4t1", "RLK_570tt4" },
            { null, null, "RLK_570t3t", "RLK_570t4t2", "RLK_570tt2" },
            { null, null, null, "RLK_570t4t3", "RLK_570tt3" },
            { null, null, null, null, "RLK_570tt5" }
        };

        internal static int Ingredient(string id) { return System.Array.IndexOf(Ingredients, id); }
        internal static string Mixture(int a, int b) { return Mixtures[System.Math.Min(a, b), System.Math.Max(a, b)]; }
        internal static bool IsPotion(Card card) { return Ingredient(card.Id) >= 0 || Mixtures.Cast<string>().Contains(card.Id); }

        private static Card[] ConcoctionOffers(Controller owner, IPlayable source)
        {
            return Effects.Sample(owner.Game, Ingredients.Select(Cards.FromId), 3);
        }

        internal static void GiveConcoction(Controller owner, IPlayable source)
        {
            Effects.Give(owner, Effects.Pick(owner.Game, Ingredients.Select(Cards.FromId)), source);
        }

        private static void RegisterConcoctions()
        {
            for (int i = 0; i < Ingredients.Length; i++)
            {
                RegisterPotion(Ingredients[i], i, -1);
                for (int j = i; j < Ingredients.Length; j++)
                {
                    // The damage component resolves before an untargeted component if both are present.
                    int first = i == 2 || j != 2 ? i : j;
                    int second = first == i ? j : i;
                    RegisterPotion(Mixtures[i, j], first, second);
                }
            }
        }

        private static void RegisterPotion(string id, int first, int second)
        {
            Play(id, (g, c, s, t) =>
            {
                PotionEffect(c, s, t, first);
                if (second >= 0) PotionEffect(c, s, t, second);
            }, first == 2 || second == 2 ? new[] { Target } : new PlayReq[0]);
        }

        private static void PotionEffect(Controller owner, IPlayable source, IPlayable target, int recipe)
        {
            switch (recipe)
            {
                case 0:
                    RandomSummon(owner, source, d => d.Cost == 3);
                    break;
                case 1:
                    var victim = Effects.EnemyMinion(owner);
                    if (victim != null) victim.Destroy();
                    break;
                case 2:
                    Deal(source, target, 3);
                    break;
                case 3:
                    var other = Effects.Pick(owner.Game, Effects.Pool(owner, d => Mechanics.IsOtherClass(d, owner), source));
                    Effects.ChangeCost(Effects.Give(owner, other, source), -3);
                    break;
                case 4:
                    Effects.Draw(owner, 2);
                    break;
            }
        }
    }
}
