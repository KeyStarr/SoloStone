using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Core Death Knight originals (RLK_*, 12 collectible cards in set 1810) and all
    /// 19 LEG_RLK_* Legacy mirrors (18 in set 1635 + LEG_RLK_067 in set 1810).
    /// Adapted from OpenHS-Server (commit 0907834, LegacyCardsGenHs.cs, AGPL-3.0).
    /// </summary>
    internal static class LegacyCoreDeathKnightCards
    {
        internal static readonly (string MirrorId, int MirrorDbfId, string BaseId)[] Mirrors =
        {
            // 7 existing bases (WildDeathKnightCards.cs + CoreDeathKnightCards.cs)
            ("LEG_RLK_034", 113185, "RLK_034"),
            ("LEG_RLK_039", 121788, "RLK_039"),
            ("LEG_RLK_067", 113187, "RLK_067"),
            ("LEG_RLK_071", 113199, "RLK_071"),
            ("LEG_RLK_077", 113186, "RLK_077"),
            ("LEG_RLK_705", 113191, "RLK_705"),
            ("LEG_RLK_752", 113195, "RLK_752"),
            // 12 new bases below
            ("LEG_RLK_079", 121787, "RLK_079"),
            ("LEG_RLK_082", 130593, "RLK_082"),
            ("LEG_RLK_085", 113201, "RLK_085"),
            ("LEG_RLK_101", 113190, "RLK_101"),
            ("LEG_RLK_115", 113197, "RLK_115"),
            ("LEG_RLK_125", 113196, "RLK_125"),
            ("LEG_RLK_224", 113198, "RLK_224"),
            ("LEG_RLK_226", 113194, "RLK_226"),
            ("LEG_RLK_710", 113193, "RLK_710"),
            ("LEG_RLK_715", 113188, "RLK_715"),
            ("LEG_RLK_744", 130583, "RLK_744"),
            ("LEG_RLK_753", 113189, "RLK_753"),
        };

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

            // [RLK_079] Noxious Cadaver — Battlecry: Deal 2 damage to an enemy and your hero.
            Reg(78641, "RLK_079", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_IF_AVAILABLE] = 0,
                    [PlayReq.REQ_ENEMY_TARGET] = 0
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new DamageTask(2, EntityType.TARGET),
                        new DamageTask(2, EntityType.HERO))
                };
            });

            // [RLK_082] Deathbringer Saurfang — Taunt. Deathrattle: Return this to your hand. It costs Health instead of Mana.
            Reg(78644, "RLK_082", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.HandZone.IsFull) return;
                    IPlayable back = Entity.FromCard(c, s.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    if (Generic.AddHandPhase.Invoke(c, back) && back is Playable returned)
                        CostRules.AddPaymentOverride(returned, CostPaymentKind.Health);
                })
            });

            // [RLK_085] Lord Marrowgar — Battlecry: Raise ALL of your Corpses as 1/1 Risen Golems with Rush.
            // For each that can't fit, give one +2/+2.
            Reg(79480, "RLK_085", card =>
            {
                card.PoweredUpWhen(CanSpend1Corpse);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!g.EnableCorpses) return;
                        int available = CorpseRules.Available(c);
                        if (available <= 0) return;
                        int spent = CorpseRules.SpendUpTo(c, available);
                        Card golemCard = Cards.FromId("RLK_085t");
                        var summoned = new List<Minion>();
                        for (int i = 0; i < spent && !c.BoardZone.IsFull; i++)
                        {
                            var golem = (Minion)Entity.FromCard(c, golemCard,
                                new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                            Generic.SummonBlock.Invoke(g, golem, -1, s);
                            if (golem.Zone == c.BoardZone) summoned.Add(golem);
                        }
                        int overflow = spent - summoned.Count;
                        for (int i = 0; i < overflow && summoned.Count > 0; i++)
                        {
                            var live = summoned.Where(m => m.Zone == c.BoardZone && !m.IsDead).ToArray();
                            if (live.Length == 0) break;
                            var pick = live.Length == 1 ? live[0] : live[g.Random.Next(live.Length)];
                            if (live.Length > 1) g.OnRandomHappened(true);
                            Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_085e"), (IPlayable)s, pick, 0, 0, 0);
                        }
                    })
                };
            });
            Reg(86736, "RLK_085t");
            Reg(79481, "RLK_085e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.AttackHealth_N(2))
            });

            // [RLK_101] Defrost — Draw a card. Spend 2 Corpses to draw another.
            Reg(79569, "RLK_101", card =>
            {
                card.PoweredUpWhen(CanSpend2Corpses);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        // Authored Frost draw impact branches on logical CARDTYPE before draw SHOW;
                        // target the caster's hero so the impact lands on the portrait in both seats (#989).
                        if (g.History) g.PowerHistory.Add(new PowerHistoryMetaData
                        {
                            Type = MetaDataType.TARGET, Info = new List<int> { c.Hero.Id }
                        });
                        Generic.Draw(c);
                        if (g.EnableCorpses && CorpseRules.TrySpend(c, 2, s))
                            Generic.Draw(c);
                    })
                };
            });

            // [RLK_115] Repulsive Gargantuan — Enemy characters can't be healed.
            // Checked in SpellDamageRules.PreventsHealing via BoardZone.AnyInteractable.
            Reg(80021, "RLK_115", card => SpellDamageRules.DeclareEnemyHealingBlocker(card));

            // [RLK_125] Obliterate — Destroy a minion. Deal 3 damage to your hero.
            Reg(82088, "RLK_125", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    [PlayReq.REQ_TARGET_TO_PLAY] = 0,
                    [PlayReq.REQ_MINION_TARGET] = 0
                });
                card.Power = new Power
                {
                    PowerTask = ComplexTask.Create(
                        new DestroyTask(EntityType.TARGET),
                        new DamageTask(3, EntityType.HERO))
                };
            });

            // [RLK_224] Overseer Frigidara — Battlecry: Draw 2 spells. If they're both Frost spells, deal 2 damage to all enemies.
            Reg(86732, "RLK_224", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var drawn = new List<IPlayable>(2);
                    for (int i = 0; i < 2; i++)
                    {
                        var spells = c.DeckZone.OfType<Spell>().ToArray();
                        if (spells.Length == 0) break;
                        var pick = spells.Length == 1 ? spells[0] : spells[g.Random.Next(spells.Length)];
                        if (spells.Length > 1) g.OnRandomHappened(true);
                        int before = c.HandZone.Count;
                        Generic.Draw(c, pick);
                        if (c.HandZone.Count > before) drawn.Add(pick);
                    }
                    if (drawn.Count == 2 && drawn.All(p => p.Card[GameTag.SPELL_SCHOOL] == 3))
                        new DamageTask(2, EntityType.ENEMIES).Process(g, c, s, t, stack);
                })
            });

            // [RLK_226] Ymirjar Deathbringer — Taunt. Deathrattle: Spend 3 Corpses to summon a 3/3 Risen Ymirjar with Taunt.
            Reg(86735, "RLK_226", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!g.EnableCorpses || c.BoardZone.IsFull || !CorpseRules.TrySpend(c, 3, s)) return;
                    Generic.SummonBlock.Invoke(g, (Minion)Entity.FromCard(c, Cards.FromId("RLK_226t"),
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }), -1, s);
                })
            });
            Reg(91360, "RLK_226t");

            // [RLK_710] Rimefang Sword — After your hero attacks, reduce the Cost of a spell in your hand by (1).
            Reg(80649, "RLK_710", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var spells = c.HandZone.Where(p => p is Spell).ToArray();
                        if (spells.Length == 0) return;
                        var pick = spells.Length == 1 ? spells[0] : spells[g.Random.Next(spells.Length)];
                        if (spells.Length > 1) g.OnRandomHappened(true);
                        Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_710e"), (IPlayable)s, pick, 0, 0, 0);
                    })
                }
            });
            Reg(96196, "RLK_710e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.ReduceCost(1))
            });

            // [RLK_715] Runeforging — Draw a weapon. Spend a Corpse to reduce its Cost by (1).
            Reg(80736, "RLK_715", card =>
            {
                card.PoweredUpWhen(CanSpend1Corpse);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var weapons = c.DeckZone.OfType<Weapon>().ToArray();
                        if (weapons.Length == 0) return;
                        var pick = weapons.Length == 1 ? weapons[0] : weapons[g.Random.Next(weapons.Length)];
                        if (weapons.Length > 1) g.OnRandomHappened(true);
                        int before = c.HandZone.Count;
                        Generic.Draw(c, pick);
                        if (c.HandZone.Count > before && g.EnableCorpses && CorpseRules.TrySpend(c, 1, s))
                            Generic.AddEnchantmentBlock(g, Cards.FromId("RLK_710e"), (IPlayable)s, pick, 0, 0, 0);
                    })
                };
            });

            // [RLK_744] Stitched Giant — Costs (1) less for each Corpse you've spent this game.
            Reg(82072, "RLK_744", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Controller[GameTag.CORPSES_SPENT_THIS_GAME])
            });

            // [RLK_753] Bonedigger Geist — Battlecry: Spend a Corpse to gain +1/+2.
            Reg(82269, "RLK_753", card =>
            {
                card.PoweredUpWhen(CanSpend1Corpse);
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!g.EnableCorpses || !CorpseRules.TrySpend(c, 1, s)) return;
                        if (s is Minion m)
                        {
                            m.AttackDamage += 1;
                            m.BaseHealth += 2;
                        }
                    })
                };
            });

            foreach (var mirror in Mirrors)
                Reg(mirror.MirrorDbfId, mirror.MirrorId);
        }

        private static bool CanSpend1Corpse(IPlayable source) =>
            source.Game.EnableCorpses && CorpseRules.Available(source.Controller) >= 1;

        private static bool CanSpend2Corpses(IPlayable source) =>
            source.Game.EnableCorpses && CorpseRules.Available(source.Controller) >= 2;
    }
}
