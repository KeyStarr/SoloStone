using System;
using System.Linq;
using System.Runtime.CompilerServices;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// GIFT_ Wild cards: the 10th-anniversary "Gift" cycle (Harth Stonebrew and one Gift spell per class).
    /// They are scripted here as Wild effect modules so they never enter the Standard corpus.
    ///
    /// The eleven Gift spells (GIFT_02..GIFT_12) are each "Discover a Temporary &lt;A&gt;, &lt;B&gt;, or &lt;C&gt;": a fixed three-card
    /// choice whose selected card is delivered to hand and given the Temporary keyword (discarded at end of turn through the
    /// shared <see cref="TemporaryRules"/> helper). GIFT_99e ("Gift Receipt") is the set's helper enchantment definition and is
    /// registered for closure; the Temporary status itself is carried by the shared helper enchantment, not by GIFT_99e.
    ///
    /// GIFT_01 (Harth Stonebrew) is implemented closest-correct. Retail gives one of thirteen curated eight-card iconic hands
    /// chosen at random, but several of those hands require cards this engine has no definition for (King Togwaggle,
    /// Galakrond, Prince Keleseth and others), so the exact retail hands cannot be reproduced from this card database. This
    /// module replaces the player's hand with a representative iconic hand of eight implemented cards instead, once per game.
    /// </summary>
    internal static class GiftCards
    {
        internal static readonly string[] CollectibleIds =
        {
            "GIFT_01", "GIFT_02", "GIFT_03", "GIFT_04", "GIFT_05", "GIFT_06",
            "GIFT_07", "GIFT_08", "GIFT_09", "GIFT_10", "GIFT_11", "GIFT_12"
        };

        // A representative "iconic hand from Hearthstone's past": eight classic staple spells spread across the classes.
        // (The exact retail hands cannot be rebuilt: some of their cards are absent from this engine's card database.)
        private static readonly string[] IconicHand =
        {
            "CS2_029", // Fireball
            "CS2_032", // Flamestrike
            "EX1_169", // Innervate
            "CS2_013", // Wild Growth
            "CS2_012", // Swipe
            "EX1_407", // Brawl
            "CS2_046", // Bloodlust
            "EX1_259"  // Lightning Storm
        };

        // "Once per game": each controller may resolve Harth's Battlecry only once per game.
        private static readonly ConditionalWeakTable<Controller, object> HarthUsed =
            new ConditionalWeakTable<Controller, object>();

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // Set helper enchantment: "Destroy this at the end of your turn." Unused by the scripted spells below (the
            // Temporary keyword is applied through TemporaryRules), but registered so its definition is complete.
            Register(111432, "GIFT_99e");

            // Harth Stonebrew: Battlecry: Replace your hand with an iconic one from Hearthstone's past. (Once per game)
            Register(103654, "GIFT_01", card => card.Power = new Power { PowerTask = new CustomTask(HarthStonebrew) });

            // The eleven class Gift spells: Discover a Temporary A, B, or C.
            GiftSpell(register, 103655, "GIFT_02", "wild/GIFT_02/v1", "CS2_024", "CS2_023", "CS2_029"); // Mage
            GiftSpell(register, 103656, "GIFT_03", "wild/GIFT_03/v1", "BRM_013", "EX1_617", "EX1_537"); // Hunter
            GiftSpell(register, 103657, "GIFT_04", "wild/GIFT_04/v1", "RLK_057", "RLK_015", "RLK_024"); // Death Knight
            GiftSpell(register, 103658, "GIFT_05", "wild/GIFT_05/v1", "EX1_619", "CS2_093", "CS2_092"); // Paladin
            GiftSpell(register, 103659, "GIFT_06", "wild/GIFT_06/v1", "EX1_259", "EX1_246", "CS2_046"); // Shaman
            GiftSpell(register, 103660, "GIFT_07", "wild/GIFT_07/v1", "CS2_108", "EX1_606", "EX1_407"); // Warrior
            GiftSpell(register, 103661, "GIFT_08", "wild/GIFT_08/v1", "SW_040", "BT_035", "BT_235");   // Demon Hunter
            GiftSpell(register, 103662, "GIFT_09", "wild/GIFT_09/v1", "CS2_072", "CS2_074", "EX1_129"); // Rogue
            GiftSpell(register, 103663, "GIFT_10", "wild/GIFT_10/v1", "OG_047", "CS2_013", "CS2_012");  // Druid
            GiftSpell(register, 103664, "GIFT_11", "wild/GIFT_11/v1", "EX1_302", "EX1_309", "EX1_312"); // Warlock
            GiftSpell(register, 103665, "GIFT_12", "wild/GIFT_12/v1", "CS2_004", "CS2_234", "CS1_113"); // Priest
        }

        private static void GiftSpell(Action<int, string, Action<Card>> register, int dbfId, string id, string recipe,
            string first, string second, string third)
        {
            register(dbfId, id, card =>
            {
                card.Implemented = true;
                card.ExcludeFromLegacyRandomPools = true;
                card.Power = new Power
                {
                    PowerTask = StateTaskList.Suspendable(recipe,
                        new DiscoverThenContinueTask(first, second, third),
                        new CustomTask(DeliverTemporary))
                };
            });
        }

        // The chosen offer is a fresh entity parked in the set-aside zone by the fixed choice. Move it to hand and make
        // it Temporary so it is discarded at the controller's end of turn, matching the card text.
        private static void DeliverTemporary(Game game, Controller controller, IEntity source, IPlayable target,
            TaskStack stack)
        {
            var chosen = stack?.Playables?.LastOrDefault();
            if (chosen == null) return;
            Generic.RemoveFromZone(controller, chosen);
            TemporaryRules.Make(chosen);
            Generic.AddHandPhase.Invoke(controller, chosen);
        }

        private static void HarthStonebrew(Game game, Controller controller, IEntity source, IPlayable target,
            TaskStack stack)
        {
            if (HarthUsed.TryGetValue(controller, out _)) return;
            HarthUsed.Add(controller, new object());

            // Replace the current hand: the old cards leave the hand (set aside, as with other hand-replacement effects).
            foreach (var card in controller.HandZone.ToArray())
            {
                controller.HandZone.Remove(card);
                controller.SetasideZone.Add(card);
            }

            // Give the iconic hand instead.
            foreach (string cardId in IconicHand)
            {
                var playable = Entity.FromCard(controller, Cards.FromId(cardId));
                playable[GameTag.DISPLAYED_CREATOR] = source.Id;
                Generic.AddHandPhase.Invoke(controller, playable);
            }
        }
    }
}
