using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using SoloStone.Mercenaries.Presentation;
using SoloStone.Mercenaries.Content;

// A native Modes-menu entry with a mode-local text presentation. This does not
// imitate client packet traffic or activate the retail Village/Battle services.
// In-client rendering and input/scene behaviour still need a live verification.
internal static class NativeMercenariesOverlay
{
    private static ManualLogSource log;
    private static MercenariesRuntimeContent content;
    private static MercenariesPresentation session;
    private static LocalProfile preparedProfile;
    private static bool ready, registered, unavailableRow, rowErrorLogged;
    private static Vector2 scroll;
    private static int page, selectedMercenary, seedCounter;
    private static int selectedActor, selectedAbility = -1;
    private static string teamName = "My party", editingTeam, message = "";
    private static bool confirmRetire, confirmConcede;
    private static float nextCloseRetry, nextRegisterRetry;
    internal static bool Active => session != null;

    internal static void Configure(ConfigFile cfg, ManualLogSource logger)
    {
        log = logger;
        content = null;
        ready = false;
        preparedProfile = null;
        // Explicit startup opt-in, not a live global patch or automatic catalog
        // discovery. No manifest, data, or reviewer trust pin is bundled.
        bool enabled = cfg.Bind("Mercenaries", "EnableLocalPresentation", false,
            "Experimental mode-local Mercenaries text presentation. Requires independent reviewed content; off by default.").Value;
        string manifest = cfg.Bind("Mercenaries", "ReviewedManifestPath", "",
            "Explicit local XML manifest. Never use client-extracted data.").Value;
        string ledger = cfg.Bind("Mercenaries", "ReviewLedgerPath", "",
            "Independent provenance ledger matching the reviewed manifest rows.").Value;
        string digest = cfg.Bind("Mercenaries", "TrustedReviewLedgerSha256", "",
            "Reviewer-provided independent SHA256 pin, not a digest generated from an untrusted ledger.").Value;
        string levels = cfg.Bind("Mercenaries", "LocalXpThresholds", "",
            "Explicit local cumulative XP thresholds (comma-separated, starts at 0). No retail values inferred.").Value;
        int trainingSlots = cfg.Bind("Mercenaries", "LocalTrainingSlots", 0, "0 hides new Training Grounds sessions.").Value;
        int trainingRate = cfg.Bind("Mercenaries", "LocalTrainingXpPerHour", 0, "Explicit local XP per hour.").Value;
        int trainingPool = cfg.Bind("Mercenaries", "LocalTrainingXpPool", 0, "Explicit local XP session cap.").Value;
        string tasks = cfg.Bind("Mercenaries", "LocalTaskRules", "",
            "Optional local task rows: taskId,quota,bountyId,actorId,abilityId,rewardCoins,effect; separate rows with semicolon.").Value;
        int dailySlots = cfg.Bind("Mercenaries", "LocalDailyVisitors", 0, "0 disables generation of daily visitors.").Value;
        int dailyCoins = cfg.Bind("Mercenaries", "LocalDailyRewardCoins", 0, "Explicit local reward, not retail.").Value;
        int dailyLimit = cfg.Bind("Mercenaries", "LocalDailyActiveLimit", 3, "Local active daily visitor limit.").Value;
        string villagePath = cfg.Bind("Mercenaries", "ReviewedVillageRulesPath", "", "Optional independently reviewed Village rules XML.").Value;
        string villagePin = cfg.Bind("Mercenaries", "TrustedVillageRulesSha256", "", "Reviewer-provided independent Village rules digest.").Value;
        int seasonDays = cfg.Bind("Mercenaries", "LocalPitSeasonDays", 0, "0 disables season rollover. Explicitly local season duration.").Value;
        int seasonStart = cfg.Bind("Mercenaries", "LocalPitSeasonStartingRating", 0, "Explicit local season starting rating.").Value;
        int seasonMin = cfg.Bind("Mercenaries", "LocalPitSeasonMinimumGames", 1, "Local minimum games for seasonal reward.").Value;
        string seasonTiers = cfg.Bind("Mercenaries", "LocalPitSeasonRewardTiers", "", "Optional local minimumPeak,coinsPerOwnedMercenary; separate tiers with semicolon.").Value;
        bool scalePitStats = cfg.Bind("Mercenaries", "LocalScalePitStats", false, "Opt in to approximate level-aware local Fighting Pit stats.").Value;
        if (!enabled) return;
        try
        {
            using (var manifestFile = OpenLocal(manifest))
            using (var ledgerFile = OpenLocal(ledger))
            using (var villageFile = string.IsNullOrWhiteSpace(villagePath) ? null : OpenLocal(villagePath))
                content = MercenariesRuntimeContent.Load(true, manifestFile, ledgerFile, digest, levels, trainingSlots,
                    trainingRate, trainingPool, tasks, dailySlots, dailyCoins, dailyLimit, villageFile, villagePin,
                    seasonDays, seasonStart, seasonMin, seasonTiers, scalePitStats);
        }
        catch (Exception error)
        {
            content = null;
            log?.LogWarning("MERCENARIES disabled: invalid or unavailable reviewed local configuration (" + error.GetType().Name + ").");
        }
    }

