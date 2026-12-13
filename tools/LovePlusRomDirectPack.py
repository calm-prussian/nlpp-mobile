#!/usr/bin/env python3
"""Classify unity-assets/ into copyright zones and pack original 3DS ROM assets
into a standalone Unity-independent rom/ direct store (rom/rom-index.json + .lpar shards).

Zones:
  - green-zone: author-written shaders/UI + open-source fonts (0% original 3DS IP).
  - optional-hd: independent optional HD redraws (game runs with ROM SD fallbacks when absent).
  - rom-original: original 3DS ROM textures/audio/models/tables served via LovePlusRomDirectStore.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import zlib
from pathlib import Path

from tools.LovePlusAssetPaths import (
    BOOTSTRAP_LOVEPLUS_REL as UNITY_BOOTSTRAP_LOVEPLUS,
    ROOT,
    UNITY_CONTENT_LOVEPLUS_REL as UNITY_CONTENT_LOVEPLUS,
)

SCHEMA = "loveplus-rom-index-v1"
LPAR_MAGIC = b"LPAR0001"
SHARD_LIMIT_BYTES = 64 * 1024 * 1024

# Exact top-level classification inside unity-assets/content/LovePlusDemo/
CONTENT_GREEN_DIRS = frozenset({"Typography"})
CONTENT_OPTIONAL_HD_DIRS = frozenset({"HighDefinition"})
CONTENT_ROM_DIRS = frozenset({
    "Audio",
    "Backgrounds",
    "Characters",
    "EventBackgroundSprites",
    "Runtime",
    "TownMap",
    "UI",
})

# Exact subfolder classification inside unity-assets/bootstrap/LovePlusDemo/
BOOTSTRAP_GREEN_DIRS = frozenset({"Shaders", "Fonts"})
BOOTSTRAP_ROM_DIRS = frozenset({"SceneEffects"})
BOOTSTRAP_UI_GREEN_DIRS = frozenset({
    "Components",
    "DreamAuxiliary",
    "RoomIconRedraw",
    "ScenarioTouch",
})
BOOTSTRAP_UI_ROM_DIRS = frozenset({
    "DataManagementNative",
    "DatePreparation",
    "FileSelectNative",
    "FoodMenu",
    "RenewalFeedback",
    "Shop",
    "Startup",
})
BOOTSTRAP_UI_OPTIONAL_HD_DIRS = frozenset({
    "CommunicationIcons",
    "DataManagementRedraw",
    "DatePreparationRedraw",
    "FileSelectRedraw",
    "FoodHeaderArt",
    "LplusStatus",
    "ModeBadges",
    "MyroomIcons",
    "ProfileInput",
    "RenewalArt",
    "ScheduleRedraw",
    "ShopRedraw",
    "StoryCamera",
    "StoryFooterRedraw",
    "StoryWindowRedraw",
    "TitleBarRedraw",
    "TitleGridRedraw",
    "TitleMenuRedraw",
    "TitleOrnamentRedraw",
})

FILTER_MODE_RE = re.compile(r"^\s*filterMode:\s*(\d+)", re.MULTILINE)
WRAP_U_RE = re.compile(r"^\s*wrapU:\s*(\d+)", re.MULTILINE)
PPU_RE = re.compile(r"^\s*spritePixelsToUnits:\s*([0-9.]+)", re.MULTILINE)


def classify_content_relative(relative: str) -> str:
    """Classify a path relative to unity-assets/content/LovePlusDemo/."""
    parts = Path(relative).parts
    if not parts:
        return "rom-original"
    top = parts[0]
    if top in CONTENT_GREEN_DIRS:
        return "green-zone"
    if top in CONTENT_OPTIONAL_HD_DIRS:
        return "optional-hd"
    if top in CONTENT_ROM_DIRS:
        return "rom-original"
    if len(parts) == 1 and (
        top.endswith(".json") or top.endswith(".bytes") or top.endswith(".txt")
    ):
        return "rom-original"
    if top == "Yarn":
        return "green-zone"
    return "rom-original"


def classify_bootstrap_relative(relative: str) -> str:
    """Classify a path relative to unity-assets/bootstrap/LovePlusDemo/."""
    parts = Path(relative).parts
    if not parts:
        return "green-zone"
    top = parts[0]
    if top in BOOTSTRAP_GREEN_DIRS:
        return "green-zone"
    if top == "HighDefinition":
        return "optional-hd"
    if top in BOOTSTRAP_ROM_DIRS:
        return "rom-original"
    if top == "UI" and len(parts) >= 2:
        sub = parts[1]
        if sub in BOOTSTRAP_UI_GREEN_DIRS:
            return "green-zone"
        if sub in BOOTSTRAP_UI_ROM_DIRS:
            return "rom-original"
        if sub in BOOTSTRAP_UI_OPTIONAL_HD_DIRS:
            return "optional-hd"
    return "green-zone"


def audit_zones(root: Path = ROOT) -> dict:
    """Summarize file counts and bytes across all three copyright zones."""
    totals: dict[str, dict[str, object]] = {
        zone: {"files": 0, "bytes": 0, "buckets": {}}
        for zone in ("green-zone", "optional-hd", "rom-original")
    }

    def record(zone: str, bucket: str, size: int) -> None:
        entry = totals[zone]
        entry["files"] = int(entry["files"]) + 1
        entry["bytes"] = int(entry["bytes"]) + size
        buckets = entry["buckets"]
        b_files, b_bytes = buckets.get(bucket, (0, 0))
        buckets[bucket] = (b_files + 1, b_bytes + size)

    content_root = root / UNITY_CONTENT_LOVEPLUS
    if content_root.is_dir():
        for f in sorted(content_root.rglob("*")):
            if not f.is_file() or f.name.endswith(".meta") or f.name == ".DS_Store":
                continue
            rel = f.relative_to(content_root).as_posix()
            zone = classify_content_relative(rel)
            top = Path(rel).parts[0]
            bucket = f"content/{top}" if len(Path(rel).parts) > 1 else "content/(root-tables)"
            record(zone, bucket, f.stat().st_size)

    boot_root = root / UNITY_BOOTSTRAP_LOVEPLUS
    if boot_root.is_dir():
        for f in sorted(boot_root.rglob("*")):
            if not f.is_file() or f.name.endswith(".meta") or f.name == ".DS_Store":
                continue
            rel = f.relative_to(boot_root).as_posix()
            zone = classify_bootstrap_relative(rel)
            parts = Path(rel).parts
            bucket = f"bootstrap/{parts[0]}/{parts[1]}" if parts[0] == "UI" and len(parts) >= 2 else f"bootstrap/{parts[0]}"
            record(zone, bucket, f.stat().st_size)

    return {
        zone: {
            "files": data["files"],
            "bytes": data["bytes"],
            "buckets": {
                k: {"files": v[0], "bytes": v[1]}
                for k, v in sorted(data["buckets"].items(), key=lambda kv: -kv[1][1])
            },
        }
        for zone, data in totals.items()
    }


def _read_texture_meta(file_path: Path) -> tuple[str, str, float]:
    meta_path = Path(str(file_path) + ".meta")
    filter_mode = "bilinear"
    wrap_mode = "clamp"
    ppu = 100.0
    if not meta_path.is_file():
        return filter_mode, wrap_mode, ppu
    txt = meta_path.read_text(encoding="utf-8", errors="ignore")
    m = FILTER_MODE_RE.search(txt)
    if m and int(m.group(1)) == 0:
        filter_mode = "point"
    m = WRAP_U_RE.search(txt)
    if m and int(m.group(1)) == 0:
        wrap_mode = "repeat"
    m = PPU_RE.search(txt)
    if m:
        ppu = float(m.group(1))
    return filter_mode, wrap_mode, ppu


def _kind_and_format(file_path: Path) -> tuple[str, str]:
    ext = file_path.suffix.lower().lstrip(".")
    if ext in ("png", "jpg", "jpeg"):
        return "texture", "jpg" if ext == "jpeg" else ext
    if ext in ("json", "txt", "md", "yarn"):
        return "text", ext
    if ext == "bytes":
        return "bytes", "bytes"
    if ext in ("ogg", "wav"):
        return "audio", ext
    if ext == "glb":
        return "gltf", "glb"
    return "bytes", ext or "bin"


def _shard_group(relative_under_demo: str) -> str:
    parts = Path(relative_under_demo).parts
    if not parts:
        return "rom-root"
    top = parts[0].lower()
    if top == "ui" and len(parts) >= 2:
        sub = parts[1].lower()
        if sub in ("dream", "gallery", "traveldream", "overnight", "townmap", "web", "renewalfeedback"):
            return f"ui-{sub}"
        return "ui-misc"
    if top in ("audio", "backgrounds", "characters", "eventbackgroundsprites", "runtime", "townmap", "sceneeffects"):
        return top
    return "native-tables"


def _deflate_raw(data: bytes, level: int = 6) -> bytes:
    comp = zlib.compressobj(level, zlib.DEFLATED, -15)
    return comp.compress(data) + comp.flush()


def pack_rom_direct(
    output_root: Path,
    *,
    root: Path = ROOT,
    include_bootstrap_rom: bool = True,
    compress_compressible: bool = True,
    filter_prefixes: list[str] | None = None,
) -> dict:
    """Pack all rom-original assets from unity-assets/ into output_root/rom/."""
    sources: list[tuple[str, Path]] = []

    def add_tree(base: Path, classifier) -> None:
        if not base.is_dir():
            return
        for f in sorted(base.rglob("*")):
            if not f.is_file() or f.name.endswith(".meta") or f.name == ".DS_Store" or f.name.endswith(".md"):
                continue
            rel = f.relative_to(base).as_posix()
            if "/Samples/" in rel:
                continue
            if classifier(rel) != "rom-original":
                continue
            logical = "LovePlusDemo/" + rel[: -len(f.suffix)] if f.suffix else "LovePlusDemo/" + rel
            if filter_prefixes and not any(logical.startswith(p) for p in filter_prefixes):
                continue
            sources.append((logical, f))

    add_tree(root / UNITY_CONTENT_LOVEPLUS, classify_content_relative)
    if include_bootstrap_rom:
        add_tree(root / UNITY_BOOTSTRAP_LOVEPLUS, classify_bootstrap_relative)

    # Deduplicate logical IDs fail-closed
    seen: dict[str, Path] = {}
    for logical, path in sources:
        if logical in seen:
            raise ValueError(f"Duplicate ROM logical ID: {logical} ({seen[logical]} vs {path})")
        seen[logical] = path

    rom_dir = output_root / "rom"
    packs_dir = rom_dir / "packs"
    packs_dir.mkdir(parents=True, exist_ok=True)

    # Group by shard family
    grouped: dict[str, list[tuple[str, Path]]] = {}
    for logical, path in sorted(seen.items()):
        rel_demo = logical[len("LovePlusDemo/") :]
        grouped.setdefault(_shard_group(rel_demo), []).append((logical, path))

    pack_records: list[dict] = []
    entries: list[dict] = []
    raw_total = 0
    stored_total = 0

    for group_name in sorted(grouped):
        shard_idx = 0
        shard_rel = f"rom/packs/{group_name}-{shard_idx:03d}.lpar"
        shard_path = output_root / shard_rel
        writer = shard_path.open("wb")
        writer.write(LPAR_MAGIC)
        hasher = hashlib.sha256(LPAR_MAGIC)

        def finalize_shard() -> None:
            nonlocal writer
            writer.close()
            pack_records.append({
                "path": shard_rel,
                "size": shard_path.stat().st_size,
                "sha256": hasher.hexdigest(),
            })

        try:
            for logical, src_path in grouped[group_name]:
                raw = src_path.read_bytes()
                raw_total += len(raw)
                kind, fmt = _kind_and_format(src_path)
                compression = "none"
                payload = raw
                if compress_compressible and fmt in ("json", "bytes", "txt", "glb", "wav") and len(raw) > 128:
                    comp = _deflate_raw(raw, level=6)
                    if len(comp) + 16 < len(raw):
                        payload = comp
                        compression = "deflate"

                if writer.tell() > len(LPAR_MAGIC) and writer.tell() + len(payload) > SHARD_LIMIT_BYTES:
                    finalize_shard()
                    shard_idx += 1
                    shard_rel = f"rom/packs/{group_name}-{shard_idx:03d}.lpar"
                    shard_path = output_root / shard_rel
                    writer = shard_path.open("wb")
                    writer.write(LPAR_MAGIC)
                    hasher = hashlib.sha256(LPAR_MAGIC)

                offset = writer.tell()
                writer.write(payload)
                hasher.update(payload)
                stored_total += len(payload)

                record: dict[str, object] = {
                    "resource": logical,
                    "pack": shard_rel,
                    "offset": offset,
                    "length": len(payload),
                    "kind": kind,
                    "format": fmt,
                }
                if compression != "none":
                    record["compression"] = compression
                    record["uncompressedLength"] = len(raw)
                if kind == "texture":
                    fmode, wmode, ppu = _read_texture_meta(src_path)
                    if fmode != "bilinear":
                        record["filterMode"] = fmode
                    if wmode != "clamp":
                        record["wrapMode"] = wmode
                    if ppu != 100.0:
                        record["pixelsPerUnit"] = ppu
                entries.append(record)
        finally:
            if not writer.closed:
                finalize_shard()

    index_doc = {
        "schema": SCHEMA,
        "packs": pack_records,
        "entries": entries,
    }
    index_path = rom_dir / "rom-index.json"
    index_path.write_text(
        json.dumps(index_doc, ensure_ascii=False, separators=(",", ":")) + "\n",
        encoding="utf-8",
    )

    return {
        "schema": SCHEMA,
        "outputRoot": str(output_root),
        "entryCount": len(entries),
        "packCount": len(pack_records),
        "rawBytes": raw_total,
        "storedBytes": stored_total,
        "savedBytes": raw_total - stored_total,
        "indexBytes": index_path.stat().st_size,
    }


def verify_rom_direct(output_root: Path) -> dict:
    """Read-only verification of rom/rom-index.json and all pack SHA-256 digests."""
    index_path = output_root / "rom/rom-index.json"
    doc = json.loads(index_path.read_text(encoding="utf-8"))
    if doc.get("schema") != SCHEMA:
        raise ValueError(f"Unexpected schema: {doc.get('schema')}")
    pack_sizes: dict[str, int] = {}
    for pack in doc.get("packs", []):
        p = output_root / pack["path"]
        data = p.read_bytes()
        if len(data) != pack["size"]:
            raise ValueError(f"Pack size mismatch: {pack['path']}")
        if hashlib.sha256(data).hexdigest() != pack["sha256"]:
            raise ValueError(f"Pack SHA-256 mismatch: {pack['path']}")
        pack_sizes[pack["path"]] = len(data)
    seen = set()
    for entry in doc.get("entries", []):
        res = entry["resource"]
        if res in seen:
            raise ValueError(f"Duplicate resource: {res}")
        seen.add(res)
        if "pack" in entry:
            psize = pack_sizes[entry["pack"]]
            if entry["offset"] < 0 or entry["length"] < 0 or entry["offset"] + entry["length"] > psize:
                raise ValueError(f"Invalid packed slice: {res}")
        elif "path" in entry:
            if not (output_root / entry["path"]).is_file():
                raise ValueError(f"Missing loose entry: {res}")
        else:
            raise ValueError(f"Entry missing path/pack: {res}")
    return {"verified": True, "packs": len(pack_sizes), "entries": len(seen)}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("audit", help="Audit copyright zones across unity-assets/")
    p = sub.add_parser("pack", help="Pack rom-original assets into rom/rom-index.json + .lpar")
    p.add_argument("--output", type=Path, required=True)
    p.add_argument("--no-bootstrap-rom", action="store_true")
    p.add_argument("--no-compress", action="store_true")
    p.add_argument("--prefix", action="append")
    v = sub.add_parser("verify", help="Verify a packed rom/ tree")
    v.add_argument("--output", type=Path, required=True)

    args = parser.parse_args(argv)
    if args.command == "audit":
        print(json.dumps(audit_zones(ROOT), ensure_ascii=False, indent=2))
    elif args.command == "pack":
        report = pack_rom_direct(
            args.output,
            root=ROOT,
            include_bootstrap_rom=not args.no_bootstrap_rom,
            compress_compressible=not args.no_compress,
            filter_prefixes=args.prefix,
        )
        print(json.dumps(report, ensure_ascii=False, indent=2))
    else:
        print(json.dumps(verify_rom_direct(args.output), ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
