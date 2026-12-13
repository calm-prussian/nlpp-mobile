#!/usr/bin/env python3
"""Recover the original Friend Mode ordinary-action table from LovePlus+."""

from __future__ import annotations

import argparse
import hashlib
import json
import struct
from pathlib import Path
from typing import Sequence


SCHEMA = "loveplus-story-action-contract-v1"
IMAGE_BASE = 0x00100000
EXPECTED_CODE_BYTES = 8_126_464
EXPECTED_CODE_SHA256 = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"
EXPECTED_ACTION_BYTES = 1_668
EXPECTED_ACTION_SHA256 = "b366bdddd88701570d0e4da9d11f0c33314d4b093e472a376a76b74d00bd215c"
RESOURCE_ID = 0x005B0001
REGIONS = (
    ("action_resource_parser", 0x00670C10, 0x1E0,
     "9d39a90bf568ac28ea0f34a83603e75b9cb1f9fbef25becf82e6dca3d8402f11"),
    ("normal_category_copy_count", 0x00200168, 0xC8,
     "1638be1e7f4e59f05c03a5c13f83aed1673e648cbc3e0cadb99d48aa66b61c8d"),
    ("action_effect_lookup", 0x0020032C, 0x290,
     "4e121a6b9fb149dbb783514a369bee2e7778c2f192d5708acf36685f72c37e63"),
    ("action_writer", 0x00200648, 0x30,
     "aa047e54b9fe305a800158438af20492c924ed9c57b1789c1834b4a7d5a78282"),
    ("grade_resolver", 0x00200678, 0x228,
     "6b0910ce7ff1095124f2c283e306e78e1dbda3ee727f781e5116d2e22a132ca9"),
    ("candidate_builder", 0x00547C00, 0x534,
     "d4dcd5823bcf9908751ef49ed04c08096ef383c33be1932d3f9eb2fe8a8cc4a0"),
    ("category_02_tuple_producer", 0x004DF22C, 0x214,
     "7c7504c7934c9666e0c3c9f9d5932d20a3473dba39a2ce21a9f001d045d1ba6b"),
    ("friend_schedule_constructor", 0x0054A3EC, 0xD4,
     "7886cf2bfc2d024cf4c6e752d88b8c887cc6688dff8a57dac1cacbc2ff08e750"),
    ("friend_action_constructor", 0x001FF96C, 0x38,
     "84be5e11e2d8be7a8bce15f9e0da5579119eea11ab53360ef2f0c15d29605f6e"),
    ("realtime_action_constructor", 0x001FFCEC, 0x30,
     "d0201cf6afc1ff48df87e601a448c95b35ab6843ea379687c32b8ef4ddb2f30d"),
    ("friend_action_vtable", 0x008062D0, 0x30,
     "4b03a9ce70cb1d159cf5c8841279853d1d619637df975e6917252cc2a746e12e"),
    ("realtime_action_vtable", 0x00806300, 0x30,
     "3c41b3735acc39b3994a9094190b654a303d240c05224b2295c85ddb22b8b9e7"),
    ("realtime_effect_wrapper", 0x001FF9B4, 0x44,
     "6227078905cc4abe90997b47f1fc8fd1b3c0e6df90d0628fbbcbd855523411ed"),
    ("packed_effect_decoder", 0x001FFD48, 0x200,
     "6e79fc6dd7ed3882c76d0e8f1128348d966a67c766eef4816664cc7bcce9a71b"),
    ("ability_growth", 0x003E0A84, 0xFC,
     "426ff9b29d77306fc74c6846d15e548d4648c530b78c8f1e966002195d2e83de"),
    ("player_ability_constructor", 0x003E0D14, 0x50,
     "04ef419ad2abbc9409457d5d1030b0304df2a08e2ae363d75ed088e61898346f"),
    ("ability_modifier_resolver", 0x0048E430, 0x14C,
     "0cb5a8541e14d0f035840fe293dd095e7db769eee62cde0b72a432d966414f61"),
    ("ability_writeback", 0x004D2324, 0x334,
     "b4d0ce346e61a2a95f72f11f4280abe338f0bff54c649417e2cc8f14fe98f458"),
    ("friend_grade_call", 0x0054A880, 0x68,
     "e950fd98702aeef92c5622fcd3b7b2ca2422f27b5f9da980025cd6c664ce6e26"),
    ("ability_modifier_table", 0x007B6996, 0x3FC,
     "9e8562ccde73c8830a30deda6023115ab5721807963cb942f78f7933e603b6e0"),
    ("ability_modifier_filters", 0x007B6EDC, 0x24,
     "78d24d7316392feefc1e70426b24c12f3ca8fedfe6d93e008b47c73354d1007b"),
    ("ability_growth_tables", 0x007C6CD4, 0x2C,
     "4cd872e544634cf00f1b213603cc2c4843d8ef26d9f2120315580cbcd292f8c9"),
    ("grade_tables", 0x00790BD8, 0x3C,
     "0f4fb108860aaa5330cdda4c35f680759dbe6182d576a070909746a2580aeb13"),
)


