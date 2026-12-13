#!/usr/bin/env python3
"""Decode LovePlus+ MANM material-parameter animation files."""

from __future__ import annotations

import argparse
import bisect
import json
import math
import struct
from dataclasses import dataclass
from pathlib import Path
from typing import Optional, Sequence

try:
    from .LovePlusMotParser import FormatError
except ImportError:  # Direct CLI execution.
    from LovePlusMotParser import FormatError


def unpack_from(fmt: str, data: bytes, offset: int, label: str) -> tuple:
    size = struct.calcsize(fmt)
    if offset < 0 or offset + size > len(data):
        raise FormatError(
            "{} at 0x{:x} needs {} bytes, file has {}".format(label, offset, size, len(data))
        )
    return struct.unpack_from(fmt, data, offset)


@dataclass(frozen=True)
class MaterialKey:
    frame: float
    value: float
    incoming_tangent: float
    outgoing_tangent: float

    def to_dict(self) -> dict:
        return {
            "frame": self.frame,
            "value": self.value,
            "incoming_tangent": self.incoming_tangent,
            "outgoing_tangent": self.outgoing_tangent,
        }


@dataclass(frozen=True)
class MaterialTrack:
    channel_token: int
    parameter_id: int
    key_indices: tuple[int, ...]
    keys: tuple[MaterialKey, ...]

    def evaluate(self, frame: float) -> float:
        if not self.keys:
            raise ValueError("cannot evaluate a material track without keys")
        frames = [key.frame for key in self.keys]
        if len(self.keys) == 1 or frame <= frames[0]:
            return self.keys[0].value
        if frame >= frames[-1]:
            return self.keys[-1].value
        right = bisect.bisect_right(frames, frame)
        left = right - 1
        start = self.keys[left]
        end = self.keys[right]
        duration = end.frame - start.frame
        elapsed = frame - start.frame
        u = elapsed / duration
        u2 = u * u
        u3 = u2 * u
        h00 = 2.0 * u3 - 3.0 * u2 + 1.0
        h10 = u3 - 2.0 * u2 + u
        h01 = -2.0 * u3 + 3.0 * u2
        h11 = u3 - u2
        return (
            h00 * start.value
            + h10 * duration * start.outgoing_tangent
            + h01 * end.value
            + h11 * duration * end.incoming_tangent
        )

    def to_dict(self) -> dict:
        return {
            "channel_token": "0x{:08x}".format(self.channel_token),
            "parameter_id": self.parameter_id,
            "key_indices": list(self.key_indices),
            "keys": [key.to_dict() for key in self.keys],
        }


@dataclass(frozen=True)
class MaterialTarget:
    target_id: int
    track_offset: int
    tracks: tuple[MaterialTrack, ...]

    def to_dict(self) -> dict:
        return {
            "target_id": self.target_id,
            "track_offset": self.track_offset,
            "track_count": len(self.tracks),
            "tracks": [track.to_dict() for track in self.tracks],
        }


