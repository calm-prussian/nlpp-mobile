"""Hash-based Android resource updates, without building a transport archive.

Clone the installed tree on the device, push only changed payloads, verify every
file, then atomically switch the selection. The old tree and saves remain intact.
"""
from __future__ import annotations

from datetime import datetime, timezone
import json
import os
from pathlib import Path, PurePosixPath
import re
import shlex
import subprocess
import tempfile
import time
import uuid

from tools.LovePlusOfflineRelease import SCHEMA, safe_path

APP = "dev.yseternal.loveplus"
PERSISTENT = f"/storage/emulated/0/Android/data/{APP}/files"
CONTENT = PERSISTENT + "/LovePlusContent"
SELECTION = PERSISTENT + "/loveplus-content-root.txt"


def records(manifest: dict) -> dict[str, dict]:
    if (manifest.get("schema") != SCHEMA or manifest.get("runtimeVersion") != 3 or
            manifest.get("group") != "all" or manifest.get("requiredGroups") != ["all"]):
        raise ValueError("Sync requires a complete runtimeVersion 3 resource manifest")
    result = {}
    folded = set()
    for item in manifest["files"]:
        name = safe_path(item["path"])
        if (any(ord(c) < 32 for c in name) or name.casefold() in folded or
                name.startswith(("receipt-", ".sync-", "sync-history/")) or
                name in ("manifest.json", "CHANGELOG.md", "audio/.loveplus-receipt.json") or
                type(item["size"]) is not int or item["size"] < 0 or
                not re.fullmatch(r"[0-9a-f]{64}", item["sha256"])):
            raise ValueError(f"Invalid manifest record: {name}")
        folded.add(name.casefold())
        result[name] = item
    if not re.fullmatch(r"[0-9a-f]{64}", manifest.get("contentId", "")):
        raise ValueError("Invalid content identity")
    if sum(r["size"] for r in result.values()) != manifest.get("totalBytes"):
        raise ValueError("Manifest byte count mismatch")
    return result


def difference(previous: dict | None, current: dict) -> dict:
    before = records(previous) if previous else {}
    after = records(current)
    added = sorted(set(after) - set(before))
    changed = sorted(k for k in after.keys() & before.keys()
                     if (after[k]["size"], after[k]["sha256"]) !=
                     (before[k]["size"], before[k]["sha256"]))
    removed = sorted(set(before) - set(after))
    return {"added": added, "changed": changed, "removed": removed,
            "transferBytes": sum(after[k]["size"] for k in added + changed)}


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name(path.name + ".new")
    temporary.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    temporary.replace(path)


def record_version(directory: Path, manifest: dict, notes: list[str], previous: dict | None = None) -> Path:
    """Record prepared versions even when no phone is attached; never rewrite history."""
    records(manifest)
    history = directory / "sync-history"
    history.mkdir(parents=True, exist_ok=True)
    latest = history / "latest.json"
    if previous is None and latest.exists():
        previous = json.loads(latest.read_text(encoding="utf-8"))
    identity = manifest["contentId"]
    path = history / f"{identity}.json"
    if not path.exists():
        entry = {"createdUtc": datetime.now(timezone.utc).isoformat(),
                 "version": manifest["contentVersion"],
                 "previousVersion": previous["contentVersion"] if previous else None,
                 "previousContentId": previous["contentId"] if previous else None,
                 "notes": notes, "delta": difference(previous, manifest), "manifest": manifest}
        write_json(path, entry)
    write_json(latest, manifest)
    entries = [json.loads(p.read_text(encoding="utf-8")) for p in history.glob("*.json")
               if p.name != "latest.json"]
    lines = ["# 资源版本变更日志", "", "本日志记录已准备的资源；手机是否同步成功请查看对应 `.sync-report.json`。",
             "日常测试使用 `LovePlusOfflineRelease sync`，无需重新生成 `.lpcontent`。", ""]
    for entry in sorted(entries, key=lambda e: e["createdUtc"], reverse=True):
        delta = entry["delta"]
        lines += [f"## {entry['version']}（{entry['createdUtc']}）", "",
                  f"基线资源版本：{entry['previousVersion'] or '首次记录'}。内容 ID：`{entry['manifest']['contentId']}`。",
                  f"新增 {len(delta['added'])}，变更 {len(delta['changed'])}，移除 {len(delta['removed'])}；"
                  f"增量 {delta['transferBytes']:,} 字节。", ""]
        lines += [f"- {note}" for note in entry["notes"]]
        lines += [""]
        for kind, label in (("added", "新增"), ("changed", "变更"), ("removed", "移除")):
            lines += [f"- {label}：`{name}`" for name in delta[kind]]
        lines += [""]
    (directory / "CHANGELOG.md").write_text("\n".join(lines), encoding="utf-8")
    return path


