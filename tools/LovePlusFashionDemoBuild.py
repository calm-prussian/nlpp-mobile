#!/usr/bin/env python3
"""Build original fashion selectors as animated, script-addressable Unity variants."""

from __future__ import annotations

import argparse
import json
import shutil
import sys
from pathlib import Path
from typing import Optional, Sequence

TOOLS_DIRECTORY = Path(__file__).resolve().parent
if str(TOOLS_DIRECTORY) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIRECTORY))

from LovePlusCharacterAssembler import main as assemble_character
from LovePlusFashionComposition import resolve_portable_composition
from LovePlusHairGeometryAudit import read_glb


SCHEMA = "loveplus-fashion-demo-build-v1"
CHARACTERS = {
    0: "manaka",
    1: "nene",
    2: "rinko",
}
DEFAULT_CHARACTER_AXIS = 0
DEFAULT_SELECTOR = 83
DEFAULT_VARIANT = 0
DEFAULT_EXTRA_MOTION_SELECTORS = {
    (0, 78): (530,),
    (0, 83): (),
}


class FormatError(ValueError):
    pass


def parse_int(value: str) -> int:
    try:
        return int(value, 0)
    except ValueError as exception:
        raise argparse.ArgumentTypeError(f"invalid integer {value!r}") from exception


def character_name(character_axis: int) -> str:
    try:
        return CHARACTERS[character_axis]
    except KeyError as exception:
        raise ValueError(
            f"character axis must be 0..2, received {character_axis}"
        ) from exception


def default_output(selector: int, character_axis: int = DEFAULT_CHARACTER_AXIS) -> Path:
    character = character_name(character_axis)
    if (character_axis, selector) == (0, 78):
        return Path(
            "resource/models/characters/manaka/"
            "manaka_selector_078_motion_212_animated.glb"
        )
    if (character_axis, selector) == (0, 83):
        return Path(
            "resource/models/characters/manaka/"
            "manaka_selector_083_t028_animated.glb"
        )
    return Path(
        f"resource/models/characters/{character}/"
        f"{character}_selector_{selector:03d}_animated.glb"
    )


def default_source_root(
    selector: int,
    character_axis: int = DEFAULT_CHARACTER_AXIS,
) -> Path:
    character = character_name(character_axis)
    return Path(
        "resource/models/source_packages/fashion/"
        f"{character}_selector_{selector:03d}"
    )


def default_baseline_manifest(
    selector: int,
    character_axis: int = DEFAULT_CHARACTER_AXIS,
) -> Path:
    character = character_name(character_axis)
    if (character_axis, selector) == (0, 83):
        stem = "manaka_t028_presentation_animated.manifest.json"
    else:
        stem = f"{character}_opening_presentation_animated.manifest.json"
    return Path("resource/models/characters") / character / stem


def resolve_manifest_path(manifest_path: Path, value: str) -> Path:
    return (manifest_path.parent / value).resolve()


def find_record(contract: dict, character_axis: int, selector: int, variant: int) -> dict:
    character = next(
        value for value in contract["characters"]
        if int(value["character_axis"]) == character_axis
    )
    for section in character["cloth"]["sections"]:
        for row in section["rows"]:
            if int(row["selector"]) == selector and int(row["variant"]) == variant:
                return row
    raise ValueError(
        f"cloth selector {selector} variant {variant} is absent for axis {character_axis}"
    )


def collect_motion_paths(
    presentation_path: Path,
    motion_source_root: Path,
    selectors: Sequence[int],
    character_axis: int = DEFAULT_CHARACTER_AXIS,
    model_variant_axis: int = 0,
) -> tuple[list[str], list[dict]]:
    if not selectors:
        return [], []
    presentation = json.loads(presentation_path.read_text(encoding="utf-8"))
    rows = presentation.get("motion_selectors", [])
    if presentation.get("schema") != "loveplus-unity-presentation-v3" or len(rows) != 1370:
        raise FormatError("unexpected Unity presentation database")
    runtime_group = model_variant_axis * 3 + character_axis
    paths: list[Path] = []
    bindings = []
    for selector in selectors:
        row = rows[selector]
        if int(row.get("selector", -1)) != selector:
            raise FormatError("presentation selector rows are not dense")
        target = row["runtime_targets"][runtime_group]
        package_id = int(target["package_id"])
        selected_groups = []
        for group_number in target["portable_distinct_phase_sequence"]:
            phase = target["phase_groups"][int(group_number) - 1]
            names = [phase["primary"], *phase["auxiliaries"]]
            selected_groups.append(
                {
                    "phase_group": int(group_number),
                    "primary": phase["primary"],
                    "auxiliaries": list(phase["auxiliaries"]),
                }
            )
            for name in names:
                path = (
                    motion_source_root
                    / f"Package_{package_id:05d}"
                    / f"{name}.mot"
                )
                if not path.is_file():
                    raise FormatError(f"required MOT is missing: {path}")
                if path not in paths:
                    paths.append(path)
        bindings.append(
            {
                "selector": selector,
                "runtime_group": runtime_group,
                "package_id": package_id,
                "property_raw_u16": int(target["property_raw_u16"]),
                "option_raw_u16": int(target["option_raw_u16"]),
                "selected_groups": selected_groups,
            }
        )
    return [str(path.resolve()) for path in paths], bindings


