#!/usr/bin/env python3
"""Build a compact, deterministic Unity fashion selector payload."""

from __future__ import annotations

import argparse
import json
import re
from collections import defaultdict
from pathlib import Path
from typing import Optional, Sequence

try:
    from .LovePlusFashionVisualClosure import build_visual_closure
except ImportError:
    from LovePlusFashionVisualClosure import build_visual_closure


SCHEMA = "loveplus-unity-fashion-v1"
ROOT = Path(__file__).resolve().parents[1]
MODEL_COMPONENT_CATALOG = (
    ROOT / "resource/models/catalog/model_component_catalog.json"
)
DEFAULT_SCENARIO_DIRECTORY = Path(
    "resource/streaming/LovePlusDemo/Scenario"
)
DEFAULT_READABLE_SCRIPT_DIRECTORY = Path("resource/scripts/readable")
FASHION_ADD_ITEM_PATTERN = re.compile(
    r"fashionAddItem\(fashion_item_selector: "
    r"(0x[0-9a-fA-F]+|\d+), girl_selector: (\d+)\)"
)

ITEM_ACCESSORY_FAMILIES = {
    "hand_accessory": "hand",
    "head_accessory": "head",
    "neck_accessory": "neck",
    "object_prop": "object",
}
STORY_GIRLS = (
    (0, 0, "manaka", "m"),
    (1, 2, "rinko", "r"),
    (2, 1, "nene", "n"),
)

def portable_item_visual(
    character: str,
    component_role: str,
    model_base: str,
    item_index: int,
    attachment_node: int,
    bone_slots: dict[int, int],
) -> tuple[str, int, str, tuple[float, float, float], str]:
    """Resolve native logical attachment node through the host BONE ID table."""
    host_bone = bone_slots[attachment_node] if attachment_node else -1
    source_role = "" if attachment_node else component_role
    resource_path = f"LovePlusDemo/Characters/{character}_item_{model_base}"
    pose_path = (f"LovePlusDemo/Animations/m_hand{item_index:03d}"
                 if component_role == "hand_accessory" else "")
    return resource_path, host_bone, pose_path, (0.0, 0.0, 0.0), source_role


