// SPDX-License-Identifier: AGPL-3.0-only
// The Dalaran Heist: the shared pieces its card scripts use. Adapted from OpenHS Server (Renovice): Actions/DalaranHeistGroup1-4.cs
// and the OpenHS Generic helpers those scripts call (ChangeOwner.cs, Secrets.cs, Destroy.cs, Generic.cs, Cataclysm.cs, Wonders.cs,
// Titans.cs). OpenHS's history-only pieces (artificial pauses, dummy-effect tiles, show-in-hand flashes, trigger tiles) are not
// ported: SoloStone builds the client history from the engine's own events.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;

namespace SabberStoneCore.CardSets.Client.Adventures.DalaranHeist
{
	internal static partial class HeistCardScripts
	{
		// ---------------------------------------------------------------- play requirements

		internal static readonly Dictionary<PlayReq, int> TargetFriendlyMinion =
			new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } };
		internal static readonly Dictionary<PlayReq, int> TargetFriendlyMinionToPlay = TargetFriendlyMinion;

		// ---------------------------------------------------------------- cards

		/// <summary>A "Legendary" card by its frame (ELITE) or rarity.</summary>
		internal static bool IsLegendary(Card card) => card != null && (card[GameTag.ELITE] > 0 || card.Rarity == Rarity.LEGENDARY);

		internal static bool HasClass(Card card, CardClass cls) => card.Class == cls;

		/// <summary>A Coin: a spell with COIN_CARD (The Coin and its prints).</summary>
		internal static bool IsCoin(IEntity p) => p is Spell && (p.Card.Id == "GAME_005" || p.Card[COIN_CARD] > 0);

		/// <summary>Client card tag 3329: the "Gain 1 Mana Crystal this turn only" coins that lack COIN_CARD (Counterfeit Coin
		/// CFM_630, Gallywix's Coin GVG_028t).</summary>
		/// <summary>Client card tag COIN_CARD (2088): The Coin and its prints.</summary>
		internal const GameTag COIN_CARD = (GameTag)2088;

		internal const GameTag COIN_LIKE = (GameTag)3329;

		/// <summary>"A Coin" for Street Smarts: a Coin, or a coin-like spell (Counterfeit Coin, Gallywix's Coin).</summary>
		internal static bool CountsAsCoin(IEntity p) => IsCoin(p) || p is Spell && (p.Card[COIN_LIKE] > 0 || p.Card.Id == "CFM_630" || p.Card.Id == "GVG_028t");

		/// <summary>A Gallywix effect sees every card but Gallywix's Coin ("Won't trigger Gallywix").</summary>
		internal static bool TriggersGallywix(IPlayable played) => played != null && played.Card.Id != "GVG_028t";

		internal static bool IsMinionCard(IPlayable p) => p is Minion;

		/// <summary>A Colossal minion (never a random pick for the battlefield).</summary>
		internal static bool IsColossal(Card card) => ColossalRules.AppendagesFor(card.Id) != null;

		/// <summary>The cards of the classes other than <paramref name="c"/>'s (and neutral) that can be generated.</summary>
		internal static IEnumerable<Card> OtherClassCards(Game g, Controller c) =>
			GenerationPool(g, c).Where(card => !HasClass(card, c.HeroClass) && card.Class != CardClass.NEUTRAL && card.Class != CardClass.INVALID);

		// ---------------------------------------------------------------- the opening hand

		/// <summary>The opening hand and the mulligan's replacements are being dealt: those cards aren't "drawn".</summary>
		internal static bool DuringOpeningHand(Game g) =>
			(Step)g[GameTag.STEP] is Step.BEGIN_DRAW or Step.BEGIN_MULLIGAN or Step.BEGIN_FIRST or Step.BEGIN_SHUFFLE or Step.INVALID;

		// ---------------------------------------------------------------- deaths

		/// <summary>The friendly minions that died this turn, in death order.</summary>
		internal static List<IPlayable> DiedThisTurn(Controller c)
		{
			var dead = DiedThisGame(c).Where(p => p is Minion).ToList();
			int n = Math.Min(dead.Count, c.NumFriendlyMinionsThatDiedThisTurn);
			return dead.Skip(dead.Count - n).ToList();
		}

		/// <summary>Destroys a card: a minion or weapon in play dies at the next death check; a card in hand is discarded; a deck
		/// card goes to the graveyard; a Secret is destroyed.</summary>
		internal static void Destroy(IPlayable card, IEntity source, bool many = false)
		{
			if (card == null || card.ToBeDestroyed) return;
			switch (card.Zone?.Type)
			{
				case Zone.HAND:
					Generic.DiscardBlock.Invoke(card.Controller, card);
					break;
				case Zone.DECK:
				case Zone.SECRET:
				case Zone.SETASIDE:
					card.Controller.GraveyardZone.Add(card.Zone.Remove(card));
					break;
				case Zone.GRAVEYARD:
				case Zone.REMOVEDFROMGAME:
					break;
				default:
					DeathContextRules.RecordDestroy(card, source);
					card.Destroy();
					break;
			}
		}

		// ---------------------------------------------------------------- zones

		/// <summary>A card leaves its owner's hand without being discarded (set aside).</summary>
		internal static void RemoveFromHand(Controller c, IPlayable card)
		{
			if (card?.Zone?.Type != Zone.HAND) return;
			c.SetasideZone.Add(c.HandZone.Remove(card));
		}

		/// <summary>Adds <paramref name="playable"/> to the hand at slot <paramref name="position"/> (-1: right-most).</summary>
		internal static bool AddHandPhaseAt(Controller c, IPlayable playable, int position)
		{
			if (!Generic.AddHandPhase.Invoke(c, playable)) return false;
			if (position >= 0 && position < c.HandZone.Count - 1 && playable.Zone == c.HandZone)
			{
				c.HandZone.Remove(playable);
				c.HandZone.Add(playable, position);
			}
			return true;
		}

		/// <summary>Returns a minion to <paramref name="c"/>'s hand; the card now in hand (a new one for a minion that already
		/// died), or null.</summary>
		internal static IPlayable ReturnToHand(Controller c, Minion minion)
		{
			if (minion == null) return null;
			if (minion.Zone?.Type == Zone.GRAVEYARD)
			{
				if (c.HandZone.IsFull) return null;
				IPlayable fresh = NewFromGraveyard(c, minion);
				return Generic.AddHandPhase.Invoke(c, fresh) ? fresh : null;
			}
			if (minion.Zone?.Type != Zone.PLAY) return null;
			return Generic.ReturnToHandBlock.Invoke(c, minion) && minion.Zone?.Type == Zone.HAND ? minion : null;
		}

		/// <summary>"Summon a minion from your opponent's deck": a random minion of the opponent's deck changes side and is summoned.</summary>
		internal static Minion SummonFromOpponentDeck(Controller c, IEntity source)
		{
			if (c.BoardZone.IsFull) return null;
			var minions = c.Opponent.DeckZone.OfType<Minion>().ToList();
			if (minions.Count == 0) return null;
			Minion m = minions[c.Game.Random.Next(minions.Count)];
			if (!Generic.RemoveFromZone.Invoke(c.Opponent, m)) return null;
			GiveTo(m, c);
			Generic.SummonBlock.Invoke(c.Game, m, -1, source);
			return m.Zone?.Type == Zone.PLAY ? m : null;
		}

		/// <summary>"… and put it on top" for a card already in its owner's deck: it moves to the deck's top, no shuffle.</summary>
		internal static bool MoveToTopOfDeck(IPlayable deckCard)
		{
			if (deckCard?.Zone?.Type != Zone.DECK) return false;
			Controller owner = deckCard.Controller;
			if (owner.DeckZone.TopCard == deckCard) return true;
			owner.DeckZone.Remove(deckCard);
			owner.DeckZone.Add(deckCard);
			return true;
		}

		/// <summary>"Reveal a &lt;X&gt; in your deck": a random matching deck card, which stays in the deck; null for none.</summary>
		internal static IPlayable RevealFromDeck(Controller c, IPlayable source, Func<IPlayable, bool> which)
		{
			var matching = c.DeckZone.Where(which).ToList();
			if (matching.Count == 0) return null;
			IPlayable selected = matching[c.Game.Random.Next(matching.Count)];
			Generic.RevealCardBlock(source, selected);
			return selected;
		}

		/// <summary>
		/// "Swap the left-most card in each player's hand with one in their deck" (Marei Loom's Next...): the left-most hand card
		/// goes into the deck, then another card of the deck is drawn. No card in hand, or none in the deck: nothing.
		/// </summary>
		internal static void SwapLeftmostWithDeck(Controller c, IEntity source)
		{
			if (c.HandZone.IsEmpty || c.DeckZone.IsEmpty) return;
			IPlayable left = c.HandZone[0];
			var others = c.DeckZone.ToList();
			IPlayable drawn = others[c.Game.Random.Next(others.Count)];
			c.Game.OnRandomHappened(true);
			GiveTo(left, c);
			left.Reset();
			Generic.ShuffleIntoDeck(c, source, left);
			if (drawn.Zone?.Type == Zone.DECK) Generic.Draw(c, drawn);
		}

		internal static void RotateMinions(Controller c, bool thisWay)
		{
			var mine = thisWay ? c.BoardZone.FirstInteractable : c.BoardZone.LastInteractable;
			var theirs = thisWay ? c.Opponent.BoardZone.LastInteractable : c.Opponent.BoardZone.FirstInteractable;
			var moves = new List<(Minion Minion, int Position)>();
			if (mine != null) moves.Add((mine, thisWay ? 0 : int.MaxValue));
			if (theirs != null) moves.Add((theirs, thisWay ? int.MaxValue : 0));
			SwitchSides(moves);
		}

		// ---------------------------------------------------------------- summoning

		/// <summary>An effect summons <paramref name="random"/> different random Animal Companions (Huffer, Leokk, Misha).</summary>
		internal static List<Minion> SummonCompanions(Controller c, IEntity source, int random = 1)
		{
			Game g = c.Game;
			var companions = new[] { "NEW1_034", "NEW1_033", "NEW1_032" }.Select(TryCard).Where(x => x != null).ToList();
			var summoned = new List<Minion>();
			foreach (Card card in companions.OrderBy(_ => g.Random.Next()).Take(random).ToList())
			{
				if (c.BoardZone.IsFull) break;
				var m = (Minion)Entity.FromCard(c, card);
				Generic.SummonBlock.Invoke(g, m, -1, source);
				if (m.Zone?.Type == Zone.PLAY) summoned.Add(m);
			}
			return summoned;
		}

		/// <summary>OpenHS groups several summons for its placement rule; SoloStone places each summon itself.</summary>


		/// <summary>
		/// Plays <paramref name="card"/> for <paramref name="c"/> by an effect: a minion is summoned (far right, no Battlecry), a spell
		/// is cast (random target), a weapon is equipped. With a full board a minion is lost.
		/// </summary>
		internal static void PlayByEffect(Game g, Controller c, IEntity source, Card card)
		{
			if (card == null) return;
			switch (card.Type)
			{
				case CardType.MINION:
					if (!c.BoardZone.IsFull) Generic.SummonBlock.Invoke(g, (Minion)Entity.FromCard(c, card), -1, null);
					break;
				case CardType.SPELL:
					CastCopy(g, c, source, card);
					break;
				case CardType.WEAPON:
					new WeaponTask(card.Id).Process(g, c, source, null);
					break;
			}
		}

		// ---------------------------------------------------------------- spells

		/// <summary>Casts a new copy of <paramref name="spell"/> for <paramref name="c"/> (targets chosen randomly).</summary>
		internal static void CastSpellCopy(Game g, Controller c, IEntity source, Card spell) => CastCopy(g, c, source, spell);

		// ---------------------------------------------------------------- Mana

		/// <summary>"Spend all your Mana": the Mana left is used and counts as spent. Returns how much.</summary>
		internal static int SpendAllMana(Controller c)
		{
			int left = Math.Max(0, c.RemainingMana);
			if (left == 0) return 0;
			c.UsedMana += left;
			c.TotalManaSpentThisGame += left;
			return left;
		}

		/// <summary>"They cost (0) this turn": a one-turn ADD of (0 - Cost).</summary>
		internal static void FreeThisTurn(Game g, IEntity source, IPlayable card, string enchantment)
		{
			if (card?.Zone?.Type == Zone.HAND)
				Generic.AddEnchantmentBlock(g, Cards.FromId(enchantment), (IPlayable)source, card, 0 - card.Cost, 0, 0);
		}

		// ---------------------------------------------------------------- healing and damage

		/// <summary>Heals several characters, each by its own amount.</summary>
		internal static void HealEach(Game g, IPlayable source, IList<ICharacter> targets, Action<ICharacter> heal)
		{
			if (targets == null) return;
			foreach (ICharacter t in targets) heal(t);
		}

		/// <summary>"Can't take more than <paramref name="cap"/> damage at a time" as a pre-damage trigger on <paramref name="source"/>.</summary>
		internal static Trigger PreDamageCapTrigger(TriggerSource source, int cap) => new Trigger(TriggerType.PREDAMAGE)
		{
			TriggerSource = source,
			FastExecution = true,
			Condition = new SelfCondition(p => p.Game.CurrentEventData?.EventNumber > cap),
			SingleTask = new CustomTask((g, c, s, t, stack) =>
			{
				if (g.CurrentEventData != null && g.CurrentEventData.EventNumber > cap) g.CurrentEventData.EventNumber = cap;
			})
		};

		/// <summary>A pre-damage trigger's task that prevents the damage.</summary>
		internal static readonly ISimpleTask PreventDamage = new CustomTask((g, c, s, t, stack) =>
		{
			if (g.CurrentEventData != null) g.CurrentEventData.EventNumber = 0;
		});

		/// <summary>"After a minion attacks you": the attack that just ended was a minion's attack on the hero of the attacker's
		/// opponent, and the attacker is still in play and alive.</summary>
		internal static bool AttackedEnemyHeroAndLives(IPlayable attacker) =>
			attacker is Minion m && m.Game.CurrentEventData?.EventTarget is Hero defender && defender.Controller != m.Controller &&
			m.Zone?.Type == Zone.PLAY && !m.ToBeDestroyed && !m.IsDead;

		/// <summary>"Enemies attacking this have a 50% chance to attack someone else": on the attack, maybe another character of
		/// the defender's side (not the attacker) becomes the defender.</summary>
		internal static void ForgetfulAttack(Game g, ICharacter attacker, int percent)
		{
			if (attacker == null || !(g.CurrentEventData?.EventTarget is ICharacter defender)) return;
			Controller side = defender.Controller;
			var others = new List<ICharacter>();
			if (side.Hero != defender && !side.Hero.ToBeDestroyed && !side.Hero.IsDead) others.Add(side.Hero);
			foreach (Minion m in side.BoardZone.Interactable)
				if (m != defender && m != attacker && !m.IsDead && !m.ToBeDestroyed) others.Add(m);
			if (others.Count == 0) return;
			bool wrong = g.Random.Next(100) < percent;
			g.OnRandomHappened(true);
			if (!wrong) return;
			ICharacter pick = others[g.Random.Next(others.Count)];
			g.ProposedDefender = pick.Id;
			g.CurrentEventData.EventTarget = pick;
			g.CurrentEventData.ForgetfulRedirected = true;
		}

		// ---------------------------------------------------------------- history-only pieces of OpenHS (no client history here)





		/// <summary>OpenHS shows a player enchantment's trigger through a "dummy effect" card; the effect itself is <paramref name="inside"/>.</summary>
		internal static void PlayDummyEffect(Controller c, IEntity creator, string dummyId, IEntity target, Action inside = null) => inside?.Invoke();
	}
}
