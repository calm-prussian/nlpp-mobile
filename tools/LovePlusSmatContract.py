#!/usr/bin/env python3
"""Decode the original New Love Plus initial-hair SMAT material contract."""

from __future__ import annotations

import argparse
import hashlib
import json
import struct
import xml.etree.ElementTree as ElementTree
from pathlib import Path
from typing import Any, Iterable, Sequence


ROOT = Path(__file__).resolve().parents[1]
SCHEMA = "loveplus-initial-hair-smat-contract-v1"
DEFAULT_OUTPUT = ROOT / "docs/learning/hair-smat-contract-v1.json"

CHARACTERS = (
    {
        "character": "manaka",
        "hair_model": "m_00_000",
        "hair_color_rgb": [38, 38, 41],
        "package": "Package_00239",
    },
    {
        "character": "rinko",
        "hair_model": "r_00_200",
        "hair_color_rgb": [38, 38, 51],
        "package": "Package_01563",
    },
    {
        "character": "nene",
        "hair_model": "n_00_100",
        "hair_color_rgb": [76, 51, 43],
        "package": "Package_00924",
    },
)

COMBINE_FUNCTIONS = {
    0: "replace",
    1: "modulate",
    2: "add",
    3: "add_signed",
    4: "interpolate",
    5: "subtract",
    6: "dot3_rgb",
    7: "dot3_rgba",
    8: "multiply_add",
    9: "add_multiply",
}
SOURCES = {
    0: "primary_color",
    1: "fragment_primary",
    2: "fragment_secondary",
    3: "texture_0",
    4: "texture_1",
    5: "texture_2",
    6: "texture_3",
    13: "previous_buffer",
    14: "constant",
    15: "previous",
}
RGB_OPERANDS = {
    0: "color",
    1: "one_minus_color",
    2: "alpha",
    3: "one_minus_alpha",
    4: "red",
    5: "one_minus_red",
    8: "green",
    9: "one_minus_green",
    12: "blue",
    13: "one_minus_blue",
}
ALPHA_OPERANDS = {
    0: "alpha",
    1: "one_minus_alpha",
    2: "red",
    3: "one_minus_red",
    4: "green",
    5: "one_minus_green",
    6: "blue",
    7: "one_minus_blue",
}
MIN_FILTERS = {
    1: "nearest_mipmap_nearest",
    2: "nearest_mipmap_linear",
    4: "linear_mipmap_nearest",
    5: "linear_mipmap_linear",
}
MAG_FILTERS = {0: "nearest", 1: "linear"}
WRAPS = {
    0: "clamp_to_edge",
    1: "clamp_to_border",
    2: "repeat",
    3: "mirrored_repeat",
}
MATC_NAMES = (
    "emission",
    "ambient",
    "diffuse",
    "specular_0",
    "specular_1",
    "constant_0",
    "constant_1",
    "constant_2",
    "constant_3",
    "constant_4",
    "constant_5",
)


class SmatError(ValueError):
    pass


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def sha256(path: Path) -> str:
    return sha256_bytes(path.read_bytes())


def _u32(data: bytes, offset: int) -> int:
    if offset < 0 or offset + 4 > len(data):
        raise SmatError(f"u32 outside SMAT at {offset:#x}")
    return struct.unpack_from("<I", data, offset)[0]


