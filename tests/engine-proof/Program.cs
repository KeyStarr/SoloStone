using System.Diagnostics;
using System.Reflection;
using HsSim;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Tasks.PlayerTasks;

if (args.Length >= 1 && args[0] == "--boss-ai")
{
    var bosses = DungeonRunBossAiProof.Sweep(args.Length > 1 ? int.Parse(args[1]) : 3, args.Length > 2 ? args[2].Split(',') : null, Console.WriteLine);
    if (bosses.Count == 0 || bosses.Values.Any(tally => tally.Failures.Count > 0 || tally.Fallbacks > 0)) Environment.ExitCode = 1;
    return;
}
if (args.Length >= 1 && args[0] == "--monster-hunt-boss-ai")
{
    MonsterHuntBossAiProof.Run(args.Skip(1).ToArray());
    return;
}
if (args.Contains("--titans-public-collectibles")) { TitansAggregateProof.Inventory(); return; }
if (args.Contains("--titans-aggregate")) { TitansAggregateProof.Mechanics(); return; }
if (args.Contains("--titans-class-wave-a")) { TitansClassWaveAProof.Run(); return; }
if (args.Contains("--ai-frontier-only")) { AiFrontierProof.Run(); return; }
if (args.Contains("--renew-replay")) { Environment.Exit(PinnedReplayEngineProof.Renew(args)); return; }
if (args.Contains("--rerecord-replay")) { Environment.Exit(PinnedReplayEngineProof.Rerecord(args)); return; }
if (args.Contains("--renew-replay-selftest")) { PinnedReplayEngineProof.RenewSelfTest(); return; }
if (args.Contains("--pinned-replays-only")) { PinnedReplayEngineProof.Run(); return; }
if (args.Contains("--canonical-policy-only")) { CanonicalPolicyChecks.Run(); return; }
if (args.Contains("--shadow-trial-only")) { ShadowTrialProof.Run(); return; }
if (args.Contains("--card-facts-only")) { CardFactsProof.Run(); return; }
if (args.Contains("--issue-698")) { StandardSetsProof.Run(selectedProofs: new Action[] { HellraiserProof.Run, UltragigasaurProof.Run, RaptorHeraldProof.Run }); return; }
if (args.Contains("--wild-printings-only")) { WildPrintingProof.Run(); return; }
if (args.Contains("--attack-trigger-cards-only")) { AttackTriggerSweepProof.PositiveControls(); return; }
if (args.Contains("--attack-trigger-inventory-only")) { AttackTriggerSweepProof.Inventory(); return; }
if (args.Contains("--core-card-proofs-only")) { Core2026Proof.CardProofs(); return; }
if (args.Contains("--wrathspike-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { WrathspikeBruteProof.Run }); return; }
if (args.Contains("--scorching-winds-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { ScorchingWindsProof.Run }); return; }
if (args.Contains("--nefarian-only")) { NefarianRisesProof.Run(); return; }
if (args.Contains("--league-revival-only")) { LeagueRevivalProof.Run(); return; }
if (args.Contains("--blackrock-crash-only")) { BlackrockCrashProof.Run(); return; }
if (args.Contains("--brawl-only")) { BrawlProof.Run(); return; }
if (args.Contains("--classic-legacy-fixtures")) { WildSetsProof.RunClassic(); return; }
if (args.Contains("--uldum")) { UldumProof.Run(); return; }
if (args.Contains("--wild-sets-only")) { WildSetsProof.Run(); return; }
if (args.Contains("--wild-greatest-hits")) { WildGreatestHitsProof.Run(); return; }
if (args.Contains("--stormwind-low-risk-only")) { StormwindLowRiskProof.Run(); return; }
if (args.Contains("--barrens-ranked-only")) { BarrensRankedSpellsProof.Run(); return; }
if (args.Contains("--black-temple")) { BlackTempleProof.Run(); return; }
if (args.Contains("--duels-primitives")) { DuelsEnginePrimitivesProof.Run(); return; }
if (args.Contains("--duels-heroes")) { DuelsHeroesProof.Run(); return; }
if (args.Contains("--duels-treasures")) { DuelsTreasuresProof.Run(); return; }
if (args.Contains("--duels-season1")) { DuelsSeason1Proof.Run(); return; }
if (args.Contains("--duels-combos")) { DuelsCombosProof.Run(); return; }
if (args.Contains("--darkmoon")) { DarkmoonFaireProof.Run(); return; }
if (args.Contains("--dragons")) { DragonsProof.Run(); return; }
if (args.Contains("--wild-quick-wins")) { WildQuickWinsProof.Run(); return; }
if (args.Contains("--barrens-battlecries")) { BarrensBattlecriesProof.Run(); return; }
if (args.Contains("--wild-nathria-low-risk")) { WildNathriaLowRiskProof.Run(); return; }
if (args.Contains("--wild-sc-only")) { StarcraftNonStarshipProof.Run(); return; }
if (args.Contains("--early-wild")) { SabberStoneCore.EngineProof.EarlyWildNaxxBrmLoeProof.Run(); EarlyWildGvgProof.Run(); return; }
if (args.Contains("--kraken")) { KrakenOgProof.Run(); KrakenKaraGangsProof.Run(); return; }
if (args.Contains("--tgt-completion")) { TgtCompletionProof.Run(); return; }
if (args.Contains("--mammoth")) { MammothUngoroProof.Run(); MammothIccLootProof.Run(); return; }
if (args.Contains("--raven-dalaran")) { RavenGilBotProof.Run(); RavenTrlDalProof.Run(); return; }
if (args.Contains("--track3"))
{
    foreach (var proof in new Action[] {
        UntouchableBoardProof.Run, UntouchableBoardSourceCheck.Run, CoreCouplingSourceCheck.Run,
        SnapshotSchemaExtensionProof.Run, ChooseOneElusiveProof.Run, HeroPowerSpellpowerProof.Run,
        WindfuryAttackLimitProof.Run, DormantUnifiedRuleProof.Run, DormantRulesProof.Run, GodfreyReturnTaxProof.Run,
        SecretPlayedMinionProof.Run, BreathOfDreamsProof.Run, TwigReplaceProof.Run })
        proof();
    return;
}
if (GroupProofs.TryRun(args, proof => StandardSetsProof.Run(selectedProofs: new[] { proof }), allowUnmatched: true,
    runWildCards: proof => WildSetsProof.Run(proof))) return;
if (args.Length == 2 && args[0] == "--colossal-regression") { ColossalDestinationRegressionProof.Run(args[1]); return; }
if (args.Contains("--yogg-only")) { B18TYoggProof.Run(); return; }
if (args.Contains("--facilities-only")) { GroupProofs.Run(ProofKind.Facility); return; }
if (args.Contains("--nozdormu-newest-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { TimelordNozdormuProof.Run }); return; }
if (args.Contains("--release-meta-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] {
    SparkOfLifeProof.Run, CremateProof.Run, BeastTripwireProof.Run, KindredSpellsProof.Run,
    SolitudeProof.Run, RunedOrbProof.Run }); return; }

if (args.Contains("--held-transform-history-only")) { HeldFormProof.DefinitionResetHistory(); return; }
if (args.Contains("--repeat-lost-target-only")) { RepeatLostTargetProof.Run(); return; }
if (args.Contains("--b13-tag-isolation-only")) { Batch13TagIsolationProof.Run(); return; }

if (args.Contains("--cthun-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] {
    GargantuanSlithererProof.Run, DarkDeaconProof.Run, SpawnOfCthunProof.Run, TentacleLashProof.Run, WatchOverProof.Run }); return; }

if (args.FirstOrDefault() == "--discover-real-regressions-only") { DiscoverRealProof.RunRegressions(args.ElementAtOrDefault(1)); return; }
if (args.Contains("--discover-real-only")) { DiscoverRealProof.Run(); return; }
if (args.Contains("--discover-real-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { HellraiserProof.Run, FrameJobProof.Run, AncientAugurProof.Run, InspectorMurlocHolmesProof.Run, WaveshapingProof.Run, FuturisticForefatherProof.Run, CommanderGeddonProof.Run, ReloadProof.Run }); return; }

if (args.Contains("--murozond-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { Unpinned_EndtimeMurozondProof.Run }); return; }
if (args.Contains("--turn-queue-only")) { TurnQueueProof.Run(); return; }
if (args.FirstOrDefault() == "--dec20-card-rules") { Dec20CardRulesProof.Run(args.ElementAtOrDefault(1)); return; }
if (args.Contains("--match-softlocks-only")) { MatchSoftlockProof.Run(); return; }
if (args.Contains("--cast-twice-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { Unpinned_TyrandeProof.Run, Unpinned_TherazanetheEarthmotherProof.Run, Unpinned_EfflorescenceProof.Run, Unpinned_NirioftheCraterProof.Run, Unpinned_SinestraProof.Run, Unpinned_BreakoutArchitectProof.Run, Unpinned_ElderWordForesightProof.Run, Unpinned_ElderWordManifestProof.Run, Unpinned_ElderWordFlayProof.Run }); return; }
if (args.Length == 2 && args[0] == "--pool-init-order-child") { PoolInitOrderProof.Child(args[1]); return; }
if (args.Contains("--costmemory-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] {
    Unpinned_MarchToWarProof.Run, Unpinned_PicklockProof.Run, Unpinned_GronnGiantProof.Run, Unpinned_WizenedTruthseekerProof.Run,
    Unpinned_AlarashiProof.Run, Unpinned_FranticForgerProof.Run, Unpinned_CaliaMenethilProof.Run, Unpinned_UlfarProof.Run, Unpinned_VyranothProof.Run }); return; }
if (args.Contains("--costmemory-only")) { CostMemoryProof.Run(); return; }
if (args.Length == 2 && args[0] == "--costmemory-lifecycle") {
    foreach (bool history in new[] { true, false }) {
        if (args[1] == "transform") CostMemoryProof.DefinitionChanges(history);
        else if (args[1] == "backward") CostMemoryProof.BackwardMovement(history);
        else throw new ArgumentException("unknown cost memory lifecycle proof");
    }
    return;
}
if (args.Contains("--b13-only"))
{
    SpellHealingProof.Run();
    StandardSetsProof.Run(selectedProofs: new Action[] { ArchmageKalecProof.Run, BattlefieldBlasterProof.Run,
        EldritchTentaclesProof.Run, CleansingClericProof.Run, RubySanctumProof.Run, WiltedShadowProof.Run, LightcallerProof.Run });
    return;
}


if (args.Contains("--pool-init-order-only")) { PoolInitOrderProof.Run(); return; }

if (args.Contains("--lifesteal-unblocked-only"))
{
    StandardSetsProof.Run(lifestealUnblockedOnly: true);
    if (args.Length == 3 && args[1] == "--evidence") PoolProofEvidence.Write(args[2]);
    return;
}

if (args.Contains("--b13-secrets-only"))
{
    StandardSetsProof.Run(selectedProofs: new Action[] { Unpinned_VioletTreasuregillProof.Run,
        Unpinned_AstralMediatorProof.Run, Unpinned_TricksyImproviserProof.Run, Unpinned_FacelessEnigmaProof.Run });
    return;
}

if (args.Contains("--auto-cast-only")) { AutomaticCastProof.Run(); return; }
if (args.Contains("--auto-cast-repeat-only")) { AutomaticCastRepeatProof.Run(); return; }

if (args.Contains("--payloads-only")) { PayloadRulesProof.Run(); return; }
if (args.Contains("--payload-bashana-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { BashanaRunetotemProof.Run }); return; }
if (args.Contains("--bound-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { BashanaRunetotemProof.Run, ClutchOfCorruptionProof.Run, EntomologistToruProof.Run, CataclysmProofs.Run, EmeraldDreamProofs.Run }); return; }
if (args.Contains("--payload-egg-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { ClutchOfCorruptionProof.Run }); return; }
if (args.Contains("--payload-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { BashanaRunetotemProof.Run, ClutchOfCorruptionProof.Run, TimewayWardenProof.Run, IsorathProof.Run, TrickySatyrProof.Run, KeeperOfFlameProof.Run, TolvirCarverProof.Run, IridaSinseekerProof.Run, EntomologistToruProof.Run }); return; }

if (args.Contains("--companion-only")) { CompanionProof.Run(); BasicHeroPowerProof.Run(); return; }
if (args.Contains("--companion-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] {
    Unpinned_TamePetProof.Run, Unpinned_MigratingElekkProof.Run, Unpinned_RoamFreeProof.Run,
    Unpinned_BroodchamberTunnelerProof.Run, Unpinned_AqirSwarmerProof.Run, Unpinned_IncubateProof.Run }); return; }

if (args.Contains("--moon-only")) { BlessingOfTheMoonProof.Run(); return; }
if (args.Contains("--pool-filter-only")) { OfflinePoolFilterProof.Run(); return; }

if (args.Length == 2 && args[0] == "--rewind-child") { RewindProof.Child(args[1]); return; }
if (args.Contains("--rewind-retry-discount-only")) { RewindProof.KarovClocksworthAfterExpiredTax(); RewindProof.ClocksworthCopiedRecipe(); return; }
if (args.Contains("--rewind-smoke-only")) { StandardSetsProof.Run(rewindSmokeOnly: true); return; }
if (args.Length >= 1 && args[0] == "--rewind-round-two") { RewindProof.RunRoundTwo(args.ElementAtOrDefault(1)); return; }
if (args.Contains("--rewind-only")) { RewindProof.Run(); return; }
if (args.Length >= 1 && args[0] == "--rewind-reports") { RewindProof.ReportRegressions(args.ElementAtOrDefault(1)); return; }
if (args.Contains("--rewind-cards-only")) { StandardSetsProof.Run(rewindOnly: true); return; }
if (args.Contains("--clone-only")) { CloneProof.Run(); return; }
if (args.Contains("--time-travel-s2-only")) { StandardSetsProof.Run(timeTravelS2Only: true); return; }
if (args.Length > 0 && args[0] == "--split-effects-only") { SplitEffectProof.Run(args.Length > 1 ? args[1] : null); return; }

if (args.Contains("--pool-caches-only")) { PoolCacheIsolationProof.Run(); return; }
if (args.Contains("--discover-flat-only")) { DiscoverFlatWeightProof.Run(); return; }
if (args.Contains("--match-random-pools-only")) { MatchRandomPoolProof.Run(); return; }
if (args.Contains("--match-random-regressions-only")) { MatchRandomRegressionProof.Run(); return; }
if (args.Contains("--match-random-percard-only")) { MatchRandomSamplerProof.PerCardOnly(); return; }
if (args.Length >= 1 && args[0] == "--match-random-sampler-only") { MatchRandomSamplerProof.Run(args.Skip(1).ToArray()); return; }
if (args.Length == 2 && args[0] == "--pool-criteria-child") { PoolCacheIsolationProof.CriteriaChild(int.Parse(args[1])); return; }
if (args.Contains("--b13-forced-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { MythicalTerrorProof.Run, RampagingHoundProof.Run, IllidariInquisitorProof.Run, WarmaulChallengerProof.Run, TREEEESProof.Run, HighCultistHerennProof.Run, HoundsOfFuryProof.Run, BefuddledSummonerProof.Run, AnkylodonProof.Run }); return; }
if (args.Contains("--enemy-board-copy-only")) { EnemyBoardCopyProof.Run(); return; }
if (args.Contains("--forced-attack-only")) { ForcedAttackBudgetProof.Run(); return; }
if (args.Contains("--poisonous-only")) { PoisonousDamageProof.Run(); return; }
if (args.Contains("--targeting-only")) { TargetingRulesProof.Run(); return; }
if (args.Contains("--untouchable-only"))
{
    var untouchableFailures = new List<string>();
    foreach (var step in new Action[] { UntouchableBoardProof.Run, UntouchableBoardSourceCheck.Run })
        try { step(); } catch (Exception e) { untouchableFailures.Add(e.Message); }
    if (untouchableFailures.Count != 0) throw new Exception(string.Join("\n", untouchableFailures));
    return;
}
if (args.Contains("--history-display-only")) { HistoryDisplayFairViewProof.Run(); return; }
if (args.Contains("--reprint-identity-only")) { ReprintIdentityProof.Run(); ReprintIdentitySourceCheck.Run(); return; }
if (args.Contains("--floop-taunt-only")) { FloopTauntProof.Run(); return; }
if (args.Contains("--catrina-only")) { CatrinaMuerteProof.Run(); return; }
if (args.Contains("--weapon-keywords-only")) { WeaponKeywordProof.Run(); return; }
if (args.Contains("--weapon-damage-only")) { DamageWeaponTaskProof.Run(); return; }

if (args.Contains("--outcast-only")) { OutcastProof.Run(); return; }
if (args.Contains("--outcast-cards-only")) { StandardSetsProof.Run(outcastOnly: true); return; }
if (args.Length == 2 && args[0] == "--spell-decision-child") { DecisionSpellProof.Child(args[1]); return; }
if (args.Contains("--decisions-only")) { DecisionProof.Run(false); return; }
if (args.Contains("--spell-decisions-only")) { IndirectSpellProof.Run(); DecisionSpellProof.Run(); return; }
if (args.Contains("--terminal-spell-only")) { DecisionSpellProof.TerminalBetweenChoices(); return; }
if (args.Contains("--lethal-spell-only")) { DecisionSpellProof.LethalDeathCleanup(args.Contains("--discover"), args.Contains("--pending")); return; }
if (args.Contains("--full-hand-twinspell-only")) { DecisionSpellProof.FullHandTwinspell(); return; }
if (args.Contains("--selectors-only")) { StandardSetsProof.Run(selectorsOnly: true); return; }
if (args.Contains("--rewind-s1-only")) { StandardSetsProof.Run(rewindSliceOnly: true); return; }
if (args.Length == 2 && args[0] == "--history-display-child") { HistoryHandDisplayProof.Child(args[1]); return; }
if (args.Length == 2 && args[0] == "--history-child") { HistoryHandDisplayProof.Register(); HistorySnapshotProof.Child(args[1]); return; }
if (args.Contains("--history-only")) { HistoryFactsProof.Run(); return; }
if (args.Contains("--achievement-history-only")) { AchievementHistoryProof.Run(); return; }
if (args.Contains("--achievement-evaluator-only")) { AchievementEvaluatorProof.Run(); return; }
if (args.Contains("--cost-only")) { CostMemoryProof.Run();
CostRulesProof.Run(); CostPaymentProof.Run(); CostCopySnapshotProof.Run(); CostCompositionProof.Run(); return; }

if (args.Contains("--locations-only")) { LocationProofs.Run(); return; }
if (args.Contains("--dark-gift-behaviour-only")) { DarkGiftBehaviourProof.Run(); return; }
if (args.Contains("--dark-gifts-only")) { DarkGiftProof.Run(); DarkGiftBehaviourProof.Run(); return; }
if (args.Contains("--pool-pilots-only")) { StandardSetsProof.Run(poolPilotsOnly: true); return; }
if (args.Contains("--pool-pilot-decks-only")) { PoolPilotDeckProof.Run(); return; }

if (args.Length == 1 && args[0] == "--quest-nonrepeatable") { QuestSnapshotProof.Nonrepeatable(); return; }
if (args.Length == 2 && args[0] == "--quest-nonrepeatable-child") { QuestSnapshotProof.NonrepeatableChild(args[1]); return; }
if (args.Length == 2 && args[0] == "--quest-child") { QuestSnapshotProof.Child(args[1]); return; }
if (args.Contains("--quests-only")) { QuestLifecycleProof.Run(); QuestOpeningProof.Run(); QuestSnapshotProof.Run(); return; }
if (args.Length == 2 && args[0] == "--pool-evidence")
{
    // The pool evidence needs the client export anyway; the Past variety receipts come from its client-tier scenarios (#40).
    ClientExport.ClientTier = true;
    CoreReprintsProof.Run();
    Core2026Proof.CardProofs();
    StandardSetsProof.Run();
    ForestLordCenariusProof.Run();
    LegacyPoolEligibilityProof.Run();
    PoolProofEvidence.Write(args[1]);
    return;
}

if (args.Contains("--legacy-pools-cold-child"))
{
    OfflinePoolLegacyCompatibilityProof.ColdStartChild();
    return;
}

HistoryHandDisplayProof.Register();

if (args.Length == 2 && args[0] == "--card-state-round3") { CardStateRound3Proof.Run(args[1]); return; }

if (args.Length == 2 && args[0] == "--card-state-restore-child") { DormantRulesProof.RestoreChild(args[1]); return; }
if (args.Length == 2 && args[0] == "--card-state-child") { HandProgressRulesProof.Child(args[1]); return; }
if (args.Contains("--card-state-only")) { CardStateRound3Proof.Run(); DormantRulesProof.Run(); TemporaryRulesProof.Run(); ShatterRulesProof.Run(); HandProgressRulesProof.Run(); return; }
if (args.Contains("--shatter-draw-only")) { ShatterRulesProof.Run(); DrawEventProof.Run(); HolyBolaProof.Run(); return; }

if (args.Length == 2 && args[0] == "--offline-pool-snapshot-child")
{
    OfflinePoolSnapshotProof.Child(args[1]);
    return;
}

if (args.Contains("--offline-pool-persistence-only"))
{
    OfflinePoolSnapshotProof.Run();
    OfflinePoolReplayProof.Run();
    return;
}

if (args.Contains("--offline-pool-admission-only")) { OfflinePoolAdmissionProof.Run(); return; }
if (args.Contains("--window-admission-regressions-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { KarovtheBrokenProof.Run }); B18Autoplay2Proof.Run(); return; }
if (args.Contains("--offline-pool-eligibility-only")) { OfflinePoolEligibilityProof.Run(); return; }

if (args.Contains("--offline-pool-decisions-only")) { OfflinePoolDecisionProof.Run(); return; }

if (args.Contains("--offline-pools-only"))
{
    PoolPilotDeckProof.Run();
    OfflinePoolAdmissionProof.Run();
    OfflinePoolEligibilityProof.Run();
    OfflinePoolFilterProof.Run();
    OfflinePoolSamplingProof.Run();
    OfflinePoolManifestProof.Run();
    OfflinePoolDecisionProof.Run();
    OfflinePoolSnapshotProof.Run();
    OfflinePoolReplayProof.Run();
    LegacyPoolEligibilityProof.Run();
    OfflinePoolLegacyCompatibilityProof.Run();
    return;
}

if (args.Contains("--multiaura-only"))
{
    MultiAuraCleanupProof.Run();
    return;
}

if (args.Contains("--hero-immune-only"))
{
    HeroImmuneTargetingProof.Run();
    return;
}

if (args.Contains("--keywords-cfa-only"))
{
    ColossalProof.Run();
    FabledProof.Run();
    return;
}

if (args.Contains("--herald-only"))
{
    HeraldProof.Run();
    return;
}

if (args.Contains("--cross-class-only"))
{
    CrossClassPlayabilityProof.Run(args.Contains("--keywords"));
    return;
}

if (args.Contains("--titans-magnetic-only")) { TitansMagneticProof.Run(); return; }
if (args.Contains("--titans-wave-two")) { TitansCardWaveTwoProof.Run(); return; }
if (args.Contains("--titans-wave-three")) { TitansCardWaveThreeProof.Run(); return; }
if (args.Contains("--titans-wave-four")) { TitansCardWaveFourProof.Run(); return; }
if (args.Contains("--conductivity-only")) { TitansConductivityProof.Run(); return; }
if (args.Contains("--titans-druid-paladin")) { TitansDruidPaladinProof.Run(); return; }
if (args.Contains("--plague-only")) { TitansPlagueProof.Run(); return; }
if (args.Contains("--titans-neutral-discover")) { TitansNeutralDiscoverProof.Run(); return; }
if (args.Contains("--titans-wave-one")) { TitansCardWaveOneProof.Run(); return; }
if (args.Contains("--native-titans-only")) { NativeTitansProof.Run(); return; }
if (args.Contains("--forge-only")) { ForgeProof.Run(); return; }

if (args.Contains("--prepare-only"))
{
    PrepareProof.Run();
    return;
}

if (args.Contains("--bronze-only")) { BlessingOfTheBronzeProof.Run(); return; }

if (args.Contains("--imbue-only"))
{
    ImbueProof.Run();
    return;
}

if (args.Contains("--hero-shield-only"))
{
    HeroDivineShieldProof.Run();
    return;
}
if (args.Contains("--lifesteal-only"))
{
    LifestealArmorProof.Run();
    SpellHealingProof.Run();
    return;
}
if (args.Contains("--silence-health-only"))
{
    SilenceAuraHealthProof.Run();
    return;
}

if (args.Length == 2 && args[0] == "--cenarius-child")
{
    ForestLordCenariusProof.Child(args[1]);
    return;
}

if (args.Length == 2 && args[0] == "--effects-child")
{
    EffectFrameProof.Child(args[1]);
    return;
}

if (args.Contains("--races-only"))
{
    MultipleMinionTypesProof.Run();
    return;
}

if (args.Contains("--copy-timing-only"))
{
    CopyInitializationProof.Run();
    return;
}

if (args.Contains("--cenarius-only"))
{
    ForestLordCenariusProof.Run();
PlayerDecisionProof.Run();
    return;
}

if (args.Contains("--effect-frames-only"))
{
    EffectFrameProof.Run();
    return;
}

if (args.Length == 2 && args[0] == "--player-decision-child") { PlayerDecisionProof.Child(args[1]); return; }

if (args.Contains("--player-decision-only")) { PlayerDecisionProof.Run(); return; }

if (args.Contains("--effect-context-only"))
{
    EffectContextProof.Run(args.Contains("--full"));
    return;
}

if (args.Contains("--resolution-only"))
{
    ResolutionProof.Run(args.Contains("--full"));
    return;
}

if (args.Contains("--events-only"))
{
    EventDispatchProof.Run();
    EventTraceProof.Run();
    return;
}

if (args.Contains("--silence-keywords-only"))
{
    SilenceValueProof.Run();
    SilenceKeywordsProof.Run();
    SilenceCantAttackProof.Run();
    return;
}

if (args.Contains("--attack-options-only"))
{
    BrassknuckleBrawlerProof.Run();
    MantidPrecursorProof.Run();
    DevilsaurMaskProof.Run();
    HerbivoreAssistantProof.Run();
    ScorchingObserverProof.Run();
    MotherDuckProof.Run();
    EpochStalkerProof.Run();
    SoldieroftheInfiniteProof.Run();
    Console.WriteLine("PASS attack options: eight card proofs; fresh/older; silence; clone/snapshot");
    return;
}

if (args.Contains("--tokenmeta-cards-only"))
{
    StandardSetsProof.Run(selectedProofs: new Action[] { ArmyOfTheDeadProof.Run, BattlefieldNecromancerProof.Run, BoneguardCommanderProof.Run });
    return;
}

if (args.Contains("--tokenmeta-only"))
{
    TokenMetadataProof.Run();
    return;
}

if (args.Contains("--bonus-review-only")) { BonusCopyRegressionProof.Run(); return; }

if (args.Contains("--bonus-cards-only")) { StandardSetsProof.Run(selectedProofs: new Action[] { StoryOfGalvadonProof.Run, TyrannogillProof.Run, ShadowsOfYesterdayProof.Run, FrontlineIronbornProof.Run, DreamboundRaptorProof.Run, VioletPunisherProof.Run, StranglevineProof.Run, TwistedMonstrosityProof.Run }); return; }
if (args.Contains("--ignis-battlecry-only")) { IgnisBattlecryProof.Run(); return; }
if (args.Contains("--ignis-weapons-only")) { IgnisWeaponProof.Run(); return; }
if (args.Contains("--bonus-effects-only")) { BonusEffectsProof.Run(); return; }

if (args.Contains("--standard-sets-only"))
{
    StateTaskListDeterminismProof.Run();
    Batch13TagIsolationProof.Run();
    ForcedAttackBudgetProof.Run();
    BonusEffectsProof.Run();
    EnemyBoardCopyProof.Run();
    DarkGiftProof.Run();
    DarkGiftBehaviourProof.Run();
    StandardSetsProof.Run();
    if (args.Length == 3 && args[1] == "--evidence") PoolProofEvidence.Write(args[2]);
    return;
}

if (args.Contains("--core-reprints-only"))
{
    CoreReprintsProof.Run();
Core2026Proof.Run();
    return;
}

if (args.Length == 2 && args[0] == "--snapshot-child")
{
    SnapshotProof.Child(args[1]);
    return;
}

if (args.Contains("--snapshot-only"))
{
    SnapshotProof.Run(args.Contains("--full"));
    return;
}

if (args.Contains("--clone-benchmark"))
{
    CloneProof.Benchmark();
    return;
}

if (args.Contains("--dk-only"))
{
    ClassHeroesProof.Run();
    DeathKnightRulesProof.Run();
    CorpseProof.Run();
    return;
}

if (args.Contains("--class-heroes-only"))
{
    ClassHeroesProof.Run();
    return;
}
// Legacy handlers above own their flags; only this aggregate continues into the default suite.
if (GroupProofs.TryRun(args.Where(arg => arg != "--after-admission-only").ToArray())) return;
#if CLIENT_TRANSPORT
// The engine-proof-client suite runs only what needs your client (ClientTier.cs); the default suite below is engine-proof.
ClientTier.Run();
return;
#endif
bool full = args.Contains("--full");
bool afterAdmissionOnly = args.Contains("--after-admission-only");
bool showTimings = args.Contains("--timings");
int workers = ParseWorkers(args);
(int SliceIndex, int SliceTotal)? slice = ParseSlice(args);
string provenOut = ParseOptionValue(args, "--proven-out");

var proofs = new List<(string Name, int Weight, Action Run)>();
if (!afterAdmissionOnly)
{
    proofs.Add(("AutomaticCast", 5, AutomaticCastProof.Run));
    proofs.Add(("AutomaticCastRepeat", 5, AutomaticCastRepeatProof.Run));
    proofs.Add(("Companion", 5, CompanionProof.Run));
    proofs.Add(("BasicHeroPower", 5, BasicHeroPowerProof.Run));
    proofs.Add(("Rewind", 10, () => RewindProof.Run()));
    proofs.Add(("SplitEffect", 10, () => SplitEffectProof.Run()));
    proofs.Add(("CardStateRound3", 5, () => CardStateRound3Proof.Run()));
    proofs.Add(("DormantRules", 5, DormantRulesProof.Run));
    proofs.Add(("TemporaryRules", 5, TemporaryRulesProof.Run));
    proofs.Add(("CostMemory", 10, CostMemoryProof.Run));
    proofs.Add(("CostRules", 5, CostRulesProof.Run));
    proofs.Add(("CostPayment", 5, CostPaymentProof.Run));
    proofs.Add(("CostCopySnapshot", 5, CostCopySnapshotProof.Run));
    proofs.Add(("CostComposition", 5, CostCompositionProof.Run));
    proofs.Add(("LocationProofs", 10, LocationProofs.Run));
    proofs.Add(("DarkGift", 5, DarkGiftProof.Run));
    proofs.Add(("DarkGiftBehaviour", 5, DarkGiftBehaviourProof.Run));
    proofs.Add(("PoolPilotDeck", 5, PoolPilotDeckProof.Run));
    proofs.Add(("OfflinePoolAdmission", 5, OfflinePoolAdmissionProof.Run));
}

proofs.AddRange(new (string Name, int Weight, Action Run)[]
{
    ("OfflinePoolEligibility", 5, OfflinePoolEligibilityProof.Run),
    ("OfflinePoolFilter", 5, OfflinePoolFilterProof.Run),
    ("OfflinePoolSampling", 5, OfflinePoolSamplingProof.Run),
    ("OfflinePoolManifest", 5, OfflinePoolManifestProof.Run),
    ("OfflinePoolDecision", 5, OfflinePoolDecisionProof.Run),
    ("OfflinePoolSnapshot", 5, OfflinePoolSnapshotProof.Run),
    ("OfflinePoolReplay", 5, OfflinePoolReplayProof.Run),
    ("LegacyPoolEligibility", 5, LegacyPoolEligibilityProof.Run),
    ("OfflinePoolLegacyCompatibility", 5, OfflinePoolLegacyCompatibilityProof.Run),
    ("PoolCacheIsolation", 5, PoolCacheIsolationProof.Run),
    ("DiscoverFlatWeight", 5, DiscoverFlatWeightProof.Run),
    ("MatchRandomPool", 5, MatchRandomPoolProof.Run),
    ("GenerationBans", 5, GenerationBansProof.Run),
    ("MatchRandomRegression", 5, MatchRandomRegressionProof.Run),
    ("MatchRandomSampler", 10, () => MatchRandomSamplerProof.Run(quick: true)),
    ("PoolInitOrder", 10, PoolInitOrderProof.Run),
    ("RngAndCloneIsolation", 10, RunRngAndCloneIsolationProofs),
    ("DeathAuraTiming", 5, DeathAuraTimingProof.Run),
    ("NefarianRises", 5, NefarianRisesProof.Run),
    ("LeagueRevival", 5, LeagueRevivalProof.Run),
    ("BlackrockCrash", 5, BlackrockCrashProof.Run),
    ("Brawl", 5, BrawlProof.Run),
    ("PoisonousDamage", 5, PoisonousDamageProof.Run),
    ("TargetingRules", 5, TargetingRulesProof.Run),
    ("UntouchableBoard", 5, UntouchableBoardProof.Run),
    ("UntouchableBoardSourceCheck", 5, UntouchableBoardSourceCheck.Run),
    ("HistoryDisplayFairView", 5, HistoryDisplayFairViewProof.Run),
    ("ReprintIdentity", 5, ReprintIdentityProof.Run),
    ("ReprintIdentitySourceCheck", 5, ReprintIdentitySourceCheck.Run),
    ("DamageWeaponTask", 5, DamageWeaponTaskProof.Run),
    ("WeaponKeyword", 5, WeaponKeywordProof.Run),
    ("MultiAuraCleanup", 5, MultiAuraCleanupProof.Run),
    ("DrawEvent", 5, DrawEventProof.Run),
    ("DiscoverReal", 15, DiscoverRealProof.Run),
    ("ClassHeroes", 5, ClassHeroesProof.Run),
    ("DeathKnightRules", 5, DeathKnightRulesProof.Run),
    ("Corpse", 5, CorpseProof.Run),
    ("TokenMetadata", 5, TokenMetadataProof.Run),
    ("CardFacts", 5, CardFactsProof.RunWithoutClient),
    ("WildPrinting", 5, WildPrintingProof.Run),
    ("CoreReprints", 45, CoreReprintsProof.Run),
    ("Core2026", 5, Core2026Proof.Run),
    ("ForcedAttackBudget", 2, ForcedAttackBudgetProof.Run),
    ("IgnisWeapon", 2, IgnisWeaponProof.Run),
    ("IgnisBattlecry", 2, IgnisBattlecryProof.Run),
    ("BonusEffects", 2, BonusEffectsProof.Run),
    ("EnemyBoardCopy", 2, EnemyBoardCopyProof.Run),
    ("Uldum", 10, UldumProof.Run),
    ("WildSets", 26, () => WildSetsProof.Run()),
    ("WildGreatestHits", 10, WildGreatestHitsProof.Run),
    ("BlackTemple", 10, BlackTempleProof.Run),
    ("DuelsEnginePrimitives", 10, DuelsEnginePrimitivesProof.Run),
    ("DuelsHeroes", 10, DuelsHeroesProof.Run),
    ("DuelsTreasures", 10, DuelsTreasuresProof.Run),
    ("DuelsSeason1", 10, DuelsSeason1Proof.Run),
    ("DuelsCombos", 10, DuelsCombosProof.Run),
    ("DarkmoonFaire", 15, DarkmoonFaireProof.Run),
    ("Dragons", 10, DragonsProof.Run),
    ("WildQuickWins", 10, WildQuickWinsProof.Run),
    ("BarrensBattlecries", 10, BarrensBattlecriesProof.Run),
    ("StormwindLowRisk", 10, StormwindLowRiskProof.Run),
    ("WildNathriaLowRisk", 10, WildNathriaLowRiskProof.Run),
    ("BarrensRankedSpells", 10, BarrensRankedSpellsProof.Run),
    ("EarlyWildNaxxBrmLoe", 10, SabberStoneCore.EngineProof.EarlyWildNaxxBrmLoeProof.Run),
    ("EarlyWildGvg", 10, EarlyWildGvgProof.Run),
    ("KrakenOg", 10, KrakenOgProof.Run),
    ("KrakenKaraGangs", 10, KrakenKaraGangsProof.Run),
    ("TgtCompletion", 10, TgtCompletionProof.Run),
    ("MammothUngoro", 10, MammothUngoroProof.Run),
    ("MammothIccLoot", 10, MammothIccLootProof.Run),
    ("RavenGilBot", 10, RavenGilBotProof.Run),
    ("RavenTrlDal", 10, RavenTrlDalProof.Run),
    ("QuestLifecycle", 10, QuestLifecycleProof.Run),
    ("QuestOpening", 5, QuestOpeningProof.Run),
    ("QuestSnapshot", 5, QuestSnapshotProof.Run),
    ("CopyInitialization", 5, CopyInitializationProof.Run),
    ("DungeonRunPresentation", 10, DungeonRunPresentationProof.Run),
    ("PayloadRules", 5, PayloadRulesProof.Run),
    ("Imbue", 5, ImbueProof.Run),
    ("SilenceValue", 5, SilenceValueProof.Run),
    ("SilenceKeywords", 5, SilenceKeywordsProof.Run),
    ("SilenceCantAttack", 5, SilenceCantAttackProof.Run),
    ("FloopTaunt", 5, FloopTauntProof.Run),
    ("CatrinaMuerte", 5, CatrinaMuerteProof.Run),
    ("Clone", 5, CloneProof.Run),
    ("EventTrace", 5, EventTraceProof.Run),
    ("EventDispatch", 5, EventDispatchProof.Run),
    ("Decision", 28, () => DecisionProof.Run(full)),
    ("Snapshot", 60, () => SnapshotProof.Run(full)),
    ("Resolution", 6, () => ResolutionProof.Run(full)),
    ("EffectFrame", 5, EffectFrameProof.Run),
    ("IndirectSpell", 5, IndirectSpellProof.Run),
    ("DecisionSpell", 5, DecisionSpellProof.Run),
    ("TurnQueue", 5, TurnQueueProof.Run),
    ("MatchSoftlock", 10, MatchSoftlockProof.Run),
    ("Dec20CardRules", 10, () => Dec20CardRulesProof.Run()),
    ("ForestLordCenarius", 5, ForestLordCenariusProof.Run),
    ("PlayerDecision", 5, PlayerDecisionProof.Run),
    ("EffectContext", 25, () => EffectContextProof.Run(full)),
    ("HeroDivineShield", 5, HeroDivineShieldProof.Run),
    ("LifestealArmor", 5, LifestealArmorProof.Run),
    ("SilenceAuraHealth", 5, SilenceAuraHealthProof.Run),
    ("HeroImmuneTargeting", 5, HeroImmuneTargetingProof.Run),
    ("MultipleMinionTypes", 5, MultipleMinionTypesProof.Run),
    ("ShatterRules", 5, ShatterRulesProof.Run),
    ("HandProgressRules", 5, HandProgressRulesProof.Run),
    ("SplitEffectHandProgress", 5, () => SplitEffectProof.Run("hand-progress")),
    ("SplitEffectWeaponBattlecry", 5, () => SplitEffectProof.Run("weapon-battlecry")),
    ("Herald", 5, HeraldProof.Run),
    ("CrossClassPlayability", 72, () => CrossClassPlayabilityProof.Run(keywordOnly: false)),
    ("Colossal", 10, ColossalProof.Run),
    ("Fabled", 5, FabledProof.Run),
    ("Forge", 10, ForgeProof.Run),
    ("TitansCardWaveOne", 10, TitansCardWaveOneProof.Run),
    ("TitansMagnetic", 5, TitansMagneticProof.Run),
    ("TitansCardWaveTwo", 10, TitansCardWaveTwoProof.Run),
    ("TitansCardWaveThree", 10, TitansCardWaveThreeProof.Run),
    ("TitansCardWaveFour", 10, TitansCardWaveFourProof.Run),
    ("TitansConductivity", 5, TitansConductivityProof.Run),
    ("TitansDruidPaladin", 10, TitansDruidPaladinProof.Run),
    ("TitansClassWaveA", 10, TitansClassWaveAProof.Run),
    ("NativeTitans", 10, NativeTitansProof.Run),
    ("TitansPlague", 5, TitansPlagueProof.Run),
    ("TitansNeutralDiscover", 5, TitansNeutralDiscoverProof.Run),
    ("Prepare", 5, PrepareProof.Run),
    ("Outcast", 5, OutcastProof.Run),
    ("StateTaskListDeterminism", 10, StateTaskListDeterminismProof.Run),
    ("HistoryFacts", 10, HistoryFactsProof.Run),
    ("CanonicalPolicy", 10, CanonicalPolicyChecks.Run),
    ("ShadowTrial", 25, ShadowTrialProof.Run),
    ("AiFrontier", 25, AiFrontierProof.Run),
    ("PinnedReplayEngine", 15, PinnedReplayEngineProof.Run),
    ("PinnedReplayRenewSelfTest", 5, PinnedReplayEngineProof.RenewSelfTest),
    ("ElekkAndWeaponDeath", 5, ElekkAndWeaponDeathProof.Run),
});

var allProofs = proofs.Select(p => (p.Name, p.Weight, IsStandardSets: false, p.Run)).ToList();
if (slice == null && workers == 1)
    allProofs.Add(("StandardSets", 660, true, () => StandardSetsProof.Run()));
else
    allProofs.AddRange(StandardSetsProof.Units().Select(u => (u.Name, u.Weight, true, u.Run)));

if (slice == null && workers > 1)
{
    int sliceCount = Math.Min(workers, allProofs.Count);
    Environment.ExitCode = RunSlicesInParallel(sliceCount, full, afterAdmissionOnly, showTimings);
    return;
}

var selected = slice is { } s ? SelectSlice(allProofs, s.SliceIndex, s.SliceTotal) : allProofs;
var timings = showTimings ? new List<(string Name, double Seconds)>() : null;
// A failed proof does not stop the run: the others still run, and every failure is listed at the end, where the tail of the log
// that run.py and CI print shows it. A failure can leave shared state behind that fails a later proof too, so read the first one first.
var failedProofs = new List<(string Name, Exception Error)>();
void RunProof(string name, Action run)
{
    var sw = showTimings ? Stopwatch.StartNew() : null;
    try { run(); }
    catch (Exception error)
    {
        failedProofs.Add((name, error));
        Console.WriteLine($"FAIL {name}: {error}");
        StandardSetsProof.ForgetFailures();
    }
    if (sw != null) timings!.Add((name, sw.Elapsed.TotalSeconds));
}
// Run non-StandardSets proofs first, then unconditionally reset StandardSetsProof state so earlier proofs
// (e.g. OfflinePoolAdmissionProof or Core2026Proof) can never leak ProvenIds/Failures into --proven-out.
foreach (var entry in selected.Where(e => !e.IsStandardSets))
    RunProof(entry.Name, entry.Run);
StandardSetsProof.Reset();
foreach (var entry in selected.Where(e => e.IsStandardSets))
    RunProof(entry.Name, entry.Run);
if (!string.IsNullOrEmpty(provenOut))
    StandardSetsProof.WriteProvenIds(provenOut);
ClientExport.PrintSkips();
if (timings != null)
{
    Console.WriteLine("--- Top proof timings ---");
    foreach (var t in timings.OrderByDescending(x => x.Seconds).Take(25))
        Console.WriteLine($"  {t.Seconds,6:F2}s  {t.Name}");
}
if (failedProofs.Count > 0)
{
    PrintFailedProofs(failedProofs.Select(f => $"{f.Name}: {f.Error.GetType().Name}: {f.Error.Message}"));
    Environment.ExitCode = 1;
    return;
}
Console.WriteLine(slice is { } done ? $"engine-proof slice {done.SliceIndex}/{done.SliceTotal}: PASS" : "engine-proof: PASS");
return;

// One line per failed proof, first failure first. The parent of a sliced run reads these lines back and prints them all last.
static void PrintFailedProofs(IEnumerable<string> failures)
{
    foreach (string failure in failures)
        Console.WriteLine("FAILED PROOF " + failure.ReplaceLineEndings(" | "));
}

static int ParseWorkers(string[] args)
{
    for (int i = 0; i < args.Length; i++)
    {
        string raw = null;
        if (args[i] == "--workers" && i + 1 < args.Length) raw = args[i + 1];
        else if (args[i].StartsWith("--workers=", StringComparison.Ordinal)) raw = args[i].Substring("--workers=".Length);
        if (raw == null) continue;
        if (string.Equals(raw, "auto", StringComparison.OrdinalIgnoreCase))
            return Math.Max(1, Math.Min(Environment.ProcessorCount, 8));
        if (!int.TryParse(raw, out int parsed) || parsed < 1)
            throw new ArgumentException($"invalid --workers {raw}: expected positive integer or 'auto'");
        return parsed;
    }
    return 1;
}

static (int Index, int Total)? ParseSlice(string[] args)
{
    for (int i = 0; i < args.Length; i++)
    {
        string raw = null;
        if (args[i] == "--slice" && i + 1 < args.Length) raw = args[i + 1];
        else if (args[i].StartsWith("--slice=", StringComparison.Ordinal)) raw = args[i].Substring("--slice=".Length);
        if (raw == null) continue;
        var parts = raw.Split('/');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int index) || !int.TryParse(parts[1], out int total)
            || index < 1 || total < 1 || index > total)
            throw new ArgumentException($"invalid --slice {raw}: expected K/N (1-based)");
        return (index, total);
    }
    return null;
}

static List<(string Name, int Weight, bool IsStandardSets, Action Run)> SelectSlice(
    List<(string Name, int Weight, bool IsStandardSets, Action Run)> all, int index, int total)
{
    var loads = new int[total];
    var buckets = Enumerable.Range(0, total)
        .Select(_ => new List<(int Order, (string Name, int Weight, bool IsStandardSets, Action Run) Entry)>())
        .ToArray();
    foreach (var item in all.Select((entry, i) => (Order: i, Entry: entry)).OrderByDescending(x => x.Entry.Weight).ThenBy(x => x.Order))
    {
        int best = 0;
        for (int b = 1; b < total; b++)
            if (loads[b] < loads[best]) best = b;
        buckets[best].Add(item);
        loads[best] += item.Entry.Weight;
    }
    return buckets[index - 1].OrderBy(x => x.Order).Select(x => x.Entry).ToList();
}

static string ParseOptionValue(string[] args, string flag)
{
    string prefix = flag + "=";
    for (int i = 0; i < args.Length; i++)
    {
        if (args[i] == flag && i + 1 < args.Length) return args[i + 1];
        if (args[i].StartsWith(prefix, StringComparison.Ordinal)) return args[i].Substring(prefix.Length);
    }
    return null;
}

static int RunSlicesInParallel(int total, bool full, bool afterAdmissionOnly, bool showTimings)
{
    string assemblyPath = Assembly.GetExecutingAssembly().Location;
    string dotnetPath = Environment.ProcessPath ?? "dotnet";
    bool directHost = !Path.GetFileNameWithoutExtension(dotnetPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
    string provenDir = Path.Combine(Path.GetTempPath(), "solostone-engine-proof-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(provenDir);
    var provenPaths = Enumerable.Range(1, total).Select(i => Path.Combine(provenDir, $"proven-{i}.txt")).ToArray();

    try
    {
        var tasks = Enumerable.Range(1, total).Select(index => Task.Run(() =>
        {
            var psi = new ProcessStartInfo(dotnetPath)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Environment.CurrentDirectory,
            };
            if (!directHost) psi.ArgumentList.Add(assemblyPath);
            if (full) psi.ArgumentList.Add("--full");
            if (afterAdmissionOnly) psi.ArgumentList.Add("--after-admission-only");
            if (showTimings) psi.ArgumentList.Add("--timings");
            psi.ArgumentList.Add("--slice");
            psi.ArgumentList.Add($"{index}/{total}");
            psi.ArgumentList.Add("--proven-out");
            psi.ArgumentList.Add(provenPaths[index - 1]);

            var sw = Stopwatch.StartNew();
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start engine-proof slice process");
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            proc.WaitForExit();
            Task.WaitAll(outTask, errTask);
            return (Index: index, ExitCode: proc.ExitCode, Seconds: sw.Elapsed.TotalSeconds, Stdout: outTask.Result, Stderr: errTask.Result);
        })).ToArray();

        Task.WaitAll(tasks);
        int failed = 0;
        var failedProofs = new List<string>();
        var skipNotices = new HashSet<string>(StringComparer.Ordinal);
        var skippedTotals = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var t in tasks.Select(x => x.Result).OrderBy(x => x.Index))
        {
            if (t.ExitCode != 0)
            {
                failed++;
                Console.Error.WriteLine($"=== FAIL engine-proof slice {t.Index}/{total} (exit {t.ExitCode}, {t.Seconds:F1}s) ===");
                if (!string.IsNullOrEmpty(t.Stdout)) Console.Error.WriteLine(t.Stdout);
                if (!string.IsNullOrEmpty(t.Stderr)) Console.Error.WriteLine(t.Stderr);
                var named = t.Stdout.Split('\n').Where(line => line.StartsWith("FAILED PROOF ", StringComparison.Ordinal))
                    .Select(line => line.TrimEnd('\r').Substring("FAILED PROOF ".Length)).ToList();
                // A slice that crashed outright (a stack overflow, a kill) names no proof.
                failedProofs.AddRange(named.Count > 0 ? named : new List<string> { $"slice {t.Index}/{total} ended with exit {t.ExitCode} and named no proof" });
                continue;
            }
            var lines = t.Stdout.Split('\n');
            foreach (var raw in lines)
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("SKIP ", StringComparison.Ordinal))
                {
                    skipNotices.Add(line);
                }
                else if (line.StartsWith("SKIPPED ", StringComparison.Ordinal))
                {
                    const string sep = " x ";
                    string rest = line.Substring("SKIPPED ".Length);
                    int sepIdx = rest.IndexOf(sep, StringComparison.Ordinal);
                    if (sepIdx > 0 && int.TryParse(rest.Substring(0, sepIdx), out int count))
                    {
                        string what = rest.Substring(sepIdx + sep.Length);
                        skippedTotals[what] = skippedTotals.GetValueOrDefault(what) + count;
                    }
                    else
                    {
                        skipNotices.Add(line);
                    }
                }
            }
            if (showTimings)
            {
                Console.WriteLine($"=== slice {t.Index}/{total} ({t.Seconds:F1}s) ===");
                foreach (var line in lines.Where(l => l.Contains("--- Top") || l.StartsWith("  ")))
                    Console.WriteLine(line.TrimEnd());
            }
        }
        if (failed > 0)
        {
            Console.Error.Flush();
            Console.WriteLine($"=== {failedProofs.Count} failed proof(s) in {failed} of {total} slices ===");
            PrintFailedProofs(failedProofs);
            return 1;
        }
        StandardSetsProof.VerifyMergedProvenIds(provenPaths);
        foreach (var notice in skipNotices.OrderBy(x => x, StringComparer.Ordinal))
            Console.WriteLine(notice);
        foreach (var skip in skippedTotals.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            Console.WriteLine($"SKIPPED {skip.Value} x {skip.Key}");
        Console.WriteLine($"engine-proof ({total} slices): PASS");
        return 0;
    }
    finally
    {
        try { Directory.Delete(provenDir, true); } catch { }
    }
}

static void RunRngAndCloneIsolationProofs()
{

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static Util.DeepCloneableRandom Rng(Game game) => (Util.DeepCloneableRandom)typeof(Game)
    .GetProperty("Random", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);

static long[] Draws(Util.DeepCloneableRandom random, int count = 32) =>
    Enumerable.Range(0, count).Select(_ => random.NextLong()).ToArray();

// Vectors recorded from the unchanged engine before adding state/count APIs.
var random = new Util.DeepCloneableRandom(1);
Check(Draws(random, 8).SequenceEqual(new long[] {
    5761717516557699368, -1151398839027255706, 1053790060648499002, 7492133939475596510,
    854510344979523816, 6732341938274694184, -4275295117218215325, -5368873365444457071
}), "primitive known-answer vector");
random = new Util.DeepCloneableRandom(1);
Check(Enumerable.Range(0, 10).ToArray().ChooseNElements(8, random)
    .SequenceEqual(new[] { 3, 9, 0, 4, 7, 8, 2, 1 }), "compound selection/rejection vector");
var shuffled = Enumerable.Range(0, 10).ToList();
shuffled.Shuffle(random);
Check(shuffled.SequenceEqual(new[] { 6, 3, 0, 2, 1, 8, 5, 9, 7, 4 }), "compound shuffle vector");
Check(random.NextLong() == -2076432308280158875, "compound consumption order");
Console.WriteLine("PASS known-answer vectors");

var state = random.CaptureState();
var expected = Draws(random);
random.RestoreState(state);
Check(random.CaptureState().Equals(state), "restore must include draw count and both state words");
Check(Draws(random).SequenceEqual(expected), "capture/restore future draws");
Check(random.Clone().CaptureState().Equals(random.CaptureState()), "RNG clone retains draw count");
foreach (var invalid in new[] {
    new RngState(state.State0, state.State1, state.DrawCount, 999),
    new RngState(0, 0, 0), new RngState(1, 2, -1)
})
{
    var before = random.CaptureState();
    bool rejected = false;
    try { random.RestoreState(invalid); }
    catch (ArgumentException) { rejected = true; }
    Check(rejected && random.CaptureState().Equals(before), "invalid state must fail without mutation");
}
Console.WriteLine("PASS capture/restore and validation");

random.SetSeed(1);
Check(random.DrawCount == 0, "reseed resets stream cursor");
Action[] wrappers = { () => random.NextLong(), () => random.Next(), () => random.Next(0),
    () => random.Next(-2, 3), () => random.NextLong(0), () => random.NextLong(-3, 9),
    () => random.NextDouble(), () => random.NextFloat(), () => random.NextBoolean() };
foreach (var draw in wrappers)
{
    long before = random.DrawCount;
    draw();
    Check(random.DrawCount == before + 1, "each scalar wrapper consumes exactly one primitive draw");
}
random.SetSeed(1, 2);
Check(random.DrawCount == 0, "two-state reseed resets stream cursor");
long previous = 0;
for (int i = 0; i < 100; i++)
{
    Enumerable.Range(0, 10).ToArray().ChooseNElements(8, random);
    Check(random.DrawCount >= previous + 8, "compound draws count rejection attempts monotonically");
    previous = random.DrawCount;
}
Console.WriteLine("PASS draw count");

static GameConfig Config(long? seed) => new GameConfig {
    RandomSeed = seed, StartPlayer = -1, Shuffle = true, SkipMulligan = true,
    Logging = false, History = true, FormatType = FormatType.FT_WILD,
    Player1Deck = Enumerable.Range(0, 30).Select(i => Cards.FromId(i % 2 == 0 ? "CS2_231" : "CS2_182")).ToList(),
    Player2Deck = Enumerable.Range(0, 30).Select(i => Cards.FromId(i % 2 == 0 ? "CS2_182" : "CS2_231")).ToList()
};
var game = new Game(Config(123));
game.StartGame();
Draws(Rng(game), 7);
state = Rng(game).CaptureState();
var exact = game.CloneExact(history: true);
Check(exact.Seed == game.Seed && exact.PowerHistory != null, "exact clone root seed/history");
Check(Rng(game).CaptureState().Equals(state), "cloning never consumes source RNG");
Check(Rng(exact).CaptureState().Equals(state), "exact clone copies full RNG state");
Check(Draws(Rng(exact)).SequenceEqual(Draws(Rng(game).Clone())), "exact clone next draws");
Check(Rng(game).CaptureState().Equals(state), "drawing from clone never advances source");
var first = game.CloneForSimulation(456, history: true);
var second = game.CloneForSimulation(456);
var different = game.CloneForSimulation(457);
Check(first.Seed == 456 && first.PowerHistory != null, "simulation clone root seed/history");
Check(Rng(first).CaptureState().Equals(new Util.DeepCloneableRandom(456).CaptureState()), "simulation starts explicit stream");
expected = Draws(Rng(first));
Check(expected.SequenceEqual(Draws(Rng(second))), "same simulation seed reproduces");
Check(!expected.SequenceEqual(Draws(Rng(different))), "different simulation seeds diverge");
Check(Rng(game).CaptureState().Equals(state), "simulation clone and draws leave source unchanged");
#pragma warning disable CS0618 // Prove legacy API remains compatible.
var legacyExact = game.Clone(resetRandomSeed: false);
var legacyReset = game.Clone();
#pragma warning restore CS0618
Check(Rng(legacyExact).CaptureState().Equals(state), "legacy exact clone compatibility");
Check(Rng(legacyReset).DrawCount == 0 && Rng(game).CaptureState().Equals(state), "legacy reset/source isolation");
game.SetRandomSeed(789);
Check(Draws(Rng(game)).SequenceEqual(Draws(new Util.DeepCloneableRandom(789))), "legacy SetRandomSeed stream compatibility");
Console.WriteLine("PASS exact/simulation/legacy clone isolation");

// Replay identical actions through shuffled draws until fatigue ends the game.
for (int trial = 0; trial < 3; trial++)
{
    var unseeded = new Game(Config(null));
    var replay = new Game(Config(unseeded.Seed));
    unseeded.StartGame();
    replay.StartGame();
    int turns = 0;
    while (unseeded.State != State.COMPLETE && turns++ < 200)
    {
        Check(unseeded.Process(EndTurnTask.Any(unseeded.CurrentPlayer)), "original end turn accepted");
        Check(replay.Process(EndTurnTask.Any(replay.CurrentPlayer)), "replay end turn accepted");
    }
    Check(unseeded.State == State.COMPLETE && replay.State == State.COMPLETE, "replay terminates");
    Check(Canonical.History(unseeded) == Canonical.History(replay), "unseeded root seed replays full canonical PowerHistory");
    Check(Rng(unseeded).CaptureState().Equals(Rng(replay).CaptureState()), "replay final RNG state");
}
Console.WriteLine("PASS unseeded full-history replay");

// Interleaving seeded games must not introduce thread/process RNG dependencies.
long[] seeds = { long.MinValue, long.MaxValue };
var references = seeds.Select(seed => new Game(Config(seed))).ToArray();
foreach (var reference in references) reference.StartGame();
var parallel = new Game[8];
Parallel.For(0, parallel.Length, i => {
    parallel[i] = new Game(Config(seeds[i % seeds.Length]));
    parallel[i].StartGame();
});
for (int i = 0; i < parallel.Length; i++)
{
    var reference = references[i % seeds.Length];
    Check(parallel[i].Seed == reference.Seed, "explicit signed 64-bit root seed retained");
    Check(Canonical.History(parallel[i]) == Canonical.History(reference), "parallel games keep independent seeded histories");
    Check(Rng(parallel[i]).CaptureState().Equals(Rng(reference).CaptureState()), "parallel games keep independent RNG state");
}
Console.WriteLine("PASS parallel seeded game isolation");
}