@dataclass(frozen=True)
class ManmFile:
    path: Path
    duration_frames: int
    flags: int
    keys: tuple[MaterialKey, ...]
    targets: tuple[MaterialTarget, ...]

    @classmethod
    def read(cls, path: Path) -> "ManmFile":
        return cls.from_bytes(path.read_bytes(), path)

    @classmethod
    def from_bytes(cls, data: bytes, path: Path = Path("<memory>.manm")) -> "ManmFile":
        magic, duration_frames, flags, target_count, key_table_offset = unpack_from(
            "<4s4I", data, 0, "MANM header"
        )
        if magic != b"MANM":
            raise FormatError("not a MANM file: {}".format(path))
        target_table_end = 0x14 + target_count * 12
        if target_table_end > key_table_offset:
            raise FormatError("MANM target table overlaps key table")
        if key_table_offset > len(data) or (len(data) - key_table_offset) % 16:
            raise FormatError("MANM key table has an invalid extent")

        keys = []
        for offset in range(key_table_offset, len(data), 16):
            values = unpack_from("<4f", data, offset, "MANM material key")
            if not all(math.isfinite(value) for value in values):
                raise FormatError("MANM contains a non-finite material key")
            key = MaterialKey(*values)
            if key.frame < 0.0 or key.frame > duration_frames:
                raise FormatError(
                    "MANM key frame {} is outside 0..{}".format(key.frame, duration_frames)
                )
            keys.append(key)

        target_headers = [
            unpack_from("<3I", data, 0x14 + index * 12, "MANM target")
            for index in range(target_count)
        ]
        track_offsets = [header[2] for header in target_headers]
        if track_offsets != sorted(track_offsets) or any(
            offset < target_table_end or offset >= key_table_offset for offset in track_offsets
        ):
            raise FormatError("MANM target track offsets are invalid")

        referenced_indices = []
        targets = []
        for target_index, (target_id, track_count, track_offset) in enumerate(target_headers):
            expected_end = (
                target_headers[target_index + 1][2]
                if target_index + 1 < len(target_headers)
                else key_table_offset
            )
            position = track_offset
            tracks = []
            for track_index in range(track_count):
                channel_token, key_count = unpack_from(
                    "<2I", data, position, "MANM track header"
                )
                if channel_token & 0xF0000000 != 0xF0000000:
                    raise FormatError(
                        "MANM track uses unexpected channel token 0x{:08x}".format(channel_token)
                    )
                key_indices = unpack_from(
                    "<{}I".format(key_count),
                    data,
                    position + 8,
                    "MANM key index array",
                )
                position += 8 + key_count * 4
                if any(index >= len(keys) for index in key_indices):
                    raise FormatError("MANM track references a key outside the key table")
                track_keys = tuple(keys[index] for index in key_indices)
                if any(left.frame > right.frame for left, right in zip(track_keys, track_keys[1:])):
                    raise FormatError("MANM track key frames are not sorted")
                referenced_indices.extend(key_indices)
                tracks.append(
                    MaterialTrack(
                        channel_token=channel_token,
                        parameter_id=channel_token & 0x0FFFFFFF,
                        key_indices=tuple(key_indices),
                        keys=track_keys,
                    )
                )
            if position != expected_end:
                raise FormatError(
                    "MANM target {} tracks end at 0x{:x}, expected 0x{:x}".format(
                        target_index, position, expected_end
                    )
                )
            targets.append(
                MaterialTarget(
                    target_id=target_id,
                    track_offset=track_offset,
                    tracks=tuple(tracks),
                )
            )
        if sorted(referenced_indices) != list(range(len(keys))):
            raise FormatError("MANM key table is not referenced exactly once")
        return cls(
            path=path,
            duration_frames=duration_frames,
            flags=flags,
            keys=tuple(keys),
            targets=tuple(targets),
        )

    @property
    def track_count(self) -> int:
        return sum(len(target.tracks) for target in self.targets)

    def to_dict(self) -> dict:
        return {
            "schema": "loveplus-manm-v1",
            "source": str(self.path.resolve()),
            "duration_frames": self.duration_frames,
            "flags": self.flags,
            "target_count": len(self.targets),
            "track_count": self.track_count,
            "key_count": len(self.keys),
            "targets": [target.to_dict() for target in self.targets],
        }


def write_json(path: Path, value: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def command_decode(args: argparse.Namespace) -> int:
    manm = ManmFile.read(args.input)
    write_json(args.output, manm.to_dict())
    print(
        "OK\t{}\ttargets={}\ttracks={}\tkeys={}\tframes={}".format(
            args.input, len(manm.targets), manm.track_count, len(manm.keys), manm.duration_frames
        )
    )
    return 0


def command_validate(args: argparse.Namespace) -> int:
    paths = sorted(args.root.rglob("*.manm"))
    target_count = track_count = key_count = 0
    for path in paths:
        manm = ManmFile.read(path)
        target_count += len(manm.targets)
        track_count += manm.track_count
        key_count += len(manm.keys)
    print(
        "VALID\tfiles={}\ttargets={}\ttracks={}\tkeys={}".format(
            len(paths), target_count, track_count, key_count
        )
    )
    return 0


def build_argument_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    decode = subparsers.add_parser("decode", help="decode one MANM to JSON")
    decode.add_argument("input", type=Path)
    decode.add_argument("--output", type=Path, required=True)
    decode.set_defaults(func=command_decode)
    validate = subparsers.add_parser("validate", help="strictly validate all MANM files")
    validate.add_argument("root", type=Path)
    validate.set_defaults(func=command_validate)
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_argument_parser()
    args = parser.parse_args(argv)
    try:
        return args.func(args)
    except (OSError, FormatError, struct.error, ValueError) as exception:
        parser.error(str(exception))
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
