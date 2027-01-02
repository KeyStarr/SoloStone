using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Controller support for matches. The client takes its mouse from a list of input sources (InputCollection); this puts one more at the
// front that answers only while a pad is in use. Everything after that is the client's own: hovering, picking a card up, targeting,
// dropping it and what is legal. In a match the D-pad moves the pointer from card to card (PadLogic); everywhere the right stick moves
// it freely, A is the left button and Menu is Escape. Moving the real mouse takes over again at once. With no pad it does nothing.
internal static class NativePad
{
    private static ManualLogSource log;
    private static ConfigEntry<bool> setting;
    private static bool ready, active, found;
    private static int frame = -1;
    private static readonly PadDriver driver = new PadDriver();
    private static readonly List<PadTarget> targets = new List<PadTarget>(40);
    private static readonly List<Collider> colliders = new List<Collider>(40);
    private static readonly List<Actor> actors = new List<Actor>(40); // The card at each target, for its glow.
    private static bool glowing;
    private static string packDone;
    private static int errors;
    private static float lastError = -60;
    private static Vector3 mouse;
    private static bool inMatch, dialog;
    private static PadMode mode;
    // Where on a crowded hand card to point, as an offset from its middle.
    private static string aimKey;
    private static Vector2 aim;
    private static int aimAgain;

    internal static void Initialize(Harmony harmony, ManualLogSource logger, ConfigFile file)
    {
        log = logger;
        setting = file.Bind("Controller", "Enabled", true,
            "Play with a controller (XInput), in matches and in the menus. On a Steam Deck also choose Steam's Gamepad layout for SoloStone.");
        if (!setting.Value) return;
        try
        {
            var inputs = AccessTools.Field(typeof(InputCollection), "m_Inputs")?.GetValue(null) as IList;
            if (inputs == null) throw new MissingFieldException("InputCollection", "m_Inputs");
            PadGlow.Initialize(harmony);
            driver.Scroll = PadMenu.Leave; driver.Use = Use;
            driver.Confirm = PadMenu.Main;
            // Never on Concede or Quit.
            driver.Begin = () => MenuOpen() ? PadMenu.Named("OptionsButton") : null;
            inputs.Insert(0, new Source());
            ready = true;
        }
        catch (Exception error) { log.LogWarning("CONTROLLER unavailable: " + error.Message); }
    }

    // Once per frame, by whichever part of the client asks for input first, so every part sees the same answer all frame.
    internal static void Tick()
    {
        if (!ready || frame == Time.frameCount) return;
        frame = Time.frameCount;
        try
        {
#if !SOLOSTONE_RELEASE
            long began = System.Diagnostics.Stopwatch.GetTimestamp(), memory = GC.GetTotalMemory(false);
#endif
            Advance();
#if !SOLOSTONE_RELEASE
            Cost(System.Diagnostics.Stopwatch.GetTimestamp() - began, GC.GetTotalMemory(false) - memory);
            if (active) Trace();
#endif
        }
        catch (Exception error)
        {
            // One bad frame, such as a button gone while it was being read, is let go; the next press starts again. Several in a row are not.
            errors = Time.realtimeSinceStartup - lastError < 10 ? errors + 1 : 1; lastError = Time.realtimeSinceStartup;
            ready = errors < 5;
            try { PadMenu.Reset(); SetActive(false); } catch (Exception) { ready = false; }
            log.LogWarning((ready ? "CONTROLLER error: " : "CONTROLLER off for the session: ") + error);
        }
    }

