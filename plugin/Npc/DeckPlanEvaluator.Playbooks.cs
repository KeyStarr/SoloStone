using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

internal enum OpponentPosture
{
    Midrange = 0,
    Aggro = 1,
    Control = 2,
    Combo = 3
}

internal enum BeatdownRole
{
    Balanced = 0,
    Aggressor = 1,
    Defender = 2
}

// Tunable playbook evaluation weights (defaults match empirically verified constants).
// Offline tuner (--wild-tune) swaps Active only inside WildBench; production always uses Default.
internal sealed class PlaybookWeights
{
    internal static readonly PlaybookWeights Default = new PlaybookWeights();
    internal static PlaybookWeights Active = Default;

    internal double QuestUnplayedPenalty = 18.0;
    internal double DefenderHoldDampen = 0.2;
    internal double AggressorFaceBoost = 2.0;
    internal double ComboDisruptionBoost = 6.0;
    internal double KingsbaneAtkScale = 3.0;
    internal double KingsbaneBreakPenalty = 16.0;
    internal double ShudderHoldBonus = 16.0;
    internal double HolyWrathUnorderedHold = 24.0;
    internal double DirtyRatEarlyNoClearHold = 28.0;
    internal double ZolaNoTargetHold = 14.0;
    internal double RenoEarlyHold = 24.0;
    internal double RenoJacksonHold = 16.0;
    internal double BonewebBoardPenalty = 11.0;
    internal double SolidAlibiSaveBonus = 16.0;
    internal double TwoTurnComboLethalBonus = 12.0;
    internal double GlobalClamp = 60.0;

    internal PlaybookWeights Clone() => (PlaybookWeights)MemberwiseClone();
}

public sealed partial class DeckPlanEvaluator
{
    // archetype-playbooks (AiFixes): default ON; wired from profile.Fixes in TurnPlanner and GoldenPilot.
    internal bool ArchetypePlaybooks { get; set; } = true;
    // sota-playbook-v3 (AiFixes): Wild-scoped playbook evaluation upgrades.
    internal bool SotaPlaybookV3 { get; set; } = false;

