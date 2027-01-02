using System;
using System.Collections.Generic;

// Controller support, the part that needs no client: what the buttons mean, where the focus goes, and the pointer and mouse
// buttons the client is shown each frame. NativePad feeds it targets on the screen and hands its output to the client as mouse input,
// so the client itself still decides whether a click is a legal play. Coordinates are screen pixels with y up, as Unity's mouse.
[Flags]
internal enum PadButtons
{
    None = 0, Up = 1, Down = 2, Left = 4, Right = 8, Menu = 0x10, L1 = 0x100, R1 = 0x200,
    A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000
}

internal struct PadState
{
    internal PadButtons Buttons;
    internal float LeftX, LeftY, RightX, RightY;
    internal bool Any => Buttons != PadButtons.None || Math.Abs(LeftX) > PadLogic.StickStep || Math.Abs(LeftY) > PadLogic.StickStep
        || PadLogic.Curve(RightX, RightY, out _, out _);
}

// Rows from the top of the board to the bottom. End Turn is no row to walk to: one step too far and A would end the turn. Y does it.
internal enum PadRow { EnemyHero, EnemyBoard, Board, Hero, Hand, Extra, EndTurn }

internal struct PadTarget
{
    internal string Key;
    internal PadRow Row;
    internal float X, Y;
    // What left and right go by. In the hand it is the card's number: the card under the pointer pushes its neighbours aside, so by
    // their places on the screen two of them can swap back and forth.
    internal float Order;
    // A place to drop a card or the button under a choice, rather than a card.
    internal bool Place;
    // A button's size, in a menu.
    internal float Width, Height;
    internal PadTarget(string key, PadRow row, float x, float y, bool place = false, float? order = null)
    { Key = key; Row = row; X = x; Y = y; Place = place; Order = order ?? x; Width = Height = 0; }
}

// What the player is being asked. A change of mode picks a new focus.
internal enum PadMode { Pointer, Browse, Place, Target, Choice, Menu }

internal static class PadLogic
{
    internal const float StickStep = .55f, StickFree = .2f;
    internal const float RepeatFirst = .38f, RepeatNext = .13f, EndTurnHold = .6f, MenuSettle = .25f, PageSettle = 1.2f, MenuFresh = 1.5f;
    // Screen heights per second at full tilt.
    internal const float PointerSpeed = 1.25f;
    internal const string EndTurnKey = "end-turn", HeroPowerKey = "hero-power", DeckKey = "deck";

    // Radial dead zone, then a square curve: slow near the middle for small corrections.
    internal static bool Curve(float x, float y, out float outX, out float outY)
    {
        float length = (float)Math.Sqrt(x * x + y * y);
        if (length <= StickFree) { outX = outY = 0; return false; }
        float scaled = Math.Min(1f, (length - StickFree) / (1f - StickFree));
        outX = x / length * scaled * scaled; outY = y / length * scaled * scaled;
        return true;
    }

    internal static int Find(List<PadTarget> targets, string key)
    {
        if (key != null) for (int i = 0; i < targets.Count; i++) if (targets[i].Key == key) return i;
        return -1;
    }

    internal static int Nearest(List<PadTarget> targets, float x, float y, PadRow? row = null)
    {
        int best = -1; float distance = float.MaxValue;
        for (int i = 0; i < targets.Count; i++)
        {
            if (row.HasValue ? targets[i].Row != row.Value : targets[i].Row == PadRow.EndTurn) continue;
            float dx = targets[i].X - x, dy = targets[i].Y - y, now = dx * dx + dy * dy;
            if (now < distance) { distance = now; best = i; }
        }
        return best;
    }

    // Where a new question starts: on an enemy minion, else the enemy hero, for a target; in the hand for a turn;
    // at the right end of the board for a card to be placed, where the next minion usually goes; else in the middle.
    internal static int First(List<PadTarget> targets, PadMode mode, float x, float y)
    {
        if (targets.Count == 0) return -1;
        if (mode == PadMode.Menu) return Nearest(targets, x, y);
        if (mode == PadMode.Place)
        {
            int last = -1;
            for (int i = 0; i < targets.Count; i++) if (targets[i].Key != DeckKey && (last < 0 || targets[i].X > targets[last].X)) last = i;
            if (last >= 0) return last;
        }
        PadRow[] order = mode == PadMode.Target ? new[] { PadRow.EnemyBoard, PadRow.EnemyHero, PadRow.Board, PadRow.Hero, PadRow.Hand }
            : mode == PadMode.Browse ? new[] { PadRow.Hand, PadRow.Board, PadRow.Hero }
            : new[] { PadRow.Board };
        foreach (PadRow row in order)
        {
            int found = mode == PadMode.Target ? Nearest(targets, x, y, row) : Middle(targets, row);
            if (found >= 0) return found;
        }
        return Nearest(targets, x, y);
    }

