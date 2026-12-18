using DuelsRunState = SoloStoneMods.Duels.Core.RunState;

using System;

using System.Collections.Generic;

using System.Linq;

using System.Text.RegularExpressions;

using HarmonyLib;

using SoloStoneMods.Duels.Core;

using SoloStoneMods.Duels.Core.Opponents;

using UnityEngine;



namespace SoloStoneMods.Duels.Plugin

{

    /// <summary>

    /// Fallback run screens for clients without the native run widgets or with UI.OriginalScreens turned off.

    /// </summary>

    internal sealed class DuelsScreen

    {

        private static DuelsPlugin plugin;

        private static bool open;

        private string message = "";

        private bool confirmRetire;

        private Vector2 scrollPool, scrollDeck, scrollOverview;

        private string search = "";

        private int costFilter = -1;

        private readonly List<string> draft = new List<string>();

        private string draftRun;

        private bool nativeDeckEditor;

        private string recipeRun;

        private int recipeIndex, expansionIndex;

        private static readonly int[] RecipeSetIds = { 0, 0, 1858, 1892, 1776 };

        private List<StarterRecipe> recipes = new List<StarterRecipe>();

        private bool reopenAtHub;

        private float navigatedAt;

        private string pendingRewardHint = "";

        private GUIStyle title, header, body, small, cardName, cardText, button, bigButton, gold, box, tileStyle;

        private float styledFor;

        private Texture2D shade, panel, tile, tileSelected, veil;



        internal DuelsScreen(DuelsPlugin owner, Harmony harmony = null)

        {

            plugin = owner;

            var h = new Harmony(DuelsPlugin.Id + ".input");

            h.Patch(DuelsPlugin.Method(typeof(PegUI), "MouseInputUpdate"), prefix: DuelsPlugin.Patch(typeof(DuelsScreen), "AllowNativeInput"));

            h.Patch(DuelsPlugin.Method(typeof(InputManager), "Update"), prefix: DuelsPlugin.Patch(typeof(DuelsScreen), "AllowNativeInput"));

            h.Patch(DuelsPlugin.Method(typeof(InputManager), "HandleKeyboardInput"), prefix: DuelsPlugin.Patch(typeof(DuelsScreen), "BlockKeys"));

        }



        private static bool AllowNativeInput() { return !open; }



        private static bool BlockKeys(ref bool __result)

        {

            if (!open) return true;

            __result = false;

            return false;

        }



        internal bool IsOpen { get { return open; } }



        internal void OpenFromMenu()

        {

            if (!EnsureLoaded()) return;

            if (plugin.Entry != null && plugin.Entry.Open()) Close();

            else if (!SceneMgr.Get().IsTransitionNowOrPending() && !plugin.Match.Busy)

                DuelsPlugin.Notify("Duels", "Could not open the Duels scene. See BepInEx\\LogOutput.log.");

        }



        internal void OpenRunPage()

        {

            if (!EnsureLoaded() || plugin.Runs.Current == null) return;

            open = true;

            message = "";

            confirmRetire = false;

            DuelsPlugin.Log("fallback run screen opened at phase " + plugin.Runs.Current.Phase);

        }



        private static bool EnsureLoaded()

        {

            if (plugin.EnsureLoaded()) return true;

            DuelsPlugin.Notify("Duels", "Duels could not load: " + plugin.LoadError + "\nSee BepInEx\\LogOutput.log.");

            return false;

        }



        internal void Hide() { Close(); }



        internal void Dispose() { Close(); }



        /// <summary>Hands the run to the client's original Duels screens when UI.OriginalScreens is on (experimental).</summary>

        private void TryNative(string why)

        {

            if (plugin.Native != null && plugin.Native.Enter(why)) open = false;

        }



        internal void ReopenAfterAbort() { reopenAtHub = true; }



        internal void Tick()

