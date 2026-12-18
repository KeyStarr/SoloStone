using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Globalization;
using System.Linq;
using Hearthstone.DataModels;
using Hearthstone.UI;
using SoloStoneMods.Duels.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>Supplies the offline controller for the client's Duels scene and its lobby widget.</summary>
    internal sealed class BlackEmpireLobby : IDisposable
    {
        internal enum Action { Start, Continue, Results, Unavailable }
        internal const SceneMgr.Mode Mode = SceneMgr.Mode.PVP_DUNGEON_RUN;
        internal const string SceneName = "PvPDungeonRun";
        internal const string Prefab = SoloStoneMods.Duels.LocalClientBindings.BlackEmpireLobby_Prefab;

        private readonly DuelsPlugin plugin;
        private BlackEmpireLobbyScene scene;
        private bool requested;
        private string loadError;

        internal BlackEmpireLobby(DuelsPlugin owner)
        {
            plugin = owner;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        internal bool Requested { get { return requested; } }
        internal bool IsOpen { get { return scene != null && scene.CanInteract; } }

        internal bool Open()
        {
            var scenes = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
            if (scenes == null) return false;
            if (requested && scenes.IsModeRequested(Mode)) return true;
            if (scenes.GetMode() == Mode) return scene != null;
            if (scenes.IsTransitionNowOrPending() || plugin.Match.Busy) return false;
            if (!Application.CanStreamedLevelBeLoaded(SceneName))
            {
                DuelsPlugin.Warn("Duels entry: scene " + SceneName + " is unavailable");
                return false;
            }
            requested = true;
            scenes.SetNextMode(Mode);
            return true;
        }

        private void OnSceneLoaded(Scene loaded, LoadSceneMode mode)
        {
            if (loaded.name != SceneName || !requested || !SceneMgr.IsInitialized()) return;
            var scenes = SceneMgr.Get();
            if (scenes.GetMode() != Mode) return;
            requested = false;

            var root = loaded.GetRootGameObjects().FirstOrDefault(item => item.name == "PvPDungeonRunScene");
            if (root == null)
            {
                root = new GameObject("SoloStone Duels Scene");
                SceneManager.MoveGameObjectToScene(root, loaded);
            }
            scene = root.AddComponent<BlackEmpireLobbyScene>();
            scenes.SetScene(scene);
            scene.Initialize(this, plugin.Runs);
        }

        internal void Tick()
        {
            if (loadError == null || !SceneMgr.IsInitialized()) return;
            var scenes = SceneMgr.Get();
            if (scenes.GetMode() != SceneMgr.Mode.HUB || scenes.IsTransitionNowOrPending()) return;
            var box = Box.Get();
            if (box == null || !box.IsInStateWithButtons()) return;
            string error = loadError;
            loadError = null;
            DuelsPlugin.Notify("Duels", error);
        }

        internal void ReportLoadError(string error)
        {
            DuelsPlugin.Warn("Duels entry: " + error);
            loadError = error;
        }

        internal void ReturnToHub()
        {
            if (SceneMgr.Get().GetMode() == Mode) SceneMgr.Get().SetNextMode(SceneMgr.Mode.HUB);
        }

        internal bool EnterRun()
        {
            if (plugin.Match.Busy) return false;
            var runs = plugin.Runs;
            Action next = ActionFor(runs.Current);
            if (next == Action.Unavailable) return false;
            if (next == Action.Start && runs.PlayableHeroes().Count == 0)
            {
                DuelsPlugin.Notify("Duels", "No heroes are available for a new run.");
                return false;
            }

            if (plugin.Native != null && (next == Action.Results
                ? plugin.Native.Enter("Duels entry results") : plugin.Native.OpenFromMenu()))
                return true;

            // The entry screen is native even when the user selects the plugin's run screens.
            if (runs.Current == null) runs.NewRun(DateTime.UtcNow.Ticks ^ UnityEngine.Random.Range(1, int.MaxValue));
            plugin.Screen.ReopenAfterAbort();
            ReturnToHub();
            return true;
        }

        internal static Action ActionFor(DuelsRunState run)
        {
            if (run == null) return Action.Start;
            if (run.IsOver) return Action.Results;
            switch (run.Phase)
            {
                case RunPhase.HeroSelect:
                case RunPhase.PowerSelect:
                case RunPhase.TreasureSelect:
                case RunPhase.DeckBuild:
                case RunPhase.Ready:
                case RunPhase.Reward:
                    return Action.Continue;
                default:
                    return Action.Unavailable;
            }
        }

        internal static PVPDRLobbyDataModel CreateModel(DuelsRunState run, int bestWins)
        {
            return new PVPDRLobbyDataModel
            {
                HasSession = run != null,
                IsSessionActive = ActionFor(run) == Action.Continue,
                IsFreeUnlocked = true,
                Wins = run == null ? 0 : run.Wins,
                Losses = run == null ? 0 : run.Losses,
                HighWatermark = Math.Max(bestWins, run == null ? 0 : run.Wins),
                TimeRemainingString = ""
            };
        }

        public void Dispose()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            requested = false;
            if (scene != null) scene.Release();
        }
    }

    // level18 contains the original scene root. The serialized scene controller was stripped from this client.
    internal sealed class BlackEmpireLobbyScene : PegasusScene
    {
        private const float LoadTimeout = 25f;
        private BlackEmpireLobby owner;
        private DuelsRunState run;
        private PVPDRLobbyDataModel model;
        private WidgetInstance widget;
        private PlayButton play;
        private Clickable back;
        private BlackEmpireArtwork artwork;
        private float loadDeadline;
        private bool ready, failed, sceneNotified, leaving, playQueued, backQueued;

        internal bool CanInteract
        {
            get
            {
                var scenes = SceneMgr.Get();
                return ready && !leaving && scenes != null && scenes.GetMode() == BlackEmpireLobby.Mode
                    && !scenes.IsTransitionNowOrPending();
            }
        }

        internal void Initialize(BlackEmpireLobby controller, RunManager runs)
        {
            owner = controller;
            try
            {
                loadDeadline = Time.realtimeSinceStartup + LoadTimeout;
                run = runs.Current;
                int best = runs.Store.History().Select(item => item.Wins).DefaultIfEmpty(0).Max();
                model = BlackEmpireLobby.CreateModel(run, best);
                widget = WidgetInstance.Create(BlackEmpireLobby.Prefab, true, WidgetInstance.LoadingPolicy.LoadOnActivation);
                widget.transform.SetParent(transform, false);
                // Stage the native widget outside the camera until its children, text and artwork are ready.
                widget.transform.localPosition = new Vector3(-500, 0, 0);
                widget.BindDataModel(model, true);
                widget.WidgetLoadFailed += OnWidgetLoadFailed;
                widget.gameObject.SetActive(true);
                widget.Show();
            }
            catch (Exception error)
            {
                Fail(error.GetBaseException().Message);
            }
        }

        private void Update()
        {
            if (owner == null || leaving) return;
            try
            {
                if (failed)
                {
                    if (!SceneMgr.Get().IsTransitionNowOrPending()) owner.ReturnToHub();
                    return;
                }
                if (!ready)
                {
                    if (!PrepareWidget() && Time.realtimeSinceStartup >= loadDeadline)
                        Fail("The original Duels menu did not finish loading.");
                    return;
                }
                if (!CanInteract) return;
                if (backQueued)
                {
                    leaving = true;
                    owner.ReturnToHub();
                }
                else if (playQueued)
                {
                    playQueued = false;
                    leaving = owner.EnterRun();
                }
            }
            catch (Exception error)
            {
                Fail(error.GetBaseException().Message);
            }
        }

        private bool PrepareWidget()
        {
            if (widget == null || !widget.IsReady || widget.Widget == null) return false;
            Transform root = widget.Widget.transform;
            var playWidget = root.Find("Button_Play");
            var backWidget = root.Find("Button_Back");
            var stats = root.Find("StatsRoot");
            play = playWidget == null ? null : playWidget.GetComponentInChildren<PlayButton>(true);
            back = backWidget == null ? null : backWidget.GetComponentInChildren<Clickable>(true);
            if (play == null || back == null || stats == null) return false;
            var notes = Find(stats, "PVPDRStickyNoteContainer");
            if (notes == null) return false;
            var noteInstances = notes.GetComponentsInChildren<WidgetInstance>(true)
                .Where(instance => instance.name == "PVPDRStickyNotes").ToArray();
            if (noteInstances.Length < 3 || noteInstances.Any(instance => !instance.IsReady)) return false;
            SetText(Find(root, "HeaderLabel"), DuelsScreen.Glue("GLUE_PVPDR", "Duels"));
            SetText(Find(root, "Expansion_Subtitle"), "Reign of the Black Empire");
            var timeLeft = Find(root, "Time_Left");
            if (timeLeft != null) timeLeft.gameObject.SetActive(false);
            UpdateNotes(notes);

            var next = BlackEmpireLobby.ActionFor(run);
            play.SetText(next == BlackEmpireLobby.Action.Continue ? DuelsScreen.Glue("GLOBAL_RESUME_GAME", "Resume")
                : next == BlackEmpireLobby.Action.Results ? "Results" : DuelsScreen.Glue("GLOBAL_PLAY", "Play"));
            if (next == BlackEmpireLobby.Action.Unavailable) play.Disable(true);
            else play.Enable();
            play.AddEventListener(UIEventType.RELEASE, OnPlay);
            back.AddEventListener(UIEventType.RELEASE, OnBack);
            Navigation.PushUnique(QueueBack);

            artwork = new BlackEmpireArtwork();
            if (artwork.Create(root))
            {
                var legacy = Find(root, "PVPDRKeyart_Manager");
                if (legacy != null) legacy.gameObject.SetActive(false);
            }

            widget.transform.localPosition = Vector3.zero;
            ready = true;
            CompleteSceneLoad();
            DuelsPlugin.Log("native Duels entry: " + next + ", wins " + model.Wins + ", losses " + model.Losses);
            return true;
        }

        private void UpdateNotes(Transform notes)
        {
            foreach (var note in notes.GetComponentsInChildren<UberText>(true))
            {
                switch (note.name)
                {
                    case "NormalLabel":
                        note.Text = DuelsScreen.Glue("GLUE_PVPDR_ENTRY_POPUP_LABEL_NORMAL", "Casual Duels");
                        break;
                    case "NormalRating":
                        note.Text = run == null ? "—" : model.Wins + " – " + model.Losses;
                        break;
                    case "BestRunWins":
                        note.Text = model.HighWatermark.ToString(CultureInfo.InvariantCulture);
                        break;
                }
            }
            var heroic = notes.GetComponentsInChildren<UberText>(true)
                .FirstOrDefault(text => text.name == "HeroicLabel" && text.gameObject.activeInHierarchy);
            if (heroic != null)
            {
                // Each parchment is a separate instance. Keep the Casual record and best run.
                var portrait = heroic.GetComponentInParent<WidgetTemplate>();
                if (portrait != null) portrait.gameObject.SetActive(false);
            }
        }

        internal static Transform Find(Transform root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(child => child.name == name);
        }

        private static void SetText(Transform node, string value)
        {
            var label = node == null ? null : node.GetComponent<UberText>();
            if (label != null) label.Text = value;
        }

        private void OnPlay(UIEvent e)
        {
            if (CanInteract && !backQueued) playQueued = true;
        }

        private void OnBack(UIEvent e) { QueueBack(); }

        private bool QueueBack()
        {
            if (!CanInteract) return false;
            backQueued = true;
            return true;
        }

        private void OnWidgetLoadFailed()
        {
            Fail("The original Duels lobby prefab could not be loaded.");
        }

        private void CompleteSceneLoad()
        {
            if (sceneNotified) return;
            sceneNotified = true;
            SceneMgr.Get().NotifySceneLoaded();
        }

        private void Fail(string error)
        {
            if (failed || leaving) return;
            failed = true;
            owner.ReportLoadError(error);
            Release();
            CompleteSceneLoad();
        }

        internal void Release()
        {
            ready = false;
            Navigation.RemoveHandler(QueueBack);
            if (play != null) play.RemoveEventListener(UIEventType.RELEASE, OnPlay);
            if (back != null) back.RemoveEventListener(UIEventType.RELEASE, OnBack);
            if (widget != null)
            {
                widget.WidgetLoadFailed -= OnWidgetLoadFailed;
                widget.gameObject.SetActive(false);
                Destroy(widget.gameObject);
            }
            if (artwork != null) artwork.Dispose();
            artwork = null;
            widget = null;
            play = null;
            back = null;
        }

        public override void Unload()
        {
            leaving = true;
            Release();
        }

        private void OnDestroy() { Release(); }
    }
}
