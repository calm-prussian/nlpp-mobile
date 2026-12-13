#!/usr/bin/env python3
"""Export a LovePlus+ DAE model, BONE skeleton, and MOT animation to GLB.

The existing model conversion produces a useful COLLADA file containing mesh
attributes, materials, joint weights, and inverse bind matrices.  This tool
combines that data with the decoded BONE/MOT formats and emits a self-contained
glTF 2.0 binary suitable for standard desktop and mobile viewers.

MOT Hermite curves are baked at a configurable number of samples per original
game frame.  The default (one sample per frame) exactly preserves poses at the
integer frames used by the game while remaining compatible with glTF's normal
linear TRS animation channels.
"""

from __future__ import annotations

import argparse
import json
import math
import mimetypes
import struct
import sys
import urllib.parse
import xml.etree.ElementTree as ET
import zlib
from dataclasses import dataclass, replace
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Sequence, Tuple

if __package__:
    from .LovePlusMotParser import (
        Bone, BoneFile, FormatError, MotFile, apply_channels, collada_gltf_euler_to_quaternion,
    )
else:
    from LovePlusMotParser import (
        Bone, BoneFile, FormatError, MotFile, apply_channels, collada_gltf_euler_to_quaternion,
    )


NS_URI = "http://www.collada.org/2005/11/COLLADASchema"
NS = {"c": NS_URI}

ARRAY_BUFFER = 34962
ELEMENT_ARRAY_BUFFER = 34963
BYTE = 5120
UNSIGNED_BYTE = 5121
SHORT = 5122
UNSIGNED_SHORT = 5123
UNSIGNED_INT = 5125
FLOAT = 5126


def strip_ref(value: str) -> str:
    return value[1:] if value.startswith("#") else value


