// SPDX-License-Identifier: AGPL-3.0-only
// Tombs of Terror: the four Plague Lords of chapters one to four — Vesh (Murlocs, ULDA_BOSS_39), K'zrath (Madness, 38), Xatma (Death, 37)
// and Icarax (Wrath, 40) — their three Hero Powers each and the cards they make. Written for SoloStone from the cards' own text and
// data and the public wiki (hearthstone.wiki.gg, Plague Lords and the boss pages); see TombsCommon.cs.
// A Plague Lord has 300 Health and three phases: at 200 Health or less and at 100 or less its Hero Power and deck change (the
// adventure service's AdventureScenario.AdvanceBossPhase, called from the hero cards here). The Health it has left is kept by the
// run between attempts. Which hero card has which Hero Power is the card data's (HERO_POWER on the hero cards h, h2, h3).
// The separate final encounter and its four explorers are in TombsSanctum.cs and Adventure/TombsFinale.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Adventure;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Completion.PortKit;
using static SabberStoneCore.CardSets.Completion.DalaranHeistCards;

namespace SabberStoneCore.CardSets.Completion
{
	internal static partial class TombsOfTerrorCards
	{
		/// <summary>A hero loses Health without taking damage (Immune does not stop it); at 0 it dies. A Plague Lord then checks its phase.</summary>
		private static void TombsLordLoseHealth(Game g, Hero hero, int amount)
		{
			if (hero == null || amount <= 0 || hero.ToBeDestroyed) return;
			hero.Damage += amount;
			if (hero.Health <= 0) hero.ToBeDestroyed = true;
			else AdventureScenario.AdvanceBossPhase(g);
		}

		/// <summary>The minions of both boards, lowest Health first among <paramref name="from"/>: one of the lowest at random.</summary>
		private static Minion TombsLordLowestHealth(Game g, List<Minion> from)
		{
			if (from.Count == 0) return null;
			int lowest = from.Min(m => m.Health);
			return TombsPick(g, from.Where(m => m.Health == lowest).ToList());
		}

