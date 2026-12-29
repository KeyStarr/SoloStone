using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// Delve into Deepholm (DEEP, a Showdown in the Badlands mini-set) Wild cards. The 37 collectibles here are scripted
    /// as Wild effect modules so they never enter the Standard corpus (DEEP_028 Crystal Cluster is already registered as
    /// a Standard card elsewhere and is deliberately out of this module).
    ///
    /// The set's brand-new keywords (Excavate, Forge, Quickdraw) have no engine rule of their own yet. They are modelled
    /// closest-correct and noted per card:
    /// <list type="bullet">
    /// <item>Excavate is modelled as "add a random Delve treasure to hand and count one excavation on the controller", which
    /// is enough for Sir Finley's "Excavated twice" clause and gives the right flavour.</item>
    /// <item>Quickdraw (Glowstone Gyreworm) triggers only when the card is played the turn it entered hand; a drawn-card
    /// hand entry is recorded in a script slot. The Forge transform itself is not scripted, but the forged printings exist.</item>
    /// <item>Forge prints (Gloomstone Guardian, Glowstone Gyreworm) are registered so a future Forge action can reveal them.</item>
    /// </list>
    /// </summary>
    internal static class DeepCards
    {
        // Controller-private counter of the controller's Excavate actions. Stored on the controller as engine-private
        // state (controller tags >= 1000 are never published to the client), so Sir Finley can read it across turns.
        private const GameTag ExcavatedCount = (GameTag)31200;
        // The turn a Quickdraw card entered hand, so "played the turn it was drawn" can be checked at play time.
        private const GameTag EnteredHandTurn = GameTag.TAG_SCRIPT_DATA_NUM_2;

        private const string Murloc = "EX1_506a";   // 1/1 Murloc Scout token (Sir Finley)
        private const string FrailGhoul = "HERO_11bpt"; // 1/1 Frail Ghoul with Charge, dies at end of turn
        private const string Recruit = "CS2_101t";  // Silver Hand Recruit

        internal static readonly string[] CollectibleIds =
        {
            "DEEP_000", "DEEP_001", "DEEP_002", "DEEP_003", "DEEP_004", "DEEP_005", "DEEP_006", "DEEP_007",
            "DEEP_008", "DEEP_009", "DEEP_010", "DEEP_011", "DEEP_012", "DEEP_013", "DEEP_014", "DEEP_015",
            "DEEP_016", "DEEP_017", "DEEP_018", "DEEP_019", "DEEP_020", "DEEP_021", "DEEP_022", "DEEP_023",
            "DEEP_024", "DEEP_025", "DEEP_026", "DEEP_027", "DEEP_029", "DEEP_030", "DEEP_031", "DEEP_032",
            "DEEP_033", "DEEP_034", "DEEP_035", "DEEP_036", "DEEP_037"
        };

        internal static readonly string[] RelatedIds =
        {
            "DEEP_001e", "DEEP_002t", "DEEP_002t2", "DEEP_002t3", "DEEP_002te", "DEEP_011e", "DEEP_012e",
            "DEEP_013t", "DEEP_015e", "DEEP_017e", "DEEP_019e", "DEEP_020e", "DEEP_024t", "DEEP_027a",
            "DEEP_027b", "DEEP_027t", "DEEP_036e", "DEEP_999t1", "DEEP_999t1e", "DEEP_999t2", "DEEP_999t3",
            "DEEP_999t4", "DEEP_999t4e", "DEEP_999t5"
        };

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

            void Power(int dbfId, string id, ISimpleTask task) =>
                Register(dbfId, id, card => card.Power = new Power { PowerTask = task });

            void Targeted(int dbfId, string id, ISimpleTask task, params PlayReq[] reqs) =>
                Register(dbfId, id, card =>
                {
                    card.SetPlayRequirements(reqs.ToDictionary(req => req, _ => 0));
                    card.Power = new Power { PowerTask = task };
                });

            // ===================== Enchantments / tokens =====================

            // DEEP_001e "A \"New\" Species!": the two printed stats become the other discovered card's stats.
            Register(104522, "DEEP_001e", card => card.Power = new Power
            {
                Enchant = new Enchant(Effects.SetAttack(0), Effects.SetMaxHealth(0)) { UseScriptTag = true }
            });
            // DEEP_002 Elemental Companion tokens.
            Register(102153, "DEEP_002t", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.HAND, Effects.ReduceCost(1)) { Condition = SelfCondition.IsSpell }
            }); // Hiffar: Your spells cost (1) less.
            Register(102154, "DEEP_002t2"); // Luekk: Spell Damage +2 (from data).
            Register(102155, "DEEP_002t3"); // Me'sho: Elusive (from data).
            Register(102156, "DEEP_002te", card => Enchant(card, Effects.ReduceCost(1)));
            Register(105125, "DEEP_011e", card => OneTurnEnchant(card, Effects.Attack_N(3)));
            Register(102251, "DEEP_012e");
            // DEEP_013t Fel Fissure delayed wave: a spell the player can unleash.
            Power(105103, "DEEP_013t", new DamageTask(2, EntityType.ALLMINIONS, spellDmg: true));
            Register(104525, "DEEP_015e");
            // DEEP_017e "Unfortunate Fate": the recruited minion leaves a 1/1 Frail Ghoul behind.
            Register(102420, "DEEP_017e", card => card.Power = new Power
                { DeathrattleTask = new SummonTask(FrailGhoul) });
            Register(104991, "DEEP_019e"); // Crimson Containment (Dormant marker; waking is not scripted).
            // DEEP_020e "Deepmining": permanent "your Battlecries trigger twice".
            Register(104529, "DEEP_020e", card => card.Power = new Power
                { Aura = new Aura(AuraType.CONTROLLER, new Effect(GameTag.EXTRA_BATTLECRIES_BASE, EffectOperator.ADD, 1)) });
            // DEEP_024t / DEEP_027t forged printings.
            Targeted(102425, "DEEP_024t", new DamageTask(5, EntityType.TARGET, spellDmg: false),
                PlayReq.REQ_TARGET_IF_AVAILABLE);
            Register(102431, "DEEP_027t"); // Forged Gloomstone Guardian: Taunt only.
            Register(104574, "DEEP_036e", card => card.Power = new Power
                { Enchant = new Enchant(Effects.SetAttack(0), Effects.SetMaxHealth(0)) { UseScriptTag = true } });

            // Delve treasures (result of Excavate).
            Register(104576, "DEEP_999t1", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is Minion m && !m.IsDead)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("DEEP_999t1e"), (IPlayable)s, m);
                        var enemies = c.Opponent.BoardZone.Interactable.Where(x => !x.IsDead).ToArray();
                        if (enemies.Length > 0)
                        {
                            g.OnRandomHappened(true);
                            Generic.DamageCharFunc((IPlayable)s, enemies[g.Random.Next(enemies.Length)], 2, false);
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                };
            });
            Register(104577, "DEEP_999t1e", card => Enchant(card, Effects.AttackHealth_N(2)));
            Register(104578, "DEEP_999t2", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new DamageTask(2, EntityType.ENEMIES)
                }
            });
            Register(104579, "DEEP_999t3", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => DiscoverElemental(g, c, s))
            });
            Power(104581, "DEEP_999t4", new CustomTask((g, c, s, t, stack) =>
            {
                foreach (var m in c.HandZone.OfType<Minion>().Concat(c.DeckZone.OfType<Minion>()).ToArray())
                    if (m.Id != s.Id) Generic.AddEnchantmentBlock(g, Cards.FromId("DEEP_999t4e"), (IPlayable)s, m);
                foreach (var m in c.BoardZone.Interactable.Where(x => x.Id != s.Id && !x.IsDead).ToArray())
                    Generic.AddEnchantmentBlock(g, Cards.FromId("DEEP_999t4e"), (IPlayable)s, m);
            }));
            Register(104582, "DEEP_999t4e", card => Enchant(card, Effects.AttackHealth_N(3)));
            // DEEP_999t5 The Azerite Murloc: closest-correct — transform other friendly minions into random minions
            // costing (3) more (the "keeping original Costs" bookkeeping is not modelled).
            Power(104584, "DEEP_999t5", new CustomTask((g, c, s, t, stack) =>
            {
                var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c);
                foreach (var m in c.BoardZone.Interactable.Where(x => x.Id != s.Id && !x.IsDead).ToArray())
                {
                    int cost = m.Cost + 3;
                    var options = pool.Where(card => card.Cost == cost).ToArray();
                    if (options.Length == 0) continue;
                    g.OnRandomHappened(true);
                    Generic.ChangeEntityBlock(c, m, options[g.Random.Next(options.Length)], true);
                }
            }));

            // ===================== MAGE =====================

            // DEEP_000 Summoning Ward: Secret: When your turn starts, summon a copy of your highest Cost minion.
            Register(102149, "DEEP_000", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = ComplexTask.Secret(new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        var best = c.BoardZone.Interactable.Where(m => !m.IsDead)
                            .OrderByDescending(m => m.Cost).ThenBy(m => g.Random.Next()).FirstOrDefault();
                        if (best != null) Generic.Copy(c, s, best, Zone.PLAY, preserveBoardMinionState: true);
                    }))
                }
            });

            // DEEP_002 Elemental Companion: Summon a random Elemental Companion.
            Power(102152, "DEEP_002", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.BoardZone.IsFull) return;
                string[] forms = { "DEEP_002t", "DEEP_002t2", "DEEP_002t3" };
                g.OnRandomHappened(true);
                new SummonTask(forms[g.Random.Next(forms.Length)]).Process(g, c, s, t, stack);
            }));

            // DEEP_004 Mantle Shaper: Costs (1) less for each spell you've cast while holding this. Closest-correct:
            // counts the spells this controller has cast this game (a load-time-independent approximation of the hold window).
            Register(102160, "DEEP_004", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => p.Controller.PlayHistory
                    .Count(e => e.SourceCard != null && e.SourceCard.Type == CardType.SPELL), EffectOperator.SUB)
            });

            // ===================== HUNTER =====================

            // DEEP_001 Mismatched Fossils: Discover a Beast and an Undead. Swap their stats. Closest-correct: random
            // picks stand in for the two suspended Discovers; the stat swap is exact.
            Power(102151, "DEEP_001", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.HandZone.FreeSpace < 2) return;
                var beasts = RandomCardTask.GetCardList(s, CardType.MINION, race: Race.BEAST, controller: c).ToArray();
                var undead = RandomCardTask.GetCardList(s, CardType.MINION, race: Race.UNDEAD, controller: c).ToArray();
                if (beasts.Length == 0 || undead.Length == 0) return;
                g.OnRandomHappened(true);
                var a = Entity.FromCard(c, beasts[g.Random.Next(beasts.Length)], zone: c.HandZone);
                var b = Entity.FromCard(c, undead[g.Random.Next(undead.Length)], zone: c.HandZone);
                if (a is Minion ma && b is Minion mb)
                {
                    int aAtk = ma.AttackDamage, aHp = ma.Health, bAtk = mb.AttackDamage, bHp = mb.Health;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("DEEP_001e"), (IPlayable)s, ma, bAtk, bHp);
                    Generic.AddEnchantmentBlock(g, Cards.FromId("DEEP_001e"), (IPlayable)s, mb, aAtk, aHp);
                }
            }));

            // DEEP_003 Shimmer Shot: Deal $1 damage. Summon a random minion of that Cost.
            Targeted(102158, "DEEP_003", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is ICharacter target)) return;
                int dealt = Generic.DamageCharFunc((IPlayable)s, target, 1, true);
                g.DeathProcessingAndAuraUpdate();
                if (dealt <= 0 || c.BoardZone.IsFull) return;
                int cost = Math.Min(10, dealt);
                var work = new TaskStack();
                new RandomMinionTask(GameTag.COST, cost).Process(g, c, s, t, work);
                new SummonTask().Process(g, c, s, t, work);
            }), PlayReq.REQ_TARGET_TO_PLAY);

            // DEEP_005 Obsidian Revenant: Taunt. Deathrattle: summon two random Deathrattle minions cost (3) or less.
            Register(102161, "DEEP_005", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c)
                        .Where(card => card[GameTag.DEATHRATTLE] != 0 && card.Cost <= 3).ToArray();
                    for (int i = 0; i < 2 && !c.BoardZone.IsFull && pool.Length > 0; i++)
                    {
                        g.OnRandomHappened(true);
                        new SummonTask(pool[g.Random.Next(pool.Length)].Id).Process(g, c, s, t, stack);
                    }
                })
            });

            // ===================== PALADIN =====================

            // DEEP_007 Sir Finley, the Intrepid: Battlecry: If you've Excavated twice, transform all enemy minions into 1/1 Murlocs.
            Power(102163, "DEEP_007", new CustomTask((g, c, s, t, stack) =>
            {
                if (c[ExcavatedCount] < 2) return;
                foreach (var enemy in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                    Generic.ChangeEntityBlock(c.Opponent, enemy, Cards.FromId(Murloc), true);
            }));

            // DEEP_018 Shroomscavate: Give a minion Divine Shield. Excavate a treasure.
            Targeted(104526, "DEEP_018", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion m && !m.IsDead)
                    new Effect(GameTag.DIVINE_SHIELD, EffectOperator.SET, 1).ApplyTo(m);
                Excavate(g, c, s);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);

            // DEEP_033 Fossilized Kaleidosaur: Battlecry: Gain two random Bonus Effects. Excavate a treasure.
            Power(102728, "DEEP_033", new CustomTask((g, c, s, t, stack) =>
            {
                if (s is Minion self) BonusEffects.GiveRandom(self, (IPlayable)s, 2);
                Excavate(g, c, s);
            }));

            // ===================== SHAMAN =====================

            // DEEP_008 Needlerock Totem: At the end of your turn, gain 2 Armor and draw a card.
            Register(102172, "DEEP_008", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = ComplexTask.Create(new ArmorTask(2), new DrawTask())
                }
            });

            // DEEP_009 Digging Straight Down: Deal $8 damage to a minion. Excavate a treasure.
            Targeted(102173, "DEEP_009", new CustomTask((g, c, s, t, stack) =>
            {
                if (t is Minion m && !m.IsDead)
                {
                    Generic.DamageCharFunc((IPlayable)s, m, 8, true);
                    g.DeathProcessingAndAuraUpdate();
                }
                Excavate(g, c, s);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);

            // ===================== WARRIOR =====================

            // DEEP_010 Aftershocks: Deal 1 damage to all minions, three times. Costs (2) less if you cast a spell last turn.
            Register(102175, "DEEP_010", card =>
            {
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            new DamageTask(1, EntityType.ALLMINIONS, true).Process(g, c, s, t, stack);
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                };
                card.Power.Aura = new AdaptiveCostEffect(p => CastSpellLastTurn(p.Controller) ? 2 : 0, EffectOperator.SUB);
            });

            // DEEP_011 Burning Heart: Deal $2 damage to a minion. If it survives, give your hero +3 Attack this turn.
            Targeted(102249, "DEEP_011", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                bool survives = !m.IsDead && m.Health > 0;
                int dealt = Generic.DamageCharFunc((IPlayable)s, m, 2, true);
                g.DeathProcessingAndAuraUpdate();
                if (m.Zone == m.Controller.BoardZone && !m.IsDead)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("DEEP_011e"), (IPlayable)s, c.Hero);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);

            // DEEP_019 Crimson Expanse: Location. Choose a damaged minion. Summon a copy of it that goes Dormant one turn.
            // Closest-correct: summons the copy immediately (the Dormant one-turn delay is not modelled).
            Register(104530, "DEEP_019", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.Minion,
                    TargetCondition = (c, p) => p is Minion m && !m.IsDead && m.Damage > 0,
                    Task = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion victim) || victim.IsDead || c.BoardZone.IsFull) return;
                        Generic.Copy(c, s, victim, Zone.PLAY, preserveBoardMinionState: true);
                    })
                }
            });

            // DEEP_020 Deepminer Brann: Battlecry: If your deck started with no duplicates, your Battlecries trigger twice
            // for the rest of the game.
            Power(104528, "DEEP_020", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.StartedWithoutDuplicates) return;
                var e = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("DEEP_020e"));
                e.Power.Aura.Activate(e);
            }));

            // DEEP_029 Trogg Gemtosser: Finale: Deal 1 damage to a random enemy for each of your Mana Crystals.
            Power(102434, "DEEP_029", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.RemainingMana != 0) return; // Finale: spent all Mana
                int crystals = Math.Max(0, c.BaseMana);
                for (int i = 0; i < crystals; i++)
                {
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                        .Concat(new ICharacter[] { c.Opponent.Hero }).Where(x => !x.IsDead).ToArray();
                    if (enemies.Length == 0) break;
                    g.OnRandomHappened(true);
                    Generic.DamageCharFunc((IPlayable)s, enemies[g.Random.Next(enemies.Length)], 1, false);
                    g.DeathProcessingAndAuraUpdate();
                }
            }));

            // ===================== DEMON HUNTER =====================

            // DEEP_012 Shadestone Skulker: Rush. Battlecry: Take your weapon and gain its stats. Deathrattle: Give it back.
            // Closest-correct: gains the weapon's stats but does not strip the weapon, so the give-back is a no-op.
            Power(102250, "DEEP_012", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(s is Minion self) || c.Hero.Weapon == null) return;
                var w = c.Hero.Weapon;
                Generic.AddEnchantmentBlock(g, Cards.FromId("DEEP_012e"), (IPlayable)s, self);
                new Effect(GameTag.ATK, EffectOperator.ADD, w.AttackDamage).ApplyTo(self);
                new Effect(GameTag.HEALTH, EffectOperator.ADD, w.Durability).ApplyTo(self);
            }));

            // DEEP_013 Fel Fissure: Deal $2 damage to all minions. At the start of your next turn, deal $2 more.
            // Closest-correct: the delayed wave is handed to the player as DEEP_013t.
            Power(102252, "DEEP_013", new CustomTask((g, c, s, t, stack) =>
            {
                new DamageTask(2, EntityType.ALLMINIONS, true).Process(g, c, s, t, stack);
                g.DeathProcessingAndAuraUpdate();
                if (!c.HandZone.IsFull) new AddCardTo("DEEP_013t", EntityType.HAND).Process(g, c, s, t, stack);
            }));

            // ===================== ROGUE =====================

            // DEEP_014 Quick Pick: After your hero attacks, draw a card.
            Register(102254, "DEEP_014", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new DrawTask()
                }
            });

            // DEEP_022 Fool's Gold: Get a random Golden Pirate and Elemental from other classes. Closest-correct: the
            // cards are handed over non-golden (golden rendering is cosmetic in this engine).
            Power(102421, "DEEP_022", new CustomTask((g, c, s, t, stack) =>
            {
                GiveOtherClass(g, c, s, CardType.MINION, Race.PIRATE);
                GiveOtherClass(g, c, s, CardType.MINION, Race.ELEMENTAL);
            }));

            // ===================== DEATH KNIGHT =====================

            // DEEP_015 Prosthetic Hand: Magnetic, Reborn. Can Magnetize to Mechs or Undead (keywords and allowed races in data).
            Register(104524, "DEEP_015");

            // DEEP_016 Quartzite Crusher: Lifesteal. Freeze any character damaged by your hero.
            Register(104523, "DEEP_016", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DEAL_DAMAGE)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.CurrentEventData?.EventTarget is ICharacter victim && !victim.IsDead && victim.Controller != c)
                            victim.IsFrozen = true;
                    })
                }
            });

            // DEEP_017 Mining Casualties: Summon two Silver Hand Recruits with "Deathrattle: Summon a 1/1 Frail Ghoul".
            Power(102418, "DEEP_017", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2 && !c.BoardZone.IsFull; i++)
                {
                    var recruit = (Minion)Entity.FromCard(c, Cards.FromId(Recruit));
                    Generic.SummonBlock(g, recruit, -1, s);
                    if (recruit.Zone == c.BoardZone)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("DEEP_017e"), (IPlayable)s, recruit);
                }
            }));

            // ===================== PRIEST =====================

            // DEEP_021 Shadow Word: Steal: Return an enemy minion to YOUR hand.
            Targeted(104537, "DEEP_021", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead || m.Controller == c || c.HandZone.IsFull) return;
                var owner = m.Controller;
                owner.BoardZone.Remove(m);
                owner.SetasideZone.Add(m);
                Entity.FromCard(c, m.Card, zone: c.HandZone);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET, PlayReq.REQ_ENEMY_TARGET);

            // DEEP_023 Hidden Gem: Stealth. At the end of your turn, restore 2 Health to all friendly characters.
            Register(102422, "DEEP_023", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var targets = c.BoardZone.Interactable.Where(m => !m.IsDead).Cast<ICharacter>()
                            .Concat(new ICharacter[] { c.Hero }).Where(x => !x.IsDead).ToArray();
                        HeatingRulesHeal(g, (IPlayable)s, targets, 2);
                    })
                }
            });

            // DEEP_024 Glowstone Gyreworm: Lifesteal. Quickdraw: Deal 5 damage. Forge: change Quickdraw to Battlecry.
            // Base printing: the Quickdraw shot fires only when played the turn it entered hand.
            Register(102424, "DEEP_024", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } });
                card.Power = new Power
                {
                    HandEntryTask = new CustomTask((g, c, s, t, stack) => s[EnteredHandTurn] = g.Turn),
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s[EnteredHandTurn] != g.Turn) return; // not a Quickdraw play
                        if (t is ICharacter target && !target.IsDead)
                        {
                            Generic.DamageCharFunc((IPlayable)s, target, 5, false);
                            g.DeathProcessingAndAuraUpdate();
                        }
                    })
                };
            });

            // DEEP_025 Shattered Reflections: Choose a minion. Add a copy to your hand, deck, and battlefield.
            Targeted(102423, "DEEP_025", new CustomTask((g, c, s, t, stack) =>
            {
                if (!(t is Minion m) || m.IsDead) return;
                if (!c.HandZone.IsFull) Entity.FromCard(c, m.Card, zone: c.HandZone);
                if (!c.DeckZone.IsFull) Entity.FromCard(c, m.Card, zone: c.DeckZone);
                if (!c.BoardZone.IsFull) Generic.Copy(c, s, m, Zone.PLAY, preserveBoardMinionState: true);
            }), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET);

            // DEEP_026 Pendant of Earth: Discover a minion from your deck. Restore Health to your hero equal to its Cost.
            // Closest-correct: a random deck minion stands in for the deck Discover.
            Power(102426, "DEEP_026", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.HandZone.IsFull) return;
                var minions = c.DeckZone.OfType<Minion>().ToArray();
                if (minions.Length == 0) return;
                g.OnRandomHappened(true);
                var pick = minions[g.Random.Next(minions.Length)];
                int cost = pick.Cost;
                c.DeckZone.Remove(pick);
                Generic.AddHandPhase(c, pick);
                if (cost > 0) HeatingRulesHeal(g, (IPlayable)s, new ICharacter[] { c.Hero }, cost);
            }));

            Apply2(register);
        }

        // Druid, Warlock and Neutral cards (a second block to keep each method readable).
        private static void Apply2(Action<int, string, Action<Card>> register)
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

            void Power(int dbfId, string id, ISimpleTask task) =>
                Register(dbfId, id, card => card.Power = new Power { PowerTask = task });

            // ---- Druid ----
            // DEEP_027 Gloomstone Guardian: Taunt, Choose One - Discard 2 cards; or Destroy one of your Mana Crystals. Forge: Do NEITHER.
            SabberStoneCore.Loader.ChooseOneOptions.Overrides["DEEP_027"] = new[] { "DEEP_027a", "DEEP_027b" };
            Register(102427, "DEEP_027", card => card.Power = new Power());
            Power(102428, "DEEP_027a", new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = 0; i < 2 && c.HandZone.Count > 0; i++)
                {
                    g.OnRandomHappened(true);
                    Generic.DiscardBlock(c, c.HandZone[g.Random.Next(c.HandZone.Count)]);
                }
            }));
            Power(102430, "DEEP_027b", new CustomTask((g, c, s, t, stack) =>
            {
                if (c.BaseMana <= 0) return;
                c.BaseMana -= 1;
                if (c.UsedMana > c.BaseMana) c.UsedMana = c.BaseMana;
                if (c.TemporaryMana > c.BaseMana) c.TemporaryMana = Math.Max(0, c.BaseMana - c.UsedMana);
            }));

            // ---- Warlock ----
            // DEEP_030 Elementium Geode: Battlecry and Deathrattle: Draw a card. Deal 2 damage to your hero.
            Register(102435, "DEEP_030", card =>
            {
                ISimpleTask DrawAndHurt() => ComplexTask.Create(new DrawTask(),
                    new CustomTask((g, c, s, t, stack) => c.Hero.TakeDamage((IPlayable)s, 2)));
                card.Power = new Power { PowerTask = DrawAndHurt(), DeathrattleTask = DrawAndHurt() };
            });

            // DEEP_031 Chaos Creation: Deal $6 damage. Summon a random 6-Cost minion. Destroy the bottom 6 cards of your deck.
            Register(102443, "DEEP_031", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (t is ICharacter target && !target.IsDead)
                        {
                            Generic.DamageCharFunc((IPlayable)s, target, 6, true);
                            g.DeathProcessingAndAuraUpdate();
                        }
                        if (!c.BoardZone.IsFull)
                        {
                            var work = new TaskStack();
                            new RandomMinionTask(GameTag.COST, 6).Process(g, c, s, t, work);
                            new SummonTask().Process(g, c, s, t, work);
                        }
                        for (int i = 0; i < 6 && !c.DeckZone.IsEmpty; i++)
                            c.GraveyardZone.Add(c.DeckZone.Remove(c.DeckZone[0]));
                    })
                };
            });

            // DEEP_032 Soulfreeze: Freeze a minion and its neighbors. Deal damage to your hero equal to the number Frozen.
            Register(102724, "DEEP_032", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion m) || m.IsDead) return;
                        var victims = new List<Minion> { m };
                        victims.AddRange(m.GetAdjacentMinions().Where(x => !x.IsDead));
                        int frozen = 0;
                        foreach (var victim in victims)
                        {
                            if (victim.IsFrozen) continue;
                            victim.IsFrozen = true;
                            if (victim.IsFrozen) frozen++;
                        }
                        if (frozen > 0) c.Hero.TakeDamage((IPlayable)s, frozen);
                    })
                };
            });

            // ---- Neutral ----
            // DEEP_006 Stone Drake: Divine Shield, Taunt, Lifesteal, Elusive (all from data).
            Register(102162, "DEEP_006");

            // DEEP_034 Shale Spider: Battlecry: If you played an Elemental last turn, draw a card.
            Power(102732, "DEEP_034", new CustomTask((g, c, s, t, stack) =>
            {
                if (SelfCondition.ElementalPlayedLastTurn.Eval((IPlayable)s)) new DrawTask().Process(g, c, s, t, stack);
            }));

            // DEEP_035 Iridescent Gyreworm: Deathrattle: Give each of your minions a random Bonus Effect.
            Register(102733, "DEEP_035", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.BoardZone.Interactable.Where(x => !x.IsDead).ToArray())
                        BonusEffects.GiveRandom(m, (IPlayable)s, 1);
                })
            });

            // DEEP_036 Therazane: Taunt. Deathrattle: Double the stats of all Elementals in your hand and deck.
            Register(104573, "DEEP_036", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (var m in c.HandZone.OfType<Minion>().Concat(c.DeckZone.OfType<Minion>()).ToArray())
                        if (m.Card.IsRace(Race.ELEMENTAL))
                            Generic.AddEnchantmentBlock(g, Cards.FromId("DEEP_036e"), (IPlayable)s, m,
                                m.AttackDamage * 2, m.Health * 2);
                })
            });

            // DEEP_037 Maruut Stonebinder: Battlecry: If your deck started with no duplicates, Discover an Elemental to
            // summon. Add the others to your hand. Closest-correct: the Discovers resolve as a random pick among three.
            Power(102741, "DEEP_037", new CustomTask((g, c, s, t, stack) =>
            {
                if (!c.StartedWithoutDuplicates) return;
                DiscoverElemental(g, c, s);
            }));
        }

        // ---- shared helpers ----

        private static void Enchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) };

        private static void OneTurnEnchant(Card card, IEffect effect) =>
            card.Power = new Power { Enchant = new Enchant(effect) { IsOneTurnEffect = true } };

        private static void HeatingRulesHeal(Game g, IPlayable source, IEnumerable<ICharacter> targets, int amount) =>
            HealingRules.Heal(source, targets.Where(x => x != null && !x.IsDead).ToArray(), amount);

        private static bool CastSpellLastTurn(Controller c) =>
            c.Game.HistoryFacts.Query.Casts(c.Game.HistoryFacts.Query.PreviousTurnOf(c.Id))
                .Any(f => f.ControllerId == c.Id && f.CasterKind == HistoryCastKind.Player
                    && f.Outcome == HistoryCastOutcome.Completed);

        // Excavate: hand the controller a random Delve treasure and count one excavation.
        private static void Excavate(Game g, Controller c, IEntity source)
        {
            if (!c.HandZone.IsFull)
            {
                string[] treasure = { "DEEP_999t1", "DEEP_999t2", "DEEP_999t3", "DEEP_999t4", "DEEP_999t5" };
                g.OnRandomHappened(true);
                var card = Entity.FromCard(c, Cards.FromId(treasure[g.Random.Next(treasure.Length)]));
                card[GameTag.DISPLAYED_CREATOR] = source.Id;
                Generic.AddHandPhase(c, card);
            }
            c[ExcavatedCount] = c[ExcavatedCount] + 1;
        }

        // Give a random card of the given race from a class other than the controller's own.
        private static void GiveOtherClass(Game g, Controller c, IEntity source, CardType type, Race race)
        {
            if (c.HandZone.IsFull) return;
            var pool = RandomCardTask.GetCardList(source, type, race: race, controller: c)
                .Where(card => card.Class != c.HeroClass && card.Class != CardClass.NEUTRAL).ToArray();
            if (pool.Length == 0) return;
            g.OnRandomHappened(true);
            var entity = Entity.FromCard(c, pool[g.Random.Next(pool.Length)]);
            entity[GameTag.DISPLAYED_CREATOR] = source.Id;
            Generic.AddHandPhase(c, entity);
        }

        // Discover an Elemental to summon (if there is board space) and add the other two offers to hand.
        private static void DiscoverElemental(Game g, Controller c, IEntity source)
        {
            var pool = RandomCardTask.GetCardList(source, CardType.MINION, race: Race.ELEMENTAL, controller: c)
                .Where(card => card.Type == CardType.MINION).ToArray();
            if (pool.Length == 0) return;
            var offers = new List<Card>();
            var remaining = pool.ToList();
            for (int i = 0; i < 3 && remaining.Count > 0; i++)
            {
                int index = g.Random.Next(remaining.Count);
                offers.Add(remaining[index]);
                remaining.RemoveAt(index);
            }
            int chosen = g.Random.Next(offers.Count);
            if (!c.BoardZone.IsFull)
            {
                var summon = Entity.FromCard(c, offers[chosen]);
                Generic.SummonBlock(g, (Minion)summon, -1, source);
            }
            else
            {
                if (!c.HandZone.IsFull) Generic.AddHandPhase(c, Entity.FromCard(c, offers[chosen]));
            }
            for (int i = 0; i < offers.Count && !c.HandZone.IsFull; i++)
                if (i != chosen) Generic.AddHandPhase(c, Entity.FromCard(c, offers[i]));
        }
    }
}
