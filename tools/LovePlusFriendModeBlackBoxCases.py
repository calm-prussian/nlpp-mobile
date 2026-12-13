#!/usr/bin/env python3
"""Normalize official-guide CSV rows into a non-runtime acceptance catalog.

This tool performs no scene, token, flag, threshold, or route inference. It can
join an independently extracted encounter proof. Other mappings remain Missing
so the catalog cannot silently become a source of gameplay rules.
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import json
from pathlib import Path
from typing import Sequence


SCHEMA = "loveplus-friend-mode-black-box-cases-v1"
EXPECTED_HEADERS = ("日文名称", "中文名称", "中文条件")
EXPECTED_INPUTS = {
    "manaka": (
        "loveplus_manaka_events.csv",
        "d61d8861ff9f202349ca734b5f2d7064b2bb67d08158eb5c1b9e0234a559d253",
    ),
    "rinko": (
        "loveplus_rinko_events.csv",
        "88de27d43feaf2dec393389058a0b0001de20f0ae767d93fd4a5ccedc8c2461c",
    ),
    "nene": (
        "loveplus_nene_events.csv",
        "dcc460e39e6a6d5e32efd5ab56aafbaef2c718e7a1942efd96f0c9b9b62176a4",
    ),
}


class CatalogError(ValueError):
    pass


def _sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def _family(row: int) -> str:
    if row <= 4:
        return "first_encounter_by_season"
    if row <= 25:
        return "relationship_and_three_dates"
    if row <= 43:
        return "rivalry_jealousy_and_personality_branch"
    if row <= 55:
        return "personality_specific_event"
    if row <= 61:
        return "cross_girl_consultation"
    if row <= 64:
        return "post_dream_max_affection"
    if row <= 71:
        return "confession_and_rejection"
    return "out_of_scope_boundary"


def _read_source(girl: str, path: Path) -> tuple[dict, list[dict]]:
    expected_name, expected_digest = EXPECTED_INPUTS[girl]
    data = path.read_bytes()
    digest = _sha256(data)
    if path.name != expected_name or digest != expected_digest:
        raise CatalogError(f"{girl} CSV identity differs from the supplied guide case file")
    with path.open("r", encoding="utf-8-sig", newline="") as source:
        reader = csv.DictReader(source)
        if tuple(reader.fieldnames or ()) != EXPECTED_HEADERS:
            raise CatalogError(f"{girl} CSV headers differ")
        source_rows = list(reader)
    if len(source_rows) != 80:
        raise CatalogError(f"{girl} CSV must contain exactly 80 guide cases")
    cases = []
    for index, source_row in enumerate(source_rows, start=1):
        cases.append({
            "case_id": f"{girl}-{index:03d}",
            "girl": girl,
            "row": index,
            "scope": "friend_mode" if index <= 71 else "out_of_scope",
            "family": _family(index),
            "display": {
                "japanese_name": source_row["日文名称"],
                "chinese_name": source_row["中文名称"],
                "chinese_observation": source_row["中文条件"],
            },
            "original_evidence": {
                "status": "Missing",
                "script_owner": None,
                "object": None,
                "entry_selector": None,
                "token": None,
                "condition_query": None,
                "code_bin_addresses": [],
                "notes": "Awaiting code.bin/original-resource proof; names are not used for inference.",
            },
        })
    return ({
        "girl": girl,
        "file": expected_name,
        "bytes": len(data),
        "sha256": digest,
        "rows": len(source_rows),
    }, cases)


def apply_encounter_evidence(document: dict, evidence: dict) -> None:
    """Join independently proven scene identities, not guide-derived rules."""
    if evidence.get("schema") != "loveplus-friend-seasonal-encounter-evidence-v1" or \
            evidence.get("runtime_input") is not False:
        raise CatalogError("invalid non-runtime encounter evidence")
    by_id = {case["case_id"]: case for case in document["cases"]}
    seen = set()
    for proof in evidence["cases"]:
        case_id = proof["guide_case_id"]
        case = by_id.get(case_id)
        if case is None or case_id in seen or case["family"] != "first_encounter_by_season" or \
                proof["status"] != "SceneIdentityVerified" or proof["season"] != case["row"] - 1:
            raise CatalogError("encounter evidence does not identify a unique seasonal case")
        seen.add(case_id)
        # Source CSV identity is already locked. This is a label association,
        # not a parser that translates its prose into an eligibility predicate.
        case["original_evidence"] = {
            "status": proof["status"],
            "script_owner": proof["script_owner"], "object": proof["object"],
            "entry_selector": proof["entry_selector"], "token": proof["token"],
            "condition_query": proof["condition_query"],
            "code_bin_addresses": evidence["vm_addresses"] + evidence["introduction_addresses"] +
                proof["query_literal_addresses"],
            "evidence_document": "friend-seasonal-encounter-evidence-v1.json",
            "notes": proof["limits"],
        }
    if len(seen) != 12:
        raise CatalogError("seasonal evidence must cover all twelve identities")
    document["summary"]["mapped_cases"] = sum(
        case['original_evidence']['status'] != 'Missing' for case in document['cases'])
    document["summary"]["fully_verified_cases"] = 0


def apply_declaration_evidence(document: dict, evidence: dict) -> None:
    """Associate guide labels with independently extracted ordinary TYPE scenes.

    Row numbers label acceptance/refusal cases only. They never select a route
    at runtime or supply a personality/affection eligibility condition.
    """
    if evidence.get('schema') != 'loveplus-friend-declaration-evidence-v1' or \
            evidence.get('runtime_input') is not False or len(evidence.get('cases', [])) != 9:
        raise CatalogError('invalid non-runtime declaration evidence')
    by_id = {case['case_id']: case for case in document['cases']}
    seen = set()
    for proof in evidence['cases']:
        girl, mode = proof['girl'], proof['condition_type']
        if girl not in range(3) or mode not in range(3) or (girl, mode) in seen or \
                proof['status'] != 'SceneIdentityVerified' or proof['entry_selector'] != 0:
            raise CatalogError('declaration evidence has invalid or duplicate TYPE identity')
        seen.add((girl, mode))
        for first_row, outcome in ((65, 'accept'), (68, 'refuse')):
            case = by_id[f'{("manaka", "rinko", "nene")[girl]}-{first_row + mode:03d}']
            if case['family'] != 'confession_and_rejection':
                raise CatalogError('guide label is not a declaration case')
            case['original_evidence'] = dict(
                status=proof['status'], script_owner=proof['script_owner'], object=proof['object'],
                entry_selector=0, token=proof['token'], condition_query=proof['condition_query'],
                code_bin_addresses=[f'0x{address:08x}' for address in evidence['addresses']],
                condition_type=mode, choice_outcome=outcome,
                evidence_document='friend-declaration-evidence-v1.json',
                notes='Ordinary TYPE scene identity; not all eligibility, natural choice branches or presentation parity.')
    document['summary']['mapped_cases'] = sum(
        case['original_evidence']['status'] != 'Missing' for case in document['cases'])
    document['summary']['fully_verified_cases'] = 0


def apply_post_dream_evidence(document: dict, evidence: dict) -> None:
    """Attach labels only after dream-writer / ADV-consumer identity is proven."""
    if evidence.get('schema') != 'loveplus-friend-post-dream-evidence-v1' or \
            evidence.get('runtime_input') is not False or len(evidence.get('cases', [])) != 9:
        raise CatalogError('invalid non-runtime post-dream evidence')
    by_id = {case['case_id']: case for case in document['cases']}
    seen = set()
    for proof in evidence['cases']:
        girl, mode = proof['girl'], proof['condition_type']
        if girl not in range(3) or mode not in range(3) or (girl, mode) in seen or \
                proof['status'] != 'SceneIdentityVerified' or proof['entry_selector'] != 0:
            raise CatalogError('post-dream evidence has invalid or duplicate TYPE identity')
        seen.add((girl, mode))
        case = by_id[f'{("manaka", "rinko", "nene")[girl]}-{62 + mode:03d}']
        if case['family'] != 'post_dream_max_affection':
            raise CatalogError('guide label is not a post-dream case')
        case['original_evidence'] = dict(
            status=proof['status'], script_owner=proof['script_owner'], object=proof['object'],
            entry_selector=0, token=proof['token'], condition_query=proof['condition_query'],
            code_bin_addresses=[f'0x{address:08x}' for address in evidence['addresses']],
            condition_type=mode, evidence_document='friend-post-dream-evidence-v1.json',
            notes='Dream writer / TYPE-specific ADV consumer identity; not all eligibility, natural reachability or presentation parity.')
    document['summary']['mapped_cases'] = sum(
        case['original_evidence']['status'] != 'Missing' for case in document['cases'])
    document['summary']['fully_verified_cases'] = 0


def build_catalog(paths: dict[str, Path], encounter_evidence: dict | None = None,
                  declaration_evidence: dict | None = None, post_dream_evidence: dict | None = None) -> dict:
    if set(paths) != set(EXPECTED_INPUTS):
        raise CatalogError("exactly the manaka, rinko, and nene CSV inputs are required")
    sources = []
    cases = []
    for girl in ("manaka", "rinko", "nene"):
        source, rows = _read_source(girl, paths[girl])
        sources.append(source)
        cases.extend(rows)
    document = {
        "schema": SCHEMA,
        "purpose": "black-box acceptance only",
        "runtime_input": False,
        "mapping_policy": {
            "infer_from_name_similarity": False,
            "infer_thresholds_from_guide_text": False,
            "generate_runtime_routes": False,
            "required_original_sources": [
                "code.bin",
                "original condition database",
                "original script banks",
                "original BTBL/MLP/MDC resources",
                "original dynamic trace when static proof is insufficient",
            ],
        },
        "sources": sources,
        "summary": {
            "cases": len(cases),
            "friend_mode_cases": sum(row["scope"] == "friend_mode" for row in cases),
            "out_of_scope_cases": sum(row["scope"] == "out_of_scope" for row in cases),
            "mapped_cases": 0,
        },
        "cases": cases,
    }
    if encounter_evidence is not None:
        apply_encounter_evidence(document, encounter_evidence)
    if declaration_evidence is not None:
        apply_declaration_evidence(document, declaration_evidence)
    if post_dream_evidence is not None:
        apply_post_dream_evidence(document, post_dream_evidence)
    return document


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--manaka", type=Path, required=True)
    parser.add_argument("--rinko", type=Path, required=True)
    parser.add_argument("--nene", type=Path, required=True)
    parser.add_argument("--encounter-evidence", type=Path,
                        default=Path("docs/learning/friend-seasonal-encounter-evidence-v1.json"))
    parser.add_argument("--declaration-evidence", type=Path,
                        default=Path("docs/learning/friend-declaration-evidence-v1.json"))
    parser.add_argument("--output", type=Path,
                        default=Path("docs/learning/friend-mode-black-box-cases-v1.json"))
    parser.add_argument('--post-dream-evidence', type=Path,
                        default=Path('docs/learning/friend-post-dream-evidence-v1.json'))
    args = parser.parse_args(argv)
    document = build_catalog({
        "manaka": args.manaka,
        "rinko": args.rinko,
        "nene": args.nene,
    }, json.loads(args.encounter_evidence.read_text()), json.loads(args.declaration_evidence.read_text()),
       json.loads(args.post_dream_evidence.read_text()))
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + "\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
