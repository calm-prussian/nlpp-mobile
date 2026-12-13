#!/usr/bin/env python3
"""Classify every LovePlus+ model resource and record assembly metadata."""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import struct
import xml.etree.ElementTree as ElementTree
from collections import Counter
from pathlib import Path
from typing import Optional, Sequence

try:
    from tools.LovePlusGltfExporter import read_dae
    from tools.LovePlusMotParser import BoneFile, FormatError
except ImportError:
    from LovePlusGltfExporter import read_dae
    from LovePlusMotParser import BoneFile, FormatError


CHARACTERS = {"m": "manaka", "n": "nene", "r": "rinko"}


def write_json(path: Path, value: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8", newline="\n") as output:
        json.dump(value, output, ensure_ascii=False, indent=2)
        output.write("\n")


def classify_name(name: str) -> dict:
    lower = name.lower()
    if lower == "model__manaka":
        return classification("character", "full_character", "manaka", "exact")
    if lower == "model__m_face":
        return classification("character", "face", "manaka", "exact")
    if re.fullmatch(r"n_all.*", lower):
        return classification("character", "full_character", "nene", "exact")
    if lower == "lp2_structure":
        return classification("reference", "assembly_reference", "manaka", "exact")

    character_match = re.match(r"^([mnr])_", lower)
    if character_match:
        character = CHARACTERS[character_match.group(1)]
        prefix = character_match.group(1)
        exact_roles = {
            "{}_face".format(prefix): "face",
            "{}_hand".format(prefix): "base_hands",
        }
        if lower in exact_roles:
            return classification("character", exact_roles[lower], character, "exact")
        assembled = re.fullmatch(
            r"[mnr]_(body|bottom|hair|head)_\d+", lower
        )
        if assembled:
            role = {
                "body": "assembled_body",
                "bottom": "assembled_lower_body",
                "hair": "assembled_hair",
                "head": "assembled_head",
            }[assembled.group(1)]
            return classification("character", role, character, "exact")
        if re.fullmatch(r"[mnr]_00_\d+", lower):
            return classification("character", "hair", character, "high")
        numbered = re.match(r"^[mnr]_(0[1-4])_", lower)
        if numbered:
            role = {
                "01": "clothing_body",
                "02": "clothing_upper",
                "03": "clothing_waist",
                "04": "clothing_lower",
            }[numbered.group(1)]
            return classification("character", role, character, "high")
        accessory = re.match(r"^[mnr]_i_(hand|head|neck)_", lower)
        if accessory:
            return classification(
                "character_accessory",
                "{}_accessory".format(accessory.group(1)),
                character,
                "exact",
            )
        if "effect" in lower:
            return classification("effect", "character_effect", character, "high")
        return classification("character", "other_character_component", character, "low")

    if lower.startswith("i_food_"):
        return classification("prop", "food_prop", None, "exact")
    if lower.startswith("i_obj_"):
        return classification("prop", "object_prop", None, "exact")
    if lower.startswith("table_"):
        return classification("prop", "table_prop", None, "exact")
    if lower.startswith("sd_eff_"):
        return classification("effect", "sd_effect", None, "exact")
    if lower.startswith("sd_"):
        return classification("sd_character", "sd_character", None, "exact")
    if lower.startswith(("map_", "bg_", "bgks_", "bgmr_", "bgnr_", "bgrr_")):
        return classification("environment", "environment", None, "high")
    if lower.startswith("marker_"):
        return classification("environment", "map_marker", None, "exact")
    if lower.startswith("spot_"):
        return classification("environment", "map_spot", None, "exact")
    if lower.startswith(("so_", "uc")):
        return classification("environment", "map_object", None, "medium")
    if lower.startswith("debug"):
        return classification("debug", "debug_mesh", None, "exact")
    if lower == "shadow" or lower.startswith("shadow_"):
        return classification("effect", "shadow", None, "exact")
    return classification("other", "other_model", None, "low")


def classification(
    domain: str, role: str, character: Optional[str], confidence: str
) -> dict:
    return {
        "domain": domain,
        "component_role": role,
        "character": character,
        "classification_confidence": confidence,
    }


def skeleton_signatures(skeleton: BoneFile) -> tuple[str, str]:
    exact = hashlib.sha256()
    topology = hashlib.sha256()
    for bone in skeleton.bones:
        exact.update(struct.pack("<Ii9f", bone.bone_id, bone.parent_slot, *bone.translation, *bone.rotation_euler, *bone.scale))
        topology.update(struct.pack("<i", bone.parent_slot))
    return exact.hexdigest()[:16], topology.hexdigest()[:16]


def geometry_summary(dae) -> dict:
    positions = [position for primitive in dae.primitives for position in primitive.positions]
    if positions:
        bounds_min = [min(position[axis] for position in positions) for axis in range(3)]
        bounds_max = [max(position[axis] for position in positions) for axis in range(3)]
    else:
        bounds_min = bounds_max = [0.0, 0.0, 0.0]
    referenced_textures = sorted(
        {
            str(dae.images[material.image_id])
            for material in dae.materials.values()
            if material.image_id in dae.images
        }
    )
    return {
        "primitives": len(dae.primitives),
        "vertices": sum(len(primitive.positions) for primitive in dae.primitives),
        "triangles": sum(len(primitive.indices) // 3 for primitive in dae.primitives),
        "materials": len(dae.materials),
        "referenced_textures": referenced_textures,
        "bounds_min": bounds_min,
        "bounds_max": bounds_max,
    }


def read_mdl_integer_array(path: Path, parameter_name: str) -> list[int]:
    """Read an original SERI IntegerArray without depending on xsi prefixes."""

    if not path.is_file():
        return []
    root = ElementTree.parse(path).getroot()
    for parameter in root.iter("Parameter"):
        if parameter.attrib.get("Name") != parameter_name:
            continue
        values = parameter.find("Values")
        if values is None:
            return []
        return [int(value.text) for value in values.findall("Value")]
    return []


def scan_model(bone_path: Path, root: Path) -> dict:
    name = bone_path.stem
    result = {
        "name": name,
        "package": bone_path.parent.name,
        "relative_path": bone_path.relative_to(root).as_posix(),
        **classify_name(name),
    }
    if bone_path.stat().st_size == 0:
        result.update({"status": "empty_placeholder", "bone_count": 0})
        return result
    skeleton = BoneFile.read(bone_path)
    signature, topology = skeleton_signatures(skeleton)
    dae_path = bone_path.with_suffix(".dae")
    mdl_path = bone_path.with_suffix(".mdl.xml")
    result.update(
        {
            "status": "valid" if dae_path.is_file() else "bone_only",
            "bone_count": len(skeleton.bones),
            "skeleton_signature": signature,
            "topology_signature": topology,
            "dae_relative_path": (
                dae_path.relative_to(root).as_posix() if dae_path.is_file() else None
            ),
            "mdl_relative_path": (
                mdl_path.relative_to(root).as_posix() if mdl_path.is_file() else None
            ),
        }
    )
    if dae_path.is_file():
        try:
            dae = read_dae(dae_path, skeleton, True)
            result["geometry"] = geometry_summary(dae)
            result["geometry"]["parse_status"] = (
                "skinned" if dae.controllers else "static"
            )
            logical_mesh_ids = read_mdl_integer_array(mdl_path, "meshname")
            result["logical_mesh_ids"] = logical_mesh_ids
            result["logical_mesh_ids_match_primitives"] = (
                bool(logical_mesh_ids) and
                len(logical_mesh_ids) == result["geometry"]["primitives"]
            )
        except FormatError as exception:
            result["geometry"] = {
                "primitives": 0,
                "vertices": 0,
                "triangles": 0,
                "materials": 0,
                "referenced_textures": [],
                "bounds_min": [0.0, 0.0, 0.0],
                "bounds_max": [0.0, 0.0, 0.0],
                "parse_status": (
                    "skeleton_only"
                    if "no renderable geometry" in str(exception)
                    else "unsupported_dae"
                ),
                "parse_error": str(exception),
            }
    return result


def command_scan(args: argparse.Namespace) -> int:
    root = args.root.resolve()
    bone_paths = sorted(
        root.glob("*.bone")
        if root.name.startswith("Package_")
        else root.glob("Package_*/*.bone")
    )
    models = [scan_model(path, root) for path in bone_paths]
    catalog = {
        "schema": "loveplus-model-component-catalog-v1",
        "root": str(root),
        "models": models,
    }
    valid = [model for model in models if model["status"] == "valid"]
    summary = {
        "schema": "loveplus-model-component-summary-v1",
        "root": str(root),
        "models": len(models),
        "valid_models": len(valid),
        "empty_placeholders": sum(model["status"] == "empty_placeholder" for model in models),
        "bone_only": sum(model["status"] == "bone_only" for model in models),
        "domains": dict(sorted(Counter(model["domain"] for model in valid).items())),
        "component_roles": dict(
            sorted(Counter(model["component_role"] for model in valid).items())
        ),
        "characters": dict(
            sorted(Counter(model["character"] or "non_character" for model in valid).items())
        ),
        "classification_confidence": dict(
            sorted(Counter(model["classification_confidence"] for model in valid).items())
        ),
        "geometry_parse_status": dict(
            sorted(Counter(model["geometry"]["parse_status"] for model in valid).items())
        ),
        "geometry": {
            "primitives": sum(model["geometry"]["primitives"] for model in valid),
            "vertices": sum(model["geometry"]["vertices"] for model in valid),
            "triangles": sum(model["geometry"]["triangles"] for model in valid),
        },
    }
    write_json(args.output, catalog)
    if args.summary:
        write_json(args.summary, summary)
    print(
        "OK\t{}\tmodels={}\tvalid={}\tempty={}\troles={}".format(
            args.output,
            len(models),
            len(valid),
            summary["empty_placeholders"],
            len(summary["component_roles"]),
        )
    )
    return 0


def build_argument_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    scan = subparsers.add_parser("scan", help="classify BONE/DAE model resources")
    scan.add_argument("root", type=Path)
    scan.add_argument("--output", type=Path, required=True)
    scan.add_argument("--summary", type=Path)
    scan.set_defaults(func=command_scan)
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_argument_parser()
    args = parser.parse_args(argv)
    try:
        return args.func(args)
    except (OSError, FormatError, ValueError, struct.error) as exception:
        parser.error(str(exception))
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
