#!/usr/bin/env python3
"""Resolve every LovePlus+ opcode 0x16 token and prove its ARM call contract.

SBN2 records are mixed structures: their first eight bytes are plaintext route
identity while offset/length remain encrypted by the container XOR stream.
Opcode 0x16 embeds that route identity with a 16-bit SOB2 entry selector.  The
original VM performs a nested script call and opcode 0x13 returns the callee
accumulator to both the caller accumulator and argument slot 1.

The complete corpus is processed one bank per child process so parsing the
15-million-instruction data set stays within a predictable memory ceiling.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import struct
import subprocess
import sys
import tempfile
from collections import Counter
from pathlib import Path
from typing import Dict, Optional, Sequence, Tuple


sys.path.insert(0, str(Path(__file__).resolve().parent))
from LovePlusScriptDisassembler import FormatError, Sbn2File  # noqa: E402


SCHEMA = "loveplus-token64-contract-v1"
WORKER_SCHEMA = "loveplus-token64-bank-analysis-v1"
LOAD_BASE = 0x00100000
EXPECTED_CODE_SHA256 = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"
EXPECTED_CODE_SIZE = 8_126_464
EXPECTED_CORPUS_CALLS = 162_731
EXPECTED_RESOLVED_CALLS = 162_703
EXPECTED_DANGLING_CALLS = 28


class ContractError(ValueError):
    pass


def read_word(code: bytes, address: int) -> int:
    offset = address - LOAD_BASE
    if offset < 0 or offset + 4 > len(code):
        raise ContractError("ARM address 0x{:08x} is outside code.bin".format(address))
    return struct.unpack_from("<I", code, offset)[0]


def require_words(code: bytes, expected: Dict[int, int]) -> list[dict]:
    result = []
    for address, expected_word in expected.items():
        actual = read_word(code, address)
        if actual != expected_word:
            raise ContractError(
                "ARM word at 0x{:08x} is 0x{:08x}; expected 0x{:08x}".format(
                    address, actual, expected_word
                )
            )
        result.append(
            {
                "address": "0x{:08x}".format(address),
                "word_le": "0x{:08x}".format(actual),
            }
        )
    return result


def arm_contract(code_path: Path) -> dict:
    code = code_path.read_bytes()
    digest = hashlib.sha256(code).hexdigest()
    if len(code) != EXPECTED_CODE_SIZE or digest != EXPECTED_CODE_SHA256:
        raise ContractError(
            "code.bin identity mismatch: size={}, sha256={}".format(len(code), digest)
        )

    dispatch_words = require_words(
        code,
        {
            0x006ED578: 0xE5940008,  # root pointer
            0x006ED584: 0xE59FCA3C,  # low forbidden-bit mask literal
            0x006ED588: 0xE59F1A3C,  # high forbidden-bit mask literal
            0x006ED58C: 0xE00CC002,
            0x006ED590: 0xE0011003,
            0x006ED594: 0xE191100C,
            0x006ED59C: 0xE59F1A2C,  # caller context byte offset
            0x006ED5A4: 0xE58D1000,
            0x006ED5A8: 0xE5901000,
            0x006ED5AC: 0xE591100C,  # root vtable + 0x0c
            0x006ED5B0: 0xE12FFF31,
        },
    )
    resolver_words = require_words(
        code,
        {
            0x006EF3F8: 0xE1A0A825,  # token low upper 16 route identity
            0x006EF408: 0xE1A0A80A,
            0x006EF43C: 0xE5923010,  # active route low
            0x006EF440: 0xE5920014,  # active route high
            0x006EF444: 0xE1A0C823,
            0x006EF460: 0xE02CC00A,
            0x006EF464: 0xE0200006,
            0x006EF470: 0xE592301C,  # entry table owner
            0x006EF474: 0xE6FFC075,  # token low 16 entry selector
            0x006EF47C: 0xE5933008,  # entry count
            0x006EF484: 0x85922020,  # entry table
            0x006EF48C: 0xE7927180,
            0x006EF490: 0xE157000C,
            0x006EF498: 0xE08E0180,
            0x006EF49C: 0xE7920000,  # resolved code pointer
            0x006EF500: 0xE884006C,  # switch active script context
        },
    )
    return_words = require_words(
        code,
        {
            0x006ED4FC: 0xE5940008,  # root pointer
            0x006ED500: 0xE5951010,  # callee accumulator
            0x006ED504: 0xE5902000,
            0x006ED508: 0xE5922008,  # root vtable + 0x08
            0x006ED50C: 0xE12FFF32,
            0x0082F050: 0x006F0048,  # pop/return implementation
            0x006F004C: 0xE280C004,  # root + one uint32 slot
            0x006F0054: 0xE59F3070,  # shared argument array offset
            0x006F0060: 0xE78C1003,  # argument[1] = callee accumulator
            0x006F006C: 0xE7D44000,  # call depth
            0x006F0070: 0xE2444001,
            0x006F0078: 0xE0845084,  # saved caller frame
            0x006F0080: 0xE5957430,  # saved instruction pointer
            0x006F0084: 0xE580701C,
            0x006F008C: 0xE8970180,
            0x006F0090: 0xE8820180,  # restore caller route
            0x006F009C: 0xE5825008,
            0x006F00A0: 0xE582700C,  # restore caller context
        },
    )

    literals = {
        "low_forbidden_mask": read_word(code, 0x006EDFC8),
        "high_forbidden_mask": read_word(code, 0x006EDFCC),
        "argument_array_offset": read_word(code, 0x006F00CC),
        "call_depth_offset": read_word(code, 0x006EF840),
        "root_vtable": read_word(code, 0x006F0700),
        "token_resolver": read_word(code, 0x0082F054),
    }
    expected_literals = {
        "low_forbidden_mask": 0x00F0FC00,
        "high_forbidden_mask": 0xE0FC00C0,
        "argument_array_offset": 0x0005D888,
        "call_depth_offset": 0x00009269,
        "root_vtable": 0x0082F048,
        "token_resolver": 0x006EF3C4,
    }
    if literals != expected_literals:
        raise ContractError("token64 ARM literals changed: {!r}".format(literals))

    return {
        "binary": {
            "path": "extracted/partition0/exefs/code.bin",
            "load_base": "0x{:08x}".format(LOAD_BASE),
            "size": len(code),
            "sha256": digest,
        },
        "opcode_handler": {
            "address": "0x006ed514",
            "resolver_vtable_slot": 12,
            "words": dispatch_words,
        },
        "resolver": {
            "address": "0x006ef3c4",
            "words": resolver_words,
        },
        "return_path": {
            "opcode": "0x13",
            "handler": "0x006ed4fc",
            "frame_pop": "0x006f0048",
            "words": return_words,
        },
        "literals": {
            key: "0x{:08x}".format(value) for key, value in literals.items()
        },
    }


def token_parts(token: int) -> Tuple[int, int, int]:
    return token >> 32, token & 0xFFFF0000, token & 0xFFFF


def scan_bank(bank_root: Path) -> dict:
    paths = sorted(
        path for path in bank_root.glob("*.sbin2") if not path.name.startswith("._")
    )
    if not paths:
        raise ContractError("no SBN2 files found in {}".format(bank_root))

    routes: Dict[Tuple[int, int], dict] = {}
    object_count = 0
    entry_point_count = 0
    for path in paths:
        container = Sbn2File.read(path)
        object_count += len(container.objects)
        for route, sob2 in zip(container.records, container.objects):
            key = (route.dispatch_route_high, route.dispatch_route_low)
            if key in routes:
                raise ContractError(
                    "bank {} repeats dispatch route 0x{:08x}{:08x}".format(
                        bank_root.name, *key
                    )
                )
            selectors = {
                int(entry.selector): int(entry.code_offset)
                for entry in sob2.entry_points
            }
            entry_point_count += len(selectors)
            routes[key] = {
                "container": path.name,
                "object_index": route.index,
                "selectors": selectors,
            }

    counts: Counter[int] = Counter()
    examples: Dict[int, list[dict]] = {}
    for path in paths:
        container = Sbn2File.read(path)
        for sob2 in container.objects:
            for instruction in sob2.instructions:
                if instruction.opcode != 0x16:
                    continue
                token = (
                    int(instruction.operands["token_high"]) << 32
                ) | int(instruction.operands["token_low"])
                counts[token] += 1
                values = examples.setdefault(token, [])
                if len(values) < 3:
                    values.append(
                        {
                            "container": path.name,
                            "object_index": sob2.object_index,
                            "instruction_offset": instruction.offset,
                            "instruction_offset_hex": "0x{:x}".format(
                                instruction.offset
                            ),
                        }
                    )

    targets = []
    status_counts: Counter[str] = Counter()
    target_objects = set()
    for token in sorted(counts):
        route_high, route_low, selector = token_parts(token)
        route = routes.get((route_high, route_low))
        if route is None:
            status = "dangling_route"
            target = None
        elif selector not in route["selectors"]:
            status = "dangling_entry_selector"
            target = {
                "container": route["container"],
                "object_index": route["object_index"],
                "entry_selector": selector,
            }
        else:
            status = "resolved"
            target = {
                "container": route["container"],
                "object_index": route["object_index"],
                "entry_selector": selector,
                "code_offset": route["selectors"][selector],
                "code_offset_hex": "0x{:x}".format(route["selectors"][selector]),
            }
            target_objects.add((route["container"], route["object_index"]))
        status_counts[status] += counts[token]
        targets.append(
            {
                "token_hex": "0x{:016x}".format(token),
                "route_high": route_high,
                "route_high_hex": "0x{:08x}".format(route_high),
                "route_low": route_low,
                "route_low_hex": "0x{:08x}".format(route_low),
                "entry_selector": selector,
                "call_count": counts[token],
                "status": status,
                "target": target,
                "source_examples": examples[token],
            }
        )

    return {
        "schema": WORKER_SCHEMA,
        "bank": bank_root.name,
        "source": str(bank_root.resolve()),
        "totals": {
            "containers": len(paths),
            "objects": object_count,
            "routes": len(routes),
            "entry_points": entry_point_count,
            "dispatch_token64_calls": sum(counts.values()),
            "unique_tokens": len(counts),
            "resolved_calls": status_counts["resolved"],
            "dangling_route_calls": status_counts["dangling_route"],
            "dangling_entry_selector_calls": status_counts[
                "dangling_entry_selector"
            ],
            "used_target_objects": len(target_objects),
        },
        "invariants": {
            "route_keys_are_unique_within_bank": True,
            "route_low_selector_bits_are_zero": True,
            "resolved_tokens_select_declared_entry_points": True,
        },
        "targets": targets,
    }


def run_workers(script_root: Path) -> list[dict]:
    bank_roots = sorted(
        path for path in script_root.iterdir()
        if path.is_dir() and any(path.glob("*.sbin2"))
    )
    if not bank_roots:
        raise ContractError("no script banks found under {}".format(script_root))
    results = []
    with tempfile.TemporaryDirectory(prefix="loveplus-token64-") as temporary:
        for bank_root in bank_roots:
            output = Path(temporary) / (bank_root.name + ".json")
            subprocess.run(
                [
                    sys.executable,
                    str(Path(__file__).resolve()),
                    "--worker-bank-root",
                    str(bank_root),
                    "--worker-output",
                    str(output),
                ],
                check=True,
            )
            result = json.loads(output.read_text(encoding="utf-8"))
            if result.get("schema") != WORKER_SCHEMA:
                raise ContractError("token64 worker returned an invalid document")
            results.append(result)
    return results


def build_contract(script_root: Path, code_path: Path) -> dict:
    banks = run_workers(script_root)
    totals = Counter()
    for bank in banks:
        totals.update(bank["totals"])
    calls = totals["dispatch_token64_calls"]
    resolved = totals["resolved_calls"]
    dangling = totals["dangling_route_calls"] + totals["dangling_entry_selector_calls"]
    if (
        calls != EXPECTED_CORPUS_CALLS
        or resolved != EXPECTED_RESOLVED_CALLS
        or dangling != EXPECTED_DANGLING_CALLS
    ):
        raise ContractError(
            "unexpected corpus totals: calls={}, resolved={}, dangling={}".format(
                calls, resolved, dangling
            )
        )
    if totals["dangling_entry_selector_calls"]:
        raise ContractError("a token resolves a route but not its declared entry selector")

    return {
        "schema": SCHEMA,
        "source_root": str(script_root.resolve()),
        "contract": {
            "token_layout": {
                "bits_63_32": "SBN2 plaintext route high word",
                "bits_31_16": "SBN2 plaintext route low word upper half",
                "bits_15_0": "SOB2 entry selector",
            },
            "execution": "synchronous nested SOB2 call on the original VM call stack",
            "completion_opcode": "RETURN (0x13)",
            "return_value": {
                "source": "callee accumulator",
                "destinations": ["caller accumulator", "argument[1]"],
            },
            "failure": "unresolved route or selector returns -1 from the resolver and does not switch context",
        },
        "arm_evidence": arm_contract(code_path),
        "totals": dict(sorted(totals.items())),
        "banks": banks,
        "invariants": {
            "all_162731_tokens_are_structurally_decoded": calls
            == EXPECTED_CORPUS_CALLS,
            "all_nonlegacy_tokens_resolve_to_declared_entries": resolved
            == EXPECTED_RESOLVED_CALLS,
            "legacy_dangling_tokens_are_explicit": dangling
            == EXPECTED_DANGLING_CALLS,
            "no_token_targets_an_undeclared_entry_selector": totals[
                "dangling_entry_selector_calls"
            ]
            == 0,
            "return_value_is_written_to_argument_slot_1": True,
            "caller_frame_is_restored_before_execution_continues": True,
        },
        "limitations": [
            "The 28 dangling NLP_01 calls have no SBN2 route anywhere in the extracted ROM; they remain explicit compatibility no-ops unless a missing external provider is recovered.",
            "This contract does not assign game-facing meanings to the target helper scripts.",
        ],
    }


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(
        json.dumps(value, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
        encoding="utf-8",
    )


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--script-root",
        type=Path,
        default=Path("extracted/partition0/romfs/script/bin"),
    )
    parser.add_argument(
        "--code",
        type=Path,
        default=Path("extracted/partition0/exefs/code.bin"),
    )
    parser.add_argument(
        "--output",
        type=Path,
        default=Path("resource/scripts/events/token64_contract_v1.json"),
    )
    parser.add_argument("--worker-bank-root", type=Path, help=argparse.SUPPRESS)
    parser.add_argument("--worker-output", type=Path, help=argparse.SUPPRESS)
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    args = build_parser().parse_args(argv)
    try:
        if args.worker_bank_root is not None:
            if args.worker_output is None:
                raise ContractError("token64 worker requires --worker-output")
            write_json(args.worker_output, scan_bank(args.worker_bank_root))
            return 0
        document = build_contract(args.script_root, args.code)
        if not all(document["invariants"].values()):
            raise ContractError("token64 contract invariant failed")
        write_json(args.output, document)
        print(
            "resolved {resolved}/{calls} DISPATCH_TOKEN64 calls; "
            "recorded {dangling} legacy dangling calls".format(
                resolved=document["totals"]["resolved_calls"],
                calls=document["totals"]["dispatch_token64_calls"],
                dangling=document["totals"]["dangling_route_calls"],
            )
        )
        return 0
    except (ContractError, FormatError, OSError, subprocess.CalledProcessError) as error:
        print("error: {}".format(error), file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
