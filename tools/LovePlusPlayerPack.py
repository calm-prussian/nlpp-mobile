#!/usr/bin/env python3
"""Pack an exact release folder (full .lpk or standalone extra.lpk) using Python's standard library."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import tempfile
import zipfile
from pathlib import Path
from typing import Callable

SCHEMA = "loveplus-offline-pack-v1"
PACK_EXTENSION = ".lpk"
LEGACY_PACK_EXTENSION = ".lpcontent"
ALLOWED_EXTRA_IMAGE_EXTS = (".png", ".jpg", ".jpeg")


def safe_path(value: str) -> str:
    if (not isinstance(value, str) or not value or value.startswith("/") or
            any(c in value for c in "\\:\0") or
            any(p in ("", ".", "..") for p in value.split("/"))):
        raise ValueError(f"Unsafe resource path: {value!r}")
    return value


def content_identity(version: str, records: list[dict]) -> str:
    identity = json.dumps({"version": version, "files": records}, sort_keys=True, separators=(",", ":"))
    return hashlib.sha256(identity.encode()).hexdigest()


def validate_manifest(manifest: dict, *, allow_extra: bool = False, allow_patch: bool = False) -> None:
    if not isinstance(manifest, dict) or manifest.get("schema") != SCHEMA or manifest.get("runtimeVersion") != 3:
        raise ValueError("Expected a runtime v3 manifest")
    group = manifest.get("group")
    req_groups = manifest.get("requiredGroups")
    if group == "all" and req_groups == ["all"]:
        pass
    elif allow_extra and group == "extra" and req_groups == ["extra"]:
        pass
    elif allow_patch and group == "patch" and req_groups == ["patch"]:
        pass
    else:
        raise ValueError("Expected a complete runtime v3 manifest")
    records = manifest.get("files")
    version = manifest.get("contentVersion")
    if not isinstance(records, list) or not records or not isinstance(version, str) or not version:
        raise ValueError("Missing content version or files")
    seen = set()
    total = 0
    for record in records:
        if not isinstance(record, dict):
            raise ValueError("Invalid file record")
        raw_path = safe_path(record.get("path"))
        name = raw_path.casefold()
        if name in seen or name in ("manifest.json", "audio/.loveplus-receipt.json") or name.startswith("receipt-"):
            raise ValueError(f"Duplicate or reserved path: {name}")
        if group == "extra":
            ext = Path(raw_path).suffix.lower()
            if ext not in ALLOWED_EXTRA_IMAGE_EXTS:
                raise ValueError(f"extra.lpk may only contain image files (.png/.jpg): {raw_path}")
        elif group == "patch":
            if not (raw_path.startswith("rom/") or raw_path.startswith("extra/")):
                raise ValueError(f"patch .lpk paths must reside under rom/ or extra/: {raw_path}")
            if name == "rom/catalog.json":
                raise ValueError("patch .lpk must not bundle rom/catalog.json directly (merged dynamically on device)")
        seen.add(name)
        size = record.get("size")
        digest = record.get("sha256")
        if type(size) is not int or size < 0 or not isinstance(digest, str) or not re.fullmatch("[0-9a-f]{64}", digest):
            raise ValueError(f"Invalid size or SHA-256: {name}")
        total += size
    if total != manifest.get("totalBytes") or manifest.get("contentId") != content_identity(version, records):
        raise ValueError("Manifest size or contentId mismatch")


def write_archive(
    files: dict[str, Path],
    target: Path,
    manifest: dict,
    *,
    on_progress: Callable[[int, int, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> None:
    target.parent.mkdir(parents=True, exist_ok=True)
    total_bytes = int(manifest.get("totalBytes", 0))
    written_total = 0
    with tempfile.NamedTemporaryFile(dir=target.parent, suffix=".partial", delete=False) as f:
        temporary = Path(f.name)
    try:
        with zipfile.ZipFile(temporary, "w", allowZip64=True, compresslevel=6) as archive:
            header = zipfile.ZipInfo("manifest.json", date_time=(2026, 1, 1, 0, 0, 0))
            archive.writestr(header, json.dumps(manifest, separators=(",", ":")))
            for record in manifest["files"]:
                if is_cancelled is not None and is_cancelled():
                    raise InterruptedError("打包已取消")
                name = record["path"]
                entry = zipfile.ZipInfo(name, date_time=(2026, 1, 1, 0, 0, 0))
                # Audio is already encoded before packing; never recompress here.
                # Already-compressed media / LZ4 bundles avoid a redundant pass.
                entry.compress_type = (zipfile.ZIP_STORED if name.startswith("audio/") or name.startswith("rom/audio/") or
                    Path(name).suffix.lower() in (".bundle", ".png", ".jpg", ".jpeg", ".ogg", ".lpar")
                    else zipfile.ZIP_DEFLATED)
                digest = hashlib.sha256()
                size = 0
                with files[name].open("rb") as src, archive.open(entry, "w", force_zip64=True) as dst:
                    for chunk in iter(lambda: src.read(1024 * 1024), b""):
                        if is_cancelled is not None and is_cancelled():
                            raise InterruptedError("打包已取消")
                        dst.write(chunk)
                        digest.update(chunk)
                        size += len(chunk)
                        written_total += len(chunk)
                        if on_progress is not None:
                            on_progress(written_total, total_bytes, name)
                if size != record["size"] or digest.hexdigest() != record["sha256"]:
                    raise ValueError(f"Source changed during packing: {name}")
        temporary.replace(target)
    finally:
        temporary.unlink(missing_ok=True)


def raise_walk_error(error: OSError) -> None:
    raise error


def pack(
    resource: Path,
    manifest_path: Path,
    output: Path,
    *,
    allow_extra: bool = False,
    allow_patch: bool = False,
    on_progress: Callable[[int, int, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> dict:
    root = resource.resolve(strict=True)
    target = output.resolve()
    if not root.is_dir() or target.is_relative_to(root) or target == manifest_path.resolve():
        raise ValueError("Choose an output file outside the resource directory and distinct from the manifest")
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    validate_manifest(manifest, allow_extra=allow_extra, allow_patch=allow_patch)
    files = {}
    expected = {record["path"] for record in manifest["files"]}
    for directory, folders, names in os.walk(root, onerror=raise_walk_error):
        for folder in folders:
            path = Path(directory, folder)
            if path.is_symlink():
                raise ValueError(f"Unexpected directory link: {path}")
        for name in names:
            if name in (".DS_Store", "Thumbs.db"):
                continue
            path = Path(directory, name)
            relative = path.relative_to(root).as_posix()
            if path.is_symlink() or not path.is_file():
                raise ValueError(f"Expected a regular file: {relative}")
            if relative == "manifest.json":
                if json.loads(path.read_text(encoding="utf-8")) != manifest:
                    raise ValueError("Resource folder manifest differs from the release manifest")
                continue
            if relative not in expected:
                raise ValueError(f"Unexpected resource: {relative}")
            files[relative] = path
    missing = expected.difference(files)
    if missing:
        raise ValueError(f"Missing {len(missing)} resources, including {min(missing)}")
    write_archive(files, target, manifest, on_progress=on_progress, is_cancelled=is_cancelled)
    return manifest


def normalize_extra_image_relpath(relative: str) -> str:
    """Normalize loose extra image relative paths under HighDefinition/."""
    clean = safe_path(relative)
    if clean.startswith("extra/"):
        clean = clean[6:]
    if clean.startswith(("Backgrounds/", "EventSprites/", "UI/")):
        clean = f"HighDefinition/{clean}"
    return clean


def pack_extra_directory(
    extra_dir: Path,
    output: Path,
    *,
    version: str,
    on_progress: Callable[[int, int, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> dict:
    """Pack a loose extra/ redraw directory (images only) into a standalone extra.lpk package."""
    root = extra_dir.resolve(strict=True)
    target = output.resolve()
    if not root.is_dir() or target.is_relative_to(root):
        raise ValueError("请选择有效的 extra 目录，并将输出文件保存在该目录之外")

    files: dict[str, Path] = {}
    records: list[dict] = []
    total_bytes = 0
    for directory, folders, names in os.walk(root, onerror=raise_walk_error):
        for folder in folders:
            if Path(directory, folder).is_symlink():
                raise ValueError(f"不支持包含符号链接目录: {folder}")
        for name in sorted(names):
            if name in (".DS_Store", "Thumbs.db") or name.startswith("._"):
                continue
            path = Path(directory, name)
            if path.is_symlink() or not path.is_file():
                raise ValueError(f"非常规文件: {path}")
            ext = path.suffix.lower()
            if ext not in ALLOWED_EXTRA_IMAGE_EXTS:
                raise ValueError(f"extra 目录仅允许包含图片文件 (.png/.jpg)，发现无效文件: {path.relative_to(root).as_posix()}")
            rel = normalize_extra_image_relpath(path.relative_to(root).as_posix())
            # If user directly picked HighDefinition/ itself, preserve HighDefinition/ prefix
            if root.name == "HighDefinition" and not rel.startswith("HighDefinition/"):
                rel = f"HighDefinition/{rel}"
            if rel in files:
                raise ValueError(f"extra 目录存在重复目标路径: {rel}")
            files[rel] = path

    if not files:
        raise ValueError("所选 extra 目录中未找到任何 .png 或 .jpg 高清图片")

    for rel in sorted(files):
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("打包已取消")
        p = files[rel]
        digest = hashlib.sha256()
        sz = 0
        with p.open("rb") as fh:
            for chunk in iter(lambda: fh.read(1024 * 1024), b""):
                digest.update(chunk)
                sz += len(chunk)
        total_bytes += sz
        records.append({"path": rel, "size": sz, "sha256": digest.hexdigest()})

    manifest = {
        "schema": SCHEMA,
        "runtimeVersion": 3,
        "contentVersion": version,
        "group": "extra",
        "requiredGroups": ["extra"],
        "totalBytes": total_bytes,
        "contentId": content_identity(version, records),
        "files": records,
    }
    validate_manifest(manifest, allow_extra=True)
    write_archive(files, target, manifest, on_progress=on_progress, is_cancelled=is_cancelled)
    return manifest


def pack_patch_files(
    files_map: dict[str, Path],
    output: Path,
    *,
    version: str,
    base_version: str | None = None,
    target_version: str | None = None,
    patch_kind: str = "custom-override",
    known_hashes: dict[str, tuple[int, str]] | None = None,
    on_progress: Callable[[int, int, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> dict:
    """Pack a mapping of canonical `rom/...` and/or `extra/...` relative paths into an in-app importable patch `.lpk`."""
    if not files_map:
        raise ValueError("补丁包内没有任何待打包的资源文件")
    target = output.resolve()
    normalized_files: dict[str, Path] = {}
    seen_cf: set[str] = set()
    for raw_rel, src_p in sorted(files_map.items()):
        rel = safe_path(raw_rel)
        cf = rel.casefold()
        if cf in ("rom/catalog.json", "rom/rom-rebuild-summary.json", "rom/.validation-cache.json"):
            continue
        if not (rel.startswith("rom/") or rel.startswith("extra/")):
            raise ValueError(f"补丁资源路径必须位于 rom/ 或 extra/ 下: {rel}")
        if cf in seen_cf:
            raise ValueError(f"补丁资源存在大小写冲突路径: {rel}")
        if not src_p.is_file() or src_p.is_symlink():
            raise ValueError(f"无效的补丁源文件: {src_p}")
        seen_cf.add(cf)
        normalized_files[rel] = src_p

    if not normalized_files:
        raise ValueError("过滤自动索引文件后，补丁包内没有任何有效资源变更")

    records: list[dict] = []
    total_bytes = 0
    cache = known_hashes or {}
    for rel in sorted(normalized_files):
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("打包已取消")
        p = normalized_files[rel]
        if rel in cache and p.stat().st_size == cache[rel][0]:
            sz, sha = cache[rel]
        else:
            digest = hashlib.sha256()
            sz = 0
            with p.open("rb") as fh:
                for chunk in iter(lambda: fh.read(1024 * 1024), b""):
                    if is_cancelled is not None and is_cancelled():
                        raise InterruptedError("打包已取消")
                    digest.update(chunk)
                    sz += len(chunk)
            sha = digest.hexdigest()
        total_bytes += sz
        records.append({"path": rel, "size": sz, "sha256": sha})

    eff_target = (target_version or version).strip()
    manifest: dict = {
        "schema": SCHEMA,
        "runtimeVersion": 3,
        "contentVersion": eff_target,
        "group": "patch",
        "requiredGroups": ["patch"],
        "patchKind": patch_kind,
        "totalBytes": total_bytes,
        "contentId": content_identity(eff_target, records),
        "files": records,
    }
    if base_version:
        manifest["baseContentVersion"] = base_version.strip()
    if target_version:
        manifest["targetContentVersion"] = target_version.strip()

    validate_manifest(manifest, allow_patch=True)
    write_archive(normalized_files, target, manifest, on_progress=on_progress, is_cancelled=is_cancelled)
    return manifest


def write_overlay_zip(
    files: dict[str, Path],
    target: Path,
    *,
    on_progress: Callable[[int, int, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> int:
    """Write a standard manifest-less overlay `.zip` structured cleanly under `rom/` and/or `extra/`."""
    if not files:
        raise ValueError("Overlay ZIP must contain at least one rom/ or extra/ file")
    normalized: dict[str, Path] = {}
    seen_cf: set[str] = set()
    total_bytes = 0
    for raw_rel, src_p in sorted(files.items()):
        rel = safe_path(raw_rel)
        if not (rel.startswith("rom/") or rel.startswith("extra/")):
            raise ValueError(f"Overlay ZIP paths must reside under rom/ or extra/: {rel}")
        cf = rel.casefold()
        if cf == "rom/catalog.json":
            continue
        if cf in seen_cf:
            raise ValueError(f"Case-insensitive path collision in overlay ZIP: {rel}")
        seen_cf.add(cf)
        normalized[rel] = src_p
        total_bytes += src_p.stat().st_size

    if not normalized:
        raise ValueError("Overlay ZIP contains no packable files")

    target.parent.mkdir(parents=True, exist_ok=True)
    written_total = 0
    with tempfile.NamedTemporaryFile(dir=target.parent, suffix=".partial", delete=False) as tmp_fh:
        temporary = Path(tmp_fh.name)
    try:
        with zipfile.ZipFile(temporary, "w", allowZip64=True, compresslevel=6) as archive:
            for rel in sorted(normalized):
                if is_cancelled is not None and is_cancelled():
                    raise InterruptedError("打包已取消")
                entry = zipfile.ZipInfo(rel, date_time=(2026, 1, 1, 0, 0, 0))
                ext = Path(rel).suffix.lower()
                entry.compress_type = (
                    zipfile.ZIP_STORED
                    if rel.startswith("rom/audio/") or ext in (".bundle", ".png", ".jpg", ".jpeg", ".ogg", ".lpar", ".gz")
                    else zipfile.ZIP_DEFLATED
                )
                with normalized[rel].open("rb") as src, archive.open(entry, "w", force_zip64=True) as dst:
                    for chunk in iter(lambda: src.read(1024 * 1024), b""):
                        if is_cancelled is not None and is_cancelled():
                            raise InterruptedError("打包已取消")
                        dst.write(chunk)
                        written_total += len(chunk)
                        if on_progress is not None:
                            on_progress(written_total, total_bytes, rel)
        temporary.replace(target)
    finally:
        temporary.unlink(missing_ok=True)
    return total_bytes


def verify_lpk(
    archive_path: Path,
    *,
    allow_extra: bool = True,
    allow_patch: bool = False,
    verify_hashes: bool = True,
) -> dict:
    """Verify an .lpk (or legacy .lpcontent) package manifest and optionally all entry SHA-256 digests."""
    with zipfile.ZipFile(archive_path, "r") as zf:
        names = zf.namelist()
        if len(names) != len(set(n.casefold() for n in names)):
            raise ValueError("资源包内存在重复条目")
        if "manifest.json" not in names:
            raise ValueError("资源包缺少 manifest.json")
        manifest = json.loads(zf.read("manifest.json").decode("utf-8"))
        validate_manifest(manifest, allow_extra=allow_extra, allow_patch=allow_patch)
        expected = {r["path"] for r in manifest["files"]} | {"manifest.json"}
        if set(names) != expected:
            raise ValueError("资源包内文件列表与 manifest.json 不一致")
        if verify_hashes:
            for record in manifest["files"]:
                info = zf.getinfo(record["path"])
                if info.file_size != record["size"]:
                    raise ValueError(f"文件大小不匹配: {record['path']}")
                digest = hashlib.sha256()
                with zf.open(info, "r") as fh:
                    for chunk in iter(lambda: fh.read(1024 * 1024), b""):
                        digest.update(chunk)
                if digest.hexdigest() != record["sha256"]:
                    raise ValueError(f"SHA-256 校验失败: {record['path']}")
    return manifest


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--resource", required=True, type=Path)
    parser.add_argument("--manifest", type=Path, help="Manifest JSON (required unless --pack-extra)")
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--pack-extra", action="store_true", help="Pack a loose extra/ image folder into extra.lpk")
    parser.add_argument("--version", default="1.0.0", help="Resource version when using --pack-extra")
    args = parser.parse_args()
    try:
        if args.pack_extra:
            manifest = pack_extra_directory(args.resource, args.output, version=args.version)
        else:
            if not args.manifest:
                parser.error("--manifest is required unless --pack-extra is set")
            manifest = pack(args.resource, args.manifest, args.output)
    except (OSError, ValueError, InterruptedError) as error:
        parser.exit(1, f"{error}\n")
    print(f"Packed {len(manifest['files'])} files, contentId {manifest['contentId']}")


if __name__ == "__main__":
    main()
