#!/usr/bin/env python3
"""Index and classify extracted LovePlus+ skeletal animation resources."""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import struct
from collections import Counter, defaultdict
from pathlib import Path
from typing import Optional, Sequence, Tuple

try:
    from tools.LovePlusMotParser import BoneFile, FormatError, MotFile
    from tools.LovePlusManmParser import ManmFile
except ImportError:
    from LovePlusMotParser import BoneFile, FormatError, MotFile
    from LovePlusManmParser import ManmFile


CHARACTERS = {"m": "manaka", "n": "nene", "r": "rinko"}
FACIAL_NAME = re.compile(r"^(?P<character>[mnr])__(?P<layer>eye|brow|mouth)__")


def animation_classification(name: str) -> Tuple[str, str]:
    lower_name = name.lower()
    facial = FACIAL_NAME.match(lower_name)
    if facial:
        return "facial_{}".format(facial.group("layer")), CHARACTERS[facial.group("character")]
    if re.match(r"^m_hand\d+$", lower_name):
        return "hand_pose", "shared"
    if re.match(r"^m_lower\d+$", lower_name):
        return "lower_body", "shared"
    if re.match(r"^m_upper\d+$", lower_name):
        return "upper_body", "shared"
    if lower_name.endswith("_skirt"):
        return "skirt", "shared"
    if lower_name.startswith(("sd_act_", "sd_loop_")):
        return "sd_character", "non_character"
    if lower_name.startswith(("sd_eff_", "sd_ef_")):
        return "effect", "non_character"
    if "effect" in lower_name:
        return "effect", "non_character"
    if lower_name.startswith(("i_", "marker_")):
        return "prop", "non_character"
    if lower_name == "motion__manaka":
        return "model_embedded", "manaka"
    if lower_name == "n_alla004wight":
        return "model_embedded", "nene"
    if lower_name.startswith("m_"):
        return "body", "shared"
    return "unclassified", "unknown"


def model_character(name: str) -> str:
    lower_name = name.lower()
    if lower_name.startswith(("model__m", "m_")) or lower_name == "m_face":
        return "manaka"
    if lower_name.startswith(("model__n", "n_")) or lower_name == "n_face":
        return "nene"
    if lower_name.startswith(("model__r", "r_")) or lower_name == "r_face":
        return "rinko"
    return "non_character"


def material_animation_classification(name: str) -> Tuple[str, str]:
    lower_name = name.lower()
    if lower_name.endswith("_head_01") and lower_name[0] in CHARACTERS:
        return "material_head", CHARACTERS[lower_name[0]]
    if "effect" in lower_name:
        return "material_effect", "non_character"
    return "material_background", "non_character"


def integer_set_signature(values: set[int]) -> str:
    digest = hashlib.sha256()
    for value in sorted(values):
        digest.update(struct.pack("<I", value))
    return digest.hexdigest()[:16]


def skeleton_topology_signature(skeleton: BoneFile) -> str:
    digest = hashlib.sha256(struct.pack("<I", len(skeleton.bones)))
    for bone in skeleton.bones:
        digest.update(struct.pack("<i", bone.parent_slot))
    return digest.hexdigest()[:16]


