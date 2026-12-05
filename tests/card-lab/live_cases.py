"""Drive the debug client's native UI. Each case opens and closes its own staged match."""
import json
import os
from pathlib import Path
import secrets
import socket
import time
import uuid

from card_lab import BASE, ROOT, build_lock, command, dump, sha


class NeedsSetup(Exception):
    """The common board offers no native play for this card."""


class EndpointBusy(Exception):
    """The test endpoint declined the connection before reading any command."""


class UnsentPointerPress(RuntimeError):
    reason = "Native drag refused before any send: Native press refused"

    @classmethod
    def confirmed(cls, name, fields, reply, run, request):
        data = reply.get("data") or {}
        detail = data.get("detail") or {}
        return (name == "entity-drag" and reply.get("id") == request and reply.get("phase") == "rejected"
                and reply.get("runId") == run and reply.get("matchId") == fields.get("matchId")
                and data.get("command") == name and data.get("sends") == 0 and not data.get("frozen")
                and detail.get("result") == "rejected-no-send" and detail.get("error") == cls.reason
                and detail.get("optionsId") == fields.get("optionsId") and not detail.get("observedSend"))


class Control:
    def __init__(self, reports):
        self.reports = reports
        self.run = (reports / "plugin-loaded.txt").read_text(encoding="utf-8-sig").splitlines()[0]
        flag = reports / "enable-test-control"
        lines = flag.read_text(encoding="utf-8-sig").splitlines() if flag.exists() else []
        if len(lines) == 2 and lines[0] == "runId=" + self.run and lines[1].startswith("token="):
            self.token = lines[1][6:]
        else:
            self.token = secrets.token_hex(32)
            flag.write_text(f"runId={self.run}\ntoken={self.token}\n", encoding="utf-8")
            time.sleep(2.5)

    def ask(self, name, **fields):
        req = uuid.uuid4().hex
        deadline = time.monotonic() + 5
        while True:
            try:
                return self._ask_once(name, fields, req)
            except EndpointBusy as exc:
                if time.monotonic() >= deadline:
                    raise RuntimeError(f"{name}: {exc}") from exc
                time.sleep(.12)

    def _ask_once(self, name, fields, req):
        with socket.create_connection(("127.0.0.1", 18765), timeout=5) as sock:
            sock.settimeout(65)
            with sock.makefile("rwb") as channel:
                for msg in (dict(v=1, id="hello", cmd="hello", runId=self.run, token=self.token),
                            dict(v=1, id=req, cmd=name, **fields)):
                    channel.write((json.dumps(msg) + "\n").encode())
                channel.flush()
                deadline = time.monotonic() + 70
                while time.monotonic() < deadline:
                    line = channel.readline()
                    if not line:
                        break
                    reply = json.loads(line)
                    if reply.get("id") == "endpoint-busy" and reply.get("phase") == "rejected" and reply.get("busy") is True:
                        raise EndpointBusy(reply.get("error", "测试端口正忙"))
                    if reply.get("phase") in ("rejected", "fault") and reply.get("id") in ("hello", req):
                        data = reply.get("data") or {}
                        reason = reply.get("error") or (data.get("detail") or {}).get("error") or data.get("fault")
                        operation = f"{name} {fields['element']}" if "element" in fields else name
                        if UnsentPointerPress.confirmed(name, fields, reply, self.run, req):
                            raise UnsentPointerPress(f"{operation}: {reason}")
                        raise RuntimeError(f'{operation}: {reason or reply["phase"]}')
                    if reply.get("id") == req and reply.get("phase") == "settled":
                        if reply.get("runId") != self.run:
                            raise RuntimeError("实验客户端在测试中重启")
                        return reply
        raise RuntimeError(name + " 未在时限内结算")

    def wait_state(self, predicate, match=None):
        deadline = time.monotonic() + 75
        while time.monotonic() < deadline:
            reply = self.ask("state")
            data = reply["data"]
            if match and reply.get("matchId") != match:
                raise RuntimeError("对局 ID 已改变")
            if data.get("fault") or data.get("frozen"):
                raise RuntimeError("客户端冻结或报错")
            if predicate(data):
                return reply
            time.sleep(.35)
        raise RuntimeError("客户端状态超时 · " + str(data.get("blockers")) + " " + str(data.get("differences")))


def compact(reply):
    data = reply["data"]
    return {k: reply.get(k) for k in ("runId", "matchId", "frame")} | {
        k: data.get(k) for k in ("engine", "client", "differences", "blockers", "debugScenario", "idle", "canChoose", "terminal")}


