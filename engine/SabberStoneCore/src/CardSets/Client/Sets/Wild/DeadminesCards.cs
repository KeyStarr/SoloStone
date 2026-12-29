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
    /// The Deadmines (DED, set 1578) Wild cards. The set ships as the United in Stormwind mini-set; these 34
    /// collectibles are scripted here as Wild effect modules so they never enter the Standard corpus.
    /// DED_002 (Moonlit Guidance) is already scripted in <see cref="WildModernIconsCards"/> and is not repeated here.
    /// </summary>
    internal static class DeadminesCards
    {
        // A 1/1 Imp token. The card's own DED_504 token dbf (71812) is not part of the loaded facts, so the shared
        // Warlock Imp token is used; the named display is the only thing lost, not the mechanic.
        private const string Imp = "GIL_191t";

        // Per-card upgrade counter for "upgrades when Traded" cards (Wicked Shipment, Amulet of Undying). Kept in an
        // unused native tag range so it survives the hand -> deck shuffle a Trade performs and is read back on play.
        private static readonly GameTag UpgradeCount = (GameTag)32250;

        /// <summary>The 34 collectible DED cards this module implements and admits to Wild.</summary>
        internal static readonly string[] CollectibleIds =
        {
            "DED_001", "DED_003", "DED_004", "DED_005", "DED_006", "DED_007", "DED_008", "DED_009",
            "DED_500", "DED_501", "DED_502", "DED_503", "DED_504", "DED_505", "DED_506", "DED_507",
            "DED_508", "DED_509", "DED_510", "DED_511", "DED_512", "DED_513", "DED_514", "DED_515",
            "DED_516", "DED_517", "DED_518", "DED_519", "DED_521", "DED_522", "DED_523", "DED_524",
            "DED_525", "DED_527"
        };

        /// <summary>Collectible DED cards that are deliberately not implemented/admitted (none).</summary>
        internal static readonly string[] DeferredIds = { };

        /// <summary>Tokens and enchantments this module registers alongside the collectibles.</summary>
        internal static readonly string[] TokenIds =
        {
            "DED_001a", "DED_001at", "DED_001b", "DED_001bt", "DED_001c",
            "DED_004e", "DED_006e2", "DED_009e", "DED_500e", "DED_502e", "DED_502e2",
            "DED_510e", "DED_510e2", "DED_514e", "DED_517t", "DED_522t", "DED_523e", "DED_527e"
        };

        internal static void Apply(Action<int, string, Action<Card>> register)
        {
            // "After you Trade this" effects are wired through the shared Wild hook the engine consults.
            SabberStoneCore.CardSets.Client.WildEffectHooks.AfterTrade = OnTraded;

            void Register(int dbfId, string id, Action<Card> configure = null)
            {
                register(dbfId, id, card =>
                {
                    card.Implemented = true;
                    card.ExcludeFromLegacyRandomPools = true;
                    configure?.Invoke(card);
                });
            }

            // ---- Enchantments ----
            Register(71166, "DED_004e", card => Enchant(card, Effects.ReduceCost(1)));
            Register(70290, "DED_006e2", card => Enchant(card, Effects.Charge));
            Register(66653, "DED_009e", card => Enchant(card, Effects.Attack_N(2), Effects.Health_N(3)));
            Register(71178, "DED_500e", card => EnchantScript(card, Effects.SetAttack(0)));
            Register(65592, "DED_502e", card => Enchant(card, Effects.SetAttackHealth(1)));
            Register(65595, "DED_502e2", card => EnchantScript(card, Effects.Attack_N(0), Effects.Health_N(0)));
            Register(66684, "DED_510e", card =>
            {
                card.Tags[GameTag.TAG_ONE_TURN_EFFECT] = 1;
                card.Power = new Power
                {
                    Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                    {
                        TriggerSource = TriggerSource.FRIENDLY,
                        SingleTask = new CustomTask(EdwinOnPlay)
                    }
                };
            });
            Register(66685, "DED_510e2", card => Enchant(card, Effects.AttackHealth_N(2)));
            Register(66341, "DED_514e", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_PLAY_CARD)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    RemoveAfterTriggered = true,
                    SingleTask = new CustomTask(CopycatOnPlay)
                }
            });
            Register(65703, "DED_523e", card => Enchant(card, Effects.AttackHealth_N(1)));
            Register(80585, "DED_527e", card => Enchant(card, new Effect(GameTag.DURABILITY, EffectOperator.ADD, 2)));

            // ---- Choose One transform tokens ----
            Register(65581, "DED_001a", card => card.Power = new Power { PowerTask = new CustomTask(ReefShark) });
            Register(65586, "DED_001at");
            Register(65582, "DED_001b", card => card.Power = new Power { PowerTask = new CustomTask(ReefTurtle) });
            Register(65587, "DED_001bt");
            Register(65588, "DED_001c");

            // ---- Other tokens ----
            Register(69499, "DED_517t");
            Register(66679, "DED_522t");

            // ---- Druid ----
            // Druid of the Reef: Choose One - Transform into a 3/1 Shark with Rush; or a 1/3 Turtle with Taunt.
            Register(65580, "DED_001", card => card.Power = new Power());
            // Jerry Rig Carpenter: Battlecry: Draw a Choose One spell and split it.
            Register(65584, "DED_003", card => Spell(card, new CustomTask(JerryRigCarpenter)));

            // ---- Rogue ----
            // Blackwater Cutlass: Tradeable. After you Trade this, reduce the Cost of a spell in your hand by (1).
            Register(65597, "DED_004");
            // Parrrley: Swap this for a card in your opponent's deck.
            Register(65598, "DED_005", card => Spell(card, new CustomTask(Parrrley)));
            // Edwin, Defias Kingpin: Battlecry: Draw a card. If you play it this turn, gain +2/+2 and repeat this effect.
            Register(65645, "DED_510", card => Spell(card, new CustomTask(EdwinBattlecry)));

            // ---- Neutral ----
            // Mr. Smite: Your Pirates have Charge.
            Register(65599, "DED_006", card => card.Power = new Power
            {
                Aura = new Aura(AuraType.BOARD, "DED_006e2") { Condition = SelfCondition.IsRace(Race.PIRATE) }
            });
            // Maddest Bomber: Battlecry: Deal 12 damage randomly split among all other characters.
            Register(65699, "DED_521", card => Spell(card, new CustomTask(MaddestBomber)));
            // Golakka Glutton: Battlecry: Destroy a Beast and gain +1/+1.
            Register(65702, "DED_523", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_TARGET_WITH_RACE, (int)Race.BEAST }
                });
                Spell(card, new CustomTask(GolakkaGlutton));
            });
            // Multicaster: Battlecry: Draw a card for each different spell school you've cast this game.
            Register(65704, "DED_524", card => Spell(card, new CustomTask(Multicaster)));
            // Goliath, Sneed's Masterpiece: Battlecry: Fire five rockets at enemy minions that deal 2 damage each.
            Register(65705, "DED_525", card => Spell(card, new CustomTask(Goliath)));

            // ---- Hunter ----
            // Defias Blastfisher: Battlecry: Deal 2 damage to a random enemy. Repeat for each of your Beasts.
            Register(65601, "DED_007", card => Spell(card, new CustomTask(DefiasBlastfisher)));
            // Monstrous Parrot: Battlecry: Get a copy of the last friendly Deathrattle minion that died.
            Register(65602, "DED_008", card => Spell(card, new CustomTask(MonstrousParrot)));
            // Doggie Biscuit: Tradeable. Give a minion +2/+3. After you Trade this, give a friendly minion Rush.
            Register(65603, "DED_009", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new AddEnchantmentTask("DED_009e", EntityType.TARGET));
            });

            // ---- Paladin ----
            // Wealth Redistributor: Taunt. Battlecry: Swap the Attack of the highest and lowest Attack minion.
            Register(65579, "DED_500", card => Spell(card, new CustomTask(WealthRedistributor)));
            // Sunwing Squawker: Battlecry: Repeat the last spell you've cast on a friendly minion on this.
            Register(65590, "DED_501", card => Spell(card, new CustomTask(SunwingSquawker)));
            // Righteous Defense: Set a minion's stats to 1/1. Give the stats it lost to a random minion in your hand.
            Register(65591, "DED_502", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(RighteousDefense));
            });

            // ---- Warlock ----
            // Shadowblade Slinger: Battlecry: If you've taken damage this turn, deal that much to an enemy minion.
            Register(65604, "DED_503", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_MINION_TARGET, 0 },
                    { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                Spell(card, new CustomTask(ShadowbladeSlinger));
            });
            // Wicked Shipment: Tradeable. Summon @ 1/1 Imps. (Upgrades by 2 when Traded!)
            Register(65605, "DED_504", card => Spell(card, new CustomTask(WickedShipment)));
            // Hullbreaker: Battlecry and Deathrattle: Draw a spell. Your hero takes damage equal to its Cost.
            Register(65606, "DED_505", card => card.Power = new Power
            {
                PowerTask = new CustomTask(HullbreakerDraw),
                DeathrattleTask = new CustomTask(HullbreakerDraw)
            });

            // ---- Demon Hunter ----
            // Need for Greed: Tradeable. Draw 3 cards. If drawn this turn, this costs (3).
            Register(65608, "DED_506", card => card.Power = new Power
            {
                PowerTask = new DrawTask(3),
                Aura = new AdaptiveCostEffect(p => IsDrawnThisTurn(p) ? 2 : 0)
            });
            // Crow's Nest Lookout: Battlecry: Deal 2 damage to the left and right-most enemy minions.
            Register(65609, "DED_507", card => Spell(card, new CustomTask(CrowsNestLookout)));
            // Proving Grounds: Summon two minions from your deck. They fight!
            Register(65610, "DED_508", card => Spell(card, new CustomTask(ProvingGrounds)));

            // ---- Shaman ----
            // Brilliant Macaw: Battlecry: Repeat the last Battlecry you played.
            Register(65619, "DED_509", card => Spell(card, new CustomTask(BrilliantMacaw)));
            // Suckerhook: At the end of your turn, transform your weapon into one that costs (1) more.
            Register(65655, "DED_511", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    TriggerSource = TriggerSource.SELF,
                    SingleTask = new CustomTask(SuckerhookEndOfTurn)
                }
            });
            // Cookie the Cook: Lifesteal. Deathrattle: Equip a 2/3 Stirring Rod with Lifesteal.
            Register(65700, "DED_522", card => card.Power = new Power
                { DeathrattleTask = new WeaponTask("DED_522t") });

            // ---- Priest ----
            // Amulet of Undying: Tradeable. Resurrect @ friendly Deathrattle minions. (Upgrades when Traded!)
            Register(65676, "DED_512", card => Spell(card, new CustomTask(AmuletOfUndying)));
            // Defias Leper: Battlecry: If you're holding a Shadow spell, deal 2 damage.
            Register(65677, "DED_513", card => Spell(card, new CustomTask(DefiasLeper)));
            // Copycat: Battlecry: Add a copy of the next card your opponent plays to your hand.
            Register(65678, "DED_514", card => Spell(card, new CustomTask((g, c, s, t, stack) =>
                Generic.AddEnchantmentBlock(g, Cards.FromId("DED_514e"), (IPlayable)s, c))));

            // ---- Mage ----
            // Grey Sage Parrot: Battlecry: Repeat the last spell you've cast that costs (6) or more.
            Register(65682, "DED_515", card => Spell(card, new CustomTask(GreySageParrot)));
            // Deepwater Evoker: Battlecry: Draw a spell. Gain Armor equal to its Cost.
            Register(65683, "DED_516", card => Spell(card, new CustomTask(DeepwaterEvoker)));
            // Arcane Overflow: Deal $8 damage to an enemy minion. Summon a Remnant with stats equal to the excess damage.
            Register(65684, "DED_517", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                {
                    { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 }
                });
                Spell(card, new CustomTask(ArcaneOverflow));
            });

            // ---- Warrior ----
            // Man the Cannons: Deal $3 damage to a minion and $1 damage to all other minions.
            Register(65691, "DED_518", card =>
            {
                card.SetPlayRequirements(new Dictionary<PlayReq, int>
                    { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } });
                Spell(card, new CustomTask(ManTheCannons));
            });
            // Defias Cannoneer: After your hero attacks, deal 2 damage to a random enemy twice.
            Register(65692, "DED_519", card => card.Power = new Power
            {
                Trigger = new Trigger(TriggerType.AFTER_ATTACK)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask(DefiasCannoneer)
                }
            });

            // ---- Warrior (weapon) ----
            // Blacksmithing Hammer: Tradeable. After you Trade this, gain +2 Durability.
            Register(64197, "DED_527");
        }

        // ---- configuration helpers ----

        private static void Spell(Card card, ISimpleTask task) => card.Power = new Power { PowerTask = task };

        private static void Enchant(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) };

        private static void EnchantScript(Card card, params IEffect[] effects) =>
            card.Power = new Power { Enchant = new Enchant(effects) { UseScriptTag = true } };

        // ---- "After you Trade this" dispatch (called from TradeCardTask through WildEffectHooks) ----

        internal static void OnTraded(Game g, Controller c, IPlayable source)
        {
            switch (source.Card.Id)
            {
                case "DED_004":
                {
                    var spells = c.HandZone.Where(p => p is Spell).ToArray();
                    if (spells.Length == 0) return;
                    if (spells.Length > 1) g.OnRandomHappened(true);
                    var pick = spells.Length == 1 ? spells[0] : spells[g.Random.Next(spells.Length)];
                    Generic.AddEnchantmentBlock(g, Cards.FromId("DED_004e"), source, pick);
                    break;
                }
                case "DED_009":
                {
                    var minions = c.BoardZone.Interactable.ToArray();
                    if (minions.Length == 0) return;
                    if (minions.Length > 1) g.OnRandomHappened(true);
                    var pick = minions.Length == 1 ? minions[0] : minions[g.Random.Next(minions.Length)];
                    Effects.Rush.ApplyTo(pick);
                    break;
                }
                case "DED_504":
                    AddUpgrade(source, 2);
                    break;
                case "DED_512":
                    AddUpgrade(source, 1);
                    break;
                case "DED_527":
                    Generic.AddEnchantmentBlock(g, Cards.FromId("DED_527e"), source, source);
                    break;
            }
        }

        private static void AddUpgrade(IPlayable source, int amount)
        {
            int current = source.NativeTags.TryGetValue(UpgradeCount, out int value) ? value : 0;
            source.NativeTags[UpgradeCount] = current + amount;
        }

        private static int Upgrades(IPlayable source) =>
            source.NativeTags.TryGetValue(UpgradeCount, out int value) ? value : 0;

        // ---- card effect bodies ----

        // Druid of the Reef: picks resolve by transforming the played minion into the chosen form token.
        private static void ReefShark(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            string id = s is Minion m && Generic.UsesChooseBoth(m) ? "DED_001c" : "DED_001at";
            new TransformTask(id, EntityType.SOURCE).Process(g, c, s, t, stack);
        }

        private static void ReefTurtle(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            // With Choose Both active the first option already produced the combined 3/3; stay silent.
            if (s is Minion m && Generic.UsesChooseBoth(m)) return;
            new TransformTask("DED_001bt", EntityType.SOURCE).Process(g, c, s, t, stack);
        }

        // Jerry Rig Carpenter: draw a Choose One spell, then split it into its two option cards in hand.
        private static void JerryRigCarpenter(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var chooseOneSpells = c.DeckZone.OfType<Spell>().Where(sp => sp.Card.ChooseOne).ToArray();
            if (chooseOneSpells.Length == 0) return;
            if (chooseOneSpells.Length > 1) g.OnRandomHappened(true);
            var pick = chooseOneSpells.Length == 1 ? chooseOneSpells[0] : chooseOneSpells[g.Random.Next(chooseOneSpells.Length)];
            var drawn = Generic.Draw(c, pick);
            if (drawn == null || drawn.Zone != c.HandZone) return;
            Card[] options;
            try { options = ChooseOneOptions.Resolve(drawn.Card); }
            catch (Exception) { return; }
            Generic.RemoveFromZone.Invoke(c, drawn);
            foreach (var option in options)
            {
                if (c.HandZone.IsFull) break;
                Generic.DrawCard(c, option);
            }
        }

        // Parrrley: swap this card for a random card in the opponent's deck.
        private static void Parrrley(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var opp = c.Opponent;
            if (opp.DeckZone.IsEmpty) return;
            var cards = opp.DeckZone.ToArray();
            g.OnRandomHappened(cards.Length > 1);
            var pick = cards[g.Random.Next(cards.Length)];
            Generic.DrawFrom(c, opp, pick);
            var copy = Entity.FromCard(opp, Cards.FromId("DED_005"), new EntityData
                { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.ShuffleIntoDeck(opp, s, copy);
        }

        // Defias Blastfisher: 2 damage to a random enemy, repeated for each of your Beasts.
        private static void DefiasBlastfisher(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int beasts = c.BoardZone.Interactable.Count(m => m.IsRace(Race.BEAST));
            int hits = 1 + beasts;
            for (int i = 0; i < hits; i++)
            {
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead)
                    .Cast<ICharacter>().Concat(new ICharacter[] { c.Opponent.Hero })
                    .Where(ch => ch != null && !ch.IsDead).ToArray();
                if (enemies.Length == 0) return;
                g.OnRandomHappened(enemies.Length > 1);
                var victim = enemies[g.Random.Next(enemies.Length)];
                Generic.DamageCharFunc((IPlayable)s, victim, 2, false);
            }
        }

        // Monstrous Parrot: copy the last friendly Deathrattle minion that died into hand.
        private static void MonstrousParrot(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (c.HandZone.IsFull) return;
            var death = g.HistoryFacts.Query.FriendlyDeathrattles(c.Id).LastOrDefault();
            if (death == null || !death.DefinitionKnown) return;
            Generic.DrawCard(c, death.Definition.ReadDefinition());
        }

        // Wealth Redistributor: swap the Attack of the highest and lowest Attack minion on the board.
        private static void WealthRedistributor(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => !m.IsDead && !m.Untouchable).ToArray();
            if (minions.Length < 2) return;
            var highest = minions.OrderByDescending(m => m.AttackDamage).First();
            var lowest = minions.OrderBy(m => m.AttackDamage).First();
            if (highest.Id == lowest.Id || highest.AttackDamage == lowest.AttackDamage) return;
            int high = highest.AttackDamage, low = lowest.AttackDamage;
            Generic.AddEnchantmentBlock(g, Cards.FromId("DED_500e"), (IPlayable)s, highest, low);
            Generic.AddEnchantmentBlock(g, Cards.FromId("DED_500e"), (IPlayable)s, lowest, high);
        }

        // Sunwing Squawker: recast the last spell cast on a friendly minion, targeting this minion.
        private static void SunwingSquawker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var entry = c.PlayHistory.LastOrDefault(e => e.SourceCard != null
                && e.SourceCard.Type == CardType.SPELL
                && e.TargetCard != null && e.TargetController == c.PlayerId
                && e.TargetCard.Type == CardType.MINION);
            if (entry.SourceCard == null) return;
            var spell = (Spell)Entity.FromCard(c, entry.SourceCard, new EntityData
                { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
            Generic.CastAutomaticSpell(c, g, spell, s as ICharacter, 0);
        }

        // Righteous Defense: set a minion to 1/1, then give the lost stats to a random minion in hand.
        private static void RighteousDefense(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            int lostAttack = Math.Max(0, victim.AttackDamage - 1);
            int lostHealth = Math.Max(0, victim.Health - 1);
            Generic.AddEnchantmentBlock(g, Cards.FromId("DED_502e"), (IPlayable)s, victim);
            if (lostAttack == 0 && lostHealth == 0) return;
            var handMinions = c.HandZone.OfType<Minion>().ToArray();
            if (handMinions.Length == 0) return;
            if (handMinions.Length > 1) g.OnRandomHappened(true);
            var pick = handMinions.Length == 1 ? handMinions[0] : handMinions[g.Random.Next(handMinions.Length)];
            Generic.AddEnchantmentBlock(g, Cards.FromId("DED_502e2"), (IPlayable)s, pick, lostAttack, lostHealth);
        }

        // Shadowblade Slinger: deal damage equal to the damage your hero took this turn to an enemy minion.
        private static void ShadowbladeSlinger(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int taken = g.HistoryFacts.Query.Damage(g.HistoryFacts.Query.ThisTurn)
                .Where(d => d.VictimControllerId == c.Id && d.VictimType == CardType.HERO)
                .Sum(d => d.ArmorDamage + d.HealthDamage);
            if (taken <= 0) return;
            if (!(t is Minion victim) || victim.IsDead) return;
            Generic.DamageCharFunc((IPlayable)s, victim, taken, false);
        }

        // Wicked Shipment: summon 1 + 2-per-trade 1/1 Imps.
        private static void WickedShipment(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int count = 1 + Upgrades((IPlayable)s);
            if (count <= 0) return;
            new SummonTask(Imp, count).Process(g, c, s, t, stack);
        }

        // Hullbreaker: draw a spell, then the hero takes damage equal to its Cost.
        private static void HullbreakerDraw(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var spells = c.DeckZone.OfType<Spell>().ToArray();
            if (spells.Length == 0) return;
            if (spells.Length > 1) g.OnRandomHappened(true);
            var pick = spells.Length == 1 ? spells[0] : spells[g.Random.Next(spells.Length)];
            int cost = Math.Max(0, pick.Cost);
            var drawn = Generic.Draw(c, pick);
            if (drawn != null && drawn.Zone == c.HandZone && cost > 0)
                c.Hero.TakeDamage((IPlayable)s, cost);
        }

        // Crow's Nest Lookout: 2 damage to the left-most and right-most enemy minions.
        private static void CrowsNestLookout(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
            if (enemies.Length == 0) return;
            var left = enemies[0];
            var right = enemies[enemies.Length - 1];
            Generic.DamageCharFunc((IPlayable)s, left, 2, false);
            if (!right.IsDead)
                Generic.DamageCharFunc((IPlayable)s, right, 2, false);
        }

        // Proving Grounds: summon two minions from your deck; when two arrive they fight.
        private static void ProvingGrounds(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var minions = c.DeckZone.OfType<Minion>().ToArray();
            if (minions.Length == 0) return;
            int want = Math.Min(2, Math.Min(minions.Length, c.BoardZone.FreeSpace));
            if (want <= 0) return;
            if (minions.Length > want) g.OnRandomHappened(true);
            var picks = minions.ChooseNElements(want, g.Random);
            var summoned = new List<Minion>();
            foreach (var minion in picks)
            {
                if (c.BoardZone.IsFull) break;
                c.DeckZone.Remove(minion);
                Generic.SummonBlock(g, minion, -1, s);
                summoned.Add(minion);
            }
            if (summoned.Count == 2 && summoned[0].Zone == c.BoardZone && summoned[1].Zone == c.BoardZone
                && !summoned[0].IsDead && !summoned[1].IsDead)
                BlackTemple.BlackTempleCards.ForceAttack(g, summoned[0], summoned[1]);
        }

        // Brilliant Macaw: re-run the most recent friendly Battlecry minion's Battlecry.
        private static void BrilliantMacaw(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var entry = c.PlayHistory.LastOrDefault(e => e.SourceCard != null
                && e.SourceCard.Type == CardType.MINION && e.SourceCard[GameTag.BATTLECRY] == 1
                && e.SourceCard.Id != "DED_509");
            if (entry.SourceCard == null) return;
            var entity = (Playable)Entity.FromCard(c, entry.SourceCard, new EntityData
                { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
            ICharacter randTarget = entity.GetRandomValidTarget(s as ICharacter);
            if (entry.SourceCard.MustHaveTargetToPlay && randTarget == null) return;
            g.TaskQueue.StartEvent();
            entity.ActivateTask(PowerActivation.POWER, randTarget, 0, (IPlayable)s);
            g.ProcessTasks();
            g.TaskQueue.EndEvent();
            g.DeathProcessingAndAuraUpdate();
            while (c.Choice != null)
            {
                g.TaskQueue.StartEvent();
                Generic.ChoicePick.Invoke(c, g, c.Choice.Choices.Choose(g.Random));
                g.ProcessTasks();
                g.TaskQueue.EndEvent();
                g.DeathProcessingAndAuraUpdate();
            }
        }

        // Edwin, Defias Kingpin: draw, and if the drawn card is played this turn, +2/+2 and draw again.
        private static void EdwinBattlecry(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Minion edwin)) return;
            var drawn = Generic.Draw(c);
            if (drawn == null || drawn.Zone != c.HandZone) return;
            Generic.AddEnchantmentBlock(g, Cards.FromId("DED_510e"), (IPlayable)s, c, drawn.Id, edwin.Id);
        }

        private static void EdwinOnPlay(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(s is Enchantment mark) || t == null) return;
            if (mark[GameTag.TAG_SCRIPT_DATA_NUM_1] != t.Id) return;
            int edwinId = mark[GameTag.TAG_SCRIPT_DATA_NUM_2];
            if (g.IdEntityDic.TryGetValue(edwinId, out var entity) && entity is Minion edwin
                && edwin.Zone == c.BoardZone && !edwin.IsDead)
                Generic.AddEnchantmentBlock(g, Cards.FromId("DED_510e2"), (IPlayable)s, edwin);
            var drawn = Generic.Draw(c);
            if (drawn != null && drawn.Zone == c.HandZone)
                mark[GameTag.TAG_SCRIPT_DATA_NUM_1] = drawn.Id;
            else
                mark.Remove();
        }

        private static void CopycatOnPlay(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t == null || c.HandZone.IsFull) return;
            Generic.DrawCard(c, t.Card);
        }

        // Suckerhook: at end of turn, replace the equipped weapon with one costing (1) more.
        private static void SuckerhookEndOfTurn(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var weapon = c.Hero.Weapon;
            if (weapon == null) return;
            int targetCost = weapon.Cost + 1;
            var candidates = Cards.RandomPool(g, PoolDestination.Transform, (IPlayable)s, c).All
                .Where(card => card.Type == CardType.WEAPON && card.Cost == targetCost).ToArray();
            if (candidates.Length == 0) return;
            g.OnRandomHappened(candidates.Length > 1);
            var pick = candidates.Length == 1 ? candidates[0] : candidates[g.Random.Next(candidates.Length)];
            new ReplaceWeaponTask(pick).Process(g, c, s, t, stack);
        }

        // Amulet of Undying: resurrect 1 + 1-per-trade friendly Deathrattle minions.
        private static void AmuletOfUndying(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int count = 1 + Upgrades((IPlayable)s);
            var deaths = g.HistoryFacts.Query.FriendlyDeathrattles(c.Id).Where(d => d.DefinitionKnown).ToArray();
            if (count <= 0 || deaths.Length == 0) return;
            if (deaths.Length > count) g.OnRandomHappened(true);
            var picks = deaths.ChooseNElements(Math.Min(count, deaths.Length), g.Random);
            foreach (var death in picks)
            {
                if (c.BoardZone.IsFull) break;
                var minion = (Minion)Entity.FromCard(c, death.Definition.ReadDefinition(), new EntityData
                    { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
                Generic.SummonBlock(g, minion, -1, s);
            }
        }

        // Defias Leper: if holding a Shadow spell, deal 2 damage to the enemy hero.
        private static void DefiasLeper(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            bool holdsShadow = c.HandZone.Any(p => p is Spell sp && sp.Card[GameTag.SPELL_SCHOOL] == 6);
            if (holdsShadow) c.Opponent.Hero.TakeDamage((IPlayable)s, 2);
        }

        // Grey Sage Parrot: recast the last spell you cast that costs (6) or more.
        private static void GreySageParrot(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var cast = g.HistoryFacts.Query.Casts()
                .Where(f => f.ControllerId == c.Id && f.CasterKind == HistoryCastKind.Player
                    && f.Outcome == HistoryCastOutcome.Completed && f.DefinitionKnown
                    && f.Definition.ReadDefinition().Cost >= 6)
                .LastOrDefault();
            if (cast == null) return;
            var spell = (Spell)Entity.FromCard(c, cast.Definition.ReadDefinition(), new EntityData
                { [GameTag.CREATOR] = s.Id, [GameTag.DISPLAYED_CREATOR] = s.Id });
            ICharacter target = spell.GetRandomValidTarget(s as ICharacter);
            Generic.CastAutomaticSpell(c, g, spell, target, 0);
        }

        // Deepwater Evoker: draw a spell, gain Armor equal to its Cost.
        private static void DeepwaterEvoker(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            var spells = c.DeckZone.OfType<Spell>().ToArray();
            if (spells.Length == 0) return;
            if (spells.Length > 1) g.OnRandomHappened(true);
            var pick = spells.Length == 1 ? spells[0] : spells[g.Random.Next(spells.Length)];
            int cost = Math.Max(0, pick.Cost);
            var drawn = Generic.Draw(c, pick);
            if (drawn != null && drawn.Zone == c.HandZone && cost > 0)
                c.Hero.GainArmor((IPlayable)s, cost);
        }

        // Arcane Overflow: 8 damage to an enemy minion; summon a Remnant whose stats equal the excess damage.
        private static void ArcaneOverflow(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion victim) || victim.IsDead) return;
            int total = 8 + SpellDamageRules.Bonus((IPlayable)s);
            int healthBefore = victim.Health;
            Generic.DamageCharFunc((IPlayable)s, victim, total, true);
            int excess = Math.Max(0, total - healthBefore);
            if (excess <= 0 || c.BoardZone.IsFull) return;
            var remnant = (Minion)Entity.FromCard(c, Cards.FromId("DED_517t"),
                new EntityData { [GameTag.ATK] = excess, [GameTag.HEALTH] = excess, [GameTag.CREATOR] = s.Id });
            remnant.AttackDamage = excess;
            remnant.BaseHealth = excess;
            Generic.SummonBlock(g, remnant, -1, s);
        }

        // Man the Cannons: 3 damage to a minion, 1 damage to all other minions.
        private static void ManTheCannons(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (!(t is Minion target) || target.IsDead) return;
            var others = c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                .Where(m => m != target && !m.IsDead && !m.Untouchable).ToArray();
            Generic.DamageCharFunc((IPlayable)s, target, 3, true);
            foreach (var minion in others)
                if (!minion.IsDead) Generic.DamageCharFunc((IPlayable)s, minion, 1, true);
        }

        // Defias Cannoneer: after your hero attacks, deal 2 damage to a random enemy twice.
        private static void DefiasCannoneer(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 2; i++)
            {
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead)
                    .Cast<ICharacter>().Concat(new ICharacter[] { c.Opponent.Hero })
                    .Where(ch => ch != null && !ch.IsDead).ToArray();
                if (enemies.Length == 0) return;
                g.OnRandomHappened(enemies.Length > 1);
                var victim = enemies[g.Random.Next(enemies.Length)];
                Generic.DamageCharFunc((IPlayable)s, victim, 2, false);
            }
        }

        // Maddest Bomber: 12 damage randomly split among all other characters.
        private static void MaddestBomber(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 12; i++)
            {
                var victims = c.BoardZone.Interactable.Where(m => m.Id != s.Id && !m.IsDead)
                    .Cast<ICharacter>()
                    .Concat(new ICharacter[] { c.Hero, c.Opponent.Hero })
                    .Concat(c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead))
                    .Where(ch => ch != null && !ch.IsDead).ToArray();
                if (victims.Length == 0) return;
                g.OnRandomHappened(victims.Length > 1);
                var victim = victims[g.Random.Next(victims.Length)];
                Generic.DamageCharFunc((IPlayable)s, victim, 1, false);
            }
        }

        // Goliath, Sneed's Masterpiece: five rockets of 2 damage at enemy minions. The player picks each target in
        // retail; here the rocket target is chosen at random from the surviving enemy minions (closest-correct).
        private static void Goliath(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            for (int i = 0; i < 5; i++)
            {
                var enemies = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray();
                if (enemies.Length == 0) return;
                g.OnRandomHappened(enemies.Length > 1);
                var victim = enemies[g.Random.Next(enemies.Length)];
                Generic.DamageCharFunc((IPlayable)s, victim, 2, false);
            }
        }

        // Golakka Glutton: destroy a Beast (if any) and gain +1/+1.
        private static void GolakkaGlutton(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            if (t is Minion beast && !beast.IsDead && beast.IsRace(Race.BEAST))
            {
                beast.Destroy();
                Generic.AddEnchantmentBlock(g, Cards.FromId("DED_523e"), (IPlayable)s, s);
            }
        }

        // Multicaster: draw a card for each different spell school cast this game.
        private static void Multicaster(Game g, Controller c, IEntity s, IPlayable t, TaskStack stack)
        {
            int schools = g.HistoryFacts.Query.Casts()
                .Where(f => f.ControllerId == c.Id && f.CasterKind == HistoryCastKind.Player
                    && f.Outcome == HistoryCastOutcome.Completed && f.SpellSchool != 0)
                .Select(f => f.SpellSchool).Distinct().Count();
            for (int i = 0; i < schools; i++)
            {
                if (c.DeckZone.IsEmpty || c.HandZone.IsFull) break;
                Generic.Draw(c);
            }
        }

        // "Drawn this turn" gate for Need for Greed, mirroring Keli'dan's crafted recipe.
        private static bool IsDrawnThisTurn(IPlayable playable)
        {
            var entry = playable.Game.HistoryFacts.Query.LatestHandEntry(playable.Id);
            return entry != null && entry.Turn == playable.Game.Turn
                && (entry.EntryKind == HistoryHandEntryKind.Draw
                    || entry.EntryKind == HistoryHandEntryKind.TurnStartDraw);
        }
    }
}
