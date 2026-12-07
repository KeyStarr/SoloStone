using System;
using BepInEx.Logging;

// #432: the client starts the hub playlist only on server-dependent paths. Login.ChangeMode plays it
// at once or defers it to Box.OnBoxDressingReadyOnce, but the offline bootstrap skips the account
// popup and navigates straight to HUB, so neither runs. Hub.Job_Initialize plays it only when the
// previous mode was not LOGIN (and NativeUIProbe replaces Hub.Start itself). Box.ShowEventBoxDressing
// waits for server event timings, and only HubTheme lifts that gate, and only for a non-classic theme.
// Offline none of them fire, so the playlist stays Invalid and the main menu is silent.
// This watches for exactly that state - HUB on screen, no playlist running - and makes the same
// Box.PlayBoxMusic() call the client's own hub-return paths (shop close, journal close) make. It
// never fights a playlist that is already running: the shop, journal, picker and matches start their
// own playlists, and the client restores the hub music when those close.
internal static class HubMusic
{
    private const float PollSeconds = 1f;
    private static ManualLogSource log;
    private static bool active;
    private static float next;

    internal static void Initialize(ManualLogSource logger)
    {
        log = logger;
        active = true;
    }

    internal static void Tick(float now)
    {
        if (!active || now < next) return;
        next = now + PollSeconds;
        try
        {
            var scene = SceneMgr.Get();
            if (scene == null || scene.GetMode() != SceneMgr.Mode.HUB) return;
            var music = MusicManager.Get();
            if (music == null || music.GetCurrentPlaylist() != MusicPlaylistType.Invalid) return;
            var box = Box.Get();
            if (box == null) return;
            // PlayBoxMusic starts the box's own playlist: UI_MainTitle, or an event dressing's playlist
            // once one is applied. StartPlaylist can fail while the sound services are still coming up;
            // the playlist then stays Invalid and the next poll retries.
            box.PlayBoxMusic();
            if (music.GetCurrentPlaylist() != MusicPlaylistType.Invalid)
                log.LogInfo("HUB_MUSIC started the main menu playlist");
        }
        catch (Exception error) { active = false; log.LogWarning("HUB_MUSIC tick failed; disabled " + error); }
    }
}