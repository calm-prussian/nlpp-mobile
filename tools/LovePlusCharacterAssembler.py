#!/usr/bin/env python3
"""Assemble compatible LovePlus+ DAE components into one animated GLB."""

from __future__ import annotations

import argparse
import os
import math
import struct
from collections import Counter, defaultdict
from dataclasses import replace
from pathlib import Path
from typing import Dict, List, Optional, Sequence, Tuple

try:
    from tools.LovePlusGltfExporter import (
        DaeDocument,
        GlbBuilder,
        bind_mot_to_skeleton,
        build_animation,
        build_materials,
        build_scene,
        global_bind_matrices,
        inspect_glb,
        parse_bone_aliases,
        read_dae,
        validate_bind_pose,
        write_json,
    )
    from tools.LovePlusMotParser import BoneFile, FormatError, MotFile
except ImportError:
    from LovePlusGltfExporter import (
        DaeDocument,
        GlbBuilder,
        bind_mot_to_skeleton,
        build_animation,
        build_materials,
        build_scene,
        global_bind_matrices,
        inspect_glb,
        parse_bone_aliases,
        read_dae,
        validate_bind_pose,
        write_json,
    )
    from LovePlusMotParser import BoneFile, FormatError, MotFile


def parse_component(value: str) -> tuple[str, Path]:
    role, separator, path_text = value.partition("=")
    if not separator or not role or not path_text:
        raise FormatError("invalid --component {!r}; expected ROLE=PATH".format(value))
    if not all(character.isalnum() or character in "_-" for character in role):
        raise FormatError("component role contains unsupported characters: {}".format(role))
    path = Path(path_text)
    if path.suffix in (".dae", ".bone"):
        path = path.with_suffix("")
    return role, path


def parse_component_mesh(value: str) -> tuple[str, str]:
    role, separator, mesh = value.partition("=")
    if not separator or not role or not mesh:
        raise FormatError(
            "invalid --exclude-mesh {!r}; expected ROLE=MESH_NAME".format(value)
        )
    if not all(character.isalnum() or character in "_-" for character in role):
        raise FormatError(
            "excluded mesh role contains unsupported characters: {}".format(role)
        )
    return role, mesh


def parse_component_mesh_islands(value: str) -> tuple[str, str, tuple[int, ...]]:
    role, separator, selection = value.partition("=")
    mesh, island_separator, island_text = selection.rpartition(":")
    if (
        not separator
        or not island_separator
        or not role
        or not mesh
        or not island_text
    ):
        raise FormatError(
            "invalid --keep-mesh-islands {!r}; expected "
            "ROLE=MESH_NAME:ISLAND_INDEX[,ISLAND_INDEX...]".format(value)
        )
    if not all(character.isalnum() or character in "_-" for character in role):
        raise FormatError(
            "mesh-island role contains unsupported characters: {}".format(role)
        )
    try:
        islands = tuple(sorted({int(item) for item in island_text.split(",")}))
    except ValueError as exception:
        raise FormatError(
            "mesh-island indices must be non-negative integers: {}".format(value)
        ) from exception
    if not islands or any(index < 0 for index in islands):
        raise FormatError(
            "mesh-island indices must be non-negative integers: {}".format(value)
        )
    return role, mesh, islands


def primitive_triangle_islands(primitive) -> list[list[int]]:
    """Return triangle islands connected through an identical source position.

    The DAE reader splits output vertices at normal and UV seams. Connecting by
    the exact source position preserves geometric topology across those seams
    without welding distinct points or introducing a tolerance guess.
    """

    triangles = [
        tuple(primitive.indices[offset : offset + 3])
        for offset in range(0, len(primitive.indices), 3)
    ]
    triangles_by_position = defaultdict(set)
    for triangle_index, triangle in enumerate(triangles):
        for vertex_index in triangle:
            triangles_by_position[primitive.positions[vertex_index]].add(
                triangle_index
            )
    adjacent = [set() for _triangle in triangles]
    for connected in triangles_by_position.values():
        for triangle_index in connected:
            adjacent[triangle_index].update(connected)

    islands = []
    visited = set()
    for first_triangle in range(len(triangles)):
        if first_triangle in visited:
            continue
        pending = [first_triangle]
        visited.add(first_triangle)
        island = []
        while pending:
            triangle_index = pending.pop()
            island.append(triangle_index)
            for neighbor in adjacent[triangle_index]:
                if neighbor not in visited:
                    visited.add(neighbor)
                    pending.append(neighbor)
        islands.append(sorted(island))
    return sorted(islands, key=lambda island: (-len(island), island[0]))