class ContractError(ValueError):
    pass


def _sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def _read_locked(path: Path, size: int, digest: str, label: str) -> bytes:
    data = path.read_bytes()
    if len(data) != size or _sha256(data) != digest:
        raise ContractError(f"{label} identity differs from the verified LovePlus+ build")
    return data


def _verify_regions(code: bytes) -> list[dict]:
    result = []
    for name, address, size, digest in REGIONS:
        offset = address - IMAGE_BASE
        region = code[offset:offset + size]
        if len(region) != size or _sha256(region) != digest:
            raise ContractError(f"verified ARM region changed: {name}")
        result.append({
            "name": name,
            "address": f"0x{address:08x}",
            "bytes": size,
            "sha256": digest,
        })
    return result


def _chunks(data: bytes) -> dict[str, bytes]:
    chunks = {}
    offset = 0
    while offset + 8 <= len(data):
        tag = data[offset:offset + 4]
        size = struct.unpack_from("<I", data, offset + 4)[0]
        if tag == b"\0\0\0\0" and size == 0:
            break
        end = offset + 8 + size
        if end > len(data):
            raise ContractError("action.btbl chunk exceeds the file")
        name = tag.decode("ascii")
        if name in chunks:
            raise ContractError(f"action.btbl repeats chunk {name}")
        chunks[name] = data[offset + 8:end]
        offset = end
    if set(chunks) != {"LIST", "PRAM", "DATA", "STBL"}:
        raise ContractError("action.btbl chunk set differs")
    return chunks


def _parse_lists(payload: bytes) -> list[list[int]]:
    count = struct.unpack_from("<I", payload)[0]
    descriptor = 4
    values = descriptor + count * 8
    result = []
    for index in range(count):
        length, relative = struct.unpack_from("<II", payload, descriptor + index * 8)
        start = values + relative
        end = start + length * 2
        if end > len(payload):
            raise ContractError("LIST array exceeds its payload")
        result.append(list(struct.unpack_from(f"<{length}H", payload, start)))
    return result


def _parse_day_slots(payload: bytes) -> list[list[list[int]]]:
    day_count = struct.unpack_from("<I", payload)[0]
    descriptor = 4
    values = descriptor + day_count * 4 * 8
    result = []
    for day_kind in range(day_count):
        slots = []
        for slot in range(4):
            length, relative = struct.unpack_from(
                "<II", payload, descriptor + (day_kind * 4 + slot) * 8)
            start = values + relative
            end = start + length
            if end > len(payload):
                raise ContractError("STBL category list exceeds its payload")
            slots.append(list(payload[start:end]))
        result.append(slots)
    return result


def _resolve_record(lists: list[list[int]], category: int, variant: int, extra: int):
    if category >= len(lists[0]):
        return None
    value = lists[0][category]
    for selector in (variant, extra):
        if not value & 0x8000:
            break
        branch = lists[value & 0x7FFF]
        if selector >= len(branch):
            return None
        value = branch[selector]
    return None if value & 0x8000 else value


def _signed_byte(value: int) -> int:
    value &= 0xFF
    return value - 0x100 if value & 0x80 else value


