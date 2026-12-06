using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

internal static class NativeBigCardLoadRecovery
{
    private static readonly NativeBigCardLoad load = new NativeBigCardLoad();
    private static FieldInfo pendingEntry, finishedCallback, showing;
    private static ManualLogSource log;
    private static MethodInfo loaded;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            var waiting = AccessTools.Method(typeof(HistoryManager), "WaitForCardLoadedAndCreateBigCard");
            loaded = AccessTools.Method(typeof(HistoryManager), "BigCardLoadedCallback");
            if (waiting?.ReturnType != typeof(IEnumerator) || waiting.GetParameters().Length != 1
                || loaded == null || loaded.ReturnType != typeof(void)) return;
            var parameters = loaded.GetParameters();
            if (parameters.Length != 3 || parameters[1].ParameterType != typeof(GameObject) || parameters[2].ParameterType != typeof(object)) return;
            var entry = waiting.GetParameters()[0].ParameterType;
            pendingEntry = AccessTools.Field(typeof(HistoryManager), "m_pendingBigCardEntry");
            finishedCallback = AccessTools.Field(entry, "m_finishedCallback");
            showing = AccessTools.Field(typeof(HistoryManager), "m_showingBigCard");
            if (pendingEntry?.FieldType != entry || finishedCallback?.FieldType != typeof(HistoryManager.BigCardFinishedCallback)
                || showing?.FieldType != typeof(bool) || showing.IsInitOnly) return;
            var request = typeof(AssetLoader).GetMethods().Single(method =>
            {
                var args = method.GetParameters();
                return method.Name == "InstantiatePrefab" && !method.IsStatic && method.ReturnType == typeof(bool)
                    && args.Length == 4 && args[0].ParameterType == parameters[0].ParameterType
                    && typeof(Delegate).IsAssignableFrom(args[1].ParameterType) && args[2].ParameterType == typeof(object)
                    && args[3].ParameterType.Name == "AssetLoadingOptions";
            });
            harmony.Patch(request, postfix: new HarmonyMethod(typeof(NativeBigCardLoadRecovery), nameof(OnRequested)));
            harmony.Patch(loaded, postfix: new HarmonyMethod(typeof(NativeBigCardLoadRecovery), nameof(OnLoaded)));
            harmony.Patch(waiting, prefix: new HarmonyMethod(typeof(NativeBigCardLoadRecovery), nameof(OnWaiting)));
        }
        catch (Exception error) { log?.LogWarning("LOCAL_BIG_CARD_LOAD_HOOK_FAILED " + error.Message); }
    }

    private static void OnWaiting(HistoryManager __instance, object __0)
    {
        if (!ClientBridge.OwnsLiveMatch) return;
        try
        {
            // Every prefab request goes through this coroutine, including nonblocking fast previews.
            if (ReferenceEquals(HistoryManager.Get(), __instance)) load.Start(__instance, __0, ClientBridge.DiagnosticMatchId);
        }
        catch (Exception error) { log?.LogWarning("LOCAL_BIG_CARD_LOAD_TRACK_FAILED " + error.Message); }
    }

    // A rejected request never invokes its callback. Its delegate and user data identify the exact load.
    private static void OnRequested(bool __result, Delegate __1, object __2)
    {
        if (!__result && __1?.Method == loaded && __1.Target is HistoryManager history)
            OnLoaded(history, null, __2);
    }

    private static void OnLoaded(HistoryManager __instance, GameObject __1, object __2)
    {
        if (!ClientBridge.OwnsLiveMatch) return;
        try
        {
            if (!ReferenceEquals(HistoryManager.Get(), __instance) || !load.TryClaim(__instance, __2, ClientBridge.DiagnosticMatchId)) return;
            var processor = GameState.Get()?.GetPowerProcessor();
            if (processor == null || !CompleteFailedLoad(__instance, __2, processor)) return;
            if (__1 != null) UnityEngine.Object.Destroy(__1);
            log?.LogWarning("LOCAL_BIG_CARD_LOAD_RECOVERED " + ClientBridge.DiagnosticMatchId);
        }
        catch (Exception error) { log?.LogWarning("LOCAL_BIG_CARD_LOAD_RECOVERY_FAILED " + error.Message); }
    }

    private static bool CompleteFailedLoad(HistoryManager history, object entry, PowerProcessor processor)
    {
        if (!history.IsShowingBigCard() || history.GetCurrentBigCard() != null || pendingEntry.GetValue(history) != null) return false;
        var finished = finishedCallback.GetValue(entry) as HistoryManager.BigCardFinishedCallback;
        if (finished == null) return false;
        if (processor.IsHistoryBlocking())
        {
            if (!ReferenceEquals(finished.Target, processor) || finished.Method.Name != "OnBigCardFinished") return false;
            finished();
        }
        else if (finished.Method.DeclaringType?.DeclaringType != typeof(HistoryManager)
            || !finished.Method.Name.StartsWith("<CreateFastBigCardFromMetaData>b__", StringComparison.Ordinal)) return false;
        // The fast metadata preview uses a no-op finish callback, but its showing flag still owns the queue.
        if (!NativeBigCardWatchdog.HasCounterDisplay(history)) showing.SetValue(history, false);
        return true;
    }
}
