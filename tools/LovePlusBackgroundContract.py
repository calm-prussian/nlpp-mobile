#!/usr/bin/env python3
"""Recover the LovePlus+ static background-selection and resource tables.

The native setBackGround path uses three layers:

* an ordinary script selector is already BGParam's logical selector;
* a context mask chooses another row in the same logical selector group;
* that row's generated background ID indexes a code.bin resource pair whose
  second word is the JPEG resource ID.

This tool preserves every field and stages the normal BGParam JPEGs plus the
static members of the adjacent special-background resource range.
It deliberately keeps the two option axes as masks: their selection behavior
and filename correlation are verified, while user-facing weather/time names
would overstate the ARM evidence.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import shutil
import struct
from pathlib import Path
from typing import Optional, Sequence


SCHEMA = "loveplus-background-contract-v1"
CODE_IMAGE_BASE = 0x00100000
EXPECTED_CODE_SIZE = 8_126_464
EXPECTED_CODE_SHA256 = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"
BG_PARAM_SHA256 = "213523c89e16269530e4bfb960355d2f204733b177eddbbc2b72558068b2d783"
SPOT_PARAM_SHA256 = "6a4fcd9f28aa03e8d08b5b2c2761cca23236b9c2a632e3ce0a9e9822d2d9495f"
BG_PARAM_RESOURCE_ID = 0x00050001
SPOT_PARAM_RESOURCE_ID = 0x00050004
BG_PARAM_STRIDE = 8
BG_PARAM_ROWS = 1212
SPOT_PARAM_STRIDE = 3
SPOT_PARAM_ROWS = 638
BASE_RESOURCE_TABLE_ADDRESS = 0x007DAE5C
BASE_RESOURCE_ROWS = 1076
BASE_RESOURCE_TABLE_SHA256 = "efb828a726b58af0abc2e262796706eebce55716c1071fa1bd84bad213d0b571"
DLC_RESOURCE_TABLE_ADDRESS = 0x007DCFFC
DLC_RESOURCE_ROWS = 197
DLC_RESOURCE_TABLE_SHA256 = "2dc66683e59165e82346f7381e20b8544419c65d2ffb0c44e0de2c7b6a137934"
IMAGE_RESOURCE_OVERRIDE_TABLE_ADDRESS = 0x007DD624
IMAGE_RESOURCE_OVERRIDE_ROWS = 315
IMAGE_RESOURCE_OVERRIDE_TABLE_SHA256 = "ddc6dcb2f4c939221e27abf04fc493bd1315dde6a9e05706b477bb3096401e97"
BASE_SELECTION_ROWS = 1015
DEFAULT_PORTABLE_CONTEXT_MASK = 0x11
DYNAMIC_IMAGE_RESOURCE_IDS = {0x14F80005}

ARM_REGIONS = (
    (0x003F8028, 0x3C, "2ae8426e3de0d846710c09bc70b00eaadcb39730da464ee44e3910cc0dbdef05", "setBackGround_handler"),
    (0x003EAB44, 0x610, "8ae02233f20ccdce136f6d3cff3a7e8e5617276ef518a03fda3c4e29ee0ca901", "background_owner"),
    (0x00362100, 0x188, "c28e89d93d47bf7077e1fbe506f093aed866ab654d2e8cd718c792a3c9475d2c", "BGParam_row_decoder"),
    (0x003624CC, 0x14C, "2d180a6097653f1f149836a8618b1a95e47d7b18099f5cbf6fe4180a3e2164f2", "selector_normalizer"),
    (0x00363660, 0x4EC, "2e38c1a3077b6095968bb0cadf98c3c4240a6c998febc523c2d478c81cbcdc52", "context_variant_resolver"),
    (0x0035EA84, 0xFC, "b4f1b561ac04587a9cab26c33d097c19017071a296fcc025ffb9ba558a0d5081", "image_resource_lookup"),
    (0x00364554, 0x9C, "af189b9b65b3bfb13fb96a84016ab4f2c18d24fee98b8eeed8b61316f1b82b5d", "package_resource_lookup"),
)


class FormatError(ValueError):
    pass


def sha256_bytes(value: bytes) -> str:
    return hashlib.sha256(value).hexdigest()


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


def verify_payload(path: Path, size: int, expected_hash: str, label: str) -> bytes:
    data = path.read_bytes()
    if len(data) != size or sha256_bytes(data) != expected_hash:
        raise FormatError(f"{label} identity/size differs from the verified payload")
    return data


def package_file_orders(log_path: Path) -> dict[int, list[str]]:
    header = re.compile(r"^\[Package (\d+) at offset 0x[0-9A-Fa-f]+\]$")
    extracting = re.compile(r'^Extracting (?:compressed )?file "(.+)"\.\.\.$')
    active: Optional[int] = None
    result: dict[int, list[str]] = {}
    for line in log_path.read_text(encoding="utf-8", errors="replace").splitlines():
        match = header.match(line)
        if match:
            active = int(match.group(1))
            result.setdefault(active, [])
            continue
        match = extracting.match(line)
        if active is not None and match:
            result[active].append(match.group(1))
    return result


def decode_resource_table(
    code: bytes,
    runtime_address: int,
    row_count: int,
    expected_hash: str,
) -> list[tuple[int, int]]:
    offset = runtime_address - CODE_IMAGE_BASE
    payload = code[offset:offset + row_count * 8]
    if sha256_bytes(payload) != expected_hash:
        raise FormatError(f"background resource table hash differs at 0x{runtime_address:08x}")
    return [struct.unpack_from("<II", payload, index * 8) for index in range(row_count)]


def decode_image_resource_overrides(code: bytes) -> list[tuple[int, int, int, int]]:
    """Decode native image_resource_lookup's (background, key) override table."""
    offset = IMAGE_RESOURCE_OVERRIDE_TABLE_ADDRESS - CODE_IMAGE_BASE
    payload = code[offset:offset + (IMAGE_RESOURCE_OVERRIDE_ROWS + 1) * 8]
    if sha256_bytes(payload) != IMAGE_RESOURCE_OVERRIDE_TABLE_SHA256:
        raise FormatError("background image-resource override table hash differs")
    rows = []
    for index in range(IMAGE_RESOURCE_OVERRIDE_ROWS + 1):
        background_id, variant_key, unknown, image_resource_id = struct.unpack_from(
            "<hBBI", payload, index * 8
        )
        if index == IMAGE_RESOURCE_OVERRIDE_ROWS:
            if background_id != -1:
                raise FormatError("background image-resource override table sentinel is missing")
            break
        if background_id < 0:
            raise FormatError("background image-resource override table ended early")
        rows.append((background_id, variant_key, unknown, image_resource_id))
    return rows


