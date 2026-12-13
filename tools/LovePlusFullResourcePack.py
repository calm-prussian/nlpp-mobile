#!/usr/bin/env python3
"""Build deterministic random-access packs for large LovePlus resource trees."""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from pathlib import Path
from typing import BinaryIO, Optional, Sequence


SCHEMA = "loveplus-full-resource-index-v1"
DEFAULT_SHARD_BYTES = 512 * 1024 * 1024
COPY_CHUNK_BYTES = 1024 * 1024
VOICE_NAME = re.compile(r"^voice_(\d{6})\.(?:wav|ogg)$", re.IGNORECASE)


class PackError(ValueError):
    pass


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for chunk in iter(lambda: source.read(COPY_CHUNK_BYTES), b""):
            digest.update(chunk)
    return digest.hexdigest()


def source_paths(root: Path, suffixes: Sequence[str]) -> list[Path]:
    normalized = {value.lower() if value.startswith(".") else "." + value.lower() for value in suffixes}
    paths = sorted(
        path
        for path in root.rglob("*")
        if path.is_file() and path.suffix.lower() in normalized and not path.name.startswith("._")
    )
    if not paths:
        raise PackError(f"No matching resources found under {root}")
    return paths


def entry_id(kind: str, relative: str, path: Path) -> str:
    if kind == "voice":
        match = VOICE_NAME.fullmatch(path.name)
        if match is None:
            raise PackError(f"Voice path has an invalid filename: {path}")
        return match.group(1)
    return relative


def copy_entry(source: Path, target: BinaryIO, pack_digest) -> tuple[int, str]:
    digest = hashlib.sha256()
    length = 0
    with source.open("rb") as stream:
        for chunk in iter(lambda: stream.read(COPY_CHUNK_BYTES), b""):
            target.write(chunk)
            digest.update(chunk)
            pack_digest.update(chunk)
            length += len(chunk)
    return length, digest.hexdigest()


def build(
    kind: str,
    root: Path,
    suffixes: Sequence[str],
    output_dir: Path,
    max_shard_bytes: int = DEFAULT_SHARD_BYTES,
) -> dict:
    root = root.resolve()
    output_dir = output_dir.resolve()
    if max_shard_bytes <= 0:
        raise PackError("Maximum shard size must be positive")
    paths = source_paths(root, suffixes)
    output_dir.mkdir(parents=True, exist_ok=True)

    entries = []
    packs = []
    seen_ids = set()
    pack_stream: Optional[BinaryIO] = None
    pack_name = ""
    pack_size = 0
    pack_entries = 0
    pack_digest = None

    def close_pack() -> None:
        nonlocal pack_stream, pack_size, pack_entries, pack_digest
        if pack_stream is None or pack_digest is None:
            return
        pack_stream.close()
        packs.append(
            {
                "name": pack_name,
                "length": pack_size,
                "entry_count": pack_entries,
                "sha256": pack_digest.hexdigest(),
            }
        )
        pack_stream = None
        pack_size = 0
        pack_entries = 0
        pack_digest = None

    try:
        for source in paths:
            source_size = source.stat().st_size
            if pack_stream is None or (pack_size and pack_size + source_size > max_shard_bytes):
                close_pack()
                pack_name = f"{kind}-{len(packs):03d}.lpar"
                pack_stream = (output_dir / pack_name).open("wb")
                pack_digest = hashlib.sha256()

            relative = source.relative_to(root).as_posix()
            identifier = entry_id(kind, relative, source)
            if identifier in seen_ids:
                raise PackError(f"Duplicate {kind} resource ID: {identifier}")
            seen_ids.add(identifier)
            offset = pack_size
            length, digest = copy_entry(source, pack_stream, pack_digest)
            if length != source_size:
                raise PackError(f"Resource changed while packing: {source}")
            entries.append(
                {
                    "id": identifier,
                    "path": relative,
                    "pack": pack_name,
                    "offset": offset,
                    "length": length,
                    "sha256": digest,
                }
            )
            pack_size += length
            pack_entries += 1
    finally:
        close_pack()

    document = {
        "schema": SCHEMA,
        "kind": kind,
        "source_root": str(root),
        "entry_count": len(entries),
        "total_bytes": sum(value["length"] for value in entries),
        "max_shard_bytes": max_shard_bytes,
        "packs": packs,
        "entries": entries,
    }
    (output_dir / "index.json").write_text(
        json.dumps(document, ensure_ascii=False, separators=(",", ":"), sort_keys=True) + "\n",
        encoding="utf-8",
    )
    return document