		private static void TombsPlagueLords(IDictionary<string, CardDef> cards)
		{
			// The four signature plague spells are part of the Plague Lords' phase decks.
			cards.Add("ULD_172", new CardDef(new Power { PowerTask = new CustomTask((g, c, source, target, stack) =>
			{
				var pool = RandomCardTask.GetCardList(source, CardType.MINION, race: Race.MURLOC);
				var minions = IncludeTask.GetEntities(EntityType.ALLMINIONS, c, source, target, null);
				if (pool.Count == 0 || minions.Count == 0) return;
				g.OnRandomHappened(true);
				foreach (var minion in minions) Generic.ChangeEntityBlock(minion.Controller, minion, pool.Choose(g.Random), true);
			}) }));
			cards.Add("ULD_715", new CardDef(new Power { PowerTask = ComplexTask.Create(new WeaponTask("ULD_715t"), new WeaponTask("ULD_715t", opponent: true)) }));
			cards.Add("ULD_715t", EngineOnly);
			cards.Add("ULD_718", new CardDef(new Power { PowerTask = ComplexTask.Create(new SilenceTask(EntityType.ALLMINIONS), new DestroyTask(EntityType.ALLMINIONS)) }));
			cards.Add("ULD_707", new CardDef(new Power { PowerTask = ComplexTask.Create(new IncludeTask(EntityType.ALLMINIONS), new FilterStackTask(SelfCondition.IsDamaged), new DestroyTask(EntityType.STACK)) }));

			// ---------------------------------------------------------------- the hero cards
			// After a Plague Lord takes damage it may enter its next phase. (Every phase's hero card: a fight that starts in a later
			// phase starts with that phase's hero card.)
			foreach (string lord in new[] { "ULDA_BOSS_37h", "ULDA_BOSS_38h", "ULDA_BOSS_39h", "ULDA_BOSS_40h" })
				foreach (string id in new[] { lord, lord + "2", lord + "3" })
					cards.Add(id, new CardDef(new Power
					{
						Trigger = new Trigger(TriggerType.TAKE_DAMAGE)
						{
							TriggerSource = TriggerSource.HERO,
							SingleTask = new CustomTask((g, c, s, t, stack) => AdventureScenario.AdvanceBossPhase(g))
						}
					}));

			// ================================================================ Vesh, Plague Lord of Murlocs (chapter 1)
			// [ULDA_BOSS_39p1] Made of Murlocs — Passive. You are Immune. After a Murloc dies, lose 3 Health. (Either player's Murloc.
			// "Lose": not damage — Immune does not stop it.)
			cards.Add("ULDA_BOSS_39p1", new CardDef(new Power
			{
				Aura = new Aura(AuraType.HERO, Effects.Immune),
				Trigger = new Trigger(TriggerType.DEATH)
				{
					TriggerSource = TriggerSource.ALL_MINIONS,
					Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.MURLOC)),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (s is HeroPower power && c.Hero.HeroPower == power) TombsLordLoseHealth(g, c.Hero, 3);
					})
				}
			}));
			// [ULDA_BOSS_39p2] Ashes Anew (0) — Destroy a friendly Murloc to summon a Scaly Golem. [39px2]: Destroy a Murloc …
			// (A random one — the Hero Power takes no target; Heroic: either side's. Without a Murloc nothing happens. The Golem comes
			// next to a friendly Murloc, which holds its place until it has died: a full board has no room for the Golem.)
			foreach ((string id, bool anySide) in new[] { ("ULDA_BOSS_39p2", false), ("ULDA_BOSS_39px2", true) })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						var murlocs = (anySide ? TombsAllMinions(c) : TombsMinions(c)).Where(m => m.IsRace(Race.MURLOC)).ToList();
						if (!(TombsPick(g, murlocs) is Minion doomed)) return;
						int position = doomed.Controller == c ? doomed.ZonePosition + 1 : -1;
						Destroy(doomed, s);
						TombsSummon(g, c, "ULDA_BOSS_39m", s, position);
					})
				}));
			// [ULDA_BOSS_39m] Scaly Golem (1, 0/4) — Taunt. Deathrattle: Give all Murlocs +1/+1. (Both sides'; ULDA_BOSS_39me "Earthen Enchantment")
			cards.Add("ULDA_BOSS_39m", new CardDef(new Power
			{
				DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
					GiveAll(g, s, TombsAllMinions(c).Where(m => m.IsRace(Race.MURLOC)), "ULDA_BOSS_39me"))
			}));
			cards.Add("ULDA_BOSS_39me", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) }));
			// [ULDA_BOSS_39p3] Mur-nado (15) / [39px3] (10) — Shuffle all minions into your deck. After a Murloc dies, reduce this Cost
			// by (1). (Both sides' minions go into its own deck. The reduced Cost lasts until it is used.)
			foreach (string id in new[] { "ULDA_BOSS_39p3", "ULDA_BOSS_39px3" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						foreach (Minion m in TombsAllMinions(c)) MoveToDeck(c, s, m);
						if (s is HeroPower power) power.Cost = power.Card.Cost;
					}),
					Trigger = new Trigger(TriggerType.DEATH)
					{
						TriggerSource = TriggerSource.ALL_MINIONS,
						Condition = new SelfCondition(p => p is Minion m && m.IsRace(Race.MURLOC)),
						SingleTask = new CustomTask((g, c, s, t, stack) =>
						{
							if (s is HeroPower power && c.Hero.HeroPower == power && power.Cost > 0) power.Cost = power.Cost - 1;
						})
					}
				}));

			// ================================================================ K'zrath, Plague Lord of Madness (chapter 2)
			// [ULDA_BOSS_38p2] Systematic Betrayal (0) — Rotate all minions counter-clockwise. Minions that switch sides gain +1/+1.
			// (Its first phase's Hero Power. The Dalaran Heist's Merry Go Round turned the other way: its right-most minion goes to the
			// right end of the opponent's board, the opponent's left-most to the left end of its own. ULDA_BOSS_38p2e1 "Chosen Betrayer")
			cards.Add("ULDA_BOSS_38p2", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					var mine = c.BoardZone.Where(m => m[GameTag.DORMANT] == 0).ToList();
					var theirs = c.Opponent.BoardZone.Where(m => m[GameTag.DORMANT] == 0).ToList();
					var moves = new List<(Minion Minion, int Position)>();
					if (mine.Count > 0) moves.Add((mine[mine.Count - 1], int.MaxValue));
					if (theirs.Count > 0) moves.Add((theirs[0], 0));
					if (moves.Count == 0) return;
					SwitchSides(moves);
					foreach (var move in moves)
						if (move.Minion.Zone?.Type == Zone.PLAY) Give(g, s, move.Minion, "ULDA_BOSS_38p2e1");
				})
			}));
			cards.Add("ULDA_BOSS_38p2e1", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(1)) }));
			// [ULDA_BOSS_38p1] Evoke Panic (0) — Force the minion with the lowest Health to attack one of its neighbors. [38px1]: an
			// enemy minion with the lowest Health. (Either side's minion, Heroic the opponent's; a tie: one of them at random; a
			// minion without a neighbour does nothing.)
			foreach ((string id, bool enemyOnly) in new[] { ("ULDA_BOSS_38p1", false), ("ULDA_BOSS_38px1", true) })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						Minion panicked = TombsLordLowestHealth(g, enemyOnly ? TombsMinions(c.Opponent) : TombsAllMinions(c));
						if (panicked == null) return;
						if (TombsPick(g, panicked.GetAdjacentMinions().Where(m => !m.IsDead && !m.ToBeDestroyed).ToList()) is Minion neighbour)
							EffectAttack(g, panicked, neighbour);
					})
				}));
			// [ULDA_BOSS_38p3] Murmurs of Mortality — Passive. After a friendly minion dies, bring an enemy minion to 1 Health.
			// [ULDA_BOSS_38px3] — … destroy a random enemy minion. (A random enemy minion with more than 1 Health; its Health is set to 1.)
			cards.Add("ULDA_BOSS_38p3", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.DEATH)
				{
					TriggerSource = TriggerSource.MINIONS,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(s is HeroPower power) || c.Hero.HeroPower != power) return;
						if (TombsPick(g, TombsMinions(c.Opponent).Where(m => m.Health > 1).ToList()) is Minion victim)
							Effects.SetMaxHealth(1).ApplyTo(victim);
					})
				}
			}));
			cards.Add("ULDA_BOSS_38px3", TombsPassive(new Power
			{
				Trigger = new Trigger(TriggerType.DEATH)
				{
					TriggerSource = TriggerSource.MINIONS,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (!(s is HeroPower power) || c.Hero.HeroPower != power) return;
						if (TombsPick(g, TombsMinions(c.Opponent)) is Minion victim) Destroy(victim, s);
					})
				}
			}));

			// ================================================================ Xatma, Plague Lord of Death (chapter 3)
			// [ULDA_BOSS_37p1] Foreboding Fate (0) — Trigger a friendly minion's Deathrattle.
			cards.Add("ULDA_BOSS_37p1", new CardDef(new Dictionary<PlayReq, int>
			{
				{ PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_TARGET_WITH_DEATHRATTLE, 0 }
			}, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (t is Minion m) TriggerDeathrattleOf(g, c, m);
				})
			}));
			// [ULDA_BOSS_37p2] Death's Embrace — Passive. The first minion for each player that dies in a turn has Reborn. (Given as
			// it dies, so it comes back; a minion that already came back once comes back again.)
			cards.Add("ULDA_BOSS_37p2", new CardDef(new Power
			{
				Trigger = new Trigger(TriggerType.DEATH)
				{
					TriggerSource = TriggerSource.ALL_MINIONS,
					FastExecution = true, // (before the dying minion is checked for Reborn)
					Condition = new SelfCondition(p => p is Minion m && m.Controller.NumFriendlyMinionsThatDiedThisTurn == 0),
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (s is HeroPower power && c.Hero.HeroPower == power && t is Minion dying) U1Common.GiveReborn(dying);
					})
				}
			}));
			// [ULDA_BOSS_37p3] Death's Gaze (1) / [37px3] (0) — Deal 1 damage to all minions. If any die, add an Untimely Demise to your hand.
			foreach (string id in new[] { "ULDA_BOSS_37p3", "ULDA_BOSS_37px3" })
				cards.Add(id, new CardDef(new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						var all = TombsAllMinions(c);
						foreach (Minion m in all) Generic.DamageCharFunc((IPlayable)s, m, 1, false);
						if (all.Any(m => m.IsDead || m.ToBeDestroyed || m.Health <= 0)) TombsAddToHand(c, Cards.FromId("ULDA_BOSS_37t"), s);
					})
				}));
			// [ULDA_BOSS_37t] Untimely Demise (3) — Deal $3 damage to all enemies.
			cards.Add("ULDA_BOSS_37t", new CardDef(new Power { PowerTask = new DamageTask(3, EntityType.ENEMIES, true) }));

			// ================================================================ Icarax, Plague Lord of Wrath (chapter 4)
			// [ULDA_BOSS_40p1] Commanding Scream (1) — Your minions can't be reduced below 1 Health this turn. (The minions it has
			// then; ULDA_BOSS_40p1e1, Commanding Shout's rule.)
			cards.Add("ULDA_BOSS_40p1", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => GiveAll(g, s, TombsMinions(c), "ULDA_BOSS_40p1e1"))
			}));
			cards.Add("ULDA_BOSS_40p1e1", new CardDef(new Power
			{
				Enchant = new Enchant(GameTag.HEALTH_MINIMUM, EffectOperator.SET, 1) { IsOneTurnEffect = true },
				Trigger = new Trigger(TriggerType.PREDAMAGE)
				{
					TriggerSource = TriggerSource.ENCHANTMENT_TARGET,
					FastExecution = true,
					SingleTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (s is Enchantment e && e.Target is Minion m && g.CurrentEventData != null && g.CurrentEventData.EventNumber >= m.Health)
							g.CurrentEventData.EventNumber = Math.Max(0, m.Health - 1);
					})
				}
			}));
			// [ULDA_BOSS_40p2] Wrath Smash (2) / [40px2] (0) — Destroy a damaged minion. Costs (1) more for each damaged minion.
			foreach (string id in new[] { "ULDA_BOSS_40p2", "ULDA_BOSS_40px2" })
				cards.Add(id, new CardDef(TombsDamagedMinion, new Power
				{
					PowerTask = new CustomTask((g, c, s, t, stack) =>
					{
						if (t is Minion m && m.Zone?.Type == Zone.PLAY) Destroy(m, s);
					}),
					Aura = new AdaptiveEffect(GameTag.COST, EffectOperator.ADD, p => TombsAllMinions(p.Controller).Count(m => m.Damage > 0))
				}));
			// [ULDA_BOSS_40p3] Hand of Defiance (0) — Swap the Attack and Health of a minion. (ULDA_BOSS_40p3e records the swap.)
			cards.Add("ULDA_BOSS_40p3", new CardDef(TargetMinion, new Power { PowerTask = new SwapAttackHealthTask(EntityType.TARGET, "ULDA_BOSS_40p3e") }));
			cards.Add("ULDA_BOSS_40p3e", new CardDef(new Power()));
		}
	}
}