    private static int Middle(List<PadTarget> targets, PadRow row)
    {
        float x = 0, y = 0; int count = 0;
        for (int i = 0; i < targets.Count; i++) if (targets[i].Row == row) { x += targets[i].X; y += targets[i].Y; count++; }
        return count == 0 ? -1 : Nearest(targets, x / count, y / count, row);
    }

    // One step from `from`. Left and right stay in the row; up and down go to the next row that has anything, at the place nearest to
    // `column`. Returns `from` when there is nothing that way.
    internal static int Step(List<PadTarget> targets, int from, int dx, int dy, float column)
    {
        if (from < 0 || from >= targets.Count) return from;
        PadTarget here = targets[from];
        if (dx != 0)
        {
            int best = -1;
            for (int i = 0; i < targets.Count; i++)
            {
                if (i == from || targets[i].Row != here.Row || (targets[i].Order - here.Order) * dx <= 0) continue;
                if (best < 0 || (targets[i].Order - targets[best].Order) * dx < 0) best = i;
            }
            return best >= 0 ? best : from;
        }
        if (dy == 0) return from;
        for (int row = (int)here.Row - dy; row >= 0 && row < (int)PadRow.EndTurn; row -= dy)
        {
            int found = Nearest(targets, column, here.Y, (PadRow)row);
            if (found >= 0) return found;
        }
        return from;
    }

    // One step in a menu, where buttons stand anywhere: the nearest one that way. One in line with this button beats a nearer one off to
    // the side. Returns `from` when there is nothing that way.
    internal static int StepFree(List<PadTarget> targets, int from, int dx, int dy)
    {
        if (from < 0 || from >= targets.Count || (dx == 0 && dy == 0)) return from;
        PadTarget here = targets[from];
        int best = from; float least = float.MaxValue;
        for (int i = 0; i < targets.Count; i++)
        {
            if (i == from) continue;
            PadTarget to = targets[i];
            float along = dx != 0 ? (to.X - here.X) * dx : (to.Y - here.Y) * dy;
            float aside = Math.Abs(dx != 0 ? to.Y - here.Y : to.X - here.X);
            float reach = dx != 0 ? (to.Width + here.Width) / 2 : (to.Height + here.Height) / 2;
            float across = dx != 0 ? (to.Height + here.Height) / 2 : (to.Width + here.Width) / 2;
            // Beyond this one, not merely a little further along beside it.
            if (along <= 1 || (along < reach * .5f && aside >= across * .5f)) continue;
            float gap = Math.Max(0, aside - across);
            if (gap > along) continue;
            float cost = Math.Max(0, along - reach) + along * .25f + gap * 2.5f + aside * .3f;
            if (cost < least) { least = cost; best = i; }
        }
        return best;
    }

    // The middle of the longest run of hits along a card, or -1. Cards in a full hand overlap, so the middle of one can lie under the next.
    internal static int LongestRun(bool[] hits)
    {
        int best = 0, at = -1, run = 0;
        for (int i = 0; i <= hits.Length; i++)
        {
            if (i < hits.Length && hits[i]) { run++; continue; }
            if (run > best) { best = run; at = i - run + (run - 1) / 2; }
            run = 0;
        }
        return at;
    }
}

// Direction presses from the D-pad or the left stick: one at once, then repeats while held.
internal sealed class PadRepeat
{
    private int x, y;
    private float next;
    internal bool Tick(PadState pad, float now, out int dx, out int dy)
    {
        int px = (pad.Buttons & PadButtons.Right) != 0 ? 1 : (pad.Buttons & PadButtons.Left) != 0 ? -1 : 0;
        int py = (pad.Buttons & PadButtons.Up) != 0 ? 1 : (pad.Buttons & PadButtons.Down) != 0 ? -1 : 0;
        if (px == 0 && py == 0)
        {
            bool across = Math.Abs(pad.LeftX) >= Math.Abs(pad.LeftY);
            if (across && Math.Abs(pad.LeftX) > PadLogic.StickStep) px = Math.Sign(pad.LeftX);
            else if (!across && Math.Abs(pad.LeftY) > PadLogic.StickStep) py = Math.Sign(pad.LeftY);
        }
        if (px != 0) py = 0;
        dx = px; dy = py;
        if (px == 0 && py == 0) { x = y = 0; return false; }
        if (px != x || py != y) { x = px; y = py; next = now + PadLogic.RepeatFirst; return true; }
        if (now < next) return false;
        next = now + PadLogic.RepeatNext;
        return true;
    }
}

