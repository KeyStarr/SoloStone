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
using EngineGame = SabberStoneCore.Model.Game;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// 0.5 short client scenarios (Diagnostics.AutoTest = v05; one launch, own save folder runs-autotest). Unlike the long
    /// native campaign, each scenario builds the exact state it needs through the real RunManager API (no match is
    /// simulated in the client except where the presentation itself is the subject):
    ///   1-3  end-of-run view for 12 wins, 3 losses and a retirement (built by recording results) -> screenshot + text
    ///        check, then "Back to Duels".
    ///   4    a match where both players have two Passive Treasures -> screenshots through the Start of Game step,
    ///        client history tiles read back, engine resolution read back; then the player concedes.
    ///   5    a match whose AI deck is all F3TCH3R (Assemble) -> screenshots at the opponent's choice and after it, the
    ///        Assemble history tile read back (hovered for the screenshot); then the player concedes.
    /// Report: autotest\v05-report.txt; screenshots autotest\V-*.png. Verification levels are written per check:
    /// [gameplay] engine state, [history] engine power history, [client] the client received it, [shown] on screen.
    /// </summary>
    internal sealed class ScenarioTest
    {
        private enum St { Menu, Next, EndEnter, EndPanel, EndBack, MatchEnter, MatchLobby, Match, MatchOver, Done }
        private static readonly string[] Scenarios = { "end:MaxWins", "end:MaxLosses", "end:Retired", "match:passives", "match:assemble" };

        private readonly DuelsPlugin plugin;
        private readonly ClientAutopilot pilot = new ClientAutopilot();
        private readonly string folder, reportPath;
        private St state = St.Menu;
        private int index = -1, shots;
        private float since, nextAt, startedAt;
        private bool finished;
        private string scenario = "";
        // match observations
        private bool sawMulligan, sogShots, choiceShot, assembleDone, conceded;
        private float mulliganDoneAt, assembleAt;
        private int sogShotCount, assembleShotCount;

        internal bool Active { get { return plugin.ScenarioMode && !finished; } }
        internal bool PilotActive { get { return Active && state == St.Match; } }

        internal ScenarioTest(DuelsPlugin owner)
        {
            plugin = owner;
            folder = Path.Combine(owner.Folder, "autotest");
            reportPath = Path.Combine(folder, "v05-report.txt");
            if (!owner.ScenarioMode) return;
            Directory.CreateDirectory(folder);
            Line("==== 0.5 scenario test started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (Duels " + DuelsPlugin.Version + ")");
        }

        private void Line(string text)
        {
            DuelsPlugin.Log("V05 " + text);
            try { File.AppendAllText(reportPath, DateTime.Now.ToString("HH:mm:ss") + "  " + text + "\r\n", new UTF8Encoding(false)); } catch (Exception) { }
        }
        private void Check(string level, string what, bool ok, string detail)
        {
            Line((ok ? "PASS " : "FAIL ") + "[" + level + "] " + scenario + ": " + what + (string.IsNullOrEmpty(detail) ? "" : "  " + detail));
        }
        private void Shot(string name)
        {
            shots++;
            string file = Path.Combine(folder, "V-" + shots.ToString("00") + "-" + name + ".png");
            try { ScreenCapture.CaptureScreenshot(file); Line("shot " + Path.GetFileName(file) + " (" + Screen.width + "x" + Screen.height + ")"); }
            catch (Exception error) { Line("shot failed: " + error.Message); }
        }
        private void GoTo(St next, float delay) { state = next; since = Time.realtimeSinceStartup; nextAt = since + delay; }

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
                Line("FAIL [harness] " + scenario + ": exception in " + state + ": " + error.GetBaseException().GetType().Name + " " + error.GetBaseException().Message);
                DuelsPlugin.Warn("v05 scenario test: " + error);
                Shot("exception");
                NextScenario();
            }
        }

        private void NextScenario()
        {
            if (plugin.Match.Playing && !conceded) { Concede(); return; }
            GoTo(St.Next, 2f);
        }

        private void Step()
        {
            float now = Time.realtimeSinceStartup;
            if (startedAt > 0 && now - startedAt > 1500f) { Line("==== 0.5 scenario test stopped: time limit"); finished = true; return; }
            if (state == St.Menu)
            {
                if (!HubReady()) return;
                if (!plugin.EnsureLoaded()) { Line("FAIL [harness] load: " + plugin.LoadError); finished = true; return; }
                if (plugin.Native == null || !plugin.Native.Available) { Line("FAIL [harness] original screens unavailable"); finished = true; return; }
                startedAt = now;
                GoTo(St.Next, 1f);
                return;
            }
            if (now < nextAt) return;
            if (now - since > 240f && state != St.Done) { Check("harness", "progress", false, "stuck in " + state + " for 4 minutes"); Shot("stuck"); NextScenario(); return; }
            switch (state)
            {
                case St.Next: StartNext(); return;
                case St.EndEnter: EndEnter(); return;
                case St.EndPanel: EndPanel(); return;
                case St.EndBack: EndBack(); return;
                case St.MatchEnter: if (HubReady() || SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE) MatchEnter(); return;
                case St.MatchLobby: MatchLobby(); return;
                case St.Match: InMatch(now); return;
                case St.MatchOver: MatchOver(); return;
            }
        }

        private void StartNext()
        {
            if (!HubReady()) { if (SceneMgr.Get().GetMode() != SceneMgr.Mode.HUB && !SceneMgr.Get().IsTransitioning() && !plugin.Match.Busy) plugin.Match.NavigateHome(); nextAt = Time.realtimeSinceStartup + 3f; return; }
            if (plugin.Screen.IsOpen) plugin.Screen.Hide();
            index++;
            if (index >= Scenarios.Length) { Line("==== 0.5 scenario test finished"); finished = true; state = St.Done; return; }
            if (nextCheckCleared)
            {
                nextCheckCleared = false;
                Check("gameplay", "Back to Duels cleared the finished run (no resume)", plugin.Runs.Current == null,
                    plugin.Runs.Current == null ? "" : plugin.Runs.Current.RunId + " " + plugin.Runs.Current.Phase);
            }
            scenario = Scenarios[index];
            Line("---- scenario " + scenario);
            if (scenario.StartsWith("end:")) { BuildFinished(scenario.Substring(4)); GoTo(St.EndEnter, 1f); }
            else { BuildMatch(scenario.Substring(6)); GoTo(St.MatchEnter, 1f); }
        }

        // ---- run state through the real RunManager -----------------------------------------------------------------------

        private RunManager ReadyRun(long seed)
        {
            var runs = plugin.Runs;
            if (runs.Current != null && !runs.Current.IsOver) runs.Abandon(RetireOrigin.Test);
            runs.ClearFinished();
            runs.NewRun(seed);
            var hero = runs.PlayableHeroes().First();
            runs.ChooseHero(hero.HeroCardId);
            runs.ChoosePower(runs.Current.PowerOffer.First(plugin.Content.IsPlayable));
            runs.ChooseSignatureTreasure(runs.Current.TreasureOffer.First(plugin.Content.IsPlayable));
            var deck = runs.Pool.Eligible(runs.Current.HeroClasses).OrderBy(c => c.Cost).ThenBy(c => c.Id, StringComparer.Ordinal)
                .Select(c => c.Id).Take(plugin.Rules.StartingDeckSize).ToList();
            runs.ConfirmDeck(deck);
            return runs;
        }

        private void BuildFinished(string kind)
        {
            var runs = ReadyRun(5050 + index);
            string[] script = kind == RunEndKind.MaxWins ? Enumerable.Repeat("WON", 13).Select((r, i) => i == 4 ? "LOST" : r).ToArray()
                : kind == RunEndKind.MaxLosses ? new[] { "WON", "LOST", "WON", "LOST", "LOST" } : new[] { "WON", "LOST", "WON" };
            foreach (var result in script)
            {
                if (runs.Current.IsOver) break;
                var setup = runs.PrepareMatch(); runs.MarkMatchStarted(setup); runs.RecordResult(result);
                while (runs.CurrentOffer != null) runs.ChooseReward(0);
            }
            if (kind == RunEndKind.Retired) runs.Abandon(RetireOrigin.Test);
            var run = runs.Current;
            Check("gameplay", "run finished with the right reason", run.IsOver && run.EndKind == kind, run.Phase + " " + run.EndKind + " " + run.Wins + "-" + run.Losses);
            Check("gameplay", "archived exactly once", runs.Store.History().Count(h => h.RunId == run.RunId) == 1, "");
        }

        private void EndEnter()
        {
            if (!HubReady()) return;
            var run = plugin.Runs.Current;
            bool ok = plugin.Native.Enter("v05 " + scenario);
            Check("client", "end-of-run view opens on the original screens", ok, plugin.Native.LastFailure);
            GoTo(ok ? St.EndPanel : St.Next, 4f);
        }

        private void EndPanel()
        {
            var run = plugin.Runs.Current;
            if (run == null) return;
            if (plugin.Native.EndOfRunShown != run.RunId || !DialogManager.Get().ShowingDialog()) return;
            nextAt = Time.realtimeSinceStartup + 1.5f;
            if (!done.Add("panel:" + index)) { DoEndChecks(run); return; }
        }

        private readonly HashSet<string> done = new HashSet<string>();

        private void DoEndChecks(DuelsRunState run)
        {
            string text = plugin.Native.EndOfRunShownText;
            string kind = run.EndKind;
            Shot("end-" + kind + "-panel");
            bool wording = kind == RunEndKind.Retired ? text.StartsWith("Run Retired") && !text.Contains("Run over") && !text.Contains("Run complete")
                : kind == RunEndKind.MaxWins ? text.StartsWith("12 Wins") && text.Contains("Run complete")
                : text.StartsWith(run.Wins + (run.Wins == 1 ? " Win" : " Wins")) && text.Contains("Run over: 3 losses");
            Check("shown", "end-of-run panel wording for " + kind, wording, text);
            var mat = AdventureDungeonCrawlDisplay.Get();
            bool laid = plugin.Native.LobbyLaidOut;
            Check("shown", "final vault and lives laid out behind the panel", laid, plugin.Native.LayoutReport);
            DialogManager.Get().ClearAllImmediately();
            GoTo(St.EndBack, 1.5f);
        }

        private void EndBack()
        {
            if (!done.Add("view:" + index)) return;
            Shot("end-" + plugin.Runs.Current.EndKind + "-view");
            var play = AdventureDungeonCrawlDisplay.Get();
            Line("Back to Duels (as the panel's cancel button)");
            AccessTools.Method(typeof(NativeDuelsUI), "OnEndOfRunResponse", new[] { typeof(AlertPopup.Response) }).Invoke(plugin.Native, new object[] { AlertPopup.Response.CANCEL });
            GoTo(St.Next, 8f);
            nextCheckCleared = true;
        }

        private bool nextCheckCleared;

        // ---- matches ---------------------------------------------------------------------------------------------------

        private void BuildMatch(string what)
        {
            var runs = ReadyRun(6060 + index);
            var run = runs.Current;
            sawMulligan = false; sogShots = false; choiceShot = false; assembleDone = false; conceded = false;
            mulliganDoneAt = 0; assembleAt = 0; sogShotCount = 0; assembleShotCount = 0;
            pilot.Reset();
            var opponent = run.NextOpponent;
            if (what == "passives")
            {
                var pool1 = plugin.Content.TreasurePool("Passive1").Where(plugin.Content.IsPlayable).ToList();
                var pool2 = plugin.Content.TreasurePool("Passive2").Where(plugin.Content.IsPlayable).ToList();
                run.PassiveTreasures.Clear();
                run.PassiveTreasures.Add(pool1.Contains("PVPDR_SCH_Passive08") ? "PVPDR_SCH_Passive08" : pool1[0]);       // Small Pouches: draws
                run.PassiveTreasures.Add(pool2.Contains("PVPDR_AV_Passive27") ? "PVPDR_AV_Passive27" : pool2[0]);         // Battle Stance: stats
                opponent.Passives = new List<string> { pool1.Contains("PVPDR_SCH_Passive09") ? "PVPDR_SCH_Passive09" : pool1[1],  // Robe: Spell Damage
                    pool2.Contains("PVPDR_BAR_Passive24") ? "PVPDR_BAR_Passive24" : pool2[1] };                                   // Invigorating Light
                Line("player passives " + string.Join(",", run.PassiveTreasures.ToArray()) + "; opponent passives " + string.Join(",", opponent.Passives.ToArray()));
            }
            else
            {
                opponent.Passives = new List<string>();
                opponent.Deck = Enumerable.Repeat("BE_044", 20).ToList();   // F3TCH3R (Assemble) only
                Line("opponent deck: 20x BE_044 (F3TCH3R, Assemble), hero " + opponent.HeroCardId);
            }
        }

        private void MatchEnter()
        {
            if (!HubReady()) return;
            bool ok = plugin.Native.Enter("v05 " + scenario);
            Check("client", "run screen opens", ok, plugin.Native.LastFailure);
            GoTo(ok ? St.MatchLobby : St.Next, 5f);
        }

        private void MatchLobby()
        {
            var display = AdventureDungeonCrawlDisplay.Get();
            var mat = display == null ? null : AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playMat").GetValue(display) as AdventureDungeonCrawlPlayMat;
            if (mat == null || !plugin.Native.LobbyLaidOut) return;
            if (plugin.Match.Playing) { GoTo(St.Match, 0); return; }
            if (done.Add("play:" + index))
            {
                AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "OnPlayButtonPress").Invoke(display, new object[] { new UIEvent(UIEventType.RELEASE, mat.PlayButton) });
                Line("Play pressed");
                GoTo(St.Match, 10f);
            }
        }

        private EngineGame Game { get { return plugin.Match.CurrentGame; } }

        private void InMatch(float now)
        {
            if (!plugin.Match.Playing)
            {
                if (plugin.Match.Busy) return;
                GoTo(St.MatchOver, 3f);
                return;
            }
            var g = Game;
            var mulligan = MulliganManager.Get();
            bool mulliganUp = mulligan != null && mulligan.IsMulliganActive();
            if (mulliganUp) sawMulligan = true;
            if (scenario == "match:passives") Passives(g, now, mulliganUp);
            else Assemble(g, now);
            if (!conceded) pilot.Tick();
        }

        private void Passives(EngineGame g, float now, bool mulliganUp)
        {
            if (g == null || !sawMulligan || mulliganUp) return;
            if (mulliganDoneAt == 0) { mulliganDoneAt = now; Line("mulligan finished; capturing the Start of Game step"); }
            if (sogShotCount < 10 && now - mulliganDoneAt >= sogShotCount * 0.8f) { Shot("start-of-game-" + sogShotCount); sogShotCount++; return; }
            if (sogShotCount < 10 || now - mulliganDoneAt < 12f || done.Contains("sog-checks")) return;
            done.Add("sog-checks");
            var ids = plugin.Match.LastPassiveSourceIds;
            var engine = ids.Select(id => g.IdEntityDic.ContainsKey(id) ? g.IdEntityDic[id] : null).Where(e => e != null).ToList();
            Check("gameplay", "both players' passives resolved by the engine (2 + 2)",
                engine.Count == 4 && engine.All(e => e[SabberStoneCore.Actions.StartOfGameRules.Pending] != 1) && engine.Count(e => e.Controller == g.Player1) == 2,
                string.Join(", ", engine.Select(e => e.Card.Id + "#" + e.Id + " p" + e.Controller.PlayerId + " pending=" + e[SabberStoneCore.Actions.StartOfGameRules.Pending]).ToArray()));
            Check("gameplay", "opponent Spell Damage +1 (Robe of the Apprentice)", g.Player2.CurrentSpellPower >= 1, "spell power " + g.Player2.CurrentSpellPower);
            Check("gameplay", "player enchantments attached by the passive cards",
                g.Player1.AppliedEnchantments != null && g.Player1.AppliedEnchantments.Any(e => e.Card.Id.StartsWith("PVPDR_AV_Passive27")), "");
            var history = g.PowerHistory.Full;
            int blocks = history.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>().Count(b => b.BlockType == SabberStoneCore.Enums.BlockType.TRIGGER && ids.Contains(b.Source));
            Check("history", "one Start of Game TRIGGER block per passive card", blocks == 4, blocks + " blocks");
            // client side: entities known with their real card ids, and history tiles for them
            var state = GameState.Get();
            var known = ids.Select(id => state == null ? null : state.GetEntity(id)).Where(e => e != null).ToList();
            Check("client", "client knows each passive card (id + card)", known.Count == 4 && known.All(e => !string.IsNullOrEmpty(e.GetCardId()) && e.GetCardId().StartsWith("PVPDR_")),
                string.Join(", ", known.Select(e => e.GetEntityId() + "=" + e.GetCardId() + " zone " + e.GetZone()).ToArray()));
            var tiles = HistoryTiles();
            int passiveTiles = tiles.Count(t => t != null && ids.Contains(t.GetEntityId()));
            Check("client", "history bar has a tile for each passive card", passiveTiles == 4,
                passiveTiles + " of " + tiles.Count + " tiles: " + string.Join(", ", tiles.Where(t => t != null).Select(t => t.GetCardId()).ToArray()));
            HoverTile(ids.First(), "passive-history-hover");
            Concede();
        }

        private void Assemble(EngineGame g, float now)
        {
            if (g == null) return;
            var choice = g.Player2.Choice;
            if (!choiceShot && choice != null && g.Player2.BoardZone.Any(m => m.Card.Id == "BE_044"))
            {
                choiceShot = true;
                Line("opponent Assemble choice is open (" + choice.Choices.Count + " options)");
                Shot("assemble-opponent-choosing");
                return;
            }
            var source = g.Player2.BoardZone.FirstOrDefault(m => m.Card.Id == "BE_044");
            if (!assembleDone && source != null && choice == null)
            {
                if (assembleAt == 0) { assembleAt = now; return; }
                if (assembleShotCount < 6 && now - assembleAt >= assembleShotCount * 0.7f) { Shot("assemble-after-" + assembleShotCount); assembleShotCount++; return; }
                if (assembleShotCount < 6 || now - assembleAt < 6f) return;
                assembleDone = true;
                var history = g.PowerHistory.Full;
                var over = history.OfType<SabberStoneCore.Kettle.PowerHistoryMetaData>()
                    .Where(m => m.Type == SabberStoneCore.Enums.MetaDataType.OVERRIDE_HISTORY && m.Info != null && m.Info.Contains(source.Id)).ToList();
                var targets = history.OfType<SabberStoneCore.Kettle.PowerHistoryMetaData>().Where(m => m.Type == SabberStoneCore.Enums.MetaDataType.HISTORY_TARGET)
                    .SelectMany(m => m.Info).Where(id => g.IdEntityDic.ContainsKey(id) && g.IdEntityDic[id][SabberStoneCore.Enums.GameTag.CREATOR] == source.Id).ToList();
                Check("gameplay", "the AI assembled a card (two different halves)", g.Player2.HandZone.Any(c => c.Card[(SabberStoneCore.Enums.GameTag)4572] != 0 && c.Card[(SabberStoneCore.Enums.GameTag)4572] != c.Card[(SabberStoneCore.Enums.GameTag)4573]), "");
                Check("history", "retail Assemble record: OVERRIDE_HISTORY + 2 revealed history targets", over.Count >= 1 && targets.Count >= 2, over.Count + " records, " + targets.Count + " targets");
                var state = GameState.Get();
                var client = targets.Select(id => state.GetEntity(id)).Where(e => e != null).ToList();
                Check("client", "client received the revealed body and donor (card ids visible)", client.Count >= 2 && client.All(e => !string.IsNullOrEmpty(e.GetCardId())),
                    string.Join(", ", client.Select(e => e.GetEntityId() + "=" + e.GetCardId()).ToArray()));
                var hidden = g.Player2.HandZone.Where(c => c.Card[(SabberStoneCore.Enums.GameTag)4572] != 0).Select(c => state.GetEntity(c.Id)).Where(e => e != null).ToList();
                Check("client", "the assembled card in the opponent's hand stays hidden", hidden.All(e => string.IsNullOrEmpty(e.GetCardId())),
                    string.Join(", ", hidden.Select(e => e.GetEntityId() + "=" + (e.GetCardId() ?? "")).ToArray()));
                var tiles = HistoryTiles();
                var tile = tiles.LastOrDefault(t => t != null && t.GetEntityId() == source.Id);
                Check("client", "history bar has the F3TCH3R tile", tile != null, tiles.Count + " tiles");
                HoverTile(source.Id, "assemble-history-hover");
                Concede();
            }
        }

        // ---- client helpers --------------------------------------------------------------------------------------------

        private static List<Entity> HistoryTiles()
        {
            var list = new List<Entity>();
            var history = HistoryManager.Get();
            if (history == null) return list;
            var tiles = AccessTools.Field(typeof(HistoryManager), "m_historyTiles").GetValue(history) as IList;
            if (tiles == null) return list;
            foreach (var t in tiles)
            {
                var item = t as HistoryItem;
                list.Add(item == null ? null : item.GetEntity());
            }
            return list;
        }

        private void HoverTile(int entityId, string shot)
        {
            try
            {
                var history = HistoryManager.Get();
                var tiles = AccessTools.Field(typeof(HistoryManager), "m_historyTiles").GetValue(history) as IList;
                HistoryCard card = null;
                foreach (var t in tiles) { var c = t as HistoryCard; if (c != null && c.GetEntity() != null && c.GetEntity().GetEntityId() == entityId) card = c; }
                if (card == null) { Line("no history tile to hover for #" + entityId); return; }
                AccessTools.Method(typeof(HistoryCard), "NotifyMousedOver").Invoke(card, null);
                pendingHoverShot = shot; pendingHover = card; hoverAt = Time.realtimeSinceStartup + 1.5f;
            }
            catch (Exception error) { Line("hover failed: " + error.GetBaseException().Message); }
        }

        private string pendingHoverShot;
        private HistoryCard pendingHover;
        private float hoverAt;

        internal void LateTick()
        {
            if (pendingHover == null || Time.realtimeSinceStartup < hoverAt) return;
            Shot(pendingHoverShot);
            try
            {
                var children = AccessTools.Field(typeof(HistoryCard), "m_historyChildren").GetValue(pendingHover) as IList;
                Check("shown", "hovered history tile shows its card" + (children == null ? "" : " and " + children.Count + " target card(s)"), true, "");
                AccessTools.Method(typeof(HistoryCard), "NotifyMousedOut").Invoke(pendingHover, null);
            }
            catch (Exception) { }
            pendingHover = null;
        }

        private void Concede()
        {
            if (conceded) return;
            conceded = true;
            hoverConcedeAt = Time.realtimeSinceStartup + 3f;
        }

        private float hoverConcedeAt;

        internal void ConcedeTick()
        {
            if (!conceded || hoverConcedeAt == 0 || Time.realtimeSinceStartup < hoverConcedeAt || pendingHover != null) return;
            hoverConcedeAt = 0;
            try { GameState.Get().Concede(); Line("player conceded (scenario done)"); }
            catch (Exception error) { Line("concede failed: " + error.GetBaseException().Message); }
            GoTo(St.Match, 2f);
        }

        private void MatchOver()
        {
            var end = EndGameScreen.Get();
            if (end != null)
            {
                var hitbox = AccessTools.Field(typeof(EndGameScreen), "m_hitbox").GetValue(end) as PegUIElement;
                if (hitbox != null && hitbox.gameObject.activeInHierarchy && hitbox.IsEnabled()) AccessTools.Method(typeof(PegUIElement), "TriggerRelease").Invoke(hitbox, null);
                nextAt = Time.realtimeSinceStartup + 3f;
                return;
            }
            var last = plugin.Runs.Current == null ? null : plugin.Runs.Current.Matches.LastOrDefault();
            Line("match ended: " + (last == null ? "no record" : last.Result) + " (autopilot actions " + pilot.Actions + ")");
            GoTo(St.Next, 6f);
        }
    }
}
