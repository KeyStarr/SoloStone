"""Compile the game-server connection hooks from ClientBridge against a boundary stub (#185)."""
from pathlib import Path
import sys

source = Path(__file__).parents[2] / "plugin/ClientBridge.cs"
text = source.read_text(encoding="utf-8")
start = text.index("    private static bool Connected(ref bool __result)")
end = text.index("    private static bool DropSend(", start)
Path(sys.argv[1]).write_text(
    "namespace ClientLinkBoundary {\n"
    "internal static partial class ClientLinkTests {\n"
    + text[start:end] + "\n"
    "}\n"
    "internal static class Network { internal enum DisconnectReason { Idle, Timeout, Unknown } }\n"
    "}\n",
    encoding="utf-8",
)
