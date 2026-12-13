#!/usr/bin/env python3
"""Per-entry deflate recompression for model-assets.pack and loveplus_animations.lpap.

Both formats remain 100% backwards-compatible with LovePlusModelDebugContent.cs and
LovePlusAnimationContent.cs: entries whose compressed bytes are smaller than raw bytes
store raw deflate (wbits=-15) payloads; otherwise they stay uncompressed.
Every entry is verified byte-for-byte against its original SHA-256 after writing.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import struct
import zlib
from pathlib import Path

MODEL_MAGIC = b"LPMD0001"
LPAP_HEADER = struct.Struct("<4sIIIQQ")


def deflate_raw(data: bytes, level: int = 6) -> bytes:
    compressor = zlib.compressobj(level, zlib.DEFLATED, -15)
    return compressor.compress(data) + compressor.flush()


def inflate_raw(data: bytes) -> bytes:
    return zlib.decompress(data, -15)


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def compress_model_pack(
    src_pack: Path,
    src_catalog: Path,
    dst_pack: Path,
    dst_catalog: Path,
    *,
    level: int = 6,
) -> dict:
    catalog = json.loads(src_catalog.read_text(encoding="utf-8"))
    if catalog.get("schema") != "loveplus-model-debug-catalog-v2":
        raise ValueError(f"Unsupported model catalog schema: {catalog.get('schema')}")
    raw_magic = catalog.get("store_magic", "")
    if not raw_magic:
        raise ValueError("Missing store_magic in model catalog")
    # LovePlusModelDebugContent.VerifyStoreMagic checks Encoding.ASCII.GetBytes(store_magic + "\n").
    header_magic = (raw_magic if raw_magic.endswith("\n") else raw_magic + "\n").encode("ascii")
    dst_pack.parent.mkdir(parents=True, exist_ok=True)
    dst_catalog.parent.mkdir(parents=True, exist_ok=True)

    raw_total = 0
    out_total = 0
    compressed_count = 0
    uncompressed_count = 0
    expected_hashes: dict[str, str] = {}

    with src_pack.open("rb") as reader, dst_pack.open("wb") as writer:
        magic = reader.read(len(header_magic))
        if magic != header_magic:
            raise ValueError(f"Invalid model pack magic: {magic!r} != {header_magic!r}")
        writer.write(header_magic)

        for entry in catalog.get("entries", []):
            if entry.get("status") != "previewable":
                continue
            src_off = int(entry["store_offset"])
            src_len = int(entry["store_length"])
            reader.seek(src_off)
            raw = reader.read(src_len)
            if len(raw) != src_len:
                raise ValueError(f"Truncated source entry: {entry['id']}")
            src_comp = entry.get("store_compression")
            if src_comp == "deflate":
                raw = inflate_raw(raw)
            elif src_comp == "gzip":
                raw = zlib.decompress(raw, 16 + 15)
            expected_hashes[entry["id"]] = sha256_bytes(raw)
            raw_total += len(raw)

            # 8-byte alignment matches LovePlusModelDebugBuild.py
            pad = (-writer.tell()) & 7
            if pad:
                writer.write(b"\0" * pad)
            new_off = writer.tell()
            comp = deflate_raw(raw, level=level)
            if len(comp) + 16 < len(raw):
                writer.write(comp)
                entry["store_offset"] = new_off
                entry["store_length"] = len(comp)
                entry["store_compression"] = "deflate"
                entry["store_uncompressed_length"] = len(raw)
                out_total += len(comp)
                compressed_count += 1
            else:
                writer.write(raw)
                entry["store_offset"] = new_off
                entry["store_length"] = len(raw)
                entry.pop("store_compression", None)
                entry.pop("store_uncompressed_length", None)
                out_total += len(raw)
                uncompressed_count += 1

    new_pack_size = dst_pack.stat().st_size
    catalog["store_size"] = new_pack_size
    dst_catalog.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    # Round-trip byte verification
    with dst_pack.open("rb") as verify_reader:
        assert verify_reader.read(len(header_magic)) == header_magic
        for entry in catalog.get("entries", []):
            if entry.get("status") != "previewable":
                continue
            verify_reader.seek(entry["store_offset"])
            payload = verify_reader.read(entry["store_length"])
            if entry.get("store_compression") == "deflate":
                payload = inflate_raw(payload)
                if len(payload) != entry["store_uncompressed_length"]:
                    raise ValueError(f"Uncompressed size mismatch: {entry['id']}")
            if sha256_bytes(payload) != expected_hashes[entry["id"]]:
                raise ValueError(f"Round-trip SHA-256 mismatch: {entry['id']}")

    return {
        "kind": "model-assets.pack",
        "sourceBytes": src_pack.stat().st_size,
        "outputBytes": new_pack_size,
        "savedBytes": src_pack.stat().st_size - new_pack_size,
        "rawPayloadBytes": raw_total,
        "storedPayloadBytes": out_total,
        "compressedEntries": compressed_count,
        "uncompressedEntries": uncompressed_count,
    }


def compress_animation_pack(
    src_pack: Path,
    dst_pack: Path,
    *,
    level: int = 6,
) -> dict:
    dst_pack.parent.mkdir(parents=True, exist_ok=True)
    src_size = src_pack.stat().st_size
    with src_pack.open("rb") as reader:
        header = reader.read(LPAP_HEADER.size)
        magic, version, count, flags, index_offset, index_size = LPAP_HEADER.unpack(header)
        if magic != b"LPAP" or version != 1 or flags != 0:
            raise ValueError("Unsupported LPAP header")
        reader.seek(index_offset)
        index = json.loads(reader.read(index_size).decode("utf-8"))
        if index.get("schema") != "loveplus-animation-pack-v1":
            raise ValueError(f"Unsupported LPAP schema: {index.get('schema')}")

        compressed_count = 0
        uncompressed_count = 0
        expected_hashes: dict[str, str] = {}

        with dst_pack.open("wb") as writer:
            writer.write(b"\0" * LPAP_HEADER.size)
            for entry in index["entries"]:
                src_comp = entry.get("compression")
                stored_len = int(entry["compressed_size"]) if src_comp in ("deflate", "gzip") else int(entry["size"])
                reader.seek(int(entry["offset"]))
                raw = reader.read(stored_len)
                if len(raw) != stored_len:
                    raise ValueError(f"Truncated LPAP entry: {entry['id']}")
                if src_comp == "deflate":
                    raw = inflate_raw(raw)
                elif src_comp == "gzip":
                    raw = zlib.decompress(raw, 16 + 15)
                expected_hashes[entry["id"]] = sha256_bytes(raw)
                if entry.get("sha256") and expected_hashes[entry["id"]] != entry["sha256"]:
                    raise ValueError(f"Source LPAP SHA-256 mismatch: {entry['id']}")

                new_off = writer.tell()
                comp = deflate_raw(raw, level=level) if len(raw) > 32 else raw
                if len(comp) + 8 < len(raw):
                    writer.write(comp)
                    entry["offset"] = new_off
                    entry["size"] = len(raw)
                    entry["compressed_size"] = len(comp)
                    entry["compression"] = "deflate"
                    compressed_count += 1
                else:
                    writer.write(raw)
                    entry["offset"] = new_off
                    entry["size"] = len(raw)
                    entry.pop("compressed_size", None)
                    entry.pop("compression", None)
                    uncompressed_count += 1

            new_index_offset = writer.tell()
            encoded_index = json.dumps(index, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
            writer.write(encoded_index)
            writer.seek(0)
            writer.write(LPAP_HEADER.pack(b"LPAP", 1, len(index["entries"]), 0, new_index_offset, len(encoded_index)))

    # Round-trip byte verification
    with dst_pack.open("rb") as verify_reader:
        magic, version, vcount, flags, voff, vsize = LPAP_HEADER.unpack(verify_reader.read(LPAP_HEADER.size))
        assert magic == b"LPAP" and version == 1 and flags == 0 and vcount == len(index["entries"])
        verify_reader.seek(voff)
        vindex = json.loads(verify_reader.read(vsize).decode("utf-8"))
        for entry in vindex["entries"]:
            is_comp = entry.get("compression") == "deflate"
            slen = entry["compressed_size"] if is_comp else entry["size"]
            verify_reader.seek(entry["offset"])
            payload = verify_reader.read(slen)
            if is_comp:
                payload = inflate_raw(payload)
            if len(payload) != entry["size"] or sha256_bytes(payload) != expected_hashes[entry["id"]]:
                raise ValueError(f"LPAP round-trip mismatch: {entry['id']}")

    out_size = dst_pack.stat().st_size
    return {
        "kind": "loveplus_animations.lpap",
        "sourceBytes": src_size,
        "outputBytes": out_size,
        "savedBytes": src_size - out_size,
        "compressedEntries": compressed_count,
        "uncompressedEntries": uncompressed_count,
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)

    m = sub.add_parser("model", help="Compress model-assets.pack + catalog.json")
    m.add_argument("--src-pack", type=Path, required=True)
    m.add_argument("--src-catalog", type=Path, required=True)
    m.add_argument("--dst-pack", type=Path, required=True)
    m.add_argument("--dst-catalog", type=Path, required=True)
    m.add_argument("--level", type=int, default=6)

    a = sub.add_parser("animation", help="Compress loveplus_animations.lpap")
    a.add_argument("--src-pack", type=Path, required=True)
    a.add_argument("--dst-pack", type=Path, required=True)
    a.add_argument("--level", type=int, default=6)

    args = parser.parse_args(argv)
    if args.command == "model":
        report = compress_model_pack(args.src_pack, args.src_catalog, args.dst_pack, args.dst_catalog, level=args.level)
    else:
        report = compress_animation_pack(args.src_pack, args.dst_pack, level=args.level)
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
