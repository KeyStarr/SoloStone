using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// 2021 Core originals (CS3_*, 24 collectible cards across sets 1635 and 1810) and their
    /// 11 LEG_CS3_* Legacy mirrors (set 1635). Adapted from OpenHS-Server (commit 0907834,
    /// LegacyCardsGenHs.cs / CoreRotationsCardsGenHs.cs, AGPL-3.0) onto SoloStone native helpers.
    /// </summary>
    internal static class LegacyCore2021Cards
    {
        internal static readonly (string MirrorId, int MirrorDbfId, string BaseId)[] Mirrors =
        {
            ("LEG_CS3_001", 113180, "CS3_001"),
            ("LEG_CS3_013", 113182, "CS3_013"),
            ("LEG_CS3_015", 113351, "CS3_015"),
            ("LEG_CS3_017", 130584, "CS3_017"),
            ("LEG_CS3_028", 130585, "CS3_028"),
            ("LEG_CS3_031", 113183, "CS3_031"),
            ("LEG_CS3_032", 120581, "CS3_032"),
            ("LEG_CS3_033", 113184, "CS3_033"),
            ("LEG_CS3_034", 120580, "CS3_034"),
            ("LEG_CS3_036", 120579, "CS3_036"),
            ("LEG_CS3_037", 113350, "CS3_037"),
        };

        private static readonly string[] DreamIds = { "DREAM_01", "DREAM_02", "DREAM_03", "DREAM_04", "DREAM_05" };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            void Reg(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // Set 1635 (13 cards)
            // [CS3_002] Ritual of Doom — Destroy a friendly minion. If you had 5 or more, summon a 5/5 Demon.
            Reg(89144, "CS3_002", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_TO_PLAY] = 0,
                    [PlayReq.REQ_FRIENDLY_TARGET] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0
                });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        bool hadFive = c.BoardZone.CountInteractable() >= 5;
                        if (t is Minion m && !m.IsDead && !m.ToBeDestroyed)
                        {
                            m.Destroy();
                            g.DeathProcessingAndAuraUpdate();
                        }
                        if (hadFive && !c.BoardZone.IsFull)
                            Generic.SummonBlock.Invoke(g, (Minion)Entity.FromCard(c, Cards.FromId("CS3_002t")), -1, s);
                    })
                };
            });
            Reg(63157, "CS3_002t");

            // [CS3_003] Felsoul Jailer — Battlecry: Your opponent discards a minion. Deathrattle: Return it.
            Reg(103102, "CS3_003", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var minions = c.Opponent.HandZone.Where(p => p is Minion).ToList();
                    if (minions.Count == 0) return;
                    IPlayable victim = minions.Count == 1 ? minions[0] : minions[g.Random.Next(minions.Count)];
                    if (minions.Count > 1) g.OnRandomHappened(true);
                    PayloadRules.StoreCard(s, 1, victim.Card, PayloadPolicy.Copy | PayloadPolicy.Silence);
                    Generic.DiscardBlock.Invoke(c.Opponent, victim);
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var stored in PayloadRules.Entries(s, 1))
                    {
                        if (c.Opponent.HandZone.IsFull) break;
                        Generic.AddHandPhase.Invoke(c.Opponent, Entity.FromCard(c.Opponent, stored.Card,
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                    }
                })
            });

            // [CS3_005] Vanessa VanCleef — Combo: Add a copy of the last card your opponent played to your hand.
            Reg(103101, "CS3_005", card => card.Power = new Power
            {
                ComboTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.HandZone.IsFull) return;
                    var last = g.HistoryFacts.Query.Plays()
                        .LastOrDefault(f => f.ControllerId == c.Opponent.Id && f.DefinitionKnown);
                    if (last == null) return;
                    Card copy = Cards.FromAssetId(last.DbfId);
                    if (copy != null)
                        Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, copy,
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                })
            });

            // [CS3_008] Bloodsail Deckhand — Battlecry: The next weapon you play costs (1) less.
            Reg(103098, "CS3_008", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var actor = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("CS3_008e"));
                    CostRules.AddNextCardRule(c, cardType: CardType.WEAPON, enchantmentId: actor.Id, reduction: 1);
                })
            });
            Reg(63159, "CS3_008e", card => card.Power = new Power { Enchant = new Enchant() });

            // [CS3_009] War Cache — Add a random Warrior minion, spell, and weapon to your hand.
            Reg(89145, "CS3_009", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c).All
                        .Where(x => x.Class != CardClass.NEUTRAL && CardClassRules.IsAllowedInDeck(x, CardClass.WARRIOR)).ToArray();
                    foreach (CardType type in new[] { CardType.MINION, CardType.SPELL, CardType.WEAPON })
                    {
                        if (c.HandZone.IsFull) break;
                        var typed = pool.Where(x => x.Type == type).ToArray();
                        if (typed.Length == 0) continue;
                        var pick = typed.Length == 1 ? typed[0] : typed[g.Random.Next(typed.Length)];
                        if (typed.Length > 1) g.OnRandomHappened(true);
                        Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, pick,
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                    }
                })
            });

            // [CS3_012] Nordrassil Druid — Battlecry: The next spell you cast this turn costs (3) less.
            Reg(89146, "CS3_012", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var actor = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("CS3_012e"));
                    CostRules.AddNextCardRule(c, cardType: CardType.SPELL, expiryTurn: g.Turn, enchantmentId: actor.Id, reduction: 3);
                })
            });
            Reg(63158, "CS3_012e", card => card.Power = new Power { Enchant = new Enchant() });

            // [CS3_014] Crimson Clergy — Overheal: Draw a card.
            Reg(89147, "CS3_014", card =>
            {
                card.Power = new Power();
                HealingRules.DeclareOverheal(card, new DrawTask());
            });

            // [CS3_016] Reckoning — Secret: After an enemy minion deals 3 or more damage, destroy it.
            Reg(104221, "CS3_016", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEAL_DAMAGE)
                {
                    TriggerSource = TriggerSource.OP_MINIONS,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventNumber >= 3),
                    SingleTask = ComplexTask.Secret(new DestroyTask(EntityType.EVENT_SOURCE))
                }
            });

            // [CS3_019] Kor'vas Bloodthorn — Charge, Lifesteal. After you play a card with Outcast, return this to your hand.
            Reg(103103, "CS3_019", card =>
            {
                card.SetPrintedLifesteal(true);
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        Condition = new SelfCondition(p => p.Card[GameTag.OUTCAST] != 0),
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (s is Minion me && me.Zone == c.BoardZone && !me.IsDead && !me.ToBeDestroyed)
                                new ReturnHandTask(EntityType.SOURCE).Process(g, c, s, null);
                        })
                    }
                };
            });

            // [CS3_021] Enslaved Fel Lord — Taunt. Also damages the minions next to whomever this attacks.
            Reg(89148, "CS3_021", card =>
            {
                card.Tags[CombatRules.Cleave] = 1;
                card.Power = new Power();
            });

            // [CS3_027] Focused Will — Silence a minion, then give it +3 Health.
            Reg(103100, "CS3_027", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_TO_PLAY] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new SilenceTask(EntityType.TARGET),
                        new AddEnchantmentTask("CS3_027e", EntityType.TARGET))
                };
            });
            Reg(66961, "CS3_027e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Health_N(3))
            });

            // [CS3_029] Pursuit of Justice — Give +1 Attack to Silver Hand Recruits you summon this game.
            Reg(89149, "CS3_029", card => card.Power = new Power
            {
                PowerTask = new AddEnchantmentTask("CS3_029e", EntityType.CONTROLLER)
            });
            Reg(67000, "CS3_029e", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, "CS3_029e2") { Condition = SelfCondition.IsSilverHandRecruit }
            });
            Reg(67007, "CS3_029e2", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(1))
            });

            // [CS3_030] Warsong Outrider — Rush
            Reg(89150, "CS3_030");

            // Set 1810 (11 cards)
            // [CS3_001] Aegwynn, the Guardian — Spell Damage +2. Deathrattle: The next minion you draw inherits these powers.
            Reg(62347, "CS3_001", card => card.Power = new Power
            {
                DeathrattleTask = new AddEnchantmentTask("CS3_001e2", EntityType.CONTROLLER)
            });
            Reg(62861, "CS3_001e2", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DRAW)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        IPlayable drawn = t ?? g.CurrentEventData?.EventSource as IPlayable;
                        if (!(drawn is Minion) || !(s is Enchantment legacy)) return;
                        Generic.AddEnchantmentBlock(g, Cards.FromId("CS3_001e"), drawn, drawn, 0, 0, 0);
                        RemoveEnchantmentTask.Task.Process(g, c, legacy, null);
                    })
                }
            });
            Reg(62849, "CS3_001e", card => card.Power = new Power
            {
                Enchant = new Enchant(new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 2)),
                DeathrattleTask = new AddEnchantmentTask("CS3_001e2", EntityType.CONTROLLER)
            });

            // [CS3_013] Shadowed Spirit — Deathrattle: Deal 3 damage to the enemy hero.
            Reg(62497, "CS3_013", card => card.Power = new Power
            {
                DeathrattleTask = new DamageTask(3, EntityType.OP_HERO)
            });

            // [CS3_015] Selective Breeder — Battlecry: Discover a copy of a Beast in your deck.
            Reg(62698, "CS3_015", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("client/CS3_015/v1",
                    new DiscoverThenContinueTask(BeastDeckOffers, DiscoverRealRules.PrepareDiscover),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var chosen = stack.Playables?.LastOrDefault();
                        if (chosen == null) return;
                        Generic.RemoveFromZone(c, chosen);
                        Generic.AddHandPhase.Invoke(c, chosen);
                    }))
            });

            // [CS3_017] Gan'arg Glaivesmith — Outcast: Give your hero +3 Attack this turn.
            Reg(64465, "CS3_017", card =>
            {
                card.PoweredUpWhen(OutcastRules.AtEdge);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (OutcastRules.PlayedFromEdge((IPlayable)s))
                            Generic.AddEnchantmentBlock(g, Cards.FromId("CS3_017e"), (IPlayable)s, c.Hero);
                    })
                };
            });
            Reg(64466, "CS3_017e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.Attack_N(3)) { IsOneTurnEffect = true }
            });

            // [CS3_028] Thrive in the Shadows — Discover a spell from your deck.
            Reg(66861, "CS3_028", card => card.Power = new Power
            {
                PowerTask = new DecisionSpellTask("client/CS3_028/v1",
                    new DiscoverThenContinueTask(DiscoverEntitySource.DeckSpells, DiscoverEntityAction.Draw, markDiscover: true))
            });

            // [CS3_031] Alexstrasza the Life-Binder — Battlecry: Choose a character. If it's friendly, restore 8 Health. If it's an enemy, deal 8 damage.
            Reg(66864, "CS3_031", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0 });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is ICharacter target)) return;
                        if (target.Controller == c)
                            target.TakeHeal((IPlayable)s, 8);
                        else
                            Generic.DamageCharFunc((IPlayable)s, target, 8, false);
                    })
                };
            });

            // [CS3_032] Onyxia the Broodmother — At the end of each turn, fill your board with 1/1 Whelps.
            Reg(66866, "CS3_032", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        Card whelp = Cards.FromId("ds1_whelptoken");
                        if (whelp == null) return;
                        while (!c.BoardZone.IsFull)
                        {
                            // untouchable-ok: board-space cap check; dormants/permanents occupy board slots
                            int before = c.BoardZone.Count;
                            Generic.SummonBlock.Invoke(g, (Minion)Entity.FromCard(c, whelp), -1, s);
                            // untouchable-ok: board-space cap check; stop loop if summon made no progress
                            if (c.BoardZone.Count == before) break;
                        }
                    })
                }
            });

            // [CS3_033] Ysera the Dreamer — Battlecry: Add one of each Dream card to your hand.
            Reg(66868, "CS3_033", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (string id in DreamIds)
                    {
                        if (c.HandZone.IsFull) break;
                        Card dream = Cards.FromId(id);
                        if (dream != null)
                            Generic.AddHandPhase.Invoke(c, Entity.FromCard(c, dream,
                                new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                    }
                })
            });

            // [CS3_034] Malygos the Spellweaver — Battlecry: Draw spells until your hand is full.
            Reg(66869, "CS3_034", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    while (!c.HandZone.IsFull)
                    {
                        var spells = c.DeckZone.OfType<Spell>().ToArray();
                        if (spells.Length == 0) break;
                        var pick = spells.Length == 1 ? spells[0] : spells[g.Random.Next(spells.Length)];
                        if (spells.Length > 1) g.OnRandomHappened(true);
                        int before = c.HandZone.Count;
                        Generic.Draw(c, pick);
                        if (c.HandZone.Count == before) break;
                    }
                })
            });

            // [CS3_036] Deathwing the Destroyer — Battlecry: Destroy all other minions. Discard a card for each destroyed.
            Reg(66872, "CS3_036", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var others = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                        .Where(m => m.Id != s.Id && !m.IsDead && !m.ToBeDestroyed).ToArray();
                    int destroyed = 0;
                    foreach (Minion m in others)
                    {
                        m.Destroy();
                        destroyed++;
                    }
                    g.DeathProcessingAndAuraUpdate();
                    for (int i = 0; i < destroyed && c.HandZone.Count > 0; i++)
                    {
                        int idx = c.HandZone.Count == 1 ? 0 : g.Random.Next(c.HandZone.Count);
                        if (c.HandZone.Count > 1) g.OnRandomHappened(true);
                        Generic.DiscardBlock.Invoke(c, c.HandZone[idx]);
                    }
                })
            });

            // [CS3_037] Emerald Skytalon — Rush
            Reg(72248, "CS3_037");

            // Register mirror DBF identities; behaviour is copied in WildModules.ApplyMirrors after all sets load.
            foreach (var mirror in Mirrors)
                Reg(mirror.MirrorDbfId, mirror.MirrorId);
        }

        private static Card[] BeastDeckOffers(Game g, Controller c, IEntity source, TaskStack stack)
        {
            var beasts = c.DeckZone
                .Where(p => p is Minion && p.Card.IsRace(Race.BEAST))
                .Select(p => p.Card)
                .Distinct(CardIdentity.Comparer)
                .ToArray();
            return beasts.Length <= 3 ? beasts : beasts.ChooseNElements(3, g.Random);
        }
    }
}