    private static void Advance()
    {
        float now = Time.realtimeSinceStartup;
        bool connected = Read(now, out PadState pad);
        if (connected && !found) { found = true; log.LogInfo("CONTROLLER found"); }
        Vector3 real = Input.mousePosition;
        bool moved = (real - mouse).sqrMagnitude > 16f || Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
        mouse = real;
        if (!active)
        {
            if (!connected || !pad.Any) return;
            driver.Start(Mathf.Clamp(real.x, 1, Screen.width - 2), Mathf.Clamp(real.y, 1, Screen.height - 2));
            SetActive(true);
        }
        else if ((moved && !pad.Any) || !connected)
        {
            // A button that is down is let go first, or the client would hold the card until the next click.
            driver.LetGo();
            if (!driver.Mouse.Busy) { SetActive(false); return; }
            pad = default(PadState);
        }
        // The client shows its cursor again whenever it changes the picture of it (and leaves no way to ask).
        Cursor.visible = false;
        mode = Collect();
        if (mode == PadMode.Menu) PadMenu.Collect(targets, now, driver.Focus, driver.Focus == null || PadLogic.Find(targets, driver.Focus) < 0 ? 3f : 1f);
        else PadMenu.Reset();
        if (mode == PadMode.Menu) while (actors.Count < targets.Count) { actors.Add(null); colliders.Add(null); }
        driver.Frame(pad, mode, targets, inMatch && !dialog && mode != PadMode.Menu, now, Time.unscaledDeltaTime, Screen.width, Screen.height);
        // An opened pack is left only by its Done button, which comes up among the cards once all are turned.
        string done = mode == PadMode.Menu ? PadMenu.Named("PackOpeningDoneButton") : null;
        if (done != packDone) { packDone = done; if (done != null && !driver.Free) driver.Go(targets, done, false); }
        if (driver.Back) Back();
        if (driver.Main) driver.Go(targets, PadMenu.Main(), true);
        if (driver.Page != 0) PadMenu.Page(driver.Focus, driver.Page);
        int at = driver.Free || driver.Down ? -1 : PadLogic.Find(targets, driver.Focus);
        if (at >= 0 && mode == PadMode.Menu) actors[at] = CardAt(driver.Focus);
        glowing = PadGlow.Show(at < 0 ? null : actors[at], now);
        PegUIElement button = null; float grow = .16f;
        if (at >= 0 && !glowing && mode == PadMode.Menu)
        {
            // By a few pixels, whatever its size; "click anywhere" stays as it is.
            if (PadMenu.Area(driver.Focus, out Rect area)) { button = PadMenu.Element(driver.Focus); grow = Mathf.Clamp(.03f * Screen.height / Mathf.Max(1f, Mathf.Max(area.width, area.height)), .03f, .16f); }
        }
        else if (at >= 0 && actors[at] == null && colliders[at] != null) button = colliders[at].GetComponent<NormalButton>();
        glowing |= PadGlow.Show(button, grow, now);
        PadGlow.Hold(driver.EndTurnProgress);
    }

    private static void SetActive(bool value)
    {
        if (active == value) return;
        active = value; aimKey = null;
        if (!value) { PadMenu.Reset(); PadGlow.Clear(); glowing = false; }
        Cursor.visible = !value;
        log.LogInfo("CONTROLLER active=" + value);
    }

    private static bool Read(float now, out PadState pad)
    {
#if !SOLOSTONE_RELEASE
        if (ReadScript(out pad)) return true;
#endif
        if (!Application.isFocused) { pad = default(PadState); return active; }
        return PadDevice.Read(now, out pad);
    }