def validate(index_path: Path, pack_dir: Path, deep: bool = False) -> dict:
    document = json.loads(index_path.read_text(encoding="utf-8"))
    if document.get("schema") != SCHEMA:
        raise PackError(f"Unsupported resource index schema: {document.get('schema')}")
    entries = document.get("entries", [])
    packs = document.get("packs", [])
    if len(entries) != int(document.get("entry_count", -1)):
        raise PackError("Resource index entry count mismatch")
    if sum(int(value["length"]) for value in entries) != int(document.get("total_bytes", -1)):
        raise PackError("Resource index total byte count mismatch")

    pack_records = {value["name"]: value for value in packs}
    expected_offsets = {name: 0 for name in pack_records}
    seen_ids = set()
    for entry in entries:
        identifier = str(entry["id"])
        if identifier in seen_ids:
            raise PackError(f"Duplicate resource ID: {identifier}")
        seen_ids.add(identifier)
        pack_name = str(entry["pack"])
        if pack_name not in pack_records:
            raise PackError(f"Unknown resource pack: {pack_name}")
        if int(entry["offset"]) != expected_offsets[pack_name]:
            raise PackError(f"Non-contiguous resource offset in {pack_name}: {identifier}")
        expected_offsets[pack_name] += int(entry["length"])

    for name, record in pack_records.items():
        path = pack_dir / name
        if not path.is_file() or path.stat().st_size != int(record["length"]):
            raise PackError(f"Resource pack size mismatch: {path}")
        if expected_offsets[name] != int(record["length"]):
            raise PackError(f"Resource pack indexed length mismatch: {name}")
        if deep and sha256_file(path) != record["sha256"]:
            raise PackError(f"Resource pack checksum mismatch: {name}")

    return {
        "schema": "loveplus-full-resource-validation-v1",
        "kind": document["kind"],
        "entry_count": len(entries),
        "pack_count": len(packs),
        "total_bytes": document["total_bytes"],
        "deep_hash_validation": deep,
        "valid": True,
    }


def parser() -> argparse.ArgumentParser:
    root = argparse.ArgumentParser(description=__doc__)
    commands = root.add_subparsers(dest="command", required=True)
    build_command = commands.add_parser("build")
    build_command.add_argument("--kind", required=True)
    build_command.add_argument("--root", type=Path, required=True)
    build_command.add_argument("--suffix", action="append", required=True)
    build_command.add_argument("--output-dir", type=Path, required=True)
    build_command.add_argument("--max-shard-bytes", type=int, default=DEFAULT_SHARD_BYTES)
    validate_command = commands.add_parser("validate")
    validate_command.add_argument("--index", type=Path, required=True)
    validate_command.add_argument("--pack-dir", type=Path, required=True)
    validate_command.add_argument("--deep", action="store_true")
    return root


def main(argv: Optional[Sequence[str]] = None) -> int:
    args = parser().parse_args(argv)
    try:
        if args.command == "build":
            result = build(args.kind, args.root, args.suffix, args.output_dir, args.max_shard_bytes)
            print(json.dumps({key: result[key] for key in ("kind", "entry_count", "total_bytes")}, indent=2))
        else:
            print(json.dumps(validate(args.index, args.pack_dir, args.deep), indent=2))
        return 0
    except (PackError, OSError, ValueError, json.JSONDecodeError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