def background_id_for_selection_row(row_index: int) -> int:
    if row_index < BASE_SELECTION_ROWS:
        return 10001 + row_index
    return 20000 + row_index - BASE_SELECTION_ROWS


def selection_row_for_background_id(background_id: int) -> Optional[int]:
    if 10001 <= background_id < 10001 + BASE_SELECTION_ROWS:
        return background_id - 10001
    if 20000 <= background_id < 20000 + DLC_RESOURCE_ROWS:
        return BASE_SELECTION_ROWS + background_id - 20000
    return None


def resource_record(
    background_id: int,
    base_resources: list[tuple[int, int]],
    dlc_resources: list[tuple[int, int]],
) -> tuple[int, int]:
    if 10001 <= background_id < 10001 + len(base_resources):
        return base_resources[background_id - 10001]
    if 20000 <= background_id < 20000 + len(dlc_resources):
        return dlc_resources[background_id - 20000]
    raise FormatError(f"background ID {background_id} is outside both verified resource tables")


def resolve_resource(
    resource_id: int,
    orders: dict[int, list[str]],
    image_root: Path,
    project: Path,
) -> dict:
    encoded_package = resource_id >> 16
    order_index = resource_id & 0xFFFF
    if resource_id == 0:
        return {
            "resource_id": 0,
            "resource_id_hex": "0x00000000",
            "status": "no_static_image",
        }
    if resource_id in DYNAMIC_IMAGE_RESOURCE_IDS:
        return {
            "resource_id": resource_id,
            "resource_id_hex": f"0x{resource_id:08x}",
            "status": "dynamic_resource_reference",
            "note": (
                "verified resource-table value used by the special background renderer; "
                "it is not an encoded Package_N extraction-order ID"
            ),
        }
    if encoded_package == 0 or order_index == 0:
        raise FormatError(f"unexpected background image resource ID 0x{resource_id:08x}")
    physical_package = encoded_package - 1
    names = orders.get(physical_package)
    if not names or order_index > len(names):
        raise FormatError(
            f"resource 0x{resource_id:08x} is outside Package {physical_package} extraction order"
        )
    asset = names[order_index - 1]
    source = image_root / f"Package_{physical_package:05d}" / asset
    if not source.is_file():
        raise FormatError(f"extracted background asset is missing: {source}")
    if source.suffix.lower() not in (".jpg", ".jpeg"):
        raise FormatError(f"background resource is not a JPEG: {source}")
    return {
        "resource_id": resource_id,
        "resource_id_hex": f"0x{resource_id:08x}",
        "encoded_package": encoded_package,
        "physical_package": physical_package,
        "package_order_index_one_based": order_index,
        "asset": asset,
        "source": path_for_document(source, project),
        "source_sha256": sha256_bytes(source.read_bytes()),
        "source_bytes": source.stat().st_size,
        "status": "static_jpeg",
    }


