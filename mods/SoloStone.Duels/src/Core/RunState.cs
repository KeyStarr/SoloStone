using System;
using System.Collections.Generic;

namespace SoloStoneMods.Duels.Core
{
    public static class RunPhase
    {
        public const string HeroSelect = "HeroSelect";
        public const string PowerSelect = "PowerSelect";
        public const string TreasureSelect = "TreasureSelect";
        public const string DeckBuild = "DeckBuild";
        public const string Ready = "Ready";           // between matches, nothing to choose
        public const string InMatch = "InMatch";
        public const string Reward = "Reward";         // PendingOffers not empty
        public const string Complete = "Complete";     // 12 wins or 3 losses
        public const string Abandoned = "Abandoned";   // retired by the player
    }

    /// <summary>Why a finished run ended (RunState.EndKind). Recorded once, when the run ends.</summary>
    public static class RunEndKind
    {
        public const string MaxWins = "MaxWins";       // reached the maximum wins (12)
        public const string MaxLosses = "MaxLosses";   // lost the last life (3 losses)
        public const string Retired = "Retired";       // the player retired the run
    }

    public sealed class Bucket
    {
        public string Theme;        // e.g. RACE:BEAST
        public string Title;        // shown to the player
        public string LabelCardId;  // the client's own bucket-name card (PVPDR_Duels_Buckets_*): the loot screen shows its name
        public List<string> Cards = new List<string>();
        /// <summary>Hybrid Buckets 1.0: reward category (Archetype, Expansion, Support, Core, LegendaryBoom, Wildcard, HeroSynergy,
        /// Custom), archetype/need id, template id and a developer explanation (scores). Null in pre-1.0 offers.</summary>
        public string Category, Archetype, Template, Explain;
        /// <summary>0.25: strategic role on the screen and the archetype tags of its cards (reward history). Category "Fabled" =
        /// the once-per-run Fabled bucket (Cards = the Fabled card and its companions); "Empty" = a bucket with no cards.</summary>
        public string Role;
        public List<string> PrimaryTags = new List<string>(), SecondaryTags = new List<string>();
        /// <summary>0.31: deck conditions (DeckConditions ids) this bucket would break; such a bucket is only a last resort and comes last.</summary>
        public List<string> Breaks = new List<string>();
    }

    /// <summary>0.25: one bucket shown on a reward screen (reward history; repetition control reads it).</summary>
    public sealed class BucketOfferRecord
    {
        public int Round;
        public int Slot;
        public string Template, Category, Archetype, Title, Label, Role;
        /// <summary>The bucket's direction (its archetype or need id, else its category).</summary>
        public string Direction;
        public List<string> Cards = new List<string>();
        public List<string> PrimaryTags = new List<string>();      // archetypes most of its cards enable / pay off
        public List<string> SecondaryTags = new List<string>();    // other archetypes its cards touch
        public bool Selected;
        /// <summary>The exact composition, order-independent ("" for an empty bucket).</summary>
        public string Composition { get { var c = new List<string>(Cards); c.Sort(StringComparer.Ordinal); return string.Join("|", c.ToArray()); } }
    }

    /// <summary>One reward choice shown after a match: either three treasures or three card buckets.</summary>
    public sealed class RewardOffer
    {
        public string Kind;                               // "Passive", "Active" or "Bucket"
        public string Pool = "";                          // treasure pool name when Kind is a treasure
        public int Round;                                 // reward after this round
        public long Seed;                                 // derived seed used to build it (debugging)
        public List<string> Treasures = new List<string>();
        public List<Bucket> Buckets = new List<Bucket>();
        /// <summary>0.20: why the offer has fewer choices or came partly from another pool (null when complete).</summary>
        public string Note;
        /// <summary>0.29 treasure reroll (saved with the run, so a restart never restores a spent reroll or the old choices):
        /// rerolls spent on this offer, the limit when it was first rerolled, and the treasures it showed before the first reroll.</summary>
        public int RerollsUsed;
        public int RerollLimit;
        public List<string> OriginalTreasures;
        /// <summary>0.29.1 bucket reroll: the buckets the offer showed before its first reroll (RerollsUsed/RerollLimit count
        /// the rerolls of THIS offer, so treasure and bucket screens never share a reroll).</summary>
        public List<Bucket> OriginalBuckets;
    }

    /// <summary>0.35.1: a treasure screen as it was shown (first offer or a reroll), for the recency rules of the next offers.</summary>
    public sealed class TreasureOfferRecord
    {
        public int Round;
        public string Kind, Pool;
        public bool Reroll;
        public List<string> Ids = new List<string>();
    }

