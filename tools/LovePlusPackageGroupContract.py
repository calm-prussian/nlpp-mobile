#!/usr/bin/env python3
"""Recover motion resource-group IDs from original img.bin PACK descriptor order."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import struct
from pathlib import Path
from typing import Optional, Sequence


SCHEMA = "loveplus-package-group-contract-v1"
EXPECTED_IMAGE_SIZE = 712_613_888
EXPECTED_IMAGE_SHA256 = "62371b43644b1b87e840f9f697fa6438648e0b7780dcd44242fa3ba2cad28df0"
PACKAGE_HEADER = re.compile(r"^\[Package (\d+) at offset 0x([0-9A-Fa-f]+)\]$")
EXTRACTING = re.compile(r'^Extracting (?:compressed )?file "(.+)"\.\.\.$')


class FormatError(ValueError):
    pass


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def extraction_index(path: Path) -> tuple[dict[int, int], dict[int, list[str]]]:
    offsets = {}
    names = {}
    active = None
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        match = PACKAGE_HEADER.match(line)
        if match:
            active = int(match.group(1))
            offsets[active] = int(match.group(2), 16)
            names[active] = []
            continue
        match = EXTRACTING.match(line)
        if active is not None and match:
            names[active].append(match.group(1))
    return offsets, names


def read_c_string(payload: bytes, offset: int) -> str:
    if offset < 0 or offset >= len(payload):
        raise FormatError("PACK filename offset is out of range")
    end = payload.find(b"\0", offset)
    if end < 0:
        raise FormatError("PACK filename is not NUL-terminated")
    return payload[offset:end].decode("utf-8")


def parse_package(fd: int, package_id: int, offset: int) -> dict:
    header = os.pread(fd, 32, offset)
    if len(header) != 32:
        raise FormatError(f"Package {package_id} header is truncated")
    (
        magic, version, header_size, file_count,
        filename_offsets_offset, filename_table_offset, data_offset,
        package_size, uncompressed_size, reserved,
    ) = struct.unpack("<4sBBH6I", header)
    if (
        magic != b"PACK" or version != 10 or header_size != 32 or reserved != 0
        or package_size != uncompressed_size
        or filename_table_offset < 32 + file_count * 32
        or filename_offsets_offset < filename_table_offset
        or data_offset < filename_offsets_offset + file_count * 4
    ):
        raise FormatError(f"Package {package_id} has an unsupported PACK header")

    descriptors = os.pread(fd, file_count * 32, offset + 32)
    filename_payload = os.pread(
        fd, filename_offsets_offset - filename_table_offset,
        offset + filename_table_offset,
    )
    filename_offsets = struct.unpack(
        f"<{file_count}I",
        os.pread(fd, file_count * 4, offset + filename_offsets_offset),
    )
    files = []
    for index in range(file_count):
        fields = struct.unpack_from("<4s7I", descriptors, index * 32)
        kind = fields[0].decode("ascii", errors="replace").rstrip("\0 ")
        size = int(fields[2])
        relative_offset = int(fields[3])
        if relative_offset < data_offset or relative_offset + size > package_size:
            raise FormatError(f"Package {package_id} descriptor {index} is out of range")
        files.append({
            "descriptor_index_one_based": index + 1,
            "name": read_c_string(filename_payload, filename_offsets[index]),
            "kind": kind,
            "bytes": size,
            "data_offset_in_package": relative_offset,
            "descriptor_raw_u32_after_kind": list(fields[1:]),
        })
    return {
        "package_id": package_id,
        "img_bin_offset": offset,
        "img_bin_offset_hex": f"0x{offset:08x}",
        "pack_version": version,
        "header_size": header_size,
        "file_count": file_count,
        "package_size": package_size,
        "files": files,
    }


def build_document(presentation_path: Path, image_path: Path, log_path: Path) -> dict:
    if image_path.stat().st_size != EXPECTED_IMAGE_SIZE or sha256_file(image_path) != EXPECTED_IMAGE_SHA256:
        raise FormatError("img.bin identity mismatch")
    presentation = json.loads(presentation_path.read_text(encoding="utf-8"))
    if presentation.get("schema") != "loveplus-presentation-selector-table-v3":
        raise FormatError("unsupported presentation selector contract")
    offsets, extracted_names = extraction_index(log_path)
    package_rows = []
    phase_mapping_count = 0
    fd = os.open(image_path, os.O_RDONLY)
    try:
        for motion in presentation["motion_list"]:
            package_id = int(motion["package_id"])
            if package_id not in offsets:
                raise FormatError(f"Package {package_id} is absent from extraction log")
            package = parse_package(fd, package_id, offsets[package_id])
            archive_names = [row["name"] for row in package["files"]]
            if archive_names != extracted_names[package_id]:
                raise FormatError(f"Package {package_id} descriptor/log order differs")
            extracted_files = sorted(Path(value).name for value in motion["mot_files"])
            if sorted(name for name in archive_names if name.lower().endswith(".mot")) != extracted_files:
                raise FormatError(f"Package {package_id} presentation/PACK files differ")

            mappings = []
            for phase in motion["phase_groups"]:
                raw_group_id = int(phase["phase_group"])
                primary_name = phase["primary"] + ".mot"
                descriptor = next(
                    (row for row in package["files"] if row["name"] == primary_name), None
                )
                if descriptor is None or descriptor["descriptor_index_one_based"] != raw_group_id:
                    raise FormatError(
                        f"Package {package_id} group {raw_group_id} is not {primary_name}"
                    )
                mappings.append({
                    "raw_resource_group_id": raw_group_id,
                    "pack_descriptor_index_one_based": descriptor["descriptor_index_one_based"],
                    "primary": phase["primary"],
                    "primary_asset": primary_name,
                    "name_suffix": phase["name_suffix"],
                    "parallel_auxiliaries": phase["auxiliaries"],
                    "parallel_auxiliary_descriptor_indices_one_based": [
                        next(
                            row["descriptor_index_one_based"]
                            for row in package["files"]
                            if row["name"] == auxiliary + ".mot"
                        )
                        for auxiliary in phase["auxiliaries"]
                    ],
                })
                phase_mapping_count += 1
            package["motion_list_index"] = int(motion["index"])
            package["property_raw_u16"] = int(motion["property_raw_u16"])
            package["property_mode"] = int(motion["property_mode"])
            package["grouping_status"] = motion["grouping_status"]
            package["raw_group_mappings"] = mappings
            package["non_phase_assets"] = [
                row for row in package["files"]
                if row["name"].removesuffix(".mot") in motion["unclassified_clips"]
            ]
            package_rows.append(package)
    finally:
        os.close(fd)

    if len(package_rows) != 1041 or phase_mapping_count != 1626:
        raise FormatError("motion PACK corpus invariants changed")
    standard = [row for row in package_rows if row["raw_group_mappings"]]
    return {
        "schema": SCHEMA,
        "sources": {
            "img_bin": image_path.as_posix(),
            "img_bin_bytes": EXPECTED_IMAGE_SIZE,
            "img_bin_sha256": EXPECTED_IMAGE_SHA256,
            "extraction_log": log_path.as_posix(),
            "presentation_selector_contract": presentation_path.as_posix(),
            "presentation_selector_contract_sha256": sha256_file(presentation_path),
        },
        "pack_layout": {
            "magic": "PACK",
            "version": 10,
            "header_size": 32,
            "descriptor_size": 32,
            "file_count_field": "u16 at offset 6",
            "filename_table_offset_field": "u32 at offset 12",
            "data_offset_field": "u32 at offset 16",
            "filename_offset_array": "one u32 per descriptor before data",
            "resource_group_rule": (
                "raw resource group ID is the one-based PACK descriptor index; "
                "the original renderer initializes group 1 and increments/wraps this ID"
            ),
        },
        "motion_package_count": len(package_rows),
        "packages_with_phase_groups": len(standard),
        "raw_group_mapping_count": phase_mapping_count,
        "all_raw_groups_match_primary_descriptor_order": True,
        "packages": package_rows,
        "evidence_boundary": (
            "All 1041 original motion PACK headers and descriptor/name orders are read directly "
            "from hash-locked img.bin and match the extraction log. All 1626 recovered primary "
            "phase groups occupy the same one-based descriptor index as the renderer group ID. "
            "Suffix-matched skirt tracks are preserved as parallel assets at their own descriptor "
            "indices; their exact renderer blend owner remains separate from primary group lookup."
        ),
    }


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "validate"))
    parser.add_argument(
        "--presentation", type=Path,
        default=Path("resource/scripts/native_commands/presentation_selector_table_v3.json"),
    )
    parser.add_argument(
        "--image", type=Path,
        default=Path("extracted/partition0/romfs/img.bin"),
    )
    parser.add_argument(
        "--log", type=Path,
        default=Path("resource/metadata/extraction/nlpunpacker.log"),
    )
    parser.add_argument(
        "--output", type=Path,
        default=Path("resource/animations/runtime/package_group_contract_v1.json"),
    )
    args = parser.parse_args(argv)
    document = build_document(args.presentation, args.image, args.log)
    if args.command == "build":
        write_json(args.output, document)
        print(
            f"wrote {args.output}: packages={document['motion_package_count']}, "
            f"groups={document['raw_group_mapping_count']}"
        )
        return 0
    if json.loads(args.output.read_text(encoding="utf-8")) != document:
        raise FormatError(f"{args.output} is stale")
    print(f"validated {args.output}: PACK group contract is reproducible")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
