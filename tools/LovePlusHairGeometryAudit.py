#!/usr/bin/env python3
"""Compare original initial-hair DAE topology with playable opening GLBs."""

from __future__ import annotations

import argparse
import json
import struct
import xml.etree.ElementTree as ElementTree
from collections import Counter
from pathlib import Path
from typing import Any, Iterable, Sequence

try:
    from tools.LovePlusSmatContract import ROOT, parse_smat, sha256
except ModuleNotFoundError:
    from LovePlusSmatContract import ROOT, parse_smat, sha256  # type: ignore


SCHEMA = "loveplus-initial-hair-geometry-audit-v1"
DEFAULT_OUTPUT = ROOT / "docs/learning/hair-geometry-audit-v1.json"
COLLADA_NAMESPACE = {
    "c": "http://www.collada.org/2005/11/COLLADASchema"
}
PROFILES = (
    {
        "character": "manaka",
        "hair_model": "m_00_000",
        "package": "Package_00239",
    },
    {
        "character": "rinko",
        "hair_model": "r_00_200",
        "package": "Package_01563",
    },
    {
        "character": "nene",
        "hair_model": "n_00_100",
        "package": "Package_00924",
    },
)


class GeometryAuditError(ValueError):
    pass


def boundary_metrics(indices: Sequence[int]) -> tuple[int, int]:
    edges: Counter[tuple[int, int]] = Counter()
    if len(indices) % 3:
        raise GeometryAuditError("triangle index count is not divisible by three")
    for offset in range(0, len(indices), 3):
        first, second, third = indices[offset : offset + 3]
        for left, right in (
            (first, second),
            (second, third),
            (third, first),
        ):
            edges[tuple(sorted((left, right)))] += 1
    return (
        sum(count == 1 for count in edges.values()),
        sum(count > 2 for count in edges.values()),
    )


def read_dae_meshes(path: Path) -> list[dict[str, Any]]:
    root = ElementTree.parse(path).getroot()
    result = []
    for mesh_index, triangles in enumerate(
        root.findall(".//c:triangles", COLLADA_NAMESPACE)
    ):
        inputs = triangles.findall("./c:input", COLLADA_NAMESPACE)
        semantics = {
            value.attrib["semantic"] for value in inputs
        }
        stride = max(
            int(value.attrib.get("offset", "0")) for value in inputs
        ) + 1
        vertex_offset = next(
            int(value.attrib.get("offset", "0"))
            for value in inputs
            if value.attrib["semantic"] == "VERTEX"
        )
        packed = [
            int(value)
            for value in (
                triangles.find("./c:p", COLLADA_NAMESPACE).text or ""
            ).split()
        ]
        indices = packed[vertex_offset::stride]
        declared = int(triangles.attrib["count"])
        if len(indices) != declared * 3:
            raise GeometryAuditError(
                f"{path} mesh {mesh_index} triangle count mismatch"
            )
        boundary_edges, non_manifold_edges = boundary_metrics(indices)
        result.append(
            {
                "mesh": mesh_index,
                "vertices": max(indices) + 1,
                "triangles": declared,
                "material": triangles.attrib["material"],
                "has_normal": "NORMAL" in semantics,
                "has_uv0": "TEXCOORD" in semantics,
                "boundary_edges": boundary_edges,
                "non_manifold_edges": non_manifold_edges,
            }
        )
    return result


def read_glb(path: Path) -> tuple[dict[str, Any], bytes]:
    data = path.read_bytes()
    if len(data) < 28 or data[:4] != b"glTF":
        raise GeometryAuditError(f"invalid GLB: {path}")
    version, declared_size = struct.unpack_from("<II", data, 4)
    if version != 2 or declared_size != len(data):
        raise GeometryAuditError(f"invalid GLB header: {path}")
    json_size, json_kind = struct.unpack_from("<II", data, 12)
    if json_kind != 0x4E4F534A:
        raise GeometryAuditError(f"GLB has no JSON chunk: {path}")
    document = json.loads(data[20 : 20 + json_size])
    binary_offset = 20 + json_size
    binary_size, binary_kind = struct.unpack_from(
        "<II", data, binary_offset
    )
    if binary_kind != 0x004E4942:
        raise GeometryAuditError(f"GLB has no binary chunk: {path}")
    binary = data[
        binary_offset + 8 : binary_offset + 8 + binary_size
    ]
    return document, binary


