"""Export the card lab's tracked build inputs plus pending edits in the working tree."""
from pathlib import Path
import subprocess
import sys
import zipfile

ROOT = Path(__file__).resolve().parents[2]
INPUTS = ["global.json", "LICENSE", "LICENSE-ADDITIONAL-PERMISSION.md", "NOTICE", "LICENSES", "engine",
          "facts", "data", "plugin", "sim/HsSim", "tests/completion", "tests/native-match", "tests/card-lab",
          "tests/transport-invariants", "tests/shared", "tests/Directory.Build.props", "installer/SoloStone.Launcher"]
EXT = {".cs", ".csproj", ".props", ".targets", ".py", ".json", ".xml", ".txt", ".md", ".tsv", ".csv", ".gz",
       ".ipynb", ".resx", ".config", ".cmd", ".sh", ".ps1"}


def pack(output):
    output = Path(output).resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    paths = subprocess.check_output(["git", "-c", f"safe.directory={ROOT.as_posix()}", "ls-files",
                                     "--cached", "--others", "--exclude-standard", "-z", "--", *INPUTS], cwd=ROOT)
    with zipfile.ZipFile(output, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=5) as archive:
        for filename in sorted(set(paths.decode().strip("\0").split("\0"))):
            path = ROOT / filename
            if path.is_file() and not path.is_symlink() and (path.suffix in EXT or filename in INPUTS or filename.startswith("LICENSES/")):
                archive.write(path, filename)
    return output


if __name__ == "__main__":
    print(pack(sys.argv[1]))