def build_item_visual_variants(contract: dict) -> list[dict]:
    """Resolve item visuals from code.bin's dense resource table."""
    try:
        from .LovePlusMotParser import BoneFile
    except ImportError:
        from LovePlusMotParser import BoneFile
    bone_slots = {}
    for appearance in contract["initial_appearances"]:
        body = next(row for row in appearance["base_components"] if row["role"] == "body")
        skeleton = BoneFile.read(ROOT / body["model_component"])
        bone_slots[appearance["character"]] = {bone.bone_id: bone.slot for bone in skeleton.bones}
    catalog = json.loads(MODEL_COMPONENT_CATALOG.read_text(encoding="utf-8"))
    catalog_by_package_and_name: dict[tuple[int, str], list[dict]] = defaultdict(list)
    for model in catalog["models"]:
        if model.get("status") == "valid":
            catalog_by_package_and_name[(
                int(model["package"].removeprefix("Package_")),
                model["name"],
            )].append(model)

    resources = {
        (int(row["selector"]), int(row["story_girl_axis"])): row
        for row in contract["item_resources"]
    }

    variants = []
    for item in contract["items"]["rows"]:
        selector = int(item["selector"])
        axis_hint = int(item["field_06_signed"])
        fsp_item_index = int(item["fields_07_to_10"][0])
        item_index = fsp_item_index
        family_code = int(item["fields_07_to_10"][1])
        for story_girl_axis, character_axis, character, _prefix in STORY_GIRLS:
            resource = resources[(selector, story_girl_axis)]
            row = {
                "selector": selector,
                "story_girl_axis": story_girl_axis,
                "character_axis": character_axis,
                "character": character,
                "record_character_axis_hint": axis_hint,
                "record_axis_matches_story_girl": (
                    axis_hint < 0 or axis_hint == story_girl_axis
                ),
                "item_index": item_index,
                "accessory_family_code": family_code,
                "accessory_family": "",
                "replacement_role": "",
                "status": "non_model_family",
                "physical_package": -1,
                "model_base": "",
                "model_component": "",
                "logical_mesh_ids": [],
                "resolution_confidence": resource["main_model_resolution"],
                "portable_visual_status": "not_staged",
                "unity_resource_path": "",
                "portable_host_bone_slot": -1,
                "portable_pose_resource_path": "",
                "portable_local_position": [],
                "portable_source_role": "",
                "portable_source_model_component": "",
                "present_box_aux_physical_package": int(
                    resource["aux_physical_package"]
                    if resource["aux_physical_package"] != ""
                    else -1
                ),
            }
            model_name = Path(resource["main_resolved_model"]).stem
            physical_package = resource["main_physical_package"]
            if model_name and physical_package != "":
                candidates = catalog_by_package_and_name.get(
                    (int(physical_package), model_name), []
                )
                candidate_role = (
                    candidates[0].get("component_role", "")
                    if len(candidates) == 1 else ""
                )
                accessory_family = ITEM_ACCESSORY_FAMILIES.get(
                    candidate_role, "model"
                )
                row["model_base"] = model_name
                if len(candidates) == 1:
                    candidate = candidates[0]
                    row.update({
                        "accessory_family": accessory_family,
                        "replacement_role": candidate_role,
                        "status": "resolved",
                        "physical_package": int(
                            candidate["package"].removeprefix("Package_")
                        ),
                        "model_component": candidate["relative_path"],
                        "logical_mesh_ids": list(
                            candidate.get("logical_mesh_ids", [])
                        ),
                        "resolution_confidence": (
                            "exact_code_bin_item_resource_and_catalog_match"
                        ),
                    })
                    portable = portable_item_visual(
                        character,
                        candidate_role,
                        model_name,
                        item_index,
                        resource["attachment_node"],
                        bone_slots[character],
                    )
                    row.update({
                        "portable_visual_status": "ready",
                        "unity_resource_path": portable[0],
                        "portable_host_bone_slot": portable[1],
                        "portable_pose_resource_path": portable[2],
                        "portable_local_position": list(portable[3]),
                        "portable_source_role": portable[4],
                        "portable_source_model_component": (
                            candidate["relative_path"] if portable[4] else ""
                        ),
                    })
                elif len(candidates) == 0:
                    row.update({
                        "status": "missing_model",
                        "resolution_confidence": "exact_name_not_in_catalog",
                    })
                else:
                    row.update({
                        "status": "ambiguous_model",
                        "resolution_confidence": (
                            "duplicate_exact_catalog_name_match"
                        ),
                    })
            variants.append(row)
    variants.sort(key=lambda row: (row["selector"], row["story_girl_axis"]))
    expected_count = len(contract["items"]["rows"]) * len(STORY_GIRLS)
    if len(variants) != expected_count:
        raise ValueError(
            f"expected {expected_count} item visual rows, found {len(variants)}"
        )
    return variants


def build_hair_visual_variants(contract: dict) -> list[dict]:
    """Expose the nine recovered field_02=6 hair rows as portable slots."""
    catalog = json.loads(MODEL_COMPONENT_CATALOG.read_text(encoding="utf-8"))
    catalog_by_model = {
        (row.get("character"), row["name"]): row
        for row in catalog["models"]
        if row.get("component_role") in {"hair", "face"}
    }
    resources = {
        int(row["selector"]): row
        for row in contract["selector_resources"]
    }
    fixed_by_character_axis = {
        int(row["character_axis"]): row
        for row in contract["visible_hair_assembly"]["rows"]
    }
    variants = []
    for character in contract["characters"]:
        character_axis = int(character["character_axis"])
        character_name = character["character"]
        for row in character["hair"]["rows"]:
            if int(row["field_02"]) != 6:
                continue
            selector = int(row["selector"])
            resource = resources[selector]
            model_bases = list(resource["model_bases"])
            if len(model_bases) != 1:
                raise ValueError(
                    f"hair selector {selector} must resolve to one model"
                )
            primary_catalog = catalog_by_model[(character_name, model_bases[0])]
            fixed = fixed_by_character_axis[character_axis]
            fixed_model_base = fixed["model_bases"][0]
            fixed_catalog = catalog_by_model[(character_name, fixed_model_base)]
            primary_logical_mesh_ids = list(
                primary_catalog["logical_mesh_ids"]
            )
            fixed_logical_mesh_ids = list(fixed_catalog["logical_mesh_ids"])
            shared_logical_mesh_ids = sorted(
                set(primary_logical_mesh_ids) & set(fixed_logical_mesh_ids)
            )
            fixed_unique_logical_mesh_ids = [
                value
                for value in fixed_logical_mesh_ids
                if value not in shared_logical_mesh_ids
            ]
            if not fixed_unique_logical_mesh_ids:
                raise ValueError(
                    f"hair selector {selector} has an unexpected slot0/slot3 "
                    "logical mesh relationship"
                )
            variants.append({
                "character_axis": character_axis,
                "selector": selector,
                "field_02": int(row["field_02"]),
                "field_04": int(row["field_04"]),
                "physical_package": int(resource["physical_package"]),
                "model_base": model_bases[0],
                "primary_logical_mesh_ids": primary_logical_mesh_ids,
                "fixed_physical_package": int(fixed["physical_package"]),
                "fixed_model_base": fixed_model_base,
                "fixed_logical_mesh_ids": fixed_logical_mesh_ids,
                "shared_logical_mesh_ids": shared_logical_mesh_ids,
                "fixed_unique_logical_mesh_ids": fixed_unique_logical_mesh_ids,
                "portable_merge_policy": "primary_all_plus_fixed_unique",
                "unity_resource_path": (
                    "LovePlusDemo/Characters/"
                    f"{character_name}_hair_selector_{selector:03d}"
                ),
                "replacement_role": "hair",
            })
    variants.sort(key=lambda row: (row["character_axis"], row["selector"]))
    if len(variants) != 9:
        raise ValueError(
            f"expected nine field_02=6 hair variants, found {len(variants)}"
        )
    return variants


