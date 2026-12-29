using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Conditions;
using SabberStoneCore.EffectSystem;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    // Doom in the Tomb (October 2019 solo Tavern Brawl, Weeks 1 & 2, TB_TempleOutrun_* + TB_HeadlessHorseman_*;
    // https://hearthstone.wiki.gg/wiki/Doom_in_the_Tomb_(Tavern_Brawl)).
    // Week 1: 5 E.V.I.L. villains vs 7 Tombs of Terror bosses + Headless Horseman.
    // Week 2: all 9 heroes (5 E.V.I.L. + 4 Explorers) vs 7 alternate Tombs of Terror bosses + Headless Horseman.
    // All 14 Tombs route boss Hero Powers are reused directly from TombsBosses1..3.cs; 6/9 player Hero Powers are reused
    // from BlackrockCrashCards, DalaranHeist, and TombsHeroes. None of these event cards are collectible.
    public static class DoomInTheTombCards
    {
        private const int ScytheKillsKey = 19041;

        internal static readonly string[] DoomTreasurePool =
        {
            "TB_TempleOutrun_Lender", "TB_TempleOutrun_EC", "TB_TempleOutrun_ECov", "TB_TempleOutrun_DALA_719",
            "ULDA_001", "ULDA_004", "ULDA_006", "ULDA_008", "ULDA_012", "ULDA_013", "ULDA_034", "ULDA_035",
            "ULDA_036", "ULDA_040", "ULDA_041", "ULDA_043", "ULDA_044", "ULDA_110", "ULDA_111", "ULDA_112",
            "ULDA_113", "ULDA_114", "ULDA_115", "ULDA_118", "ULDA_202", "ULDA_301", "ULDA_306", "ULDA_307",
            "ULDA_403", "ULDA_406", "ULDA_407", "ULDA_503",
        };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // ---------------------------------------------------------------- Playable heroes (5 E.V.I.L. + 4 Explorers)
            register(59533, "TB_TempleOutrun_BoomH", Plain);
            register(59536, "TB_TempleOutrun_LazulH", Plain);
            register(59537, "TB_TempleOutrun_TogwaggleH", Plain);
            register(59535, "TB_TempleOutrun_Hagatha", Plain);
            register(59538, "TB_TempleOutrun_RafaamH", Plain);
            register(59388, "TB_TempleOutrun_Brann", Plain);
            register(59386, "TB_TempleOutrun_Finley", Plain);
            register(59385, "TB_TempleOutrun_Reno", Plain);
            register(59387, "TB_TempleOutrun_Elise", Plain);

            // ---------------------------------------------------------------- Route boss hero cards (14 Tombs bosses)
            // Week 1: Ichabod -> Isiset -> Setesh -> Totally Normal Jar -> Colossus of the Sun -> Ammunae -> Zafarr
            register(59439, "TB_TempleOutrun_Ichabod", Plain);
            register(59432, "TB_TempleOutrun_Isiset", Plain);
            register(59435, "TB_TempleOutrun_Setesh", Plain);
            register(59427, "TB_TempleOutrun_Jar", Plain);
            register(59437, "TB_TempleOutrun_Colossus", Plain);
            register(59434, "TB_TempleOutrun_Ammunae", Plain);
            register(59431, "TB_TempleOutrun_Zafarr", Plain);
            // Week 2: Pillager Drasar -> Kham -> Trap Room -> Octosari -> Lich Baz'hial -> Kasmut -> Sothis
            register(59441, "TB_TempleOutrun_Pillager", Plain);
            register(59424, "TB_TempleOutrun_Kham", Plain);
            register(59425, "TB_TempleOutrun_TrapRoom", Plain);
            register(59429, "TB_TempleOutrun_Octosari", Plain);
            register(59426, "TB_TempleOutrun_LichBazhial", Plain);
            register(59430, "TB_TempleOutrun_Kasmut", Plain);
            register(59438, "TB_TempleOutrun_Sothis", Plain);

            // ---------------------------------------------------------------- Rafaam: Master Schemer (2)
            // [TB_EVILBRM_RafaamHeroPower2] Discover a card that was played this turn. Replay immediately with random targets.
            register(59617, "TB_EVILBRM_RafaamHeroPower2", card =>
            {
                ISimpleTask replay = new CustomTask((g, c, s, t, stack) =>
                {
                    var chosen = stack?.Playables?.FirstOrDefault();
                    if (chosen?.Card == null || g.State == State.COMPLETE) return;
                    if (chosen.Card.Type == CardType.MINION && c.BoardZone.IsFull) return;
                    var copy = Entity.FromCard(c, chosen.Card, new EntityData {
                        { GameTag.CREATOR, s.Id }, { GameTag.DISPLAYED_CREATOR, s.Id }
                    });
                    if (copy is IPlayable playable)
                    {
                        c.SetasideZone.Add(playable);
                        AutoPlayRules.Play(playable, s, battlecry: true);
                    }
                });

                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var played = c.CardsPlayedThisTurn
                            .Where(cd => cd != null && cd.Implemented)
                            .Distinct(CardIdentity.Comparer)
                            .ToList();
                        var offers = DuelsCards.PickDistinct(g, played, 3).ToArray();
                        if (offers.Length == 0) return;
                        if (Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.STACK, offers, replay) && c.Choice != null)
                            g.Facts.MarkDiscover(c.Choice);
                    })
                };
                Plain(card);
            });

            // ---------------------------------------------------------------- Madame Lazul: Leap of Fate -> Return Fateful
            // [TB_TempleOutrun_Lazul_HP] (1): Summon a 1/1 copy of a Deathrattle minion from your deck.
            // Switches to TB_TempleOutrun_Lazul_HP3 (Return Fateful) when no Deathrattle minions remain in deck.
            ISimpleTask checkLazulSwitch = new CustomTask((g, c, s, t, stack) =>
            {
                if (!(s is HeroPower power) || c.Hero.HeroPower != power) return;
                if (!c.DeckZone.Any(e => e is Minion m && (m.HasDeathrattle || m.Card.Deathrattle)))
                    AdventureHeroPowers.Replace(c, power, Cards.FromId("TB_TempleOutrun_Lazul_HP3"));
            });

            register(59610, "TB_TempleOutrun_Lazul_HP", card =>
            {
                // CardDefs tags this Hero Power with DEATHRATTLE=1 because its text mentions Deathrattle; clear it
                // so CardPowerWiringProof does not treat it as a miswired minion Deathrattle.
                card.Tags[GameTag.DEATHRATTLE] = 0;
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var pool = c.DeckZone.OfType<Minion>().Where(m => m.HasDeathrattle || m.Card.Deathrattle).ToList();
                        if (pool.Count == 0)
                        {
                            if (s is HeroPower hp && c.Hero.HeroPower == hp)
                                AdventureHeroPowers.Replace(c, hp, Cards.FromId("TB_TempleOutrun_Lazul_HP3"));
                            return;
                        }
                        if (!c.BoardZone.IsFull)
                        {
                            Minion picked = pool[Pick(g, pool.Count)];
                            if (DuelsCards.Summon(c, picked.Card, s) is Minion copy)
                                new AddEnchantmentTask("ULDA_BOSS_47e", EntityType.TARGET).Process(g, c, s, copy, stack);
                        }
                    }),
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.DRAW) { TriggerSource = TriggerSource.FRIENDLY, SingleTask = checkLazulSwitch },
                        new Trigger(TriggerType.TURN_START) { SingleTask = checkLazulSwitch })
                };
                Plain(card);
            });

            // [TB_TempleOutrun_Lazul_HP3] Return Fateful (1): Summon a friendly Deathrattle minion that died this game.
            register(59629, "TB_TempleOutrun_Lazul_HP3", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        var dead = c.GraveyardZone.OfType<Minion>().Where(m => m.Card.Deathrattle).ToList();
                        if (dead.Count == 0) return;
                        Minion picked = dead[Pick(g, dead.Count)];
                        DuelsCards.Summon(c, picked.Card, s);
                    })
                };
                Plain(card);
            });

            // ---------------------------------------------------------------- King Togwaggle: Fool's Gold (2)
            // [TB_TempleOutrun_Toggwaggle_HP] Reduce the cost of a random card in your hand to (0).
            register(59557, "TB_TempleOutrun_Toggwaggle_HP", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.HandZone.Count == 0) return;
                        var targetCard = c.HandZone[Pick(g, c.HandZone.Count)];
                        Generic.AddEnchantmentBlock(g, Cards.FromId("TB_TempleOutrun_TogwaggleHPe"), (IPlayable)s, targetCard, 0, 0, 0);
                    })
                };
                Plain(card);
            });
            register(59611, "TB_TempleOutrun_TogwaggleHPe", card =>
            {
                card.Power = new Power { Enchant = new Enchant(Effects.SetCost(0)) };
                Plain(card);
            });

            // ---------------------------------------------------------------- Headless Horseman (Round 8 Final Boss)
            register(59464, "TB_TempleOutrunHHorsema", Plain);
            register(59531, "TB_TempleOutrun_HHnoHead", Plain);

            // [TB_TempleOutrun_HHHead] Headless Horseman's Head (10 Mana 3/35):
            // Friendly hero is Immune. End of turn: Fireball (deal 2 damage to a random enemy).
            // Death of the Head destroys the headless Horseman hero via TB_HeadlessHorseman_HP1's standing DEATH trigger.
            register(59530, "TB_TempleOutrun_HHHead", card =>
            {
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.HERO, Effects.Immune),
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var targets = new List<ICharacter>();
                            if (!c.Opponent.Hero.IsDead && !c.Opponent.Hero.IsImmune)
                                targets.Add(c.Opponent.Hero);
                            targets.AddRange(c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.IsImmune));
                            if (targets.Count == 0) return;
                            targets[Pick(g, targets.Count)].TakeDamage((IPlayable)s, 2);
                        })
                    }
                };
                Plain(card);
            });

            // [TB_HeadlessHorseman_HP1] Slash (3): Deal 2 damage randomly split among all enemies.
            // Standing triggers:
            //   1) Turn 1 start vs Phase 1 Horseman -> MISSION_EVENT 100 (VO_HeadlessHorseman_Male_Human_HHIntro_02).
            //   2) When TB_TempleOutrun_HHHead dies -> destroy TB_TempleOutrun_HHnoHead to end the match.
            register(46914, "TB_HeadlessHorseman_HP1", card =>
            {
                card.Power = new Power
                {
                    PowerTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 2),
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.TURN_START)
                        {
                            EitherTurn = true,
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                if (g.Turn == 1 && c.Hero.Card.Id == "TB_TempleOutrunHHorsema")
                                    g[GameTag.MISSION_EVENT] = 100;
                            })
                        },
                        new Trigger(TriggerType.DEATH)
                        {
                            TriggerSource = TriggerSource.MINIONS,
                            EitherTurn = true,
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                if (g.CurrentEventData?.EventSource?.Card?.Id != "TB_TempleOutrun_HHHead"
                                    && g.CurrentEventData?.EventTarget?.Card?.Id != "TB_TempleOutrun_HHHead"
                                    && t?.Card?.Id != "TB_TempleOutrun_HHHead") return;
                                Hero horseman = c.Hero.Card.Id == "TB_TempleOutrun_HHnoHead" ? c.Hero
                                    : c.Opponent.Hero.Card.Id == "TB_TempleOutrun_HHnoHead" ? c.Opponent.Hero
                                    : c.Hero;
                                horseman.IsImmune = false;
                                horseman.ToBeDestroyed = true;
                                horseman.Damage += Math.Max(1, horseman.Health);
                            })
                        }
                    )
                };
                BossRules.MarkStandingTrigger(card);
                Plain(card);
            });

            // [TB_HeadlessHorseman_002] Sinister Squashling (2 Mana 2/2):
            // After this minion attacks, destroy it and deal 3 damage to all enemies.
            register(46913, "TB_HeadlessHorseman_002", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.SELF,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!(s is Minion squashling) || squashling.Zone?.Type != Zone.PLAY) return;
                            squashling.ToBeDestroyed = true;
                            new DamageTask(3, EntityType.ENEMIES).Process(g, c, squashling, null, stack);
                        })
                    }
                };
                Plain(card);
            });

            // [TB_HeadlessHorseman_003] Pulsing Pumpkin (5 Mana 0/3):
            // At the start of your turn, destroy this and summon 2 Sinister Squashlings.
            register(46929, "TB_HeadlessHorseman_003", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!(s is Minion pumpkin) || pumpkin.Zone?.Type != Zone.PLAY) return;
                            c.BoardZone.Remove(pumpkin);
                            c.GraveyardZone.Add(pumpkin);
                            for (int i = 0; i < 2; i++)
                                DuelsCards.Summon(c, Cards.FromId("TB_HeadlessHorseman_002"), pumpkin);
                        })
                    }
                };
                Plain(card);
            });

            // [TB_HeadlessHorseman_005] Spectral Steed (6 Mana 5/5):
            // Minions attacking this have a 50% chance to attack a different character.
            register(46957, "TB_HeadlessHorseman_005", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.ATTACK)
                    {
                        TriggerSource = TriggerSource.SELF_AS_TARGET,
                        EitherTurn = true,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            var attack = g.CurrentEventData;
                            if (!(attack?.EventSource is Minion attacker) || !(attack.EventTarget is ICharacter current)) return;
                            if (attacker.Controller == c || current != s) return;
                            var enemy = attacker.Controller.Opponent;
                            var others = new List<ICharacter>();
                            if (enemy.Hero != current && !enemy.Hero.IsDead) others.Add(enemy.Hero);
                            others.AddRange(enemy.BoardZone.Interactable.Where(m => m != current && !m.IsDead));
                            if (others.Count == 0) return;
                            g.OnRandomHappened(true);
                            if (g.Random.Next(2) == 0) return;
                            var wrong = others[g.Random.Next(others.Count)];
                            g.ProposedDefender = wrong.Id;
                            attack.EventTarget = wrong;
                            attack.ForgetfulRedirected = true;
                        })
                    }
                };
                Plain(card);
            });

            // [TB_HeadlessHorseman_s004] Fiery Burst (3): Deal 2 damage to all enemies.
            register(46953, "TB_HeadlessHorseman_s004", card =>
            {
                card.Power = new Power { PowerTask = new DamageTask(2, EntityType.ENEMIES, true) };
                Plain(card);
            });

            // [TB_HeadlessHorseman_s005] Fear (7): Destroy all enemy minions with 4 or less Attack.
            register(46956, "TB_HeadlessHorseman_s005", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var m in c.Opponent.BoardZone.Interactable.Where(m => m.AttackDamage <= 4).ToArray())
                            m.ToBeDestroyed = true;
                    })
                };
                Plain(card);
            });

            // ---------------------------------------------------------------- Doom-specific Treasures
            // [TB_TempleOutrun_Lender] Best Friend Forever (1 Mana 1/1 Charge, Taunt):
            // Battlecry: Combines with other Friends (absorbs all other copies from hand and deck, gains +1/+1 for each,
            // and draws a replacement card for each copy absorbed from hand). Lasts FOREVER (cross-run persistence in LocalProfile).
            register(59580, "TB_TempleOutrun_Lender", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion self) || self.Zone?.Type != Zone.PLAY) return;
                        var handCopies = c.HandZone.OfType<Minion>().Where(e => e != self && e.Card.Id == "TB_TempleOutrun_Lender").ToList();
                        var deckCopies = c.DeckZone.OfType<Minion>().Where(e => e != self && e.Card.Id == "TB_TempleOutrun_Lender").ToList();
                        int handCount = handCopies.Count;
                        int total = handCount + deckCopies.Count;
                        if (total == 0) return;

                        int bonusAtk = 0, bonusHp = 0;
                        foreach (var copy in handCopies)
                        {
                            bonusAtk += Math.Max(1, copy.AttackDamage);
                            bonusHp += Math.Max(1, copy.Health);
                            c.HandZone.Remove(copy);
                            c.SetasideZone.Add(copy);
                        }
                        foreach (var copy in deckCopies)
                        {
                            bonusAtk += Math.Max(1, copy.AttackDamage);
                            bonusHp += Math.Max(1, copy.Health);
                            c.DeckZone.Remove(copy);
                            c.SetasideZone.Add(copy);
                        }

                        Generic.AddEnchantmentBlock(g, Cards.FromId("ULDA_BOSS_03e"), (IPlayable)s, self, bonusAtk, bonusHp, 0);

                        for (int i = 0; i < handCount; i++)
                            Generic.Draw(c);
                    })
                };
                Plain(card);
            });

            // [TB_TempleOutrun_DALA_719] Soulreaper's Scythe (5 Mana 6/2 Weapon):
            // Deathrattle: Summon all minions killed by this weapon this run.
            register(59702, "TB_TempleOutrun_DALA_719", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                    {
                        TriggerSource = TriggerSource.HERO,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (!(s is Weapon w) || c.Hero.Weapon != w) return;
                            if (g.CurrentEventData?.EventTarget is Minion defender && (defender.IsDead || defender.ToBeDestroyed || defender.Health <= 0))
                                PayloadRules.StoreCard(c, ScytheKillsKey, defender.Card, 0);
                        })
                    },
                    DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var entry in PayloadRules.Entries(c, ScytheKillsKey).ToArray())
                        {
                            if (c.BoardZone.IsFull) break;
                            DuelsCards.Summon(c, entry.Card, s);
                        }
                    })
                };
                Plain(card);
            });

            // [TB_TempleOutrun_EC] Ethereal Contract (0 Mana Spell):
            // Your next card costs (0) and is removed from your Dungeon Deck.
            register(59527, "TB_TempleOutrun_EC", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) => Generic.AddEnchantmentBlock(g, Cards.FromId("TB_TempleOutrun_ECe"), (IPlayable)s, c.Hero, 0, 0, 0))
                };
                Plain(card);
            });
            register(59525, "TB_TempleOutrun_ECe", card =>
            {
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.HAND, Effects.SetCost(0)),
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (g.CurrentEventData?.EventSource is IPlayable played && played.Card.Id != "TB_TempleOutrun_EC")
                            {
                                RunDeckRules.Remove(c, played);
                                if (s is Enchantment ench) ench.Remove();
                            }
                        })
                    }
                };
                Plain(card);
            });
            register(59526, "TB_TempleOutrun_ECo", card =>
            {
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.HAND, Effects.SetCost(0))
                    {
                        Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL)
                    },
                    Enchant = new Enchant() { IsOneTurnEffect = true }
                };
                Plain(card);
            });

            // [TB_TempleOutrun_ECov] Ethereal Covenant (1 Mana Spell):
            // Cards played this turn cost (0) and are removed from your Dungeon Deck.
            register(59548, "TB_TempleOutrun_ECov", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) => Generic.AddEnchantmentBlock(g, Cards.FromId("TB_TempleOutrun_ECovo"), (IPlayable)s, c.Hero, 0, 0, 0))
                };
                Plain(card);
            });
            register(59549, "TB_TempleOutrun_ECovo", card =>
            {
                card.Power = new Power
                {
                    Enchant = new Enchant() { IsOneTurnEffect = true },
                    Aura = new Aura(AuraType.HAND, Effects.SetCost(0)),
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (g.CurrentEventData?.EventSource is IPlayable played && played.Card.Id != "TB_TempleOutrun_ECov")
                                RunDeckRules.Remove(c, played);
                        })
                    }
                };
                Plain(card);
            });

            // [TB_TempleOutrun_Treasure_Reno1] Look What I Found! (3 Mana Spell): Discover a Treasure.
            register(59551, "TB_TempleOutrun_Treasure_Reno1", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var pool = DoomTreasurePool
                            .Select(id => Cards.TryFromId(id, out var cd) ? cd : null)
                            .Where(cd => cd != null && cd.Implemented)
                            .ToList();
                        var offers = DuelsCards.PickDistinct(g, pool, 3).ToArray();
                        if (offers.Length == 0) return;
                        if (Generic.CreateChoiceCards(c, s, null, ChoiceType.GENERAL, ChoiceAction.HAND, offers, null) && c.Choice != null)
                            g.Facts.MarkDiscover(c.Choice);
                    })
                };
                Plain(card);
            });
        }

        internal static bool TryPreventHorsemanLethal(Hero target, int damage)
        {
            if (target == null || damage <= 0 || target.Card.Id != "TB_TempleOutrunHHorsema") return false;
            if (damage < target.Health + target.Armor) return false;
            var c = target.Controller;
            var g = c.Game;
            HeroSwapRules.ReplacePhaseHero(c, Cards.FromId("TB_TempleOutrun_HHnoHead"),
                Cards.FromId("TB_HeadlessHorseman_HP1"), 1);
            AdventureHeroPowers.Activate(c);
            if (c.BoardZone.IsFull)
            {
                var victim = c.BoardZone.LastInteractable;
                if (victim != null)
                {
                    c.BoardZone.Remove(victim);
                    c.GraveyardZone.Add(victim);
                }
            }
            if (!c.BoardZone.IsFull)
                DuelsCards.Summon(c, Cards.FromId("TB_TempleOutrun_HHHead"), c.Hero);
            g.AuraUpdate();
            g[GameTag.MISSION_EVENT] = 101;
            return true;
        }

        private static int Pick(Game game, int count)
        {
            if (count <= 1) return 0;
            game.OnRandomHappened(true);
            return game.Random.Next(count);
        }

        internal static void Plain(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
        }
    }
}
