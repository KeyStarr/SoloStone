using System;
using System.Linq;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.Titans
{
    internal static class Ignis
    {
        internal const GameTag ImmuneAttack = (GameTag)33754, Cleave = (GameTag)33755;
        private const GameTag Special = (GameTag)33756;
        private static readonly string[] Weapons = { "TTN_060t", "TTN_060t1", "TTN_060t2" };
        private static readonly string[] Traits = { "TTN_060t3", "TTN_060t4", "TTN_060t5", "TTN_060t6", "TTN_060t9" };
        private static readonly string[][] Powers =
        {
            new[] { "TTN_060t7", "TTN_060t8", "TTN_060t10", "TTN_060t12", "TTN_060t13" },
            new[] { "TTN_060t7t", "TTN_060t8t", "TTN_060t10t", "TTN_060t12t", "TTN_060t13t" },
            new[] { "TTN_060t7t1", "TTN_060t8t1", "TTN_060t10t1", "TTN_060t12t1", "TTN_060t13t1" }
        };

        private static Card[] Sample(Game game, string[] ids)
        {
            var pool = ids.ToList();
            var result = new Card[3];
            for (int i = 0; i < result.Length; i++)
            {
                int index = Engine.Next(game, pool.Count);
                result[i] = Cards.FromId(pool[index]);
                pool.RemoveAt(index);
            }
            return result;
        }

        internal static void Install(Expansion sets)
        {
            foreach (string id in Weapons)
            {
                sets.Script(id, new Power
                {
                    PowerTask = Engine.Do((g, c, s, t) =>
                    {
                        if (s[Special] == 4) Engine.Damage(s, t, (Tier(s) + 1) * 2);
                    }),
                    DeathrattleTask = Engine.Do((g, c, s, t) =>
                    {
                        if (s[Special] != 1) return;
                        foreach (var enemy in Engine.Characters(c.Opponent)) Engine.Damage(s, enemy, 1 << Tier(s));
                    }),
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = Engine.Do((g, c, s, t) =>
                        {
                            int tier = Tier(s);
                            switch (s[Special])
                            {
                                case 2: c.Hero.GainArmor(s, 2 << tier); break;
                                case 3: CardEffects.SummonRandomCost(c, s, 2 << tier); break;
                                case 5: Engine.Draw(c, tier + 1); break;
                            }
                        })
                    }
                });
            }

            sets.Script("TTN_751", new Power
            {
                PowerTask = new DecisionBattlecryTask("titans/ignis",
                    new DiscoverThenContinueTask((g, c, s, stack) => CanForge(c) ? Weapons.Select(Cards.FromId).ToArray() : new Card[0]),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Engine.Picked(stack);
                        stack.Number = chosen == null ? -1 : Tier(chosen);
                    }),
                    new DiscoverThenContinueTask((g, c, s, stack) => stack.Number < 0 ? new Card[0] : Sample(g, Traits)),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Engine.Picked(stack);
                        stack.Number1 = chosen == null ? 0 : chosen.Card.AssetId;
                    }),
                    new DiscoverThenContinueTask((g, c, s, stack) => stack.Number1 == 0 ? new Card[0] : Sample(g, Powers[stack.Number])),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = Engine.Picked(stack);
                        if (chosen != null && stack.Number1 != 0)
                            CreateWeapon(c, stack.Number, Cards.FromAssetId(stack.Number1), chosen.Card);
                    }))
            });
        }

        /// <summary>
        /// Each choice step of the battlecry reopens a POWER block, and the client played Ignis's whole fog effect again for every
        /// one of them. Only the first block plays it.
        /// </summary>
        internal static void PlayEffectOnce(Game game, int from)
        {
            if (!game.History) return;
            for (int i = from; i < game.PowerHistory.Full.Count; i++)
            {
                var start = game.PowerHistory.Full[i] as SabberStoneCore.Kettle.PowerHistoryBlockStart;
                IPlayable source;
                if (start == null || start.BlockType != BlockType.POWER || !game.IdEntityDic.TryGetValue(start.Source, out source) ||
                    source.Card.Id != "TTN_751") continue;
                start.EffectIndex = -1;
            }
        }

        internal static void Patch(Harmony harmony)
        {
            CardRules.Patch(harmony, AccessTools.Method(typeof(Game), "TryAnswer"), "AnswerBegins", "AnswerEnds", typeof(Ignis));
            CardRules.Patch(harmony, AccessTools.PropertyGetter(typeof(Weapon), "HasDeathrattle"), after: "HasDeathrattle",
                handlers: typeof(Ignis));
        }

        private static void AnswerBegins(Game __instance, out int __state)
        {
            __state = __instance.History ? __instance.PowerHistory.Full.Count : 0;
        }

        private static void AnswerEnds(Game __instance, int __state) { PlayEffectOnce(__instance, __state); }

        private static void HasDeathrattle(Weapon __instance, ref bool __result)
        {
            if (Array.IndexOf(Weapons, __instance.Card.Id) >= 0)
                __result = __instance[Special] == 1;
        }

        private static bool CanForge(Controller c) { return c[ExpansionActions.ForgedCount] > 0; }

        private static int Tier(IPlayable blade) { return Array.IndexOf(Weapons, blade.Card.Id); }

        private static void CreateWeapon(Controller owner, int tier, Card trait, Card effect)
        {
            if (owner.HandZone.IsFull) return;
            int special = Array.IndexOf(Powers[tier], effect.Id) + 1;
            var definition = Cards.FromId(Weapons[tier]);
            if (special == 4) definition = Expansion.WithRequirements(definition, PlayReq.REQ_TARGET_IF_AVAILABLE);
            var blade = (Weapon)Engine.Create(owner, definition);
            blade[GameTag.MODULAR_ENTITY_PART_1] = trait.AssetId;
            blade[GameTag.MODULAR_ENTITY_PART_2] = effect.AssetId;
            blade[Special] = special;
            blade[GameTag.BATTLECRY] = special == 4 ? 1 : 0;
            blade[GameTag.DEATHRATTLE] = special == 1 ? 1 : 0;
            if (special == 2 || special == 3 || special == 5) blade[GameTag.TRIGGER_VISUAL] = 1;
            switch (trait.Id)
            {
                case "TTN_060t3": blade.Poisonous = true; break;
                case "TTN_060t4": blade.HasLifeSteal = true; break;
                case "TTN_060t5": blade.IsWindfury = true; break;
                case "TTN_060t6": blade[Cleave] = 1; break;
                case "TTN_060t9":
                    blade[ImmuneAttack] = 1;
                    blade[GameTag.IMMUNE_WHILE_ATTACKING] = 1;
                    break;
            }
            var smith = owner.Game.IdEntityDic.Values.LastOrDefault(card => card.Card.Id == "TTN_751" && card.Controller == owner &&
                card.Zone == owner.BoardZone) ?? (IPlayable)owner.Hero;
            Visuals.SubSpell(owner.Game, smith, Visuals.IgnisSpawnToHand, new IEntity[] { blade }, () => Generic.AddHandPhase(owner, blade));
        }
    }
}