def choose_variant(rows: list[dict], logical_selector: int, context_mask: int) -> Optional[dict]:
    """Faithful normal-table priority from ARM 0x003639a8..0x00363aa8."""
    variant_mask = context_mask & 0x0F
    time_slot_mask = context_mask & 0x70
    time_fallback = None
    variant_fallback = None
    last_matching = None
    for row in rows:
        if row["logical_selector"] != logical_selector:
            continue
        last_matching = row
        allowed = row["context_mask"]
        if context_mask & ~allowed == 0:
            return row
        if time_slot_mask & ~allowed == 0:
            time_fallback = row
        if variant_mask & ~allowed == 0:
            variant_fallback = row
    return variant_fallback or time_fallback or last_matching


def verified_special_script_selectors() -> dict[str, dict]:
    """Exact pre-BGParam branches from ARM 0x00363660..0x00363b48."""
    result: dict[str, dict] = {}

    def fixed(selector: int, background_id: int) -> None:
        result[str(selector)] = {
            "kind": "fixed_background",
            "background_id": background_id,
            "renderer": "dynamic_special",
        }

    for selector in range(467, 483):
        fixed(selector, selector + 10611)
    for selector in range(8000, 8006):
        fixed(selector, selector + 17000)
    fixed(9000, 30000)
    fixed(486, 11103)
    fixed(487, 11105)
    fixed(488, 11104)

    for selector, state_index, base_id in (
        (37, 0, 10110),
        (38, 0, 10113),
        (41, 1, 10125),
        (42, 1, 10128),
        (44, 2, 10137),
        (45, 2, 10140),
        (221, 0, 10119),
        (222, 1, 10131),
        (223, 2, 10143),
        (483, 0, 11094),
        (484, 1, 11097),
        (485, 2, 11100),
    ):
        result[str(selector)] = {
            "kind": "state_offset_background",
            "state_index": state_index,
            "base_background_id": base_id,
        }

    result["116"] = {
        "kind": "context_formula_116",
        "arm_range": "0x00363b18..0x00363b48",
    }
    result["142"] = {
        "kind": "conditional_context_background",
        "required_context_bit": 0x200,
        "background_id": 10724,
        "otherwise": "ordinary_bgparam",
    }
    for selector, background_ids in (
        (168, [10724, 10098, 10097]),
        (169, [10099, 10101, 10100]),
        (219, [10102, 10104, 10103]),
    ):
        result[str(selector)] = {
            "kind": "room_style_map",
            "state_field": "player_state+0x30",
            "background_ids_by_room_style": background_ids,
        }

    result["489"] = {
        "kind": "room_style_background",
        "state_field": "player_state+0x30",
        "base_background_id": 11016,
        "room_style_stride": 16,
        "room_style_values": [0, 1, 2],
        "variant_stride": 4,
        "variant_by_context_bit": {"1": 0, "2": 1, "4": 2, "8": 3},
        "time_slot_by_context_bit": {"16": 0, "32": 1, "64": 2, "512": 3},
    }
    result["490"] = {
        "kind": "context_formula_490",
        "base_background_id": 11064,
        "variant_by_context_bit": {"1": 0, "2": 1, "4": 2, "8": 3},
        "band_rule": "0x100 => 0; otherwise 0x10 => 1; otherwise => 2",
        "band_stride": 4,
    }
    return result


