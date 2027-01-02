// Controller logic without a client: focus movement over a made-up board, and the mouse the client would be shown.
int checks = 0;
void Check(bool ok, string what) { checks++; if (!ok) { Console.Error.WriteLine("FAIL: " + what); Environment.Exit(1); } }

List<PadTarget> Board(int hand = 4, int mine = 2, int enemy = 3)
{
    var list = new List<PadTarget> { new("enemy-hero", PadRow.EnemyHero, 640, 600), new("enemy-power", PadRow.EnemyHero, 760, 590) };
    void Row(string name, PadRow row, int count, float y, float gap) { for (int i = 0; i < count; i++) list.Add(new(name + i, row, 640 + (i - (count - 1) / 2f) * gap, y)); }
    Row("enemy", PadRow.EnemyBoard, enemy, 430, 100); Row("mine", PadRow.Board, mine, 310, 100);
    list.Add(new("hero", PadRow.Hero, 640, 150)); list.Add(new(PadLogic.HeroPowerKey, PadRow.Hero, 760, 160));
    Row("hand", PadRow.Hand, hand, 20, 70);
    list.Add(new(PadLogic.EndTurnKey, PadRow.EndTurn, 1040, 380, true));
    return list;
}

{
    var t = Board(); int At(string key) => PadLogic.Find(t, key);
    string Go(string from, int dx, int dy, float? column = null) => t[PadLogic.Step(t, At(from), dx, dy, column ?? t[At(from)].X)].Key;
    Check(Go("hand1", 1, 0) == "hand2" && Go("hand1", -1, 0) == "hand0" && Go("hand0", -1, 0) == "hand0", "left and right walk the hand and stop at its left end");
    for (int from = 0; from < t.Count; from++) foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        Check(t[from].Row == PadRow.EndTurn || t[PadLogic.Step(t, from, dx, dy, t[from].X)].Row != PadRow.EndTurn, "no direction leads to End Turn");
    Check(t[PadLogic.Nearest(t, 1040, 380)].Row != PadRow.EndTurn, "nor does coming back from the free pointer");
    Check(Go("hand1", 0, 1) == "hero" && Go("hero", 0, 1).StartsWith("mine") && Go("mine0", 0, 1).StartsWith("enemy") && Go("enemy1", 0, 1) == "enemy-hero", "up climbs hand, hero, board, enemy board, enemy hero");
    Check(Go("enemy-hero", 0, 1) == "enemy-hero" && Go("hand2", 0, -1) == "hand2", "the top and the bottom stop");
    t = Board(mine: 0, enemy: 0);
    Check(Go("hero", 0, 1) == "enemy-hero", "empty rows are skipped");
    t = Board();
    Check(t[PadLogic.First(t, PadMode.Browse, 0, 0)].Row == PadRow.Hand, "a turn starts in the hand");
    Check(t[PadLogic.First(t, PadMode.Target, 640, 20)].Key == "enemy1", "a target starts on an enemy minion");
    t = Board(enemy: 0);
    Check(t[PadLogic.First(t, PadMode.Target, 640, 20)].Row == PadRow.EnemyHero, "without one, on the enemy hero");
    Check(PadLogic.First(new List<PadTarget>(), PadMode.Browse, 0, 0) == -1, "no targets, no focus");
}
{
    // A full hand: the focused card pushes the others aside, here so far that the next one lands on its other side.
    List<PadTarget> Hand(int focus) => Enumerable.Range(0, 10).Select(i => new PadTarget("hand" + i, PadRow.Hand, 400 + i * 20 + (i == focus ? 60 : 0), 10, order: i)).ToList();
    int at = 0; for (int i = 0; i < 9; i++) { at = PadLogic.Step(Hand(at), at, 1, 0, 0); Check(at == i + 1, "a crowded hand is walked card by card"); }
    for (int i = 9; i > 0; i--) { at = PadLogic.Step(Hand(at), at, -1, 0, 0); Check(at == i - 1, "and back"); }
}
Check(PadLogic.LongestRun(new[] { true, false, true, true, true, false, true }) == 3 && PadLogic.LongestRun(new bool[5]) == -1 && PadLogic.LongestRun(new[] { false, true }) == 1,
    "aims at the middle of the widest free part");
