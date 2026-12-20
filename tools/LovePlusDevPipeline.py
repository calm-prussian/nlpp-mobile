"""Serialized Android builds and explicit phone handoff for parallel Git worktrees.

State lives in Git's common directory, so every checkout uses the same locks,
version counter and persistent phone lease. No command opens the game.
"""
from __future__ import annotations

import argparse
from contextlib import contextmanager
from datetime import datetime, timezone
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import shlex
import shutil
import subprocess
import sys
import time
import uuid

from tools.LovePlusResourceSync import APP, PERSISTENT, SELECTION, resource_root

ROOT = Path(__file__).resolve().parents[1]
UNITY = "/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MacOS/Unity"
IMPORTS = {
    "Assets/Resources/LovePlusDemo": "unity-assets/bootstrap/LovePlusDemo",
    "Assets/LovePlusContent/LovePlusDemo": "unity-assets/content/LovePlusDemo",
    "Assets/LovePlusDemo/Source": "unity-assets/editor-capture",
    "Assets/LovePlusDemo/Art": "unity-assets/bootstrap/AppIcon",
}

LEGACY_IMPORTS = {
    "unity-assets/bootstrap/LovePlusDemo": ("resource/bootstrap/LovePlusDemo",),
    "unity-assets/content/LovePlusDemo": ("resource/unity/LovePlusDemo",),
    "unity-assets/editor-capture": ("resource/models/editor-capture", "resource/unity-source"),
    "unity-assets/bootstrap/AppIcon": ("resource/bootstrap/AppIcon",),
}


def import_source(worker: Path, canonical: str) -> Path:
    source = worker / canonical
    if source.exists():
        return source
    for legacy_rel in LEGACY_IMPORTS.get(canonical, ()):
        legacy = worker / legacy_rel
        if legacy.is_dir():
            return legacy
    return source


def now() -> str:
    return datetime.now(timezone.utc).isoformat()


def read_json(path: Path, default=None):
    return json.loads(path.read_text(encoding="utf-8")) if path.exists() else default


def write_json(path: Path, value) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name(path.name + "." + uuid.uuid4().hex + ".tmp")
    temporary.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    temporary.replace(path)


def measured(timings: dict, phase: str, function, *args, **kwargs):
    started = time.perf_counter()
    try:
        return function(*args, **kwargs)
    finally:
        timings[phase] = time.perf_counter() - started


def digest(path: Path) -> str:
    value = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            value.update(block)
    return value.hexdigest()


def run(args, cwd=None, **kwargs) -> str:
    return subprocess.check_output([str(x) for x in args], cwd=cwd, text=True, **kwargs).strip()


def git(root: Path, *args) -> str:
    return run(["git", "-C", root, *args])


def common_state(root: Path) -> Path:
    return Path(git(root, "rev-parse", "--path-format=absolute", "--git-common-dir")) / "loveplus-dev"


