#!/usr/bin/env python3
"""Parse LovePlus+ MOT skeletal animation and BONE skeleton files.

The parser was derived from the game's ARM implementation and checked against
the extracted LovePlus+ asset corpus.  It preserves the two interpolation
forms used by the game:

* table-backed scalar keys, interpolated linearly;
* cubic Hermite keys stored as (value, incoming tangent, outgoing tangent).

MOT channels are translation XYZ, Euler rotation XYZ (radians), and scale XYZ.
The optional BONE input maps the global IDs used by MOT tracks to model-local
bone slots and supplies the bind/default transform for missing channels.
"""

from __future__ import annotations

import argparse
import bisect
import json
import math
import struct
import sys
from collections import Counter
from dataclasses import dataclass
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Sequence, Tuple


CHANNELS: Tuple[Tuple[int, str, str, int], ...] = (
    (0x100, "translation_x", "translation", 0),
    (0x080, "translation_y", "translation", 1),
    (0x040, "translation_z", "translation", 2),
    (0x020, "rotation_x", "rotation_euler", 0),
    (0x010, "rotation_y", "rotation_euler", 1),
    (0x008, "rotation_z", "rotation_euler", 2),
    (0x004, "scale_x", "scale", 0),
    (0x002, "scale_y", "scale", 1),
    (0x001, "scale_z", "scale", 2),
)
CHANNEL_BY_NAME = {name: (mask, group, component) for mask, name, group, component in CHANNELS}


class FormatError(ValueError):
    """Raised when a file violates the decoded MOT/BONE format."""


def unpack_from(fmt: str, data: bytes, offset: int, label: str) -> tuple:
    size = struct.calcsize(fmt)
    if offset < 0 or offset + size > len(data):
        raise FormatError(
            "{} at 0x{:x} needs {} bytes, file has {}".format(
                label, offset, size, len(data)
            )
        )
    return struct.unpack_from(fmt, data, offset)


def float_list(values: Sequence[float]) -> List[float]:
    return [float(value) for value in values]


@dataclass(frozen=True)
class Bone:
    slot: int
    bone_id: int
    parent_slot: int
    translation: Tuple[float, float, float]
    rotation_euler: Tuple[float, float, float]
    scale: Tuple[float, float, float]

    @property
    def name(self) -> str:
        return "bone_{}".format(self.slot)

    def transform_dict(self) -> Dict[str, List[float]]:
        return {
            "translation": float_list(self.translation),
            "rotation_euler_radians": float_list(self.rotation_euler),
            "scale": float_list(self.scale),
        }


@dataclass
class BoneFile:
    path: Path
    bones: List[Bone]

    @classmethod
    def read(cls, path: Path) -> "BoneFile":
        return cls.from_bytes(path.read_bytes(), path)

    @classmethod
    def from_bytes(cls, data: bytes, path: Path = Path("<memory>.bone")) -> "BoneFile":
        magic, count, id_offset, parent_offset, transform_offset = unpack_from(
            "<4s4I", data, 0, "BONE header"
        )
        if magic != b"BONE":
            raise FormatError("not a BONE file: {}".format(path))
        if id_offset != 0x14:
            raise FormatError("unexpected BONE ID offset 0x{:x}".format(id_offset))
        if parent_offset != id_offset + count * 4:
            raise FormatError("BONE parent table is not adjacent to ID table")
        if transform_offset != parent_offset + count * 4:
            raise FormatError("BONE transform table is not adjacent to parent table")
        expected_size = transform_offset + count * 36
        if expected_size != len(data):
            raise FormatError(
                "BONE size mismatch: expected {}, got {}".format(expected_size, len(data))
            )

        ids = unpack_from("<{}I".format(count), data, id_offset, "BONE ID table")
        parents = unpack_from(
            "<{}i".format(count), data, parent_offset, "BONE parent table"
        )
        if len(set(ids)) != count:
            raise FormatError("BONE contains duplicate global bone IDs")

        bones: List[Bone] = []
        root_count = 0
        for slot in range(count):
            parent = parents[slot]
            if parent == -1:
                root_count += 1
            elif not 0 <= parent < count:
                raise FormatError(
                    "bone slot {} has invalid parent slot {}".format(slot, parent)
                )
            values = unpack_from(
                "<9f", data, transform_offset + slot * 36, "BONE transform"
            )
            if not all(math.isfinite(value) for value in values):
                raise FormatError("bone slot {} has a non-finite transform".format(slot))
            bones.append(
                Bone(
                    slot=slot,
                    bone_id=ids[slot],
                    parent_slot=parent,
                    translation=tuple(values[0:3]),
                    rotation_euler=tuple(values[3:6]),
                    scale=tuple(values[6:9]),
                )
            )
        if count and root_count == 0:
            raise FormatError("BONE has no root bone")
        return cls(path=path, bones=bones)

    @property
    def by_id(self) -> Dict[int, Bone]:
        return {bone.bone_id: bone for bone in self.bones}

    def to_dict(self) -> dict:
        return {
            "source": str(self.path.resolve()),
            "bone_count": len(self.bones),
            "bones": [
                {
                    "slot": bone.slot,
                    "name": bone.name,
                    "global_bone_id": bone.bone_id,
                    "parent_slot": bone.parent_slot,
                    "parent_name": (
                        None if bone.parent_slot < 0 else "bone_{}".format(bone.parent_slot)
                    ),
                    "bind_transform": bone.transform_dict(),
                }
                for bone in self.bones
            ],
        }