Check(!PadLogic.Curve(.1f, .1f, out _, out _) && PadLogic.Curve(1, 0, out float fx, out _) && Math.Abs(fx - 1) < .001f && PadLogic.Curve(.5f, 0, out fx, out _) && fx < .2f,
    "the stick has a dead zone, is slow near it and full at the rim");

// A game client that reads the mouse once per frame.
var driver = new PadDriver(); var board = Board(); var asked = PadMode.Browse; bool match = true; float clock = 0;
var log = new List<string>(); float lastX = 0, lastY = 0; bool movedNow = false;
void Frames(int count, PadState pad = default)
{
    for (int i = 0; i < count; i++)
    {
        clock += 1 / 60f;
        driver.Frame(pad, asked, board, match, clock, 1 / 60f, 1280, 720);
        movedNow = driver.Mouse.X != lastX || driver.Mouse.Y != lastY; lastX = driver.Mouse.X; lastY = driver.Mouse.Y;
        void Event(bool on, string name) { if (on) { Check(!movedNow, name + " on a frame the pointer moved"); log.Add(name + "@" + (driver.Focus ?? "free")); } }
        Event(driver.Mouse.LeftDown, "down"); Event(driver.Mouse.LeftUp, "up"); Event(driver.Mouse.RightDown, "right"); Event(driver.EscapeUp, "escape");
    }
}
PadState Press(PadButtons b) => new() { Buttons = b };
void Tap(PadButtons b, int hold = 4) { Frames(hold, Press(b)); Frames(6); }
string Log() { string all = string.Join(" ", log); log.Clear(); return all; }

driver.Start(640, 360); Frames(5);
Check(driver.Focus!.StartsWith("hand") && lastY == 20, "the pointer goes to the hand when the turn starts");
Tap(PadButtons.Left); Tap(PadButtons.Left); Tap(PadButtons.Left); Tap(PadButtons.Right);
Check(driver.Focus == "hand1", "four taps move four steps, stopping at the end: " + driver.Focus);
Frames(60, Press(PadButtons.Right)); Frames(2);
Check(driver.Focus == "hand3", "held, it repeats and stops at the end");
Tap(PadButtons.Left); Tap(PadButtons.Down); Tap(PadButtons.Down); Tap(PadButtons.Left); Tap(PadButtons.Left); Tap(PadButtons.Left); Tap(PadButtons.Left);
Check(driver.Focus == "hand0" && log.Count == 0, "moving never clicks: " + driver.Focus);

// The left stick steps like the D-pad, one way at a time.
Frames(4, new PadState { LeftX = .9f, LeftY = .3f }); Frames(4); Check(driver.Focus == "hand1", "the left stick steps right"); Frames(4, new PadState { LeftX = -1 }); Frames(4);
Frames(4, new PadState { LeftX = .4f, LeftY = .4f }); Frames(4); Check(driver.Focus == "hand0", "a half tilt does nothing");

// Play a minion: pick it up, choose a place, drop it, then focus comes back to the hand.
Tap(PadButtons.A); Check(Log() == "down@hand0 up@hand0", "A clicks the focused card once");
var full = board; board = new() { new("place-0", PadRow.Board, 540, 310, true), new("place-1", PadRow.Board, 640, 310, true), new("place-2", PadRow.Board, 740, 310, true) };
asked = PadMode.Place; Frames(4); Check(driver.Focus == "place-2", "a held minion starts at the right end of the board");
Tap(PadButtons.Left); Tap(PadButtons.Right); Tap(PadButtons.A); Check(Log() == "down@place-2 up@place-2", "it drops where it was moved to");
board = Board(hand: 4, mine: 3); board.RemoveAll(x => x.Key == "hand0"); board.Add(new("hand0", PadRow.Board, 740, 310)); asked = PadMode.Browse; Frames(4);
Check(driver.Focus == "hand1", "after the play the focus is back in the hand: " + driver.Focus);

// A card that can also be dropped on the deck does not start there.
Check(PadLogic.First(new() { new("place-0", PadRow.Board, 640, 310, true), new(PadLogic.DeckKey, PadRow.Board, 1100, 250, true) }, PadMode.Place, 0, 0) == 0, "a Tradeable card starts on the board");

