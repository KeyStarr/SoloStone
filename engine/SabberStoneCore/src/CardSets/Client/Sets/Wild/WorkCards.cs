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

namespace SabberStoneCore.CardSets.Client.Sets.Wild
{
    /// <summary>
    /// WORK_ ("Travel Tour") Wild collectible cards from the violet-hold meta. These 38 cards are scripted as Wild
    /// effect modules so they never enter the Standard corpus. A few cards are implemented as closest-correct
    /// approximations (recorded in comments and the proof): Dreamplanner Zephrys' "potentially perfect" wish is modeled
    /// as a fixed tour choice that grants random cards, and Number Cruncher's "Choose Thrice" is modeled as a single
    /// two-way choice applied three times.
    /// </summary>
    internal static class WorkCards
    {
        private const string Coin = "GAME_005";
        private const string Banana = "EX1_014t";
        private const string SilverHandRecruit = "CS2_101t";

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

            // ---------------- Enchantments and tokens ----------------
            Register(110845, "WORK_001e", card => Enchant(card));            // Reassured (stat carrier, applied directly)
            Register(110851, "WORK_001e2", card => Enchant(card));           // Trusting
            Register(110752, "WORK_002e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(110755, "WORK_004e", card => Enchant(card, Effects.SetCost(1)));
            Register(117637, "WORK_005e", card => Enchant(card, Effects.Attack_N(2),
                new Effect(GameTag.DURABILITY, EffectOperator.ADD, 2)));
            Register(110764, "WORK_011e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(110766, "WORK_013e", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));
            Register(111554, "WORK_015e", card => Enchant(card, Effects.ReduceCost(6)));
            Register(110770, "WORK_017e", card => OneTurnEnchant(card, Effects.Immune, Effects.Attack_N(2), Effects.Health_N(2)));
            Register(112378, "WORK_017e2", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(2)));
            Register(112380, "WORK_017te", card => Enchant(card));
            Register(112395, "WORK_018t");
            Register(117638, "WORK_021e", card => Enchant(card, Effects.Attack_N(4), Effects.Health_N(4)));
            Register(110784, "WORK_022e", card => OneTurnEnchant(card, Effects.Attack_N(3),
                new Effect(CombatRules.Cleave, EffectOperator.SET, 1)));
            Register(110790, "WORK_025a");                                   // Aggressive Projections (+2 Attack)
            Register(110791, "WORK_025ae", card => Enchant(card, Effects.Attack_N(2)));
            Register(110792, "WORK_025b");                                   // Conservative Forecast (+2 Health)
            Register(110793, "WORK_025be", card => Enchant(card, Effects.Health_N(2)));
            Register(113338, "WORK_026e", card => Enchant(card));
            Register(113340, "WORK_026e2", card => Enchant(card));
            Register(123428, "WORK_026e3", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    SingleTask = new CustomTask(BurnTick)
                }
            });
            Register(110856, "WORK_041e", card => Enchant(card));
            Register(113333, "WORK_042e", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new CustomTask(ResummonCaptured)
                }
            });
            Register(112388, "WORK_050e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(2)));
            Register(113336, "WORK_063e", card => Enchant(card));
            Register(117643, "WORK_070e", card => Enchant(card));

            // Handle with Bear's two 3/3 Taunt Bears grow +1/+1 each end of turn while in hand.
            Register(110787, "WORK_024t", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new AddEnchantmentTask("WORK_024te", EntityType.SOURCE)
                }
            });
            Register(110788, "WORK_024te", card => Enchant(card, Effects.Attack_N(1), Effects.Health_N(1)));

            // Flip-pair brochure tokens (non-collectible). Rendered effects mirror the collectible side.
            Register(112379, "WORK_017t", card => TargetedSpell(card,
                new AddEnchantmentTask("WORK_017e", EntityType.TARGET), PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));
            Register(110847, "WORK_030t", card => TargetedSpell(card, new CustomTask(IcecrownBrochure),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));
            Register(112389, "WORK_050t", card => Spell(card, new CustomTask(UngoroBrochure)));

            // Dreamplanner Zephrys' three Travel Tour choice tokens.
            Register(110820, "WORK_027t1", card => Spell(card, new CustomTask(WishTwoCards)));
            Register(110821, "WORK_027t2", card => Spell(card, new CustomTask(WishTwoCards)));
            Register(110822, "WORK_027t3", card => Spell(card, new CustomTask(WishTwoCards)));

            // ---------------- Paladin ----------------
            // Trust Fall: Discover two minions that cost (5) or less. They gain each other's Attack and Health.
            Register(110844, "WORK_001", card => Spell(card, new DiscoverTask(CardType.MINION,
                tagValueCriteria: (GameTag.COST, RelaSign.LEQ, 5), choiceAction: ChoiceAction.STACK,
                afterDiscoverTask: new CustomTask(TrustFall), repeat: 2)));

            // Busy-Bot: Battlecry: Give your 1-Attack minions +1/+1.
            Register(110751, "WORK_002", card => Spell(card, new CustomTask(BusyBot)));

            // Vacation Planning: Restore #4 Health. Summon 3 Silver Hand Recruits. Draw 2 cards.
            Register(110753, "WORK_003", card => Spell(card, ComplexTask.Create(
                new HealTask(4, EntityType.HERO), new SummonTask(SilverHandRecruit, 3), new DrawTask(2))));

            // ---------------- Rogue ----------------
            // Agency Espionage: Shuffle a card from each other class into your deck. They cost (1). Draw one.
            Register(110754, "WORK_004", card => Spell(card, new CustomTask(AgencyEspionage)));

            // Sharp Shipment: Give your weapon +2/+2.
            Register(110756, "WORK_005", card => Spell(card, new AddEnchantmentTask("WORK_005e", EntityType.WEAPON)));

            // Robocaller: Battlecry: Draw an {0}, {1}, and {2}-Cost card (random numbers each turn).
            Register(110757, "WORK_006", card => Spell(card, new CustomTask(Robocaller)));

            // ---------------- Warlock ----------------
            // Deadline: Tradeable, Temporary. Destroy a minion.
            Register(110759, "WORK_007", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new DestroyTask(EntityType.TARGET),
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        TriggerActivation = TriggerActivation.HAND,
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask(DiscardIfInHand)
                    }
                };
            });

            // Fine Print: Deal $4 damage to all minions. (Excess damage hits your hero.)
            Register(110760, "WORK_008", card => Spell(card, new CustomTask(FinePrint)));

            // Imployee of the Month: Battlecry: Give a friendly minion Lifesteal.
            Register(110761, "WORK_009", card => TargetedSpell(card,
                new ApplyEffectTask(EntityType.TARGET, Effects.Lifesteal),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));

            // ---------------- Death Knight ----------------
            // Travel Security: Taunt. Deathrattle: Summon a random 8-Cost minion.
            Register(110762, "WORK_010", card => card.Power = new Power
            {
                DeathrattleTask = ComplexTask.Create(new RandomMinionTask(GameTag.COST, 8), new SummonTask())
            });

            // ---------------- Shaman ----------------
            // Hydration Totem: At the end of your turn, give adjacent minions +1/+1.
            Register(110763, "WORK_011", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new CustomTask(HydrationTotem)
                }
            });

            // Icecrown Brochure: Deal $3 damage to a minion and Freeze its neighbors. (Flips each turn.)
            Register(110848, "WORK_030", card => TargetedSpell(card, new CustomTask(IcecrownBrochure),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));

            // ---------------- Mage ----------------
            // Huddle Up: Fill your board with random Naga.
            Register(110794, "WORK_012", card => Spell(card, new CustomTask(HuddleUp)));

            // Burndown: Draw 3 cards and light them on fire. In 3 turns, any still in hand are destroyed!
            Register(110795, "WORK_026", card => Spell(card, new CustomTask(Burndown)));

            // Portalmancer Skyla: Rogue Tourist. Battlecry: Swap the Costs of the lowest and highest Cost spells in hand.
            Register(110965, "WORK_063", card => Spell(card, new CustomTask(PortalmancerSkyla)));

            // ---------------- Shaman (legendary) ----------------
            // Turbulus: Hunter Tourist. Battlecry: Give +1/+1 to all other Battlecry minions in hand, deck, and battlefield.
            Register(110765, "WORK_013", card => Spell(card, new CustomTask(Turbulus)));

            // ---------------- Demon Hunter ----------------
            // Demonic Deal: Lifesteal. Deal $4 damage to a minion. Put a random Demon that costs (5) or more on top of your deck.
            Register(110767, "WORK_014", card => TargetedSpell(card, ComplexTask.Create(
                new DamageTask(4, EntityType.TARGET, spellDmg: true), new CustomTask(RandomDemonOnTop)),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));

            // Spirit Peddler: Rush. Deathrattle: Reduce the Cost of a random minion in your hand by (6).
            Register(110768, "WORK_015", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(SpiritPeddler)
            });

            // Infernal Stapler: After your hero attacks, deal 3 damage to your hero.
            Register(110769, "WORK_016", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new DamageTask(3, EntityType.HERO)
                }
            });

            // ---------------- Priest ----------------
            // Silvermoon Brochure: Give a minion Immune this turn and +2/+2. (Flips each turn.)
            Register(110771, "WORK_017", card => TargetedSpell(card,
                new AddEnchantmentTask("WORK_017e", EntityType.TARGET),
                PlayReq.REQ_TARGET_TO_PLAY, PlayReq.REQ_MINION_TARGET));

            // Envoy of Prosperity: Battlecry: Put the highest Cost card in your hand on top of your deck.
            Register(110849, "WORK_031", card => Spell(card, new CustomTask(EnvoyOfProsperity)));

            // Job Shadower: Battlecry: If your hero took damage this turn, summon a copy of this.
            Register(110850, "WORK_032", card => Spell(card, new CustomTask(JobShadower)));

            // ---------------- Hunter ----------------
            // Workhorse: Deathrattle: Summon two 2/1 Ponies.
            Register(110772, "WORK_018", card => card.Power = new Power
            {
                DeathrattleTask = new SummonTask("WORK_018t", 2)
            });

            // Cash Cow: Taunt. Whenever this takes damage, get a Coin.
            Register(110775, "WORK_019", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new AddCardTo(Coin, EntityType.HAND)
                }
            });

            // Monkey Business: Add 8 Bananas to your hand. Any that can't fit are randomly fed to friendly minions in play.
            Register(110776, "WORK_020", card => Spell(card, new CustomTask(MonkeyBusiness)));

            // ---------------- Warrior ----------------
            // Reserved Spot: Give a random minion in your hand +4/+4. If it's the only one there, reduce its Cost by (2).
            Register(110780, "WORK_021", card => Spell(card, new CustomTask(ReservedSpot)));

            // Punch Card: Give your hero +3 Attack and "Also damages adjacent minions" this turn.
            Register(110783, "WORK_022", card => Spell(card, new AddEnchantmentTask("WORK_022e", EntityType.HERO)));

            // Alloy Advisor: Taunt. Whenever this takes damage, gain 3 Armor.
            Register(110785, "WORK_023", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new ArmorTask(3)
                }
            });

            // ---------------- Druid ----------------
            // Handle with Bear: Get two 3/3 Bears with Taunt. Each turn they are in your hand, they gain +1/+1.
            Register(110786, "WORK_024", card => Spell(card, new AddCardTo("WORK_024t", EntityType.HAND, 2)));

            // Number Cruncher: Rush, Taunt. Choose Thrice - Gain +2 Attack; or +2 Health.
            Register(110789, "WORK_025", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/WORK_025/v1",
                    new DiscoverThenContinueTask("WORK_025a", "WORK_025b"),
                    new CustomTask(NumberCruncher))
            });

            // Un'Goro Brochure: Draw two minions. Give them +2/+2. (Flips each turn.)
            Register(110882, "WORK_050", card => Spell(card, new CustomTask(UngoroBrochure)));

            // ---------------- Neutral ----------------
            // Dreamplanner Zephrys: Battlecry: Choose a Travel Tour to get two potentially perfect cards from it.
            Register(110796, "WORK_027", card => card.Power = new Power
            {
                PowerTask = new DecisionBattlecryTask("wild/WORK_027/v1",
                    new DiscoverThenContinueTask("WORK_027t1", "WORK_027t2", "WORK_027t3"),
                    new CustomTask(DreamplannerZephrys))
            });

            // Eternal Layover: Give ALL minions Reborn, then destroy all minions.
            Register(112372, "WORK_028", card => Spell(card, ComplexTask.Create(
                new ApplyEffectTask(EntityType.ALLMINIONS, new Effect(GameTag.REBORN, EffectOperator.SET, 1)),
                new DestroyTask(EntityType.ALLMINIONS))));

            // Clumsy Steward: After ANY card is drawn, make it Temporary.
            Register(110853, "WORK_040", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DRAW)
                {
                    TriggerSource = TriggerSource.ALL,
                    SingleTask = new CustomTask(MakeDrawnTemporary)
                }
            });

            // Busy Peon: Deathrattle: Your next location costs (2) less.
            Register(110855, "WORK_041", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(BusyPeon)
            });

            // Carnivorous Cubicle: Battlecry: Destroy a friendly minion. Summon a copy of it at the end of your turns.
            Register(110858, "WORK_042", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } });
                card.Power = new Power { PowerTask = new CustomTask(CarnivorousCubicle) };
            });

            // Travelmaster Dungar: Battlecry: Summon three minions from your deck that are from different expansions.
            Register(110859, "WORK_043", card => Spell(card, new CustomTask(TravelmasterDungar)));

            // Soul Searching: Discover a card from your deck. Spend 5 Corpses to copy it.
            Register(111485, "WORK_070", card =>
            {
                DiscoverRealRules.RegisterCopyListener(card, (c, source, real, delivered) =>
                {
                    if (!c.Game.EnableCorpses || CorpseRules.Available(c) < 5) return;
                    if (!CorpseRules.TrySpend(c, 5, (IEntity)source)) return;
                    Generic.Copy(c, (IEntity)source, real, Zone.HAND);
                });
                card.Power = new Power { PowerTask = new DecisionSpellTask("wild/WORK_070/v1",
                    new DiscoverThenContinueTask(DiscoverEntitySource.Deck, DiscoverEntityAction.CopyToHand, markDiscover: true)) };
            });
        }

        // ---------------- configuration helpers ----------------

        private static void Spell(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void TargetedSpell(Card card, ISimpleTask task, params PlayReq[] requirements)
        {
            var dict = new Dictionary<PlayReq, int>();
            foreach (var req in requirements) dict[req] = 0;
            card.SetPlayRequirements(dict);
            card.Power = new Power { PowerTask = task };
        }

        private static void Enchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) };

        private static void OneTurnEnchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) { IsOneTurnEffect = true } };

        private static T Pick<T>(Game game, T[] options)
        {
            if (options.Length > 1) game.OnRandomHappened(true);
            return options.Length == 1 ? options[0] : options[game.Random.Next(options.Length)];
        }

        // ---------------- card effect bodies ----------------

        // Trust Fall: the two discovered minions are on the stack; each gains the other's current Attack and Health.
        private static void TrustFall(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var picks = (stack.Playables ?? new List<IPlayable>())
                .OfType<Minion>().Where(m => m.Zone == c.SetasideZone).Take(2).ToArray();
            if (picks.Length < 2)
            {
                foreach (var p in (stack.Playables ?? new List<IPlayable>()).Where(p => p.Zone == c.SetasideZone).ToArray())
                    Generic.AddHandPhase(c, c.SetasideZone.Remove(p));
                return;
            }
            var a = picks[0];
            var b = picks[1];
            int aAtk = a.AttackDamage, aHp = a.Health, bAtk = b.AttackDamage, bHp = b.Health;
            Generic.AddHandPhase(c, c.SetasideZone.Remove(a));
            Generic.AddHandPhase(c, c.SetasideZone.Remove(b));
            Effects.Attack_N(bAtk).ApplyTo(a);
            Effects.Health_N(bHp).ApplyTo(a);
            Effects.Attack_N(aAtk).ApplyTo(b);
            Effects.Health_N(aHp).ApplyTo(b);
        }

        // Busy-Bot: give your 1-Attack minions +1/+1.
        private static void BusyBot(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            foreach (var minion in c.BoardZone.Interactable.Where(m => m.AttackDamage == 1).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("WORK_002e"), (IPlayable)s, minion);
        }

        // Agency Espionage: one card of each other class shuffled in at Cost (1), then draw one.
        private static void AgencyEspionage(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var otherClasses = new[]
            {
                CardClass.DEATHKNIGHT, CardClass.DRUID, CardClass.HUNTER, CardClass.MAGE, CardClass.PALADIN,
                CardClass.PRIEST, CardClass.SHAMAN, CardClass.WARLOCK, CardClass.WARRIOR, CardClass.DEMONHUNTER
            };
            foreach (var cls in otherClasses)
            {
                var candidates = Cards.All.Where(card => card.Collectible && card.Class == cls
                    && (card.Type == CardType.MINION || card.Type == CardType.SPELL)).ToArray();
                if (candidates.Length == 0) continue;
                var def = Pick(g, candidates);
                var entity = Entity.FromCard(c, def);
                Generic.AddEnchantmentBlock(g, Cards.FromId("WORK_004e"), (IPlayable)s, entity);
                Generic.ShuffleIntoDeck(c, s, entity);
            }
            Generic.Draw(c);
        }

        // Robocaller: draw one card of each of three random costs.
        private static void Robocaller(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var costs = Enumerable.Range(0, 11).OrderBy(_ => g.Random.Next()).Take(3).ToArray();
            foreach (int cost in costs)
            {
                var options = c.DeckZone.Where(p => p.Cost == cost).ToArray();
                if (options.Length == 0) continue;
                Generic.DrawBlock(c, Pick(g, options));
            }
        }

        // Deadline / Temporary: discard this card at the end of your turn while it is still in hand.
        private static void DiscardIfInHand(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (s is IPlayable card && card.Zone == c.HandZone) Generic.DiscardBlock(c, card);
        }

        // Fine Print: deal 4 to all minions; overkill beyond each minion's remaining Health hits your own hero.
        private static void FinePrint(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int damage = 4 + SpellDamageRules.Bonus((IPlayable)s);
            int excess = 0;
            var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => !m.IsDead && !m.Untouchable).ToArray();
            foreach (var minion in minions)
            {
                if (minion.IsDead || minion.Zone != minion.Controller.BoardZone) continue;
                int healthBefore = minion.Health;
                Generic.DamageCharFunc((IPlayable)s, minion, damage, true);
                if (damage > healthBefore) excess += damage - healthBefore;
            }
            if (excess > 0 && c.Hero.Health > 0 && g.State == State.RUNNING)
                Generic.DamageCharFunc((IPlayable)s, c.Hero, excess, false);
        }

        // Hydration Totem: end of your turn, give adjacent minions +1/+1.
        private static void HydrationTotem(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion totem) || totem.Zone != c.BoardZone) return;
            foreach (var minion in totem.GetAdjacentMinions().Where(m => !m.IsDead).ToArray())
                Generic.AddEnchantmentBlock(g, Cards.FromId("WORK_011e"), (IPlayable)s, minion);
        }

        // Icecrown Brochure: deal $3 to a minion and Freeze its neighbors.
        private static void IcecrownBrochure(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion target) || target.IsDead) return;
            var neighbors = target.GetAdjacentMinions().Where(m => !m.IsDead).ToArray();
            new DamageTask(3, EntityType.TARGET, spellDmg: true).Process(g, c, s, target, stack);
            foreach (var neighbor in neighbors)
                if (neighbor.Zone == neighbor.Controller.BoardZone && !neighbor.IsDead)
                    neighbor.IsFrozen = true;
        }

        // Huddle Up: fill the board with random Naga.
        private static void HuddleUp(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int guard = 0;
            while (!c.BoardZone.IsFull && guard++ < 8)
            {
                var work = new TaskStack();
                new RandomMinionTask(GameTag.CARDRACE, (int)Race.NAGA).Process(g, c, s, null, work);
                if (work.Playables == null || work.Playables.Count == 0) break;
                new SummonTask().Process(g, c, s, null, work);
            }
        }

        // Burndown: draw 3, then each drawn card is destroyed after three of your turns if still in hand.
        private static void Burndown(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 3; i++)
            {
                var drawn = Generic.Draw(c);
                if (drawn == null || drawn.Zone != c.HandZone) continue;
                var marker = Enchantment.GetInstance(c, (IPlayable)s, drawn, Cards.FromId("WORK_026e3"));
                TurnQueueRules.Arm(marker, c, 3, atEnd: true);
                marker.Power.Trigger.Activate(marker);
            }
        }

        private static void BurnTick(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Enchantment marker)) return;
            if (!TurnQueueRules.Tick(marker, atEnd: true)) return;
            if (marker.Target is IPlayable card && card.Zone == card.Controller.HandZone)
                Generic.DiscardBlock(card.Controller, card);
            marker.Remove();
        }

        // Portalmancer Skyla: swap the Costs of the lowest and highest Cost spells in hand.
        private static void PortalmancerSkyla(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var spells = c.HandZone.OfType<Spell>().ToArray();
            if (spells.Length < 2) return;
            var low = spells.OrderBy(p => p.Cost).First();
            var high = spells.OrderByDescending(p => p.Cost).First();
            int delta = high.Cost - low.Cost;
            if (delta <= 0 || ReferenceEquals(low, high)) return;
            CostRules.AddModifier(low, EffectOperator.ADD, delta);
            CostRules.AddModifier(high, EffectOperator.SUB, delta);
        }

        // Turbulus: give +1/+1 to all other Battlecry minions in hand, deck, and battlefield.
        private static void Turbulus(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var targets = c.HandZone.ToArray().Concat(c.DeckZone.ToArray()).Concat(c.BoardZone.ToArray()).ToArray();
            foreach (var playable in targets)
            {
                if (playable == s || playable.Card.Type != CardType.MINION) continue;
                if (playable.Card[GameTag.BATTLECRY] == 0) continue;
                Generic.AddEnchantmentBlock(g, Cards.FromId("WORK_013e"), (IPlayable)s, playable);
            }
        }

        // Demonic Deal: put a random Demon that costs (5) or more on top of your deck.
        private static void RandomDemonOnTop(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Other, s, c).All
                .Where(card => card.Type == CardType.MINION && card.IsRace(Race.DEMON) && card.Cost >= 5).ToArray();
            if (pool.Length == 0) return;
            var entity = Entity.FromCard(c, Pick(g, pool));
            c.DeckZone.PutOnTop(entity);
        }

        // Spirit Peddler: reduce the Cost of a random minion in your hand by (6).
        private static void SpiritPeddler(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.HandZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("WORK_015e"), (IPlayable)s, Pick(g, minions));
        }

        // Envoy of Prosperity: put the highest Cost card in your hand on top of your deck.
        private static void EnvoyOfProsperity(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var cards = c.HandZone.ToArray();
            if (cards.Length == 0) return;
            var top = cards.OrderByDescending(p => p.Cost).First();
            c.DeckZone.PutOnTop(top);
        }

        // Job Shadower: if your hero took damage this turn, summon a copy of this.
        private static void JobShadower(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.Hero.Damage <= 0 || c.BoardZone.IsFull) return;
            new SummonCopyTask(EntityType.SOURCE).Process(g, c, s, t, stack);
        }

        // Monkey Business: add 8 Bananas; overflow is fed to random friendly minions.
        private static void MonkeyBusiness(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 8; i++)
            {
                if (!c.HandZone.IsFull)
                {
                    Generic.DrawCard(c, Cards.FromId(Banana));
                    continue;
                }
                var minions = c.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (minions.Length == 0) break;
                var fed = Pick(g, minions);
                Effects.Attack_N(1).ApplyTo(fed);
                Effects.Health_N(1).ApplyTo(fed);
            }
        }

        // Reserved Spot: +4/+4 to a random hand minion; if it is the only one, its Cost is reduced by (2).
        private static void ReservedSpot(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.HandZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            var pick = Pick(g, minions);
            Generic.AddEnchantmentBlock(g, Cards.FromId("WORK_021e"), (IPlayable)s, pick);
            if (minions.Length == 1) Effects.ReduceCost(2).ApplyTo(pick);
        }

        // Number Cruncher: apply the chosen option three times.
        private static void NumberCruncher(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var chosen = stack.Playables?.FirstOrDefault();
            if (chosen == null) return;
            string enchant = chosen.Card.Id == "WORK_025a" ? "WORK_025ae" : "WORK_025be";
            for (int i = 0; i < 3; i++)
                Generic.AddEnchantmentBlock(g, Cards.FromId(enchant), (IPlayable)s, (IEntity)s);
        }

        // Un'Goro Brochure: draw two minions and give them +2/+2.
        private static void UngoroBrochure(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 2; i++)
            {
                var minions = c.DeckZone.OfType<Minion>().ToArray();
                if (minions.Length == 0) break;
                var drawn = Generic.DrawBlock(c, Pick(g, minions));
                if (drawn != null && drawn.Zone == c.HandZone)
                    Generic.AddEnchantmentBlock(g, Cards.FromId("WORK_050e"), (IPlayable)s, drawn);
            }
        }

        // Dreamplanner Zephrys / tours: grant two random Wild cards (closest-correct "perfect" wish approximation).
        private static void DreamplannerZephrys(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack) => WishTwoCards(g, c, s, t, stack);

        private static void WishTwoCards(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c).All
                .Where(card => card.Collectible && (card.Type == CardType.MINION || card.Type == CardType.SPELL)).ToArray();
            for (int i = 0; i < 2; i++)
            {
                if (c.HandZone.IsFull || pool.Length == 0) break;
                var entity = Entity.FromCard(c, Pick(g, pool));
                Generic.AddHandPhase(c, entity);
            }
        }

        // MakeDrawnTemporary: any drawn card becomes Temporary.
        private static void MakeDrawnTemporary(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t is IPlayable card && card.Zone == card.Controller.HandZone) TemporaryRules.Make(card);
        }

        // Busy Peon: your next Location costs (2) less.
        private static void BusyPeon(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var actor = Enchantment.GetInstance(c, (IPlayable)s, c, Cards.FromId("WORK_041e"));
            CostRules.AddNextCardRule(c, cardType: CardType.LOCATION, enchantmentId: actor.Id, reduction: 2);
        }

        // Carnivorous Cubicle: destroy a friendly minion, then summon a copy of it at each of your turn ends.
        private static void CarnivorousCubicle(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            var captured = victim.Card;
            new DestroyTask(EntityType.TARGET).Process(g, c, s, victim, stack);
            Generic.AddEnchantmentBlock(g, Cards.FromId("WORK_042e"), (IPlayable)s, (IEntity)s, 0, 0, 0, captured);
        }

        private static void ResummonCaptured(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Enchantment marker) || c.BoardZone.IsFull) return;
            var card = marker.CapturedCard;
            if (card == null) return;
            var copy = (Minion)Entity.FromCard(c, card);
            Generic.SummonBlock(g, copy, -1, s);
        }

        // Travelmaster Dungar: summon three minions from your deck from different expansions.
        private static void TravelmasterDungar(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var candidates = c.DeckZone.OfType<Minion>().OrderBy(_ => g.Random.Next()).ToArray();
            var usedSets = new HashSet<CardSet>();
            int summoned = 0;
            foreach (var minion in candidates)
            {
                if (summoned == 3 || c.BoardZone.IsFull) break;
                if (!usedSets.Add(minion.Card.Set)) continue;
                c.DeckZone.Remove(minion);
                Generic.SummonBlock(g, minion, -1, s);
                summoned++;
            }
        }
    }
}