    public sealed class RewardRecord
    {
        public int Round;
        public string Kind;
        public long Seed;
        public string Chosen;             // treasure id or bucket theme
        public List<string> CardsAdded = new List<string>();
        public string Utc;
    }

    public sealed class MatchRecord
    {
        public int Number;
        public string OpponentHero;
        public string OpponentClass;
        public string Result;             // WON / LOST / TIED / CONCEDED (loss) / INTERRUPTED (no result, replayed)
        public string Reason = "";        // for INTERRUPTED: crash, plugin exception, left match, ...
        public string Utc;
        /// <summary>0.25 virtual opponents: who it was (matchmaking diversity reads these; empty on older records).</summary>
        public string OpponentPlayer, OpponentArchetype, OpponentStyle;
    }

    public sealed class OpponentSetup
    {
        public string HeroCardId;        // Duels hero (PVPDR_Hero_*) or a class base hero
        public string HeroPowerId;       // null: the hero's own power
        public string SignatureTreasure; // null when the hero is not a Duels hero
        public string Class;
        public string Name;
        public int Health;
        public int Difficulty;           // 0.. grows with player wins
        public List<string> Deck = new List<string>();
        /// <summary>The opponent's Passive Treasures (its simulated run took them on the same schedule as the player);
        /// revealed and applied at the start of the match like the player's. Empty before the first treasure round.</summary>
        public List<string> Passives = new List<string>();
        /// <summary>The opponent's Active Treasures (already included in Deck).</summary>
        public List<string> ActiveTreasures = new List<string>();
        /// <summary>0.25 virtual opponents (null/empty for the legacy generator and older saves). Name is the virtual
        /// player's handle; Difficulty is the simulated run's wins; SimWins + SimLosses its completed matches ("Improves during run" level).</summary>
        public string VirtualPlayerId, HeroName, ArchetypeId, ArchetypeName, ArchetypeCategory, Style, Playstyle, DifficultyMode, AiSkillTier;
        public int SimWins, SimLosses, SkillRating;
        public double Power, PowerConfidence, RiskTolerance, Aggression, ComboPreference, ResourceConservation;
        public string PowerExplain, MatchExplain, WinCondition;
        /// <summary>0.25: Style is the PRIMARY archetype's style (the AI's strategic plan); SecondaryPackage is a bucket direction the
        /// simulated run picked up (shapes card values through the derived plan's roles; never replaces Style).</summary>
        public string SecondaryPackage;
        /// <summary>0.35: a hero-bound archetype's data for the match: Reno's Imbue branch ("wisp"/"bronze"; null = from the deck), the
        /// AI's extra mulligan keeps and its policy text.</summary>
        public string ImbuePreference, AiPolicy;
        public List<string> Mulligan = new List<string>();
        /// <summary>0.30: Build Synergy Inspector text (Debug Mode), compatibility level/score and main package of the build.</summary>
        public string BuildSynergy, Compatibility, MainPackage;
        public double CompatibilityScore;
        public List<string> RewardLog = new List<string>();
        public List<string> StartingDeck = new List<string>();
    }

    /// <summary>Everything the match bridge needs to set up one Duels game.</summary>
    public sealed class MatchSetup
    {
        public string RunId;
        public int MatchNumber;
        public long Seed;
        public string PlayerHeroCardId;
        public string PlayerHeroPowerId;
        public int PlayerHealth;
        public List<string> PlayerDeck = new List<string>();      // starting cards + rewards + signature + active treasures
        public List<string> PlayerPassives = new List<string>();
        public int PlayerWins;            // the run's wins when the match starts (Loyal Sidekick)
        public int PlayerMatches;         // 0.34.0: the run's completed matches (wins + losses) when the match starts: "(Improves during run)" level
        public OpponentSetup Opponent;
    }

    /// <summary>The persisted run (JSON, BepInEx\SoloStone.Duels\runs\current-run.json).</summary>
    public sealed class RunState
    {
        public int SchemaVersion = 1;
        public string RunId;
        public long Seed;
        public string FormatVersion;
        public string RulesVersion;
        public string CreatedUtc;
        public string UpdatedUtc;
        public string Phase = RunPhase.HeroSelect;

        public List<string> HeroOffer = new List<string>();
        public List<string> PowerOffer = new List<string>();
        public List<string> TreasureOffer = new List<string>();

