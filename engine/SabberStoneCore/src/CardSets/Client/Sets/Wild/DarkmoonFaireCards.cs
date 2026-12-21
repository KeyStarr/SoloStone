using System;
using SabberStoneCore.Actions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    internal static class DarkmoonFaireCards
    {
        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbf, string id, ISimpleTask task = null, string upgrade = null)
            {
                register(dbf, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    if (task != null || card.ChooseOne) card.Power = new Power { PowerTask = task };
                    if (upgrade != null) CorruptRules.Declare(card, upgrade);
                });
            }

            Register(61462, "DMF_061", upgrade: "DMF_061t");
            Register(61463, "DMF_061a", new DrawTask());
            Register(61464, "DMF_061b", new SummonTask("DMF_061t2"));
            Register(61466, "DMF_061t", ComplexTask.Create(new SummonTask("DMF_061t2"), new DrawTask()));
            Register(61465, "DMF_061t2");
            Register(61271, "DMF_248", upgrade: "DMF_248t");
            Register(61272, "DMF_248t");

            ISimpleTask Disaster(int count) => ComplexTask.Create(
                new RandomTask(count, EntityType.OP_MINIONS), new DestroyTask(EntityType.STACK));
            Register(61254, "DMF_117", Disaster(1), "DMF_117t");
            Register(61666, "DMF_117t", Disaster(2), "DMF_117t2");
            Register(61667, "DMF_117t2", Disaster(3));
        }
    }
}
