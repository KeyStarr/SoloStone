#!/usr/bin/env python3
"""Build a self-contained macOS SoloStone.app bundle (and optional .dmg) for osx-arm64 or osx-x64.

Assembles:
  - Self-contained .NET 10 + Avalonia SoloStone launcher in SoloStone.app/Contents/MacOS/ (no .pdb symbols)
  - Verified macOS loader (Doorstop 4.6.0, BepInEx 5.4.23.6, Unix Unity Mono corlibs),
    release SoloStone.Plugin.dll, SabberStoneCore.dll, client.config, and payload.json
    in SoloStone.app/Contents/Resources/payload/
  - Licence texts and SOURCE.txt in SoloStone.app/Contents/Resources/LEGAL/

Release safety checks (matching installer/stage.py and installer/build.ps1):
  - Verifies every loader archive and file against installer/loader-inputs.macos.json
  - Scans SoloStone.Plugin.dll for any stray test-hook markers (stage.PLUGIN_MARKERS)
  - With --client-reference <Hearthstone folder>, checks by SHA-256 that zero client files leaked into the payload
  - On macOS, ad-hoc signs SoloStone.app and (with --dmg) packages SoloStone-<version>-macos-<arch>.dmg via hdiutil
"""
import argparse
import hashlib
import json
import os
import shutil
import struct
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True

ROOT = Path(__file__).resolve().parent.parent
INSTALLER = ROOT / "installer"
MAC_LOADER_LIST = INSTALLER / "loader-inputs.macos.json"

sys.path.insert(0, str(INSTALLER))
import stage  # noqa: E402


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def run(cmd, cwd=ROOT):
    print("+", " ".join(str(c) for c in cmd), flush=True)
    subprocess.run([str(c) for c in cmd], cwd=str(cwd), check=True)


def git_revision() -> str:
    try:
        out = subprocess.check_output(["git", "rev-parse", "--short=12", "HEAD"], cwd=str(ROOT))
        return out.decode("ascii").strip()
    except Exception:
        return "unknown"


def build_icns_from_ico(ico_path: Path, icns_path: Path):
    """Build a multi-resolution macOS .icns from PNG frames inside installer/assets/launcher.ico."""
    data = ico_path.read_bytes()
    _, ico_type, count = struct.unpack_from("<HHH", data, 0)
    if ico_type != 1 or count == 0:
        raise RuntimeError(f"Invalid ICO file: {ico_path}")

    # macOS .icns chunk tags for raw PNG payloads (16, 32, 64, 128, 256 px).
    tag_for_size = {16: b"icp4", 32: b"icp5", 64: b"icp6", 128: b"ic07", 256: b"ic08"}
    chunks = []
    for i in range(count):
        w, h, _, _, _, _, size, offset = struct.unpack_from("<BBBBHHII", data, 6 + i * 16)
        dim = 256 if w == 0 else w
        tag = tag_for_size.get(dim)
        if tag is None:
            continue
        frame = data[offset:offset + size]
        if not frame.startswith(b"\x89PNG\r\n\x1a\n"):
            continue
        chunks.append(tag + struct.pack(">I", 8 + len(frame)) + frame)

    if not chunks:
        raise RuntimeError(f"No PNG frames found in {ico_path}")

    body = b"".join(chunks)
    icns_path.parent.mkdir(parents=True, exist_ok=True)
    icns_path.write_bytes(b"icns" + struct.pack(">I", 8 + len(body)) + body)


def write_info_plist(app_dir: Path, version: str):
    plist = f"""<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleDisplayName</key>
    <string>SoloStone</string>
    <key>CFBundleExecutable</key>
    <string>SoloStone</string>
    <key>CFBundleGetInfoString</key>
    <string>SoloStone {version}</string>
    <key>CFBundleIconFile</key>
    <string>SoloStone.icns</string>
    <key>CFBundleIdentifier</key>
    <string>org.solostone.launcher</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>SoloStone</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>{version}</string>
    <key>CFBundleVersion</key>
    <string>{version}</string>
    <key>LSApplicationCategoryType</key>
    <string>public.app-category.games</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
"""
    (app_dir / "Contents" / "Info.plist").write_text(plist, encoding="utf-8")


