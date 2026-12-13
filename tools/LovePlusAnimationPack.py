#!/usr/bin/env python3
"""Build and validate compact random-access LovePlus+ animation packs."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import struct
from collections import Counter
from pathlib import Path
from typing import BinaryIO, Optional, Sequence

try:
    from tools.LovePlusMotParser import FormatError
except ImportError:
    from LovePlusMotParser import FormatError


MAGIC = b"LPAP"
VERSION = 1
FLAGS = 0
HEADER_FORMAT = "<4sIIIQQ"
HEADER_SIZE = struct.calcsize(HEADER_FORMAT)


def write_json(path: Path, value: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def align_output(output: BinaryIO, alignment: int = 4) -> None:
    padding = (-output.tell()) % alignment
    if padding:
        output.write(b"\x00" * padding)


def pack_entry(format_name: str, item: dict) -> dict:
    retained = {
        key: item[key]
        for key in (
            "name",
            "package",
            "status",
            "layer",
            "character",
            "duration_frames",
            "track_count",
            "bone_ids",
            "track_set_signature",
            "compatibility",
            "target_count",
            "key_count",
            "target_ids",
            "parameter_ids",
        )
        if key in item
    }
    retained.update(
        {
            "id": "{}:{}".format(format_name.lower(), item["relative_path"]),
            "format": format_name,
            "source_relative_path": item["relative_path"],
        }
    )
    return retained


def catalog_entries(catalog: dict) -> list[dict]:
    entries = [pack_entry("MOT", item) for item in catalog.get("animations", [])]
    entries.extend(
        pack_entry("MANM", item) for item in catalog.get("material_animations", [])
    )
    entries.sort(key=lambda item: (item["format"], item["source_relative_path"]))
    ids = [entry["id"] for entry in entries]
    if len(ids) != len(set(ids)):
        raise FormatError("animation catalog produces duplicate pack entry IDs")
    return entries


def character_bundles(catalog: dict) -> dict:
    models_by_path = {
        item["relative_path"]: item for item in catalog.get("models", [])
    }
    definitions = {
        "manaka": {
            "reference_skeleton": "Package_00236/m_face.bone",
            "reference_model": "Package_00236/m_face.dae",
            "bone_id_aliases": {},
        },
        "nene": {
            "reference_skeleton": "Package_00896/n_face.bone",
            "reference_model": "Package_00896/n_face.dae",
            "bone_id_aliases": {"148": 918},
        },
        "rinko": {
            "reference_skeleton": "Package_01511/r_face.bone",
            "reference_model": "Package_01511/r_face.dae",
            "bone_id_aliases": {},
        },
    }
    shared_layers = ["body", "hand_pose", "lower_body", "skirt", "upper_body"]
    facial_layers = ["facial_brow", "facial_eye", "facial_mouth", "material_head"]
    result = {}
    for character, definition in definitions.items():
        reference = models_by_path.get(definition["reference_skeleton"])
        if reference is None:
            continue
        result[character] = {
            **definition,
            # Runtime transforms are named bone_<slot>; preserve BONE slot order.
            "reference_bone_ids": reference.get(
                "slot_bone_ids", reference.get("bone_ids", [])
            ),
            "reference_skeleton_profile": reference.get("skeleton_profile"),
            "shared_layers": shared_layers,
            "character_layers": facial_layers,
            "selection": {
                "shared_character": "shared",
                "facial_character": character,
            },
        }
    return result


def runtime_auxiliary_channel_ids(catalog: dict) -> list[int]:
    """Return shared-character MOT IDs that no model BONE owns.

    These are renderer/runtime attachment channels, not missing skinning bones.
    The full provenance and per-track evidence lives in
    auxiliary_animation_contract_v1.json.
    """
    model_bone_ids = {
        int(bone_id)
        for model in catalog.get("models", [])
        for bone_id in model.get("bone_ids", [])
    }
    result = set()
    for animation in catalog.get("animations", []):
        if (
            animation.get("status") == "valid"
            and animation.get("character") == "shared"
            and animation.get("layer") in
                {"body", "hand_pose", "lower_body", "skirt", "upper_body"}
        ):
            result.update(set(animation.get("bone_ids", [])) - model_bone_ids)
    return sorted(result)


def command_build(args: argparse.Namespace) -> int:
    catalog = json.loads(args.catalog.read_text(encoding="utf-8"))
    if catalog.get("schema") != "loveplus-animation-catalog-v1":
        raise FormatError("unsupported animation catalog schema")
    source_root = Path(catalog["root"])
    if not source_root.is_dir():
        raise FormatError("catalog source root is not a directory: {}".format(source_root))
    entries = catalog_entries(catalog)

    args.output.parent.mkdir(parents=True, exist_ok=True)
    data_bytes = 0
    with args.output.open("w+b") as output:
        output.write(b"\x00" * HEADER_SIZE)
        for entry in entries:
            align_output(output)
            source = source_root / entry["source_relative_path"]
            if not source.is_file():
                raise FormatError("animation source is missing: {}".format(source))
            entry["offset"] = output.tell()
            digest = hashlib.sha256()
            size = 0
            with source.open("rb") as input_file:
                while True:
                    chunk = input_file.read(1024 * 1024)
                    if not chunk:
                        break
                    output.write(chunk)
                    digest.update(chunk)
                    size += len(chunk)
            entry["size"] = size
            entry["sha256"] = digest.hexdigest()
            data_bytes += size

        align_output(output)
        index_offset = output.tell()
        index = {
            "schema": "loveplus-animation-pack-v1",
            "catalog_schema": catalog["schema"],
            "source_root": str(source_root.resolve()),
            "entries": entries,
            "character_bundles": character_bundles(catalog),
            "runtime_auxiliary_channel_ids": runtime_auxiliary_channel_ids(catalog),
            "runtime_auxiliary_policy": (
                "IDs absent from every model BONE are evaluated as independent "
                "attachment/prop channels; no parent or bind transform is fabricated."
            ),
            "skeleton_alias_topologies": [
                {
                    "signature": topology["signature"],
                    "bone_count": topology["bone_count"],
                    "profile_signatures": topology["profile_signatures"],
                    "alias_slots": topology["alias_slots"],
                }
                for topology in catalog.get("skeleton_topologies", [])
                if topology.get("alias_slots")
            ],
        }
        encoded_index = json.dumps(
            index, ensure_ascii=False, sort_keys=True, separators=(",", ":")
        ).encode("utf-8")
        output.write(encoded_index)
        total_size = output.tell()
        output.seek(0)
        output.write(
            struct.pack(
                HEADER_FORMAT,
                MAGIC,
                VERSION,
                len(entries),
                FLAGS,
                index_offset,
                len(encoded_index),
            )
        )

    report = {
        "schema": "loveplus-animation-pack-report-v1",
        "output": str(args.output.resolve()),
        "entries": len(entries),
        "formats": dict(sorted(Counter(entry["format"] for entry in entries).items())),
        "layers": dict(sorted(Counter(entry["layer"] for entry in entries).items())),
        "characters": dict(sorted(Counter(entry["character"] for entry in entries).items())),
        "data_bytes": data_bytes,
        "index_bytes": len(encoded_index),
        "file_bytes": total_size,
        "character_bundles": sorted(index["character_bundles"]),
    }
    if args.report:
        write_json(args.report, report)
    print(
        "OK\t{}\tentries={}\tdata_bytes={}\tindex_bytes={}\tfile_bytes={}".format(
            args.output, len(entries), data_bytes, len(encoded_index), total_size
        )
    )
    return 0


def read_header(input_file: BinaryIO) -> tuple[int, int, int, int]:
    header = input_file.read(HEADER_SIZE)
    if len(header) != HEADER_SIZE:
        raise FormatError("animation pack is smaller than its header")
    magic, version, entry_count, flags, index_offset, index_size = struct.unpack(
        HEADER_FORMAT, header
    )
    if magic != MAGIC:
        raise FormatError("not a LovePlus animation pack")
    if version != VERSION:
        raise FormatError("unsupported animation pack version {}".format(version))
    if flags != FLAGS:
        raise FormatError("unsupported animation pack flags 0x{:x}".format(flags))
    return entry_count, flags, index_offset, index_size


def read_index(path: Path) -> tuple[dict, int, int]:
    file_size = path.stat().st_size
    with path.open("rb") as input_file:
        entry_count, _flags, index_offset, index_size = read_header(input_file)
        if index_offset < HEADER_SIZE or index_offset + index_size != file_size:
            raise FormatError("animation pack index extent is invalid")
        input_file.seek(index_offset)
        index = json.loads(input_file.read(index_size))
    if index.get("schema") != "loveplus-animation-pack-v1":
        raise FormatError("animation pack index schema is invalid")
    if len(index.get("entries", [])) != entry_count:
        raise FormatError("animation pack entry count does not match its header")
    return index, index_offset, index_size


def command_manifests(args: argparse.Namespace) -> int:
    index, _index_offset, _index_size = read_index(args.input)
    entries = index["entries"]
    bundles = index.get("character_bundles", {})
    if not bundles:
        raise FormatError("animation pack has no character bundle definitions")
    args.output_dir.mkdir(parents=True, exist_ok=True)
    for character, bundle in sorted(bundles.items()):
        shared_layers = set(bundle["shared_layers"])
        character_layers = set(bundle["character_layers"])
        candidates = [
            entry
            for entry in entries
            if entry.get("status") == "valid"
            and (
                (
                    entry.get("character") == bundle["selection"]["shared_character"]
                    and entry.get("layer") in shared_layers
                )
                or (
                    entry.get("character") == bundle["selection"]["facial_character"]
                    and entry.get("layer") in character_layers
                )
            )
        ]
        reference_bone_ids = set(bundle.get("reference_bone_ids", []))
        runtime_auxiliary_ids = set(index.get("runtime_auxiliary_channel_ids", []))
        aliases = {
            int(source): int(target)
            for source, target in bundle.get("bone_id_aliases", {}).items()
        }

        def missing_resolved_ids(entry: dict) -> set[int]:
            if entry.get("format") != "MOT":
                return set()
            resolved = {aliases.get(bone_id, bone_id) for bone_id in entry.get("bone_ids", [])}
            return resolved - reference_bone_ids

        def is_portably_playable(entry: dict) -> bool:
            return missing_resolved_ids(entry).issubset(runtime_auxiliary_ids)

        selected = [entry for entry in candidates if is_portably_playable(entry)]
        deferred = [entry for entry in candidates if not is_portably_playable(entry)]
        auxiliary = [entry for entry in selected if missing_resolved_ids(entry)]
        clips_by_layer = {}
        for entry in selected:
            clips_by_layer.setdefault(entry["layer"], []).append(entry["id"])
        clips_by_layer = {
            layer: sorted(ids) for layer, ids in sorted(clips_by_layer.items())
        }
        deferred_by_layer = {}
        for entry in deferred:
            deferred_by_layer.setdefault(entry["layer"], []).append(entry["id"])
        deferred_by_layer = {
            layer: sorted(ids) for layer, ids in sorted(deferred_by_layer.items())
        }
        auxiliary_by_layer = {}
        auxiliary_ids_by_clip = {}
        for entry in auxiliary:
            auxiliary_by_layer.setdefault(entry["layer"], []).append(entry["id"])
            auxiliary_ids_by_clip[entry["id"]] = sorted(missing_resolved_ids(entry))
        auxiliary_by_layer = {
            layer: sorted(ids) for layer, ids in sorted(auxiliary_by_layer.items())
        }
        preview_glb = None
        if args.face_glb_root:
            candidate = (
                args.face_glb_root
                / character
                / "{}_face_all_clips.glb".format(character)
            )
            if candidate.is_file():
                preview_glb = Path(
                    os.path.relpath(candidate.resolve(), args.output_dir.resolve())
                ).as_posix()
        manifest = {
            "schema": "loveplus-character-animation-manifest-v1",
            "character": character,
            "animation_pack": Path(
                os.path.relpath(args.input.resolve(), args.output_dir.resolve())
            ).as_posix(),
            "reference_skeleton": bundle["reference_skeleton"],
            "reference_model": bundle["reference_model"],
            "reference_model_role": "face_component",
            "reference_skeleton_profile": bundle.get("reference_skeleton_profile"),
            "face_preview_glb": preview_glb,
            "bone_id_aliases": bundle["bone_id_aliases"],
            "layer_order": [
                "body",
                "lower_body",
                "upper_body",
                "skirt",
                "hand_pose",
                "facial_brow",
                "facial_eye",
                "facial_mouth",
                "material_head",
            ],
            "clip_count": len(selected),
            "clip_counts_by_layer": {
                layer: len(ids) for layer, ids in clips_by_layer.items()
            },
            "clip_ids_by_layer": clips_by_layer,
            "auxiliary_channel_clip_count": len(auxiliary),
            "auxiliary_channel_clip_counts_by_layer": {
                layer: len(ids) for layer, ids in auxiliary_by_layer.items()
            },
            "auxiliary_channel_clip_ids_by_layer": auxiliary_by_layer,
            "auxiliary_channel_ids_by_clip": dict(sorted(auxiliary_ids_by_clip.items())),
            "auxiliary_channel_policy": (
                "Evaluate listed tracks by original global ID and expose them to an "
                "attachment/prop consumer. They are absent from all model BONE files, "
                "so no skeleton parent or bind transform is invented."
            ),
            "deferred_clip_count": len(deferred),
            "deferred_clip_counts_by_layer": {
                layer: len(ids) for layer, ids in deferred_by_layer.items()
            },
            "deferred_clip_ids_by_layer": deferred_by_layer,
            "deferred_reason": (
                "Only clips with unresolved IDs that are neither character bones nor "
                "proven runtime auxiliary channels remain deferred."
            ),
        }
        output = args.output_dir / "{}.animation-manifest.json".format(character)
        write_json(output, manifest)
        print(
            "OK\t{}\tclips={}\tdeferred={}".format(
                output, len(selected), len(deferred)
            )
        )
    return 0


def command_validate(args: argparse.Namespace) -> int:
    file_size = args.input.stat().st_size
    with args.input.open("rb") as input_file:
        entry_count, _flags, index_offset, index_size = read_header(input_file)
        if index_offset < HEADER_SIZE or index_offset + index_size != file_size:
            raise FormatError("animation pack index extent is invalid")
        input_file.seek(index_offset)
        index = json.loads(input_file.read(index_size))
        if index.get("schema") != "loveplus-animation-pack-v1":
            raise FormatError("animation pack index schema is invalid")
        entries = index.get("entries", [])
        if len(entries) != entry_count:
            raise FormatError("animation pack entry count does not match its header")
        previous_end = HEADER_SIZE
        data_bytes = 0
        for entry in sorted(entries, key=lambda item: (item["offset"], item["id"])):
            offset = entry["offset"]
            size = entry["size"]
            if offset % 4 or offset < previous_end or offset + size > index_offset:
                raise FormatError("animation pack entry extent is invalid: {}".format(entry["id"]))
            input_file.seek(offset)
            digest = hashlib.sha256()
            remaining = size
            while remaining:
                chunk = input_file.read(min(remaining, 1024 * 1024))
                if not chunk:
                    raise FormatError("animation pack entry is truncated: {}".format(entry["id"]))
                digest.update(chunk)
                remaining -= len(chunk)
            if digest.hexdigest() != entry["sha256"]:
                raise FormatError("animation pack entry hash mismatch: {}".format(entry["id"]))
            previous_end = offset + size
            data_bytes += size
    print(
        "VALID\t{}\tentries={}\tdata_bytes={}\tindex_bytes={}\tfile_bytes={}".format(
            args.input, entry_count, data_bytes, index_size, file_size
        )
    )
    return 0


def build_argument_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    build = subparsers.add_parser("build", help="build an LPAP from an animation catalog")
    build.add_argument("catalog", type=Path)
    build.add_argument("--output", type=Path, required=True)
    build.add_argument("--report", type=Path)
    build.set_defaults(func=command_build)
    validate = subparsers.add_parser("validate", help="verify an LPAP index and every clip hash")
    validate.add_argument("input", type=Path)
    validate.set_defaults(func=command_validate)
    manifests = subparsers.add_parser(
        "manifests", help="write per-character layered runtime manifests"
    )
    manifests.add_argument("input", type=Path)
    manifests.add_argument("--output-dir", type=Path, required=True)
    manifests.add_argument(
        "--face-glb-root",
        type=Path,
        help="optional root containing CHARACTER/CHARACTER_face_all_clips.glb",
    )
    manifests.set_defaults(func=command_manifests)
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_argument_parser()
    args = parser.parse_args(argv)
    try:
        return args.func(args)
    except (OSError, FormatError, json.JSONDecodeError, struct.error, ValueError) as exception:
        parser.error(str(exception))
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