def compact_record(row: dict, family: str, section: int = -1) -> dict:
    result = {
        "selector": int(row["selector"]),
        "alternate_selector": int(row.get("alternate_selector", -1)),
        "variant": int(row.get("variant", 0)),
        "family": family,
        "section": section,
        "type": int(row.get("type", -1)),
        "linked_leg_selector": int(row.get("linked_leg_selector_at_12", -1)),
        "raw_hex": row["raw_hex"],
    }
    if family == "hair":
        result.update({
            "field_02": int(row["field_02"]),
            "field_03": int(row["field_03"]),
            "field_04": int(row["field_04"]),
        })
    return result


def collect_observed_item_selectors(readable_script_directory: Path) -> list[dict]:
    observations: dict[int, dict[str, object]] = defaultdict(
        lambda: {"observed_call_count": 0, "story_girl_axes": set()}
    )
    if not readable_script_directory.is_dir():
        return []
    for path in sorted(readable_script_directory.rglob("*.galgame.txt")):
        text = path.read_text(encoding="utf-8")
        for raw_selector, raw_girl in FASHION_ADD_ITEM_PATTERN.findall(text):
            selector = int(raw_selector, 0)
            observations[selector]["observed_call_count"] += 1
            observations[selector]["story_girl_axes"].add(int(raw_girl))
    return [
        {
            "selector": selector,
            "observed_call_count": int(row["observed_call_count"]),
            "story_girl_axes": sorted(row["story_girl_axes"]),
        }
        for selector, row in sorted(observations.items())
    ]


def compact_item_record(row: dict, observation: Optional[dict] = None) -> dict:
    observation = observation or {}
    return {
        "selector": int(row["selector"]),
        "field_02_s16": int(row["field_02_s16"]),
        "field_04_s16": int(row["field_04_s16"]),
        "field_06_signed": int(row["field_06_signed"]),
        "fields_07_to_10": [int(value) for value in row["fields_07_to_10"]],
        "field_11_signed": int(row["field_11_signed"]),
        "field_12": int(row["field_12"]),
        "raw_hex": row["raw_hex"],
        "observed_call_count": int(observation.get("observed_call_count", 0)),
        "story_girl_axes": list(observation.get("story_girl_axes", [])),
    }


def portable_resource_fields(row: dict) -> dict:
    """Keep native descriptors separate from renderer assembly dependencies.

    The package namespace is the base Image archive selected by code.bin.
    Same-numbered patch packages are not implicit texture overlays. Names
    are matched against imported material textures at runtime, never by
    material array index; mip previews are not replacement source images.
    """
    package_number = int(row.get("physical_package", -1))
    package_name = f"Package_{package_number:05d}"
    package = ROOT / "extracted/partition0/romfs/Image" / package_name
    textures = []
    dependency = row.get("portable_dependency_status")
    is_texture_operation = (
        row.get("descriptor_type") in {"TEXI", "PACKAGE"}
        or dependency == "texture_change_with_resolved_model_dependency"
    )
    if package_number >= 0 and is_texture_operation:
        for image in sorted(package.glob("*.png")):
            if ".mip" in image.name:
                continue
            textures.append({
                "name": image.stem.removeprefix("Textures__"),
                "path": f"{package_name}/{image.name}",
            })
    return {
        "portable_model_components": list(
            row.get("portable_dependency_model_components", [])),
        "texture_overrides": textures,
    }


