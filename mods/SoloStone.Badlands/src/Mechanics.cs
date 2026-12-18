using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStone.Badlands
{
    /// <summary>Private engine-side tags (never sent to the client; see Hooks.PrivateTag).</summary>
    internal static class Tags
    {
        internal const int First = 39400, Last = 39499;
        internal static readonly GameTag ExcavateCount = (GameTag)39400;
        internal static readonly GameTag DeepminerBrann = (GameTag)39401;
        internal static readonly GameTag PileOfBones = (GameTag)39402;     // pending resummons on the controller
        internal static readonly GameTag Bottled = (GameTag)39403;         // excess stored on a Bottle
        internal static readonly GameTag Bullets = (GameTag)39404;         // Gattlesnake loaded bullets
        internal static readonly GameTag StaffFrogs = (GameTag)39405;      // Staff of the Nine Frogs: frogs summoned
        internal static readonly GameTag Borrowed = (GameTag)39406;        // Shadestone Skulker: weapon entity id
        internal static readonly GameTag NextHoly = (GameTag)39407;        // Holy Cowboy discounts pending
        internal static readonly GameTag DryscaleCopies = (GameTag)39408;  // Dryscale Deputy pending spell copies
        internal static readonly GameTag BlindeyeMode = (GameTag)39409;    // Blindeye Sharpshooter: 0 = Naga, 1 = spell
        internal static readonly GameTag CastTurn = (GameTag)39410;        // "if you cast/play it this turn" marker turn
        internal static readonly GameTag LoadedNaga = (GameTag)39411;
        internal static readonly GameTag LoadedFel = (GameTag)39412;
        internal static readonly GameTag LoadedWeapon = (GameTag)39413;
        internal static readonly GameTag SandNextCard = (GameTag)39414;    // Pocket Sand: opponent's next card +1
        internal static readonly GameTag OxNextCard = (GameTag)39415;      // Harrowing Ox: next card this turn -7 (turn+1)
        internal static readonly GameTag FelFissureTurns = (GameTag)39416;
        internal static readonly GameTag RenoBullet = (GameTag)39417;
        internal static readonly GameTag AloneRanger = (GameTag)39418;     // turn+1 while board size is 1
        internal static readonly GameTag Repeat = (GameTag)39419;          // Flint Firearm / Stargazing chained marker
        internal static readonly GameTag Ogre = (GameTag)39420;            // attack already redirected
        internal static readonly GameTag Fractured = (GameTag)39421;       // Mes'Adune halves
        internal static readonly GameTag HeldSpells = (GameTag)39422;      // spells cast while holding (snapshot base)
        internal static readonly GameTag Tnt = (GameTag)39423;
        internal static readonly GameTag Hat = (GameTag)39424;
        internal static readonly GameTag DeputyTurns = (GameTag)39425;
        internal static readonly GameTag Chameleon = (GameTag)39426;       // 1-8: Chameleon variant to summon
        internal static readonly GameTag Saddled = (GameTag)39427;
        internal static readonly GameTag Prepared = (GameTag)39428;        // Unfortunate Fate deathrattle marker
        internal static readonly GameTag Revealed = (GameTag)39429;
        internal static readonly GameTag JailTurns = (GameTag)39430;
    }

    /// <summary>
    /// Quickdraw: "if you play this the turn it entered your hand". Entry is read from the engine's per-entity
    /// HandEnteredFact ledger, which records every entry path (draw, generation, return, copy, steal, discover).
    /// Only entries after the start of the current turn count, so a kept mulligan card is not Quickdraw.
    /// </summary>
    public static class Quickdraw
    {
        public static readonly GameTag Keyword = (GameTag)2905;

        public static bool EnteredThisTurn(IPlayable card)
        {
            if (card == null) return false;
            var game = card.Game;
            var query = game.HistoryFacts.Query;
            long start = -1;
            foreach (var turn in query.Events<TurnStartedFact>(query.ThisTurn)) if (turn.Sequence > start) start = turn.Sequence;
            if (start < 0) return false;
            foreach (var entry in query.HandEntries(query.ThisTurn))
                if (entry.EntityId == card.Id && entry.Sequence > start && entry.ControllerId == card.Controller.Id) return true;
            return false;
        }

        /// <summary>True while the card is in its owner's hand on the owner's turn and entered it this turn.</summary>
        public static bool Active(IPlayable card)
        {
            return card != null && card.Zone == card.Controller.HandZone && card.Game.CurrentPlayer == card.Controller
                && EnteredThisTurn(card);
        }

        /// <summary>Used inside a play/battlecry: the played entity entered its owner's hand this turn.</summary>
        public static bool Played(IPlayable card)
        {
            return card != null && card.Game.CurrentPlayer == card.Controller && EnteredThisTurn(card);
        }
    }

    /// <summary>Excavate: per-player treasure tiers Common -> Rare -> Epic -> class Legendary, then back to Common.</summary>
    public static class Excavate
    {
        public static readonly GameTag Keyword = (GameTag)3114;
        public static readonly GameTag TreasureTag = (GameTag)2823;
        public static readonly GameTag CurrentTier = (GameTag)3249;
        public static readonly GameTag MaxTier = (GameTag)3326;

        public static readonly string[] Common = { "WW_001t", "WW_001t2", "WW_001t3", "WW_001t4", "WW_001t18", "DEEP_999t1" };
        public static readonly string[] Rare = { "WW_001t5", "WW_001t7", "WW_001t8", "WW_001t9", "WW_001t16", "DEEP_999t2" };
        public static readonly string[] Epic = { "WW_001t11", "WW_001t12", "WW_001t13", "WW_001t14", "WW_001t17", "DEEP_999t3" };
        public static readonly Dictionary<CardClass, string> Legendary = new Dictionary<CardClass, string>
        {
            { CardClass.DEATHKNIGHT, "WW_001t26" }, { CardClass.MAGE, "WW_001t24" }, { CardClass.PALADIN, "DEEP_999t4" },
            { CardClass.ROGUE, "WW_001t23" }, { CardClass.SHAMAN, "DEEP_999t5" }, { CardClass.WARLOCK, "WW_001t25" },
            { CardClass.WARRIOR, "WW_001t27" },
        };

        public static int Count(Controller owner) { return owner[Tags.ExcavateCount]; }
        public static bool Twice(Controller owner) { return Count(owner) >= 2; }

        public static int Tiers(Controller owner) { return Legendary.ContainsKey(owner.HeroClass) ? 4 : 3; }

        /// <summary>0 Common, 1 Rare, 2 Epic, 3 Legendary: the tier the next Excavate gives.</summary>
        public static int NextTier(Controller owner) { return Count(owner) % Tiers(owner); }

        public static string[] TierCards(Controller owner, int tier)
        {
            if (tier == 0) return Common;
            if (tier == 1) return Rare;
            if (tier == 2) return Epic;
            string id;
            return Legendary.TryGetValue(owner.HeroClass, out id) ? new[] { id } : Common;
        }

        /// <summary>
        /// The client's one Excavate effect (WWFX_Excavate_SpawnToHand_Common_Super) holds the Common, Rare, Epic and Azerite
        /// animations; its state machine picks by the PLAYER's CURRENT_EXCAVATE_TIER (0-3). The engine writes no row for tags above
        /// 1000 outside its own list, so the client never had the value and always played Common.
        /// </summary>
        public static void Publish(Controller owner)
        {
            Send(owner, MaxTier, Tiers(owner) - 1);
            Send(owner, CurrentTier, NextTier(owner));
        }

        private static readonly GameTag Published = (GameTag)39431;

        private static void Send(Controller owner, GameTag tag, int value)
        {
            int bit = tag == MaxTier ? 1 : 2;
            if (owner[tag] == value && (owner[Published] & bit) != 0) return;
            owner[tag] = value;
            owner[Published] = owner[Published] | bit;
            if (owner.Game.History) owner.Game.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.TagChange(owner.Id, tag, value));
        }

        /// <summary>Excavates one treasure into the hand. The excavation counts even when the hand is full.</summary>
        public static IPlayable Dig(Controller owner, IPlayable source, Action<IPlayable> onTreasure = null)
        {
            var game = owner.Game;
            int tier = NextTier(owner);
            // The effect reads the tier when it plays: the value of this excavation must be there first.
            Publish(owner);
            var pool = TierCards(owner, tier);
            var card = Cards.FromId(pool[Engine.Next(game, pool.Length)]);
            IPlayable treasure = null;
            if (!owner.HandZone.IsFull)
            {
                // The client's Excavate presentation is a server sub-spell (Kobold Miner's CardDef names
                // WWFX_Excavate_SpawnToHand_Common_Super); the treasure is created inside it and targeted by it.
                treasure = Engine.Create(owner, card);
                if (source != null) treasure[GameTag.CREATOR] = source.Id;
                var created = treasure;
                Visuals.SubSpell(game, source ?? (IEntity)owner.Hero, Visuals.ExcavateTier[tier] ?? Visuals.ExcavateCommon, new IEntity[] { created },
                    () => SabberStoneCore.Actions.Generic.AddHandPhase(owner, created));
                if (treasure.Zone != owner.HandZone) treasure = null;
            }
            Diag.Log("Excavate P" + owner.PlayerId + " (" + owner.HeroClass + ") #" + (Count(owner) + 1) + ": tier " + tier + " -> " + card.Id
                + (treasure == null ? " (hand full, not added)" : " #" + treasure.Id + " in hand"));
            owner[Tags.ExcavateCount] = Count(owner) + 1;
            Publish(owner);
            if (treasure != null && onTreasure != null) onTreasure(treasure);
            AfterExcavate(owner, source);
            return treasure;
        }

        private static void AfterExcavate(Controller owner, IPlayable source)
        {
            // Pile of Bones (WW_324): each pending deathrattle resummons one Pile of Bones.
            int bones = owner[Tags.PileOfBones];
            if (bones > 0)
            {
                owner[Tags.PileOfBones] = 0;
                for (int i = 0; i < bones; i++) Engine.Summon(owner, "WW_324", source);
            }
            // Slagmaw the Slumbering: Excavate to awaken 2 turns sooner.
            foreach (var m in owner.BoardZone.ToArray())
                if (m.Card.Id == "WW_375" && m.IsDormant && DormantRules.TurnsRemaining(m) > 0)
                    DormantRules.Accelerate(m, 2);
            owner.Game.DeathProcessingAndAuraUpdate();
        }
    }

    /// <summary>"If your deck started with no duplicates": Controller.DeckCards is the retained original deck list.</summary>
    public static class Highlander
    {
        public static bool StartedWithoutDuplicates(Controller owner)
        {
            return owner.DeckCards.GroupBy(c => c.Name, StringComparer.Ordinal).All(g => g.Count() == 1);
        }

        public static bool CurrentDeckWithoutDuplicates(Controller owner)
        {
            return owner.DeckZone.GroupBy(c => c.Card.Name, StringComparer.Ordinal).All(g => g.Count() == 1);
        }

        public static string[] StartingDuplicates(Controller owner)
        {
            return owner.DeckCards.GroupBy(c => c.Name, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
        }
    }

    /// <summary>History counters read from the engine's HistoryFacts ledger.</summary>
    public static class History
    {
        private static Card Def(HistoryCardFact fact)
        {
            if (!fact.DefinitionKnown) return null;
            try { return Cards.FromAssetId(fact.DbfId); } catch { return null; }
        }

        private static IEnumerable<CardPlayedFact> Plays(Controller owner, HistoryWindow? window)
        {
            return owner.Game.HistoryFacts.Query.Plays(window).Where(f => f.ControllerId == owner.Id);
        }

        internal static HistoryWindow LastTurn(Controller owner)
        {
            var q = owner.Game.HistoryFacts.Query;
            return q.PreviousTurnOf(owner.Id);
        }

        public static bool PlayedLastTurn(Controller owner, Func<CardPlayedFact, bool> filter)
        {
            return Plays(owner, LastTurn(owner)).Any(filter);
        }

        private static bool Elemental(CardPlayedFact f)
        {
            if (f.Races.Contains(Race.ELEMENTAL) || f.Races.Contains(Race.ALL)) return true;
            var card = Def(f);
            return card != null && card.Type == CardType.MINION && (card.IsRace(Race.ELEMENTAL) || card.IsRace(Race.ALL));
        }

        public static bool PlayedElementalLastTurn(Controller owner)
        {
            return PlayedLastTurn(owner, Elemental);
        }

        public static bool CastSpellLastTurn(Controller owner)
        {
            var q = owner.Game.HistoryFacts.Query;
            return q.Casts(LastTurn(owner)).Any(f => f.ControllerId == owner.Id && f.Outcome != HistoryCastOutcome.Started)
                || Plays(owner, LastTurn(owner)).Any(f => f.CardType == CardType.SPELL);
        }

        /// <summary>Consecutive own turns with an Elemental played, counting this turn when one was already played.</summary>
        public static int ElementalStreak(Controller owner) { return ElementalStreak(owner, 0); }

        /// <summary>
        /// The one Elemental-streak tracker (Overflow Surger, Skarr, Azerite Giant, hand counters): consecutive own turns in
        /// which an Elemental was PLAYED (summons do not count; several in one turn count once). The current turn counts only
        /// once an Elemental other than <paramref name="excludeEntityId"/> was played in it, so the number shown in hand is the
        /// number the card uses when it is played now (its own play does not raise it).
        /// </summary>
        public static int ElementalStreak(Controller owner, int excludeEntityId)
        {
            var q = owner.Game.HistoryFacts.Query;
            var turns = q.Events<TurnStartedFact>().Where(f => f.ControllerId == owner.Id).Select(f => f.Turn).Distinct().OrderByDescending(t => t).ToArray();
            var played = new HashSet<int>(Plays(owner, null).Where(f => f.EntityId != excludeEntityId && Elemental(f)).Select(f => f.Turn));
            int streak = 0;
            int now = owner.Game.Turn;
            foreach (int turn in turns)
            {
                if (turn == now && owner.Game.CurrentPlayer == owner)
                {
                    if (played.Contains(turn)) streak++;
                    continue;
                }
                if (!played.Contains(turn)) break;
                streak++;
            }
            return streak;
        }

        public static CardPlayedFact[] OpponentLastTurn(Controller owner)
        {
            var opponent = owner.Opponent;
            return Plays(opponent, LastTurn(opponent)).ToArray();
        }

        public static Card[] OpponentPlayedLastTurnCards(Controller owner)
        {
            return OpponentLastTurn(owner).Select(f => Def(f)).Where(c => c != null).ToArray();
        }

        public static int OneCostPlayed(Controller owner) { return Plays(owner, null).Count(f => f.PaidCost == 1); }

        public static int MinionsDied(Game game) { return game.HistoryFacts.Query.Deaths().Count(); }

        public static int DragonsSummoned(Controller owner)
        {
            return owner.Game.HistoryFacts.Query.Summons().Count(f => f.ControllerId == owner.Id && (f.Races.Contains(Race.DRAGON) || f.Races.Contains(Race.ALL)));
        }

        /// <summary>Sequence of the card's most recent entry into its owner's hand (0 if none).</summary>
        public static long EnteredHand(IPlayable card)
        {
            long last = 0;
            foreach (var e in card.Game.HistoryFacts.Query.HandEntries())
                if (e.EntityId == card.Id && e.Sequence > last) last = e.Sequence;
            return last;
        }

        public static int SpellsCastSince(Controller owner, long sequence)
        {
            return owner.Game.HistoryFacts.Query.Casts().Count(f => f.ControllerId == owner.Id && f.Sequence > sequence
                && f.Outcome != HistoryCastOutcome.Started && f.CasterKind == HistoryCastKind.Player);
        }

        public static int PlayedSince(Controller owner, long sequence, Func<CardPlayedFact, bool> filter)
        {
            return Plays(owner, null).Count(f => f.Sequence > sequence && filter(f));
        }

        public static Card[] PlayedCardsSince(Controller owner, long sequence)
        {
            return Plays(owner, null).Where(f => f.Sequence > sequence).Select(f => Def(f)).Where(c => c != null).ToArray();
        }

        public static bool PlayedThisTurn(Controller owner, Func<CardPlayedFact, bool> filter)
        {
            var q = owner.Game.HistoryFacts.Query;
            return Plays(owner, q.ThisTurn).Any(filter);
        }

        public static bool PlayedEntityThisTurn(IPlayable card)
        {
            var q = card.Game.HistoryFacts.Query;
            return q.Plays(q.ThisTurn).Any(f => f.EntityId == card.Id);
        }

        public static Card[] DeadFriendly(Controller owner, Func<Card, bool> filter)
        {
            return owner.Game.HistoryFacts.Query.Deaths().Where(f => f.ControllerId == owner.Id).Select(f => Def(f))
                .Where(c => c != null && filter(c)).ToArray();
        }
    }
}