def build_document(
    code_path: Path,
    bg_param_path: Path,
    spot_param_path: Path,
    image_root: Path,
    log_path: Path,
) -> dict:
    project = Path.cwd()
    code, regions = verify_code(code_path)
    bg_data = verify_payload(
        bg_param_path, BG_PARAM_ROWS * BG_PARAM_STRIDE, BG_PARAM_SHA256, "BGParam.bgp"
    )
    spot_data = verify_payload(
        spot_param_path, SPOT_PARAM_ROWS * SPOT_PARAM_STRIDE, SPOT_PARAM_SHA256,
        "SpotParam.bgp",
    )
    base_resources = decode_resource_table(
        code, BASE_RESOURCE_TABLE_ADDRESS, BASE_RESOURCE_ROWS,
        BASE_RESOURCE_TABLE_SHA256,
    )
    dlc_resources = decode_resource_table(
        code, DLC_RESOURCE_TABLE_ADDRESS, DLC_RESOURCE_ROWS,
        DLC_RESOURCE_TABLE_SHA256,
    )
    override_resource_rows = decode_image_resource_overrides(code)
    orders = package_file_orders(log_path)

    resource_cache: dict[int, dict] = {}
    resources = []
    for background_id in list(range(10001, 10001 + BASE_RESOURCE_ROWS)) + list(
        range(20000, 20000 + DLC_RESOURCE_ROWS)
    ):
        package_resource_id, image_resource_id = resource_record(
            background_id, base_resources, dlc_resources
        )
        image = resource_cache.get(image_resource_id)
        if image is None:
            image = resolve_resource(image_resource_id, orders, image_root, project)
            resource_cache[image_resource_id] = image
        resources.append(
            {
                "background_id": background_id,
                "package_resource_id": package_resource_id,
                "package_resource_id_hex": f"0x{package_resource_id:08x}",
                "image": image,
            }
        )
    image_resource_overrides = []
    for background_id, variant_key, unknown, image_resource_id in override_resource_rows:
        image = resource_cache.get(image_resource_id)
        if image is None:
            image = resolve_resource(image_resource_id, orders, image_root, project)
            resource_cache[image_resource_id] = image
        image_resource_overrides.append(
            {
                "background_id": background_id,
                "variant_key": variant_key,
                "raw_unknown_byte": unknown,
                "image": image,
            }
        )

    resources_by_id = {row["background_id"]: row for row in resources}
    selection_rows = []
    for row_index in range(BG_PARAM_ROWS):
        logical_selector, context_mask, field_3, field_4, field_5, field_6, field_7 = (
            struct.unpack_from("<H6B", bg_data, row_index * BG_PARAM_STRIDE)
        )
        background_id = background_id_for_selection_row(row_index)
        selection_rows.append(
            {
                "selection_row": row_index,
                "background_id": background_id,
                "logical_selector": logical_selector,
                "context_mask": context_mask,
                "context_variant_mask": context_mask & 0x0F,
                "context_time_slot_mask": context_mask & 0x70,
                "raw_fields_after_mask": [field_3, field_4, field_5, field_6, field_7],
                "resource": resources_by_id[background_id],
            }
        )

    spot_rows = []
    for index in range(SPOT_PARAM_ROWS):
        selector, category = struct.unpack_from("<HB", spot_data, index * SPOT_PARAM_STRIDE)
        spot_rows.append({"spot_index": index, "selector": selector, "category": category})

    sample_checks = []
    for requested, context in ((55, 0x11), (55, 0x21), (14, 0x11)):
        logical = requested
        selected = choose_variant(selection_rows, logical, context)
        if selected is None:
            raise FormatError(f"sample background selector {requested} did not resolve")
        sample_checks.append(
            {
                "requested_selector": requested,
                "logical_selector": logical,
                "context_mask": context,
                "selection_row": selected["selection_row"],
                "background_id": selected["background_id"],
                "asset": selected["resource"]["image"].get("asset"),
            }
        )

    static_images = [value for value in resource_cache.values() if value["status"] == "static_jpeg"]
    selected_static_image_ids = {
        row["resource"]["image"]["resource_id"]
        for row in selection_rows
        if row["resource"]["image"]["status"] == "static_jpeg"
    }
    return {
        "schema": SCHEMA,
        "selection_row_count": len(selection_rows),
        "logical_selector_count": len({row["logical_selector"] for row in selection_rows}),
        "resource_row_count": len(resources),
        "unique_static_image_count": len(static_images),
        "unique_selection_static_image_count": len(selected_static_image_ids),
        "lookup_semantics": {
            "script_selector_normalization": (
                "after native special-selector handling, an ordinary script selector "
                "is already BGParam logical_selector for stored values below 467; "
                "stored BGParam values 467..637 are exposed to scripts as 5000..5170 "
                "by the original 0x003626e8 alias branch; generated IDs are final and "
                "must not be rebound through the current context"
            ),
            "special_script_selectors": verified_special_script_selectors(),
            "context_match": "first same-selector row where context_mask is a subset of row.context_mask",
            "fallback_priority": (
                "last variant-axis-compatible row, then last time-slot-axis-compatible "
                "row, then last row with the same logical selector"
            ),
            "context_variant_bits": [1, 2, 4, 8],
            "context_time_slot_bits": [16, 32, 64],
            "portable_default_context_mask": DEFAULT_PORTABLE_CONTEXT_MASK,
            "portable_default_status": (
                "deterministic daytime/variant-zero fallback for a runtime without recovered calendar context"
            ),
            "resource_id_rule": (
                "encoded package high16 is physical Package_N + 1; low16 is one-based extraction order"
            ),
            "image_resource_override_rule": (
                "native image_resource_lookup 0x0035ea84 first checks the verified "
                "(background_id, variant_key) table at 0x007dd624 when variant_key is non-zero; "
                "otherwise it falls back to the normal background resource table"
            ),
            "image_orientation": (
                "JPEG storage is 512x672; the original display path rotates it 90 degrees clockwise"
            ),
            "special_renderer_boundary": (
                "Generated IDs 11078..11105, 25000..25005, and 30000 bypass the normal "
                "JPEG table and require the native dynamic renderer; never substitute a BGParam row."
            ),
        },
        "selection_rows": selection_rows,
        "resource_rows": resources,
        "image_resource_overrides": image_resource_overrides,
        "spot_rows": spot_rows,
        "sources": {
            "code_bin": path_for_document(code_path, project),
            "code_sha256": EXPECTED_CODE_SHA256,
            "bg_param": path_for_document(bg_param_path, project),
            "bg_param_sha256": BG_PARAM_SHA256,
            "bg_param_resource_id_hex": f"0x{BG_PARAM_RESOURCE_ID:08x}",
            "spot_param": path_for_document(spot_param_path, project),
            "spot_param_sha256": SPOT_PARAM_SHA256,
            "spot_param_resource_id_hex": f"0x{SPOT_PARAM_RESOURCE_ID:08x}",
            "extraction_log": path_for_document(log_path, project),
            "base_resource_table": {
                "runtime_address_hex": f"0x{BASE_RESOURCE_TABLE_ADDRESS:08x}",
                "rows": BASE_RESOURCE_ROWS,
                "sha256": BASE_RESOURCE_TABLE_SHA256,
            },
            "dlc_resource_table": {
                "runtime_address_hex": f"0x{DLC_RESOURCE_TABLE_ADDRESS:08x}",
                "rows": DLC_RESOURCE_ROWS,
                "sha256": DLC_RESOURCE_TABLE_SHA256,
            },
            "image_resource_override_table": {
                "runtime_address_hex": f"0x{IMAGE_RESOURCE_OVERRIDE_TABLE_ADDRESS:08x}",
                "rows": IMAGE_RESOURCE_OVERRIDE_ROWS,
                "sha256": IMAGE_RESOURCE_OVERRIDE_TABLE_SHA256,
            },
            "verified_arm_regions": regions,
        },
        "validation": {
            "all_selection_rows_bound_to_resource_rows": True,
            "static_selection_rows": sum(
                row["resource"]["image"]["status"] == "static_jpeg"
                for row in selection_rows
            ),
            "selection_rows_without_static_image": [
                row["selection_row"]
                for row in selection_rows
                if row["resource"]["image"]["status"] != "static_jpeg"
            ],
            "sample_resolution": sample_checks,
        },
    }


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(
        json.dumps(value, ensure_ascii=False, separators=(",", ":")) + "\n",
        encoding="utf-8",
    )