def build_plan(
    contract_path: Path,
    manifest_path: Path,
    character_axis: int = DEFAULT_CHARACTER_AXIS,
    selector: int = DEFAULT_SELECTOR,
    variant: int = DEFAULT_VARIANT,
    presentation_path: Optional[Path] = None,
    motion_source_root: Path = Path("resource/animations/source_clips"),
    extra_motion_selectors: Optional[Sequence[int]] = None,
) -> dict:
    contract = json.loads(contract_path.read_text(encoding="utf-8"))
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    character = character_name(character_axis)
    if manifest.get("character") != character:
        raise FormatError(
            f"baseline manifest is for {manifest.get('character')}, expected {character}"
        )
    if extra_motion_selectors is None:
        extra_motion_selectors = DEFAULT_EXTRA_MOTION_SELECTORS.get(
            (character_axis, selector), ())
    if presentation_path is None:
        presentation_path = Path("resource/animations/runtime/unity_presentation_v3.json")
    record = find_record(contract, character_axis, selector, variant)
    leg_selector = int(record["linked_leg_selector_at_12"])
    resources = contract["selector_resources"]
    body_resource = resources[selector]
    leg_resource = resources[leg_selector] if leg_selector >= 0 else None
    portable_composition = resolve_portable_composition(
        contract,
        character_axis,
        selector,
        variant,
    )
    if portable_composition is None:
        raise ValueError(f"Selector {selector} has no native model descriptor composition")

    composition_by_role = {
        row["role"]: row
        for row in (
            portable_composition["components"]
            if portable_composition is not None
            else []
        )
    }
    components = []
    for component in manifest["components"]:
        if (portable_composition is not None and
            component["role"].startswith("lower_") and
            component["role"] not in composition_by_role):
            continue
        source = resolve_manifest_path(manifest_path, component["bone"]).with_suffix("")
        if component["role"] in composition_by_role:
            source = Path(
                composition_by_role[component["role"]]["model_component"]
            ).with_suffix("")
        components.append({"role": component["role"], "source_base": str(source.resolve())})

    clips = [
        str(resolve_manifest_path(manifest_path, clip["source"]))
        for clip in manifest["clips"]
    ]
    extra_clips, motion_bindings = collect_motion_paths(
        presentation_path,
        motion_source_root,
        extra_motion_selectors,
        character_axis=character_axis,
    )
    for clip in extra_clips:
        if clip not in clips:
            clips.append(clip)
    return {
        "schema": SCHEMA,
        "character": character,
        "character_axis": character_axis,
        "cloth_selector": selector,
        "cloth_variant": variant,
        "linked_leg_selector": leg_selector,
        "cloth_resource_id": int(body_resource["resource_id"]),
        "cloth_selector_package": int(body_resource["physical_package"]),
        "cloth_resource_status": body_resource["status"],
        "cloth_model_bases": body_resource["model_bases"],
        "cloth_portable_dependency_status":
            body_resource["portable_dependency_status"],
        "cloth_portable_dependency_model_bases":
            body_resource["portable_dependency_model_bases"],
        "linked_leg_resource_id": (
            int(leg_resource["resource_id"]) if leg_resource is not None else -1
        ),
        "linked_leg_package": (
            int(leg_resource["physical_package"]) if leg_resource is not None else -1
        ),
        "linked_leg_resource_status": (
            leg_resource["status"] if leg_resource is not None else "none"
        ),
        "linked_leg_model_bases": (
            leg_resource["model_bases"] if leg_resource is not None else []
        ),
        "linked_leg_portable_dependency_status": (
            leg_resource["portable_dependency_status"]
            if leg_resource is not None else "none"
        ),
        "linked_leg_portable_dependency_model_bases": (
            leg_resource["portable_dependency_model_bases"]
            if leg_resource is not None else []
        ),
        "portable_composition": portable_composition,
        "extra_motion_selectors": list(extra_motion_selectors),
        "extra_motion_bindings": motion_bindings,
        "components": components,
        "clips": clips,
        "bone_aliases": manifest["skeleton"]["bone_id_aliases"],
    }