// The mouse the client sees. Each press and release lasts one whole frame, in order, and never in the frame the pointer moved:
// the client works out what is under the pointer once per frame, so a click on the same frame could land on the previous card.
internal sealed class PadMouse
{
    private enum Act { LeftDown, LeftUp, RightDown, RightUp, Wait, Drag }
    private readonly Queue<Act> acts = new Queue<Act>();
    private int settle;
    internal float X { get; private set; }
    internal float Y { get; private set; }
    internal bool LeftDown { get; private set; }
    internal bool LeftUp { get; private set; }
    internal bool LeftHeld { get; private set; }
    internal bool RightDown { get; private set; }
    internal bool RightUp { get; private set; }
    internal bool RightHeld { get; private set; }
    internal bool Busy => acts.Count > 0 || LeftHeld || RightHeld || LeftUp || RightUp;

    internal void Move(float x, float y)
    {
        if (Math.Abs(x - X) + Math.Abs(y - Y) > 1f) settle = 2;
        X = x; Y = y;
    }
    internal void PressLeft() { acts.Enqueue(Act.LeftDown); }
    internal void ReleaseLeft() { acts.Enqueue(Act.LeftUp); }
    internal void Click() { acts.Enqueue(Act.LeftDown); acts.Enqueue(Act.Wait); acts.Enqueue(Act.LeftUp); }
    // Picks up what is under the pointer and carries it there, over a few frames.
    internal void Drag(float x, float y)
    {
        dragX = x; dragY = y;
        acts.Enqueue(Act.LeftDown); acts.Enqueue(Act.Wait);
        for (int i = 0; i < DragFrames; i++) acts.Enqueue(Act.Drag);
        for (int i = 0; i < 3; i++) acts.Enqueue(Act.Wait);
        acts.Enqueue(Act.LeftUp);
    }
    private const int DragFrames = 12;
    private float dragX, dragY;
    private int dragged;
    internal void RightClick() { acts.Enqueue(Act.RightDown); acts.Enqueue(Act.Wait); acts.Enqueue(Act.RightUp); }

    internal void Frame()
    {
        LeftDown = LeftUp = RightDown = RightUp = false;
        if (settle > 0) { settle--; if (!LeftHeld) return; }
        if (acts.Count == 0) return;
        switch (acts.Dequeue())
        {
            case Act.LeftDown: if (!LeftHeld) LeftDown = LeftHeld = true; break;
            case Act.LeftUp: if (LeftHeld) { LeftHeld = false; LeftUp = true; } break;
            case Act.Drag:
                float share = 1f / (DragFrames - dragged); dragged = (dragged + 1) % DragFrames;
                X += (dragX - X) * share; Y += (dragY - Y) * share;
                break;
            case Act.RightDown: if (!RightHeld) RightDown = RightHeld = true; break;
            case Act.RightUp: if (RightHeld) { RightHeld = false; RightUp = true; } break;
        }
    }

    // Lets go of everything in the order the client expects: a button that is down gets its release.
    internal void Release()
    {
        acts.Clear(); dragged = 0;
        if (LeftHeld) acts.Enqueue(Act.LeftUp);
        if (RightHeld) acts.Enqueue(Act.RightUp);
    }
}

