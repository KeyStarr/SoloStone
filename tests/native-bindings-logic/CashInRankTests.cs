namespace CashInRankBoundary;

// Cash in & Reset (#608/#615): the scene gate and format resolution, against the isolated SceneMgr/format stubs.
// The production members are extracted verbatim (extract_cashin.py), so these checks pin what the hub, the Deck Picker
// (SceneMgr.Mode.TOURNAMENT — where the Ranked Rewards chest popup lives) and every other scene allow.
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

        // The format the chest popup shows (VisualsFormatType) maps onto the profile's format names; anything else
        // (VFT_CASUAL, VFT_TWIST, VFT_UNKNOWN) resolves to null so the caller falls back to the profile preference.
        Check(NativeCashInRank.FormatFromVisuals(VisualsFormatType.VFT_CLASSIC) == LocalProfile.ClassicFormat, "VFT_CLASSIC resolves Classic");
        Check(NativeCashInRank.FormatFromVisuals(VisualsFormatType.VFT_WILD) == LocalProfile.WildFormat, "VFT_WILD resolves Wild");
        Check(NativeCashInRank.FormatFromVisuals(VisualsFormatType.VFT_STANDARD) == LocalProfile.StandardFormat, "VFT_STANDARD resolves Standard");
        foreach (var visuals in new[] { VisualsFormatType.VFT_CASUAL, VisualsFormatType.VFT_TWIST, VisualsFormatType.VFT_UNKNOWN })
            Check(NativeCashInRank.FormatFromVisuals(visuals) == null, "VFT_" + visuals + " has no format");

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

        if (check.Count != 0) throw new Exception("cash-in gate: " + string.Join("; ", check));
    }
}
