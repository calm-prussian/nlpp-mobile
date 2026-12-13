#!/usr/bin/env python3
"""Resolve the demo Scenario IR fashion calls into prebuilt Unity visuals."""

from __future__ import annotations

import json
import sys
from pathlib import Path
from typing import Iterable

TOOLS_DIRECTORY = Path(__file__).resolve().parent
if str(TOOLS_DIRECTORY) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIRECTORY))

from LovePlusFashionComposition import (
    read_component_catalog,
    resolve_portable_composition,
    resolve_verified_visible_composition,
)


SCHEMA = "loveplus-fashion-visual-closure-v1"
CHARACTERS = {
    0: "manaka",
    1: "nene",
    2: "rinko",
}
STORY_GIRL_TO_PRESENTATION_AXIS = {
    0: 0,
    1: 2,
    2: 1,
}
SUPPLEMENTAL_VARIANTS = (
    (0, 83, 0),
    # fashionSetCoatEquip composes this type-3 body-fashion row in slot 3.
    # It has no linked leg row, so it needs a body-only portable donor.
    (0, 131, 0),
)


class FormatError(ValueError):
    pass


def unity_resource_path(character_axis: int, selector: int) -> str:
    character = CHARACTERS[character_axis]
    if (character_axis, selector) == (0, 83):
        stem = "manaka_selector_083_t028_animated"
    else:
        stem = f"{character}_selector_{selector:03d}_animated"
    return f"LovePlusDemo/Characters/{stem}"


def source_output_path(character_axis: int, selector: int) -> str:
    character = CHARACTERS[character_axis]
    return (
        f"resource/models/characters/{character}/"
        f"{unity_resource_path(character_axis, selector).rsplit('/', 1)[-1]}.glb"
    )


def iter_native_calls(value: object) -> Iterable[dict]:
    if isinstance(value, dict):
        if value.get("op") == "call_native":
            yield value
        for child in value.values():
            yield from iter_native_calls(child)
    elif isinstance(value, list):
        for child in value:
            yield from iter_native_calls(child)


def constant_arguments(operation: dict) -> list[int] | None:
    result = []
    for argument in operation.get("arguments", []):
        value = argument.get("value", {})
        if value.get("kind") != "constant" or "value" not in value:
            return None
        result.append(int(value["value"]))
    return result


def cloth_records(contract: dict) -> dict[tuple[int, int, int], dict]:
    records = {}
    for character in contract["characters"]:
        character_axis = int(character["character_axis"])
        for section in character["cloth"]["sections"]:
            for row in section["rows"]:
                key = (
                    character_axis,
                    int(row["selector"]),
                    int(row.get("variant", 0)),
                )
                if key not in records:
                    records[key] = row
    return records


