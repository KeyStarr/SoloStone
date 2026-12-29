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
    /// MIS_ Wild collectible cards from the violet-hold meta. These 38 cards are scripted as Wild effect modules so they
    /// never enter the Standard corpus. A few cards are implemented as closest-correct approximations (recorded here and
    /// in the proof):
    ///  - "from the past" pools (Whack-A-Gnoll, Wave of Nostalgia) draw from the whole Wild pool rather than a frozen
    ///    historical set;
    ///  - Return Policy discovers from the friendly Deathrattle cards in this game's play history (the true "played
    ///    this game" pool) and re-activates the chosen card's Deathrattle from a set-aside stand-in entity;
    ///  - Product 9 re-arms every distinct friendly Secret that was played this game and is no longer armed, standing in
    ///    for "every friendly Secret that triggered this game";
    ///  - Pro Gamer resolves Rock-Paper-Scissors with two random picks (the winner draws 2) instead of a player prompt;
    ///  - Dust Bunny's junk pool uses the Coin, Rock and Bananas tokens present in the pinned facts;
    ///  - Holy Glowsticks' "this turn" Holy check is approximated as "this game" for its cost.
    /// </summary>
    internal static class MisCards
    {
        private const string Coin = "GAME_005";
        private const string RockJunk = "WW_001t";
        private const string BananaJunk = "TRL_509t";
        private const string Bomb = "BOT_511t";

        /// <summary>The 38 collectible MIS_ cards this module implements and admits to Wild.</summary>
        internal static readonly string[] CollectibleIds =
        {
            "MIS_006", "MIS_025", "MIS_026", "MIS_027", "MIS_100", "MIS_101", "MIS_102", "MIS_104",
            "MIS_105", "MIS_107", "MIS_300", "MIS_301", "MIS_302", "MIS_303", "MIS_305", "MIS_306",
            "MIS_307", "MIS_308", "MIS_314", "MIS_700", "MIS_701", "MIS_703", "MIS_705", "MIS_706",
            "MIS_707", "MIS_708", "MIS_709", "MIS_710", "MIS_711", "MIS_712", "MIS_714", "MIS_902",
            "MIS_903", "MIS_911", "MIS_914", "MIS_916", "MIS_918", "MIS_919"
        };

        /// <summary>Tokens and enchantments this module registers alongside the collectibles.</summary>
        internal static readonly string[] RelatedIds =
        {
            "MIS_006t", "MIS_025t", "MIS_025t1", "MIS_300t", "MIS_301t", "MIS_307t", "MIS_307t1",
            "MIS_918t", "MIS_916a", "MIS_916b", "MIS_916c",
            "MIS_006e1", "MIS_026e", "MIS_100e", "MIS_100e1", "MIS_101e", "MIS_104e", "MIS_305e",
            "MIS_305e2", "MIS_308e", "MIS_700e", "MIS_703e", "MIS_709e1", "MIS_712e", "MIS_902e",
            "MIS_911e", "MIS_916e", "MIS_918e", "MIS_919e"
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

            // ---------------- Tokens ----------------
            Register(108614, "MIS_006t");
            Register(108628, "MIS_025t", card => card.Power = new Power { Trigger = SameAttackCopyTrigger() });
            Register(108629, "MIS_025t1", card => card.Power = new Power { Trigger = SameAttackCopyTrigger() });
            Register(108616, "MIS_300t");
            Register(108618, "MIS_301t");
            Register(108626, "MIS_307t");
            Register(108627, "MIS_307t1");
            Register(106663, "MIS_918t");
            Register(106676, "MIS_916a");
            Register(106677, "MIS_916b");
            Register(106678, "MIS_916c");

            // ---------------- Enchantments ----------------
            Register(108613, "MIS_006e1");
            Register(106674, "MIS_026e", card => Enchant(card,
                Effects.SetAttack(1), Effects.SetMaxHealth(1), Effects.SetCost(1)));
            Register(106659, "MIS_100e", card => Enchant(card, Effects.Attack_N(-5), Effects.Health_N(-5)));
            Register(106660, "MIS_100e1", card => Enchant(card, Effects.Attack_N(5), Effects.Health_N(5)));
            Register(105513, "MIS_101e", card => Enchant(card, new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)));
            Register(106661, "MIS_104e");
            Register(108623, "MIS_305e");
            Register(114211, "MIS_305e2");
            Register(108981, "MIS_308e");
            Register(114209, "MIS_700e", card => Enchant(card,
                Effects.Attack_N(1), new Effect(GameTag.DURABILITY, EffectOperator.ADD, 1)));
            Register(114582, "MIS_703e");
            Register(106664, "MIS_709e1");
            Register(114221, "MIS_712e", card => Enchant(card, Effects.Attack_N(7), Effects.Health_N(7)));
            Register(114352, "MIS_902e");
            Register(109151, "MIS_911e");
            Register(106680, "MIS_916e");
            Register(108621, "MIS_918e");
            Register(114210, "MIS_919e", card => Enchant(card,
                Effects.SetAttack(1), Effects.SetMaxHealth(1), Effects.SetCost(1)));

            // ================= Death Knight =================
            // Toysnatching Geist: Gigantify. Battlecry: Discover an Undead. Reduce its Cost by this minion's Attack.
            Register(106063, "MIS_006", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    new DiscoverTask(CardType.MINION,
                        tagValueCriteria: (GameTag.CARDRACE, RelaSign.EQ, (int)Race.UNDEAD),
                        afterDiscoverTask: new CustomTask(ReduceDiscoveredCostByAttack))
                        .Process(g, c, s, t, new TaskStack());
                    new SummonTask("MIS_006t").Process(g, c, s, null, new TaskStack());
                })
            });

            // Helm of Humiliation: Give a minion -5/-5. Give a random minion in your hand +5/+5.
            Register(105511, "MIS_100", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(t is Minion victim) || victim.IsDead) return;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("MIS_100e"), (IPlayable)s, victim);
                    var handMinions = c.HandZone.OfType<Minion>().ToArray();
                    if (handMinions.Length == 0) return;
                    Generic.AddEnchantmentBlock(g, Cards.FromId("MIS_100e1"), (IPlayable)s, Pick(g, handMinions));
                }));
            });

            // Foamrender: Whenever your hero attacks, spend 3 Corpses to gain +1 Durability.
            Register(105512, "MIS_101", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!g.EnableCorpses || CorpseRules.Available(c) < 3) return;
                        if (!CorpseRules.TrySpend(c, 3, s)) return;
                        if (c.Hero.Weapon != null)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("MIS_101e"), (IPlayable)s, c.Hero.Weapon);
                    })
                }
            });

            // Return Policy: Discover a friendly Deathrattle card you've played this game. Trigger its Deathrattle.
            Register(105514, "MIS_102", card => Spell(card, new CustomTask(ReturnPolicy)));

            // ================= Demon Hunter =================
            // Return Policy is DH; Funhouse Mirror below.

            // ================= Druid =================
            // Snuggle Teddy: Gigantify. Elusive, Lifesteal, Taunt (keywords from card data).
            Register(108615, "MIS_300", card => Spell(card, new SummonTask("MIS_300t")));

            // Overgrown Beanstalk: Summon a 2/2 Treant. Draw a card for each Treant you control.
            Register(108617, "MIS_301", card => Spell(card, ComplexTask.Create(
                new SummonTask("MIS_301t"), new CustomTask(DrawPerTreant))));

            // Toyrantus: Taunt, Elusive. Battlecry: If you have 10 Mana Crystals, gain +7/+7.
            Register(105582, "MIS_712", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                if (c.BaseMana < 10) return;
                Generic.AddEnchantmentBlock(g, Cards.FromId("MIS_712e"), (IPlayable)s, (IEntity)s);
            })));

            // ================= Hunter =================
            // Wilderness Pack: Add 5 random Beasts to your hand. They are Temporary.
            Register(105521, "MIS_104", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                var pool = RandomCardTask.GetCardList(s, race: Race.BEAST, controller: c).ToArray();
                for (int i = 0; i < 5 && !c.HandZone.IsFull && pool.Length > 0; i++)
                {
                    var entity = Entity.FromCard(c, Pick(g, pool));
                    Generic.AddHandPhase(c, entity);
                    TemporaryRules.Make(entity);
                }
            })));

            // Bargain Bin: Secret: After your opponent plays a minion, spell, or weapon, draw a card of the other 2 types.
            Register(105564, "MIS_105", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.PLAY_CARD)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventTarget is IPlayable ev
                        && (ev.Card.Type == CardType.MINION || ev.Card.Type == CardType.SPELL
                            || ev.Card.Type == CardType.WEAPON)),
                    SingleTask = ComplexTask.Secret(new CustomTask(BargainBin))
                }
            });

            // Product 9: Battlecry: Recast every friendly Secret that triggered this game.
            Register(105260, "MIS_914", card => Spell(card, new CustomTask(ProductNine)));

            // ================= Mage =================
            // Malfunction: Deal $3 damage split among all enemy minions. If your deck has no minions, deal $3 more.
            Register(105573, "MIS_107", card => Spell(card, new CustomTask(Malfunction)));

            // Buy One, Get One Freeze: Freeze a minion. Summon a Frozen copy of it.
            Register(108619, "MIS_302", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(BuyOneGetOneFreeze));
            });

            // Darkmoon Magician: Elusive. After you cast a spell, cast a random spell that costs (1) more.
            Register(108620, "MIS_303", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_CAST)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int cost = t?[GameTag.TAG_LAST_KNOWN_COST_IN_HAND] ?? 0;
                        new CastRandomSpellTask(candidate => candidate.Cost == cost + 1)
                            .Process(g, c, s, null, new TaskStack());
                    })
                }
            });

            // ================= Paladin =================
            // Whack-A-Gnoll: Discover a Paladin weapon from the past. Give it +1/+1.
            Register(105499, "MIS_700", card => Spell(card, new DiscoverTask(CardType.WEAPON, CardClass.PALADIN,
                afterDiscoverTask: new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Playable weapon)
                        Generic.AddEnchantmentBlock(g, Cards.FromId("MIS_700e"), (IPlayable)s, weapon);
                }))));

            // Holy Glowsticks: Lifesteal. Deal $4 damage to a minion. Costs (1) if you've cast a Holy spell this turn.
            Register(105556, "MIS_709", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                card.Power = new Power
                {
                    PowerTask = new DamageTask(4, EntityType.TARGET, spellDmg: true),
                    Aura = new AdaptiveCostEffect(p =>
                        SpellPlayHistory.PlayedSchoolThisTurn(p.Controller, 5) ? p.Card.Cost - 1 : 0)
                };
            });

            // Flickering Lightbot: Gigantify. Costs (1) less for each Holy spell you've cast this game.
            Register(105281, "MIS_918", card => card.Power = new Power
            {
                Aura = new AdaptiveCostEffect(p => HolySpellsCast(p.Controller)),
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                    new SummonTask("MIS_918t").Process(g, c, s, null, new TaskStack()))
            });

            // ================= Priest =================
            // Delayed Product: Discover and summon a minion that costs (8) or more. It goes Dormant for 2 turns.
            Register(108622, "MIS_305", card => Spell(card, new DiscoverTask(DiscoverType.COST_8_MORE_SUMMON,
                afterDiscoverTask: new CustomTask((g, c, s, t, stack) =>
                {
                    if (t is Minion minion && minion.Zone == c.BoardZone && !minion.IsDead)
                        DormantRules.Make(minion, 2, null, (IEntity)s);
                }))));

            // Funhouse Mirror: Summon a copy of an enemy minion. It attacks the original.
            Register(105587, "MIS_714", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                Spell(card, new CustomTask(FunhouseMirror));
            });

            // Puppet Theatre: LOCATION - Choose an enemy minion. Get a 1/1 copy of it that costs (1).
            Register(105282, "MIS_919", card => card.Power = new Power
            {
                LocationActivation = new LocationActivation
                {
                    Target = LocationTargetKind.Minion,
                    TargetCondition = (controller, playable) =>
                        playable is Minion m && !m.Untouchable && m.Controller != controller,
                    Task = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!(t is Minion victim) || victim.IsDead) return;
                        if (c.HandZone.IsFull) return;
                        var copy = Generic.Copy(c, (IEntity)s, victim, Zone.HAND);
                        if (copy != null)
                            Generic.AddEnchantmentBlock(g, Cards.FromId("MIS_919e"), (IPlayable)s, copy);
                        new SetGameTagTask(GameTag.LOCATION_ACTION_COOLDOWN, 1, EntityType.SOURCE)
                            .Process(g, c, s, t, stack);
                    })
                }
            });

            // ================= Rogue =================
            // Dust Bunny: Battlecry and Deathrattle: Add a random piece of junk to your hand.
            Register(105516, "MIS_706", card => card.Power = new Power
            {
                PowerTask = new CustomTask(AddJunk),
                DeathrattleTask = new CustomTask(AddJunk)
            });

            // Twisted Pack: Add 5 random cards from other classes to your hand. They are Temporary.
            Register(105552, "MIS_708", card => Spell(card, new CustomTask(TwistedPack)));

            // Dubious Purchase: Draw 3 cards. Combo: Destroy a random enemy minion.
            Register(105142, "MIS_903", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) => { Generic.Draw(c); Generic.Draw(c); Generic.Draw(c); }),
                ComboTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Generic.Draw(c); Generic.Draw(c); Generic.Draw(c);
                    var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                    if (enemies.Length == 0) return;
                    Pick(g, enemies).Destroy();
                })
            });

            // ================= Shaman =================
            // Rocket Hopper: Rush. Overload: (4).
            Register(108624, "MIS_306", card => card.Overload = 4);

            // Murloc Growfin: Gigantify. Battlecry: Summon a Tinyfin with Rush and stats equal to this minion's.
            Register(108625, "MIS_307", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (s is Minion self && !c.BoardZone.IsFull)
                    {
                        var tiny = (Minion)Entity.FromCard(c, Cards.FromId("MIS_307t"),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                        tiny.AttackDamage = self.AttackDamage;
                        tiny.BaseHealth = self.Health;
                        Generic.SummonBlock(g, tiny, -1, s);
                    }
                    new SummonTask("MIS_307t1").Process(g, c, s, null, new TaskStack());
                })
            });

            // Wave of Nostalgia: Transform ALL minions into random Legendary ones from the past.
            Register(105500, "MIS_701", card => Spell(card, new CustomTask(WaveOfNostalgia)));

            // ================= Warlock =================
            // Domino Effect: Deal $2 damage to a minion. Repeat to the left or right, dealing 1 more damage each time.
            Register(104853, "MIS_027", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(DominoEffect));
            });

            // INFERNAL!: Taunt. Battlecry: Set your hero's remaining Health to 15.
            Register(105502, "MIS_703", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                c.Hero.Health = 15;
            })));

            // Mass Production: Draw 2 cards. Deal $3 damage to your hero. Shuffle 2 copies of this into your deck.
            Register(105539, "MIS_707", card => Spell(card, new CustomTask(MassProduction)));

            // ================= Warrior =================
            // Standardized Pack: Add 5 random Taunt minions to your hand. They are Temporary.
            Register(105505, "MIS_705", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
            {
                var pool = RandomCardTask.GetCardList(s, CardType.MINION,
                    gameTagFilter: new[] { GameTag.TAUNT }, controller: c).ToArray();
                for (int i = 0; i < 5 && !c.HandZone.IsFull && pool.Length > 0; i++)
                {
                    var entity = Entity.FromCard(c, Pick(g, pool));
                    Generic.AddHandPhase(c, entity);
                    TemporaryRules.Make(entity);
                }
            })));

            // Safety Expert: Rush. Deathrattle: Shuffle three Bombs into your opponent's deck.
            Register(105570, "MIS_711", card => card.Power = new Power
                { DeathrattleTask = new AddCardTo(Bomb, EntityType.OP_DECK, 3) });

            // Part Scrapper: Lose up to 5 Armor. Your next Mech costs that much less.
            Register(102376, "MIS_902", card => Spell(card, new CustomTask(PartScrapper)));

            // Gibbering Reject: After your hero attacks, summon another Gibbering Reject.
            Register(105257, "MIS_911", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new SummonTask("MIS_911")
                }
            });

            // ================= Neutral =================
            // The Replicator-inator: Miniaturize, Gigantify. After you play a minion with the same Attack as this,
            // summon a copy of it.
            Register(106232, "MIS_025", card => card.Power = new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!c.HandZone.IsFull)
                    {
                        var mini = Entity.FromCard(c, Cards.FromId("MIS_025t"),
                            new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                        Generic.AddHandPhase(c, mini);
                    }
                    new SummonTask("MIS_025t1").Process(g, c, s, null, new TaskStack());
                }),
                Trigger = SameAttackCopyTrigger()
            });

            // Puppetmaster Dorian: After you draw a minion, get a 1/1 copy of it that costs (1).
            Register(106673, "MIS_026", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.DRAW)
                {
                    TriggerSource = TriggerSource.FRIENDLY,
                    SingleTask = new CustomTask(PuppetmasterDorian)
                }
            });

            // Explodineer: At the end of your turn, shuffle a Bomb into your opponent's deck.
            Register(108980, "MIS_308", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    SingleTask = new AddCardTo(Bomb, EntityType.OP_DECK)
                }
            });

            // Building-Block Golem: Rush. Deathrattle: Summon three random 1-Cost minions.
            Register(109150, "MIS_314", card => card.Power = new Power
            {
                DeathrattleTask = new CustomTask(SummonThreeOneCostMinions)
            });

            // Sock Puppet Slitherspear: This minion's Attack is improved by your hero's.
            Register(105559, "MIS_710", card => card.Power = new Power
            {
                Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => p.Controller.Hero.AttackDamage)
            });

            // Pro Gamer: Battlecry: Challenge your opponent to Rock-Paper-Scissors! The winner draws 2 cards.
            Register(105262, "MIS_916", card => Spell(card, new CustomTask(ProGamer)));
        }

        // ---------------- configuration helpers ----------------

        private static void Spell(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void Enchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) };

        private static T Pick<T>(Game game, T[] options)
        {
            if (options.Length > 1) game.OnRandomHappened(true);
            return options.Length == 1 ? options[0] : options[game.Random.Next(options.Length)];
        }

        // ---------------- card effect bodies ----------------

        private static Trigger SameAttackCopyTrigger() => new Trigger(TriggerType.AFTER_PLAY_CARD)
        {
            TriggerSource = TriggerSource.FRIENDLY,
            SingleTask = new CustomTask(SameAttackCopy)
        };

        private static void SameAttackCopy(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion self) || self.Zone != c.BoardZone || self.IsDead) return;
            if (!(g.CurrentEventData?.EventTarget is Minion played)) return;
            if (played == self || played.IsDead || played.Controller != c) return;
            if (played.AttackDamage != self.AttackDamage) return;
            if (c.BoardZone.IsFull) return;
            Generic.Copy(c, (IEntity)s, played, Zone.PLAY);
        }

        private static void ReduceDiscoveredCostByAttack(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Playable chosen) || chosen.Zone != c.HandZone) return;
            int attack = s is Minion m ? m.AttackDamage : (s as IPlayable)?.Card.ATK ?? 0;
            if (attack <= 0) return;
            CostRules.AddModifier(chosen, EffectOperator.SUB, attack);
        }

        private static void DominoEffect(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion current) || current.IsDead) return;
            int damage = 2 + SpellDamageRules.Bonus((IPlayable)s);
            var hit = current;
            var visited = new HashSet<int>();
            while (hit != null && !hit.IsDead && visited.Add(hit.Id))
            {
                Generic.DamageCharFunc((IPlayable)s, hit, damage, true);
                var neighbors = hit.GetAdjacentMinions()
                    .Where(m => !m.IsDead && !visited.Contains(m.Id)).ToArray();
                if (neighbors.Length == 0) break;
                if (neighbors.Length > 1) g.OnRandomHappened(true);
                hit = neighbors[g.Random.Next(neighbors.Length)];
                damage++;
            }
        }

        private static void ReturnPolicy(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.Choice != null) return;
            var defs = c.PlayHistory
                .Where(e => e.SourceController == c.PlayerId && e.SourceCard != null
                    && e.SourceCard.Type == CardType.MINION && e.SourceCard[GameTag.DEATHRATTLE] == 1)
                .Select(e => e.SourceCard)
                .GroupBy(card => card.Id)
                .Select(group => group.First())
                .ToArray();
            if (defs.Length == 0) return;
            var offers = defs.Length <= 3 ? defs : defs.OrderBy(_ => g.Random.Next()).Take(3).ToArray();
            Generic.CreateChoiceCards(c, (IEntity)s, null, ChoiceType.GENERAL, ChoiceAction.STACK, offers,
                new CustomTask(TriggerChosenDeathrattle));
        }

        private static void TriggerChosenDeathrattle(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion chosen)) return;
            var probe = (Minion)Entity.FromCard(c, chosen.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            new ActivateDeathrattleTask(EntityType.STACK).Process(g, c, s, probe,
                new TaskStack { Playables = new[] { (IPlayable)probe } });
            if (probe.Zone == c.SetasideZone)
                c.GraveyardZone.Add(c.SetasideZone.Remove(probe));
        }

        private static void SummonThreeOneCostMinions(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = RandomCardTask.GetCardList(s, CardType.MINION, controller: c)
                .Where(card => card.Cost == 1).ToArray();
            for (int i = 0; i < 3 && !c.BoardZone.IsFull && pool.Length > 0; i++)
            {
                var minion = (Minion)Entity.FromCard(c, Pick(g, pool),
                    new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, minion, -1, s);
            }
        }

        private static void DrawPerTreant(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int count = c.BoardZone.Count(m => m.Card.Id == "MIS_301t");
            for (int i = 0; i < count; i++) Generic.Draw(c);
        }

        private static void BargainBin(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(g.CurrentEventData?.EventTarget is IPlayable played)) return;
            var type = played.Card.Type;
            foreach (var wanted in new[] { CardType.MINION, CardType.SPELL, CardType.WEAPON })
            {
                if (wanted == type) continue;
                var card = c.DeckZone.FirstOrDefault(p => p.Card.Type == wanted);
                if (card != null) Generic.DrawBlock(c, card);
            }
        }

        private static void ProductNine(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var defs = c.PlayHistory
                .Where(e => e.SourceController == c.PlayerId && e.SourceCard != null
                    && e.SourceCard.Type == CardType.SPELL && e.SourceCard[GameTag.SECRET] == 1)
                .Select(e => e.SourceCard)
                .GroupBy(card => card.Id)
                .Select(group => group.First())
                .ToArray();
            foreach (var def in defs)
            {
                if (c.SecretZone.IsFull || c.SecretZone.HasSameCard(def)) continue;
                var secret = (Spell)Entity.FromCard(c, def, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                if (secret.Power == null) continue;
                ComplexTask.PlaceSecret(secret);
            }
        }

        private static void Malfunction(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int hits = c.DeckZone.OfType<Minion>().Any() ? 3 : 6;
            hits += SpellDamageRules.Bonus((IPlayable)s);
            if (hits <= 0) return;
            var missile = ComplexTask.DamageRandomTargets(1, EntityType.OP_MINIONS, 1);
            SplitHits.Inline(g, c, s, hits, missile, deathProcessing: true);
        }

        private static void BuyOneGetOneFreeze(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            victim.IsFrozen = true;
            if (c.BoardZone.IsFull) return;
            if (Generic.Copy(c, (IEntity)s, victim, Zone.PLAY) is Minion copy)
                copy.IsFrozen = true;
        }

        private static void FunhouseMirror(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            if (c.BoardZone.IsFull) return;
            if (!(Generic.Copy(c, (IEntity)s, victim, Zone.PLAY) is Minion copy)) return;
            if (copy.Zone != c.BoardZone || victim.IsDead || victim.Zone != c.Opponent.BoardZone) return;
            BlackTemple.BlackTempleCards.ForceAttack(g, copy, victim);
        }

        private static void AddJunk(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.IsFull) return;
            var pieces = new[] { Coin, RockJunk, BananaJunk };
            var entity = Entity.FromCard(c, Cards.FromId(Pick(g, pieces)),
                new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.AddHandPhase(c, entity);
        }

        private static void TwistedPack(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Hand, s, c).All
                .Where(card => card.Collectible && card.Class != c.HeroClass && card.Class != CardClass.NEUTRAL
                    && Cards.HeroClasses.Contains(card.Class)
                    && (card.Type == CardType.MINION || card.Type == CardType.SPELL || card.Type == CardType.WEAPON))
                .ToArray();
            for (int i = 0; i < 5 && !c.HandZone.IsFull && pool.Length > 0; i++)
            {
                var entity = Entity.FromCard(c, Pick(g, pool), new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.AddHandPhase(c, entity);
                TemporaryRules.Make(entity);
            }
        }

        private static void WaveOfNostalgia(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var pool = Cards.RandomPool(g, PoolDestination.Transform, s, c).All
                .Where(card => card.Collectible && card.Type == CardType.MINION && card.Rarity == Rarity.LEGENDARY)
                .ToArray();
            if (pool.Length == 0) return;
            var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => !m.IsDead && !m.Untouchable).ToArray();
            foreach (var minion in minions)
            {
                if (minion.IsDead || minion.Zone != minion.Controller.BoardZone) continue;
                g.OnRandomHappened(true);
                Generic.ChangeEntityBlock(minion.Controller, minion, pool[g.Random.Next(pool.Length)], true);
            }
        }

        private static void MassProduction(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            Generic.Draw(c);
            Generic.Draw(c);
            Generic.DamageCharFunc((IPlayable)s, c.Hero, 3, false);
            if (g.State == State.RUNNING)
                new AddCardTo("MIS_707", EntityType.DECK, 2).Process(g, c, s, t, new TaskStack());
        }

        private static void PartScrapper(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int lost = Math.Min(c.Hero.Armor, 5);
            if (lost <= 0) return;
            c.Hero.Armor -= lost;
            CostRules.AddNextCardRule(c, race: Race.MECHANICAL, reduction: lost);
        }

        private static void PuppetmasterDorian(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion drawn) || drawn.Zone != c.HandZone) return;
            if (c.HandZone.IsFull) return;
            var copy = Entity.FromCard(c, drawn.Card, new EntityData { [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.AddHandPhase(c, copy);
            Generic.AddEnchantmentBlock(g, Cards.FromId("MIS_026e"), (IPlayable)s, copy);
        }

        private static void ProGamer(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int mine = g.Random.Next(3), theirs = g.Random.Next(3);
            bool win = (mine - theirs + 3) % 3 == 1;
            bool lose = (theirs - mine + 3) % 3 == 1;
            if (win)
            {
                Generic.Draw(c);
                Generic.Draw(c);
            }
            else if (lose)
            {
                Generic.Draw(c.Opponent);
                Generic.Draw(c.Opponent);
            }
        }

        private static int HolySpellsCast(Controller c) => c.PlayHistory.Count(e =>
            e.SourceController == c.PlayerId && e.SourceCard != null
            && e.SourceCard.Type == CardType.SPELL && e.SourceCard[GameTag.SPELL_SCHOOL] == 5);
    }
}
