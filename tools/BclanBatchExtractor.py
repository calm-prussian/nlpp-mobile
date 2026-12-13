#!/usr/bin/env python3
"""Decode Nintendo 3DS BCLAN layout-animation files to readable JSON."""

from __future__ import annotations

import json
import os
import struct
import sys


TAG_TYPES = {
    "CLPA": "PaneSRT",
    "CLVI": "Visibility",
    "CLTS": "TextureSRT",
    "CLVC": "VertexColor",
    "CLMC": "MaterialColor",
    "CLTP": "TexturePattern",
    "CLIM": "IndirectTextureSRT",
    "CLAC": "AlphaTest",
    "CLCT": "FontShadow",
    "CLCC": "PerCharacterTransformCurve",
}

TARGET_NAMES = {
    "CLPA": [
        "TranslateX", "TranslateY", "TranslateZ", "RotateX", "RotateY",
        "RotateZ", "ScaleX", "ScaleY", "SizeX", "SizeY",
    ],
    "CLTS": ["TranslateS", "TranslateT", "Rotate", "ScaleS", "ScaleT"],
    "CLVI": ["Visibility"],
    "CLVC": [
        "LeftTopRed", "LeftTopGreen", "LeftTopBlue", "LeftTopAlpha",
        "RightTopRed", "RightTopGreen", "RightTopBlue", "RightTopAlpha",
        "LeftBottomRed", "LeftBottomGreen", "LeftBottomBlue", "LeftBottomAlpha",
        "RightBottomRed", "RightBottomGreen", "RightBottomBlue", "RightBottomAlpha",
        "PaneAlpha",
    ],
    "CLTP": ["Image1", "Image2", "Image3"],
    "CLIM": ["Rotation", "ScaleU", "ScaleV"],
    "CLMC": [
        "BlackColorRed", "BlackColorGreen", "BlackColorBlue", "BlackColorAlpha",
        "WhiteColorRed", "WhiteColorGreen", "WhiteColorBlue", "WhiteColorAlpha",
        "TextureColorBlendRatio",
        "TexColor0Red", "TexColor0Green", "TexColor0Blue", "TexColor0Alpha",
        "TexColor1Red", "TexColor1Green", "TexColor1Blue", "TexColor1Alpha",
        "TexColor2Red", "TexColor2Green", "TexColor2Blue", "TexColor2Alpha",
        "TevKonstantColor0Red", "TevKonstantColor0Green",
        "TevKonstantColor0Blue", "TevKonstantColor0Alpha",
        "TevKonstantColor1Red", "TevKonstantColor1Green",
        "TevKonstantColor1Blue", "TevKonstantColor1Alpha",
        "TevKonstantColor2Red", "TevKonstantColor2Green",
        "TevKonstantColor2Blue", "TevKonstantColor2Alpha",
    ],
}

CURVE_NAMES = {0: "Constant", 1: "Step", 2: "Hermite"}
ANIMATION_TARGET_NAMES = {0: "Pane", 1: "Material", 2: "UserData"}


class Reader:
    def __init__(self, data: bytes, endian: str):
        self.data = data
        self.endian = endian

    def unpack(self, fmt: str, offset: int):
        size = struct.calcsize(self.endian + fmt)
        if offset < 0 or offset + size > len(self.data):
            raise ValueError(f"Read outside file at 0x{offset:x} (size 0x{size:x})")
        return struct.unpack_from(self.endian + fmt, self.data, offset)

    def text(self, offset: int, size: int | None = None) -> str:
        if offset < 0 or offset >= len(self.data):
            raise ValueError(f"String offset outside file: 0x{offset:x}")
        end = len(self.data) if size is None else min(offset + size, len(self.data))
        nul = self.data.find(b"\0", offset, end)
        if nul >= 0:
            end = nul
        return self.data[offset:end].decode("utf-8", errors="replace")


def target_name(tag: str, target: int) -> str:
    names = TARGET_NAMES.get(tag, [])
    return names[target] if target < len(names) else f"Unknown_{target}"


def parse_tag_entry(reader: Reader, offset: int, tag: str) -> dict:
    index, target, curve, _padding, key_count, _reserved, key_offset = reader.unpack(
        "BBBBHHI", offset
    )
    keyframes = []
    cursor = offset + key_offset
    for _ in range(key_count):
        if curve == 2:
            frame, value, slope = reader.unpack("fff", cursor)
            cursor += 12
            keyframes.append({"frame": frame, "value": value, "slope": slope})
        else:
            frame, value, _padding = reader.unpack("fhH", cursor)
            cursor += 8
            keyframes.append({"frame": frame, "value": value})

    return {
        "index": index,
        "target": target,
        "target_name": target_name(tag, target),
        "curve_type": curve,
        "curve_name": CURVE_NAMES.get(curve, f"Unknown_{curve}"),
        "keyframes": keyframes,
    }


