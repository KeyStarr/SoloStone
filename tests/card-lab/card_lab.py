"""Colab and CLI entry point. Reports are private, separate for each invocation."""
import argparse
import hashlib
import html
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time
from contextlib import contextmanager

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / ".artifacts-tests/card-lab"
LAYERS = ("engine", "native", "live")
LABELS = {"pass": "通过", "fail": "失败", "missing": "缺场景", "blocked": "未运行",
          "unknown": "未知卡号", "unimplemented": "未实现", "incomplete": "待验证"}


def dump(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def sha(path):
    with path.open("rb") as stream:
        h = hashlib.sha256()
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


@contextmanager
def build_lock(path=None):
    # Windows and POSIX both release kernel locks when an interrupted kernel exits.
    BASE.mkdir(parents=True, exist_ok=True)
    with (path or BASE / "build.lock").open("a+b") as lock:
        lock.seek(0)
        if os.name == "nt":
            import msvcrt
            while True:
                try:
                    msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
                    break
                except OSError:
                    time.sleep(.25)
        else:
            import fcntl
            fcntl.flock(lock, fcntl.LOCK_EX)
        yield


def command(args, log, env):
    with log.open("ab") as output:
        result = subprocess.run(args, stdout=output, stderr=subprocess.STDOUT, cwd=ROOT, env=env)
    if result.returncode:
        tail = log.read_text(encoding="utf-8", errors="replace").splitlines()
        raise RuntimeError("\n".join(tail[-12:]) or f"退出码 {result.returncode}")


def suite(project, selectors, run, env, managed=None):
    name = project.stem
    args = ["dotnet", "build", str(project), "-c", "Release", "--artifacts-path", str(BASE / "build"),
            "-p:NuGetAudit=false", "-p:EngineSource=true", f"-p:SoloStonePython={sys.executable}",
            "--nologo", "-clp:ErrorsOnly", "-m:1"]
    if managed:
        args.append(f"-p:GameReferences={managed}")
    log = run / (name + ".log")
    # Hold through execution: another build may replace even a lazily loaded DLL.
    with build_lock():
        command(args, log, env)
        dll = BASE / "build/bin" / name / "release" / (name + ".dll")
        output = run / (name + ".json")
        command(["dotnet", str(dll), "--card-lab", str(selectors), str(output)], log, env)
        return read(output), sha(dll.parent / "SabberStoneCore.dll")


def verdict(row):
    statuses = [row[k]["status"] for k in LAYERS]
    if any(x in ("fail", "unknown", "unimplemented") for x in statuses):
        return "fail"
    return "pass" if statuses == ["pass"] * 3 else "incomplete"


def run_cards(selection, managed=None, lab=None, deck=None, cases_file=None):
    tokens = list(dict.fromkeys(re.split(r"[,\s，]+", selection.strip())))
    if not tokens or any(not re.fullmatch(r"(?:[A-Za-z0-9_]+\*?|\*)", t) for t in tokens):
        raise ValueError("填写卡号，或使用 MIS_*、*。多个卡号用逗号分隔。")
    runs = BASE / "runs"
    runs.mkdir(parents=True, exist_ok=True)
    folder = Path(tempfile.mkdtemp(prefix=time.strftime("%Y%m%d-%H%M%S-"), dir=runs))
    select = folder / "selection.txt"
    select.write_text("\n".join(tokens), encoding="utf-8")
    start = time.monotonic()
    env = dict(os.environ, PYTHONUTF8="1", DOTNET_NOLOGO="1", DOTNET_CLI_TELEMETRY_OPTOUT="1", SOLOSTONE_ROOT=str(ROOT))
    engine, engine_hash = suite(ROOT / "tests/completion/CompletionTests.csproj", select, folder, env)
    rows = {r["id"]: {"id": r["id"], "name": r["name"], "type": r["type"], "engine": r} for r in engine}
    eligible = [id for id, row in rows.items() if row["engine"]["status"] not in ("unknown", "unimplemented")]
    for row in rows.values():
        row["native"] = {"status": "blocked", "reason": "需要客户端 Managed 程序集"}
        row["live"] = {"status": "blocked", "reason": "需要 Windows 实验客户端"}
    native_start = time.monotonic()
    managed = Path(managed).expanduser().resolve() if managed else ROOT / "references/game"
    if eligible and (managed / "Assembly-CSharp.dll").is_file():
        env["CARD_LAB_MANAGED"] = str(managed)
        exact = folder / "native-ids.txt"
        exact.write_text("\n".join(eligible), encoding="utf-8")
        try:
            receipts, other = suite(ROOT / "tests/native-match/NativeMatchTests.csproj", exact, folder, env, managed)
            if other != engine_hash or {r["id"] for r in receipts} != set(eligible):
                raise RuntimeError("协议层引擎或回执卡号与本批次不一致")
            for receipt in receipts:
                rows[receipt["id"]]["native"] = receipt
        except (OSError, RuntimeError) as exc:
            for id in eligible:
                rows[id]["native"] = {"status": "fail", "error": str(exc)}
    live_start = time.monotonic()
    if lab and eligible:
        from live_cases import run_live
        cases = read(Path(cases_file) if cases_file else Path(__file__).with_name("live-cases.json"))
        run_live(rows, eligible, Path(lab).resolve(), deck, cases, folder, env)
    for row in rows.values():
        row["status"] = verdict(row)
    report = {"selection": tokens, "engineSha256": engine_hash, "rows": list(rows.values()),
              "seconds": {k: round(v, 2) for k, v in zip(LAYERS, (native_start-start, live_start-native_start, time.monotonic()-live_start))}}
    dump(folder / "report.json", report)
    (folder / "report.html").write_text(render(report), encoding="utf-8")
    return report, folder


def render(report, only_gaps=False, limit=None):
    esc = lambda x: html.escape(str(x))
    rows = report["rows"]
    shown = [r for r in rows if not only_gaps or r["status"] != "pass"]
    counts = {s: sum(r["status"] == s for r in rows) for s in ("pass", "fail", "incomplete")}
    colors = {"pass": "#166534", "fail": "#a82020", "unknown": "#a82020", "unimplemented": "#a82020"}
    def badge(s):
        return f'<b style="color:{colors.get(s, "#825507")}">{esc(LABELS.get(s,s))}</b>'
    cards = []
    for row in shown[:limit]:
        details = []
        for k, title in zip(LAYERS, ("效果场景", "双座位协议", "游戏客户端")):
            item = row[k]
            entries = [v for v in [item.get("error"), item.get("reason")] if v]
            entries += [c["name"] + (" · " + c["error"] if c.get("error") else "") for c in item.get("cases", [])]
            entries += [f'座位 {f["seat"]} · {f["family"]} ' + " ".join(f["faults"]) for f in item.get("fixtures", [])]
            details.append(f'<strong>{title}</strong><ul>' + "".join(f"<li>{esc(t)}</li>" for t in entries) + "</ul>")
        cells = "".join(f'<td>{badge(row[k]["status"])}</td>' for k in LAYERS)
        cards.append(f'<tr><td><details><summary>{esc(row["id"])} · {esc(row["name"] or "")}</summary>{"".join(details)}</details></td>{cells}<td>{badge(row["status"])}</td></tr>')
    return ('<meta charset="utf-8"><style>.sslab{background:#f7f8fa;color:#182839;padding:16px;font:14px system-ui,sans-serif;border-radius:12px}'
            '.sslab table{width:100%;border-collapse:collapse}.sslab th,.sslab td{text-align:left;padding:8px;border-bottom:1px solid #ccd4dc;vertical-align:top}'
            '.sslab summary{cursor:pointer}.sslab small{color:#425468}</style><section class="sslab" lang="zh-CN">'
            f'<h3>逐卡验收 · {len(rows)} 张</h3><p>通过 {counts["pass"]}　失败 {counts["fail"]}　待验证 {counts["incomplete"]}</p>'
            f'<small>规则 {report["seconds"]["engine"]} 秒　协议 {report["seconds"]["native"]} 秒　实机 {report["seconds"]["live"]} 秒'
            f'　显示 {len(cards)} / {len(shown)} 行</small><table><thead><tr><th>卡牌与测试详情</th><th>规则</th><th>协议</th><th>实机</th><th>验收</th></tr></thead>'
            + "<tbody>" + "".join(cards) + "</tbody></table></section>")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("selection")
    parser.add_argument("--managed")
    parser.add_argument("--lab")
    parser.add_argument("--deck")
    parser.add_argument("--cases")
    args = parser.parse_args()
    report, folder = run_cards(args.selection, args.managed, args.lab, args.deck, args.cases)
    print(folder / "report.html")
    statuses = {r["status"] for r in report["rows"]}
    print({s: sum(r["status"] == s for r in report["rows"]) for s in sorted(statuses)}, report["seconds"])
    sys.exit(1 if "fail" in statuses else 2 if "incomplete" in statuses else 0)
