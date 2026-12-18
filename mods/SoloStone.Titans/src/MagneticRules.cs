using System;
using System.Collections.Generic;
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
    internal static class MagneticRules
    {
        internal const GameTag SpyTurn = (GameTag)33752;
        private const GameTag MergedCard = (GameTag)33753;
        private static readonly Dictionary<string, string> Parts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "TTN_077", "TTN_077e" },
            { "TTN_087", "TTN_087e" },
            { "TTN_471", "TTN_471e" },
            { "TTN_700", "TTN_700e1" },
            { "TTN_719t", "TTN_719e" },
            { "TTN_719t1", "TTN_719e1" },
            { "TTN_719t2", "TTN_719e2" },
            { "TTN_719t3", "TTN_719e3" },
            { "TTN_719t4", "TTN_719e4" },
            { "TTN_719t5", "TTN_719e5" },
            { "TTN_719t6", "TTN_719e6" },
            { "TTN_719t7", "TTN_719e7" },
            { "TTN_730t", "TTN_730e2" },
            { "TTN_734", "TTN_734e" },
            { "TTN_852", "TTN_852e" },
            { "TTN_921", "TTN_921e" },
            { "TTN_923", "TTN_923e" }
        };

        internal static void Register(Expansion sets)
        {
            foreach (var pair in Parts)
            {
                var card = Cards.FromId(pair.Key);
                var power = card.Power ?? new Power();
                var enchant = new Power { Enchant = BuildEnchant(card) };
                switch (pair.Key)
                {
                    case "TTN_077":
                        power.Trigger = Watch(TriggerType.DEAL_DAMAGE, TriggerSource.SELF, Freeze);
                        enchant.Trigger = Watch(TriggerType.DEAL_DAMAGE, TriggerSource.ENCHANTMENT_TARGET, Freeze);
                        break;
                    case "TTN_700":
                        enchant.DeathrattleTask = power.DeathrattleTask;
                        break;
                    case "TTN_730t":
                        enchant.Trigger = Watch(TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) =>
                        {
                            var host = ((Enchantment)s).Target as Minion;
                            if (Engine.Live(host)) Engine.CopyToBoard(c, s, host);
                        });
                        break;
                    case "TTN_734":
                        enchant.DeathrattleTask = Engine.Do((g, c, s, t) => PassLeaper(s));
                        break;
                    case "TTN_852":
                        power.Trigger = Watch(TriggerType.AFTER_ATTACK, TriggerSource.SELF, Minibot);
                        enchant.Trigger = Watch(TriggerType.AFTER_ATTACK, TriggerSource.ENCHANTMENT_TARGET, Minibot);
                        break;
                    case "TTN_921":
                        enchant.Trigger = Watch(TriggerType.ATTACK, TriggerSource.ENCHANTMENT_TARGET, (g, c, s, t) => Engine.Hand(c, "GAME_005"));
                        break;
                }
                power.PowerTask = Engine.Do((g, c, s, t) => Magnetize(c, (Minion)s));
                sets.Script(pair.Key, power);
                sets.Script(pair.Value, enchant);
            }

            sets.Script("TTN_734e2", new Power
            {
                Enchant = new Enchant(Engine.Fx("Attack_N", 2), Engine.Fx("Health_N", 2)),
                DeathrattleTask = Engine.Do((g, c, s, t) => PassLeaper(s))
            });
            sets.Script("TTN_906", new Power { DeathrattleTask = Engine.Do(ReturnParts) });
        }

        internal static void Install(Harmony harmony)
        {
            CardRules.Patch(harmony, AccessTools.Method(typeof(CombatRules), "CleaveTargets"), after: "Cleave",
                handlers: typeof(MagneticRules));
        }

        private static Trigger Watch(TriggerType type, TriggerSource source, Action<Game, Controller, IPlayable, IPlayable> effect)
        {
            return new Trigger(type) { TriggerSource = source, SingleTask = Engine.Do(effect) };
        }

        private static Enchant BuildEnchant(Card card)
        {
            var effects = new List<IEffect> { Engine.Fx("Attack_N", 0), Engine.Fx("Health_N", 0) };
            foreach (GameTag tag in new[] { GameTag.RUSH, GameTag.TAUNT, GameTag.DIVINE_SHIELD, GameTag.WINDFURY,
                GameTag.POISONOUS, GameTag.LIFESTEAL, GameTag.REBORN, GameTag.CANT_BE_TARGETED_BY_SPELLS })
            {
                if (card[tag] > 0)
                    effects.Add(new Effect(tag, EffectOperator.SET, 1));
            }
            return new Enchant(effects.ToArray()) { UseScriptTag = true };
        }

        private static void Magnetize(Controller owner, Minion part)
        {
            if (part.Zone != owner.BoardZone || part.IsSilenced || !Parts.ContainsKey(part.Card.Id)) return;
            var zone = owner.BoardZone;
            var host = part.ZonePosition + 1 < zone.SlotCount ? zone.GetSlot(part.ZonePosition + 1) as Minion : null;
            if (Engine.Live(host) && (host.Card.IsRace(Race.MECHANICAL) ||
                part.Card.Id == "TTN_087" && host.Card.IsRace(Race.BEAST)))
            {
                var game = owner.Game;
                var definition = Cards.FromId(Parts[part.Card.Id]);
                IPlayable creator = part;
                if (game.History) part[GameTag.TAG_SCRIPT_DATA_NUM_1] = host.Id;
                Generic.AddEnchantmentBlock(ref game, ref definition, ref creator, host, part.AttackDamage, part.BaseHealth);
                var applied = host.AppliedEnchantments == null ? null : host.AppliedEnchantments.LastOrDefault(e =>
                    e.Creator == part && e.Card == definition);
                if (applied != null) applied[MergedCard] = part.Card.AssetId;
                if (part.HasDeathrattle) host.HasDeathrattle = true;
                if (part.Card.Id == "TTN_923") CardRules.StealthUntilNextTurn(host);
                foreach (var inventor in Engine.Board(owner).Where(m => m.Card.Id == "TTN_732" && !m.IsSilenced))
                    Engine.Stats(host, 1, 1);
                owner.SetasideZone.Add(zone.Remove(part));
                return;
            }
            if (part.Card.Id == "TTN_923")
            {
                part.HasStealth = true;
                part[SpyTurn] = 1;
            }
        }

        private static void Freeze(Game game, Controller owner, IPlayable source, IPlayable trigger)
        {
            var character = Engine.EventTarget(game) as ICharacter;
            if (character != null && Engine.EventAmount(game) > 0) character.IsFrozen = true;
        }

        private static void Minibot(Game game, Controller owner, IPlayable source, IPlayable trigger)
        {
            var target = Engine.Pick(game, owner.HandZone.OfType<Minion>());
            if (target != null) Engine.Stats(target, 1, 1);
        }

        internal static void PassLeaper(IPlayable source)
        {
            var c = source.Controller;
            var host = Engine.Pick(source.Game, Engine.Board(c).Where(m => m.Card.IsRace(Race.MECHANICAL)));
            if (host == null) return;
            var game = source.Game;
            var definition = Cards.FromId("TTN_734e2");
            Generic.AddEnchantmentBlock(ref game, ref definition, ref source, host);
            host.HasDeathrattle = true;
        }

        private static void ReturnParts(Game game, Controller owner, IPlayable dead, IPlayable target)
        {
            if (dead.AppliedEnchantments == null) return;
            foreach (var part in dead.AppliedEnchantments.ToArray())
            {
                Card card;
                if (part[MergedCard] != 0) card = Cards.FromAssetId(part[MergedCard]);
                else if (part.Card.Modular && part.Creator != null && part.Creator.Card.Modular) card = part.Creator.Card;
                else continue;
                Engine.Hand(owner, card);
            }
        }

        private static void Cleave(ICharacter source, ICharacter target, ref Minion[] __result)
        {
            var attacked = target as Minion;
            var attacker = source as Minion;
            var hero = source as Hero;
            if (attacked == null || __result.Length != 0) return;
            if (attacker != null && !attacker.IsSilenced &&
                (attacker.Card.Id == "TTN_471" || (attacker.AppliedEnchantments != null && attacker.AppliedEnchantments.Any(e => e.Card.Id == "TTN_471e"))) ||
                hero != null && hero.Weapon != null && hero.Weapon[Ignis.Cleave] != 0)
                __result = attacked.GetAdjacentMinions();
        }
    }
}
