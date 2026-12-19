using SabberStoneCore.Loader;
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Effects;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.Titans
{
    internal static partial class CardEffects
    {
        private static void MoreRogue(Expansion sets)
        {
            Play(sets, "TTN_726", (g, c, s, t) =>
            {
                g[CardRules.TarSlick] = g.Turn + 1;
                Engine.Damage(s, t, 1, true);
            }, Target);
            DeckDiscover(sets, "TTN_728", card => card is Minion && card.Card.IsRace(Race.MECHANICAL), (g, c, s, card) =>
            {
                Generic.Draw(c, card);
                if (card.Zone == c.HandZone) Engine.Stats(card, 2, 1);
            });
            foreach (string id in new[] { "TTN_730", "TTN_730t" })
                Watch(sets, id, TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => SummonCopy(c, s, s));
            sets.Keyword("TTN_920");
            Watch(sets, "TTN_921", TriggerType.ATTACK, TriggerSource.SELF, (g, c, s, t) => Engine.Hand(c, "GAME_005"));
            sets.Keyword("TTN_923");
            Discover(sets, "TTN_925", (g, c) => Engine.Pool(g, card => card.Type == CardType.SPELL && card.Cost <= 3 &&
                card.Class != c.HeroClass && card.Class != CardClass.NEUTRAL), (g, c, s, pick) => Take(c, pick), true);
            Discover(sets, "YOG_410", (g, c) => Engine.Pool(g, card => card.Type == CardType.MINION && card.IsRace(Race.MECHANICAL) &&
                card.Class != c.HeroClass && card.Class != CardClass.NEUTRAL), (g, c, s, pick) => Take(c, pick));
            InstallGadgets(sets);
        }

        /// <summary>
        /// Mimiron: after his owner plays a Mech. A magnetized Mech has left the board by then, which the minion trigger skips,
        /// so this runs from the finished play action.
        /// </summary>
        internal static void MechPlayed(Controller owner, IPlayable played)
        {
            var mech = played as Minion;
            if (mech == null || !mech.Card.IsRace(Race.MECHANICAL)) return;
            var game = owner.Game;
            foreach (var mimiron in Engine.Board(owner).Where(m => m.Card.Id == "TTN_920" && m.Id != mech.Id && !m.IsSilenced).ToArray())
            {
                if (owner.HandZone.IsFull) break;
                if (game.History)
                    game.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, mimiron.Id, "", 0, 0,
                        effectIndex: 0, triggerKeyword: (int)GameTag.TRIGGER_VISUAL));
                Engine.Hand(owner, Gadgets[Engine.Next(game, Gadgets.Length)]);
                if (game.History) game.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.BlockEnd());
            }
        }

        private static readonly string[] Gadgets = { "TTN_920t5", "TTN_920t6", "TTN_920t7", "TTN_920t8", "TTN_920t9", "TTN_920t10" };

        private static SelectEntityThenContinueTask BoardPick(SelectorSide side, bool excludeFirst = true)
        {
            return new SelectEntityThenContinueTask(new SelectorSpec(SelectorSource.Board, side, excludePlayTarget: excludeFirst));
        }

        private static void InstallGadgets(Expansion sets)
        {
            Play(sets, "TTN_920t5", (g, c, s, t) => c[CardRules.Coolant] += 2);
            Play(sets, "TTN_920t6", (g, c, s, t) =>
            {
                Engine.Stats(t, 3, 0);
                CardRules.StealthUntilNextTurn((Minion)t);
            }, Target, MinionTarget, Friendly);
            sets.Script("TTN_920t7", new Power
            {
                PowerTask = new DecisionSpellTask("titans/mimiron/switch", BoardPick(SelectorSide.Both),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var first = t as Minion;
                        var second = Engine.Picked(stack) as Minion;
                        if (!Engine.Live(first) || !Engine.Live(second) || first.Id == second.Id) return;
                        int attack = first.AttackDamage, health = first.Health;
                        Engine.SetStats(first, second.AttackDamage, second.Health);
                        Engine.SetStats(second, attack, health);
                    }))
            }, Target, MinionTarget);
            Play(sets, "TTN_920t8", (g, c, s, t) =>
            {
                t[GameTag.TAUNT] = 1;
                t[GameTag.DIVINE_SHIELD] = 1;
            }, Target, MinionTarget);
            Play(sets, "TTN_920t9", (g, c, s, t) => Generic.ReturnToHandBlock(t.Controller, (Minion)t), Target, MinionTarget);
            Play(sets, "TTN_920t10", (g, c, s, t) => Engine.Damage(s, t, 3, true), Target);
        }

        private static void MoreShaman(Expansion sets)
        {
            Discover(sets, "TTN_317", (g, c) => Engine.Pool(g, card => IsSchool(card, 4) && SameClass(card, c)),
                (g, c, s, pick) =>
                {
                    if (Take(c, pick) != null) pick[CardRules.Reflexes] = g.Turn + 1;
                });
            var next = new DiscoverThenContinueTask((g, c, s, stack) =>
                Offer(g, Engine.Pool(g, card => IsSchool(card, 4) && SameClass(card, c))));
            sets.Script("TTN_317e", new Power { PowerTask = StateTaskList.Suspendable("titans/reflexes",
                next, new CustomTask((g, c, s, t, stack) => Take(c, Engine.Picked(stack)))) });
            Watch(sets, "TTN_727", TriggerType.ATTACK, TriggerSource.SELF, (g, c, s, t) =>
            {
                var defender = Engine.EventTarget(g) as ICharacter;
                for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                {
                    var whelp = Engine.Summon(c, "TTN_727t", s);
                    if (whelp == null || !Engine.Live(whelp) || defender == null || defender.IsDead || defender.ToBeDestroyed ||
                        defender.Zone == null || defender.Zone.Type != SabberStoneCore.Enums.Zone.PLAY) continue;
                    Engine.Run(new AttackTask(EntityType.SOURCE, EntityType.TARGET), g, c, whelp, defender);
                    g.DeathProcessingAndAuraUpdate();
                }
            });
            Watch(sets, "TTN_801", TriggerType.AFTER_CAST, TriggerSource.FRIENDLY,
                (g, c, s, t) => SummonFromChampion(g, c, s, "TTN_801t1"));
            Watch(sets, "TTN_801t", TriggerType.AFTER_CAST, TriggerSource.FRIENDLY,
                (g, c, s, t) => SummonFromChampion(g, c, s, "TTN_801t2"));
            Play(sets, "TTN_830", (g, c, s, t) =>
            {
                Engine.Draw(c);
                c[CardRules.FlashTurn] = g.Turn + 2;
                c[CardRules.FlashDiscount]++;
            });
            Play(sets, "YOG_522", (g, c, s, t) => c[CardRules.Conductivity] = g.Turn + 1);
        }

        private static void SummonFromChampion(Game game, Controller owner, IPlayable source, string id)
        {
            var spell = Engine.EventSource(game);
            if (spell != null && IsSchool(spell.Card, 4)) Engine.Summon(owner, id, source);
        }

        private static void MoreWarlock(Expansion sets)
        {
            Play(sets, "TTN_460", (g, c, s, t) =>
            {
                var enemies = Engine.Board(c.Opponent);
                Engine.Split(s, c.Opponent, SpellDamageRules.Amount(s, 5), false);
                int killed = enemies.Count(m => m.IsDead || m.Zone == c.Opponent.GraveyardZone);
                for (int i = 0; i < killed; i++) Engine.Heal(s, c.Hero, 2);
            });
            sets.Keyword("TTN_462");
            Play(sets, "TTN_486", (g, c, s, t) => CardRules.Monstrosity(c, s, (Minion)t), Target, MinionTarget, Friendly);
            DeckDiscover(sets, "TTN_487", card => card is Minion, (g, c, s, card) =>
            {
                var minion = (Minion)card;
                Generic.Draw(c, card);
                Engine.Summon(c, "TTN_487t", s, spawned => Engine.SetStats(spawned, minion.AttackDamage, minion.BaseHealth));
            }, true);
            Play(sets, "TTN_490", (g, c, s, t) => SargerasDisciple(c, s, false));
            Play(sets, "TTN_490t", (g, c, s, t) => SargerasDisciple(c, s, true));
            sets.Script("TTN_932", new Power
            {
                PowerTask = new DecisionSpellTask("titans/chaotic-consumption", BoardPick(SelectorSide.Enemy),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var first = t as Minion;
                        var second = Engine.Picked(stack) as Minion;
                        if (!Engine.Live(first) || !Engine.Live(second)) return;
                        first.ToBeDestroyed = true;
                        second.ToBeDestroyed = true;
                    }))
            }, Target, MinionTarget, Friendly);
            Play(sets, "YOG_301", (g, c, s, t) =>
            {
                for (int i = 0; i < 2; i++)
                    foreach (var side in new[] { c, c.Opponent })
                    {
                        side.Hero.Fatigue++;
                        Engine.Damage(side.Hero, side.Hero, side.Hero.Fatigue);
                    }
            });
        }

        private static void SargerasDisciple(Controller owner, IPlayable source, bool forged)
        {
            var spell = Engine.Pick(owner.Game, owner.HandZone.Where(card => card.Card.Type == CardType.SPELL));
            if (spell == null) return;
            Generic.DiscardBlock(owner, spell);
            for (int i = 0; i < 2; i++)
                Engine.Summon(owner, "TTN_960t6", source, minion =>
                {
                    if (!forged) return;
                    Engine.Stats(minion, 0, 2);
                    minion[GameTag.TAUNT] = 1;
                });
        }

        private static void MoreWarrior(Expansion sets)
        {
            Watch(sets, "TTN_466", TriggerType.DEAL_DAMAGE, TriggerSource.SELF, (g, c, s, t) =>
                c.Hero.GainArmor(s, Math.Max(0, Engine.EventAmount(g))));
            Play(sets, "TTN_469", (g, c, s, t) =>
            {
                if (Conditions.ArmorChanged(s)) Engine.Draw(c, 2);
            });
            sets.Keyword("TTN_471");
            Play(sets, "TTN_811", (g, c, s, t) => c[CardRules.Odyn]++);
            Expansion.Targeting(Play(sets, "YOG_501", (g, c, s, t) =>
                Engine.Run(new TransformCopyTask(), g, c, s, t), PlayReq.REQ_TARGET_IF_AVAILABLE, MinionTarget),
                target => ((Minion)target).Damage > 0);
        }

        private static void MoreDemonHunter(Expansion sets)
        {
            var statue = sets.Script("TTN_840", new Power());
            CardRules.SetDormant(statue);
            Play(sets, "TTN_842", (g, c, s, t) => c[CardRules.Jotun] = 1);
            sets.Keyword("TTN_844");
            Discover(sets, "TTN_845", (g, c) => Engine.Pool(g, card =>
                card.Type == CardType.SPELL && card.Cost <= 3 && SameClass(card, c)), (g, c, s, choice) =>
            {
                Visuals.Shuffles(g, Visuals.RunicSpawnToDeck, () =>
                {
                    for (int i = 0; i < 2 && !c.DeckZone.IsFull; i++)
                    {
                        var copy = Engine.Create(c, choice.Card);
                        copy[CardRules.RunicCopy] = 1;
                        copy[GameTag.CASTSWHENDRAWN] = 1;
                        Generic.ShuffleIntoDeck(c, s, copy, true);
                    }
                });
            });
            Watch(sets, "TTN_866", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                foreach (var enemy in Engine.Board(c.Opponent))
                {
                    if (!Engine.Live((Minion)s)) break;
                    if (!Engine.Live(enemy) || enemy.AttackDamage <= 0) continue;
                    Engine.Run(new AttackTask(EntityType.SOURCE, EntityType.TARGET), g, enemy.Controller, enemy, s);
                    g.DeathProcessingAndAuraUpdate();
                }
            });
            var sigil = Trigger(TriggerType.TURN_START, TriggerSource.FRIENDLY, (g, c, s, t) => Engine.Draw(c, 3));
            sigil.RemoveAfterTriggered = true;
            sets.Script("YOG_401", new Power { Trigger = sigil });
            Play(sets, "YOG_402", (g, c, s, t) => Engine.Damage(s, t, c.NumCardsDrawnThisTurn),
                PlayReq.REQ_TARGET_IF_AVAILABLE);
        }

        private static void MoreNeutral(Expansion sets)
        {
            Discover(sets, "TTN_076", (g, c) => Engine.Pool(g, card => card.Type == CardType.SPELL && SameClass(card, c)),
                (g, c, s, pick) => Take(c, pick), true);
            Discover(sets, "TTN_076t", (g, c) => Engine.Pool(g, card => card.Type == CardType.SPELL && SameClass(card, c)),
                (g, c, s, pick) =>
                {
                    if (Take(c, pick) != null) Engine.Cost(pick, -3);
                }, true);
            Play(sets, "TTN_083", (g, c, s, t) =>
            {
                for (int i = 0; i < 4 && !c.DeckZone.IsFull; i++)
                    Generic.ShuffleIntoDeck(c, s, Engine.Create(c, Cards.FromId("TTN_083t")));
            });
            sets.Script("TTN_083t", new Power { TopdeckTask = Engine.Do((g, c, s, t) =>
            {
                if (!c.BoardZone.IsFull)
                {
                    Generic.SummonBlock(g, (Minion)c.SetasideZone.Remove(s), -1, s);
                    Engine.Draw(c);
                }
                else if (s.Zone == c.SetasideZone) Generic.AddHandPhase(c, c.SetasideZone.Remove(s));
            }) });
            sets.Script("TTN_090", new Power { LocationActivation = new LocationActivation
            {
                Target = LocationTargetKind.Character,
                Task = Engine.Do((g, c, s, t) => TitanAbilities.RandomSpells(c, 4, t as ICharacter))
            } });
            sets.Script("TTN_330", new Power
            {
                Trigger = Trigger(TriggerType.ATTACK, TriggerSource.SELF, (g, c, s, t) =>
                {
                    var defender = Engine.EventTarget(g) as Minion;
                    if (Engine.Live(defender)) CardRules.KologarnCapture(s, defender);
                }),
                DeathrattleTask = Engine.Do((g, c, s, t) => CardRules.KologarnRelease(s))
            });
            Watch(sets, "TTN_479", TriggerType.AFTER_SUMMON, TriggerSource.MINIONS_EXCEPT_SELF, (g, c, s, t) =>
            {
                var summoned = t as Minion;
                if (Engine.Live(summoned) && summoned.Card.IsRace(Race.ELEMENTAL)) Engine.Stats(summoned, 1, 1);
            });
            Death(sets, "TTN_700", (g, c, s, t) => SummonRandomCost(c, s, 8));
            Watch(sets, "TTN_711", TriggerType.ATTACK, TriggerSource.SELF_AS_TARGET, (g, c, s, t) => Engine.Draw(c));
            Play(sets, "TTN_712", (g, c, s, t) => Engine.DrawWhere(c, card => CardRules.WasAddedToDeck(c, card)));
            sets.Keyword("TTN_713");
            Discover(sets, "TTN_714", (g, c) => Engine.Pool(g, card => card.Type == CardType.WEAPON), (g, c, s, pick) => Take(c, pick), true);
            sets.Keyword("TTN_715");
            Play(sets, "TTN_716", (g, c, s, t) =>
            {
                // "Magnetic Mechs" of any class and set: the match's Standard pool holds none.
                var pool = Engine.AllCards(card => card.Modular && card.Type == CardType.MINION && card.IsRace(Race.MECHANICAL));
                for (int i = 0; i < 2 && !c.HandZone.IsFull; i++) Engine.Cost(Engine.Hand(c, Engine.Pick(g, pool)), -2);
            });
            sets.Script("TTN_717", new Power { PowerTask = new ReplaceHeroPower(Cards.FromId("TTN_717t")) });
            InstallAlgalon(sets);
            Play(sets, "TTN_718", (g, c, s, t) =>
            {
                var query = g.HistoryFacts.Query;
                var openingEnd = query.Events<TurnStartedFact>().FirstOrDefault();
                if (openingEnd == null) return;
                var opening = query.HandEntries().Where(fact => fact.Sequence < openingEnd.Sequence && fact.ControllerId == c.Id)
                    .Select(fact => fact.EntityId).Distinct().Where(id => query.Residences(id, Zone.HAND).Any(residence =>
                        residence.ControllerId == c.Id && residence.EntrySequence < openingEnd.Sequence &&
                        (!residence.ExitSequence.HasValue || residence.ExitSequence.Value > openingEnd.Sequence)));
                var source = Engine.Pick(g, opening.Select(id => g.IdEntityDic[id]));
                if (source != null) Engine.Hand(c, source.Card);
            });
            Play(sets, "TTN_723", (g, c, s, t) =>
            {
                Engine.DrawWhere(c, card => card is Minion && card.Card.IsRace(Race.MECHANICAL));
                c[CardRules.NextMech] += 2;
            });
            sets.Keyword("TTN_729");
            Watch(sets, "TTN_731", TriggerType.DRAW, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (c.NumCardsDrawnThisTurn == 2) ((Minion)s).ToBeDestroyed = true;
            });
            sets.Keyword("TTN_732");
            Watch(sets, "TTN_733", TriggerType.AFTER_ATTACK, TriggerSource.SELF, (g, c, s, t) =>
            {
                var target = Engine.EventTarget(g) as Minion;
                var own = (Minion)s;
                if (target != null && target.IsDead && !own.IsDead) Engine.Heal(s, own, own.Damage);
            });
            Death(sets, "TTN_734", (g, c, s, t) => MagneticRules.PassLeaper(s));
            sets.Keyword("TTN_741");
            sets.Script("TTN_754", new Power
            {
                PowerTask = Engine.Do((g, c, s, t) =>
                {
                    var minion = t as Minion;
                    if (!Engine.Live(minion)) return;
                    CardRules.StoreMinion(s, minion);
                    minion.ToBeDestroyed = true;
                }),
                DeathrattleTask = Engine.Do((g, c, s, t) => CardRules.ReleaseMinion(s))
            }, PlayReq.REQ_TARGET_IF_AVAILABLE, MinionTarget, Friendly);
            Death(sets, "TTN_859", (g, c, s, t) =>
            {
                var last = g.HistoryFacts.Query.Plays().LastOrDefault(fact => fact.ControllerId == c.Opponent.Id && fact.DefinitionKnown);
                if (last != null) Engine.Hand(c, Cards.FromAssetId(last.DbfId));
            });
            sets.Keyword("TTN_924");
            sets.Script("TTN_486e", CardRules.UntilNextTurn(new Enchant(Engine.Fx("Attack_N", 3), Engine.Fx("Health_N", 3))));
            sets.Script("TTN_744e1", new Power { Trigger = PlayLockRules.Expiry() });
            sets.Keyword("TTN_840e1");
            sets.Script("TTN_741e", CardRules.Shifting());
            sets.Script("YOG_514", Cards.FromId("YOG_514").Power);
            Ignis.Install(sets);
            Anomalies.Install(sets);
        }

        internal static void SummonRandomCost(Controller owner, IPlayable source, int cost)
        {
            var definition = Engine.Pick(owner.Game, Engine.Pool(owner.Game, card => card.Type == CardType.MINION && card.Cost == cost));
            if (definition != null) Engine.Summon(owner, definition.Id, source);
        }

        private const GameTag AlgalonPeek = (GameTag)33757;

        /// <summary>
        /// Client contract (Banner.SetupBanner, card texts 717t2/717t3): the hero power and both options carry the ENTITY ID of a
        /// card the viewer can name in TAG_SCRIPT_DATA_NUM_1; the banner draws that card. A DBF id there resolved to no entity and
        /// the banner threw, so the choice never appeared. The viewer gets a private copy of the top card for the choice only.
        /// </summary>
        private static void InstallAlgalon(Expansion sets)
        {
            var open = new DiscoverThenContinueTask((g, c, s, stack) =>
            {
                var deck = c.Opponent.DeckZone;
                if (deck.IsEmpty) return new Card[0];
                stack.Number = deck.TopCard.Id;
                var power = (IPlayable)s;
                var shown = Engine.Create(c, deck.TopCard.Card, c.SetasideZone, new Dictionary<GameTag, int>
                {
                    { GameTag.CONTROLLER, c.PlayerId },
                    { GameTag.CREATOR, s.Id }
                });
                if (g.History) g.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.ShowEntity(shown));
                power[AlgalonPeek] = shown.Id;
                power[GameTag.TAG_SCRIPT_DATA_NUM_1] = shown.Id;
                return new[] { Cards.FromId("TTN_717t2"), Cards.FromId("TTN_717t3") };
            }, (source, offer) =>
            {
                offer[GameTag.TAG_SCRIPT_DATA_NUM_1] = source[AlgalonPeek];
            });
            sets.Script("TTN_717t", new Power
            {
                PowerTask = StateTaskList.Suspendable("titans/algalon", open,
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var pick = Engine.Picked(stack);
                        var deck = c.Opponent.DeckZone;
                        // Only the card that was shown moves, and only while it is still on top.
                        if (pick != null && pick.Card.Id == "TTN_717t3" && stack.Number != 0 && !deck.IsEmpty &&
                            deck.TopCard.Id == stack.Number)
                            deck.Add(deck.Remove(deck.TopCard), 0);
                        var power = (IPlayable)s;
                        IPlayable shown;
                        if (power[AlgalonPeek] != 0 && g.IdEntityDic.TryGetValue(power[AlgalonPeek], out shown) && shown.Zone == c.SetasideZone)
                        {
                            c.SetasideZone.Remove(shown);
                            shown[GameTag.ZONE] = (int)SabberStoneCore.Enums.Zone.REMOVEDFROMGAME;
                        }
                        power[AlgalonPeek] = 0;
                        power[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
                    }))
            });
            var vision = Cards.FromId("TTN_717t");
            AvailabilityPredicate playable = (c, card) => !c.Opponent.DeckZone.IsEmpty;
            typeof(Card).GetProperty("PlayAvailabilityPredicate", Expansion.Any).SetValue(vision, playable, null);
        }
    }
}