        {

            CardArt.Pump();

            bool atHub = SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.HUB && !SceneMgr.Get().IsTransitioning();

            var box = Box.Get();

            bool hubReady = atHub && box != null && box.IsInStateWithButtons();

            if ((plugin.Match.ShowAfterMatch || reopenAtHub) && hubReady)

            {

                bool afterMatch = plugin.Match.ShowAfterMatch;

                plugin.Match.ShowAfterMatch = false;

                reopenAtHub = false;

                if (afterMatch && plugin.Native != null && plugin.EnsureLoaded() && plugin.Native.Enter("after the match")) return;

                // Retired on the play mat (or finished elsewhere): its end-of-run view on the original screens.

                var over = plugin.Runs == null ? null : plugin.Runs.Current;

                if (!afterMatch && over != null && over.IsOver && plugin.Native != null && plugin.EnsureLoaded() && plugin.Native.Enter("run over")) return;

                OpenRunPage();

            }

            else if (plugin.Match.ShowAfterMatch && plugin.Native != null && plugin.OriginalScreens.Value && SceneMgr.IsInitialized()

                && !SceneMgr.Get().IsTransitioning() && SceneMgr.Get().GetMode() != SceneMgr.Mode.GAMEPLAY

                && SceneMgr.Get().GetMode() != SceneMgr.Mode.HUB && Time.realtimeSinceStartup - navigatedAt > 3f)

            {

                // After a Duels match: straight back to the Duels lobby (play mat), wherever SoloStone left us.

                navigatedAt = Time.realtimeSinceStartup;

                if (plugin.Native.Enter("after the match")) plugin.Match.ShowAfterMatch = false;

            }

            else if ((plugin.Match.ShowAfterMatch || reopenAtHub) && SceneMgr.IsInitialized() && !SceneMgr.Get().IsTransitioning()

                && SceneMgr.Get().GetMode() == SceneMgr.Mode.TOURNAMENT && Time.realtimeSinceStartup - navigatedAt > 5f)

            {

                // SoloStone returns to the Play screen after a match; Duels lives on the main menu.

                navigatedAt = Time.realtimeSinceStartup;

                plugin.Match.NavigateHome();

            }

            if (open && nativeDeckEditor && !NativeDuelsDeck.Opened) Close();

            if (open && !atHub && !plugin.Match.Busy && !(nativeDeckEditor && NativeDuelsDeck.Opened)) Close();   // left the menu some other way

            if (open && Input.GetKeyDown(KeyCode.Escape))

            {

                if (plugin.Runs.Current != null && plugin.Runs.Current.Phase == RunPhase.HeroSelect) OpenFromMenu();

                else Close();

            }

        }



        private void Close()

        {

            open = false;

            nativeDeckEditor = false;

            confirmRetire = false;

        }



        // ---- drawing ---------------------------------------------------------------------------------------------------



        internal void Draw()

        {

            if (!open)

            {

                DrawNativeDeckButton();

                return;

            }

            GUI.depth = -1000;

            Styles();

            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), shade);

            float w = Mathf.Min(Screen.width * 0.94f, Screen.height * 1.9f), h = Screen.height * 0.92f;

