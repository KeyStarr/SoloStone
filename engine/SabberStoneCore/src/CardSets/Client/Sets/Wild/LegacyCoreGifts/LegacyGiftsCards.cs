using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// 10th Anniversary Gifts (GIFT_01 through GIFT_12, 12 collectible cards in set 1635).
    /// Adapted from OpenHS-Server (commit 0907834, CoreRotationsCardsGenHs.cs, AGPL-3.0).
    /// </summary>
    internal static class LegacyGiftsCards
    {
        // Internal controller tag marking that Harth Stonebrew's once-per-game Battlecry already fired.
        internal const GameTag HarthUsedTag = Generic.OncePerGameHandSwapTag;

        internal static readonly (CardClass HeroClass, string Key, string[] CardIds)[] HarthHands =
        {
            (CardClass.DEATHKNIGHT, "Blood", new[] { "RLK_730", "RLK_741", "RLK_720", "RLK_706", "RLK_051", "RLK_125", "RLK_087", "RLK_071" }),
            (CardClass.DEATHKNIGHT, "Frost", new[] { "RLK_512", "RLK_713", "TSC_052", "RLK_063", "RLK_015", "RLK_025", "RLK_223", "RLK_042" }),
            (CardClass.DEATHKNIGHT, "Unholy", new[] { "TSC_069", "RLK_707", "RLK_062", "RLK_970", "RLK_958", "RLK_225", "RLK_018", "RLK_061" }),
            (CardClass.DEMONHUNTER, "Demon Hunter", new[] { "BT_175", "BT_601", "BT_430", "BT_937", "BT_429", "BT_934", "BT_493", "BT_801" }),
            (CardClass.DRUID, "Druid", new[] { "LOOT_541", "LOOT_392", "ICC_832", "EX1_161", "GIL_198", "LOOT_051", "ICC_054", "LOOT_054" }),
            (CardClass.HUNTER, "Hunter", new[] { "LOOT_080", "LOOT_079", "EX1_533", "EX1_610", "KAR_004", "ICC_828", "KAR_006", "EX1_611" }),
            (CardClass.MAGE, "Mage", new[] { "EX1_561", "EX1_295", "CS2_026", "NEW1_021", "CS2_031", "CS2_029", "CS2_024", "EX1_559" }),
            (CardClass.PALADIN, "Paladin", new[] { "BT_334", "BT_026", "BT_024", "SCH_248", "YOP_011", "BT_011", "BT_025", "BT_020" }),
            (CardClass.PRIEST, "Priest", new[] { "DRG_660", "BT_198", "DRG_099", "DRG_050", "DRG_242", "DRG_303", "DRG_300", "DRG_246" }),
            (CardClass.ROGUE, "Rogue", new[] { "EX1_049", "BRM_007", "EX1_145", "EX1_050", "LOE_077", "GVG_069", "EX1_144", "NEW1_004" }),
            (CardClass.SHAMAN, "Shaman", new[] { "LOOT_373", "ICC_466", "LOOT_358", "UNG_205", "LOOT_516", "GIL_622", "GIL_820", "UNG_025" }),
            (CardClass.WARLOCK, "Warlock", new[] { "LOOT_420", "LOOT_161", "ICC_831", "EX1_564", "EX1_310", "LOOT_368", "ICC_041", "LOOT_017" }),
            (CardClass.WARRIOR, "Warrior", new[] { "EX1_400", "BRM_019", "EX1_607", "CS2_108", "EX1_604", "FP1_021", "BRM_028", "EX1_084" }),
        };

        private static readonly CardClass[] HarthClasses = HarthHands.Select(h => h.HeroClass).Distinct().ToArray();

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Reg(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // [GIFT_01] Harth Stonebrew — Battlecry: Replace your hand with an iconic one from Hearthstone's past. (Once per game)
            Reg(103654, "GIFT_01", card =>
            {
                card.PoweredUpWhen(HarthReady);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c[HarthUsedTag] != 0) return;
                        c[HarthUsedTag] = 1;
                        CardClass chosenClass = HarthClasses[g.Random.Next(HarthClasses.Length)];
                        g.OnRandomHappened(true);
                        var matching = HarthHands.Where(h => h.HeroClass == chosenClass).ToArray();
                        var chosenHand = matching.Length == 1 ? matching[0] : matching[g.Random.Next(matching.Length)];
                        if (matching.Length > 1) g.OnRandomHappened(true);

                        using var mutation = c.HandZone.BeginCardStateMutation();
                        foreach (var old in c.HandZone.ToArray())
                            Generic.RemoveCardFromHandToGame(old);

                        foreach (string id in chosenHand.CardIds)
                        {
                            if (c.HandZone.IsFull) break;
                            Card def = Cards.FromId(id);
                            if (def == null || !def.Implemented) continue;
                            Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, def,
                                new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                        }
                    })
                };
            });

            // [GIFT_02]..[GIFT_12] — Discover a Temporary copy of one of 3 iconic class spells.
            RegisterGift(Reg, 103655, "GIFT_02", "CS2_024", "CS2_023", "CS2_029");   // Jaina: Frostbolt, Arcane Intellect, Fireball
            RegisterGift(Reg, 103656, "GIFT_03", "BRM_013", "EX1_617", "EX1_537");   // Rexxar: Quick Shot, Deadly Shot, Explosive Shot
            RegisterGift(Reg, 103657, "GIFT_04", "RLK_057", "RLK_015", "RLK_024");   // Arthas: Dark Transformation, Howling Blast, Death Strike
            RegisterGift(Reg, 103658, "GIFT_05", "EX1_619", "CS2_093", "CS2_092");   // Uther: Equality, Consecration, Blessing of Kings
            RegisterGift(Reg, 103659, "GIFT_06", "EX1_259", "EX1_246", "CS2_046");   // Thrall: Lightning Storm, Hex, Bloodlust
            RegisterGift(Reg, 103660, "GIFT_07", "CS2_108", "EX1_606", "EX1_407");   // Garrosh: Execute, Shield Block, Brawl
            RegisterGift(Reg, 103661, "GIFT_08", "SW_040", "BT_035", "BT_235");      // Illidan: Fel Barrage, Chaos Strike, Chaos Nova
            RegisterGift(Reg, 103662, "GIFT_09", "CS2_072", "CS2_074", "EX1_129");   // Valeera: Backstab, Deadly Poison, Fan of Knives
            RegisterGift(Reg, 103663, "GIFT_10", "OG_047", "CS2_013", "CS2_012");    // Malfurion: Feral Rage, Wild Growth, Swipe
            RegisterGift(Reg, 103664, "GIFT_11", "EX1_302", "EX1_309", "EX1_312");   // Gul'dan: Mortal Coil, Siphon Soul, Twisting Nether
            RegisterGift(Reg, 103665, "GIFT_12", "CS2_004", "CS2_234", "CS1_113");   // Anduin: Power Word: Shield, Shadow Word: Pain, Mind Control
        }

        private static bool HarthReady(IPlayable source) => source.Controller[HarthUsedTag] == 0;

        private static void RegisterGift(Action<int, string, Action<Card>> reg, int dbfId, string id,
            string opt1, string opt2, string opt3)
        {
            string[] ids = { opt1, opt2, opt3 };
            reg(dbfId, id, card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("client/" + id + "/v1",
                    new DiscoverThenContinueTask((g, c, s, stack) =>
                        ids.Select(Cards.FromId).Where(x => x != null && x.Implemented).ToArray(),
                        DiscoverRealRules.PrepareDiscover),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = stack.Playables?.LastOrDefault();
                        if (chosen == null) return;
                        Generic.RemoveFromZone(c, chosen);
                        if (Generic.AddHandPhase.Invoke(c, chosen))
                            TemporaryRules.Make(chosen);
                    }))
            });
        }
    }
}