def value(state, path):
    for key in path.split("."):
        state = state[key]
    return state


def check_effect(before, after, checks):
    if not checks:
        raise ValueError("实机场景需要填写客户端预期结果")
    if before["runId"] != after["runId"] or before["matchId"] != after["matchId"] or after["frame"] <= before["frame"]:
        raise ValueError("实机快照的对局或先后顺序不符")
    if after["differences"] != [] or after["blockers"] and not after.get("canChoose"):
        raise ValueError("客户端与引擎尚未一致 · " + str(after["differences"] or after["blockers"]))

    def matches(item, where):
        for key, expected in where.items():
            observed = item["tags"].get(key[5:], 0) if key.startswith("tags.") else value(item, key)
            if observed not in (expected if isinstance(expected, list) else [expected]):
                return False
        return True

    def select(state, selector):
        if not selector["path"].startswith("client."):
            raise ValueError("前端实体选择需读取 client 字段")
        return [item for item in value(state, selector["path"]) if matches(item, selector["where"])
                and any(matches(item, cond) for cond in selector.get("whereAny", [{}]))]

    for check in checks:
        path = check["path"]
        if not path.startswith("client."):
            raise ValueError("前端断言需读取 client 字段")
        actual = value(after, path)
        if "where" in check:
            old, new = select(before, check), select(after, check)
            if "sameEntityAs" in check:
                old = select(before, check["sameEntityAs"])
                if len(old) != 1:
                    raise AssertionError(f"{path} 操作前应有一个指定实体，实际有 {len(old)} 个")
                new = [item for item in new if item["id"] == old[0]["id"]]
            if "keywordTags" in check:
                if len(new) != 1 or len(old) != 0:
                    raise AssertionError(f"{path} 未找到唯一新随从")
                previous = 0
                actual = sum(bool(new[0]["tags"].get(tag, 0)) for tag in check["keywordTags"])
            elif "field" in check:
                if len(old) != 1 or len(new) != 1 or old[0]["id"] != new[0]["id"]:
                    raise AssertionError(f"{path} 未找到前后一致的唯一目标")
                previous, actual = value(old[0], check["field"]), value(new[0], check["field"])
            else:
                previous, actual = len(old), len(new)
        else:
            previous = value(before, path)
        if "beforeEquals" in check and previous != check["beforeEquals"]:
            raise AssertionError(f"{path} 初始值预期 {check['beforeEquals']}，实际 {previous}")
        if "atLeast" in check:
            if actual < check["atLeast"]:
                raise AssertionError(f"{path} 预期至少 {check['atLeast']}，实际 {actual}")
            continue
        if "withinOneOf" in check:
            other = value(after, check["withinOneOf"])
            if abs(actual - other) > 1:
                raise AssertionError(f"{path} 与 {check['withinOneOf']} 应相差至多一张，实际为 {actual} 和 {other}")
            continue
        if "equalsNewField" in check:
            selector = check["equalsNewField"]
            old_ids = {item["id"] for item in select(before, selector)}
            added = [item for item in select(after, selector) if item["id"] not in old_ids]
            if len(added) != 1:
                raise AssertionError(f"{selector['path']} 应有一个新进入的实体，实际有 {len(added)} 个")
            wanted = value(added[0], selector["field"])
        else:
            wanted = check["equals"] if "equals" in check else previous + check["delta"]
        if actual != wanted:
            raise AssertionError(f"{path} {check.get('where', '')} · 预期 {wanted}，实际 {actual}")


def entity(state, spec):
    side, zone, *identity = spec.split("/")
    player = state["engine"][side]
    if zone == "hero":
        return player["heroId"]
    if zone == "power":
        matches = [e["id"] for e in state["client"]["entities"] if e["cardId"] == identity[0]
                   and e["tags"].get("202") == 10 and e["tags"].get("49") == 1 and e["tags"].get("50") == player["id"]]
        if len(matches) != 1:
            raise ValueError("找不到当前座位的英雄技能 " + identity[0])
        return matches[0]
    items = [e["id"] for e in player[zone] if e["cardId"] == identity[0]]
    return items[int(identity[1]) if len(identity) > 1 else 0]


