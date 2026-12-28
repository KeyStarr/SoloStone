#!/usr/bin/env python3
"""Prepare and pack signed offline SoloStone update packages (.ssupdate).

Stdlib only. Used by maintainers to distribute private playtest builds (or
offline updates) without uploading them to the public GitHub Releases page.

Workflow:
  1. python3 installer/pack_update.py prepare --zip SoloStone-0.9.0-playtest.1.zip --out /tmp/pkg
  2. minisign -Sm /tmp/pkg/package.json -s <signing.key> -t "file:package.json version:0.9.0-playtest.1"
  3. python3 installer/pack_update.py pack --zip SoloStone-0.9.0-playtest.1.zip \\
         --manifest /tmp/pkg/package.json --sig /tmp/pkg/package.json.minisig \\
         --out /tmp/pkg/SoloStone-0.9.0-playtest.1.ssupdate
"""

from __future__ import annotations

import argparse
import base64
import binascii
import hashlib
import json
import os
import re
import sys
import zipfile

SEMVER_RE = re.compile(
    r"^(0|[1-9]\d{0,5})\.(0|[1-9]\d{0,5})\.(0|[1-9]\d{0,5})(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$"
)
ASSET_NAME_RE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\.zip$")
BASE64_RE = re.compile(r"^[A-Za-z0-9+/]+={0,2}$")
MAX_RELEASE_JSON_BYTES = 16 * 1024
MAX_MANIFEST_BYTES = 16 * 1024
MAX_SIG_BYTES = 4096
MAX_ASSET_BYTES = 1024 * 1024 * 1024
FIXED_ZIP_TIME = (2020, 1, 1, 0, 0, 0)
FIXED_CREATE_SYSTEM = 3  # Unix, for byte-for-byte reproducibility across OSes.


