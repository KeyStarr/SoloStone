using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

/// <summary>
/// Startup smoke check without Unity: every method/field the plugin patches or binds by reflection exists with the exact
/// signature in the INSTALLED client and SoloStone builds, and the embedded resources are present. args: gameRoot pluginDll
/// </summary>
public static class PatchTargets
{
    static int failures;

    public static int Main(string[] args)
    {
        string game = args[args.Length - 2], dll = args[args.Length - 1];
        var acs = Assembly.LoadFrom(Path.Combine(game, @"Hearthstone_Data\Managed\Assembly-CSharp.dll"));
        var solo = Assembly.LoadFrom(Path.Combine(game, @"BepInEx\plugins\SoloStone.Plugin.dll"));
        var engine = Assembly.LoadFrom(Path.Combine(game, @"BepInEx\plugins\SabberStoneCore.dll"));
        var duels = Assembly.LoadFrom(dll);
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        Func<Assembly, string, Type> T = (a, n) => { var t = a.GetType(n); if (t == null) Fail("type " + n); return t; };
        Action<Type, string, Type[]> M = (t, n, sig) =>
        {
            if (t == null) return;
            var m = sig == null ? t.GetMethods(all).FirstOrDefault(x => x.Name == n) : t.GetMethod(n, all, null, sig, null);
            if (m == null) Fail(t.FullName + "::" + n + "(" + (sig == null ? "*" : string.Join(",", sig.Select(x => x == null ? "?" : x.Name).ToArray())) + ")");
            else Console.WriteLine("ok   " + t.FullName + "::" + n);
        };
        Action<Type, string> F = (t, n) => { if (t != null && t.GetField(n, all) == null) Fail(t.FullName + "." + n); else Console.WriteLine("ok   " + t.FullName + "." + n); };

        var box = T(acs, "Box"); var bmb = T(acs, "BoxMenuButton"); var peg = T(acs, "PegUIElement"); var uie = T(acs, "UIEvent");
        var home = T(solo, "NativeHomeUI");
        M(home, "DisableMode", new[] { box, bmb });
        M(home, "IsUnavailableMode", new[] { box, peg });
        M(home, "LabelFanModes", new[] { box, typeof(Action<string>) });
        M(box, "OnButtonPressed", new[] { uie });
        M(box, "OnBattleGroundsButtonPressed", new[] { uie });
        M(box, "OnButtonMouseOver", new[] { uie });
        F(box, "m_BattleGroundsButton"); F(box, "m_PlayButton");
        var probe = T(solo, "NativeUIProbe");
        M(probe, "get_PickerCanStart", new Type[0]);
        M(probe, "StartPicked", new[] { typeof(bool) });
        var profile = T(solo, "LocalProfile");
        M(profile, "IsDeckComplete", new[] { typeof(long) });
        M(profile, "GetDraft", new[] { typeof(long) });
        M(profile, "OwnedCount", new[] { typeof(string), typeof(int) });
        F(profile, "armedDebugScenario");
        var record = T(solo, "LocalMatchRecord");
        M(profile, "BeginLaunch", new[] { typeof(string), typeof(string), typeof(int), T(solo, "NpcEncounter"), T(solo, "LocalAchievementPendingContext"),
            typeof(string), typeof(Action<>).MakeGenericType(record), T(solo, "LocalPlacementOpponent") });
        var localLadderType = T(solo, "LocalLadder");
        M(localLadderType, "get_Profile", new Type[0]);
        M(localLadderType, "StartSelected", new[] { typeof(string), T(solo, "LocalDeck"), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
        M(T(solo, "ClientBridge"), "StartLocalMatch", null);
        F(T(solo, "ClientBridge"), "match");
        var nativeMatch = T(solo, "NativeMatch");
        var localDeckCard = T(solo, "LocalDeckCard");
        F(nativeMatch, "premiumDeckCards"); F(localDeckCard, "Id"); F(localDeckCard, "Premium");
        var premiumCards = nativeMatch.GetField("premiumDeckCards", all);
        if (premiumCards != null)
        {
            if (premiumCards.FieldType != localDeckCard.MakeArrayType()) Fail("NativeMatch premium array has changed type");
            else
            {
                var instance = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(nativeMatch);
                var entries = Array.CreateInstance(localDeckCard, 1);
                premiumCards.SetValue(instance, entries);
                if (!ReferenceEquals(premiumCards.GetValue(instance), entries)) Fail("NativeMatch cannot receive the Duels deck versions");
            }
        }
        M(T(acs, "AdventureDungeonCrawlDisplay"), "SetUpDeckList", null);
        M(T(acs, "AdventureDungeonCrawlDeckTray"), "AddCard", new[] { typeof(string), T(acs, "Actor"), typeof(Action) });
        // 0.32: the admitted expansions in the native Duels deck builder
        var gameUtils = T(acs, "GameUtils"); var entityDef = T(acs, "EntityDef"); var collectionDeck = T(acs, "CollectionDeck");
        M(gameUtils, "IsWildCard", new[] { entityDef }); M(gameUtils, "IsStandardCard", new[] { entityDef }); M(gameUtils, "IsCardRotated", new[] { entityDef, typeof(DateTime) });
        M(gameUtils, "IsCardGameplayEventActive", new[] { typeof(string) }); M(gameUtils, "IsBanned", new[] { collectionDeck, entityDef });
        if (gameUtils != null && !gameUtils.GetMethods(all).Any(m => m.Name == "IsCardValidForFormat" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == entityDef)) Fail("GameUtils::IsCardValidForFormat(FormatType,EntityDef)");
        var findCards = T(acs, "CollectionManager").GetMethods(all).Where(m => m.Name == "FindCards").ToList();
        if (findCards.Count != 1 || !findCards[0].GetParameters().Any(p => p.Name == "theseCardSets" && p.ParameterType.Name == "TAG_CARD_SET[]")) Fail("CollectionManager::FindCards(theseCardSets)");
        var tray = T(acs, "DeckPickerTrayDisplay");
        M(tray, "SelectCustomDeck", new[] { T(acs, "CollectionDeckBoxVisual") });
        F(tray, "m_customPages"); F(T(acs, "CustomDeckPage"), "m_customDecks");
        M(T(acs, "PegUI"), "MouseInputUpdate", new Type[0]);
        M(T(acs, "InputManager"), "Update", new Type[0]);
        M(T(acs, "InputManager"), "HandleKeyboardInput", new Type[0]);
        M(T(acs, "DefLoader"), "GetCardDef", new[] { typeof(string) });
        M(T(acs, "CardDef"), "GetPortraitTexture", null);
        M(T(acs, "GameStrings"), "Get", new[] { typeof(string) });
        M(probe, "Navigate", new[] { T(acs, "SceneMgr+Mode") ?? acs.GetType("SceneMgr").GetNestedType("Mode") });
        M(probe, "ConfigureHomeButtons", new[] { box, typeof(bool) });
        var scroll = T(acs, "BoxScrollButton");
        foreach (var n in new[] { "IsFeatureActive", "TriggerPress", "TriggerRelease", "TriggerOver", "TriggerOut", "SetDisabledVisuals", "CanDownloadMode" }) M(scroll, n, new Type[0]);
        M(box, "SetBoxButtonInteractions", new[] { typeof(bool), bmb, typeof(bool) });
        F(box, "OnPressDisabledButtons"); F(box, "OnHoverDisabledButtons"); M(box, "get_ActiveBoxButtonMaterial", new Type[0]);
        M(T(acs, "GameUtils"), "IsCardGameplayEventActive", new[] { typeof(string) });
        M(T(acs, "MulliganManager"), "OnMulliganButtonReleased", new[] { uie }); F(T(acs, "MulliganManager"), "m_waitingForUserInput");
        F(T(acs, "EndGameScreen"), "m_hitbox"); M(peg, "TriggerRelease", new Type[0]);
        M(T(acs, "AssetLoader"), "Get", new Type[0]); M(T(acs, "AssetLoader"), "LoadTexture", null); M(T(acs, "AssetLoader"), "LoadMaterial", null);
        M(T(acs, "GameState"), "SendOption", new Type[0]); M(T(acs, "InputManager"), "DoEndTurnButton", new Type[0]);
        M(T(acs, "InputManager"), "DoNetworkResponse", null);
        // 0.3: Duels-only mulligan-guide fix and the (experimental) original-screen bridge.
        M(T(acs, "Options"), "GetBoolImpl", new[] { T(acs, "Option"), typeof(bool).MakeByRefType() });
        Action<Type, string> U = (t, n) =>   // patched by name only: must be exactly one method (AccessTools.Method throws on overloads)
        {
            if (t == null) return;
            int count = t.GetMethods(all).Count(x => x.Name == n);
            if (count != 1) Fail(t.FullName + "::" + n + " (" + count + " overloads, expected 1)"); else Console.WriteLine("ok   " + t.FullName + "::" + n + " (unique)");
        };
        var gsdm = T(acs, "GameSaveDataManager");
        var keyId = T(acs, "GameSaveKeyId"); var subkeyId = T(acs, "GameSaveKeySubkeyId");
        var subReq = gsdm == null ? null : gsdm.GetNestedType("SubkeySaveRequest", all);
        var reqCb = gsdm == null ? null : gsdm.GetNestedType("OnRequestDataResponseDelegate", all);
        var saveCb = gsdm == null ? null : gsdm.GetNestedType("OnSaveDataResponseDelegate", all);
        var listOf = typeof(System.Collections.Generic.List<>);
        M(gsdm, "Request", new[] { keyId, reqCb });
        M(gsdm, "Request", new[] { listOf.MakeGenericType(keyId), reqCb });
        M(gsdm, "SaveSubkey", new[] { subReq, saveCb });
        M(gsdm, "SaveSubkeys", new[] { listOf.MakeGenericType(subReq), saveCb });
        M(gsdm, "ClearLocalData", new[] { keyId });
        M(gsdm, "SaveSubkeyToLocalCache", new[] { subReq });
        if (subReq != null && subReq.GetConstructor(all, null, new[] { keyId, subkeyId, typeof(long[]) }, null) == null) Fail("SubkeySaveRequest(key,subkey,long[])");
        else Console.WriteLine("ok   SubkeySaveRequest(key,subkey,long[])");
        U(probe, "Preferences"); U(probe, "SavePreferences"); U(probe, "EnsurePreference");
        var config = T(acs, "AdventureConfig");
        M(config, "ShouldDisplayAdventure", new[] { T(acs, "AdventureDbId") });
        M(config, "SetSelectedAdventureMode", new[] { T(acs, "AdventureDbId"), T(acs, "AdventureModeDbId") });
        U(config, "GetSubSceneFromMode"); U(config, "SubSceneGoBack"); U(config, "ChangeSubScene"); U(config, "SetMission");
        M(config, "ResetSubScene", new[] { T(acs, "Assets.AdventureData+Adventuresubscene") });
        F(config, "m_SubSceneBackStack"); M(config, "get_SelectedHeroCardDbId", new Type[0]); M(config, "get_CurrentSubScene", new Type[0]);
        M(T(acs, "AdventureProgressMgr"), "OwnsWing", new[] { typeof(int) });
        M(T(acs, "AdventureProgressMgr"), "IsWingEventActive", new[] { typeof(int) });
        M(T(acs, "GuestHeroPickerTrayDisplay"), "GetSortedAdventureGuestHeroes", new Type[0]);
        M(T(acs, "GuestHeroPickerTrayDisplay"), "Get", new Type[0]);
        var mat = T(acs, "AdventureDungeonCrawlPlayMat");
        U(mat, "ShowHeroPowers"); U(mat, "ShowTreasureSatchel");
        U(T(acs, "GameMgr"), "FindGameWithHero"); U(T(acs, "SceneMgr"), "SetNextMode");
        M(T(acs, "GameUtils"), "TranslateCardIdToDbId", new[] { typeof(string), typeof(bool) });
        M(T(acs, "GameUtils"), "TranslateDbIdToCardId", new[] { typeof(int), typeof(bool) });
        if (T(acs, "AdventureDungeonCrawlDisplay") != null) Console.WriteLine("ok   AdventureDungeonCrawlDisplay");
        var gameType = T(engine, "SabberStoneCore.Model.Game");
        if (gameType != null && gameType.GetConstructor(all, null, new[] { T(engine, "SabberStoneCore.Config.GameConfig"), typeof(bool) }, null) == null) Fail("Game(GameConfig,bool)");
        else Console.WriteLine("ok   SabberStoneCore.Model.Game(GameConfig,bool)");
        // 0.12: SoloStone's option matcher (Choose One Hero Powers), custom card names, passive Hero Power lifecycle.
        M(T(solo, "NativeMatch"), "ResolveTask", new[] { T(engine, "SabberStoneCore.Kettle.PowerAllOptions"), typeof(int), typeof(int), typeof(int), typeof(int) });
        M(T(acs, "EntityDef"), "GetName", new Type[0]);
        M(T(acs, "CardTextBuilder"), "GetDefaultCardName", new[] { T(acs, "EntityDef") });
        M(T(acs, "CardTextBuilder"), "GetCardRecordTextInHand", new[] { typeof(string) });
        M(T(engine, "SabberStoneCore.Model.Entities.Hero"), "set_HeroPower", new[] { T(engine, "SabberStoneCore.Model.Entities.HeroPower") });
        // 0.13: Duels Temporary expiry (not a discard) and the native Hero Power record copy.
        M(T(engine, "SabberStoneCore.Actions.TemporaryRules"), "CaptureControllerEnd", new[] { T(engine, "SabberStoneCore.Model.Entities.Controller") });
        M(T(engine, "SabberStoneCore.Model.TriggerManager"), "OnDiscardTrigger", null);
        M(T(engine, "SabberStoneCore.Model.HistoryRecorder"), "Discarded", new[] { T(engine, "SabberStoneCore.Model.Entities.IPlayable") });
        // 0.35: Reno Jackson - his Imbue choice (prefix on ImbueRules.Imbue) and The Gatling Wand's live @ (postfix on Generic.FinishSpellPlay)
        M(T(engine, "SabberStoneCore.Actions.ImbueRules"), "Imbue", new[] { T(engine, "SabberStoneCore.Model.Entities.Controller"), T(engine, "SabberStoneCore.Model.Entities.IEntity"), typeof(int) });
        M(T(engine, "SabberStoneCore.Actions.Generic"), "FinishSpellPlay", new[] { T(engine, "SabberStoneCore.Model.Entities.Controller"), gameType, T(engine, "SabberStoneCore.Model.Entities.Spell") });
        M(T(engine, "SabberStoneCore.Presentation.ImbueHistory"), "Pulse", null);
        // 0.35.1: Reno shown as Mozaki - the class -> hero lookup the play mat uses, and the records the safety net reads
        M(T(acs, "AdventureUtils"), "GetHeroCardIdFromClassForDungeonCrawl", new[] { T(acs, "Hearthstone.DungeonCrawl.IDungeonCrawlData"), T(acs, "TAG_CLASS") });
        M(T(acs, "AdventureUtils"), "GetHeroPowersForDungeonCrawlHero", new[] { T(acs, "Hearthstone.DungeonCrawl.IDungeonCrawlData"), typeof(int) });
        M(T(acs, "AdventureDungeonCrawlDisplay"), "InitializeFromGameSaveData", null);
        F(T(acs, "AdventureDungeonCrawlDisplay"), "m_saveHeroDataUsingHeroId");
        if (duels.GetManifestResourceStream("opponents/profiles-reno.json") == null) Fail("resource opponents/profiles-reno.json"); else Console.WriteLine("ok   resource opponents/profiles-reno.json");
        F(T(acs, "AdventureHeroPowerDbfRecord"), "m_cardId");
        M(T(acs, "AdventureDungeonCrawlPlayMat"), "ShowHeroPowers", null);
        // 0.13.1: the play mat's Hero Power list and the client's loadout check (custom power in an original's slot)
        M(T(acs, "AdventureUtils"), "GetHeroPowersForDungeonCrawlHero", null);
        M(T(acs, "AdventureUtils"), "IsHeroPowerValidForHeroAndAdventure", null);
        // 0.14: Stormcatcher (Overload setters), Ferocious Flurry (hero attack limit), Fluctuating Totem (engine transform,
        // one-turn Stealth), client Overload flags (Card.HasOverload/Overload setters)
        var ctl = T(engine, "SabberStoneCore.Model.Entities.Controller");
        M(ctl, "set_OverloadOwed", new[] { typeof(int) });
        M(ctl, "set_OverloadLocked", new[] { typeof(int) });
        var heroT = T(engine, "SabberStoneCore.Model.Entities.Hero");
        M(heroT, "get_AttackLimit", new Type[0]);
        M(heroT, "UpdateAttackReadinessAfterAttackLimitChange", new[] { typeof(int) });
        M(T(engine, "SabberStoneCore.Model.Card"), "set_HasOverload", new[] { typeof(bool) });
        M(T(engine, "SabberStoneCore.Model.Card"), "set_Overload", new[] { typeof(int) });
        M(T(engine, "SabberStoneCore.Actions.Generic"), "get_ChangeEntityBlock", new Type[0]);
        M(T(engine, "SabberStoneCore.Actions.Generic"), "get_CastSpell", new Type[0]);
        F(T(engine, "SabberStoneCore.Triggers.TriggerLibrary"), "OneTurnStealth");
        // 0.15: hero picker pages (layout list, buttons, refill, select)
        var absTray = T(acs, "AbsDeckPickerTrayDisplay"); var guestTray = T(acs, "GuestHeroPickerTrayDisplay");
        F(absTray, "m_heroPickerButtonBonesByHeroCount"); F(absTray, "m_heroButtons");
        M(absTray, "DeselectLastSelectedHero", new Type[0]);
        M(guestTray, "InitHeroPickerButtons", new Type[0]);
        M(guestTray, "SelectHero", new[] { T(acs, "HeroPickerButton"), typeof(bool) });
        M(guestTray, "GetSortedAdventureGuestHeroes", new Type[0]);
        // 0.16: Sai Shadestorm (Revive on the death step, Corpses, runes, timed Dormant, death facts, multi-race tags)
        M(T(engine, "SabberStoneCore.Model.Game"), "GraveYard", new Type[0]);
        var corpse = T(engine, "SabberStoneCore.Actions.CorpseRules");
        M(corpse, "Gain", new[] { ctl, typeof(int) }); M(corpse, "Available", new[] { ctl });
        M(corpse, "TrySpend", new[] { ctl, typeof(int), T(engine, "SabberStoneCore.Model.Entities.IEntity") });
        M(T(engine, "SabberStoneCore.Actions.RuneRules"), "FromCards", null);
        M(T(engine, "SabberStoneCore.Actions.DormantRules"), "Make", null);
        M(T(engine, "SabberStoneCore.Actions.DormantRules"), "TurnsRemaining", null);
        M(T(engine, "SabberStoneCore.Config.GameConfig"), "set_EnableCorpses", new[] { typeof(bool) });
        M(T(engine, "SabberStoneCore.Model.Card"), "get_AdditionalRaceTags", new Type[0]);
        M(T(engine, "SabberStoneCore.Model.MinionDiedFact"), "get_SourceId", new Type[0]);
        M(T(engine, "SabberStoneCore.Model.MinionDiedFact"), "get_SourceControllerId", new Type[0]);
        // 0.17: game-copy guard, Hero Power validation, failed-action recovery
        M(T(engine, "SabberStoneCore.Actions.TemporaryRules"), "OnHandExit", new[] { T(engine, "SabberStoneCore.Model.Entities.IPlayable") });
        M(T(engine, "SabberStoneCore.Tasks.PlayerTasks.HeroPowerTask"), "Process", new Type[0]);
        { var gt = T(engine, "SabberStoneCore.Model.Game");
          if (gt != null && gt.GetConstructor(all, null, new[] { gt, typeof(bool), typeof(bool), typeof(bool), typeof(long?) }, null) == null) Fail("Game(Game, bool, bool, bool, long?)");
          else Console.WriteLine("ok   SabberStoneCore.Model.Game::.ctor(copy)"); }
        var nm = T(solo, "NativeMatch");
        M(nm, "SendOption", new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(int) });
        M(nm, "DriveUntilHumanInput", new Type[0]);
        M(T(engine, "SabberStoneCore.Model.Entities.Controller"), "Options", new[] { typeof(bool) });   // 0.18: Duels Hero Power target filter
        { var card = T(engine, "SabberStoneCore.Model.Card"); if (card != null && card.GetProperty("SourceTargetingPredicate", all) == null) Fail("Card.SourceTargetingPredicate"); else Console.WriteLine("ok   Card.SourceTargetingPredicate"); }
        if (nm != null && nm.GetProperty("Game", all) == null) Fail("NativeMatch.Game"); else Console.WriteLine("ok   NativeMatch.Game");
        // the REAL plugin DLL installs its engine hooks against the installed engine (catches client types shadowing
        // engine types inside the plugin build, e.g. typeof(Entity) = the client's Entity)
        try
        {
            Assembly.LoadFrom(Path.Combine(game, @"BepInEx\core\0Harmony.dll"));
            var harmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony", true);
            var harmony = Activator.CreateInstance(harmonyType, new object[] { "patch-targets" });
            foreach (var hook in new[] { "DuelsStability", "DuelsUpgradeHooks", "DuelsTreasureHooks" })
            {
                var ht = duels.GetType("SoloStoneMods.Duels.Engine." + hook);
                bool ok = (bool)ht.GetMethod("Install").Invoke(null, new[] { harmony });
                var err = ht.GetField("InstallError");
                string why = err == null ? null : err.GetValue(null) as string;
                if (hook == "DuelsStability")
                {
                    var rec = ht.GetField("RecoveryInstalled"); bool recovery = rec != null && (bool)rec.GetValue(null);
                    if (!ok || !recovery) Fail("plugin DLL DuelsStability.Install: " + why + " / recovery " + ht.GetField("RecoveryError").GetValue(null));
                    else Console.WriteLine("ok   plugin DLL installs DuelsStability (copy guard, Hero Power validation, recovery)");
                }
                else if (!ok) Fail("plugin DLL " + hook + ".Install: " + why);   // 0.18: fixed (was the client-Entity shadowing)
                else if (hook == "DuelsTreasureHooks" && ht.GetField("Install026Error") != null && ht.GetField("Install026Error").GetValue(null) != null)
                    Fail("plugin DLL DuelsTreasureHooks optional hooks: " + ht.GetField("Install026Error").GetValue(null));   // 0.26-0.28 mechanic hooks
                else Console.WriteLine("ok   plugin DLL installs " + hook);
            }
        }
        catch (Exception e) { Fail("installing plugin hooks: " + e.GetBaseException().Message); }
        // 0.27.2 school Spell Damage text (DuelsSchoolSpellPower): NativeMatch.AppendSpellPowerSummary(packet, controller)
        var summary = nativeMatch == null ? null : nativeMatch.GetMethods(all).FirstOrDefault(x => x.Name == "AppendSpellPowerSummary" && x.GetParameters().Length == 2);
        if (summary == null) Fail("NativeMatch::AppendSpellPowerSummary(packet, controller)");
        else
        {
            var packetType = summary.GetParameters()[0].ParameterType;
            var listMember = (MemberInfo)packetType.GetField("List", all) ?? packetType.GetProperty("List", all);
            var listType = listMember is FieldInfo ? ((FieldInfo)listMember).FieldType : listMember is PropertyInfo ? ((PropertyInfo)listMember).PropertyType : null;
            var dataType = listType == null || !listType.IsGenericType ? null : listType.GetGenericArguments()[0];
            var tc = dataType == null ? null : dataType.GetProperty("TagChange");
            if (tc == null || tc.PropertyType.GetProperty("Entity") == null || tc.PropertyType.GetProperty("Tag") == null || tc.PropertyType.GetProperty("Value") == null)
                Fail("NativePowerHistory.List<PowerHistoryData>.TagChange{Entity,Tag,Value}");
            else Console.WriteLine("ok   NativeMatch::AppendSpellPowerSummary + PowerHistoryData.TagChange");
        }
        // 0.29 reroll button (DuelsTreasureReroll) and SoloStone progression (DuelsProgression / SoloStoneProfileSink)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var pmat = T(acs, "AdventureDungeonCrawlPlayMat"); var opt = T(acs, "AdventureDungeonCrawlRewardOption");
            foreach (var f in new[] { "m_rewardOptions", "m_optionsPane", "m_headerText", "m_selectedOptionClickBlocker" })
                if (pmat == null || pmat.GetField(f, any) == null) Fail("AdventureDungeonCrawlPlayMat." + f); else Console.WriteLine("ok   AdventureDungeonCrawlPlayMat." + f);
            if (opt == null || opt.GetField("m_chooseButton", any) == null || opt.GetField("m_chooseButton", any).FieldType.Name != "UIBButton") Fail("AdventureDungeonCrawlRewardOption.m_chooseButton (UIBButton)");
            else Console.WriteLine("ok   AdventureDungeonCrawlRewardOption.m_chooseButton");
            foreach (var f in new[] { "m_bigCardBone", "m_bigCardActor" })
                if (opt == null || opt.GetField(f, any) == null) Fail("AdventureDungeonCrawlRewardOption." + f); else Console.WriteLine("ok   AdventureDungeonCrawlRewardOption." + f);
            M(pmat, "GetPlayMatState", new Type[0]);
            M(pmat, "GetPlayMatOptionType", new Type[0]);
            M(pmat, "ShowTreasureOptions", new[] { typeof(List<long>) });
            M(opt, "PlayOutro", new[] { typeof(bool) });
            M(opt, "DisableInteraction", new Type[0]);
            M(opt, "IsInitialized", new Type[0]);
            M(T(acs, "UIBButton"), "SetText", new[] { typeof(string) });
            M(T(acs, "UIBButton"), "Flip", new[] { typeof(bool), typeof(bool) });
            M(T(acs, "UIBButton"), "set_EnableCollider", new[] { typeof(bool) });
            M(T(acs, "CameraUtils"), "FindFirstByLayer", new[] { typeof(int) });
            var lprofile = T(solo, "LocalProfile"); var pdata = T(solo, "LocalProfileData");
            if (lprofile == null || !lprofile.GetMethods(any).Any(m => m.Name == "Settle" && m.GetParameters().Length > 3 && m.GetParameters()[0].ParameterType == typeof(string))) Fail("LocalProfile.Settle(string, ...)");
            else Console.WriteLine("ok   LocalProfile.Settle (DuelsProgression prefix/postfix)");
            if (lprofile != null && pdata != null)
            {
                foreach (var m in new[] { "Snapshot", "Commit", "Backup", "AddPacks", "AddPremium", "ProgressionGrantedCount", "AcknowledgeRewardPresentation" })
                    if (!lprofile.GetMethods(any).Any(x => x.Name == m)) Fail("LocalProfile." + m); else Console.WriteLine("ok   LocalProfile." + m);
                foreach (var f in new[] { "GoldBalance", "DustBalance", "UnopenedPacks", "MasteryGrants", "PremiumCollection", "Matches", "Pending", "PendingRewardPresentationId", "CustomDecks" })
                    if (pdata.GetField(f, any) == null) Fail("LocalProfileData." + f); else Console.WriteLine("ok   LocalProfileData." + f);
                if (lprofile.GetField("data", any) == null) Fail("LocalProfile.data"); else Console.WriteLine("ok   LocalProfile.data");
            }
            foreach (var pair in new[] { new[] { "LocalCardMastery", "Tiers" }, new[] { "LocalCardMastery", "PointCounts" }, new[] { "LocalCardMastery", "WinCounts" },
                new[] { "LocalCrafting", "PremiumQuality" }, new[] { "LocalCrafting", "Playset" }, new[] { "LocalCrafting", "ReconcileUpgradeDeck" }, new[] { "GrindTiers", "Find" }, new[] { "LocalDecks", "Get" } })
            {
                var t = T(solo, pair[0]);
                if (t == null || !t.GetMethods(any).Any(m => m.Name == pair[1])) Fail(pair[0] + "." + pair[1]); else Console.WriteLine("ok   " + pair[0] + "." + pair[1]);
            }
            // 0.29.1 victory softlock fix (DuelsProgression.BeforeObserve / SoloStoneLadder) and the loot reroll
            var ladder = T(solo, "LocalLadder");
            if (ladder == null || !ladder.GetMethods(any).Any(m => m.Name == "Observe" && m.GetParameters().Length >= 1 && m.GetParameters()[0].Name == "match")) Fail("LocalLadder.Observe(match, ...)");
            else Console.WriteLine("ok   LocalLadder.Observe(match)");
            foreach (var f in new[] { "active", "profile", "screen" })
                if (ladder == null || ladder.GetField(f, any) == null) Fail("LocalLadder." + f); else Console.WriteLine("ok   LocalLadder." + f);
            var nmatch = nm;
            if (nmatch == null || nmatch.GetProperty("Game", any) == null) Fail("NativeMatch.Game"); else Console.WriteLine("ok   NativeMatch.Game");
            var lmr = T(solo, "LocalMatchRecord");
            if (lmr == null || lmr.GetField("DebugScenario", any) == null) Fail("LocalMatchRecord.DebugScenario"); else Console.WriteLine("ok   LocalMatchRecord.DebugScenario");
            M(pmat, "ShowLootOptions", new[] { typeof(List<long>), typeof(List<long>), typeof(List<long>) });
            // 0.29.3 mulligan guard, hand sync and in-place loot reroll
            var mull = T(acs, "MulliganManager");
            M(mull, "GetStartingLists", new Type[0]);
            foreach (var f in new[] { "m_startingCards", "friendlySideHandZone", "friendlyPlayerGoesFirst" })
                if (mull == null || mull.GetField(f, any) == null) Fail("MulliganManager." + f); else Console.WriteLine("ok   MulliganManager." + f);
            M(opt, "SetRewardData", new[] { opt.GetNestedType("OptionData") });
            M(T(acs, "Zone"), "RemoveCard", new[] { T(acs, "Card") });
            M(T(acs, "Zone"), "AddCard", new[] { T(acs, "Card") });
            M(T(acs, "Card"), "IsTransitioningZones", new Type[0]);
            M(T(acs, "GameState"), "GetEntity", new[] { typeof(int) });
            var fair = T(solo, "FairPackRules");
            if (fair == null || fair.GetProperty("NewestSet", any) == null) Fail("FairPackRules.NewestSet"); else Console.WriteLine("ok   FairPackRules.NewestSet");
        }
        // 0.28 custom active costs on the client's EntityDef (DuelsPassiveArt.ApplyCosts)
        M(T(acs, "DefLoader"), "HasLoadedEntityDefs", new Type[0]);
        M(T(acs, "DefLoader"), "GetEntityDef", new[] { typeof(string) });
        var gameTag = T(acs, "GAME_TAG");
        if (gameTag != null) M(T(acs, "EntityBase"), "SetTag", new[] { gameTag, typeof(int) });
        using (var act = duels.GetManifestResourceStream("custom-active-treasures.json"))
            if (act == null) Fail("resource custom-active-treasures.json"); else Console.WriteLine("ok   resource custom-active-treasures.json");
        // 0.27 custom passive artwork (DuelsPassiveArt): the portrait hooks and the embedded art table
        var actor = T(acs, "Actor"); var cardDef = T(acs, "CardDef"); var defLoader = T(acs, "DefLoader"); var historyCard = T(acs, "HistoryCard");
        M(actor, "UpdatePortraitTexture", new Type[0]);
        M(actor, "SetPortraitTexture", null); M(actor, "GetEntity", new Type[0]); M(actor, "GetEntityDef", new Type[0]);
        M(defLoader, "GetCardDef", null);
        if (cardDef != null && !cardDef.GetMethods(all).Any(x => x.Name == "GetPortraitTexture" && x.GetParameters().Length == 3)) Fail("CardDef::GetPortraitTexture(premium, bool, bool)");
        else Console.WriteLine("ok   CardDef::GetPortraitTexture(premium, bool, bool)");
        var loadTile = historyCard == null ? null : historyCard.GetMethods(all).FirstOrDefault(x => x.Name == "LoadTile" && x.GetParameters().Length == 1);
        if (loadTile == null) Fail("HistoryCard::LoadTile(info)");
        else { var info = loadTile.GetParameters()[0].ParameterType; F(info, "m_entity"); F(info, "m_portraitTexture"); }
        using (var art = duels.GetManifestResourceStream("custom-treasure-art.tsv"))
        {
            if (art == null) Fail("resource custom-treasure-art.tsv");
            else
            {
                var rows = new StreamReader(art).ReadToEnd().Replace("\r", "").Split('\n').Skip(1).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
                var hosts = rows.Select(r => r[2]).Distinct().Count(); var donors = rows.Select(r => r[3]).Distinct().Count();
                if (rows.Count == 0 || hosts != rows.Count || donors != rows.Count) Fail("custom-treasure-art.tsv: " + rows.Count + " rows, " + hosts + " hosts, " + donors + " donors (must be one unique donor per host)");
                else Console.WriteLine("ok   resource custom-treasure-art.tsv: " + rows.Count + " passives, each with its own donor");
            }
        }
        // 0.30: Rewind snapshot bridge (DuelsSnapshotContinuations), Signature Treasure entity tags (EntityData), client mulligan
        var registryT = T(engine, "SabberStoneCore.Model.Snapshots.ContinuationRegistry");
        var codecT = T(engine, "SabberStoneCore.Model.Snapshots.SnapshotCodec");
        M(registryT, "Key", new[] { typeof(Delegate) });
        M(registryT, "Resolve", new[] { typeof(string), typeof(object) });
        M(registryT, "IsDefinition", new[] { typeof(Delegate) });
        M(codecT, "Write", new[] { typeof(object), typeof(int) });
        M(codecT, "Save", new[] { gameType });
        T(engine, "SabberStoneCore.Model.Entities.EntityData");
        M(T(engine, "SabberStoneCore.Model.Rewind.RewindRules"), "TryBegin", new[] { gameType, T(engine, "SabberStoneCore.Tasks.PlayerTasks.PlayerTask"), typeof(bool).MakeByRefType() });
        foreach (var res in new[] { "duels-catalog.json", "duels-content-status.tsv", "duels-denylist.tsv" })
            if (duels.GetManifestResourceStream(res) == null) Fail("resource " + res); else Console.WriteLine("ok   resource " + res);
        var plugin = duels.GetType("SoloStoneMods.Duels.Plugin.DuelsPlugin");
        if (plugin == null) Fail("plugin type"); else Console.WriteLine("ok   plugin type " + plugin.FullName);
        Console.WriteLine(failures == 0 ? "PATCH TARGETS OK" : "PATCH TARGETS MISSING: " + failures);
        return failures == 0 ? 0 : 1;
    }

    static void Fail(string what) { failures++; Console.WriteLine("MISSING " + what); }
}