// Attack, then change your mind.
Tap(PadButtons.Up); Tap(PadButtons.Up); string attacker = driver.Focus!; Check(attacker.StartsWith("mine"), "up to the board");
Tap(PadButtons.A); var open = board; board = open.FindAll(x => x.Key.StartsWith("enemy")); asked = PadMode.Target; Frames(4); Log();
Check(driver.Focus!.StartsWith("enemy") && driver.FocusRow == PadRow.EnemyBoard, "a target question starts on an enemy minion");
Tap(PadButtons.B); Check(Log() == "right@" + driver.Focus, "B is a right click in a match");
board = open; asked = PadMode.Browse; Frames(4); Check(driver.Focus == attacker, "cancelled, the focus is back on the attacker");

// B puts the selected card down, so that it covers nothing; A or a direction brings the same card back, and does no more than that.
Tap(PadButtons.Down); Tap(PadButtons.Down); string card = driver.Focus!; float cardX = driver.Mouse.X; Check(card.StartsWith("hand") && Log() == "", "in the hand");
bool Parked() => driver.Down && !driver.Free && driver.Mouse.X < 5 && driver.Mouse.Y > 715;
Tap(PadButtons.B); Check(Parked() && driver.Focus == card && Log() == "", "B puts the card down without a click"); Frames(200); Tap(PadButtons.B); Check(Parked() && Log() == "", "it stays down");
Tap(PadButtons.A); Check(!driver.Down && driver.Focus == card && driver.Mouse.X == cardX && Log() == "", "A brings it back and does not play it");
foreach (var way in new[] { PadButtons.Left, PadButtons.Right, PadButtons.Up, PadButtons.Down })
{ Tap(PadButtons.B); Check(Parked(), "down again"); Tap(way); Check(!driver.Down && driver.Focus == card && driver.Mouse.X == cardX && Log() == "", way + " brings it back and goes no further"); }
Tap(PadButtons.B); Frames(4, new PadState { LeftX = 1 }); Frames(4); Check(!driver.Down && driver.Focus == card, "so does the left stick");
Tap(PadButtons.B); Frames(5); board = open.FindAll(x => x.Key != card); Frames(30); Check(Parked(), "a card that goes away raises no other");
Tap(PadButtons.A); Check(driver.FocusRow == PadRow.Hand && driver.Focus != card && Log() == "", "then the nearest card comes up"); board = open; card = driver.Focus!;
// One B is enough for a card in hand: it is taken back and goes all the way down.
Tap(PadButtons.A); board = new() { new("place-0", PadRow.Board, 640, 310, true) }; asked = PadMode.Place; Frames(4); Log();
Tap(PadButtons.B); Check(Log() == "right@place-0" && !driver.Down, "B takes back a held card"); board = open.FindAll(x => x.Key != card); asked = PadMode.Browse; Frames(4);
Check(Parked(), "and it goes down"); board = open; Tap(PadButtons.Left); Check(driver.Focus == card, "a direction brings that same card up");
Tap(PadButtons.B); Tap(PadButtons.X); Check(!driver.Down && Log() == "down@hero-power up@hero-power", "X still uses the hero power with the card down"); Tap(PadButtons.B);
Frames(10, new PadState { RightX = .5f }); Check(driver.Free && !driver.Down && driver.Mouse.X > 600 && driver.Mouse.Y == 360, "the right stick starts from the middle"); Tap(PadButtons.B); Check(Log() == "right@free", "and with it B is a right click");
Tap(PadButtons.Down); Tap(PadButtons.B); Frames(120, Press(PadButtons.Y)); Frames(6); Check(Log() == "down@free up@free" && !driver.Down, "Y ends the turn with the card down");

// The turn ends only on a long hold, once, and never with a question open.
Frames(20, Press(PadButtons.Y)); Check(driver.EndTurnProgress is > 0 and < 1, "holding Y fills the bar"); Frames(10); Check(Log() == "" && driver.EndTurnProgress == 0, "a short Y does nothing");
Frames(120, Press(PadButtons.Y)); Frames(6); Check(Log() == "down@free up@free", "a long Y ends the turn once");
board = open.FindAll(x => x.Key.StartsWith("enemy")); asked = PadMode.Target; Frames(4); Frames(120, Press(PadButtons.Y)); Frames(6);
Check(Log() == "", "Y does nothing while a target is asked for"); board = open; asked = PadMode.Browse; Frames(4);
var theirs = open.FindAll(x => x.Row != PadRow.EndTurn); board = theirs; Frames(60, Press(PadButtons.Y)); Check(driver.EndTurnProgress == 0, "Y does nothing in the opponent's turn");
board = open; Frames(120, Press(PadButtons.Y)); Frames(6); Check(Log() == "", "and held on from there, it does not end the next turn");
Tap(PadButtons.X); Check(Log() == "down@hero-power up@hero-power", "X uses the hero power");
Tap(PadButtons.Menu); Check(Log() == "escape@hero-power", "Menu is Escape");

