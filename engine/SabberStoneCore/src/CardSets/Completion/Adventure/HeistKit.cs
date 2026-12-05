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

using static SabberStoneCore.CardSets.Completion.PortKit;

namespace SabberStoneCore.CardSets.Completion
{
	internal static partial class DalaranHeistCards
	{
		// ---------------------------------------------------------------- play requirements

		internal static readonly Dictionary<PlayReq, int> TargetFriendlyMinion =
			new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_FRIENDLY_TARGET, 0 }, { PlayReq.REQ_MINION_TARGET, 0 } };
		internal static readonly Dictionary<PlayReq, int> TargetFriendlyMinionToPlay = TargetFriendlyMinion;

		// ---------------------------------------------------------------- cards

		/// <summary>The card with this id, or null when the card file has none.</summary>
		internal static Card TryCard(string id)
		{
			if (string.IsNullOrEmpty(id)) return null;
			try { return Cards.FromId(id); } catch (Exception) { return null; }
		}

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

		/// <summary>A random collectible minion for the battlefield matching <paramref name="where"/> (any Cost), or null.</summary>
		internal static Card RandomBoardMinion(Game g, Func<Card, bool> where) =>
			RandomCard(g, card => card.Type == CardType.MINION && where(card));

		/// <summary>A random collectible minion of exactly this Cost for the battlefield, or null.</summary>
		internal static Card RandomMinionOfCost(Game g, int cost) => PortKit.RandomBoardMinion(g, cost, _ => true);

		/// <summary>The cards of the classes other than <paramref name="c"/>'s (and neutral) that can be generated.</summary>
		internal static IEnumerable<Card> OtherClassCards(Game g, Controller c) =>
			GenerationPool(g, c).Where(card => !HasClass(card, c.HeroClass) && card.Class != CardClass.NEUTRAL && card.Class != CardClass.INVALID);

		/// <summary>The cards of the match's format that can be generated for <paramref name="c"/>.</summary>
		internal static IEnumerable<Card> GenerationPool(Game g, Controller c) => MatchRandomPool.For(g, PoolDestination.Hand).All;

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

		/// <summary>A card an effect generates from a dead one is a new entity (CREATOR = the dead one).</summary>
		internal static IPlayable NewFromGraveyard(Controller c, IPlayable dead)
		{
			IPlayable fresh = Entity.FromCard(c, dead.Card);
			fresh[GameTag.CREATOR] = dead.Id;
			return fresh;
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

		/// <summary><paramref name="card"/> (out of its zone) changes owner to <paramref name="to"/>; the caller puts it somewhere.</summary>
		internal static IPlayable GiveTo(IPlayable card, Controller to, Zone into = Zone.INVALID)
		{
			card.Zone?.Remove(card);
			if (card.Controller != to)
			{
				card.Controller = to;
				card[GameTag.CONTROLLER] = to.PlayerId;
			}
			return card;
		}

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

		/// <summary>Summons a minion of the hand (the same entity: no Battlecry).</summary>
		internal static bool SummonFromHand(Controller c, Minion minion, IEntity source)
		{
			if (minion?.Zone?.Type != Zone.HAND || c.BoardZone.IsFull) return false;
			c.HandZone.Remove(minion);
			Generic.SummonBlock.Invoke(c.Game, minion, -1, source);
			return true;
		}

		/// <summary>Summons a random minion of the deck matching <paramref name="where"/> (it leaves the deck); the minion, or null.</summary>
		internal static Minion SummonFromDeck(Game g, Controller c, IEntity source, Func<IPlayable, bool> where)
		{
			if (c.BoardZone.IsFull) return null;
			var pool = c.DeckZone.Where(p => p is Minion && where(p)).ToList();
			if (pool.Count == 0) return null;
			var m = (Minion)pool[g.Random.Next(pool.Count)];
			Generic.RemoveFromZone.Invoke(c, m);
			Generic.SummonBlock.Invoke(g, m, -1, source);
			return m.Zone?.Type == Zone.PLAY ? m : null;
		}

		/// <summary>"Summon a minion from your opponent's deck": a random minion of the opponent's deck changes side and is summoned.</summary>
		internal static Minion SummonFromOpponentDeck(Controller c, IEntity source)
		{
			if (c.BoardZone.IsFull) return null;
			var minions = c.Opponent.DeckZone.OfType<Minion>().ToList();
			if (minions.Count == 0) return null;
			Minion m = minions[c.Game.Random.Next(minions.Count)];
			if (!Generic.RemoveFromZone.Invoke(c.Opponent, m)) return null;
			GiveTo(m, c, Zone.PLAY);
			Generic.SummonBlock.Invoke(c.Game, m, -1, source);
			return m.Zone?.Type == Zone.PLAY ? m : null;
		}

		/// <summary>Shuffles a card into <paramref name="c"/>'s deck from wherever it is (enchantments and damage reset; a full deck:
		/// a minion in play dies, anything else goes to the graveyard).</summary>
		internal static bool MoveToDeck(Controller c, IEntity source, IPlayable p)
		{
			if (p.Zone?.Type == Zone.DECK) return false;
			if (p.Zone?.Type == Zone.GRAVEYARD)
			{
				if (!c.DeckZone.IsFull) Generic.ShuffleIntoDeck(c, source, NewFromGraveyard(c, p));
				return false;
			}
			if (c.DeckZone.IsFull)
			{
				if (p is Minion m && p.Zone?.Type == Zone.PLAY) m.Destroy();
				else if (p.Zone != null) p.Controller.GraveyardZone.Add(p.Zone.Remove(p));
				return false;
			}
			if (p is Minion && p.Zone?.Type == Zone.PLAY)
			{
				Generic.RemoveFromZone.Invoke(p.Controller, p);
				p.Reset();
			}
			else p.Zone?.Remove(p);
			GiveTo(p, c);
			return Generic.ShuffleIntoDeck(c, source, p);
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
			return matching.Count > 0 ? matching[c.Game.Random.Next(matching.Count)] : null;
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

		/// <summary>Silas Darkmoon's rotation: the outermost minion of each side switches sides (Dormant minions stay out of it).</summary>
		internal static void RotateMinions(Controller c, bool thisWay)
		{
			var mine = c.BoardZone.Where(m => m[GameTag.DORMANT] == 0).ToList();
			var theirs = c.Opponent.BoardZone.Where(m => m[GameTag.DORMANT] == 0).ToList();
			var moves = new List<(Minion Minion, int Position)>();
			if (thisWay)
			{
				if (mine.Count > 0) moves.Add((mine[0], 0));
				if (theirs.Count > 0) moves.Add((theirs[theirs.Count - 1], int.MaxValue));
			}
			else
			{
				if (mine.Count > 0) moves.Add((mine[mine.Count - 1], int.MaxValue));
				if (theirs.Count > 0) moves.Add((theirs[0], 0));
			}
			SwitchSides(moves);
		}

		internal static void SwitchSides(List<(Minion Minion, int Position)> moves)
		{
			var transfers = moves.Select(move => (move.Minion, move.Position, Destination: move.Minion.Controller.Opponent)).ToArray();
			foreach (var move in transfers) move.Minion.Controller.BoardZone.Remove(move.Minion);
			foreach (var move in transfers)
			{
				var minion = move.Minion;
				var owner = move.Destination;
				minion.Controller = owner;
				minion[GameTag.CONTROLLER] = owner.PlayerId;
				if (owner.BoardZone.IsFull)
				{
					owner.GraveyardZone.Add(minion);
					continue;
				}
				owner.BoardZone.Add(minion, Math.Min(move.Position, owner.BoardZone.SlotCount), applyEntrySetters: false, preserveAge: true);
				minion.IsExhausted = !minion.HasCharge && !minion.IsRush;
				minion.AttackableByRush = minion.IsRush && !minion.HasCharge;
			}
			transfers.FirstOrDefault().Destination?.Game.AuraUpdate();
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
		internal static void BeginSummonGroup(Game g, IEntity summoner, int total) { }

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

		/// <summary>Can this player put <paramref name="secret"/> into play? Not with the Secret zone full or a copy of it already up.</summary>
		internal static bool CanHoldSecret(Controller c, Card secret) =>
			!c.SecretZone.IsFull && !(secret.IsSecret && c.SecretZone.Any(p => p.Card.IsSameCardAs(secret))) && !(secret.IsQuest && c.SecretZone.Quest != null);

		/// <summary>A Secret put straight into play (not a cast); false when it can't be held.</summary>
		internal static bool PutSecretIntoPlay(Controller c, Spell secret)
		{
			if (!CanHoldSecret(c, secret.Card)) return false;
			secret.Zone?.Remove(secret);
			secret.Power?.Trigger?.Activate(secret);
			c.SecretZone.Add(secret);
			if (c == c.Game.CurrentPlayer) secret.IsExhausted = true;
			return true;
		}

		/// <summary>Overload owed by a player ("Overload you for (N)"); returns what was owed.</summary>
		internal static int AddOverload(Controller c, int amount)
		{
			if (c == null || amount <= 0) return 0;
			c.OverloadOwed += amount;
			c.OverloadThisGame += amount;
			return amount;
		}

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
			foreach (Minion m in side.BoardZone)
				if (m != defender && m != attacker && !m.IsDead && !m.ToBeDestroyed && !m.Untouchable) others.Add(m);
			if (others.Count == 0) return;
			bool wrong = g.Random.Next(100) < percent;
			g.OnRandomHappened(true);
			if (!wrong) return;
			ICharacter pick = others[g.Random.Next(others.Count)];
			g.ProposedDefender = pick.Id;
			g.CurrentEventData.EventTarget = pick;
			g.CurrentEventData.ForgetfulRedirected = true;
		}

		// ---------------------------------------------------------------- brawls

		/// <summary>The minion left standing by a Brawl among <paramref name="all"/>: Dark Iron Bouncer (BRMA01_3, "Always wins
		/// Brawls") when one is there, else a random one; null for none.</summary>
		internal static Minion BrawlSurvivor(Game g, IList<Minion> all)
		{
			if (all == null || all.Count == 0) return null;
			var winners = all.Where(m => m.Card.Id == "BRMA01_3" && m[GameTag.SILENCED] == 0).ToList();
			IList<Minion> pool = winners.Count > 0 ? winners : all;
			if (pool.Count > 1) g.OnRandomHappened(true);
			return pool[g.Random.Next(pool.Count)];
		}

		// ---------------------------------------------------------------- history-only pieces of OpenHS (no client history here)

		internal static void ArtificialPause(Game g, IEntity source, int ms) { }
		internal static void SelfTriggerTile(IPlayable source, IEnumerable<int> targets) { }
		internal static void ShowCardInHand(IPlayable card) { }
		internal static void HideShownCard(IPlayable card) { }

		/// <summary>OpenHS shows a player enchantment's trigger through a "dummy effect" card; the effect itself is <paramref name="inside"/>.</summary>
		internal static void PlayDummyEffect(Controller c, IEntity creator, string dummyId, IEntity target, Action inside = null) => inside?.Invoke();
	}
}
