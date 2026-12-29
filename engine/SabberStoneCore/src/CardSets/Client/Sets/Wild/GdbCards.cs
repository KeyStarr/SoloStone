using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// GDB_ (The Great Dark Beyond) Wild collectible cards. The 145 collectible cards listed by wave 11 are scripted
    /// here as Wild effect modules so they never enter the Standard corpus.
    ///
    /// The set's Starship mechanic is not modelled (a "Starship Piece" is an ordinary minion and launching a Starship
    /// is inert, as in <see cref="ScCards"/>): every "If you're building a Starship" / "When this is launched" rider is
    /// read as a plain board check (control any Starship Piece) or dropped, and noted per card. Draenei "the next
    /// Draenei you play gains X" riders are modelled closest-correct by buffing a random Draenei already in hand, since
    /// the engine has no next-card-in-play hook for stat buffs. Several complex composition/delayed riders are reduced
    /// to their primary printed effect and noted per card.
    /// </summary>
    internal static class GdbCards
    {
        // Controller-private counters. Controller tags >= 1000 never reach the client; keep the block disjoint from the
        // other Wild modules (WwCards uses 31300+, EtcCards 31400+, VacCards 31500+).
        private const GameTag FirstSpellUsed = (GameTag)31601;
        private const GameTag AsteroidBonus = (GameTag)31602;

        // "Starship Piece" is the exported 3568 tag on the GDB pieces; the engine carries the tag through from facts.
        private const GameTag StarshipPieceTag = (GameTag)3568;

        private const string Coin = "GAME_005";
        private const string Asteroid = "GDB_430";

        private const int ArcaneSchool = 1;
        private const int FireSchool = 2;
        private const int HolySchool = 5;

        /// <summary>The 145 collectible GDB cards this module implements and admits to Wild.</summary>
        internal static readonly string[] CollectibleIds =
        {
            "GDB_100", "GDB_101", "GDB_102", "GDB_103", "GDB_104", "GDB_105", "GDB_106", "GDB_107",
            "GDB_108", "GDB_109", "GDB_110", "GDB_111", "GDB_112", "GDB_113", "GDB_116", "GDB_117",
            "GDB_118", "GDB_119", "GDB_120", "GDB_121", "GDB_122", "GDB_123", "GDB_124", "GDB_125",
            "GDB_126", "GDB_127", "GDB_128", "GDB_129", "GDB_130", "GDB_131", "GDB_132", "GDB_133",
            "GDB_134", "GDB_135", "GDB_136", "GDB_137", "GDB_138", "GDB_139", "GDB_140", "GDB_141",
            "GDB_142", "GDB_143", "GDB_144", "GDB_145", "GDB_226", "GDB_227", "GDB_228", "GDB_229",
            "GDB_230", "GDB_231", "GDB_232", "GDB_233", "GDB_234", "GDB_235", "GDB_237", "GDB_301",
            "GDB_302", "GDB_303", "GDB_304", "GDB_305", "GDB_310", "GDB_311", "GDB_320", "GDB_321",
            "GDB_322", "GDB_330", "GDB_331", "GDB_333", "GDB_340", "GDB_341", "GDB_343", "GDB_434",
            "GDB_435", "GDB_439", "GDB_440", "GDB_441", "GDB_442", "GDB_443", "GDB_444", "GDB_445",
            "GDB_447", "GDB_448", "GDB_450", "GDB_451", "GDB_452", "GDB_454", "GDB_455", "GDB_456",
            "GDB_457", "GDB_460", "GDB_461", "GDB_462", "GDB_463", "GDB_464", "GDB_465", "GDB_466",
            "GDB_467", "GDB_468", "GDB_469", "GDB_470", "GDB_471", "GDB_472", "GDB_473", "GDB_474",
            "GDB_475", "GDB_476", "GDB_477", "GDB_478", "GDB_479", "GDB_720", "GDB_721", "GDB_722",
            "GDB_723", "GDB_726", "GDB_728", "GDB_840", "GDB_841", "GDB_842", "GDB_843", "GDB_844",
            "GDB_845", "GDB_846", "GDB_851", "GDB_852", "GDB_854", "GDB_855", "GDB_856", "GDB_857",
            "GDB_860", "GDB_861", "GDB_862", "GDB_863", "GDB_864", "GDB_870", "GDB_873", "GDB_874",
            "GDB_875", "GDB_876", "GDB_877", "GDB_878", "GDB_881", "GDB_882", "GDB_883", "GDB_901",
            "GDB_902"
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

            void P(int dbfId, string id, ISimpleTask task) =>
                Reg(dbfId, id, card => card.Power = new Power { PowerTask = task });

            void Plain(int dbfId, string id) => Reg(dbfId, id, card => card.Power = new Power());

            void TE(int dbfId, string id, ISimpleTask task, params PlayReq[] reqs) =>
                Reg(dbfId, id, card =>
                {
                    if (reqs.Length > 0) card.SetPlayRequirements(reqs.ToDictionary(r => r, _ => 0));
                    card.Power = new Power { PowerTask = task };
                });

            void E(int dbfId, string id, params IEffect[] effects) =>
                Reg(dbfId, id, card => card.Power = new Power { Enchant = new Enchant(effects) });

            void OneTurn(int dbfId, string id, params IEffect[] effects) =>
                Reg(dbfId, id, card => card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } });

            // ==================== Tokens / enchantments ====================

            // Asteroid: Casts When Drawn: deal (1 + Bolide upgrades) to a random enemy.
            Reg(110737, "GDB_430", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => AsteroidDamage(g, c, s)),
                TopdeckTask = new CustomTask((g, c, s, t, stack) =>
                {
                    AsteroidDamage(g, c, s);
                    if (s.Zone == c.SetasideZone) c.GraveyardZone.Add(c.SetasideZone.Remove((IPlayable)s));
                    if (g.State == State.RUNNING && c.Hero.Health > 0) Generic.Draw(c);
                })
            });

            Plain(111679, "GDB_113t");       // Unfortunate Soul 5/5 Taunt
            Plain(111928, "GDB_124t2");      // Felborne Overfiend 6/6 Taunt
            Plain(112046, "GDB_237t");       // Snacking Scrunguk 2/5 Taunt Beast
            Plain(112024, "GDB_840t");       // Eggburster 3/5 Beast
            Plain(114583, "GDB_882t");       // Living Pulsar 2/3 Taunt Elemental
            Plain(110924, "GDB_118t");       // Star of Origination
            Plain(114260, "GDB_118t2");      // Star of Conclusion
            Plain(114045, "GDB_139t");       // Lightforged Draenei 3/3 Divine Shield
            Plain(111894, "GDB_136t");       // The Galaxy's Lens (weapon)
            Plain(114016, "GDB_846hp");      // Tracking hero power

            // Replicating Spore: summon a random 5-Cost minion.
            P(111919, "GDB_234t", new CustomTask((g, c, s, t, stack) => SummonRandomCost(g, c, s, 5, 1)));

            // Splitting Spacerock fragments.
            Reg(112375, "GDB_331t1", card => card.Power = new Power { DeathrattleTask = new SummonTask("GDB_331t2", 2) });
            Reg(112376, "GDB_331t2", card => card.Power = new Power { DeathrattleTask = new SummonTask("GDB_331t3", 2) });
            Plain(112377, "GDB_331t3");      // Pebble

            // Crewmates (4/4 bodies; bonus effects applied by the effect that summons them).
            Plain(110883, "GDB_471t");
            Plain(111907, "GDB_471t2");
            Plain(111908, "GDB_471t3");
            Plain(111909, "GDB_471t4");
            Plain(111910, "GDB_471t5");
            Plain(111911, "GDB_471t6");
            Plain(111912, "GDB_471t7");
            Plain(111913, "GDB_471t8");

            // Enchantments.
            E(117826, "GDB_130e", Effects.Attack_N(2), Effects.Health_N(2));
            E(111916, "GDB_143e", Effects.Attack_N(3), Effects.Health_N(3));
            E(110560, "GDB_720e", Effects.Attack_N(2), Effects.Health_N(1));
            E(110565, "GDB_722e", Effects.Attack_N(2), Effects.Health_N(1));
            E(110892, "GDB_861e", Effects.Health_N(2), Effects.Rush);
            E(111411, "GDB_877e", Effects.Attack_N(1), Effects.Health_N(1), Effects.Rush);
            E(110238, "GDB_110e", Effects.Attack_N(1));
            E(110836, "GDB_439e", Effects.Attack_N(1), Effects.Health_N(1));
            E(112445, "GDB_457e1", Effects.Attack_N(1), Effects.Health_N(2), Effects.Rush);
            E(111656, "GDB_460e2", Effects.Health_N(3));
            E(115185, "GDB_870e2", Effects.Attack_N(2), new Effect(GameTag.STEALTH, EffectOperator.SET, 1));
            E(114640, "GDB_882e", Effects.Attack_N(1), Effects.Health_N(1));
            E(111274, "GDB_122e", Effects.Attack_N(3), Effects.Health_N(3));
            E(111887, "GDB_137e1", Effects.Attack_N(2), Effects.Health_N(1));
            E(111649, "GDB_138e", Effects.Attack_N(3), Effects.Health_N(3));
            Plain(110936, "GDB_230e");       // Stance Swap (stat-holder for SwapAttackHealthTask)
            OneTurn(111007, "GDB_855e", Effects.Attack_N(8));
            OneTurn(116252, "GDB_843e2", new Effect(GameTag.IMMUNE, EffectOperator.SET, 1));
            E(114356, "GDB_304e", new Effect(GameTag.SPELLPOWER, EffectOperator.ADD, 1));
            // Braingill's "Deathrattle: Draw a card." attached to other Murlocs.
            Reg(111416, "GDB_878e", card => card.Power = new Power { DeathrattleTask = new DrawTask() });

            // ==================== Neutral ====================

            // Arkonite Defense Crystal: Taunt. Deathrattle: Gain 4 Armor.
            Reg(110091, "GDB_100", card => card.Power = new Power { DeathrattleTask = new ArmorTask(4) });
            // Dimensional Core: Divine Shield, Starship Piece (keywords from data).
            Plain(110108, "GDB_101");
            // The Exodar: Battlecry launch/protocol not modelled.
            Plain(110326, "GDB_120");
            // Doommaiden: Battlecry: draw a card from your opponent's deck (return rider not modelled -> steal a copy).
            P(111303, "GDB_129", new CustomTask((g, c, s, t, stack) =>
            {
                var deck = c.Opponent.DeckZone.OfType<IPlayable>().ToArray();
                if (deck.Length == 0 || c.HandZone.IsFull) return;
                var pick = Pick(g, deck);
                Generic.Copy(c, s, pick, Zone.HAND);
                c.Opponent.DeckZone.Remove(pick);
                c.Opponent.GraveyardZone.Add(pick);
            }));
            // Crystal Welder: Taunt. Battlecry: If building a Starship, gain +2/+2.
            Reg(111304, "GDB_130", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (InStarship(c) && s is Minion m && !m.IsDead)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_130e"), (IPlayable)s, m);
                })
            });
            // Velen, Leader of the Exiled: Taunt. Composition Deathrattle not modelled.
            Plain(111306, "GDB_131");
            // Relentless Wrathguard: Battlecry: Deal 2 to an enemy minion; if it dies, Discover a Demon.
            TE(111330, "GDB_132", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                Generic.DamageCharFunc((IPlayable)s, m, 2, false);
                g.DeathProcessingAndAuraUpdate();
                if (m.IsDead)
                    new DiscoverTask(CardType.MINION,
                        tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.DEMON))
                        .Process(g, c, s, null, new TaskStack());
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);
            // The Ceaseless Expanse: Costs (1) less for each card drawn/played/destroyed (approx: plays). Battlecry: Destroy all other minions.
            Reg(111914, "GDB_142", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).ToArray())
                            if (m.Id != s.Id && !m.IsDead) m.Destroy();
                        g.DeathProcessingAndAuraUpdate();
                    })
                };
                card.Power.Aura = new AdaptiveCostEffect(p => -p.Controller.PlayHistory.Count);
            });
            // Nexus-Prince Shaffar: Spellburst: Give a minion in your hand +3/+3 (re-grant rider not modelled).
            Reg(111915, "GDB_143", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    var minions = c.HandZone.OfType<Minion>().ToArray();
                    if (minions.Length == 0) return;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_143e"), (IPlayable)s, Pick(g, minions));
                }))
            });
            // Lumia: Lifesteal. Immunity-redirect rider not modelled.
            Plain(111918, "GDB_144");
            // Kil'jaeden: Battlecry: replace deck with an endless portal of Demons (approx: 10 random Demons, no escalation).
            P(112361, "GDB_145", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var card in c.DeckZone.ToArray())
                    c.SetasideZone.Add(c.DeckZone.Remove(card));
                for (int i = 0; i < 10; i++)
                    SummonDeckDemon(g, c, s);
            }));
            // Ethereal Oracle: Spell Damage +1 (data). Spellburst: Draw 2 spells.
            Reg(111972, "GDB_310", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    DrawFirstSpell(g, c);
                    DrawFirstSpell(g, c);
                }))
            });
            // Deep Space Curator: Spellburst: Get a random minion of the spell's Cost, set its Cost to 0.
            Reg(111973, "GDB_311", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    int cost = t?[GameTag.TAG_LAST_KNOWN_COST_IN_HAND] ?? 0;
                    var given = GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.Cost == cost);
                    if (given != null) CostRules.AddModifier((Playable)given, EffectOperator.SET, 0);
                }))
            });
            // Eredar Brute: Taunt, Lifesteal (data). Costs (1) less for each enemy minion.
            Reg(111981, "GDB_320", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => -p.Controller.Opponent.BoardZone.CountInteractable())
            });
            // Mutating Lifeform: After this survives damage, gain a random Bonus Effect.
            Reg(111982, "GDB_321", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Minion m && !m.IsDead) ApplyRandomBonusEffect(g, m);
                    })
                }
            });
            // Lightfused Manasaber: Rush (data). Spellburst: Gain Divine Shield.
            Reg(111991, "GDB_322", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    if (s is Minion m && !m.IsDead) m.HasDivineShield = true;
                }))
            });
            // Ur'zul Rager: Lifesteal (data). Spellburst: Attack a random enemy minion.
            Reg(112028, "GDB_330", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion self) || self.IsDead) return;
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.Untouchable).ToArray();
                    if (enemies.Length == 0) return;
                    BlackTemple.BlackTempleCards.ForceAttack(g, self, Pick(g, enemies));
                    g.DeathProcessingAndAuraUpdate();
                }))
            });
            // Splitting Spacerock: Deathrattle: Summon two 4/4 Splitting Boulders.
            Reg(112029, "GDB_331", card => card.Power = new Power { DeathrattleTask = new SummonTask("GDB_331t1", 2) });
            // Space Pirate: Deathrattle: Your next weapon costs (1) less (approx: cheapest weapon in hand).
            Reg(112049, "GDB_333", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var weapon = c.HandZone.OfType<IPlayable>().FirstOrDefault(p => p.Card.Type == CardType.WEAPON);
                    if (weapon != null) CostRules.AddModifier((Playable)weapon, EffectOperator.SUB, 1);
                })
            });
            // Star Vulpera: Tradeable (data). Battlecry: Destroy an enemy Starship Piece.
            Reg(112060, "GDB_340", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pieces = c.Opponent.BoardZone.Interactable
                        .Where(m => !m.IsDead && m.Card.Tags.ContainsKey(StarshipPieceTag)).ToArray();
                    if (pieces.Length == 0) return;
                    Pick(g, pieces).Destroy();
                    g.DeathProcessingAndAuraUpdate();
                })
            });
            // Red Giant: Costs (1) less for each adjacent card played while in hand (approx: cards played).
            Reg(112062, "GDB_341", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => -p.Controller.PlayHistory.Count)
            });
            // Perplexing Anomaly: Rush, Taunt (data).
            Plain(112084, "GDB_343");
            // Ace Wayfinder: Battlecry: Gain two random Bonus Effects (next-Draenei rider not modelled).
            P(110947, "GDB_450", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(s is Minion m) || m.IsDead) return;
                ApplyRandomBonusEffect(g, m);
                ApplyRandomBonusEffect(g, m);
            }));
            // Astral Vigilant: Battlecry: Get a copy of the last Draenei you played.
            P(111305, "GDB_461", new CustomTask((g, c, s, t, stack) =>
            {
                var last = LastPlayedDraenei(c);
                if (last != null) GiveCard(g, c, s, last);
            }));
            // Troubled Mechanic: Divine Shield (data). Spellburst: Draw a Draenei.
            Reg(111313, "GDB_463", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) => DrawFirstRace(g, c, Race.DRAENEI)))
            });
            // Starscale Constellar: Spellburst: Double this minion's Attack.
            Reg(111180, "GDB_860", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    if (s is Minion m && !m.IsDead) m.AttackDamage += m.AttackDamage;
                }))
            });
            // Stranded Spaceman: Battlecry: The next Draenei you play gains +2 Health and Rush (approx: a Draenei in hand).
            P(111181, "GDB_861", new CustomTask((g, c, s, t, stack) => BuffRandomDraeneiInHand(g, c, s, "GDB_861e")));
            // Galactic Crusader: Taunt (data). Deathrattle: Get two random Holy spells; they cost (3) less.
            Reg(111182, "GDB_862", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var spell = GiveRandom(g, c, s, x => x.Type == CardType.SPELL && x[GameTag.SPELL_SCHOOL] == HolySchool);
                        if (spell != null) CostRules.AddModifier((Playable)spell, EffectOperator.SUB, 3);
                    }
                })
            });
            // Lunar Trailblazer: Battlecry: Set the Cost of a random spell in your hand to this minion's Cost.
            P(111183, "GDB_863", new CustomTask((g, c, s, t, stack) =>
            {
                var spells = c.HandZone.OfType<Spell>().ToArray();
                if (spells.Length == 0 || !(s is Minion self)) return;
                CostRules.AddModifier((Playable)Pick(g, spells), EffectOperator.SET, self.Cost);
            }));
            // Astrobiologist: Battlecry: at the start of your next turn, Discover a spell (approx: now).
            P(111412, "GDB_874", new DiscoverTask(CardType.SPELL));
            // Escape Pod: Rush (data). Deathrattle: Give adjacent minions +1/+1 and Rush.
            Reg(111410, "GDB_877", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion self)) return;
                    foreach (var adj in self.GetAdjacentMinions().Where(m => !m.IsDead).ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_877e"), (IPlayable)s, adj);
                })
            });
            // Braingill: Battlecry: Give your other Murlocs "Deathrattle: Draw a card."
            P(111415, "GDB_878", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead && m != s && m.Card.IsRace(Race.MURLOC)).ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_878e"), (IPlayable)s, m);
            }));
            // Starlight Wanderer: Battlecry: The next Draenei you play gains +2/+1 (approx: a Draenei in hand).
            P(110559, "GDB_720", new CustomTask((g, c, s, t, stack) => BuffRandomDraeneiInHand(g, c, s, "GDB_720e")));
            // Crimson Commander: Battlecry and Deathrattle: Give all Draenei in your hand +2/+1.
            Reg(110564, "GDB_722", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => BuffAllDraeneiInHand(g, c, s, "GDB_722e")),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => BuffAllDraeneiInHand(g, c, s, "GDB_722e"))
            });
            // Hologram Operator: Battlecry: Get 3 random Temporary Draenei.
            P(110566, "GDB_723", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 3; i++)
                {
                    var given = GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.IsRace(Race.DRAENEI));
                    if (given != null) TemporaryRules.Make(given);
                }
            }));

            // ==================== Rogue ====================

            // Starship Schematic: Discover a Starship Piece from another class (approx: minion from another class), costs (1) less.
            P(110110, "GDB_102", new DiscoverTask(CardType.MINION, CardClass.ANOTHER_CLASS,
                afterDiscoverTask: new CustomTask((g2, c2, s2, t2, st) =>
                {
                    if (t2 is IPlayable pl) CostRules.AddModifier((Playable)pl, EffectOperator.SUB, 1);
                })));
            // Barrel Roll: Deal $5 damage to an undamaged character. Costs (1) if building a Starship.
            Reg(111596, "GDB_465", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_HERO_OR_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter ch && !ch.IsDead && ch.Damage == 0)
                            Generic.DamageCharFunc((IPlayable)s, ch, 5, true);
                    })
                };
                card.Power.Aura = new AdaptiveCostEffect(p => InStarship(p.Controller) ? 1 - p.Card.Cost : 0);
            });
            // The Gravitational Displacer: Starship Piece; launch rider not modelled.
            Plain(111597, "GDB_466");
            // Quasar: Shuffle your hand into your deck. Reduce the Cost of cards in your deck by (3).
            P(111602, "GDB_467", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var card in c.HandZone.ToArray())
                {
                    c.DeckZone.Add(c.HandZone.Remove(card));
                    CostRules.AddModifier((Playable)card, EffectOperator.SUB, 3);
                }
            }));
            // Eredar Skulker: Combo and Spellburst: Gain +2 Attack and Stealth.
            Reg(111263, "GDB_870", card => card.Power = new Power
            {
                ComboTask = new AddEnchantmentTask("GDB_870e2", EntityType.SOURCE),
                Trigger = SpellburstRules.AfterSpell(new AddEnchantmentTask("GDB_870e2", EntityType.SOURCE))
            });
            // Lucky Comet: Discover a Combo minion (next-play doubles Combo not modelled).
            P(111292, "GDB_873", new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.COMBO, RelaSign.EQ, 1)));
            // Spacerock Collector: Battlecry: Your next Combo card costs (1) less (approx: next card).
            P(111338, "GDB_875", new CustomTask((g, c, s, t, stack) => CostRules.AddNextCardRule(c, reduction: 1)));
            // Scrounging Shipwright: Battlecry: Get a random Starship Piece from another class.
            P(111386, "GDB_876", new CustomTask((g, c, s, t, stack) =>
            {
                GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.Class != c.HeroClass
                    && x.Class != CardClass.NEUTRAL && x.Tags.ContainsKey(StarshipPieceTag));
            }));
            // Pressure Points: Deal $3 damage to a minion. Reduce the Cost of Combo cards in your hand by (1).
            TE(111475, "GDB_881", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 3, true);
                g.DeathProcessingAndAuraUpdate();
                foreach (var card in c.HandZone.Where(p => p.Card[GameTag.COMBO] == 1).ToArray())
                    CostRules.AddModifier((Playable)card, EffectOperator.SUB, 1);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Talgath: undamaged-double-damage aura not modelled; Combo: Get a Backstab.
            Reg(111925, "GDB_472", card => card.Power = new Power
            {
                ComboTask = new AddCardTo("CS2_072", EntityType.HAND)
            });

            // ==================== Druid ====================

            // Sha'tari Cloakfield: Elusive (data). Your first spell each turn costs (1) less.
            Reg(110111, "GDB_103", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1))
                {
                    Condition = new SelfCondition(p => p is Spell && p.Controller[FirstSpellUsed] == 0)
                },
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.TURN_START)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => c[FirstSpellUsed] = 0)
                    },
                    new Trigger(TriggerType.AFTER_CAST)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => c[FirstSpellUsed] = 1)
                    })
            });
            // Starlight Reactor: After you cast an Arcane spell, recast it (targets chosen randomly).
            Reg(110233, "GDB_108", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventSource is Spell cast && cast.Card[GameTag.SPELL_SCHOOL] == ArcaneSchool)
                            new PlayTask(PlayType.SPELL, randTarget: true)
                                .Process(g, c, s, null, new TaskStack { Playables = new IPlayable[] { cast } });
                    })
                }
            });
            // Astral Phaser: Choose One - Lethal Rays / Stunning Star.
            ChooseOneOptions.Overrides["GDB_851"] = new[] { "GDB_851a", "GDB_851b" };
            Reg(110891, "GDB_851", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power();
            });
            P(113436, "GDB_851a", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.Untouchable).ToArray();
                    if (enemies.Length == 0) break;
                    Generic.DamageCharFunc((IPlayable)s, Pick(g, enemies), 2, true);
                }
                g.DeathProcessingAndAuraUpdate();
            }));
            TE(114206, "GDB_851b", new CustomTask((g, c, s, t, stack) =>
            {
                // Dormant is not reachable mid-game here; model the "can't act for 2 turns" as a Freeze.
                if (t is Minion m && !m.IsDead && !m.Untouchable) m.IsFrozen = true;
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);
            Plain(113435, "GDB_851e");       // Stunned (dormant enchant, defined for closure)
            // Arkonite Revelation: Draw a card. If it's a spell, it costs (1) less.
            P(110893, "GDB_852", new CustomTask((g, c, s, t, stack) =>
            {
                var drawn = Generic.Draw(c);
                if (drawn != null && drawn.Zone == c.HandZone && drawn.Card.Type == CardType.SPELL)
                    CostRules.AddModifier((Playable)drawn, EffectOperator.SUB, 1);
            }));
            // Uluu, the Everdrifter: dynamic Choose One not modelled.
            Plain(110940, "GDB_854");
            // Star Grazer: Elusive, Taunt (data). Spellburst: Give your hero +8 Attack this turn and gain 8 Armor.
            Reg(111005, "GDB_855", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(ComplexTask.Create(
                    new AddEnchantmentTask("GDB_855e", EntityType.HERO),
                    new ArmorTask(8)))
            });
            // Exarch Othaar: Battlecry: If building a Starship, get 3 different Arcane spells; reduce their Costs by (2).
            P(111009, "GDB_856", new CustomTask((g, c, s, t, stack) =>
            {
                if (!InStarship(c)) return;
                var used = new HashSet<string>();
                for (int i = 0; i < 3; i++)
                {
                    var spell = GiveRandom(g, c, s, x => x.Type == CardType.SPELL
                        && x[GameTag.SPELL_SCHOOL] == ArcaneSchool && used.Add(x.Id));
                    if (spell != null) CostRules.AddModifier((Playable)spell, EffectOperator.SUB, 2);
                }
            }));
            // Final Frontier: Discover a 10-Cost minion. Set its Cost to (1).
            P(111008, "GDB_857", new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.COST, RelaSign.EQ, 10),
                afterDiscoverTask: new CustomTask((g2, c2, s2, t2, st) =>
                {
                    if (t2 is IPlayable pl) CostRules.AddModifier((Playable)pl, EffectOperator.SET, 1);
                })));
            // Cosmic Phenomenon: Summon three 2/3 Elementals with Taunt; if board full, give your minions +1/+1.
            P(114581, "GDB_882", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.BoardZone.Count + 3 <= 7)
                {
                    for (int i = 0; i < 3; i++)
                        new SummonTask("GDB_882t").Process(g, c, s, null, new TaskStack());
                }
                else
                {
                    foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                        Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_882e"), (IPlayable)s, m);
                }
            }));
            // Distress Signal: Summon two random 2-Cost minions. Refresh 2 Mana Crystals.
            P(114584, "GDB_883", new CustomTask((g, c, s, t, stack) =>
            {
                SummonRandomCost(g, c, s, 2, 2);
                c.UsedMana = Math.Max(0, c.UsedMana - 2);
            }));

            // ==================== Warlock ====================

            // Felfire Thrusters: Spellburst: Deal this minion's Attack to 2 random enemy minions.
            Reg(110113, "GDB_104", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion self) || self.IsDead) return;
                    int dmg = self.AttackDamage;
                    for (int i = 0; i < 2; i++)
                    {
                        var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.Untouchable).ToArray();
                        if (enemies.Length == 0) break;
                        Generic.DamageCharFunc((IPlayable)s, Pick(g, enemies), dmg, false);
                    }
                    g.DeathProcessingAndAuraUpdate();
                }))
            });
            // Heart of the Legion: Lifesteal (data).
            Plain(110235, "GDB_109");
            // Foreboding Flame: Demons that didn't start in your deck cost (1) less (approx: Demons in hand).
            P(111133, "GDB_121", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var card in c.HandZone.Where(p => p.Card.IsRace(Race.DEMON)).ToArray())
                    CostRules.AddModifier((Playable)card, EffectOperator.SUB, 1);
            }));
            // Infernal Stratagem: Give a minion +3/+3. If it's a Demon, your next one costs (2) less.
            TE(111139, "GDB_122", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_122e"), (IPlayable)s, m);
                if (m.Card.IsRace(Race.DEMON)) CostRules.AddNextCardRule(c, reduction: 2);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Abduction Ray: Get a random Demon; reduce its Cost by (2). (Repeatable-this-turn not modelled.)
            P(111169, "GDB_123", new CustomTask((g, c, s, t, stack) =>
            {
                var demon = GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.IsRace(Race.DEMON));
                if (demon != null) CostRules.AddModifier((Playable)demon, EffectOperator.SUB, 2);
            }));
            // Bad Omen: Summon two 6/6 Demons with Taunt (delayed-2-turns rider not modelled).
            P(111176, "GDB_124", new SummonTask("GDB_124t2", 2));
            // Healthstone: Tradeable (data). Restore all damage your hero has taken this turn (not tracked).
            Plain(111177, "GDB_125");
            // Black Hole: Destroy all minions except Demons.
            P(111178, "GDB_126", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).ToArray())
                    if (!m.IsDead && !m.Card.IsRace(Race.DEMON)) m.Destroy();
                g.DeathProcessingAndAuraUpdate();
            }));
            // K'ara, the Dark Star: Spellburst: Steal 2 Health from a random enemy (Shadow does not remove: modelled as normal spend).
            Reg(111179, "GDB_127", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.Untouchable).Cast<ICharacter>()
                        .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                    if (enemies.Length == 0) return;
                    Generic.DamageCharFunc((IPlayable)s, Pick(g, enemies), 2, true);
                    if (s is Minion self && !self.IsDead) self.Health = Math.Min(self.Health + 2, 99);
                    g.DeathProcessingAndAuraUpdate();
                }))
            });
            // Archimonde: Battlecry: Summon every Demon you played this game that didn't start in your deck (approx: Demons in graveyard).
            P(111301, "GDB_128", new CustomTask((g, c, s, t, stack) =>
            {
                var died = c.GraveyardZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DEMON))
                    .GroupBy(m => m.Card.Id).Select(grp => grp.First()).ToArray();
                foreach (var m in died)
                {
                    if (c.BoardZone.IsFull) break;
                    var copy = (Minion)Entity.FromCard(c, m.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                }
            }));

            // ==================== Demon Hunter ====================

            // Shattershard Turret: Rush, Windfury (data), Starship Piece.
            Plain(110115, "GDB_105");
            // Felfused Battery: After this attacks, give your other minions +1 Attack.
            Reg(110237, "GDB_110", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead && m != s).ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_110e"), (IPlayable)s, m);
                    })
                }
            });
            // Eldritch Being: Outcast and Spellburst: Shuffle your hand (into your deck). Outcast branch modelled via Spellburst only.
            Reg(110886, "GDB_116", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask(ShuffleHand))
            });
            // Dirdra, Rebel Captain: Rush (data). Battlecry: Shuffle all 8 Crewmates into your deck. Deathrattle: Draw two Crewmates.
            Reg(110908, "GDB_117", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    string[] crew = { "GDB_471t", "GDB_471t2", "GDB_471t3", "GDB_471t4", "GDB_471t5",
                        "GDB_471t6", "GDB_471t7", "GDB_471t8" };
                    foreach (string id in crew)
                        if (!c.DeckZone.IsFull)
                            c.DeckZone.Add(Entity.FromCard(c, Cards.FromId(id), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
                }),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.Id.StartsWith("GDB_471t", StringComparison.Ordinal));
                        if (pick != null) Generic.DrawBlock(c, pick);
                    }
                })
            });
            // Xor'toth, Breaker of Stars: Battlecry: Add two Stars to both sides of your hand (collision rider not modelled).
            P(110923, "GDB_118", new CustomTask((g, c, s, t, stack) =>
            {
                AddToHand(g, c, s, "GDB_118t");
                AddToHand(g, c, s, "GDB_118t2");
            }));
            // Emergency Meeting: Get two 4/4 Crewmates; put a random Demon that costs (3) or less between them.
            P(111075, "GDB_119", new CustomTask((g, c, s, t, stack) =>
            {
                GiveCrewmate(g, c, s);
                var demon = GiveRandom(g, c, s, x => x.Type == CardType.MINION && x.IsRace(Race.DEMON) && x.Cost <= 3);
                GiveCrewmate(g, c, s);
            }));
            // Voronei Recruiter: At the end of your turn, get a 4/4 Crewmate with a random Bonus Effect.
            Reg(111906, "GDB_471", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) => GiveCrewmate(g, c, s))
                }
            });
            // Headhunt: Deal $2 damage. Get a 4/4 Crewmate with a random Bonus Effect.
            TE(111934, "GDB_473", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead) Generic.DamageCharFunc((IPlayable)s, ch, 2, true);
                g.DeathProcessingAndAuraUpdate();
                GiveCrewmate(g, c, s);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_HERO_OR_MINION_TARGET);
            // Warp Drive: Draw 2 cards. If building a Starship, they cost (2) less.
            P(111937, "GDB_474", new CustomTask((g, c, s, t, stack) =>
            {
                bool starship = InStarship(c);
                for (int i = 0; i < 2; i++)
                {
                    var drawn = Generic.Draw(c);
                    if (starship && drawn != null && drawn.Zone == c.HandZone)
                        CostRules.AddModifier((Playable)drawn, EffectOperator.SUB, 2);
                }
            }));
            // Infiltrate: Choose a minion. Deal $3 damage to all other minions.
            TE(114513, "GDB_902", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion chosen)) return;
                foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).ToArray())
                    if (m.Id != chosen.Id && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 3, true);
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);

            // ==================== Death Knight ====================

            // Guiding Figure: Spellburst: Trigger a random friendly minion's Deathrattle.
            Reg(110117, "GDB_106", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = c.BoardZone.Interactable.Where(m => !m.IsDead && m != s && m.Card[GameTag.DEATHRATTLE] == 1).ToArray();
                    if (pool.Length == 0) return;
                    new ActivateDeathrattleTask(EntityType.TARGET).Process(g, c, s, Pick(g, pool), new TaskStack());
                }))
            });
            // Soulbound Spire: Deathrattle: Summon a minion with Cost equal to this minion's Attack (up to 10).
            Reg(110878, "GDB_112", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    SummonRandomCost(g, c, s, Math.Min(10, s.Card.ATK), 1))
            });
            // Airlock Breach: Summon a 5/5 Undead with Taunt and give your hero +5 Health. Spend 5 Corpses to do it again.
            P(110880, "GDB_113", new CustomTask((g, c, s, t, stack) =>
            {
                AirlockOnce(g, c, s);
                if (CorpseRules.Available(c) >= 5 && CorpseRules.TrySpend(c, 5)) AirlockOnce(g, c, s);
            }));
            // Wakener of Souls: Taunt, Reborn (data). Deathrattle: Resurrect a different friendly Deathrattle minion.
            Reg(111678, "GDB_468", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = c.GraveyardZone.OfType<Minion>()
                        .Where(m => m.Card[GameTag.DEATHRATTLE] == 1 && m.Id != s.Id).ToArray();
                    if (pool.Length == 0 || c.BoardZone.IsFull) return;
                    var copy = (Minion)Entity.FromCard(c, Pick(g, pool).Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, copy, -1, s);
                })
            });
            // Auchenai Death-Speaker: Reborn-triggered copy rider not modelled.
            Plain(111680, "GDB_469");
            // Exarch Maladaar: Corpses-instead-of-Mana rider not modelled.
            Plain(111682, "GDB_470");
            // Orbital Moon: Give a minion Taunt and Lifesteal; if you played an adjacent card this turn, also Reborn.
            TE(111969, "GDB_475", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(m);
                new Effect(GameTag.LIFESTEAL, EffectOperator.SET, 1).ApplyTo(m);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Suffocate: Destroy a minion. If building a Starship, also destroy a random neighbor.
            TE(111979, "GDB_476", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                bool starship = InStarship(c);
                var neighbors = starship ? m.GetAdjacentMinions().Where(x => !x.IsDead).ToArray() : Array.Empty<Minion>();
                m.Destroy();
                if (neighbors.Length > 0) Pick(g, neighbors).Destroy();
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // The 8 Hands From Beyond: Battlecry: Destroy both players' decks EXCEPT the 8 highest Cost cards in each.
            P(112048, "GDB_477", new CustomTask((g, c, s, t, stack) =>
            {
                TrimDeck(g, c);
                TrimDeck(g, c.Opponent);
            }));
            // Assimilating Blight: Discover a 3-Cost Deathrattle minion. Summon it with Reborn (approx: random pick).
            P(112093, "GDB_478", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.BoardZone.IsFull) return;
                var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c)
                    .Where(x => x.Cost == 3 && x[GameTag.DEATHRATTLE] == 1).ToArray();
                if (pool.Length == 0) return;
                var minion = (Minion)Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, minion, -1, s);
                if (!minion.IsDead) new Effect(GameTag.REBORN, EffectOperator.SET, 1).ApplyTo(minion);
            }));

            // ==================== Hunter ====================

            // Specimen Claw: After your opponent plays a minion, attack it.
            Reg(110119, "GDB_107", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_MINION)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(s is Minion self) || self.IsDead) return;
                        if (g.CurrentEventData?.EventSource is Minion played && !played.IsDead && played.Zone == c.Opponent.BoardZone)
                        {
                            BlackTemple.BlackTempleCards.ForceAttack(g, self, played);
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                }
            });
            // Biopod: Deathrattle: Deal damage equal to this minion's Attack to a random enemy.
            Reg(110239, "GDB_111", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    int dmg = s.Card.ATK;
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                        .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                    if (enemies.Length == 0) return;
                    Generic.DamageCharFunc((IPlayable)s, Pick(g, enemies), dmg, false);
                    g.DeathProcessingAndAuraUpdate();
                })
            });
            // Alien Encounters: Summon two 2/5 Beasts with Taunt. (Cost-per-Discover not modelled.)
            P(112045, "GDB_237", new SummonTask("GDB_237t", 2));
            // Extraterrestrial Egg: Deathrattle: Summon a 3/5 Beast that attacks the lowest Health enemy.
            Reg(110867, "GDB_840", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.BoardZone.IsFull) return;
                    var beast = (Minion)Entity.FromCard(c, Cards.FromId("GDB_840t"), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, beast, -1, s);
                    if (beast.IsDead || beast.Zone != c.BoardZone) return;
                    var lowest = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                        .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead)
                        .OrderBy(x => x.Health).FirstOrDefault();
                    if (lowest != null)
                    {
                        BlackTemple.BlackTempleCards.ForceAttack(g, beast, lowest);
                        g.DeathProcessingAndAuraUpdate();
                    }
                })
            });
            // Rangari Scout: After you Discover a card, get a copy of it (no shared discover hook; inert).
            Plain(110869, "GDB_841");
            // Gorm the Worldeater: Dormant timing rider not modelled.
            Plain(110870, "GDB_842");
            // Parallax Cannon: weapon. Has +2 Attack if Discovered this turn (aura not modelled). Spellburst: Your hero is Immune this turn.
            Reg(111068, "GDB_843", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) =>
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_843e2"), (IPlayable)s, c.Hero)))
            });
            // Detailed Notes: Discover a Beast (cost rider not enforced). Reduce its Cost by (2).
            P(111071, "GDB_844", new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.BEAST),
                afterDiscoverTask: new CustomTask((g2, c2, s2, t2, st) =>
                {
                    if (t2 is IPlayable pl) CostRules.AddModifier((Playable)pl, EffectOperator.SUB, 2);
                })));
            // Laser Barrage: Deal $3 damage to a minion. If building a Starship, also damage its neighbors.
            TE(111073, "GDB_845", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                bool starship = InStarship(c);
                var neighbors = starship ? m.GetAdjacentMinions().Where(x => !x.IsDead).ToArray() : Array.Empty<Minion>();
                Generic.DamageCharFunc((IPlayable)s, m, 3, true);
                foreach (var n in neighbors) if (!n.IsDead) Generic.DamageCharFunc((IPlayable)s, n, 3, true);
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Exarch Naielle: Battlecry: Replace your Hero Power with Tracking.
            P(111074, "GDB_846", new ReplaceHeroPower(Cards.FromId("GDB_846hp")));

            // ==================== Mage ====================

            // Pocket Dimension: Discover a spell. Repeat until you see one for the second time (approx: Discover 2).
            P(111344, "GDB_133", new DiscoverTask(CardType.SPELL, repeat: 2));
            // Arkwing Pilot: At the end of your turn, deal 3 damage to a random enemy. Spellburst: Summon an Arkwing Pilot.
            Reg(111345, "GDB_134", card => card.Power = new Power
            {
                Trigger = new MultiTrigger(
                    new Trigger(TriggerType.TURN_END)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask((g, c, s, t, stack) => DamageRandomEnemy(g, c, s, 3))
                    },
                    SpellburstRules.AfterSpell(new SummonTask("GDB_134")))
            });
            // Ingenious Artificer: next-Draenei mana-refresh rider not modelled.
            Plain(111346, "GDB_135");
            // Exarch Hataaru: Battlecry: Discover a spell and reduce its Cost by (1). (Play-it-this-turn repeat not modelled.)
            P(111893, "GDB_136", new DiscoverTask(CardType.SPELL,
                afterDiscoverTask: new CustomTask((g2, c2, s2, t2, st) =>
                {
                    if (t2 is IPlayable pl) CostRules.AddModifier((Playable)pl, EffectOperator.SUB, 1);
                })));
            // Supernova: Fill your hand with random Fire spells. They cost (1).
            P(111896, "GDB_301", new CustomTask((g, c, s, t, stack) =>
            {
                while (!c.HandZone.IsFull)
                {
                    var spell = GiveRandom(g, c, s, x => x.Type == CardType.SPELL && x[GameTag.SPELL_SCHOOL] == FireSchool);
                    if (spell == null) break;
                    CostRules.AddModifier((Playable)spell, EffectOperator.SET, 1);
                }
            }));
            // Blazing Accretion: Battlecry: Destroy the top 3 cards of your deck; Fire spells or Elementals are drawn instead.
            P(111897, "GDB_302", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 3 && !c.DeckZone.IsEmpty && !c.HandZone.IsFull; i++)
                {
                    var top = c.DeckZone[0];
                    bool keep = (top.Card.Type == CardType.SPELL && top.Card[GameTag.SPELL_SCHOOL] == FireSchool)
                        || (top is Minion mi && mi.Card.IsRace(Race.ELEMENTAL));
                    if (keep) Generic.DrawBlock(c, top);
                    else { c.DeckZone.Remove(top); c.GraveyardZone.Add(top); }
                }
            }));
            // Blasteroid: Battlecry: Shuffle 5 random Fire spells into your deck. They cost (2) less.
            P(111899, "GDB_303", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 5; i++)
                {
                    if (c.DeckZone.IsFull) break;
                    var pool = RandomCardTask.GetCardList(s, CardType.SPELL, controller: c)
                        .Where(x => x[GameTag.SPELL_SCHOOL] == FireSchool).ToArray();
                    if (pool.Length == 0) break;
                    var e = Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    c.DeckZone.Add(e);
                    CostRules.AddModifier((Playable)e, EffectOperator.SUB, 2);
                }
            }));
            // Saruun: Battlecry: Give all Elementals in your deck Fire Spell Damage +1 (approx: Spell Damage +1).
            P(111938, "GDB_304", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var m in c.DeckZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.ELEMENTAL)).ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_304e"), (IPlayable)s, m);
            }));
            // Solar Flare: Deal $2 damage to all enemies. Costs (1) less for each Elemental you control.
            Reg(111967, "GDB_305", card =>
            {
                card.Power = new Power { PowerTask = new DamageTask(2, EntityType.ENEMIES, true) };
                card.Power.Aura = new AdaptiveCostEffect(p => -p.Controller.BoardZone.Count(m => m.Card.IsRace(Race.ELEMENTAL)));
            });
            // Spontaneous Combustion: Deal $4 damage to a random enemy; if you played an Elemental last turn, choose the target.
            TE(111067, "GDB_456", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is ICharacter ch && !ch.IsDead && PlayedElementalLastTurn(c))
                {
                    Generic.DamageCharFunc((IPlayable)s, ch, 4, true);
                }
                else
                {
                    DamageRandomEnemy(g, c, s, 4);
                }
                g.DeathProcessingAndAuraUpdate();
            }), PlayReq.REQ_TARGET_IF_AVAILABLE);

            // ==================== Paladin ====================

            // Libram of Clarity: Draw 2 minions. If this costs (0), give them +2/+2 (approx +2/+1 via GDB_137e1).
            P(111644, "GDB_137", new CustomTask((g, c, s, t, stack) =>
            {
                bool free = ((IPlayable)s).Cost == 0;
                for (int i = 0; i < 2; i++)
                {
                    var minion = c.DeckZone.OfType<Minion>().FirstOrDefault();
                    if (minion == null) break;
                    var drawn = Generic.DrawBlock(c, minion);
                    if (free && drawn != null) Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_137e1"), (IPlayable)s, drawn);
                }
            }));
            // Libram of Divinity: Give a minion +3/+3. If this costs (0), return this to your hand at the end of your turn (approx: now).
            Reg(111647, "GDB_138", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_138e"), (IPlayable)s, m);
                        if (((IPlayable)s).Cost == 0) AddToHand(g, c, s, "GDB_138");
                    })
                };
            });
            // Libram of Faith: Summon three 3/3 Draenei with Divine Shield. If this costs (0), give them Rush.
            P(111650, "GDB_139", new CustomTask((g, c, s, t, stack) =>
            {
                bool free = ((IPlayable)s).Cost == 0;
                for (int i = 0; i < 3; i++)
                    new SummonTask("GDB_139t").Process(g, c, s, null, new TaskStack());
                if (free)
                    foreach (var m in c.BoardZone.Where(m => m.Card.Id == "GDB_139t").ToArray())
                        new Effect(GameTag.RUSH, EffectOperator.SET, 1).ApplyTo(m);
            }));
            // Celestial Aura: single-minion 10/10 aura duration not modelled.
            Plain(111651, "GDB_140");
            // Yrel, Beacon of Hope: Rush (data). Deathrattle: Get three different Librams from an older timeline.
            Reg(111653, "GDB_141", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    string[] librams = { "BT_011", "BT_024", "BT_025", "YOP_011" };
                    foreach (string id in librams.OrderBy(_ => g.Random.Next()).Take(3))
                        AddToHand(g, c, s, id);
                })
            });
            // Orbital Satellite: Discover a Draenei.
            P(111310, "GDB_462", new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.DRAENEI)));
            // Interstellar Wayfarer: Divine Shield (data). Battlecry and Deathrattle: Reduce the Cost of your Librams by (1).
            Reg(110562, "GDB_721", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => ReduceLibrams(c, 1)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => ReduceLibrams(c, 1))
            });
            // Interstellar Starslicer: weapon. Battlecry and Deathrattle: Reduce the Cost of your Librams by (1).
            Reg(110573, "GDB_726", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => ReduceLibrams(c, 1)),
                DeathrattleTask = new CustomTask((g, c, s, t, stack) => ReduceLibrams(c, 1))
            });
            // Interstellar Researcher: Battlecry and Spellburst: Draw a Libram.
            Reg(110610, "GDB_728", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => DrawFirstLibram(g, c)),
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) => DrawFirstLibram(g, c)))
            });

            // ==================== Warrior ====================

            // Hostile Invader: Battlecry, Spellburst, and Deathrattle: Deal 2 damage to all other minions.
            Reg(110896, "GDB_226", card => card.Power = new Power
            {
                PowerTask = new DamageTask(2, EntityType.ALLMINIONS_NOSOURCE),
                DeathrattleTask = new DamageTask(2, EntityType.ALLMINIONS_NOSOURCE),
                Trigger = SpellburstRules.AfterSpell(new DamageTask(2, EntityType.ALLMINIONS_NOSOURCE))
            });
            // Jettison: Discover a spell. Spend 2 Armor to Discover another (second discover not modelled).
            P(110899, "GDB_227", new DiscoverTask(CardType.SPELL));
            // Captain's Log: Draw 2 cards. Costs (1) less for each Draenei you control.
            Reg(110902, "GDB_228", card =>
            {
                card.Power = new Power { PowerTask = new DrawTask(2) };
                card.Power.Aura = new AdaptiveCostEffect(p => -p.Controller.BoardZone.Count(m => m.Card.IsRace(Race.DRAENEI)));
            });
            // Expedition Sergeant: next-Draenei immediate attack rider not modelled.
            Plain(110904, "GDB_229");
            // Stalwart Avenger: At the end of EACH turn, swap Attack and Health. (Immune-while-attacking not modelled.)
            Reg(110910, "GDB_230", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new SwapAttackHealthTask(EntityType.SOURCE, "GDB_230e")
                }
            });
            // Crystalline Greatmace: weapon. After your hero attacks, give all Draenei in your hand +2 Attack.
            Reg(110911, "GDB_231", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var m in c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DRAENEI)).ToArray())
                            Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_110e"), (IPlayable)s, m);
                    })
                }
            });
            // Unyielding Vindicator: next-Draenei hero-attack rider not modelled.
            Plain(110914, "GDB_232");
            // Dwarf Planet: Fill your board with random 2-Cost minions that attack random enemies.
            P(110917, "GDB_233", new CustomTask((g, c, s, t, stack) =>
            {
                int before = c.BoardZone.Count;
                SummonRandomCost(g, c, s, 2, 7 - before);
                foreach (var m in c.BoardZone.Where(m => !m.IsDead).Skip(before).ToArray())
                {
                    var targets = c.Opponent.BoardZone.Interactable.Where(x => !x.IsDead).Cast<ICharacter>()
                        .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                    if (targets.Length == 0) break;
                    BlackTemple.BlackTempleCards.ForceAttack(g, m, Pick(g, targets));
                    g.DeathProcessingAndAuraUpdate();
                }
            }));
            // Spore Empress Moldara: Battlecry: Cast a Replicating Spore (summon a random 5-Cost minion). Start-of-game shuffle not modelled.
            P(110921, "GDB_234", new CustomTask((g, c, s, t, stack) => SummonRandomCost(g, c, s, 5, 1)));
            // Exarch Akama: After this attacks, all other friendly minions can attack again.
            Reg(110922, "GDB_235", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (var m in c.BoardZone.Interactable.Where(m => !m.IsDead && m != s).ToArray())
                            m.NumAttacksThisTurn = 0;
                    })
                }
            });

            // ==================== Shaman ====================

            // Bolide Behemoth: Battlecry: Your Asteroids deal 1 more damage this game. Spellburst: Shuffle 3 of them into your deck.
            Reg(110743, "GDB_434", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => c[AsteroidBonus] = c[AsteroidBonus] + 1),
                Trigger = SpellburstRules.AfterSpell(new AddCardTo(Asteroid, EntityType.DECK, 3))
            });
            // Moonstone Mauler: Battlecry: Shuffle 3 Asteroids into your deck.
            P(110744, "GDB_435", new AddCardTo(Asteroid, EntityType.DECK, 3));
            // Cosmonaut: Battlecry: Discover a spell from your deck. Reduce its Cost by (5). (approx: random deck spell.)
            P(110852, "GDB_443", new CustomTask((g, c, s, t, stack) =>
            {
                var spells = c.DeckZone.OfType<Spell>().ToArray();
                if (spells.Length == 0) return;
                var copy = GiveCard(g, c, s, Pick(g, spells).Card);
                if (copy != null) CostRules.AddModifier((Playable)copy, EffectOperator.SUB, 5);
            }));
            // Planetary Navigator: Battlecry: The next Draenei you play costs (2) less (approx: a Draenei in hand).
            P(110865, "GDB_444", new CustomTask((g, c, s, t, stack) =>
            {
                var d = c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DRAENEI)).ToArray();
                if (d.Length > 0) CostRules.AddModifier((Playable)Pick(g, d), EffectOperator.SUB, 2);
            }));
            // Meteor Storm: Deal $5 damage to all minions. Shuffle 5 Asteroids into your deck.
            P(110872, "GDB_445", ComplexTask.Create(
                new DamageTask(5, EntityType.ALLMINIONS, true),
                new AddCardTo(Asteroid, EntityType.DECK, 5)));
            // Farseer Nobundo: Deathrattle: Open the Galaxy's Lens (approx: equip the weapon).
            Reg(110876, "GDB_447", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var weapon = (Weapon)Entity.FromCard(c, Cards.FromId("GDB_136t"),
                        new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    c.Hero.AddWeapon(weapon);
                    g.DeathProcessingAndAuraUpdate();
                })
            });
            // Murmur: global Battlecry-cost aura not modelled.
            Plain(110881, "GDB_448");
            // Triangulate: Discover a different spell from your deck; shuffle 3 copies into your deck (approx: random deck spell).
            P(110968, "GDB_451", new CustomTask((g, c, s, t, stack) =>
            {
                var spells = c.DeckZone.OfType<Spell>().ToArray();
                if (spells.Length == 0) return;
                var chosen = Pick(g, spells).Card;
                for (int i = 0; i < 3; i++)
                    if (!c.DeckZone.IsFull)
                        c.DeckZone.Add(Entity.FromCard(c, chosen, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id }));
            }));
            // Nebula: Discover two 8-Cost minions to summon with Taunt and Elusive (approx: random summons).
            P(114348, "GDB_479", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    if (c.BoardZone.IsFull) break;
                    var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c).Where(x => x.Cost == 8).ToArray();
                    if (pool.Length == 0) break;
                    var minion = (Minion)Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                    Generic.SummonBlock(g, minion, -1, s);
                    if (minion.IsDead) continue;
                    new Effect(GameTag.TAUNT, EffectOperator.SET, 1).ApplyTo(minion);
                    new Effect(GameTag.CANT_BE_TARGETED_BY_SPELLS, EffectOperator.SET, 1).ApplyTo(minion);
                    new Effect(GameTag.CANT_BE_TARGETED_BY_HERO_POWERS, EffectOperator.SET, 1).ApplyTo(minion);
                }
            }));
            // First Contact: Summon two random 1-Cost minions. Overload: (1).
            P(111185, "GDB_864", new CustomTask((g, c, s, t, stack) => SummonRandomCost(g, c, s, 1, 2)));
            // Ultraviolet Breaker: Battlecry: Deal 3 damage to an enemy minion. Shuffle 3 Asteroids into your deck.
            TE(113677, "GDB_901", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 3, false);
                g.DeathProcessingAndAuraUpdate();
                new AddCardTo(Asteroid, EntityType.DECK, 3).Process(g, c, s, null, new TaskStack());
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);

            // ==================== Priest ====================

            // Orbital Halo: Give a minion +1/+1 and Divine Shield.
            TE(110835, "GDB_439", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_439e"), (IPlayable)s, m);
                m.HasDivineShield = true;
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Mystified To'cha: Battlecry: If the combined Health of both heroes is exactly 42, set your hero's Health to 42.
            P(110839, "GDB_440", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.Hero.Health + c.Opponent.Hero.Health == 42) c.Hero.Health = 42;
            }));
            // Anchorite: overheal rider not modelled.
            Plain(110840, "GDB_441");
            // K'ure, the Light Beyond: Spellburst: Summon a random 3-Cost minion. (Holy does not remove: modelled as normal spend.)
            Reg(110842, "GDB_442", card => card.Power = new Power
            {
                Trigger = SpellburstRules.AfterSpell(new CustomTask((g, c, s, t, stack) => SummonRandomCost(g, c, s, 3, 1)))
            });
            // Shield of Askara: Taunt, Divine Shield, Lifesteal (data).
            Plain(110973, "GDB_452");
            // Overzealous Healer: Deathrattle: Restore 6 Health to the enemy hero. Spellburst: Silence this minion.
            Reg(111010, "GDB_454", card => card.Power = new Power
            {
                DeathrattleTask = new HealTask(6, EntityType.OP_HERO),
                Trigger = SpellburstRules.AfterSpell(new SilenceTask(EntityType.SOURCE))
            });
            // Askara: next-two-Draenei copy rider not modelled.
            Plain(111020, "GDB_455");
            // Lightspeed: Echo (data). Give a minion +1/+2 and Rush.
            TE(111076, "GDB_457", new AddEnchantmentTask("GDB_457e1", EntityType.TARGET),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Divine Star: Deal $3 damage to a minion. Give a random minion in your hand +3 Health.
            TE(111300, "GDB_460", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion m && !m.IsDead) Generic.DamageCharFunc((IPlayable)s, m, 3, true);
                g.DeathProcessingAndAuraUpdate();
                var hand = c.HandZone.OfType<Minion>().ToArray();
                if (hand.Length > 0) Generic.AddEnchantmentBlock(g, Cards.FromId("GDB_460e2"), (IPlayable)s, Pick(g, hand));
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);
            // Gravity Lapse: Set EVERY minion's Attack and Health to the lower of the two.
            P(111424, "GDB_464", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var m in c.BoardZone.Concat(c.Opponent.BoardZone).ToArray())
                {
                    if (m.IsDead) continue;
                    int low = Math.Min(m.AttackDamage, m.Health);
                    m.AttackDamage = low;
                    m.Health = low;
                }
                g.DeathProcessingAndAuraUpdate();
            }));
        }

        // ===================== helpers =====================

        private static void AsteroidDamage(Game g, Controller c, IEntity s)
        {
            int dmg = 1 + c[AsteroidBonus];
            DamageRandomEnemy(g, c, s, dmg);
        }

        private static bool InStarship(Controller c) =>
            c.BoardZone.Any(m => !m.IsDead && m.Card.Tags.ContainsKey(StarshipPieceTag));

        private static T Pick<T>(Game g, IReadOnlyList<T> options)
        {
            if (options.Count > 1) g.OnRandomHappened(true);
            return options.Count == 1 ? options[0] : options[g.Random.Next(options.Count)];
        }

        private static IPlayable GiveCard(Game g, Controller c, IEntity source, Card card)
        {
            if (card == null || c.HandZone.IsFull) return null;
            var e = Entity.FromCard(c, card, new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id });
            Generic.AddHandPhase(c, e);
            return e;
        }

        private static void AddToHand(Game g, Controller c, IEntity source, string id) => GiveCard(g, c, source, Cards.FromId(id));

        private static IPlayable GiveRandom(Game g, Controller c, IEntity source, Func<Card, bool> predicate)
        {
            if (c.HandZone.IsFull) return null;
            var pool = RandomCardTask.GetCardList(source, controller: c).Where(predicate).ToArray();
            if (pool.Length == 0) return null;
            return GiveCard(g, c, source, Pick(g, pool));
        }

        private static void SummonRandomCost(Game g, Controller c, IEntity source, int cost, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (c.BoardZone.IsFull) break;
                var pool = RandomCardTask.GetCardList(source, CardType.MINION, controller: c).Where(x => x.Cost == cost).ToArray();
                if (pool.Length == 0) break;
                new SummonTask(Pick(g, pool).Id).Process(g, c, source, null, new TaskStack());
            }
        }

        private static void DamageRandomEnemy(Game g, Controller c, IEntity source, int amount)
        {
            var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
            if (targets.Length == 0) return;
            Generic.DamageCharFunc((IPlayable)source, Pick(g, targets), amount, false);
            g.DeathProcessingAndAuraUpdate();
        }

        private static void DrawFirstSpell(Game g, Controller c)
        {
            var pick = c.DeckZone.OfType<Spell>().FirstOrDefault();
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static void DrawFirstRace(Game g, Controller c, Race race)
        {
            var pick = c.DeckZone.OfType<Minion>().FirstOrDefault(m => m.Card.IsRace(race));
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static void ApplyRandomBonusEffect(Game g, Minion target)
        {
            if (target == null || target.IsDead) return;
            g.OnRandomHappened(true);
            var tag = new[] { GameTag.DIVINE_SHIELD, GameTag.TAUNT, GameTag.RUSH, GameTag.WINDFURY,
                GameTag.POISONOUS, GameTag.LIFESTEAL, GameTag.REBORN }[g.Random.Next(7)];
            new Effect(tag, EffectOperator.SET, 1).ApplyTo(target);
        }

        private static void BuffRandomDraeneiInHand(Game g, Controller c, IEntity source, string enchantId)
        {
            var pool = c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DRAENEI)).ToArray();
            if (pool.Length == 0) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), (IPlayable)source, Pick(g, pool));
        }

        private static void BuffAllDraeneiInHand(Game g, Controller c, IEntity source, string enchantId)
        {
            foreach (var m in c.HandZone.OfType<Minion>().Where(m => m.Card.IsRace(Race.DRAENEI)).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId(enchantId), (IPlayable)source, m);
        }

        private static Card LastPlayedDraenei(Controller c)
        {
            for (int i = c.PlayHistory.Count - 1; i >= 0; i--)
            {
                var entry = c.PlayHistory[i];
                if (entry.SourceCard != null && entry.SourceCard.IsRace(Race.DRAENEI)) return entry.SourceCard;
            }
            return null;
        }

        private static void ReduceLibrams(Controller c, int amount)
        {
            foreach (var card in c.HandZone.Concat(c.DeckZone).OfType<IPlayable>()
                .Where(p => p.Card.Name != null && p.Card.Name.Contains("Libram", StringComparison.Ordinal)).ToArray())
                CostRules.AddModifier((Playable)card, EffectOperator.SUB, amount);
        }

        private static void DrawFirstLibram(Game g, Controller c)
        {
            var pick = c.DeckZone.OfType<IPlayable>()
                .FirstOrDefault(p => p.Card.Name != null && p.Card.Name.Contains("Libram", StringComparison.Ordinal));
            if (pick != null) Generic.DrawBlock(c, pick);
        }

        private static void GiveCrewmate(Game g, Controller c, IEntity source)
        {
            if (c.HandZone.IsFull) return;
            string[] crew = { "GDB_471t", "GDB_471t2", "GDB_471t3", "GDB_471t4", "GDB_471t5",
                "GDB_471t6", "GDB_471t7", "GDB_471t8" };
            var card = GiveCard(g, c, source, Cards.FromId(crew[g.Random.Next(crew.Length)]));
            if (card is Minion m) ApplyRandomBonusEffect(g, m);
        }

        private static void SummonDeckDemon(Game g, Controller c, IEntity source)
        {
            if (c.DeckZone.IsFull) return;
            var pool = RandomCardTask.GetCardList(source, CardType.MINION, controller: c)
                .Where(x => x.IsRace(Race.DEMON)).ToArray();
            if (pool.Length == 0) return;
            c.DeckZone.Add(Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = source.Id }));
        }

        private static void AirlockOnce(Game g, Controller c, IEntity source)
        {
            new SummonTask("GDB_113t").Process(g, c, source, null, new TaskStack());
            c.Hero.BaseHealth += 5;
        }

        private static void TrimDeck(Game g, Controller c)
        {
            var deck = c.DeckZone.ToArray();
            var keep = new HashSet<IPlayable>(deck.OrderByDescending(p => p.Card.Cost).Take(8));
            foreach (var card in deck)
            {
                if (keep.Contains(card)) continue;
                c.DeckZone.Remove(card);
                c.GraveyardZone.Add(card);
            }
        }

        private static Action<Game, Controller, IEntity, IPlayable, TaskStack> ShuffleHand =>
            (g, c, s, t, stack) =>
            {
                foreach (var card in c.HandZone.ToArray())
                    c.DeckZone.Add(c.HandZone.Remove(card));
            };

        private static bool PlayedElementalLastTurn(Controller c)
        {
            var q = c.Game.HistoryFacts.Query;
            return q.Plays(q.PreviousTurnOf(c.Id)).Any(f => f.ControllerId == c.Id
                && f.DefinitionKnown && f.Definition.ReadDefinition().IsRace(Race.ELEMENTAL));
        }
    }
}
