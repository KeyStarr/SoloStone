using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// "LEG_" Wild printings. These are the re-released legacy printings of 31 collectible cards (Core 2021 CS3,
    /// March of the Lich King RLK and Titans TTN). The client ships each under a distinct collector dbf/id whose data
    /// already lives in the card facts; this module gives each one its behaviour and admits it to the Wild pool without
    /// touching the Standard (violet-hold) corpus. Where a printing is identical to an already-scripted card the effect
    /// is reproduced here (the upstream modules register under their own ids and some are Standard-only, so the LEG id
    /// cannot simply borrow a finished power).
    /// </summary>
    internal static class LegCards
    {
        internal static readonly string[] CollectibleIds =
        {
            "LEG_CS3_001", "LEG_CS3_013", "LEG_CS3_015", "LEG_CS3_017", "LEG_CS3_028", "LEG_CS3_031",
            "LEG_CS3_032", "LEG_CS3_033", "LEG_CS3_034", "LEG_CS3_036", "LEG_CS3_037",
            "LEG_RLK_034", "LEG_RLK_039", "LEG_RLK_067", "LEG_RLK_071", "LEG_RLK_077", "LEG_RLK_079",
            "LEG_RLK_082", "LEG_RLK_085", "LEG_RLK_101", "LEG_RLK_115", "LEG_RLK_125", "LEG_RLK_224",
            "LEG_RLK_226", "LEG_RLK_705", "LEG_RLK_710", "LEG_RLK_715", "LEG_RLK_744", "LEG_RLK_752",
            "LEG_RLK_753", "LEG_TTN_908"
        };

        private const string WhelpToken = "ds1_whelptoken";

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

            // ---- Tokens and enchantments ----
            Register(62849, "CS3_001e", GuardianLegacy);
            Register(62861, "CS3_001e2", GuardianLegacyPass);
            Register(64466, "CS3_017e", card => OneTurnEnchant(card, Effects.Attack_N(3)));
            Register(86736, "RLK_085t");                                  // Risen Golem: 1/1 Rush (printed)
            Register(79481, "RLK_085e", card => Enchant(card, Effects.AttackHealth_N(2)));
            Register(91360, "RLK_226t");                                  // Risen Ymirjar: 3/3 Taunt (printed)
            Register(91991, "RLK_753e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(2)));
            Register(96196, "RLK_710e", card => Enchant(card, Effects.ReduceCost(1)));
            Register(91990, "RLK_715e", card => Enchant(card, Effects.ReduceCost(1)));
            Register(96918, "TTN_908e", CrusaderAuraEnchant);
            Register(96919, "TTN_908e2", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(1)));

            // ---- Mage ----
            // Aegwynn, the Guardian: Spell Damage +2. Deathrattle: The next minion you draw inherits these powers.
            Register(113180, "LEG_CS3_001", card =>
            {
                card.SetPrintedSpellPower(2);
                card.Power = new Power { DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    Generic.AddEnchantmentBlock(g, Cards.FromId("CS3_001e2"), (IPlayable)s, c)) };
            });

            // ---- Priest ----
            // Shadowed Spirit: Deathrattle: Deal 3 damage to the enemy hero.
            Register(113182, "LEG_CS3_013", card => card.Power = new Power
                { DeathrattleTask = new DamageTask(3, EntityType.OP_HERO) });

            // ---- Hunter ----
            // Selective Breeder: Battlecry: Discover a copy of a Beast in your deck.
            Register(113351, "LEG_CS3_015", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/LEG_CS3_015/v1",
                    new DiscoverThenContinueTask(BeastDeckOffers),
                    new CustomTask(CopyDiscoveredToHand))
            });

            // ---- Demon Hunter ----
            // Gan'arg Glaivesmith: Outcast: Give your hero +3 Attack this turn.
            Register(130584, "LEG_CS3_017", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (OutcastRules.PlayedFromEdge((IPlayable)s))
                        new AddEnchantmentTask("CS3_017e", EntityType.HERO).Process(g, c, s, t, stack);
                })
            });

            // ---- Priest spell ----
            // Thrive in the Shadows: Discover a spell from your deck.
            Register(130585, "LEG_CS3_028", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("wild/LEG_CS3_028/v1",
                    new DiscoverThenContinueTask(SpellDeckOffers),
                    new CustomTask(CopyDiscoveredToHand))
            });

            // ---- Neutral legendaries ----
            // Alexstrasza the Life-Binder: Battlecry: Choose a character. Friendly: restore 8 Health. Enemy: deal 8.
            Register(113183, "LEG_CS3_031", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(t is ICharacter character) || character.IsDead) return;
                    var task = character.Controller == c
                        ? (ISimpleTask)new HealTask(8, EntityType.TARGET)
                        : new DamageTask(8, EntityType.TARGET, spellDmg: false);
                    task.Process(g, c, s, t, stack);
                }));
            });

            // Onyxia the Broodmother: At the end of each turn, fill your board with 1/1 Whelps.
            Register(120581, "LEG_CS3_032", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask(FillWithWhelps)
                }
            });

            // Ysera the Dreamer: Battlecry: Add one of each Dream card to your hand.
            Register(113184, "LEG_CS3_033", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                foreach (string id in DreamCards)
                {
                    if (c.HandZone.IsFull) break;
                    Generic.AddHandPhase(c, Entity.FromCard(c, Cards.FromId(id),
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                }
            })));

            // Malygos the Spellweaver: Battlecry: Draw spells until your hand is full.
            Register(120580, "LEG_CS3_034", card => Spell(card, new CustomTask(DrawSpellsUntilFull)));

            // Deathwing the Destroyer: Battlecry: Destroy all other minions. Discard a card for each destroyed.
            Register(120579, "LEG_CS3_036", card => Spell(card, new CustomTask(DeathwingDestroyer)));

            // Emerald Skytalon: Rush (printed).
            Register(113350, "LEG_CS3_037", card => card.Power = new Power());

            // ---- Death Knight ----
            // Heart Strike: Deal 3 damage to a minion. If it dies, gain a Corpse.
            Register(113185, "LEG_RLK_034", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(HeartStrike));
            });

            // Plagued Grain: Gain 4 Corpses. Shuffle four Crates into your deck.
            Register(121788, "LEG_RLK_039", card => card.Power = new Power { PowerTask = ComplexTask.Create(
                new CustomTask((g, c, s, t, stack) => CorpseRules.Gain(c, 4)),
                new AddCardTo("RLK_039t", EntityType.DECK, 4)) });

            // Corrupted Ashbringer: Lifesteal (printed).
            Register(113187, "LEG_RLK_067", card => card.Power = new Power());

            // Patchwerk: Battlecry: Destroy a random minion in your opponent's hand, deck, and battlefield.
            Register(113199, "LEG_RLK_071", card => Spell(card, new CustomTask(Patchwerk)));

            // Possessifier: Battlecry: Summon two 1/1 Fighters with Rush and Reborn.
            Register(113186, "LEG_RLK_077", card => Spell(card,
                new SummonTask("RLK_077t", 2, SummonSide.ALTERNATE)));

            // Noxious Cadaver: Battlecry: Deal 2 damage to an enemy and your hero.
            Register(121787, "LEG_RLK_079", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is ICharacter enemy && !enemy.IsDead)
                        Generic.DamageCharFunc((IPlayable)s, enemy, 2, false);
                    Generic.DamageCharFunc((IPlayable)s, c.Hero, 2, false);
                }));
            });

            // Deathbringer Saurfang: Taunt (printed). Deathrattle: Return this to your hand. It costs Health.
            Register(130593, "LEG_RLK_082", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.HandZone.IsFull || !(s is Minion dead)) return;
                    var copy = Entity.FromCard(c, dead.Card,
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    if (!Generic.AddHandPhase(c, copy)) return;
                    if (copy is Playable playable)
                        CostRules.AddPaymentOverride(playable, CostPaymentKind.Health);
                })
            });

            // Lord Marrowgar: Battlecry: Raise ALL of your Corpses as 1/1 Risen Golems with Rush. For each that
            // can't fit, give one +2/+2.
            Register(113201, "LEG_RLK_085", card => Spell(card, new CustomTask(LordMarrowgar)));

            // Defrost: Draw a card. Spend 2 Corpses to draw another.
            Register(113190, "LEG_RLK_101", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                new DrawTask().Process(g, c, s, t, stack);
                if (CorpseRules.TrySpend(c, 2, (IPlayable)s))
                    new DrawTask().Process(g, c, s, t, stack);
            })));

            // Repulsive Gargantuan: Enemy characters can't be healed. The block is enforced by a healing hook that looks
            // for a live, unsilenced copy on the healing target's opposing board (see WildEffectHooks.PreventsHealing).
            Register(113197, "LEG_RLK_115", card => card.Power = new Power());

            // Obliterate: Destroy a minion. Deal 3 damage to your hero.
            Register(113196, "LEG_RLK_125", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion victim && !victim.Untouchable && !victim.IsDead)
                        new DestroyTask(EntityType.TARGET).Process(g, c, s, t, stack);
                    Generic.DamageCharFunc((IPlayable)s, c.Hero, 3, false);
                }));
            });

            // Overseer Frigidara: Battlecry: Draw 2 spells. If both are Frost, deal 2 damage to all enemies.
            Register(113198, "LEG_RLK_224", card => Spell(card, new CustomTask(OverseerFrigidara)));

            // Ymirjar Deathbringer: Taunt (printed). Deathrattle: Spend 3 Corpses to summon a 3/3 Risen Ymirjar with Taunt.
            Register(113194, "LEG_RLK_226", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (CorpseRules.TrySpend(c, 3, (IPlayable)s))
                        new SummonTask("RLK_226t").Process(g, c, s, null, stack);
                })
            });

            // Graveyard Shift: Summon two 1/1 Zombies with Reborn.
            Register(113191, "LEG_RLK_705", card => Spell(card,
                new SummonTask("RLK_705t", 2)));

            // Rimefang Sword: After your hero attacks, reduce the Cost of a spell in your hand by (1).
            Register(113193, "LEG_RLK_710", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    OwnerCondition = new SelfCondition(p => p == p.Controller.Hero.Weapon),
                    SingleTask = new CustomTask(ReduceRandomSpellCost)
                }
            });

            // Runeforging: Draw a weapon. Spend a Corpse to reduce its Cost by (1).
            Register(113188, "LEG_RLK_715", card => Spell(card, new CustomTask(Runeforging)));

            // Stitched Giant: Costs (1) less for each Corpse you've spent this game.
            Register(130583, "LEG_RLK_744", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Controller[GameTag.CORPSES_SPENT_THIS_GAME])
            });

            // Rime Sculptor: Battlecry: Summon two 2/1 Rime Elementals with "Deathrattle: Deal 2 damage to a random enemy."
            Register(113195, "LEG_RLK_752", card => Spell(card,
                new SummonTask("RLK_907t", 2, SummonSide.ALTERNATE)));

            // Bonedigger Geist: Battlecry: Spend a Corpse to gain +1/+2.
            Register(113189, "LEG_RLK_753", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                if (CorpseRules.TrySpend(c, 1, (IPlayable)s))
                    Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_753e"), (IPlayable)s, (IPlayable)s);
            })));

            // ---- Paladin ----
            // Crusader Aura: Whenever a friendly minion attacks, give it +2/+1. Lasts 3 turns.
            Register(130586, "LEG_TTN_908", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_908e"), (IPlayable)s, c, 3))));

            // A live Repulsive Gargantuan blocks all healing to the opposing side's characters.
            WildEffectHooks.PreventsHealing = target =>
                target.Controller.Opponent.BoardZone.AnyInteractable(m =>
                    m.Card.Id == "LEG_RLK_115" && !m.IsSilenced);
        }

        private static readonly string[] DreamCards = { "DREAM_01", "DREAM_02", "DREAM_03", "DREAM_04", "DREAM_05" };

        // ---- small configuration helpers ----

        private static void Spell(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void Enchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) };

        private static void OneTurnEnchant(Card card, IEffect effect) =>
            card.Power = new Power { Enchant = new Enchant(effect) { IsOneTurnEffect = true } };

        // Aegwynn's inherited power: Spell Damage +2 and the Deathrattle that passes the legacy on again.
        private static void GuardianLegacy(Card card) => card.Power = new Power
        {
            Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2)),
            DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                Generic.AddEnchantmentBlock(g, Cards.FromId("CS3_001e2"), (IPlayable)s, c))
        };

        // Controller enchant: the next minion you draw inherits the Guardian's Legacy, then this is consumed.
        private static void GuardianLegacyPass(Card card) => card.Power = new Power
        {
            Trigger = new Trigger(TriggerType.DRAW)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                Condition = new SelfCondition(draw => draw is Minion && draw.Zone == draw.Controller.HandZone),
                RemoveAfterTriggered = true,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion drawn)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("CS3_001e"), (IPlayable)s, drawn);
                })
            }
        };

        // Controller enchant: the +2/+1 on attack, expiring after three owner turns.
        private static void CrusaderAuraEnchant(Card card) => card.Power = new Power
        {
            Trigger = new MultiTrigger(
                new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventSource is Minion attacker && attacker.Controller == c
                            && attacker.Zone == c.BoardZone && !attacker.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("TTN_908e2"), (IPlayable)s, attacker);
                    })
                },
                new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (--s[GameTag.TAG_SCRIPT_DATA_NUM_1] <= 0) ((Enchantment)s).Remove();
                    })
                })
        };

        // ---- card effect bodies ----

        private static void FillWithWhelps(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            for (int i = 0; i < 7 && !controller.BoardZone.IsFull; i++)
                new SummonTask(WhelpToken).Process(game, controller, source, null, new TaskStack());
        }

        private static void DrawSpellsUntilFull(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            while (!controller.HandZone.IsFull && !controller.Hero.IsDead && game.State == State.RUNNING)
            {
                var spells = controller.DeckZone.OfType<Spell>().ToArray();
                if (spells.Length == 0) break;
                if (spells.Length > 1) game.OnRandomHappened(true);
                var pick = spells.Length == 1 ? spells[0] : spells[game.Random.Next(spells.Length)];
                var drawn = Generic.Draw(controller, pick);
                if (drawn == null || drawn.Zone != controller.HandZone) break;
            }
        }

        private static void DeathwingDestroyer(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var victims = controller.BoardZone.Interactable.Concat(controller.Opponent.BoardZone.Interactable)
                .Where(m => m != source && !m.IsDead && !m.Untouchable && !m.ToBeDestroyed).ToArray();
            foreach (var victim in victims) victim.Destroy();
            game.DeathProcessingAndAuraUpdate();
            for (int i = 0; i < victims.Length && controller.HandZone.Count > 0; i++)
                ComplexTask.DiscardRandomCard(1).Process(game, controller, source, null, new TaskStack());
        }

        private static void HeartStrike(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(target is Minion victim) || victim.IsDead) return;
            new DamageTask(3, EntityType.TARGET, true).Process(game, controller, source, target, stack);
            if (victim.IsDead) CorpseRules.Gain(controller, 1);
        }

        private static void Patchwerk(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var enemy = controller.Opponent;
            var fromHand = PickMinion(game, enemy.HandZone.OfType<Minion>().ToArray());
            var fromDeck = PickMinion(game, enemy.DeckZone.OfType<Minion>().ToArray());
            var fromBoard = PickMinion(game, enemy.BoardZone.Interactable.Where(m => !m.IsDead).ToArray());
            var destroyOffBoard = new MoveToGraveYard(EntityType.TARGET, destroy: true);
            if (fromHand?.Zone == enemy.HandZone) destroyOffBoard.Process(game, controller, source, fromHand, stack);
            if (fromDeck?.Zone == enemy.DeckZone) destroyOffBoard.Process(game, controller, source, fromDeck, stack);
            if (fromBoard?.Zone == enemy.BoardZone && !fromBoard.Untouchable && !fromBoard.IsDead)
                new DestroyTask(EntityType.TARGET).Process(game, controller, source, fromBoard, stack);
        }

        private static Minion PickMinion(Game game, Minion[] candidates)
        {
            if (candidates.Length == 0) return null;
            game.OnRandomHappened(true);
            return candidates[game.Random.Next(candidates.Length)];
        }

        private static void LordMarrowgar(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            int corpses = CorpseRules.Available(controller);
            if (corpses <= 0 || !CorpseRules.TrySpend(controller, corpses, (IPlayable)source)) return;

            int remaining = corpses;
            for (; remaining > 0 && !controller.BoardZone.IsFull; remaining--)
                new SummonTask("RLK_085t").Process(game, controller, source, null, new TaskStack());

            var golems = controller.BoardZone.Interactable.Where(m => m.Card.Id == "RLK_085t" && !m.IsDead).ToArray();
            for (int i = 0; i < remaining && golems.Length > 0; i++)
                Generic.AddEnchantmentBlock(game, Cards.FromId("RLK_085e"), (IPlayable)source, golems[i % golems.Length]);
        }

        private static void OverseerFrigidara(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var drawn = new List<Spell>();
            for (int i = 0; i < 2 && !controller.HandZone.IsFull; i++)
            {
                var spells = controller.DeckZone.OfType<Spell>().Where(sp => !drawn.Contains(sp)).ToArray();
                if (spells.Length == 0) break;
                if (spells.Length > 1) game.OnRandomHappened(true);
                var pick = spells.Length == 1 ? spells[0] : spells[game.Random.Next(spells.Length)];
                if (Generic.Draw(controller, pick) is Spell sp && sp.Zone == controller.HandZone) drawn.Add(sp);
            }
            if (drawn.Count == 2 && drawn.All(sp => sp.Card[GameTag.SPELL_SCHOOL] == 3)) // Frost
                new DamageTask(2, EntityType.ENEMIES, spellDmg: false).Process(game, controller, source, null, new TaskStack());
        }

        private static void ReduceRandomSpellCost(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var spells = controller.HandZone.Where(p => p is Spell).ToArray();
            if (spells.Length == 0) return;
            if (spells.Length > 1) game.OnRandomHappened(true);
            var pick = spells.Length == 1 ? spells[0] : spells[game.Random.Next(spells.Length)];
            Generic.AddEnchantmentBlock(game, Cards.FromId("RLK_710e"), (IPlayable)source, pick);
        }

        private static void Runeforging(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            var weapons = controller.DeckZone.OfType<Weapon>().ToArray();
            if (weapons.Length == 0) return;
            if (weapons.Length > 1) game.OnRandomHappened(true);
            var pick = weapons.Length == 1 ? weapons[0] : weapons[game.Random.Next(weapons.Length)];
            if (Generic.Draw(controller, pick) is Weapon drawn && drawn.Zone == controller.HandZone
                && CorpseRules.TrySpend(controller, 1, (IPlayable)source))
                Generic.AddEnchantmentBlock(game, Cards.FromId("RLK_715e"), (IPlayable)source, drawn);
        }

        // ---- Discover-from-deck helpers ----

        private static Card[] BeastDeckOffers(Game game, Controller controller, IEntity source, TaskStack stack)
        {
            var beasts = controller.DeckZone.OfType<Minion>().Where(m => m.IsRace(Race.BEAST))
                .GroupBy(m => m.Card.Identity).Select(g => g.First().Card).ToArray();
            if (beasts.Length == 0) return Array.Empty<Card>();
            if (beasts.Length > 3) game.OnRandomHappened(true);
            return beasts.OrderBy(_ => game.Random.Next()).Take(Math.Min(3, beasts.Length)).ToArray();
        }

        private static Card[] SpellDeckOffers(Game game, Controller controller, IEntity source, TaskStack stack)
        {
            var spells = controller.DeckZone.OfType<Spell>()
                .GroupBy(sp => sp.Card.Identity).Select(g => g.First().Card).ToArray();
            if (spells.Length == 0) return Array.Empty<Card>();
            if (spells.Length > 3) game.OnRandomHappened(true);
            return spells.OrderBy(_ => game.Random.Next()).Take(Math.Min(3, spells.Length)).ToArray();
        }

        private static void CopyDiscoveredToHand(Game game, Controller controller, IEntity source, IPlayable target, TaskStack stack)
        {
            if (!(stack?.Playables?.FirstOrDefault() is IPlayable chosen) || controller.HandZone.IsFull) return;
            Generic.AddHandPhase(controller, Entity.FromCard(controller, chosen.Card,
                new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id }));
        }
    }
}