// One player's pad over one frame after another: focus, pointer and buttons.
internal sealed class PadDriver
{
    internal readonly PadMouse Mouse = new PadMouse();
    private readonly PadRepeat repeat = new PadRepeat();
    private PadButtons before;
    private PadMode mode = PadMode.Pointer;
    private float column, endTurnSince = -1;
    private bool leftFromPad, refocus;
    private string returnTo;
    private PadRow returnRow;
    private float returnX, returnY;
    private bool lower; // B took back a card from the hand: it goes all the way down.
    private float downX, downY;
    internal string Focus { get; private set; }
    internal PadRow FocusRow { get; private set; }
    // The right stick moved the pointer off the targets.
    internal bool Free { get; private set; } = true;
    // ... and nothing has taken it back since: only then is there a pointer to show.
    internal bool Steered { get; private set; }
    // B put the selected card down: the pointer waits in a corner, off every card, so that nothing is raised over the board.
    // The focus is kept, and A or a direction only brings the card back up.
    internal bool Down { get; private set; }
    // In a menu: asked before the focus moves up or down from one button to another; true when a list was scrolled instead.
    internal Func<string, string, int, bool> Scroll;
    // In a menu: asked when A is pressed on a button; true when that did something else than a click.
    internal Func<string, bool> Use;
    // L1 is -1, R1 is 1, for one frame, in a menu.
    internal int Page { get; private set; }
    // B and Y, for one frame, in a menu.
    internal bool Back { get; private set; }
    internal bool Main { get; private set; }
    // The buttons there were when the focus last moved: when most are gone this is another screen, not the same one changed.
    private readonly HashSet<string> known = new HashSet<string>();
    private float freshUntil = -1;
    private float lostSince = -1;
    internal bool EscapeDown { get; private set; }
    internal bool EscapeUp { get; private set; }
    private bool escapeHeld;
    internal bool EscapeHeld => escapeHeld;
    // 0 to 1 while Y is held to end the turn.
    internal float EndTurnProgress { get; private set; }

    // Puts the focus on a button, and clicks it if asked.
    internal void Go(List<PadTarget> targets, string key, bool click)
    {
        int at = PadLogic.Find(targets, key);
        if (at < 0 || Mouse.Busy) return;
        SetFocus(targets, at); Mouse.Move(targets[at].X, targets[at].Y); Steered = false; freshUntil = -1;
        if (click) Mouse.Click();
    }

    // Where a new screen starts: the button asked for, else the middle.
    internal Func<string> Begin;
    // The button that goes on from a choice made in a menu.
    internal Func<string> Confirm;
    private float midX, midY, clicked = -10;
    private bool picked;
    private float paged = -10;
    private int Middle(List<PadTarget> targets)
    {
        int at = PadLogic.Find(targets, Begin?.Invoke());
        return at >= 0 ? at : PadLogic.Nearest(targets, midX, midY);
    }

    // For the client to see as the Escape key.
    internal void Escape() { EscapeDown = escapeHeld = true; }

    internal void Start(float x, float y) { Mouse.Move(x, y); column = x; Focus = null; Free = true; Steered = Down = lower = false; lostSince = -1; before = PadButtons.None; }

    // Nothing pressed, e.g. the window lost the focus or the pad went away.
    internal void LetGo() { Mouse.Release(); before = PadButtons.None; leftFromPad = false; endTurnSince = -1; EndTurnProgress = 0; }