def stage_assets(document: dict, output_dir: Path, manifest_path: Path) -> dict:
    unique: dict[int, dict] = {}
    for row in document["resource_rows"]:
        image = row["image"]
        if image["status"] == "static_jpeg":
            unique[image["resource_id"]] = image
    for row in document.get("image_resource_overrides", []):
        image = row["image"]
        if image["status"] == "static_jpeg":
            unique[image["resource_id"]] = image
    expected_paths = set()
    total_bytes = 0
    staged = []
    for resource_id, image in sorted(unique.items()):
        source = Path(image["source"])
        relative = Path(f"Package_{image['physical_package']:05d}") / image["asset"]
        destination = output_dir / relative
        expected_paths.add(destination.resolve())
        destination.parent.mkdir(parents=True, exist_ok=True)
        if (
            not destination.exists()
            or destination.stat().st_size != source.stat().st_size
            or sha256_bytes(destination.read_bytes()) != image["source_sha256"]
        ):
            shutil.copy2(source, destination)
        total_bytes += destination.stat().st_size
        staged.append(
            {
                "resource_id": resource_id,
                "resource_id_hex": f"0x{resource_id:08x}",
                "path": destination.as_posix(),
                "bytes": destination.stat().st_size,
                "sha256": image["source_sha256"],
            }
        )
    for existing in output_dir.glob("Package_*/*"):
        if existing.is_file() and existing.resolve() not in expected_paths:
            existing.unlink()
    manifest = {
        "schema": "loveplus-background-assets-v1",
        "asset_count": len(staged),
        "total_bytes": total_bytes,
        "orientation": "rotate_90_degrees_clockwise_at_runtime",
        "source_contract_schema": SCHEMA,
        "assets": staged,
    }
    write_json(manifest_path, manifest)
    return manifest