def build_visual_closure(contract_path: Path, scenario_directory: Path) -> dict:
    contract = json.loads(contract_path.read_text(encoding="utf-8"))
    component_catalog = read_component_catalog()
    records = cloth_records(contract)
    coordinate_rules = {
        (
            int(row["story_girl_axis"]),
            int(row["context"]),
        ): row
        for row in contract["fashion_snapshot"]["coordinate_context_rules"]["rules"]
    }
    calls = []
    dynamic_call_count = 0
    coordinate_calls = []
    dynamic_coordinate_call_count = 0
    for path in sorted(scenario_directory.glob("*.scenario.json")):
        document = json.loads(path.read_text(encoding="utf-8"))
        for operation in iter_native_calls(document):
            function_id = int(operation.get("function_id", -1))
            function = operation.get("function")
            if function_id not in (36, 43) and function not in (
                "fashionSetCloth",
                "fashionCoordinate",
            ):
                continue
            arguments = constant_arguments(operation)
            if arguments is None:
                if function_id == 43 or function == "fashionCoordinate":
                    dynamic_coordinate_call_count += 1
                else:
                    dynamic_call_count += 1
                continue
            if function_id == 43 or function == "fashionCoordinate":
                if len(arguments) != 2:
                    raise FormatError(
                        f"{path.name} fashionCoordinate has arity {len(arguments)}"
                    )
                context, story_girl = arguments
                rule = coordinate_rules.get((story_girl, context))
                if rule is not None:
                    coordinate_calls.append({
                        "scenario": path.name,
                        "source_offsets": list(operation.get("source_offsets", [])),
                        "story_girl_axis": story_girl,
                        "character_axis":
                            STORY_GIRL_TO_PRESENTATION_AXIS[story_girl],
                        "context": context,
                        "normal_selector": int(rule["normal_selector"]),
                        "conditional_selector":
                            int(rule["conditional_selector"]),
                    })
                continue
            if len(arguments) not in (2, 3):
                raise FormatError(
                    f"{path.name} fashionSetCloth has arity {len(arguments)}"
                )
            variant = arguments[0] if len(arguments) == 3 else 0
            selector = arguments[-2]
            story_girl = arguments[-1]
            if story_girl not in STORY_GIRL_TO_PRESENTATION_AXIS:
                raise FormatError(
                    f"{path.name} has invalid story girl axis {story_girl}"
                )
            character_axis = STORY_GIRL_TO_PRESENTATION_AXIS[story_girl]
            key = (character_axis, selector, variant)
            if key not in records:
                raise FormatError(
                    f"{path.name} cloth request {key} is absent from the FSP table"
                )
            calls.append({
                "scenario": path.name,
                "source_offsets": list(operation.get("source_offsets", [])),
                "story_girl_axis": story_girl,
                "character_axis": character_axis,
                "selector": selector,
                "variant": variant,
            })

    required_keys = sorted({
        (call["character_axis"], call["selector"], call["variant"])
        for call in calls
    })
    coordinate_keys = {
        (
            call["character_axis"],
            call["normal_selector"],
            0,
        )
        for call in coordinate_calls
    }
    required_keys = sorted(set(required_keys) | coordinate_keys)
    required_base_variants = []
    demo_variants = []
    build_requests = []
    descriptor_derived_keys = set()
    for rule in contract["fashion_snapshot"]["mp3_equipment"]["rules"]:
        story_girl = int(rule["story_girl_axis"])
        character_axis = STORY_GIRL_TO_PRESENTATION_AXIS[story_girl]
        for remap in rule.get("body_selector_remaps", []):
            descriptor_derived_keys.add(
                (character_axis, int(remap["from_selector"]), 0)
            )
            descriptor_derived_keys.add(
                (character_axis, int(remap["to_selector"]), 0)
            )
    all_keys = list(set(required_keys) | descriptor_derived_keys)
    for key in SUPPLEMENTAL_VARIANTS:
        if key not in all_keys:
            all_keys.append(key)

    for character_axis, selector, variant in sorted(all_keys):
        record = records.get((character_axis, selector, variant))
        if record is None:
            raise FormatError(
                f"supplemental cloth request {(character_axis, selector, variant)} "
                "is absent from the FSP table"
            )
        linked_leg_selector = int(record["linked_leg_selector_at_12"])
        base = {
            "character_axis": character_axis,
            "selector": selector,
            "variant": variant,
            "linked_leg_selector": linked_leg_selector,
        }
        if (character_axis, selector, variant) in required_keys:
            required_base_variants.append(dict(base))
        visible_composition = resolve_verified_visible_composition(
            contract,
            character_axis,
            selector,
            variant,
            component_catalog,
        )
        portable_composition = resolve_portable_composition(
            contract,
            character_axis,
            selector,
            variant,
            component_catalog,
        )
        resource_path = (
            visible_composition["unity_resource_path"]
            if visible_composition is not None
            else unity_resource_path(character_axis, selector)
        )
        resolved_composition = visible_composition or portable_composition
        demo_variants.append({
            **base,
            "unity_resource_path": resource_path,
            "replacement_roles": (
                resolved_composition["replacement_roles"]
                if resolved_composition is not None
                else (
                    ["body", "lower_06"]
                    if linked_leg_selector >= 0
                    else ["body"]
                )
            ),
            "external_component_ids": (
                resolved_composition["external_component_ids"]
                if resolved_composition is not None
                else []
            ),
            "portable_composition": portable_composition,
            "visible_composition": visible_composition,
            "required_item_selectors": (
                visible_composition["required_item_selectors"]
                if visible_composition is not None
                else []
            ),
            "required_mp3_equip": -1,
            "accessory_resource_path": (
                visible_composition["accessory_resource_path"]
                if visible_composition is not None
                else ""
            ),
            "accessory_host_bone_slot": (
                visible_composition["accessory_host_bone_slot"]
                if visible_composition is not None
                else -1
            ),
        })
        build_requests.append({
            **base,
            "character": CHARACTERS[character_axis],
            "unity_resource_path": resource_path,
            "source_output": (
                visible_composition["source_output"]
                if visible_composition is not None
                else source_output_path(character_axis, selector)
            ),
            "build_policy": (
                "verified_prebuilt"
                if visible_composition is not None
                else "generic_fsp"
            ),
        })

    return {
        "schema": SCHEMA,
        "scenario_directory": str(scenario_directory),
        "call_count": len(calls),
        "dynamic_call_count": dynamic_call_count,
        "coordinate_call_count": len(coordinate_calls),
        "dynamic_coordinate_call_count": dynamic_coordinate_call_count,
        "calls": calls,
        "coordinate_calls": coordinate_calls,
        "required_base_variants": required_base_variants,
        "demo_variants": demo_variants,
        "build_requests": build_requests,
    }