def parse_smat(path: Path) -> dict[str, Any]:
    data = path.read_bytes()
    if len(data) < 8 or data[:4] != b"SMAT":
        raise SmatError(f"not a SMAT file: {path}")
    material_count = _u32(data, 4)
    table_end = 8 + material_count * 4
    if table_end > len(data) or (material_count == 0 and len(data) != 8):
        raise SmatError(f"invalid SMAT material table: {path}")
    offsets = [_u32(data, 8 + index * 4) for index in range(material_count)]
    if offsets != sorted(offsets) or (offsets and offsets[0] < table_end):
        raise SmatError(f"invalid SMAT material offsets: {path}")

    materials = []
    for material_index, start in enumerate(offsets):
        end = offsets[material_index + 1] if material_index + 1 < len(offsets) else len(data)
        if start >= end or end > len(data):
            raise SmatError(f"invalid SMAT material range: {path}")
        chunks = []
        cursor = start
        while cursor + 8 <= end:
            tag_bytes = data[cursor : cursor + 4]
            if tag_bytes == b"\x00\x00\x00\x00":
                break
            try:
                tag = tag_bytes.decode("ascii")
            except UnicodeDecodeError as exception:
                raise SmatError(
                    f"invalid SMAT chunk tag at {cursor:#x}: {path}"
                ) from exception
            size = _u32(data, cursor + 4)
            payload_start = cursor + 8
            payload_end = payload_start + size
            if payload_end > end:
                raise SmatError(
                    f"SMAT {tag} chunk crosses material boundary: {path}"
                )
            payload = data[payload_start:payload_end]
            chunks.append(
                {
                    "tag": tag,
                    "offset": cursor,
                    "payload_bytes": size,
                    "payload_sha256": sha256_bytes(payload),
                    "payload": payload,
                }
            )
            cursor = payload_end
        materials.append(
            {
                "index": material_index,
                "offset": start,
                "bytes": end - start,
                "chunks": chunks,
            }
        )
    return {
        "path": path,
        "bytes": len(data),
        "sha256": sha256_bytes(data),
        "material_count": material_count,
        "materials": materials,
    }


def one_chunk(material: dict[str, Any], tag: str) -> dict[str, Any]:
    matches = [chunk for chunk in material["chunks"] if chunk["tag"] == tag]
    if len(matches) != 1:
        raise SmatError(
            f"material {material['index']} expected one {tag}, got {len(matches)}"
        )
    return matches[0]


def argb(payload: bytes) -> list[int]:
    if len(payload) != 4:
        raise SmatError("ARGB color must contain exactly four bytes")
    return list(payload)


def decode_matc(chunk: dict[str, Any]) -> dict[str, Any]:
    payload = chunk["payload"]
    if len(payload) != len(MATC_NAMES) * 4:
        raise SmatError(f"MATC payload has unexpected size {len(payload)}")
    colors = {
        name: argb(payload[index * 4 : index * 4 + 4])
        for index, name in enumerate(MATC_NAMES)
    }
    return {
        "payload_sha256": chunk["payload_sha256"],
        "channel_order": "ARGB",
        "colors": colors,
        "constant_1_argb": colors["constant_1"],
    }


def _parameter_values(xml_path: Path, name: str) -> list[str]:
    root = ElementTree.parse(xml_path).getroot()
    for parameter in root.findall("./Parameters/Parameter"):
        if parameter.attrib.get("Name") != name:
            continue
        values = parameter.findall("./Values/Value")
        if values:
            return [(value.text or "").strip() for value in values]
        value = parameter.find("./Value")
        return [] if value is None else [(value.text or "").strip()]
    raise SmatError(f"{xml_path} has no {name} parameter")


def texture_table(mdl_xml: Path) -> list[str]:
    return [
        Path(value).stem
        for value in _parameter_values(mdl_xml, "texi")
    ]


def texture_format(texi_xml: Path) -> int:
    values = _parameter_values(texi_xml, "format")
    if len(values) != 1:
        raise SmatError(f"{texi_xml} has invalid format parameter")
    return int(values[0])


def semantic_for_texture(texture_name: str) -> str:
    if texture_name.endswith("_alb"):
        return "ha1"
    if texture_name.endswith("_sp"):
        return "spe"
    for semantic in ("ha1", "ha2", "spe"):
        if texture_name.endswith("_" + semantic):
            return semantic
    return "unknown"


