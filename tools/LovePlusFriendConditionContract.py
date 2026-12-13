#!/usr/bin/env python3
"""Export original Friend Mode condition queries as an audit contract.

The query graph is read from the staged byte-identical STAT resource. Query
names are recovered from code.bin control flow and UTF-16 tables. This
includes the separate 971 quest owner, even where Unity has not yet wired
the producer. No guide/CSV data enters this contract.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import struct
from pathlib import Path


SCHEMA = "loveplus-friend-condition-contract-v1"
SOURCE_SHA256 = "9f1c35f96bedc875e5d99709912dcb3ad31131ed27878d03e5a28ddb04cf5996"
SOURCE_SIZE = 0xC398C
CODE_SHA256 = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"

GIRL_CODES = ("tkn", "kby", "ang")
GIRL_TEMPLATES = (
    "condition_055{}_rencounter_00",
    "condition_142{}_friend_part",
    "condition_142{}_friend_part_quest_noicon",
    "condition_143{}_friend_jealousy",
    "condition_920{}_friend_interrupt_encounter",
    "condition_921{}_friend_encounter",
    "condition_922{}_friend_go_school_encounter",
    "condition_000{}_appearance_00",
    "condition_001{}_adv_00",
    "condition_002{}_declaration_00",
    "condition_050{}_chara_type_event",
    "condition_050{}_adv_append_cross_over",
    "condition_051{}_go_school_friend",
    "condition_051{}_leave_school_friend",
    "condition_143{}_friend_retrospect_declaration",
    "condition_037{}_after_dream_friend",
    # Friend SleepHome subtype-3 owner: code.bin 0x003b48c4 dispatches
    # through the descriptor table at 0x007ca224. Its first three entries
    # are initialized from the UTF-16 names at 0x00756afc..0x00756b7c.
    "condition_042{}_dream_friend",
    "condition_142{}_friend_part_quest",
    "condition_037{}_special_day_friend",
    "condition_037{}_memorial_day_friend",
    # Separate Friend quest owner: code.bin UTF-16 names at
    # 0x00756218/0x0075624c/0x00756280, queried via 0x0040e3e0.
    "condition_971{}_quest",
)


class ContractError(ValueError):
    pass


def name_hash(value: str) -> int:
    result = 0x811C9DC5
    for value_byte in value.encode("ascii"):
        result = ((result * 0x01000193) & 0xFFFFFFFF) ^ value_byte
    return result


def query_names() -> list[str]:
    values = {
        "condition_011ply_action_command_friend",
        # Despite its name, original SINF rows 1853..1864 route to the
        # QDAT Friend quest IDs 116..119 in p971.
        "condition_971ply_quest_lover_event",
    }
    for code in GIRL_CODES:
        values.update(template.format(code) for template in GIRL_TEMPLATES)
    return sorted(values)


def chunks(data: bytes) -> dict[str, bytes]:
    if len(data) != SOURCE_SIZE or data[:4] != b"STAT":
        raise ContractError("condition database framing/size mismatch")
    result: dict[str, bytes] = {}
    offset = 8
    while offset < len(data):
        if offset + 8 > len(data):
            raise ContractError("truncated condition chunk header")
        tag = data[offset : offset + 4].decode("ascii")
        length = struct.unpack_from("<I", data, offset + 4)[0]
        start = offset + 8
        end = start + length
        if end > len(data) or tag in result:
            raise ContractError("invalid condition chunk table")
        result[tag] = data[start:end]
        offset = end
    if offset != len(data):
        raise ContractError("condition database trailing bytes")
    return result


def parse(data: bytes, *, names: list[str] | None = None) -> dict:
    digest = hashlib.sha256(data).hexdigest()
    if digest != SOURCE_SHA256:
        raise ContractError(f"condition database sha256 mismatch: {digest}")
    sections = chunks(data)
    expected_lengths = {
        "SINF": 26206 * 16,
        "INFO": 8,
        "COND": 7232 * 12,
        "NPOS": 632 * 8,
        "NODE": 23926 * 10,
        "U16B": 25352 * 2,
    }
    for tag, expected in expected_lengths.items():
        if len(sections.get(tag, b"")) != expected:
            raise ContractError(f"{tag} length mismatch")

    results = [
        struct.unpack_from("<QIhBB", sections["SINF"], index * 16)
        for index in range(26206)
    ]
    predicates = [
        struct.unpack_from("<hhII", sections["COND"], index * 12)
        for index in range(7232)
    ]
    nodes = [
        struct.unpack_from("<HHHHH", sections["NODE"], index * 10)
        for index in range(23926)
    ]
    result_indices = list(struct.unpack("<25352H", sections["U16B"]))
    query_offsets = {
        query_hash: node_offset
        for query_hash, node_offset in struct.iter_unpack("<II", sections["NPOS"])
    }
    if len(query_offsets) != 632:
        raise ContractError("NPOS contains repeated query hashes")

    query_rows = []
    reached_predicates: set[int] = set()
    reached_results: set[int] = set()
    for query_name in query_names() if names is None else names:
        query_hash = name_hash(query_name)
        if query_hash not in query_offsets:
            raise ContractError(f"runtime Friend query is absent: {query_name}")
        byte_offset = query_offsets[query_hash]
        if byte_offset % 10:
            raise ContractError(f"unaligned query node offset: {query_name}")
        base_node = byte_offset // 10
        visited: set[int] = set()
        emitted: set[int] = set()

        def visit(relative_index: int, chain: set[int]) -> None:
            absolute = base_node + relative_index
            if absolute < 0 or absolute >= len(nodes) or absolute in chain:
                raise ContractError(f"invalid/cyclic query graph: {query_name}")
            if absolute in visited:
                return
            visited.add(absolute)
            predicate_index, result_count, result_offset, child, alternate = nodes[absolute]
            if predicate_index >= len(predicates) or result_offset + result_count > len(result_indices):
                raise ContractError(f"invalid node reference: {query_name}")
            reached_predicates.add(predicate_index)
            for result_index in result_indices[result_offset : result_offset + result_count]:
                if result_index >= len(results):
                    raise ContractError(f"invalid result reference: {query_name}")
                emitted.add(result_index)
                reached_results.add(result_index)
            next_chain = set(chain)
            next_chain.add(absolute)
            sibling = child
            while sibling:
                visit(sibling, next_chain)
                sibling_absolute = base_node + sibling
                sibling = nodes[sibling_absolute][4]

        # 6ec104 walks the NPOS root's sibling chain as well as each node's
        # child chain. Rinko's 142 query has a second root at relative 57;
        # omitting it hides the 17182 branch from the audit contract.
        root = 0
        root_visits: set[int] = set()
        while True:
            if root in root_visits:
                raise ContractError(f"cyclic query root chain: {query_name}")
            root_visits.add(root)
            visit(root, set())
            root = nodes[base_node + root][4]
            if root == 0:
                break
        query_rows.append(
            {
                "name": query_name,
                "name_hash": f"0x{query_hash:08x}",
                "root_node_index": base_node,
                "reachable_node_indices": sorted(visited),
                "all_true_result_indices": sorted(emitted),
                "all_true_result_tokens": [
                    f"0x{results[index][0]:016x}" for index in sorted(emitted)
                ],
            }
        )

    predicate_rows = []
    for index in sorted(reached_predicates):
        selector, operand, argument, auxiliary = predicates[index]
        predicate_rows.append(
            {
                "index": index,
                "selector": selector,
                "operand": operand,
                "argument": argument,
                "auxiliary_argument": auxiliary,
            }
        )
    result_rows = []
    for index in sorted(reached_results):
        token, identity, priority, evaluated, native_flag = results[index]
        result_rows.append(
            {
                "index": index,
                "token": f"0x{token:016x}",
                "native_identity": identity,
                "priority": priority,
                "evaluated": evaluated,
                "native_flag": native_flag,
            }
        )
    return {
        "schema": SCHEMA,
        "generator": "tools/LovePlusFriendConditionContract.py",
        "sources": {
            "condition_database": {
                # Retain the recorded provenance identifier; physical inputs are
                # now read from resource/unity without changing their bytes.
                "path": "Assets/Resources/LovePlusDemo/Runtime/FriendMode/condition_database.bytes",
                "size": len(data),
                "sha256": digest,
            },
            "code_bin": {"sha256": CODE_SHA256},
            "guide_or_csv_runtime_input": False,
        },
        "totals": {
            "codebin_friend_queries": len(query_rows),
            "reachable_predicates": len(predicate_rows),
            "reachable_results": len(result_rows),
        },
        "queries": query_rows,
        "predicates": predicate_rows,
        "results": result_rows,
    }


def attach_token_routes(document: dict, token_contract_bytes: bytes) -> dict:
    token_digest = hashlib.sha256(token_contract_bytes).hexdigest()
    token_contract = json.loads(token_contract_bytes.decode("utf-8"))
    if token_contract.get("schema") != "loveplus-token64-contract-v1":
        raise ContractError("token64 route contract schema mismatch")
    routes: dict[str, list[dict]] = {}
    for bank in token_contract.get("banks", []):
        bank_name = bank["bank"]
        for row in bank.get("targets", []):
            routes.setdefault(row["token_hex"], []).append(
                {
                    "bank": bank_name,
                    "status": row["status"],
                    "target": row.get("target"),
                }
            )
    mapped = 0
    for result in document["results"]:
        result["script_routes"] = routes.get(result["token"], [])
        if result["script_routes"]:
            mapped += 1
    document["sources"]["token64_contract"] = {
        "path": "resource/scripts/events/token64_contract_v1.json",
        "sha256": token_digest,
        "schema": token_contract["schema"],
    }
    document["totals"]["results_with_token64_route_evidence"] = mapped
    document["totals"]["results_without_token64_route_evidence"] = (
        len(document["results"]) - mapped
    )
    return document


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--input",
        type=Path,
        default=Path("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"),
    )
    parser.add_argument(
        "--output",
        type=Path,
        default=Path("docs/learning/friend-mode-condition-contract-v1.json"),
    )
    parser.add_argument(
        "--token-contract",
        type=Path,
        default=Path("resource/scripts/events/token64_contract_v1.json"),
    )
    args = parser.parse_args()
    document = parse(args.input.read_bytes())
    document = attach_token_routes(document, args.token_contract.read_bytes())
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(
        json.dumps(document, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )


if __name__ == "__main__":
    main()