def keep_primitive_triangle_islands(primitive, island_indices: tuple[int, ...]):
    islands = primitive_triangle_islands(primitive)
    if island_indices[-1] >= len(islands):
        raise FormatError(
            "mesh {} has {} triangle islands, cannot retain {}".format(
                primitive.name,
                len(islands),
                ", ".join(str(index) for index in island_indices),
            )
        )
    retained_triangles = {
        triangle_index
        for island_index in island_indices
        for triangle_index in islands[island_index]
    }
    retained_source_indices = [
        primitive.indices[offset + corner]
        for triangle_index in sorted(retained_triangles)
        for offset in (triangle_index * 3,)
        for corner in range(3)
    ]
    used_vertices = sorted(set(retained_source_indices))
    remap = {
        source_index: destination_index
        for destination_index, source_index in enumerate(used_vertices)
    }

    def retained(values):
        return [values[index] for index in used_vertices]

    return replace(
        primitive,
        positions=retained(primitive.positions),
        normals=retained(primitive.normals),
        texcoords=retained(primitive.texcoords),
        joints=retained(primitive.joints) if primitive.joints else [],
        weights=retained(primitive.weights) if primitive.weights else [],
        indices=[remap[index] for index in retained_source_indices],
    )


def keep_document_mesh_islands(
    document: DaeDocument,
    selections: Dict[str, tuple[int, ...]],
) -> DaeDocument:
    if not selections:
        return document
    available = {primitive.name for primitive in document.primitives}
    missing = sorted(set(selections) - available)
    if missing:
        raise FormatError(
            "mesh-island selections are absent from {}: {}".format(
                document.path, ", ".join(missing)
            )
        )
    return replace(
        document,
        primitives=[
            keep_primitive_triangle_islands(
                primitive, selections[primitive.name]
            )
            if primitive.name in selections
            else primitive
            for primitive in document.primitives
        ],
    )


def exclude_document_meshes(
    document: DaeDocument,
    mesh_names: set[str],
) -> DaeDocument:
    if not mesh_names:
        return document
    available = {primitive.name for primitive in document.primitives}
    missing = sorted(mesh_names - available)
    if missing:
        raise FormatError(
            "excluded meshes are absent from {}: {}".format(
                document.path, ", ".join(missing)
            )
        )
    primitives = [
        primitive
        for primitive in document.primitives
        if primitive.name not in mesh_names
    ]
    if not primitives:
        raise FormatError("mesh exclusion removed every primitive from {}".format(
            document.path
        ))
    controller_ids = {primitive.controller_id for primitive in primitives}
    material_ids = {
        primitive.material_id
        for primitive in primitives
        if primitive.material_id is not None
    }
    materials = {
        material_id: material
        for material_id, material in document.materials.items()
        if material_id in material_ids
    }
    image_ids = {
        material.image_id
        for material in materials.values()
        if material.image_id is not None
    }
    return replace(
        document,
        controllers=[
            controller
            for controller in document.controllers
            if controller.controller_id in controller_ids
        ],
        primitives=primitives,
        materials=materials,
        images={
            image_id: path
            for image_id, path in document.images.items()
            if image_id in image_ids
        },
    )


def skeleton_difference(reference: BoneFile, candidate: BoneFile) -> Optional[str]:
    if len(reference.bones) != len(candidate.bones):
        return "bone count {} != {}".format(len(candidate.bones), len(reference.bones))
    for expected, actual in zip(reference.bones, candidate.bones):
        if expected.bone_id != actual.bone_id or expected.parent_slot != actual.parent_slot:
            return "bone slot {} has a different global ID or parent".format(expected.slot)
        expected_transform = (
            *expected.translation,
            *expected.rotation_euler,
            *expected.scale,
        )
        actual_transform = (*actual.translation, *actual.rotation_euler, *actual.scale)
        if max(abs(left - right) for left, right in zip(expected_transform, actual_transform)) > 1e-6:
            return "bone slot {} has a different bind transform".format(expected.slot)
    return None