    // `targets` holds the places for `now`; `board` is false in the menus and while one is open over a match: there B goes back.
    internal void Frame(PadState pad, PadMode asked, List<PadTarget> targets, bool board, float time, float delta, float width, float height)
    {
        PadButtons pressed = pad.Buttons & ~before, released = before & ~pad.Buttons;
        before = pad.Buttons; midX = width / 2; midY = height / 2;
        EscapeDown = EscapeUp = Back = Main = false; Page = 0;
        if (escapeHeld) { escapeHeld = false; EscapeUp = true; }

        if (targets.Count == 0) asked = PadMode.Pointer;
        if (asked != mode)
        {
            // A question answered or cancelled puts the focus back where the card it was asked about is, or was.
            if (mode == PadMode.Browse && asked != PadMode.Pointer && Focus != null) { returnTo = Focus; returnRow = FocusRow; returnX = Down ? downX : Mouse.X; returnY = Down ? downY : Mouse.Y; }
            mode = asked; refocus = asked != PadMode.Pointer && !(asked == PadMode.Menu && Steered); lostSince = -1;
            Down = false;
            if (asked == PadMode.Pointer) { Focus = null; Free = true; lower = false; }
        }
        if (refocus && !Mouse.Busy)
        {
            refocus = false;
            int at = -1;
            if (mode == PadMode.Browse && returnTo != null)
            {
                at = PadLogic.Find(targets, returnTo);
                // A minion that was played is on the board now: the next card in the hand comes next, not that minion.
                if (at >= 0 && targets[at].Row != returnRow) at = -1;
                if (at < 0) at = PadLogic.Nearest(targets, returnX, returnY, returnRow);
            }
            // A new menu starts in the middle of the screen.
            bool menu = mode == PadMode.Menu;
            if (menu) freshUntil = time + PadLogic.MenuFresh;
            SetFocus(targets, at >= 0 ? at : menu ? Middle(targets) : PadLogic.First(targets, mode, Mouse.X, Mouse.Y));
            if (mode == PadMode.Browse)
            {
                // The card may still be on its way back to the hand: keep to it, not to the neighbour that stands in for it.
                if (lower && returnTo != null) { Focus = returnTo; FocusRow = returnRow; PutDown(returnX, returnY); }
                returnTo = null; lower = false;
            }
        }

        bool woken = false;
        if (PadLogic.Curve(pad.RightX, pad.RightY, out float rx, out float ry))
        {
            if (Down) { Down = false; Mouse.Move(midX, midY); }
            float speed = PadLogic.PointerSpeed * height * Math.Min(delta, .05f);
            Mouse.Move(Clamp(Mouse.X + rx * speed, 1, width - 2), Clamp(Mouse.Y + ry * speed, 1, height - 2));
            Focus = null; Free = Steered = true; column = Mouse.X;
        }
        else if (mode != PadMode.Pointer)
        {
            int at = PadLogic.Find(targets, Focus);
            bool step = repeat.Tick(pad, time, out int dx, out int dy);
            if (Down)
            {
                if (!Mouse.Busy && (step || (pressed & PadButtons.A) != 0))
                {
                    woken = true; Down = false;
                    // Gone in the meantime: what is nearest to where it was.
                    if (at < 0) at = PadLogic.Nearest(targets, downX, downY, FocusRow);
                    SetFocus(targets, at >= 0 ? at : PadLogic.First(targets, mode, downX, downY));
                }
            }
            else if (!Mouse.Busy)
            {
                if (step)
                {
                    Steered = false; freshUntil = -1; picked = false;
                    if (at < 0) SetFocus(targets, Free ? PadLogic.Nearest(targets, Mouse.X, Mouse.Y) : PadLogic.First(targets, mode, Mouse.X, Mouse.Y));
                    else
                    {
                        int to = mode == PadMode.Menu ? PadLogic.StepFree(targets, at, dx, dy) : PadLogic.Step(targets, at, dx, dy, column);
                        if (mode == PadMode.Menu && dy != 0 && Scroll?.Invoke(targets[at].Key, targets[to].Key, dy) == true) to = at;
                        if (to != at) { SetFocus(targets, to, dx != 0); }
                    }
                }
                else if (at < 0 && !Free)
                {
                    // Menus slide and fade: wait a moment before looking for another button.
                    if (mode == PadMode.Menu && lostSince < 0) lostSince = time;
                    if (mode != PadMode.Menu || time - lostSince > (time - paged < 2 * PadLogic.MenuFresh ? PadLogic.PageSettle : PadLogic.MenuSettle))
                    {
                        lostSince = -1;
                        int kept = 0;
                        if (mode == PadMode.Menu) for (int i = 0; i < targets.Count; i++) if (known.Contains(targets[i].Key)) kept++;
                        if (mode == PadMode.Menu && kept * 2 < known.Count) { freshUntil = time + PadLogic.MenuFresh; SetFocus(targets, Middle(targets)); }
                        else
                        {
                            // What was just picked cannot be picked again: on to the button that confirms it.
                            picked = mode == PadMode.Menu && time - clicked < PadLogic.MenuFresh;
                            SetFocus(targets, Lost(targets));
                        }
                    }
                }
                else
                {
                    lostSince = -1;
                    // It may light up a little later.
                    if (picked && mode == PadMode.Menu && !Free && PadLogic.Find(targets, Confirm?.Invoke()) is int confirm && confirm >= 0) { picked = false; SetFocus(targets, confirm); }
                    if (time - clicked > 2 * PadLogic.MenuFresh) picked = false;
                    // A new screen is still filling up, and nobody has moved yet: keep to the middle of it.
                    if (mode == PadMode.Menu && time < freshUntil && !Free) SetFocus(targets, Middle(targets));
                }
            }
            at = PadLogic.Find(targets, Focus);
            // Cards slide as the board changes: stay on the card, not on the place where it was.
            if (Down) Mouse.Move(DownX, height - DownX);
            else if (at >= 0 && !Mouse.LeftHeld) { FocusRow = targets[at].Row; Mouse.Move(targets[at].X, targets[at].Y); }
        }

        if (!Free) Steered = false;
        if (pressed != PadButtons.None) { freshUntil = -1; picked = lower = false; paged = -10; }
        if ((pressed & PadButtons.A) != 0 && !woken && !Mouse.Busy && !(mode == PadMode.Menu && Focus != null && Use?.Invoke(Focus) == true)) { Mouse.PressLeft(); leftFromPad = true; clicked = time; }
        if ((released & PadButtons.A) != 0 && leftFromPad) { Mouse.ReleaseLeft(); leftFromPad = false; }
        if ((pressed & PadButtons.B) != 0 && !Mouse.Busy)
        {
            if (!board) Back = true;
            else if (mode == PadMode.Browse && !Free) { if (!Down) PutDown(Mouse.X, Mouse.Y); }
            else { lower = mode != PadMode.Browse && returnTo != null && returnRow == PadRow.Hand; Mouse.RightClick(); }
        }
        if ((pressed & PadButtons.Menu) != 0) EscapeDown = escapeHeld = true;
        if ((pressed & PadButtons.X) != 0 && mode == PadMode.Browse && !Mouse.Busy) ClickOn(targets, PadLogic.HeroPowerKey);
        if (mode == PadMode.Menu && (pressed & PadButtons.X) != 0 && !Mouse.Busy) Mouse.RightClick();
        Main = mode == PadMode.Menu && !board && !Mouse.Busy && (pressed & PadButtons.Y) != 0;
        if (!board && !Mouse.Busy) Page = (pressed & PadButtons.L1) != 0 ? -1 : (pressed & PadButtons.R1) != 0 ? 1 : 0;
        if (Page != 0) paged = time;
        EndTurn(pad, (pressed & PadButtons.Y) != 0, targets, time);
        Mouse.Frame();
    }

