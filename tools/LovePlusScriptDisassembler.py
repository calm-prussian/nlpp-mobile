#!/usr/bin/env python3
"""Disassemble LovePlus+ SBN2 containers and SOB2 scenario bytecode.

The tool intentionally separates facts recovered from the binary format from
tentative semantic names.  Container layout, XOR decoding, instruction
boundaries, branch targets, native function IDs, and argument cleanup are
validated against the extracted LovePlus+ corpus.  A few VM operations whose
exact game-facing meaning is still unknown retain conservative names.

Examples:

    python3 tools/LovePlusScriptDisassembler.py disasm \
        extracted/partition0/romfs/script/bin/NLP_01/t000.sbin2

    python3 tools/LovePlusScriptDisassembler.py validate \
        extracted/partition0/romfs/script/bin \
        --output resource/scripts/disassembly/validation.json
"""

from __future__ import annotations

import argparse
import json
import struct
import sys
from collections import Counter, defaultdict
from dataclasses import dataclass
from functools import cached_property
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Sequence, Tuple


SCHEMA = "loveplus-sob2-disassembly-v1"
VALIDATION_SCHEMA = "loveplus-sob2-validation-v1"
SCENARIO_IR_SCHEMA = "loveplus-scenario-ir-v6"
SCENARIO_IR_VALIDATION_SCHEMA = "loveplus-scenario-ir-validation-v6"


class FormatError(ValueError):
    """Raised when an SBN2, SOB2, or NDDC invariant is violated."""


def align(value: int, alignment: int = 8) -> int:
    return (value + alignment - 1) & -alignment


def require_range(data: bytes, offset: int, size: int, label: str) -> None:
    if offset < 0 or size < 0 or offset + size > len(data):
        raise FormatError(
            "{} at 0x{:x} needs {} bytes, buffer has {}".format(
                label, offset, size, len(data)
            )
        )


def read_be_u16(data: bytes, offset: int, label: str = "u16") -> int:
    require_range(data, offset, 2, label)
    return struct.unpack_from(">H", data, offset)[0]


def read_be_u32(data: bytes, offset: int, label: str = "u32") -> int:
    require_range(data, offset, 4, label)
    return struct.unpack_from(">I", data, offset)[0]


def read_be_s32(data: bytes, offset: int, label: str = "s32") -> int:
    require_range(data, offset, 4, label)
    return struct.unpack_from(">i", data, offset)[0]