// A very short press still gives the client a whole click, and a press during a click is not queued up.
Frames(1, Press(PadButtons.A)); Frames(8); Check(Log() == "down@hero-power up@hero-power", "a one-frame press is a click");
Frames(1, Press(PadButtons.X)); Frames(1); Frames(1, Press(PadButtons.X)); Frames(10); Check(Log() == "down@hero-power up@hero-power", "mashing during a click adds none");

// The right stick frees the pointer; a direction puts it back on the nearest card.
Frames(20, new PadState { RightX = -1, RightY = 1 }); Check(driver.Free && driver.Mouse.X < 760 && driver.Mouse.Y > 160, "the right stick moves the pointer freely");
Frames(300, new PadState { RightX = -1, RightY = 1 }); Check(driver.Mouse.X >= 1 && driver.Mouse.Y <= 718, "it stays on the screen");
Tap(PadButtons.Down); Check(!driver.Free && driver.Focus != null, "a direction takes the focus back");

// A card that dies under the focus hands it to its neighbour. One that slides is followed.
board = Board(mine: 3); driver.Start(640, 310); asked = PadMode.Pointer; Frames(1); asked = PadMode.Browse; Frames(4);
Tap(PadButtons.Up); Tap(PadButtons.Up); Check(driver.Focus == "mine1", "on the middle minion"); board = board.FindAll(x => x.Key != "mine1"); Frames(3);
Check(driver.Focus is "mine0" or "mine2", "the neighbour takes over"); string kept = driver.Focus!;
for (int i = 0; i < board.Count; i++) if (board[i].Key == kept) board[i] = new(kept, PadRow.Board, 500, 320); Frames(3);
Check(driver.Mouse.X == 500 && driver.Mouse.Y == 320 && driver.Focus == kept, "the pointer follows a card that slides"); Log();

// Letting go (the window lost the focus, or the mouse took over) releases a held button.
Frames(4, Press(PadButtons.A)); Check(driver.Mouse.LeftHeld, "A holds the button"); driver.LetGo(); Frames(2);
Check(!driver.Mouse.LeftHeld && !driver.Mouse.Busy && Log().EndsWith("up@" + kept), "letting go releases it");

// Menus with nothing to point at: a free pointer, and B goes back.
match = false; board = new(); asked = PadMode.Pointer; Frames(2);
bool backed = false, mained = false; int page = 0;
void Menu(PadButtons b) { backed = mained = false; page = 0; for (int i = 0; i < 10; i++) { Frames(1, i < 4 ? Press(b) : default); backed |= driver.Back; mained |= driver.Main; page += driver.Page; } }
Menu(PadButtons.B); Check(backed && driver.Free && Log() == "", "B goes back in the menus"); Menu(PadButtons.Y); Menu(PadButtons.X); Check(Log() == "" && !mained, "X and Y do nothing there");

