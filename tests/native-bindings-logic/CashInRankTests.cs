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

        if (check.Count != 0) throw new Exception("cash-in gate: " + string.Join("; ", check));
    }
}