def xor_crypt(data: bytes, start: int = 8, end: Optional[int] = None) -> bytes:
    """Apply the symmetric LovePlus+ position-dependent XOR stream.

    Positions are local to the current DBN2/SBN2/SOB2 stream.  SBN2 only uses
    its key for the container header and record table; embedded SOB2 byte
    ranges are separate encrypted streams with their own keys.
    """

    if len(data) < 8:
        raise FormatError("encrypted stream is shorter than its 8-byte header")
    if end is None:
        end = len(data)
    if start < 8 or end < start or end > len(data):
        raise FormatError(
            "invalid XOR range 0x{:x}..0x{:x} for {} bytes".format(
                start, end, len(data)
            )
        )

    output = bytearray(data)
    key = struct.unpack_from("<I", output, 4)[0]
    key_bytes = key.to_bytes(4, "little")
    seed = key_bytes[3]
    for position in range(start, end):
        mask = (key_bytes[position % 3] + seed * (position // 3)) & 0xFF
        output[position] ^= mask
    return bytes(output)


@dataclass(frozen=True)
class NativeFunction:
    function_id: int
    name: str
    string_offset: int


@dataclass
class FunctionRegistry:
    path: Path
    functions: List[NativeFunction]

    @classmethod
    def read(cls, path: Path) -> "FunctionRegistry":
        data = path.read_bytes()
        require_range(data, 0, 8, "NDDC header")
        if data[:4] != b"NDDC":
            raise FormatError("not an NDDC function registry: {}".format(path))
        count = struct.unpack_from("<I", data, 4)[0]
        require_range(data, 8, count * 8, "NDDC records")

        functions: List[NativeFunction] = []
        seen_names = set()
        for index in range(count):
            function_id, string_offset = struct.unpack_from("<II", data, 8 + index * 8)
            if function_id != index + 1:
                raise FormatError(
                    "NDDC function {} has ID {}, expected {}".format(
                        index, function_id, index + 1
                    )
                )
            if not 0 <= string_offset < len(data):
                raise FormatError(
                    "NDDC function {} string offset 0x{:x} is out of range".format(
                        function_id, string_offset
                    )
                )
            terminator = data.find(b"\0", string_offset)
            if terminator < 0:
                raise FormatError(
                    "NDDC function {} name is not NUL-terminated".format(function_id)
                )
            try:
                name = data[string_offset:terminator].decode("ascii")
            except UnicodeDecodeError as exception:
                raise FormatError(
                    "NDDC function {} name is not ASCII".format(function_id)
                ) from exception
            if not name or name in seen_names:
                raise FormatError(
                    "NDDC function {} has an empty or duplicate name {!r}".format(
                        function_id, name
                    )
                )
            seen_names.add(name)
            functions.append(NativeFunction(function_id, name, string_offset))
        return cls(path=path, functions=functions)

    @cached_property
    def by_id(self) -> Dict[int, NativeFunction]:
        return {function.function_id: function for function in self.functions}


@dataclass(frozen=True)
class Sbn2Record:
    index: int
    # The first eight bytes of an SBN2 record are deliberately stored in
    # plaintext.  Together they identify a callable SOB2 object; the low
    # sixteen bits of unknown1 are reserved for an entry selector in opcode
    # 0x16 tokens.  Keep the historical names in the public format for
    # compatibility, while exposing their recovered purpose through helpers.
    unknown0: int
    unknown1: int
    sob2_offset: int
    sob2_length: int

    @property
    def dispatch_route_high(self) -> int:
        return self.unknown0

    @property
    def dispatch_route_low(self) -> int:
        return self.unknown1

    def dispatch_token(self, entry_selector: int) -> int:
        if not 0 <= entry_selector <= 0xFFFF:
            raise FormatError(
                "SOB2 entry selector {} does not fit a dispatch token".format(
                    entry_selector
                )
            )
        if self.unknown1 & 0xFFFF:
            raise FormatError(
                "SBN2 route low word 0x{:08x} uses reserved selector bits".format(
                    self.unknown1
                )
            )
        return (self.unknown0 << 32) | self.unknown1 | entry_selector


@dataclass(frozen=True)
class Sob2EntryPoint:
    index: int
    selector: int
    code_offset: int


@dataclass(frozen=True)
class Sob2LocalDescriptor:
    index: int
    offset: int
    descriptor_type: int
    value: int
    raw: bytes

    def to_dict(self) -> dict:
        return {
            "index": self.index,
            "offset": self.offset,
            "offset_hex": "0x{:x}".format(self.offset),
            "descriptor_type": self.descriptor_type,
            "descriptor_type_hex": "0x{:02x}".format(self.descriptor_type),
            "value": self.value,
            "value_hex": "0x{:06x}".format(self.value),
            "raw_hex": self.raw.hex(),
        }


@dataclass
class Instruction:
    offset: int
    opcode: int
    word_count: int
    payload: bytes
    size: int
    mnemonic: str
    semantic_status: str
    operands: Dict[str, object]

    @property
    def raw(self) -> bytes:
        if self.opcode == 0 and self.size == 1:
            return bytes([self.opcode])
        return bytes([self.opcode, self.word_count]) + self.payload

    def to_dict(self) -> dict:
        result = {
            "offset": self.offset,
            "offset_hex": "0x{:x}".format(self.offset),
            "size": self.size,
            "opcode": self.opcode,
            "opcode_hex": "0x{:02x}".format(self.opcode),
            "mnemonic": self.mnemonic,
            "semantic_status": self.semantic_status,
            "word_count": self.word_count,
            "payload_hex": self.payload.hex(),
            "raw_hex": self.raw.hex(),
        }
        if self.payload:
            result["payload_words_be"] = [
                read_be_u16(self.payload, offset)
                for offset in range(0, len(self.payload), 2)
            ]
        if self.operands:
            result["operands"] = self.operands
        return result


# Mnemonics tied directly to behavior in the ARM VM dispatcher are marked
# verified.  Runtime slot domains keep conservative names where needed.
OPCODE_INFO: Dict[int, Tuple[str, str]] = {
    0x00: ("END_STREAM", "verified"),
    0x01: ("PUSH_ACC", "verified"),
    0x02: ("POP_ACC", "verified"),
    0x03: ("DROP_STACK", "verified"),
    0x10: ("JUMP", "verified"),
    0x11: ("JUMP_IF_FLAG", "verified"),
    0x12: ("JUMP_IF_NOT_FLAG", "verified"),
    0x13: ("RETURN", "verified"),
    0x16: ("DISPATCH_TOKEN64", "verified-script-call"),
    0x20: ("TEST_ACC", "verified"),
    0x21: ("TEST_EQUAL", "verified"),
    0x30: ("LOAD_ZERO", "verified"),
    0x31: ("LOAD_ONE", "verified"),
    0x32: ("LOAD_U16", "verified"),
    0x33: ("LOAD_U32", "verified"),
    0x34: ("BOOL", "verified"),
    0x35: ("NEGATE", "verified"),
    0x40: ("LOAD_ARGUMENT_SLOT", "verified"),
    0x41: ("LOAD_GLOBAL_SLOT", "verified"),
    0x42: ("LOAD_LOCAL_SLOT", "verified"),
    0x44: ("STORE_GLOBAL_SLOT", "verified"),
    0x45: ("STORE_LOCAL_SLOT", "verified"),
    0x50: ("ADD", "verified"),
    0x51: ("SUBTRACT", "verified"),
    0x52: ("MULTIPLY", "verified"),
    0x53: ("DIVIDE", "verified"),
    0x54: ("BIT_AND", "verified"),
    0x55: ("BIT_OR", "verified"),
    0x57: ("COMPARE_EQUAL", "verified"),
    0x58: ("COMPARE_NOT_EQUAL", "verified"),
    0x59: ("COMPARE_GE_UNSIGNED", "verified"),
    0x5A: ("COMPARE_GT_UNSIGNED", "verified"),
    0x5B: ("COMPARE_LE_UNSIGNED", "verified"),
    0x5C: ("COMPARE_LT_UNSIGNED", "verified"),
    0x83: ("DISPATCH_ID", "verified-structure"),
    0x84: ("DISPATCH_ID_GROUP", "verified-structure"),
    0x87: ("CALL_NATIVE", "verified"),
}


EXPECTED_WORD_COUNTS: Dict[int, Tuple[int, ...]] = {
    0x01: (0,),
    0x02: (0,),
    0x03: (1,),
    0x10: (2,),
    0x11: (2,),
    0x12: (2,),
    0x13: (0,),
    0x16: (4,),
    0x20: (0,),
    0x21: (0,),
    0x30: (0,),
    0x31: (0,),
    0x32: (1,),
    0x33: (2,),
    0x34: (0,),
    0x35: (0,),
    0x40: (1,),
    0x41: (1,),
    0x42: (1,),
    0x44: (1,),
    0x45: (1,),
    0x50: (0,),
    0x51: (0,),
    0x52: (0,),
    0x53: (0,),
    0x54: (0,),
    0x55: (0,),
    0x57: (0,),
    0x58: (0,),
    0x59: (0,),
    0x5A: (0,),
    0x5B: (0,),
    0x5C: (0,),
    0x83: (1,),
    0x87: (2,),
}


SLOT_OPCODES = {0x40, 0x41, 0x42, 0x44, 0x45}
BRANCH_OPCODES = {0x10, 0x11, 0x12}

BINARY_OPERATORS = {
    0x50: "add",
    0x51: "subtract",
    0x52: "multiply",
    0x53: "divide",
    0x54: "bit_and",
    0x55: "bit_or",
    0x57: "equal",
    0x58: "not_equal",
    0x59: "greater_or_equal_unsigned",
    0x5A: "greater_than_unsigned",
    0x5B: "less_or_equal_unsigned",
    0x5C: "less_than_unsigned",
}

SLOT_DOMAINS = {
    0x40: "argument",
    0x41: "global",
    0x42: "local",
    0x44: "global",
    0x45: "local",
}


@dataclass
class Sob2Object:
    source: Path
    object_index: int
    container_offset: int
    encrypted: bytes
    decrypted: bytes
    key: int
    entry_table_end: int
    auxiliary_size: int
    auxiliary_count: int
    local_descriptor_offset: int
    local_storage_size: int
    local_descriptor_count: int
    signature: bytes
    entry_points: List[Sob2EntryPoint]
    auxiliary_descriptors: List[Sob2LocalDescriptor]
    local_descriptors: List[Sob2LocalDescriptor]
    code_start: Optional[int]
    instructions: List[Instruction]

    @classmethod
    def from_bytes(
        cls,
        data: bytes,
        source: Path,
        object_index: int = 0,
        container_offset: int = 0,
        registry: Optional[FunctionRegistry] = None,
    ) -> "Sob2Object":
        require_range(data, 0, 0x40, "SOB2 header")
        if data[:4] != b"SOB2":
            raise FormatError(
                "object {} at 0x{:x} is not SOB2: {}".format(
                    object_index, container_offset, source
                )
            )
        key = struct.unpack_from("<I", data, 4)[0]
        decrypted = xor_crypt(data)
        fields = struct.unpack_from(">7I", decrypted, 8)
        (
            entry_count,
            entry_table_end,
            auxiliary_size,
            auxiliary_count,
            local_descriptor_offset,
            local_storage_size,
            local_descriptor_count,
        ) = fields

        expected_entry_table_end = 0x40 + entry_count * 8
        if entry_table_end != expected_entry_table_end:
            raise FormatError(
                "SOB2 object {} entry table ends at 0x{:x}, expected 0x{:x}".format(
                    object_index, entry_table_end, expected_entry_table_end
                )
            )
        require_range(decrypted, 0x40, entry_count * 8, "SOB2 entry table")

        entry_points = []
        for index in range(entry_count):
            selector, code_offset = struct.unpack_from(">2I", decrypted, 0x40 + index * 8)
            entry_points.append(Sob2EntryPoint(index, selector, code_offset))

        if auxiliary_size != auxiliary_count * 4:
            raise FormatError(
                "SOB2 object {} auxiliary table has {} bytes for {} descriptors".format(
                    object_index, auxiliary_size, auxiliary_count
                )
            )
        expected_local_descriptor_offset = entry_table_end + auxiliary_size
        if local_descriptor_offset != expected_local_descriptor_offset:
            raise FormatError(
                "SOB2 object {} local descriptors start at 0x{:x}, expected 0x{:x}".format(
                    object_index,
                    local_descriptor_offset,
                    expected_local_descriptor_offset,
                )
            )
        require_range(
            decrypted,
            entry_table_end,
            auxiliary_size,
            "SOB2 auxiliary descriptor table",
        )
        auxiliary_descriptors = []
        for index in range(auxiliary_count):
            offset = entry_table_end + index * 4
            raw = decrypted[offset : offset + 4]
            auxiliary_descriptors.append(
                Sob2LocalDescriptor(
                    index=index,
                    offset=offset,
                    descriptor_type=raw[0],
                    value=int.from_bytes(raw[1:], "big"),
                    raw=raw,
                )
            )

        require_range(
            decrypted,
            local_descriptor_offset,
            local_descriptor_count * 4,
            "SOB2 local descriptor table",
        )
        local_descriptors = []
        for index in range(local_descriptor_count):
            offset = local_descriptor_offset + index * 4
            raw = decrypted[offset : offset + 4]
            local_descriptors.append(
                Sob2LocalDescriptor(
                    index=index,
                    offset=offset,
                    descriptor_type=raw[0],
                    value=int.from_bytes(raw[1:], "big"),
                    raw=raw,
                )
            )

        code_start: Optional[int] = None
        instructions: List[Instruction] = []
        if entry_points:
            code_start = min(entry.code_offset for entry in entry_points)
            expected_code_start = align(
                local_descriptor_offset + local_descriptor_count * 4, 8
            )
            if code_start != expected_code_start:
                raise FormatError(
                    "SOB2 object {} code starts at 0x{:x}, expected 0x{:x}".format(
                        object_index, code_start, expected_code_start
                    )
                )
            instructions = parse_instructions(
                decrypted, code_start, object_index, registry
            )
            validate_instruction_graph(
                instructions, entry_points, len(decrypted), object_index, registry
            )

        return cls(
            source=source,
            object_index=object_index,
            container_offset=container_offset,
            encrypted=data,
            decrypted=decrypted,
            key=key,
            entry_table_end=entry_table_end,
            auxiliary_size=auxiliary_size,
            auxiliary_count=auxiliary_count,
            local_descriptor_offset=local_descriptor_offset,
            local_storage_size=local_storage_size,
            local_descriptor_count=local_descriptor_count,
            signature=decrypted[0x24:0x40],
            entry_points=entry_points,
            auxiliary_descriptors=auxiliary_descriptors,
            local_descriptors=local_descriptors,
            code_start=code_start,
            instructions=instructions,
        )

    def to_dict(self, route: Optional[Sbn2Record] = None) -> dict:
        result = {
            "index": self.object_index,
            "container_offset": self.container_offset,
            "container_offset_hex": "0x{:x}".format(self.container_offset),
            "length": len(self.encrypted),
            "key": self.key,
            "key_hex": "0x{:08x}".format(self.key),
            "header": {
                "entry_count": len(self.entry_points),
                "entry_table_end": self.entry_table_end,
                "auxiliary_size": self.auxiliary_size,
                "auxiliary_count": self.auxiliary_count,
                "local_descriptor_offset": self.local_descriptor_offset,
                "local_storage_size": self.local_storage_size,
                "local_descriptor_count": self.local_descriptor_count,
                "signature_hex": self.signature.hex(),
                "code_start": self.code_start,
            },
            "entry_points": [
                {
                    "index": entry.index,
                    "selector": entry.selector,
                    "code_offset": entry.code_offset,
                    "code_offset_hex": "0x{:x}".format(entry.code_offset),
                }
                for entry in self.entry_points
            ],
            "auxiliary_descriptors": [
                descriptor.to_dict() for descriptor in self.auxiliary_descriptors
            ],
            "local_descriptors": [
                descriptor.to_dict() for descriptor in self.local_descriptors
            ],
            "instruction_count": len(self.instructions),
            "instructions": [instruction.to_dict() for instruction in self.instructions],
        }
        if route is not None:
            result["route"] = {
                "unknown0": route.unknown0,
                "unknown0_hex": "0x{:08x}".format(route.unknown0),
                "unknown1": route.unknown1,
                "unknown1_hex": "0x{:08x}".format(route.unknown1),
                "dispatch_route_high": route.dispatch_route_high,
                "dispatch_route_high_hex": "0x{:08x}".format(
                    route.dispatch_route_high
                ),
                "dispatch_route_low": route.dispatch_route_low,
                "dispatch_route_low_hex": "0x{:08x}".format(
                    route.dispatch_route_low
                ),
                "sob2_offset": route.sob2_offset,
                "sob2_length": route.sob2_length,
            }
        return result


def parse_instructions(
    data: bytes,
    code_start: int,
    object_index: int,
    registry: Optional[FunctionRegistry],
) -> List[Instruction]:
    instructions: List[Instruction] = []
    position = code_start
    functions = {} if registry is None else registry.by_id

    while position < len(data):
        opcode = data[position]
        if position + 1 == len(data):
            if opcode != 0:
                raise FormatError(
                    "SOB2 object {} has truncated opcode 0x{:02x} at 0x{:x}".format(
                        object_index, opcode, position
                    )
                )
            name, status = OPCODE_INFO[0]
            instructions.append(
                Instruction(position, opcode, 0, b"", 1, name, status, {})
            )
            position += 1
            break

        word_count = data[position + 1]
        size = 2 + word_count * 2
        require_range(
            data,
            position,
            size,
            "SOB2 object {} instruction".format(object_index),
        )
        payload = data[position + 2 : position + size]
        mnemonic, status = OPCODE_INFO.get(
            opcode, ("OP_{:02X}".format(opcode), "unknown")
        )

        expected_counts = EXPECTED_WORD_COUNTS.get(opcode)
        if expected_counts is not None and word_count not in expected_counts:
            raise FormatError(
                "SOB2 object {} opcode 0x{:02x} at 0x{:x} has {} words, "
                "expected {}".format(
                    object_index, opcode, position, word_count, expected_counts
                )
            )
        if opcode == 0x84 and not 3 <= word_count <= 7:
            raise FormatError(
                "SOB2 object {} DISPATCH_ID_GROUP at 0x{:x} has {} words".format(
                    object_index, position, word_count
                )
            )

        operands: Dict[str, object] = {}
        if opcode == 0x03:
            operands["count"] = read_be_u16(payload, 0, "DROP_STACK count")
        elif opcode in BRANCH_OPCODES:
            relative = read_be_s32(payload, 0, "branch displacement")
            operands["relative"] = relative
            operands["target"] = position + size + relative
        elif opcode == 0x16:
            operands["token_high"] = read_be_u32(payload, 0, "token high")
            operands["token_low"] = read_be_u32(payload, 4, "token low")
            operands["token_hex"] = "0x{}".format(payload.hex())
            operands["target_route_high"] = operands["token_high"]
            operands["target_route_low"] = operands["token_low"] & 0xFFFF0000
            operands["entry_selector"] = operands["token_low"] & 0xFFFF
        elif opcode == 0x32:
            operands["value"] = read_be_u16(payload, 0, "LOAD_U16 value")
        elif opcode == 0x33:
            operands["value"] = read_be_u32(payload, 0, "LOAD_U32 value")
        elif opcode in SLOT_OPCODES:
            operands["slot"] = read_be_u16(payload, 0, "slot index")
        elif opcode == 0x83:
            operands["dispatch_id"] = read_be_u16(payload, 0, "dispatch ID")
        elif opcode == 0x84:
            words = [
                read_be_u16(payload, offset, "common group word")
                for offset in range(0, len(payload), 2)
            ]
            declared_count = words[0]
            dispatch_ids = words[1:]
            if declared_count != len(dispatch_ids):
                raise FormatError(
                    "SOB2 object {} dispatch group at 0x{:x} declares {}, has {} IDs".format(
                        object_index, position, declared_count, len(dispatch_ids)
                    )
                )
            operands["count"] = declared_count
            operands["dispatch_ids"] = dispatch_ids
        elif opcode == 0x87:
            function_id = read_be_u32(payload, 0, "native function ID")
            operands["function_id"] = function_id
            function = functions.get(function_id)
            if function is not None:
                operands["function"] = function.name

        instructions.append(
            Instruction(
                offset=position,
                opcode=opcode,
                word_count=word_count,
                payload=payload,
                size=size,
                mnemonic=mnemonic,
                semantic_status=status,
                operands=operands,
            )
        )
        position += size

    if position != len(data):
        raise FormatError(
            "SOB2 object {} instruction stream ended at 0x{:x}, size is 0x{:x}".format(
                object_index, position, len(data)
            )
        )
    return instructions


def validate_instruction_graph(
    instructions: List[Instruction],
    entry_points: List[Sob2EntryPoint],
    object_length: int,
    object_index: int,
    registry: Optional[FunctionRegistry],
) -> None:
    boundaries = {instruction.offset for instruction in instructions}
    for entry in entry_points:
        if entry.code_offset not in boundaries:
            raise FormatError(
                "SOB2 object {} entry {} points inside an instruction at 0x{:x}".format(
                    object_index, entry.index, entry.code_offset
                )
            )

    function_count = None if registry is None else len(registry.functions)
    for index, instruction in enumerate(instructions):
        if instruction.opcode in BRANCH_OPCODES:
            target = int(instruction.operands["target"])
            if target not in boundaries:
                raise FormatError(
                    "SOB2 object {} branch at 0x{:x} targets non-instruction 0x{:x}".format(
                        object_index, instruction.offset, target
                    )
                )
        if instruction.opcode == 0x87:
            function_id = int(instruction.operands["function_id"])
            if function_count is not None and not 1 <= function_id <= function_count:
                raise FormatError(
                    "SOB2 object {} native call at 0x{:x} uses invalid function ID {}".format(
                        object_index, instruction.offset, function_id
                    )
                )
            if index + 1 >= len(instructions) or instructions[index + 1].opcode != 0x03:
                raise FormatError(
                    "SOB2 object {} native call at 0x{:x} is not followed by DROP_STACK".format(
                        object_index, instruction.offset
                    )
                )
            stack_cleanup_count = int(
                instructions[index + 1].operands["count"]
            )
            if stack_cleanup_count < 1:
                raise FormatError(
                    "SOB2 object {} native call at 0x{:x} has no arity marker".format(
                        object_index, instruction.offset
                    )
                )
            instruction.operands["stack_cleanup_count"] = stack_cleanup_count
            instruction.operands["argument_count"] = stack_cleanup_count - 1

    if not instructions or instructions[-1].opcode != 0 or instructions[-1].offset != object_length - 1:
        raise FormatError(
            "SOB2 object {} does not end with a one-byte END_STREAM".format(object_index)
        )


@dataclass
class Sbn2File:
    path: Path
    data: bytes
    key: int
    entry_count: int
    object_count: int
    records: List[Sbn2Record]
    objects: List[Sob2Object]

    @classmethod
    def read(
        cls, path: Path, registry: Optional[FunctionRegistry] = None
    ) -> "Sbn2File":
        data = path.read_bytes()
        require_range(data, 0, 16, "SBN2 header")
        if data[:4] != b"SBN2":
            raise FormatError("not an SBN2 container: {}".format(path))
        key = struct.unpack_from("<I", data, 4)[0]

        header = xor_crypt(data, 8, 16)
        entry_count, object_count = struct.unpack_from(">2I", header, 8)
        if entry_count != object_count:
            raise FormatError(
                "SBN2 {} has {} entries but {} objects".format(
                    path, entry_count, object_count
                )
            )
        table_end = 16 + entry_count * 16
        require_range(data, 16, entry_count * 16, "SBN2 record table")
        table = xor_crypt(data, 8, table_end)

        records = []
        objects = []
        expected_offset = align(table_end, 8)
        for index in range(entry_count):
            record_offset = 16 + index * 16
            # SBN2 records are mixed plaintext/encrypted structures.  The
            # route identity remains raw so bytecode can embed it verbatim;
            # only the object offset/length use the container XOR stream.
            route_high, route_low = struct.unpack_from(">2I", data, record_offset)
            sob2_offset, sob2_length = struct.unpack_from(
                ">2I", table, record_offset + 8
            )
            record = Sbn2Record(
                index, route_high, route_low, sob2_offset, sob2_length
            )
            if record.dispatch_route_low & 0xFFFF:
                raise FormatError(
                    "SBN2 {} object {} route 0x{:08x}{:08x} uses reserved "
                    "selector bits".format(
                        path,
                        index,
                        record.dispatch_route_high,
                        record.dispatch_route_low,
                    )
                )
            if record.sob2_offset != expected_offset:
                raise FormatError(
                    "SBN2 {} object {} starts at 0x{:x}, expected 0x{:x}".format(
                        path, index, record.sob2_offset, expected_offset
                    )
                )
            require_range(
                data,
                record.sob2_offset,
                record.sob2_length,
                "SBN2 object {}".format(index),
            )
            object_data = data[
                record.sob2_offset : record.sob2_offset + record.sob2_length
            ]
            if object_data[:4] != b"SOB2":
                raise FormatError(
                    "SBN2 {} object {} does not point to SOB2".format(path, index)
                )
            records.append(record)
            objects.append(
                Sob2Object.from_bytes(
                    object_data,
                    source=path,
                    object_index=index,
                    container_offset=record.sob2_offset,
                    registry=registry,
                )
            )
            expected_offset = align(record.sob2_offset + record.sob2_length, 8)
        if expected_offset != len(data):
            raise FormatError(
                "SBN2 {} aligned object end is 0x{:x}, file size is 0x{:x}".format(
                    path, expected_offset, len(data)
                )
            )
        return cls(path, data, key, entry_count, object_count, records, objects)

    def to_dict(self, selected_objects: Optional[Sequence[int]] = None) -> dict:
        selected = (
            set(range(len(self.objects)))
            if selected_objects is None
            else set(selected_objects)
        )
        return {
            "schema": SCHEMA,
            "source": str(self.path.resolve()),
            "format": "SBN2",
            "key": self.key,
            "key_hex": "0x{:08x}".format(self.key),
            "entry_count": self.entry_count,
            "object_count": self.object_count,
            "objects": [
                sob2.to_dict(self.records[index])
                for index, sob2 in enumerate(self.objects)
                if index in selected
            ],
        }


def auto_function_registry(input_path: Path) -> Optional[Path]:
    candidates = []
    current = input_path if input_path.is_dir() else input_path.parent
    for directory in [current] + list(current.parents):
        candidates.append(directory / "script" / "lp2_scriptsys_funclist.bin")
        candidates.append(directory / "lp2_scriptsys_funclist.bin")
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    return None


def load_registry(
    input_path: Path, explicit_path: Optional[Path]
) -> Optional[FunctionRegistry]:
    registry_path = explicit_path or auto_function_registry(input_path)
    return None if registry_path is None else FunctionRegistry.read(registry_path)


def selected_object_indices(
    object_count: int, requested: Optional[Sequence[int]]
) -> List[int]:
    if not requested:
        return list(range(object_count))
    result = []
    for index in requested:
        if not 0 <= index < object_count:
            raise FormatError(
                "requested object {} outside 0..{}".format(index, object_count - 1)
            )
        if index not in result:
            result.append(index)
    return result


def instruction_operand_text(instruction: Instruction) -> str:
    operands = instruction.operands
    if instruction.opcode in BRANCH_OPCODES:
        return "L_{:04x} ; rel {:+d}".format(
            int(operands["target"]), int(operands["relative"])
        )
    if instruction.opcode in (0x32, 0x33):
        value = int(operands["value"])
        return "{} ; 0x{:x}".format(value, value)
    if instruction.opcode == 0x03:
        return str(operands["count"])
    if instruction.opcode == 0x16:
        return str(operands["token_hex"])
    if instruction.opcode in SLOT_OPCODES:
        return "{} ; 0x{:x}".format(operands["slot"], operands["slot"])
    if instruction.opcode == 0x83:
        return str(operands["dispatch_id"])
    if instruction.opcode == 0x84:
        return "[{}]".format(
            ", ".join(str(value) for value in operands["dispatch_ids"])
        )
    if instruction.opcode == 0x87:
        name = operands.get("function", "function_{}".format(operands["function_id"]))
        return "{} {} ; args={} stack={}".format(
            operands["function_id"],
            name,
            operands.get("argument_count", "?"),
            operands.get("stack_cleanup_count", "?"),
        )
    if instruction.payload:
        return "0x{}".format(instruction.payload.hex())
    return ""


def render_sob2_text(
    sob2: Sob2Object, route: Optional[Sbn2Record] = None
) -> List[str]:
    lines = []
    lines.append("")
    lines.append(".object {}".format(sob2.object_index))
    if route is not None:
        lines.append(
            "  .route unknown0=0x{:08x} unknown1=0x{:08x} offset=0x{:x} length={}".format(
                route.unknown0,
                route.unknown1,
                route.sob2_offset,
                route.sob2_length,
            )
        )
    lines.append(
        "  .sob2 key=0x{:08x} entries={} code_start={} locals={} local_bytes={}".format(
            sob2.key,
            len(sob2.entry_points),
            "none" if sob2.code_start is None else "0x{:x}".format(sob2.code_start),
            sob2.local_descriptor_count,
            sob2.local_storage_size,
        )
    )
    lines.append("  .signature {}".format(sob2.signature.hex()))
    if sob2.auxiliary_size or sob2.auxiliary_count:
        lines.append(
            "  .auxiliary bytes=0x{:x} count={}".format(
                sob2.auxiliary_size, sob2.auxiliary_count
            )
        )
    for descriptor in sob2.auxiliary_descriptors:
        lines.append(
            "  .auxiliary_descriptor {} type=0x{:02x} value=0x{:06x} raw={}".format(
                descriptor.index,
                descriptor.descriptor_type,
                descriptor.value,
                descriptor.raw.hex(),
            )
        )
    for entry in sob2.entry_points:
        lines.append(
            "  .entry {} selector={} offset=0x{:x}".format(
                entry.index, entry.selector, entry.code_offset
            )
        )
    for descriptor in sob2.local_descriptors:
        lines.append(
            "  .local {} type=0x{:02x} value=0x{:06x} raw={}".format(
                descriptor.index,
                descriptor.descriptor_type,
                descriptor.value,
                descriptor.raw.hex(),
            )
        )

    labels: Dict[int, List[str]] = defaultdict(list)
    for entry in sob2.entry_points:
        labels[entry.code_offset].append(
            "entry_{}_selector_{}".format(entry.index, entry.selector)
        )
    for instruction in sob2.instructions:
        if instruction.opcode in BRANCH_OPCODES:
            labels[int(instruction.operands["target"])].append(
                "L_{:04x}".format(int(instruction.operands["target"]))
            )

    for instruction in sob2.instructions:
        if instruction.offset in labels:
            for label in dict.fromkeys(labels[instruction.offset]):
                lines.append("{}:".format(label))
        raw = instruction.raw.hex(" ")
        operand_text = instruction_operand_text(instruction)
        status_suffix = (
            " ; semantic={}".format(instruction.semantic_status)
            if instruction.semantic_status != "verified"
            else ""
        )
        lines.append(
            "  {:04x}: {:<29} {:<26}{}{}".format(
                instruction.offset,
                raw,
                instruction.mnemonic,
                (" " + operand_text) if operand_text else "",
                status_suffix,
            ).rstrip()
        )
    return lines


def render_sbn2_text(
    container: Sbn2File, selected_objects: Optional[Sequence[int]] = None
) -> str:
    indices = selected_object_indices(len(container.objects), selected_objects)
    lines = [
        "; LovePlus+ SOB2 disassembly",
        "; schema: {}".format(SCHEMA),
        "; source: {}".format(container.path.resolve()),
        "; unknown-domain names are intentionally conservative",
        ".sbn2 key=0x{:08x} entries={} objects={}".format(
            container.key, container.entry_count, container.object_count
        ),
    ]
    for index in indices:
        lines.extend(render_sob2_text(container.objects[index], container.records[index]))
    return "\n".join(lines) + "\n"


def ir_label(offset: int) -> str:
    return "L_{:04x}".format(offset)


def ir_block_input(block_offset: int, name: str) -> dict:
    return {
        "kind": "block_input",
        "name": name,
        "block_offset": block_offset,
        "block_offset_hex": "0x{:x}".format(block_offset),
    }


def ir_constant(value: int, instruction: Instruction) -> dict:
    return {
        "kind": "constant",
        "value": value,
        "value_hex": "0x{:x}".format(value),
        "source_offset": instruction.offset,
        "source_offset_hex": "0x{:x}".format(instruction.offset),
    }


def ir_operation_result(operation: str, instruction: Instruction) -> dict:
    return {
        "kind": "operation_result",
        "operation": operation,
        "source_offset": instruction.offset,
        "source_offset_hex": "0x{:x}".format(instruction.offset),
    }


def ir_pop(stack: List[dict], instruction: Instruction, purpose: str) -> dict:
    if not stack:
        raise FormatError(
            "SOB2 IR stack underflow at 0x{:x} while {} ({})".format(
                instruction.offset, purpose, instruction.mnemonic
            )
        )
    return stack.pop()


def scenario_block_starts(sob2: Sob2Object) -> List[int]:
    if not sob2.instructions:
        return []

    starts = {sob2.instructions[0].offset}
    starts.update(entry.code_offset for entry in sob2.entry_points)
    for index, instruction in enumerate(sob2.instructions):
        if instruction.opcode in BRANCH_OPCODES:
            starts.add(int(instruction.operands["target"]))
            if index + 1 < len(sob2.instructions):
                starts.add(sob2.instructions[index + 1].offset)
        elif instruction.opcode in (0x13, 0x00):
            if index + 1 < len(sob2.instructions):
                starts.add(sob2.instructions[index + 1].offset)
    return sorted(starts)


def scenario_instruction_blocks(
    sob2: Sob2Object,
) -> List[Tuple[int, List[Instruction]]]:
    starts = scenario_block_starts(sob2)
    if not starts:
        return []

    start_set = set(starts)
    blocks: List[Tuple[int, List[Instruction]]] = []
    current: List[Instruction] = []
    current_start: Optional[int] = None
    for instruction in sob2.instructions:
        if instruction.offset in start_set:
            if current_start is not None:
                blocks.append((current_start, current))
            current_start = instruction.offset
            current = []
        if current_start is None:
            raise FormatError(
                "SOB2 object {} has instructions before its first IR block".format(
                    sob2.object_index
                )
            )
        current.append(instruction)
    if current_start is not None:
        blocks.append((current_start, current))
    return blocks


def build_scenario_block_ir(
    sob2: Sob2Object,
    block_offset: int,
    instructions: List[Instruction],
    next_block_offset: Optional[int],
) -> dict:
    stack: List[dict] = []
    accumulator = ir_block_input(block_offset, "accumulator")
    condition = ir_block_input(block_offset, "condition_flag")
    operations: List[dict] = []
    terminator: Optional[dict] = None

    entry_points = [
        {
            "index": entry.index,
            "selector": entry.selector,
        }
        for entry in sob2.entry_points
        if entry.code_offset == block_offset
    ]

    for index, instruction in enumerate(instructions):
        opcode = instruction.opcode

        if opcode == 0x00:
            terminator = {
                "op": "end_stream",
                "source_offset": instruction.offset,
                "source_offset_hex": "0x{:x}".format(instruction.offset),
            }
        elif opcode == 0x01:
            stack.append(
                {
                    "value": accumulator,
                    "pushed_at": instruction.offset,
                    "pushed_at_hex": "0x{:x}".format(instruction.offset),
                }
            )
        elif opcode == 0x02:
            accumulator = ir_pop(stack, instruction, "restoring the accumulator")[
                "value"
            ]
        elif opcode == 0x03:
            count = int(instruction.operands["count"])
            dropped = [
                ir_pop(stack, instruction, "dropping a stack value")
                for _ in range(count)
            ]
            previous_is_native = index > 0 and instructions[index - 1].opcode == 0x87
            if not previous_is_native:
                operations.append(
                    {
                        "op": "drop_stack",
                        "count": count,
                        "values_top_first": dropped,
                        "source_offsets": [instruction.offset],
                    }
                )
        elif opcode == 0x10:
            target = int(instruction.operands["target"])
            terminator = {
                "op": "jump",
                "target": ir_label(target),
                "target_offset": target,
                "source_offset": instruction.offset,
            }
        elif opcode in (0x11, 0x12):
            target = int(instruction.operands["target"])
            terminator = {
                "op": "jump_if",
                "sense": "true" if opcode == 0x11 else "false",
                "condition": condition,
                "target": ir_label(target),
                "target_offset": target,
                "fallthrough": (
                    None
                    if next_block_offset is None
                    else ir_label(next_block_offset)
                ),
                "fallthrough_offset": next_block_offset,
                "source_offset": instruction.offset,
            }
        elif opcode == 0x13:
            terminator = {
                "op": "return",
                "value": accumulator,
                "source_offset": instruction.offset,
            }
        elif opcode == 0x16:
            operation = {
                "op": "dispatch_token64",
                "token_hex": instruction.operands["token_hex"],
                "target_route_high": instruction.operands["target_route_high"],
                "target_route_low": instruction.operands["target_route_low"],
                "entry_selector": instruction.operands["entry_selector"],
                "return_value_destination": "accumulator_and_argument[1]",
                "semantic_status": instruction.semantic_status,
                "source_offsets": [instruction.offset],
            }
            operations.append(operation)
            accumulator = ir_operation_result("dispatch_token64", instruction)
        elif opcode == 0x20:
            condition = {
                "kind": "truthy",
                "value": accumulator,
                "source_offset": instruction.offset,
            }
        elif opcode == 0x21:
            if not stack:
                raise FormatError(
                    "SOB2 IR stack underflow at 0x{:x} while testing equality".format(
                        instruction.offset
                    )
                )
            condition = {
                "kind": "binary",
                "operator": "equal",
                "left": stack[-1]["value"],
                "right": accumulator,
                "source_offset": instruction.offset,
            }
        elif opcode == 0x30:
            accumulator = ir_constant(0, instruction)
        elif opcode == 0x31:
            accumulator = ir_constant(1, instruction)
        elif opcode in (0x32, 0x33):
            accumulator = ir_constant(int(instruction.operands["value"]), instruction)
        elif opcode in (0x34, 0x35):
            accumulator = {
                "kind": "unary",
                "operator": "bool" if opcode == 0x34 else "negate",
                "operand": accumulator,
                "source_offset": instruction.offset,
            }
        elif opcode in (0x40, 0x41, 0x42):
            accumulator = {
                "kind": "slot_read",
                "domain": SLOT_DOMAINS[opcode],
                "slot": int(instruction.operands["slot"]),
                "semantic_status": instruction.semantic_status,
                "source_offset": instruction.offset,
            }
            operations.append(
                {
                    "op": "slot_snapshot",
                    "domain": SLOT_DOMAINS[opcode],
                    "slot": int(instruction.operands["slot"]),
                    "semantic_status": instruction.semantic_status,
                    "source_offsets": [instruction.offset],
                }
            )
        elif opcode in (0x44, 0x45):
            operations.append(
                {
                    "op": "slot_write",
                    "domain": SLOT_DOMAINS[opcode],
                    "slot": int(instruction.operands["slot"]),
                    "value": accumulator,
                    "semantic_status": instruction.semantic_status,
                    "source_offsets": [instruction.offset],
                }
            )
        elif opcode in BINARY_OPERATORS:
            right = ir_pop(stack, instruction, "reading the right binary operand")[
                "value"
            ]
            left = ir_pop(stack, instruction, "reading the left binary operand")[
                "value"
            ]
            accumulator = {
                "kind": "binary",
                "operator": BINARY_OPERATORS[opcode],
                "left": left,
                "right": right,
                "source_offset": instruction.offset,
            }
        elif opcode == 0x83:
            operations.append(
                {
                    "op": "dispatch_id",
                    "dispatch_id": int(instruction.operands["dispatch_id"]),
                    "semantic_status": instruction.semantic_status,
                    "source_offsets": [instruction.offset],
                }
            )
            accumulator = ir_operation_result("dispatch_id", instruction)
        elif opcode == 0x84:
            operations.append(
                {
                    "op": "dispatch_id_group",
                    "dispatch_ids": list(instruction.operands["dispatch_ids"]),
                    "semantic_status": instruction.semantic_status,
                    "source_offsets": [instruction.offset],
                }
            )
            accumulator = ir_operation_result("dispatch_id_group", instruction)
        elif opcode == 0x87:
            argument_count = int(instruction.operands["argument_count"])
            stack_cleanup_count = int(
                instruction.operands["stack_cleanup_count"]
            )
            if len(stack) < stack_cleanup_count:
                raise FormatError(
                    "SOB2 object {} native call at 0x{:x} needs {} local stack "
                    "values, only {} are available".format(
                        sob2.object_index,
                        instruction.offset,
                        stack_cleanup_count,
                        len(stack),
                    )
                )
            call_values = stack[-stack_cleanup_count:]
            argument_values = call_values[:-1]
            arity_value = call_values[-1]
            arity_expression = arity_value["value"]
            if (
                arity_expression.get("kind") != "constant"
                or int(arity_expression.get("value", -1)) != argument_count
            ):
                raise FormatError(
                    "SOB2 object {} native call at 0x{:x} has invalid arity "
                    "marker {!r}, expected {}".format(
                        sob2.object_index,
                        instruction.offset,
                        arity_expression,
                        argument_count,
                    )
                )
            arguments = []
            for push_index, stack_value in enumerate(argument_values):
                argument = dict(stack_value)
                argument["push_index"] = push_index
                argument["argument_from_top"] = argument_count - push_index - 1
                argument["stack_from_top"] = stack_cleanup_count - push_index - 1
                arguments.append(argument)

            call_frame = dict(arity_value)
            call_frame["role"] = "arity_marker"
            call_frame["stack_from_top"] = 0
            call_frame["verified_argument_count"] = argument_count

            cleanup_offset = (
                instructions[index + 1].offset
                if index + 1 < len(instructions)
                and instructions[index + 1].opcode == 0x03
                else None
            )
            operation = {
                "op": "call_native",
                "function_id": int(instruction.operands["function_id"]),
                "argument_count": argument_count,
                "stack_cleanup_count": stack_cleanup_count,
                "argument_order": "vm_push_order",
                "arguments": arguments,
                "call_frame": call_frame,
                "source_offsets": [
                    offset
                    for offset in (instruction.offset, cleanup_offset)
                    if offset is not None
                ],
            }
            if "function" in instruction.operands:
                operation["function"] = instruction.operands["function"]
            operations.append(operation)
            accumulator = ir_operation_result("call_native", instruction)
        else:
            operations.append(
                {
                    "op": "raw_instruction",
                    "opcode": opcode,
                    "mnemonic": instruction.mnemonic,
                    "semantic_status": instruction.semantic_status,
                    "raw_hex": instruction.raw.hex(),
                    "source_offsets": [instruction.offset],
                }
            )
            accumulator = ir_operation_result("raw_instruction", instruction)

        if terminator is not None and index + 1 != len(instructions):
            raise FormatError(
                "SOB2 object {} IR block 0x{:x} has instructions after {} at 0x{:x}".format(
                    sob2.object_index,
                    block_offset,
                    terminator["op"],
                    instruction.offset,
                )
            )

    if stack:
        raise FormatError(
            "SOB2 object {} IR block 0x{:x} leaves {} values on the stack".format(
                sob2.object_index, block_offset, len(stack)
            )
        )
    if terminator is None:
        if next_block_offset is None:
            raise FormatError(
                "SOB2 object {} final IR block 0x{:x} has no terminator".format(
                    sob2.object_index, block_offset
                )
            )
        terminator = {
            "op": "fallthrough",
            "target": ir_label(next_block_offset),
            "target_offset": next_block_offset,
        }

    return {
        "label": ir_label(block_offset),
        "offset": block_offset,
        "offset_hex": "0x{:x}".format(block_offset),
        "end_offset": instructions[-1].offset,
        "end_offset_hex": "0x{:x}".format(instructions[-1].offset),
        "entry_points": entry_points,
        "instruction_count": len(instructions),
        "source_instruction_offsets": [
            instruction.offset for instruction in instructions
        ],
        "source_raw_hex": "".join(
            instruction.raw.hex() for instruction in instructions
        ),
        "operations": operations,
        "state_out": {
            "accumulator": accumulator,
            "condition_flag": condition,
        },
        "terminator": terminator,
    }


def build_scenario_object_ir(
    sob2: Sob2Object, route: Optional[Sbn2Record] = None
) -> dict:
    instruction_blocks = scenario_instruction_blocks(sob2)
    blocks = []
    for index, (block_offset, instructions) in enumerate(instruction_blocks):
        next_block_offset = (
            instruction_blocks[index + 1][0]
            if index + 1 < len(instruction_blocks)
            else None
        )
        blocks.append(
            build_scenario_block_ir(
                sob2, block_offset, instructions, next_block_offset
            )
        )

    result = {
        "index": sob2.object_index,
        "container_offset": sob2.container_offset,
        "length": len(sob2.encrypted),
        "entry_points": [
            {
                "index": entry.index,
                "selector": entry.selector,
                "target": ir_label(entry.code_offset),
                "code_offset": entry.code_offset,
            }
            for entry in sob2.entry_points
        ],
        "local_storage_size": sob2.local_storage_size,
        "auxiliary_descriptors": [
            descriptor.to_dict() for descriptor in sob2.auxiliary_descriptors
        ],
        "local_descriptors": [
            descriptor.to_dict() for descriptor in sob2.local_descriptors
        ],
        "instruction_count": len(sob2.instructions),
        "block_count": len(blocks),
        "blocks": blocks,
    }
    if route is not None:
        result["route"] = {
            "unknown0": route.unknown0,
            "unknown1": route.unknown1,
            "dispatch_route_high": route.dispatch_route_high,
            "dispatch_route_low": route.dispatch_route_low,
            "sob2_offset": route.sob2_offset,
            "sob2_length": route.sob2_length,
        }
    return result


def scenario_ir_document(
    input_path: Path,
    source_format: str,
    objects: Sequence[Tuple[Sob2Object, Optional[Sbn2Record]]],
) -> dict:
    return {
        "schema": SCENARIO_IR_SCHEMA,
        "source": str(input_path.resolve()),
        "source_format": source_format,
        "contract": {
            "integer_width_bits": 32,
            "native_arguments": (
                "arguments excludes the verified arity marker and preserves VM "
                "push order. call_frame is the actual stack-top arity marker. "
                "Logical native signature order is not claimed yet."
            ),
            "control_flow": "explicit basic blocks and terminators",
            "block_state": (
                "every block has explicit accumulator and condition_flag inputs "
                "and state_out expressions; every slot_read is captured by an "
                "ordered slot_snapshot operation"
            ),
            "semantic_limitations": [
                "most native parameter types, return types, waits, and side effects are not typed",
                (
                    "DISPATCH_ID and DISPATCH_ID_GROUP bind to same-object SceneData records; "
                    "state-16 choice groups write a 1-based result to argument[0], while generic "
                    "single records use state-15 acknowledgement; groups use state-16 selection"
                ),
            ],
            "dispatch_token64": (
                "token_high plus token_low[31:16] identifies the plaintext SBN2 route; "
                "token_low[15:0] selects a SOB2 entry. RETURN restores the caller and "
                "publishes the callee accumulator to both the caller accumulator and argument[1]"
            ),
        },
        "objects": [
            build_scenario_object_ir(sob2, route) for sob2, route in objects
        ],
    }


def load_native_command_schema(path: Path) -> dict:
    document = json.loads(path.read_text(encoding="utf-8"))
    if document.get("schema") != "loveplus-native-command-schema-v1":
        raise FormatError(
            "unsupported Native Command Schema {!r}: {}".format(
                document.get("schema"), path
            )
        )
    commands = document.get("commands")
    if not isinstance(commands, list) or not commands:
        raise FormatError("Native Command Schema has no commands: {}".format(path))
    return document


def native_command_schema_index(document: dict) -> Dict[int, dict]:
    result: Dict[int, dict] = {}
    for command in document["commands"]:
        function_id = int(command["function_id"])
        if function_id in result:
            raise FormatError(
                "duplicate function ID {} in Native Command Schema".format(
                    function_id
                )
            )
        result[function_id] = command
    return result


def annotate_scenario_object_ir(
    object_ir: dict,
    command_schema: dict,
    command_index: Optional[Dict[int, dict]] = None,
) -> Counter[str]:
    if command_index is None:
        command_index = native_command_schema_index(command_schema)
    stats: Counter[str] = Counter()

    for block in object_ir["blocks"]:
        for operation in block["operations"]:
            if operation["op"] != "call_native":
                continue
            stats["native_calls"] += 1
            function_id = int(operation["function_id"])
            command = command_index.get(function_id)
            if command is None:
                stats["unannotated_calls"] += 1
                continue
            if operation.get("function") != command["name"]:
                raise FormatError(
                    "Native Command Schema name mismatch for function {}: {!r} vs {!r}".format(
                        function_id, operation.get("function"), command["name"]
                    )
                )
            argument_count = int(operation["argument_count"])
            signatures = {
                int(signature["argument_count"]): signature
                for signature in command["signatures"]
            }
            signature = signatures.get(argument_count)
            if signature is None:
                raise FormatError(
                    "Native Command Schema {} has no {}-argument signature".format(
                        command["name"], argument_count
                    )
                )
            parameters = signature["parameters"]
            arguments = operation["arguments"]
            if len(parameters) != len(arguments):
                raise FormatError(
                    "Native Command Schema {} has {} parameters for {} IR arguments".format(
                        command["name"], len(parameters), len(arguments)
                    )
                )
            for argument, parameter_definition in zip(arguments, parameters):
                if int(parameter_definition["index_vm_push_order"]) != int(
                    argument["push_index"]
                ):
                    raise FormatError(
                        "Native Command Schema {} parameter order mismatch".format(
                            command["name"]
                        )
                    )
                argument["parameter"] = dict(parameter_definition)
                stats["annotated_arguments"] += 1

            operation["command_contract"] = {
                "schema": command_schema["schema"],
                "logical_parameter_order_status": command["abi"][
                    "logical_parameter_order_status"
                ],
                "execution": command["execution"],
                "evidence": command["evidence"],
            }
            stats["annotated_calls"] += 1
    return stats


def annotate_scenario_ir_document(
    document: dict, command_schema: dict, schema_path: Optional[Path] = None
) -> Counter[str]:
    index = native_command_schema_index(command_schema)
    totals: Counter[str] = Counter()
    for object_ir in document["objects"]:
        totals.update(
            annotate_scenario_object_ir(object_ir, command_schema, index)
        )
    document["native_command_schema"] = {
        "schema": command_schema["schema"],
        "source": None if schema_path is None else str(schema_path.resolve()),
        "command_count": len(index),
        "annotation": dict(sorted(totals.items())),
    }
    return totals


def write_text(path: Optional[Path], text: str) -> None:
    if path is None:
        sys.stdout.write(text)
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8")


def disassemble_command(args: argparse.Namespace) -> int:
    input_path: Path = args.input
    registry = load_registry(input_path, args.functions)
    magic = input_path.read_bytes()[:4]

    if magic == b"SBN2":
        container = Sbn2File.read(input_path, registry)
        indices = selected_object_indices(container.object_count, args.object)
        if args.dump_decrypted is not None:
            args.dump_decrypted.mkdir(parents=True, exist_ok=True)
            for index in indices:
                output = args.dump_decrypted / "{}_{:05d}.sob2.dec".format(
                    input_path.stem, index
                )
                output.write_bytes(container.objects[index].decrypted)
        if args.format == "json":
            text = json.dumps(
                container.to_dict(indices), ensure_ascii=False, indent=2, sort_keys=True
            ) + "\n"
        else:
            text = render_sbn2_text(container, indices)
    elif magic == b"SOB2":
        sob2 = Sob2Object.from_bytes(input_path.read_bytes(), input_path, registry=registry)
        if args.dump_decrypted is not None:
            args.dump_decrypted.mkdir(parents=True, exist_ok=True)
            (args.dump_decrypted / "{}.sob2.dec".format(input_path.stem)).write_bytes(
                sob2.decrypted
            )
        if args.format == "json":
            text = json.dumps(
                {
                    "schema": SCHEMA,
                    "source": str(input_path.resolve()),
                    "format": "SOB2",
                    "objects": [sob2.to_dict()],
                },
                ensure_ascii=False,
                indent=2,
                sort_keys=True,
            ) + "\n"
        else:
            lines = [
                "; LovePlus+ standalone SOB2 inspection",
                "; schema: {}".format(SCHEMA),
                "; source: {}".format(input_path.resolve()),
            ]
            lines.extend(render_sob2_text(sob2))
            text = "\n".join(lines) + "\n"
    else:
        raise FormatError("unsupported magic {!r}: {}".format(magic, input_path))

    write_text(args.output, text)
    return 0


def scenario_ir_command(args: argparse.Namespace) -> int:
    input_path: Path = args.input
    registry = load_registry(input_path, args.functions)
    magic = input_path.read_bytes()[:4]

    if magic == b"SBN2":
        container = Sbn2File.read(input_path, registry)
        indices = selected_object_indices(container.object_count, args.object)
        objects: List[Tuple[Sob2Object, Optional[Sbn2Record]]] = [
            (container.objects[index], container.records[index]) for index in indices
        ]
        document = scenario_ir_document(input_path, "SBN2", objects)
    elif magic == b"SOB2":
        sob2 = Sob2Object.from_bytes(
            input_path.read_bytes(), input_path, registry=registry
        )
        document = scenario_ir_document(input_path, "SOB2", [(sob2, None)])
    else:
        raise FormatError("unsupported magic {!r}: {}".format(magic, input_path))

    if args.command_schema is not None:
        command_schema = load_native_command_schema(args.command_schema)
        annotate_scenario_ir_document(
            document, command_schema, args.command_schema
        )

    text = json.dumps(
        document, ensure_ascii=False, indent=2, sort_keys=True
    ) + "\n"
    write_text(args.output, text)
    return 0


def validate_scenario_ir_command(args: argparse.Namespace) -> int:
    root: Path = args.root
    registry = load_registry(root, args.functions)
    if registry is None:
        raise FormatError(
            "NDDC function list was not found; pass --functions explicitly"
        )
    paths = sorted(
        path
        for path in root.rglob("*.sbin2")
        if not path.name.startswith("._")
    )
    if not paths:
        raise FormatError("no .sbin2 files found under {}".format(root))

    totals: Counter[str] = Counter()
    argument_counts: Counter[int] = Counter()
    operation_counts: Counter[str] = Counter()
    banks: Dict[str, Counter[str]] = defaultdict(Counter)
    command_schema = (
        None
        if args.command_schema is None
        else load_native_command_schema(args.command_schema)
    )
    command_index = (
        None
        if command_schema is None
        else native_command_schema_index(command_schema)
    )
    annotation_totals: Counter[str] = Counter()

    def walk_expressions(value: object) -> Iterable[dict]:
        if isinstance(value, dict):
            if "kind" in value:
                yield value
            for child in value.values():
                yield from walk_expressions(child)
        elif isinstance(value, list):
            for child in value:
                yield from walk_expressions(child)

    for path in paths:
        container = Sbn2File.read(path, registry)
        bank = path.parent.name
        totals["containers"] += 1
        totals["objects"] += len(container.objects)
        banks[bank]["containers"] += 1
        banks[bank]["objects"] += len(container.objects)

        for sob2 in container.objects:
            object_ir = build_scenario_object_ir(sob2)
            if command_schema is not None:
                annotation_totals.update(
                    annotate_scenario_object_ir(
                        object_ir, command_schema, command_index
                    )
                )
            totals["source_instructions"] += len(sob2.instructions)
            totals["blocks"] += len(object_ir["blocks"])
            banks[bank]["blocks"] += len(object_ir["blocks"])

            covered_instructions = sum(
                int(block["instruction_count"])
                for block in object_ir["blocks"]
            )
            if covered_instructions != len(sob2.instructions):
                raise FormatError(
                    "SOB2 object {} IR covers {} of {} instructions: {}".format(
                        sob2.object_index,
                        covered_instructions,
                        len(sob2.instructions),
                        path,
                    )
                )

            for block in object_ir["blocks"]:
                snapshots: Dict[int, Tuple[str, int]] = {}
                for operation in block["operations"]:
                    operation_name = str(operation["op"])
                    operation_counts[operation_name] += 1
                    totals["operations"] += 1
                    if operation_name == "slot_snapshot":
                        offsets = operation.get("source_offsets", [])
                        if len(offsets) != 1:
                            raise FormatError(
                                "IR slot snapshot has invalid source offsets: {}".format(path)
                            )
                        source_offset = int(offsets[0])
                        signature = (str(operation["domain"]), int(operation["slot"]))
                        if source_offset in snapshots:
                            raise FormatError(
                                "IR repeats slot snapshot at 0x{:x}: {}".format(
                                    source_offset, path
                                )
                            )
                        snapshots[source_offset] = signature
                        totals["slot_snapshots"] += 1
                    if operation_name == "call_native":
                        argument_count = int(operation["argument_count"])
                        arguments = operation["arguments"]
                        if len(arguments) != argument_count:
                            raise FormatError(
                                "IR native call has {} arguments, expected {}: {}".format(
                                    len(arguments), argument_count, path
                                )
                            )
                        expected_top_indices = list(
                            range(argument_count, 0, -1)
                        )
                        actual_top_indices = [
                            int(argument["stack_from_top"])
                            for argument in arguments
                        ]
                        if actual_top_indices != expected_top_indices:
                            raise FormatError(
                                "IR native call stack order mismatch: {}".format(path)
                            )
                        expected_argument_indices = list(
                            reversed(range(argument_count))
                        )
                        actual_argument_indices = [
                            int(argument["argument_from_top"])
                            for argument in arguments
                        ]
                        if actual_argument_indices != expected_argument_indices:
                            raise FormatError(
                                "IR native argument order mismatch: {}".format(path)
                            )
                        call_frame = operation["call_frame"]
                        frame_expression = call_frame["value"]
                        if (
                            call_frame.get("role") != "arity_marker"
                            or int(call_frame.get("stack_from_top", -1)) != 0
                            or frame_expression.get("kind") != "constant"
                            or int(frame_expression.get("value", -1))
                            != argument_count
                        ):
                            raise FormatError(
                                "IR native call arity marker mismatch: {}".format(path)
                            )
                        stack_cleanup_count = int(
                            operation["stack_cleanup_count"]
                        )
                        if stack_cleanup_count != argument_count + 1:
                            raise FormatError(
                                "IR native cleanup count mismatch: {}".format(path)
                            )
                        totals["native_calls"] += 1
                        totals["explicit_native_arguments"] += argument_count
                        totals["native_arity_markers"] += 1
                        totals["native_stack_cleanup_values"] += stack_cleanup_count
                        argument_counts[argument_count] += 1

                expression_root = {
                    "operations": block["operations"],
                    "state_out": block["state_out"],
                    "terminator": block["terminator"],
                }
                for expression in walk_expressions(expression_root):
                    if expression.get("kind") != "slot_read":
                        continue
                    source_offset = int(expression["source_offset"])
                    expected = (str(expression["domain"]), int(expression["slot"]))
                    if snapshots.get(source_offset) != expected:
                        raise FormatError(
                            "IR slot read at 0x{:x} lacks matching ordered snapshot: {}".format(
                                source_offset, path
                            )
                        )
                    totals["slot_read_expression_references"] += 1

    if operation_counts.get("raw_instruction", 0):
        raise FormatError(
            "Scenario IR emitted {} raw instructions".format(
                operation_counts["raw_instruction"]
            )
        )

    report = {
        "schema": SCENARIO_IR_VALIDATION_SCHEMA,
        "source_root": str(root.resolve()),
        "function_registry": str(registry.path.resolve()),
        "totals": dict(sorted(totals.items())),
        "banks": {
            name: dict(sorted(counts.items()))
            for name, counts in sorted(banks.items())
        },
        "operation_counts": dict(sorted(operation_counts.items())),
        "native_argument_count_distribution": {
            str(count): calls for count, calls in sorted(argument_counts.items())
        },
        "invariants": {
            "every_source_instruction_is_in_exactly_one_basic_block": True,
            "basic_block_stacks_start_and_end_empty": True,
            "all_stack_reads_are_local_and_in_bounds": True,
            "all_native_calls_have_explicit_arguments": True,
            "all_native_calls_have_verified_arity_markers": True,
            "native_push_and_stack_top_order_are_preserved": True,
            "dispatch_opcodes_are_explicit_and_not_subroutine_calls": True,
            "every_basic_block_has_explicit_state_outputs": True,
            "every_slot_read_has_an_ordered_snapshot": True,
            "no_raw_instructions_remain": True,
        },
    }
    if command_schema is not None:
        if annotation_totals["annotated_calls"] <= 0:
            raise FormatError("Native Command Schema did not annotate any calls")
        report["native_command_schema"] = {
            "schema": command_schema["schema"],
            "source": str(args.command_schema.resolve()),
            "command_count": len(command_index or {}),
            "annotation": dict(sorted(annotation_totals.items())),
        }
        report["invariants"][
            "all_matching_schema_calls_are_annotated"
        ] = True
    text = json.dumps(report, ensure_ascii=False, indent=2, sort_keys=True) + "\n"
    write_text(args.output, text)
    if args.output is not None:
        print(
            "validated Scenario IR for {} containers, {} objects, {} blocks, "
            "{} native calls".format(
                totals["containers"],
                totals["objects"],
                totals["blocks"],
                totals["native_calls"],
            )
        )
    return 0


def validate_command(args: argparse.Namespace) -> int:
    root: Path = args.root
    registry = load_registry(root, args.functions)
    if registry is None:
        raise FormatError(
            "NDDC function list was not found; pass --functions explicitly"
        )
    paths = sorted(path for path in root.rglob("*.sbin2") if not path.name.startswith("._"))
    if not paths:
        raise FormatError("no .sbin2 files found under {}".format(root))

    opcode_counts: Counter[int] = Counter()
    opcode_word_counts: Dict[int, Counter[int]] = defaultdict(Counter)
    native_counts: Counter[int] = Counter()
    descriptor_types: Counter[int] = Counter()
    banks: Dict[str, Counter[str]] = defaultdict(Counter)
    totals: Counter[str] = Counter()

    for path in paths:
        container = Sbn2File.read(path, registry)
        bank = path.parent.name
        banks[bank]["containers"] += 1
        banks[bank]["objects"] += len(container.objects)
        banks[bank]["bytes"] += len(container.data)
        totals["containers"] += 1
        totals["objects"] += len(container.objects)
        totals["bytes"] += len(container.data)

        for sob2 in container.objects:
            banks[bank]["entry_points"] += len(sob2.entry_points)
            banks[bank]["instructions"] += len(sob2.instructions)
            totals["entry_points"] += len(sob2.entry_points)
            totals["instructions"] += len(sob2.instructions)
            totals["local_descriptors"] += len(sob2.local_descriptors)
            for descriptor in sob2.local_descriptors:
                descriptor_types[descriptor.descriptor_type] += 1
            for instruction in sob2.instructions:
                opcode_counts[instruction.opcode] += 1
                opcode_word_counts[instruction.opcode][instruction.word_count] += 1
                if instruction.opcode in BRANCH_OPCODES:
                    totals["branches"] += 1
                if instruction.opcode == 0x87:
                    function_id = int(instruction.operands["function_id"])
                    native_counts[function_id] += 1
                    totals["native_calls"] += 1

    functions = registry.by_id
    report = {
        "schema": VALIDATION_SCHEMA,
        "source_root": str(root.resolve()),
        "function_registry": str(registry.path.resolve()),
        "function_count": len(registry.functions),
        "totals": dict(sorted(totals.items())),
        "banks": {
            name: dict(sorted(counts.items())) for name, counts in sorted(banks.items())
        },
        "opcode_counts": {
            "0x{:02x} {}".format(
                opcode, OPCODE_INFO.get(opcode, ("OP_{:02X}".format(opcode), ""))[0]
            ): count
            for opcode, count in sorted(opcode_counts.items())
        },
        "opcode_word_counts": {
            "0x{:02x}".format(opcode): {
                str(words): count for words, count in sorted(counts.items())
            }
            for opcode, counts in sorted(opcode_word_counts.items())
        },
        "local_descriptor_types": {
            "0x{:02x}".format(descriptor_type): count
            for descriptor_type, count in sorted(descriptor_types.items())
        },
        "native_functions_used": [
            {
                "function_id": function_id,
                "name": functions[function_id].name,
                "calls": count,
            }
            for function_id, count in sorted(native_counts.items())
        ],
        "invariants": {
            "container_entry_count_equals_object_count": True,
            "object_offsets_lengths_and_alignment_valid": True,
            "sob2_entry_offsets_are_instruction_boundaries": True,
            "instruction_streams_end_at_object_boundary": True,
            "branch_targets_are_instruction_boundaries": True,
            "native_ids_exist_in_nddc": True,
            "native_calls_are_followed_by_stack_cleanup": True,
        },
    }
    text = json.dumps(report, ensure_ascii=False, indent=2, sort_keys=True) + "\n"
    write_text(args.output, text)
    if args.output is not None:
        print(
            "validated {} containers, {} SOB2 objects, {} instructions".format(
                totals["containers"], totals["objects"], totals["instructions"]
            )
        )
    return 0


def build_argument_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="Disassemble and validate LovePlus+ SBN2/SOB2 scenario scripts."
    )
    subparsers = parser.add_subparsers(dest="command", required=True)

    disasm = subparsers.add_parser(
        "disasm", help="disassemble an SBN2 container or standalone SOB2 object"
    )
    disasm.add_argument("input", type=Path)
    disasm.add_argument(
        "--object",
        type=int,
        action="append",
        help="SBN2 object index to emit; repeat to select more than one",
    )
    disasm.add_argument(
        "--functions", type=Path, help="NDDC lp2_scriptsys_funclist.bin path"
    )
    disasm.add_argument("--format", choices=("text", "json"), default="text")
    disasm.add_argument("--output", "-o", type=Path)
    disasm.add_argument(
        "--dump-decrypted",
        type=Path,
        help="optional directory for decrypted SOB2 binary objects",
    )
    disasm.set_defaults(handler=disassemble_command)

    scenario_ir = subparsers.add_parser(
        "ir", help="compile an SBN2/SOB2 script to explicit Scenario IR JSON"
    )
    scenario_ir.add_argument("input", type=Path)
    scenario_ir.add_argument(
        "--object",
        type=int,
        action="append",
        help="SBN2 object index to emit; repeat to select more than one",
    )
    scenario_ir.add_argument(
        "--functions", type=Path, help="NDDC lp2_scriptsys_funclist.bin path"
    )
    scenario_ir.add_argument(
        "--command-schema",
        type=Path,
        help="optional Native Command Schema v1 used to annotate known calls",
    )
    scenario_ir.add_argument("--output", "-o", type=Path)
    scenario_ir.set_defaults(handler=scenario_ir_command)

    validate = subparsers.add_parser(
        "validate", help="validate and catalog every SBN2 below a script root"
    )
    validate.add_argument("root", type=Path)
    validate.add_argument(
        "--functions", type=Path, help="NDDC lp2_scriptsys_funclist.bin path"
    )
    validate.add_argument("--output", "-o", type=Path)
    validate.set_defaults(handler=validate_command)

    validate_ir = subparsers.add_parser(
        "validate-ir",
        help="compile and validate Scenario IR for every SBN2 below a script root",
    )
    validate_ir.add_argument("root", type=Path)
    validate_ir.add_argument(
        "--functions", type=Path, help="NDDC lp2_scriptsys_funclist.bin path"
    )
    validate_ir.add_argument(
        "--command-schema",
        type=Path,
        help="optional Native Command Schema v1 to validate annotation coverage",
    )
    validate_ir.add_argument("--output", "-o", type=Path)
    validate_ir.set_defaults(handler=validate_scenario_ir_command)
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_argument_parser()
    args = parser.parse_args(argv)
    try:
        return args.handler(args)
    except (FormatError, FileNotFoundError, OSError) as exception:
        parser.exit(2, "error: {}\n".format(exception))


if __name__ == "__main__":
    raise SystemExit(main())
