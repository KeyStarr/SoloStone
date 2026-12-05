// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Adventure;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Completion.DalaranHeistCards;

namespace SabberStoneCore.CardSets.Completion
{
    internal static partial class TombsOfTerrorCards
    {
        private static void TombsSanctum(IDictionary<string, CardDef> cards)
        {
            cards.Add("ULDA_Explorers", new CardDef(new Power()));
            cards.Add("ULDA_BOSS_67d", new CardDef(new Power { PowerTask = TombsFinale.PickExplorerOrPower }));
            cards.Add("ULDA_BOSS_67h", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE) { TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var oldPower = c.Hero.HeroPower.Card.Id;
                        AdventureScenario.AdvanceBossPhase(g);
                        if (oldPower != "ULDA_BOSS_67p3" && c.Hero.HeroPower.Card.Id == "ULDA_BOSS_67p3")
                        {
                            var finalPlague = (Spell)c.DeckZone.FirstOrDefault(card => card.Card.Id == "ULDA_BOSS_67t");
                            if (finalPlague == null) return;
                            c.SetasideZone.Add(c.DeckZone.Remove(finalPlague));
                            Generic.CastSpell(c, g, finalPlague, null, 0);
                        }
                    }) }
            }));
            cards.Add("ULDA_031", new CardDef(new Power()));
            cards.Add("ULDA_032", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var minion in TombsAllMinions(c))
                        Generic.DamageCharFunc((IPlayable)s, minion, 3, false);
                    TombsSummon(g, c, "ULDA_031", s);
                })
            }));
            cards.Add("ULDA_BOSS_67p1", new CardDef(TargetFriendlyMinion, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion golem && golem.Card.Id == "ULDA_031")
                        Generic.ChangeEntityBlock(c, golem, Cards.FromId("ULDA_032"), true);
                })
            }) { Configure = card => card.SourceTargetingPredicate = (source, target) => target.Card.Id == "ULDA_031" });
            cards.Add("ULDA_BOSS_67p2", new CardDef(TombsEnemyMinion, new Power
                { PowerTask = new AddEnchantmentTask("ULDA_BOSS_67p2e", EntityType.TARGET) }));
            cards.Add("ULDA_BOSS_67p2e", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START) { EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var curse = (Enchantment)s;
                        if (curse.Target is Minion bearer && bearer.Zone == bearer.Controller.BoardZone &&
                            g.CurrentPlayer == curse.Creator.Controller)
                        {
                            foreach (var victim in TombsAllMinions(c).Cast<ICharacter>().Concat(new[] { c.Hero, c.Opponent.Hero }).ToArray())
                                Generic.DamageCharFunc(curse, victim, 5, false);
                            curse.Remove();
                        }
                    }) }
            }));
            cards.Add("ULDA_BOSS_67p3", TombsPassive(new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) { TriggerSource = TriggerSource.ALL, EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero.HeroPower != s || t == null) return;
                        int cost = CostRules.LastPlayedCost(t.Controller);
                        if (cost > 0) Generic.DamageCharFunc((IPlayable)s, t.Controller.Hero, cost, false);
                    }) }
            }));
            cards.Add("ULDA_BOSS_67t", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var id in new[] { "OG_280", "OG_133", "OG_042", "OG_134" }) TombsSummon(g, c, id, s);
                })
            }));
            // Rakanishu uses the same permanent Lackey empowerment as the collectible Dark Pharaoh.
            cards.Add("ULDA_033", new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (c.AppliedEnchantments?.Any(e => e.Card.Id == "ULD_168e2") != true)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("ULD_168e2"), (IPlayable)s, c);
                foreach (var minion in c.HandZone.GetAll().Concat(c.DeckZone.GetAll()).Concat(c.BoardZone.GetAll()).ToArray())
                    EmpowerSanctumLackey(g, (IPlayable)s, minion);
            }) }));
            cards.Add("ULD_168e2", new CardDef(new Power { Trigger = new MultiTrigger(
                SanctumLackeyArrival(TriggerType.ZONE), SanctumLackeyArrival(TriggerType.SHUFFLE_INTO_DECK)) }));
            cards.Add("ULD_168e3", new CardDef(new Power { Enchant = new Enchant(Effects.SetAttackHealth(4)) }));
        }

        private static Trigger SanctumLackeyArrival(TriggerType type) => new Trigger(type)
        {
            TriggerSource = TriggerSource.FRIENDLY,
            Condition = new SelfCondition(TombsIsLackey),
            FastExecution = true,
            SingleTask = new CustomTask((g, c, s, t, stack) => EmpowerSanctumLackey(g, (IPlayable)s, t))
        };

        private static void EmpowerSanctumLackey(Game game, IPlayable source, IPlayable card)
        {
            if (!TombsIsLackey(card) || card.AppliedEnchantments?.Any(e => e.Card.Id == "ULD_168e3") == true) return;
            var effect = Cards.FromId("ULD_168e3");
            if (game.History) Generic.AddEnchantmentBlock(game, effect, source, card);
            else
            {
                Enchantment.GetInstance(source.Controller, source, card, effect);
                effect.Power.Enchant.ActivateTo(card);
            }
        }
    }
}