def decode_texu(
    chunk: dict[str, Any],
    package_path: Path,
    names: Sequence[str],
) -> dict[str, Any]:
    payload = chunk["payload"]
    if len(payload) < 4:
        raise SmatError("TEXU payload is truncated")
    count = _u32(payload, 0)
    if len(payload) != 4 + count * 20:
        raise SmatError(
            f"TEXU count {count} disagrees with payload size {len(payload)}"
        )
    units = []
    for unit_index in range(count):
        offset = 4 + unit_index * 20
        texture_index = _u32(payload, offset)
        if texture_index >= len(names):
            raise SmatError(f"TEXU texture index {texture_index} is out of range")
        texture_name = names[texture_index]
        min_filter = payload[offset + 8]
        mag_filter = payload[offset + 9]
        wrap_u = payload[offset + 10]
        wrap_v = payload[offset + 11]
        reserved = [_u32(payload, offset + 12), _u32(payload, offset + 16)]
        texi_xml = package_path / f"{texture_name}.texi.xml"
        if not texi_xml.is_file():
            raise SmatError(f"TEXU source descriptor is missing: {texi_xml}")
        units.append(
            {
                "unit": unit_index,
                "texture_index": texture_index,
                "texture_name": texture_name,
                "semantic": semantic_for_texture(texture_name),
                "source_format": texture_format(texi_xml),
                "border_color_argb": argb(payload[offset + 4 : offset + 8]),
                "min_filter_raw": min_filter,
                "min_filter": MIN_FILTERS.get(min_filter, f"unknown_{min_filter}"),
                "mag_filter_raw": mag_filter,
                "mag_filter": MAG_FILTERS.get(mag_filter, f"unknown_{mag_filter}"),
                "wrap_u_raw": wrap_u,
                "wrap_u": WRAPS.get(wrap_u, f"unknown_{wrap_u}"),
                "wrap_v_raw": wrap_v,
                "wrap_v": WRAPS.get(wrap_v, f"unknown_{wrap_v}"),
                "reserved_u32": reserved,
            }
        )
    return {
        "payload_sha256": chunk["payload_sha256"],
        "unit_count": count,
        "units": units,
    }


def enum_name(values: dict[int, str], value: int, field: str) -> str:
    if value not in values:
        raise SmatError(f"unknown {field} enum {value}")
    return values[value]


def decode_comb(chunk: dict[str, Any]) -> dict[str, Any]:
    payload = chunk["payload"]
    if len(payload) < 5:
        raise SmatError("COMB payload is truncated")
    stage_count = payload[4]
    record_bytes = 19
    active_bytes = 5 + stage_count * record_bytes
    if active_bytes > len(payload) or len(payload) - active_bytes > 3:
        raise SmatError(
            f"COMB stage count {stage_count} disagrees with payload size {len(payload)}"
        )
    stages = []
    for stage_index in range(stage_count):
        offset = 5 + stage_index * record_bytes
        record = payload[offset : offset + record_bytes]
        stages.append(
            {
                "stage": stage_index,
                "raw": list(record),
                "rgb_function_raw": record[0],
                "rgb_function": enum_name(
                    COMBINE_FUNCTIONS, record[0], "RGB combine"
                ),
                # Verified by code.bin 0x125fa8 -> 0x127874 GPU commands.
                "alpha_function_raw": record[9],
                "alpha_function": enum_name(
                    COMBINE_FUNCTIONS, record[9], "alpha combine"
                ),
                "rgb_scale_raw": record[1],
                "rgb_scale": 1 << record[1] if record[1] < 3 else 1,
                "update_buffer_rgb": bool(record[2]),
                "rgb_sources_raw": list(record[3:6]),
                "rgb_sources": [
                    enum_name(SOURCES, value, "RGB source")
                    for value in record[3:6]
                ],
                "rgb_operands_raw": list(record[6:9]),
                "rgb_operands": [
                    enum_name(RGB_OPERANDS, value, "RGB operand")
                    for value in record[6:9]
                ],
                "alpha_scale_raw": record[10],
                "alpha_scale": 1 << record[10] if record[10] < 3 else 1,
                "update_buffer_alpha": bool(record[11]),
                "alpha_sources_raw": list(record[12:15]),
                "alpha_sources": [
                    enum_name(SOURCES, value, "alpha source")
                    for value in record[12:15]
                ],
                "alpha_operands_raw": list(record[15:18]),
                "alpha_operands": [
                    enum_name(ALPHA_OPERANDS, value, "alpha operand")
                    for value in record[15:18]
                ],
                "constant_selector": record[18],
                "constant": f"constant_{record[18]}",
            }
        )
    return {
        "payload_sha256": chunk["payload_sha256"],
        "buffer_color_argb": argb(payload[:4]),
        "active_stage_count": stage_count,
        "stage_record_bytes": record_bytes,
        "padding": list(payload[active_bytes:]),
        "stages": stages,
    }


def compact_chunk(chunk: dict[str, Any]) -> dict[str, Any]:
    return {
        key: value
        for key, value in chunk.items()
        if key != "payload"
    }