@dataclass(frozen=True)
class CurveValue:
    value: float
    incoming_tangent: float
    outgoing_tangent: float


@dataclass(frozen=True)
class KeyValue:
    table_index: int
    linear_value: Optional[float] = None
    curve_value: Optional[CurveValue] = None

    @property
    def storage(self) -> str:
        return "linear" if self.linear_value is not None else "hermite"

    @property
    def value(self) -> float:
        if self.linear_value is not None:
            return self.linear_value
        assert self.curve_value is not None
        return self.curve_value.value

    def to_dict(self) -> dict:
        result = {
            "storage": self.storage,
            "table_index": self.table_index,
            "value": self.value,
        }
        if self.curve_value is not None:
            result["incoming_tangent"] = self.curve_value.incoming_tangent
            result["outgoing_tangent"] = self.curve_value.outgoing_tangent
        return result


@dataclass
class Track:
    index: int
    offset: int
    bone_id: int
    channel_mask: int
    channel_names: List[str]
    frames: List[int]
    # Key-major layout: values[key_index][channel_index].
    values: List[List[KeyValue]]

    def evaluate_channel(self, channel_index: int, frame: float) -> float:
        if not self.frames:
            raise ValueError("cannot evaluate a track without keys")
        if len(self.frames) == 1 or frame <= self.frames[0]:
            return self.values[0][channel_index].value
        if frame >= self.frames[-1]:
            return self.values[-1][channel_index].value

        right = bisect.bisect_right(self.frames, frame)
        left = right - 1
        start_frame = self.frames[left]
        end_frame = self.frames[right]
        duration = end_frame - start_frame
        if duration <= 0:
            return self.values[right][channel_index].value
        elapsed = frame - start_frame
        u = elapsed / duration
        start = self.values[left][channel_index]
        end = self.values[right][channel_index]

        if start.linear_value is not None:
            return start.value + (end.value - start.value) * u

        start_curve = start.curve_value
        end_curve = end.curve_value
        if start_curve is None or end_curve is None:
            raise FormatError("mixed interpolation storage in one channel")
        u2 = u * u
        u3 = u2 * u
        h00 = 2.0 * u3 - 3.0 * u2 + 1.0
        h10 = u3 - 2.0 * u2 + u
        h01 = -2.0 * u3 + 3.0 * u2
        h11 = u3 - u2
        return (
            h00 * start_curve.value
            + h10 * duration * start_curve.outgoing_tangent
            + h01 * end_curve.value
            + h11 * duration * end_curve.incoming_tangent
        )

    def evaluate_channels(self, frame: float) -> Dict[str, float]:
        if not self.frames:
            return {}
        return {
            name: self.evaluate_channel(channel_index, frame)
            for channel_index, name in enumerate(self.channel_names)
        }


