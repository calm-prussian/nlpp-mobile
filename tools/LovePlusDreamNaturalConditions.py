"""Audit all 60 dream eligibility paths; never substitute unknown Lover owners.

Append query spellings are hash reconstructions. Matching NPOS roots and SINF
routes are evidence; calling owner reachability is deliberately not inferred.
"""
from __future__ import annotations

import argparse
import json
import struct
from pathlib import Path

from tools.LovePlusDreamGalleryCatalog import ROOT, build_catalog
from tools.LovePlusFriendConditionContract import chunks, parse

QUERY_NAMES = [f'condition_{bank}{girl}_dream_{mode}'
               for bank, mode in [('042', 'friend'), ('042', 'lover'), ('086', 'append')]
               for girl in ('tkn', 'kby', 'ang')]

# Observations from code.bin 40628c, not guessed user-facing condition names.
SELECTOR_OBSERVATIONS = {
    3: 'Completed-action owner: four status/category slots at backend+0x81/+0x89; 72aacc category membership.',
    6: 'Selected heroine equals argument minus one.',
    18: 'Read original bit-flag bank by argument; compare expected auxiliary.',
    22: 'Read original bit-flag bank by argument; compare expected auxiliary.',
    26: 'Read original bit-flag bank by argument; compare expected auxiliary.',
    34: 'Calendar season membership axis.',
    35: 'Time-slot axis (portable Friend uses slot+2); native membership encoding.',
    40: 'Calendar special-day axis.',
    43: 'Current month/day membership in seven dates at 7c8ea0.',
    44: 'Calendar day axis.',
    55: 'Weather axis: group 4 includes 0/1; group 5 includes 2/3; nonzero operand inverts.',
    81: 'Backend+0x24 -> +0x18 -> 3e3444(owner,0) -> 728eb0; business meaning unresolved.',
    104: 'Manaka native relationship stage.',
    105: 'Rinko native relationship stage.',
    106: 'Nene native relationship stage.',
    117: 'Elapsed calendar days from backend+0x20 owner+0x38, floored by backend+0x28 owner+0x38; negative elapsed may write floor 7.',
    146: 'Backend+0x60 -> 361560 bucket 2 -> 727fd4(mapped argument); argument 0x57 special case.',
    147: 'Backend+0x60 -> 361560 bucket 3 -> 727fd4(mapped argument).',
    148: 'Backend+0x60 -> 361560 bucket 4 -> 727fd4(mapped argument).',
    150: 'Backend+0x44 owner ushort at +0x4c.',
    151: 'Backend+0x44 owner ushort at +0x58.',
    185: 'Backend+0x2c -> 268f5c(selected owner) -> +0x54 -> byte at +0x12+argument.',
    186: 'Backend+0x24 -> owner+0x30 -> byte at +0x4c+argument.',
    195: 'Backend+0x60 -> 361560 bucket 0 -> 727fd4(signed short argument); original ARM bucket ABI verified.',
    196: 'Backend+0x60 -> 361560 bucket 1 -> 727fd4(signed short argument).',
    203: 'Backend+0x48 owner uint at +0x14.',
    204: 'Backend+0x48 owner uint at +0x28.',
    216: 'Original U8 flag 04000206 compared to argument.',
    217: '72b098 anchor 0x5a -> 3cedbc -> global 008a73a8/ac; 75b50c initializes it through 6022d0(2000,1,1), fixed epoch date difference.',
    220: 'Backend+0x68; argument 0/1/2 selects uint +0xa0/+0x104/+0x20; compare auxiliary.',
    221: 'Backend+0x60 -> 361560 bucket 0 -> 727fa8(argument); compare auxiliary.',
    229: 'Original U8 flag selected by 7c9014[auxiliary 0..2]; compare argument low byte.',
    240: 'Original U8 flag 0400081a compared to argument low byte.',
    267: '726274 reads original U8 flag 0400020a + argument; compare auxiliary.',
    268: '262870 reads spot-counter bucket 2, spot 606; compare argument.',
    271: '26240c reads spot-counter bucket 2, spot 11301; compare argument.',
    272: '261f10 sums bucket 2 spots 613,414,310,217,115,19; compare argument.',
    273: '262854 reads spot-counter bucket 2, spot 607; compare argument.',
}


def extract(data: bytes, gallery: dict) -> dict:
    contract = parse(data, names=QUERY_NAMES)  # Hash-lock before traversing offsets.
    sections = chunks(data)
    nodes = list(struct.iter_unpack('<HHHHH', sections['NODE']))
    indices = list(struct.unpack('<25352H', sections['U16B']))
    results = {row['index']: row for row in contract['results']}
    predicates = {row['index']: row for row in contract['predicates']}
    routes = {}
    for query in contract['queries']:
        base = query['root_node_index']

        def visit(relative: int, path: list[int], ancestors: set[int]) -> None:
            absolute = base + relative
            if absolute in ancestors:
                raise ValueError('Cyclic condition path')
            predicate, count, offset, child, _ = nodes[absolute]
            current = path + [predicate]
            for index in indices[offset:offset + count]:
                token = results[index]['token'][2:]
                row = routes.setdefault(token, dict(queryName=query['name'], queryHash=query['name_hash'],
                    rootNode=base, resultIndex=index, resultPriority=results[index]['priority'],
                    nativeIdentity=results[index]['native_identity'], predicatePaths=[]))
                if row['queryName'] != query['name']:
                    raise ValueError('Ambiguous dream query ownership')
                row['predicatePaths'].append(current)
            while child:
                visit(child, current, ancestors | {absolute})
                child = nodes[base + child][4]
        visit(0, [], set())
    entries = []
    for entry in gallery['entries']:
        route = routes[entry['token']]
        friend = route['queryName'].endswith('_friend')
        entries.append(dict(entry, **route,
            selectors=sorted({predicates[p]['selector'] for path in route['predicatePaths'] for p in path}),
            naturalOwner='Friend SleepHome' if friend else 'Lover owner not implemented',
            portableNaturalReachability=friend,
            queryNameEvidence='hash reconstruction' if route['queryName'].endswith('_append') else 'code.bin UTF-16'))
    if len(entries) != 60 or len(routes) != 60:
        raise ValueError('Expected exactly all 60 original dreams')
    used = sorted({row['selector'] for row in predicates.values()})
    if set(used) != set(SELECTOR_OBSERVATIONS):
        raise ValueError('Unreviewed selector set')
    return dict(schema='loveplus-dream-natural-conditions-v1', sources=contract['sources'],
        evidence=dict(predicateBackend='0x0040628c',
            reaEvidence='ev_b7288d0cd773add2eb4167e2d3287d2724c4ba463b82e7499f3c111fa1ef7f54',
            friendQueryStrings=['0x00756afc', '0x00756b3c', '0x00756b7c'],
            loverQueryStrings=['0x0075606c', '0x007560ac', '0x007560ec']),
        eligibilityPolicy='No default-true fallback. Only existing Friend owner is wired; Lover and append need their original state producers.',
        queries=contract['queries'], predicates=contract['predicates'], entries=entries,
        selectors=[dict(selector=s, observation=SELECTOR_OBSERVATIONS[s],
            source='0x0040628c', loverOwnerParity='unverified') for s in used])


def build(root: Path = ROOT) -> dict:
    return extract((root / 'unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes').read_bytes(),
                   build_catalog(root))


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=ROOT / 'build/dream-natural-conditions.json')
    args = parser.parse_args()
    document = build()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n')
    print(f"Exported {len(document['entries'])} dream paths, {len(document['selectors'])} native selectors to {args.output}")


if __name__ == '__main__':
    main()