    private static PadMode Collect()
    {
        targets.Clear(); colliders.Clear(); actors.Clear();
        var scene = SceneMgr.IsInitialized() ? SceneMgr.Get() : null;
        var game = GameState.Get(); var input = InputManager.Get();
        inMatch = scene != null && scene.GetMode() == SceneMgr.Mode.GAMEPLAY && game != null && input != null;
        dialog = UniversalInputManager.Get()?.IsDialogActive() != false;
        if (!inMatch || dialog || game.IsGameOver() || MenuOpen()) return scene != null && !scene.IsTransitioning() ? PadMode.Menu : PadMode.Pointer;
        if (Camera.main == null) return PadMode.Pointer;
        var mine = game.GetFriendlySidePlayer(); var theirs = game.GetOpposingSidePlayer();
        if (mine == null || theirs == null) return PadMode.Pointer;

        if (game.IsMulliganManagerActive())
        {
            if (game.IsInChoiceMode()) AddChoices(game);
            Add("confirm", PadRow.Extra, MulliganManager.Get()?.GetMulliganButton()?.GetComponent<Collider>(), true);
            return PadMode.Choice;
        }

        var held = input.GetHeldCard();
        bool targeting = game.IsInTargetMode() || game.IsInReverseTargetMode();
        var choice = game.IsInChoiceMode() ? game.GetFriendlyEntityChoices() : null;
        if (choice != null && choice.ChoiceType == CHOICE_TYPE.TARGET)
        {
            AddBoard(game, mine, theirs, card => game.IsChoice(card.GetEntity()));
            if (targets.Count > 0) return PadMode.Target;
        }
        if (choice != null || game.IsInSubOptionMode())
        {
            AddChoices(game);
            var manager = ChoiceCardMgr.Get();
            if (choice != null && manager != null)
            {
                Add("choice-confirm", PadRow.Extra, ConfirmButton(manager)?.GetComponent<Collider>(), true);
                Add("choice-toggle", PadRow.Extra, manager.GetToggleButton()?.GetComponent<Collider>(), true);
            }
            if (targets.Count > 0) return PadMode.Choice;
        }
        if (targeting)
        {
            AddBoard(game, mine, theirs, card => game.IsValidOptionTarget(card.GetEntity(), true));
            if (held != null) AddDeckAction(held);
            if (targets.Count > 0) return PadMode.Target;
        }
        if (held != null)
        {
            AddPlaces(held, mine);
            return PadMode.Place;
        }
        AddBoard(game, mine, theirs, null);
        if (game.IsFriendlySidePlayerTurn()) Add(PadLogic.EndTurnKey, PadRow.EndTurn, EndTurnButton.Get()?.GetComponent<Collider>(), true);
        return PadMode.Browse;
    }

    // A pack is opened by dragging it to the middle.
    private static bool Use(string key)
    {
        if (!(PadMenu.Element(key) is UnopenedPack)) return false;
        driver.Mouse.Drag(Screen.width * .575f, Screen.height * .5f);
        return true;
    }

    // B in the menus. Escape only closes what it opened (the game menu and dialogs); a screen is left the way its Back button does it.
    private static void Back()
    {
        string cancel = PadMenu.Cancel();
        if (cancel != null) driver.Go(targets, cancel, true);
        else if (MenuOpen() || dialog) driver.Escape();
        else if (packDone != null) driver.Go(targets, packDone, true);
        else if (Navigation.CanGoBack) Navigation.GoBack();
        else if (inMatch) driver.Escape();
    }

    private static bool MenuOpen() => GameMenu.Get()?.IsShown() == true || OptionsMenu.Get()?.IsShown() == true;

    // A card in the collection, a pack or a draft has the same glow as one in a match.
    private static Actor CardAt(string key) { var element = PadMenu.Element(key); return element is CollectionCardVisual card ? card.GetActor() : null; }

    private static readonly System.Reflection.FieldInfo ConfirmField = AccessTools.Field(typeof(ChoiceCardMgr), "m_confirmChoiceButton");
    private static NormalButton ConfirmButton(ChoiceCardMgr manager) => ConfirmField?.GetValue(manager) as NormalButton;

    // Discover, Choose One and the starting hand.
    private static void AddChoices(GameState game)
    {
        List<Card> cards = game.IsMulliganManagerActive() ? null : ChoiceCardMgr.Get()?.GetFriendlyCards();
        if (cards != null) { foreach (Card card in cards) AddCard(card, PadRow.Board); return; }
        var choice = game.GetFriendlyEntityChoices();
        if (choice?.Entities == null) return;
        foreach (int id in choice.Entities) AddCard(game.GetEntity(id)?.GetCard(), PadRow.Board);
    }

    private static void AddBoard(GameState game, Player mine, Player theirs, Func<Card, bool> only)
    {
        void One(Card card, PadRow row, string key = null) { if (card != null && card.GetEntity() != null && (only == null || only(card))) AddCard(card, row, key); }
        One(theirs.GetWeaponCard(), PadRow.EnemyHero); One(theirs.GetHeroCard(), PadRow.EnemyHero); One(theirs.GetHeroPowerCard(), PadRow.EnemyHero);
        foreach (Card card in theirs.GetBattlefieldZone().GetCards()) One(card, PadRow.EnemyBoard);
        foreach (Card card in mine.GetBattlefieldZone().GetCards()) One(card, PadRow.Board);
        One(mine.GetWeaponCard(), PadRow.Hero); One(mine.GetHeroCard(), PadRow.Hero); One(mine.GetHeroPowerCard(), PadRow.Hero, PadLogic.HeroPowerKey);
        var hand = mine.GetHandZone();
        var cards = hand.GetCards();
        for (int i = 0; i < cards.Count; i++)
            if (cards[i] != null && cards[i].GetEntity() != null && (only == null || only(cards[i]))) AddHand(hand, cards[i], i);
    }