def build_hair_contract() -> dict[str, Any]:
    characters = []
    decoded_materials = []
    for profile in CHARACTERS:
        package_path = (
            ROOT
            / "resource/models/source_packages"
            / profile["package"]
        )
        model = profile["hair_model"]
        smat_path = package_path / f"{model}.smat"
        mdl_xml = package_path / f"{model}.mdl.xml"
        parsed = parse_smat(smat_path)
        material = parsed["materials"][0]
        names = texture_table(mdl_xml)
        material_contract = {
            "index": 0,
            "offset": material["offset"],
            "bytes": material["bytes"],
            "chunks": [compact_chunk(chunk) for chunk in material["chunks"]],
            "texu": decode_texu(
                one_chunk(material, "TEXU"),
                package_path,
                names,
            ),
            "matc_payload_sha256": one_chunk(
                material, "MATC"
            )["payload_sha256"],
            "comb_payload_sha256": one_chunk(
                material, "COMB"
            )["payload_sha256"],
        }
        decoded_materials.append(
            {
                "matc": decode_matc(one_chunk(material, "MATC")),
                "comb": decode_comb(one_chunk(material, "COMB")),
            }
        )
        characters.append(
            {
                **profile,
                "smat": {
                    "path": smat_path.relative_to(ROOT).as_posix(),
                    "bytes": parsed["bytes"],
                    "sha256": parsed["sha256"],
                    "material_count": parsed["material_count"],
                },
                "mdl_texture_table": names,
                "material_0": material_contract,
            }
        )
    matc_hashes = {
        material["matc"]["payload_sha256"]
        for material in decoded_materials
    }
    comb_hashes = {
        material["comb"]["payload_sha256"]
        for material in decoded_materials
    }
    if len(matc_hashes) != 1 or len(comb_hashes) != 1:
        raise SmatError(
            "the three initial hair material-0 programs are no longer shared"
        )
    return {
        "schema": SCHEMA,
        "authority": {
            "smat_parser": (
                "Ohana3DS Rebirth NewLovePlus/Model.cs validates the SMAT "
                "header, material offsets, MATC and TEXU record layout; this "
                "contract adds the previously unimplemented COMB payload."
            ),
            "pica_enums": (
                "devkitPro libctru include/3ds/gpu/enums.h and Ohana3DS "
                "RenderBase.cs"
            ),
            "code_bin_color_state": (
                "code.bin fashionSetHairColor owner +0x38..+0x3a and the "
                "0x4238a8/0x422eb0 20-entry RGB palette conversion"
            ),
        },
        "dynamic_constant_1_binding": {
            "status": "native_write_traced",
            "evidence": (
                "code.bin 0x5ba1cc copies renderer RGBA +0x6e4..+0x6f0 "
                "then calls 0x6b4900 operation 7 for each material, writing "
                "constant_1. COMB record decoding is verified by executing "
                "0x125fa8 and 0x127874; RGB scales are bytes 1, not 2."
            ),
        },
        "shared_material_0": decoded_materials[0],
        "characters": characters,
    }


def _source_value(
    name: str,
    *,
    texture_0: Sequence[float],
    texture_1: Sequence[float],
    constant: Sequence[float],
    fragment_primary: Sequence[float],
    fragment_secondary: Sequence[float],
    previous: Sequence[float],
    previous_buffer: Sequence[float],
) -> tuple[float, float, float, float]:
    values = {
        "primary_color": (0.0, 0.0, 0.0, 0.0),
        "fragment_primary": tuple(fragment_primary),
        "fragment_secondary": tuple(fragment_secondary),
        "texture_0": tuple(texture_0),
        "texture_1": tuple(texture_1),
        "texture_2": (0.0, 0.0, 0.0, 0.0),
        "texture_3": (0.0, 0.0, 0.0, 0.0),
        "previous_buffer": tuple(previous_buffer),
        "constant": tuple(constant),
        "previous": tuple(previous),
    }
    return values[name]  # type: ignore[return-value]


def _rgb_operand(
    value: Sequence[float],
    operand: str,
) -> tuple[float, float, float]:
    rgb = tuple(value[:3])
    if operand == "color":
        return rgb  # type: ignore[return-value]
    if operand == "one_minus_color":
        return tuple(1.0 - component for component in rgb)  # type: ignore[return-value]
    if operand == "alpha":
        return (value[3],) * 3
    if operand == "one_minus_alpha":
        return (1.0 - value[3],) * 3
    channel = {
        "red": 0,
        "one_minus_red": 0,
        "green": 1,
        "one_minus_green": 1,
        "blue": 2,
        "one_minus_blue": 2,
    }[operand]
    component = value[channel]
    if operand.startswith("one_minus_"):
        component = 1.0 - component
    return (component,) * 3