    private static readonly ConcurrentDictionary<string, bool> weaponBuffCache =
        new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, bool> removalCardCache =
        new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);

    private static readonly HashSet<string> PublicAggroSignals = new HashSet<string>(StringComparer.Ordinal)
    {
        "CFM_637", "GVG_009", "CS2_146", "DRG_056", "VAC_512", "TOY_518", "SW_012",
        "SW_444", "SW_446", "DS1_233", "NX2_019", "VAC_419", "REV_290",
        "REV_917", "TSC_922", "AT_052", "OG_028", "REV_921", "WORK_011",
        "TSC_086", "SW_028", "VAC_933", "LOOT_014", "EX1_308", "KAR_089"
    };

    private static readonly HashSet<string> PublicControlSignals = new HashSet<string>(StringComparer.Ordinal)
    {
        "WW_0700", "LOE_011", "CORE_LOE_011", "ULD_003", "TTN_960", "TTN_429",
        "ICC_831", "ICC_830", "RLK_741", "RLK_012", "GVG_008", "LOOT_008",
        "TRL_258", "CORE_EX1_312", "REV_018", "YOG_516", "TTN_800", "TTN_858"
    };

    private static readonly HashSet<string> PublicComboSignals = new HashSet<string>(StringComparer.Ordinal)
    {
        "UNG_028", "UNG_028t", "SW_091", "SW_039", "SW_322", "EX1_295", "REV_504",
        "MAW_016", "SCH_428", "BT_255", "EX1_050", "GIL_820", "CFM_668",
        "LOOT_358", "EX1_608", "DAL_603", "EX1_365", "CFM_020"
    };

    private static bool IsWeaponBuffCard(string cardId)
    {
        if (string.IsNullOrEmpty(cardId)) return false;
        if (DeckPlaybook.KnownWeaponBuffs.Contains(cardId)) return true;
        return weaponBuffCache.GetOrAdd(cardId, id => {
            var c = Cards.FromId(id);
            if (c == null || string.IsNullOrEmpty(c.Text)) return false;
            string t = c.Text.Replace('_', ' ').ToLowerInvariant();
            return t.Contains("your weapon") && (t.Contains("+") || t.Contains("attack") || t.Contains("lifesteal") || t.Contains("poisonous") || t.Contains("immune"));
        });
    }

    private bool IsRemovalOrAoeCard(string cardId)
    {
        if (string.IsNullOrEmpty(cardId)) return false;
        for (int i = 0; i < Plan.CardRoles.Count; i++)
            if (Plan.CardRoles[i].CardId == cardId && (Plan.CardRoles[i].Roles & CardRole.Removal) != 0)
                return true;
        return removalCardCache.GetOrAdd(cardId, id => {
            if (CardFrequencies.ClearDamage(id) > 0) return true;
            var c = Cards.FromId(id);
            if (c == null || c.Type != CardType.SPELL || string.IsNullOrEmpty(c.Text)) return false;
            string t = c.Text.Replace('_', ' ').ToLowerInvariant();
            return t.Contains("destroy a") || t.Contains("destroy an") || t.Contains("destroy all")
                || t.Contains("transform a") || t.Contains("silence") || t.Contains("return an enemy");
        });
    }

    internal bool PlaybookBoundaryChanges(FairFacts f)
    {
        var pb = Plan.Playbook;
        if (pb == null || pb.Kinds == PlaybookKind.None) return false;
        var kinds = pb.Kinds;
        if ((kinds & PlaybookKind.KaelthasSpellChain) != 0 && f.Own.SpellsPlayedThisTurn > 0)
            return true;
        if ((kinds & PlaybookKind.DisruptionControl) != 0
            && (f.Turn == 4 || f.Turn == 6 || f.Turn == 7
                || HasBoardCard(f.Own.Board, "FP1_030") || HasBoardCard(f.Own.Board, "JAM_034")))
            return true;
        if ((kinds & PlaybookKind.ShudderwockCombo) != 0 && HasBoardCard(f.Own.Board, "GIL_820"))
            return true;
        if ((kinds & PlaybookKind.WaygateSpellChain) != 0 && (f.Own.ExtraTurnsLeft > 0 || f.Own.HeroDamageCappedToOne))
            return true;
        if ((kinds & PlaybookKind.HolyWrathCombo) != 0 && f.Own.HeroImmuneUntilNextTurn)
            return true;
        if ((kinds & PlaybookKind.RazaAnduin) != 0 && f.Own.HeroPower != null && f.Own.HeroPower.CardId == "ICC_830p")
            return true;
        if ((kinds & PlaybookKind.QuestlineTempoBurn) != 0 && HasQuestEffect(f.Own, "SW_322e2"))
            return true;
        return false;
    }

    private static bool HasBoardCard(IReadOnlyList<FairCard> board, string cardId)
    {
        for (int i = 0; i < board.Count; i++)
            if (board[i].CardId == cardId) return true;
        return false;
    }

    private static bool HasQuestEffect(FairPlayer player, string cardId)
    {
        for (int i = 0; i < player.QuestEffects.Count; i++)
            if (player.QuestEffects[i].CardId == cardId) return true;
        return false;
    }

    private int cachedAggroHits, cachedControlHits, cachedComboHits, cachedPlayCostSum, cachedPlayCostCount;

    private void CacheOpponentPostureEvidence(IReadOnlyList<string> plays)
    {
        int aggro = 0, control = 0, combo = 0, costSum = 0, costCount = 0;
        if (plays != null && plays.Count > 0)
        {
            for (int i = 0; i < plays.Count; i++)
            {
                string id = plays[i];
                if (string.IsNullOrEmpty(id)) continue;
                if (PublicComboSignals.Contains(id)) combo++;
                if (PublicAggroSignals.Contains(id)) aggro++;
                if (PublicControlSignals.Contains(id)) control++;
                var def = Cards.FromId(id);
                if (def != null && def.Type != CardType.INVALID)
                {
                    costSum += Math.Max(0, def.Cost);
                    costCount++;
                }
            }
        }
        cachedAggroHits = aggro;
        cachedControlHits = control;
        cachedComboHits = combo;
        cachedPlayCostSum = costSum;
        cachedPlayCostCount = costCount;
    }

    // Strictly fair-view matchup role classification ("Who's the Beatdown"):
    // reads ONLY opponent class, public max health (Renathal), public active Quests, public Hero Power,
    // and cached public opponent plays (inferredPlays). Never touches hidden hand or deck.
    internal OpponentPosture ClassifyOpponentPosture(FairPlayer enemy)
    {
        if (enemy == null) return OpponentPosture.Midrange;

        // Publicly visible active Quests / Start-of-Game Shadowform Hero Power.
        for (int i = 0; i < enemy.Quests.Count; i++)
        {
            string qid = enemy.Quests[i].CardId;
            if (qid == "UNG_028" || qid == "SW_091" || qid == "SW_039" || qid == "SW_322")
                return OpponentPosture.Combo;
            if (qid == "SW_028")
                return OpponentPosture.Aggro;
        }
        if (enemy.HeroPower != null && enemy.HeroPower.CardId == "EX1_625t")
            return OpponentPosture.Aggro;

        if (cachedComboHits >= 2) return OpponentPosture.Combo;
        if (cachedAggroHits >= 2 || (cachedPlayCostCount >= 3 && cachedPlayCostSum * 10 <= cachedPlayCostCount * 22 && cachedControlHits == 0))
            return OpponentPosture.Aggro;

        // Publicly visible Renathal max health (40) marks Control / Reno piles immediately.
        int enemyMaxHp = Math.Max(enemy.Hero.Health, Tag(enemy.Hero, GameTag.HEALTH));
        if (enemyMaxHp >= 35 || cachedControlHits >= 2)
            return OpponentPosture.Control;

        // Fallback class priors (refined: Mage/Warlock/Druid often combo/control; Hunter/DH/Rogue often aggressive).
        if (enemy.Class == CardClass.HUNTER || (int)enemy.Class == 14) return OpponentPosture.Aggro;
        if (enemy.Class == CardClass.MAGE || enemy.Class == CardClass.WARLOCK || enemy.Class == CardClass.DRUID)
            return OpponentPosture.Control;
        return OpponentPosture.Midrange;
    }

    internal static BeatdownRole ResolveBeatdownRole(PlaybookKind kinds, OpponentPosture posture, long ownLife, long enemyLife, int enemyBoardAtk)
    {
        bool isSlowArchetype = (kinds & (PlaybookKind.ShudderwockCombo | PlaybookKind.WaygateSpellChain
            | PlaybookKind.KaelthasSpellChain | PlaybookKind.ArannaFatigueQuest | PlaybookKind.MillFatigue
            | PlaybookKind.HolyWrathCombo | PlaybookKind.ResurrectBigCheat | PlaybookKind.CubeDeathrattle
            | PlaybookKind.DisruptionControl | PlaybookKind.RazaAnduin | PlaybookKind.RenoValuePile)) != 0;
        bool isFastArchetype = (kinds & (PlaybookKind.FaceClockAggro | PlaybookKind.DiscardSynergy
            | PlaybookKind.KingsbaneWeapon | PlaybookKind.TribalSynergyBoard | PlaybookKind.QuestlineTempoBurn)) != 0;

        if (isSlowArchetype && (posture == OpponentPosture.Aggro || ownLife <= 16 || enemyBoardAtk >= 7))
            return BeatdownRole.Defender;
        if (isFastArchetype && (posture == OpponentPosture.Control || posture == OpponentPosture.Combo || enemyLife <= 18))
            return BeatdownRole.Aggressor;
        if (isSlowArchetype && posture == OpponentPosture.Combo)
            return BeatdownRole.Aggressor; // Against a faster combo clock, value/control must close or disrupt proactively.
        return BeatdownRole.Balanced;
    }

    private static int VisibleEnemyBoardAttack(FairPlayer enemy)
    {
        int sum = 0;
        for (int i = 0; i < enemy.Board.Count; i++)
        {
            var m = enemy.Board[i];
            if (!m.Untouchable && !m.CantAttack && !m.Frozen)
                sum += Math.Max(0, m.Attack);
        }
        return sum;
    }

    // Strictly fair-view, zero-LINQ playbook scoring across all 18 archetype domains + Beatdown role modulation.
    internal double PlaybookScore(FairPlayer own, FairPlayer enemy, int turn, long ownLife, long enemyLife,
        IReadOnlyDictionary<string, int> ownDeck, IReadOnlyList<FairCard> hand, IEnumerable<FairCard> secrets,
        FairFacts facts, bool reversed)
    {
        if (!ArchetypePlaybooks) return 0;
        var pb = Plan.Playbook;
        if (pb == null || pb.Kinds == PlaybookKind.None) return 0;

        var pw = PlaybookWeights.Active;
        var kinds = pb.Kinds;
        int enemyAtk = VisibleEnemyBoardAttack(enemy);
        var posture = ClassifyOpponentPosture(enemy);
        var role = ResolveBeatdownRole(kinds, posture, ownLife, enemyLife, enemyAtk);
        double holdScale = role == BeatdownRole.Defender
            ? (ownLife <= 12 ? 0.0 : pw.DefenderHoldDampen)
            : 1.0;

        double total = 0;

        // Universal T1 Quest / Questline urgency (stops delaying UNG_028/SW_091/SW_322 behind a 1-drop minion).
        if (own.Quests.Count == 0 && turn >= 1)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                var c = hand[i];
                if (!c.Unknown && DeckPlaybook.KnownOneManaQuests.Contains(c.CardId) && c.Cost <= own.BaseMana)
                {
                    total -= pw.QuestUnplayedPenalty;
                    break;
                }
            }
        }

        if ((kinds & PlaybookKind.KingsbaneWeapon) != 0)
            total += ScoreKingsbane(own, ownLife, enemyLife, enemyAtk, ownDeck, hand, facts, reversed, pw, SotaPlaybookV3);

        if ((kinds & PlaybookKind.ShudderwockCombo) != 0)
            total += ScoreShudderwock(own, enemy, ownLife, enemyAtk, hand, holdScale, pw, SotaPlaybookV3);

        if ((kinds & PlaybookKind.HolyWrathCombo) != 0)
            total += ScoreHolyWrath(own, ownLife, enemyAtk, ownDeck, hand, facts, reversed, pw, SotaPlaybookV3);

        if ((kinds & PlaybookKind.WaygateSpellChain) != 0)
            total += ScoreWaygate(own, ownLife, enemyAtk, hand, secrets, role, pw, SotaPlaybookV3);

        if ((kinds & PlaybookKind.KaelthasSpellChain) != 0)
            total += ScoreKaelthas(own, hand, holdScale, SotaPlaybookV3);

        if ((kinds & PlaybookKind.ArannaFatigueQuest) != 0)
            total += ScoreAranna(own, hand, holdScale);

        if ((kinds & PlaybookKind.MillFatigue) != 0)
            total += ScoreMill(own, enemy, ownLife, hand, holdScale);

        if ((kinds & PlaybookKind.DemonSeedQuest) != 0)
            total += ScoreDemonSeed(own, ownLife, enemyLife, hand);

        if ((kinds & PlaybookKind.DiscardSynergy) != 0)
            total += ScoreDiscard(own, ownDeck, hand, pw);

        if ((kinds & PlaybookKind.FaceClockAggro) != 0)
            total += ScoreFaceClock(own, enemy, ownLife, enemyLife, hand, secrets, facts, reversed, role, pw);

        if ((kinds & PlaybookKind.ResurrectBigCheat) != 0)
            total += ScoreResurrect(own, ownLife, ownDeck, hand, pb, facts, reversed);

        if ((kinds & PlaybookKind.CubeDeathrattle) != 0)
            total += ScoreCube(own, ownLife, hand, pb, holdScale, SotaPlaybookV3);

        if ((kinds & PlaybookKind.DisruptionControl) != 0)
            total += ScoreDisruption(own, enemy, turn, ownLife, enemyLife, enemyAtk, hand, facts, reversed, posture, holdScale, pw);

        if ((kinds & PlaybookKind.RazaAnduin) != 0)
            total += ScoreRazaAnduin(own, ownLife, enemyLife, ownDeck, hand, holdScale);

        if ((kinds & PlaybookKind.MiracleSpellDiscount) != 0)
            total += ScoreMiracle(own, ownLife, hand, holdScale);

        if ((kinds & PlaybookKind.QuestlineTempoBurn) != 0)
            total += ScoreQuestline(own, enemyLife, hand);

        if ((kinds & PlaybookKind.RenoValuePile) != 0)
            total += ScoreRenoValue(own, enemy, ownLife, hand, role, pw);

        if ((kinds & PlaybookKind.TribalSynergyBoard) != 0)
            total += ScoreTribalSynergy(own, ownDeck, hand);

        // Zero-node bounded 2-turn combo / burn follow-up lethal check at start of our next turn post-reply.
        if (reversed && facts.CurrentPlayerId == own.PlayerId && ownLife > 0 && enemyLife > 0)
            total += EstimateTwoTurnComboScore(own, enemy, enemyLife, ownDeck, hand, kinds, pw);

        // Hard global bound so playbook guidance never overrides survival threats or real lethal.
        return Math.Max(-pw.GlobalClamp, Math.Min(pw.GlobalClamp, total));
    }

    // 1. KingsbaneWeapon
    private static double ScoreKingsbane(FairPlayer own, long ownLife, long enemyLife, int enemyAtk,
        IReadOnlyDictionary<string, int> ownDeck, IReadOnlyList<FairCard> hand, FairFacts facts, bool reversed, PlaybookWeights pw, bool sotaV3)
    {
        double score = 0;
        bool equipped = own.Weapon != null && own.Weapon.CardId == "LOOT_542" && own.Weapon.Durability > 0;
        int buffCount = 0;
        bool hasTutor = false;
        bool hasDoomerang = false;
        bool kbInHand = false;

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "LOOT_542") kbInHand = true;
            else if (cid == "ICC_233") hasDoomerang = true;
            else if (DeckPlaybook.KnownKingsbaneTutors.Contains(cid)) hasTutor = true;
            if (IsWeaponBuffCard(cid)) buffCount++;
        }

        if (equipped)
        {
            // Strong permanent scaling value so high-attack Kingsbane isn't thrown away at 1 durability without a tutor.
            score += Math.Min(28.0, own.Weapon.Attack * pw.KingsbaneAtkScale) + Math.Min(10.0, own.Weapon.Durability * 2.0);
            if (hasDoomerang && own.Weapon.Attack >= 3)
                score += own.Weapon.Durability == 1 ? 6.0 : 3.0;
        }
        else
        {
            bool kbInDeck = ownDeck != null && ownDeck.TryGetValue("LOOT_542", out int kbCnt) && kbCnt > 0;
            if (buffCount > 0 && (kbInHand || kbInDeck))
                score += Math.Min(11.0, buffCount * 3.5);
            // Penalize breaking Kingsbane into a tutorless deck when non-lethal and not threatened with lethal.
            bool threatened = sotaV3 && (enemyAtk >= ownLife || PublicThreatBound(facts, reversed) >= ownLife);
            if (!threatened && !kbInHand && kbInDeck && !hasTutor && enemyLife > 8 && ownLife > 10)
                score -= pw.KingsbaneBreakPenalty;
        }
        return score;
    }

    // 2a. ShudderwockCombo
    private static double ScoreShudderwock(FairPlayer own, FairPlayer enemy, long ownLife, int enemyAtk,
        IReadOnlyList<FairCard> hand, double holdScale, PlaybookWeights pw, bool sotaV3)
    {
        double score = 0;
        DeckPlaybook.CountShudderPrereqs(own.PlayedCardIds, out int copyPlayed, out int bouncePlayed, out int payoffPlayed);
        int totalPrereq = copyPlayed + bouncePlayed + payoffPlayed;
        bool shudderReady = (bouncePlayed >= 1 && (copyPlayed >= 1 || payoffPlayed >= 1))
            || (copyPlayed >= 1 && payoffPlayed >= 1);

        int battlecriesInHand = 0;
        bool hasMacaw = false, hasBolner = false, hasShudder = false, hasFlurgl = false, hasToxfin = false;
        int bolnerCost = 0;
        int minOtherBattlecryCost = int.MaxValue;

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "GIL_820") hasShudder = true;
            else if (cid == "DED_509") hasMacaw = true;
            else if (cid == "SW_115") { hasBolner = true; bolnerCost = c.Cost; }
            else if (cid == "BAR_860") hasFlurgl = true;
            else if (cid == "DAL_077") hasToxfin = true;
            else if (c.Type == CardType.MINION && Cards.FromId(cid)[GameTag.BATTLECRY] != 0)
            {
                battlecriesInHand++;
                if (c.Cost < minOtherBattlecryCost) minOtherBattlecryCost = c.Cost;
            }
        }

        bool safeToHold = ownLife > 14 && enemyAtk < ownLife;
        if (hasShudder && !shudderReady && safeToHold)
            score += pw.ShudderHoldBonus * holdScale;

        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            if (m.CardId == "GIL_820" && Tag(m, GameTag.NUM_TURNS_IN_PLAY) == 0)
                score += shudderReady ? 8.0 : (ownLife > 12 ? -14.0 : 0.0);
        }

        if (hasMacaw && totalPrereq == 0 && safeToHold)
            score += 6.5 * holdScale;

        if (hasBolner && (battlecriesInHand == 0 || bolnerCost + minOtherBattlecryCost > own.Mana) && safeToHold)
            score += 5.5 * holdScale;

        // Preserve Flurgl + Toxfin pair until enemy presents a board worth clearing.
        if (sotaV3 && hasFlurgl && hasToxfin && enemy.Board.Count < 2 && safeToHold)
            score += 7.5 * holdScale;

        return score;
    }

    // 2b. HolyWrathCombo
    private static double ScoreHolyWrath(FairPlayer own, long ownLife, int enemyAtk, IReadOnlyDictionary<string, int> ownDeck,
        IReadOnlyList<FairCard> hand, FairFacts facts, bool reversed, PlaybookWeights pw, bool sotaV3)
    {
        double score = 0;
        int holyWrathCount = 0;
        bool hasTimeOut = false, hasBanker = false;

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "EX1_365") holyWrathCount++;
            else if (cid == "TRL_302") hasTimeOut = true;
            else if (cid == "GIL_815") hasBanker = true;
        }

        bool hasReorderOrBigInDeck = false;
        int maxDeckCost = 0;
        bool hwInDeck = false;
        if (ownDeck != null)
        {
            foreach (var kv in ownDeck)
            {
                if (kv.Value <= 0) continue;
                if (kv.Key == "EX1_365") hwInDeck = true;
                if (kv.Key == "MAW_016" || kv.Key == "SCH_428") hasReorderOrBigInDeck = true;
                var def = Cards.FromId(kv.Key);
                if (def != null && def.Cost > maxDeckCost)
                {
                    maxDeckCost = def.Cost;
                    if (maxDeckCost >= 10) hasReorderOrBigInDeck = true;
                }
            }
        }

        // Strongly hold unordered Holy Wrath when safe and deck still holds a reorder or >= 10-cost payoff.
        if (holyWrathCount > 0 && !own.DeckOrderedHighToLow && own.DeckCount > 2
            && ownLife > 14 && hasReorderOrBigInDeck && PublicThreatBound(facts, reversed) < ownLife)
        {
            score += Math.Min(34.0, holyWrathCount * pw.HolyWrathUnorderedHold);
        }

        if (own.DeckOrderedHighToLow || own.DeckCount == 1)
        {
            if (maxDeckCost >= 10 && (holyWrathCount > 0 || hwInDeck))
                score += Math.Min(12.0, maxDeckCost * 0.45);
        }

        if (sotaV3 && own.Hero.Immune && (ownLife <= 12 || enemyAtk >= ownLife))
            score += 32.0;
        else if (hasTimeOut && ownLife > 16 && PublicThreatBound(facts, reversed) < ownLife)
            score += 8.0;

        if (hasBanker)
        {
            bool hasBigTargetOnBoard = false;
            for (int i = 0; i < own.Board.Count; i++)
            {
                var m = own.Board[i];
                if (m.CardId == "TRL_300" || m.CardId == "GDB_142" || m.Cost >= 10)
                { hasBigTargetOnBoard = true; break; }
            }
            if (!hasBigTargetOnBoard) score += 7.0;
        }

        return score;
    }

    // 2c. WaygateSpellChain
    private static double ScoreWaygate(FairPlayer own, long ownLife, int enemyAtk,
        IReadOnlyList<FairCard> hand, IEnumerable<FairCard> secrets, BeatdownRole role, PlaybookWeights pw, bool sotaV3)
    {
        double score = 0;
        bool hasTimeWarp = false, hasWaygateFinisher = false, hasCycloneOrApprentice = false;
        bool hasPotionOfIllusion = false, hasSolidAlibi = false;
        int cheapSpells = 0;

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "UNG_028t") hasTimeWarp = true;
            else if (cid == "DAL_603" || cid == "EX1_608") hasCycloneOrApprentice = true;
            else if (cid == "SCH_352") hasPotionOfIllusion = true;
            else if (cid == "REV_504") hasSolidAlibi = true;

            if (DeckPlaybook.KnownWaygateFinishers.Contains(cid)) hasWaygateFinisher = true;
            if (c.Type == CardType.SPELL && c.Cost <= 1 && cid != "UNG_028") cheapSpells++;
        }

        int boardAtk = 0;
        bool engineOnBoard = false, highPotionTargetOnBoard = false;
        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            if (!m.CantAttack && !m.Untouchable && !m.Frozen) boardAtk += Math.Max(0, m.Attack);
            string cid = m.CardId;
            if (cid == "DAL_603" || cid == "EX1_608") engineOnBoard = true;
            if (cid == "TSC_087" || cid == "RLK_803" || cid == "BAR_748" || cid == "TOY_375"
                || cid == "ULD_003" || cid == "WW_0700" || cid == "EX1_608" || cid == "DAL_603"
                || cid == "CORE_EX1_559" || cid == "EX1_559")
                highPotionTargetOnBoard = true;
        }

        if (hasTimeWarp && boardAtk < 6 && !hasWaygateFinisher && ownLife > 12)
            score += 16.0;

        // Credit queued extra turn cleanly so TurnPlanner beats QuestAssets' -18 hand drop when ready,
        // allow defensive Time Warp at low HP (<= 12), and offset ReplyModel's skipped-reply horizon on empty boards.
        if (own.ExtraTurnsLeft > 0)
            score += (boardAtk >= 5 || hasWaygateFinisher || ownLife <= 12) ? (26.0 + Math.Min(18.0, boardAtk * 2.0)) : -38.0;

        if (hasCycloneOrApprentice && !engineOnBoard && cheapSpells > 0)
            score += Math.Min(8.0, cheapSpells * 2.0);

        if (hasPotionOfIllusion && !highPotionTargetOnBoard && ownLife > 14)
            score += 8.5;

        // Solid Alibi (REV_504): strongly reward casting when threatened, only hold when completely safe.
        if (own.HeroDamageCappedToOne && (ownLife <= 14 || enemyAtk >= 10))
            score += sotaV3 && (ownLife <= 10 || enemyAtk >= ownLife) ? 28.0 : pw.SolidAlibiSaveBonus;
        else if (hasSolidAlibi && ownLife > 20 && enemyAtk < 6)
            score += 4.0;

        if (secrets != null && (ownLife <= 18 || role == BeatdownRole.Defender))
        {
            foreach (var s in secrets)
                if (s.CardId == "EX1_295")
                {
                    score += sotaV3 && (ownLife <= 10 || enemyAtk >= ownLife) ? 38.0
                        : sotaV3 && ownLife <= 14 ? 22.0 : 14.0;
                    break;
                }
        }

        return score;
    }

    // 2d. KaelthasSpellChain (pinned BT_255: every 3rd spell costs 1; Druid deck payoffs are 4-5 cost)
    private static double ScoreKaelthas(FairPlayer own, IReadOnlyList<FairCard> hand, double holdScale, bool sotaV3)
    {
        double score = 0;
        bool hasKaelInHand = false;
        int kaelCost = 0;
        int cheapSpells = 0, bigSpells = 0;
        int bigThreshold = sotaV3 ? 4 : 6;

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            if (c.CardId == "BT_255") { hasKaelInHand = true; kaelCost = c.Cost; }
            else if (c.Type == CardType.SPELL)
            {
                int printedCost = Cards.FromId(c.CardId)?.Cost ?? c.Cost;
                if (c.Cost <= 1 && (!sotaV3 || printedCost < bigThreshold)) cheapSpells++;
                else if (sotaV3 ? printedCost >= bigThreshold : c.Cost >= bigThreshold) bigSpells++;
            }
        }

        if (hasKaelInHand)
        {
            if (cheapSpells >= 2 && bigSpells >= 1)
                score += (own.Mana < kaelCost ? 8.0 : 4.0) * holdScale;
            else
                score += 10.0 * holdScale;
        }

        bool kaelOnBoard = false;
        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            if (m.CardId == "BT_255" && Tag(m, GameTag.SILENCED) == 0) { kaelOnBoard = true; break; }
        }

        if (kaelOnBoard)
        {
            int cycles = own.SpellsPlayedThisTurn / 3;
            int mod = own.SpellsPlayedThisTurn % 3;
            if (sotaV3 && cycles > 0)
                score += Math.Min(24.0, cycles * 12.0);
            if (mod == 1) score += sotaV3 ? 3.5 : 3.0;
            else if (mod == 2 && bigSpells > 0) score += sotaV3 ? 9.0 : 7.0;
        }

        return score;
    }

    // 2e. ArannaFatigueQuest
    private static double ScoreAranna(FairPlayer own, IReadOnlyList<FairCard> hand, double holdScale)
    {
        double score = 0;
        // Credit only completed stage progression (in-turn SW_039 progress resets at end of turn).
        // Final Showdown stages: SW_039 -> SW_039t -> SW_039t3; reward minion: SW_039t3_t.
        for (int i = 0; i < own.Quests.Count; i++)
        {
            string qid = own.Quests[i].CardId;
            if (qid == "SW_039t") score += 5.0;
            else if (qid == "SW_039t3") score += 10.0;
        }

        bool hasAranna = false;
        int arannaCost = 0;
        int minSelfDmgCost = int.MaxValue;
        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "VAC_501") { hasAranna = true; arannaCost = c.Cost; }
            else if (cid == "SW_039t3_t" && own.Mana >= c.Cost) score -= 10.0;
            else if (cid == "VAC_419" || cid == "VAC_404" || cid == "VAC_404t1" || cid == "VAC_404t2")
            {
                if (c.Cost < minSelfDmgCost) minSelfDmgCost = c.Cost;
            }
        }

        if (hasAranna && own.DeckCount > 4 && (minSelfDmgCost == int.MaxValue || arannaCost + minSelfDmgCost > own.Mana))
            score += 16.0;

        if (own.DeckCount <= 2 && HasBoardCard(own.Board, "VAC_501"))
            score += 5.0;

        return score;
    }

    // 2f. MillFatigue
    private static double ScoreMill(FairPlayer own, FairPlayer enemy, long ownLife, IReadOnlyList<FairCard> hand, double holdScale)
    {
        double score = 0;
        bool hasColdlight = false, hasPair = false, hasVanish = false;

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "EX1_050") hasColdlight = true;
            else if (cid == "EX1_144" || cid == "LOE_077" || cid == "BRM_007") hasPair = true;
            else if (cid == "NEW1_004") hasVanish = true;
        }
        if (!hasPair && HasBoardCard(own.Board, "LOE_077")) hasPair = true;

        if (hasColdlight && !hasPair && enemy.Hand.Count < 7 && enemy.DeckCount > 4)
            score += 7.5 * holdScale;

        if (hasVanish && enemy.Board.Count < 3 && enemy.Hand.Count < 8 && ownLife > 14)
            score += 8.0 * holdScale;

        return score;
    }

    // 2g. DemonSeedQuest
    private static double ScoreDemonSeed(FairPlayer own, long ownLife, long enemyLife, IReadOnlyList<FairCard> hand)
    {
        double score = 0;
        for (int i = 0; i < own.Quests.Count; i++)
        {
            var q = own.Quests[i];
            string qid = q.CardId;
            if (qid == "SW_091") score += Math.Min(8.0, Tag(q, GameTag.QUEST_PROGRESS) * 1.1);
            else if (qid == "SW_091t") score += 4.0 + Math.Min(8.0, Tag(q, GameTag.QUEST_PROGRESS) * 1.1);
            else if (qid == "SW_091t3") score += 8.0 + Math.Min(8.0, Tag(q, GameTag.QUEST_PROGRESS) * 1.1);
        }

        bool auraActive = HasQuestEffect(own, "SW_091t5");
        if (auraActive)
        {
            score += 12.0;
            if (own.DeckCount <= 3) score += 4.0;
        }

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "SW_091t4" && own.Mana >= c.Cost)
                score -= 6.0;
            else if (cid == "GDB_125" && ownLife > 18)
                score += 6.5;
            else if (auraActive && enemyLife <= 18 && (cid == "EX1_302" || cid == "CS2_062" || cid == "EX1_319" || cid == "LOOT_014" || cid == "SCH_514"))
                score += 1.5;
        }

        return score;
    }

    // 3. DiscardSynergy
    private static double ScoreDiscard(FairPlayer own, IReadOnlyDictionary<string, int> ownDeck,
        IReadOnlyList<FairCard> hand, PlaybookWeights pw)
    {
        double score = 0;
        int payoffCount = 0, enablerCount = 0;
        int minEnablerCost = int.MaxValue;

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (DeckPlaybook.KnownDiscardPayoffs.Contains(cid)) payoffCount++;
            if (DeckPlaybook.KnownDiscardEnablers.Contains(cid))
            {
                enablerCount++;
                if (c.Cost < minEnablerCost) minEnablerCost = c.Cost;
            }
        }

        bool hasImpOnBoard = false, hasOtherEngineOnBoard = false;
        int unbuffedBonewebOnBoard = 0;
        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            string cid = m.CardId;
            if (cid == "KAR_089" && Tag(m, GameTag.SILENCED) == 0) hasImpOnBoard = true;
            else if (cid == "AT_021" && Tag(m, GameTag.SILENCED) == 0) hasOtherEngineOnBoard = true;
            else if (cid == "SCH_147" && m.Attack == 0 && Tag(m, GameTag.SILENCED) == 0) unbuffedBonewebOnBoard++;
        }

        bool deckHasEnabler = enablerCount > 0;
        if (!deckHasEnabler && ownDeck != null)
        {
            foreach (var kv in ownDeck)
                if (kv.Value > 0 && DeckPlaybook.KnownDiscardEnablers.Contains(kv.Key)) { deckHasEnabler = true; break; }
        }

        // Keep discard payoffs (especially Boneweb Egg SCH_147) in hand to be discarded rather than playing dead 0/2s.
        bool waitingForEnabler = (enablerCount == 0 && deckHasEnabler) || (enablerCount > 0 && own.Mana < minEnablerCost);
        if (payoffCount > 0 && waitingForEnabler)
            score += Math.Min(10.0, payoffCount * 3.5);

        if (unbuffedBonewebOnBoard > 0 && deckHasEnabler)
            score -= Math.Min(22.0, unbuffedBonewebOnBoard * pw.BonewebBoardPenalty);

        if (hasImpOnBoard)
            score += 6.5 + (enablerCount > 0 ? 3.5 : 0);

        if (hasOtherEngineOnBoard && enablerCount > 0)
            score += 4.0;

        return score;
    }

    // 4. FaceClockAggro (2-turn face-clock reach)
    internal double EstimateTwoTurnReach(FairPlayer own, FairPlayer enemy, IReadOnlyList<FairCard> hand, bool reversed)
        => EstimateTwoTurnReach(own, enemy, hand, reversed, out _);

    private double EstimateTwoTurnReach(FairPlayer own, FairPlayer enemy, IReadOnlyList<FairCard> hand, bool reversed, out double offBoardNextTurn)
    {
        double boardAtk = 0;
        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            if (m.CantAttack || m.CantAttackHeroes || m.Untouchable || m.Frozen || m.Attack <= 0) continue;
            if (ZeroDoomed && m.Doomed) continue;
            boardAtk += (double)m.Attack * Math.Max(1, m.AttackLimit);
        }

        double tauntBlock = 0;
        for (int i = 0; i < enemy.Board.Count; i++)
        {
            var m = enemy.Board[i];
            if (m.Taunt && !m.Stealth && !m.Untouchable && !m.Immune)
                tauntBlock += m.Health + (m.DivineShield ? 2 : 0);
        }

        double weaponSwing = 0;
        double weaponTwoSwings = 0;
        bool canSwingWeapon = own.Weapon != null && own.Weapon.Attack > 0 && own.Weapon.Durability > 0
            && !own.Hero.Frozen && !own.Hero.CantAttackHeroes;
        if (canSwingWeapon)
        {
            weaponSwing = own.Weapon.Attack;
            weaponTwoSwings = own.Weapon.Attack * Math.Min(2, own.Weapon.Durability);
        }

        int hpDmg = own.HeroPower != null ? CardFrequencies.FaceDamage(own.HeroPower.CardId) : 0;
        int hpCost = own.HeroPower != null ? Math.Max(0, own.HeroPower.Cost) : 0;
        int hpMaxUses = hpDmg > 0 ? (own.BaseMana >= 4 ? 2 : 1) : 0;

        int nextMana = Math.Max(0, Math.Min(own.MaxMana, own.BaseMana + (reversed ? 0 : 1)) - own.OverloadOwed);
        double handBurnReach = 0;
        double handAttackReach = 0;
        int hpPicked = 0;
        int spellPower = 0;
        for (int i = 0; i < own.Board.Count; i++)
            spellPower += Math.Max(0, Tag(own.Board[i], GameTag.SPELLPOWER));

        int usedMask = 0;
        int remainingMana = nextMana;
        int handLimit = Math.Min(10, hand.Count);
        int maxPicks = handLimit + hpMaxUses;
        const int HeroPowerChoice = -2;
        for (int pick = 0; pick < maxPicks && remainingMana >= 0; pick++)
        {
            int bestIdx = -1;
            double bestDmg = 0;
            double bestRatio = 0;
            bool bestIsAttack = false;
            int bestCost = 0;

            for (int i = 0; i < handLimit; i++)
            {
                if ((usedMask & (1 << i)) != 0) continue;
                var c = hand[i];
                if (c.Unknown || c.Cost > remainingMana) continue;
                double dmg = 0;
                bool isAttack = false;
                int burn = CardFrequencies.FaceDamage(c.CardId);
                if (burn > 0)
                {
                    dmg = burn + (c.Type == CardType.SPELL ? spellPower : 0);
                }
                else if (c.Type == CardType.MINION)
                {
                    var def = Cards.FromId(c.CardId);
                    if (def != null && def.Charge && c.Attack > 0)
                    {
                        dmg = c.Attack * (def.Windfury ? 2 : 1);
                        isAttack = true;
                    }
                }
                else if (own.Weapon != null && own.Weapon.Durability > 0 && !own.Hero.Frozen && !own.Hero.CantAttackHeroes
                    && IsWeaponBuffCard(c.CardId))
                {
                    dmg = 2.0;
                    isAttack = true;
                }
                if (dmg <= 0) continue;
                int cost = Math.Max(0, c.Cost);
                double ratio = dmg / Math.Max(0.5, cost);
                bool better = ratio > bestRatio
                    || (ratio == bestRatio && tauntBlock > 0 && !isAttack && bestIsAttack)
                    || (ratio == bestRatio && (!isAttack == !bestIsAttack || tauntBlock <= 0) && dmg > bestDmg);
                if (better)
                {
                    bestRatio = ratio; bestDmg = dmg; bestIdx = i; bestIsAttack = isAttack; bestCost = cost;
                }
            }

            if (hpPicked < hpMaxUses && hpCost <= remainingMana)
            {
                double dmg = hpDmg;
                double ratio = dmg / Math.Max(0.5, hpCost);
                bool better = ratio > bestRatio
                    || (ratio == bestRatio && tauntBlock > 0 && bestIsAttack)
                    || (ratio == bestRatio && (!bestIsAttack || tauntBlock <= 0) && dmg > bestDmg);
                if (better)
                {
                    bestRatio = ratio; bestDmg = dmg; bestIdx = HeroPowerChoice; bestIsAttack = false; bestCost = hpCost;
                }
            }

            if (bestIdx == -1) break;
            remainingMana -= bestCost;
            if (bestIdx == HeroPowerChoice)
            {
                hpPicked++;
            }
            else
            {
                usedMask |= 1 << bestIdx;
                if (bestIsAttack) handAttackReach += bestDmg;
                else handBurnReach += bestDmg;
            }
        }

        double hpReachTwoTurn = hpPicked * (double)hpDmg;
        double hpReachNextTurn = Math.Min(1, hpPicked) * (double)hpDmg;
        double unblockedAttackTwoTurn = Math.Max(0, boardAtk + weaponTwoSwings + handAttackReach - tauntBlock);
        double unblockedOffBoardAttack = Math.Max(0, weaponSwing + handAttackReach - tauntBlock);

        offBoardNextTurn = unblockedOffBoardAttack + handBurnReach + hpReachNextTurn;
        return unblockedAttackTwoTurn + handBurnReach + hpReachTwoTurn;
    }

    private double ScoreFaceClock(FairPlayer own, FairPlayer enemy, long ownLife, long enemyLife,
        IReadOnlyList<FairCard> hand, IEnumerable<FairCard> secrets, FairFacts facts, bool reversed,
        BeatdownRole role, PlaybookWeights pw)
    {
        if (enemyLife <= 0 || enemyLife > 20) return 0;
        bool preventsFatal = false;
        if (secrets != null)
        {
            foreach (var s in secrets)
                if (PreventsFatalDamage(s.CardId)) { preventsFatal = true; break; }
        }
        if (!preventsFatal && PublicThreatBound(facts, reversed) >= ownLife)
            return 0;

        double twoTurnReach = EstimateTwoTurnReach(own, enemy, hand, reversed, out double offBoardNextTurn);
        double score = 0;
        if (enemyLife <= twoTurnReach)
        {
            double margin = Math.Min(18.0, (twoTurnReach - enemyLife) * 1.4);
            score += 6.0 + margin + (role == BeatdownRole.Aggressor ? pw.AggressorFaceBoost : 0.0);
        }
        if (enemyLife <= offBoardNextTurn)
            score += 14.0;
        return score;
    }

    // 5a. ResurrectBigCheat
    private static double ScoreResurrect(FairPlayer own, long ownLife, IReadOnlyDictionary<string, int> ownDeck,
        IReadOnlyList<FairCard> hand, DeckPlaybook pb, FairFacts facts, bool reversed)
    {
        double score = 0;
        int highDead = 0, polluterDead = 0;
        var dead = own.DeadMinionIds;
        if (dead != null)
        {
            for (int i = 0; i < dead.Count; i++)
            {
                var def = Cards.FromId(dead[i]);
                if (def == null || def.Type != CardType.MINION) continue;
                bool hasDr = def.Power?.DeathrattleTask != null;
                if (pb.IsResurrectPayoff(def.Id) || def.Cost >= 7 || (def.Cost >= 6 && (hasDr || def.IsRace(Race.DEMON) || def.Taunt)))
                    highDead++;
                else if (def.Cost <= 3 && !hasDr && def.Id != "DAL_558" && def.Id != "KAR_114")
                    polluterDead++;
            }
        }

        int resInHand = 0, handCheatCount = 0, bigMinionInHand = 0;
        bool hasGraveyardResPlan = false;
        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (DeckPlaybook.KnownResurrectSpells.Contains(cid)) { resInHand++; hasGraveyardResPlan = true; }
            if (cid == "BOT_099" || cid == "GVG_029") handCheatCount++;
            if (c.Type == CardType.MINION && c.Cost >= 7) bigMinionInHand++;
        }

        if (!hasGraveyardResPlan && ownDeck != null)
        {
            foreach (var kv in ownDeck)
                if (kv.Value > 0 && DeckPlaybook.KnownResurrectSpells.Contains(kv.Key)) { hasGraveyardResPlan = true; break; }
        }

        if (hasGraveyardResPlan)
        {
            bool safeToPreservePool = ownLife > 10 && PublicThreatBound(facts, reversed) < ownLife;
            if (polluterDead > 0)
                score -= Math.Min(28.0, polluterDead * 12.0);
            if (highDead > 0 && polluterDead == 0)
                score += Math.Min(10.0, highDead * 3.5);

            if (safeToPreservePool)
            {
                int polluterBoard = 0;
                for (int i = 0; i < own.Board.Count; i++)
                {
                    var m = own.Board[i];
                    if (m.Unknown || m.Untouchable) continue;
                    var def = Cards.FromId(m.CardId);
                    if (def != null && def.Cost <= 3 && !def.IsRace(Race.TOTEM)
                        && def.Power?.DeathrattleTask == null
                        && def.Id != "DAL_558" && def.Id != "KAR_114" && !pb.IsResurrectPayoff(def.Id))
                        polluterBoard++;
                }
                if (polluterBoard > 0)
                    score -= Math.Min(28.0, polluterBoard * 14.0);
            }
        }

        if (resInHand > 0 && highDead == 0)
            score += 9.0;

        if (handCheatCount > 0 && bigMinionInHand == 0)
            score += 8.0;

        return score;
    }

    // 5b. CubeDeathrattle
    private static double ScoreCube(FairPlayer own, long ownLife, IReadOnlyList<FairCard> hand,
        DeckPlaybook pb, double holdScale, bool sotaV3)
    {
        double score = 0;
        bool hasCubeInHand = false, hasDarkPact = false, hasActivator = false;
        bool hasNzoth = false, hasGuldan = false, hasTavishOrAv = false;
        int bigDemonsInHand = 0;

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "LOOT_161") hasCubeInHand = true;
            else if (cid == "LOOT_017") { hasDarkPact = true; hasActivator = true; }
            else if (cid == "ULD_717") hasActivator = true;
            else if (cid == "OG_133") hasNzoth = true;
            else if (cid == "ICC_831") hasGuldan = true;
            else if (cid == "AV_317") hasTavishOrAv = true;
            if (c.Type == CardType.MINION && c.Cost >= 6 && Cards.FromId(cid).IsRace(Race.DEMON))
                bigDemonsInHand++;
        }

        bool hasGoodCubeTarget = false, hasCubeWithHeld = false, hasCubeWithHighHeld = false, hasLackeyOnBoard = false;
        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            if (m.Untouchable || m.Unknown) continue;
            if (m.CardId == "LOOT_306") hasLackeyOnBoard = true;
            if (m.CardId == "LOOT_161" && m.Held != null && m.Held.Count > 0)
            {
                for (int h = 0; h < m.Held.Count; h++)
                {
                    string hid = m.Held[h];
                    if (pb.IsCubeTarget(hid) || DeckPlaybook.KnownCubeHighTargets.Contains(hid))
                    { hasCubeWithHeld = true; hasCubeWithHighHeld = true; break; }
                    var hdef = Cards.FromId(hid);
                    if (hdef != null && hdef.Cost >= 4)
                        hasCubeWithHeld = true;
                }
            }
            if (pb.IsCubeTarget(m.CardId) || DeckPlaybook.KnownCubeHighTargets.Contains(m.CardId)
                || (m.Cost >= 5 && m.DeathValue.Any))
                hasGoodCubeTarget = true;
        }

        if (hasCubeInHand && !hasGoodCubeTarget && ownLife > 8)
            score += 22.0;

        if (hasCubeWithHeld)
            score += sotaV3 && hasCubeWithHighHeld
                ? (hasActivator ? 22.0 : 18.0)
                : (hasActivator ? 10.0 : 6.0);

        if (hasDarkPact && ownLife > 14 && !hasLackeyOnBoard && !hasCubeWithHeld)
            score += 6.5;

        if (own.Weapon != null && own.Weapon.CardId == "LOOT_420" && bigDemonsInHand > 0)
            score += 5.0 + Math.Min(5.0, bigDemonsInHand * 2.5);

        if (hasNzoth || hasGuldan || hasTavishOrAv)
        {
            int drDead = 0, demonDead = 0;
            var dead = own.DeadMinionIds;
            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                {
                    var def = Cards.FromId(dead[i]);
                    if (def == null || def.Type != CardType.MINION) continue;
                    if (def.Power?.DeathrattleTask != null && def.Cost >= 4) drDead++;
                    if (def.IsRace(Race.DEMON) && def.Cost >= 5) demonDead++;
                }
            }
            if ((hasNzoth || hasTavishOrAv) && drDead < 2 && ownLife > 12)
                score += 11.0 - drDead * 4.5;
            if (hasGuldan && demonDead < 2 && ownLife > 12)
                score += 11.0 - demonDead * 4.5;
        }

        return score;
    }

    // 6. DisruptionControl
    private double ScoreDisruption(FairPlayer own, FairPlayer enemy, int turn, long ownLife, long enemyLife,
        int enemyAtk, IReadOnlyList<FairCard> hand, FairFacts facts, bool reversed,
        OpponentPosture posture, double holdScale, PlaybookWeights pw)
    {
        double score = 0;
        int enemyRemovableCount = 0;
        for (int i = 0; i < enemy.Board.Count; i++)
            if (!enemy.Board[i].Untouchable) enemyRemovableCount++;

        int ownAtk = 0;
        bool hasHighFriendly = false;
        bool hasLoathebOrStomperOnBoard = false;
        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            if (!m.CantAttack && !m.Untouchable && !m.Frozen) ownAtk += Math.Max(0, m.Attack);
            if (!m.Unknown && !m.Untouchable)
            {
                if (m.Cost >= 4 || DeckPlaybook.KnownHighValueBounceTargets.Contains(m.CardId)
                    || DeckPlaybook.KnownComboPieces.Contains(m.CardId)
                    || DeckPlaybook.KnownShudderCopy.Contains(m.CardId)
                    || DeckPlaybook.KnownShudderBounce.Contains(m.CardId)
                    || DeckPlaybook.KnownShudderPayoffs.Contains(m.CardId)
                    || DeckPlaybook.KnownDisruptionCards.Contains(m.CardId))
                    hasHighFriendly = true;
                if ((m.CardId == "FP1_030" || m.CardId == "JAM_034") && Tag(m, GameTag.NUM_TURNS_IN_PLAY) <= 1)
                    hasLoathebOrStomperOnBoard = true;
            }
        }

        bool hasRemovalInHand = false;
        bool hasReno = false, hasRat = false, hasMutanusOrTheotar = false, hasLoathebOrStomper = false, hasBounce = false;
        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "WW_0700") hasReno = true;
            else if (cid == "CFM_790" || cid == "CORE_CFM_790") hasRat = true;
            else if (cid == "WC_030" || cid == "REV_238") hasMutanusOrTheotar = true;
            else if (cid == "FP1_030" || cid == "JAM_034") hasLoathebOrStomper = true;
            else if (cid == "LOOT_516" || cid == "CORE_LOOT_516" || cid == "EX1_144") hasBounce = true;
            else if (!hasRemovalInHand && IsRemovalOrAoeCard(cid)) hasRemovalInHand = true;
        }

        // WW_0700 Reno, Lone Ranger (removes only interactable enemy minions; Untouchable portals and Locations survive).
        if (hasReno)
        {
            if (reversed && facts.CurrentPlayerId == own.PlayerId && ownLife > 10)
                score += pw.RenoEarlyHold;
            else if (!reversed && enemyRemovableCount < 2 && enemyAtk < 6 && ownLife > 16)
                score += pw.RenoEarlyHold;
        }

        // CFM_790 / CORE_CFM_790 Dirty Rat: NEVER drop blindly T3 into Handbuff/Control without removal!
        if (hasRat && enemy.Hand.Count > 0 && PublicThreatBound(facts, reversed) < ownLife)
        {
            if (turn <= 4 && !hasRemovalInHand && ownLife > 12)
                score += pw.DirtyRatEarlyNoClearHold;
            else if (turn <= 4 && ownLife > 14 && posture != OpponentPosture.Combo)
                score += 18.0;
            else if (!hasRemovalInHand && ownAtk < 5 && posture != OpponentPosture.Combo && ownLife > 14)
                score += 14.0 * holdScale;
        }

        // WC_030 Mutanus & REV_238 Theotar
        if (hasMutanusOrTheotar)
        {
            if (enemy.Hand.Count == 0) score += 10.0 * holdScale;
            else if (enemy.Hand.Count == 1 && turn <= 7) score += 4.0 * holdScale;
        }

        // FP1_030 Loatheb & JAM_034 Speaker Stomper (proactive lock vs Combo!).
        if (hasLoathebOrStomper && ownAtk < 4 && turn <= 6 && enemyLife > 15 && posture != OpponentPosture.Combo)
            score += 5.0 * holdScale;
        if (hasLoathebOrStomperOnBoard && (ownAtk >= 6 || posture == OpponentPosture.Combo))
            score += 5.0 + (posture == OpponentPosture.Combo ? pw.ComboDisruptionBoost : 0.0);

        // LOOT_516 / CORE_LOOT_516 Zola & EX1_144 Shadowstep (hold cleanly when no high-value target exists).
        if (hasBounce && !hasHighFriendly && ownLife > 8)
            score += pw.ZolaNoTargetHold * Math.Max(0.5, holdScale);

        return score;
    }

    // 7. RazaAnduin (Highlander Priest: CFM_020 -> ICC_830 machine-gun Hero Power)
    private static double ScoreRazaAnduin(FairPlayer own, long ownLife, long enemyLife,
        IReadOnlyDictionary<string, int> ownDeck, IReadOnlyList<FairCard> hand, double holdScale)
    {
        double score = 0;
        bool hasRazaInHand = false, hasAnduinInHand = false;
        int cheapCards = 0;
        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            if (c.CardId == "CFM_020") hasRazaInHand = true;
            else if (c.CardId == "ICC_830") hasAnduinInHand = true;
            else if (c.Cost <= 2) cheapCards++;
        }

        bool voidformActive = own.HeroPower != null && own.HeroPower.CardId == "ICC_830p";
        if (voidformActive)
        {
            score += 12.0;
            if (own.HeroPower.Cost == 0)
                score += 8.0 + Math.Min(10.0, cheapCards * 2.5);
            if (enemyLife <= 12) score += 4.0;
        }
        else if (hasAnduinInHand && hasRazaInHand && own.Mana >= 5)
        {
            score += 6.0 * holdScale;
        }
        else if (hasAnduinInHand && ownLife > 14 && ownDeck != null && ownDeck.TryGetValue("CFM_020", out int rc) && rc > 0)
        {
            score += Math.Min(6.0, cheapCards * 1.5) * holdScale;
        }
        return score;
    }

    // 8. MiracleSpellDiscount (Auctioneer / Lynessa / Libram / Sorcerer discount chains)
    private static double ScoreMiracle(FairPlayer own, long ownLife, IReadOnlyList<FairCard> hand, double holdScale)
    {
        double score = 0;
        bool hasEngineInHand = false;
        int cheapSpells = 0, libramReducers = 0;
        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            string cid = c.CardId;
            if (cid == "EX1_095" || cid == "VAC_507") hasEngineInHand = true;
            if (c.Type == CardType.SPELL && c.Cost <= 2) cheapSpells++;
            if (DeckPlaybook.KnownLibramReducers.Contains(cid)) libramReducers++;
        }

        bool engineOnBoard = false;
        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            if ((m.CardId == "EX1_095" || m.CardId == "VAC_507") && Tag(m, GameTag.SILENCED) == 0)
            { engineOnBoard = true; break; }
        }

        if (engineOnBoard)
            score += 10.0 + Math.Min(10.0, cheapSpells * 2.5);
        else if (hasEngineInHand && cheapSpells >= 2 && ownLife > 12)
            score += Math.Min(8.0, cheapSpells * 2.0) * holdScale;

        if (libramReducers > 0)
            score += Math.Min(6.0, libramReducers * 2.5);
        return score;
    }

    // 9. QuestlineTempoBurn (Hunter SW_322, Druid SW_428, Warrior SW_028, Priest SW_433)
    private static double ScoreQuestline(FairPlayer own, long enemyLife, IReadOnlyList<FairCard> hand)
    {
        double score = 0;
        // SW_028 (Raid the Docks) is already natively priced by QuestAssets + StormwindEffects.
        for (int i = 0; i < own.Quests.Count; i++)
        {
            var q = own.Quests[i];
            string qid = q.CardId;
            if (qid != null && (qid.StartsWith("SW_322", StringComparison.Ordinal)
                || qid.StartsWith("SW_428", StringComparison.Ordinal)
                || qid.StartsWith("SW_433", StringComparison.Ordinal)))
            {
                score += Math.Min(6.0, Tag(q, GameTag.QUEST_PROGRESS) * 1.0);
                if (qid.Length > 6) score += 4.0; // Stage 2 or 3 bonus.
            }
        }

        bool tavishActive = HasQuestEffect(own, "SW_322e2");
        if (tavishActive)
        {
            score += 12.0;
            if (enemyLife <= 18) score += 4.0;
        }

        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (!c.Unknown && DeckPlaybook.KnownQuestlineRewards.Contains(c.CardId) && own.Mana >= c.Cost)
                score -= 8.0; // Play completed Questline reward immediately!
        }
        return score;
    }

    // 10. RenoValuePile (Highlander heals, Zephrys, Titans)
    private static double ScoreRenoValue(FairPlayer own, FairPlayer enemy, long ownLife,
        IReadOnlyList<FairCard> hand, BeatdownRole role, PlaybookWeights pw)
    {
        double score = 0;
        bool hasRenoJackson = false, hasZephrys = false;
        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            if (c.CardId == "LOE_011" || c.CardId == "CORE_LOE_011") hasRenoJackson = true;
            else if (c.CardId == "ULD_003") hasZephrys = true;
        }

        if (hasRenoJackson && ownLife > 18 && role != BeatdownRole.Aggressor)
            score += pw.RenoJacksonHold;
        if (hasZephrys && ownLife > 16 && enemy.Board.Count <= 1 && role != BeatdownRole.Aggressor)
            score += 7.0;

        for (int i = 0; i < own.Board.Count; i++)
        {
            string cid = own.Board[i].CardId;
            if (cid == "TTN_960" || cid == "TTN_429" || cid == "TTN_800" || cid == "TTN_858")
                score += 6.0;
        }
        return score;
    }

    // 11. TribalSynergyBoard (Even Shaman Totems, Mech Swarm/Magnetic, Libram Paladin)
    private static double ScoreTribalSynergy(FairPlayer own, IReadOnlyDictionary<string, int> ownDeck, IReadOnlyList<FairCard> hand)
    {
        double score = 0;
        int totemsOnBoard = 0, mechsOnBoard = 0;
        bool hasMechEngineOnBoard = false;
        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            if (m.Unknown || m.Untouchable) continue;
            if (DeckPlaybook.KnownMechEngines.Contains(m.CardId) && Tag(m, GameTag.SILENCED) == 0)
                hasMechEngineOnBoard = true;
            var def = Cards.FromId(m.CardId);
            if (def == null) continue;
            if (def.IsRace(Race.TOTEM)) totemsOnBoard++;
            if (def.IsRace(Race.MECHANICAL)) mechsOnBoard++;
        }

        bool isEvenTotem = ownDeck != null && ownDeck.ContainsKey("GIL_692");
        if (isEvenTotem && totemsOnBoard > 0)
            score += Math.Min(10.0, totemsOnBoard * 2.0);
        if (hasMechEngineOnBoard)
            score += 6.0 + Math.Min(8.0, mechsOnBoard * 2.0);
        else if (mechsOnBoard >= 2)
            score += Math.Min(6.0, mechsOnBoard * 1.5);

        int cheapMechs = 0;
        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown) continue;
            if (c.Type == CardType.MINION && c.Cost <= 3 && Cards.FromId(c.CardId).IsRace(Race.MECHANICAL))
                cheapMechs++;
        }
        if (hasMechEngineOnBoard && cheapMechs > 0)
            score += Math.Min(6.0, cheapMechs * 2.0);
        return score;
    }

    // Zero-node bounded 2-turn combo/burn lethal lookahead executed at start of our next turn post-reply.
    private double EstimateTwoTurnComboScore(FairPlayer own, FairPlayer enemy, long enemyLife,
        IReadOnlyDictionary<string, int> ownDeck, IReadOnlyList<FairCard> hand, PlaybookKind kinds, PlaybookWeights pw)
    {
        bool demonSeedReady = (kinds & PlaybookKind.DemonSeedQuest) != 0 && HasQuestEffect(own, "SW_091t5");
        bool tavishReady = (kinds & PlaybookKind.QuestlineTempoBurn) != 0 && HasQuestEffect(own, "SW_322e2");
        if ((kinds & (PlaybookKind.WaygateSpellChain | PlaybookKind.KaelthasSpellChain
            | PlaybookKind.HolyWrathCombo | PlaybookKind.RazaAnduin)) == 0
            && !demonSeedReady && !tavishReady)
            return 0;

        double boardAtk = 0;
        int spellPower = 0;
        for (int i = 0; i < own.Board.Count; i++)
        {
            var m = own.Board[i];
            spellPower += Math.Max(0, Tag(m, GameTag.SPELLPOWER));
            if (m.CantAttack || m.CantAttackHeroes || m.Untouchable || m.Frozen || m.Attack <= 0) continue;
            if (ZeroDoomed && m.Doomed) continue;
            boardAtk += (double)m.Attack * Math.Max(1, m.AttackLimit);
        }

        double tauntBlock = 0;
        for (int i = 0; i < enemy.Board.Count; i++)
        {
            var m = enemy.Board[i];
            if (m.Taunt && !m.Stealth && !m.Untouchable && !m.Immune)
                tauntBlock += m.Health + (m.DivineShield ? 2 : 0);
        }

        double weaponDmg = (own.Weapon != null && own.Weapon.Durability > 0 && !own.Hero.Frozen && !own.Hero.CantAttackHeroes)
            ? Math.Max(0, own.Weapon.Attack) : 0;
        double attackDmg = Math.Max(0, boardAtk + weaponDmg - tauntBlock);

        int manaLeft = own.Mana;
        double spellBurn = 0;
        int burnSpellsBudgeted = 0;
        int budgetedMask = 0; // Bitmask for first 30 hand cards (no heap allocation).
        for (int i = 0; i < hand.Count; i++)
        {
            var c = hand[i];
            if (c.Unknown || c.Cost > manaLeft) continue;
            if (c.Type == CardType.SPELL)
            {
                int dmg = CardFrequencies.FaceDamage(c.CardId);
                if (dmg > 0)
                {
                    spellBurn += dmg + spellPower;
                    manaLeft -= Math.Max(0, c.Cost);
                    burnSpellsBudgeted++;
                    if (i < 30) budgetedMask |= 1 << i;
                }
            }
        }

        double hpDmg = 0;
        if (own.HeroPower != null && own.HeroPower.Cost <= manaLeft)
        {
            bool isVoidform = own.HeroPower.CardId == "ICC_830p" && own.HeroPower.Cost == 0;
            bool isTavish = HasQuestEffect(own, "SW_322e2");
            if (isVoidform || isTavish)
            {
                // Count only affordable refresh triggers (already-budgeted burn spells once, plus cheapest remaining affordable cards/spells).
                int maxRefreshes = isVoidform ? 3 : 2;
                int refreshes = Math.Min(maxRefreshes, burnSpellsBudgeted);
                int usedMask = budgetedMask;
                int remMana = manaLeft - (isVoidform ? 0 : Math.Max(0, own.HeroPower.Cost));
                while (refreshes < maxRefreshes)
                {
                    int bestIdx = -1;
                    int bestCost = int.MaxValue;
                    for (int i = 0; i < hand.Count && i < 30; i++)
                    {
                        if ((usedMask & (1 << i)) != 0) continue;
                        var c = hand[i];
                        if (c.Unknown) continue;
                        if (isTavish && c.Type != CardType.SPELL) continue;
                        int cost = Math.Max(0, c.Cost);
                        if (cost <= remMana && cost < bestCost) { bestCost = cost; bestIdx = i; }
                    }
                    if (bestIdx < 0) break;
                    usedMask |= 1 << bestIdx;
                    remMana -= bestCost;
                    refreshes++;
                }
                hpDmg = 2.0 * (1 + refreshes);
            }
            else
            {
                hpDmg = CardFrequencies.FaceDamage(own.HeroPower.CardId);
            }
        }

        if (attackDmg + spellBurn + hpDmg >= enemyLife)
            return pw.TwoTurnComboLethalBonus;
        return 0;
    }
}