@dataclass
class MotFile:
    path: Path
    flags: int
    frame_count: int
    curve_values: List[CurveValue]
    linear_values: List[float]
    tracks: List[Track]

    @classmethod
    def read(cls, path: Path) -> "MotFile":
        return cls.from_bytes(path.read_bytes(), path)

    @classmethod
    def from_bytes(cls, data: bytes, path: Path = Path("<memory>.mot")) -> "MotFile":
        if not data:
            raise FormatError("empty MOT placeholder: {}".format(path))
        (
            magic,
            flags,
            track_count,
            bone_map_offset,
            frame_count,
            curve_table_offset,
            linear_table_offset,
        ) = unpack_from("<4s6I", data, 0, "MOT header")
        if magic != b"MOT ":
            raise FormatError("not a MOT file: {}".format(path))
        if bone_map_offset + track_count * 4 != len(data):
            raise FormatError("MOT bone map does not end at EOF")
        offsets = list(
            unpack_from(
                "<{}I".format(track_count), data, 0x1C, "MOT track offset table"
            )
        )
        expected_first_track = 0x1C + track_count * 4
        if track_count and offsets[0] != expected_first_track:
            raise FormatError(
                "first track starts at 0x{:x}, expected 0x{:x}".format(
                    offsets[0], expected_first_track
                )
            )
        bone_ids = unpack_from(
            "<{}I".format(track_count), data, bone_map_offset, "MOT bone map"
        )

        section_offsets = [bone_map_offset]
        if curve_table_offset:
            section_offsets.append(curve_table_offset)
        if linear_table_offset:
            section_offsets.append(linear_table_offset)
        track_section_end = min(section_offsets)

        curve_values: List[CurveValue] = []
        if curve_table_offset:
            curve_end = linear_table_offset or bone_map_offset
            if curve_end < curve_table_offset or (curve_end - curve_table_offset) % 12:
                raise FormatError("invalid MOT Hermite table extent")
            for value, incoming, outgoing in struct.iter_unpack(
                "<3f", data[curve_table_offset:curve_end]
            ):
                curve_values.append(CurveValue(value, incoming, outgoing))

        linear_values: List[float] = []
        if linear_table_offset:
            if bone_map_offset < linear_table_offset or (bone_map_offset - linear_table_offset) % 4:
                raise FormatError("invalid MOT linear table extent")
            linear_values.extend(
                value[0]
                for value in struct.iter_unpack(
                    "<f", data[linear_table_offset:bone_map_offset]
                )
            )

        tracks: List[Track] = []
        for track_index, offset in enumerate(offsets):
            expected_end = (
                offsets[track_index + 1]
                if track_index + 1 < track_count
                else track_section_end
            )
            if offset > expected_end:
                raise FormatError("track offsets are not sorted")
            key_count, channel_mask = unpack_from(
                "<HH", data, offset, "MOT track header"
            )
            if channel_mask & ~0x1FF:
                raise FormatError(
                    "track {} uses unknown channel bits 0x{:x}".format(
                        track_index, channel_mask & ~0x1FF
                    )
                )
            channel_names = [
                name for mask, name, _group, _component in CHANNELS if channel_mask & mask
            ]
            frames = list(
                unpack_from(
                    "<{}H".format(key_count),
                    data,
                    offset + 4,
                    "MOT key frame array",
                )
            )
            if any(left > right for left, right in zip(frames, frames[1:])):
                raise FormatError("track {} frame numbers are not sorted".format(track_index))
            token_offset_unaligned = offset + 4 + key_count * 2
            token_offset = (token_offset_unaligned + 3) & ~3
            if token_offset != token_offset_unaligned:
                padding = data[token_offset_unaligned:token_offset]
                if padding != b"\xA0\xA0":
                    raise FormatError(
                        "track {} has unexpected alignment bytes {!r}".format(
                            track_index, padding
                        )
                    )
            token_count = key_count * len(channel_names)
            block_end = token_offset + token_count * 4
            if block_end != expected_end:
                raise FormatError(
                    "track {} ends at 0x{:x}, expected 0x{:x}".format(
                        track_index, block_end, expected_end
                    )
                )
            tokens = unpack_from(
                "<{}I".format(token_count), data, token_offset, "MOT key token array"
            )
            rows: List[List[KeyValue]] = []
            for key_index in range(key_count):
                row: List[KeyValue] = []
                for channel_index in range(len(channel_names)):
                    token = tokens[key_index * len(channel_names) + channel_index]
                    if token & 0x80000000:
                        table_index = token & 0x7FFFFFFF
                        if table_index >= len(linear_values):
                            raise FormatError(
                                "track {} references linear value {} of {}".format(
                                    track_index, table_index, len(linear_values)
                                )
                            )
                        row.append(
                            KeyValue(
                                table_index=table_index,
                                linear_value=linear_values[table_index],
                            )
                        )
                    else:
                        table_index = token
                        if table_index >= len(curve_values):
                            raise FormatError(
                                "track {} references Hermite value {} of {}".format(
                                    track_index, table_index, len(curve_values)
                                )
                            )
                        row.append(
                            KeyValue(
                                table_index=table_index,
                                curve_value=curve_values[table_index],
                            )
                        )
                rows.append(row)

            # The game chooses interpolation per channel.  Every observed MOT
            # keeps one storage type throughout a channel; reject mixed data so
            # the evaluator cannot silently choose the wrong branch.
            for channel_index, channel_name in enumerate(channel_names):
                kinds = {row[channel_index].storage for row in rows}
                if len(kinds) > 1:
                    raise FormatError(
                        "track {} channel {} mixes interpolation storage".format(
                            track_index, channel_name
                        )
                    )
            tracks.append(
                Track(
                    index=track_index,
                    offset=offset,
                    bone_id=bone_ids[track_index],
                    channel_mask=channel_mask,
                    channel_names=channel_names,
                    frames=frames,
                    values=rows,
                )
            )
        return cls(
            path=path,
            flags=flags,
            frame_count=frame_count,
            curve_values=curve_values,
            linear_values=linear_values,
            tracks=tracks,
        )

    def validate_skeleton(self, skeleton: BoneFile) -> None:
        by_id = skeleton.by_id
        missing = sorted({track.bone_id for track in self.tracks if track.bone_id not in by_id})
        if missing:
            raise FormatError(
                "{} MOT bone IDs are absent from {}: {}".format(
                    len(missing), skeleton.path.name, missing[:20]
                )
            )
        counts = Counter(track.bone_id for track in self.tracks)
        duplicates = sorted(bone_id for bone_id, count in counts.items() if count > 1)
        if duplicates:
            raise FormatError("MOT has duplicate tracks for bone IDs {}".format(duplicates))

    def storage_counts(self) -> Counter:
        counts: Counter = Counter()
        for track in self.tracks:
            for row in track.values:
                for value in row:
                    counts[value.storage] += 1
        return counts

    def to_dict(self, skeleton: Optional[BoneFile] = None) -> dict:
        bone_by_id = skeleton.by_id if skeleton else {}
        tracks = []
        for track in self.tracks:
            bone = bone_by_id.get(track.bone_id)
            keys = []
            for key_index, frame in enumerate(track.frames):
                keys.append(
                    {
                        "frame": frame,
                        "channels": {
                            channel_name: track.values[key_index][channel_index].to_dict()
                            for channel_index, channel_name in enumerate(track.channel_names)
                        },
                    }
                )
            tracks.append(
                {
                    "track_index": track.index,
                    "file_offset": track.offset,
                    "global_bone_id": track.bone_id,
                    "bone_slot": None if bone is None else bone.slot,
                    "bone_name": None if bone is None else bone.name,
                    "channel_mask": "0x{:03x}".format(track.channel_mask),
                    "channels": track.channel_names,
                    "key_count": len(track.frames),
                    "keys": keys,
                }
            )
        counts = self.storage_counts()
        result = {
            "format": "LovePlus+ MOT decoded animation",
            "source": str(self.path.resolve()),
            "flags": self.flags,
            "duration_frames": self.frame_count,
            "track_count": len(self.tracks),
            "hermite_table_entries": len(self.curve_values),
            "linear_table_entries": len(self.linear_values),
            "decoded_key_values": {
                "hermite": counts["hermite"],
                "linear": counts["linear"],
            },
            "channel_order": [name for _mask, name, _group, _component in CHANNELS],
            "rotation_unit": "radians",
            "tracks": tracks,
        }
        if skeleton:
            result["skeleton"] = skeleton.to_dict()
        return result