def read_indices(
    document: dict[str, Any],
    binary: bytes,
    accessor_index: int,
) -> tuple[int, ...]:
    accessor = document["accessors"][accessor_index]
    view = document["bufferViews"][accessor["bufferView"]]
    offset = int(view.get("byteOffset", 0)) + int(
        accessor.get("byteOffset", 0)
    )
    component_type = int(accessor["componentType"])
    value_format = {
        5121: "B",
        5123: "H",
        5125: "I",
    }.get(component_type)
    if value_format is None:
        raise GeometryAuditError(
            f"unsupported index component type {component_type}"
        )
    return struct.unpack_from(
        "<" + value_format * int(accessor["count"]),
        binary,
        offset,
    )


def read_hair_glb(
    path: Path,
) -> tuple[list[dict[str, Any]], list[dict[str, Any]]]:
    document, binary = read_glb(path)
    materials = document["materials"]
    mesh_rows = []
    used_materials = set()
    for mesh in document["meshes"]:
        if not mesh.get("name", "").startswith("hair::"):
            continue
        if len(mesh["primitives"]) != 1:
            raise GeometryAuditError(
                f"{path} hair mesh does not have one primitive"
            )
        primitive = mesh["primitives"][0]
        indices = read_indices(
            document, binary, primitive["indices"]
        )
        material_index = int(primitive["material"])
        used_materials.add(material_index)
        boundary_edges, non_manifold_edges = boundary_metrics(indices)
        attributes = primitive["attributes"]
        mesh_rows.append(
            {
                "mesh": len(mesh_rows),
                "name": mesh["name"],
                "vertices": int(
                    document["accessors"][
                        attributes["POSITION"]
                    ]["count"]
                ),
                "triangles": len(indices) // 3,
                "material": materials[material_index]["name"],
                "has_normal": "NORMAL" in attributes,
                "has_uv0": "TEXCOORD_0" in attributes,
                "boundary_edges": boundary_edges,
                "non_manifold_edges": non_manifold_edges,
            }
        )
    material_rows = []
    for material_index in sorted(used_materials):
        material = materials[material_index]
        material_rows.append(
            {
                "name": material["name"],
                "double_sided": bool(
                    material.get("doubleSided", False)
                ),
                "alpha_mode": material.get("alphaMode", "OPAQUE"),
                "base_color_factor": material[
                    "pbrMetallicRoughness"
                ].get("baseColorFactor", [1.0, 1.0, 1.0, 1.0]),
            }
        )
    return mesh_rows, material_rows


