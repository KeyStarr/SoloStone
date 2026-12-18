using PegasusShared;

namespace CashInRankBoundary;

// Cash in & Reset (#608/#615): the scene gate, format resolution and chest-plank layout, against the isolated
// SceneMgr/format stubs. The production members are extracted verbatim (extract_cashin.py), so these checks pin what
// the hub, the Deck Picker (SceneMgr.Mode.TOURNAMENT — where the Ranked Rewards chest popup lives) and every other
// scene allow, which ladder the chest's best-rank read picks, and where the plank may sit.
internal static class CashInRankTests
{
    internal static void Run()
    {
        var check = new List<string>();
        void Check(bool value, string message) { if (!value) check.Add(message); }

        // The chest lives on the Deck Picker, so the gate must allow both menu scenes and nothing else.
        Check(NativeCashInRank.ModeAllowed(SceneMgr.Mode.HUB), "HUB allows a cash-in");
        Check(NativeCashInRank.ModeAllowed(SceneMgr.Mode.TOURNAMENT), "TOURNAMENT (Deck Picker) allows a cash-in");
        foreach (var mode in new[] { SceneMgr.Mode.GAMEPLAY, SceneMgr.Mode.COLLECTION, SceneMgr.Mode.DRAFT, SceneMgr.Mode.FATAL_ERROR })
            Check(!NativeCashInRank.ModeAllowed(mode), "blocks " + mode);
        Check(!NativeCashInRank.ModeAllowed((SceneMgr.Mode)99), "blocks an unknown mode");

        // The format the client's best current rank shows (FormatType) maps onto the profile's format names; anything
        // else (FT_CASUAL, FT_TWIST, FT_UNKNOWN) resolves to null so the caller falls back to the profile preference.
        // A disabled mode falls back to Standard, like the mode picker does.
        Check(NativeCashInRank.FormatFromClient(FormatType.FT_CLASSIC, wildEnabled: true, classicEnabled: true) == LocalProfile.ClassicFormat,
            "FT_CLASSIC resolves Classic when Classic is enabled");
        Check(NativeCashInRank.FormatFromClient(FormatType.FT_CLASSIC, wildEnabled: true, classicEnabled: false) == LocalProfile.StandardFormat,
            "FT_CLASSIC falls back to Standard when Classic is disabled");
        Check(NativeCashInRank.FormatFromClient(FormatType.FT_WILD, wildEnabled: true, classicEnabled: true) == LocalProfile.WildFormat,
            "FT_WILD resolves Wild when Wild is enabled");
        Check(NativeCashInRank.FormatFromClient(FormatType.FT_WILD, wildEnabled: false, classicEnabled: true) == LocalProfile.StandardFormat,
            "FT_WILD falls back to Standard when Wild is disabled");
        Check(NativeCashInRank.FormatFromClient(FormatType.FT_STANDARD, wildEnabled: false, classicEnabled: false) == LocalProfile.StandardFormat,
            "FT_STANDARD resolves Standard");
        foreach (var format in new[] { FormatType.FT_CASUAL, FormatType.FT_TWIST, FormatType.FT_UNKNOWN, (FormatType)99 })
            Check(NativeCashInRank.FormatFromClient(format, wildEnabled: true, classicEnabled: true) == null,
                "FormatType " + format + " has no format");

        // Wanted: either menu scene, out of a transition, with a profile that can cash in. A transitioning scene,
        // a match scene and a save below Bronze 10 (canCashIn false) all refuse.
        var profile = new LocalProfile();
        NativeUIProbe.RewardProfile = profile;
        foreach (var mode in new[] { SceneMgr.Mode.HUB, SceneMgr.Mode.TOURNAMENT })
        {
            SceneMgr.Current = new SceneMgr { mode = mode };
            Check(NativeCashInRank.Wanted(), "wanted in " + mode);
            SceneMgr.Current.transitioning = true;
            Check(!NativeCashInRank.Wanted(), "not wanted while " + mode + " transitions");
            SceneMgr.Current = new SceneMgr { mode = mode };
            profile.canCashIn = false;
            Check(!NativeCashInRank.Wanted(), "not wanted when " + mode + " cannot cash in");
            profile.canCashIn = true;
            Check(!NativeCashInRank.Wanted(profile, inMatch: true), "panel plank hidden during a match in " + mode);
            Check(NativeCashInRank.Wanted(profile, inMatch: false), "panel plank shown in " + mode);
        }
        SceneMgr.Current = new SceneMgr { mode = SceneMgr.Mode.GAMEPLAY };
        Check(!NativeCashInRank.Wanted(), "never wanted in GAMEPLAY");
        NativeUIProbe.RewardProfile = null;
        SceneMgr.Current = new SceneMgr { mode = SceneMgr.Mode.HUB };
        Check(!NativeCashInRank.Wanted(), "never wanted without a profile");

        // ActiveFormat follows the profile's format preference (the chest's explicit format bypasses it).
        Check(NativeCashInRank.ActiveFormat(profile) == LocalProfile.StandardFormat, "default format is Standard");
        profile.wildPreferred = true;
        Check(NativeCashInRank.ActiveFormat(profile) == LocalProfile.WildFormat, "Wild preference wins");
        profile.classicPreferred = true;
        Check(NativeCashInRank.ActiveFormat(profile) == LocalProfile.ClassicFormat, "Classic preference wins over Wild");

        // Chest plank layout: below the list first, then above, then the sides, clamped to the safe area, and
        // suppressed — never overlapping the list — when nothing fits.
        var list = new UnityEngine.Rect(100, 300, 400, 300);   // x 100..500, y 300..600
        var plank = new UnityEngine.Vector2(200, 40);
        var screen = new UnityEngine.Vector2(1000, 800);
        Check(NativeCashInRank.TryPlaceChestPlank(list, plank, screen, out var below),
            "a roomy viewport places the plank");
        Check(below.y < list.yMin && MathF.Abs(below.x - list.center.x) < 0.01f,
            "the plank sits centred below the list");
        Check(!NativeCashInRank.Overlaps(UnityEngine.Rect.MinMaxRect(below.x - 100, below.y - 20, below.x + 100, below.y + 20), list),
            "the placed plank does not overlap the list");
        var tightBottom = new UnityEngine.Rect(100, 40, 400, 684);   // list reaches near the screen bottom
        Check(NativeCashInRank.TryPlaceChestPlank(tightBottom, plank, screen, out var above)
            && above.y > tightBottom.yMax, "a tight bottom falls back to above the list");
        var tallList = new UnityEngine.Rect(100, 30, 400, 740);   // touches both the top and bottom safe edges
        Check(NativeCashInRank.TryPlaceChestPlank(tallList, plank, screen, out var side)
            && (side.x > tallList.xMax || side.x < tallList.xMin), "a floor-to-ceiling list falls back to a side");
        var wallToWall = new UnityEngine.Rect(0, 0, 1000, 800);
        Check(!NativeCashInRank.TryPlaceChestPlank(wallToWall, plank, screen, out _),
            "a cramped viewport suppresses the plank instead of overlapping the list");
        var narrowScreen = new UnityEngine.Vector2(200, 800);
        Check(!NativeCashInRank.TryPlaceChestPlank(list, plank, narrowScreen, out _),
            "a screen narrower than the plank + safe area suppresses the plank");

        // The plank's slot: the picker planks' width at 720p, growing with the screen height; a screen narrower than 4:3
        // scales it down by width instead, so the slot (and the plank the kit fits into it) always fits the safe area.
        var slot720 = NativeCashInRank.ChestPlankSlot(new UnityEngine.Vector2(1280, 720));
        Check(MathF.Abs(slot720.x - 239f) < 0.01f && MathF.Abs(slot720.y - 50f) < 0.01f, "the chest plank slot is 239x50 at 720p");
        var slot1440 = NativeCashInRank.ChestPlankSlot(new UnityEngine.Vector2(2560, 1440));
        Check(MathF.Abs(slot1440.x - 478f) < 0.01f && MathF.Abs(slot1440.y - 100f) < 0.01f, "the slot grows with the screen height");
        var slotTall = NativeCashInRank.ChestPlankSlot(new UnityEngine.Vector2(720, 1600));
        Check(MathF.Abs(slotTall.x - 239f * 720f / 1280f) < 0.01f && slotTall.x <= 720f - 48f,
            "a screen narrower than 4:3 scales the slot by its width so it still clears the safe area");

        // The live desktop popup (2560x1440, measured 2026-12-19): the frame with its title and OK button spans x 405..2155
        // and y 147..1293, while its scrolling reward rows run from y -3739 up to 1688. Measured as seen, the slot goes below
        // the popup; measured with the rows, nothing fits (which is what shipped before the fix).
        var liveScreen = new UnityEngine.Vector2(2560, 1440);
        var seen = UnityEngine.Rect.MinMaxRect(405f, 147f, 2155f, 1293f);
        var liveSlot = NativeCashInRank.ChestPlankSlot(liveScreen);
        Check(NativeCashInRank.TryPlaceChestPlank(seen, liveSlot, liveScreen, out var liveBelow) && liveBelow.y < seen.yMin
            && liveBelow.y - liveSlot.y / 2 >= 24f - 0.01f, "the live desktop popup leaves a slot below it for the plank");
        var withRows = UnityEngine.Rect.MinMaxRect(405f, -3739f, 2155f, 1688f);
        Check(!NativeCashInRank.TryPlaceChestPlank(withRows, liveSlot, liveScreen, out _),
            "a popup measured with its masked scroll rows leaves no slot: the rows must not be measured");

        // The frame watch: two frames count as the same only within half a pixel on every edge. The live intro moved the
        // popup's bottom edge from y 353 down to 139 and raised its title from 1238 to 1295 after the show coroutine, so
        // a plank placed against either half-arrived frame has to be placed again.
        var settled = UnityEngine.Rect.MinMaxRect(370f, 139f, 2156f, 1295f);
        Check(NativeCashInRank.SameFrame(settled, UnityEngine.Rect.MinMaxRect(370.4f, 139.4f, 2156.4f, 1295.4f)),
            "frames within half a pixel on every edge are the same");
        Check(!NativeCashInRank.SameFrame(settled, UnityEngine.Rect.MinMaxRect(370f, 353f, 2156f, 1295f)),
            "a frame whose bottom edge has not dropped yet is not the settled frame");
        Check(!NativeCashInRank.SameFrame(settled, UnityEngine.Rect.MinMaxRect(370f, 139f, 2156f, 1238f)),
            "a frame whose title has not risen yet is not the settled frame");

        if (check.Count != 0) throw new Exception("cash-in gate: " + string.Join("; ", check));
    }
}