def pointer_retry_ready(control, before, mid, source, gesture):
    previous = before["data"]
    human = previous["client"]["human"]["id"]
    options_id = previous["humanOptionsId"]
    state = control.ask("state")
    now = state["data"]
    if (state.get("matchId") != mid or state.get("runId") != before["runId"] or not now.get("canAct")
            or now.get("fault") or now.get("frozen") or now.get("differences") or now.get("actionBlockers")
            or now["client"]["turn"] != previous["client"]["turn"] or now["client"]["human"]["id"] != human
            or now["engine"]["currentPlayerId"] != human or previous["engine"]["currentPlayerId"] != human
            or now["humanOptionsId"] != options_id):
        return False
    target = gesture.get("target", 0)
    ids = [source] + ([target] if target else [])
    visible = {e["id"]: e for e in now["client"]["entities"]}
    original = {e["id"]: e for e in previous["client"]["entities"]}
    for id in ids:
        current, old = visible.get(id), original.get(id)
        if not current or not old or current["cardId"] != old["cardId"]:
            return False
        zone, seat = current["tags"].get("49"), current["tags"].get("50")
        if (zone != old["tags"].get("49") or seat != old["tags"].get("50") or id == source and seat != human
                or zone not in (1, 3) or zone == 3 and seat != human):
            return False
        if zone == 1 and not any(actor["id"] == id and actor.get("live") and actor.get("actorShown")
                                 and actor.get("cardShown") and actor.get("colliderEnabled")
                                 for actor in now["client"]["playActors"]):
            return False
        # locate verifies an interactive hand stand-in or board collider and a settled actor.
        aim = control.ask("locate", matchId=mid, entityId=id)
        if (aim.get("matchId") != mid or aim.get("runId") != before["runId"]
                or aim["data"].get("entityId") != id or aim["data"].get("cardId") != current["cardId"]):
            return False
    options = control.ask("options", matchId=mid)
    table = options["data"]
    if (options.get("matchId") != mid or options.get("runId") != before["runId"] or not table.get("ready")
            or table.get("blockers") or table["optionsId"] != options_id or table["humanOptionsId"] != options_id):
        return False
    card_type = visible[source]["tags"].get("202")
    position = gesture.get("position", 1 if target and card_type == 4 and visible[source]["tags"].get("49") == 3 else 0)
    if card_type not in (4, 39):
        position = 0
    for row in table["rows"]:
        main = row.get("main")
        if row.get("type") != "POWER" or not main or main.get("source") != source or main.get("keyword") != 0:
            continue
        branches = [b for b in row.get("subs", []) if b.get("sub") == gesture["sub"]] if "sub" in gesture else [main]
        return any(p.get("semanticEnabled") and p.get("target") == target and position in p["positions"]
                   for b in branches for p in b["permitted"])
    return False


def send_pointer(control, mid, before, source, gesture):
    refusals = []
    while True:
        try:
            reply = control.ask("entity-drag", matchId=mid, optionsId=before["data"]["humanOptionsId"],
                                entityId=source, **gesture)
        except UnsentPointerPress as error:
            if len(refusals) >= 2:
                raise
            # NativeTestControl watches ten seconds for a delayed orphan send after rejection.
            time.sleep(10.1)
            if not pointer_retry_ready(control, before, mid, source, gesture):
                raise
            refusals.append(str(error))
            continue
        if refusals:
            reply["data"]["detail"].update(pointerRetries=len(refusals), pointerRetryReasons=refusals)
        return reply


