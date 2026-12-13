#!/usr/bin/env python3
"""Build and validate every fashion visual reachable by the demo script closure."""

from __future__ import annotations

import argparse
import json
from dataclasses import replace
from pathlib import Path
from typing import Optional, Sequence

import LovePlusFashionDemoBuild as fashion_build
from LovePlusFashionVisualClosure import build_visual_closure
from LovePlusCharacterAssembler import (
    drop_index_degenerate_triangles,
    exclude_document_meshes,
    merge_active_component_skeletons,
    merge_documents,
    rebind_document,
)
from LovePlusGltfExporter import (
    GlbBuilder,
    build_materials,
    build_scene,
    inspect_glb,
    read_dae,
    validate_bind_pose,
)
from LovePlusHairGeometryAudit import read_glb
from LovePlusModelDebugBuild import (
    COMPONENT_CATALOG,
    MODEL_SOURCE_ROOT,
    build_component,
)
from LovePlusMotParser import BoneFile
from LovePlusUnityFashionData import (
    build_document,
    build_hair_visual_variants,
    build_item_visual_variants,
)


DEFAULT_CONTRACT = Path(
    "resource/scripts/native_commands/fashion_contract_v1.json"
)
DEFAULT_SCENARIOS = Path("resource/streaming/LovePlusDemo/Scenario")
DEFAULT_CLOSURE_OUTPUT = Path(
    "resource/models/runtime/fashion_visual_closure_v1.json"
)
DEFAULT_RUNTIME_OUTPUT = Path(
    "resource/models/runtime/unity_fashion_v1.json"
)


def build_hair_visual(
    primary_model: dict,
    fixed_model: dict,
    variant: dict,
    output: Path,
) -> None:
    components = []
    for role, model in (
        ("hair_primary", primary_model),
        ("hair_fixed", fixed_model),
    ):
        bone_path = MODEL_SOURCE_ROOT / model["relative_path"]
        dae_path = MODEL_SOURCE_ROOT / model["dae_relative_path"]
        skeleton = BoneFile.read(bone_path)
        document = read_dae(dae_path, skeleton, True)
        if role == "hair_fixed":
            logical_mesh_ids = list(model["logical_mesh_ids"])
            if len(logical_mesh_ids) != len(document.primitives):
                raise ValueError(
                    f"fixed hair logical mesh order is incomplete: {model['name']}"
                )
            shared = set(variant["shared_logical_mesh_ids"])
            excluded = {
                primitive.name
                for logical_mesh_id, primitive in zip(
                    logical_mesh_ids,
                    document.primitives,
                )
                if logical_mesh_id in shared
            }
            document = exclude_document_meshes(document, excluded)
        components.append((role, bone_path.with_suffix(""), skeleton, document))

    skeleton, joint_matrices, _resolution = merge_active_component_skeletons(
        components,
        {},
    )
    merged = rebind_document(
        merge_documents(components, joint_matrices),
        skeleton,
    )
    merged = replace(
        merged,
        primitives=[
            replace(primitive, name=f"hair::{primitive.name}")
            for primitive in merged.primitives
        ],
    )
    drop_index_degenerate_triangles(merged)
    validate_bind_pose(merged, skeleton)

    builder = GlbBuilder()
    material_indices, _material_modes = build_materials(
        builder,
        merged,
        "AUTO",
    )
    build_scene(builder, merged, skeleton, material_indices, 0.01)
    builder.document["extras"] = {
        "componentRole": "hair",
        "mergePolicy": variant["portable_merge_policy"],
        "primaryModel": variant["model_base"],
        "fixedModel": variant["fixed_model_base"],
        "primaryLogicalMeshIds": variant["primary_logical_mesh_ids"],
        "fixedLogicalMeshIds": variant["fixed_logical_mesh_ids"],
        "includedFixedUniqueLogicalMeshIds": (
            variant["fixed_unique_logical_mesh_ids"]
        ),
        "omittedDuplicateLogicalMeshIds": variant["shared_logical_mesh_ids"],
        "nativeDuplicateDrawPolicy": (
            "association_zero_default_render_state_unresolved"
        ),
        "unitScale": 0.01,
        "uvVFlipped": True,
    }
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary = output.with_suffix(".glb.tmp")
    builder.write(temporary)
    temporary.replace(output)