def write_source_txt(legal_dir: Path, version: str, repo: str, revision: str):
    template = (INSTALLER / "SOURCE.template.txt").read_text(encoding="utf-8")
    source_line = f"https://github.com/{repo}" if repo else "(local build — no repository specified)"
    text = (
        template
        .replace("@VERSION@", version)
        .replace("@SOURCE_LINE@", source_line)
        .replace("@REVISION@", revision)
    )
    (legal_dir / "SOURCE.txt").write_text(text, encoding="utf-8")


def check_plugin_no_hooks(plugin_dll: Path):
    found = stage.has_hook_traces(plugin_dll, stage.PLUGIN_MARKERS)
    if found:
        raise RuntimeError(f"Release plugin {plugin_dll.name} contains test-hook markers: {', '.join(found)}")
    print(f"hook scan ok: {plugin_dll.name} has zero test-hook markers")


def check_no_client_files(payload_dir: Path, client_ref: Path):
    """Refuse the build if any payload file matches any file in the Hearthstone client by SHA-256."""
    if not client_ref.is_dir():
        raise RuntimeError(f"--client-reference folder not found: {client_ref}")

    payload_by_size = {}
    payload_count = 0
    for item in payload_dir.rglob("*"):
        if item.is_file():
            payload_count += 1
            size = item.stat().st_size
            payload_by_size.setdefault(size, []).append((item, sha256(item)))

    checked = 0
    for client_file in client_ref.rglob("*"):
        if not client_file.is_file() or client_file.is_symlink():
            continue
        size = client_file.stat().st_size
        candidates = payload_by_size.get(size)
        if not candidates:
            continue
        checked += 1
        client_hash = sha256(client_file)
        for payload_file, payload_hash in candidates:
            if client_hash == payload_hash:
                rel_payload = payload_file.relative_to(payload_dir).as_posix()
                rel_client = client_file.relative_to(client_ref).as_posix()
                raise RuntimeError(
                    f"REFUSED: payload file {rel_payload} matches Hearthstone client file {rel_client} (SHA-256 {client_hash})"
                )
    print(f"client-reference check ok: {payload_count} payload files verified clean ({checked} size-matched client files hashed)")


