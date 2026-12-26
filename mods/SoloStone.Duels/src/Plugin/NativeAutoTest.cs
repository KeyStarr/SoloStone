using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using SoloStoneMods.Duels.Core;
using UnityEngine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// In-client check of the original Duels screens (Diagnostics.AutoTest = native; one launch, own save folder
    /// runs-autotest). It does not follow a fixed script: every tick it looks at what is on screen (hero picker, play mat,
    /// Duels deck in the Collection Manager, lobby, match) and at the run's phase, and takes the next action for that
    /// situation. A step already done (by the screens themselves or by hand) is simply skipped. It covers:
    /// hero picker -> Signature Treasure -> Hero Power -> Duels deck (Collection Manager, 15 cards, Done) -> Duels lobby
    /// (vault + lives) -> Play (Duels matchmaking) -> mulligan (guide check) -> match (client autopilot) -> loot/treasure
    /// choice on the play mat. Report: autotest\native-report.txt; screenshots autotest\N-*.png.
    /// If Duels is already open when the test would start, it does nothing (manual play is never disturbed).
    /// </summary>
    internal sealed class NativeAutoTest
    {
        private readonly DuelsPlugin plugin;
        private readonly ClientAutopilot pilot = new ClientAutopilot();
        private readonly string folder, reportPath;
        private bool started, finished, mulliganShot, inMatch;
        private float startedAt, nextAction, matchStart, lastProgress;
        private int shots, matches;
        private string lastKey = "";
        private int vaultStep, resW, resH;
        private bool resFull;
        private Vector3 vaultPos, vaultScale;
        private string vaultRun;
        private readonly HashSet<string> done = new HashSet<string>();

        internal bool Active { get { return plugin.NativeTestMode && !plugin.ScenarioMode && !finished; } }
        internal bool PilotActive { get { return Active && inMatch; } }

        internal NativeAutoTest(DuelsPlugin owner)
        {
            plugin = owner;
            folder = Path.Combine(owner.Folder, "autotest");
            reportPath = Path.Combine(folder, "native-report.txt");
            if (!owner.NativeTestMode || owner.ScenarioMode) return;
            Directory.CreateDirectory(folder);
            Line("==== native-screens auto-test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (Duels " + DuelsPlugin.Version + ")");
        }

        private void Line(string text)
        {
            DuelsPlugin.Log("TEST " + text);
            try { File.AppendAllText(reportPath, DateTime.Now.ToString("HH:mm:ss") + "  " + text + "\r\n", new UTF8Encoding(false)); } catch (Exception) { }
        }
        private void Pass(string step, string detail) { if (done.Add("pass:" + step)) Line("PASS " + step + (string.IsNullOrEmpty(detail) ? "" : "  " + detail)); }
        private void Fail(string step, string detail) { Line("FAIL " + step + "  " + detail); }
        private void Shot(string name)
        {
            shots++;
            string file = Path.Combine(folder, "N-" + shots.ToString("00") + "-" + name + ".png");
            try { ScreenCapture.CaptureScreenshot(file); Line("shot " + Path.GetFileName(file)); } catch (Exception error) { Line("shot failed: " + error.Message); }
        }
        private void Finish(string why) { finished = true; inMatch = false; Line("==== native auto-test finished: " + why); }

        private static bool HubReady()
        {
            var scene = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
            var box = Box.Get();
            return scene != null && scene.GetMode() == SceneMgr.Mode.HUB && !scene.IsTransitioning() && box != null && box.IsInStateWithButtons();
        }

        internal void Tick()
        {
            if (!Active) return;
            try { Step(); }
            catch (Exception error)
            {
                Fail("exception (" + lastKey + ")", error.GetBaseException().GetType().Name + ": " + error.GetBaseException().Message);
                DuelsPlugin.Warn("native autotest: " + error);
                Shot("exception");
                nextAction = Time.realtimeSinceStartup + 8f;   // keep going: the next situation decides
            }
        }

        private void Step()
        {
            float now = Time.realtimeSinceStartup;
            var runs = plugin.Runs;
            var native = plugin.Native;
            if (!started)
            {
                if (plugin.Screen.IsOpen || NativeDuelsUI.Active || plugin.Match.Busy)
                {
                    Line("Duels was already open before the auto-test started: auto-test skipped (manual play is not disturbed)");
                    Finish("skipped, manual play");
                    return;
                }
                if (!HubReady()) { if (startedAt == 0) startedAt = now; if (now - startedAt > 300f) { Fail("main menu", "never reached"); Finish("no menu"); } return; }
                if (native == null || !native.Available) { Fail("bridge installed", "missing targets"); Finish("no bridge"); return; }
                if (!plugin.EnsureLoaded()) { Fail("load", plugin.LoadError); Finish("load"); return; }
                runs = plugin.Runs;
                started = true; startedAt = now; lastProgress = now;
                if (runs.Current != null && !runs.Current.IsOver) runs.Abandon(RetireOrigin.Test);
                runs.ClearFinished();
                Line("pressing Duels (menu entry)");
                if (!native.OpenFromMenu()) { Fail("Duels opens the original screens", native.LastFailure); Finish("enter"); return; }
                Pass("Duels opens the original screens", "new run " + runs.Current.RunId);
                return;
            }
            if (now - lastProgress > 240f) { Fail("progress", "nothing changed for 4 minutes at " + lastKey); Shot("stuck"); Finish("stuck"); return; }
            if (now - startedAt > 1800f) { Finish("time limit"); return; }

            // ---- match --------------------------------------------------------------------------------------------------
            if (plugin.Match.Playing)
            {
                if (!inMatch)
                {
                    inMatch = true; mulliganShot = false; matchStart = now; pilot.Reset();
                    Pass("Play in the Duels lobby starts the Duels match", plugin.Match.SlotDeckKind);
                    if (plugin.Match.LastDeckMatches) Pass("engine deck = saved run deck (card ids)", plugin.Match.LastDeckCheck);
                    else Fail("engine deck = saved run deck (card ids)", plugin.Match.LastDeckCheck);
                }
                Progress("match");
                var mulligan = MulliganManager.Get();
                if (!mulliganShot && mulligan != null && (bool)AccessTools.Field(typeof(MulliganManager), "m_waitingForUserInput").GetValue(mulligan))
                {
                    mulliganShot = true;
                    Shot("mulligan");
                    if (ClientFixes.MulliganGuideSuppressed > 0) Pass("mulligan guide not shown in Duels", "");
                    else Fail("mulligan guide not shown in Duels", "the option was never asked");
                    return;
                }
                if (!mulliganShot && now - matchStart < 20f) return;
                pilot.Tick();
                return;
            }
            if (inMatch)
            {
                inMatch = false; matches++;
                var last = runs.Current.Matches.LastOrDefault();
                Line("match ended: " + (last == null ? "no record" : last.Result) + " (autopilot actions " + pilot.Actions + ", errors " + pilot.Errors + ")");
                nextAction = now + 3f;
            }
            ClickThroughEndScreen();
            CheckReward();
            if (now < nextAction) return;

            var run = runs.Current;
            if (run == null) return;
            string stage = native.Stage ?? "";
            string key = stage + "/" + run.Phase;
            if (key != lastKey) { lastKey = key; Progress(key); }

            if (run.IsOver) { Pass("run finished", run.Phase + " " + run.Wins + "-" + run.Losses); Finish("run over"); return; }

            if (stage == "hero picker" && run.Phase == RunPhase.HeroSelect)
            {
                var open = UnityEngine.Object.FindObjectsOfType<HeroPickerButton>().Where(b => b != null && !b.IsLocked()).ToList();
                if (open.Count == 0) return;
                Shot("hero-picker");
                Pass("hero picker shows the playable heroes", open.Count + " unlocked");
                var picker = GuestHeroPickerTrayDisplay.Get();
                AccessTools.Method(typeof(GuestHeroPickerTrayDisplay), "SelectHero").Invoke(picker, new object[] { open[0], false });
                AccessTools.Method(typeof(GuestHeroPickerTrayDisplay), "PlayGame").Invoke(picker, null);
                nextAction = now + 6f;
                return;
            }

            if (stage == "play mat" && (run.Phase == RunPhase.PowerSelect || run.Phase == RunPhase.TreasureSelect))
            {
                var display = AdventureDungeonCrawlDisplay.Get();
                var mat = Mat(display);
                if (mat == null || PlayMatState(mat) != "SHOWING_OPTIONS") return;
                var hero = plugin.Catalog.Hero(run.HeroCardId);
                if (run.Phase == RunPhase.PowerSelect)
                {
                    if (!OptionsReady(mat, "m_heroPowerOptions")) return;
                    Shot("hero-power-selection");
                    var pick = hero.Powers.First(plugin.Content.IsPlayable);
                    AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "OnHeroPowerOptionSelected").Invoke(display, new object[] { (long)GameUtils.TranslateCardIdToDbId(pick, false), false });
                    if (runs.Current.Phase == RunPhase.TreasureSelect && runs.Current.HeroPowerId == pick) Pass("Hero Power saved once, next: Signature Treasure", pick);
                    else Fail("Hero Power saved once, next: Signature Treasure", "phase " + runs.Current.Phase + " power " + runs.Current.HeroPowerId);
                }
                else
                {
                    if (!OptionsReady(mat, "m_treasureSatchelOptions")) return;
                    Shot("signature-treasure-selection");
                    if (done.Add("loadout-back"))
                    {
                        var ok = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "OnNavigateBackFromCurrentLoadoutState").Invoke(display, null);
                        if (runs.Current.Phase == RunPhase.PowerSelect && runs.Current.HeroPowerId == null) Pass("Back from Signature Treasure returns to Hero Power", "handled " + ok);
                        else Fail("Back from Signature Treasure returns to Hero Power", "phase " + runs.Current.Phase);
                        nextAction = now + 8f;
                        return;
                    }
                    var pick = hero.Treasures.First(plugin.Content.IsPlayable);
                    AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "OnTreasureSatchelOptionSelected").Invoke(display, new object[] { (long)GameUtils.TranslateCardIdToDbId(pick, false) });
                    if (runs.Current.Phase == RunPhase.DeckBuild && runs.Current.SignatureTreasureId == pick) Pass("Signature Treasure saved once, next: Duels deck", pick);
                    else Fail("Signature Treasure saved once, next: Duels deck", "phase " + runs.Current.Phase);
                }
                nextAction = now + 6f;
                return;
            }

            if (stage == "deck builder" && run.Phase == RunPhase.DeckBuild && NativeDuelsDeck.Opened)
            {
                var edited = CollectionManager.Get().GetEditedDeck();
                if (edited == null) return;
                if (done.Add("deck-shot")) { Shot("duels-deck"); nextAction = now + 2f; return; }
                var add = AccessTools.Method(typeof(CollectionDeck), "AddCard", new[] { typeof(string), typeof(TAG_PREMIUM), typeof(int), typeof(bool), typeof(EntityDef), typeof(DeckRule.RuleType[]) });
                var noRules = Array.CreateInstance(add.GetParameters()[5].ParameterType.GetElementType(), 0);   // CanAddCard copies the list: never null
                var current = NativeDuelsDeck.Cards(edited);
                var picks = runs.Pool.Eligible(run.HeroClasses).OrderBy(c => c.Cost).ThenBy(c => c.Id).Select(c => c.Id).Where(id => !current.Contains(id)).ToList();
                bool second = (bool)add.Invoke(edited, new object[] { picks[0], TAG_PREMIUM.NORMAL, 0, false, null, noRules })
                    && (bool)add.Invoke(edited, new object[] { picks[0], TAG_PREMIUM.NORMAL, 0, false, null, noRules });
                if (second) Fail("Duels deck takes one copy of each card", "a second copy of " + picks[0] + " was accepted");
                else Pass("Duels deck takes one copy of each card", "second " + picks[0] + " refused");
                var remove = AccessTools.Method(typeof(CollectionDeck), "RemoveCard", new[] { typeof(string), typeof(TAG_PREMIUM), typeof(int), typeof(bool), typeof(bool), typeof(bool) });
                int beforeRemove = NativeDuelsDeck.Cards(edited).Count;
                remove.Invoke(edited, new object[] { picks[0], TAG_PREMIUM.NORMAL, 0, true, false, false });
                if (NativeDuelsDeck.Cards(edited).Count == beforeRemove - 1) Pass("removing a card from the Duels deck", picks[0]);
                else Fail("removing a card from the Duels deck", beforeRemove + " -> " + NativeDuelsDeck.Cards(edited).Count);
                foreach (var id in picks)
                {
                    if (NativeDuelsDeck.Cards(edited).Count >= plugin.Rules.StartingDeckSize) break;
                    add.Invoke(edited, new object[] { id, TAG_PREMIUM.NORMAL, 0, false, null, noRules });
                }
                int max = (int)AccessTools.Method(typeof(CollectionDeck), "GetMaxCardCount").Invoke(edited, null);
                Line("Duels deck: " + NativeDuelsDeck.Cards(edited).Count + " cards + treasure, counter max " + max);
                try { var content = AccessTools.Field(typeof(DeckTray), "m_cardsContent").GetValue(CollectionDeckTray.Get()); AccessTools.Method(content.GetType(), "UpdateCardList", Type.EmptyTypes).Invoke(content, null); } catch (Exception) { }
                Shot("duels-deck-filled");
                AccessTools.Method(typeof(CollectionDeckTray), "DoneButtonPress").Invoke(CollectionDeckTray.Get(), new object[] { null });
                if (runs.Current.Phase == RunPhase.Ready) Pass("Duels deck Done confirms the starting deck", runs.Current.Deck.Count + " cards");
                else Fail("Duels deck Done confirms the starting deck", "phase " + runs.Current.Phase);
                nextAction = now + 6f;
                return;
            }

            if (stage == "play mat" && run.Phase == RunPhase.Ready)
            {
                var display = AdventureDungeonCrawlDisplay.Get();
                var mat = Mat(display);
                if (mat == null || PlayMatState(mat) != "SHOWING_NEXT_BOSS" || !native.LobbyLaidOut) return;
                if (native.VaultClick != null && vaultStep < 7 && matches == 0)
                {
                    var vt = native.VaultClick.transform.parent;
                    switch (vaultStep)
                    {
                        case 0:
                            Shot("run-overview");
                            vaultPos = vt.position; vaultScale = vt.localScale;
                            vaultRun = run.Phase + " " + run.Wins + "-" + run.Losses + " deck " + run.Deck.Count;
                            if (native.VaultHitOk) Pass("vault click surface reachable (hit test)", native.VaultHit); else Fail("vault click surface reachable (hit test)", native.VaultHit);
                            AccessTools.Method(typeof(PegUIElement), "TriggerRelease").Invoke(native.VaultClick, null);
                            nextAction = now + 2f; break;
                        case 1:
                            if (DialogManager.Get().ShowingDialog()) Pass("vault click opens the run details", ""); else Fail("vault click opens the run details", "no dialog");
                            Shot("run-overview-vault-dialog");
                            DialogManager.Get().ClearAllImmediately();
                            nextAction = now + 2f; break;
                        case 2:
                            Shot("run-overview-after-dialog");
                            bool still = (vt.position - vaultPos).magnitude < 0.01f && (vt.localScale - vaultScale).magnitude < 0.001f;
                            if (still) Pass("vault does not move with the dialog", ""); else Fail("vault does not move with the dialog", vaultPos + " -> " + vt.position);
                            var after = runs.Current;
                            string now2 = after.Phase + " " + after.Wins + "-" + after.Losses + " deck " + after.Deck.Count;
                            if (now2 == vaultRun) Pass("vault does not change the run", now2); else Fail("vault does not change the run", vaultRun + " -> " + now2);
                            resW = Screen.width; resH = Screen.height; resFull = Screen.fullScreen;
                            Screen.SetResolution(1600, 900, resFull);
                            Line("resolution " + resW + "x" + resH + " -> 1600x900 for the layout check");
                            nextAction = now + 4f; break;
                        case 3:
                            Shot("run-overview-1600x900");
                            Line("layout at " + Screen.width + "x" + Screen.height + " (vault world position unchanged: " + ((vt.position - vaultPos).magnitude < 0.01f) + ")");
                            Screen.SetResolution(resW, resH, resFull);
                            nextAction = now + 4f; break;
                        case 4:
                            Line("resolution restored to " + Screen.width + "x" + Screen.height);
                            nextAction = now + 1f; break;
                        default:
                            vaultStep = 6; break;
                    }
                    vaultStep++;
                    return;
                }
                if (matches >= 1 && done.Add("lobby-after:" + matches))
                {
                    Shot("lobby-after-match-" + matches);
                    Pass("lobby after the rewards of match " + matches, "deck " + run.Deck.Count + " + treasure, passives " + run.PassiveTreasures.Count
                        + ", actives " + run.ActiveTreasures.Count + ", record " + run.Wins + "-" + run.Losses + ", health " + run.MaxHealth
                        + (string.IsNullOrEmpty(native.LayoutReport) ? "" : "; layout " + native.LayoutReport));
                    if (matches >= 2) { Finish("all native steps done (2 matches with rewards)"); return; }
                }
                if (matches == 0) { Shot("duels-lobby"); Pass("Duels lobby (vault + lives)", "record " + run.Wins + "-" + run.Losses + "; layout " + native.LayoutReport); }
                AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "OnPlayButtonPress").Invoke(display, new object[] { new UIEvent(UIEventType.RELEASE, mat.PlayButton) });
                Line("lobby Play pressed");
                nextAction = now + 20f;
                return;
            }

            if (stage == "play mat" && run.Phase == RunPhase.Reward)
            {
                var mat = Mat(AdventureDungeonCrawlDisplay.Get());
                if (mat == null || PlayMatState(mat) != "SHOWING_OPTIONS") return;
                var offer = run.PendingOffers[0];
                string rewardKey = "reward:" + run.MatchNumber + ":" + run.RewardHistory.Count;
                if (done.Contains(rewardKey)) return;
                var options = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), "m_rewardOptions").GetValue(mat) as IList;
                if (options == null || options.Count == 0) return;
                if (rewardSeenKey != rewardKey) { rewardSeenKey = rewardKey; rewardSeenAt = now; return; }
                if (now - rewardSeenAt < 3f) return;
                done.Add(rewardKey);
                Shot("reward-m" + run.MatchNumber + "-" + offer.Kind.ToLowerInvariant());
                var titles = new List<string>();
                foreach (var o in options)
                {
                    var name = AccessTools.Field(o.GetType(), "m_optionName").GetValue(o);
                    titles.Add(name == null ? "-" : (string)AccessTools.Property(name.GetType(), "Text").GetValue(name, null));
                }
                int shown = offer.Kind == "Bucket" ? offer.Buckets.Count : offer.Treasures.Count;
                if (options.Count == shown) Pass("reward screen shows the offer: " + offer.Kind + " (match " + run.MatchNumber + ")", options.Count + " options, titles [" + string.Join(" | ", titles.ToArray()) + "]");
                else Fail("reward screen shows the offer: " + offer.Kind + " (match " + run.MatchNumber + ")", options.Count + " options on screen, " + shown + " offered");
                if (offer.Kind == "Bucket")
                {
                    var expected = offer.Buckets.Select(b => b.LabelCardId == null ? "" : CardName(b.LabelCardId)).ToList();
                    if (titles.SequenceEqual(expected)) Pass("bucket titles are the original bucket names", string.Join(" | ", expected.ToArray()));
                    else Fail("bucket titles are the original bucket names", "screen [" + string.Join(" | ", titles.ToArray()) + "] expected [" + string.Join(" | ", expected.ToArray()) + "]");
                }
                int pick = offer.Kind == "Bucket" ? Math.Min(1, options.Count - 1) : 0;
                rewardBefore = run.RewardHistory.Count; rewardDeck = run.Deck.Count; rewardKind = offer.Kind;
                rewardPassives = run.PassiveTreasures.Count; rewardActives = run.ActiveTreasures.Count;
                rewardCards = offer.Kind == "Bucket" ? offer.Buckets[pick].Cards.ToList() : new List<string> { offer.Treasures[pick] };
                // The real path: the option's own choose handler (what its Take button calls) -> play mat ->
                // AdventureDungeonCrawlDisplay.OnRewardOptionSelected -> game-save subkey 101/102 -> the Duels run.
                AccessTools.Method(options[pick].GetType(), "OptionChosen").Invoke(options[pick], null);
                Line("reward option " + pick + " taken through the play mat (" + offer.Kind + ")");
                rewardCheckAt = now + 2.5f;
                nextAction = now + 10f;
                return;
            }
        }

        private int rewardBefore = -1, rewardDeck, rewardPassives, rewardActives;
        private string rewardSeenKey;
        private float rewardSeenAt;
        private string rewardKind;
        private List<string> rewardCards;
        private float rewardCheckAt;

        private string CardName(string id)
        {
            try { var c = plugin.Catalog.Card(id); if (c != null && !string.IsNullOrEmpty(c.Name)) return c.Name; } catch (Exception) { }
            return id;
        }

        /// <summary>After a reward was taken on screen: exactly one reward recorded, of the right kind, saved.</summary>
        private void CheckReward()
        {
            if (rewardBefore < 0 || Time.realtimeSinceStartup < rewardCheckAt) return;
            var run = plugin.Runs.Current;
            int added = run.RewardHistory.Count - rewardBefore;
            string what = rewardKind + " " + string.Join(",", rewardCards.ToArray());
            if (added == 1) Pass("exactly one reward recorded: " + what, "history " + run.RewardHistory.Count);
            else Fail("exactly one reward recorded: " + what, added + " recorded");
            if (rewardKind == "Bucket")
            {
                if (run.Deck.Count == rewardDeck + 3 && rewardCards.All(run.Deck.Contains)) Pass("bucket cards added to the run deck (" + rewardDeck + ")", rewardDeck + " -> " + run.Deck.Count);
                else Fail("bucket cards added to the run deck (" + rewardDeck + ")", rewardDeck + " -> " + run.Deck.Count);
            }
            else if (rewardKind == "Passive")
            {
                if (run.PassiveTreasures.Count == rewardPassives + 1 && run.PassiveTreasures.Contains(rewardCards[0])) Pass("Passive Treasure kept for the run", rewardCards[0]);
                else Fail("Passive Treasure kept for the run", string.Join(",", run.PassiveTreasures.ToArray()));
            }
            else
            {
                if (run.ActiveTreasures.Count == rewardActives + 1 && run.ActiveTreasures.Contains(rewardCards[0])) Pass("Active Treasure added to the deck", rewardCards[0]);
                else Fail("Active Treasure added to the deck", string.Join(",", run.ActiveTreasures.ToArray()));
            }
            try
            {
                var saved = MiniJson.ToObject<DuelsRunState>(MiniJson.Parse(System.IO.File.ReadAllText(plugin.Runs.Store.CurrentPath)));   // read only
                if (saved != null && saved.RewardHistory.Count == run.RewardHistory.Count) Pass("reward saved to disk (" + rewardKind + ")", "history " + saved.RewardHistory.Count);
                else Fail("reward saved to disk (" + rewardKind + ")", saved == null ? "no save" : "history " + saved.RewardHistory.Count);
            }
            catch (Exception error) { Fail("reward saved to disk", error.GetBaseException().Message); }
            rewardBefore = -1;
        }

        private void Progress(string what) { lastProgress = Time.realtimeSinceStartup; }

        private static AdventureDungeonCrawlPlayMat Mat(AdventureDungeonCrawlDisplay display)
        {
            return display == null ? null : AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playMat").GetValue(display) as AdventureDungeonCrawlPlayMat;
        }

        private static string PlayMatState(AdventureDungeonCrawlPlayMat mat)
        {
            return AccessTools.Method(typeof(AdventureDungeonCrawlPlayMat), "GetPlayMatState").Invoke(mat, null).ToString();
        }

        private static bool OptionsReady(AdventureDungeonCrawlPlayMat mat, string field)
        {
            var list = AccessTools.Field(typeof(AdventureDungeonCrawlPlayMat), field).GetValue(mat) as IList;
            if (list == null || list.Count == 0) return false;
            foreach (var o in list)
            {
                var ready = AccessTools.Property(o.GetType(), "IsReady");
                if (ready == null || !(bool)ready.GetValue(o, null)) return false;
                var c = o as Component;
                if (c != null && !c.gameObject.activeInHierarchy) return false;
            }
            return true;
        }

        private float nextEndClick;
        private void ClickThroughEndScreen()
        {
            if (Time.realtimeSinceStartup < nextEndClick) return;
            nextEndClick = Time.realtimeSinceStartup + 3f;
            var end = EndGameScreen.Get();
            if (end == null) return;
            var hitbox = AccessTools.Field(typeof(EndGameScreen), "m_hitbox").GetValue(end) as PegUIElement;
            if (hitbox == null || !hitbox.gameObject.activeInHierarchy || !hitbox.IsEnabled()) return;
            AccessTools.Method(typeof(PegUIElement), "TriggerRelease").Invoke(hitbox, null);
        }
    }
}
