using System;
using BepInEx.Logging;
using UnityEngine;

// Options > SoloStone Options > plank "AI Opponent Decks". The panel's row is built and laid out by NativeOptionsPanels,
// which hands it to Attach; pressing it hides the panel the same way the Pace/Difficulty planks do and opens the IMGUI
// manager. Closing the manager returns to the SoloStone panel (NativeNpcDeckManager.Close calls ReturnToOptions). Every
// path fails closed: a failure here logs one warning and leaves Options usable.
internal static class NativeNpcDecksOption
{
    internal const string Id = NativeNpcDeckText.OptionsId, ObjectName = NativeNpcDeckText.OptionsObject;
    private static ManualLogSource log;
    private static UIBButton button;

    // The plank while it is on screen, so test control and the UI tree can list it.
    internal static UIBButton OptionsButton => NativeOptionsPanels.OnScreen(button) ? button : null;
    internal static bool Available => log != null;
    internal static void Initialize(ManualLogSource logger) { log = logger; }

    // The plank is only useful with a profile open; hidden without one (NativeOptionsPanels skips hidden rows).
    internal static bool Wanted() => LocalLadder.Profile != null;

    // The panel's row, built once; it stays for the session.
    internal static void Attach(UIBButton plank)
    {
        NativeButtonKit.Fit(plank, 1f);
        plank.AddEventListener(UIEventType.RELEASE, _ => Open());
        button = plank;
        Sync();
    }

    internal static void Sync()
    {
        try
        {
            if (button != null && Wanted()) button.SetText(LocalUiText.Get(Id, "AI Opponent Decks"));
        }
        catch (Exception error) { log?.LogWarning("OPTIONS_AI_DECKS sync: " + error.Message); }
    }

    private static void Open()
    {
        bool leftPanel = false;
        try
        {
            Sync();
            if (!Wanted()) return;
            if (LocalLadder.Profile == null) return;
            NativeOptionsPanels.LeaveForPace();
            leftPanel = true;
            if (NativeNpcDeckManager.Open()) return;
            NativeOptionsPanels.ReturnFromPace();
            leftPanel = false;
        }
        catch (Exception error)
        {
            log?.LogWarning("OPTIONS_AI_DECKS open: " + error.Message);
            if (leftPanel)
            {
                try { NativeOptionsPanels.ReturnFromPace(); } catch (Exception) { }
            }
        }
    }

    // The manager closed: bring the SoloStone Options panel back (or native Options if it was not the source).
    internal static void ReturnToOptions()
    {
        try { NativeOptionsPanels.ReturnFromPace(); }
        catch (Exception error) { log?.LogWarning("OPTIONS_AI_DECKS return: " + error.Message); }
    }
}