// A menu of buttons: a column on the left, a grid of cards, and a small Back button in the corner.
PadTarget Button(string key, float x, float y, float w = 100, float h = 40) => new(key, PadRow.Board, x, y) { Width = w, Height = h };
List<PadTarget> Screen() => new() { Button("one", 200, 500), Button("two", 200, 440), Button("three", 200, 380), Button("card0", 600, 460, 120, 180), Button("card1", 740, 460, 120, 180), Button("card2", 600, 260, 120, 180), Button("card3", 740, 260, 120, 180), Button("back", 1200, 30, 60, 20) };
{
    var t = Screen(); string Go(string from, int dx, int dy) => t[PadLogic.StepFree(t, PadLogic.Find(t, from), dx, dy)].Key;
    Check(Go("one", 0, -1) == "two" && Go("two", 0, -1) == "three" && Go("three", 0, 1) == "two" && Go("one", 0, 1) == "one", "up and down walk a column");
    Check(Go("card0", 1, 0) == "card1" && Go("card0", 0, -1) == "card2" && Go("card3", -1, 0) == "card2" && Go("card3", 0, 1) == "card1", "a grid is walked by rows and columns");
    Check(Go("two", 1, 0) == "card0" && Go("card0", -1, 0) is "one" or "two", "left and right cross from one group to the other");
    var seen = new HashSet<string> { "one" }; var queue = new Queue<string>(seen);
    while (queue.Count > 0) { string from = queue.Dequeue(); foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) if (seen.Add(Go(from, dx, dy))) queue.Enqueue(Go(from, dx, dy)); }
    Check(seen.Count == t.Count, "every button can be reached");
}
driver.Start(0, 0); board = Screen(); asked = PadMode.Menu; Frames(4); Check(driver.Focus is "card0" or "card2" && Log() == "", "a menu starts in the middle: " + driver.Focus);
board = Screen(); board.Add(Button("late", 640, 360)); Frames(4); Check(driver.Focus == "late", "a screen still filling up moves the start");
Tap(PadButtons.Right); string stays = driver.Focus!; board.Add(Button("later", 640, 358)); Frames(100); Check(driver.Focus == stays && stays != "late", "but not once the player has moved");
Tap(PadButtons.A); Check(Log() == $"down@{stays} up@{stays}", "A clicks the button"); Tap(PadButtons.X); Check(Log() == "right@" + stays, "X is a right click in a menu");
Menu(PadButtons.B); Check(backed && Log() == "", "B goes back, and is no click"); Menu(PadButtons.Y); Check(mained && Log() == "", "Y asks for the screen's main button");
Menu(PadButtons.R1); Check(page == 1, "R1 turns one page on"); Menu(PadButtons.L1); Check(page == -1, "L1 turns one back");

// A window over it, and a button that only blinks.
Frames(200);
driver.Begin = () => "options"; var under = board; board = new() { Button("concede", 640, 460), Button("options", 640, 400), Button("quit", 640, 280) }; Frames(30);
Check(driver.Focus == "options", "a new window starts on the button asked for: " + driver.Focus); driver.Begin = null;
var window = board; board = window.FindAll(x => x.Key != "options"); Frames(5); board = window; Frames(20); Check(driver.Focus == "options", "a button gone for a moment keeps the focus");
board = window.FindAll(x => x.Key != "options"); Frames(30); Check(driver.Focus is "concede" or "quit", "one gone for good hands it on");

board = Screen(); Frames(30); string hero = driver.Focus!; driver.Confirm = () => "play"; Tap(PadButtons.A); board = Screen().FindAll(x => x.Key != hero); board.Add(Button("play", 1000, 100)); Frames(30);
Check(driver.Focus == "play", "after a pick that cannot be picked again, the confirm button: " + driver.Focus); driver.Confirm = null; Log();

driver.Go(board = Screen(), "card0", false); Frames(2); Tap(PadButtons.R1); board = Screen().FindAll(x => !x.Key.StartsWith("card")); Frames(40);
board.Add(Button("new0", 600, 460, 120, 180)); Frames(60); Check(driver.Focus == "new0", "a turned page is waited for: " + driver.Focus); Frames(200); Log();

// Lists scroll instead of being left, and a pack is carried instead of clicked.
board = Screen(); Frames(30); driver.Scroll = (from, to, dy) => true; string listed = driver.Focus!; Tap(PadButtons.Up); Tap(PadButtons.Down); Check(driver.Focus == listed, "a list that scrolled keeps the focus"); driver.Scroll = null;
driver.Use = key => { driver.Mouse.Drag(900, 360); return true; }; Log(); var path = new List<float>(); Frames(1, Press(PadButtons.A));
bool carried = false; for (int i = 0; i < 40; i++) { Frames(1); if (driver.Mouse.LeftHeld) path.Add(driver.Mouse.X); if (driver.Mouse.LeftUp) carried = Math.Abs(driver.Mouse.X - 900) < .5f && Math.Abs(driver.Mouse.Y - 360) < .5f; }
Check(carried && path.Count > 10 && log.Count == 2, "a pack is picked up, carried over several frames and dropped in the middle"); driver.Use = null; Log();
driver.Go(board, "back", true); Frames(8); Check(driver.Focus == "back" && Log() == "down@back up@back", "a button can be pressed by name");
Frames(10, new PadState { RightX = 1 }); Frames(60); Check(driver.Free && driver.Steered, "the right stick keeps the pointer in a menu"); Tap(PadButtons.Left); Check(!driver.Free && !driver.Steered, "until a direction is pressed");
Console.WriteLine("PASS controller: " + checks + " checks");