def build_all_asset_manifest(
    document: dict,
    image_root: Path,
    runtime_asset_root: Optional[Path] = None,
    extra_asset_root: Optional[Path] = None,
) -> dict:
    runtime_by_path: dict[str, dict] = {}
    for row in document["resource_rows"]:
        image = row["image"]
        if image["status"] != "static_jpeg":
            continue
        relative = (
            Path(f"Package_{image['physical_package']:05d}") / image["asset"]
        ).as_posix()
        runtime_by_path[relative] = image
    for row in document.get("image_resource_overrides", []):
        image = row["image"]
        if image["status"] != "static_jpeg":
            continue
        relative = (
            Path(f"Package_{image['physical_package']:05d}") / image["asset"]
        ).as_posix()
        runtime_by_path[relative] = image

    candidates = sorted(
        path
        for path in image_root.glob("Package_*/*")
        if path.is_file()
        and path.suffix.lower() == ".jpg"
        and path.name.lower().startswith(("bg_", "bs_"))
    )
    assets = []
    total_bytes = 0
    runtime_mapped_count = 0
    for source in candidates:
        relative = source.relative_to(image_root).as_posix()
        runtime = runtime_by_path.get(relative)
        runtime_mapped = runtime is not None
        staged_root = runtime_asset_root if runtime_mapped else extra_asset_root
        staged_source = staged_root / relative if staged_root is not None else None
        effective_source = (
            staged_source
            if staged_source is not None and staged_source.is_file()
            else source
        )
        content_root = "source_jpeg" if runtime_mapped else "extra_source_jpeg"
        package_id = "background-images" if runtime_mapped else "background-extra-images"
        size = effective_source.stat().st_size
        total_bytes += size
        runtime_mapped_count += runtime_mapped
        assets.append(
            {
                "id": relative,
                "filename": source.name,
                "source": effective_source.as_posix(),
                "content_package_id": package_id,
                "content_path": f"backgrounds/{content_root}/{relative}",
                "bytes": size,
                "sha256": sha256_bytes(effective_source.read_bytes()),
                "runtime_mapped": runtime_mapped,
                "resource_id": runtime["resource_id"] if runtime_mapped else 0,
                "resource_id_hex": (
                    f"0x{runtime['resource_id']:08x}" if runtime_mapped else None
                ),
            }
        )
    return {
        "schema": "loveplus-background-all-assets-v1",
        "asset_count": len(assets),
        "runtime_mapped_count": runtime_mapped_count,
        "extra_candidate_count": len(assets) - runtime_mapped_count,
        "total_bytes": total_bytes,
        "orientation": "rotate_90_degrees_clockwise_at_runtime",
        "selection_rule": "Image/Package_*/bg_*.jpg and bs_*.jpg",
        "assets": assets,
    }