def _alpha_operand(value: Sequence[float], operand: str) -> float:
    channel = {
        "alpha": 3,
        "one_minus_alpha": 3,
        "red": 0,
        "one_minus_red": 0,
        "green": 1,
        "one_minus_green": 1,
        "blue": 2,
        "one_minus_blue": 2,
    }[operand]
    result = value[channel]
    return 1.0 - result if operand.startswith("one_minus_") else result


def _clamp(value: float) -> float:
    return min(1.0, max(0.0, value))


def _combine(function: str, values: Sequence[float]) -> float:
    if function == "replace":
        return values[0]
    if function == "modulate":
        return values[0] * values[1]
    if function == "add":
        return values[0] + values[1]
    if function == "add_signed":
        return values[0] + values[1] - 0.5
    if function == "interpolate":
        return values[0] * values[2] + values[1] * (1.0 - values[2])
    if function == "subtract":
        return values[0] - values[1]
    if function == "multiply_add":
        return values[0] * values[1] + values[2]
    if function == "add_multiply":
        return (values[0] + values[1]) * values[2]
    raise SmatError(f"scalar evaluator does not support {function}")


def evaluate_hair_program(
    program: dict[str, Any],
    *,
    texture_0: Sequence[float],
    texture_1: Sequence[float],
    constant_1: Sequence[float],
    fragment_primary: Sequence[float],
    fragment_secondary: Sequence[float],
) -> tuple[float, float, float, float]:
    previous = (0.0, 0.0, 0.0, 0.0)
    previous_buffer = tuple(
        component / 255.0 for component in program["buffer_color_argb"][1:]
    ) + (program["buffer_color_argb"][0] / 255.0,)
    for stage in program["stages"]:
        constant = (
            constant_1
            if stage["constant_selector"] == 1
            else (0.0, 0.0, 0.0, 1.0)
        )
        sources = [
            _source_value(
                source,
                texture_0=texture_0,
                texture_1=texture_1,
                constant=constant,
                fragment_primary=fragment_primary,
                fragment_secondary=fragment_secondary,
                previous=previous,
                previous_buffer=previous_buffer,
            )
            for source in stage["rgb_sources"]
        ]
        rgb_arguments = [
            _rgb_operand(source, operand)
            for source, operand in zip(sources, stage["rgb_operands"])
        ]
        rgb = tuple(
            _clamp(
                _combine(
                    stage["rgb_function"],
                    [argument[channel] for argument in rgb_arguments],
                )
                * stage["rgb_scale"]
            )
            for channel in range(3)
        )
        alpha_sources = [
            _source_value(
                source,
                texture_0=texture_0,
                texture_1=texture_1,
                constant=constant,
                fragment_primary=fragment_primary,
                fragment_secondary=fragment_secondary,
                previous=previous,
                previous_buffer=previous_buffer,
            )
            for source in stage["alpha_sources"]
        ]
        alpha_arguments = [
            _alpha_operand(source, operand)
            for source, operand in zip(alpha_sources, stage["alpha_operands"])
        ]
        alpha = _clamp(
            _combine(stage["alpha_function"], alpha_arguments)
            * stage["alpha_scale"]
        )
        previous = (*rgb, alpha)
    return previous


def write_json(path: Path, document: dict[str, Any]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(
        json.dumps(document, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )


def main(argv: Iterable[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Decode the three original initial-hair SMAT contracts."
    )
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument(
        "--check",
        action="store_true",
        help="Fail if the checked-in JSON differs from current source assets.",
    )
    arguments = parser.parse_args(argv)
    document = build_hair_contract()
    if arguments.check:
        if not arguments.output.is_file():
            raise SystemExit(f"missing contract: {arguments.output}")
        actual = json.loads(arguments.output.read_text(encoding="utf-8"))
        if actual != document:
            raise SystemExit(f"stale contract: {arguments.output}")
        print(f"Hair SMAT contract is current: {arguments.output}")
        return 0
    write_json(arguments.output, document)
    print(f"Wrote hair SMAT contract: {arguments.output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