def execute(control, mid, before, step):
    data = before["data"]
    if "drag" in step or "click" in step:
        gesture = "drag" if "drag" in step else "click"
        source = entity(data, step[gesture])
        kwargs = {"target": entity(data, step["target"])} if "target" in step else {"position": step.get("position", 1)}
        if "target" in step and "position" in step:
            kwargs["position"] = step["position"]
        if step.get("auto"):
            options = control.ask("options", matchId=mid)["data"]
            if options["optionsId"] != data["humanOptionsId"]:
                raise RuntimeError("操作列表已变化")
            legal = [p for row in options["rows"] if row.get("main") and row["main"]["source"] == source
                     and row["main"]["keyword"] == 0 for p in row["main"]["permitted"] if p.get("semanticEnabled")]
            if not legal:
                raise NeedsSetup("通用场面没有本卡的合法出牌选项，需补专属场景")
            play = legal[0]
            kwargs = {"target": play["target"]} if play["target"] else {"position": max(1, (play["positions"] or [1])[0])}
        if gesture == "click":
            kwargs = {"click": 1}
            if "sub" in step:
                kwargs["sub"] = step["sub"]
        reply = send_pointer(control, mid, before, source, kwargs)
        receipt = reply["data"]
        detail = receipt["detail"]
        allowed_inputs = ("native-sub-option-click",) if "sub" in step else ("native-entity-click",) if gesture == "click" else ("native-gameplay-drag", "native-placement-and-target")
        if not (receipt["sends"] == 1 and detail.get("dragAccepted") and detail.get("engineAccepted")
                and detail.get("inputKind") in allowed_inputs and detail.get("released") and detail.get("differences") == []
                and detail.get("observedSend") == "option"):
            raise AssertionError("客户端未确认原生输入或结算不一致")
        if "subCardId" in step:
            chosen = detail["chosenEntity"]
            row, = control.ask("entity", matchId=mid, entityIds=[chosen])["data"]["entities"]
            native = row["client"]
            if row["clientEntityId"] != chosen or not native["present"] or native["cardId"] != step["subCardId"]:
                raise AssertionError(f"抉择面板实际点击的实体 {chosen} 与预期卡号 {step['subCardId']} 不符")
            receipt["chosenSubCardId"] = native["cardId"]
    elif "trade" in step:
        source = entity(data, step["trade"])
        options = control.ask("options", matchId=mid)["data"]
        if options["optionsId"] != data["humanOptionsId"]:
            raise RuntimeError("交易前客户端操作列表已变化")
        matches = [row for row in options["rows"] if row["main"]["source"] == source
                   and row["main"]["keyword"] == 1720 and any(p["semanticEnabled"]
                   and p["target"] == 0 and 0 in p["positions"] for p in row["main"]["permitted"])]
        if len(matches) != 1:
            raise AssertionError("当前手牌缺少唯一可执行的客户端交易选项")
        reply = control.ask("act", matchId=mid, optionsId=options["optionsId"], index=matches[0]["index"],
                            target=0, sub=-1, position=0)
        receipt = reply["data"]
        detail = receipt["detail"]
        if not (receipt["sends"] == 1 and detail.get("observedSend") == "option"
                and detail.get("engineAccepted") and detail.get("differences") == []):
            raise AssertionError("客户端交易选项没有成功结算")
        receipt["tradeEntityId"] = source
    elif "choice" in step:
        choices = control.ask("choices", matchId=mid)["data"]
        index = step["choice"]
        if "offeredCardIds" in step and sorted(choices["cardIds"]) != sorted(step["offeredCardIds"]):
            raise AssertionError(f"客户端显示的候选卡号与场景不符 · {choices['cardIds']}")
        if isinstance(index, str):
            if choices["cardIds"].count(index) != 1:
                raise AssertionError(f"在客户端候选中找不到唯一的 {index}")
            index = choices["cardIds"].index(index)
        if "choiceCardId" in step and choices["cardIds"][index] != step["choiceCardId"]:
            raise AssertionError(f"选项 {index + 1} 的客户端卡号与预期 {step['choiceCardId']} 不符")
        # The Discover panel submits a GENERAL pick through InputManager.DoNetworkResponse.
        # TARGET picks from hand use the card actor's actual mouse hit point.
        command_name = "choose" if choices["type"] == "GENERAL" else "choice-click"
        reply = control.ask(command_name, matchId=mid, choiceId=choices["choiceId"],
                            entityIds=[choices["entities"][index]])
        detail = reply["data"]["detail"]
        if (reply["data"]["sends"] != 1 or detail.get("observedSend") != "choices"
                or not detail.get("engineAccepted") or detail.get("differences") != []):
            raise AssertionError("客户端选择没有产生一致的结算回执")
        if "choiceCardId" in step:
            reply["data"]["chosenCardId"] = choices["cardIds"][index]
    elif step.get("endTurn"):
        reply = control.ask("end-turn", matchId=mid, optionsId=data["humanOptionsId"])
    else:
        raise ValueError("未知实机操作")
    if reply.get("matchId") != mid:
        raise RuntimeError("操作回执对局不符")
    return reply["data"]