def game_euler_to_quaternion(euler: Sequence[float]) -> List[float]:
    """Reproduce the Euler-to-quaternion expression in LovePlus+ code.bin.

    The returned component order is the game's raw [x, y, z, w] output.  It is
    deliberately not relabelled as a standard engine Euler convention because
    the game expression includes its own axis/sign convention.
    """

    x, y, z = euler
    sx, cx = math.sin(x * 0.5), math.cos(x * 0.5)
    sy, cy = math.sin(y * 0.5), math.cos(y * 0.5)
    sz, cz = math.sin(z * 0.5), math.cos(z * 0.5)
    return [
        sz * sy * cx - cz * cy * sx,
        sz * cy * cx + cz * sy * sx,
        cz * sy * cx - sz * cy * sx,
        sz * sy * sx + cz * cy * cx,
    ]


def collada_gltf_euler_to_quaternion(euler: Sequence[float]) -> List[float]:
    """Convert LovePlus Euler radians to a standard glTF XYZW quaternion.

    The generated DAE joint matrices establish the local rotation order as
    ``Rz * Ry * Rx``.  This function is the equivalent Hamilton quaternion
    product ``qz * qy * qx`` and matches the DAE matrices within float32
    precision.  It is intentionally separate from the game's internal
    four-float expression above, whose component convention is not glTF's.
    """

    x, y, z = euler
    sx, cx = math.sin(x * 0.5), math.cos(x * 0.5)
    sy, cy = math.sin(y * 0.5), math.cos(y * 0.5)
    sz, cz = math.sin(z * 0.5), math.cos(z * 0.5)
    return [
        cz * cy * sx - sz * sy * cx,
        cz * sy * cx + sz * cy * sx,
        sz * cy * cx - cz * sy * sx,
        cz * cy * cx + sz * sy * sx,
    ]


