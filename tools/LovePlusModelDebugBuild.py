#!/usr/bin/env python3
"""Build the complete unpacked model library for the Android debug player."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import struct
import sys
from concurrent.futures import ProcessPoolExecutor, as_completed
from pathlib import Path
from typing import Any, BinaryIO, Optional, Sequence

from LovePlusGltfExporter import (
    GlbBuilder,
    build_materials,
    build_scene,
    inspect_glb,
    read_dae,
    validate_bind_pose,
)
from LovePlusMotParser import BoneFile, FormatError


ROOT = Path(__file__).resolve().parents[1]
COMPONENT_CATALOG = ROOT / "resource/models/catalog/model_component_catalog.json"
MODEL_SOURCE_ROOT = ROOT / "resource/models/source_packages"
PATCH_IMAGE_ROOT = ROOT / "extracted/patch/Image"
BASELINE_CATALOG = ROOT / "resource/models/runtime/model_debug_catalog_m6.json"
OUTPUT = ROOT / "build/model-debug-all/v2"
CACHE_ROOT = ROOT / "build/model-debug-all/cache"
STORE_FILE_NAME = "model-assets.pack"
STORE_MAGIC = b"LOVEPLUS_MODEL_PACK_V2\n"
SCHEMA = "loveplus-model-debug-catalog-v2"
CACHE_VERSION = 3


class ModelBuildError(ValueError):
    pass


def write_json(path: Path, value: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(
        json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        while True:
            chunk = stream.read(1024 * 1024)
            if not chunk:
                break
            digest.update(chunk)
    return digest.hexdigest()


def cache_paths(cache_root: Path, model: dict[str, Any]) -> tuple[Path, Path]:
    directory = cache_root / model["package"]
    return directory / f"{model['name']}.glb", directory / f"{model['name']}.json"


def apply_auxiliary_texture_changes(
    images: dict[str, Path],
    auxiliary_package: str | None,
    patch_root: Path = PATCH_IMAGE_ROOT,
) -> list[dict[str, str]]:
    """Apply an explicitly resolved native ``tex_change`` package.

    Base and patch archives have independent physical package namespaces.  A
    same-numbered directory in ``extracted/patch`` is therefore not an overlay
    for a base model package.  code.bin only visits ``tex_change`` through the
    auxiliary resource paired with a specific selector/variant.  Callers must
    pass that resolved package; generic component builds deliberately pass no
    auxiliary package and retain the base DAE textures.
    """
    if not auxiliary_package:
        return []
    package = patch_root / auxiliary_package
    index_path = package / "index.yaml.xml"
    if not index_path.is_file() or 'Name="tex_change"' not in index_path.read_text(
        encoding="utf-8"
    ):
        return []
    applied: list[dict[str, str]] = []
    for image_id, source in tuple(images.items()):
        source_name = source.name
        replacement_name = (
            source_name[len("Textures__") :]
            if source_name.startswith("Textures__")
            else source_name
        )
        replacement = package / replacement_name
        if not replacement.is_file():
            continue
        images[image_id] = replacement
        applied.append(
            {
                "image_id": image_id,
                "source": source.as_posix(),
                "replacement": replacement.as_posix(),
            }
        )
    return applied


def source_fingerprint(model: dict[str, Any], source_root: Path) -> str:
    digest = hashlib.sha256()
    digest.update(f"model-debug-cache-v{CACHE_VERSION}".encode("ascii"))
    for key in ("relative_path", "dae_relative_path"):
        path = source_root / model[key]
        stat = path.stat()
        digest.update(path.relative_to(source_root).as_posix().encode("utf-8"))
        digest.update(str(stat.st_size).encode("ascii"))
        digest.update(str(stat.st_mtime_ns).encode("ascii"))
    smes_path = (source_root / model["relative_path"]).with_suffix(".smes")
    if smes_path.is_file():
        stat = smes_path.stat()
        digest.update(smes_path.relative_to(source_root).as_posix().encode("utf-8"))
        digest.update(str(stat.st_size).encode("ascii"))
        digest.update(str(stat.st_mtime_ns).encode("ascii"))
    for path in sorted((source_root / model["package"]).glob("*.png")):
        stat = path.stat()
        digest.update(path.name.encode("utf-8"))
        digest.update(str(stat.st_size).encode("ascii"))
        digest.update(str(stat.st_mtime_ns).encode("ascii"))
    return digest.hexdigest()


def attach_smes_secondary_texcoords(
    dae: Any, smes_path: Path, flip_v: bool
) -> int:
    """Attach the second original SMES UV set discarded by the DAE export.

    The original static environment vertex layout stores one float2 per TEXU
    coordinate set. Ohana's DAE contains UV0 only, so lightmapped materials
    otherwise sample their albedo atlas with lightmap coordinates.
    """
    data = smes_path.read_bytes()
    if len(data) < 12 or data[:4] != b"SMES":
        raise ModelBuildError(f"invalid SMES source: {smes_path}")
    mesh_count = struct.unpack_from("<I", data, 8)[0]
    if mesh_count != len(dae.primitives):
        raise ModelBuildError(
            f"SMES/DAE primitive count differs: {smes_path}"
        )

    records: dict[int, tuple[int, int, int, int, int, list[int]]] = {}
    for mesh_index in range(mesh_count):
        header = 12 + mesh_index * 32
        if header + 32 > len(data):
            raise ModelBuildError(f"truncated SMES mesh table: {smes_path}")
        uv_count, _, _, vertex_count, vertices, chunks, _, material = (
            struct.unpack_from("<8I", data, header)
        )
        if uv_count not in (1, 2) or vertex_count == 0:
            raise ModelBuildError(
                f"unsupported SMES UV layout: {smes_path}/{mesh_index}"
            )
        span = chunks - vertices
        if chunks < vertices or span % vertex_count:
            raise ModelBuildError(
                f"invalid SMES vertex range: {smes_path}/{mesh_index}"
            )
        stride = span // vertex_count
        expected_stride = 64 if uv_count == 1 else 72
        if stride != expected_stride or chunks > len(data):
            raise ModelBuildError(
                f"unsupported SMES vertex stride: {smes_path}/{mesh_index}"
            )
        indices: list[int] = []
        chunk_offset = chunks
        while True:
            if chunk_offset + 8 > len(data):
                raise ModelBuildError(
                    f"truncated SMES draw chunks: {smes_path}/{mesh_index}"
                )
            tag, size = struct.unpack_from("<4sI", data, chunk_offset)
            payload = chunk_offset + 8
            if tag == b"\0" * 4:
                break
            if payload + size > len(data):
                raise ModelBuildError(
                    f"truncated SMES draw chunk: {smes_path}/{mesh_index}"
                )
            if tag == b"IDX ":
                primitive_kind, length = struct.unpack_from("<HH", data, payload)
                if primitive_kind != 0 or length % 3:
                    raise ModelBuildError(
                        f"unsupported SMES index stream: {smes_path}/{mesh_index}"
                    )
                indices.extend(
                    struct.unpack_from(f"<{length}H", data, payload + 4)
                )
            elif tag not in (b"SKIN", b"BONI"):
                raise ModelBuildError(
                    f"unsupported SMES draw chunk {tag!r}: {smes_path}/{mesh_index}"
                )
            chunk_offset = payload + size
        if any(index >= vertex_count for index in indices):
            raise ModelBuildError(
                f"SMES index exceeds vertex buffer: {smes_path}/{mesh_index}"
            )
        records[mesh_index] = (
            uv_count,
            vertex_count,
            vertices,
            stride,
            material,
            indices,
        )

    attached = 0
    for primitive in dae.primitives:
        match = re.fullmatch(r"mesh_(\d+)_", primitive.name)
        if match is None:
            raise ModelBuildError(
                f"DAE primitive lost its SMES mesh index: {smes_path}/{primitive.name}"
            )
        mesh_index = int(match.group(1))
        if mesh_index not in records:
            raise ModelBuildError(
                f"DAE primitive exceeds its SMES mesh table: {smes_path}/{primitive.name}"
            )
        uv_count, vertex_count, vertices, stride, material, source_indices = records[mesh_index]
        material_match = re.search(r"material_(\d+)", primitive.material_id or "")
        if material_match is None or int(material_match.group(1)) != material:
            raise ModelBuildError(
                f"SMES/DAE material slot differs: {smes_path}/{primitive.name}"
            )
        if uv_count == 1:
            continue
        if len(source_indices) != len(primitive.indices):
            raise ModelBuildError(
                f"SMES/DAE triangle count differs: {smes_path}/{primitive.name}"
            )

        positions = []
        normals = []
        texcoords = []
        secondary = []
        joints = []
        weights = []
        indices = []
        vertex_map: dict[tuple[int, bytes], int] = {}
        for output_index, source_index in zip(primitive.indices, source_indices):
            offset = vertices + source_index * stride
            source_position = struct.unpack_from("<3f", data, offset)
            source_normal = struct.unpack_from("<3f", data, offset + 12)
            source_uv0 = struct.unpack_from("<2f", data, offset + 36)
            source_uv1 = struct.unpack_from("<2f", data, offset + 44)
            dae_uv0 = primitive.texcoords[output_index]
            original_uv0 = (
                dae_uv0[0],
                1.0 - dae_uv0[1] if flip_v else dae_uv0[1],
            )
            if (
                max(
                    abs(a - b)
                    for a, b in zip(
                        primitive.positions[output_index], source_position
                    )
                )
                >= 0.001
                or max(
                    abs(a - b)
                    for a, b in zip(primitive.normals[output_index], source_normal)
                )
                >= 0.001
                or max(abs(a - b) for a, b in zip(original_uv0, source_uv0))
                >= 0.0001
            ):
                raise ModelBuildError(
                    f"SMES/DAE corner order differs: {smes_path}/{primitive.name}"
                )
            key = (output_index, struct.pack("<2f", *source_uv1))
            mapped = vertex_map.get(key)
            if mapped is None:
                mapped = len(positions)
                vertex_map[key] = mapped
                positions.append(primitive.positions[output_index])
                normals.append(primitive.normals[output_index])
                texcoords.append(dae_uv0)
                secondary.append(
                    (
                        source_uv1[0],
                        1.0 - source_uv1[1] if flip_v else source_uv1[1],
                    )
                )
                if primitive.joints:
                    joints.append(primitive.joints[output_index])
                    weights.append(primitive.weights[output_index])
            indices.append(mapped)
        primitive.positions = positions
        primitive.normals = normals
        primitive.texcoords = texcoords
        primitive.texcoords1 = secondary
        primitive.joints = joints
        primitive.weights = weights
        primitive.indices = indices
        attached += 1
    return attached


def build_component(
    model: dict[str, Any],
    source_root: Path,
    output: Path,
) -> dict[str, Any]:
    bone_path = source_root / model["relative_path"]
    dae_path = source_root / model["dae_relative_path"]
    skeleton = BoneFile.read(bone_path)
    dae = read_dae(dae_path, skeleton, True)
    smes_path = bone_path.with_suffix(".smes")
    secondary_uv_meshes = (
        attach_smes_secondary_texcoords(dae, smes_path, True)
        if smes_path.is_file()
        else 0
    )
    # The all-component library is selector/variant agnostic.  It must contain
    # the base resource exactly; auxiliary tex_change packages are applied only
    # after the fashion resolver selects one.
    texture_overrides = apply_auxiliary_texture_changes(dae.images, None)
    if not dae.primitives:
        raise ModelBuildError("model has no renderable primitives")

    missing_textures: list[str] = []
    for material in dae.materials.values():
        if material.image_id and (
            material.image_id not in dae.images
            or not dae.images[material.image_id].is_file()
        ):
            missing_textures.append(material.image_id)
            material.image_id = None

    builder = GlbBuilder()
    material_indices, material_modes = build_materials(builder, dae, "AUTO")
    build_scene(builder, dae, skeleton, material_indices, 0.01)
    role = model["component_role"]
    for node in builder.document.get("nodes", []):
        if "mesh" in node:
            node["name"] = f"{role}::{node['name']}"
    builder.document["extras"] = {
        "sourceDae": model["dae_relative_path"],
        "sourceBone": model["relative_path"],
        "package": model["package"],
        "modelName": model["name"],
        "domain": model["domain"],
        "componentRole": role,
        "character": model.get("character"),
        "unitScale": 0.01,
        "uvVFlipped": True,
    }
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary = output.with_suffix(".glb.tmp")
    builder.write(temporary)
    temporary.replace(output)
    validation = inspect_glb(output)
    bind: dict[str, Any]
    if dae.controllers:
        try:
            bind = {"status": "verified", **validate_bind_pose(dae, skeleton)}
        except FormatError as error:
            # A handful of props/effects use deliberately transformed bind
            # matrices. They remain useful in a bind-pose debugger, so retain
            # the mismatch as evidence instead of dropping the model.
            bind = {"status": "warning", "error": str(error)}
    else:
        bind = {
            "status": "not_applicable",
            "max_inverse_bind_identity_error": 0.0,
            "max_weight_sum_error": 0.0,
        }
    return {
        "bytes": output.stat().st_size,
        "sha256": sha256(output),
        "bones": len(skeleton.bones) if dae.controllers else 0,
        "meshes": len(dae.primitives),
        "vertices": sum(len(value.positions) for value in dae.primitives),
        "triangles": sum(len(value.indices) // 3 for value in dae.primitives),
        "materials": len(builder.document.get("materials", [])),
        "textures": validation["images"],
        "animations": validation["animations"],
        "geometry_type": "skinned" if dae.controllers else "static",
        "missing_textures": sorted(set(missing_textures)),
        "texture_overrides": texture_overrides,
        "secondary_uv_meshes": secondary_uv_meshes,
        "material_alpha_modes": material_modes,
        "bind_validation": bind,
    }


def build_component_cached(
    model: dict[str, Any],
    source_root_text: str,
    cache_root_text: str,
    force: bool,
) -> tuple[str, dict[str, Any]]:
    source_root = Path(source_root_text)
    cache_root = Path(cache_root_text)
    output, report_path = cache_paths(cache_root, model)
    fingerprint = source_fingerprint(model, source_root)
    if not force and output.is_file() and report_path.is_file():
        report = json.loads(report_path.read_text(encoding="utf-8"))
        if report.get("fingerprint") == fingerprint and report.get("status") == "previewable":
            return model["id"], report
    try:
        report = {
            "status": "previewable",
            "fingerprint": fingerprint,
            **build_component(model, source_root, output),
        }
    except Exception as error:
        output.unlink(missing_ok=True)
        report = {
            "status": "unavailable",
            "fingerprint": fingerprint,
            "error": str(error),
        }
    write_json(report_path, report)
    return model["id"], report


def align_store(stream: BinaryIO, alignment: int = 4) -> None:
    padding = (-stream.tell()) % alignment
    if padding:
        stream.write(b"\0" * padding)


def append_file(stream: BinaryIO, path: Path) -> tuple[int, int]:
    align_store(stream)
    offset = stream.tell()
    with path.open("rb") as source:
        shutil.copyfileobj(source, stream, length=1024 * 1024)
    return offset, stream.tell() - offset


def baseline_entries() -> list[dict[str, Any]]:
    catalog = json.loads(BASELINE_CATALOG.read_text(encoding="utf-8"))
    rows = []
    for source in catalog["entries"]:
        rows.append(
            {
                **source,
                "kind": "assembled",
                "domain": "character",
                "component_role": "assembled_character",
                "character": source["id"],
                "package": "assembled",
                "status": "previewable",
                "preview_error": "",
                "geometry_type": "skinned",
                "store_offset": 0,
                "store_length": 0,
            }
        )
    return rows


def component_entry(model: dict[str, Any]) -> dict[str, Any]:
    return {
        "id": model["id"],
        "display_name": model["name"],
        "kind": "component",
        "domain": model["domain"],
        "component_role": model["component_role"],
        "character": model.get("character") or "",
        "package": model["package"],
        "source_path": model.get("dae_relative_path") or model["relative_path"],
        "status": model["status"],
        "preview_error": "empty source placeholder" if model["status"] != "valid" else "",
        "geometry_type": model.get("geometry", {}).get("parse_status", "unknown"),
        "store_offset": 0,
        "store_length": 0,
        "character_prefix": "",
        "eye_pose": "",
        "body_pose": "",
        "body_pose_time": 0.0,
        "expected": None,
        "component_roles": [model["component_role"]],
        "logical_mesh_ids": model.get("logical_mesh_ids", []),
        "face_layers": None,
        "source_bones": model.get("bone_count", 0),
        "source_geometry": model.get("geometry"),
    }


def load_components(catalog_path: Path) -> list[dict[str, Any]]:
    document = json.loads(catalog_path.read_text(encoding="utf-8"))
    if document.get("schema") != "loveplus-model-component-catalog-v1":
        raise ModelBuildError("unsupported component catalog")
    rows = []
    ids: set[str] = set()
    for source in document["models"]:
        source = dict(source)
        source["id"] = f"{source['package']}/{source['name']}"
        if source["id"] in ids:
            raise ModelBuildError(f"duplicate model id: {source['id']}")
        ids.add(source["id"])
        rows.append(source)
    return rows


def build(
    component_catalog: Path = COMPONENT_CATALOG,
    source_root: Path = MODEL_SOURCE_ROOT,
    output: Path = OUTPUT,
    cache_root: Path = CACHE_ROOT,
    workers: int = 0,
    force: bool = False,
) -> dict[str, Any]:
    component_catalog = component_catalog.resolve()
    source_root = source_root.resolve()
    output = output.resolve()
    cache_root = cache_root.resolve()
    components = load_components(component_catalog)
    valid = [value for value in components if value["status"] == "valid"]
    reports: dict[str, dict[str, Any]] = {}
    worker_count = workers or min(8, max(1, (os.cpu_count() or 2) - 1))
    with ProcessPoolExecutor(max_workers=worker_count) as executor:
        futures = {
            executor.submit(
                build_component_cached,
                value,
                str(source_root),
                str(cache_root),
                force,
            ): value
            for value in valid
        }
        for completed, future in enumerate(as_completed(futures), 1):
            model_id, report = future.result()
            reports[model_id] = report
            if completed % 100 == 0 or completed == len(futures):
                print(
                    f"MODEL_BUILD_PROGRESS {completed}/{len(futures)}",
                    file=sys.stderr,
                    flush=True,
                )

    output.mkdir(parents=True, exist_ok=True)
    store_path = output / STORE_FILE_NAME
    temporary_store = output / (STORE_FILE_NAME + ".tmp")
    entries = baseline_entries() + [component_entry(value) for value in components]
    by_id = {value["id"]: value for value in entries}
    try:
        with temporary_store.open("wb") as store:
            store.write(STORE_MAGIC)
            for entry in entries[:3]:
                source = ROOT / entry["source_path"]
                entry["store_offset"], entry["store_length"] = append_file(store, source)
            for model in valid:
                entry = by_id[model["id"]]
                report = reports[model["id"]]
                if report["status"] != "previewable":
                    entry["status"] = "unavailable"
                    entry["preview_error"] = report["error"]
                    continue
                cached_glb, _ = cache_paths(cache_root, model)
                entry["status"] = "previewable"
                entry["preview_error"] = ""
                entry["geometry_type"] = report["geometry_type"]
                entry["store_offset"], entry["store_length"] = append_file(
                    store, cached_glb
                )
                entry["expected"] = {
                    "components": 1,
                    "bones": report["bones"],
                    "meshes": report["meshes"],
                    "vertices": report["vertices"],
                    "triangles": report["triangles"],
                    "materials": report["materials"],
                    "textures": report["textures"],
                    "animations": report["animations"],
                }
        temporary_store.replace(store_path)
    finally:
        temporary_store.unlink(missing_ok=True)

    previewable = [value for value in entries if value["status"] == "previewable"]
    unavailable = [value for value in entries if value["status"] != "previewable"]
    domains: dict[str, int] = {}
    roles: dict[str, int] = {}
    characters: dict[str, int] = {}
    for value in entries:
        domains[value["domain"]] = domains.get(value["domain"], 0) + 1
        roles[value["component_role"]] = roles.get(value["component_role"], 0) + 1
        character = value.get("character") or "other"
        characters[character] = characters.get(character, 0) + 1
    catalog = {
        "schema": SCHEMA,
        "generated_from": [
            component_catalog.relative_to(ROOT).as_posix(),
            BASELINE_CATALOG.relative_to(ROOT).as_posix(),
        ],
        "store_file_id": "model-debug-store",
        "store_magic": STORE_MAGIC.decode("ascii").rstrip("\n"),
        "store_size": store_path.stat().st_size,
        "entry_count": len(entries),
        "previewable_count": len(previewable),
        "unavailable_count": len(unavailable),
        "facets": {
            "domains": dict(sorted(domains.items())),
            "component_roles": dict(sorted(roles.items())),
            "characters": dict(sorted(characters.items())),
        },
        "entries": entries,
    }
    write_json(output / "catalog.json", catalog)
    manifest = {
        "schema": "loveplus-model-debug-build-v2",
        "catalog": str(output / "catalog.json"),
        "store": str(store_path),
        "store_sha256": sha256(store_path),
        "entries": len(entries),
        "previewable": len(previewable),
        "unavailable": len(unavailable),
        "workers": worker_count,
    }
    write_json(output / "manifest.json", manifest)
    return manifest


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--component-catalog", type=Path, default=COMPONENT_CATALOG)
    parser.add_argument("--source-root", type=Path, default=MODEL_SOURCE_ROOT)
    parser.add_argument("--output", type=Path, default=OUTPUT)
    parser.add_argument("--cache-root", type=Path, default=CACHE_ROOT)
    parser.add_argument("--workers", type=int, default=0)
    parser.add_argument("--force", action="store_true")
    arguments = parser.parse_args(argv)
    try:
        manifest = build(
            arguments.component_catalog,
            arguments.source_root,
            arguments.output,
            arguments.cache_root,
            arguments.workers,
            arguments.force,
        )
    except (OSError, ValueError, FormatError, json.JSONDecodeError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 1
    print(json.dumps(manifest, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
