#!/usr/bin/env python3
"""Build APK/bundles, record resource versions, and sync phone deltas; pack only on request."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

from tools.LovePlusExternalContent import catalog_file_map, package_records, sha256_file
from tools.LovePlusPlayerPack import SCHEMA, content_identity, safe_path, write_archive

ROOT = Path(__file__).resolve().parents[1]
TARGETS = {"android": "Android", "ios": "iOS"}
BOOT = ("Shaders", "Fonts", "UI/Startup", "HighDefinition/UI/Startup")


def link(source: Path, target: Path) -> None:
    if target.is_symlink():
        if target.resolve() != source.resolve():
            raise ValueError(f"Unexpected link: {target}")
        return
    if target.exists():
        raise ValueError(f"Refusing to replace existing path: {target}")
    target.parent.mkdir(parents=True, exist_ok=True)
    target.symlink_to(os.path.relpath(source, target.parent), target_is_directory=source.is_dir())


def organize(root: Path) -> None:
    """One-time, same-filesystem moves. Existing sources are never overwritten."""
    source = root / "unity-assets/content/LovePlusDemo"
    legacy_source = root / "resource/unity/LovePlusDemo"
    old = root / "Assets/Resources/LovePlusDemo"
    if not source.exists():
        if legacy_source.is_dir() and not legacy_source.is_symlink():
            source.parent.mkdir(parents=True, exist_ok=True)
            legacy_source.rename(source)
            if legacy_source.with_suffix(".meta").exists():
                legacy_source.with_suffix(".meta").rename(source.with_suffix(".meta"))
        elif old.is_dir() and not old.is_symlink():
            source.parent.mkdir(parents=True, exist_ok=True)
            old.rename(source)
            if old.with_suffix(".meta").exists():
                old.with_suffix(".meta").rename(source.with_suffix(".meta"))
        else:
            raise ValueError("Expected existing Unity resources for first migration")
    content_import = root / "Assets/LovePlusContent/LovePlusDemo"
    if content_import.is_symlink() and not content_import.exists():
        content_import.unlink()
    link(source, content_import)
    # Each file has exactly one Unity import path. Boot content lives separately
    # to avoid duplicate GUIDs when the same .meta is reached through two links.
    bootstrap = root / "unity-assets/bootstrap/LovePlusDemo"
    legacy_bootstrap = root / "resource/bootstrap/LovePlusDemo"
    if not bootstrap.exists() and legacy_bootstrap.is_dir() and not legacy_bootstrap.is_symlink():
        bootstrap.parent.mkdir(parents=True, exist_ok=True)
        legacy_bootstrap.rename(bootstrap)
        if legacy_bootstrap.with_suffix(".meta").exists():
            legacy_bootstrap.with_suffix(".meta").rename(bootstrap.with_suffix(".meta"))
    for name in BOOT:
        target = bootstrap / name
        original = source / name
        if original.exists() and not target.exists():
            target.parent.mkdir(parents=True, exist_ok=True)
            original.rename(target)
            if original.with_suffix(".meta").exists():
                original.with_suffix(".meta").rename(target.with_suffix(".meta"))
    if old.is_symlink() and not old.exists():
        old.unlink()
    link(bootstrap, old)
    hd_catalog = source / "HighDefinition/UI/catalog.json"
    if hd_catalog.exists():
        document = json.loads(hd_catalog.read_text(encoding="utf-8"))
        document["entries"] = [entry for entry in document.get("entries", [])
                               if entry["resource"].startswith("LovePlusDemo/UI/Startup/")]
        target = bootstrap / "HighDefinition/UI/catalog.json"
        target.parent.mkdir(parents=True, exist_ok=True)
        payload = json.dumps(document, ensure_ascii=False, indent=2) + "\n"
        if not target.exists() or target.read_text(encoding="utf-8") != payload:
            target.write_text(payload, encoding="utf-8")
    streaming = root / "resource/streaming"
    old_streaming = root / "Assets/StreamingAssets"
    if not streaming.exists() and old_streaming.exists():
        old_streaming.rename(streaming)
        meta = old_streaming.with_suffix(".meta")
        if meta.exists():
            meta.rename(streaming.with_suffix(".meta"))
    content = root / "resource/runtime-content/v1"
    pure_resource = root / "resource"
    rom_resource = pure_resource / "rom"
    old_content = root / "build/LovePlusContentFull/v1"
    if (pure_resource / "manifest.json").is_file() and (rom_resource / "catalog.json").is_file():
        if old_content.is_symlink() and old_content.resolve() != rom_resource.resolve():
            old_content.unlink()
        if not old_content.exists():
            link(rom_resource, old_content)
    elif (pure_resource / "manifest.json").is_file() and (pure_resource / "catalog.json").is_file():
        if old_content.is_symlink() and not old_content.exists():
            old_content.unlink()
        if not old_content.exists():
            link(pure_resource, old_content)
    else:
        if not content.exists() and old_content.is_dir() and not old_content.is_symlink():
            content.parent.mkdir(parents=True, exist_ok=True)
            old_content.rename(content)
        if content.exists() and not old_content.exists():
            link(content, old_content)
    capture_import = root / "Assets/LovePlusDemo/Source"
    capture_source = root / "unity-assets/editor-capture"
    for legacy_capture in (root / "resource/models/editor-capture", root / "resource/unity-source"):
        if legacy_capture.is_dir() and not legacy_capture.is_symlink() and not capture_source.exists():
            capture_source.parent.mkdir(parents=True, exist_ok=True)
            legacy_capture.rename(capture_source)
        if (capture_source.is_dir() and not legacy_capture.exists() and capture_import.is_symlink()
                and capture_import.resolve() == legacy_capture.resolve()):
            capture_import.unlink()
    legacy_art = root / "resource/bootstrap/AppIcon"
    art_source = root / "unity-assets/bootstrap/AppIcon"
    if legacy_art.is_dir() and not legacy_art.is_symlink() and not art_source.exists():
        art_source.parent.mkdir(parents=True, exist_ok=True)
        legacy_art.rename(art_source)
    for imported, canonical in (("Assets/LovePlusDemo/Source", "unity-assets/editor-capture"),
                                ("Assets/LovePlusDemo/Art", "unity-assets/bootstrap/AppIcon")):
        imported_path, canonical_path = root / imported, root / canonical
        if imported_path.is_dir() and not imported_path.is_symlink() and not canonical_path.exists():
            canonical_path.parent.mkdir(parents=True, exist_ok=True)
            imported_path.rename(canonical_path)
        if imported_path.is_symlink() and not imported_path.exists():
            imported_path.unlink()
        if canonical_path.exists():
            link(canonical_path, imported_path)
    print("Unity sources: unity-assets/content, unity-assets/bootstrap; Runtime: resource/streaming, resource/runtime-content/v1", flush=True)


def collect(root: Path, content: Path, platform: str = "android", *,
            compiled_root: Path | None = None, streaming_root: Path | None = None) -> dict[str, Path]:
    target = TARGETS[platform]
    if compiled_root is None:
        compiled_root = root / "Builds/compiled" / platform
        # Older workers can still be built through a newer producer checkout.
        # Read the tree their Unity builder actually writes, even if both exist.
        builder = root / "Assets/LovePlusDemo/Editor/LovePlusOfflineBuilder.cs"
        if builder.is_file():
            builder_text = builder.read_text(encoding="utf-8")
            legacy_path = f"resource/compiled/{platform}"
            if f'"{legacy_path}"' in builder_text:
                compiled_root = root / legacy_path
            elif 'Path.Combine("build", "compiled"' in builder_text:
                compiled_root = root / "build/compiled" / platform
    index_path = compiled_root / "unity-index.json"
    index = json.loads(index_path.read_text(encoding="utf-8"))
    if index.get("schema") != "loveplus-unity-index-v1" or index.get("target") != target:
        raise ValueError(f"Build {target} Unity resource bundles before packing")
    from tools.LovePlusCapsuleResourceAudit import validate_declared_index
    validate_declared_index(index, platform, root)
    catalog = json.loads((content / "catalog.json").read_text(encoding="utf-8"))
    packages = package_records(catalog)
    files = {"catalog.json": content / "catalog.json"}
    for package in packages:
        for record in package["files"]:
            relative = safe_path(record["path"])
            path = content / relative
            if path.stat().st_size != record["size"] or sha256_file(path) != record["sha256"]:
                raise ValueError(f"Content differs from catalog: {relative}; regenerate catalog first")
            files[relative] = path
    files["unity-index.json"] = index_path
    for bundle in index["bundles"]:
        name = safe_path(bundle["path"])
        if name in files:
            raise ValueError(f"Duplicate release path: {name}")
        path = index_path.parent / name
        if path.stat().st_size != bundle["size"] or sha256_file(path) != bundle["sha256"]:
            raise ValueError(f"Bundle differs from index: {name}; rebuild {target} bundles first")
        files[name] = path
    if streaming_root is not None:
        # A verified full content tree uses normalized delivery namespaces.
        # Keep its StreamingAssets together; mixing an older developer pack
        # into it can discard native SDL offsets even with an unchanged API.
        if not (streaming_root / "streaming").is_dir():
            raise ValueError("Frozen StreamingAssets content is missing: " + str(streaming_root))
        streaming_sources = [(prefix + "/" + path.relative_to(streaming_root / prefix).as_posix(), path)
                             for prefix in ("streaming", "audio/streaming")
                             for path in sorted((streaming_root / prefix).rglob("*"))]
    else:
        streaming_sources = []
        for path in sorted((root / "resource/streaming").rglob("*")):
            relative = path.relative_to(root / "resource/streaming").as_posix()
            prefix = "audio/streaming/" if relative.startswith("LovePlusAudio/") else "streaming/"
            streaming_sources.append((prefix + relative, path))
    for destination, path in streaming_sources:
        if not path.is_file() or path.suffix == ".meta" or path.name.startswith("."):
            continue
        destination = safe_path(destination)
        if destination in files:
            raise ValueError(f"Duplicate release path: {destination}")
        files[destination] = path
    # Home SD uses its own glTF/animation host, outside Unity bundles. Ship
    # only converted runtime artifacts; never package the original archives.
    home_sd = root / "resource/models/home-sd/native"
    for path in sorted(home_sd.rglob("*")):
        if not path.is_file() or path.suffix.lower() not in (".json", ".glb", ".png"):
            continue
        destination = "ui/home-sd/native/" + safe_path(path.relative_to(home_sd).as_posix())
        if destination in files:
            raise ValueError(f"Duplicate release path: {destination}")
        files[destination] = path
    return files


def build_manifest(files: dict[str, Path], version: str, platform: str = "android", *,
                   requirements_root: Path | None = None) -> dict:
    """The same content identity is used for folder sync and ZIP64 delivery."""
    target = TARGETS[platform]
    req_root = requirements_root if requirements_root is not None else ROOT
    if "unity-index.json" in files:
        index = json.loads(files["unity-index.json"].read_text(encoding="utf-8"))
        if index.get("target") != target:
            raise ValueError(f"Resource index target does not match {target}")
        from tools.LovePlusCapsuleResourceAudit import validate_declared_index
        validate_declared_index(index, platform, req_root)
    elif "extra/unity-index.json" in files:
        index = json.loads(files["extra/unity-index.json"].read_text(encoding="utf-8"))
        if index.get("schema") != "loveplus-unity-index-v1" or index.get("target") != target:
            raise ValueError(f"Extra resource index target does not match {target}")
        if "rom/rom-index.json" in files:
            rom_index = json.loads(files["rom/rom-index.json"].read_text(encoding="utf-8"))
            all_ids = {a["resource"] for a in index.get("assets", [])} | {
                e["resource"] for e in rom_index.get("entries", [])
            }
            from tools.LovePlusCapsuleResourceAudit import RESOURCE as CAPSULE_RES, required_resources
            from tools.LovePlusTutorialPopupResourceAudit import RESOURCE as TUT_RES, RESOURCES as TUT_RESOURCES
            from tools.LovePlusDatePreparationResourceAudit import RESOURCE as DP_RES, EXTERNAL_RESOURCES as DP_RESOURCES
            for req in required_resources(req_root):
                needed = (CAPSULE_RES,) if req == CAPSULE_RES else (TUT_RESOURCES if req == TUT_RES else DP_RESOURCES)
                missing = [r for r in needed if r not in all_ids]
                if missing:
                    raise ValueError(f"Missing required resource in rom+extra indexes: {missing[0]}")
    records = []
    seen = set()
    for name, path in sorted(files.items()):
        safe_path(name)
        if (name.casefold() in seen or name in ("manifest.json", "audio/.loveplus-receipt.json") or
                name.startswith("receipt-")):
            raise ValueError(f"Duplicate/reserved release path: {name}")
        seen.add(name.casefold())
        records.append({"path": name, "size": path.stat().st_size, "sha256": sha256_file(path)})
    if "rom/catalog.json" in files:
        catalog = json.loads(files["rom/catalog.json"].read_text(encoding="utf-8"))
        payload = {record["path"]: record for record in records}
        for name, expected in catalog_file_map(catalog).items():
            record = payload.get("rom/" + name)
            if record is None or (record["size"], record["sha256"]) != (expected["size"], expected["sha256"]):
                raise ValueError(f"ROM content differs from catalog: {name}; regenerate rom/catalog.json first")
    content_id = content_identity(version, records)
    return {"schema": SCHEMA, "runtimeVersion": 3, "contentId": content_id,
            "contentVersion": version, "group": "all", "requiredGroups": ["all"],
            "files": records, "totalBytes": sum(r["size"] for r in records)}


def write_archives(files: dict[str, Path], output: Path, version: str, platform: str = "android", *,
                   requirements_root: Path | None = None) -> dict:
    """One ZIP64 transport contains the complete catalog, bundles and audio."""
    manifest = build_manifest(files, version, platform, requirements_root=requirements_root)
    output.mkdir(parents=True, exist_ok=True)
    summary = {"contentId": manifest["contentId"], "version": version, "runtimeVersion": 3,
               "target": TARGETS[platform], "packs": []}
    target = output / "LovePlus-resources.lpk"
    write_archive(files, target, manifest)
    summary["packs"].append({"file": target.name, "bytes": target.stat().st_size,
                             "sourceBytes": manifest["totalBytes"], "sha256": sha256_file(target)})
    print(f"Packed {target.name}: {target.stat().st_size:,} bytes", flush=True)
    (output / "release.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    write_delivery_notes(output, summary)
    return summary


def write_delivery_notes(output: Path, summary: dict) -> None:
    packs = summary["packs"]
    peak_bytes = sum(p["bytes"] + p["sourceBytes"] for p in packs) + max(
        (p["bytes"] for p in packs), default=0)
    (output / "安装说明.txt").write_text(
        ("LovePlus iOS 离线安装\n\n"
         "1. 在 Mac 上打开 Xcode/Unity-iPhone.xcodeproj，选择自己的签名团队和设备安装应用。\n"
         "   将本套 iOS LovePlus-resources.lpk 保存到 iPhone 的“文件”中。\n"
         "2. 启动游戏，点击“选择资源包”，选择已保存的文件；Android 资源包不可混用。\n"
         if summary.get("target") == "iOS" else
         "LovePlus Android 离线安装\n\n"
         "1. 将 LovePlus.apk、LovePlus-resources.lpk 复制到手机。\n"
         "   完整资源包必须使用本套新版 APK；旧版 APK 不支持 runtimeVersion 3。\n"
         "2. 安装 APK 并启动，点击“选择资源包”，选择 LovePlus-resources.lpk 文件。\n") +
        "3. 程序自动解压并校验，成功后自动重新启动游戏。以后启动无需再次导入，也不需要联网。\n"
        "4. 更新资源：在主菜单的设置页点击“资源管理（重启）”，重新启动后导入新版本。\n"
        "5. 导入时需要同时容纳运输文件、读取缓存及已安装资源；更新还会保留旧版本。\n"
        f"   本套资源首次导入峰值估算 {peak_bytes / (1024 ** 3):.1f} GiB，请额外预留空间。\n"
        "   超过 4 GiB 的运输文件不能经 FAT32 转移。\n"
        "   导入成功后可自行删除手机中的 .lpk 运输文件。\n"
        "6. 资源包无需手动解压；请保留原包直到导入成功。\n" +
        ("7. 免费 Personal Team 安装签名有效期为 7 天，到期需通过 Xcode 重新安装。\n"
         if summary.get("target") == "iOS" else
         "7. apk-build.json 中 customKeystore=false 表示使用本地测试签名；公开发行前配置自己的签名。\n") +
        "   不要分发名称含 DoNotShip 的调试目录。\n", encoding="utf-8")
    checksums = [f"{record['sha256']}  {record['file']}" for record in summary["packs"]]
    apk = output / "LovePlus.apk"
    if summary.get("target") != "iOS" and apk.exists(): checksums.insert(0, f"{sha256_file(apk)}  {apk.name}")
    (output / "checksums.sha256").write_text("\n".join(checksums) + "\n", encoding="utf-8")
    notices = ROOT / "runtime/audio/THIRD_PARTY_NOTICES.txt"
    if notices.exists():
        shutil.copy2(notices, output / "THIRD_PARTY_NOTICES.txt")


def verify(path: Path) -> dict:
    with zipfile.ZipFile(path) as archive:
        names = archive.namelist()
        if len(names) != len(set(n.casefold() for n in names)):
            raise ValueError("Duplicate archive entries")
        if archive.getinfo("manifest.json").file_size > 16 * 1024 * 1024:
            raise ValueError("Manifest too large")
        manifest = json.loads(archive.read("manifest.json"))
        if manifest["schema"] != SCHEMA or manifest["runtimeVersion"] not in (1, 2, 3):
            raise ValueError("Unsupported pack")
        if manifest["group"] not in ("core", "audio", "all"):
            raise ValueError("Unknown group")
        if (manifest["group"] == "all") != (manifest["runtimeVersion"] == 3):
            raise ValueError("Incompatible pack layout")
        if manifest["requiredGroups"] != (["all"] if manifest["group"] == "all" else ["core", "audio"]):
            raise ValueError("Invalid required groups")
        expected = {"manifest.json"}
        for record in manifest["files"]:
            name = safe_path(record["path"])
            if name in expected or (manifest["group"] != "all" and
                    name.startswith("audio/") != (manifest["group"] == "audio")):
                raise ValueError("Invalid group entry")
            expected.add(name)
            if archive.getinfo(name).file_size != record["size"]:
                raise ValueError("Size mismatch")
            digest = hashlib.sha256()
            with archive.open(name) as stream:
                for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                    digest.update(chunk)
            if digest.hexdigest() != record["sha256"]:
                raise ValueError("Checksum mismatch")
        if set(names) != expected:
            raise ValueError("Unexpected archive entries")
        return manifest


def prepare_folder(files: dict[str, Path], destination: Path) -> None:
    """Produce the exact installed layout, also suitable for incremental adb push."""
    destination.mkdir(parents=True, exist_ok=True)
    for relative, source in files.items():
        target = destination / safe_path(relative)
        if source.resolve() == target.resolve():
            continue
        if target.is_file() and target.stat().st_size == source.stat().st_size and sha256_file(target) == sha256_file(source):
            continue
        target.parent.mkdir(parents=True, exist_ok=True)
        temporary = target.with_name(target.name + ".partial")
        shutil.copy2(source, temporary)
        temporary.replace(target)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("organize", "build", "pack", "folder", "sync", "verify"))
    parser.add_argument("--root", type=Path, default=ROOT)
    parser.add_argument("--output", type=Path)
    parser.add_argument("--platform", choices=tuple(TARGETS), default="android")
    parser.add_argument("--content", type=Path, help="Prepared content tree; defaults to resource/runtime-content/vorbis64-v1")
    parser.add_argument("--version", help="Resource/app version; required for sync, otherwise defaults to 1.0.7")
    parser.add_argument("--pack-resources", action="store_true", help="Also create lpcontent after build; testing defaults to no archive")
    parser.add_argument("--note", action="append", default=[], help="Resource change note; repeat for multiple notes")
    parser.add_argument("--history", type=Path, help="Change log directory; defaults to resource/runtime-content")
    parser.add_argument("--version-code", type=int, default=19)
    parser.add_argument("--archive", type=Path)
    parser.add_argument("--unity", default="/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MacOS/Unity")
    parser.add_argument("--development", action="store_true")
    parser.add_argument("--adb", default="/Applications/Unity/Hub/Editor/2022.3.62f3c1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
    parser.add_argument("--serial")
    parser.add_argument("--remote", help="New, inactive resource destination; defaults to content identity directory")
    args = parser.parse_args()
    if args.command == "sync" and args.platform != "android":
        parser.error("sync uses ADB and is only available for --platform android")
    if args.command == "sync" and (not args.content or not args.version):
        parser.error("sync requires explicit --content and --version to avoid activating stale resources")
    args.version = args.version or "1.0.7"
    args.output = args.output or args.root / (
        "Builds/iOS/local" if args.platform == "ios" else "Builds/Release/single-pack-v1")
    if args.command == "verify":
        print(json.dumps({k: v for k, v in verify(args.archive).items() if k != "files"}, indent=2))
        return
    organize(args.root)
    if args.command == "organize":
        return
    content = args.content or args.root / "resource/runtime-content/vorbis64-v1"
    if args.command == "build":
        subprocess.run([sys.executable, "-m", "tools.LovePlusBuildVorbis", "--platform", "macos",
                        "--platform", args.platform], cwd=args.root, check=True)
        subprocess.run([sys.executable, "-m", "tools.LovePlusBuildAsr", "--platform", "macos",
                        "--platform", args.platform], cwd=args.root, check=True)
        if not content.exists() and args.content is None:
            subprocess.run([sys.executable, "-m", "tools.LovePlusVorbisRelease"], cwd=args.root, check=True)
        args.output.mkdir(parents=True, exist_ok=True)
        env = dict(os.environ, LOVEPLUS_RELEASE_OUTPUT=str(args.output.resolve()),
                   LOVEPLUS_RELEASE_DEVELOPMENT="1" if args.development else "0",
                   LOVEPLUS_RELEASE_VERSION=args.version, LOVEPLUS_RELEASE_VERSION_CODE=str(args.version_code))
        method = "BuildIosFromCommandLine" if args.platform == "ios" else "BuildFromCommandLine"
        subprocess.run([args.unity, "-buildTarget", TARGETS[args.platform], "-batchmode", "-nographics", "-quit", "-projectPath", str(args.root),
                        "-executeMethod", "LovePlus.Demo.Editor.LovePlusOfflineBuilder." + method,
                        "-logFile", str(args.output / "unity-build.log")], env=env, check=True)
    files = collect(args.root, content, args.platform)
    from tools.LovePlusResourceSync import record_version, sync_resources
    history = args.history or args.root / "resource/runtime-content"
    manifest = build_manifest(files, args.version, args.platform, requirements_root=args.root)
    if args.command == "sync":
        adb = [args.adb] + (["-s", args.serial] if args.serial else [])
        sync_resources(files, manifest, adb, history, args.note, args.remote)
        return
    record_version(history, manifest, args.note)
    if args.command == "folder":
        prepare_folder(files, args.output)
        return
    if args.command == "pack" or args.pack_resources:
        write_archives(files, args.output, args.version, args.platform, requirements_root=args.root)
    else:
        print("APK/bundles ready. Resource manifest and CHANGELOG.md recorded; run sync for phone testing.", flush=True)


if __name__ == "__main__":
    main()