def local_name(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def parse_float_text(value: Optional[str], label: str) -> List[float]:
    if value is None:
        raise FormatError("missing {}".format(label))
    try:
        result = [float(item) for item in value.split()]
    except ValueError as exception:
        raise FormatError("invalid float in {}: {}".format(label, exception))
    if not all(math.isfinite(item) for item in result):
        raise FormatError("non-finite value in {}".format(label))
    return result


def parse_int_text(value: Optional[str], label: str) -> List[int]:
    if value is None:
        raise FormatError("missing {}".format(label))
    try:
        return [int(item) for item in value.split()]
    except ValueError as exception:
        raise FormatError("invalid integer in {}: {}".format(label, exception))


def vector_min_max(values: Sequence[Sequence[float]]) -> Tuple[List[float], List[float]]:
    if not values:
        raise FormatError("cannot calculate bounds of an empty vector array")
    width = len(values[0])
    return (
        [min(vector[index] for vector in values) for index in range(width)],
        [max(vector[index] for vector in values) for index in range(width)],
    )


def flatten(values: Iterable[Sequence[float]]) -> List[float]:
    return [component for vector in values for component in vector]


@dataclass
class FloatSource:
    source_id: str
    values: List[Tuple[float, ...]]
    stride: int


@dataclass
class SkinController:
    controller_id: str
    geometry_id: str
    joint_names: List[str]
    inverse_bind_matrices: List[List[float]]
    vertex_joints: List[Tuple[int, ...]]
    vertex_weights: List[Tuple[float, ...]]


@dataclass
class MeshPrimitive:
    name: str
    controller_id: Optional[str]
    positions: List[Tuple[float, float, float]]
    normals: List[Tuple[float, float, float]]
    texcoords: List[Tuple[float, float]]
    texcoords1: List[Tuple[float, float]]
    joints: List[Tuple[int, int, int, int]]
    weights: List[Tuple[float, float, float, float]]
    indices: List[int]
    material_id: Optional[str]


@dataclass
class DaeMaterial:
    material_id: str
    name: str
    image_id: Optional[str]
    base_color: List[float]


@dataclass
class DaeDocument:
    path: Path
    controllers: List[SkinController]
    primitives: List[MeshPrimitive]
    materials: Dict[str, DaeMaterial]
    images: Dict[str, Path]
    joint_local_matrices: Dict[str, List[float]]


def read_float_source(parent: ET.Element, source_id: str) -> FloatSource:
    source = next(
        (item for item in parent.findall("c:source", NS) if item.attrib.get("id") == source_id),
        None,
    )
    if source is None:
        raise FormatError("DAE source {} was not found".format(source_id))
    float_array = source.find("c:float_array", NS)
    accessor = source.find("c:technique_common/c:accessor", NS)
    if float_array is None or accessor is None:
        raise FormatError("DAE source {} is not a float accessor".format(source_id))
    scalars = parse_float_text(float_array.text, "DAE source {}".format(source_id))
    stride = int(accessor.attrib.get("stride", "1"))
    count = int(accessor.attrib["count"])
    offset = int(accessor.attrib.get("offset", "0"))
    if stride <= 0 or offset < 0 or offset + count * stride > len(scalars):
        raise FormatError("DAE source {} accessor exceeds its array".format(source_id))
    values = [
        tuple(scalars[offset + index * stride : offset + (index + 1) * stride])
        for index in range(count)
    ]
    return FloatSource(source_id, values, stride)


def read_name_source(parent: ET.Element, source_id: str) -> List[str]:
    source = next(
        (item for item in parent.findall("c:source", NS) if item.attrib.get("id") == source_id),
        None,
    )
    if source is None:
        raise FormatError("DAE name source {} was not found".format(source_id))
    array = source.find("c:Name_array", NS)
    accessor = source.find("c:technique_common/c:accessor", NS)
    if array is None or accessor is None or array.text is None:
        raise FormatError("DAE source {} is not a name accessor".format(source_id))
    names = array.text.split()
    count = int(accessor.attrib["count"])
    if len(names) != count:
        raise FormatError(
            "DAE source {} has {} names, expected {}".format(source_id, len(names), count)
        )
    return names


def parse_controller(element: ET.Element) -> SkinController:
    controller_id = element.attrib["id"]
    skin = element.find("c:skin", NS)
    if skin is None:
        raise FormatError("controller {} is not a skin".format(controller_id))
    geometry_id = strip_ref(skin.attrib["source"])

    bind_shape = parse_float_text(
        skin.findtext("c:bind_shape_matrix", namespaces=NS),
        "{} bind shape matrix".format(controller_id),
    )
    identity = [1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0]
    if len(bind_shape) != 16 or max(abs(a - b) for a, b in zip(bind_shape, identity)) > 1e-6:
        raise FormatError("controller {} uses a non-identity bind shape".format(controller_id))

    joints_element = skin.find("c:joints", NS)
    if joints_element is None:
        raise FormatError("controller {} has no joints block".format(controller_id))
    joint_inputs = {item.attrib["semantic"]: item for item in joints_element.findall("c:input", NS)}
    if "JOINT" not in joint_inputs or "INV_BIND_MATRIX" not in joint_inputs:
        raise FormatError("controller {} lacks joint or inverse bind input".format(controller_id))
    joint_names = read_name_source(skin, strip_ref(joint_inputs["JOINT"].attrib["source"]))
    inverse_source = read_float_source(
        skin, strip_ref(joint_inputs["INV_BIND_MATRIX"].attrib["source"])
    )
    if inverse_source.stride != 16 or len(inverse_source.values) != len(joint_names):
        raise FormatError("controller {} has invalid inverse bind matrices".format(controller_id))

    vertex_weights_element = skin.find("c:vertex_weights", NS)
    if vertex_weights_element is None:
        raise FormatError("controller {} has no vertex weights".format(controller_id))
    inputs = {
        item.attrib["semantic"]: item for item in vertex_weights_element.findall("c:input", NS)
    }
    if "JOINT" not in inputs or "WEIGHT" not in inputs:
        raise FormatError("controller {} lacks vertex joint or weight input".format(controller_id))
    stride = max(int(item.attrib["offset"]) for item in inputs.values()) + 1
    joint_offset = int(inputs["JOINT"].attrib["offset"])
    weight_offset = int(inputs["WEIGHT"].attrib["offset"])
    weight_source = read_float_source(skin, strip_ref(inputs["WEIGHT"].attrib["source"]))
    if weight_source.stride != 1:
        raise FormatError("controller {} weight source is not scalar".format(controller_id))
    scalar_weights = [value[0] for value in weight_source.values]
    counts = parse_int_text(
        vertex_weights_element.findtext("c:vcount", namespaces=NS),
        "{} influence counts".format(controller_id),
    )
    packed = parse_int_text(
        vertex_weights_element.findtext("c:v", namespaces=NS),
        "{} influences".format(controller_id),
    )
    expected_vertices = int(vertex_weights_element.attrib["count"])
    if len(counts) != expected_vertices or sum(counts) * stride != len(packed):
        raise FormatError("controller {} influence array has the wrong size".format(controller_id))

    vertex_joints: List[Tuple[int, ...]] = []
    vertex_weights: List[Tuple[float, ...]] = []
    cursor = 0
    for vertex_index, influence_count in enumerate(counts):
        influences = []
        for influence_index in range(influence_count):
            base = cursor + influence_index * stride
            joint = packed[base + joint_offset]
            weight_index = packed[base + weight_offset]
            if not 0 <= joint < len(joint_names):
                raise FormatError(
                    "controller {} vertex {} uses joint {} of {}".format(
                        controller_id, vertex_index, joint, len(joint_names)
                    )
                )
            if not 0 <= weight_index < len(scalar_weights):
                raise FormatError(
                    "controller {} vertex {} uses weight {} of {}".format(
                        controller_id, vertex_index, weight_index, len(scalar_weights)
                    )
                )
            influences.append((joint, scalar_weights[weight_index]))
        cursor += influence_count * stride
        influences.sort(key=lambda item: item[1], reverse=True)
        influences = influences[:4]
        total = sum(weight for _joint, weight in influences)
        # A small group of moving-background models has a one-joint skin whose
        # exported weights are all zero. The game treats those vertices as
        # rigidly attached to the root joint.
        normalized = (
            [(0, 1.0)]
            if total <= 0.0
            else [
                (joint if weight > 0.0 else 0, weight / total)
                for joint, weight in influences
            ]
        )
        while len(normalized) < 4:
            normalized.append((0, 0.0))
        vertex_joints.append(tuple(joint for joint, _weight in normalized))
        vertex_weights.append(tuple(weight for _joint, weight in normalized))

    return SkinController(
        controller_id=controller_id,
        geometry_id=geometry_id,
        joint_names=joint_names,
        inverse_bind_matrices=[list(value) for value in inverse_source.values],
        vertex_joints=vertex_joints,
        vertex_weights=vertex_weights,
    )


def parse_materials(root: ET.Element, dae_path: Path) -> Tuple[Dict[str, DaeMaterial], Dict[str, Path]]:
    images: Dict[str, Path] = {}
    for image in root.findall("c:library_images/c:image", NS):
        image_id = image.attrib["id"]
        init_from = image.findtext("c:init_from", namespaces=NS)
        if not init_from:
            continue
        decoded = urllib.parse.unquote(init_from)
        if decoded.startswith("file://"):
            decoded = decoded[7:]
        image_path = Path(decoded)
        if not image_path.is_absolute():
            image_path = dae_path.parent / image_path
        images[image_id] = image_path.resolve()

    effects: Dict[str, Tuple[Optional[str], List[float]]] = {}
    for effect in root.findall("c:library_effects/c:effect", NS):
        surfaces: Dict[str, str] = {}
        samplers: Dict[str, str] = {}
        for parameter in effect.findall("c:profile_COMMON/c:newparam", NS):
            sid = parameter.attrib.get("sid", "")
            surface_image = parameter.findtext("c:surface/c:init_from", namespaces=NS)
            sampler_surface = parameter.findtext("c:sampler2D/c:source", namespaces=NS)
            if surface_image:
                surfaces[sid] = surface_image
            if sampler_surface:
                samplers[sid] = sampler_surface
        diffuse = effect.find("c:profile_COMMON/c:technique/*/c:diffuse", NS)
        image_id: Optional[str] = None
        base_color = [1.0, 1.0, 1.0, 1.0]
        if diffuse is not None:
            texture = diffuse.find("c:texture", NS)
            color = diffuse.findtext("c:color", namespaces=NS)
            if texture is not None:
                sampler_sid = texture.attrib.get("texture", "")
                surface_sid = samplers.get(sampler_sid)
                image_id = surfaces.get(surface_sid or "")
            elif color:
                values = parse_float_text(color, "{} diffuse color".format(effect.attrib["id"]))
                if len(values) in (3, 4):
                    base_color = values + ([1.0] if len(values) == 3 else [])
        effects[effect.attrib["id"]] = (image_id, base_color)

    materials: Dict[str, DaeMaterial] = {}
    for material in root.findall("c:library_materials/c:material", NS):
        instance = material.find("c:instance_effect", NS)
        effect_id = strip_ref(instance.attrib["url"]) if instance is not None else ""
        image_id, base_color = effects.get(effect_id, (None, [1.0, 1.0, 1.0, 1.0]))
        materials[material.attrib["id"]] = DaeMaterial(
            material_id=material.attrib["id"],
            name=material.attrib.get("name", material.attrib["id"]),
            image_id=image_id,
            base_color=base_color,
        )
    return materials, images


def parse_mesh_primitive(
    geometry: ET.Element,
    controller: Optional[SkinController],
    material_bindings: Dict[str, str],
    flip_v: bool,
) -> MeshPrimitive:
    mesh = geometry.find("c:mesh", NS)
    if mesh is None:
        raise FormatError("geometry {} has no mesh".format(geometry.attrib["id"]))
    primitive_elements = [
        child for child in list(mesh) if local_name(child.tag) in ("triangles", "polylist")
    ]
    if len(primitive_elements) != 1 or local_name(primitive_elements[0].tag) != "triangles":
        raise FormatError(
            "geometry {} must contain exactly one triangles primitive".format(
                geometry.attrib["id"]
            )
        )
    triangles = primitive_elements[0]
    inputs = triangles.findall("c:input", NS)
    if not inputs:
        raise FormatError("geometry {} triangles have no inputs".format(geometry.attrib["id"]))
    index_stride = max(int(item.attrib.get("offset", "0")) for item in inputs) + 1

    semantic_inputs: Dict[str, ET.Element] = {}
    for item in inputs:
        semantic = item.attrib["semantic"]
        if semantic == "TEXCOORD" and item.attrib.get("set", "0") != "0":
            continue
        semantic_inputs[semantic] = item
    if not all(name in semantic_inputs for name in ("VERTEX", "NORMAL", "TEXCOORD")):
        raise FormatError(
            "geometry {} needs VERTEX, NORMAL, and TEXCOORD inputs".format(
                geometry.attrib["id"]
            )
        )

    vertices_id = strip_ref(semantic_inputs["VERTEX"].attrib["source"])
    vertices = next(
        (item for item in mesh.findall("c:vertices", NS) if item.attrib.get("id") == vertices_id),
        None,
    )
    if vertices is None:
        raise FormatError("geometry {} vertices source is missing".format(geometry.attrib["id"]))
    position_input = next(
        (item for item in vertices.findall("c:input", NS) if item.attrib.get("semantic") == "POSITION"),
        None,
    )
    if position_input is None:
        raise FormatError("geometry {} vertices have no position".format(geometry.attrib["id"]))

    positions_source = read_float_source(mesh, strip_ref(position_input.attrib["source"]))
    normals_source = read_float_source(
        mesh, strip_ref(semantic_inputs["NORMAL"].attrib["source"])
    )
    texcoords_source = read_float_source(
        mesh, strip_ref(semantic_inputs["TEXCOORD"].attrib["source"])
    )
    if positions_source.stride < 3 or normals_source.stride < 3 or texcoords_source.stride < 2:
        raise FormatError("geometry {} has a short attribute stride".format(geometry.attrib["id"]))
    if controller is not None and len(controller.vertex_joints) != len(positions_source.values):
        raise FormatError(
            "geometry {} has {} positions but {} skin vertices".format(
                geometry.attrib["id"],
                len(positions_source.values),
                len(controller.vertex_joints),
            )
        )

    packed_indices = parse_int_text(
        triangles.findtext("c:p", namespaces=NS),
        "{} triangle indices".format(geometry.attrib["id"]),
    )
    triangle_count = int(triangles.attrib["count"])
    if len(packed_indices) != triangle_count * 3 * index_stride:
        raise FormatError("geometry {} index count is inconsistent".format(geometry.attrib["id"]))
    offsets = {
        semantic: int(item.attrib.get("offset", "0")) for semantic, item in semantic_inputs.items()
    }

    output_positions: List[Tuple[float, float, float]] = []
    output_normals: List[Tuple[float, float, float]] = []
    output_texcoords: List[Tuple[float, float]] = []
    output_joints: List[Tuple[int, int, int, int]] = []
    output_weights: List[Tuple[float, float, float, float]] = []
    output_indices: List[int] = []
    vertex_map: Dict[Tuple[int, int, int], int] = {}

    for corner in range(triangle_count * 3):
        base = corner * index_stride
        position_index = packed_indices[base + offsets["VERTEX"]]
        normal_index = packed_indices[base + offsets["NORMAL"]]
        texcoord_index = packed_indices[base + offsets["TEXCOORD"]]
        key = (position_index, normal_index, texcoord_index)
        output_index = vertex_map.get(key)
        if output_index is None:
            if not 0 <= position_index < len(positions_source.values):
                raise FormatError("geometry {} position index is out of range".format(geometry.attrib["id"]))
            if not 0 <= normal_index < len(normals_source.values):
                raise FormatError("geometry {} normal index is out of range".format(geometry.attrib["id"]))
            if not 0 <= texcoord_index < len(texcoords_source.values):
                raise FormatError("geometry {} texcoord index is out of range".format(geometry.attrib["id"]))
            position = positions_source.values[position_index]
            normal = normals_source.values[normal_index]
            texcoord = texcoords_source.values[texcoord_index]
            output_index = len(output_positions)
            vertex_map[key] = output_index
            output_positions.append((position[0], position[1], position[2]))
            output_normals.append((normal[0], normal[1], normal[2]))
            output_texcoords.append(
                (texcoord[0], 1.0 - texcoord[1] if flip_v else texcoord[1])
            )
            if controller is not None:
                output_joints.append(tuple(controller.vertex_joints[position_index]))
                output_weights.append(tuple(controller.vertex_weights[position_index]))
        output_indices.append(output_index)

    material_symbol = triangles.attrib.get("material")
    material_id = material_bindings.get(material_symbol or "")
    return MeshPrimitive(
        name=geometry.attrib.get("name", geometry.attrib["id"]),
        controller_id=controller.controller_id if controller is not None else None,
        positions=output_positions,
        normals=output_normals,
        texcoords=output_texcoords,
        texcoords1=[],
        joints=output_joints,
        weights=output_weights,
        indices=output_indices,
        material_id=material_id,
    )


def read_dae(path: Path, skeleton: BoneFile, flip_v: bool) -> DaeDocument:
    root = ET.parse(path).getroot()
    if local_name(root.tag) != "COLLADA":
        raise FormatError("not a COLLADA document: {}".format(path))
    materials, images = parse_materials(root, path)
    joint_local_matrices: Dict[str, List[float]] = {}
    for node in root.findall(".//c:node[@type='JOINT']", NS):
        name = node.attrib.get("name") or node.attrib.get("sid")
        if not name:
            raise FormatError("DAE joint node has no name or sid")
        matrix = parse_float_text(
            node.findtext("c:matrix", namespaces=NS),
            "DAE joint {} matrix".format(name),
        )
        if len(matrix) != 16:
            raise FormatError("DAE joint {} matrix does not have 16 values".format(name))
        joint_local_matrices[name] = matrix
    controllers = [
        parse_controller(element)
        for element in root.findall("c:library_controllers/c:controller", NS)
    ]
    skeleton_names = {bone.name for bone in skeleton.bones}
    for controller in controllers:
        unknown = sorted(set(controller.joint_names) - skeleton_names)
        if unknown:
            raise FormatError(
                "controller {} references joints absent from BONE: {}".format(
                    controller.controller_id, unknown[:20]
                )
            )

    geometries = {
        item.attrib["id"]: item for item in root.findall("c:library_geometries/c:geometry", NS)
    }
    instance_bindings: Dict[str, Dict[str, str]] = {}
    for instance in root.findall(".//c:instance_controller", NS):
        controller_id = strip_ref(instance.attrib["url"])
        bindings = {
            item.attrib["symbol"]: strip_ref(item.attrib["target"])
            for item in instance.findall(
                "c:bind_material/c:technique_common/c:instance_material", NS
            )
        }
        previous = instance_bindings.get(controller_id)
        if previous is not None and previous != bindings:
            raise FormatError("controller {} has conflicting material bindings".format(controller_id))
        instance_bindings[controller_id] = bindings

    geometry_bindings: Dict[str, Dict[str, str]] = {}
    for instance in root.findall(".//c:instance_geometry", NS):
        geometry_id = strip_ref(instance.attrib["url"])
        bindings = {
            item.attrib["symbol"]: strip_ref(item.attrib["target"])
            for item in instance.findall(
                "c:bind_material/c:technique_common/c:instance_material", NS
            )
        }
        previous = geometry_bindings.get(geometry_id)
        if previous is not None and previous != bindings:
            raise FormatError("geometry {} has conflicting material bindings".format(geometry_id))
        geometry_bindings[geometry_id] = bindings

    primitives: List[MeshPrimitive] = []
    controlled_geometry_ids = {controller.geometry_id for controller in controllers}
    for controller in controllers:
        geometry = geometries.get(controller.geometry_id)
        if geometry is None:
            raise FormatError(
                "controller {} geometry {} is missing".format(
                    controller.controller_id, controller.geometry_id
                )
            )
        primitives.append(
            parse_mesh_primitive(
                geometry,
                controller,
                instance_bindings.get(controller.controller_id, {}),
                flip_v,
            )
        )
    for geometry_id, geometry in geometries.items():
        if geometry_id in controlled_geometry_ids:
            continue
        primitives.append(
            parse_mesh_primitive(
                geometry,
                None,
                geometry_bindings.get(geometry_id, {}),
                flip_v,
            )
        )
    if not primitives:
        raise FormatError("DAE contains no renderable geometry")
    missing_joint_nodes = sorted(
        {name for controller in controllers for name in controller.joint_names}
        - set(joint_local_matrices)
    )
    if missing_joint_nodes:
        raise FormatError("DAE visual scene is missing joints {}".format(missing_joint_nodes[:20]))
    return DaeDocument(
        path,
        controllers,
        primitives,
        materials,
        images,
        joint_local_matrices,
    )


class GlbBuilder:
    def __init__(self) -> None:
        self.binary = bytearray()
        self.document: dict = {
            "asset": {
                "version": "2.0",
                "generator": "LovePlusGltfExporter.py",
            },
            "bufferViews": [],
            "accessors": [],
        }

    def align(self, alignment: int = 4) -> None:
        while len(self.binary) % alignment:
            self.binary.append(0)

    def add_buffer_view(self, data: bytes, target: Optional[int] = None) -> int:
        self.align(4)
        offset = len(self.binary)
        self.binary.extend(data)
        view = {"buffer": 0, "byteOffset": offset, "byteLength": len(data)}
        if target is not None:
            view["target"] = target
        views = self.document["bufferViews"]
        views.append(view)
        return len(views) - 1

    def add_accessor(
        self,
        view: int,
        component_type: int,
        count: int,
        accessor_type: str,
        minimum: Optional[Sequence[float]] = None,
        maximum: Optional[Sequence[float]] = None,
    ) -> int:
        accessor = {
            "bufferView": view,
            "componentType": component_type,
            "count": count,
            "type": accessor_type,
        }
        if minimum is not None:
            accessor["min"] = list(minimum)
        if maximum is not None:
            accessor["max"] = list(maximum)
        accessors = self.document["accessors"]
        accessors.append(accessor)
        return len(accessors) - 1

    def add_float_vectors(
        self,
        values: Sequence[Sequence[float]],
        accessor_type: str,
        target: Optional[int] = ARRAY_BUFFER,
        include_bounds: bool = False,
    ) -> int:
        flat = flatten(values)
        data = struct.pack("<{}f".format(len(flat)), *flat)
        view = self.add_buffer_view(data, target)
        minimum = maximum = None
        if include_bounds:
            minimum, maximum = vector_min_max(values)
        return self.add_accessor(view, FLOAT, len(values), accessor_type, minimum, maximum)

    def add_float_scalars(
        self, values: Sequence[float], target: Optional[int] = None, include_bounds: bool = False
    ) -> int:
        data = struct.pack("<{}f".format(len(values)), *values)
        view = self.add_buffer_view(data, target)
        minimum = [min(values)] if include_bounds else None
        maximum = [max(values)] if include_bounds else None
        return self.add_accessor(view, FLOAT, len(values), "SCALAR", minimum, maximum)

    def add_joint_vectors(self, values: Sequence[Sequence[int]], maximum_joint: int) -> int:
        flat = [component for vector in values for component in vector]
        if maximum_joint <= 255:
            data = bytes(flat)
            component_type = UNSIGNED_BYTE
        elif maximum_joint <= 65535:
            data = struct.pack("<{}H".format(len(flat)), *flat)
            component_type = UNSIGNED_SHORT
        else:
            raise FormatError("skin has more than 65536 joint indices")
        view = self.add_buffer_view(data, ARRAY_BUFFER)
        return self.add_accessor(view, component_type, len(values), "VEC4")

    def add_indices(self, values: Sequence[int]) -> int:
        maximum = max(values)
        if maximum <= 65535:
            data = struct.pack("<{}H".format(len(values)), *values)
            component_type = UNSIGNED_SHORT
        else:
            data = struct.pack("<{}I".format(len(values)), *values)
            component_type = UNSIGNED_INT
        view = self.add_buffer_view(data, ELEMENT_ARRAY_BUFFER)
        return self.add_accessor(
            view, component_type, len(values), "SCALAR", [min(values)], [maximum]
        )

    def write(self, path: Path) -> None:
        self.align(4)
        self.document["buffers"] = [{"byteLength": len(self.binary)}]
        json_bytes = json.dumps(
            self.document, ensure_ascii=False, separators=(",", ":")
        ).encode("utf-8")
        while len(json_bytes) % 4:
            json_bytes += b" "
        binary_bytes = bytes(self.binary)
        while len(binary_bytes) % 4:
            binary_bytes += b"\0"
        total_length = 12 + 8 + len(json_bytes) + 8 + len(binary_bytes)
        path.parent.mkdir(parents=True, exist_ok=True)
        with path.open("wb") as output:
            output.write(struct.pack("<4sII", b"glTF", 2, total_length))
            output.write(struct.pack("<I4s", len(json_bytes), b"JSON"))
            output.write(json_bytes)
            output.write(struct.pack("<I4s", len(binary_bytes), b"BIN\0"))
            output.write(binary_bytes)


def matrix_multiply(left: Sequence[float], right: Sequence[float]) -> List[float]:
    return [
        sum(left[row * 4 + inner] * right[inner * 4 + column] for inner in range(4))
        for row in range(4)
        for column in range(4)
    ]


def quaternion_matrix(quaternion: Sequence[float]) -> List[float]:
    x, y, z, w = quaternion
    return [
        1.0 - 2.0 * (y * y + z * z),
        2.0 * (x * y - z * w),
        2.0 * (x * z + y * w),
        0.0,
        2.0 * (x * y + z * w),
        1.0 - 2.0 * (x * x + z * z),
        2.0 * (y * z - x * w),
        0.0,
        2.0 * (x * z - y * w),
        2.0 * (y * z + x * w),
        1.0 - 2.0 * (x * x + y * y),
        0.0,
        0.0,
        0.0,
        0.0,
        1.0,
    ]


def transform_matrix(
    translation: Sequence[float], rotation_euler: Sequence[float], scale: Sequence[float]
) -> List[float]:
    matrix = quaternion_matrix(collada_gltf_euler_to_quaternion(rotation_euler))
    for row in range(3):
        matrix[row * 4 + 0] *= scale[0]
        matrix[row * 4 + 1] *= scale[1]
        matrix[row * 4 + 2] *= scale[2]
        matrix[row * 4 + 3] = translation[row]
    return matrix


def dae_bind_transform(dae: DaeDocument, bone: Bone) -> dict:
    matrix = dae.joint_local_matrices[bone.name]
    scale = [
        math.sqrt(sum(matrix[row * 4 + column] ** 2 for row in range(3)))
        for column in range(3)
    ]
    if any(value <= 0.0 or not math.isfinite(value) for value in scale):
        raise FormatError("DAE joint {} has an invalid local scale".format(bone.name))
    return {
        "translation": [matrix[3], matrix[7], matrix[11]],
        "rotation_euler_radians": list(bone.rotation_euler),
        "scale": scale,
    }


def global_bind_matrices(dae: DaeDocument, skeleton: BoneFile) -> List[List[float]]:
    result: List[List[float]] = []
    for bone in skeleton.bones:
        local = dae.joint_local_matrices[bone.name]
        if bone.parent_slot < 0:
            result.append(local)
        else:
            if bone.parent_slot >= bone.slot:
                raise FormatError(
                    "BONE parent slot {} must precede child {} for export".format(
                        bone.parent_slot, bone.slot
                    )
                )
            result.append(matrix_multiply(result[bone.parent_slot], local))
    return result


def matrix_identity_error(matrix: Sequence[float]) -> float:
    return max(
        abs(value - (1.0 if row == column else 0.0))
        for row in range(4)
        for column, value in enumerate(matrix[row * 4 : row * 4 + 4])
    )


def validate_bind_pose(dae: DaeDocument, skeleton: BoneFile) -> dict:
    globals_ = global_bind_matrices(dae, skeleton)
    bone_by_name = {bone.name: bone for bone in skeleton.bones}
    max_inverse_bind_error = 0.0
    max_weight_sum_error = 0.0
    for controller in dae.controllers:
        for name, inverse_bind in zip(
            controller.joint_names, controller.inverse_bind_matrices
        ):
            bone = bone_by_name[name]
            product = matrix_multiply(globals_[bone.slot], inverse_bind)
            max_inverse_bind_error = max(
                max_inverse_bind_error, matrix_identity_error(product)
            )
        for weights in controller.vertex_weights:
            max_weight_sum_error = max(
                max_weight_sum_error, abs(sum(weights) - 1.0)
            )
    if max_inverse_bind_error > 5e-4:
        raise FormatError(
            "DAE inverse bind matrices disagree with BONE transforms; max error {}".format(
                max_inverse_bind_error
            )
        )
    return {
        "max_inverse_bind_identity_error": max_inverse_bind_error,
        "max_weight_sum_error": max_weight_sum_error,
    }


def normalize_quaternion(quaternion: Sequence[float]) -> List[float]:
    length = math.sqrt(sum(value * value for value in quaternion))
    if not math.isfinite(length) or length <= 0.0:
        raise FormatError("animation produced an invalid quaternion")
    return [value / length for value in quaternion]


def png_alpha_mode(path: Path) -> str:
    """Return the least expensive glTF alpha mode that preserves a PNG."""

    data = path.read_bytes()
    if not data.startswith(b"\x89PNG\r\n\x1a\n"):
        raise FormatError("not a PNG image: {}".format(path))
    offset = 8
    header = None
    compressed = bytearray()
    transparency = None
    while offset + 12 <= len(data):
        length = struct.unpack_from(">I", data, offset)[0]
        chunk_type = data[offset + 4 : offset + 8]
        chunk = data[offset + 8 : offset + 8 + length]
        if offset + 12 + length > len(data):
            raise FormatError("truncated PNG chunk in {}".format(path))
        offset += 12 + length
        if chunk_type == b"IHDR":
            header = struct.unpack(">IIBBBBB", chunk)
        elif chunk_type == b"IDAT":
            compressed.extend(chunk)
        elif chunk_type == b"tRNS":
            transparency = bytes(chunk)
        elif chunk_type == b"IEND":
            break
    if header is None:
        raise FormatError("PNG has no IHDR: {}".format(path))

    width, height, bit_depth, color_type, compression, filter_method, interlace = header
    if compression != 0 or filter_method != 0:
        raise FormatError("unsupported PNG compression/filter method: {}".format(path))
    if color_type in (0, 2):
        return "MASK" if transparency is not None else "OPAQUE"
    if color_type == 3:
        if transparency is None or all(value == 255 for value in transparency):
            return "OPAQUE"
        return "BLEND" if any(value not in (0, 255) for value in transparency) else "MASK"
    if color_type not in (4, 6):
        return "BLEND"
    if bit_depth != 8 or interlace != 0:
        # Extracted LovePlus textures are non-interlaced RGBA8.  Conservatively
        # retain blending for any other alpha-bearing PNG variant.
        return "BLEND"

    bytes_per_pixel = 2 if color_type == 4 else 4
    alpha_component = 1 if color_type == 4 else 3
    stride = width * bytes_per_pixel
    raw = zlib.decompress(bytes(compressed))
    expected = height * (stride + 1)
    if len(raw) != expected:
        raise FormatError(
            "PNG scanline size mismatch for {}: expected {}, got {}".format(
                path, expected, len(raw)
            )
        )
    previous = bytearray(stride)
    position = 0
    saw_transparent = False
    saw_partial = False
    for _row_index in range(height):
        filter_type = raw[position]
        position += 1
        row = bytearray(raw[position : position + stride])
        position += stride
        for index in range(stride):
            left = row[index - bytes_per_pixel] if index >= bytes_per_pixel else 0
            above = previous[index]
            upper_left = previous[index - bytes_per_pixel] if index >= bytes_per_pixel else 0
            if filter_type == 1:
                row[index] = (row[index] + left) & 0xFF
            elif filter_type == 2:
                row[index] = (row[index] + above) & 0xFF
            elif filter_type == 3:
                row[index] = (row[index] + ((left + above) // 2)) & 0xFF
            elif filter_type == 4:
                estimate = left + above - upper_left
                left_distance = abs(estimate - left)
                above_distance = abs(estimate - above)
                upper_left_distance = abs(estimate - upper_left)
                predictor = (
                    left
                    if left_distance <= above_distance and left_distance <= upper_left_distance
                    else above
                    if above_distance <= upper_left_distance
                    else upper_left
                )
                row[index] = (row[index] + predictor) & 0xFF
            elif filter_type != 0:
                raise FormatError("unknown PNG filter {} in {}".format(filter_type, path))
        for alpha in row[alpha_component::bytes_per_pixel]:
            if alpha != 255:
                saw_transparent = True
                if alpha != 0:
                    saw_partial = True
        previous = row
    if saw_partial:
        return "BLEND"
    if saw_transparent:
        return "MASK"
    return "OPAQUE"


def build_materials(
    builder: GlbBuilder,
    dae: DaeDocument,
    alpha_mode: str,
) -> Tuple[Dict[str, int], Dict[str, str]]:
    referenced_materials = {
        primitive.material_id for primitive in dae.primitives if primitive.material_id
    }
    referenced_images = {
        dae.materials[material_id].image_id
        for material_id in referenced_materials
        if material_id in dae.materials and dae.materials[material_id].image_id
    }

    image_indices: Dict[str, int] = {}
    texture_indices: Dict[str, int] = {}
    if referenced_images:
        builder.document["images"] = []
        builder.document["textures"] = []
        builder.document["samplers"] = [
            {
                "magFilter": 9729,
                "minFilter": 9987,
                "wrapS": 10497,
                "wrapT": 10497,
            }
        ]
    for image_id in sorted(referenced_images):
        image_path = dae.images.get(image_id)
        if image_path is None or not image_path.is_file():
            raise FormatError("DAE image {} was not found on disk".format(image_id))
        mime_type, _encoding = mimetypes.guess_type(str(image_path))
        if mime_type not in ("image/png", "image/jpeg"):
            raise FormatError("unsupported glTF image type: {}".format(image_path))
        view = builder.add_buffer_view(image_path.read_bytes())
        image_index = len(builder.document["images"])
        builder.document["images"].append(
            {"name": image_path.stem, "bufferView": view, "mimeType": mime_type}
        )
        texture_index = len(builder.document["textures"])
        builder.document["textures"].append(
            {"name": image_path.stem, "sampler": 0, "source": image_index}
        )
        image_indices[image_id] = image_index
        texture_indices[image_id] = texture_index

    builder.document["materials"] = []
    material_indices: Dict[str, int] = {}
    material_modes: Dict[str, str] = {}
    auto_alpha_by_image_id: Dict[str, str] = {}
    for material_id in sorted(referenced_materials):
        source = dae.materials.get(material_id)
        if source is None:
            raise FormatError("DAE material {} is not defined".format(material_id))
        pbr = {
            "baseColorFactor": source.base_color,
            "metallicFactor": 0.0,
            "roughnessFactor": 1.0,
        }
        if source.image_id in texture_indices:
            pbr["baseColorTexture"] = {"index": texture_indices[source.image_id]}
        material = {
            "name": source.name,
            "pbrMetallicRoughness": pbr,
            "doubleSided": True,
        }
        resolved_alpha_mode = alpha_mode
        if resolved_alpha_mode == "AUTO":
            if source.base_color[3] < 1.0:
                resolved_alpha_mode = "BLEND"
            elif source.image_id is None:
                resolved_alpha_mode = "OPAQUE"
            else:
                image_path = dae.images.get(source.image_id)
                if image_path is None:
                    raise FormatError("DAE image {} is not defined".format(source.image_id))
                if source.image_id not in auto_alpha_by_image_id:
                    mime_type, _encoding = mimetypes.guess_type(str(image_path))
                    auto_alpha_by_image_id[source.image_id] = (
                        png_alpha_mode(image_path) if mime_type == "image/png" else "OPAQUE"
                    )
                resolved_alpha_mode = auto_alpha_by_image_id[source.image_id]
        material_modes[source.name] = resolved_alpha_mode
        if resolved_alpha_mode != "OPAQUE":
            material["alphaMode"] = resolved_alpha_mode
            if resolved_alpha_mode == "MASK":
                material["alphaCutoff"] = 0.5
        material_indices[material_id] = len(builder.document["materials"])
        builder.document["materials"].append(material)
    return material_indices, material_modes


def transpose_matrix(matrix: Sequence[float]) -> List[float]:
    return [matrix[row * 4 + column] for column in range(4) for row in range(4)]


def build_scene(
    builder: GlbBuilder,
    dae: DaeDocument,
    skeleton: BoneFile,
    material_indices: Dict[str, int],
    unit_scale: float,
) -> Tuple[Dict[int, int], Dict[str, int]]:
    nodes: List[dict] = []
    scene_roots: List[int] = []
    bone_nodes: Dict[int, int] = {}
    scene_bones = skeleton.bones if dae.controllers else []
    for bone in scene_bones:
        bind_transform = dae_bind_transform(dae, bone)
        node = {
            "name": bone.name,
            "translation": [
                value * unit_scale for value in bind_transform["translation"]
            ],
            "rotation": normalize_quaternion(
                collada_gltf_euler_to_quaternion(bone.rotation_euler)
            ),
            "scale": bind_transform["scale"],
            "extras": {
                "globalBoneId": bone.bone_id,
                "boneSlot": bone.slot,
            },
        }
        bone_nodes[bone.slot] = len(nodes)
        nodes.append(node)
    for bone in scene_bones:
        node_index = bone_nodes[bone.slot]
        if bone.parent_slot < 0:
            scene_roots.append(node_index)
        else:
            parent_node = nodes[bone_nodes[bone.parent_slot]]
            parent_node.setdefault("children", []).append(node_index)

    builder.document["meshes"] = []
    builder.document["skins"] = []
    skin_indices: Dict[str, int] = {}
    bone_by_name = {bone.name: bone for bone in skeleton.bones}
    for controller in dae.controllers:
        matrices = []
        for source_matrix in controller.inverse_bind_matrices:
            matrix = list(source_matrix)
            matrix[3] *= unit_scale
            matrix[7] *= unit_scale
            matrix[11] *= unit_scale
            matrices.append(transpose_matrix(matrix))
        inverse_accessor = builder.add_float_vectors(matrices, "MAT4", target=None)
        skin_index = len(builder.document["skins"])
        skin_indices[controller.controller_id] = skin_index
        skin = {
            "name": controller.controller_id,
            "joints": [bone_nodes[bone_by_name[name].slot] for name in controller.joint_names],
            "inverseBindMatrices": inverse_accessor,
        }
        root_joint = next(
            (
                bone_nodes[bone_by_name[name].slot]
                for name in controller.joint_names
                if bone_by_name[name].parent_slot < 0
            ),
            None,
        )
        if root_joint is not None:
            skin["skeleton"] = root_joint
        builder.document["skins"].append(skin)

    for primitive in dae.primitives:
        position_accessor = builder.add_float_vectors(
            [
                tuple(component * unit_scale for component in position)
                for position in primitive.positions
            ],
            "VEC3",
            include_bounds=True,
        )
        normal_accessor = builder.add_float_vectors(primitive.normals, "VEC3")
        texcoord_accessor = builder.add_float_vectors(primitive.texcoords, "VEC2")
        index_accessor = builder.add_indices(primitive.indices)
        attributes = {
            "POSITION": position_accessor,
            "NORMAL": normal_accessor,
            "TEXCOORD_0": texcoord_accessor,
        }
        if primitive.texcoords1:
            if len(primitive.texcoords1) != len(primitive.positions):
                raise FormatError(
                    "primitive {} secondary UV count differs from its vertices".format(
                        primitive.name
                    )
                )
            attributes["TEXCOORD_1"] = builder.add_float_vectors(
                primitive.texcoords1, "VEC2"
            )
        if primitive.controller_id is not None:
            attributes["JOINTS_0"] = builder.add_joint_vectors(
                primitive.joints,
                max(component for vector in primitive.joints for component in vector),
            )
            attributes["WEIGHTS_0"] = builder.add_float_vectors(
                primitive.weights, "VEC4"
            )
        gltf_primitive = {
            "attributes": attributes,
            "indices": index_accessor,
            "mode": 4,
        }
        if primitive.material_id in material_indices:
            gltf_primitive["material"] = material_indices[primitive.material_id]
        mesh_index = len(builder.document["meshes"])
        builder.document["meshes"].append(
            {"name": primitive.name, "primitives": [gltf_primitive]}
        )
        mesh_node = len(nodes)
        mesh_node_document = {
            "name": "{}_node".format(primitive.name),
            "mesh": mesh_index,
        }
        if primitive.controller_id is not None:
            mesh_node_document["skin"] = skin_indices[primitive.controller_id]
        nodes.append(mesh_node_document)
        scene_roots.append(mesh_node)

    builder.document["nodes"] = nodes
    builder.document["scenes"] = [{"name": "LovePlus Scene", "nodes": scene_roots}]
    builder.document["scene"] = 0
    return bone_nodes, skin_indices


def track_sample_transforms(
    mot: MotFile,
    skeleton: BoneFile,
    dae: DaeDocument,
    samples_per_frame: int,
) -> Tuple[List[float], Dict[int, List[dict]]]:
    ticks = mot.frame_count * samples_per_frame
    frames = [index / samples_per_frame for index in range(ticks + 1)]
    results: Dict[int, List[dict]] = {}
    bone_by_id = skeleton.by_id
    for track in mot.tracks:
        if not track.frames:
            continue
        bone = bone_by_id[track.bone_id]
        samples = []
        previous_quaternion: Optional[List[float]] = None
        bind_transform = dae_bind_transform(dae, bone)
        for frame in frames:
            transform = {
                "translation": list(bind_transform["translation"]),
                "rotation_euler_radians": list(bone.rotation_euler),
                "scale": list(bind_transform["scale"]),
            }
            apply_channels(transform, track.evaluate_channels(frame))
            quaternion = normalize_quaternion(
                collada_gltf_euler_to_quaternion(transform["rotation_euler_radians"])
            )
            if previous_quaternion is not None and sum(
                a * b for a, b in zip(previous_quaternion, quaternion)
            ) < 0.0:
                quaternion = [-value for value in quaternion]
            previous_quaternion = quaternion
            samples.append(
                {
                    "translation": transform["translation"],
                    "rotation": quaternion,
                    "scale": transform["scale"],
                }
            )
        results[bone.slot] = samples
    return frames, results


def build_animation(
    builder: GlbBuilder,
    mot: MotFile,
    skeleton: BoneFile,
    dae: DaeDocument,
    bone_nodes: Dict[int, int],
    fps: float,
    samples_per_frame: int,
    unit_scale: float,
) -> dict:
    mot.validate_skeleton(skeleton)
    frames, samples_by_slot = track_sample_transforms(
        mot, skeleton, dae, samples_per_frame
    )
    times = [frame / fps for frame in frames]
    time_accessor = builder.add_float_scalars(times, include_bounds=True)
    animation = {
        "name": mot.path.stem,
        "samplers": [],
        "channels": [],
        "extras": {
            "sourceDurationFrames": mot.frame_count,
            "sourceFrameRate": fps,
            "samplesPerSourceFrame": samples_per_frame,
        },
    }
    track_by_slot = {skeleton.by_id[track.bone_id].slot: track for track in mot.tracks}
    for slot in sorted(samples_by_slot):
        track = track_by_slot[slot]
        groups = set()
        for channel in track.channel_names:
            if channel.startswith("translation_"):
                groups.add("translation")
            elif channel.startswith("rotation_"):
                groups.add("rotation")
            elif channel.startswith("scale_"):
                groups.add("scale")
        samples = samples_by_slot[slot]
        for path in ("translation", "rotation", "scale"):
            if path not in groups:
                continue
            values = [sample[path] for sample in samples]
            if path == "translation":
                values = [
                    [component * unit_scale for component in value]
                    for value in values
                ]
            accessor = builder.add_float_vectors(
                values, "VEC4" if path == "rotation" else "VEC3", target=None
            )
            sampler_index = len(animation["samplers"])
            animation["samplers"].append(
                {"input": time_accessor, "output": accessor, "interpolation": "LINEAR"}
            )
            animation["channels"].append(
                {
                    "sampler": sampler_index,
                    "target": {"node": bone_nodes[slot], "path": path},
                }
            )
    builder.document.setdefault("animations", []).append(animation)
    return {
        "sample_count": len(times),
        "duration_seconds": times[-1] if times else 0.0,
        "animated_nodes": len(samples_by_slot),
        "animation_channels": len(animation["channels"]),
    }


def inspect_glb(path: Path) -> dict:
    data = path.read_bytes()
    if len(data) < 28:
        raise FormatError("GLB is too short")
    magic, version, declared_length = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF" or version != 2 or declared_length != len(data):
        raise FormatError("GLB header is invalid")
    json_length, json_type = struct.unpack_from("<I4s", data, 12)
    if json_type != b"JSON":
        raise FormatError("GLB first chunk is not JSON")
    json_start = 20
    json_end = json_start + json_length
    document = json.loads(data[json_start:json_end].decode("utf-8"))
    binary_length, binary_type = struct.unpack_from("<I4s", data, json_end)
    if binary_type != b"BIN\0" or json_end + 8 + binary_length != len(data):
        raise FormatError("GLB binary chunk is invalid")
    buffer_length = document["buffers"][0]["byteLength"]
    if buffer_length > binary_length or binary_length - buffer_length > 3:
        raise FormatError("GLB buffer length does not match binary chunk")
    for index, view in enumerate(document.get("bufferViews", [])):
        end = view.get("byteOffset", 0) + view["byteLength"]
        if end > buffer_length:
            raise FormatError("GLB bufferView {} exceeds the buffer".format(index))
    return {
        "file_bytes": len(data),
        "json_chunk_bytes": json_length,
        "binary_chunk_bytes": binary_length,
        "nodes": len(document.get("nodes", [])),
        "meshes": len(document.get("meshes", [])),
        "skins": len(document.get("skins", [])),
        "materials": len(document.get("materials", [])),
        "images": len(document.get("images", [])),
        "animations": len(document.get("animations", [])),
        "animation_channels": sum(
            len(animation.get("channels", []))
            for animation in document.get("animations", [])
        ),
    }


def write_json(path: Path, value: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8", newline="\n") as output:
        json.dump(value, output, ensure_ascii=False, indent=2)
        output.write("\n")


def parse_bone_aliases(values: Sequence[str]) -> Dict[int, int]:
    aliases: Dict[int, int] = {}
    for value in values:
        source_text, separator, target_text = value.partition(":")
        if not separator:
            raise FormatError("invalid --bone-alias {!r}; expected SOURCE:TARGET".format(value))
        try:
            source = int(source_text, 0)
            target = int(target_text, 0)
        except ValueError as exception:
            raise FormatError("invalid --bone-alias {!r}: {}".format(value, exception))
        if source < 0 or target < 0:
            raise FormatError("bone aliases must use non-negative global bone IDs")
        if source in aliases and aliases[source] != target:
            raise FormatError("conflicting aliases for global bone ID {}".format(source))
        aliases[source] = target
    return aliases


def bind_mot_to_skeleton(
    mot: MotFile,
    skeleton: BoneFile,
    aliases: Dict[int, int],
    allow_partial: bool,
) -> Tuple[MotFile, dict]:
    remapped_tracks = [
        replace(track, bone_id=aliases.get(track.bone_id, track.bone_id))
        for track in mot.tracks
    ]
    remapped_mot = MotFile(
        path=mot.path,
        flags=mot.flags,
        frame_count=mot.frame_count,
        curve_values=mot.curve_values,
        linear_values=mot.linear_values,
        tracks=remapped_tracks,
    )
    duplicate_ids = sorted(
        bone_id
        for bone_id in {track.bone_id for track in remapped_tracks}
        if sum(track.bone_id == bone_id for track in remapped_tracks) > 1
    )
    if duplicate_ids:
        raise FormatError(
            "bone aliasing creates duplicate tracks for global bone IDs {} in {}".format(
                duplicate_ids, mot.path
            )
        )
    missing_tracks = [
        track for track in remapped_tracks if track.bone_id not in skeleton.by_id
    ]
    if missing_tracks and not allow_partial:
        remapped_mot.validate_skeleton(skeleton)
    if missing_tracks:
        remapped_mot = replace(
            remapped_mot,
            tracks=[track for track in remapped_tracks if track.bone_id in skeleton.by_id],
        )
    remapped_mot.validate_skeleton(skeleton)
    applied_aliases = sorted(
        {
            (track.bone_id, aliases[track.bone_id])
            for track in mot.tracks
            if track.bone_id in aliases
        }
    )
    return remapped_mot, {
        "source": str(mot.path.resolve()),
        "source_tracks": len(mot.tracks),
        "bound_tracks": len(remapped_mot.tracks),
        "skipped_tracks": len(missing_tracks),
        "skipped_global_bone_ids": sorted({track.bone_id for track in missing_tracks}),
        "applied_bone_aliases": [
            {"source_global_bone_id": source, "target_global_bone_id": target}
            for source, target in applied_aliases
        ],
    }


def command_export(args: argparse.Namespace) -> int:
    if args.fps <= 0:
        raise FormatError("--fps must be positive")
    if args.samples_per_frame <= 0:
        raise FormatError("--samples-per-frame must be positive")
    if args.unit_scale <= 0:
        raise FormatError("--unit-scale must be positive")
    skeleton = BoneFile.read(args.bone)
    aliases = parse_bone_aliases(args.bone_alias)
    source_mot_paths = [args.mot] + list(args.additional_mot)
    bound_mots: List[MotFile] = []
    animation_bindings: List[dict] = []
    for mot_path in source_mot_paths:
        bound_mot, binding = bind_mot_to_skeleton(
            MotFile.read(mot_path), skeleton, aliases, args.allow_partial_animation
        )
        bound_mots.append(bound_mot)
        animation_bindings.append(binding)
    dae = read_dae(args.dae, skeleton, args.flip_v)
    bind_validation = validate_bind_pose(dae, skeleton)

    builder = GlbBuilder()
    material_indices, material_modes = build_materials(builder, dae, args.alpha_mode)
    bone_nodes, _skin_indices = build_scene(
        builder, dae, skeleton, material_indices, args.unit_scale
    )
    animation_stats = [
        {
            "name": mot.path.stem,
            "source": str(mot.path.resolve()),
            **build_animation(
                builder,
                mot,
                skeleton,
                dae,
                bone_nodes,
                args.fps,
                args.samples_per_frame,
                args.unit_scale,
            ),
        }
        for mot in bound_mots
    ]
    builder.document["extras"] = {
        "sourceDae": str(args.dae.resolve()),
        "sourceBone": str(args.bone.resolve()),
        "sourceMot": str(args.mot.resolve()),
        "sourceMots": [str(path.resolve()) for path in source_mot_paths],
        "unitScale": args.unit_scale,
        "uvVFlipped": args.flip_v,
    }
    builder.write(args.output)
    glb_validation = inspect_glb(args.output)

    total_vertices = sum(len(primitive.positions) for primitive in dae.primitives)
    total_triangles = sum(len(primitive.indices) // 3 for primitive in dae.primitives)
    report = {
        "output": str(args.output.resolve()),
        "sources": {
            "dae": str(args.dae.resolve()),
            "bone": str(args.bone.resolve()),
            "mot": str(args.mot.resolve()),
            "mots": [str(path.resolve()) for path in source_mot_paths],
        },
        "model": {
            "bones": len(skeleton.bones),
            "mesh_primitives": len(dae.primitives),
            "vertices": total_vertices,
            "triangles": total_triangles,
            "unit_scale": args.unit_scale,
            "flip_v": args.flip_v,
            "alpha_mode": args.alpha_mode,
            "material_alpha_modes": material_modes,
        },
        "animation": animation_stats[0],
        "animations": animation_stats,
        "animation_binding": animation_bindings[0],
        "animation_bindings": animation_bindings,
        "bind_validation": bind_validation,
        "glb_validation": glb_validation,
    }
    if args.report:
        write_json(args.report, report)
    print(
        "OK\t{}\tbones={}\tmeshes={}\tvertices={}\ttriangles={}\tchannels={}\tseconds={:.3f}".format(
            args.output,
            len(skeleton.bones),
            len(dae.primitives),
            total_vertices,
            total_triangles,
            sum(item["animation_channels"] for item in animation_stats),
            max((item["duration_seconds"] for item in animation_stats), default=0.0),
        )
    )
    print(
        "BIND_OK\tmax_inverse_error={:.9g}\tmax_weight_error={:.9g}".format(
            bind_validation["max_inverse_bind_identity_error"],
            bind_validation["max_weight_sum_error"],
        )
    )
    print(
        "GLB_OK\tbytes={}\timages={}\tanimations={}".format(
            glb_validation["file_bytes"],
            glb_validation["images"],
            glb_validation["animations"],
        )
    )
    return 0


def build_argument_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="Combine LovePlus+ DAE, BONE, and MOT assets into glTF 2.0 GLB."
    )
    parser.add_argument("--dae", type=Path, required=True, help="skinned DAE model")
    parser.add_argument("--bone", type=Path, required=True, help="matching BONE skeleton")
    parser.add_argument("--mot", type=Path, required=True, help="MOT animation")
    parser.add_argument(
        "--additional-mot",
        type=Path,
        action="append",
        default=[],
        help="additional MOT clip to embed; may be repeated",
    )
    parser.add_argument(
        "--bone-alias",
        action="append",
        default=[],
        metavar="SOURCE:TARGET",
        help="remap a MOT global bone ID to this model's ID; may be repeated",
    )
    parser.add_argument("-o", "--output", type=Path, required=True, help="output .glb")
    parser.add_argument("--report", type=Path, help="optional validation report JSON")
    parser.add_argument(
        "--fps",
        type=float,
        default=30.0,
        help="source frame rate used to convert MOT frames to seconds (default: 30)",
    )
    parser.add_argument(
        "--samples-per-frame",
        type=int,
        default=1,
        help="baked samples per source frame (default: 1)",
    )
    parser.add_argument(
        "--unit-scale",
        type=float,
        default=0.01,
        help="scene-root scale from game units to meters (default: 0.01)",
    )
    uv_group = parser.add_mutually_exclusive_group()
    uv_group.add_argument(
        "--flip-v",
        dest="flip_v",
        action="store_true",
        help="replace texture V with 1-V (the LovePlus default)",
    )
    uv_group.add_argument(
        "--keep-v",
        dest="flip_v",
        action="store_false",
        help="preserve DAE texture V for format investigation",
    )
    parser.add_argument(
        "--alpha-mode",
        choices=("AUTO", "OPAQUE", "MASK", "BLEND"),
        default="AUTO",
        help="glTF alpha mode for converted materials (default: AUTO from texture alpha)",
    )
    parser.add_argument(
        "--allow-partial-animation",
        action="store_true",
        help="skip MOT tracks whose global bone IDs are absent from this BONE model",
    )
    parser.set_defaults(func=command_export, flip_v=True)
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_argument_parser()
    args = parser.parse_args(argv)
    try:
        return args.func(args)
    except (OSError, ET.ParseError, FormatError, struct.error, ValueError) as exception:
        parser.error(str(exception))
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