def apply_channels(transform: dict, channels: Dict[str, float]) -> None:
    groups = {
        "translation": transform["translation"],
        "rotation_euler": transform["rotation_euler_radians"],
        "scale": transform["scale"],
    }
    for name, value in channels.items():
        _mask, group, component = CHANNEL_BY_NAME[name]
        groups[group][component] = value


def sample_pose(mot: MotFile, skeleton: BoneFile, frame: float) -> dict:
    mot.validate_skeleton(skeleton)
    transforms = {
        bone.slot: {
            "translation": float_list(bone.translation),
            "rotation_euler_radians": float_list(bone.rotation_euler),
            "scale": float_list(bone.scale),
        }
        for bone in skeleton.bones
    }
    animated_slots = set()
    for track in mot.tracks:
        bone = skeleton.by_id[track.bone_id]
        apply_channels(transforms[bone.slot], track.evaluate_channels(frame))
        if track.frames:
            animated_slots.add(bone.slot)

    bones = []
    for bone in skeleton.bones:
        transform = transforms[bone.slot]
        transform["game_quaternion_xyzw"] = game_euler_to_quaternion(
            transform["rotation_euler_radians"]
        )
        transform["collada_gltf_quaternion_xyzw"] = collada_gltf_euler_to_quaternion(
            transform["rotation_euler_radians"]
        )
        bones.append(
            {
                "slot": bone.slot,
                "name": bone.name,
                "global_bone_id": bone.bone_id,
                "parent_slot": bone.parent_slot,
                "animated": bone.slot in animated_slots,
                "transform": transform,
            }
        )
    return {"frame": frame, "bones": bones}


def parse_frame_list(value: str) -> List[float]:
    result: List[float] = []
    for item in value.split(","):
        item = item.strip()
        if item:
            result.append(float(item))
    if not result:
        raise argparse.ArgumentTypeError("frame list is empty")
    return result


def write_json(path: Path, value: object, compact: bool = False) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8", newline="\n") as handle:
        if compact:
            json.dump(value, handle, ensure_ascii=False, separators=(",", ":"))
        else:
            json.dump(value, handle, ensure_ascii=False, indent=2)
        handle.write("\n")


