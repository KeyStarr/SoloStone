// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from OpenHS Server (Renovice), Server/src/HsServer.Rules/src/CardSets/HsServer/DalaranHeistCardsGenHs5.cs.
// The Dalaran Heist — chunk 5: Bob's Tavern, the "Friendly Encounter" between bosses 3-4 and 5-6 (Bartender Bob DALA_BOSS_99h, his rare
// stand-in Bartendotron DALA_BOSS_98h, the tavern spells DALA_901..914 and their run enchantments). The run deck itself (slots, the
// edits the game records, the save data) is the adventure service's: SabberStoneCore.Adventure.AdventureRunDeck.
//
// wiki The Dalaran Heist (https://hearthstone.wiki.gg/wiki/The_Dalaran_Heist): "4 minions from the player's deck will be placed on the
// board, and 4 random minions will be placed on Bob's side of the board"; "the player has 2 Gold to spend in the tavern". wiki Bartender
// Bob (https://hearthstone.wiki.gg/wiki/Bartender_Bob): Bartendotron "only offers Mech minions".
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Adventure;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using static SabberStoneCore.CardSets.Completion.PortKit;

namespace SabberStoneCore.CardSets.Completion
{
	internal static partial class DalaranHeistCards
	{
		internal static readonly Dictionary<PlayReq, int> TavernFriendlyMinion =
			new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 } };
		internal static readonly Dictionary<PlayReq, int> TavernEnemyMinion =
			new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } };

		/// <summary>The hand Bob deals (27 live games: always 5 different spells): slot 1 one of the "take the enemy minions" cards, slot 2
		/// one of the "remove" cards, slots 3-5 three different others. Weights unknown — even.</summary>
		private static readonly string[] TavernTakeSpells = { "DALA_901", "DALA_906" };
		private static readonly string[] TavernRemoveSpells = { "DALA_902", "DALA_909" };
		private static readonly string[] TavernOtherSpells =
			{ "DALA_903", "DALA_904", "DALA_905", "DALA_907", "DALA_908", "DALA_910", "DALA_911", "DALA_912", "DALA_913", "DALA_914" };

		/// <summary>Live MISSION_EVENT values (client DALA_Tavern): 101 = Bob's welcome (the hand is dealt), 102 = his goodbye.</summary>
		internal const int TavernWelcomeEvent = 101, TavernGoodbyeEvent = 102;

		/// <summary>Client tag 1254: who put a minion onto the tavern's board.</summary>
		internal const GameTag PLACED_BY = (GameTag)1254;

		private static bool IsTavernHost(Card hero) => hero != null && (hero.Id == "DALA_BOSS_99h" || hero.Id == "DALA_BOSS_98h");

		/// <summary>How many minions each side of a tavern shows: 4; 7 in an upgraded tavern (Tombs of Terror's VIP Membership — wiki
		/// Bazaar Bob: "the number of minions on both sides of the board is increased to 7").</summary>
		internal static int TavernMinionCount(Game g) => AdventureRunDeck.TavernUpgraded(g) ? 7 : V("DALA_BOSS_99h", "minions", 4);

		/// <summary>A minion put on the tavern's board: who placed it, no Zzz.</summary>
		internal static void TavernSettle(Minion m, IEntity placedBy)
		{
			m[PLACED_BY] = placedBy.Id;
			m.IsExhausted = false;
		}

		/// <summary>Up to 4 random minions of <paramref name="player"/>'s deck onto the board (fewer when the deck has fewer), unable to
		/// attack: the tavern shows the run deck's minions so the spells can pick them.</summary>
		internal static void TavernShowDeckMinions(Game g, Controller player, IEntity source)
		{
			var pool = player.DeckZone.OfType<Minion>().ToList();
			int n = Math.Min(TavernMinionCount(g), pool.Count);
			for (int i = 0; i < n && !player.BoardZone.IsFull; i++)
			{
				Minion m = pool[g.Random.Next(pool.Count)];
				pool.Remove(m);
				Generic.RemoveFromZone.Invoke(player, m);
				Generic.SummonBlock.Invoke(g, m, -1, source);
				if (m.Zone?.Type != Zone.PLAY) continue;
				TavernSettle(m, source);
				m[GameTag.CANT_ATTACK] = 1;
			}
		}

		/// <summary>4 random minions for the tavern's host: any set and class, only Mechs for Bartendotron.</summary>
		internal static void TavernHostMinions(Game g, Controller host, IEntity source)
		{
			bool mechs = host.Hero.Card.Id == "DALA_BOSS_98h";
			int n = TavernMinionCount(g);
			for (int i = 0; i < n && !host.BoardZone.IsFull; i++)
			{
				Card card = RandomBoardMinion(g, x => !mechs || x.IsRace(Race.MECHANICAL));
				if (card == null) break;
				var m = (Minion)Entity.FromCard(host, card, new EntityData { [GameTag.CREATOR] = source.Id });
				Generic.SummonBlock.Invoke(g, m, -1, source);
				if (m.Zone?.Type == Zone.PLAY) TavernSettle(m, source);
			}
		}

		/// <summary>The 5 tavern spells (CREATOR = the host; COIN_MANA_GEM: their cost shows as gold).</summary>
		private static void TavernDealHand(Game g, Controller player, IPlayable host)
		{
			var others = TavernOtherSpells.ToList();
			var hand = new List<string>
			{
				TavernTakeSpells[g.Random.Next(TavernTakeSpells.Length)],
				TavernRemoveSpells[g.Random.Next(TavernRemoveSpells.Length)],
			};
			for (int i = 0; i < V("DALA_BOSS_99h", "other_spells", 3) && others.Count > 0; i++)
			{
				string id = others[g.Random.Next(others.Count)];
				others.Remove(id);
				hand.Add(id);
			}
			foreach (string id in hand)
				if (TryCard(id) is Card card && !player.HandZone.IsFull)
					Generic.AddHandPhase.Invoke(player, Entity.FromCard(player, card, new EntityData
					{
						[GameTag.CREATOR] = host.Id, [GameTag.COIN_MANA_GEM] = 1,
					}));
		}

		/// <summary>
		/// Bob's (and Bartendotron's) triggers. At the player's first turn start the tavern is set (the player's minions, the host's
		/// minions, 2 gold, the hand, MISSION_EVENT 101); the player draws no card that turn (HeistRules.TavernSkipsDraw). At the host's
		/// own turn start: MISSION_EVENT 102 and the host destroys itself — the player always wins.
		/// </summary>
		private static Trigger TavernHostTriggers() => new MultiTrigger(
			new Trigger(TriggerType.TURN_START)
			{
				EitherTurn = true,
				SingleTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(s is Hero host) || g.CurrentPlayer == c || host[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0) return;
					host[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1;
					Controller player = c.Opponent;
					TavernShowDeckMinions(g, player, host);
					TavernHostMinions(g, c, host);
					player.BaseMana = V("DALA_BOSS_99h", "gold", 2);
					player.UsedMana = 0;
					TavernDealHand(g, player, host);
					g[GameTag.MISSION_EVENT] = TavernWelcomeEvent;
				}),
			},
			new Trigger(TriggerType.TURN_START)
			{
				SingleTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (!(s is Hero host) || g.CurrentPlayer != c) return;
					g[GameTag.MISSION_EVENT] = TavernGoodbyeEvent;
					host.ToBeDestroyed = true;
					g.DeathProcessingAndAuraUpdate();
				}),
			});

		/// <summary>The friendly minion a spell targets (null otherwise).</summary>
		internal static Minion TavernTarget(Controller c, IPlayable t) => t is Minion m && m.Controller == c && m.Zone?.Type == Zone.PLAY ? m : null;

		/// <summary>A run enchantment given in this game (the buff shows) and recorded for the run.</summary>
		internal static void TavernRunBuff(Game g, Controller c, IEntity source, IPlayable card, string enchantment)
		{
			if (card == null) return;
			Give(g, source, card, enchantment);
			AdventureRunDeck.AddEnchantment(c, card, enchantment);
		}

		/// <summary>The cards of the run deck in this game: in the deck or on the board, with a slot.</summary>
		internal static List<IPlayable> TavernRunDeckCards(Controller c) =>
			c.DeckZone.Concat<IPlayable>(c.BoardZone.GetAll()).Where(p => AdventureRunDeck.Slot(p) > 0).ToList();

		/// <summary>"Add it to your Adventure Deck" for an enemy minion: the same entity changes side into the deck with the next slot.</summary>
		internal static bool TavernRecruit(Controller c, IEntity source, Minion m)
		{
			if (m == null || m.Zone?.Type != Zone.PLAY || m.Controller == c || c.DeckZone.IsFull) return false;
			m[PLACED_BY] = 0;
			if (!MoveToDeck(c, source, m)) return false;
			AdventureRunDeck.Add(c, m);
			return true;
		}

		/// <summary>"Remove it from your Adventure Deck" for a friendly minion: it leaves play for the set-aside zone (not a death) and its
		/// slot leaves the run deck.</summary>
		internal static bool TavernDismiss(Controller c, IEntity source, Minion m)
		{
			if (m == null || m.Zone?.Type != Zone.PLAY || m.Controller != c) return false;
			AdventureRunDeck.Remove(c, m);
			m[PLACED_BY] = 0;
			Generic.RemoveFromZone.Invoke(c, m);
			c.SetasideZone.Add(m);
			return true;
		}

		/// <summary>New copies of <paramref name="card"/> shuffled into the deck, each joining the run deck; copies of a run-deck card keep
		/// its run enchantments (in this game and for the run).</summary>
		internal static void TavernNewDeckCards(Game g, Controller c, IEntity source, Card card, int copies, IPlayable original = null)
		{
			for (int i = 0; i < copies && card != null && !c.DeckZone.IsFull; i++)
			{
				IPlayable copy = Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = source.Id });
				if (!Generic.ShuffleIntoDeck(c, source, copy)) continue;
				AdventureRunDeck.Add(c, copy);
				if (original == null) continue;
				foreach (string enchantment in AdventureRunDeck.EnchantmentsOf(c, original))
					TavernRunBuff(g, c, source, copy, enchantment);
			}
		}

		/// <summary>"Look at four spells from your Adventure Deck. Choose one …": up to four different spells of the run deck are offered;
		/// <paramref name="picked"/> gets the deck card of the chosen one. The same task opens the choice and continues after the pick.</summary>
		internal static ISimpleTask TavernDeckSpellChoice(string id, Action<Game, Controller, IEntity, IPlayable> picked)
		{
			ISimpleTask self = null;
			self = new CustomTask((g, c, s, t, stack) =>
			{
				Choice pending = c.Choice;
				if (t != null && pending != null && pending.Choices != null && pending.Choices.Contains(t.Id))
				{
					IPlayable deckCard = c.DeckZone.FirstOrDefault(p => p is Spell && AdventureRunDeck.Slot(p) > 0 && p.Card.IsSameCardAs(t.Card));
					if (deckCard != null) picked(g, c, s, deckCard);
					return;
				}
				Card[] spells = c.DeckZone.Where(p => p is Spell && AdventureRunDeck.Slot(p) > 0).Select(p => p.Card)
					.Distinct(Identity.CardIdentity.Comparer).ToArray();
				if (spells.Length == 0) return;
				Card[] offers = Pick(g, spells, V(id, "look", 4)).ToArray();
				Generic.CreateChoiceCards.Invoke(c, s, null, ChoiceType.GENERAL, ChoiceAction.STACK, offers, self);
			});
			return self;
		}

		private static void HeistTavern(IDictionary<string, CardDef> cards)
		{
			// ------------------------------------------------------------------------------------------------ the hosts

			// [DALA_BOSS_99h] Bartender Bob — the tavern's host. [DALA_BOSS_98h] Bartendotron — "only offers Mech minions".
			cards.Add("DALA_BOSS_99h", new CardDef(new Power { Trigger = TavernHostTriggers() }));
			cards.Add("DALA_BOSS_98h", new CardDef(new Power { Trigger = TavernHostTriggers() }));

			// ------------------------------------------------------------------------------------------------ the spells

			// [DALA_901] Recruit (1) — Choose an enemy minion. Add it to your Adventure Deck.
			cards.Add("DALA_901", new CardDef(TavernEnemyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TavernRecruit(c, s, t as Minion))
			}));

			// [DALA_902] Dismiss (0) — Choose a friendly minion. Remove it from your Adventure Deck.
			cards.Add("DALA_902", new CardDef(TavernFriendlyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TavernDismiss(c, s, TavernTarget(c, t)))
			}));

			// [DALA_903] Take a Chance (1) — Reduce the cost of a random card in your Adventure Deck to (0).
			cards.Add("DALA_903", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					List<IPlayable> run = TavernRunDeckCards(c);
					if (run.Count > 0) TavernRunBuff(g, c, s, run[g.Random.Next(run.Count)], "DALA_903e");
				})
			}));
			cards.Add("DALA_903e", new CardDef(new Power { Enchant = new Enchant(Effects.SetCost(V("DALA_903e", "cost", 0))) }));

			// [DALA_904] Good Food (1) — Increase your starting Health by 5.
			cards.Add("DALA_904", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => AdventureRunDeck.AddStartingHealth(c, V("DALA_904", "health", 5)))
			}));

			// [DALA_905] Right Hand Man (1) — Choose a friendly minion. It always starts in your hand. (its run enchantment DALA_905e; later
			// games put the card in the opening hand — the adventure's game setup reads it)
			cards.Add("DALA_905", new CardDef(TavernFriendlyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TavernRunBuff(g, c, s, TavernTarget(c, t), "DALA_905e"))
			}));
			cards.Add("DALA_905e", new CardDef(new Power()));

			// [DALA_906] Round of Drinks (1) — Add all enemy minions to your Adventure Deck. They gain +1/+1 for this run.
			cards.Add("DALA_906", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Minion m in c.Opponent.BoardZone.GetAll().ToList())
						if (TavernRecruit(c, s, m)) TavernRunBuff(g, c, s, m, "DALA_906e");
				})
			}));
			cards.Add("DALA_906e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(V("DALA_906e", "stats", 1))) }));

			// [DALA_907] Recruit a Veteran (1) — Discover a Legendary minion. Add it to your Adventure Deck. (any class)
			cards.Add("DALA_907", new CardDef(new Power
			{
				PowerTask = U1Common.DiscoverThen(c => GenerationPool(c.Game, c).Where(x => x.Type == CardType.MINION && x.Rarity == Rarity.LEGENDARY && !IsColossal(x)).ToArray(),
					ChoiceAction.STACK, (g, c, s, picked) =>
					{
						if (picked != null) TavernNewDeckCards(g, c, s, picked.Card, 1);
					})
			}));

			// [DALA_908] Tell a Story (1) — Give a friendly minion +2/+2 for this run.
			cards.Add("DALA_908", new CardDef(TavernFriendlyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TavernRunBuff(g, c, s, TavernTarget(c, t), "DALA_908e"))
			}));
			cards.Add("DALA_908e", new CardDef(new Power { Enchant = new Enchant(Effects.AttackHealth_N(V("DALA_908e", "stats", 2))) }));

			// [DALA_909] You're All Fired! (0) — Remove all friendly minions in play from your Adventure Deck.
			cards.Add("DALA_909", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Minion m in c.BoardZone.GetAll().ToList()) TavernDismiss(c, s, m);
				})
			}));

			// [DALA_910] The Gang's All Here! (1) — Choose a friendly minion. Add three new copies of it to your Adventure Deck.
			cards.Add("DALA_910", new CardDef(TavernFriendlyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					if (TavernTarget(c, t) is Minion m) TavernNewDeckCards(g, c, s, m.Card, V("DALA_910", "copies", 3), m);
				})
			}));

			// [DALA_911] Kindle (0) — Look at four spells from your Adventure Deck. Choose one to remove.
			cards.Add("DALA_911", new CardDef(new Power
			{
				PowerTask = TavernDeckSpellChoice("DALA_911", (g, c, s, card) =>
				{
					AdventureRunDeck.Remove(c, card);
					if (card.Zone?.Type == Zone.DECK) c.GraveyardZone.Add(c.DeckZone.Remove(card));
				})
			}));

			// [DALA_912] Brood (0) — Fill the tavern with new minions. (every minion goes back to its owner's deck, then 4 minions of the
			// player's deck and 4 new ones for the host)
			cards.Add("DALA_912", new CardDef(new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) =>
				{
					foreach (Minion m in c.BoardZone.GetAll().Concat(c.Opponent.BoardZone.GetAll()).ToList())
					{
						m[PLACED_BY] = 0;
						MoveToDeck(m.Controller, s, m);
					}
					TavernShowDeckMinions(g, c, s);
					TavernHostMinions(g, c.Opponent, s);
				})
			}));

			// [DALA_913] Tall Tales (1) — Choose a friendly minion. It gains +4/+4 but costs (2) more for this run.
			cards.Add("DALA_913", new CardDef(TavernFriendlyMinion, new Power
			{
				PowerTask = new CustomTask((g, c, s, t, stack) => TavernRunBuff(g, c, s, TavernTarget(c, t), "DALA_913e"))
			}));
			cards.Add("DALA_913e", new CardDef(new Power
			{
				Enchant = new Enchant(Effects.AttackHealth_N(V("DALA_913e", "stats", 4)).Append(Effects.AddCost(V("DALA_913e", "cost", 2))).ToArray())
			}));

			// [DALA_914] The Upper Hand (1) — Look at four spells from your deck. Reduce the cost of one by (3) for this run.
			cards.Add("DALA_914", new CardDef(new Power
			{
				PowerTask = TavernDeckSpellChoice("DALA_914", (g, c, s, card) => TavernRunBuff(g, c, s, card, "DALA_914e"))
			}));
			cards.Add("DALA_914e", new CardDef(new Power { Enchant = new Enchant(Effects.ReduceCost(V("DALA_914e", "discount", 3))) }));
		}
	}
}