def ensure_hair_visuals(contract_path: Path, command: str) -> None:
    contract = json.loads(contract_path.read_text(encoding="utf-8"))
    catalog = json.loads(COMPONENT_CATALOG.read_text(encoding="utf-8"))
    models = {
        (row.get("character"), row["name"]): row
        for row in catalog["models"]
        if row.get("component_role") == "hair"
    }
    character_by_axis = {
        int(row["character_axis"]): row["character"]
        for row in contract["characters"]
    }
    for variant in build_hair_visual_variants(contract):
        character = character_by_axis[variant["character_axis"]]
        model_key = (character, variant["model_base"])
        fixed_model_key = (character, variant["fixed_model_base"])
        if model_key not in models:
            raise ValueError(f"missing hair model catalog row: {model_key}")
        if fixed_model_key not in models:
            raise ValueError(
                f"missing fixed hair model catalog row: {fixed_model_key}"
            )
        output = (
            Path("resource/models/characters")
            / character
            / f"{character}_hair_selector_{variant['selector']:03d}.glb"
        )
        if command == "build":
            print(
                f"building {character} hair selector {variant['selector']}: "
                f"{variant['model_base']} + "
                f"{variant['fixed_model_base']} unique"
            )
            build_hair_visual(
                models[model_key],
                models[fixed_model_key],
                variant,
                output,
            )
        if not output.is_file():
            raise FileNotFoundError(output)
        validation = inspect_glb(output)
        gltf, _binary = read_glb(output)
        expected_meshes = (
            len(variant["primary_logical_mesh_ids"])
            + len(variant["fixed_unique_logical_mesh_ids"])
        )
        if (
            validation["meshes"] != expected_meshes
            or validation["skins"] != expected_meshes
            or gltf.get("extras", {}).get("mergePolicy")
            != variant["portable_merge_policy"]
        ):
            raise ValueError(f"invalid portable hair visual: {output}")