def resource_root(value: str) -> str:
    if value.startswith("LovePlusContent/"):
        value = PERSISTENT + "/" + value
    if value.startswith("/sdcard/"):
        value = "/storage/emulated/0/" + value[len("/sdcard/"):]
    if (not value.startswith(CONTENT + "/") or str(PurePosixPath(value)) != value or
            ".." in PurePosixPath(value).parts or any(ord(c) < 32 for c in value)):
        raise ValueError("Resource destination must be inside this app's LovePlusContent directory")
    return value


class AdbDevice:
    def __init__(self, command: list[str]):
        self.command = command

    def shell(self, command: str) -> str:
        return subprocess.check_output(self.command + ["shell", command], text=True)

    def push(self, source: Path | str, destination: str) -> None:
        subprocess.run(self.command + ["push", str(source), destination], check=True)

    def exists(self, path: str) -> bool:
        return self.shell(f"if test -e {shlex.quote(path)}; then echo yes; fi").strip() == "yes"

    def verify(self, root: str, manifest: dict, work: Path) -> None:
        checks = work / "checks.sha256"
        checks.write_text("".join(f"{r['sha256']}  {name}\n" for name, r in records(manifest).items()), encoding="utf-8")
        remote = root + "/.sync-checks.sha256"
        self.push(checks, remote)
        result = subprocess.run(self.command + ["shell", f"cd {shlex.quote(root)} && sha256sum -c .sync-checks.sha256"],
                                capture_output=True, text=True)
        (work / "verification.log").write_text(result.stdout + result.stderr, encoding="utf-8")
        if result.returncode:
            raise ValueError(f"Device resource SHA-256 verification failed; see {work / 'verification.log'}")
        self.shell("rm " + shlex.quote(remote))


