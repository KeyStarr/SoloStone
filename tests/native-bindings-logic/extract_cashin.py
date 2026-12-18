"""Compile the cash-in gate and format resolution against isolated scene boundaries."""
from pathlib import Path
import re
import sys

source = (Path(__file__).parents[2] / "plugin/NativeCashInRank.cs").read_text()

# The scene/format gate is a set of small members; pull each verbatim out of the production class.
patterns = {
    "ModeAllowed": r"^    internal static bool ModeAllowed\(SceneMgr\.Mode mode\) => [^\n]*$",
    "FormatFromVisuals": r"^    internal static string FormatFromVisuals\(VisualsFormatType type\) =>.*?null;",
    "UiOpen": r"^    private static bool UiOpen\n    \{.*?^    \}",
    "WantedNoArgs": r"^    internal static bool Wanted\(\)\n    \{.*?^    \}",
    "WantedProfile": r"^    internal static bool Wanted\(LocalProfile profile, bool inMatch\) => [^\n]*$",
    "ActiveFormat": r"^    internal static string ActiveFormat\(LocalProfile profile\) =>.*?StandardFormat;",
}
members = []
for name, pattern in patterns.items():
    found = re.search(pattern, source, re.M | re.S)
    if found is None:
        raise ValueError("Missing production cash-in member: " + name)
    members.append(found.group())

Path(sys.argv[1]).write_text("namespace CashInRankBoundary\n{\n" + """
    // Isolated boundaries standing in for the client types the gate reads.
    internal enum VisualsFormatType { VFT_UNKNOWN, VFT_WILD, VFT_STANDARD, VFT_CLASSIC, VFT_CASUAL, VFT_TWIST }

    internal sealed class SceneMgr
    {
        internal enum Mode { FATAL_ERROR, HUB, COLLECTION, GAMEPLAY, TOURNAMENT, DRAFT }
        internal static SceneMgr Get() => Current;
        internal static SceneMgr Current = new SceneMgr { mode = Mode.HUB };
        internal Mode mode;
        internal bool transitioning;
        internal Mode GetMode() => mode;
        internal bool IsTransitioning() => transitioning;
    }

    internal sealed class LocalProfile
    {
        internal const string ClassicFormat = "Classic", StandardFormat = "Standard", WildFormat = "Wild";
        internal bool classicPreferred, wildPreferred, canCashIn = true;
        internal bool IsClassicPreferred => classicPreferred;
        internal bool IsWildPreferred => wildPreferred;
        internal bool CanCashInRank(string format) => canCashIn;
    }

    internal static class NativeUIProbe
    {
        internal static LocalProfile RewardProfile;
    }

    // The production members, verbatim.
    internal static class NativeCashInRank
    {
""" + "\n\n".join(members) + "\n    }\n}\n")