def matrix_maps_difference(
    reference: Dict[str, List[float]], candidate: Dict[str, List[float]]
) -> Optional[str]:
    if set(reference) != set(candidate):
        return "DAE joint node sets differ"
    for name in reference:
        if max(abs(left - right) for left, right in zip(reference[name], candidate[name])) > 1e-6:
            return "DAE joint local matrix differs at {}".format(name)
    return None


def weighted_bone_names(document: DaeDocument) -> set[str]:
    """Return only joints that carry a positive vertex influence.

    LovePlus component DAEs declare all 254 character joints in each skin even
    when a mesh uses only a small subset.  The unused joint transforms are not
    compatibility constraints and differ between otherwise composable parts.
    """

    result: set[str] = set()
    for controller in document.controllers:
        for joints, weights in zip(controller.vertex_joints, controller.vertex_weights):
            for joint, weight in zip(joints, weights):
                if weight > 0.0:
                    result.add(controller.joint_names[joint])
    return result


def matrix_max_error(left: Sequence[float], right: Sequence[float]) -> float:
    return max(abs(a - b) for a, b in zip(left, right))


def bone_transform_error(left, right) -> float:
    return max(
        abs(a - b)
        for a, b in zip(
            (*left.translation, *left.rotation_euler, *left.scale),
            (*right.translation, *right.rotation_euler, *right.scale),
        )
    )


def topology_difference(
    reference: BoneFile,
    candidate: BoneFile,
    aliases: Optional[Dict[int, int]] = None,
) -> Optional[str]:
    aliases = aliases or {}
    if len(reference.bones) != len(candidate.bones):
        return "bone count {} != {}".format(len(candidate.bones), len(reference.bones))
    for expected, actual in zip(reference.bones, candidate.bones):
        expected_id = aliases.get(expected.bone_id, expected.bone_id)
        actual_id = aliases.get(actual.bone_id, actual.bone_id)
        if expected_id != actual_id or expected.parent_slot != actual.parent_slot:
            return "bone slot {} has a different global ID or parent".format(expected.slot)
    return None


def merge_active_component_skeletons(
    components: Sequence[Tuple[str, Path, BoneFile, DaeDocument]],
    aliases: Optional[Dict[int, int]] = None,
    tolerance: float = 5e-4,
) -> tuple[BoneFile, Dict[str, List[float]], dict]:
    """Merge component-local bind defaults using actual weighted-bone ownership.

    A bone with geometry influences owns its local bind transform.  Two parts
    may share a weighted bone only when both BONE and DAE transforms agree.
    Unweighted slots fall back to the first component and never manufacture a
    compatibility claim.
    """

    reference = components[0][2]
    for role, _base, candidate, _document in components[1:]:
        difference = topology_difference(reference, candidate, aliases)
        if difference:
            raise FormatError(
                "component {} is not topology-compatible: {}".format(role, difference)
            )

    owners: Dict[int, int] = {}
    active_by_component: List[set[str]] = []
    shared_weighted_bones = 0
    for component_index, (role, _base, skeleton, document) in enumerate(components):
        active = weighted_bone_names(document)
        active_by_component.append(active)
        for name in sorted(active):
            try:
                slot = int(name.removeprefix("bone_"))
            except ValueError as exception:
                raise FormatError("unsupported joint name {}".format(name)) from exception
            if slot < 0 or slot >= len(skeleton.bones) or skeleton.bones[slot].name != name:
                raise FormatError("joint {} does not map to its BONE slot".format(name))
            previous_index = owners.get(slot)
            if previous_index is None:
                owners[slot] = component_index
                continue
            shared_weighted_bones += 1
            previous_role, _previous_base, previous_skeleton, previous_document = components[
                previous_index
            ]
            matrix_error = matrix_max_error(
                previous_document.joint_local_matrices[name],
                document.joint_local_matrices[name],
            )
            transform_error = bone_transform_error(
                previous_skeleton.bones[slot], skeleton.bones[slot]
            )
            if matrix_error > tolerance or transform_error > tolerance:
                raise FormatError(
                    "weighted bone {} conflicts between {} and {} "
                    "(DAE error {}, BONE error {})".format(
                        name, previous_role, role, matrix_error, transform_error
                    )
                )

    bones = []
    joint_local_matrices: Dict[str, List[float]] = {}
    owner_counts = Counter()
    for slot in range(len(reference.bones)):
        owner_index = owners.get(slot, 0)
        role, _base, skeleton, document = components[owner_index]
        source_bone = skeleton.bones[slot]
        reference_bone = reference.bones[slot]
        aliases = aliases or {}
        bones.append(
            replace(
                reference_bone,
                bone_id=aliases.get(reference_bone.bone_id, reference_bone.bone_id),
                translation=source_bone.translation,
                rotation_euler=source_bone.rotation_euler,
                scale=source_bone.scale,
            )
        )
        joint_local_matrices[skeleton.bones[slot].name] = list(
            document.joint_local_matrices[skeleton.bones[slot].name]
        )
        if slot in owners:
            owner_counts[role] += 1

    composite = BoneFile(path=reference.path, bones=bones)
    report = {
        "mode": "weighted_bone_merge",
        "tolerance": tolerance,
        "weighted_bones": len(owners),
        "shared_weighted_bones": shared_weighted_bones,
        "unweighted_fallback_bones": len(reference.bones) - len(owners),
        "weighted_bone_owners": dict(sorted(owner_counts.items())),
        "component_weighted_bones": {
            role: len(active)
            for (role, _base, _skeleton, _document), active in zip(
                components, active_by_component
            )
        },
    }
    return composite, joint_local_matrices, report