def sync_resources(files: dict[str, Path], manifest: dict, adb: list[str], history: Path,
                   notes: list[str], remote: str | None = None, device=None) -> dict:
    started = time.perf_counter()
    if not re.fullmatch(r"\d+\.\d+\.\d+(?:\.\d+)?", manifest["contentVersion"]):
        raise ValueError("Phone resource version must be numeric, e.g. 1.0.7")
    records(manifest)
    if set(files) != set(records(manifest)):
        raise ValueError("Sources differ from manifest")
    device = device or AdbDevice(adb)
    selected = (device.shell("cat " + shlex.quote(SELECTION)).strip()
                if device.exists(SELECTION) else CONTENT + "/v1")
    previous_root = resource_root(selected)
    previous = None
    if device.exists(previous_root):
        receipt = previous_root + "/receipt-all.json"
        if not device.exists(receipt):
            raise ValueError("Installed folder has no complete receipt; import a complete baseline before incremental sync")
        previous = json.loads(device.shell("cat " + shlex.quote(receipt)))
        records(previous)
    destination = resource_root(remote or CONTENT + "/versions/" + manifest["contentId"])
    delta = difference(previous, manifest)
    entry = record_version(history, manifest, notes, previous)
    work = history / "sync-runs" / (datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ") + "-" + uuid.uuid4().hex[:8])
    work.mkdir(parents=True)
    write_json(work / "target-manifest.json", manifest)
    if previous:
        write_json(work / "previous-manifest.json", previous)
    report = {"status": "preparing", "previousRoot": previous_root, "root": destination,
              "version": manifest["contentVersion"], "contentId": manifest["contentId"], "delta": delta,
              "payloadBytesTransferred": 0, "verifiedFiles": 0,
              "timings": {'localCopy': 0.0, 'payloadTransfer': 0.0, 'verification': 0.0}}
    def measured(phase, function, *args):
        phase_start = time.perf_counter()
        try:
            return function(*args)
        finally:
            report['timings'][phase] = time.perf_counter() - phase_start
    print(f"Resource delta: +{len(delta['added'])} / ~{len(delta['changed'])} / -{len(delta['removed'])}, "
          f"{delta['transferBytes']:,} bytes. Old resources and saves are retained.", flush=True)
    try:
        device.shell(f"am force-stop {APP}")
        if device.exists(destination):
            installed = json.loads(device.shell("cat " + shlex.quote(destination + "/receipt-all.json")))
            if installed != manifest:
                raise ValueError("Destination already exists with a different receipt; refusing to overwrite")
            print("Destination already exists; verifying without retransferring payloads.", flush=True)
            measured('verification', device.verify, destination, manifest, work)
        else:
            # An inactive device-local copy avoids re-sending GB of unchanged voice.
            available = int(device.shell("df -Pk " + shlex.quote(PERSISTENT)).strip().splitlines()[-1].split()[3]) * 1024
            required = max(manifest["totalBytes"], previous["totalBytes"] if previous else 0) + delta["transferBytes"] + 64 * 1024 * 1024
            if available < required:
                raise ValueError(f"Need {required:,} free device bytes to retain the old resource tree")
            stage = CONTENT + "/.sync-" + uuid.uuid4().hex
            report["stagingRoot"] = stage
            device.shell("mkdir -p " + shlex.quote(stage))
            if previous:
                print("Copying unchanged resources locally on the phone…", flush=True)
                measured('localCopy', device.shell, f"cp -R {shlex.quote(previous_root + '/.')} {shlex.quote(stage + '/')}")
            with tempfile.TemporaryDirectory(prefix="loveplus-delta-") as temporary:
                payload = Path(temporary) / "payload"
                payload.mkdir()
                for name in delta["added"] + delta["changed"]:
                    target = payload / name
                    target.parent.mkdir(parents=True, exist_ok=True)
                    try:
                        os.link(files[name], target)
                    except OSError:
                        import shutil
                        shutil.copyfile(files[name], target)
                if delta["added"] or delta["changed"]:
                    measured('payloadTransfer', device.push, str(payload) + "/.", stage + "/")
                    report["payloadBytesTransferred"] = delta["transferBytes"]
            # Only manifest-owned obsolete files are removed, and only in the copy.
            for name in delta["removed"]:
                device.shell("rm -f " + shlex.quote(stage + "/" + name))
            print(f"Verifying all {len(manifest['files'])} files on the phone…", flush=True)
            measured('verification', device.verify, stage, manifest, work)
            device.push(work / "target-manifest.json", stage + "/receipt-all.json")
            device.shell(f"mkdir -p {shlex.quote(str(PurePosixPath(destination).parent))} && "
                         f"mv {shlex.quote(stage)} {shlex.quote(destination)}")
        report["verifiedFiles"] = len(manifest["files"])
        device.shell("mkdir -p " + shlex.quote(destination + "/sync-history"))
        device.push(entry, destination + "/sync-history/" + entry.name)
        device.push(history / "CHANGELOG.md", destination + "/CHANGELOG.md")
        # ADB can leave copied directories owned by shell with mode 0770.
        # Hashes checked by shell still pass when the app cannot enter them.
        content = PurePosixPath(CONTENT)
        parents = [parent for parent in PurePosixPath(destination).parents
                   if parent == content or content in parent.parents]
        if parents:
            package = device.shell("cmd package list packages -U " + shlex.quote(APP))
            identity = re.search(rf"^package:{re.escape(APP)} uid:(\d+)$", package, re.MULTILINE)
            app_uid = identity.group(1) if identity else device.shell("stat -c %u " + shlex.quote(PERSISTENT)).strip()
            for parent in parents:
                quoted = shlex.quote(str(parent))
                owner, mode = device.shell("stat -c '%u %a' " + quoted).split()
                # The app can already traverse its own directories, which ADB may not chmod.
                access = 0o500 if owner == app_uid else 0o005
                if (int(mode, 8) & access) != access:
                    device.shell("chmod a+rx " + quoted)
        device.shell("chmod -R a+rX " + shlex.quote(destination))
        selection = work / "selection.txt"
        selection.write_text(destination, encoding="utf-8")
        device.push(selection, SELECTION + ".new")
        device.shell("chmod a+r " + shlex.quote(SELECTION + ".new"))
        device.shell(f"am force-stop {APP}")
        device.shell(f"if test -f {shlex.quote(SELECTION)}; then cp {shlex.quote(SELECTION)} "
                     f"{shlex.quote(SELECTION + '.previous')}; fi && mv {shlex.quote(SELECTION + '.new')} {shlex.quote(SELECTION)}")
        report["status"] = "complete"
        report["completedUtc"] = datetime.now(timezone.utc).isoformat()
        report['timings']['totalSeconds'] = time.perf_counter() - started
        write_json(work / "report.json", report)
        device.push(work / "report.json", destination + "/.sync-report.json")
        print(f"Activated {manifest['contentVersion']}: {destination}\nReport: {work / 'report.json'}", flush=True)
        return report
    except Exception as error:
        report.update(status="failed", error=str(error))
        report['timings']['totalSeconds'] = time.perf_counter() - started
        write_json(work / "report.json", report)
        raise