def parse_tag(reader: Reader, offset: int, animation_target: int) -> dict:
    unknown = None
    if animation_target == 2:
        unknown = reader.unpack("I", offset)[0]
        offset += 4

    tag = reader.data[offset:offset + 4].decode("ascii", errors="replace")
    entry_count = reader.unpack("B", offset + 4)[0]
    entry_offsets = reader.unpack(f"{entry_count}I", offset + 8) if entry_count else ()
    result = {
        "tag": tag,
        "type": TAG_TYPES.get(tag, "Unknown"),
        "entries": [parse_tag_entry(reader, offset + value, tag) for value in entry_offsets],
    }
    if unknown is not None:
        result["user_data_unknown"] = unknown
    return result


def parse_pai_entry(reader: Reader, offset: int) -> dict:
    name = reader.text(offset, 0x14)
    tag_count, animation_target = reader.unpack("BB", offset + 0x14)
    tag_offsets = reader.unpack(f"{tag_count}I", offset + 0x18) if tag_count else ()
    return {
        "name": name,
        "target": animation_target,
        "target_name": ANIMATION_TARGET_NAMES.get(
            animation_target, f"Unknown_{animation_target}"
        ),
        "tags": [parse_tag(reader, offset + value, animation_target) for value in tag_offsets],
    }


def parse_pat1(reader: Reader, start: int, version_major: int) -> dict:
    cursor = start + 8
    animation_order, group_count, name_offset, groups_offset = reader.unpack(
        "HHII", cursor
    )
    cursor += 12
    if version_major >= 8:
        cursor += 4
    start_frame, end_frame = reader.unpack("hh", cursor)
    child_binding = bool(reader.unpack("B", cursor + 4)[0])
    return {
        "animation_order": animation_order,
        "name": reader.text(start + name_offset),
        "start_frame": start_frame,
        "end_frame": end_frame,
        "child_binding": child_binding,
        "groups": [reader.text(start + groups_offset + index * 0x14, 0x14)
                   for index in range(group_count)],
    }


def parse_pai1(reader: Reader, start: int) -> dict:
    cursor = start + 8
    frame_size, loop, _padding, texture_count, entry_count, entry_table_offset = (
        reader.unpack("HBBHHI", cursor)
    )
    texture_table = cursor + 12
    texture_offsets = reader.unpack(f"{texture_count}I", texture_table) if texture_count else ()
    textures = [reader.text(texture_table + value) for value in texture_offsets]
    entry_table = start + entry_table_offset
    entry_offsets = reader.unpack(f"{entry_count}I", entry_table) if entry_count else ()
    return {
        "frame_size": frame_size,
        "loop": bool(loop),
        "textures": textures,
        "entries": [parse_pai_entry(reader, start + value) for value in entry_offsets],
    }


def parse_bclan(data: bytes) -> dict:
    if len(data) < 0x14 or data[:4] != b"CLAN":
        raise ValueError("Not a CLAN file")
    bom = data[4:6]
    if bom == b"\xff\xfe":
        endian = "<"
        byte_order = "little"
    elif bom == b"\xfe\xff":
        endian = ">"
        byte_order = "big"
    else:
        raise ValueError(f"Unknown byte-order mark: {bom.hex()}")

    reader = Reader(data, endian)
    header_size, version, declared_size, section_count, _padding = reader.unpack(
        "HIIHH", 6
    )
    version_parts = [
        version >> 24,
        (version >> 16) & 0xFF,
        (version >> 8) & 0xFF,
        version & 0xFF,
    ]
    output = {
        "format": "BCLAN",
        "byte_order": byte_order,
        "version": ".".join(str(value) for value in version_parts),
        "declared_file_size": declared_size,
        "actual_file_size": len(data),
        "sections": {},
    }

    cursor = header_size
    for _ in range(section_count):
        signature = data[cursor:cursor + 4].decode("ascii", errors="replace")
        section_size = reader.unpack("I", cursor + 4)[0]
        if section_size < 8 or cursor + section_size > len(data):
            raise ValueError(f"Invalid {signature} section size at 0x{cursor:x}")
        if signature == "pat1":
            output["sections"][signature] = parse_pat1(reader, cursor, version_parts[0])
        elif signature == "pai1":
            output["sections"][signature] = parse_pai1(reader, cursor)
        else:
            output["sections"].setdefault("unknown", []).append({
                "signature": signature,
                "offset": cursor,
                "size": section_size,
            })
        cursor += section_size
    return output


def main() -> int:
    if len(sys.argv) < 2:
        print("Usage: BclanBatchExtractor.py <file.bclan> [...]", file=sys.stderr)
        return 2

    converted = 0
    skipped = 0
    failed = 0
    for argument in sys.argv[1:]:
        source_path = os.path.abspath(argument)
        try:
            with open(source_path, "rb") as source_file:
                data = source_file.read()
            if data[:4] != b"CLAN":
                print(f"SKIP_NOT_BCLAN\t{source_path}")
                skipped += 1
                continue
            decoded = parse_bclan(data)
            output_path = source_path + ".json"
            with open(output_path, "w", encoding="utf-8") as output_file:
                json.dump(decoded, output_file, ensure_ascii=False, indent=2)
                output_file.write("\n")
            print(f"OK\t{source_path}")
            converted += 1
        except BaseException as exception:
            print(f"FAIL\t{source_path}\t{type(exception).__name__}\t{exception}")
            failed += 1

    print(f"SUMMARY\tconverted={converted}\tskipped={skipped}\tfailed={failed}")
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