def play_case(control, id, case, deck, evidence, *, smoke=False):
    opening = case.get("opening", [])
    case_inputs = [s.get("drag") or s.get("click") or s.get("trade") or "" for s in case["steps"]]
    observed_ids = [s.get("choiceCardId") for s in case["steps"]]
    observed_ids.extend(s.get("subCardId") for s in case["steps"])
    observed_ids.extend(c.get("where", {}).get("cardId") for s in case["steps"] for c in s.get("expect", []))
    observed_ids.extend(c.get("where", {}).get("cardId") for c in opening)
    # A continuous aura has no separate visible card actor. Its source is shown, and the
    # client must report the affected minion's printed stat changes on the board.
    aura_source = case.get("auraSource", {}).get(id)
    aura_observed = aura_source in observed_ids and aura_source is not None and any(
        check["path"] == "client.boardActors" and {"attack", "health"} <= check.get("where", {}).keys()
        for step in case["steps"] for check in step.get("expect", []))
    if not (any(id in spec.split("/") for spec in case_inputs) or id in observed_ids or aura_observed):

        raise ValueError("场景需要实际操作或观察本卡")
    scenario = control.reports / "debug-scenario"
    initial = control.ask("state")
    if initial["data"].get("scene") == "GAMEPLAY" or scenario.exists():
        raise RuntimeError("实验客户端已有对局或待使用的布置")
    # An existing profile and a selected deck on the picker are sufficient for a full batch.
    control.ask("wait-ui", timeoutMs=30000)
    ui = control.ask("ui")["data"]
    if ui.get("scene") == "HUB" and any(e["id"] == "home.play" and e.get("hit") for e in ui["elements"]):
        control.ask("press", element="home.play", timeoutMs=10000)
    control.ask("wait-ui", element="picker.back", timeoutMs=30000)
    if not deck:
        control.ask("wait-ui", timeoutMs=30000)
        elements = control.ask("ui")["data"]["elements"]
        play = next((e for e in elements if e["id"] == "picker.play"), None)
        if play is not None and not play.get("enabled"):
            deck = next((e["id"] for e in elements if e["id"].startswith("deck:") and e.get("enabled")
                         and e.get("hit") and not e.get("offScreen")), None)
    if deck:
        control.ask("press", element=deck, timeoutMs=10000)
    control.ask("wait-ui", element="picker.play", timeoutMs=30000)
    settings = {"humanSeat": "first", "humanHandClear": "1", **case["setup"], "runId": control.run}
    if "humanManaRaw" not in settings:
        settings.setdefault("humanMana", "10")
    content = "".join(f"{key}={v}\n" for key, v in settings.items() if v is not None)
    with scenario.open("x", encoding="utf-8") as stream:
        stream.write(content)
    mid = None
    trail = {"card": id, "case": case["name"], "steps": []}
    try:
        control.ask("press", element="picker.play", timeoutMs=10000)
        offer = control.wait_state(lambda d: d.get("canConfirmMulligan") or d.get("debugScenario", {}) and d["debugScenario"]["status"] == "applied" and d.get("canAct"))
        mid = offer["matchId"]
        if not mid or mid == initial.get("matchId"):
            raise RuntimeError("未进入新的实验对局")
        if offer["data"].get("canConfirmMulligan"):
            replacements = []
            if case.get("replaceOpeningHand"):
                replacements = [c["id"] for c in offer["data"]["engine"]["human"]["hand"] if c["cardId"] != "GAME_005"]
                if not replacements:
                    raise ValueError("换牌场景没有可替换的起手牌")
            control.ask("mulligan-confirm", matchId=mid, choiceId=offer["data"]["choiceId"], replaceEntityIds=replacements)
            trail["mulliganReplaced"] = replacements
        before = control.wait_state(lambda d: d.get("canAct") and (d.get("debugScenario") or {}).get("status") == "applied", mid)
        if before["data"]["debugScenario"].get("runId") != control.run:
            raise RuntimeError("对局布置来自其他启动实例")
        if opening:
            if not offer["data"].get("canConfirmMulligan"):
                raise ValueError("开局断言需要换牌前的快照")
            trail["opening"] = {"before": compact(offer), "after": compact(before)}
            check_effect(trail["opening"]["before"], trail["opening"]["after"], opening)
        for step in case["steps"]:
            entry = {"before": compact(before)}
            trail["steps"].append(entry)
            entry["action"] = execute(control, mid, before, step)
            after = control.wait_state(lambda d: d.get("canChoose") or d.get("terminal") and not d.get("blockers")
                                       or (d.get("canAct") if step.get("endTurn") else d.get("idle")), mid)
            if step.get("waitForHumanTurn"):
                turn = before["data"]["client"]["turn"]
                after = control.wait_state(lambda d: d.get("canAct") and d["client"]["turn"] > turn, mid)
            entry["after"] = compact(after)
            if step.get("expect"):
                check_effect(entry["before"], entry["after"], step["expect"])
            elif entry["after"]["differences"] != []:
                raise AssertionError("原生拖牌结算后前后端状态不一致")
            before = after
        if not smoke and not opening and not any(step.get("expect") for step in case["steps"]):
            raise ValueError("缺少效果断言")
    except Exception as exc:
        trail["error"] = str(exc)
        raise
    finally:
        try:
            if scenario.is_file() and scenario.read_text(encoding="utf-8") == content:
                scenario.unlink()
            current = control.ask("state")
            if (mid and current.get("matchId") == mid and current["data"].get("scene") == "GAMEPLAY"
                    and (current["data"].get("debugScenario") or {}).get("status") == "applied"):
                control.ask("concede", matchId=mid)
                control.wait_state(lambda d: d.get("scene") != "GAMEPLAY" and d.get("screen") != "Playing")
        except Exception as exc:
            trail["cleanupError"] = str(exc)
            if "error" not in trail:
                raise
        finally:
            dump(evidence, trail)


