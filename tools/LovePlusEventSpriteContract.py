#!/usr/bin/env python3
"""Recover the LovePlus+ startEventSprite selector table and texture bindings."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import struct
import xml.etree.ElementTree as ET
from pathlib import Path
from typing import Optional, Sequence


SCHEMA = "loveplus-event-sprite-contract-v1"
CODE_IMAGE_BASE = 0x00100000
EXPECTED_CODE_SIZE = 8_126_464
EXPECTED_CODE_SHA256 = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"
EXPECTED_IMG_SIZE = 712_613_888
EXPECTED_IMG_SHA256 = "62371b43644b1b87e840f9f697fa6438648e0b7780dcd44242fa3ba2cad28df0"
EVENT_TABLE_ADDRESS = 0x00791074
EVENT_TABLE_ROWS = 0x12E
EVENT_TABLE_STRIDE = 20
EVENT_TABLE_SHA256 = "837a4ddf782e68a9045ee5ea90fb4562a0157b1c3f995928a6890c93f6bf9dea"
DEFAULT_MASK_INDEX = 0
DEFAULT_VARIANT = 1
VARIANT_FALLBACK_BY_GIRL = [2, 0, 1]
SPECIAL_SELECTOR_RANGES = ((0x815, 0x817), (0x1800, 0x1801))

ARM_REGIONS = (
    (0x003F84E0, 0x188, "86bc68053a3ffedff99b3c451bbb2b66ce0eb55ef983261212de2e37dd973f3b", "startEventSprite_native_handler"),
    (0x003F8668, 0x28, "9e52755df748038d7abd56a307634e0a0a2f01d6a2ce591c3a8b89a0142c46c7", "endEventSprite_native_handler"),
    (0x003EC5C8, 0x30, "0b3e2c227b5e182377817f1b547974a9571c315bb4fec24309dd1f5b8809e2d9", "event_sprite_owner_start_wrapper"),
    (0x003EC160, 0x14, "2fa632ae1c9afb65c2aa9bdc377d1b0acc92f0b4c44a80f92df3e34a8ba2b237", "event_sprite_owner_end_wrapper"),
    (0x001D2380, 0x110, "052eddbc30dab9f4f9b33fbf5db2dd1e17d01f602b357e5fe037f64e503e4d9f", "event_sprite_selector_lookup"),
    (0x001D249C, 0x130, "54607915352c7ad6dfabbbc4087ba8a5225e498f16b73d1fbc50b44ed2f69370", "event_sprite_resource_request"),
)

PACKAGE_HEADER = re.compile(r"^\[Package (\d+) at offset 0x([0-9A-Fa-f]+)\]$")


class FormatError(ValueError):
    pass


def sha256_bytes(value: bytes) -> str:
    return hashlib.sha256(value).hexdigest()


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def path_for_document(path: Path, root: Path) -> str:
    try:
        return path.resolve().relative_to(root.resolve()).as_posix()
    except ValueError:
        return str(path.resolve())


def verify_code(path: Path) -> tuple[bytes, list[dict]]:
    data = path.read_bytes()
    if len(data) != EXPECTED_CODE_SIZE or sha256_bytes(data) != EXPECTED_CODE_SHA256:
        raise FormatError("code.bin identity does not match the verified LovePlus+ build")
    regions = []
    for address, size, expected_hash, purpose in ARM_REGIONS:
        offset = address - CODE_IMAGE_BASE
        actual_hash = sha256_bytes(data[offset:offset + size])
        if actual_hash != expected_hash:
            raise FormatError(f"ARM region hash differs at 0x{address:08x}")
        regions.append(
            {
                "runtime_address": address,
                "runtime_address_hex": f"0x{address:08x}",
                "file_offset_hex": f"0x{offset:08x}",
                "size": size,
                "sha256": expected_hash,
                "purpose": purpose,
            }
        )
    return data, regions


def package_offsets(log_path: Path) -> dict[int, int]:
    result: dict[int, int] = {}
    for line in log_path.read_text(encoding="utf-8", errors="replace").splitlines():
        match = PACKAGE_HEADER.match(line)
        if match:
            result[int(match.group(1))] = int(match.group(2), 16)
    return result


def read_c_string(payload: bytes, offset: int) -> str:
    if offset < 0 or offset >= len(payload):
        raise FormatError("PACK filename offset is out of range")
    end = payload.find(b"\0", offset)
    if end < 0:
        raise FormatError("PACK filename is not NUL-terminated")
    return payload[offset:end].decode("utf-8")


def parse_package_descriptors(img_bin: Path, offsets: dict[int, int], package_id: int) -> list[dict]:
    if img_bin.stat().st_size != EXPECTED_IMG_SIZE or sha256_file(img_bin) != EXPECTED_IMG_SHA256:
        raise FormatError("img.bin identity mismatch")
    if package_id not in offsets:
        raise FormatError(f"Package {package_id} is absent from extraction log")

    package_offset = offsets[package_id]
    fd = os.open(img_bin, os.O_RDONLY)
    try:
        header = os.pread(fd, 32, package_offset)
        if len(header) != 32:
            raise FormatError(f"Package {package_id} header is truncated")
        (
            magic, version, declared_header_size, file_count,
            filename_offsets_offset, filename_table_offset, data_offset,
            package_size, uncompressed_size, reserved,
        ) = struct.unpack("<4sBBH6I", header)
        if (
            magic != b"PACK" or version != 10 or reserved != 0
            or declared_header_size not in (32, 48)
            or filename_table_offset != 32 + file_count * 32
            or filename_offsets_offset < filename_table_offset
            or data_offset < filename_offsets_offset + file_count * 4
            or package_size < data_offset
            or uncompressed_size < data_offset
        ):
            raise FormatError(f"Package {package_id} has an unsupported PACK header")

        descriptors = os.pread(fd, file_count * 32, package_offset + 32)
        filename_payload = os.pread(
            fd,
            filename_offsets_offset - filename_table_offset,
            package_offset + filename_table_offset,
        )
        filename_offsets = struct.unpack(
            f"<{file_count}I",
            os.pread(fd, file_count * 4, package_offset + filename_offsets_offset),
        )
    finally:
        os.close(fd)

    files = []
    for index in range(file_count):
        fields = struct.unpack_from("<4s7I", descriptors, index * 32)
        kind = fields[0].decode("ascii", errors="replace").rstrip("\0 ")
        files.append(
            {
                "descriptor_index_one_based": index + 1,
                "name": read_c_string(filename_payload, filename_offsets[index]),
                "kind": kind,
                "descriptor_raw_u32_after_kind": list(fields[1:]),
            }
        )
    return files


def decode_table(code: bytes) -> list[dict]:
    offset = EVENT_TABLE_ADDRESS - CODE_IMAGE_BASE
    payload = code[offset:offset + EVENT_TABLE_ROWS * EVENT_TABLE_STRIDE]
    if sha256_bytes(payload) != EVENT_TABLE_SHA256:
        raise FormatError("event sprite selector table hash differs")
    rows = []
    for index in range(EVENT_TABLE_ROWS):
        row_offset = index * EVENT_TABLE_STRIDE
        (
            resource_id, selector, mask, raw_padding_7,
            girl, variant, raw_padding_13, raw_padding_14, raw_padding_15,
            ordinal,
        ) = struct.unpack_from("<I H B B I b B B B I", payload, row_offset)
        rows.append(
            {
                "table_row": index,
                "resource_id": resource_id,
                "resource_id_hex": f"0x{resource_id:08x}",
                "event_sprite_selector": selector,
                "event_sprite_selector_hex": f"0x{selector:04x}",
                "mask": mask,
                "girl_selector": girl,
                "girl_selector_hex": f"0x{girl:08x}",
                "variant": variant,
                "ordinal": ordinal,
                "raw_padding": [raw_padding_7, raw_padding_13, raw_padding_14, raw_padding_15],
            }
        )
    return rows


def is_special_selector(selector: int) -> bool:
    return any(start <= selector <= end for start, end in SPECIAL_SELECTOR_RANGES)


def normalize_query(mask_index: int, girl: int, variant: int) -> tuple[int, int, int]:
    if mask_index >= 4:
        mask_index = 0
    if girl >= 3:
        girl = 0
    # ARM uses an unsigned compare, so -1/0xffffffff also selects the
    # per-girl fallback instead of behaving like a wildcard query.
    if variant < 0 or variant >= 3:
        variant = VARIANT_FALLBACK_BY_GIRL[girl]
    return mask_index, girl, variant


def resolve_query(
    rows: list[dict],
    selector: int,
    girl: int,
    mask_index: int = DEFAULT_MASK_INDEX,
    variant: int = DEFAULT_VARIANT,
) -> Optional[dict]:
    if is_special_selector(selector):
        return next(
            (row for row in rows if row["event_sprite_selector"] == selector),
            None,
        )

    mask_index, girl, variant = normalize_query(mask_index, girl, variant)
    mask_bit = 1 << mask_index
    for row in rows:
        if (
            row["event_sprite_selector"] == selector
            and row["girl_selector"] == girl
            and (row["variant"] == -1 or row["variant"] == variant)
            and row["mask"] & mask_bit
        ):
            return row
    return None


def read_texture_dimensions(metadata_path: Path) -> dict[str, int]:
    if not metadata_path.is_file():
        raise FormatError(f"event sprite TEXI metadata is missing: {metadata_path}")
    try:
        root = ET.parse(metadata_path).getroot()
    except (ET.ParseError, OSError) as exception:
        raise FormatError(
            f"event sprite TEXI metadata is unreadable: {metadata_path}"
        ) from exception

    values = {
        parameter.get("Name"): parameter.findtext("Value")
        for parameter in root.findall("./Parameters/Parameter")
    }
    try:
        dimensions = {
            "storage_width": int(values["w"]),
            "storage_height": int(values["h"]),
            "content_width": int(values["ow"]),
            "content_height": int(values["oh"]),
        }
    except (KeyError, TypeError, ValueError) as exception:
        raise FormatError(
            f"event sprite TEXI metadata has invalid dimensions: {metadata_path}"
        ) from exception
    if (
        dimensions["storage_width"] <= 0
        or dimensions["storage_height"] <= 0
        or dimensions["content_width"] <= 0
        or dimensions["content_height"] <= 0
        or dimensions["content_width"] > dimensions["storage_width"]
        or dimensions["content_height"] > dimensions["storage_height"]
    ):
        raise FormatError(
            f"event sprite TEXI dimensions are out of range: {metadata_path}"
        )
    return dimensions


def bind_resources(
    rows: list[dict],
    packages: dict[int, list[dict]],
    image_root: Path,
    metadata_root: Path,
    project: Path,
) -> None:
    for row in rows:
        resource_id = int(row["resource_id"])
        encoded_package = resource_id >> 16
        order_index = resource_id & 0xFFFF
        if encoded_package == 0 or order_index == 0:
            raise FormatError(f"unexpected event sprite resource ID 0x{resource_id:08x}")
        physical_package = encoded_package - 1
        descriptors = packages.get(physical_package)
        if not descriptors or order_index > len(descriptors):
            raise FormatError(
                f"resource 0x{resource_id:08x} is outside Package {physical_package} descriptors"
            )
        descriptor = descriptors[order_index - 1]
        texi_name = descriptor["name"]
        png_name = Path(texi_name).with_suffix(".png").name
        source = image_root / f"Package_{physical_package:05d}" / png_name
        if not source.is_file():
            raise FormatError(f"converted event sprite PNG is missing: {source}")
        metadata = (
            metadata_root
            / f"Package_{physical_package:05d}"
            / f"{texi_name}.xml"
        )
        dimensions = read_texture_dimensions(metadata)
        row["resource"] = {
            "encoded_package": encoded_package,
            "physical_package": physical_package,
            "package_order_index_one_based": order_index,
            "pack_descriptor_name": texi_name,
            "pack_descriptor_kind": descriptor["kind"],
            "asset": png_name,
            "source": path_for_document(source, project),
            "source_sha256": sha256_file(source),
            "source_bytes": source.stat().st_size,
            **dimensions,
            "status": "static_png",
        }


def sample(rows: list[dict], selector: int, girl: int, mask_index: int = 0, variant: int = 1) -> dict:
    row = resolve_query(rows, selector, girl, mask_index, variant)
    if row is None:
        raise FormatError(f"event sprite sample selector=0x{selector:x}, girl={girl} did not resolve")
    resource = row["resource"]
    return {
        "selector": selector,
        "selector_hex": f"0x{selector:04x}",
        "girl": girl,
        "mask_index": mask_index,
        "variant": variant,
        "table_row": row["table_row"],
        "resource_id": row["resource_id"],
        "resource_id_hex": row["resource_id_hex"],
        "package_order_index_one_based": resource["package_order_index_one_based"],
        "asset": resource["asset"],
    }


def build_document(
    code_path: Path,
    img_bin: Path,
    image_root: Path,
    log_path: Path,
    metadata_root: Optional[Path] = None,
) -> dict:
    project = Path.cwd()
    if metadata_root is None:
        metadata_root = code_path.parent.parent / "romfs" / "Image"
    code, regions = verify_code(code_path)
    rows = decode_table(code)
    offsets = package_offsets(log_path)
    package_ids = sorted({(int(row["resource_id"]) >> 16) - 1 for row in rows})
    packages = {
        package_id: parse_package_descriptors(img_bin, offsets, package_id)
        for package_id in package_ids
    }
    bind_resources(rows, packages, image_root, metadata_root, project)
    unique_assets = {
        row["resource"]["source"]: row["resource"]
        for row in rows
    }
    return {
        "schema": SCHEMA,
        "row_count": len(rows),
        "unique_resource_count": len({row["resource_id"] for row in rows}),
        "unique_static_png_count": len(unique_assets),
        "default_mask_index": DEFAULT_MASK_INDEX,
        "default_variant": DEFAULT_VARIANT,
        "variant_fallback_by_girl": VARIANT_FALLBACK_BY_GIRL,
        "lookup_semantics": {
            "argument_order": "startEventSprite(event_sprite_selector, girl_selector[, display_flag])",
            "ordinary_match": (
                "first row where selector matches, girl matches, variant is -1 or current variant, "
                "and row.mask contains bit (1 << mask_index)"
            ),
            "normalization": (
                "mask_index >= 4 falls back to 0; girl_selector >= 3 falls back to 0; "
                "variant compared as u32 >= 3 maps through [2, 0, 1] by normalized girl"
            ),
            "special_selectors": [
                {"start": start, "start_hex": f"0x{start:04x}", "end": end, "end_hex": f"0x{end:04x}"}
                for start, end in SPECIAL_SELECTOR_RANGES
            ],
            "special_selector_match": "selectors in the special ranges scan by selector only",
            "resource_id_rule": (
                "encoded package high16 is physical Package_N + 1; low16 is the one-based PACK descriptor index"
            ),
            "unity_runtime_context": (
                "Unity derives mask_index from the current original-calendar month and accepts "
                "the active variant from its presentation context; the database default is variant=1"
            ),
        },
        "rows": rows,
        "sources": {
            "code_bin": path_for_document(code_path, project),
            "code_sha256": EXPECTED_CODE_SHA256,
            "img_bin": path_for_document(img_bin, project),
            "img_bin_sha256": EXPECTED_IMG_SHA256,
            "image_root": path_for_document(image_root, project),
            "texi_metadata_root": path_for_document(metadata_root, project),
            "extraction_log": path_for_document(log_path, project),
            "event_table": {
                "runtime_address_hex": f"0x{EVENT_TABLE_ADDRESS:08x}",
                "rows": EVENT_TABLE_ROWS,
                "stride": EVENT_TABLE_STRIDE,
                "sha256": EVENT_TABLE_SHA256,
            },
            "verified_arm_regions": regions,
        },
        "validation": {
            "all_rows_bound_to_static_png": True,
            "package_ids": package_ids,
            "sample_resolution": [
                sample(rows, 0x53, 2),
                sample(rows, 0x52, 2),
                sample(rows, 0x29, 1),
                sample(rows, 0x0000, 0),
                sample(rows, 0x0044, 1, mask_index=0),
                sample(rows, 0x0044, 1, mask_index=1),
            ],
        },
    }


def build_asset_manifest(document: dict) -> dict:
    unique: dict[str, dict] = {}
    for row in document["rows"]:
        resource = row["resource"]
        relative = (
            Path(f"Package_{resource['physical_package']:05d}") /
            resource["asset"]
        ).as_posix()
        unique[relative] = {
            "id": relative,
            "filename": resource["asset"],
            "source": resource["source"],
            "content_package_id": "event-sprite-images",
            "content_path": f"event_sprites/source_png/{relative}",
            "bytes": resource["source_bytes"],
            "sha256": resource["source_sha256"],
        }
    assets = [unique[key] for key in sorted(unique)]
    return {
        "schema": "loveplus-event-sprite-assets-v1",
        "asset_count": len(assets),
        "total_bytes": sum(asset["bytes"] for asset in assets),
        "source_contract_schema": SCHEMA,
        "assets": assets,
    }


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(
        json.dumps(value, ensure_ascii=False, separators=(",", ":")) + "\n",
        encoding="utf-8",
    )


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "validate", "build-assets", "validate-assets"))
    parser.add_argument("--code", type=Path, default=Path("extracted/partition0/exefs/code.bin"))
    parser.add_argument("--img-bin", type=Path, default=Path("extracted/partition0/romfs/img.bin"))
    parser.add_argument("--image-root", type=Path, default=Path("resource/textures/converted/partition0/romfs/Image"))
    parser.add_argument(
        "--texi-metadata-root",
        type=Path,
        default=Path("extracted/partition0/romfs/Image"),
    )
    parser.add_argument("--log", type=Path, default=Path("resource/metadata/extraction/nlpunpacker.log"))
    parser.add_argument("--output", type=Path, default=Path("resource/event_sprites/event_sprite_contract_v1.json"))
    parser.add_argument("--asset-output", type=Path, default=Path("resource/event_sprites/event_sprite_assets_v1.json"))
    args = parser.parse_args(argv)

    document = build_document(
        args.code,
        args.img_bin,
        args.image_root,
        args.log,
        args.texi_metadata_root,
    )
    if args.command == "build":
        write_json(args.output, document)
        print(
            f"wrote {args.output}: rows={document['row_count']}, "
            f"unique_pngs={document['unique_static_png_count']}"
        )
        return 0
    if args.command == "validate":
        if json.loads(args.output.read_text(encoding="utf-8")) != document:
            raise FormatError(f"{args.output} does not match reproducible event sprite data")
        print(f"validated {args.output}: event sprite contract is reproducible")
        return 0

    manifest = build_asset_manifest(document)
    if args.command == "build-assets":
        write_json(args.asset_output, manifest)
        print(
            f"wrote {args.asset_output}: assets={manifest['asset_count']}, "
            f"bytes={manifest['total_bytes']}"
        )
        return 0
    if json.loads(args.asset_output.read_text(encoding="utf-8")) != manifest:
        raise FormatError(f"{args.asset_output} does not match reproducible event sprite assets")
    print(f"validated {args.asset_output}: event sprite assets are reproducible")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