    // A fresh press on the open board of the player's own turn. With a card held or a target asked for, the client would take the click
    // for something else; and a Y held since the opponent's turn must not end the next one.
    private void EndTurn(PadState pad, bool pressed, List<PadTarget> targets, float time)
    {
        bool open = mode == PadMode.Browse && PadLogic.Find(targets, PadLogic.EndTurnKey) >= 0;
        if (pressed && open && !Mouse.Busy) endTurnSince = time;
        if ((pad.Buttons & PadButtons.Y) == 0 || !open || endTurnSince < 0) { endTurnSince = -1; EndTurnProgress = 0; return; }
        EndTurnProgress = Math.Min(1f, (time - endTurnSince) / PadLogic.EndTurnHold);
        if (EndTurnProgress < 1f || Mouse.Busy) return;
        int at = PadLogic.Find(targets, PadLogic.EndTurnKey);
        Focus = null; Free = true; Down = false; Mouse.Move(targets[at].X, targets[at].Y); Mouse.Click();
        endTurnSince = -1; EndTurnProgress = 0; refocus = true;
    }

    private const float DownX = 2;
    private void PutDown(float x, float y) { Down = true; downX = x; downY = y; }

    private void ClickOn(List<PadTarget> targets, string key)
    {
        int at = PadLogic.Find(targets, key);
        if (at < 0) return;
        SetFocus(targets, at);
        Mouse.Move(targets[at].X, targets[at].Y);
        Mouse.Click();
    }

    // The focused card was played or died: its nearest neighbour in the row, else a fresh start.
    private int Lost(List<PadTarget> targets)
    {
        int near = PadLogic.Nearest(targets, Mouse.X, Mouse.Y, FocusRow);
        return near >= 0 ? near : PadLogic.First(targets, mode, Mouse.X, Mouse.Y);
    }

    private void SetFocus(List<PadTarget> targets, int index, bool keepColumn = true)
    {
        if (index < 0) return;
        if (mode == PadMode.Menu && Focus != targets[index].Key) { known.Clear(); for (int i = 0; i < targets.Count; i++) known.Add(targets[i].Key); }
        Focus = targets[index].Key; FocusRow = targets[index].Row; Free = Down = false;
        if (keepColumn) column = targets[index].X;
    }

    private static float Clamp(float value, float low, float high) => value < low ? low : value > high ? high : value;
}