def run_live(rows, ids, lab, deck, cases, folder, env):
    cases = dict(cases)
    for scenarios in list(cases.values()):
        for scenario in scenarios:
            for observed in scenario.get("alsoTests", []):
                cases.setdefault(observed, []).append(scenario)
    if not (lab / "reports").is_dir():
        for id in ids:
            rows[id]["live"] = {"status": "blocked", "reason": "实验安装缺少 reports 目录"}
        return
    with build_lock(lab / "reports/card-lab-session.lock"):
        _run_live(rows, ids, lab, deck, cases, folder, env)


def _run_live(rows, ids, lab, deck, cases, folder, env):
    playable = {"MINION", "SPELL", "WEAPON", "HERO", "LOCATION"}
    wanted = [id for id in ids if cases.get(id) or rows[id]["type"] in playable]
    for id in set(ids) - set(wanted):
        rows[id]["live"] = {"status": "missing", "reason": "缺少本卡的实机场景与效果断言"}
    if not wanted:
        return
    try:
        manifest = json.loads((lab / "install.json").read_text(encoding="utf-8-sig"))
        client = lab / "client"
        if Path(manifest["clientPath"]).resolve() != client or not (lab / "reports/plugin-loaded.txt").is_file():
            raise ValueError("请启动带测试钩子的 Windows 实验客户端")
        # Build from this checkout and compare both files, so results from another card branch stay separate.
        artifacts = BASE / "plugin-build"
        with build_lock():
            command(["dotnet", "build", str(ROOT / "plugin/OfflineProbe.csproj"), "-c", "Release", "--artifacts-path",
                     str(artifacts), "-m:1", "-clp:ErrorsOnly", "-p:Installer=true", "-p:TestHooks=true",
                     "-p:EngineSource=true", "-p:NuGetAudit=false", f"-p:GameReferences={client / 'Hearthstone_Data/Managed'}",
                     f"-p:BepInExReferences={client / 'BepInEx/core'}"], folder / "live-build.log", env)
            build = artifacts / "bin/OfflineProbe/release"
            fingerprints = {n: sha(build / n) for n in ("SabberStoneCore.dll", "SoloStone.Plugin.dll")}
            if any(sha(client / "BepInEx/plugins" / n) != digest for n, digest in fingerprints.items()):
                raise ValueError(f"实验客户端插件或引擎与待测构建不同。待部署的两个 DLL 位于 {build}")
        control = Control(lab / "reports")
        control.ask("state")
    except (OSError, ValueError, RuntimeError) as exc:
        for id in wanted:
            rows[id]["live"] = {"status": "blocked", "reason": str(exc)}
        return
    for id in wanted:
        receipts = []
        smoke = not cases.get(id)
        scenarios = cases.get(id) or [{"name": "通用场面的真实拖牌", "setup": {"humanHand": id, "humanBoard": "CS2_182",
                                      "npcBoard": "CS2_182"}, "steps": [{"drag": "human/hand/" + id, "auto": True}]}]
        reason = "通用拖牌已结算，缺少本卡效果的专属实机断言" if smoke else None
        for index, case in enumerate(scenarios):
            try:
                play_case(control, id, case, deck, folder / f"live-{id}-{index}.json", smoke=smoke)
                receipts.append({"name": case["name"], "error": None})
            except NeedsSetup as exc:
                reason = str(exc)
            except Exception as exc:
                receipts.append({"name": case["name"], "error": str(exc)})
        status = "fail" if any(c["error"] for c in receipts) else "missing" if reason else "pass"
        rows[id]["live"] = {"status": status, "reason": reason, "cases": receipts, "build": fingerprints}
