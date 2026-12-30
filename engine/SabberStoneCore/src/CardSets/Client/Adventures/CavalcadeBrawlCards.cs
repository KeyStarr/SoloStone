using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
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
    // A Cavalcade of Brawls! (100th Tavern Brawl; https://hearthstone.wiki.gg/wiki/A_Cavalcade_of_Brawls!),
    // implementing the 8 non-Warrior classes (Warrior / Banana Brawl! intentionally excluded):
    //   Druid   — Idols of Azeroth (30x Raven Idol)
    //   Hunter  — Randomonium (random Hunter/Neutral cards; hand costs randomized each turn)
    //   Mage    — Too Many Portals! (23x Unstable Portal + 7 random Mage spells)
    //   Paladin — 'Servant of Yogg-Saron' Tryouts (30 random minions; playing a minion casts a random spell)
    //   Priest  — Cloneball! (4 copies each of 7 random Legendaries + Offensive Play drawn on turns 1, 3, 5)
    //   Rogue   — Valeera's Bag of Burgled Spells (30 random spells; casting a spell summons a same-Cost minion)
    //   Shaman  — Party Portals! (30 portals + starting Mediva reducing portal costs by 1 + Party Portal! Partygoers)
    //   Warlock — ShiftCon (20x Shifter Zerus + 10 random Warlock spells)
    // None of the brawl-exclusive tokens/enchantments are collectible and all stay out of legacy random pools.
    public static class CavalcadeBrawlCards
    {
        public static readonly IReadOnlyList<string> MedivaIds = new[] { "KARA_13_15", "KARA_13_16", "KARA_13_17" };
        public static readonly IReadOnlyList<string> PartygoerIds = new[] { "KARA_13_19", "KARA_13_20", "KARA_13_22", "KARA_13_23" };

        private static readonly HashSet<string> PortalCardIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "GVG_003",          // Unstable Portal
            "KAR_073",          // Maelstrom Portal
            "KAR_075",          // Moonglade Portal
            "KAR_076",          // Firelands Portal
            "KAR_077",          // Silvermoon Portal
            "KAR_091",          // Ironforge Portal
            "TB_KaraPortal_001",// Party Portal!
        };

        // Private state tag inside CoopRules.IsInternalTag (34710..34719): tracks how many turns the Cloneball
        // Draw Offensive Play enchantment has ticked for its controller (fires on controller turns 1, 3, and 5).
        private const GameTag OffensivePlayTurnCount = (GameTag)34716;

        internal static bool IsPortalCard(Card card) =>
            card != null && (PortalCardIds.Contains(card.Id)
                || (card.Type == CardType.SPELL && card.Name != null
                    && card.Name.IndexOf("Portal", StringComparison.OrdinalIgnoreCase) >= 0));

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // =========================================================================
            // Shaman — Party Portals! (Medivas, Party Portal!, Partygoers)
            // =========================================================================
            Action<Card> mediva = card =>
            {
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                    {
                        Condition = new SelfCondition(p => IsPortalCard(p.Card))
                    }
                };
                Plain(card);
            };
            register(40644, "KARA_13_15", mediva); // Wanda Wonderhooves
            register(40645, "KARA_13_16", mediva); // Susie Sizzlesong
            register(40646, "KARA_13_17", mediva); // Mark Moonwalker

            // [KARA_13_19] Red Riding Hood (5 Mana 3/2 Taunt): Deathrattle: Enemies can't attack this turn.
            register(40648, "KARA_13_19", card =>
            {
                card.Power = new Power
                {
                    DeathrattleTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        var opponent = controller.Opponent;
                        if (opponent == null) return;
                        var targets = new List<IPlayable>();
                        if (opponent.Hero != null && !opponent.Hero.IsDead) targets.Add(opponent.Hero);
                        targets.AddRange(opponent.BoardZone.Interactable.Where(m => !m.IsDead));
                        foreach (var enemy in targets)
                            new AddEnchantmentTask("KARA_13_19e", EntityType.TARGET).Process(game, controller, source, enemy);
                    })
                };
                Plain(card);
            });

            // [KARA_13_19e] Saddened: Can't attack this turn.
            register(40965, "KARA_13_19e", card =>
            {
                card.Power = new Power
                {
                    Enchant = new Enchant(new Effect(GameTag.CANT_ATTACK, EffectOperator.SET, 1)),
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        EitherTurn = true,
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            if (source is Enchantment enchant)
                            {
                                if (enchant.Target is IEntity entity) enchant.Power.Enchant?.RemoveEffect(entity);
                                enchant.Remove();
                            }
                        })
                    }
                };
                Plain(card);
            });
            register(40966, "TB_KaraPortal_003", Plain);

            // [KARA_13_20] Party Elemental (3 Mana 3/2): Comes with a party! (Summons two 3/2 Party Elementals.)
            register(40649, "KARA_13_20", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new SummonTask("TB_KaraPortals_003", 2)
                };
                Plain(card);
            });
            register(41125, "TB_KaraPortals_003", Plain);

            // [KARA_13_22] Mime (5 Mana 5/6): Always silenced.
            register(40651, "KARA_13_22", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (source is Minion mime) mime[GameTag.SILENCED] = 1;
                    })
                };
                Plain(card);
            });

            // [KARA_13_23] Romulo (5 Mana 3/4): At the end of your turn, restore 3 Health to your hero.
            register(40686, "KARA_13_23", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        SingleTask = new HealTask(3, EntityType.HERO)
                    }
                };
                Plain(card);
            });

            // [TB_KaraPortal_001] Party Portal! (3 Mana Spell): Summon a random Partygoer.
            register(40847, "TB_KaraPortal_001", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (controller.BoardZone.IsFull) return;
                        string pickId = PartygoerIds[Pick(game, PartygoerIds.Count)];
                        Minion summoned = (Minion)Entity.FromCard(controller, Cards.FromId(pickId));
                        Generic.SummonBlock(game, summoned, -1, source);
                        if (pickId == "KARA_13_20")
                        {
                            for (int i = 0; i < 2 && !controller.BoardZone.IsFull; i++)
                            {
                                Minion buddy = (Minion)Entity.FromCard(controller, Cards.FromId("TB_KaraPortals_003"));
                                Generic.SummonBlock(game, buddy, -1, summoned);
                            }
                        }
                        else if (pickId == "KARA_13_22")
                        {
                            summoned[GameTag.SILENCED] = 1;
                        }
                    })
                };
                Plain(card);
            });

            // [TB_KaraPortal_002] Call Mediva (2 Mana Spell): Summon a random Mediva.
            register(40961, "TB_KaraPortal_002", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        if (controller.BoardZone.IsFull) return;
                        string pickId = MedivaIds[Pick(game, MedivaIds.Count)];
                        Minion medivaMinion = (Minion)Entity.FromCard(controller, Cards.FromId(pickId));
                        Generic.SummonBlock(game, medivaMinion, -1, source);
                    })
                };
                Plain(card);
            });

            // =========================================================================
            // Priest — Cloneball! (Offensive Play + Facilitated + Draw Offensive Play)
            // =========================================================================
            register(39858, "TB_Superfriends001", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((game, controller, source, target, stack) =>
                    {
                        var enchant = Enchantment.GetInstance(controller, source as IPlayable ?? controller.Hero, controller.Hero, Cards.FromId("TB_Superfriends001e"));
                        enchant.Power.Aura?.Activate(enchant);
                        enchant.Power.Trigger?.Activate(enchant);
                        game.AuraUpdate();
                    })
                };
                Plain(card);
            });

            register(39881, "TB_Superfriends001e", card =>
            {
                card.Power = new Power
                {
                    Aura = new Aura(AuraType.HAND, Effects.ReduceCost(3))
                    {
                        Condition = new SelfCondition(p => p.Card.Type == CardType.MINION && p.Card.Rarity == Rarity.LEGENDARY)
                    },
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                    {
                        TriggerSource = TriggerSource.MINIONS,
                        Condition = new SelfCondition(p => p is Minion m && m.Card.Rarity == Rarity.LEGENDARY),
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            if (!(target is Minion played) || played.Card.Rarity != Rarity.LEGENDARY) return;
                            var active = controller.Hero.AppliedEnchantments?
                                .Where(e => e.Card.Id == "TB_Superfriends001e")
                                .ToList();
                            if (active == null || active.Count == 0) return;
                            // Consume all stacked Offensive Play charges once and discount every other copy of this Legendary.
                            int totalDiscount = active.Count * 3;
                            foreach (var e in active)
                                e.Remove();
                            foreach (var copy in controller.HandZone.Concat(controller.DeckZone).OfType<Playable>())
                            {
                                if (copy.Id != played.Id && copy.Card.IsSameCardAs(played.Card))
                                    CostRules.AddModifier(copy, EffectOperator.SUB, totalDiscount);
                            }
                            game.AuraUpdate();
                        })
                    }
                };
                Plain(card);
            });

            register(39895, "TB_Superfriends002e", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            int myTurn = source[OffensivePlayTurnCount] + 1;
                            source[OffensivePlayTurnCount] = myTurn;
                            if (myTurn != 1 && myTurn != 3 && myTurn != 5) return;
                            if (controller.HandZone.IsFull) return;
                            var inDeck = controller.DeckZone.FirstOrDefault(c => c.Card.Id == "TB_Superfriends001");
                            if (inDeck != null)
                            {
                                controller.DeckZone.Remove(inDeck);
                                Generic.AddHandPhase(controller, inDeck);
                            }
                            else
                            {
                                new AddCardTo("TB_Superfriends001", EntityType.HAND, 1).Process(game, controller, source, null);
                            }
                        })
                    }
                };
                Plain(card);
            });

            // =========================================================================
            // Paladin — 'Servant of Yogg-Saron' Tryouts
            // =========================================================================
            register(39957, "TB_YoggServant_Enchant", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                    {
                        TriggerSource = TriggerSource.MINIONS,
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            new CastRandomSpellTask().Process(game, controller, source, null);
                        })
                    }
                };
                Plain(card);
            });

            // =========================================================================
            // Rogue — Valeera's Bag of Burgled Spells
            // =========================================================================
            register(45370, "TB_100th_001", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        Condition = new SelfCondition(p => p is Spell),
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            if (!(target is Spell spell) || controller.BoardZone.IsFull) return;
                            int desiredCost = Math.Max(0, spell.Card.Cost);
                            var pool = Cards.RandomPool(game, PoolDestination.Other, source, controller).All
                                .Where(c => c.Collectible && c.Type == CardType.MINION && c.Implemented && !c.HideStat)
                                .ToList();
                            if (pool.Count == 0) return;
                            var exact = pool.Where(c => c.Cost == desiredCost).ToList();
                            if (exact.Count == 0)
                            {
                                int closest = pool.Min(c => Math.Abs(c.Cost - desiredCost));
                                exact = pool.Where(c => Math.Abs(c.Cost - desiredCost) == closest).ToList();
                            }
                            Card picked = exact[Pick(game, exact.Count)];
                            Minion summoned = (Minion)Entity.FromCard(controller, picked);
                            Generic.SummonBlock(game, summoned, -1, source);
                        })
                    }
                };
                Plain(card);
            });

            // =========================================================================
            // Hunter — Randomonium (hand cost randomization at start of each turn)
            // =========================================================================
            register(54478, "TB_RandomHand_ench", card =>
            {
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START)
                    {
                        SingleTask = new CustomTask((game, controller, source, target, stack) =>
                        {
                            CavalcadeBrawlRules.RandomizeHandCosts(game, controller);
                        })
                    }
                };
                Plain(card);
            });
        }

        private static int Pick(Game game, int count)
        {
            int index = game.Random.Next(count);
            game.OnRandomHappened(true);
            return index;
        }

        private static void Plain(Card card)
        {
            card.Implemented = true;
            card.ExcludeFromLegacyRandomPools = true;
        }
    }

    // Shared deck generator and encounter setup for A Cavalcade of Brawls! (8 non-Warrior classes).
    public static class CavalcadeBrawlRules
    {
        public static readonly IReadOnlyList<CardClass> SupportedClasses = new[]
        {
            CardClass.DRUID,
            CardClass.HUNTER,
            CardClass.MAGE,
            CardClass.PALADIN,
            CardClass.PRIEST,
            CardClass.ROGUE,
            CardClass.SHAMAN,
            CardClass.WARLOCK,
        };

        public static string BaseHeroForClass(CardClass heroClass) => heroClass switch
        {
            CardClass.DRUID => "HERO_06",
            CardClass.HUNTER => "HERO_05",
            CardClass.MAGE => "HERO_08",
            CardClass.PALADIN => "HERO_04",
            CardClass.PRIEST => "HERO_09",
            CardClass.ROGUE => "HERO_03",
            CardClass.SHAMAN => "HERO_02",
            CardClass.WARLOCK => "HERO_07",
            _ => throw new ArgumentOutOfRangeException(nameof(heroClass), "Unsupported Cavalcade class: " + heroClass)
        };

        public static bool IsSupportedClass(CardClass heroClass) => SupportedClasses.Contains(heroClass);

        // Deck-building / global-twist Start-of-Game Legendaries that should never roll into random Cavalcade decks
        // (Whizbang/Zayle deck-replacers and Cho'gall, Twilight Chieftain which injects a TITANS Anomaly over the brawl).
        private static readonly HashSet<string> DeckBuilderExcluded = new HashSet<string>(StringComparer.Ordinal)
        {
            "YOG_530", // Cho'gall, Twilight Chieftain
            "BOT_914", // Whizbang the Wonderful
            "DAL_800", // Zayle, Shadow Cloak
            "TOY_700", // Splendiferous Whizbang
        };

        public static List<string> BuildDeck(CardClass heroClass, Random rng, Func<string, bool> allowCard = null)
        {
            if (rng == null) throw new ArgumentNullException(nameof(rng));
            if (!IsSupportedClass(heroClass))
                throw new ArgumentOutOfRangeException(nameof(heroClass), "Unsupported Cavalcade class: " + heroClass);

            var poolPolicy = OfflinePoolPolicy.Load();
            bool Allowed(Card card) =>
                card != null && card.Collectible && card.Implemented && !card.HideStat
                && poolPolicy.AllowsCard(card)
                && !GenerationBans.DraftExcluded(card)
                && !DeckBuilderExcluded.Contains(card.Id)
                && !card.Tags.ContainsKey(GameTag.SIDEQUEST)
                && (allowCard == null || allowCard(card.Id));

            var deck = new List<string>(30);
            switch (heroClass)
            {
                case CardClass.DRUID:
                    // Idols of Azeroth: 30x Raven Idol.
                    for (int i = 0; i < 30; i++) deck.Add("LOE_115");
                    return deck;

                case CardClass.MAGE:
                    // Too Many Portals!: 23x Unstable Portal + 7 random Mage spells.
                    for (int i = 0; i < 23; i++) deck.Add("GVG_003");
                    var mageSpells = Cards.All.Where(c => Allowed(c) && c.Type == CardType.SPELL
                        && c.Class == CardClass.MAGE && c.Id != "GVG_003")
                        .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToList();
                    AddRandomPicks(deck, mageSpells, 7, rng, "CS2_029");
                    return deck;

                case CardClass.WARLOCK:
                    // ShiftCon: 20x Shifter Zerus + 10 random Warlock spells.
                    for (int i = 0; i < 20; i++) deck.Add("OG_123");
                    var warlockSpells = Cards.All.Where(c => Allowed(c) && c.Type == CardType.SPELL
                        && c.Class == CardClass.WARLOCK)
                        .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToList();
                    AddRandomPicks(deck, warlockSpells, 10, rng, "CS2_057");
                    return deck;

                case CardClass.SHAMAN:
                    // Party Portals!: 30 Karazhan & Party Portals.
                    AddCopies(deck, "TB_KaraPortal_001", 8); // Party Portal!
                    AddCopies(deck, "KAR_073", 5);           // Maelstrom Portal
                    AddCopies(deck, "KAR_077", 5);           // Silvermoon Portal
                    AddCopies(deck, "KAR_091", 4);           // Ironforge Portal
                    AddCopies(deck, "KAR_075", 4);           // Moonglade Portal
                    AddCopies(deck, "KAR_076", 4);           // Firelands Portal
                    return deck;

                case CardClass.PRIEST:
                    // Cloneball!: 7 distinct random Legendaries (4 copies each = 28) + 2 Offensive Play in deck
                    // (TB_Superfriends002e guarantees Offensive Play on turns 1, 3, and 5).
                    var legendaries = Cards.All.Where(c => Allowed(c) && c.Type == CardType.MINION
                        && c.Rarity == Rarity.LEGENDARY
                        && (c.Class == CardClass.PRIEST || c.Class == CardClass.NEUTRAL))
                        .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToList();
                    var pickedLegends = PickDistinct(legendaries, 7, rng);
                    foreach (Card legend in pickedLegends)
                        AddCopies(deck, legend.Id, 4);
                    AddCopies(deck, "TB_Superfriends001", 2);
                    while (deck.Count < 30) deck.Add("TB_Superfriends001");
                    return deck;

                case CardClass.PALADIN:
                    // 'Servant of Yogg-Saron' Tryouts: 30 random Paladin & Neutral minions.
                    var paladinMinions = Cards.All.Where(c => Allowed(c) && c.Type == CardType.MINION
                        && (c.Class == CardClass.PALADIN || c.Class == CardClass.NEUTRAL))
                        .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToList();
                    AddRandomPicks(deck, paladinMinions, 30, rng, "CS2_182");
                    return deck;

                case CardClass.ROGUE:
                    // Valeera's Bag of Burgled Spells: 30 random spells from any class.
                    var allSpells = Cards.All.Where(c => Allowed(c) && c.Type == CardType.SPELL
                        && c.Class != CardClass.NEUTRAL)
                        .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToList();
                    AddRandomPicks(deck, allSpells, 30, rng, "CS2_072");
                    return deck;

                case CardClass.HUNTER:
                    // Randomonium: 30 random Hunter & Neutral cards (weighted toward Hunter class cards).
                    var hunterClass = Cards.All.Where(c => Allowed(c) && c.Class == CardClass.HUNTER
                        && (c.Type == CardType.MINION || c.Type == CardType.SPELL || c.Type == CardType.WEAPON))
                        .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToList();
                    var neutrals = Cards.All.Where(c => Allowed(c) && c.Class == CardClass.NEUTRAL
                        && c.Type == CardType.MINION)
                        .OrderBy(c => c.Id, StringComparer.Ordinal).Distinct(CardIdentity.Comparer).ToList();
                    AddRandomPicks(deck, hunterClass, 18, rng, "DS1_184");
                    AddRandomPicks(deck, neutrals, 12, rng, "CS2_182");
                    return deck;

                default:
                    throw new ArgumentOutOfRangeException(nameof(heroClass));
            }
        }

        public static void SetupEncounter(Game game, CardClass player1Class, CardClass player2Class)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            ApplyClassBrawl(game, game.Player1, player1Class);
            ApplyClassBrawl(game, game.Player2, player2Class);
            game.AuraUpdate();
        }

        private static void ApplyClassBrawl(Game game, Controller controller, CardClass heroClass)
        {
            if (controller?.Hero == null) return;
            switch (heroClass)
            {
                case CardClass.HUNTER:
                    AttachHeroEnchant(controller, "TB_RandomHand_ench");
                    break;
                case CardClass.PALADIN:
                    AttachHeroEnchant(controller, "TB_YoggServant_Enchant");
                    break;
                case CardClass.PRIEST:
                    AttachHeroEnchant(controller, "TB_Superfriends002e");
                    break;
                case CardClass.ROGUE:
                    AttachHeroEnchant(controller, "TB_100th_001");
                    break;
                case CardClass.SHAMAN:
                    if (!controller.BoardZone.IsFull)
                    {
                        string medivaId = CavalcadeBrawlCards.MedivaIds[game.Random.Next(CavalcadeBrawlCards.MedivaIds.Count)];
                        game.OnRandomHappened(true);
                        Minion mediva = (Minion)Entity.FromCard(controller, Cards.FromId(medivaId));
                        Generic.SummonBlock(game, mediva, -1, controller.Hero);
                    }
                    break;
                // Druid (Idols of Azeroth), Mage (Too Many Portals!), and Warlock (ShiftCon) are driven directly
                // by their brawl decks (Raven Idol, Unstable Portal, and Shifter Zerus).
            }
        }

        private static void AttachHeroEnchant(Controller controller, string cardId)
        {
            var enchant = Enchantment.GetInstance(controller, controller.Hero, controller.Hero, Cards.FromId(cardId));
            enchant.Power.Aura?.Activate(enchant);
            enchant.Power.Trigger?.Activate(enchant);
        }

        internal static void RandomizeHandCosts(Game game, Controller controller)
        {
            if (game == null || controller == null) return;
            foreach (Playable card in controller.HandZone.OfType<Playable>())
            {
                int baseCost = card.Card.Cost;
                if (baseCost <= 0) continue;
                int cap = Math.Min(baseCost, 10);
                int rolled = game.Random.Next(1, cap + 1);
                game.OnRandomHappened(true);
                CostRules.SetCostThisTurn(card, rolled);
            }
        }

        private static void AddCopies(List<string> deck, string cardId, int count)
        {
            for (int i = 0; i < count; i++) deck.Add(cardId);
        }

        private static void AddRandomPicks(List<string> deck, List<Card> pool, int count, Random rng, string fallback)
        {
            if (pool.Count == 0)
            {
                AddCopies(deck, fallback, count);
                return;
            }
            for (int i = 0; i < count; i++)
                deck.Add(pool[rng.Next(pool.Count)].Id);
        }

        private static List<Card> PickDistinct(List<Card> pool, int count, Random rng)
        {
            var copy = new List<Card>(pool);
            var result = new List<Card>(Math.Min(count, copy.Count));
            for (int i = 0; i < count && copy.Count > 0; i++)
            {
                int idx = rng.Next(copy.Count);
                result.Add(copy[idx]);
                copy.RemoveAt(idx);
            }
            return result;
        }
    }
}