def package_dmg(app_dir: Path, out_dir: Path, version: str, rid: str) -> Path:
    if sys.platform != "darwin":
        raise RuntimeError("--dmg requires macOS (hdiutil)")
    arch = "arm64" if rid == "osx-arm64" else "x64"
    dmg_path = out_dir / f"SoloStone-{version}-macos-{arch}.dmg"
    dmg_stage = out_dir / ".dmg-stage"
    if dmg_stage.exists():
        shutil.rmtree(dmg_stage)
    if dmg_path.exists():
        dmg_path.unlink()
    dmg_stage.mkdir(parents=True)

    # Preserve executable bits and ad-hoc signature when staging for hdiutil.
    run(["/bin/cp", "-R", app_dir, dmg_stage / "SoloStone.app"])
    os.symlink("/Applications", dmg_stage / "Applications")

    run([
        "/usr/bin/hdiutil", "create",
        "-volname", "SoloStone",
        "-srcfolder", dmg_stage,
        "-ov",
        "-format", "UDZO",
        dmg_path,
    ])
    shutil.rmtree(dmg_stage, ignore_errors=True)
    print(f"Built DMG: {dmg_path} ({dmg_path.stat().st_size / (1024 * 1024):.1f} MiB, SHA-256 {sha256(dmg_path)})")
    return dmg_path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, help="Output folder where SoloStone.app (and .dmg) will be created")
    parser.add_argument("--version", default="0.6.0", help="SoloStone release version")
    parser.add_argument("--rid", default="osx-arm64", choices=("osx-arm64", "osx-x64"))
    parser.add_argument("--repo", default="", help="GitHub owner/name written into SOURCE.txt")
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--references", default=str(ROOT / "references"), help="Folder containing game/ and bepinex/")
    parser.add_argument("--loader-cache", default=None, help="Optional cache dir for loader_inputs.py")
    parser.add_argument("--client-reference", default=None, help="macOS Hearthstone folder to verify zero client files leaked into payload")
    parser.add_argument("--skip-plugin-build", action="store_true", help="Reuse already-built plugin DLLs")
    parser.add_argument("--skip-launcher-build", action="store_true", help="Reuse already-published launcher dir")
    parser.add_argument("--published-launcher", default=None, help="Path to pre-published launcher directory")
    parser.add_argument("--staged-app", default=None, help="Existing SoloStone.app to verify/sign/package as .dmg on macOS")
    parser.add_argument("--dmg", action="store_true", help="Package SoloStone.app into a compressed .dmg (macOS only)")
    parser.add_argument("--sign-identity", default="-", help="macOS codesign identity (default '-' for ad-hoc)")
    parser.add_argument("--keychain", default=None, help="Optional macOS keychain path containing --sign-identity")
    args = parser.parse_args()

    out_dir = Path(args.out).resolve()
    out_dir.mkdir(parents=True, exist_ok=True)
    app_dir = out_dir / "SoloStone.app"

    if args.staged_app:
        staged = Path(args.staged_app).resolve()
        if not staged.is_dir():
            raise RuntimeError(f"--staged-app not found: {staged}")
        if staged != app_dir:
            if app_dir.exists():
                shutil.rmtree(app_dir)
            shutil.copytree(staged, app_dir)
        payload_dir = app_dir / "Contents" / "Resources" / "payload"
        check_plugin_no_hooks(payload_dir / "BepInEx" / "plugins" / "SoloStone.Plugin.dll")
        if args.client_reference:
            check_no_client_files(payload_dir, Path(args.client_reference).resolve())
    else:
        macos_dir = app_dir / "Contents" / "MacOS"
        resources_dir = app_dir / "Contents" / "Resources"
        payload_dir = resources_dir / "payload"
        refs = Path(args.references).resolve()

        if app_dir.exists():
            shutil.rmtree(app_dir)
        macos_dir.mkdir(parents=True)
        payload_dir.mkdir(parents=True)

        # 1. Fetch & verify macOS loader files (Doorstop 4.6.0, BepInEx 5.4.23.6, Unix corlibs)
        loader_stage = out_dir / ".loader-stage"
        fetch_cmd = [sys.executable, INSTALLER / "loader_inputs.py", "fetch", "--list", MAC_LOADER_LIST, "--out", loader_stage]
        if args.loader_cache:
            fetch_cmd += ["--cache", args.loader_cache]
        run(fetch_cmd)

        for item in loader_stage.rglob("*"):
            if item.is_file() and item.name != ".solostone-loader":
                rel = item.relative_to(loader_stage)
                dst = payload_dir / rel
                dst.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(item, dst)

        # 2. Build release plugin (SoloStone.Plugin.dll + SabberStoneCore.dll)
        if not args.skip_plugin_build:
            run([
                args.dotnet, "build", ROOT / "plugin" / "OfflineProbe.csproj",
                "-c", "Debug",
                "-p:EngineSource=true",
                "-p:Installer=true",
                "-p:MacClient=true",
                f"-p:GameReferences={refs / 'game'}",
                f"-p:BepInExReferences={refs / 'bepinex'}",
                "-p:NuGetAudit=false",
            ])

        plugin_out = ROOT / "plugin" / "bin" / "Debug" / "net48"
        plugin_dll = plugin_out / "SoloStone.Plugin.dll"
        check_plugin_no_hooks(plugin_dll)

        plugins_dst = payload_dir / "BepInEx" / "plugins"
        plugins_dst.mkdir(parents=True, exist_ok=True)
        shutil.copy2(plugin_dll, plugins_dst / "SoloStone.Plugin.dll")
        shutil.copy2(plugin_out / "SabberStoneCore.dll", plugins_dst / "SabberStoneCore.dll")
        shutil.copy2(ROOT / "client.config", payload_dir / "client.config")

        if args.client_reference:
            check_no_client_files(payload_dir, Path(args.client_reference).resolve())

        # 3. Write payload.json & VERSION.txt
        loader_meta = json.loads(MAC_LOADER_LIST.read_text(encoding="utf-8"))
        revision = git_revision()
        files_map = {}
        for item in sorted(payload_dir.rglob("*")):
            if item.is_file():
                files_map[item.relative_to(payload_dir).as_posix()] = sha256(item)

        payload_json = {
            "schema": 1,
            "bepInExVersion": loader_meta["bepInExVersion"],
            "doorstopVersion": loader_meta["doorstopVersion"],
            "sourceRevision": revision,
            "engineSha256": files_map["BepInEx/plugins/SabberStoneCore.dll"],
            "pluginSha256": files_map["BepInEx/plugins/SoloStone.Plugin.dll"],
            "files": files_map,
        }
        (payload_dir / "payload.json").write_text(json.dumps(payload_json, indent=2) + "\n", encoding="utf-8")
        (payload_dir / "VERSION.txt").write_text(args.version + "\n", encoding="utf-8")

        # 4. Publish macOS Avalonia launcher (strip .pdb debug symbols)
        if args.skip_launcher_build and args.published_launcher:
            launcher_src = Path(args.published_launcher).resolve()
        else:
            launcher_src = out_dir / ".launcher-publish"
            if launcher_src.exists():
                shutil.rmtree(launcher_src)
            run([
                args.dotnet, "publish",
                INSTALLER / "SoloStone.Launcher.Mac" / "SoloStone.Launcher.Mac.csproj",
                "-c", "Release",
                "-r", args.rid,
                "--self-contained", "true",
                "-p:NuGetAudit=false",
                "-o", launcher_src,
            ])

        for item in launcher_src.iterdir():
            if item.is_file() and item.suffix.lower() == ".pdb":
                continue
            dst = macos_dir / item.name
            if item.is_dir():
                shutil.copytree(item, dst)
            else:
                shutil.copy2(item, dst)

        # 5. Bundle Info.plist, SoloStone.icns, SOURCE.txt, and legal files
        write_info_plist(app_dir, args.version)
        ico_src = INSTALLER / "assets" / "launcher.ico"
        if ico_src.is_file():
            build_icns_from_ico(ico_src, resources_dir / "SoloStone.icns")
        legal_dir = resources_dir / "LEGAL"
        legal_dir.mkdir(parents=True, exist_ok=True)
        for name in ("LICENSE", "LICENSE-ADDITIONAL-PERMISSION.md", "NOTICE"):
            src = ROOT / name
            if src.is_file():
                shutil.copy2(src, legal_dir / name)
        if (ROOT / "LICENSES").is_dir():
            shutil.copytree(ROOT / "LICENSES", legal_dir / "LICENSES")
        write_source_txt(legal_dir, args.version, args.repo, revision)

        shutil.rmtree(loader_stage, ignore_errors=True)
        print(f"Built {app_dir} ({args.rid}, {len(files_map)} payload files)")

    # Ensure executable bit and ad-hoc signature on macOS
    exe = app_dir / "Contents" / "MacOS" / "SoloStone"
    if exe.is_file() and os.name != "nt":
        exe.chmod(exe.stat().st_mode | 0o755)
    if sys.platform == "darwin":
        run(["/usr/bin/xattr", "-cr", app_dir])
        sign_cmd = ["/usr/bin/codesign", "--force", "--deep", "--sign", args.sign_identity]
        if args.keychain:
            sign_cmd += ["--keychain", args.keychain]
        sign_cmd.append(app_dir)
        run(sign_cmd)

    if args.dmg:
        package_dmg(app_dir, out_dir, args.version, args.rid)


if __name__ == "__main__":
    main()
