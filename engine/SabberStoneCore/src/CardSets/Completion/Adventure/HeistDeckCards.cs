// SPDX-License-Identifier: AGPL-3.0-only
// Dalaran boss deck dependencies, adapted from OpenHS WildPoolCardsGen and DalaranHeistGroup3.
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Completion.PortKit;

namespace SabberStoneCore.CardSets.Completion
{
    internal static class HeistDeckCards
    {
        internal static Dictionary<string, CardDef> Definitions()
        {
            var cards = new Dictionary<string, CardDef> {
                ["DALA_BOSS_56t"] = EngineOnly, // Rival Accomplice is a 4/4 with no rules text.
                ["DAL_377"] = new CardDef { Configure = NineLives.Configure },
                ["LOE_023"] = new CardDef(new Power { PowerTask = new DiscoverTask(DiscoverType.ONE_COST) }),
                ["TRL_318"] = new CardDef { Configure = HexLordMalacrass.Configure },
                ["ICCA01_008"] = EngineOnly, // Terrible Tank is a 2/3 with no rules text.
                ["ICCA01_007"] = EngineOnly, // Its outgoing combat damage is handled in AttackPhase.
                ["BRMA01_3"] = EngineOnly,    // BrawlSurvivor selects unsilenced Dark Iron Bouncers.
                ["GVG_065"] = new CardDef(new Power { Trigger = ForgetfulRules.Trigger() }),
                ["GVG_088"] = new CardDef(new Power { Trigger = ForgetfulRules.Trigger() }),
                ["GVG_054"] = new CardDef(new Power { Trigger = RedirectAttack(TriggerSource.HERO) }),
                ["GVG_112"] = new CardDef(new Power { Trigger = RedirectAttack(TriggerSource.ALL_MINIONS) }),
                ["DAL_742"] = new CardDef(new Power {
                    Aura = new Aura(AuraType.BOARD, new Effect(GameTag.MEGA_WINDFURY, EffectOperator.SET, 1)) {
                        Condition = new SelfCondition(p => p[GameTag.WINDFURY] > 0)
                    }
                }),
                ["NEW1_016"] = new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                    var pirates = c.DeckZone.OfType<Minion>().Where(m => m.IsRace(Race.PIRATE)).ToArray();
                    if (pirates.Length == 0) return;
                    if (pirates.Length > 1) g.OnRandomHappened(true);
                    Generic.Draw(c, pirates[g.Random.Next(pirates.Length)]);
                }) }),
                ["DAL_731"] = new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) => {
                    Minion Pull(Controller owner)
                    {
                        var minions = owner.DeckZone.OfType<Minion>().ToArray();
                        if (minions.Length == 0 || owner.BoardZone.IsFull) return null;
                        if (minions.Length > 1) g.OnRandomHappened(true);
                        var minion = minions[g.Random.Next(minions.Length)];
                        owner.DeckZone.Remove(minion);
                        Generic.SummonBlock(g, minion, -1, s);
                        return minion;
                    }
                    var attacker = Pull(c);
                    var defender = Pull(c.Opponent);
                    if (attacker?.Zone != c.BoardZone || defender?.Zone != c.Opponent.BoardZone || attacker.IsDead || defender.IsDead) return;
                    var previous = g.CurrentEventData;
                    try { Generic.AttackBlock(c, attacker, defender, true, true); }
                    finally { g.CurrentEventData = previous; }
                }) })
            };
            return cards;
        }

        private static Trigger RedirectAttack(TriggerSource source) => new Trigger(TriggerType.ATTACK) {
            TriggerSource = source, EitherTurn = source == TriggerSource.ALL_MINIONS,
            SingleTask = new CustomTask((g, c, s, t, stack) =>
                DalaranHeistCards.ForgetfulAttack(g, g.CurrentEventData?.EventSource as ICharacter, 50))
        };
    }
}