    private static void AddHand(ZoneHand hand, Card card, int number)
    {
        var stand = hand.GetStandIn(card)?.standInCollider;
        string key = Key(card);
        if (!Middle(stand, out Vector2 middle)) return;
        if (driver.Focus == key && !driver.Down)
        {
            // Point where this card, and not the one overlapping it, is under the pointer. Looked up when the card gets the focus, and again
            // if the client shows that something else is under the pointer.
            bool under = InputManager.Get().GetMousedOverCard() == card;
            if (aimKey != key || (!under && --aimAgain <= 0)) { aim = Aim(stand, middle); aimKey = key; aimAgain = 12; }
            middle += aim;
        }
        targets.Add(new PadTarget(key, PadRow.Hand, middle.x, middle.y, order: number)); colliders.Add(null); actors.Add(null);
    }

    private static readonly bool[] samples = new bool[21];
    private static Vector2 Aim(Collider stand, Vector2 middle)
    {
        Rect area = Project(stand.bounds);
        int mask = 1 << stand.gameObject.layer;
        foreach (float height in new[] { .5f, .7f, .3f })
        {
            float y = Mathf.Clamp(Mathf.Lerp(area.yMin, area.yMax, height), 2, Screen.height - 3);
            for (int i = 0; i < samples.Length; i++)
                samples[i] = CameraUtils.Raycast(Camera.main, new Vector3(Mathf.Lerp(area.xMin, area.xMax, (i + .5f) / samples.Length), y, 0), mask, out RaycastHit hit)
                    && hit.collider == stand;
            int best = PadLogic.LongestRun(samples);
            if (best >= 0) return new Vector2(Mathf.Lerp(area.xMin, area.xMax, (best + .5f) / samples.Length), y) - middle;
        }
        return Vector2.zero;
    }

    // Where the held card can go: between the minions, or the middle of the board for a card that takes no place on it.
    private static void AddPlaces(Card held, Player mine)
    {
        var entity = held.GetEntity(); var zone = mine.GetBattlefieldZone();
        var plane = Board.Get()?.FindCollider("DragPlane");
        if (entity == null || zone == null || plane == null) return;
        int count = zone.GetCards().Count;
        int places = (entity.IsMinion() || entity.IsLocation()) && count < 7 ? count + 1 : 1;
        for (int place = 0; place < places; place++)
        {
            Vector3 world = plane.bounds.center;
            world.x = zone.transform.position.x + (place - (places - 1) / 2f) * zone.GetSlotWidth();
            world.z = zone.transform.position.z;
            Vector3 point = Camera.main.WorldToScreenPoint(world);
            targets.Add(new PadTarget("place-" + place, PadRow.Board, point.x, point.y, true)); colliders.Add(null); actors.Add(null);
        }
        AddDeckAction(held);
    }

