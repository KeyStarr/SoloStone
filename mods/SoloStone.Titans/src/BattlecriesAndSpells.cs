using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStone.Titans
{
    internal static partial class CardEffects
    {
        private static void InstallAdditional(Expansion sets)
        {
            MoreDeathKnight(sets);
            MoreDruid(sets);
            MoreHunter(sets);
            MoreMage(sets);
            MorePaladin(sets);
            MorePriest(sets);
            MoreRogue(sets);
            MoreShaman(sets);
            MoreWarlock(sets);
            MoreWarrior(sets);
            MoreDemonHunter(sets);
            MoreNeutral(sets);
        }

        internal static Card[] Offer(Game game, IEnumerable<Card> candidates)
        {
            var pool = candidates.GroupBy(card => card.Id).Select(group => group.First()).ToList();
            var result = new List<Card>();
            while (pool.Count > 0 && result.Count < 3)
            {
                int index = Engine.Next(game, pool.Count);
                result.Add(pool[index]);
                pool.RemoveAt(index);
            }
            return result.ToArray();
        }

        internal static bool SameClass(Card card, Controller owner)
        {
            return card.Class == CardClass.NEUTRAL || CardClassRules.IsAllowedInDeck(card, owner.HeroClass);
        }

        private static void DeckDiscover(Expansion sets, string id, Predicate<IPlayable> filter,
            Action<Game, Controller, IPlayable, IPlayable> selected, bool minion = false)
        {
            Discover(sets, id, (g, c) => c.DeckZone.Where(card => filter(card)).Select(card => card.Card).ToArray(),
                (g, c, source, choice) =>
                {
                    var card = Engine.Pick(g, c.DeckZone.Where(candidate => candidate.Card.Id == choice.Card.Id && filter(candidate)));
                    if (card != null) selected(g, c, source, card);
                }, minion);
        }

        private static bool IsSchool(Card card, int school)
        {
            return card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] == school;
        }

        private static void ChooseOne(Expansion sets, string id, string first, string second)
        {
            Expansion.Entourage(sets.Script(id, new Power()), new[] { first, second });
        }

        private static void MoreDeathKnight(Expansion sets)
        {
            DeckDiscover(sets, "TTN_735", card => card.Card.Type == CardType.SPELL, (g, c, s, card) =>
            {
                Generic.Draw(c, card);
                if (IsSchool(card.Card, 3))
                {
                    var enemy = Engine.Pick(g, Engine.Board(c.Opponent));
                    if (enemy != null) enemy.IsFrozen = true;
                }
            });
            Play(sets, "TTN_744", (g, c, s, t) =>
            {
                Engine.Draw(c, 2);
                for (int i = 0; i < 2; i++)
                {
                    var drawn = Generic.Draw(c.Opponent);
                    PlayLockRules.LockHand(drawn, s, "TTN_744e1");
                }
            });
            Discover(sets, "YOG_511", (g, c) => Engine.Pool(g, card => card.Type == CardType.WEAPON && SameClass(card, c)),
                (g, c, s, pick) =>
                {
                    if (Take(c, pick) != null && CorpseRules.TrySpend(c, 3, s))
                    {
                        Engine.Stats(pick, 1, 0);
                        ((Weapon)pick).Durability++;
                    }
                });
        }

        private static int SpendMana(Controller owner)
        {
            int available = owner.RemainingMana;
            owner.UsedMana += Math.Max(0, available - owner.TemporaryMana);
            owner.TemporaryMana = 0;
            owner.TotalManaSpentThisGame += available;
            return available;
        }

        private static int FruitMana(Controller owner, IPlayable source)
        {
            // The engine gives both mode tasks the same parent spell, including automatic casts.
            if (source[CardRules.FruitSpent] == 0) source[CardRules.FruitSpent] = SpendMana(owner) + 1;
            return source[CardRules.FruitSpent] - 1;
        }

        private static void MoreDruid(Expansion sets)
        {
            Play(sets, "TTN_503", (g, c, s, t) => c[CardRules.DiscipleEonar]++);
            Play(sets, "TTN_940a", (g, c, s, t) =>
            {
                int sourceId = s[GameTag.CREATOR];
                foreach (var ally in Engine.Board(c).Where(m => m.Id != s.Id && m.Id != sourceId && m.Id != c.LastCardPlayed))
                    SummonCopy(c, s, ally);
            });
            Play(sets, "TTN_940b", (g, c, s, t) =>
            {
                foreach (var card in c.HandZone.ToArray()) Engine.CopyToHand(c, s, card);
            });
            ChooseOne(sets, "TTN_940", "TTN_940a", "TTN_940b");
            Play(sets, "TTN_955A", (g, c, s, t) => Engine.GiveRandom(c, card => IsSchool(card, 4) && SameClass(card, c), 2));
            Play(sets, "TTN_955B", (g, c, s, t) => CostOfHand(c, card => card.Card.Type == CardType.SPELL, -1));
            ChooseOne(sets, "TTN_955", "TTN_955A", "TTN_955B");
            Play(sets, "YOG_529a", (g, c, s, t) => Engine.Fx("Attack_N", FruitMana(c, s)).ApplyTo(c.Hero, true));
            Play(sets, "YOG_529b", (g, c, s, t) => c.Hero.GainArmor(s, FruitMana(c, s) * 2));
            ChooseOne(sets, "YOG_529", "YOG_529a", "YOG_529b");
        }

        private static void MoreHunter(Expansion sets)
        {
            Watch(sets, "TTN_078", TriggerType.AFTER_SUMMON, TriggerSource.MINIONS_EXCEPT_SELF, (g, c, s, t) =>
            {
                var summoned = t as Minion;
                if (summoned == null || summoned.AttackDamage <= ((Minion)s).AttackDamage) return;
                foreach (var minion in Engine.Board(c)) Engine.Stats(minion, 1, 0);
            });
            Play(sets, "TTN_079", (g, c, s, t) =>
            {
                Engine.Stats(t, 2, 0);
                t[DeathContextRules.ExcessCombat] += 1;
            }, Target, MinionTarget);
            sets.Keyword("TTN_088");
            var secret = new DiscoverThenContinueTask((g, c, s, stack) => Offer(g, Engine.Pool(g, card =>
                card.Class == CardClass.HUNTER && card.IsSecret && !c.SecretZone.Any(active => active.Card.Id == card.Id))));
            var cast = new CustomTask((g, c, s, t, stack) =>
            {
                var selected = Engine.Picked(stack);
                if (selected != null && c.SecretZone.Count < 5)
                    TitanAbilities.Cast(c, selected.Card, null);
            });
            sets.Script("TTN_302", new Power { PowerTask = new DecisionSpellTask("titans/traps", secret, cast) });
            sets.Script("TTN_302t", new Power { PowerTask = new DecisionSpellTask("titans/traps-forged", secret, cast, secret, cast) });
            var bait = Engine.Do((g, c, s, t) =>
            {
                var defender = Engine.EventTarget(g) as Minion;
                if (Engine.Live(defender)) Engine.Stats(defender, 3, 3);
            });
            sets.Script("TTN_504", new Power { Trigger = TriggerBuilder.Type(TriggerType.ATTACK)
                .SetSecretTasks(bait).SetSource(TriggerSource.ENEMY)
                .SetCondition(new SelfCondition(attacker =>
                    Engine.EventTarget(attacker.Game) is Minion && Engine.EventTarget(attacker.Game).Controller != attacker.Controller))
            });
            Play(sets, "TTN_752", (g, c, s, t) => c[CardRules.Hodir] += 3);
            Play(sets, "YOG_082", (g, c, s, t) =>
            {
                Engine.Damage(s, t, 3, true);
                c[CardRules.NextSpellPower] += 2;
            }, Target);
        }

        private static void MoreMage(Expansion sets)
        {
            var sif = sets.Script("TTN_071", new Power());
            sif.HistoryDisplay(GameTag.TAG_SCRIPT_DATA_NUM_1, SifSpellPowerDisplay);
            sif.BoardHistoryDisplay(GameTag.TAG_SCRIPT_DATA_NUM_1, SifSpellPowerDisplay);
            Displays.Own(sif);
            Play(sets, "TTN_095", (g, c, s, t) => c[CardRules.NextElemental] += 2);
            Play(sets, "TTN_475", (g, c, s, t) => Engine.Draw(c, 1 + c.NumElementalsPlayedLastTurn));
            Discover(sets, "TTN_476", (g, c) =>
            {
                var cast = CastSchools(c);
                return Engine.Pool(g, card => card.Type == CardType.SPELL && card[GameTag.SPELL_SCHOOL] != 0 &&
                    !cast.Contains(card[GameTag.SPELL_SCHOOL]));
            }, (g, c, s, pick) => Take(c, pick));
            Play(sets, "TTN_477", (g, c, s, t) => MoltenRune(c, s, t, 1), Target);
            Play(sets, "TTN_477t1", (g, c, s, t) => MoltenRune(c, s, t, 2), Target);
            Discover(sets, "YOG_507", (g, c) => Engine.Pool(g, card => card.Type == CardType.SPELL && SameClass(card, c)),
                (g, c, s, pick) =>
                {
                    var kept = Take(c, pick);
                    int currentCost = kept == null ? pick.Card.Cost : CostRules.Quote(c, kept).Amount;
                    if (currentCost <= c.RemainingMana) TitanAbilities.CastAtEnemies(c, pick.Card);
                });
            Play(sets, "YOG_519", (g, c, s, t) =>
            {
                if (c.NumElementalsPlayedLastTurn > 0) Engine.Split(s, c.Opponent, 7, true);
            });
        }

        private static int SifSpellPowerDisplay(IPlayable card)
        {
            return card.Card.SpellPower + SchoolCount(card.Controller);
        }

        private static void MoltenRune(Controller owner, IPlayable source, IPlayable target, int casts)
        {
            for (int i = 0; i < casts; i++)
            {
                Engine.Damage(source, target, 3, true);
                Engine.GiveRandom(owner, card => card.Type == CardType.SPELL && SameClass(card, owner));
            }
        }

        private static IEnumerable<MinionDiedFact> ClassDeaths(Controller owner, CardClass @class)
        {
            return owner.Game.HistoryFacts.Query.Deaths().Where(fact => fact.ControllerId == owner.Id && fact.DefinitionKnown &&
                Cards.FromAssetId(fact.DbfId).Class == @class);
        }

        private static void TyrTears(Controller owner, IPlayable source, int count)
        {
            var pool = ClassDeaths(owner, owner.HeroClass).GroupBy(fact => fact.DbfId).Select(group => group.First()).ToList();
            for (int i = 0; i < count && !owner.BoardZone.IsFull && pool.Count != 0; i++)
            {
                var previous = Engine.Pick(owner.Game, pool);
                pool.Remove(previous);
                Engine.Summon(owner, Cards.FromAssetId(previous.DbfId).Id, source, m => Engine.SetStats(m, 2, 2));
            }
        }

        private static void Earthen(Controller owner, IPlayable source)
        {
            Engine.Summon(owner, "TTN_900t", source);
        }

        /// <summary>Every way onto the board counts (Stoneheart King, Disciple of Amitus, resurrection, copies); a set stat
        /// line (Tyr's Tears 2/2) is applied before the summon, so this bonus goes on top of it.</summary>
        private static void EarthenSummoned(Game game, Controller owner, IPlayable golem)
        {
            int others = owner.Game.HistoryFacts.Query.Summons()
                .Count(fact => fact.ControllerId == owner.Id && fact.DefinitionKnown && fact.EntityId != golem.Id &&
                    fact.DbfId == Cards.FromId("TTN_900t").AssetId);
            for (int i = 0; i < others; i++) Engine.Enchant(golem, golem, "TTN_900e2");
        }

        private static void MorePaladin(Expansion sets)
        {
            sets.DeclareAura("TTN_854", 2);
            Play(sets, "TTN_855t", (g, c, s, t) => TyrTears(c, s, 3));
            Play(sets, "TTN_855", (g, c, s, t) => TyrTears(c, s, 4));
            Watch(sets, "TTN_856", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) => Earthen(c, s));
            Play(sets, "TTN_857", (g, c, s, t) =>
            {
                var candidates = ClassDeaths(c, c.HeroClass).Select(fact => Cards.FromAssetId(fact.DbfId)).ToArray();
                for (int atk = 2; atk <= 4 && !c.BoardZone.IsFull; atk++)
                {
                    var chosen = Engine.Pick(g, candidates.Where(card => card.ATK == atk));
                    if (chosen != null) Engine.Summon(c, chosen.Id, s);
                }
            });
            Death(sets, "TTN_900", (g, c, s, t) => Earthen(c, s));
            Watch(sets, "TTN_900t", TriggerType.AFTER_SUMMON, TriggerSource.SELF, (g, c, s, t) => EarthenSummoned(g, c, s));
            sets.Script("TTN_900e2", new Power { Enchant = new Enchant(Engine.Fx("Attack_N", 2), Engine.Fx("Health_N", 2)) });
            Watch(sets, "TTN_907", TriggerType.TURN_END, TriggerSource.FRIENDLY, (g, c, s, t) =>
            {
                if (((Minion)s).NumAttacksThisTurn == 0) Engine.Draw(c, 2);
            });
        }

        private static void MorePriest(Expansion sets)
        {
            sets.Keyword("TTN_401");
            DeckDiscover(sets, "TTN_430", card => card is Minion, (g, c, s, card) => Engine.CopyToHand(c, s, card));
            DeckDiscover(sets, "TTN_430t", card => card is Minion, (g, c, s, card) =>
            {
                Engine.CopyToHand(c, s, card);
                Engine.CopyToHand(c, s, card);
            });
            Play(sets, "TTN_441", (g, c, s, t) =>
            {
                var original = Engine.Pick(g, c.HandZone.OfType<Minion>());
                if (original == null) return;
                Engine.Run(new TransformCopyTask(), g, c, s, original);
                Engine.SetStats(s, 8, 8);
            });
            Death(sets, "TTN_481", (g, c, s, t) =>
            {
                foreach (var played in g.HistoryFacts.Query.Plays().Where(fact => fact.ControllerId == c.Id &&
                    fact.CardType == CardType.MINION && fact.OriginKnown && !fact.StartedInDeck && fact.DefinitionKnown &&
                    fact.DbfId != s.Card.AssetId))
                {
                    if (c.BoardZone.IsFull) break;
                    Engine.Summon(c, Cards.FromAssetId(played.DbfId).Id, s);
                }
            });
            Death(sets, "TTN_482", (g, c, s, t) =>
            {
                if (c.DeckZone.IsFull) return;
                int level = s[CardRules.StudentLevel] + 1;
                var copy = Engine.Create(c, s.Card);
                copy[CardRules.StudentLevel] = level;
                Engine.Stats(copy, level * 3, level * 3);
                Generic.ShuffleIntoDeck(c, s, copy);
            });
            Discover(sets, "TTN_484", (g, c) => Cards.All.Where(card => card.Class == CardClass.PRIEST &&
                card.Type == CardType.MINION && card.Rarity == Rarity.LEGENDARY && card.Collectible && card.Implemented &&
                card[Expansion.Titan] == 0 && !Engine.Pool(g, candidate => candidate.Id == card.Id).Any()).ToArray(),
                (g, c, s, pick) => Take(c, pick), true);
            Play(sets, "TTN_485", (g, c, s, t) =>
            {
                var pool = Engine.Pool(g, card => card.Type == CardType.MINION);
                foreach (var minion in c.HandZone.OfType<Minion>().ToArray())
                {
                    int cost = minion.Cost;
                    var replacement = Engine.Pick(g, pool.Where(card => card.Cost == cost + 3));
                    if (replacement != null)
                    {
                        var transformed = Generic.ChangeEntityBlock(c, minion, replacement, true);
                        Engine.Cost(transformed, cost, set: true);
                    }
                }
            });
            var heal = new CustomTask((g, c, s, t, stack) =>
            {
                var recipient = (ICharacter)t;
                stack.Number = Math.Max(0, HealingRules.Amount((IPlayable)s, 8) - recipient.Damage);
                Engine.Heal((IPlayable)s, recipient, 8);
            });
            var offer = new DiscoverThenContinueTask((g, c, s, stack) => stack.Number <= 0 ? new Card[0] :
                Offer(g, Engine.Pool(g, card => card.Cost == stack.Number && SameClass(card, c))));
            sets.Script("TTN_745", new Power
            {
                PowerTask = new DecisionSpellTask("titans/grace", heal, offer,
                    new CustomTask((g, c, s, t, stack) => Take(c, Engine.Picked(stack))))
            }, Target);
            Play(sets, "YOG_300", (g, c, s, t) => c[CardRules.ConvertHeal]++);
            Watch(sets, "YOG_520", TriggerType.DEATH, TriggerSource.MINIONS_EXCEPT_SELF, (g, c, s, t) =>
            {
                var dead = t;
                if (dead == null || !dead.Card.IsRace(Race.UNDEAD)) return;
                Engine.Damage(s, c.Opponent.Hero, 2);
                Engine.GiveRandom(c, card => card.Class == CardClass.PRIEST && IsSchool(card, 6));
            });
        }
    }
}