def sha256_file(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        while True:
            chunk = f.read(256 * 1024)
            if not chunk:
                break
            h.update(chunk)
    return h.hexdigest()


def valid_semver(version: object) -> bool:
    return isinstance(version, str) and len(version) <= 64 and bool(SEMVER_RE.match(version))


def valid_asset_name(name: object) -> bool:
    return isinstance(name, str) and bool(ASSET_NAME_RE.match(name)) and ".." not in name


def read_release_info(zip_path: str) -> dict:
    if not os.path.isfile(zip_path):
        raise ValueError(f"Release zip not found: {zip_path}")
    asset_name = os.path.basename(zip_path)
    if not valid_asset_name(asset_name):
        raise ValueError(f"Invalid asset file name: {asset_name}")
    if "test-hooks" in asset_name.lower():
        raise ValueError(f"Refusing TEST-HOOKS live-test archive: {asset_name}")
    size = os.path.getsize(zip_path)
    if size <= 0 or size > MAX_ASSET_BYTES:
        raise ValueError(f"Invalid release zip size: {size}")
    with zipfile.ZipFile(zip_path, "r") as zf:
        names = set(zf.namelist())
        if "release.json" not in names:
            raise ValueError("Release zip is missing release.json")
        if "NOTICE.txt" not in names and "NOTICE" not in names:
            raise ValueError("Release zip is missing NOTICE.txt or NOTICE")
        entry = zf.getinfo("release.json")
        if entry.file_size > MAX_RELEASE_JSON_BYTES:
            raise ValueError("release.json is larger than expected")
        with zf.open(entry, "r") as f:
            raw = f.read(MAX_RELEASE_JSON_BYTES + 1)
        if len(raw) > MAX_RELEASE_JSON_BYTES:
            raise ValueError("release.json is larger than expected")
    if raw.startswith(b"\xef\xbb\xbf"):
        raise ValueError("release.json must not start with a byte order mark")
    info = json.loads(raw.decode("utf-8"))
    if not isinstance(info, dict):
        raise ValueError("release.json must be a JSON object")
    if info.get("schema") != 1:
        raise ValueError(f"Unsupported release.json schema: {info.get('schema')}")
    version = info.get("version")
    if not valid_semver(version):
        raise ValueError(f"Invalid version in release.json: {version!r}")
    save_schema = info.get("saveSchema")
    if not isinstance(save_schema, int) or isinstance(save_schema, bool) or save_schema <= 0:
        raise ValueError(f"Invalid saveSchema in release.json: {save_schema!r}")
    source_rev = info.get("sourceRevision")
    if not isinstance(source_rev, str) or not source_rev.strip():
        raise ValueError("release.json is missing sourceRevision")
    return {"version": version, "saveSchema": save_schema, "assetName": asset_name, "size": size}


def validate_manifest(raw: bytes, zip_path: str) -> dict:
    if len(raw) == 0 or len(raw) > MAX_MANIFEST_BYTES:
        raise ValueError("package.json has an invalid size")
    if raw.startswith(b"\xef\xbb\xbf"):
        raise ValueError("package.json must not start with a byte order mark")
    manifest = json.loads(raw.decode("utf-8"))
    if not isinstance(manifest, dict):
        raise ValueError("package.json must be a JSON object")
    if manifest.get("schema") != 1:
        raise ValueError(f"Unsupported package.json schema: {manifest.get('schema')}")
    version = manifest.get("version")
    if not valid_semver(version):
        raise ValueError(f"Invalid version in package.json: {version!r}")
    save_schema = manifest.get("saveSchema")
    if not isinstance(save_schema, int) or isinstance(save_schema, bool) or save_schema <= 0:
        raise ValueError(f"Invalid saveSchema in package.json: {save_schema!r}")
    asset = manifest.get("asset")
    if not isinstance(asset, dict):
        raise ValueError("package.json is missing asset object")
    name = asset.get("name")
    size = asset.get("size")
    digest = asset.get("sha256")
    if not valid_asset_name(name):
        raise ValueError(f"Invalid asset name in package.json: {name!r}")
    if "test-hooks" in name.lower():
        raise ValueError(f"Refusing TEST-HOOKS live-test archive: {name}")
    if not isinstance(size, int) or isinstance(size, bool) or size <= 0 or size > MAX_ASSET_BYTES:
        raise ValueError(f"Invalid asset size in package.json: {size!r}")
    if not isinstance(digest, str) or len(digest) != 64 or not re.fullmatch(r"[0-9a-fA-F]{64}", digest):
        raise ValueError("Invalid asset sha256 in package.json")

    actual_name = os.path.basename(zip_path)
    actual_size = os.path.getsize(zip_path)
    actual_digest = sha256_file(zip_path)
    if name != actual_name:
        raise ValueError(f"package.json asset name ({name}) does not match zip ({actual_name})")
    if size != actual_size:
        raise ValueError(f"package.json asset size ({size}) does not match zip ({actual_size})")
    if digest.lower() != actual_digest.lower():
        raise ValueError("package.json asset sha256 does not match zip")
    inner = read_release_info(zip_path)
    if version != inner["version"]:
        raise ValueError(f"package.json version ({version}) does not match release.json ({inner['version']})")
    if save_schema != inner["saveSchema"]:
        raise ValueError(
            f"package.json saveSchema ({save_schema}) does not match release.json ({inner['saveSchema']})"
        )
    return manifest


def _strict_b64(text: str, expected_len: int, label: str) -> bytes:
    expected_chars = (expected_len + 2) // 3 * 4
    if len(text) != expected_chars or not BASE64_RE.match(text):
        raise ValueError(f"{label} is not valid base64 of the expected length")
    try:
        raw = base64.b64decode(text, validate=True)
    except (binascii.Error, ValueError) as exc:
        raise ValueError(f"{label} is not valid base64") from exc
    if len(raw) != expected_len or base64.b64encode(raw).decode("ascii") != text:
        raise ValueError(f"{label} has invalid base64 encoding or length")
    return raw


def validate_signature(sig_bytes: bytes, version: str) -> None:
    if len(sig_bytes) == 0 or len(sig_bytes) > MAX_SIG_BYTES:
        raise ValueError("Signature file has an invalid size")
    lines = sig_bytes.decode("utf-8").splitlines()
    if len(lines) != 4 or any(not line for line in lines):
        raise ValueError("Signature file must have exactly 4 non-empty lines")
    if not lines[0].startswith("untrusted comment: "):
        raise ValueError("Signature file missing untrusted comment line")
    main_sig = _strict_b64(lines[1], 74, "Signature line")
    if main_sig[:2] not in (b"ED", b"Ed"):
        raise ValueError("Signature uses an unsupported algorithm")
    expected_trusted = f"trusted comment: file:package.json version:{version}"
    if any(ord(ch) < 0x20 or ord(ch) == 0x7F for ch in lines[2]):
        raise ValueError("Signature trusted comment contains control characters")
    if lines[2] != expected_trusted:
        raise ValueError(
            f"Signature trusted comment mismatch: expected {expected_trusted!r}, got {lines[2]!r}"
        )
    _strict_b64(lines[3], 64, "Global signature line")


def write_entry(zf: zipfile.ZipFile, name: str, data: bytes, compress_type: int) -> None:
    info = zipfile.ZipInfo(name, date_time=FIXED_ZIP_TIME)
    info.create_system = FIXED_CREATE_SYSTEM
    info.compress_type = compress_type
    info.external_attr = 0o644 << 16
    zf.writestr(info, data)


def write_file_entry(zf: zipfile.ZipFile, name: str, src_path: str, compress_type: int) -> None:
    info = zipfile.ZipInfo(name, date_time=FIXED_ZIP_TIME)
    info.create_system = FIXED_CREATE_SYSTEM
    info.compress_type = compress_type
    info.external_attr = 0o644 << 16
    with open(src_path, "rb") as src, zf.open(info, "w") as dst:
        while True:
            chunk = src.read(256 * 1024)
            if not chunk:
                break
            dst.write(chunk)


def cmd_prepare(args: argparse.Namespace) -> int:
    info = read_release_info(args.zip)
    manifest = {
        "schema": 1,
        "version": info["version"],
        "saveSchema": info["saveSchema"],
        "asset": {
            "name": info["assetName"],
            "size": info["size"],
            "sha256": sha256_file(args.zip),
        },
    }
    os.makedirs(args.out, exist_ok=True)
    manifest_path = os.path.join(args.out, "package.json")
    encoded = (json.dumps(manifest, indent=2, ensure_ascii=True) + "\n").encode("ascii")
    with open(manifest_path, "wb") as f:
        f.write(encoded)
    print(f"Wrote {manifest_path}")
    print(
        f'Sign with: minisign -Sm "{manifest_path}" -s <signing.key> -t "file:package.json version:{info["version"]}"'
    )
    return 0


def cmd_pack(args: argparse.Namespace) -> int:
    if not os.path.isfile(args.manifest):
        raise ValueError(f"Manifest not found: {args.manifest}")
    if not os.path.isfile(args.sig):
        raise ValueError(f"Signature not found: {args.sig}")
    if not os.path.isfile(args.zip):
        raise ValueError(f"Release zip not found: {args.zip}")
    with open(args.manifest, "rb") as f:
        manifest_bytes = f.read()
    with open(args.sig, "rb") as f:
        sig_bytes = f.read()
    manifest = validate_manifest(manifest_bytes, args.zip)
    validate_signature(sig_bytes, manifest["version"])

    out_dir = os.path.dirname(os.path.abspath(args.out))
    if out_dir:
        os.makedirs(out_dir, exist_ok=True)
    tmp_out = args.out + ".tmp"
    try:
        with zipfile.ZipFile(tmp_out, "w") as zf:
            write_entry(zf, "package.json", manifest_bytes, zipfile.ZIP_DEFLATED)
            write_entry(zf, "package.json.minisig", sig_bytes, zipfile.ZIP_DEFLATED)
            write_file_entry(zf, manifest["asset"]["name"], args.zip, zipfile.ZIP_STORED)
        os.replace(tmp_out, args.out)
    except Exception:
        if os.path.exists(tmp_out):
            os.remove(tmp_out)
        raise
    print(f"Wrote {args.out}")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Prepare and pack signed .ssupdate files.")
    sub = parser.add_subparsers(dest="command", required=True)

    p_prep = sub.add_parser("prepare", help="Write package.json for a release zip.")
    p_prep.add_argument("--zip", required=True, help="Path to SoloStone-<version>.zip")
    p_prep.add_argument("--out", required=True, help="Output folder for package.json")
    p_prep.set_defaults(func=cmd_prepare)

    p_pack = sub.add_parser("pack", help="Pack package.json, signature, and zip into a .ssupdate.")
    p_pack.add_argument("--zip", required=True, help="Path to SoloStone-<version>.zip")
    p_pack.add_argument("--manifest", required=True, help="Path to package.json")
    p_pack.add_argument("--sig", required=True, help="Path to package.json.minisig")
    p_pack.add_argument("--out", required=True, help="Output path for .ssupdate file")
    p_pack.set_defaults(func=cmd_pack)

    args = parser.parse_args(argv)
    try:
        return args.func(args)
    except (ValueError, json.JSONDecodeError, zipfile.BadZipFile, UnicodeDecodeError) as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