def build_document(code_path: Path, action_path: Path) -> dict:
    code = _read_locked(code_path, EXPECTED_CODE_BYTES, EXPECTED_CODE_SHA256, "code.bin")
    action = _read_locked(
        action_path, EXPECTED_ACTION_BYTES, EXPECTED_ACTION_SHA256, "action.btbl")
    regions = _verify_regions(code)
    chunks = _chunks(action)
    lists = _parse_lists(chunks["LIST"])
    parameters = list(struct.unpack(f"<{len(chunks['PRAM']) // 2}h", chunks["PRAM"]))
    if len(chunks["DATA"]) % 6:
        raise ContractError("DATA is not an array of six-byte action records")
    records = []
    for index in range(len(chunks["DATA"]) // 6):
        row = struct.unpack_from("<4b2b", chunks["DATA"], index * 6)
        if any(value < 0 or value >= len(parameters) for value in row[:4]):
            raise ContractError("DATA references a missing PRAM value")
        packed = [parameters[value] for value in row[:4]]
        records.append({
            "index": index,
            "parameter_indices": list(row[:4]),
            "packed_ability_parameters": packed,
            "friend_mode_ability_points": [_signed_byte(value >> 8) for value in packed],
            "real_time_mode_ability_points": [_signed_byte(value) * 3 for value in packed],
            "action_point": row[4],
            "fatigue_point": row[5],
        })
    day_slots = _parse_day_slots(chunks["STBL"])
    categories = sorted({value for day in day_slots for slot in day for value in slot})
    default_rows = []
    for category in categories:
        record = _resolve_record(lists, category, 0, 0)
        default_rows.append({
            "category": category,
            "category_hex": f"0x{category:02x}",
            "variant": 0,
            "extra": 0,
            "record": record,
            "effect": records[record] if record is not None else None,
        })
    variant_table_pointer = struct.unpack_from(
        "<I", code, 0x004DF438 - IMAGE_BASE)[0]
    category_02_variants = list(code[
        variant_table_pointer - IMAGE_BASE:
        variant_table_pointer - IMAGE_BASE + 8])
    if category_02_variants != [7, 11, 21, 22, 23, 32, 39, 40]:
        raise ContractError("category 0x02 commit-time variant table differs")
    # Hash-locked CMP/MOVEQ immediate pairs in the actual tuple producer.
    # The default branch leaves extra=0 and does not draw another random value.
    extra_counts = {}
    for compare_address, move_address in ((0x4DF2EC, 0x4DF2F4),
                                          (0x4DF2FC, 0x4DF300),
                                          (0x4DF308, 0x4DF30C)):
        compare, = struct.unpack_from('<I', code, compare_address - IMAGE_BASE)
        move, = struct.unpack_from('<I', code, move_address - IMAGE_BASE)
        if compare & 0xFFFFFF00 != 0xE3500000 or move & 0xFFFFFF00 != 0x03A01000:
            raise ContractError('Unexpected outing producer immediate encoding')
        extra_counts[str(compare & 255)] = move & 255
    outing_rows = []
    for variant in category_02_variants:
        for extra in range(extra_counts.get(str(variant), 1)):
            record = _resolve_record(lists, 2, variant, extra)
            effect = records[record] if record is not None else {
                'packed_ability_parameters': [0] * 4, 'action_point': 0, 'fatigue_point': 0}
            outing_rows.append(dict(variant=variant, extra=extra, record=record, effect=effect))
    modifier_values = struct.unpack_from(
        "<510h", code, 0x007B6996 - IMAGE_BASE)
    modifier_rows = [list(modifier_values[index:index + 5])
                     for index in range(0, len(modifier_values), 5)]
    filter_values = struct.unpack_from(
        "<18h", code, 0x007B6EDC - IMAGE_BASE)
    modifier_filters = [
        {
            "modifier": filter_values[index],
            "category_02_variant": filter_values[index + 1],
        }
        for index in range(0, len(filter_values), 3)
    ]
    # Native consumers supply the table pointers; preserve binary32 values
    # rather than maintaining a second handwritten decimal copy.
    def pointer(literal: int) -> int:
        return struct.unpack_from('<I', code, literal - IMAGE_BASE)[0]

    grade_weights = list(struct.unpack_from('<5f', code, pointer(0x2008AC) + 0x18 - IMAGE_BASE))
    grade_multipliers = list(struct.unpack_from('<5f', code, pointer(0x2000EC) - IMAGE_BASE))
    def mov_immediate(address: int) -> int:
        word = struct.unpack_from('<I', code, address - IMAGE_BASE)[0]
        if word & 0xFFFF0000 != 0xE3A00000:
            raise ContractError(f'Expected ARM MOV immediate at {address:#x}')
        value, rotation = word & 0xff, ((word >> 8) & 0xf) * 2
        return ((value >> rotation) | (value << (32 - rotation))) & 0xffffffff

    player_minimum = mov_immediate(0x3E0D14)
    player_maximum = mov_immediate(0x3E0D1C)
    player_initial = mov_immediate(0x3E0D24)
    growth_thresholds = list(struct.unpack_from('<6h', code, pointer(0x3E0B8C) + 2 - IMAGE_BASE))
    growth_factors = list(struct.unpack_from('<7f', code, pointer(0x3E0B90) - IMAGE_BASE))
    growth_flag_factors = list(struct.unpack_from('<2f', code, 0x3E0B84 - IMAGE_BASE))
    return {
        "schema": SCHEMA,
        "source": {
            "resource_id": RESOURCE_ID,
            "resource_id_hex": f"0x{RESOURCE_ID:08x}",
            "resource_rule": "physical Package_N = high16 - 1; descriptor = low16 - 1",
            "physical_package": 90,
            "descriptor_index": 0,
            "asset": "Image/Package_00090/action.btbl",
            "bytes": len(action),
            "sha256": _sha256(action),
        },
        "verified_arm_regions": regions,
        "effect_source_dispatch": {
            "friend": {
                "constructor": "0x001ff96c",
                "vtable": "0x008062d0",
                "source_writer": f"0x{struct.unpack_from('<I', code, 0x8062D0 + 0x24 - IMAGE_BASE)[0]:08x}",
                "source_multiplier": 1,
                "packed_lane": "signed_high_byte",
            },
            "real_time": {
                "constructor": "0x001ffcec",
                "vtable": "0x00806300",
                "source_writer": f"0x{struct.unpack_from('<I', code, 0x806300 + 0x24 - IMAGE_BASE)[0]:08x}",
                "source_multiplier": 3,
                "packed_lane": "signed_low_byte",
            },
            "packed_lane_selection": "1ffd30 uses real strcmp 2fe040: rtm equal selects signed low byte; Friend constructor adv differs and selects signed high byte",
            "scope": "Resource source values before grade, modifiers and growth; category 0x02 commit adjustment is separate",
        },
        "layout": {
            "list_array_count": len(lists),
            "parameter_count": len(parameters),
            "action_record_count": len(records),
            "day_kind_count": len(day_slots),
            "slots_per_day": 4,
        },
        "day_kind_slots": [
            {"day_kind": index, "slots": slots}
            for index, slots in enumerate(day_slots)
        ],
        "parameters": parameters,
        "action_records": records,
        "ordinary_categories": default_rows,
        "category_02_tuple_producer": {
            "source": "code.bin FUN_004df22c",
            "selection_time": "schedule_commit",
            "variants": category_02_variants,
            "extra_counts": extra_counts,
            "other_variants_extra": 0,
            "variant_21_extra_4": "action.btbl bounds miss; zero-effect record",
            "resolved_rows": outing_rows,
        },
        "grade": {
            "unresolved_value": 5,
            "neutral_weights": grade_weights,
            "ability_multipliers": grade_multipliers,
            "dynamic_bias_thresholds": [-64, -32, -8, 8, 32, 64],
            "friend_mode_bias_input": 0,
            "negative_effect_uses_grade_multiplier": False,
        },
        "ability_writeback": {
            "friend_mode_parameter_lane": "signed high byte, no wrapper multiplier",
            "real_time_parameter_lane": "signed low byte times 3",
            "effect_range": [-player_maximum, player_maximum],
            "effect_range_source": "4d2324 reads destination ability record+0x0a, not the source record bound",
            "player_range": [player_minimum, player_maximum],
            "player_initial_value": player_initial,
            "rounding": "truncate_toward_zero",
            "positive_growth_thresholds": growth_thresholds,
            "positive_growth_factors": growth_factors,
            "positive_growth_flag_factors": growth_flag_factors,
            "modifier_rows_percent_and_duration": modifier_rows,
            "category_02_modifier_filters": modifier_filters,
        },
        "release_blockers": [],
    }


def _csharp_int_array(values: Sequence[int]) -> str:
    return "{ " + ", ".join(str(value) for value in values) + " }"


def _csharp_float_array(values: Sequence[float]) -> str:
    # Nine significant digits round-trip every original IEEE binary32 value.
    return "{ " + ", ".join(f"{value:.9g}f" for value in values) + " }"


def render_csharp(document: dict) -> str:
    rows = document["ordinary_categories"]
    categories = [row["category"] for row in rows]
    packed = [row["effect"]["packed_ability_parameters"] for row in rows]
    action_points = [row["effect"]["action_point"] for row in rows]
    fatigue_points = [row["effect"]["fatigue_point"] for row in rows]
    days = []
    for row in document["day_kind_slots"]:
        slots = ", ".join(
            "new byte[] " + _csharp_int_array(slot)
            for slot in row["slots"])
        days.append("            new byte[][] { " + slots + " }")
    day_rows = ",\n".join(days)
    packed_rows = ",\n".join(
        "            " + _csharp_int_array(row) for row in packed)
    category_values = ", ".join(f"0x{value:02x}" for value in categories)
    grade_multipliers = ", ".join(
        f"{value:g}f" for value in document["grade"]["ability_multipliers"])
    writeback = document['ability_writeback']
    modifiers = writeback['modifier_rows_percent_and_duration']
    modifier_rows = ',\n'.join('            ' + ', '.join(map(str, row)) for row in modifiers)
    filters = writeback['category_02_modifier_filters']
    outings = document['category_02_tuple_producer']
    outing_rows = ',\n'.join('            ' + _csharp_int_array(
        [row['variant'], row['extra']] + row['effect']['packed_ability_parameters'] +
        [row['effect']['action_point'], row['effect']['fatigue_point']])
        for row in outings['resolved_rows'])
    return f"""// <auto-generated>
// Generated by tools/LovePlusStoryActionContract.py from the hash-locked
// LovePlus+ code.bin and action.btbl. Do not edit by hand.
// </auto-generated>

namespace LovePlus.Scenario
{{
    internal static class LovePlusStoryActionContract
    {{
        internal const int PlayerAbilityMinimum = {writeback['player_range'][0]};
        internal const int PlayerAbilityMaximum = {writeback['player_range'][1]};
        internal const int PlayerAbilityInitial = {writeback['player_initial_value']};

        internal static readonly ushort[] OutingVariants =
            {_csharp_int_array(outings['variants'])};

        internal static readonly uint[] OutingExtraCounts =
            {_csharp_int_array([outings['extra_counts'].get(str(v), 1) for v in outings['variants']])};

        // variant, extra, four PRAM values, action point, fatigue point.
        // Includes the original producer's valid tuple with a DATA bounds miss.
        internal static readonly int[,] OutingRows =
        {{
{outing_rows}
        }};

        internal static readonly byte[][][] DaySlotCategories =
        {{
{day_rows}
        }};

        internal static readonly byte[] OrdinaryCategories =
            {{ {category_values} }};

        internal static readonly int[,] PackedAbilityParameters =
        {{
{packed_rows}
        }};

        internal static readonly int[] ActionPoints =
            {_csharp_int_array(action_points)};

        internal static readonly int[] FatiguePoints =
            {_csharp_int_array(fatigue_points)};

        internal static readonly int[] GradeWeights =
            {_csharp_int_array([int(value) for value in document["grade"]["neutral_weights"]])};

        internal static readonly float[] GradeMultipliers =
            {{ {grade_multipliers} }};

        internal static readonly int[] AbilityGrowthThresholds =
            {_csharp_int_array(writeback['positive_growth_thresholds'])};

        internal static readonly float[] AbilityGrowthFactors =
            {_csharp_float_array(writeback['positive_growth_factors'])};

        internal static readonly float[] AbilityGrowthFlagFactors =
            {_csharp_float_array(writeback['positive_growth_flag_factors'])};

        internal const int AbilityModifierCount = {len(modifiers)};
        internal static readonly short[] AbilityModifierRows =
        {{
{modifier_rows}
        }};

        internal static readonly int[] AbilityModifierFilterIndices =
            {_csharp_int_array([row['modifier'] for row in filters])};

        internal static readonly ushort[] AbilityModifierFilterVariants =
            {_csharp_int_array([row['category_02_variant'] for row in filters])};
    }}
}}
"""


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--code", type=Path,
                        default=Path("extracted/partition0/exefs/code.bin"))
    parser.add_argument("--action", type=Path,
                        default=Path("extracted/partition0/romfs/Image/Package_00090/action.btbl"))
    parser.add_argument("--output", type=Path,
                        default=Path("resource/scripts/runtime/story_action_contract_v1.json"))
    parser.add_argument(
        "--csharp-output",
        type=Path,
        default=Path(
            "Assets/LovePlusRuntime/Runtime/StoryMode/"
            "LovePlusStoryActionContract.Generated.cs"),
    )
    args = parser.parse_args(argv)
    document = build_document(args.code, args.action)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + "\n")
    args.csharp_output.parent.mkdir(parents=True, exist_ok=True)
    args.csharp_output.write_text(render_csharp(document))
    print(f"validated {args.output}: original story action contract is reproducible")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