def ensure_item_visuals(contract_path: Path, command: str) -> None:
    contract = json.loads(contract_path.read_text(encoding="utf-8"))
    catalog = json.loads(COMPONENT_CATALOG.read_text(encoding="utf-8"))
    models = {
        (
            int(row["package"].removeprefix("Package_")),
            row["name"],
        ): row
        for row in catalog["models"]
        if row.get("component_role")
        in {
            "hand_accessory", "head_accessory", "neck_accessory",
            "object_prop", "clothing_body", "table_prop",
        }
    }
    portable = {
        (
            variant["character"],
            variant["physical_package"],
            variant["model_base"],
            variant["unity_resource_path"],
        )
        for variant in build_item_visual_variants(contract)
        if variant["portable_visual_status"] == "ready"
    }
    for character, physical_package, model_base, resource_path in sorted(portable):
        model = models[(physical_package, model_base)]
        output = (
            Path("resource/models/characters")
            / character
            / f"{Path(resource_path).name}.glb"
        )
        if command == "build":
            print(f"building {character} item: {model_base}")
            build_component(model, MODEL_SOURCE_ROOT, output)
        if not output.is_file():
            raise FileNotFoundError(output)
        validation = inspect_glb(output)
        gltf, _binary = read_glb(output)
        if (
            validation["meshes"] != len(model["logical_mesh_ids"])
            or validation["skins"] != validation["meshes"]
            or validation["meshes"] == 0
            or gltf.get("extras", {}).get("componentRole")
            != model["component_role"]
            or gltf.get("extras", {}).get("modelName") != model_base
        ):
            raise ValueError(f"invalid portable item visual: {output}")


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(
        json.dumps(value, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )


def run_generic_variant(request: dict, command: str) -> None:
    arguments = [
        command,
        "--character-axis",
        str(request["character_axis"]),
        "--selector",
        str(request["selector"]),
        "--variant",
        str(request["variant"]),
        "--output",
        request["source_output"],
    ]
    result = fashion_build.main(arguments)
    if result != 0:
        raise RuntimeError(
            f"fashion build failed for {request['character']} "
            f"selector {request['selector']}"
        )


def ensure_generic_variant(request: dict) -> None:
    try:
        run_generic_variant(request, "validate")
    except (FileNotFoundError, KeyError, ValueError) as exception:
        print(
            f"rebuilding {request['character']} selector "
            f"{request['selector']}: {exception}"
        )
        run_generic_variant(request, "build")


def validate_verified_prebuilt(request: dict) -> None:
    output = Path(request["source_output"])
    manifest_path = output.with_suffix(".manifest.json")
    if not output.is_file() or not manifest_path.is_file():
        raise FileNotFoundError(
            f"verified Fashion composition is missing: {output}"
        )
    validation = inspect_glb(output)
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    if (
        validation["meshes"] == 0
        or validation["skins"] == 0
        or int(manifest.get("clip_count", 0)) < 50
    ):
        raise ValueError(
            f"verified Fashion composition is incomplete: {output}"
        )


def ensure_variant(request: dict, command: str) -> None:
    policy = request.get("build_policy", "generic_fsp")
    if policy == "verified_prebuilt":
        validate_verified_prebuilt(request)
        return
    if policy != "generic_fsp":
        raise ValueError(f"unknown Fashion build policy: {policy}")
    if command == "build":
        ensure_generic_variant(request)
    else:
        run_generic_variant(request, "validate")


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "validate"))
    parser.add_argument("--contract", type=Path, default=DEFAULT_CONTRACT)
    parser.add_argument(
        "--scenario-directory", type=Path, default=DEFAULT_SCENARIOS
    )
    parser.add_argument(
        "--closure-output", type=Path, default=DEFAULT_CLOSURE_OUTPUT
    )
    parser.add_argument(
        "--runtime-output", type=Path, default=DEFAULT_RUNTIME_OUTPUT
    )
    args = parser.parse_args(argv)

    closure = build_visual_closure(args.contract, args.scenario_directory)
    if closure["dynamic_call_count"] != 0:
        raise ValueError(
            "fashionSetCloth closure contains dynamic selectors; "
            "the Android visual package cannot be proven complete"
        )

    if args.command == "build":
        for request in closure["build_requests"]:
            ensure_variant(request, "build")
        ensure_hair_visuals(args.contract, "build")
        ensure_item_visuals(args.contract, "build")
        write_json(args.closure_output, closure)
        write_json(
            args.runtime_output,
            build_document(args.contract, args.scenario_directory),
        )
    else:
        for request in closure["build_requests"]:
            ensure_variant(request, "validate")
        ensure_hair_visuals(args.contract, "validate")
        ensure_item_visuals(args.contract, "validate")
        if json.loads(args.closure_output.read_text(encoding="utf-8")) != closure:
            raise ValueError(f"{args.closure_output} is stale")
        expected_runtime = build_document(
            args.contract, args.scenario_directory
        )
        if (
            json.loads(args.runtime_output.read_text(encoding="utf-8"))
            != expected_runtime
        ):
            raise ValueError(f"{args.runtime_output} is stale")

    print(
        f"FASHION_VISUAL_CLOSURE_{args.command.upper()}: "
        f"calls={closure['call_count']}, "
        f"required={len(closure['required_base_variants'])}, "
        f"variants={len(closure['demo_variants'])}, "
        f"builds={len(closure['build_requests'])}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