def stage_all_assets(
    document: dict,
    image_root: Path,
    output_dir: Path,
    manifest_path: Path,
    runtime_asset_root: Optional[Path] = None,
) -> dict:
    manifest = build_all_asset_manifest(
        document,
        image_root,
        runtime_asset_root=runtime_asset_root,
        extra_asset_root=output_dir,
    )
    expected_paths = set()
    for asset in manifest["assets"]:
        if asset["runtime_mapped"]:
            continue
        source = Path(asset["source"])
        relative = Path(asset["id"])
        destination = output_dir / relative
        expected_paths.add(destination.resolve())
        destination.parent.mkdir(parents=True, exist_ok=True)
        if (
            not destination.exists()
            or destination.stat().st_size != asset["bytes"]
            or sha256_bytes(destination.read_bytes()) != asset["sha256"]
        ):
            shutil.copy2(source, destination)
    for existing in output_dir.glob("Package_*/*"):
        if existing.is_file() and existing.resolve() not in expected_paths:
            existing.unlink()
    write_json(manifest_path, manifest)
    return manifest


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "command", choices=("build", "validate", "stage-assets", "stage-all-assets")
    )
    parser.add_argument("--code", type=Path, default=Path("extracted/partition0/exefs/code.bin"))
    parser.add_argument(
        "--bg-param", type=Path,
        default=Path("extracted/partition0/romfs/Image/Package_00004/BGParam.bgp"),
    )
    parser.add_argument(
        "--spot-param", type=Path,
        default=Path("extracted/partition0/romfs/Image/Package_00004/SpotParam.bgp"),
    )
    parser.add_argument(
        "--image-root", type=Path,
        default=Path("extracted/partition0/romfs/Image"),
    )
    parser.add_argument(
        "--log", type=Path, default=Path("resource/metadata/extraction/nlpunpacker.log")
    )
    parser.add_argument(
        "--output", type=Path,
        default=Path("resource/scripts/native_commands/background_contract_v1.json"),
    )
    parser.add_argument(
        "--asset-output", type=Path,
        default=Path("resource/backgrounds/source_jpeg"),
    )
    parser.add_argument(
        "--manifest", type=Path,
        default=Path("resource/backgrounds/background_assets_v1.json"),
    )
    parser.add_argument(
        "--all-asset-output", type=Path,
        default=Path("resource/backgrounds/extra_source_jpeg"),
    )
    parser.add_argument(
        "--all-manifest", type=Path,
        default=Path("resource/backgrounds/background_all_assets_v1.json"),
    )
    parser.add_argument(
        "--runtime-asset-root", type=Path,
        default=Path("resource/backgrounds/source_jpeg"),
    )
    args = parser.parse_args(argv)
    document = build_document(
        args.code, args.bg_param, args.spot_param, args.image_root, args.log
    )
    if args.command == "build":
        write_json(args.output, document)
        print(
            f"wrote {args.output}: {document['selection_row_count']} selections, "
            f"{document['resource_row_count']} resources, "
            f"{document['unique_static_image_count']} unique JPEGs"
        )
        return 0
    if args.command == "validate":
        if json.loads(args.output.read_text(encoding="utf-8")) != document:
            raise FormatError(f"{args.output} does not match reproducible background data")
        print(f"validated {args.output}: background contract is reproducible")
        return 0
    if args.command == "stage-assets":
        manifest = stage_assets(document, args.asset_output, args.manifest)
        print(
            f"staged {manifest['asset_count']} background JPEGs "
            f"({manifest['total_bytes']} bytes) under {args.asset_output}"
        )
        return 0
    manifest = stage_all_assets(
        document,
        args.image_root,
        args.all_asset_output,
        args.all_manifest,
        runtime_asset_root=args.runtime_asset_root,
    )
    print(
        f"staged {manifest['extra_candidate_count']} extra JPEGs and indexed "
        f"{manifest['asset_count']} total backgrounds under {args.all_asset_output}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