            var area = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);

            var bg = DuelsArt.Get("keyart") ?? DuelsArt.Get("keyartMaterial");   // "background" is the play mat texture atlas, not a picture

            if (bg != null)

            {

                GUI.DrawTexture(area, bg, ScaleMode.ScaleAndCrop);

                GUI.DrawTexture(area, veil);

            }

            else GUI.DrawTexture(area, panel);

            GUILayout.BeginArea(new Rect(area.x + 24, area.y + 16, area.width - 48, area.height - 32));

            try { Page(); }

            catch (Exception error)

            {

                Label("Duels screen error: " + error.GetBaseException().Message, body);

                DuelsPlugin.Warn("screen: " + error);

                Close();

            }

            GUILayout.EndArea();

        }



        private void DrawNativeDeckButton()

        {

            if (!NativeDuelsDeck.Opened || plugin.Runs == null || plugin.Runs.Current == null

                || plugin.Runs.Current.Phase != RunPhase.DeckBuild) return;

            float scale = Screen.height / 1080f;

            var style = new GUIStyle(GUI.skin.button) { fontSize = Mathf.Max(12, (int)(20 * scale)), fontStyle = FontStyle.Bold };

            if (!GUI.Button(new Rect(Screen.width * 0.5f - 150 * scale, 12 * scale, 300 * scale, 46 * scale),

                "All Duels cards / Deck recipes", style)) return;

            var current = NativeDuelsDeck.CurrentDraft();

            if (current == null) return;

            draft.Clear();

            draft.AddRange(current.Select(c => c.Key));

            draftRun = plugin.Runs.Current.RunId;

            message = "";

            nativeDeckEditor = true;

            open = true;

        }



        private void DrawRecipes(DuelsRunState run)

        {

            if (recipeRun != run.RunId)

            {

                var archetypes = OpponentArchetype.Parse(OpponentGenerator.VirtualArchetypesTsv)

                    .Concat(ArchetypeProfileCatalog.Parse(OpponentGenerator.VirtualProfilesJson).Enabled)

                    .Concat(ArchetypeProfileCatalog.Parse(OpponentGenerator.VirtualHeroProfilesJson).Enabled);

                recipes = StarterRecipes.Build(plugin.Runs.Pool, run, plugin.Rules.StartingDeckSize, archetypes);

                recipeRun = run.RunId;

                recipeIndex = 0;

            }

            if (recipes.Count == 0) return;

            GUILayout.BeginHorizontal();

            if (Button("<", button, GUILayout.Width(45))) recipeIndex = (recipeIndex + recipes.Count - 1) % recipes.Count;

            Label(recipes[recipeIndex].Name + " (" + (recipeIndex + 1) + "/" + recipes.Count + ")", small);

            if (Button(">", button, GUILayout.Width(45))) recipeIndex = (recipeIndex + 1) % recipes.Count;

            if (Button("Use recipe", button, GUILayout.Width(130)))

            {

                draft.Clear();

                draft.AddRange(recipes[recipeIndex].Cards);

            }

            GUILayout.EndHorizontal();

        }



        private void Page()

        {

            var runs = plugin.Runs;

            var run = runs.Current;

            if (nativeDeckEditor) Label("Duels deck editor - changes apply when you confirm", header);

            else HeaderBar(run);

            if (plugin.Match.Busy) { GUILayout.FlexibleSpace(); Center(plugin.Match.Status, header); GUILayout.FlexibleSpace(); return; }

            if (run == null) { Close(); return; }

            if (run.IsOver) { EndOfRun(run); return; }

            switch (run.Phase)

            {

                case RunPhase.HeroSelect: HeroSelect(run); break;

                case RunPhase.PowerSelect: PowerSelect(run); break;

                case RunPhase.TreasureSelect: TreasureSelect(run); break;

                case RunPhase.DeckBuild: DeckBuild(run); break;

                case RunPhase.Reward: Reward(run); break;

                default: Overview(run); break;

            }

        }



        private void HeaderBar(DuelsRunState run)

        {

            GUILayout.BeginHorizontal();

            var icon = DuelsArt.Get("modeIcon");

            if (icon != null)

            {

                var r = GUILayoutUtility.GetRect(64, 64, box, GUILayout.Width(64), GUILayout.Height(64));

                GUI.DrawTexture(r, icon, ScaleMode.ScaleToFit);

            }

            Label(Glue("GLUE_PVPDR", "Duels").ToUpperInvariant(), title);

            GUILayout.FlexibleSpace();

            if (run != null && !run.IsOver && run.HeroName != null)

                Label(run.HeroName + "   " + Glue("GLUE_PVPDR_LABEL_VAULT_WINS", "Wins") + " " + run.Wins + "/" + plugin.Rules.MaxWins

                    + "   " + Glue("GLUE_PVPDR_LABEL_VAULT_LIVES", "Lives") + " " + Hearts(plugin.Rules.MaxLosses - run.Losses, plugin.Rules.MaxLosses)

                    + "   Health " + run.MaxHealth, header);

            GUILayout.FlexibleSpace();

            if (Button("Close  (Esc)", button, GUILayout.Width(180))) Close();

            GUILayout.EndHorizontal();

            if (message.Length > 0) Label(message, gold);

            GUILayout.Space(6);

        }



        private static string Hearts(int left, int total)

        {

            return new string('♥', Math.Max(0, left)) + new string('♡', Math.Max(0, total - left));

        }



        // ---- end of run ----------------------------------------------------------------------------------------------



        /// <summary>Fallback only (original screens off or unavailable): the same end-of-run text as the native view.</summary>

        private void EndOfRun(DuelsRunState run)

        {

            string head, text;

            NativeDuelsUI.EndOfRunText(run, plugin.Rules.MaxWins, plugin.Rules.MaxLosses, out head, out text);

            GUILayout.FlexibleSpace();

            Center(head, title);

            Center(text, header);

            Center(run.HeroName + " • " + run.Wins + "-" + run.Losses, body);

            GUILayout.Space(20);

            GUILayout.BeginHorizontal(); GUILayout.FlexibleSpace();

            if (Button("Back to Duels", bigButton, GUILayout.Width(300), GUILayout.Height(64)))

            {

                plugin.Runs.ClearFinished();

                OpenFromMenu();

            }

            GUILayout.FlexibleSpace(); GUILayout.EndHorizontal();

            GUILayout.FlexibleSpace();

        }



        // ---- loadout -------------------------------------------------------------------------------------------------



        private void HeroSelect(DuelsRunState run)

        {

            Label("Choose your hero (" + plugin.Runs.HeroRoster().Count + " available)", header);

            HeroGrid(plugin.Runs.HeroRoster(), id =>

            {

                var hero = plugin.Catalog.Hero(id);

                return hero == null ? "" : string.Join(" / ", plugin.Runs.HeroClasses(id).Select(Pretty).ToArray()) + "\n"

                    + "Hero Powers: " + string.Join(", ", hero.Powers.Select(p => CardTitle(p) + (plugin.Content.IsPlayable(p) ? "" : " (soon)")).ToArray())

                    + "\nTreasures: " + string.Join(", ", hero.Treasures.Select(p => CardTitle(p) + (plugin.Content.IsPlayable(p) ? "" : " (soon)")).ToArray());

            }, id => { plugin.Runs.ChooseHero(id); });

            BackRow(false);

        }



        private void PowerSelect(DuelsRunState run)

        {

            Label("Choose a Hero Power", header);

            CardRow(run.PowerOffer, null, id => plugin.Runs.ChoosePower(id));

            HiddenNote(plugin.Catalog.Hero(run.HeroCardId).Powers, run.PowerOffer);

            BackRow(true);

        }



        private void TreasureSelect(DuelsRunState run)

        {

            Label("Choose a Signature Treasure — it starts in your deck", header);

            CardRow(run.TreasureOffer, null, id => plugin.Runs.ChooseSignatureTreasure(id));

            HiddenNote(plugin.Catalog.Hero(run.HeroCardId).Treasures, run.TreasureOffer);

            BackRow(true);

        }



        private void HiddenNote(IList<string> all, IList<string> offered)

        {

            var hidden = all.Where(id => !offered.Contains(id)).ToList();

            if (hidden.Count > 0)

                Label("Not yet restored (not scripted and tested): " + string.Join(", ", hidden.Select(CardTitle).ToArray()), small);

        }



        private void BackRow(bool back)

        {

            GUILayout.FlexibleSpace();

            GUILayout.BeginHorizontal();

            if (Button("Back", button, GUILayout.Width(160)))

            {

                if (back) plugin.Runs.Back();

                else OpenFromMenu();

            }

            GUILayout.FlexibleSpace();

            RetireButton();

            GUILayout.EndHorizontal();

        }



        // ---- deck --------------------------------------------------------------------------------------------------------



        private void DeckBuild(DuelsRunState run)

        {

            if (draftRun != run.RunId) { draft.Clear(); draftRun = run.RunId; }

            var eligible = plugin.Runs.Pool.EligibleSingles(run.HeroClasses);

            Label(Glue("GLUE_PVPDR_BUILD_DECK", "Build Deck") + " — " + plugin.Rules.StartingDeckSize + " different cards from the Duels pool ("

                + string.Join("/", run.HeroClasses.Select(Pretty).ToArray()) + " + Neutral). Your Signature Treasure "

                + CardTitle(run.SignatureTreasureId) + " is added as card 16.", body);

            GUILayout.BeginHorizontal();

            Label("Search", small, GUILayout.Width(70));

            search = GUILayout.TextField(search, box, GUILayout.Width(220));

            string[] costs = { "All", "0-1", "2", "3", "4", "5", "6", "7+" };

            for (int i = 0; i < costs.Length; i++)

                if (Toggle(costFilter == i - 1, costs[i], button, GUILayout.Width(64))) costFilter = i - 1;

            GUILayout.EndHorizontal();

            string[] sets = { "All sets", "Standard", "TITANS", "Badlands", "March" };

            GUILayout.BeginHorizontal();

            for (int i = 0; i < sets.Length; i++)

                if (Toggle(expansionIndex == i, sets[i], button, GUILayout.Width(105))) expansionIndex = i;

            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();

            // pool

            GUILayout.BeginVertical(GUILayout.Width(Screen.width * 0.52f));

            scrollPool = GUILayout.BeginScrollView(scrollPool);

            foreach (var c in eligible)

            {

                var extra = SoloStoneMods.Duels.Engine.ExtraSets.Admitted.Contains(c.Id);

                if (expansionIndex == 1 && extra) continue;

                if (expansionIndex >= 2 && (!extra || (int)SabberStoneCore.Model.Cards.FromId(c.Id).Set != RecipeSetIds[expansionIndex])) continue;

                if (search.Length > 0 && c.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0

                    && c.Id.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;

                if (costFilter == 0 && c.Cost > 1) continue;

                if (costFilter > 0 && costFilter < 6 && c.Cost != costFilter + 1) continue;

                if (costFilter == 6 && c.Cost < 7) continue;

                bool taken = draft.Contains(c.Id);

                GUI.enabled = !taken && draft.Count < plugin.Rules.StartingDeckSize;

                if (Button("(" + c.Cost + ")  " + c.Name + "   — " + Pretty(c.Type) + (c.Class == "NEUTRAL" ? "" : ", " + Pretty(c.Class)) + "   " + Clean(c.Text),

                    cardText, GUILayout.Height(34)))

                    draft.Add(c.Id);

                GUI.enabled = true;

            }

            GUILayout.EndScrollView();

            GUILayout.EndVertical();

            // deck

            GUILayout.BeginVertical();

            Label(Glue("GLUE_PVPDR_DECK_TRAY_HEADER", "Duels Deck") + "  " + draft.Count + "/" + plugin.Rules.StartingDeckSize, header);

            scrollDeck = GUILayout.BeginScrollView(scrollDeck);

            foreach (var id in draft.OrderBy(i => plugin.Runs.Pool.Get(i) == null ? 0 : plugin.Runs.Pool.Get(i).Cost).ToList())

            {

                var c = plugin.Runs.Pool.Get(id);

                if (Button((c == null ? CardTitle(id) : "(" + c.Cost + ")  " + c.Name) + "   ✕", cardText, GUILayout.Height(30))) draft.Remove(id);

            }

            Label("+ " + CardTitle(run.SignatureTreasureId) + " (Signature Treasure)", gold);

            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();

            if (Button("Suggest", button)) Suggest(run, eligible);

            if (Button("Clear", button)) draft.Clear();

            GUILayout.EndHorizontal();

            DrawRecipes(run);

            var problems = plugin.Runs.ValidateDeck(draft);

            GUI.enabled = problems.Count == 0;

            if (Button(Glue("GLUE_PVPDR_LOCK_IN", "Confirm Deck"), bigButton, GUILayout.Height(60)))

            {

                if (nativeDeckEditor)

                {

                    NativeDuelsDeck.ConfirmSelection(new List<string>(draft));

                    Close();

                }

                else

                {

                    plugin.Runs.ConfirmDeck(new List<string>(draft));

                    message = "Deck locked in. " + Glue("GLUE_PVPDR_LOCK_IN_DESC", "").Replace("Have you finished building your Duels Deck? ", "");

                    TryNative("deck confirmed");

                }

            }

            GUI.enabled = true;

            if (problems.Count > 0 && draft.Count == plugin.Rules.StartingDeckSize) Label(problems[0], small);

            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();

            if (nativeDeckEditor)

            {

                if (Button("Return to native editor", button, GUILayout.Width(230))) Close();

            }

            else

            {

                if (Button("Back", button, GUILayout.Width(160))) plugin.Runs.Back();

                GUILayout.FlexibleSpace();

                RetireButton();

            }

            GUILayout.EndHorizontal();

        }



        internal void AutoSuggestDeck()

        {

            var run = plugin.Runs.Current;

            if (run == null || run.Phase != RunPhase.DeckBuild) return;

            if (draftRun != run.RunId) { draft.Clear(); draftRun = run.RunId; }

            if (draft.Count < plugin.Rules.StartingDeckSize) Suggest(run, plugin.Runs.Pool.EligibleSingles(run.HeroClasses));

        }



        internal void AutoConfirmDeck()

        {

            var run = plugin.Runs.Current;

            if (run == null || run.Phase != RunPhase.DeckBuild || plugin.Runs.ValidateDeck(draft).Count > 0) return;

            plugin.Runs.ConfirmDeck(new List<string>(draft));

        }



        /// <summary>The Play button's action (also used by the auto-test).</summary>

        internal bool AutoPlay()

        {

            var setup = plugin.Runs.PrepareMatch();

            return plugin.Match.Start(setup);

        }



        private void Suggest(DuelsRunState run, List<PoolCard> eligible)

        {

            var rng = DuelsRandom.For(run.Seed, "suggest", draft.Count + (int)(Time.realtimeSinceStartup * 10));

            var rest = eligible.Where(c => !draft.Contains(c.Id)).ToList();

            var picks = rng.WeightedDistinct(rest, c => c.Cost <= 2 ? 1.3 : c.Cost <= 5 ? 1.0 : 0.45, plugin.Rules.StartingDeckSize - draft.Count);

            draft.AddRange(picks.Select(c => c.Id));

        }



        // ---- overview / match ----------------------------------------------------------------------------------------



        private void Overview(DuelsRunState run)

        {

            GUILayout.BeginHorizontal();

            GUILayout.BeginVertical(GUILayout.Width(Screen.width * 0.3f));

            CardTile(run.HeroCardId, run.HeroName, null, false, 200, 260);

            Label("Hero Power", header);

            CardLine(run.HeroPowerId);

            Label("Signature Treasure", header);

            CardLine(run.SignatureTreasureId);

            if (run.PassiveTreasures.Count + run.ActiveTreasures.Count > 0)

            {

                Label("Treasures", header);

                foreach (var id in run.PassiveTreasures.Concat(run.ActiveTreasures)) CardLine(id);

            }

            GUILayout.EndVertical();

            GUILayout.BeginVertical();

            Label("Record " + run.Wins + "-" + run.Losses + "   •   next match " + (run.MatchNumber + 1) + "   •   starting health " + run.MaxHealth, header);

            var lastMatch = run.Matches.LastOrDefault();

            if (lastMatch != null && lastMatch.Result == "INTERRUPTED")

                Label("Your last match was interrupted (" + lastMatch.Reason + "). It was not counted. Press Play to replay the same match.", gold);

            if (run.NextOpponent != null)

                Label("Next opponent: " + run.NextOpponent.Name + " (" + Pretty(run.NextOpponent.Class) + ", " + run.NextOpponent.Deck.Count

                    + " cards, " + run.NextOpponent.Health + " health)", body);

            Label("Deck (" + (run.Deck.Count + 1 + run.ActiveTreasures.Count) + " cards)", header);

            scrollOverview = GUILayout.BeginScrollView(scrollOverview);

            foreach (var g in run.Deck.GroupBy(i => i).OrderBy(gr => plugin.Runs.Pool.Get(gr.Key) == null ? 99 : plugin.Runs.Pool.Get(gr.Key).Cost).ThenBy(gr => plugin.Runs.Pool.Get(gr.Key) == null ? gr.Key : plugin.Runs.Pool.Get(gr.Key).Name))

            {

                var c = plugin.Runs.Pool.Get(g.Key);

                Label(c == null ? g.Key + " (Fabled companion)" : "(" + c.Cost + ")  " + c.Name + (g.Count() > 1 ? "  ×" + g.Count() : ""), body);

            }

            GUILayout.EndScrollView();

            GUILayout.Space(8);

            GUILayout.BeginHorizontal();

            GUILayout.FlexibleSpace();

            if (Button("Play", bigButton, GUILayout.Width(280), GUILayout.Height(72)))

            {

                if (AutoPlay()) { message = ""; }

            }

            GUILayout.FlexibleSpace();

            GUILayout.EndHorizontal();

            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();

            GUILayout.FlexibleSpace();

            RetireButton();

            GUILayout.EndHorizontal();

        }



        private void Reward(DuelsRunState run)

        {

            var offer = plugin.Runs.CurrentOffer;

            var last = run.Matches.LastOrDefault();

            Label((last == null ? "" : (last.Result == "WON" ? "Victory! " : "Defeat. ")) + "Reward after round " + offer.Round

                + (offer.Kind == "Bucket" ? " — choose a card bucket to add to your deck" : " — choose a " + offer.Kind + " Treasure"), header);

            if (offer.Kind == "Bucket")

            {

                GUILayout.BeginHorizontal();

                for (int i = 0; i < offer.Buckets.Count; i++)

                {

                    var b = offer.Buckets[i];

                    GUILayout.BeginVertical(box, GUILayout.Width((Screen.width * 0.86f) / offer.Buckets.Count));

                    Label(b.Title, header);

                    if (b.Cards.Count == 0) Label("Empty bucket: no cards. Take it to keep your deck as it is.", body);   // 0.25, intentional

                    foreach (var id in b.Cards) CardTile(id, null, null, false, 150, 120);

                    if (Button("Take " + b.Title, bigButton, GUILayout.Height(56)))

                    {

                        plugin.Runs.ChooseReward(i);

                        message = b.Cards.Count == 0 ? "Empty bucket taken: no cards added."

                            : "Added " + string.Join(", ", b.Cards.Select(c => { var pc = plugin.Runs.Pool.Get(c); return pc == null ? c : pc.Name; }).ToArray()) + ".";

                    }

                    GUILayout.EndVertical();

                }

                GUILayout.EndHorizontal();

            }

            else

            {

                int chosen = -1;

                CardRow(offer.Treasures, null, id => { chosen = offer.Treasures.IndexOf(id); });

                if (chosen >= 0) plugin.Runs.ChooseReward(chosen);

            }

            GUILayout.FlexibleSpace();

        }



        private void RetireButton()

        {

            if (!confirmRetire)

            {

                if (Button("Retire run", button, GUILayout.Width(180))) confirmRetire = true;

                return;

            }

            Label("Retire this run? It ends now and goes to history.", gold);

            if (Button("Yes, retire", button, GUILayout.Width(160))) { plugin.Runs.Abandon(RetireOrigin.PluginScreen); confirmRetire = false; }

            if (Button("Keep playing", button, GUILayout.Width(160))) confirmRetire = false;

        }



        // ---- card widgets ------------------------------------------------------------------------------------------------



        private Vector2 scrollHeroes;



        /// <summary>0.15: every playable hero in a scrollable grid that wraps to the window width (any roster size).</summary>

        private void HeroGrid(IList<string> ids, Func<string, string> extra, Action<string> pick)

        {

            float scale = Screen.height / 1080f;

            int perRow = Math.Max(1, (int)((Screen.width - 80 * scale) / ((230 + 16) * scale)));

            string picked = null;

            scrollHeroes = GUILayout.BeginScrollView(scrollHeroes, GUILayout.Height(Screen.height * 0.72f));

            for (int start = 0; start < ids.Count; start += perRow)

            {

                GUILayout.BeginHorizontal();

                GUILayout.FlexibleSpace();

                foreach (var id in ids.Skip(start).Take(perRow))

                    if (CardTile(id, null, extra == null ? null : extra(id), true, 230, 330)) picked = id;

                GUILayout.FlexibleSpace();

                GUILayout.EndHorizontal();

            }

            GUILayout.EndScrollView();

            if (picked != null) pick(picked);

        }



        private void CardRow(IList<string> ids, Func<string, string> extra, Action<string> pick)

        {

            GUILayout.BeginHorizontal();

            GUILayout.FlexibleSpace();

            string picked = null;

            foreach (var id in ids)

                if (CardTile(id, null, extra == null ? null : extra(id), true, 230, 330)) picked = id;

            GUILayout.FlexibleSpace();

            GUILayout.EndHorizontal();

            if (picked != null) pick(picked);

        }



        /// <summary>Portrait + name + cost/type + text. Returns true when clicked (clickable tiles only).</summary>

        private bool CardTile(string id, string nameOverride, string extra, bool clickable, float width, float portrait)

        {

            float scale = Screen.height / 1080f;

            width *= scale; portrait *= scale;

            bool clicked = false;

            GUILayout.BeginVertical(tileStyle, GUILayout.Width(width));

            var tex = CardArt.Get(id);

            var rect = GUILayoutUtility.GetRect(width - 12, portrait * 0.62f, box);

            if (tex != null) GUI.DrawTexture(rect, tex, ScaleMode.ScaleAndCrop);

            else GUI.Box(rect, "", box);

            Label(nameOverride ?? CardTitle(id), cardName);

            Label(CardSubtitle(id), small);

            Label(Clean(CardTextOf(id)), cardText);

            if (extra != null) Label(extra, small);

            if (clickable && Button("Choose", button)) clicked = true;

            GUILayout.EndVertical();

            return clicked;

        }



        private void CardLine(string id)

        {

            Label(CardTitle(id) + "  " + CardSubtitle(id) + " — " + Clean(CardTextOf(id)), cardText);

        }



        private string CardTitle(string id)

        {

            var c = plugin.Catalog.Card(id);

            if (c != null) return c.Name;

            var p = plugin.Runs == null ? null : plugin.Runs.Pool.Get(id);

            return p != null ? p.Name : id;

        }



        private string CardTextOf(string id)

        {

            var c = plugin.Catalog.Card(id);

            if (c != null) return c.Text ?? "";

            var p = plugin.Runs.Pool.Get(id);

            return p != null ? p.Text ?? "" : "";

        }



        private string CardSubtitle(string id)

        {

            var c = plugin.Catalog.Card(id);

            if (c != null)

            {

                string type = c.CardType == 3 ? "Hero" : c.CardType == 4 ? "Minion" : c.CardType == 5 ? "Spell" : c.CardType == 7 ? "Weapon" : c.CardType == 10 ? "Hero Power" : "Card";

                return c.CardType == 3 ? type + " • " + plugin.Rules.CapHealth(plugin.Rules.StartingHealth) + " health" : "(" + c.Cost + ") " + type

                    + (c.CardType == 4 || c.CardType == 7 ? " " + c.Tag(47) + "/" + (c.Tag(45)) : "");

            }

            var p = plugin.Runs.Pool.Get(id);

            return p == null ? "" : "(" + p.Cost + ") " + Pretty(p.Type) + " • " + Pretty(p.Rarity);

        }



        private static readonly Regex Plural = new Regex(@"\|4\(([^,]*),\s*([^)]*)\)");



        internal static string Clean(string text)

        {

            if (string.IsNullOrEmpty(text)) return "";

            string t = text.Replace("[x]", "").Replace("\n", " ");

            t = Regex.Replace(t, "<[^>]+>", "");   // rich text is not available in the stripped IMGUI build

            t = Plural.Replace(t, "$2");

            t = Regex.Replace(t, @"[\$#](\d+)", "$1");

            t = t.Replace("@", "X");

            return t.Trim();

        }



        private static string Pretty(string upper)

        {

            if (string.IsNullOrEmpty(upper)) return "";

            switch (upper)

            {

                case "DEATHKNIGHT": return "Death Knight";

                case "DEMONHUNTER": return "Demon Hunter";

            }

            return upper.Substring(0, 1) + upper.Substring(1).ToLowerInvariant().Replace('_', ' ');

        }



        internal static string Glue(string key, string fallback)

        {

            try

            {

                string s = GameStrings.Get(key);

                if (!string.IsNullOrEmpty(s) && s != key) return s;

            }

            catch (Exception) { }

            return fallback;

        }



        private static void Center(string text, GUIStyle style)

        {

            GUILayout.BeginHorizontal(); GUILayout.FlexibleSpace(); Label(text, style); GUILayout.FlexibleSpace(); GUILayout.EndHorizontal();

        }



        // ---- IMGUI wrappers (the client's IMGUI module is code-stripped: only GUIContent+GUIStyle overloads exist) ----



        private static void Label(string text, GUIStyle style, params GUILayoutOption[] options)

        {

            GUILayout.Label(new GUIContent(text ?? ""), style, options);

        }



        private static bool Button(string text, GUIStyle style, params GUILayoutOption[] options)

        {

            return GUILayout.Button(new GUIContent(text ?? ""), style, options);

        }



        private static bool Toggle(bool value, string text, GUIStyle style, params GUILayoutOption[] options)

        {

            return GUILayout.Toggle(value, new GUIContent(text ?? ""), style, options);

        }



        // ---- styles ------------------------------------------------------------------------------------------------------



        private static Texture2D Solid(Color c)

        {

            var t = new Texture2D(1, 1);

            t.SetPixel(0, 0, c);

            t.Apply();

            return t;

        }



        private void Styles()

        {

            float s = Mathf.Max(0.7f, Screen.height / 1080f);

            if (title != null && Mathf.Approximately(styledFor, s)) return;

            styledFor = s;

            shade = Solid(new Color(0.02f, 0.01f, 0.03f, 0.82f));

            panel = Solid(new Color(0.16f, 0.10f, 0.20f, 0.97f));      // Duels purple

            veil = Solid(new Color(0.06f, 0.03f, 0.08f, 0.62f));       // keeps text readable over the original art

            tile = Solid(new Color(0.26f, 0.18f, 0.30f, 1f));

            tileSelected = Solid(new Color(0.45f, 0.33f, 0.12f, 1f));

            var goldColor = new Color(1f, 0.82f, 0.36f);

            title = new GUIStyle(GUI.skin.label) { fontSize = (int)(46 * s), fontStyle = FontStyle.Bold };

            title.normal.textColor = goldColor;

            header = new GUIStyle(GUI.skin.label) { fontSize = (int)(24 * s), fontStyle = FontStyle.Bold, wordWrap = true };

            header.normal.textColor = new Color(0.98f, 0.93f, 0.82f);

            body = new GUIStyle(GUI.skin.label) { fontSize = (int)(19 * s), wordWrap = true };

            body.normal.textColor = new Color(0.92f, 0.88f, 0.8f);

            small = new GUIStyle(body) { fontSize = (int)(16 * s) };

            small.normal.textColor = new Color(0.78f, 0.74f, 0.68f);

            gold = new GUIStyle(body) { fontStyle = FontStyle.Bold };

            gold.normal.textColor = goldColor;

            cardName = new GUIStyle(header) { fontSize = (int)(21 * s), alignment = TextAnchor.MiddleCenter };

            cardName.normal.textColor = goldColor;

            cardText = new GUIStyle(GUI.skin.button) { fontSize = (int)(16 * s), wordWrap = true, alignment = TextAnchor.MiddleLeft };

            cardText.normal.textColor = new Color(0.95f, 0.92f, 0.86f);

            button = new GUIStyle(GUI.skin.button) { fontSize = (int)(19 * s), fontStyle = FontStyle.Bold };

            bigButton = new GUIStyle(button) { fontSize = (int)(26 * s) };

            bigButton.normal.textColor = goldColor;

            box = new GUIStyle(GUI.skin.box);

            tileStyle = new GUIStyle(GUI.skin.box);

            tileStyle.normal.background = tile;

            tileStyle.padding = new RectOffset(6, 6, 6, 6);

        }

    }

}