def build_document(
    source: Path,
    scenario_directory: Path = DEFAULT_SCENARIO_DIRECTORY,
    readable_script_directory: Path = DEFAULT_READABLE_SCRIPT_DIRECTORY,
) -> dict:
    contract = json.loads(source.read_text(encoding="utf-8"))
    closure = build_visual_closure(source, scenario_directory)
    observed_items = collect_observed_item_selectors(readable_script_directory)
    observations_by_selector = {
        int(row["selector"]): row
        for row in observed_items
    }
    resources = []
    for row in contract["selector_resources"]:
        resources.append({
            "selector": int(row["selector"]),
            "resource_id": int(row["resource_id"]),
            "physical_package": int(row.get("physical_package", -1)),
            "status": row["status"],
            "descriptor_type": row["descriptor_type"],
            "descriptor_name": row["descriptor_name"],
            "model_resolution": row["model_resolution"],
            "geometry_action": row["geometry_action"],
            "model_bases": row["model_bases"],
            "model_components": row["model_components"],
            "body_lower_slot_count": row["body_lower_slot_count"],
            "lower_model_components": row["lower_model_components"],
            **portable_resource_fields(row),
        })

    variant_aux_resources = []
    for row in contract["variant_aux_resources"]:
        variant_aux_resources.append({
            "selector": int(row["selector"]),
            "variant": int(row["variant"]),
            "resource_id": int(row["resource_id"]),
            "physical_package": int(row.get("physical_package", -1)),
            "status": row["status"],
            "descriptor_type": row["descriptor_type"],
            "descriptor_name": row["descriptor_name"],
            "model_resolution": row["model_resolution"],
            "geometry_action": row["geometry_action"],
            "model_bases": row["model_bases"],
            "model_components": row["model_components"],
            **portable_resource_fields(row),
        })

    characters = []
    for character in contract["characters"]:
        records = []
        for section in character["cloth"]["sections"]:
            records.extend(
                compact_record(row, "cloth", int(section["section"]))
                for row in section["rows"]
            )
        records.extend(compact_record(row, "hair") for row in character["hair"]["rows"])
        records.extend(compact_record(row, "leg") for row in character["leg"]["rows"])
        characters.append({
            "character": character["character"],
            "character_axis": int(character["character_axis"]),
            "records": records,
        })

    return {
        "schema": SCHEMA,
        "selector_count": len(resources),
        "character_count": len(characters),
        "resources": resources,
        "variant_aux_resources": variant_aux_resources,
        "characters": characters,
        "fashion_snapshot": contract["fashion_snapshot"],
        "initial_appearances": contract["initial_appearances"],
        "native_default_lower_components": contract["native_default_lower_components"],
        "fashion_hair_defaults": contract["fashion_hair_defaults"],
        "role_default_descriptor": contract["role_default_descriptor"],
        "visible_hair_assembly": contract["visible_hair_assembly"],
        "demo_variants": closure["demo_variants"],
        "hair_visual_variants": build_hair_visual_variants(contract),
        "item_visual_variants": build_item_visual_variants(contract),
        "item_selectors": [
            compact_item_record(
                row,
                observations_by_selector.get(int(row["selector"])),
            )
            for row in contract["items"]["rows"]
        ],
        # Retain the small observed-only index for older Unity payload readers.
        "observed_item_selectors": observed_items,
    }


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "validate"))
    parser.add_argument(
        "--source",
        type=Path,
        default=Path("resource/scripts/native_commands/fashion_contract_v1.json"),
    )
    parser.add_argument(
        "--output",
        type=Path,
        default=Path("resource/models/runtime/unity_fashion_v1.json"),
    )
    parser.add_argument(
        "--scenario-directory",
        type=Path,
        default=DEFAULT_SCENARIO_DIRECTORY,
    )
    parser.add_argument(
        "--readable-script-directory",
        type=Path,
        default=DEFAULT_READABLE_SCRIPT_DIRECTORY,
    )
    args = parser.parse_args(argv)
    document = build_document(
        args.source,
        args.scenario_directory,
        args.readable_script_directory,
    )
    if args.command == "build":
        write_json(args.output, document)
        print(
            f"wrote {args.output}: selectors={document['selector_count']}, "
            f"records={sum(len(value['records']) for value in document['characters'])}"
        )
        return 0
    if json.loads(args.output.read_text(encoding="utf-8")) != document:
        raise ValueError(f"{args.output} is stale")
    print(f"validated {args.output}: Unity fashion payload is reproducible")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
