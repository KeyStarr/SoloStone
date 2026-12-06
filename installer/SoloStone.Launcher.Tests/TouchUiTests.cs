using System;
using System.Linq;

static partial class Program
{
    static void TouchUiTests()
    {
        Check(TouchUiMode.Modes.SequenceEqual(new[] { "Desktop", "Tablet", "Phone" }), "UI Mode lists all three layouts in order");
        foreach (string value in new[] { null, "", "  ", "unknown", " OFF ", "pc", "Touch", " desktop " })
            Check(TouchUiMode.Parse(value) == "Desktop", $"UI Mode parses '{value}' as Desktop");
        Check(TouchUiMode.Parse(" TABLET ") == "Tablet" && TouchUiMode.Parse("PhOnE") == "Phone",
            "UI Mode normalizes mobile layout names");

        Check(TouchUiMode.Next("Desktop") == "Tablet" && TouchUiMode.Next("Tablet") == "Phone"
            && TouchUiMode.Next("Phone") == "Desktop", "UI Mode cycles through layouts and wraps");
        Check(TouchUiMode.Next("bogus") == "Tablet", "unknown current layout cycles from Desktop");

        foreach (string mode in TouchUiMode.Modes)
        {
            Check(TouchUiMode.IsActive(mode) == (mode != "Desktop"), $"{mode} screen override");
            Check(TouchUiMode.UsesTabletScreen(mode) == (mode == "Tablet"), $"{mode} tablet screen flag");
            Check(TouchUiMode.UsesPhoneScreen(mode) == (mode == "Phone"), $"{mode} phone screen flag");
        }

        Check(TouchUiMode.Label("Touch", "Desktop") == "UI Mode: Desktop", "equivalent layouts omit restart tag");
        Check(TouchUiMode.Label("Desktop", "Phone") == "UI Mode: Phone (restart)", "pending layout change shows restart tag");
        Check(TouchUiMode.Label("phone", "PHONE") == "UI Mode: Phone", "label compares normalized layouts");
        Check(TouchUiMode.Id == "options.ui-mode" && TouchUiMode.ObjectName == "SoloStoneUiModeOption", "UI Mode option identifiers");

        TouchInputSwitchTests();

        FpsRect desktopBrand = FpsCounterLayout.PlaceBrand(1280, 800, 180, 20, phoneUi: false);
        FpsRect phoneBrand = FpsCounterLayout.PlaceBrand(1280, 800, 180, 20, phoneUi: true);
        FpsRect phoneFps = FpsCounterLayout.PlaceFps(1280, 800, phoneBrand, 70, 22);
        Check(FpsCounterLayout.OnScreen(desktopBrand, 1280, 800) && FpsCounterLayout.OnScreen(phoneBrand, 1280, 800)
            && FpsCounterLayout.OnScreen(phoneFps, 1280, 800),
            "brand and FPS labels stay on screen in both desktop and Phone UI");
        Check(Math.Abs(phoneBrand.X - desktopBrand.X) < .01f && phoneBrand.Y > desktopBrand.Y
            && Math.Abs(phoneBrand.Y - 800 * FpsCounterLayout.PhoneTopOffsetShare) < .01f,
            "Phone UI drops the brand label below the top-right bar while keeping the same right edge");
        Check(FpsCounterLayout.DirectlyBelow(phoneBrand, phoneFps, 800),
            "FPS label stacks directly beneath the offset Phone UI brand label");
    }

    static void TouchInputSwitchTests()
    {
        var input = new TouchInputSwitch();
        bool Frame(float now, int touches = 0, bool down = false, bool held = false, float x = 10, float y = 20, float scroll = 0)
            => input.Update(touches, down, held, x, y, scroll, now);

        Check(!input.TouchMode && !Frame(0), "idle starts in mouse mode");
        Check(Frame(0, touches: 1), "first touch immediately selects touch mode");
        Check(Frame(0, touches: 2, down: true, held: true, scroll: 1), "active touch wins over simulated mouse input");
        Check(Frame(0.1f, down: true, held: true), "release grace ignores simulated mouse down");
        Check(Frame(0.15f, down: true, held: true), "click at 150 ms stays in touch mode");
        Check(Frame(1), "idle after grace keeps touch mode");
        Check(!Frame(1.01f, down: true, held: true), "first R2 or mouse click after grace selects mouse mode");

        Check(Frame(2, touches: 1) && Frame(3, touches: 1, x: 30, y: 40), "next touch and drag restore touch mode");
        Check(Frame(3.05f, down: true, held: true, x: 35, y: 40), "last contact refreshes grace and held movement stays touch");
        Check(Frame(3.06f, x: 30, y: 44), "four pixels from last contact stays touch");
        Check(!Frame(3.07f, x: 33, y: 43), "unheld diagonal movement over four pixels selects mouse inside grace");

        Check(Frame(4, touches: 1) && Frame(4.01f, scroll: 0.01f), "scroll noise stays touch");
        Check(!Frame(4.02f, scroll: -0.02f), "scroll selects mouse inside grace");
        Check(Frame(5, touches: 1), "tap after scroll selects touch again");
    }
}