    private static FileStream OpenLocal(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.StartsWith("//", StringComparison.Ordinal) ||
            value.StartsWith(@"\\", StringComparison.Ordinal) || !Path.IsPathRooted(value))
            throw new ArgumentException("An explicit absolute local file path is required.");
        return File.OpenRead(value);
    }

    private static bool AtModes() => SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.GAME_MODE
        && !SceneMgr.Get().IsTransitioning();
    private static bool Available() => ready && ReferenceEquals(preparedProfile, LocalLadder.Profile);

    internal static void Tick()
    {
        if (session != null && (!session.IsCurrent || !AtModes()))
        {
            // The existing local run guard prevents another game from replacing
            // a pending Mercenaries transaction. Keep a failed close retryable.
            if (Time.realtimeSinceStartup >= nextCloseRetry)
            {
                nextCloseRetry = Time.realtimeSinceStartup + 1f;
                Close();
            }
        }
        if (content == null) return;
        var profile = LocalLadder.Profile;
        if (!ReferenceEquals(profile, preparedProfile))
        {
            preparedProfile = profile;
            try { ready = content.IsReady(profile); }
            catch (Exception error)
            {
                ready = false;
                log?.LogWarning("MERCENARIES profile/content not ready (" + error.GetType().Name + ").");
            }
        }
        if (!ready || registered || unavailableRow || !SceneMgr.IsInitialized() ||
            SceneMgr.Get().IsTransitioning() || Time.realtimeSinceStartup < nextRegisterRetry) return;
        var scene = SceneMgr.Get().GetMode();
        if (scene != SceneMgr.Mode.HUB && scene != SceneMgr.Mode.GAME_MODE) return;
        nextRegisterRetry = Time.realtimeSinceStartup + 1f;
        try
        {
            // Original standalone integration also identified this mode by its
            // linked scene. Read only the existing display row on the installed
            // client; never export or store it or guess a game record identity.
            var record = GameDbf.GameMode?.GetRecords()?.FirstOrDefault(row =>
                string.Equals(row.LinkedScene, "LETTUCE_VILLAGE", StringComparison.OrdinalIgnoreCase));
            if (record == null || string.IsNullOrEmpty(record.GameModeButtonState)) return;
            registered = NativeModesMenu.TryAddUnique(new NativeModesMenu.Entry(record.GameModeButtonState,
                "Mercenaries (local preview)", "Own a party, explore reviewed bounties, and battle local AI. Experimental local presentation.",
                Available, Open));
            if (!registered)
            {
                unavailableRow = true;
                log?.LogWarning("MERCENARIES disabled: native Modes row state conflicts with another entry.");
            }
        }
        catch (Exception error)
        {
            if (!rowErrorLogged)
            {
                rowErrorLogged = true;
                log?.LogWarning("MERCENARIES entry remains hidden while the native Modes row cannot be read (" + error.GetType().Name + ").");
            }
        }
    }

    private static void Open()
    {
        if (!Available() || !AtModes() || session != null) return;
        try
        {
            session = content.Open(LocalLadder.Profile, () => LocalLadder.Profile);
            page = 0; scroll = Vector2.zero; message = ""; selectedMercenary = 0;
            editingTeam = null; confirmRetire = confirmConcede = false;
            ResetChoice();
        }
        catch (Exception error)
        {
            log?.LogWarning("MERCENARIES could not open local presentation (" + error.GetType().Name + ").");
        }
    }

    internal static void Close()
    {
        if (session == null) return;
        try
        {
            session.Close();
            session = null;
            message = "";
            editingTeam = null;
            ResetChoice();
        }
        catch (Exception error) { message = "Close did not finish. The local save was left retryable: " + error.Message; }
    }

    private static void Act(Action action)
    {
        try { action(); message = ""; }
        catch (Exception error) { message = error.Message; }
    }
    private static bool Click(string title, bool enabled = true)
    {
        bool old = GUI.enabled;
        GUI.enabled = old && enabled;
        try { return GUILayout.Button(title); }
        finally { GUI.enabled = old; }
    }
    private static int NextSeed() => unchecked(Environment.TickCount + ++seedCounter);
    private static void ResetChoice() { selectedActor = 0; selectedAbility = -1; }

    internal static void Draw()
    {
        if (session == null || !session.IsCurrent || !AtModes()) return;
        Rect area = new Rect(18f, 18f, Math.Max(260f, Screen.width - 36f), Math.Max(220f, Screen.height - 36f));
        GUI.Box(area, "");
        GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 12f, area.width - 24f, area.height - 24f));
        try
        {
            GUILayout.Label("SoloStone • Mercenaries • Experimental local text presentation");
            GUILayout.Label("Admitted local rules only; reconstructed enemy passives and rewards may differ from the original.");
            if (!string.IsNullOrEmpty(message)) GUILayout.Label(message);
            if (Click("Return to Modes")) { Close(); return; }

            if (!session.InBattle)
            {
                GUILayout.BeginHorizontal();
                try
                {
                    string[] names = { "Village", "Collection & party", "Bounties", "Fighting Pit" };
                    for (int i = 0; i < names.Length; i++)
                        if (Click(page == i ? "[" + names[i] + "]" : names[i])) { page = i; scroll = Vector2.zero; }
                }
                finally { GUILayout.EndHorizontal(); }
                GUILayout.Label("Party: " + string.Join(", ", session.Party.Select(id => "#" + id)));
            }
            scroll = GUILayout.BeginScrollView(scroll);
            try
            {
                if (session.InBattle) DrawBattle();
                else if (page == 0) DrawVillage();
                else if (page == 1) DrawCollection();
                else if (page == 2) DrawBounties();
                else DrawPit();
            }
            finally { GUILayout.EndScrollView(); }
        }
        catch (Exception error) { message = error.Message; }
        finally { GUILayout.EndArea(); }
    }

    private static string MercenaryLabel(int id)
    {
        var def = session.GetRow(MercenariesContentKind.Unit, id);
        return (def?.Name ?? "Mercenary #" + id) + (def == null ? " (not admitted)" : " [" + def.Role + "]");
    }
    private static string ContentLabel(MercenariesContentKind kind, int id)
    {
        var row = session.GetRow(kind, id);
        return (row?.Name ?? kind + " #" + id) + (row?.Effect == null ? "" : " • " + row.Effect);
    }

    private static void DrawVillage()
    {
        var state = session.State;
        GUILayout.Label("Village");
        GUILayout.Label("Owned mercenaries: " + state.Collection.Count(m => m.Owned) +
            " | Completed bounties: " + state.Clears.Sum(c => c.Count));
        if (session.DailyAvailable && Click("Refresh today's daily visitors")) Act(() => session.RefreshDaily(DateTime.Today));
        if (state.Daily != null)
            foreach (var daily in state.Daily.Quests)
            {
                GUILayout.Label("Visitor #" + daily.VisitorId + ": clear bounty #" + daily.BountyId +
                    " with mercenary #" + daily.RequiredMercenaryId + " • " + daily.Status + " • " + daily.RewardCoins + " coins");
                GUILayout.BeginHorizontal();
                try
                {
                    if (Click("Accept", daily.Status == MercenariesDailyQuestStatus.Offered))
                        Act(() => session.AcceptDaily(daily.QuestId));
                    if (Click("Decline", daily.Status == MercenariesDailyQuestStatus.Offered || daily.Status == MercenariesDailyQuestStatus.Accepted))
                        Act(() => session.DeclineDaily(daily.QuestId));
                    if (Click("Claim", daily.Status == MercenariesDailyQuestStatus.Complete))
                        Act(() => session.ClaimDaily(daily.QuestId));
                }
                finally { GUILayout.EndHorizontal(); }
            }
        if (!session.DailyAvailable) GUILayout.Label("New daily visitors require explicitly configured local rules.");
        if (!session.TrainingAvailable) GUILayout.Label("Training Grounds require explicitly configured local rules.");
        GUILayout.Label("Use Collection to view levels, train mercenaries, and accept admitted personal tasks.");
        DrawVillageEconomy(state);
    }

    private static void DrawVillageEconomy(LocalMercenariesState state)
    {
        var rules = session.VillageRules;
        if (rules == null)
        {
            GUILayout.Label("Village economy disabled: independently reviewed rules are not configured.");
            return;
        }
        if (state.Village == null)
        {
            if (Click("Initialize reviewed Village economy")) Act(() => session.InitializeVillage(NextSeed()));
            return;
        }
        var village = state.Village;
        long seq = village.Sequence; // stale UI events must not repeat a purchase or pack
        GUILayout.Label("Supplies " + village.Supplies + " • Renown " + village.Renown + " • Packs " + village.Packs);
        if (Click("Open a local Mercenaries pack", village.Packs > 0)) Act(() => session.OpenPack(seq));
        if (village.LastPack != null)
            foreach (var item in village.LastPack.Pack)
                GUILayout.Label("Last pack: " + item.Kind + " • unit #" + item.MercenaryId +
                    (item.PortraitId > 0 ? " • portrait #" + item.PortraitId : "") + (item.Coins > 0 ? " • coins " + item.Coins : ""));
        foreach (var offer in rules.Offers.Values.OrderBy(o => o.Id))
            if (Click("Offer #" + offer.Id + " • " + offer.Kind + " x" + offer.Amount +
                (offer.Mercenary > 0 ? " unit #" + offer.Mercenary : "") + (offer.Portrait > 0 ? " portrait #" + offer.Portrait : "") +
                " • " + offer.Cost + " " + offer.Currency,
                (offer.Currency == MercenariesVillageCurrency.Supplies ? village.Supplies : village.Renown) >= offer.Cost))
                Act(() => session.BuyVillage(offer.Id, seq));
        foreach (var building in rules.Buildings.Values.OrderBy(b => b.Id))
        {
            int rank = village.BuildingRank(building.Id);
            GUILayout.Label("Building #" + building.Id + " • Rank " + rank + "/" + building.MaximumRank);
            if (rank < building.MaximumRank && Click("Upgrade building #" + building.Id + " for " + building.NextCost(rank) + " supplies",
                building.NextCost(rank) <= village.Supplies)) Act(() => session.UpgradeVillageBuilding(building.Id, rank, seq));
        }
        foreach (var reward in rules.BountyRewards.Values)
        {
            int earned = state.Clears.FirstOrDefault(c => c.BountyId == reward.Bounty)?.Count ?? 0;
            int paid = village.ClaimedBountyClears.FirstOrDefault(c => c.BountyId == reward.Bounty)?.Count ?? 0;
            if (earned > paid && Click("Claim unclaimed Village rewards from bounty #" + reward.Bounty))
                Act(() => session.ClaimVillageBounty(reward.Bounty, seq));
        }
        foreach (var merc in state.Collection.Where(m => m.Owned && rules.Units.ContainsKey(m.Id)))
        {
            foreach (var portrait in village.Portraits.Where(p => p.MercenaryId == merc.Id))
            {
                bool equipped = village.EquippedPortraits.Any(p => p.MercenaryId == merc.Id && p.PortraitId == portrait.PortraitId);
                if (Click((equipped ? "Default portrait of " : "Equip portrait #" + portrait.PortraitId + " on ") + MercenaryLabel(merc.Id)))
                    Act(() => session.EquipPortrait(merc.Id, equipped ? 0 : portrait.PortraitId, seq));
            }
            if (Click("Convert excess coins of #" + merc.Id + " into Renown", merc.Coins >= rules.Units[merc.Id].CoinsPerRenown))
                Act(() => session.ConvertCoins(merc.Id, seq));
        }
        foreach (var upgrade in rules.Mythic)
        {
            int rank = village.MythicRank(upgrade.Mercenary, upgrade.Kind, upgrade.Item);
            long cost;
            try { cost = upgrade.NextCost(rank); } catch (InvalidOperationException) { continue; }
            if (Click("Mythic " + upgrade.Kind + " #" + upgrade.Item + " • Rank " + rank + " • " + cost + " Renown", village.Renown >= cost))
                Act(() => session.UpgradeMythic(upgrade.Mercenary, upgrade.Kind, upgrade.Item, rank, seq));
        }
    }

    private static void DrawCollection()
    {
        var state = session.State;
        GUILayout.Label("Saved parties");
        foreach (var team in state.Teams)
        {
            GUILayout.BeginHorizontal();
            try
            {
                GUILayout.Label(team.Name + " • " + string.Join(", ", team.Party.Select(id => "#" + id)));
                if (Click("Load")) Act(() => { session.LoadTeam(team.Id); editingTeam = team.Id; teamName = team.Name; });
                if (Click(NativeStrings.Get("GLUE_COLLECTION_DECK_DELETE", "Delete"))) Act(() => { session.DeleteTeam(team.Id); if (editingTeam == team.Id) editingTeam = null; });
            }
            finally { GUILayout.EndHorizontal(); }
        }
        teamName = GUILayout.TextField(teamName, 100);
        if (Click("Save new party")) Act(() => editingTeam = session.SaveTeam(null, teamName).Id);
        if (Click("Update loaded party", editingTeam != null)) Act(() => session.SaveTeam(editingTeam, teamName));
        GUILayout.Label("Collection – select a mercenary for abilities, equipment, training and tasks");
        foreach (var row in session.Mercenaries)
        {
            var member = state.Collection.FirstOrDefault(m => m.Id == row.Id);
            bool owned = member?.Owned == true;
            GUILayout.BeginHorizontal();
            try
            {
                if (Click((selectedMercenary == row.Id ? "▶ " : "") + MercenaryLabel(row.Id) +
                    (owned ? " • Lv " + session.Level(row.Id) + " • " + member.Coins + " coins" : " • craft " + row.CraftCost)))
                    selectedMercenary = row.Id;
                if (!owned && Click("Craft", (member?.Coins ?? 0) >= row.CraftCost)) Act(() => session.Craft(row.Id));
                if (owned && !session.Party.Contains(row.Id) && Click("Add", session.Party.Count < 6))
                    Act(() => session.AddPartyMember(row.Id));
                else if (owned && session.Party.Contains(row.Id))
                {
                    if (Click("Remove")) Act(() => session.RemovePartyMember(row.Id));
                    int index = Array.IndexOf(session.Party.ToArray(), row.Id);
                    if (Click("Earlier", index > 0)) Act(() => session.MovePartyMember(row.Id, -1));
                    if (Click("Later", index >= 0 && index < session.Party.Count - 1)) Act(() => session.MovePartyMember(row.Id, 1));
                }
            }
            finally { GUILayout.EndHorizontal(); }
        }

        if (selectedMercenary == 0) return;
        var selected = session.GetRow(MercenariesContentKind.Unit, selectedMercenary);
        var progress = state.Collection.FirstOrDefault(m => m.Id == selectedMercenary);
        if (selected == null || progress?.Owned != true) return;
        GUILayout.Label("Details: " + MercenaryLabel(selectedMercenary));
        foreach (int ability in selected.Abilities)
        {
            var row = session.GetRow(MercenariesContentKind.Ability, ability);
            if (row == null) continue;
            int rank = session.AbilityRank(selectedMercenary, ability);
            GUILayout.Label(ContentLabel(MercenariesContentKind.Ability, ability) + " • Rank " + rank);
            if (rank > 0 && rank < row.Ranks.Count && Click("Upgrade for " + row.Ranks[rank].Cost + " coins", progress.Coins >= row.Ranks[rank].Cost))
                Act(() => session.UpgradeAbility(selectedMercenary, ability, rank));
        }
        foreach (int equipment in selected.Equipment)
        {
            var row = session.GetRow(MercenariesContentKind.Equipment, equipment);
            if (row == null) continue;
            int rank = session.EquipmentRank(selectedMercenary, equipment);
            GUILayout.Label(ContentLabel(MercenariesContentKind.Equipment, equipment) + " • Rank " + rank);
            if (rank > 0 && rank < row.Ranks.Count && Click("Upgrade for " + row.Ranks[rank].Cost + " coins", progress.Coins >= row.Ranks[rank].Cost))
                Act(() => session.UpgradeEquipment(selectedMercenary, equipment, rank));
            if (rank > 0 && Click(progress.EquippedEquipmentId == equipment ? "Unequip" : "Equip"))
                Act(() => session.Equip(selectedMercenary, progress.EquippedEquipmentId == equipment ? 0 : equipment));
        }
        if (progress.Training == null && session.TrainingAvailable && Click("Start training"))
            Act(() => session.StartTraining(selectedMercenary, DateTime.UtcNow.Ticks));
        else if (progress.Training != null)
        {
            string trainingId = progress.Training.SessionId;
            GUILayout.Label("Training started " + new DateTime(progress.Training.StartedUtcTicks, DateTimeKind.Utc));
            if (Click("Collect training XP", session.TrainingAvailable))
                Act(() => session.CollectTraining(selectedMercenary, trainingId, DateTime.UtcNow.Ticks));
            if (Click("Stop training")) Act(() => session.StopTraining(selectedMercenary, trainingId));
        }
        foreach (var task in session.Tasks(selectedMercenary))
        {
            var record = progress.Tasks.FirstOrDefault(t => t.TaskId == task.Id);
            GUILayout.Label(ContentLabel(MercenariesContentKind.Task, task.Id) + " • " +
                (record == null ? "Available" : record.Claimed ? "Claimed" : "Progress " + record.Progress));
            if (record == null && Click("Accept task")) Act(() => session.AcceptTask(selectedMercenary, task.Id));
            else if (record != null && !record.Claimed && Click("Claim completed task"))
                Act(() => session.ClaimTask(selectedMercenary, task.Id));
        }
    }

    private static void DrawBounties()
    {
        var state = session.State;
        var run = state.Run;
        if (run?.Active != true)
        {
            foreach (int bounty in session.BountyIds)
            {
                var row = session.GetRow(MercenariesContentKind.Bounty, bounty);
                int clears = state.Clears.FirstOrDefault(c => c.BountyId == bounty)?.Count ?? 0;
                if (Click("Start " + ContentLabel(MercenariesContentKind.Bounty, bounty) + " (" + (row.Heroic ? "Heroic" : "Normal") + ") • Clears " + clears, session.Party.Count != 0))
                    Act(() => { session.StartBounty(bounty, NextSeed(), 3); confirmRetire = false; });
            }
            if (session.BountyIds.Count == 0) GUILayout.Label("No reviewed playable bounty available.");
            return;
        }
        GUILayout.Label("Active " + ContentLabel(MercenariesContentKind.Bounty, run.BountyId) + " • Party " + string.Join(", ", run.Party.Select(MercenaryLabel)));
        if (run.PendingTreasure != null)
        {
            var offer = run.PendingTreasure;
            GUILayout.Label("Choose a treasure for " + MercenaryLabel(offer.MercenaryId));
            foreach (var choice in offer.Choices)
                if (Click(ContentLabel(MercenariesContentKind.Treasure, choice.TreasureId) + " • Rank " + choice.Rank))
                    Act(() => session.ChooseTreasure(run.MapId, offer.OfferId, offer.MercenaryId, choice.TreasureId, choice.Rank));
            if (Click("Skip this treasure offer")) Act(() => session.SkipTreasure(run.MapId, offer.OfferId));
        }
        else
        {
            foreach (var node in run.Nodes.OrderBy(n => n.Row).ThenBy(n => n.Id))
                if (Click("Row " + node.Row + " • " + node.Kind + " " + ContentLabel(MercenariesContentKind.Encounter, node.EncounterId) + " • " + node.State,
                    node.State == MercenariesNodeState.Unlocked && run.FightId == null))
                    Act(() => { session.StartEncounter(run.MapId, node.Id, NextSeed()); ResetChoice(); });
        }
        if (Click(confirmRetire ? "Confirm retire this bounty (no clear reward)" : "Retire this bounty"))
        {
            if (confirmRetire) Act(() => { session.RetireBounty(run.MapId); confirmRetire = false; });
            else confirmRetire = true;
        }
        if (confirmRetire && Click("Keep bounty")) confirmRetire = false;
    }

    private static void DrawPit()
    {
        var pit = session.State.FightingPit;
        if (pit != null)
        {
            GUILayout.Label("Local rating " + pit.Rating + " (peak " + pit.Peak + ") • W " + pit.Wins +
                " / L " + pit.Losses + " / D " + pit.Draws + " / Concedes " + pit.Concedes);
            GUILayout.Label("Chest progress " + pit.ChestWins + "/5");
            if (pit.Season != null)
            {
                GUILayout.Label("Season " + pit.Season.Id + " • Peak " + pit.Season.Peak +
                    " • " + pit.Season.Wins + " wins, " + pit.Season.Losses + " losses");
                if (session.SeasonAvailable && Click("Claim due local season and begin next"))
                    Act(() => session.AdvanceSeason(pit.Season.Id, DateTime.UtcNow));
            }
            foreach (var result in pit.History.AsEnumerable().Reverse().Take(10))
                GUILayout.Label(ContentLabel(MercenariesContentKind.Team, result.OpponentId) + " • " + result.Outcome + " • " + result.Before + " → " + result.After);
        }
        if (Click("Fight local AI", session.Party.Count == 6 && session.TeamIds.Count > 0))
            Act(() => { session.StartFightingPit(NextSeed()); ResetChoice(); });
        if (session.TeamIds.Count == 0) GUILayout.Label("No reviewed AI teams.");
    }

    private static string CombatLabel(MercenariesContentKind kind, string id) => int.TryParse(id, out int parsed) ? ContentLabel(kind, parsed) : kind + " #" + id;

    private static string UnitText(SoloStone.Mercenaries.CombatantView unit) => "#" + unit.RuntimeId + " • " + CombatLabel(MercenariesContentKind.Unit, unit.Definition.Id) + " " +
        unit.Definition.Role + " • Lv " + unit.Definition.EffectiveLevel + " • " + unit.Attack + "/" + unit.Health + " (" + unit.Zone + ")" +
        (unit.Shield ? " Shield" : "") + (unit.HasTaunt ? " Taunt" : "") + (unit.Frozen ? " Frozen" : "") + (unit.Rooted ? " Rooted" : "");

    private static void DrawBattle()
    {
        var phase = session.Phase;
        GUILayout.Label("Battle | Turn " + session.Turn + " | " + phase);
        var units = session.Units;
        foreach (var unit in units.Where(u => u.Side == SoloStone.Mercenaries.CombatSide.Opponent))
            GUILayout.Label("Opponent " + UnitText(unit));
        if (session.Result != SoloStone.Mercenaries.CombatResult.Ongoing)
        {
            GUILayout.Label("Result: " + session.Result);
            if (Click("Save result and continue")) Act(() => { session.FinishBattle(); ResetChoice(); confirmConcede = false; });
            return;
        }

        foreach (var unit in units.Where(u => u.Side == SoloStone.Mercenaries.CombatSide.Player))
        {
            GUILayout.Label("You " + UnitText(unit));
            if (phase == SoloStone.Mercenaries.CombatPhase.Nomination && unit.Zone == SoloStone.Mercenaries.CombatZone.Reserve &&
                Click("Deploy " + unit.RuntimeId, session.RequiredNomination > 0))
                Act(() => { if (!session.Deploy(unit.RuntimeId)) throw new InvalidOperationException("Cannot deploy."); });
            if (phase != SoloStone.Mercenaries.CombatPhase.Preparation || unit.Zone != SoloStone.Mercenaries.CombatZone.Active) continue;
            string queued = session.Queued(unit.RuntimeId);
            if (queued.Length != 0) GUILayout.Label("Queued: " + queued);
            for (int i = 0; i < unit.Definition.Abilities.Count; i++)
            {
                var ability = unit.Definition.Abilities[i];
                bool usable = ability.Unlocked && unit.Cooldowns[i] == 0 && !unit.Frozen && !(unit.Rooted && ability.IsAttack);
                if (!Click(CombatLabel(MercenariesContentKind.Ability, ability.Id) + " • Speed " + ability.Speed + " • CD " + unit.Cooldowns[i], usable)) continue;
                int abilityIndex = i;
                if (ability.TargetMode == SoloStone.Mercenaries.TargetMode.None)
                    Act(() => { if (!session.QueueAbility(unit.RuntimeId, abilityIndex, 0)) throw new InvalidOperationException("Cannot queue ability."); ResetChoice(); });
                else { selectedActor = unit.RuntimeId; selectedAbility = i; }
            }
            if (queued.Length != 0 && Click("Clear queued ability")) Act(() => session.ClearAbility(unit.RuntimeId));
        }
        if (phase == SoloStone.Mercenaries.CombatPhase.Nomination && Click("Confirm deployment (fills remaining positions)"))
            Act(() => { if (!session.ConfirmDeployment()) throw new InvalidOperationException("Cannot confirm deployment."); ResetChoice(); });
        if (phase == SoloStone.Mercenaries.CombatPhase.Preparation)
        {
            if (selectedAbility >= 0)
            {
                GUILayout.Label("Select a legal target");
                foreach (int id in session.Targets(selectedActor, selectedAbility))
                    if (Click("Target " + UnitText(units.Single(u => u.RuntimeId == id))))
                        Act(() => { if (!session.QueueAbility(selectedActor, selectedAbility, id)) throw new InvalidOperationException("Cannot queue ability."); ResetChoice(); });
                if (Click("Cancel ability selection")) ResetChoice();
            }
            if (Click("Resolve turn (unselected units pass)", selectedAbility < 0))
                Act(() => { if (!session.ResolveTurn()) throw new InvalidOperationException("Cannot resolve turn."); ResetChoice(); });
        }
        if (Click(confirmConcede ? "Confirm concede" : "Concede"))
        {
            if (confirmConcede) Act(() => { session.Concede(); confirmConcede = false; });
            else confirmConcede = true;
        }
        if (confirmConcede && Click("Keep fighting")) confirmConcede = false;
        GUILayout.Label("Recent combat events");
        foreach (var e in session.RecentEvents) GUILayout.Label("T" + e.Turn + " " + e.Kind + " " + e.Actor + " → " + e.Target + " " + e.Amount);
    }
}
