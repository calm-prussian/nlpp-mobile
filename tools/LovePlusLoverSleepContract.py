"""Extract the original Lover SleepHome refine graph and typed candidate contract.

This is an offline audit, not eligibility defaults or runtime game data. Both
refine and final STAT predicates must be evaluated against actual Lover owners.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import mmap
import struct
from pathlib import Path

from tools.LovePlusDreamNaturalConditions import ROOT, QUERY_NAMES
from tools.LovePlusFriendConditionContract import chunks as stat_chunks, name_hash, parse as validate_stat
from tools.LovePlusNativeResourceIndex import NativeResourceIndex

RESOURCE_ID = 0x15020000
RESOURCE_OFFSET = 0x289A8800
RESOURCE_SIZE = 16860
RESOURCE_SHA256 = '5cf513ee41215d88c6e00b0890adbe7ea008683d282e1af78c638e71843ef7c5'
REFINE_QUERY = 'refine_condition_sleep_lovermode'


def parse_refine(raw: bytes, query: str = REFINE_QUERY) -> dict:
    if len(raw) != RESOURCE_SIZE or hashlib.sha256(raw).hexdigest() != RESOURCE_SHA256:
        raise ValueError('Unsupported original refine resource')
    sections, offset = {}, 0
    while offset < len(raw):
        tag = raw[offset:offset + 4]
        size = struct.unpack_from('<I', raw, offset + 4)[0]
        offset += 8
        if tag == b'\0' * 4:
            break
        sections[tag.decode('ascii')] = raw[offset:offset + size]
        offset += size
    nodes = list(struct.iter_unpack('<5H', sections['NODE']))
    predicates = list(struct.iter_unpack('<hhII', sections['COND']))
    results = list(struct.iter_unpack('<3H', sections['RBIN']))
    indices = struct.unpack('<' + str(len(sections['U16B']) // 2) + 'H', sections['U16B'])
    hashes = struct.unpack('<' + str(len(sections['U32B']) // 4) + 'I', sections['U32B'])
    root = dict(struct.iter_unpack('<II', sections['NPOS']))[name_hash(query)] // 10
    paths = []

    def visit(relative: int, path: list[int], ancestors: set[int]) -> None:
        absolute = root + relative
        if absolute in ancestors:
            raise ValueError('Cyclic refine graph')
        p, count, at, child, _ = nodes[absolute]
        chain = path + [p]
        for index in indices[at:at + count]:
            subtype, length, start = results[index]
            paths.append(dict(refineResultIndex=index, subtype=subtype, predicatePath=chain,
                              queryHashes=[f'{h:08x}' for h in hashes[start:start + length]]))
        while child:
            visit(child, chain, ancestors | {absolute})
            child = nodes[root + child][4]
    relative = 0
    seen_roots = set()
    while True:
        if relative in seen_roots:
            raise ValueError('Cyclic refine root siblings')
        seen_roots.add(relative)
        visit(relative, [], set())
        relative = nodes[root + relative][4]
        if not relative:
            break
    used = sorted({p for row in paths for p in row['predicatePath']})
    return dict(query=query, queryHash=f'{name_hash(query):08x}', rootNode=root, paths=paths,
                predicates=[dict(index=i, selector=predicates[i][0], operand=predicates[i][1],
                                 argument=predicates[i][2], auxiliary=predicates[i][3]) for i in used])


def attach_stat_queries(document: dict, raw: bytes) -> dict:
    validate_stat(raw, names=QUERY_NAMES)
    sections = stat_chunks(raw)
    nodes = list(struct.iter_unpack('<5H', sections['NODE']))
    predicates = list(struct.iter_unpack('<hhII', sections['COND']))
    results = list(struct.iter_unpack('<QIhBB', sections['SINF']))
    indices = struct.unpack('<25352H', sections['U16B'])
    roots = dict(struct.iter_unpack('<II', sections['NPOS']))
    names = {f'{name_hash(n):08x}': n for n in QUERY_NAMES}
    names[f'{name_hash("condition_001ply_bed_00"):08x}'] = 'condition_001ply_bed_00'
    queries = []
    for hash_text in dict.fromkeys(h for path in document['paths'] for h in path['queryHashes']):
        base = roots[int(hash_text, 16)] // 10
        paths, used = [], set()

        def visit(relative: int, chain: list[int], ancestors: set[int]) -> None:
            if relative in ancestors:
                raise ValueError('Cyclic STAT query graph')
            predicate, count, at, child, _ = nodes[base + relative]
            chain = chain + [predicate]
            used.add(predicate)
            for index in indices[at:at + count]:
                token, identity, priority, evaluated, flag = results[index]
                paths.append(dict(resultIndex=index, token=f'{token:016x}', identity=identity,
                                  priority=priority, evaluated=evaluated, nativeFlag=flag, predicatePath=chain))
            while child:
                visit(child, chain, ancestors | {relative})
                child = nodes[base + child][4]
        relative = 0
        seen_roots = set()
        while True:
            if relative in seen_roots:
                raise ValueError('Cyclic STAT root siblings')
            seen_roots.add(relative)
            visit(relative, [], set())
            relative = nodes[base + relative][4]
            if not relative:
                break
        queries.append(dict(hash=hash_text, name=names.get(hash_text), rootNode=base, paths=paths,
            predicates=[dict(index=i, selector=predicates[i][0], operand=predicates[i][1],
                             argument=predicates[i][2], auxiliary=predicates[i][3]) for i in sorted(used)]))
    return dict(document, queries=queries)


def read_refine(root: Path = ROOT) -> bytes:
    with (root / 'extracted/partition0/romfs/img.bin').open('rb') as stream:
        with mmap.mmap(stream.fileno(), 0, access=mmap.ACCESS_READ) as image:
            address = NativeResourceIndex(image).package_offset(RESOURCE_ID)
            if address != RESOURCE_OFFSET:
                raise ValueError('Original resource directory differs')
            raw = bytes(image[address:address + RESOURCE_SIZE])
            parse_refine(raw)
            return raw


def build(root: Path = ROOT) -> dict:
    refine = parse_refine(read_refine(root))
    document = attach_stat_queries(refine, (root / 'unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes').read_bytes())
    return dict(schema='loveplus-lover-sleep-contract-v1', runtimeInput=False,
        source=dict(resourceId=f'{RESOURCE_ID:08x}', imageOffset=RESOURCE_OFFSET, size=RESOURCE_SIZE,
                    sha256=RESOURCE_SHA256),
        ownerChain=['4cd298 subtype 3', '3b39b4', '40cb78 kind 2', '40cac8', '6f0818', '6f2d70', '6f0bc8', '6f0908', '40cb94'],
        selection=dict(maximumResults=300, globalHighestPriority=True, priorityTie='original 6ebcb4 RNG',
            filter='When multiple candidates, omit nonzero byte +0xc and up to sixteen backend+0xb4 recent tokens.',
            noFilteredCandidates='Random from full collected candidate set; do not manufacture a dream.',
            singleCandidate='Return directly, including its subtype; no recent-token filter.',
            postSelection='3b39b4 subtype3 request: subtype21 winner clears token; otherwise subtype becomes winner subtype.'),
        sleepLifecycle=dict(factory='4cd200', update='4cd298', eventOwner='3b39b4',
            order=['subtype 0x23 request and wait', 'subtype 3 refined request',
                   'nonzero subtype3 winner launches process0x6f', 'other winner launches process0x39'],
            dayAdvance='Not Friend 4cdf24; Lover calendar/RTC owner must supply date transition.'),
        evidence=['ev_e2ccbcbf664da7d597be008b74e4b46d603914d8983153dfca3b2d1a443012ac',
                  'ev_b7288d0cd773add2eb4167e2d3287d2724c4ba463b82e7499f3c111fa1ef7f54',
                  'ev_23a199c8424805fdb30d901a46e174f0527cfd7ca90fd1b8c3d8924e51df5d6d',
                  'ev_1147d8b4410df6941579c28dc2c94f7d47ae0903377dfc02f63188dd807c1597'], **document)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=ROOT / 'build/lover-sleep-contract.json')
    parser.add_argument('--stage', action='store_true', help='Stage verified original refine bytes for Unity')
    args = parser.parse_args()
    if args.stage:
        target = ROOT / 'unity-assets/content/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes'
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(read_refine())
    document = build()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n')
    print(f"Recovered {len(document['paths'])} typed refine paths and {len(document['queries'])} final queries")


if __name__ == '__main__':
    main()
