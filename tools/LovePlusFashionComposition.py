#!/usr/bin/env python3
"""Build portable meshes from the original renderer's resource-slot plan.

No model names, FSP bit-mask interpretations, or historical screenshot
composition documents participate in selecting geometry.
"""
from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_COMPONENT_CATALOG = ROOT / "resource/models/catalog/model_component_catalog.json"


def read_component_catalog(path: Path = DEFAULT_COMPONENT_CATALOG) -> dict:
    value = json.loads(path.read_text(encoding="utf-8"))
    if value.get("schema") != "loveplus-model-component-catalog-v1":
        raise ValueError(f"unexpected component catalog: {path}")
    return value


def resolve_verified_visible_composition(*args, **kwargs):
    """Historical hand-authored composition overrides are deliberately retired."""
    return None


def resolve_snapshot_items(contract, story_girl, cloth_selector, global_bone_ids,
                           mp3_equip=None, extra_items=()):
    """Apply the native cloth/equipment item rules and resolve BONE attachment IDs."""
    snapshot = contract['fashion_snapshot']
    selectors = list(next((row['item_selectors']
                          for row in snapshot['cloth_implicit_items']['rows']
                          if row['cloth_selector'] == cloth_selector), []))
    selectors.extend(extra_items)
    if mp3_equip is not None:
        rules = [row for row in snapshot['mp3_equipment']['rules']
                 if row['story_girl_axis'] == story_girl and row['equip'] == mp3_equip
                 and not row['fallback']]
        if len(rules) != 1:
            raise ValueError('Equipment fixture has no unique native rule')
        rule = rules[0]
        if rule['item_action'] == 'add':
            selectors.append(rule['item_selector'])
        elif rule['item_action'] == 'remove':
            selectors = [value for value in selectors if value != rule['item_selector']]
        else:
            raise ValueError('Unsupported native equipment operation: ' + rule['item_action'])
    catalog = read_component_catalog()
    result = []
    for selector in dict.fromkeys(selectors):
        row = next(value for value in contract['item_resources']
                   if value['selector'] == selector and value['story_girl_axis'] == story_girl)
        if row['main_model_resolution'] != 'exact_runtime_model_descriptor':
            raise ValueError('Item fixture is not an exact model descriptor')
        package = int(row['main_physical_package'])
        model_base = Path(row['main_resolved_model']).stem
        model = next(value for value in catalog['models']
                     if value['package'] == f'Package_{package:05d}' and value['name'] == model_base)
        node = row['attachment_node']
        result.append({
            'selector': selector, 'package': package, 'model_base': model_base,
            'source_base': str(ROOT / 'extracted/partition0/romfs/Image' /
                               f'Package_{package:05d}' / model_base),
            'role': model['component_role'], 'assembly_path': row['assembly_path'],
            'host_global_bone_id': node,
            'host_bone_slot': global_bone_ids.index(node) if node else None,
        })
    return result


def resolve_portable_composition(contract, character_axis, selector, variant,
                                 component_catalog=None):
    character = next(row for row in contract["characters"]
                     if row["character_axis"] == character_axis)
    record = next((row for section in character["cloth"]["sections"]
                   for row in section["rows"]
                   if row["selector"] == selector and row["variant"] == variant), None)
    if record is None:
        return None
    resource = contract["selector_resources"][selector]
    if not resource["model_components"]:
        return None
    catalog = component_catalog or read_component_catalog()
    by_id = {(row["package"], row["name"]): row for row in catalog["models"]
             if row.get("status") == "valid"}
    components = []

    def append(role, source):
        path = Path(source)
        model = by_id[(path.parent.name, path.stem)]
        if model.get("character") != character["character"]:
            raise ValueError("Native descriptor selected a different character")
        components.append({
            "role": role, "id": f'{model["package"]}/{model["name"]}',
            "physical_package": int(model["package"].removeprefix("Package_")),
            "model_base": model["name"], "model_component": str(ROOT / source),
            "logical_mesh_ids": list(model.get("logical_mesh_ids", [])),
        })

    for source in resource["model_components"]:
        append("body", source)
    # 0x005bb61c..0x005bb738 fills slots 11 downwards, first from the
    # selected leg resource (resource ID minus index), then the bare defaults.
    capacity = resource["body_lower_slot_count"]
    leg_selector = record["linked_leg_selector_at_12"]
    lower = (contract["selector_resources"][leg_selector]["lower_model_components"]
             if leg_selector >= 0 else [])
    story_axis = next(row["story_girl_axis"] for row in contract["initial_appearances"]
                      if row["character_axis"] == character_axis)
    defaults = next(row["model_components"]
                    for row in contract["native_default_lower_components"]
                    if row["story_girl_axis"] == story_axis)
    for index in range(capacity):
        append(f"lower_{6 - index:02d}",
               lower[index] if index < len(lower) else defaults[index])
    return {
        "policy": "native_descriptor_slots",
        "linked_leg_selector": leg_selector,
        "replacement_roles": [row["role"] for row in components],
        "external_component_ids": [row["id"] for row in components],
        "components": components,
    }