    // Tradeable, Forge and the like: the card is dropped on the deck. That area reaches past the edge of the screen, so its middle is no
    // use; look for a visible point that the client itself counts as inside it. Once per card picked up.
    private static Card deckCard;
    private static Vector2? deckPoint;
    private static void AddDeckAction(Card held)
    {
        if (held.GetEntity()?.HasDeckAction() != true) return;
        if (deckCard != held) { deckCard = held; deckPoint = DeckPoint(); }
        if (deckPoint.HasValue) { targets.Add(new PadTarget(PadLogic.DeckKey, PadRow.Board, deckPoint.Value.x, deckPoint.Value.y, true)); colliders.Add(null); actors.Add(null); }
    }
    private static Vector2? DeckPoint()
    {
        var area = Board.Get()?.FindCollider("DeckActionArea"); var plane = Board.Get()?.FindCollider("DragPlane");
        if (area == null || plane == null) return null;
        Vector2 sum = Vector2.zero; var inside = new List<Vector2>();
        for (int i = 0; i < 81; i++)
        {
            Vector3 world = area.bounds.center;
            world.x += area.bounds.extents.x * (i % 9 - 4) * .24f; world.z += area.bounds.extents.z * (i / 9 - 4) * .24f;
            Vector3 point = Camera.main.WorldToScreenPoint(world);
            if (point.z <= 0 || point.x < 1 || point.x >= Screen.width - 1 || point.y < 1 || point.y >= Screen.height - 1) continue;
            if (!CameraUtils.Raycast(Camera.main, point, 1 << plane.gameObject.layer, out RaycastHit hit) || hit.collider != plane || !Card.IsInDeckActionArea(hit.point)) continue;
            inside.Add(point); sum += (Vector2)point;
        }
        if (inside.Count == 0) return null;
        // The point nearest to the middle of the visible part.
        Vector2 middle = sum / inside.Count, best = inside[0];
        foreach (Vector2 point in inside) if ((point - middle).sqrMagnitude < (best - middle).sqrMagnitude) best = point;
        return best;
    }

    private static string Key(Card card) => "card-" + card.GetEntity().GetEntityId();
    private static void AddCard(Card card, PadRow row, string key = null)
    {
        var actor = card?.GetActor();
        if (actor == null || card.GetEntity() == null || !actor.gameObject.activeInHierarchy) return;
        Add(key ?? Key(card), row, actor.GetCollider(), false, actor);
    }
    private static void Add(string key, PadRow row, Collider collider, bool place, Actor actor = null)
    {
        if (!Middle(collider, out Vector2 middle)) return;
        targets.Add(new PadTarget(key, row, middle.x, middle.y, place)); colliders.Add(collider); actors.Add(actor);
    }
    private static bool Middle(Collider collider, out Vector2 middle)
    {
        middle = Vector2.zero;
        if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy) return false;
        Vector3 point = Camera.main.WorldToScreenPoint(collider.bounds.center);
        if (point.z <= 0 || point.x < 0 || point.x >= Screen.width || point.y < 0 || point.y >= Screen.height) return false;
        middle = point;
        return true;
    }
    private static Rect Project(Bounds bounds) => DeckLayout.Project(bounds, Camera.main);

    // Called from OfflineProbe.OnGUI. Only the free pointer is drawn; what is selected is shown by the client's own things (PadGlow).
    internal static void Draw()
    {
        if (!active || !driver.Steered || Event.current.type != EventType.Repaint) return;
        Pointer(driver.Mouse.X, Screen.height - driver.Mouse.Y, Mathf.Max(1f, Screen.height / 720f));
    }

    private static readonly Color Gold = new Color(1f, .82f, .25f, .95f), Edge = new Color(0f, 0f, 0f, .8f);
    private static void Fill(Rect rect, Color color)
    {
        Color old = GUI.color; GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }
    private static void Pointer(float x, float y, float unit)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            float grow = pass == 0 ? 1.5f * unit : 0, half = 11 * unit, thin = 1.5f * unit; Color color = pass == 0 ? Edge : Gold;
            Fill(new Rect(x - half - grow, y - thin - grow, 2 * (half + grow), 2 * (thin + grow)), color);
            Fill(new Rect(x - thin - grow, y - half - grow, 2 * (thin + grow), 2 * (half + grow)), color);
        }
    }

    // The client's view of the pad: a mouse, and Escape. It answers only while the pad is in use; otherwise the next source is asked.
    private sealed class Source : IInput
    {
        public bool GetMousePosition(out Vector3 position)
        {
            Tick(); position = new Vector3(driver.Mouse.X, driver.Mouse.Y, 0);
            return active;
        }
        public bool GetAnyKey(out bool value) { value = false; return false; }
        public bool GetKey(KeyCode keycode, out bool value) { Tick(); return value = active && keycode == KeyCode.Escape && driver.EscapeHeld; }
        public bool GetKeyDown(KeyCode keycode, out bool value) { Tick(); return value = active && keycode == KeyCode.Escape && driver.EscapeDown; }
        public bool GetKeyUp(KeyCode keycode, out bool value) { Tick(); return value = active && keycode == KeyCode.Escape && driver.EscapeUp; }
        public bool GetMouseButton(int button, out bool value) { Tick(); value = button == 0 ? driver.Mouse.LeftHeld : button == 1 && driver.Mouse.RightHeld; return active; }
        public bool GetMouseButtonDown(int button, out bool value) { Tick(); value = button == 0 ? driver.Mouse.LeftDown : button == 1 && driver.Mouse.RightDown; return active; }
        public bool GetMouseButtonUp(int button, out bool value) { Tick(); value = button == 0 ? driver.Mouse.LeftUp : button == 1 && driver.Mouse.RightUp; return active; }
    }

