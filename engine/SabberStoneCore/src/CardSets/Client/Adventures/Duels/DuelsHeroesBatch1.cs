using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures.Duels
{
    /// <summary>
    /// Duels Season 0 (Wizard Duels Early Access) Heroes Batch 1:
    /// Turalyon, Stelina, Mozaki, Illucia, and Omu — heroes, Season 0 Hero Powers, and Season 0 Signature Treasures.
    /// </summary>
    public static class DuelsHeroesBatch1
    {
        internal const GameTag DestroyedByInfiniteArcane = (GameTag)35010;
        public static bool IsInternalTag(GameTag tag) => tag == DestroyedByInfiniteArcane;

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            Generic.RegisterHandChoice("PVPDR_SCH_Maget5e", (g, c, source, playable) =>
            {
                if (playable.Zone != c.SetasideZone) return false;
                // Infinite Arcane: Discover a card from your destroyed deck to draw; it costs (2) less.
                playable[DestroyedByInfiniteArcane] = 0;
                var drawn = Generic.CompleteDraw(c, c.SetasideZone.Remove(playable));
                if (drawn != null && drawn.Zone == c.HandZone)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("PVPDR_SCH_Maget5e2"), source as IPlayable, drawn);
                return true;
            });
            Generic.RegisterHandChoice("PVPDR_SCH_Warlockp2", (g, c, source, playable) =>
            {
                // Dark Arts: Look at 3 cards in your hand. Discard one, then draw a card.
                int boundId = playable[DiscoverRealRules.BoundEntity];
                if (boundId != 0 && g.IdEntityDic.TryGetValue(boundId, out var realCard) && realCard.Zone == c.HandZone)
                    Generic.DiscardBlock.Invoke(c, realCard);
                Generic.Draw(c);
                return true;
            });
            ApplyTuralyon(register);
            ApplyStelina(register);
            ApplyMozaki(register);
            ApplyIllucia(register);
            ApplyOmu(register);
        }

        // =========================================================================
        // 1. Turalyon, the Tenured (Paladin)
        // =========================================================================
        private static void ApplyTuralyon(Action<int, string, Action<Card>> register)
        {
            register(63466, "PVPDR_Hero_Turalyon", DuelsCards.Plain);

            // From Golden Light (2): Resurrect a friendly minion with 1 Health remaining.
            register(64790, "PVPDR_SCH_Paladinp1", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (c.BoardZone.IsFull) return;
                        var dead = c.GraveyardZone.OfType<Minion>().ToList();
                        var picked = DuelsCards.PickOne(g, dead);
                        if (picked == null) return;
                        var summoned = DuelsCards.Summon(c, picked.Card, s);
                        if (summoned != null && summoned.Health > 1)
                            summoned.Damage = summoned.Health - 1;
                    })
                };
                DuelsCards.Plain(card);
            });

            // Royal Greatsword (7, 5/3 weapon): After your hero attacks, summon a Legendary minion from your deck.
            register(64953, "PVPDR_SCH_Paladint1", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK) {
                        TriggerSource = TriggerSource.HERO,
                        OwnerCondition = new SelfCondition(p => p == p.Controller.Hero?.Weapon),
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (c.BoardZone.IsFull) return;
                            var legendaries = c.DeckZone.OfType<Minion>()
                                .Where(m => m.Card.Rarity == Rarity.LEGENDARY).ToList();
                            var picked = DuelsCards.PickOne(g, legendaries);
                            if (picked == null) return;
                            c.DeckZone.Remove(picked);
                            Generic.SummonBlock(g, picked, c.BoardZone.SlotCount, s);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
        }

        // =========================================================================
        // 2. Star Student Stelina (Demon Hunter)
        // =========================================================================
        private static void ApplyStelina(Action<int, string, Action<Card>> register)
        {
            register(63472, "PVPDR_Hero_Stelina", DuelsCards.Plain);

            // Infernal Strike (1): Gain +1 Attack this turn. After your hero attacks and kills a minion, get a Second Slice.
            register(64693, "PVPDR_SCH_DemonHunterp1e", card => {
                card.Power = new Power {
                    Enchant = new Enchant(Effects.Attack_N(1)) { IsOneTurnEffect = true },
                    Trigger = DuelsCards.OneTurnTrigger(new Trigger(TriggerType.AFTER_ATTACK) {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (g.CurrentEventData?.EventTarget is Minion victim
                                && (victim.IsDead || victim.ToBeDestroyed || victim.Zone == victim.Controller.GraveyardZone))
                            {
                                DuelsCards.AddToHand(c, Cards.FromId("BT_175t"), s);
                            }
                        })
                    })
                };
                DuelsCards.Plain(card);
            });
            register(64692, "PVPDR_SCH_DemonHunterp1", card => {
                card.Power = new Power { PowerTask = new AddEnchantmentTask("PVPDR_SCH_DemonHunterp1e", EntityType.HERO) };
                DuelsCards.Plain(card);
            });

            // Gift of the Legion (3): Gain +1 Attack for each minion that died this turn. Outcast: Return this to your hand.
            register(65389, "PVPDR_035e", card => DuelsCards.OneTurnEnchant(card, Effects.Attack_N(1)));
            register(63560, "PVPDR_035", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        int died = c.NumFriendlyMinionsThatDiedThisTurn + c.Opponent.NumFriendlyMinionsThatDiedThisTurn;
                        for (int i = 0; i < died; i++)
                            DuelsCards.ApplyEnchant(g, "PVPDR_035e", s, c.Hero);
                        if (s is IPlayable p && OutcastRules.PlayedFromEdge(p))
                            DuelsCards.AddToHand(c, Cards.FromId("PVPDR_035"), s);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Summoning Ritual (5): Summon 3 Demons from your deck. They are Dormant for 2 turns.
            register(65096, "PVPDR_SCH_DemonHuntert2e1", DuelsCards.Plain);
            register(65095, "PVPDR_SCH_DemonHuntert2", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        for (int i = 0; i < 3 && !c.BoardZone.IsFull; i++)
                        {
                            var demons = c.DeckZone.OfType<Minion>().Where(m => m.IsRace(Race.DEMON)).ToList();
                            var picked = DuelsCards.PickOne(g, demons);
                            if (picked == null) break;
                            c.DeckZone.Remove(picked);
                            Generic.SummonBlock(g, picked, c.BoardZone.SlotCount, s);
                            if (picked.Zone == c.BoardZone && !picked.IsDead)
                                DormantRules.Make(picked, 2, null, s);
                        }
                    })
                };
                DuelsCards.Plain(card);
            });
        }

        // =========================================================================
        // 3. Mozaki, Master Duelist (Mage)
        // =========================================================================
        private static void ApplyMozaki(Action<int, string, Action<Card>> register)
        {
            register(63538, "PVPDR_Hero_Mozaki", DuelsCards.Plain);

            // Wyrm Bolt (2): Deal $1 damage. If this kills a minion, summon a 1/3 Mana Wyrm.
            register(64250, "PVPDR_SCH_Magep3", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (!(t is ICharacter target)) return;
                        new DamageTask(1, EntityType.TARGET).Process(g, c, s, target, stack);
                        g.DeathProcessingAndAuraUpdate();
                        if (target is Minion m && (m.IsDead || m.Zone == m.Controller.GraveyardZone))
                            DuelsCards.Summon(c, Cards.FromId("NEW1_012"), s);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Elemental Learning (3): Add three random Elementals to your hand. Reduce their Cost by (2) if you played an Elemental last turn.
            register(63575, "PVPDR_042e", card => DuelsCards.Enchant(card, Effects.ReduceCost(2)));
            register(63576, "PVPDR_042", card => {
                card.PoweredUpWhen(LegacyPoweredUpRules.PlayedElementalLastTurn);
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        bool discount = s is IPlayable p && LegacyPoweredUpRules.PlayedElementalLastTurn(p);
                        var pool = DuelsCards.RandomPool(g, cardDef => cardDef.Type == CardType.MINION && cardDef.IsRace(Race.ELEMENTAL), c);
                        for (int i = 0; i < 3 && !c.HandZone.IsFull; i++)
                        {
                            var picked = DuelsCards.PickOne(g, pool);
                            if (picked == null) break;
                            var added = DuelsCards.AddToHand(c, picked, s);
                            if (discount && added != null)
                                DuelsCards.ApplyEnchant(g, "PVPDR_042e", s, added);
                        }
                    })
                };
                DuelsCards.Plain(card);
            });

            // Wand of Dueling (1, 0/3 weapon): Your Hero Power deals 1 extra damage. After each use, lose 1 Durability.
            register(64270, "PVPDR_SCH_Maget3", card => {
                card.Power = new Power {
                    Aura = new Auras.Aura(Auras.AuraType.HERO, new Effect(GameTag.HEROPOWER_DAMAGE, EffectOperator.ADD, 1)),
                    Trigger = new Trigger(TriggerType.INSPIRE) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        OwnerCondition = new SelfCondition(p => p == p.Controller.Hero?.Weapon),
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (s is Weapon w && w == c.Hero?.Weapon) w.Damage += 1;
                        })
                    }
                };
                DuelsCards.Plain(card);
            });

            // Infinite Arcane (9): Destroy your deck. Each turn, Discover a card from your destroyed deck to draw. It costs (2) less.
            register(64453, "PVPDR_SCH_Maget5e2", card => DuelsCards.Enchant(card, Effects.ReduceCost(2)));
            register(64413, "PVPDR_SCH_Maget5e", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.TURN_START) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (c.Choice != null) return;
                            var destroyed = c.SetasideZone.Where(e => e[DestroyedByInfiniteArcane] == 1).ToList();
                            if (destroyed.Count == 0) return;
                            var offers = DuelsCards.PickDistinct(g, destroyed, 3);
                            var choiceIds = offers.Select(o => o.Id).ToList();
                            if (Generic.CreateChoice(c, s, ChoiceType.GENERAL, ChoiceAction.HAND, choiceIds))
                                foreach (var offer in offers) DiscoverRealRules.PrepareDiscover(s, offer);
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
            register(64411, "PVPDR_SCH_Maget5", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        foreach (var deckCard in c.DeckZone.ToList())
                        {
                            c.DeckZone.Remove(deckCard);
                            deckCard[DestroyedByInfiniteArcane] = 1;
                            c.SetasideZone.Add(deckCard);
                        }
                        DuelsCards.ApplyEnchant(g, "PVPDR_SCH_Maget5e", s, c);
                    })
                };
                DuelsCards.Plain(card);
            });
        }

        // =========================================================================
        // 4. Mindrender Illucia (Priest)
        // =========================================================================
        private static void ApplyIllucia(Action<int, string, Action<Card>> register)
        {
            register(63470, "PVPDR_Hero_Illucia", DuelsCards.Plain);

            // Shadow Mend (2): Restore #2 Health to a character. If it's still damaged, draw a card.
            register(64700, "PVPDR_SCH_Priestp1", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (!(t is ICharacter target)) return;
                        new HealTask(2, EntityType.TARGET).Process(g, c, s, target, stack);
                        if (target.Damage > 0 && !target.IsDead) Generic.Draw(c);
                    })
                };
                DuelsCards.Plain(card);
            });

            // Fractured Spirits (6): Summon 2 copies of a minion, then Silence it.
            register(65089, "PVPDR_SCH_Priestt1", card => {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }
                });
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        if (!(t is Minion target)) return;
                        for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                            new SummonCopyTask(EntityType.TARGET).Process(g, c, s, target, stack);
                        if (!target.IsDead && target.Zone == target.Controller.BoardZone)
                            target.Silence();
                    })
                };
                DuelsCards.Plain(card);
            });
        }

        // =========================================================================
        // 5. Forest Warden Omu (Druid)
        // =========================================================================
        private static void ApplyOmu(Action<int, string, Action<Card>> register)
        {
            register(63474, "PVPDR_Hero_Omu", DuelsCards.Plain);

            // Nature's Gifts (2): Choose One - +2 Attack this turn; or Spell Damage +2 this turn.
            ChooseOneOptions.Overrides["PVPDR_SCH_Druidp3"] = new[] { "PVPDR_SCH_Druidp3s1", "PVPDR_SCH_Druidp3s3" };
            register(65224, "PVPDR_SCH_Druidp3s1e1", card => DuelsCards.OneTurnEnchant(card, Effects.Attack_N(2)));
            register(65223, "PVPDR_SCH_Druidp3s1", card => {
                card.Power = new Power { PowerTask = new AddEnchantmentTask("PVPDR_SCH_Druidp3s1e1", EntityType.HERO) };
                DuelsCards.Plain(card);
            });
            register(65227, "PVPDR_SCH_Druidp3s3e1", card => DuelsCards.OneTurnEnchant(card, new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2)));
            register(65226, "PVPDR_SCH_Druidp3s3", card => {
                card.Power = new Power { PowerTask = new AddEnchantmentTask("PVPDR_SCH_Druidp3s3e1", EntityType.CONTROLLER) };
                DuelsCards.Plain(card);
            });
            register(64252, "PVPDR_SCH_Druidp3", DuelsCards.Plain);

            // Warden's Insight (4): Choose One - Refresh your Mana Crystals; or Summon a Treant for each Mana Crystal you have.
            ChooseOneOptions.Overrides["PVPDR_SCH_Druidt2"] = new[] { "PVPDR_TEST_Will", "PVPDR_SCH_Druidt1s2" };
            register(63536, "PVPDR_TEST_Will", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        c.UsedMana = 0;
                    })
                };
                DuelsCards.Plain(card);
            });
            register(64287, "PVPDR_SCH_Druidt1s2", card => {
                card.Power = new Power {
                    PowerTask = new CustomTask((g, c, s, t, stack) => {
                        int count = c.BaseMana;
                        for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
                            DuelsCards.Summon(c, Cards.FromId("EX1_158t"), s);
                    })
                };
                DuelsCards.Plain(card);
            });
            register(64275, "PVPDR_SCH_Druidt2", DuelsCards.Plain);

            // Marvelous Mycelium (1): Discover a Choose One card, then shuffle it into your deck. It has both effects combined. Repeat 3 times.
            register(64407, "PVPDR_SCH_Druidt5", card => {
                ISimpleTask discover = new DiscoverThenContinueTask((g, c, s, stack) =>
                {
                    var pool = DuelsCards.RandomPool(g, cardDef => cardDef.ChooseOne, c);
                    return DuelsCards.PickDistinct(g, pool, 3).ToArray();
                }, DiscoverRealRules.PrepareDiscover);
                ISimpleTask shuffle = new CustomTask((g, c, s, t, stack) =>
                {
                    var chosen = stack?.Playables?.FirstOrDefault();
                    if (chosen == null) return;
                    var created = Entity.FromCard(c, chosen.Card, new EntityData {
                        { GameTag.CREATOR, s.Id },
                        { GameTag.DISPLAYED_CREATOR, s.Id },
                        { GameTag.CHOOSE_BOTH, 1 },
                        { Playable.SequentialChooseBothTag, 1 }
                    });
                    Generic.ShuffleIntoDeck(c, s as IPlayable ?? created, created, true);
                });
                card.Power = new Power {
                    PowerTask = new DecisionSpellTask("duels/PVPDR_SCH_Druidt5/v1",
                        discover, shuffle, discover, shuffle, discover, shuffle)
                };
                DuelsCards.Plain(card);
            });

            // Herding Horn (2, 0/3 weapon): After you play a Beast, summon a copy of it and lose 1 Durability.
            register(64290, "PVPDR_SCH_Druidt6", card => {
                card.Power = new Power {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD) {
                        TriggerSource = TriggerSource.FRIENDLY,
                        OwnerCondition = new SelfCondition(p => p == p.Controller.Hero?.Weapon),
                        SingleTask = new CustomTask((g, c, s, t, stack) => {
                            if (!((t ?? g.CurrentEventData?.EventSource) is Minion beast) || !beast.IsRace(Race.BEAST)) return;
                            if (c.BoardZone.IsFull) return;
                            new SummonCopyTask(EntityType.TARGET).Process(g, c, s, beast, stack);
                            if (s is Weapon w && w == c.Hero?.Weapon) w.Damage += 1;
                        })
                    }
                };
                DuelsCards.Plain(card);
            });
        }
    }
}