@contextmanager
def exclusive(state: Path, name: str, owner: str):
    """Kernel lock releases on process death; metadata is diagnostic only."""
    state.mkdir(parents=True, exist_ok=True)
    with (state / (name + ".lock")).open("a+") as stream:
        try:
            fcntl.flock(stream, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            raise RuntimeError(f"{name} is occupied: {read_json(state / (name + '.owner.json'), {})}") from None
        metadata = {"owner": owner, "pid": os.getpid(), "startedUtc": now(), "active": True}
        write_json(state / (name + ".owner.json"), metadata)
        try:
            yield
        finally:
            metadata.update(active=False, endedUtc=now())
            write_json(state / (name + ".owner.json"), metadata)
            fcntl.flock(stream, fcntl.LOCK_UN)


def lock_status(state: Path, name: str) -> dict:
    state.mkdir(parents=True, exist_ok=True)
    metadata = read_json(state / (name + ".owner.json"), {})
    with (state / (name + ".lock")).open("a+") as stream:
        try:
            fcntl.flock(stream, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            return {**metadata, "active": True}
        fcntl.flock(stream, fcntl.LOCK_UN)
    return {**metadata, "active": False}


def content_id(value: str) -> str:
    if not re.fullmatch(r"[a-f0-9]{64}", value):
        raise ValueError("content ID must be 64 lowercase hexadecimal characters")
    return value


def clone_path(source: Path, destination: Path) -> None:
    """No hardlinks: build preprocessors are allowed to write their copy."""
    if destination.exists() or destination.is_symlink():
        raise ValueError(f"Destination already exists: {destination}")
    destination.parent.mkdir(parents=True, exist_ok=True)
    if sys.platform == "darwin":
        subprocess.run(["/bin/cp", "-cR" if source.is_dir() else "-c", str(source), str(destination)], check=True)
    elif source.is_dir():
        shutil.copytree(source, destination, symlinks=True)
    else:
        shutil.copy2(source, destination)


def source_hashes(worker: Path) -> dict:
    return {str(p.relative_to(worker)): digest(p) for p in (worker / "Assets").rglob("*.cs")}


def clear_owned_settings(state: Path, worker: Path) -> None:
    """Restore only the exact settings file last written by our own builder."""
    name = "ProjectSettings/ProjectSettings.asset"
    path = worker / name
    owned = read_json(state / "worker-settings.json", {})
    if owned.get("sha256") == digest(path):
        path.write_bytes(subprocess.check_output(["git", "-C", str(worker), "show", "HEAD:" + name]))


def clean_worker(state: Path, worker: Path) -> None:
    clear_owned_settings(state, worker)
    changes = git(worker, "status", "--porcelain", "--untracked-files=normal")
    if changes:
        raise ValueError("Build worker has uncommitted changes; preserve/review them before integrating:\n" + changes)


def preflight(config: dict) -> list[str]:
    worker = Path(config["worker"])
    problems = []
    if config.get("workerBranch") and git(worker, "branch", "--show-current") != config["workerBranch"]:
        problems.append("The fixed worker is on an unexpected Git branch")
    if (worker / "Temp/UnityLockfile").exists():
        # On macOS a crashed Editor may leave this file. Never delete it blindly.
        result = subprocess.run(["lsof", str(worker / "Temp/UnityLockfile")], capture_output=True)
        if result.returncode == 0:
            problems.append("A Unity Editor is using the fixed worker; close that Editor first")
    for imported, canonical in IMPORTS.items():
        path = worker / imported
        if not path.is_symlink() or path.resolve() != import_source(worker, canonical).resolve():
            problems.append(f"Missing or unexpected import link: {imported}")
    required = [
        "Assets/Plugins/Android/arm64-v8a/libloveplus_vorbis.so",
        "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity",
        "Assets/LovePlusDemo/Editor/LovePlusDeveloperBuilder.cs",
        "build/dream-p3/native-bindings.json", "tools/data/dream_presentation_bindings.json",
    ]
    if os.environ.get("LOVEPLUS_VERIFY_EXTRACTED_SOURCES") == "1":
        required.extend([
            "extracted/partition0/exefs/code.bin", "extracted/patch",
            "extracted/partition0/romfs/script/bin/script",
        ])
    for name in required:
        if not (worker / name).exists():
            problems.append("Missing build input: " + name)
    for canonical, legacy in (
        ("unity-assets/bootstrap/AppIcon/NewLovePlusAppIcon.png", "resource/bootstrap/AppIcon/NewLovePlusAppIcon.png"),
        ("unity-assets/bootstrap/LovePlusDemo/Fonts/NotoSansCJKjp-Regular.otf", "resource/bootstrap/LovePlusDemo/Fonts/NotoSansCJKjp-Regular.otf"),
    ):
        if not (worker / canonical).exists() and not (worker / legacy).exists():
            problems.append("Missing build input: " + canonical)
    if not Path(config["unity"]).is_file():
        problems.append("Unity executable is unavailable")
    if "adb" in config and not Path(config["adb"]).is_file():
        problems.append("ADB executable is unavailable")
    if "signing" in config:
        for field in ("key", "passwordFile"):
            if not Path(config["signing"][field]).is_file():
                problems.append("Signing input is unavailable: " + field)
    if not Path(config["assetPython"]).is_file():
        problems.append("Asset Python executable is unavailable")
    else:
        result = subprocess.run([config["assetPython"], "-c", "import PIL"], capture_output=True)
        if result.returncode:
            problems.append("Asset Python cannot import Pillow")
    return problems


def allocate_version(state: Path, config: dict, version: str) -> int:
    """Caller holds the build lock. Never recycle failed/interrupted builds."""
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        raise ValueError("Use an explicit application version such as 1.0.32")
    ledger = read_json(state / "versions.json", {"lastCode": 0, "entries": []})
    for entry in ledger["entries"]:
        if entry.get("version") == version:
            raise ValueError("Application version already reserved; choose a new version")
    floor = max(config.get("versionFloor", 0), ledger["lastCode"])
    for root in config.get("versionRoots", []):
        for path in Path(root).glob("**/apk-build.json"):
            metadata = read_json(path, {})
            floor = max(floor, int(metadata.get("versionCode", 0)))
    code = floor + 1
    ledger["lastCode"] = code
    ledger["entries"].append({"version": version, "versionCode": code, "reservedUtc": now()})
    write_json(state / "versions.json", ledger)
    return code


def claim_phone(state: Path, owner: str, reason: str) -> dict:
    with exclusive(state, "device-operation", owner):
        if (state / "phone-lease.json").exists():
            raise RuntimeError("Phone is reserved: " + json.dumps(read_json(state / "phone-lease.json"), ensure_ascii=False))
        lease = {"token": uuid.uuid4().hex, "owner": owner, "reason": reason,
                 "claimedUtc": now(), "phase": "reserved"}
        write_json(state / "phone-lease.json", lease)
        return lease


def require_lease(state: Path, token: str) -> dict:
    lease = read_json(state / "phone-lease.json", {})
    if not token or lease.get("token") != token:
        raise ValueError("Phone lease token does not match; claim the phone first")
    return lease


def release_phone(state: Path, token: str, result: str = "unchecked") -> None:
    with exclusive(state, "device-operation", "release"):
        lease = require_lease(state, token)
        if result == "accepted" and lease.get("phase") != "user-testing":
            raise ValueError("Only an installed version in user testing can be accepted")
        lease["releasedUtc"] = now()
        lease["userResult"] = result
        if result == "accepted" and lease.get("artifact"):
            job = read_json(Path(lease["artifact"]) / "job.json")
            write_json(state / "accepted.json", {"artifact": lease["artifact"], "commit": job["commit"],
                       "versionCode": job["versionCode"], "resources": job["resources"], "acceptedUtc": now()})
        write_json(state / "phone-history" / (lease["token"] + ".json"), lease)
        (state / "phone-lease.json").unlink()


def unity_build(config: dict, output: Path, version: str, code: int, profile: str, bundles=False) -> None:
    worker = Path(config["worker"])
    issues = preflight(config)
    if issues:
        raise ValueError("Build preflight failed:\n" + "\n".join(issues))
    env = dict(os.environ, LOVEPLUS_ASSET_PYTHON=config["assetPython"],
               LOVEPLUS_PIPELINE_WORKER=str(worker), LOVEPLUS_PIPELINE_PROFILE=profile,
               LOVEPLUS_PIPELINE_BUNDLES="1" if bundles else "0",
               LOVEPLUS_RELEASE_OUTPUT=str(output), LOVEPLUS_RELEASE_VERSION=version,
               LOVEPLUS_RELEASE_VERSION_CODE=str(code), LOVEPLUS_RELEASE_DEVELOPMENT="0")
    # Do not accidentally load the developer's Editor test save/content overrides.
    for key in ("LOVEPLUS_EXTERNAL_CONTENT_ROOT", "LOVEPLUS_DEMO_SAVE_ROOT"):
        env.pop(key, None)
    subprocess.run([config["unity"], "-buildTarget", "Android", "-batchmode", "-nographics", "-quit",
                    "-projectPath", str(worker), "-executeMethod",
                    "LovePlus.Demo.Editor.LovePlusDeveloperBuilder.BuildFromCommandLine",
                    "-logFile", str(output / "unity-build.log")], cwd=worker, env=env, check=True)


def sign_apk(config: dict, output: Path) -> dict:
    signing = config["signing"]
    sdk = Path(config["unity"]).parents[3] / "PlaybackEngines/AndroidPlayer"
    binaries = sdk / "SDK/build-tools" / config.get("buildTools", "34.0.0")
    env = dict(os.environ, JAVA_HOME=str(sdk / "OpenJDK"))
    unsigned = output / "LovePlus.apk"
    signed = output / "LovePlus.signed.apk"
    def command(args):
        return run([binaries / args[0], *args[1:]], env=env)
    command(["apksigner", "sign", "--ks", signing["key"], "--ks-key-alias", signing["alias"],
             "--ks-pass", "file:" + signing["passwordFile"], "--v4-signing-enabled", "false",
             "--out", str(signed), str(unsigned)])
    verification = command(["apksigner", "verify", "--verbose", "--print-certs", str(signed)])
    if signing["certificateSha256"] not in verification:
        raise ValueError("APK certificate differs from the configured release certificate")
    command(["zipalign", "-c", "4", str(signed)])
    metadata = read_json(output / "apk-build.json")
    badging = command(["aapt", "dump", "badging", str(signed)])
    if (f"versionCode='{metadata['versionCode']}'" not in badging or
            f"versionName='{metadata['version']}'" not in badging or "application-debuggable" in badging):
        raise ValueError("APK version/non-Development flags do not match")
    signed.replace(unsigned)
    metadata.update(sha256=digest(unsigned), size=unsigned.stat().st_size,
                    customKeystore=True, certificateSha256=signing["certificateSha256"])
    write_json(output / "apk-build.json", metadata)
    (output / "signature-verification.txt").write_text(verification, encoding="utf-8")
    return metadata


def prepare_resources(config: dict, output: Path, content: Path, version: str) -> dict:
    """Reuse the original collector/manifest contracts and freeze independent files."""
    from tools.LovePlusOfflineRelease import collect, build_manifest
    from tools.LovePlusResourceSync import records
    options = {parameter: Path(config[key]) for key, parameter in
               (("compiledRoot", "compiled_root"), ("streamingRoot", "streaming_root")) if config.get(key)}
    files = collect(Path(config["worker"]), content, "android", **options)
    manifest = build_manifest(files, version, "android", requirements_root=Path(config["worker"]))
    records(manifest)
    folder = output / "resources"
    folder.mkdir()
    manifest_records = records(manifest)
    for name, source in files.items():
        target = folder / name
        clone_path(source.resolve(), target)
        if digest(target) != manifest_records[name]["sha256"]:
            raise ValueError("Resource changed while freezing: " + name)
    write_json(folder / "manifest.json", manifest)
    return {"contentId": manifest["contentId"], "manifest": str(folder / "manifest.json")}


def requirements_at_commit(worker: Path, commit: str) -> tuple[str, ...]:
    from tools.LovePlusCapsuleResourceAudit import (REQUIREMENTS, LEGACY_CONSUMER, TUTORIAL_CONSUMER,
        DATE_PREPARATION_CONSUMER, requirements_from_declaration)
    paths = set(git(worker, "ls-tree", "-r", "--name-only", commit, "--",
                    REQUIREMENTS.as_posix(), LEGACY_CONSUMER.as_posix(), TUTORIAL_CONSUMER.as_posix(),
                    DATE_PREPARATION_CONSUMER.as_posix()).splitlines())
    declaration = (json.loads(git(worker, "show", commit + ":" + REQUIREMENTS.as_posix()))
                   if REQUIREMENTS.as_posix() in paths else None)
    if REQUIREMENTS.as_posix() in paths and declaration is None:
        raise ValueError("Invalid null offline resource requirements declaration")
    return requirements_from_declaration(declaration, LEGACY_CONSUMER.as_posix() in paths,
                                         TUTORIAL_CONSUMER.as_posix() in paths,
                                         DATE_PREPARATION_CONSUMER.as_posix() in paths)


def inspect_code_only_resources(worker: Path, identifier: str, manifest_path: Path | None,
                                index_path: Path | None = None, *, required=None,
                                rom_index_path: Path | None = None) -> tuple[dict, dict[str, bytes]]:
    """Bind the requested ID to immutable local metadata; never read large payloads or a phone."""
    from tools.LovePlusCapsuleResourceAudit import (TUTORIAL_RESOURCE, DATE_PREPARATION_RESOURCE, required_resources,
                                                   validate_requirements, validate_required_index)
    from tools.LovePlusResourceSync import records
    identifier = content_id(identifier)
    required = validate_requirements(required_resources(worker) if required is None else required)
    contract = {"contentId": identifier, "manifest": None}
    if manifest_path is None:
        if required or index_path is not None:
            raise ValueError("Code-only resource compatibility requires --content-manifest; "
                             "supply its matching --content-index if stored separately")
        return contract, {}  #Older code has no newly declared dependency.
    manifest_path = Path(manifest_path)
    manifest_bytes = manifest_path.read_bytes(); manifest = json.loads(manifest_bytes)
    if not isinstance(manifest, dict):
        raise ValueError("Compatibility manifest must be an object")
    try:
        entries = records(manifest)
    except (KeyError, TypeError, AttributeError) as error:
        raise ValueError("Invalid compatibility manifest records") from error
    version = manifest.get("contentVersion")
    if not isinstance(version, str) or not version:
        raise ValueError("Compatibility manifest lacks contentVersion")
    canonical = [{"path": name, "size": row["size"], "sha256": row["sha256"]}
                 for name, row in sorted(entries.items())]
    identity = hashlib.sha256(json.dumps({"version": version, "files": canonical},
                              sort_keys=True, separators=(",", ":")).encode()).hexdigest()
    if manifest["contentId"] != identifier or identity != identifier:
        raise ValueError("Compatibility manifest does not prove the requested content ID")
    if "rom/rom-index.json" in entries:
        if not (worker / "Assets/LovePlusRuntime/Runtime/LovePlusRomDirectStore.cs").is_file():
            raise ValueError("This code root does not support ROM-direct dependencies")
        from tools.LovePlusCodeContentCompatibility import inspect_rom_dependencies
        proof, frozen = inspect_rom_dependencies(manifest_path, manifest_bytes, entries, required,
                                                index_path=index_path, rom_index_path=rom_index_path)
        contract["compatibility"] = proof
        return contract, frozen
    index_names = [name for name in ("unity-index.json", "extra/unity-index.json") if name in entries]
    if not index_names:
        raise ValueError("Compatibility manifest lacks unity-index.json")
    if len(index_names) != 1:
        raise ValueError("Compatibility manifest has ambiguous Unity indexes")
    index_name = index_names[0]
    bundle_prefix = "extra/" if index_name.startswith("extra/") else ""
    index_bytes = (Path(index_path) if index_path is not None else manifest_path.parent / index_name).read_bytes()
    index_hash = hashlib.sha256(index_bytes).hexdigest(); record = entries[index_name]
    if len(index_bytes) != record["size"] or index_hash != record["sha256"]:
        raise ValueError("Compatibility index differs from the manifest")
    index = json.loads(index_bytes)
    if not isinstance(index, dict) or index.get("schema") != "loveplus-unity-index-v1" or index.get("target") != "Android":
        raise ValueError("Code-only APK requires an Android compatibility index")
    checked_assets = validate_required_index(index, "android", required)
    for checked in checked_assets:
        bundle = entries.get((checked["bundle"] if checked["bundle"].startswith("extra/") else bundle_prefix + checked["bundle"]))
        if bundle is None or (bundle["size"], bundle["sha256"]) != (checked["size"], checked["sha256"]):
            raise ValueError("Required resource bundle differs from compatibility manifest records: " + checked["resource"])
    contract["compatibility"] = {"schema": "loveplus-code-only-compatibility-v1",
        "requiredResources": list(required), "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
        "indexSha256": index_hash, "manifest": "content-compatibility/manifest.json",
        "index": "content-compatibility/unity-index.json"}
    if TUTORIAL_RESOURCE in required or DATE_PREPARATION_RESOURCE in required:
        #Keep historical Capsule-only v1 proofs byte-contract compatible. New
        #Panel code freezes every expanded asset and every required bundle.
        proof = contract["compatibility"]
        proof["schema"] = "loveplus-code-only-compatibility-v2"
        proof["requiredAssets"] = [{key: asset[key] for key in ("resource", "address", "bundle")}
                                   for asset in checked_assets]
        bundles = {}
        for asset in checked_assets:
            name = asset["bundle"] if asset["bundle"].startswith("extra/") else bundle_prefix + asset["bundle"]
            bundles[name] = dict(path=name, size=asset["size"], sha256=asset["sha256"])
        proof["requiredBundles"] = [bundles[path] for path in sorted(bundles)]
        proof["payloadVerified"] = False
    return contract, {"manifest.json": manifest_bytes, "unity-index.json": index_bytes}


def freeze_code_only_proof(output: Path, files: dict[str, bytes]) -> None:
    if not files:
        return
    folder = output / "content-compatibility"; folder.mkdir()
    for name, raw in files.items():
        (folder / name).write_bytes(raw)


def verify_code_only_proof(artifact: Path, contract: dict) -> None:
    proof = contract.get("compatibility")
    if proof is None:
        return  #Pre-existing artifacts retain their existing deployment contract.
    if isinstance(proof, dict) and proof.get("schema") == "loveplus-code-only-compatibility-v3":
        if (contract.get("manifest") is not None or proof.get("manifest") != "content-compatibility/manifest.json" or
                proof.get("romIndex") != "content-compatibility/rom-index.json" or
                proof.get("index") not in (None, "content-compatibility/unity-index.json") or
                not isinstance(proof.get("requiredResources"), list)):
            raise ValueError("Invalid frozen ROM-direct compatibility proof")
        checked, _ = inspect_code_only_resources(Path(), contract['contentId'], artifact / proof['manifest'],
            artifact / proof['index'] if proof.get('index') else None, required=proof['requiredResources'],
            rom_index_path=artifact / proof['romIndex'])
        if checked['compatibility'] != proof:
            raise ValueError("Frozen ROM-direct compatibility proof differs from build metadata")
        return
    if (contract.get("manifest") is not None or not isinstance(proof, dict) or
            proof.get("schema") not in ("loveplus-code-only-compatibility-v1", "loveplus-code-only-compatibility-v2") or
            proof.get("manifest") != "content-compatibility/manifest.json" or
            proof.get("index") != "content-compatibility/unity-index.json" or
            not isinstance(proof.get("requiredResources"), list)):
        raise ValueError("Invalid frozen code-only compatibility proof")
    checked, _ = inspect_code_only_resources(Path(), contract["contentId"], artifact / proof["manifest"],
                                             artifact / proof["index"], required=proof["requiredResources"])
    if checked["compatibility"] != proof:
        raise ValueError("Frozen compatibility proof differs from build metadata")


def build(state: Path, config: dict, args) -> dict:
    with exclusive(state, "build", args.owner), exclusive(state, "device-operation", "Android build"):
        started = time.perf_counter()
        worker = Path(config["worker"])
        clean_worker(state, worker)
        problems = preflight(config)
        if problems:
            raise ValueError("Build preflight failed:\n" + "\n".join(problems))
        resources, proof = (inspect_code_only_resources(worker, args.content_id,
                             getattr(args, "content_manifest", None), getattr(args, "content_index", None))
                            if args.content_id else (None, {}))
        code = allocate_version(state, config, args.version)
        output = Path(config["output"]) / f"{args.version}-code{code}"
        output.mkdir(parents=True)
        job = {"status": "building", "owner": args.owner, "version": args.version, "versionCode": code,
               "profile": args.profile, "commit": git(worker, "rev-parse", "HEAD"), "startedUtc": now(), "timings": {}}
        if args.content_id:
            job["resources"] = resources
        write_json(output / "job.json", job)
        before = source_hashes(worker)
        try:
            freeze_code_only_proof(output, proof)
            measured(job['timings'], 'unityBuild', unity_build, config, output, args.version, code, args.profile, args.bundles)
            if before != source_hashes(worker):
                raise ValueError("Build preprocessors changed C# source; review generated sources before delivery")
            job["apk"] = measured(job['timings'], 'signing', sign_apk, config, output)
            if args.content:
                job["resources"] = measured(job['timings'], 'resourceFreeze', prepare_resources, config, output, args.content.resolve(), args.resource_version)
            job.update(status="ready", completedUtc=now(), sourceHashes=before)
        except BaseException as error:
            job.update(status="failed", error=str(error), completedUtc=now())
            raise
        finally:
            job['timings']['totalSeconds'] = time.perf_counter() - started
            settings = worker / "ProjectSettings/ProjectSettings.asset"
            write_json(state / "worker-settings.json", {"sha256": digest(settings)})
            write_json(output / "job.json", job)
        return {"artifact": str(output), "versionCode": code, "status": job["status"], "timings": job['timings']}


def adopt_artifact(state: Path, config: dict, args) -> dict:
    """Register an already signed, versioned APK without rebuilding or installing."""
    with exclusive(state, "build", args.owner):
        worker = Path(config["worker"])
        commit = git(worker, "rev-parse", "--verify", "--end-of-options", args.commit + "^{commit}")
        resources, proof = (inspect_code_only_resources(worker, args.content_id,
                             getattr(args, "content_manifest", None), getattr(args, "content_index", None),
                             required=requirements_at_commit(worker, commit)) if args.content_id else (None, {}))
        source = args.apk_dir.resolve()
        metadata = read_json(source / "apk-build.json")
        if not metadata or metadata.get("development") or digest(source / "LovePlus.apk") != metadata["sha256"]:
            raise ValueError("Existing APK metadata/hash is invalid or Development")
        sdk = Path(config["unity"]).parents[3] / "PlaybackEngines/AndroidPlayer"
        binaries = sdk / "SDK/build-tools" / config.get("buildTools", "34.0.0")
        env = dict(os.environ, JAVA_HOME=str(sdk / "OpenJDK"))
        verification = run([binaries / "apksigner", "verify", "--verbose", "--print-certs", source / "LovePlus.apk"], env=env)
        if config["signing"]["certificateSha256"] not in verification:
            raise ValueError("Existing APK certificate differs from the release certificate")
        badging = run([binaries / "aapt", "dump", "badging", source / "LovePlus.apk"], env=env)
        if (f"versionCode='{metadata['versionCode']}'" not in badging or
                f"versionName='{metadata['version']}'" not in badging or "application-debuggable" in badging):
            raise ValueError("Existing APK version/non-Development flags do not match")
        output = Path(config["output"]) / f"{metadata['version']}-code{metadata['versionCode']}"
        output.mkdir(parents=True, exist_ok=False)
        job = {"status": "preparing", "version": metadata["version"], "versionCode": metadata["versionCode"],
               "owner": args.owner, "commit": commit, "profile": "external", "apk": metadata,
               "sourceProvenance": "Caller-supplied original build commit; APK signature/hash/version verified",
               "startedUtc": now()}
        write_json(output / "job.json", job)
        try:
            freeze_code_only_proof(output, proof)
            clone_path(source / "LovePlus.apk", output / "LovePlus.apk")
            if digest(output / "LovePlus.apk") != metadata["sha256"]:
                raise ValueError("APK changed during adoption")
            write_json(output / "apk-build.json", metadata)
            job["resources"] = (prepare_resources(config, output, args.content.resolve(), args.resource_version)
                                if args.content else resources)
            ledger = read_json(state / "versions.json", {"lastCode": 0, "entries": []})
            if any(e["versionCode"] == metadata["versionCode"] or e.get("version") == metadata["version"]
                   for e in ledger["entries"]):
                raise ValueError("This application version/code is already registered")
            ledger["lastCode"] = max(ledger["lastCode"], metadata["versionCode"])
            ledger["entries"].append({"version": metadata["version"], "versionCode": metadata["versionCode"],
                                      "reservedUtc": now(), "external": True})
            write_json(state / "versions.json", ledger)
            job.update(status="ready", completedUtc=now())
        except BaseException as error:
            job.update(status="failed", error=str(error), completedUtc=now())
            raise
        finally:
            write_json(output / "job.json", job)
        return {"artifact": str(output), "status": "ready", "versionCode": metadata["versionCode"]}


def device_shell(adb: list[str], command: str) -> str:
    return run([*adb, "shell", command])


def save_hashes(adb: list[str]) -> dict:
    directory = PERSISTENT + "/LovePlusSaves"
    output = device_shell(adb, "if test -d " + shlex.quote(directory) + "; then cd " +
                          shlex.quote(directory) + " && find . -type f -exec sha256sum {} +; fi")
    values = {}
    for line in output.splitlines():
        checksum, name = line.split(None, 1)
        relative = name.removeprefix("./")
        if not re.fullmatch(r"[a-f0-9]{64}", checksum) or Path(relative).is_absolute() or ".." in Path(relative).parts:
            raise ValueError("Unexpected save hash response")
        values[relative] = checksum
    return values


def installed_package(adb: list[str]) -> tuple[int, str]:
    output = device_shell(adb, "dumpsys package " + APP)
    match = re.search(r"versionCode=(\d+)", output)
    name = re.search(r"versionName=([^\s]+)", output)
    if not match or not name:
        raise ValueError("Installed LovePlus package/version could not be read")
    return int(match.group(1)), name.group(1)


def deploy(state: Path, config: dict, artifact: Path, token: str, serial: str) -> dict:
    started = time.perf_counter()
    artifact = artifact.resolve()
    job = read_json(artifact / "job.json")
    if not job or job.get("status") != "ready":
        raise ValueError("Deploy requires a completed pipeline artifact")
    apk = artifact / "LovePlus.apk"
    if digest(apk) != job["apk"]["sha256"]:
        raise ValueError("APK hash differs from frozen build metadata")
    verify_code_only_proof(artifact, job["resources"])
    adb = [config["adb"], "-s", serial]
    with exclusive(state, "device-operation", "install"):
        lease = require_lease(state, token)
        if lease["phase"] != "reserved":
            raise ValueError("Phone is in user testing or needs attention; explicitly release and reclaim it first")
        subprocess.run(adb + ["wait-for-device"], timeout=15, check=True)
        current_code, _ = installed_package(adb)
        if job["versionCode"] <= current_code:
            raise ValueError("Refusing same-version or older APK; build with a new version code")
        selected = device_shell(adb, "cat " + shlex.quote(SELECTION)).strip()
        selected = resource_root(selected)
        contract = job["resources"]
        expected = content_id(contract["contentId"])
        previous_manifest = read_json_response(adb, selected + "/receipt-all.json")
        previous_id = content_id(previous_manifest["contentId"])
        if not contract.get("manifest") and previous_id != expected:
            raise ValueError("Code-only APK requires a different content ID; refusing silent resource rollback")
        report_dir = state / "deployments" / (now().replace(":", "-") + "-" + uuid.uuid4().hex[:8])
        report_dir.mkdir(parents=True)
        lease.update(phase="installing", artifact=str(artifact), serial=serial)
        write_json(state / "phone-lease.json", lease)
        result = {"status": "installing", "artifact": str(artifact), "versionCode": job["versionCode"],
                  "serial": serial, "previousRoot": selected, "startedUtc": now(), "gameStarted": False,
                  "timings": {'resourceSync': 0.0}}
        write_json(report_dir / "report.json", result)
        synced = False
        try:
            device_shell(adb, "am force-stop " + APP)
            before = save_hashes(adb)
            backup = report_dir / "saves"
            if before:
                subprocess.run(adb + ["pull", PERSISTENT + "/LovePlusSaves", str(backup)], check=True)
                for name, checksum in before.items():
                    if digest(backup / name) != checksum:
                        raise ValueError("Latest player save backup did not verify")
            write_json(report_dir / "saves-before.json", before)
            # Freeze resource payloads on disk at build time, recheck before sync.
            if contract.get("manifest"):
                from tools.LovePlusResourceSync import records, sync_resources
                manifest_path = Path(contract["manifest"])
                manifest = read_json(manifest_path)
                if manifest["contentId"] != expected:
                    raise ValueError("Resource manifest differs from APK contract")
                from tools.LovePlusExternalContent import sha256_file
                files = {name: manifest_path.parent / name for name in records(manifest)}
                for name, record in records(manifest).items():
                    if files[name].stat().st_size != record["size"] or sha256_file(files[name]) != record["sha256"]:
                        raise ValueError("Frozen resource changed: " + name)
                synced = True  # Roll back selection even if activation succeeds then reporting fails.
                measured(result['timings'], 'resourceSync', sync_resources, files, manifest, adb, state / "resource-history", ["Pipeline " + job["version"]])
            measured(result['timings'], 'apkInstall', subprocess.run, adb + ["install", "-r", str(apk)], check=True)
            code, version = installed_package(adb)
            remote_apk = device_shell(adb, "pm path " + APP).removeprefix("package:")
            remote_hash = device_shell(adb, "sha256sum " + shlex.quote(remote_apk)).split()[0]
            if (code, version, remote_hash) != (job["versionCode"], job["version"], job["apk"]["sha256"]):
                raise ValueError("Installed APK identity does not match build artifact")
            after = save_hashes(adb)
            write_json(report_dir / "saves-after.json", after)
            if before != after:
                raise ValueError("Player files changed during deployment; retain backups, do not auto-restore")
            actual_root = resource_root(device_shell(adb, "cat " + shlex.quote(SELECTION)).strip())
            actual_id = read_json_response(adb, actual_root + "/receipt-all.json")["contentId"]
            if actual_id != expected:
                raise ValueError("Selected resources differ from the APK contract")
            result.update(status="installed", completedUtc=now(), resourceRoot=actual_root,
                          contentId=actual_id, savesPreserved=len(before), apkSha256=remote_hash)
            lease.update(phase="user-testing", installedVersion=version, versionCode=code)
        except BaseException as error:
            # Only restore selection when the new APK was not installed. Otherwise
            # retain its matching resources and report the incomplete verification.
            try:
                installed_code, _ = installed_package(adb)
                if synced and installed_code == current_code:
                    selection = report_dir / "restore-selection.txt"
                    selection.write_text(selected, encoding="utf-8")
                    subprocess.run(adb + ["push", str(selection), SELECTION + ".new"], check=True)
                    device_shell(adb, "mv " + shlex.quote(SELECTION + ".new") + " " + shlex.quote(SELECTION))
                    result["resourceSelectionRestored"] = True
            except Exception as rollback_error:
                result["rollbackError"] = str(rollback_error)
            result.update(status="failed", error=str(error), completedUtc=now())
            lease.update(phase="needs-attention")
            raise
        finally:
            result['timings']['totalSeconds'] = time.perf_counter() - started
            write_json(report_dir / "report.json", result)
            write_json(state / "phone-lease.json", lease)
        return {"report": str(report_dir / "report.json"), **result}


def read_json_response(adb: list[str], path: str) -> dict:
    return json.loads(device_shell(adb, "cat " + shlex.quote(path)))


def initialize(state: Path, worker: Path, source: Path, unity: str, python: str,
               cache_seed: Path | None, floor: int, signing: dict) -> dict:
    worker, source = worker.resolve(), source.resolve()
    if worker == source or not (worker / ".git").is_file():
        raise ValueError("Use a dedicated Git worktree as the persistent build worker")
    if common_state(worker) != common_state(source):
        raise ValueError("Worker and source must belong to the same Git repository")
    with exclusive(state, "build", "initialize"):
        if (state / "config.json").exists():
            raise ValueError("Pipeline already configured; do not overwrite its state")
        if git(worker, "status", "--porcelain"):
            raise ValueError("Initialize a clean worker")
        if git(worker, "rev-parse", "HEAD") != git(source, "rev-parse", "HEAD"):
            raise ValueError("Initial source and worker commits must match")
        # Initial snapshot only. Later resource work is explicitly staged, never
        # replaced underneath Unity or another task's content generation.
        stage = worker / ".resource-seed"
        clone_path(source / "resource", stage)
        # Git contains a small resource whitelist; retain those initial files as
        # a recoverable backup before activating the independent full snapshot.
        if (worker / "resource").exists():
            backup = worker / "Builds/tmp/pipeline-initial-tracked-resources"
            backup.parent.mkdir(parents=True, exist_ok=True)
            (worker / "resource").rename(backup)
        stage.rename(worker / "resource")
        if (source / "unity-assets").is_dir():
            ua_stage = worker / ".unity-assets-seed"
            clone_path(source / "unity-assets", ua_stage)
            if (worker / "unity-assets").exists():
                ua_backup = worker / "Builds/tmp/pipeline-initial-tracked-unity-assets"
                ua_backup.parent.mkdir(parents=True, exist_ok=True)
                (worker / "unity-assets").rename(ua_backup)
            ua_stage.rename(worker / "unity-assets")
        for name in ("Assets/Plugins/Android", "Assets/Plugins/macOS", "Assets/Plugins/iOS"):
            source_dir = source / name
            if source_dir.exists():
                for item in source_dir.rglob("*"):
                    if item.is_file() and not item.is_symlink():
                        relative = item.relative_to(source)
                        target = worker / relative
                        if not target.exists():
                            clone_path(item, target)
        (worker / "extracted").symlink_to(source / "extracted", target_is_directory=True)
        for imported, canonical in IMPORTS.items():
            target = worker / imported
            target.parent.mkdir(parents=True, exist_ok=True)
            target.symlink_to(os.path.relpath(import_source(worker, canonical), target.parent), target_is_directory=True)
        binding = "build/dream-p3/native-bindings.json"
        clone_path(source / binding, worker / binding)
        if cache_seed:
            if (cache_seed / "Temp/UnityLockfile").exists():
                result = subprocess.run(["lsof", str(cache_seed / "Temp/UnityLockfile")], capture_output=True)
                if result.returncode == 0:
                    raise ValueError("Cache seed Unity is active; do not copy a live Library")
            clone_path(cache_seed / "Library", worker / "Library")
        sdk = Path(unity).parents[3] / "PlaybackEngines/AndroidPlayer"
        config = {"worker": str(worker), "workerBranch": git(worker, "branch", "--show-current"),
                  "source": str(source), "unity": unity,
                  "adb": str(sdk / "SDK/platform-tools/adb"), "assetPython": python,
                  "output": str(source / "Builds/DevPipeline"), "versionFloor": floor,
                  "versionRoots": [str(source / "Builds/Release"), str(source / "Builds/DevPipeline")],
                  "signing": signing, "createdUtc": now()}
        write_json(state / "config.json", config)
        return config


def stage_resources(state: Path, config: dict, source: Path, owner: str, paths=None, verify=False) -> dict:
    """Explicit resource refresh: producer must first finish/freeze its changes."""
    with exclusive(state, "build", owner):
        worker = Path(config["worker"])
        issues = preflight(config)
        if issues:
            raise ValueError("Resource staging preflight failed:\n" + "\n".join(issues))
        resource_source = source.resolve() / "resource"
        if not resource_source.is_dir() or resource_source.resolve() == (worker / "resource").resolve():
            raise ValueError("Specify a completed producer worktree with its own resource tree")
        if (worker / "Temp/UnityLockfile").exists():
            result = subprocess.run(["lsof", str(worker / "Temp/UnityLockfile")], capture_output=True)
            if result.returncode == 0:
                raise ValueError("Close the worker's Unity Editor before staging resources")
        from tools.LovePlusResourceStage import stage
        metrics = stage(resource_source, worker / 'resource', state / 'resource-stage-hashes',
                        paths=paths, verify=verify, copy_file=clone_path)
        report = {"source": str(source.resolve()), "owner": owner, "stagedUtc": now(), **metrics}
        write_json(state / "last-resource-stage.json", report)
        return report


def main(argv=None) -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, default=ROOT, help="Any checkout in the shared repository")
    sub = parser.add_subparsers(dest="command", required=True)
    init = sub.add_parser("init")
    init.add_argument("--worker", type=Path, required=True)
    init.add_argument("--source", type=Path, required=True)
    init.add_argument("--unity", default=UNITY)
    init.add_argument("--asset-python", required=True)
    init.add_argument("--cache-seed", type=Path)
    init.add_argument("--version-floor", type=int, required=True)
    init.add_argument("--key", required=True)
    init.add_argument("--key-alias", required=True)
    init.add_argument("--password-file", required=True)
    init.add_argument("--certificate", required=True)
    sub.add_parser("status")
    sub.add_parser("preflight")
    check_content = sub.add_parser("check-content", help="Read-only code/content compatibility; no shared state, Unity or phone")
    check_content.add_argument("--content-id", required=True)
    check_content.add_argument("--content-manifest", type=Path, required=True)
    check_content.add_argument("--content-index", type=Path)
    check_content.add_argument("--commit", help="Optional original code commit instead of the selected checkout")
    stage = sub.add_parser("stage-resources")
    stage.add_argument("--source", type=Path, required=True)
    stage.add_argument("--owner", required=True)
    stage.add_argument("--path", action="append", help="Resource-relative input subtree; repeat for an explicit scoped update")
    stage.add_argument("--verify", action="store_true", help="Rehash all selected inputs instead of reusing unchanged file fingerprints")
    integrate = sub.add_parser("integrate")
    integrate.add_argument("--commit", action="append", required=True)
    integrate.add_argument("--owner", required=True)
    build_parser = sub.add_parser("build")
    build_parser.add_argument("--version", required=True)
    build_parser.add_argument("--owner", required=True)
    build_parser.add_argument("--profile", choices=("fast", "release"), default="release",
                              help="Default: release (optimized runtime); fast is an explicit UI/function-check build")
    resource = build_parser.add_mutually_exclusive_group(required=True)
    resource.add_argument("--content-id", help="Code-only: must match the phone's active content ID")
    resource.add_argument("--content", type=Path, help="Prepared base content tree for resource builds")
    build_parser.add_argument("--content-manifest", type=Path, help="Code-only local manifest proving the requested content ID")
    build_parser.add_argument("--content-index", type=Path, help="Optional index stored outside the manifest folder")
    build_parser.add_argument("--resource-version")
    build_parser.add_argument("--bundles", action="store_true", help="Rebuild bundles before APK; requires --content")
    adopt = sub.add_parser("adopt")
    adopt.add_argument("--apk-dir", type=Path, required=True)
    adopt.add_argument("--commit", required=True)
    adopt.add_argument("--owner", required=True)
    adoption_resources = adopt.add_mutually_exclusive_group(required=True)
    adoption_resources.add_argument("--content-id")
    adoption_resources.add_argument("--content", type=Path)
    adopt.add_argument("--content-manifest", type=Path, help="Code-only compatibility manifest for the original build commit")
    adopt.add_argument("--content-index", type=Path)
    adopt.add_argument("--resource-version")
    claim = sub.add_parser("phone-claim")
    claim.add_argument("--owner", required=True)
    claim.add_argument("--reason", required=True)
    release = sub.add_parser("phone-release")
    release.add_argument("--token", required=True)
    release.add_argument("--result", choices=("accepted", "rejected", "unchecked"), required=True)
    install = sub.add_parser("install")
    install.add_argument("--artifact", type=Path, required=True)
    install.add_argument("--token", required=True)
    install.add_argument("--serial", required=True)
    args = parser.parse_args(argv)
    if args.command == "check-content":
        code_root = args.repo.resolve(); required = None
        if args.commit:
            commit = git(code_root, "rev-parse", "--verify", "--end-of-options", args.commit + "^{commit}")
            required = requirements_at_commit(code_root, commit)
        contract, _ = inspect_code_only_resources(code_root, args.content_id, args.content_manifest,
                                                  args.content_index, required=required)
        print(json.dumps({"status": "compatible", "resources": contract}, ensure_ascii=False, indent=2))
        return
    state = common_state(args.repo.resolve())
    if args.command == "init":
        result = initialize(state, args.worker, args.source, args.unity, args.asset_python, args.cache_seed,
                            args.version_floor, {"key": args.key, "alias": args.key_alias,
                            "passwordFile": args.password_file, "certificateSha256": args.certificate})
    elif args.command == "phone-claim":
        result = claim_phone(state, args.owner, args.reason)
    elif args.command == "phone-release":
        release_phone(state, args.token, args.result)
        result = {"phone": "released"}
    else:
        config = read_json(state / "config.json")
        if not config:
            raise ValueError("Initialize the shared pipeline first")
        if args.command == "status":
            result = {"state": str(state), "config": config, "phone": read_json(state / "phone-lease.json"),
                      "build": lock_status(state, "build"), "versions": read_json(state / "versions.json"),
                      "accepted": read_json(state / "accepted.json")}
        elif args.command == "preflight":
            issues = preflight(config)
            if issues:
                raise ValueError("\n".join(issues))
            result = {"preflight": "ready", "worker": config["worker"]}
        elif args.command == "stage-resources":
            result = stage_resources(state, config, args.source, args.owner, args.path, args.verify)
        elif args.command == "integrate":
            with exclusive(state, "build", args.owner):
                worker = Path(config["worker"])
                clean_worker(state, worker)
                for commit in args.commit:
                    # Commits are Git identifiers, not shell fragments/options.
                    resolved = git(worker, "rev-parse", "--verify", "--end-of-options", commit + "^{commit}")
                    subprocess.run(["git", "-C", str(worker), "cherry-pick", resolved], check=True)
                result = {"integratedHead": git(worker, "rev-parse", "HEAD")}
        elif args.command == "build":
            if (args.content_manifest or args.content_index) and not args.content_id:
                parser.error("Compatibility metadata requires --content-id")
            if (args.content or args.bundles) and (not args.content or not args.resource_version):
                parser.error("Resource build requires --content and --resource-version")
            if args.content_id:
                content_id(args.content_id)
            result = build(state, config, args)
        elif args.command == "adopt":
            if (args.content_manifest or args.content_index) and not args.content_id:
                parser.error("Compatibility metadata requires --content-id")
            if args.content and not args.resource_version:
                parser.error("Adopting resources requires --resource-version")
            result = adopt_artifact(state, config, args)
        elif args.command == "install":
            result = deploy(state, config, args.artifact, args.token, args.serial)
        else:
            raise ValueError(args.command)
    print(json.dumps(result, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    try:
        main()
    except (ValueError, RuntimeError, OSError, subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
        print(str(error), file=sys.stderr)
        raise SystemExit(1)