def inverse_matrix(matrix: Sequence[float]) -> List[float]:
    if len(matrix) != 16:
        raise FormatError("matrix inverse requires 16 values")
    rows = [
        [float(matrix[row * 4 + column]) for column in range(4)]
        + [1.0 if row == column else 0.0 for column in range(4)]
        for row in range(4)
    ]
    for column in range(4):
        pivot = max(range(column, 4), key=lambda row: abs(rows[row][column]))
        if abs(rows[pivot][column]) <= 1e-12:
            raise FormatError("bind matrix is singular")
        rows[column], rows[pivot] = rows[pivot], rows[column]
        divisor = rows[column][column]
        rows[column] = [value / divisor for value in rows[column]]
        for row in range(4):
            if row == column:
                continue
            factor = rows[row][column]
            rows[row] = [
                value - factor * source
                for value, source in zip(rows[row], rows[column])
            ]
    return [rows[row][column] for row in range(4) for column in range(4, 8)]


def rebind_document(document: DaeDocument, skeleton: BoneFile) -> DaeDocument:
    globals_ = global_bind_matrices(document, skeleton)
    inverse_by_name = {
        bone.name: inverse_matrix(globals_[bone.slot]) for bone in skeleton.bones
    }
    controllers = [
        replace(
            controller,
            inverse_bind_matrices=[
                inverse_by_name[name] for name in controller.joint_names
            ],
        )
        for controller in document.controllers
    ]
    return replace(document, controllers=controllers)


def namespace_document(role: str, index: int, document: DaeDocument) -> DaeDocument:
    prefix = "component_{}_{:02d}".format(role, index)
    controller_ids = {
        controller.controller_id: "{}::{}".format(prefix, controller.controller_id)
        for controller in document.controllers
    }
    material_ids = {
        material_id: "{}::{}".format(prefix, material_id)
        for material_id in document.materials
    }
    image_ids = {
        image_id: "{}::{}".format(prefix, image_id) for image_id in document.images
    }
    controllers = [
        replace(
            controller,
            controller_id=controller_ids[controller.controller_id],
            geometry_id="{}::{}".format(prefix, controller.geometry_id),
        )
        for controller in document.controllers
    ]
    primitives = [
        replace(
            primitive,
            name="{}::{}".format(role, primitive.name),
            controller_id=controller_ids[primitive.controller_id],
            material_id=(
                material_ids[primitive.material_id]
                if primitive.material_id in material_ids
                else None
            ),
        )
        for primitive in document.primitives
    ]
    materials = {
        material_ids[material_id]: replace(
            material,
            material_id=material_ids[material_id],
            name="{}::{}".format(role, material.name),
            image_id=(image_ids[material.image_id] if material.image_id in image_ids else None),
        )
        for material_id, material in document.materials.items()
    }
    images = {image_ids[image_id]: path for image_id, path in document.images.items()}
    return DaeDocument(
        path=document.path,
        controllers=controllers,
        primitives=primitives,
        materials=materials,
        images=images,
        joint_local_matrices=document.joint_local_matrices,
    )