#if !SOLOSTONE_RELEASE
    // Lab only: a pad played by a script. One line, "BUTTONS(hex) LX LY RX RY"; no file, no scripted pad.
    private static PadState script;
    private static DateTime scriptStamp;
    private static string traced;
    private static bool ReadScript(out PadState pad)
    {
        pad = script;
        string path = NativePlaytest.Root + "pad-input.txt";
        try
        {
            if (!System.IO.File.Exists(path)) return false;
            DateTime stamp = System.IO.File.GetLastWriteTimeUtc(path);
            if (stamp != scriptStamp)
            {
                string[] part = System.IO.File.ReadAllText(path).Split(new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (part.Length < 5) return true;
                float Number(int i) => float.Parse(part[i], System.Globalization.CultureInfo.InvariantCulture);
                script = new PadState { Buttons = (PadButtons)Convert.ToInt32(part[0], 16), LeftX = Number(1), LeftY = Number(2), RightX = Number(3), RightY = Number(4) };
                scriptStamp = stamp;
            }
            pad = script;
        }
        catch (System.IO.IOException) { /* Being written: keep the last state for a frame. */ }
        return true;
    }
    private static long spent, worst, grown; private static int counted;
    private static void Cost(long ticks, long memory)
    {
        if (!inMatch && !active) return;
        spent += ticks; worst = Math.Max(worst, ticks); grown += Math.Max(0, memory);
        if (++counted < 600) return;
        double unit = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        log.LogInfo("PAD cost mode=" + mode + " active=" + active + " averageMs=" + (spent * unit / counted).ToString("0.000") + " worstMs=" + (worst * unit).ToString("0.00") + " bytesPerFrame=" + grown / counted);
        spent = worst = grown = 0; counted = 0;
    }
    private static void Trace()
    {
        var over = inMatch ? InputManager.Get()?.GetMousedOverCard() : null;
        string now = mode + " focus=" + (driver.Free ? "free" : driver.Focus) + " row=" + driver.FocusRow + " over=" + (over?.GetEntity()?.GetEntityId() ?? 0)
            + " targets=" + targets.Count + " mark=" + glowing + " down=" + driver.Down + " left=" + driver.Mouse.LeftHeld + " held=" + (inMatch ? InputManager.Get()?.GetHeldCard()?.GetEntity()?.GetEntityId() ?? 0 : 0);
        if (driver.Free) now += " free=" + (int)driver.Mouse.X + "," + (int)driver.Mouse.Y;
        if (mode == PadMode.Menu) now += " ui=" + (PadMenu.Element(driver.Focus)?.name ?? "none").Replace(' ', '_');
        if (System.IO.File.Exists(NativePlaytest.Root + "pad-dump.txt"))
        {
            System.IO.File.Delete(NativePlaytest.Root + "pad-dump.txt");
            System.IO.File.WriteAllText(NativePlaytest.Root + "pad-menu.txt", PadMenu.Describe());
        }
        if (now == traced) return;
        traced = now;
        now = "PAD frame=" + Time.frameCount + " " + now + " at=" + (int)driver.Mouse.X + "," + (int)driver.Mouse.Y;
        log.LogInfo(now);
        try { System.IO.File.WriteAllText(NativePlaytest.Root + "pad-state.txt", now); } catch (System.IO.IOException) { /* Being read. */ }
    }
#endif
}