def stage_components(plan: dict, contract_path: Path, source_root: Path) -> None:
    # Geometry always comes directly from the resolved native descriptor.
    # tex_change is applied by the runtime; no copied-package donor substitution.
    if plan.get("portable_composition", {}).get("policy") != "native_descriptor_slots":
        raise ValueError("Refusing to stage a guessed fashion composition")


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "validate"))
    parser.add_argument(
        "--contract", type=Path,
        default=Path("resource/scripts/native_commands/fashion_contract_v1.json"),
    )
    parser.add_argument(
        "--baseline-manifest", type=Path,
        default=None,
    )
    parser.add_argument(
        "--character-axis",
        type=parse_int,
        choices=tuple(CHARACTERS),
        default=DEFAULT_CHARACTER_AXIS,
    )
    parser.add_argument("--selector", type=parse_int, default=DEFAULT_SELECTOR)
    parser.add_argument("--variant", type=parse_int, default=DEFAULT_VARIANT)
    parser.add_argument(
        "--presentation",
        type=Path,
        default=Path("resource/animations/runtime/unity_presentation_v3.json"),
    )
    parser.add_argument(
        "--motion-source-root",
        type=Path,
        default=Path("resource/animations/source_clips"),
    )
    parser.add_argument(
        "--extra-motion-selector",
        type=parse_int,
        action="append",
        default=None,
        help=(
            "additional motion selector whose runtime MOT clips must be imported; "
            "defaults to selector-specific known demo motions"
        ),
    )
    parser.add_argument(
        "--source-root", type=Path,
        default=None,
    )
    parser.add_argument(
        "--output", type=Path,
        default=None,
    )
    args = parser.parse_args(argv)
    if args.baseline_manifest is None:
        args.baseline_manifest = default_baseline_manifest(
            args.selector, args.character_axis)
    if args.source_root is None:
        args.source_root = default_source_root(
            args.selector, args.character_axis)
    if args.output is None:
        args.output = default_output(args.selector, args.character_axis)
    extra_motion_selectors = args.extra_motion_selector
    if extra_motion_selectors is None:
        extra_motion_selectors = DEFAULT_EXTRA_MOTION_SELECTORS.get(
            (args.character_axis, args.selector), ())
    plan = build_plan(
        args.contract,
        args.baseline_manifest,
        character_axis=args.character_axis,
        selector=args.selector,
        variant=args.variant,
        presentation_path=args.presentation,
        motion_source_root=args.motion_source_root,
        extra_motion_selectors=extra_motion_selectors,
    )
    selection_path = args.output.with_suffix(".selection.json")
    if args.command == "validate":
        existing = json.loads(selection_path.read_text(encoding="utf-8"))
        stable = {key: value for key, value in plan.items() if key not in {"components"}}
        actual = {key: value for key, value in existing.items() if key not in {"components"}}
        if stable != actual or not args.output.is_file():
            raise ValueError("fashion demo output or selection plan is stale")
        document, _ = read_glb(args.output)
        body = next(
            (
                component
                for component in document.get("extras", {}).get("components", [])
                if component.get("role") == "body"
            ),
            None,
        )
        expected_body = (
            plan["portable_composition"]["components"][0]["model_base"]
            if plan.get("portable_composition") is not None
            else plan["cloth_portable_dependency_model_bases"][0]
        )
        if (
            body is None
            or not str(body.get("sourceDae", "")).endswith(
                f"/{expected_body}.dae"
            )
            or len(document.get("animations", [])) != len(plan["clips"])
        ):
            raise ValueError(
                "fashion demo GLB does not contain the selected body component"
            )
        print(f"validated {args.output}: selector {args.selector} animated variant exists")
        return 0

    stage_components(plan, args.contract, args.source_root)
    output_manifest = args.output.with_suffix(".manifest.json")
    output_report = args.output.with_suffix(".report.json")
    command = [
        "build", "--character", plan["character"], "--merge-active-skeletons"
    ]
    for component in plan["components"]:
        command.extend(["--component", f"{component['role']}={component['source_base']}"])
    command.extend(["--mot", plan["clips"][0]])
    for clip in plan["clips"][1:]:
        command.extend(["--additional-mot", clip])
    for source, destination in sorted(plan["bone_aliases"].items()):
        command.extend(["--bone-alias", f"{source}:{destination}"])
    command.extend([
        "--output", str(args.output),
        "--report", str(output_report),
        "--manifest", str(output_manifest),
    ])
    result = assemble_character(command)
    if result != 0:
        return result
    write_json(selection_path, plan)
    print(
        f"wrote {args.output}: cloth={plan['cloth_selector']} variant={plan['cloth_variant']} "
        f"linked-leg={plan['linked_leg_selector']}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
