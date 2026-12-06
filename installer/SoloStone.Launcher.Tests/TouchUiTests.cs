using System;
using System.Linq;

static partial class Program
{
    // Options > Touch UI (plugin/TouchUiMode.cs): mode normalization, cycling, screen/input flags, and plank labels.
    static void TouchUiTests()
    {
        Check(TouchUiMode.Modes.SequenceEqual(new[] { "Off", "Touch", "Tablet", "Phone" }),
            "Touch UI offers Off, Touch, Tablet, Phone in order");
        Check(TouchUiMode.Parse(null) == "Off" && TouchUiMode.Parse("") == "Off" && TouchUiMode.Parse("  ") == "Off"
            && TouchUiMode.Parse("unknown") == "Off",
            "missing or unknown Touch UI values fall back to Off");
        Check(TouchUiMode.Parse("touch") == "Touch" && TouchUiMode.Parse(" TABLET ") == "Tablet"
            && TouchUiMode.Parse("PhOnE") == "Phone" && TouchUiMode.Parse("OFF") == "Off",
            "Touch UI parsing is case-insensitive and trims whitespace");

        Check(TouchUiMode.Next("Off") == "Touch", "Off cycles to Touch");
        Check(TouchUiMode.Next("Touch") == "Tablet", "Touch cycles to Tablet");
        Check(TouchUiMode.Next("Tablet") == "Phone", "Tablet cycles to Phone");
        Check(TouchUiMode.Next("Phone") == "Off", "Phone wraps back to Off");
        Check(TouchUiMode.Next("bogus") == "Touch", "unknown current value cycles from Off to Touch");

        Check(!TouchUiMode.IsActive("Off") && !TouchUiMode.UsesTouchInput("Off")
            && !TouchUiMode.UsesTabletScreen("Off") && !TouchUiMode.UsesPhoneScreen("Off"),
            "Off activates neither touch input nor mobile screen categories");
        Check(TouchUiMode.IsActive("Touch") && TouchUiMode.UsesTouchInput("Touch")
            && !TouchUiMode.UsesTabletScreen("Touch") && !TouchUiMode.UsesPhoneScreen("Touch"),
            "Touch activates touch input on the PC screen category");
        Check(TouchUiMode.IsActive("Tablet") && TouchUiMode.UsesTouchInput("Tablet")
            && TouchUiMode.UsesTabletScreen("Tablet") && !TouchUiMode.UsesPhoneScreen("Tablet"),
            "Tablet activates touch input and Tablet screen category");
        Check(TouchUiMode.IsActive("Phone") && TouchUiMode.UsesTouchInput("Phone")
            && !TouchUiMode.UsesTabletScreen("Phone") && TouchUiMode.UsesPhoneScreen("Phone"),
            "Phone activates touch input and Phone screen category");

        Check(TouchUiMode.Label("Off", "Off") == "Touch UI: Off", "matching running and saved mode omits restart tag");
        Check(TouchUiMode.Label("Off", "Phone") == "Touch UI: Phone (restart)", "pending mode change shows restart tag");
        Check(TouchUiMode.Label("phone", "PHONE") == "Touch UI: Phone", "label compares normalized modes");
        Check(TouchUiMode.Id == "options.touch-ui", "Touch UI option id uses kebab-case");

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
}