def command_decode(args: argparse.Namespace) -> int:
    mot = MotFile.read(args.input)
    skeleton = BoneFile.read(args.bone) if args.bone else None
    if skeleton:
        mot.validate_skeleton(skeleton)
    document = mot.to_dict(skeleton)
    if args.sample_frames:
        if skeleton is None:
            raise FormatError("--sample-frames requires --bone")
        for frame in args.sample_frames:
            if frame < 0 or frame > mot.frame_count:
                raise FormatError(
                    "sample frame {} is outside 0..{}".format(frame, mot.frame_count)
                )
        document["sampled_poses"] = [
            sample_pose(mot, skeleton, frame) for frame in args.sample_frames
        ]
    write_json(args.output, document, compact=args.compact)
    counts = mot.storage_counts()
    print(
        "OK\t{}\ttracks={}\tframes={}\thermite={}\tlinear={}\toutput={}".format(
            args.input,
            len(mot.tracks),
            mot.frame_count,
            counts["hermite"],
            counts["linear"],
            args.output,
        )
    )
    if skeleton:
        print(
            "BIND_OK\t{}\tbones={}\tmapped_tracks={}".format(
                skeleton.path, len(skeleton.bones), len(mot.tracks)
            )
        )
    return 0


def command_validate(args: argparse.Namespace) -> int:
    paths = sorted(args.root.rglob("*.mot"))
    totals: Counter = Counter()
    section_combinations: Counter = Counter()
    errors = []
    for path in paths:
        if path.stat().st_size == 0:
            totals["empty_placeholders"] += 1
            continue
        try:
            mot = MotFile.read(path)
            storage = mot.storage_counts()
            totals["valid_files"] += 1
            totals["tracks"] += len(mot.tracks)
            totals["hermite_key_values"] += storage["hermite"]
            totals["linear_key_values"] += storage["linear"]
            totals["zero_key_tracks"] += sum(not track.frames for track in mot.tracks)
            section_combinations[
                "hermite={} linear={}".format(
                    bool(mot.curve_values), bool(mot.linear_values)
                )
            ] += 1
        except (OSError, FormatError, struct.error) as exception:
            errors.append({"file": str(path.resolve()), "error": str(exception)})
            if len(errors) <= args.max_reported_errors:
                print("FAIL\t{}\t{}".format(path, exception), file=sys.stderr)
    result = {
        "root": str(args.root.resolve()),
        "mot_files_found": len(paths),
        "valid_nonempty_files": totals["valid_files"],
        "empty_placeholders": totals["empty_placeholders"],
        "invalid_files": len(errors),
        "tracks": totals["tracks"],
        "zero_key_tracks": totals["zero_key_tracks"],
        "decoded_key_values": {
            "hermite": totals["hermite_key_values"],
            "linear": totals["linear_key_values"],
        },
        "table_combinations": dict(sorted(section_combinations.items())),
        "errors": errors,
    }
    if args.output:
        write_json(args.output, result)
    print(
        "SUMMARY\tfound={}\tvalid={}\tempty={}\tinvalid={}\ttracks={}\thermite={}\tlinear={}".format(
            len(paths),
            totals["valid_files"],
            totals["empty_placeholders"],
            len(errors),
            totals["tracks"],
            totals["hermite_key_values"],
            totals["linear_key_values"],
        )
    )
    return 1 if errors else 0


def build_argument_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="Decode LovePlus+ MOT animation and BONE skeleton files."
    )
    subparsers = parser.add_subparsers(dest="command", required=True)

    decode = subparsers.add_parser("decode", help="decode one MOT to JSON")
    decode.add_argument("input", type=Path, help="input .mot file")
    decode.add_argument("-o", "--output", type=Path, required=True, help="output JSON")
    decode.add_argument("--bone", type=Path, help="matching BONE skeleton")
    decode.add_argument(
        "--sample-frames",
        type=parse_frame_list,
        help="comma-separated frames to evaluate; requires --bone",
    )
    decode.add_argument("--compact", action="store_true", help="write compact JSON")
    decode.set_defaults(func=command_decode)

    validate = subparsers.add_parser(
        "validate", help="strictly validate all MOT files below a directory"
    )
    validate.add_argument("root", type=Path, help="directory containing MOT files")
    validate.add_argument("-o", "--output", type=Path, help="write summary JSON")
    validate.add_argument(
        "--max-reported-errors", type=int, default=20, help="maximum failures printed"
    )
    validate.set_defaults(func=command_validate)
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_argument_parser()
    args = parser.parse_args(argv)
    try:
        return args.func(args)
    except (OSError, FormatError, struct.error) as exception:
        parser.error(str(exception))
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
