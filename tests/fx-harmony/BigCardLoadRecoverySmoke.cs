using System;
using System.Collections;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

internal static class BigCardLoadRecoverySmoke
{
    internal static void Run()
    {
        void Check(bool value, string name) { if (!value) throw new Exception(name); }
        (PowerProcessor Processor, HistoryManager History) New()
        {
            var processor = new PowerProcessor();
            GameState.Instance = new GameState(processor);
            return (processor, HistoryManager.Instance = new HistoryManager());
        }

        var harmony = new Harmony("test.local-big-card-failed-load");
        var log = new ManualLogSource();
        NativeBigCardLoadRecovery.Initialize(harmony, log);
        ClientBridge.OwnsLiveMatch = true;
        ClientBridge.DiagnosticMatchId = "local";
        try
        {
            var (processor, history) = New();
            var blocking = history.BlockingPreview(processor);
            history.Callback(blocking, null);
            history.Callback(blocking, null);
            Check(!history.IsShowingBigCard() && !processor.HistoryBlocking && processor.HistoryFinishes == 1,
                "failed blocking preview runs its own native finish once");

            (processor, history) = New();
            var queued = new PowerTaskList();
            processor.Queue.Enqueue(queued);
            blocking = history.BlockingPreview(processor);
            var loader = new AssetLoader();
            void Tick()
            {
                if (!history.IsShowingBigCard() && !processor.IsHistoryBlocking() && processor.Queue.Count > 0)
                    processor.Queue.Dequeue().Applications++;
            }
            Tick();
            Check(queued.Applications == 0, "queued history waits behind the outstanding request");
            var newerBlocking = history.BlockingPreview(processor);
            history.Request(loader, blocking);
            loader.InstantiatePrefab(null, (asset, prefab, entry) => { }, newerBlocking, default);
            loader.Accept = true;
            history.Request(loader, newerBlocking);
            Tick();
            Check(processor.HistoryFinishes == 0 && queued.Applications == 0,
                "stale or unrelated rejection and accepted asynchronous load keep ownership");
            loader.Accept = false;
            history.Request(loader, newerBlocking);
            Tick();
            history.Callback(newerBlocking, null);
            Tick();
            Check(processor.HistoryFinishes == 1 && queued.Applications == 1 && processor.Queue.Count == 0,
                "rejection without callback lets the next history item run exactly once");

            (processor, history) = New();
            var failedPrefab = new GameObject();
            history.Callback(history.CreateFastBigCardFromMetaData(), failedPrefab);
            Check(!history.IsShowingBigCard() && !processor.HistoryBlocking && processor.HistoryFinishes == 0 && failedPrefab.Destroyed,
                "failed fast preview releases its showing gate without a processor finish");

            (processor, history) = New();
            var installed = new GameObject { InstallsCard = true };
            history.Callback(history.BlockingPreview(processor), installed);
            Check(history.GetCurrentBigCard() != null && history.IsShowingBigCard() && processor.HistoryBlocking && !installed.Destroyed,
                "successful callback keeps presentation ownership");

            (processor, history) = New();
            blocking = history.BlockingPreview(processor);
            history.Callback(blocking, null, stillPending: true);
            Check(history.IsShowingBigCard() && processor.HistoryBlocking && processor.HistoryFinishes == 0,
                "a pending entry keeps presentation ownership");

            (processor, history) = New();
            blocking = history.BlockingPreview(processor);
            var newer = history.CreateFastBigCardFromMetaData();
            history.Callback(blocking, null);
            history.Callback(newer, null);
            Check(history.IsShowingBigCard() && processor.HistoryBlocking && processor.HistoryFinishes == 0,
                "stale load and fast load cannot release a blocking owner");

            (processor, history) = New();
            history.CounterActive = true;
            history.Callback(history.BlockingPreview(processor), null);
            Check(history.IsShowingBigCard() && !processor.HistoryBlocking && processor.HistoryFinishes == 1,
                "failed load completes its processor callback and preserves the overlapping counter preview");

            ClientBridge.OwnsLiveMatch = false;
            (processor, history) = New();
            history.Callback(history.BlockingPreview(processor), null);
            Check(history.IsShowingBigCard() && processor.HistoryBlocking, "unowned history is untouched");
            Check(log.Messages.Count(line => line.StartsWith("LOCAL_BIG_CARD_LOAD_RECOVERED", StringComparison.Ordinal)) == 4,
                "only owned failed callbacks reported recovery");
        }
        finally
        {
            harmony.UnpatchSelf();
            ClientBridge.OwnsLiveMatch = false;
            ClientBridge.DiagnosticMatchId = null;
            GameState.Instance = null;
            HistoryManager.Instance = null;
        }
        Console.WriteLine("PASS production history preview hooks recover blocking and fast callback failures and preserve other owners");
    }
}

// Models asset completion separately from admission so Harmony runs the production hooks across both boundaries.
internal sealed class HistoryManager
{
    internal delegate void BigCardFinishedCallback();
    internal sealed class Entry { internal BigCardFinishedCallback m_finishedCallback; }
    internal static HistoryManager Instance;
    private Entry m_pendingBigCardEntry;
    private bool m_showingBigCard;
    private object current;
    internal bool CounterActive;

    public static HistoryManager Get() => Instance;
    public bool IsShowingBigCard() => m_showingBigCard;
    public object GetCurrentBigCard() => current;

    internal Entry BlockingPreview(PowerProcessor processor)
    {
        processor.HistoryBlocking = true;
        return Admit(processor.OnBigCardFinished);
    }

    internal Entry CreateFastBigCardFromMetaData() => Admit(() => { });

    private Entry Admit(BigCardFinishedCallback finished)
    {
        m_showingBigCard = true;
        var entry = new Entry { m_finishedCallback = finished };
        WaitForCardLoadedAndCreateBigCard(entry);
        return entry;
    }

    internal void Request(AssetLoader loader, Entry entry)
    {
        m_pendingBigCardEntry = null;
        loader.InstantiatePrefab(null, BigCardLoadedCallback, entry, default);
    }

    internal void Callback(Entry entry, GameObject prefab, bool stillPending = false)
    {
        if (!stillPending) m_pendingBigCardEntry = null;
        BigCardLoadedCallback(null, prefab, entry);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private IEnumerator WaitForCardLoadedAndCreateBigCard(Entry entry)
    {
        m_pendingBigCardEntry = entry;
        return null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void BigCardLoadedCallback(object asset, GameObject prefab, object entry)
    {
        if (prefab?.InstallsCard == true) current = new object();
    }
}

internal static class NativeBigCardWatchdog
{
    internal static bool HasCounterDisplay(object history) => ((HistoryManager)history).CounterActive;
}

namespace UnityEngine
{
    internal class Object
    {
        internal bool Destroyed;
        public static void Destroy(Object value) => value.Destroyed = true;
    }

    internal sealed class GameObject : Object { internal bool InstallsCard; }
}

internal enum AssetLoadingOptions { Default }
internal sealed class AssetLoader
{
    internal delegate void PrefabCallback(object asset, GameObject prefab, object entry);
    internal bool Accept;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool InstantiatePrefab(object asset, PrefabCallback callback, object entry, AssetLoadingOptions options) => Accept;
}
