using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;
using UnityEngine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// SoloStone.Duels: the Hearthstone Duels run mode (original heroes, Hero Powers and Signature Treasures from the client
    /// data) played offline against SoloStone's AI with the modern SoloStone Standard pool. Entry: the Fan-made modes button.
    /// Run saves live in BepInEx\SoloStone.Duels\runs; normal SoloStone saves are never written.
    /// </summary>
    [BepInPlugin(Id, "SoloStone Duels", Version)]
    [BepInDependency(SoloStoneId, "0.6.0")]
    public sealed class DuelsPlugin : BaseUnityPlugin
    {
        public const string Id = "local.solostone.duels";
        public const string Version = "0.36.1";
        internal const string SoloStoneId = "solostone.plugin";
        internal static DuelsPlugin Instance;

        internal ConfigEntry<bool> MenuEntry;
        internal ConfigEntry<int> StartingHealth, HealthPerRound, MaxStartingHealth;
        internal ConfigEntry<string> Schedule, ImproveAtWins;
        internal ConfigEntry<bool> TieIsLoss;
        internal ConfigEntry<bool> FixDemonHunter, FixMulliganTutorial, OriginalScreens;
        internal ConfigEntry<string> AutoTestSetting;
        internal ConfigEntry<string> RestoreRetiredRun;
        internal ConfigEntry<bool> SyringeWithoutBeast, BonecrusherFriendlyOnly;
        internal ConfigEntry<string> FireheartOverloadedMeans;
        internal ConfigEntry<bool> BucketsFollowRunes;
        internal ConfigEntry<string> ExtraSetsSetting, BucketGeneratorSetting;
        internal ConfigEntry<bool> BucketProfiles;
        internal ConfigEntry<bool> TreasureDiagnostics;
        internal ConfigEntry<bool> FireheartBasicTotemPrefersNew, FireheartTempestBoltOverloads;
        internal ConfigEntry<bool> RattlegoreMinesUseBoomsdayBomb;
        internal ConfigEntry<bool> VirtualOpponents, OpponentBrain;
        internal ConfigEntry<string> OpponentDifficulty;
        internal bool AutoTestMode { get { return AutoTestSetting != null && AutoTestSetting.Value == "full"; } }
        internal bool NativeTestMode { get { return AutoTestSetting != null && (AutoTestSetting.Value == "native" || AutoTestSetting.Value == "v05"); } }
        /// <summary>0.5 short client scenarios (end-of-run views, passives match, opponent Assemble match).</summary>
        internal bool ScenarioMode { get { return AutoTestSetting != null && AutoTestSetting.Value == "v05"; } }
        internal ScenarioTest Scenarios;
        internal NativeAutoTest NativeTest;
        internal AutoTest Test;

        internal DuelsCatalog Catalog;
        internal ContentRegistry Content;
        internal DuelsRules Rules;
        internal RunManager Runs;
        internal Assembly SoloStone;
        internal string Folder;
        private Harmony harmony;
        private bool loaded;
        internal string LoadError;

        internal MenuIntegration Menu;
        internal MatchBridge Match;
        internal DuelsScreen Screen;
        internal NativeDuelsUI Native;
        internal BlackEmpireLobby Entry;

        internal static void Log(string line) { if (Instance != null) Instance.Logger.LogInfo("DUELS " + line); }
        internal static void Warn(string line) { if (Instance != null) Instance.Logger.LogWarning("DUELS " + line); }

        private void Awake()
        {
            Instance = this;
            MenuEntry = Config.Bind("Menu", "DuelsInThirdSlot", true,
                "Show Duels in the main menu's Fan-made modes slot. Off restores that face.");
            StartingHealth = Config.Bind("Rules", "StartingHealth", 20,
                "Hero health in the first match. 20 is the client's Duels hero HEALTH tag; a second historical source is still missing.");
            HealthPerRound = Config.Bind("Rules", "HealthPerRound", 5, "Maximum health gained after every match (final-version wiki rule).");
            MaxStartingHealth = Config.Bind("Rules", "MaxStartingHealth", 40,
                "0.33.1: the hero's starting health grows after every match only up to this value, for you and for opponents (0 = no limit). Healing, Armor and maximum-Health effects inside a match are not limited.");
            Schedule = Config.Bind("Rules", "TreasureSchedule", "final",
                "Treasure reward rounds: 'final' (passive after 1,3; active after 2,4,5,7,9,11,13) or 'launch' (Blizzard 2020).");
            ImproveAtWins = Config.Bind("Rules", "ImproveAfterMatches", DuelsTreasureUpgradeService.DefaultThresholdText,
                "'(Improves during run)' Signature Treasures (Favored Racer, Blade of Quickening, Herald of the Scaled Ones, Scrapmetal Demolitionist, Green Tortollan Shell, Yogg-tastic Tasties, Payload Totem Specialist, Awakened Ancient, Deathstrider, Demonizer) reach their next level after these numbers of COMPLETED matches (wins + losses), for you and for AI opponents. Default 2,4,5,7,9,11,13 = levels 1-7; each level adds 1 to the card's number. (The older key ImproveAtWins is no longer read.)");
            TieIsLoss = Config.Bind("Rules", "TieCountsAsLoss", true, "A tied match counts as a loss (assumption, Arena precedent).");
            SyringeWithoutBeast = Config.Bind("Slate", "SyringeStealsWithoutBeast", true,
                "Slate's Syringe with no friendly Beast: true = the enemy minion still loses the stolen stats (SoloStone approximation; undocumented), false = nothing happens.");
            BonecrusherFriendlyOnly = Config.Bind("Slate", "BonecrusherFriendlyOnly", true,
                "Bonecrusher's Deathrattle summons only YOUR minions with Deathrattle that died this game (true; hearthstone.wiki.gg trivia says retail did this although the text reads 'minions'), or both players' (false).");
            SoloStoneMods.Duels.Content.SlateContent.SyringeStealsWithoutBeast = SyringeWithoutBeast.Value;
            SoloStoneMods.Duels.Content.SlateContent.BonecrusherFriendlyOnly = BonecrusherFriendlyOnly.Value;
            FireheartOverloadedMeans = Config.Bind("Fireheart", "OverloadedMeans", "either",
                "Totemic Power's 'If you're Overloaded': 'either' = Mana Crystals locked this turn OR Overload owed for next turn (default; the engine's own rule for Likkim), 'locked' = locked this turn only, 'owed' = owed only. The original server rule is not documented (SoloStone approximation).");
            FireheartBasicTotemPrefersNew = Config.Bind("Fireheart", "BasicTotemPrefersNew", true,
                "Totemic Power's basic Totem: true = one you don't control yet when possible (Totemic Call's rule), false = any of the four. Undocumented for Totemic Power (SoloStone approximation).");
            FireheartTempestBoltOverloads = Config.Bind("Fireheart", "TempestBoltOverloads", true,
                "Tempest's Fury's Lightning Bolt Overloads (1) like any cast Lightning Bolt (true, the engine's cast rule) or not (false). Undocumented (SoloStone approximation).");
            BucketsFollowRunes = Config.Bind("Rules", "BucketsFollowRunes", true,
                "Death Knight runs: loot buckets offer only cards that keep the run deck within 3 runes (true), or any Death Knight/neutral card (false). The original server rule is not documented (SoloStone approximation). Starting decks always follow the runes.");
            ExtraSetsSetting = Config.Bind("Rules", "ExtraSets", "TITANS,BADLANDS,MARCH",
                "0.32: expansions outside SoloStone's Standard list whose cards Duels decks, loot buckets and opponents may use (TITANS, BADLANDS, MARCH; empty = Standard only). Each needs its own plugin. Random card effects of Duels stay Standard.");
            BucketGeneratorSetting = Config.Bind("Rules", "BucketGenerator", "2.2",
                "0.33: '2.2' = loot buckets from one deck report (26 analyzers) and weighted random choice among many candidates; 'hybrid' = the 0.25 three-direction generator.");
            SoloStoneMods.Duels.Core.Buckets.HybridBucketGenerator.Use22 = (BucketGeneratorSetting.Value ?? "").Trim() != "hybrid";
            BucketProfiles = Config.Bind("Opponents", "BucketProfiles", true,
                "0.33: virtual opponents may also play the verified archetype profiles of data\\opponents\\profiles-22.json (beside the 269 research archetypes).");
            TreasureDiagnostics = Config.Bind("Rules", "TreasureDiagnostics", true, "0.26: log why each treasure candidate was offered or blocked (DUELS treasure ... lines).");
            SoloStoneMods.Duels.Core.RewardGenerator.BucketsFollowRunes = BucketsFollowRunes.Value;
            var means = (FireheartOverloadedMeans.Value ?? "").Trim().ToLowerInvariant();
            SoloStoneMods.Duels.Content.FireheartContent.OverloadedMeans = means == "locked" || means == "owed" ? means : "either";
            SoloStoneMods.Duels.Content.FireheartContent.BasicTotemPrefersNew = FireheartBasicTotemPrefersNew.Value;
            SoloStoneMods.Duels.Content.FireheartContent.TempestBoltOverloads = FireheartTempestBoltOverloads.Value;
            RattlegoreMinesUseBoomsdayBomb = Config.Bind("Rattlegore", "MinesUseBoomsdayBomb", true,
                "true (default since 0.19) = Magnetic Mines shuffles the Boomsday Bomb BOT_511t (Scrapmetal's Bomb; has explosion visuals). false = the client's own 'Magnetic Mine' token PVPDR_YOP_WarriorP1s1 (same Bomb script, but its CardDef has no visual effect).");
            SoloStoneMods.Duels.Content.RattlegoreContent.MinesUseBoomsdayBomb = RattlegoreMinesUseBoomsdayBomb.Value;
            VirtualOpponents = Config.Bind("Opponents", "VirtualPlayers", true,
                "0.25: opponents are virtual players (a fixed population of 200 simulated Duels players with their own tendencies; not real people) whose runs are simulated through the same reward schedule as yours and matched to your record. false = the 0.24 opponent generator.");
            OpponentDifficulty = Config.Bind("Opponents", "Difficulty", "Standard",
                "Casual, Standard or Competitive: which virtual players you meet, how consistently they build and pick rewards, and which SoloStone AI skill tiers they play with. No mode gives the AI extra mana, cards, stats or luck.");
            OpponentBrain = Config.Bind("Opponents", "DeckAwareAi", true,
                "0.25: the opponent plays with SoloStone's search AI using a plan derived from its own Duels deck and its skill tier/personality (false = SoloStone's default NPC brain for the match slot).");
            DuelsNpcBridge.Enabled = OpponentBrain.Value;
            FixDemonHunter = Config.Bind("Fixes", "DemonHunterDecks", true,
                "Treat the base Demon Hunter hero (HERO_10) as available. Its client launch event is never active offline, so Collection and the Play screen show 'This class is not yet available' for Demon Hunter decks.");
            FixMulliganTutorial = Config.Bind("Fixes", "SkipMulliganTutorialInDuels", true,
                "Do not replay the Innkeeper mulligan guide ('Throw back expensive cardsвЂ¦') in Duels matches. SoloStone reports the 'has seen mulligan' flag as unseen for every Casual launch, which Duels matches use. Affects Duels matches only; the mulligan itself is unchanged.");
            OriginalScreens = Config.Bind("UI", "OriginalScreens", true,
                "Use the client's Duels run screens and deck builder after entering the native Duels lobby. If the original run screens do not open, the plugin's screens are used.");
            RestoreRetiredRun = Config.Bind("Recovery", "RestoreRetiredRun", "",
                "Opt-in, one time: the id of a run that Duels 0.5 or earlier retired WITHOUT you pressing Retire (the plugin log lists them at load). It becomes your current run again at its last record; its archived files are kept. Only works when no run is in progress. Cleared automatically after use.");
            AutoTestSetting = Config.Bind("Diagnostics", "AutoTest", "off",
                "'v05' (one launch, about 10 minutes) runs the 0.5 scenarios: end-of-run views, a match with Passive Treasures on both sides, an AI Assemble match (autotest\v05-report.txt, V-*.png). 'native' (one launch) checks the experimental original Duels screens and writes BepInEx\\SoloStone.Duels\\autotest\\native-report.txt + N-*.png. 'full' runs the in-client Duels verification (own save folder runs-autotest; writes BepInEx\\SoloStone.Duels\\autotest\\report.txt and screenshots). Needs two launches. 'off' for normal play.");
            Folder = Path.Combine(Paths.BepInExRootPath, "SoloStone.Duels");
            Directory.CreateDirectory(Folder);
            harmony = new Harmony(Id);
            try
            {
                SoloStone = Chainloader.PluginInfos[SoloStoneId].Instance.GetType().Assembly;
                Menu = new MenuIntegration(this, harmony);
                Match = new MatchBridge(this, harmony);
                DuelsProgression.Install(this, harmony);
                DuelsMulliganGuard.Install(harmony);
                DuelsAiTrace.Install(this, harmony);          // 0.29.3: opponent END_TURN decision trace         // 0.29.3: every card the engine offers in the mulligan is shown   // 0.29: SoloStone settlement, card mastery, run rewards
                Screen = new DuelsScreen(this);
                Entry = new BlackEmpireLobby(this);
                ClientFixes.Install(this, harmony);
                DuelsSchoolSpellPower.Install(harmony, SoloStone);
                try { DuelsPassiveArt.Install(harmony); }
                catch (Exception error) { Logger.LogWarning("DUELS custom passive artwork unavailable (host art stays): " + error.GetBaseException().Message); }
                try { DuelsCardText.Install(harmony); }
                catch (Exception error) { Logger.LogWarning("DUELS improving treasure text unavailable (cards show their base value): " + error.GetBaseException().Message); }
                try { Native = new NativeDuelsUI(this, harmony); }
                catch (Exception error) { Logger.LogWarning("DUELS native screens unavailable: " + error.GetBaseException().Message); }
                Test = new AutoTest(this);
                NativeTest = new NativeAutoTest(this);
                Scenarios = new ScenarioTest(this);
                Logger.LogInfo("SoloStone Duels " + Version + " ready (build " + File.GetLastWriteTime(typeof(DuelsPlugin).Assembly.Location).ToString("yyyy-MM-dd HH:mm:ss")
                    + ", original screens " + (OriginalScreens.Value ? "on" : "off") + "). Open it from the main menu's Fan-made modes slot.");
            }
            catch (Exception error)
            {
                harmony.UnpatchSelf();
                enabled = false;
                Logger.LogError("SoloStone Duels unavailable: " + error);
            }
        }

        /// <summary>Loads data, registers the scripted Duels cards in the engine and opens the run store (first use only).</summary>
        internal bool EnsureLoaded()
        {
            if (loaded) return LoadError == null;
            loaded = true;
            try
            {
                var asm = typeof(DuelsPlugin).Assembly;
                using (var s = asm.GetManifestResourceStream("duels-catalog.json")) Catalog = DuelsCatalog.Load(s);
                // 0.26 custom passive treasures: embedded data\custom-treasures.json, overridable by BepInEx\SoloStone.Duels\custom-treasures.json
                try
                {
                    string custom = null;
                    var overCustom = Path.Combine(Folder, "custom-treasures.json");
                    if (File.Exists(overCustom)) custom = File.ReadAllText(overCustom);
                    else using (var cs = asm.GetManifestResourceStream("custom-treasures.json")) if (cs != null) using (var cr = new StreamReader(cs)) custom = cr.ReadToEnd();
                    CustomTreasures.Load(custom);
                }
                catch (Exception ce) { Warn("custom treasures: " + ce.GetBaseException().Message); }
                // 0.28 custom active treasures: embedded data\custom-active-treasures.json, overridable in BepInEx\SoloStone.Duels
                try
                {
                    string act = null;
                    var overAct = Path.Combine(Folder, "custom-active-treasures.json");
                    if (File.Exists(overAct)) act = File.ReadAllText(overAct);
                    else using (var cs = asm.GetManifestResourceStream("custom-active-treasures.json")) if (cs != null) using (var cr = new StreamReader(cs)) act = cr.ReadToEnd();
                    CustomActiveTreasures.Load(act);
                }
                catch (Exception ce) { Warn("custom active treasures: " + ce.GetBaseException().Message); }
                Content = new ContentRegistry(Catalog);
                foreach (var line in CustomTreasures.Log) Warn("custom treasures: " + line);
                foreach (var line in CustomActiveTreasures.Log) Warn("custom active treasures: " + line);
                // 0.25: two unused original bucket-title cards name the empty bucket and the Fabled bucket on the loot screen
                ContentRegistry.CustomNames[SoloStoneMods.Duels.Core.Buckets.BucketLabels.Empty] = SoloStoneMods.Duels.Core.Buckets.BucketLabels.EmptyName;
                ContentRegistry.CustomNames[SoloStoneMods.Duels.Core.Buckets.BucketLabels.Fabled] = SoloStoneMods.Duels.Core.Buckets.BucketLabels.FabledName;
                ContentRegistry.CustomNames[SoloStoneMods.Duels.Core.Buckets.BucketLabels.Breaks] = SoloStoneMods.Duels.Core.Buckets.BucketLabels.BreaksName;   // 0.31
                using (var s = asm.GetManifestResourceStream("duels-content-status.tsv"))
                using (var r = new StreamReader(s)) Content.LoadTestStatus(r.ReadToEnd());
                using (var s = asm.GetManifestResourceStream("duels-treasures-master.json"))   // 0.20: treasure pools
                    if (s != null) Content.Manifest = TreasureManifest.Load(s);
                if (Content.Manifest == null) Warn("treasure manifest missing: treasure pools fall back to the scripted pools");
                int registered = Content.RegisterAll();
                if (!Content.Upgrades.SetThresholds(ImproveAtWins.Value)) Warn("Rules.ImproveAfterMatches '" + ImproveAtWins.Value + "' is not a list of match counts; using " + DuelsTreasureUpgradeService.DefaultThresholdText);
                Log("improves during run: " + Content.Upgrades.Describe());
                foreach (var line in Content.Log) Warn(line);
                Rules = DuelsRules.Default();
                Rules.StartingHealth = StartingHealth.Value;
                Rules.HealthPerRound = HealthPerRound.Value;
                Rules.MaxStartingHealth = Math.Max(0, MaxStartingHealth.Value);
                Rules.ScheduleVersion = Schedule.Value == "launch" ? "launch" : "final";
                Rules.TieCountsAsLoss = TieIsLoss.Value;
                Rules.TreasureRerolls = DuelsProgression.Rerolls == null ? 1 : Math.Max(0, Math.Min(5, DuelsProgression.Rerolls.Value));
                Rules.BucketRerolls = DuelsProgression.BucketRerolls == null ? 1 : Math.Max(0, Math.Min(5, DuelsProgression.BucketRerolls.Value));
                Rules.EmptyBucketFromWins = DuelsProgression.EmptyFromWins == null ? 4 : Math.Max(0, DuelsProgression.EmptyFromWins.Value);
                string deny = "";
                using (var s = asm.GetManifestResourceStream("duels-denylist.tsv"))
                    if (s != null) using (var r = new StreamReader(s)) deny = r.ReadToEnd();
                // 0.32: the three admitted expansions, with the client's text for cards whose engine definition has none
                using (var s = asm.GetManifestResourceStream("expansion-texts.tsv"))
                    if (s != null) using (var r = new StreamReader(s)) ExtraSets.LoadTexts(r.ReadToEnd());
                foreach (var name in ExtraSets.Configure(ExtraSetsSetting.Value)) Warn("Rules.ExtraSets: unknown expansion '" + name + "' (TITANS, BADLANDS, MARCH)");
                var pool = EnginePool.Build(DuelsFormat.Parse(deny, "duels-standard-1"));
                Log("extra expansions: " + ExtraSets.Admitted.Count + " cards admitted (" + string.Join(", ", ExtraSets.ByName.Where(kv => ExtraSets.Enabled.Contains(kv.Value))
                    .Select(kv => kv.Key + " " + ExtraSets.Admitted.Count(id => (int)SabberStoneCore.Model.Cards.FromId(id).Set == kv.Value)).ToArray()) + ")");
                // 0.26 treasure eligibility: embedded data/treasure-eligibility.json, overridable by BepInEx/SoloStone.Duels/treasure-eligibility.json
                try
                {
                    string elig = null;
                    var overElig = Path.Combine(Folder, "treasure-eligibility.json");
                    if (File.Exists(overElig)) elig = File.ReadAllText(overElig);
                    else using (var s = asm.GetManifestResourceStream("treasure-eligibility.json")) if (s != null) using (var r = new StreamReader(s)) elig = r.ReadToEnd();
                    TreasureEligibility.Load(elig);
                    TreasureEligibility.Diagnostics = TreasureDiagnostics.Value;
                    TreasureEligibilityHooks.Install(pool);
                    Log("treasure eligibility: " + TreasureEligibility.LoadNote);
                    if (SoloStoneMods.Duels.Engine.DuelsTreasureHooks.Install026Error != null) Warn("custom treasure hooks: " + SoloStoneMods.Duels.Engine.DuelsTreasureHooks.Install026Error);
                    Log("custom treasures: " + CustomTreasures.Pools.Count + " registered of " + CustomTreasures.Defs.Count + " (" + CustomTreasures.Defs.Count(d => d.Status == "implemented") + " implemented)");
                }
                catch (Exception e) { Warn("treasure eligibility: " + e.GetBaseException().Message + " (AUTO rules only)"); }
                // Hybrid Buckets 1.0: embedded data\buckets\*, overridable by BepInEx\SoloStone.Duels\buckets\<same name>
                var catalog = Catalog;
                RewardGenerator.TreasureText = id => { var c = catalog.Card(id); if (c != null) return c.Text; var e = EngineCards.Get(id); return e == null ? null : e.Text; };
                RewardGenerator.HybridFactory = (cardPool, rules) =>
                {
                    var data = SoloStoneMods.Duels.Core.Buckets.BucketData.Load(name =>
                    {
                        using (var s = asm.GetManifestResourceStream("buckets/" + name)) { if (s == null) return null; using (var r = new StreamReader(s)) return r.ReadToEnd(); }
                    }, Path.Combine(Folder, "buckets"));
                    foreach (var line in data.Log) Warn("hybrid buckets: " + line);
                    return new SoloStoneMods.Duels.Core.Buckets.HybridBucketGenerator(cardPool, data, rules)
                    {
                        CardText = id => { var c = catalog.Card(id); if (c != null) return c.Text; var e = EngineCards.Get(id); return e == null ? null : e.Text; },
                        ResolveCustom = id => { var e = EngineCards.Get(id); return e == null || !e.Implemented ? null : EnginePool.Describe(e, false); }
                    };
                };
                // 0.25 virtual opponents: embedded data\opponents\*, each file overridable by BepInEx\SoloStone.Duels\opponents\<same name>
                Func<string, string> opp = name =>
                {
                    var over = Path.Combine(Path.Combine(Folder, "opponents"), name);
                    if (File.Exists(over)) { Log("opponents: using override " + over); return File.ReadAllText(over); }
                    using (var s = asm.GetManifestResourceStream("opponents/" + name)) { if (s == null) return null; using (var r = new StreamReader(s)) return r.ReadToEnd(); }
                };
                try
                {
                    var settings = SoloStoneMods.Duels.Core.Opponents.OpponentSettings.Load(opp("config.json"));
                    settings.Enabled = settings.Enabled && VirtualOpponents.Value;
                    settings.Difficulty = (OpponentDifficulty.Value ?? "Standard").Trim();
                    if (!settings.Modes.ContainsKey(settings.Difficulty)) { Warn("Opponents.Difficulty '" + settings.Difficulty + "' unknown; using Standard"); settings.Difficulty = "Standard"; }
                    OpponentGenerator.VirtualSettings = settings;
                    OpponentGenerator.VirtualArchetypesTsv = opp("archetypes.tsv");
                    OpponentGenerator.VirtualNamesText = opp("names.txt");
                    // 0.33: the verified Buckets 2.2 profiles beside the 269 research archetypes
                    OpponentGenerator.VirtualProfilesJson = BucketProfiles.Value ? opp("profiles-22.json") : null;
                    OpponentGenerator.VirtualHeroProfilesJson = opp("profiles-reno.json");   // 0.35: Reno Jackson's 15 profiles
                    var heroProfiles = SoloStoneMods.Duels.Core.Opponents.ArchetypeProfileCatalog.Parse(OpponentGenerator.VirtualHeroProfilesJson);
                    Log("Reno profiles: " + heroProfiles.All.Count + " in the file, " + heroProfiles.Enabled.Count() + " enabled; disabled: "
                        + string.Join("; ", heroProfiles.All.Where(a => !a.Enabled).Select(a => a.Id + " " + a.Name + " (" + string.Join(", ", a.Reasons.ToArray()) + ")").ToArray()));
                    var profiles = SoloStoneMods.Duels.Core.Opponents.ArchetypeProfileCatalog.Parse(OpponentGenerator.VirtualProfilesJson);
                    Log("profiles 2.2: " + profiles.All.Count + " in the file, " + profiles.Enabled.Count() + " verified and enabled");
                    foreach (var line in profiles.Problems) Warn("profiles 2.2: " + line);
                    // the historical prior of the buckets: fixed at load, so one seed always gives one offer
                    var known = SoloStoneMods.Duels.Core.Opponents.OpponentArchetype.Parse(OpponentGenerator.VirtualArchetypesTsv).Concat(profiles.Enabled)
                        .Select(a => new System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.List<string>>(a.Class, a.KeyCards))
                        .Concat(heroProfiles.Enabled.Select(a => new System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.List<string>>(string.Join("+", a.DeckClasses.ToArray()), a.KeyCards))).ToList();
                    SoloStoneMods.Duels.Core.Buckets.HybridBucketGenerator.KnownArchetypes = () => known;
                    Log("opponents: " + (settings.Enabled ? "virtual players, " + settings.Describe() : "0.24 generator (Opponents.VirtualPlayers = false)")
                        + "; in-match brain " + (DuelsNpcBridge.Enabled ? "deck-aware" : "SoloStone default"));
                }
                catch (Exception error) { OpponentGenerator.VirtualSettings = null; Warn("virtual opponents unavailable (0.24 generator used): " + error.GetBaseException().Message); }
                DuelsGenerationPool.Configure(pool.Format.Deny);   // 0.12: random card effects use the same Standard pool and deny list
                Runs = new RunManager(Catalog, Rules, pool, Content, new SaveStore(Path.Combine(Folder, AutoTestMode || NativeTestMode ? "runs-autotest" : "runs")),
                    id => EnginePool.HeroClasses(Catalog.Card(id)));
                Runs.RunEnded = DuelsProgression.RecordRun;   // 0.29: the run chest is recorded the moment a run ends
                Runs.LoadCurrent();
                foreach (var line in Runs.Log) Log(line);
                Runs.Log.Clear();
                if (Runs.Store.HeldNotice != null)   // 0.31.1
                {
                    Warn("held run: " + Runs.Store.HeldNotice);
                    try { Notify("Duels run kept", "Your Duels run is safe, but " + Runs.Store.HeldNotice + ". Enable it again to continue the run. You can play a new run meanwhile."); }
                    catch (Exception error) { Warn("held run notice: " + error.GetBaseException().Message); }
                }
                var hybrid22 = Runs.Rewards == null ? null : Runs.Rewards.Hybrid;   // 0.33: card tables of Buckets 2.2, off the main thread
                if (hybrid22 != null && SoloStoneMods.Duels.Core.Buckets.HybridBucketGenerator.Use22)
                    System.Threading.ThreadPool.QueueUserWorkItem(ignored => { try { hybrid22.Warm(); } catch (Exception) { } });
                Runs.AsyncOpponents = true;   // 0.25: virtual opponents are simulated on a background thread (RunManager.PollOpponent)
                // An end-of-run presentation cut short by closing the game: the run is already archived; close the record.
                var seq = Runs.Store.LoadSequence();
                if (seq != null && !seq.IsDone && (Runs.Current == null || Runs.Current.RunId != seq.RunId))
                {
                    seq.MarkInterrupted();
                    Runs.Store.SaveSequence(seq);
                    Log("end-of-run presentation of " + seq.RunId + " was interrupted when the game closed; the run stays finished (" + seq.EndKind + "), nothing is granted");
                }
                // 0.6: runs retired without a verified player action (0.5 and earlier) can be restored on request.
                var suspect = Runs.Store.History().Where(h => h.Phase == RunPhase.Abandoned && string.IsNullOrEmpty(h.RetiredBy)
                    && !string.IsNullOrEmpty(h.HeroCardId) && h.Deck.Count > 0 && h.Wins + h.Losses > 0).ToList();
                if (suspect.Count > 0)
                    Log("runs retired by Duels 0.5 or earlier without a confirmed Retire (restorable with Recovery.RestoreRetiredRun = <id>): "
                        + string.Join("; ", suspect.Select(h => h.RunId + " " + h.Wins + "-" + h.Losses + " " + h.HeroName).ToArray()));
                if (!string.IsNullOrEmpty(RestoreRetiredRun.Value))
                {
                    string why = Runs.RecoverRetired(RestoreRetiredRun.Value.Trim());
                    foreach (var line in Runs.Log) Log(line);
                    Runs.Log.Clear();
                    if (why == null) Log("Recovery: run " + RestoreRetiredRun.Value + " restored as the current run");
                    else Warn("Recovery: run " + RestoreRetiredRun.Value + " not restored: " + why);
                    RestoreRetiredRun.Value = "";
                }
                Log("loaded: season '" + Catalog.SeasonNote + "', " + registered + " scripted cards, playable heroes="
                    + string.Join(",", Runs.PlayableHeroes().Select(h => h.Name).ToArray()) + ", pool=" + pool.All.Count() + " cards; "
                    + Rules.Describe());
                return true;
            }
            catch (Exception error)
            {
                LoadError = error.GetBaseException().Message;
                Logger.LogError("DUELS load failed: " + error);
                return false;
            }
        }

        private void Update()
        {
            try
            {
                if (Menu != null) Menu.Tick();
                DuelsPassiveArt.ApplyCosts();   // 0.28: custom active costs on the client's card data (once)
                if (Match != null) Match.Tick();
                if (Runs != null && Runs.PollOpponent()) { foreach (var line in Runs.Log) Log(line); Runs.Log.Clear(); }
                if (Screen != null) Screen.Tick();
                if (Entry != null) Entry.Tick();
                if (Native != null) Native.Tick();
                DuelsProgression.Tick();
                DuelsMulliganGuard.Tick();                   // 0.29.3: engine hand cards missing from the client hand
                DuelsTreasureReroll.Tick(this);
                if (Test != null && Test.Active) Test.Tick();
                if (NativeTest != null && NativeTest.Active) NativeTest.Tick();
                if (Scenarios != null && Scenarios.Active) { Scenarios.Tick(); Scenarios.LateTick(); Scenarios.ConcedeTick(); }
            }
            catch (Exception error) { Logger.LogError("DUELS update: " + error); }
        }

        private void OnGUI()
        {
            if (Screen != null) Screen.Draw();
            NativeDuelsUI.DrawHeroPager();   // 0.15: Previous/Next on the native hero picker when the roster needs pages
        }

        private void OnDestroy()
        {
            DuelsTreasureReroll.Reset();
            if (Screen != null) Screen.Dispose();
            if (Entry != null) Entry.Dispose();
            if (harmony != null) harmony.UnpatchSelf();
            if (Instance == this) Instance = null;
        }

        // ---- reflection helpers ----------------------------------------------------------------------------------------

        internal static MethodInfo Method(Type type, string name, params Type[] args)
        {
            var m = args == null ? AccessTools.Method(type, name) : AccessTools.Method(type, name, args);
            if (m == null) throw new MissingMethodException(type.FullName, name);
            return m;
        }

        internal static FieldInfo Field(Type type, string name)
        {
            var f = AccessTools.Field(type, name);
            if (f == null) throw new MissingFieldException(type.FullName, name);
            return f;
        }

        internal static HarmonyMethod Patch(Type owner, string name)
        {
            return new HarmonyMethod(AccessTools.Method(owner, name));
        }

        internal static void Notify(string header, string text)
        {
            var dialogs = DialogManager.Get();
            if (dialogs == null) return;
            dialogs.ShowPopup(new AlertPopup.PopupInfo { m_headerText = header, m_text = text, m_responseDisplay = AlertPopup.ResponseDisplay.OK });
        }
    }
}