def write_json(path: Path, value: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def scan_animations(root: Path) -> list[dict]:
    animations = []
    for path in sorted(root.rglob("*.mot")):
        relative_path = path.relative_to(root)
        layer, character = animation_classification(path.stem)
        item = {
            "name": path.stem,
            "relative_path": relative_path.as_posix(),
            "package": path.parent.name,
            "bytes": path.stat().st_size,
            "layer": layer,
            "character": character,
        }
        if item["bytes"] == 0:
            item.update(
                {
                    "status": "empty_placeholder",
                    "duration_frames": 0,
                    "track_count": 0,
                    "bone_ids": [],
                    "track_set_signature": integer_set_signature(set()),
                }
            )
        else:
            mot = MotFile.read(path)
            bone_ids = {track.bone_id for track in mot.tracks}
            item.update(
                {
                    "status": "valid",
                    "flags": mot.flags,
                    "duration_frames": mot.frame_count,
                    "track_count": len(mot.tracks),
                    "bone_ids": sorted(bone_ids),
                    "track_set_signature": integer_set_signature(bone_ids),
                }
            )
        animations.append(item)
    return animations


def scan_material_animations(root: Path) -> list[dict]:
    animations = []
    for path in sorted(root.rglob("*.manm")):
        material_animation = ManmFile.read(path)
        layer, character = material_animation_classification(path.stem)
        animations.append(
            {
                "name": path.stem,
                "relative_path": path.relative_to(root).as_posix(),
                "package": path.parent.name,
                "bytes": path.stat().st_size,
                "status": "valid",
                "layer": layer,
                "character": character,
                "duration_frames": material_animation.duration_frames,
                "target_count": len(material_animation.targets),
                "track_count": material_animation.track_count,
                "key_count": len(material_animation.keys),
                "target_ids": [target.target_id for target in material_animation.targets],
                "parameter_ids": sorted(
                    {
                        track.parameter_id
                        for target in material_animation.targets
                        for track in target.tracks
                    }
                ),
            }
        )
    return animations


def scan_models(root: Path) -> Tuple[list[dict], list[dict], list[dict]]:
    models = []
    profiles_by_ids: dict[tuple[int, ...], list[int]] = defaultdict(list)
    for path in sorted(root.rglob("*.bone")):
        relative_path = path.relative_to(root)
        item = {
            "name": path.stem,
            "relative_path": relative_path.as_posix(),
            "package": path.parent.name,
            "bytes": path.stat().st_size,
            "character": model_character(path.stem),
            "dae_relative_path": (
                path.with_suffix(".dae").relative_to(root).as_posix()
                if path.with_suffix(".dae").is_file()
                else None
            ),
        }
        if item["bytes"] == 0:
            item.update(
                {
                    "status": "empty_placeholder",
                    "bone_count": 0,
                    "bone_ids": [],
                    "skeleton_profile": None,
                }
            )
        else:
            skeleton = BoneFile.read(path)
            bone_ids = tuple(sorted(bone.bone_id for bone in skeleton.bones))
            profile = integer_set_signature(set(bone_ids))
            topology = skeleton_topology_signature(skeleton)
            item.update(
                {
                    "status": "valid",
                    "bone_count": len(skeleton.bones),
                    "bone_ids": list(bone_ids),
                    "slot_bone_ids": [bone.bone_id for bone in skeleton.bones],
                    "parent_slots": [bone.parent_slot for bone in skeleton.bones],
                    "skeleton_profile": profile,
                    "topology_signature": topology,
                }
            )
            profiles_by_ids[bone_ids].append(len(models))
        models.append(item)

    profiles = []
    for bone_ids, model_indices in profiles_by_ids.items():
        signature = integer_set_signature(set(bone_ids))
        representative = models[model_indices[0]]
        topology_signatures = {models[index]["topology_signature"] for index in model_indices}
        if len(topology_signatures) != 1:
            raise FormatError(
                "skeleton profile {} has multiple parent topologies".format(signature)
            )
        profiles.append(
            {
                "signature": signature,
                "bone_count": len(bone_ids),
                "bone_ids": list(bone_ids),
                "slot_bone_ids": representative["slot_bone_ids"],
                "parent_slots": representative["parent_slots"],
                "topology_signature": representative["topology_signature"],
                "model_count": len(model_indices),
                "characters": dict(
                    sorted(Counter(models[index]["character"] for index in model_indices).items())
                ),
                "model_relative_paths": [models[index]["relative_path"] for index in model_indices],
            }
        )
    profiles.sort(key=lambda item: item["signature"])
    profiles_by_topology: dict[str, list[dict]] = defaultdict(list)
    for profile in profiles:
        profiles_by_topology[profile["topology_signature"]].append(profile)
    topologies = []
    for signature, topology_profiles in profiles_by_topology.items():
        representative = topology_profiles[0]
        alias_slots = []
        for slot in range(representative["bone_count"]):
            global_ids = sorted({profile["slot_bone_ids"][slot] for profile in topology_profiles})
            if len(global_ids) > 1:
                alias_slots.append({"slot": slot, "global_bone_ids": global_ids})
        topologies.append(
            {
                "signature": signature,
                "bone_count": representative["bone_count"],
                "parent_slots": representative["parent_slots"],
                "profile_signatures": sorted(profile["signature"] for profile in topology_profiles),
                "profile_count": len(topology_profiles),
                "model_count": sum(profile["model_count"] for profile in topology_profiles),
                "alias_slots": alias_slots,
            }
        )
    topologies.sort(key=lambda item: item["signature"])
    return models, profiles, topologies


def add_compatibility(
    animations: list[dict],
    models: list[dict],
    profiles: list[dict],
) -> None:
    profile_by_signature = {item["signature"]: item for item in profiles}
    profiles_by_bone: dict[int, set[str]] = defaultdict(set)
    all_model_bone_ids: set[int] = set()
    for profile in profiles:
        signature = profile["signature"]
        for bone_id in profile["bone_ids"]:
            profiles_by_bone[bone_id].add(signature)
            all_model_bone_ids.add(bone_id)

    model_by_relative_path = {item["relative_path"]: item for item in models}
    for animation in animations:
        if animation["status"] != "valid":
            animation["compatibility"] = {
                "status": "empty_placeholder",
                "profile_signatures": [],
            }
            continue

        bone_ids = set(animation["bone_ids"])
        if bone_ids:
            ordered = sorted(bone_ids, key=lambda value: len(profiles_by_bone.get(value, set())))
            candidates = set(profiles_by_bone.get(ordered[0], set()))
            for bone_id in ordered[1:]:
                candidates.intersection_update(profiles_by_bone.get(bone_id, set()))
                if not candidates:
                    break
        else:
            candidates = set(profile_by_signature)
        compatible = sorted(candidates)

        source_path = Path(animation["relative_path"])
        companion_key = source_path.with_suffix(".bone").as_posix()
        companion = model_by_relative_path.get(companion_key)
        has_matching_companion = (
            companion is not None
            and companion["status"] == "valid"
            and bone_ids.issubset(set(companion["bone_ids"]))
        )
        if has_matching_companion:
            status = "same_package_skeleton"
        elif compatible:
            status = "compatible_profile"
        elif not profiles:
            status = "no_skeleton_in_scope"
        else:
            status = "partial_runtime_bones"

        compatibility = {
            "status": status,
            "profile_signatures": compatible,
            "compatible_profile_count": len(compatible),
            "compatible_model_count": sum(
                profile_by_signature[signature]["model_count"] for signature in compatible
            ),
        }
        if companion is not None and companion["status"] == "valid":
            compatibility["same_package_profile"] = companion["skeleton_profile"]
        if not compatible and profiles:
            missing = sorted(bone_ids - all_model_bone_ids)
            best = max(
                profiles,
                key=lambda profile: (
                    len(bone_ids.intersection(profile["bone_ids"])),
                    -profile["bone_count"],
                    profile["signature"],
                ),
            )
            compatibility.update(
                {
                    "missing_model_bone_ids": missing,
                    "best_profile_signature": best["signature"],
                    "best_profile_coverage": len(bone_ids.intersection(best["bone_ids"])),
                }
            )
        animation["compatibility"] = compatibility


def command_scan(args: argparse.Namespace) -> int:
    root = args.root.resolve()
    if not root.is_dir():
        raise FormatError("animation root is not a directory: {}".format(root))
    animations = scan_animations(root)
    material_animations = scan_material_animations(root)
    models, profiles, topologies = scan_models(root)
    add_compatibility(animations, models, profiles)
    catalog = {
        "schema": "loveplus-animation-catalog-v1",
        "root": str(root),
        "animations": animations,
        "material_animations": material_animations,
        "models": models,
        "skeleton_profiles": profiles,
        "skeleton_topologies": topologies,
    }
    valid = [item for item in animations if item["status"] == "valid"]
    valid_models = [item for item in models if item["status"] == "valid"]
    summary = {
        "schema": "loveplus-animation-summary-v1",
        "root": str(root),
        "animations": len(animations),
        "valid_animations": len(valid),
        "empty_placeholders": len(animations) - len(valid),
        "material_animations": len(material_animations),
        "material_animation_targets": sum(item["target_count"] for item in material_animations),
        "material_animation_tracks": sum(item["track_count"] for item in material_animations),
        "material_animation_keys": sum(item["key_count"] for item in material_animations),
        "model_resources": len(models),
        "valid_model_resources": len(valid_models),
        "empty_model_placeholders": len(models) - len(valid_models),
        "skeleton_profiles": len(profiles),
        "skeleton_topologies": len(topologies),
        "animation_layers": dict(sorted(Counter(item["layer"] for item in valid).items())),
        "characters": dict(sorted(Counter(item["character"] for item in valid).items())),
        "track_set_signatures": len({item["track_set_signature"] for item in valid}),
        "compatibility": dict(
            sorted(Counter(item["compatibility"]["status"] for item in animations).items())
        ),
    }
    write_json(args.output, catalog)
    write_json(args.summary, summary)
    print(
        "OK\tanimations={}\tvalid={}\tempty={}\tmodels={}\tprofiles={}\ttrack_sets={}".format(
            len(animations),
            len(valid),
            len(animations) - len(valid),
            len(models),
            len(profiles),
            summary["track_set_signatures"],
        )
    )
    return 0


def build_argument_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    scan = subparsers.add_parser("scan", help="build a JSON animation catalog")
    scan.add_argument("root", type=Path, help="extracted Image root or package directory")
    scan.add_argument("--output", type=Path, required=True, help="catalog JSON output")
    scan.add_argument("--summary", type=Path, required=True, help="summary JSON output")
    scan.set_defaults(func=command_scan)
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_argument_parser()
    args = parser.parse_args(argv)
    try:
        return args.func(args)
    except (OSError, FormatError, struct.error, ValueError) as exception:
        parser.error(str(exception))
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