        public string HeroCardId;
        public string HeroName;
        public List<string> HeroClasses = new List<string>();
        public string HeroPowerId;
        public string SignatureTreasureId;

        public List<string> StartingDeck = new List<string>();
        /// <summary>Chosen cosmetic versions, in StartingDeck order. Null for older runs and automatic deck builders.</summary>
        public List<int> StartingDeckPremiums;
        /// <summary>0.16: the deck's Death Knight runes ("BBU"; "" for none / other classes), kept in step with Deck.</summary>
        public string DeckRunes = "";
        public List<string> Deck = new List<string>();             // starting deck + bucket cards (no treasures)
        public List<string> PassiveTreasures = new List<string>();
        public List<string> ActiveTreasures = new List<string>();

        public int Wins;
        public int Losses;
        public int MaxHealth;
        public int MatchNumber;                                     // matches started so far
        public List<RewardOffer> PendingOffers = new List<RewardOffer>();
        /// <summary>0.31.1: the round whose bucket offer is built once the pending treasure is chosen (0 = none), so that the buckets
        /// follow the deck the run really has. The seed is the round's own reward seed, so the offer is still deterministic.</summary>
        public int BucketDue;
        public List<RewardRecord> RewardHistory = new List<RewardRecord>();
        public List<MatchRecord> Matches = new List<MatchRecord>();
        public List<string> RecentThemes = new List<string>();
        /// <summary>Hybrid Buckets 1.0: "Category:archetype" of every bucket offered so far (diminishing returns, variety).</summary>
        public List<string> BucketHistory = new List<string>();
        /// <summary>0.35.1: every treasure screen of this run (empty in older saves: they simply start without history).</summary>
        public List<TreasureOfferRecord> TreasureOffers = new List<TreasureOfferRecord>();
        /// <summary>Hybrid Buckets 1.0: how many Legendary Boom buckets this run has offered (config maxPerRun, default 1).</summary>
        public int LegendaryBoomOffers;
        /// <summary>0.25: every bucket offered in this run (cards, template, title, label, tags, role, whether it was taken).</summary>
        public List<BucketOfferRecord> BucketOffers = new List<BucketOfferRecord>();
        /// <summary>0.25: the Fabled bucket appears at most once per run; set when it is OFFERED (taken or not), saved with the run.</summary>
        public bool FabledBucketOffered;
        public int FabledBucketRound;
        /// <summary>0.25: empty buckets offered so far (eligible after round 6).</summary>
        public int EmptyBucketsOffered;

        /// <summary>0.25: records which bucket of a bucket offer was taken (reward history).</summary>
        public void MarkBucketChosen(RewardOffer offer, int index)
        {
            if (offer == null || offer.Kind != "Bucket") return;
            for (int i = BucketOffers.Count - 1; i >= 0; i--)
                if (BucketOffers[i].Round == offer.Round && BucketOffers[i].Slot == index) { BucketOffers[i].Selected = true; return; }
        }
        public OpponentSetup NextOpponent;
        public string EndReason;
        public string EndKind;                                      // RunEndKind; null while the run is going
        public string EndedUtc;
        /// <summary>Retired runs (0.6+): the verified player action that retired it (RetireOrigin). Empty on runs retired
        /// by 0.5 and earlier, where the plugin trusted any "retired" save of the client screen (see RetireGuard).</summary>
        public string RetiredBy;
        /// <summary>Set when a wrongly retired run was restored on the user's request (Recovery.RestoreRetiredRun).</summary>
        public string RecoveredUtc;
        public int Interruptions;                                   // matches that ended without a result and were replayed
        /// <summary>0.29: why this run grants no permanent rewards or progression (Debug Mode changed it, test run); null = legitimate.</summary>
        public string DebugTainted;
        public string InMatchSince;                                 // UTC when the current match started (InMatch only)

        public int RoundsPlayed { get { return Wins + Losses; } }
        public bool IsOver { get { return Phase == RunPhase.Complete || Phase == RunPhase.Abandoned; } }
        /// <summary>EndKind, also for runs archived before 0.5 (derived from the phase and the record).</summary>
        public string EndKindOrDerived(int maxWins)
        {
            if (!string.IsNullOrEmpty(EndKind)) return EndKind;
            if (Phase == RunPhase.Abandoned) return RunEndKind.Retired;
            if (Phase == RunPhase.Complete) return Wins >= maxWins ? RunEndKind.MaxWins : RunEndKind.MaxLosses;
            return null;
        }

        public static string Now() { return DateTime.UtcNow.ToString("o"); }
    }
}