def merge_documents(
    components: Sequence[Tuple[str, Path, BoneFile, DaeDocument]],
    joint_local_matrices: Optional[Dict[str, List[float]]] = None,
) -> DaeDocument:
    reference = components[0][3]
    controllers = []
    primitives = []
    materials = {}
    images = {}
    for index, (role, _base, _skeleton, document) in enumerate(components):
        if joint_local_matrices is None:
            difference = matrix_maps_difference(
                reference.joint_local_matrices, document.joint_local_matrices
            )
            if difference:
                raise FormatError("component {} is not bind-compatible: {}".format(role, difference))
        namespaced = namespace_document(role, index, document)
        controllers.extend(namespaced.controllers)
        primitives.extend(namespaced.primitives)
        materials.update(namespaced.materials)
        images.update(namespaced.images)
    return DaeDocument(
        path=reference.path,
        controllers=controllers,
        primitives=primitives,
        materials=materials,
        images=images,
        joint_local_matrices=(
            reference.joint_local_matrices
            if joint_local_matrices is None
            else joint_local_matrices
        ),
    )


def drop_index_degenerate_triangles(document: DaeDocument) -> int:
    dropped = 0
    for primitive in document.primitives:
        retained = []
        for offset in range(0, len(primitive.indices), 3):
            triangle = primitive.indices[offset : offset + 3]
            if len(set(triangle)) < 3:
                dropped += 1
            else:
                retained.extend(triangle)
        primitive.indices = retained
    return dropped


