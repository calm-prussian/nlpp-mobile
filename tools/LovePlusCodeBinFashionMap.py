#!/usr/bin/env python3
"""Generate native LovePlus fashion resource maps from original game data.

This tool deliberately does not read Unity fashion data.  Its inputs are the
original ``code.bin``, Package 86 FSP tables, ``img.bin``, and the extraction
log.  The output keeps a resource that points at TEXI/YAML distinct from one
that points at MDL/SILM; filenames in neighbouring packages are never used to
invent a model dependency.
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import io
import re
import struct
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable, Optional, Sequence

try:
    from .LovePlusNativeResourceIndex import NativeResourceIndex
except ImportError:
    from LovePlusNativeResourceIndex import NativeResourceIndex

try:
    from .LovePlusFashionContract import (
        FSP_IDENTITIES,
        parse_cloth,
        parse_hair,
        parse_items,
        parse_leg,
    )
except ImportError:  # Direct ``python3 tools/...py`` execution.
    from LovePlusFashionContract import (
        FSP_IDENTITIES,
        parse_cloth,
        parse_hair,
        parse_items,
        parse_leg,
    )


CODE_IMAGE_BASE = 0x00100000
EXPECTED_CODE_SIZE = 8_126_464
EXPECTED_CODE_SHA256 = (
    "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"
)
EXPECTED_IMAGE_SIZE = 712_613_888
EXPECTED_IMAGE_SHA256 = (
    "62371b43644b1b87e840f9f697fa6438648e0b7780dcd44242fa3ba2cad28df0"
)
SELECTOR_TABLE_ADDRESS = 0x007A66B0
SELECTOR_COUNT = 996
VARIANT_AUX_TABLE_ADDRESS = 0x007A7640
ITEM_RESOURCE_TABLE_ADDRESS = 0x007A9290
ITEM_COUNT = 728
ITEM_AUX_TABLE_ADDRESS = 0x00892394

PACKAGE_HEADER = re.compile(
    r"^\[Package (?P<package>\d+) at offset 0x(?P<offset>[0-9A-Fa-f]+)\]$"
)
EXTRACTING = re.compile(
    r'^Extracting (?:(?:SERI|compressed) )?file "(?P<name>.+?)"'
    r'(?: as XML)?\.\.\.$'
)

STORY_ROLES = (
    (0, "manaka", "m"),
    (1, "rinko", "r"),
    (2, "nene", "n"),
)

ATTACHMENT_NODES = {
    0: 0x02B,
    1: 0x028,
    2: 0x021,
    3: 0x01F,
    4: 0x020,
    5: 0x022,
    6: 0x113,
    7: 0x017,
    8: 0x11B,
    9: 0x092,
    10: 0x015,
    11: 0x00A,
    12: 0x01C,
}
SPECIAL_ATTACHMENT_NODES = {
    421: 0x022,
    436: 0,
    451: 0x022,
    729: 0x015,
    730: 0x021,
}
SPECIAL_ITEM_RESOURCES = {
    729: (0x097F0001, 0x097F0003, 0x097F0002),
    730: (0x16960001, 0x16960003, 0x16960002),
}
SPECIAL_SELECTOR_RESOURCES = {
    997: 0x01400001,
    998: 0x06380001,
    999: 0x03D20001,
}


class FormatError(ValueError):
    pass


@dataclass(frozen=True)
class PackageRecord:
    offset: int
    child_names: tuple[str, ...]


class PackageCatalog(dict):
    """Physical extraction names keyed by their verified archive offsets."""
    def __init__(self, records):
        super().__init__(records)
        self.by_offset = {record.offset: number for number, record in self.items()}
        self._image = None
        self._index = None

    def physical_package(self, resource_id: int, image: bytes) -> Optional[int]:
        if self._image is not image:
            self._index = NativeResourceIndex(image)
            self._image = image
        return self.by_offset.get(self._index.package_offset(resource_id))


def sha256_bytes(value: bytes) -> str:
    return hashlib.sha256(value).hexdigest()


def code_offset(runtime_address: int) -> int:
    return runtime_address - CODE_IMAGE_BASE


def read_code(path: Path) -> bytes:
    value = path.read_bytes()
    if len(value) != EXPECTED_CODE_SIZE or sha256_bytes(value) != EXPECTED_CODE_SHA256:
        raise FormatError(f"code.bin identity mismatch: {path}")
    return value


def verify_fsp_sources(root: Path) -> None:
    for name, (expected_size, expected_hash) in FSP_IDENTITIES.items():
        value = (root / name).read_bytes()
        if len(value) != expected_size or sha256_bytes(value) != expected_hash:
            raise FormatError(f"FSP identity mismatch: {root / name}")


def parse_package_log(path: Path) -> dict[int, PackageRecord]:
    if not path.is_file():
        img_path = Path(__file__).resolve().parents[1] / "extracted/partition0/romfs/img.bin"
        if img_path.is_file():
            try:
                from .LovePlusRomImage import ImgBinArchive
            except ImportError:
                from LovePlusRomImage import ImgBinArchive
            archive = ImgBinArchive(img_path.read_bytes())
            return PackageCatalog({
                pkg: PackageRecord(group[0], tuple(entry[0] for entry in archive.raw_entries(pkg)))
                for pkg, group in enumerate(archive.groups)
            })
    raw: dict[int, tuple[int, list[str]]] = {}
    active: Optional[int] = None
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        match = PACKAGE_HEADER.match(line)
        if match:
            active = int(match.group("package"))
            raw[active] = (int(match.group("offset"), 16), [])
            continue
        match = EXTRACTING.match(line)
        if active is not None and match:
            raw[active][1].append(match.group("name"))
    return PackageCatalog({
        package: PackageRecord(offset, tuple(names))
        for package, (offset, names) in raw.items()
    })


def tag_name(value: int) -> str:
    raw = value.to_bytes(4, "little")
    if all(0x20 <= byte <= 0x7E for byte in raw):
        return raw.decode("ascii")
    return f"0x{value:08x}"


def read_c_string(value: bytes, offset: int) -> str:
    if offset < 0 or offset >= len(value):
        raise FormatError("PACK filename offset is outside img.bin")
    end = value.find(b"\0", offset)
    if end < 0:
        raise FormatError("PACK filename is not NUL terminated")
    return value[offset:end].decode("utf-8")


def resource_fields(
    resource_id: int,
    packages: dict[int, PackageRecord],
    image: bytes,
) -> dict[str, object]:
    if resource_id == 0:
        return {
            "resource_id": "0x00000000",
            "physical_package": "",
            "child_index": 0,
            "child_type": "NULL",
            "child_name": "",
            "package_model_candidates": "",
            "resolved_model": "",
            "model_resolution": "null_resource",
            "geometry_action": "none",
        }
    logical_package = resource_id >> 16
    child_index = resource_id & 0xFFFF
    if logical_package == 0:
        raise FormatError(f"malformed resource id 0x{resource_id:08x}")
    if not isinstance(packages, PackageCatalog):
        packages = PackageCatalog(packages)
    physical_package = packages.physical_package(resource_id, image)
    package = packages.get(physical_package)
    if package is None:
        return {
            "resource_id": f"0x{resource_id:08x}",
            "physical_package": physical_package if physical_package is not None else "",
            "child_index": child_index,
            "child_type": "UNAVAILABLE",
            "child_name": "",
            "package_model_candidates": "",
            "resolved_model": "",
            "model_resolution": "external_or_unavailable_package",
            "geometry_action": "external_or_unavailable_package",
        }
    if child_index == 0:
        child_type = "PACKAGE"
        child_name = ""
        model_candidates = ""
        resolved_model = ""
        model_resolution = "auxiliary_package_scope"
        action = "texture_change_auxiliary_package"
    else:
        header = struct.unpack_from("<4sBBH6I", image, package.offset)
        (
            magic,
            version,
            header_size,
            file_count,
            filename_offsets_offset,
            filename_table_offset,
            data_offset,
            package_size,
            uncompressed_size,
            reserved,
        ) = header
        if (
            magic != b"PACK"
            or version != 10
            or header_size not in (0x20, 0x30)
            or filename_table_offset < 32 + file_count * 32
            or filename_offsets_offset < filename_table_offset
            or data_offset < filename_offsets_offset + file_count * 4
        ):
            raise FormatError(f"unsupported PACK header for Package {physical_package}")
        files: list[tuple[str, str]] = []
        for index in range(file_count):
            descriptor = package.offset + 0x20 + index * 0x20
            if descriptor + 4 > len(image):
                raise FormatError(
                    f"Package {physical_package} descriptor is outside img.bin"
                )
            kind = tag_name(struct.unpack_from("<I", image, descriptor)[0])
            filename_relative_offset = struct.unpack_from(
                "<I",
                image,
                package.offset + filename_offsets_offset + index * 4,
            )[0]
            name = read_c_string(
                image,
                package.offset + filename_table_offset + filename_relative_offset,
            )
            files.append((kind, name))
        if package.child_names and tuple(name for _kind, name in files) != package.child_names:
            raise FormatError(
                f"Package {physical_package} descriptor/log filename order differs"
            )

        model_names = [
            name for kind, name in files if kind in ("MDL ", "SILM")
        ]
        package_model_candidates = ",".join(model_names)
        if child_index > file_count:
            child_type = "OUT_OF_RANGE"
            child_name = ""
            resolved_model = ""
            model_resolution = "runtime_descriptor_index_out_of_range"
            action = "no_model_geometry"
        else:
            child_type, child_name = files[child_index - 1]
        if child_index <= file_count and child_type in ("MDL ", "SILM"):
            resolved_model = child_name
            model_resolution = "exact_runtime_model_descriptor"
            action = "model_geometry"
        elif child_index <= file_count and not model_names:
            resolved_model = ""
            model_resolution = "selected_nonmodel_descriptor_no_package_model"
            action = "no_model_geometry"
        elif child_index <= file_count:
            resolved_model = ""
            model_resolution = "selected_nonmodel_descriptor"
            action = "no_model_geometry"
        model_candidates = package_model_candidates
    return {
        "resource_id": f"0x{resource_id:08x}",
        "physical_package": physical_package,
        "child_index": child_index,
        "child_type": child_type,
        "child_name": child_name,
        "package_model_candidates": model_candidates,
        "resolved_model": resolved_model,
        "model_resolution": model_resolution,
        "geometry_action": action,
    }


def decode_variant_aux_table(code: bytes) -> dict[tuple[int, int], int]:
    result: dict[tuple[int, int], int] = {}
    position = code_offset(VARIANT_AUX_TABLE_ADDRESS)
    while True:
        selector = struct.unpack_from("<h", code, position)[0]
        if selector == -1:
            break
        variant = code[position + 2]
        resource_id = struct.unpack_from("<I", code, position + 4)[0]
        key = (selector, variant)
        if key in result:
            raise FormatError(f"duplicate variant auxiliary row: {key}")
        result[key] = resource_id
        position += 8
    if len(result) != 905:
        raise FormatError(f"expected 905 variant rows, found {len(result)}")
    return result


def decode_item_aux_table(code: bytes) -> dict[int, int]:
    result: dict[int, int] = {}
    position = code_offset(ITEM_AUX_TABLE_ADDRESS)
    while True:
        selector = struct.unpack_from("<h", code, position)[0]
        if selector == -1:
            break
        resource_id = struct.unpack_from("<I", code, position + 4)[0]
        if selector in result:
            raise FormatError(f"duplicate item auxiliary row: {selector}")
        result[selector] = resource_id
        position += 8
    if len(result) != 114:
        raise FormatError(f"expected 114 item auxiliary rows, found {len(result)}")
    return result


def decode_selector_resources(code: bytes) -> dict[int, int]:
    position = code_offset(SELECTOR_TABLE_ADDRESS)
    values = struct.unpack_from(f"<{SELECTOR_COUNT}I", code, position)
    result = dict(enumerate(values))
    result[996] = 0
    result.update(SPECIAL_SELECTOR_RESOURCES)
    return result


def decode_item_resources(code: bytes) -> dict[tuple[int, int], int]:
    position = code_offset(ITEM_RESOURCE_TABLE_ADDRESS)
    values = struct.unpack_from(f"<{ITEM_COUNT * 3}I", code, position)
    result = {
        (selector, story_girl_axis): values[selector * 3 + story_girl_axis]
        for selector in range(ITEM_COUNT)
        for story_girl_axis in range(3)
    }
    for selector, role_values in SPECIAL_ITEM_RESOURCES.items():
        for story_girl_axis, value in enumerate(role_values):
            result[(selector, story_girl_axis)] = value
    return result


def prefixed(prefix: str, values: dict[str, object]) -> dict[str, object]:
    return {f"{prefix}_{key}": value for key, value in values.items()}


def tsv_text(fieldnames: Sequence[str], rows: Iterable[dict[str, object]]) -> str:
    output = io.StringIO(newline="")
    writer = csv.DictWriter(
        output,
        fieldnames=fieldnames,
        delimiter="\t",
        lineterminator="\n",
        extrasaction="raise",
    )
    writer.writeheader()
    writer.writerows(rows)
    return output.getvalue()


def attachment_node(selector: int, item: Optional[dict]) -> int:
    if selector in SPECIAL_ATTACHMENT_NODES:
        return SPECIAL_ATTACHMENT_NODES[selector]
    if item is None:
        return 0
    return ATTACHMENT_NODES.get(int(item["field_11_signed"]), 0)


def cloth_slot(record_type: int) -> int:
    if record_type in (0, 1, 4):
        return 0
    if record_type == 2:
        return 1
    if record_type == 3:
        return 3
    return 2


def build_outputs(
    code_path: Path,
    fsp_root: Path,
    image_path: Path,
    extraction_log: Path,
) -> dict[str, str]:
    code = read_code(code_path)
    verify_fsp_sources(fsp_root)
    image = image_path.read_bytes()
    if len(image) != EXPECTED_IMAGE_SIZE or sha256_bytes(image) != EXPECTED_IMAGE_SHA256:
        raise FormatError(f"img.bin identity mismatch: {image_path}")
    packages = parse_package_log(extraction_log)
    selectors = decode_selector_resources(code)
    variant_aux = decode_variant_aux_table(code)
    item_resources = decode_item_resources(code)
    item_aux = decode_item_aux_table(code)

    selector_rows = []
    for selector, resource_id in sorted(selectors.items()):
        variants = sorted(
            variant for (row_selector, variant) in variant_aux
            if row_selector == selector
        )
        selector_rows.append({
            "selector": selector,
            "table_source": (
                "dense_0x007a66b0"
                if selector < SELECTOR_COUNT
                else "special_literal_or_null"
            ),
            **resource_fields(resource_id, packages, image),
            "variant_aux_values": ",".join(str(value) for value in variants),
        })

    cloth_rows = []
    hair_rows = []
    leg_rows = []
    for story_girl_axis, character, prefix in STORY_ROLES:
        cloth = parse_cloth(
            fsp_root / f"fashion_cloth_param_{prefix}.fsp", character
        )
        for section in cloth["sections"]:
            for row in section["rows"]:
                selector = int(row["selector"])
                variant = int(row["variant"])
                primary = resource_fields(selectors.get(selector, 0), packages, image)
                auxiliary = resource_fields(
                    variant_aux.get((selector, variant), 0), packages, image
                )
                linked_selector = int(row.get("linked_leg_selector_at_12", -1))
                linked = resource_fields(
                    selectors.get(linked_selector, 0), packages, image
                )
                cloth_rows.append({
                    "story_girl_axis": story_girl_axis,
                    "character": character,
                    "section": section["section"],
                    "record_stride": section["record_stride"],
                    "target_slot": cloth_slot(int(row["type"])),
                    "selector": selector,
                    "variant": variant,
                    "alternate_selector": row["alternate_selector"],
                    "record_type": row["type"],
                    "field_05_signed": row["field_05_signed"],
                    "compatibility_mask": row["compatibility_mask"],
                    "linked_leg_selector": linked_selector,
                    "raw_hex": row["raw_hex"],
                    **prefixed("primary", primary),
                    **prefixed("variant_aux", auxiliary),
                    **prefixed("linked_leg_primary", linked),
                })

        hair = parse_hair(fsp_root / f"fashion_hair_param_{prefix}.fsp", character)
        for row in hair["rows"]:
            selector = int(row["selector"])
            hair_rows.append({
                "story_girl_axis": story_girl_axis,
                "character": character,
                "field_04": row["field_04"],
                "field_02_signed": (
                    row["field_02"] - 256
                    if row["field_02"] >= 128
                    else row["field_02"]
                ),
                "field_03_unused_by_lookup": row["field_03"],
                "selector": selector,
                "raw_hex": row["raw_hex"],
                **prefixed(
                    "primary", resource_fields(selectors.get(selector, 0), packages, image)
                ),
            })

        leg = parse_leg(fsp_root / f"fashion_leg_param_{prefix}.fsp", character)
        for row in leg["rows"]:
            selector = int(row["selector"])
            variant = int(row["variant"])
            leg_rows.append({
                "story_girl_axis": story_girl_axis,
                "character": character,
                "selector": selector,
                "variant": variant,
                "alternate_selector": row["alternate_selector"],
                "field_04_signed": row["field_04_signed"],
                "compatibility_mask_u16": row["compatibility_mask_u16"],
                "field_08": row["field_08"],
                "field_09_signed": row["field_09_signed"],
                "raw_hex": row["raw_hex"],
                **prefixed(
                    "primary", resource_fields(selectors.get(selector, 0), packages, image)
                ),
                **prefixed(
                    "variant_aux",
                    resource_fields(
                        variant_aux.get((selector, variant), 0), packages, image
                    ),
                ),
            })

    parsed_items = parse_items(fsp_root / "fashion_item_param.fsp")["rows"]
    items_by_selector = {int(row["selector"]): row for row in parsed_items}
    item_rows = []
    for selector in (*range(ITEM_COUNT), 729, 730):
        item = items_by_selector.get(selector)
        node = attachment_node(selector, item)
        for story_girl_axis, character, _prefix in STORY_ROLES:
            main = resource_fields(
                item_resources.get((selector, story_girl_axis), 0), packages, image
            )
            auxiliary = resource_fields(item_aux.get(selector, 0), packages, image)
            item_rows.append({
                "selector": selector,
                "story_girl_axis": story_girl_axis,
                "character": character,
                "main_resource_table_source": (
                    "dense_0x007a9290" if selector < ITEM_COUNT else "special_literal"
                ),
                "attachment_node_hex": f"0x{node:03x}",
                "assembly_path": (
                    "merged_main_component" if node == 0 else "independent_child_model"
                ),
                "field_02_s16": item["field_02_s16"] if item else "",
                "field_04_s16": item["field_04_s16"] if item else "",
                "field_06_signed": item["field_06_signed"] if item else "",
                "fields_07_to_10": (
                    ",".join(str(value) for value in item["fields_07_to_10"])
                    if item else ""
                ),
                "field_11_signed": item["field_11_signed"] if item else "",
                "field_12": item["field_12"] if item else "",
                "raw_hex": item["raw_hex"] if item else "",
                **prefixed("main", main),
                **prefixed("aux", auxiliary),
            })

    outputs = {
        "fashion-codebin-selector-resources.tsv": tsv_text(
            list(selector_rows[0]), selector_rows
        ),
        "fashion-codebin-cloth-records.tsv": tsv_text(
            list(cloth_rows[0]), cloth_rows
        ),
        "fashion-codebin-hair-records.tsv": tsv_text(
            list(hair_rows[0]), hair_rows
        ),
        "fashion-codebin-leg-records.tsv": tsv_text(
            list(leg_rows[0]), leg_rows
        ),
        "fashion-codebin-item-resources.tsv": tsv_text(
            list(item_rows[0]), item_rows
        ),
    }
    return outputs


def write_outputs(output_dir: Path, outputs: dict[str, str]) -> None:
    output_dir.mkdir(parents=True, exist_ok=True)
    for name, value in outputs.items():
        (output_dir / name).write_text(value, encoding="utf-8")


def validate_outputs(output_dir: Path, outputs: dict[str, str]) -> None:
    for name, expected in outputs.items():
        path = output_dir / name
        if not path.is_file() or path.read_text(encoding="utf-8") != expected:
            raise FormatError(f"generated map is stale: {path}")


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "validate"))
    parser.add_argument(
        "--code", type=Path, default=Path("extracted/partition0/exefs/code.bin")
    )
    parser.add_argument(
        "--fsp-root",
        type=Path,
        default=Path("extracted/partition0/romfs/Image/Package_00086"),
    )
    parser.add_argument(
        "--image", type=Path, default=Path("extracted/partition0/romfs/img.bin")
    )
    parser.add_argument(
        "--log", type=Path, default=Path("resource/metadata/extraction/nlpunpacker.log")
    )
    parser.add_argument(
        "--output-dir", type=Path, default=Path("docs/learning")
    )
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    args = build_parser().parse_args(argv)
    outputs = build_outputs(args.code, args.fsp_root, args.image, args.log)
    if args.command == "build":
        write_outputs(args.output_dir, outputs)
        print(
            "wrote native fashion maps: "
            + ", ".join(f"{name}={value.count(chr(10)) - 1}" for name, value in outputs.items())
        )
    else:
        validate_outputs(args.output_dir, outputs)
        print("validated native fashion maps")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
