#!/usr/bin/env python3
"""Tests for installer/pack_update.py (stdlib only)."""

from __future__ import annotations

import base64
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import unittest
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPT = os.path.join(HERE, "pack_update.py")


def make_release_zip(path: str, release_info: dict | None = None, payload: bytes = b"hello", include_notice: bool = True) -> str:
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        if release_info is not None:
            zf.writestr("release.json", json.dumps(release_info))
        if include_notice:
            zf.writestr("NOTICE.txt", "SoloStone notice")
        zf.writestr("SoloStone.exe", payload)
    return path


def fake_sig(trusted_comment: str, alg: bytes = b"ED") -> bytes:
    main = base64.b64encode(alg + b"\x01" * 72).decode("ascii")
    glob = base64.b64encode(b"\x02" * 64).decode("ascii")
    return (
        "untrusted comment: signature from minisign secret key\n"
        f"{main}\n"
        f"trusted comment: {trusted_comment}\n"
        f"{glob}\n"
    ).encode("utf-8")


def run_cli(*args: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        [sys.executable, "-I", SCRIPT, *args],
        capture_output=True,
        text=True,
        check=False,
    )


class PackUpdateTests(unittest.TestCase):
    def test_prepare_and_pack_round_trip(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            ver = "0.9.0-playtest.1"
            rel_zip = os.path.join(tmp, f"SoloStone-{ver}.zip")
            make_release_zip(rel_zip, {"schema": 1, "version": ver, "saveSchema": 34, "sourceRevision": "abc"})
            out_dir = os.path.join(tmp, "pkg")

            prep = run_cli("prepare", "--zip", rel_zip, "--out", out_dir)
            self.assertEqual(prep.returncode, 0, prep.stderr)
            self.assertIn(f"file:package.json version:{ver}", prep.stdout)

            manifest_path = os.path.join(out_dir, "package.json")
            with open(manifest_path, "rb") as f:
                raw = f.read()
            self.assertFalse(raw.startswith(b"\xef\xbb\xbf"))
            manifest = json.loads(raw.decode("ascii"))
            self.assertEqual(manifest["schema"], 1)
            self.assertEqual(manifest["version"], ver)
            self.assertEqual(manifest["saveSchema"], 34)
            self.assertEqual(manifest["asset"]["name"], f"SoloStone-{ver}.zip")
            self.assertEqual(manifest["asset"]["size"], os.path.getsize(rel_zip))
            with open(rel_zip, "rb") as f:
                rel_zip_bytes = f.read()
            self.assertEqual(manifest["asset"]["sha256"], hashlib.sha256(rel_zip_bytes).hexdigest())

            sig_path = os.path.join(out_dir, "package.json.minisig")
            with open(sig_path, "wb") as f:
                f.write(fake_sig(f"file:package.json version:{ver}"))

            out_pkg = os.path.join(out_dir, f"SoloStone-{ver}.ssupdate")
            pack = run_cli("pack", "--zip", rel_zip, "--manifest", manifest_path, "--sig", sig_path, "--out", out_pkg)
            self.assertEqual(pack.returncode, 0, pack.stderr)

            # Byte-for-byte reproducibility with explicit create_system=3.
            out_pkg2 = os.path.join(out_dir, f"SoloStone-{ver}-2.ssupdate")
            pack2 = run_cli("pack", "--zip", rel_zip, "--manifest", manifest_path, "--sig", sig_path, "--out", out_pkg2)
            self.assertEqual(pack2.returncode, 0, pack2.stderr)
            with open(out_pkg, "rb") as f1, open(out_pkg2, "rb") as f2:
                self.assertEqual(f1.read(), f2.read())

            with zipfile.ZipFile(out_pkg, "r") as zf:
                names = zf.namelist()
                self.assertEqual(names, ["package.json", "package.json.minisig", f"SoloStone-{ver}.zip"])
                for info in zf.infolist():
                    self.assertEqual(info.create_system, 3)
                asset_info = zf.getinfo(f"SoloStone-{ver}.zip")
                self.assertEqual(asset_info.compress_type, zipfile.ZIP_STORED)
                self.assertEqual(zf.read(f"SoloStone-{ver}.zip"), rel_zip_bytes)

    def test_refuses_missing_release_json_or_bad_version(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            bad_zip = os.path.join(tmp, "SoloStone-0.9.0.zip")
            make_release_zip(bad_zip, None)
            r = run_cli("prepare", "--zip", bad_zip, "--out", os.path.join(tmp, "o1"))
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("release.json", r.stderr)

            bad_ver = os.path.join(tmp, "SoloStone-bad.zip")
            make_release_zip(bad_ver, {"schema": 1, "version": "not-semver", "saveSchema": 34, "sourceRevision": "abc"})
            r = run_cli("prepare", "--zip", bad_ver, "--out", os.path.join(tmp, "o2"))
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("Invalid version", r.stderr)

            no_rev = os.path.join(tmp, "SoloStone-0.9.0.zip")
            make_release_zip(no_rev, {"schema": 1, "version": "0.9.0", "saveSchema": 34})
            r = run_cli("prepare", "--zip", no_rev, "--out", os.path.join(tmp, "o3"))
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("sourceRevision", r.stderr)

    def test_refuses_hash_mismatch_and_wrong_trusted_comment(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            ver = "0.9.0-playtest.2"
            rel_zip = os.path.join(tmp, f"SoloStone-{ver}.zip")
            make_release_zip(rel_zip, {"schema": 1, "version": ver, "saveSchema": 34, "sourceRevision": "abc"}, b"v1")
            out_dir = os.path.join(tmp, "pkg")
            self.assertEqual(run_cli("prepare", "--zip", rel_zip, "--out", out_dir).returncode, 0)

            manifest_path = os.path.join(out_dir, "package.json")
            sig_path = os.path.join(out_dir, "package.json.minisig")
            out_pkg = os.path.join(out_dir, "out.ssupdate")

            # Wrong trusted comment (e.g. replayed release-manifest comment)
            with open(sig_path, "wb") as f:
                f.write(fake_sig("file:release-manifest.json seq:10"))
            r = run_cli("pack", "--zip", rel_zip, "--manifest", manifest_path, "--sig", sig_path, "--out", out_pkg)
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("trusted comment", r.stderr)

            # Unsupported signature algorithm
            with open(sig_path, "wb") as f:
                f.write(fake_sig(f"file:package.json version:{ver}", alg=b"XX"))
            r = run_cli("pack", "--zip", rel_zip, "--manifest", manifest_path, "--sig", sig_path, "--out", out_pkg)
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("algorithm", r.stderr)

            # Malformed signature (not 4 lines)
            with open(sig_path, "wb") as f:
                f.write(b"too short\n")
            r = run_cli("pack", "--zip", rel_zip, "--manifest", manifest_path, "--sig", sig_path, "--out", out_pkg)
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("4 non-empty lines", r.stderr)

            # Valid sig, tampered zip
            with open(sig_path, "wb") as f:
                f.write(fake_sig(f"file:package.json version:{ver}"))
            make_release_zip(rel_zip, {"schema": 1, "version": ver, "saveSchema": 34, "sourceRevision": "abc"}, b"tampered")
            r = run_cli("pack", "--zip", rel_zip, "--manifest", manifest_path, "--sig", sig_path, "--out", out_pkg)
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("size", r.stderr)

            # Manifest mismatched with inner release.json
            mismatch_zip = os.path.join(tmp, f"SoloStone-{ver}.zip")
            make_release_zip(mismatch_zip, {"schema": 1, "version": ver, "saveSchema": 99, "sourceRevision": "abc"}, b"v1")
            with open(mismatch_zip, "rb") as f:
                mm_bytes = f.read()
            mm_manifest = {
                "schema": 1,
                "version": ver,
                "saveSchema": 34,
                "asset": {
                    "name": f"SoloStone-{ver}.zip",
                    "size": len(mm_bytes),
                    "sha256": hashlib.sha256(mm_bytes).hexdigest(),
                },
            }
            mm_manifest_path = os.path.join(out_dir, "mm.json")
            with open(mm_manifest_path, "w", encoding="ascii") as f:
                json.dump(mm_manifest, f)
            r = run_cli("pack", "--zip", mismatch_zip, "--manifest", mm_manifest_path, "--sig", sig_path, "--out", out_pkg)
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("saveSchema", r.stderr)

    def test_refuses_test_hooks_and_missing_notice(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            ver = "0.9.0-playtest.1"
            hook_zip = os.path.join(tmp, f"SoloStone-TEST-HOOKS-{ver}.zip")
            make_release_zip(hook_zip, {"schema": 1, "version": ver, "saveSchema": 34, "sourceRevision": "abc"})
            r = run_cli("prepare", "--zip", hook_zip, "--out", os.path.join(tmp, "h1"))
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("TEST-HOOKS", r.stderr)

            with open(hook_zip, "rb") as f:
                hb = f.read()
            hook_manifest = os.path.join(tmp, "package.json")
            with open(hook_manifest, "w", encoding="ascii") as f:
                json.dump(
                    {
                        "schema": 1,
                        "version": ver,
                        "saveSchema": 34,
                        "asset": {
                            "name": f"SoloStone-TEST-HOOKS-{ver}.zip",
                            "size": len(hb),
                            "sha256": hashlib.sha256(hb).hexdigest(),
                        },
                    },
                    f,
                )
            sig_path = os.path.join(tmp, "package.json.minisig")
            with open(sig_path, "wb") as f:
                f.write(fake_sig(f"file:package.json version:{ver}"))
            r2 = run_cli("pack", "--zip", hook_zip, "--manifest", hook_manifest, "--sig", sig_path, "--out", os.path.join(tmp, "h.ssupdate"))
            self.assertNotEqual(r2.returncode, 0)
            self.assertIn("TEST-HOOKS", r2.stderr)

            no_notice = os.path.join(tmp, f"SoloStone-{ver}.zip")
            make_release_zip(no_notice, {"schema": 1, "version": ver, "saveSchema": 34, "sourceRevision": "abc"}, include_notice=False)
            r3 = run_cli("prepare", "--zip", no_notice, "--out", os.path.join(tmp, "n1"))
            self.assertNotEqual(r3.returncode, 0)
            self.assertIn("NOTICE", r3.stderr)


if __name__ == "__main__":
    unittest.main()