def geometry_report(document: DaeDocument, dropped_degenerate_triangles: int) -> dict:
    positions = [position for primitive in document.primitives for position in primitive.positions]
    return {
        "mesh_primitives": len(document.primitives),
        "vertices": len(positions),
        "triangles": sum(len(primitive.indices) // 3 for primitive in document.primitives),
        "dropped_degenerate_triangles": dropped_degenerate_triangles,
        "materials": len(document.materials),
        "bounds_min": [min(position[axis] for position in positions) for axis in range(3)],
        "bounds_max": [max(position[axis] for position in positions) for axis in range(3)],
    }


def animation_layer(name: str) -> str:
    if "__brow__" in name:
        return "facial_brow"
    if "__eye__" in name:
        return "facial_eye"
    if "__mouth__" in name:
        return "facial_mouth"
    if name.endswith("_skirt"):
        return "skirt"
    return "body"


def relative_path(path: Path, parent: Path) -> str:
    return Path(os.path.relpath(path.resolve(), parent.resolve())).as_posix()


def command_build(args: argparse.Namespace) -> int:
    if args.fps <= 0 or args.samples_per_frame <= 0 or args.unit_scale <= 0:
        raise FormatError("fps, samples-per-frame, and unit-scale must be positive")
    specifications = [parse_component(value) for value in args.component]
    roles = [role for role, _path in specifications]
    if len(roles) != len(set(roles)):
        raise FormatError("component roles must be unique")
    excluded_component_meshes = [
        parse_component_mesh(value) for value in args.exclude_mesh
    ]
    retained_component_mesh_islands = [
        parse_component_mesh_islands(value)
        for value in getattr(args, "keep_mesh_islands", [])
    ]
    unknown_exclusion_roles = sorted(
        {role for role, _mesh in excluded_component_meshes} - set(roles)
    )
    if unknown_exclusion_roles:
        raise FormatError(
            "excluded mesh roles are not assembled components: {}".format(
                ", ".join(unknown_exclusion_roles)
            )
        )
    unknown_island_roles = sorted(
        {role for role, _mesh, _islands in retained_component_mesh_islands}
        - set(roles)
    )
    if unknown_island_roles:
        raise FormatError(
            "mesh-island roles are not assembled components: {}".format(
                ", ".join(unknown_island_roles)
            )
        )
    excluded_by_role: Dict[str, set[str]] = {}
    for role, mesh in excluded_component_meshes:
        excluded_by_role.setdefault(role, set()).add(mesh)
    islands_by_role: Dict[str, Dict[str, tuple[int, ...]]] = {}
    for role, mesh, islands in retained_component_mesh_islands:
        role_selections = islands_by_role.setdefault(role, {})
        if mesh in role_selections:
            raise FormatError(
                "mesh-island selection is duplicated for {}={}".format(role, mesh)
            )
        role_selections[mesh] = islands
    components = []
    for role, base in specifications:
        bone_path = base.with_suffix(".bone")
        dae_path = base.with_suffix(".dae")
        skeleton = BoneFile.read(bone_path)
        document = read_dae(dae_path, skeleton, args.flip_v)
        document = exclude_document_meshes(
            document, excluded_by_role.get(role, set())
        )
        document = keep_document_mesh_islands(
            document, islands_by_role.get(role, {})
        )
        components.append((role, base, skeleton, document))

    aliases = parse_bone_aliases(args.bone_alias)
    skeleton = components[0][2]
    skeleton_resolution = {"mode": "exact", "bone_count": len(skeleton.bones)}
    if args.merge_active_skeletons:
        skeleton, joint_matrices, skeleton_resolution = merge_active_component_skeletons(
            components, aliases
        )
        merged = rebind_document(
            merge_documents(components, joint_matrices), skeleton
        )
    else:
        for role, _base, candidate, _document in components[1:]:
            difference = skeleton_difference(skeleton, candidate)
            if difference:
                raise FormatError("component {} is not skeleton-compatible: {}".format(role, difference))
        merged = merge_documents(components)
    dropped_degenerate_triangles = drop_index_degenerate_triangles(merged)
    bind_validation = validate_bind_pose(merged, skeleton)

    builder = GlbBuilder()
    material_indices, material_modes = build_materials(builder, merged, args.alpha_mode)
    bone_nodes, _skin_indices = build_scene(
        builder, merged, skeleton, material_indices, args.unit_scale
    )
    mot_paths = [args.mot] + list(args.additional_mot)
    animation_reports = []
    for mot_path in mot_paths:
        bound_mot, binding = bind_mot_to_skeleton(
            MotFile.read(mot_path), skeleton, aliases, args.allow_partial_animation
        )
        stats = build_animation(
            builder,
            bound_mot,
            skeleton,
            merged,
            bone_nodes,
            args.fps,
            args.samples_per_frame,
            args.unit_scale,
        )
        animation_reports.append({"name": mot_path.stem, **binding, **stats})

    component_extras = [
        {
            "role": role,
            "sourceDae": str(base.with_suffix(".dae").resolve()),
            "sourceBone": str(base.with_suffix(".bone").resolve()),
        }
        for role, base, _skeleton, _document in components
    ]
    builder.document["extras"] = {
        "character": args.character,
        "components": component_extras,
        "excludedComponentMeshes": [
            {"role": role, "mesh": mesh}
            for role, mesh in sorted(set(excluded_component_meshes))
        ],
        "retainedComponentMeshIslands": [
            {"role": role, "mesh": mesh, "islands": list(islands)}
            for role, mesh, islands in sorted(
                set(retained_component_mesh_islands)
            )
        ],
        "sourceMots": [str(path.resolve()) for path in mot_paths],
        "unitScale": args.unit_scale,
        "uvVFlipped": args.flip_v,
    }
    builder.write(args.output)
    glb_validation = inspect_glb(args.output)
    geometry = geometry_report(merged, dropped_degenerate_triangles)
    report = {
        "schema": "loveplus-character-assembly-report-v1",
        "output": str(args.output.resolve()),
        "character": args.character,
        "component_count": len(components),
        "components": component_extras,
        "excluded_component_meshes": [
            {"role": role, "mesh": mesh}
            for role, mesh in sorted(set(excluded_component_meshes))
        ],
        "retained_component_mesh_islands": [
            {"role": role, "mesh": mesh, "islands": list(islands)}
            for role, mesh, islands in sorted(
                set(retained_component_mesh_islands)
            )
        ],
        "skeleton": {"bones": len(skeleton.bones)},
        "skeleton_resolution": skeleton_resolution,
        "geometry": geometry,
        "alpha_mode": args.alpha_mode,
        "material_alpha_modes": material_modes,
        "animations": animation_reports,
        "bind_validation": bind_validation,
        "glb_validation": glb_validation,
    }
    if args.report:
        write_json(args.report, report)
    if args.manifest:
        manifest_parent = args.manifest.parent
        clip_layers = [animation_layer(path.stem) for path in mot_paths]
        manifest = {
            "schema": "loveplus-assembled-character-v1",
            "character": args.character,
            "glb": relative_path(args.output, manifest_parent),
            "components": [
                {
                    "role": role,
                    "dae": relative_path(base.with_suffix(".dae"), manifest_parent),
                    "bone": relative_path(base.with_suffix(".bone"), manifest_parent),
                }
                for role, base, _skeleton, _document in components
            ],
            "excluded_component_meshes": [
                {"role": role, "mesh": mesh}
                for role, mesh in sorted(set(excluded_component_meshes))
            ],
            "retained_component_mesh_islands": [
                {"role": role, "mesh": mesh, "islands": list(islands)}
                for role, mesh, islands in sorted(
                    set(retained_component_mesh_islands)
                )
            ],
            "skeleton": {
                "bone_count": len(skeleton.bones),
                "global_bone_ids": [bone.bone_id for bone in skeleton.bones],
                "bone_id_aliases": {
                    str(source): target for source, target in sorted(aliases.items())
                },
            },
            "skeleton_resolution": skeleton_resolution,
            "layer_order": [
                "body",
                "lower_body",
                "upper_body",
                "skirt",
                "hand_pose",
                "facial_brow",
                "facial_eye",
                "facial_mouth",
            ],
            "clip_count": len(mot_paths),
            "clip_counts_by_layer": dict(sorted(Counter(clip_layers).items())),
            "clips": [
                {
                    "name": path.stem,
                    "layer": layer,
                    "source": relative_path(path, manifest_parent),
                }
                for path, layer in zip(mot_paths, clip_layers)
            ],
            "geometry": geometry,
        }
        write_json(args.manifest, manifest)
    print(
        "OK\t{}\tcomponents={}\tbones={}\tmeshes={}\tvertices={}\ttriangles={}\tanimations={}".format(
            args.output,
            len(components),
            len(skeleton.bones),
            geometry["mesh_primitives"],
            geometry["vertices"],
            geometry["triangles"],
            len(animation_reports),
        )
    )
    return 0


def build_argument_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    build = subparsers.add_parser("build", help="assemble compatible components")
    build.add_argument(
        "--component", action="append", required=True, help="ROLE=DAE_OR_BASENAME"
    )
    build.add_argument(
        "--exclude-mesh",
        action="append",
        default=[],
        help="exclude one source primitive from a component as ROLE=MESH_NAME",
    )
    build.add_argument(
        "--keep-mesh-islands",
        action="append",
        default=[],
        help=(
            "retain selected disconnected triangle islands from one source "
            "primitive as ROLE=MESH_NAME:INDEX[,INDEX...]"
        ),
    )
    build.add_argument("--character", default="manaka")
    build.add_argument("--mot", type=Path, required=True)
    build.add_argument("--additional-mot", type=Path, action="append", default=[])
    build.add_argument("--bone-alias", action="append", default=[])
    build.add_argument("--allow-partial-animation", action="store_true")
    build.add_argument(
        "--merge-active-skeletons",
        action="store_true",
        help=(
            "merge topology-identical component bind defaults by actual positive-weight "
            "bone ownership and rebuild inverse-bind matrices"
        ),
    )
    build.add_argument("--fps", type=float, default=30.0)
    build.add_argument("--samples-per-frame", type=int, default=1)
    build.add_argument("--unit-scale", type=float, default=0.01)
    build.add_argument(
        "--alpha-mode", choices=("AUTO", "OPAQUE", "MASK", "BLEND"), default="AUTO"
    )
    uv_group = build.add_mutually_exclusive_group()
    uv_group.add_argument("--flip-v", dest="flip_v", action="store_true")
    uv_group.add_argument("--keep-v", dest="flip_v", action="store_false")
    build.add_argument("--output", type=Path, required=True)
    build.add_argument("--report", type=Path)
    build.add_argument("--manifest", type=Path)
    build.set_defaults(func=command_build, flip_v=True)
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