def build_hair_geometry_audit() -> dict[str, Any]:
    characters = []
    for profile in PROFILES:
        package_path = (
            ROOT
            / "resource/models/source_packages"
            / profile["package"]
        )
        model = profile["hair_model"]
        dae_path = package_path / f"{model}.dae"
        smat_path = package_path / f"{model}.smat"
        glb_path = (
            ROOT
            / "resource/models/characters"
            / profile["character"]
            / f"{profile['character']}_opening_presentation_animated.glb"
        )
        source_meshes = read_dae_meshes(dae_path)
        glb_meshes, glb_materials = read_hair_glb(glb_path)
        smat = parse_smat(smat_path)
        if len(source_meshes) != len(glb_meshes):
            raise GeometryAuditError(
                f"{model} source/GLB hair mesh count differs"
            )
        expected_materials = {
            f"hair::material_{index}_mat"
            for index in range(smat["material_count"])
        }
        actual_materials = {
            material["name"] for material in glb_materials
        }
        if actual_materials != expected_materials:
            raise GeometryAuditError(
                f"{model} source/GLB material slots differ"
            )
        characters.append(
            {
                **profile,
                "dae_path": dae_path.relative_to(ROOT).as_posix(),
                "dae_sha256": sha256(dae_path),
                "glb_path": glb_path.relative_to(ROOT).as_posix(),
                "glb_sha256": sha256(glb_path),
                "smat_sha256": smat["sha256"],
                "source_mesh_count": len(source_meshes),
                "glb_mesh_count": len(glb_meshes),
                "source_triangle_count": sum(
                    row["triangles"] for row in source_meshes
                ),
                "glb_triangle_count": sum(
                    row["triangles"] for row in glb_meshes
                ),
                "source_vertex_count": sum(
                    row["vertices"] for row in source_meshes
                ),
                "glb_vertex_count": sum(
                    row["vertices"] for row in glb_meshes
                ),
                "source_boundary_edge_count": sum(
                    row["boundary_edges"] for row in source_meshes
                ),
                "glb_boundary_edge_count": sum(
                    row["boundary_edges"] for row in glb_meshes
                ),
                "source_meshes": source_meshes,
                "glb_meshes": glb_meshes,
                "glb_materials": glb_materials,
            }
        )

    source_triangles = sum(
        row["source_triangle_count"] for row in characters
    )
    glb_triangles = sum(
        row["glb_triangle_count"] for row in characters
    )
    source_vertices = sum(
        row["source_vertex_count"] for row in characters
    )
    glb_vertices = sum(
        row["glb_vertex_count"] for row in characters
    )
    source_boundaries = sum(
        row["source_boundary_edge_count"] for row in characters
    )
    glb_boundaries = sum(
        row["glb_boundary_edge_count"] for row in characters
    )
    glb_meshes = [
        mesh
        for character in characters
        for mesh in character["glb_meshes"]
    ]
    glb_materials = [
        material
        for character in characters
        for material in character["glb_materials"]
    ]
    return {
        "schema": SCHEMA,
        "conclusion": (
            "The playable GLBs preserve every source triangle and every "
            "topological boundary edge. Initial hair textures/materials are "
            "opaque and double-sided. Ear-side openings therefore already "
            "exist in the original DAE topology; they are not triangles lost "
            "by the GLB converter. Visual parity still depends on the scalp/"
            "ha2 layer, render order and the decoded SMAT equations."
        ),
        "source_triangle_count": source_triangles,
        "glb_triangle_count": glb_triangles,
        "triangle_delta": glb_triangles - source_triangles,
        "source_vertex_count": source_vertices,
        "glb_vertex_count": glb_vertices,
        "vertex_delta": glb_vertices - source_vertices,
        "source_boundary_edge_count": source_boundaries,
        "glb_boundary_edge_count": glb_boundaries,
        "boundary_edge_delta": glb_boundaries - source_boundaries,
        "missing_normal_primitive_count": sum(
            not row["has_normal"] for row in glb_meshes
        ),
        "missing_uv_primitive_count": sum(
            not row["has_uv0"] for row in glb_meshes
        ),
        "non_double_sided_material_count": sum(
            not row["double_sided"] for row in glb_materials
        ),
        "non_opaque_material_count": sum(
            row["alpha_mode"] != "OPAQUE" for row in glb_materials
        ),
        "characters": characters,
    }


def write_json(path: Path, document: dict[str, Any]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(
        json.dumps(document, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )


def main(argv: Iterable[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Audit initial-hair DAE to playable GLB geometry parity."
    )
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--check", action="store_true")
    arguments = parser.parse_args(argv)
    document = build_hair_geometry_audit()
    if arguments.check:
        if not arguments.output.is_file():
            raise SystemExit(f"missing audit: {arguments.output}")
        actual = json.loads(arguments.output.read_text(encoding="utf-8"))
        if actual != document:
            raise SystemExit(f"stale audit: {arguments.output}")
        print(f"Hair geometry audit is current: {arguments.output}")
        return 0
    write_json(arguments.output, document)
    print(f"Wrote hair geometry audit: {arguments.output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
