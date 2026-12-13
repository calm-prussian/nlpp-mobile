"""Link original dream writers to TYPE-specific ADV consumers, without guide input."""
import argparse
import hashlib
import json
import struct
from pathlib import Path

from tools.LovePlusFriendConditionContract import chunks, parse
from tools.LovePlusFriendRivalryConditions import RivalryConditionOracle
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH
from tools.LovePlusToken64Contract import Sbn2File
from LovePlusScriptDisassembler import build_scenario_object_ir


def query_paths(document, raw, name):
    sections = chunks(raw)
    nodes = list(struct.iter_unpack('<5H', sections['NODE']))
    indices = [row[0] for row in struct.iter_unpack('<H', sections['U16B'])]
    root = next(row['root_node_index'] for row in document['queries'] if row['name'] == name)
    paths = []

    def visit(relative, chain, seen):
        absolute = root + relative
        if absolute in seen:
            raise ValueError('Cyclic condition graph')
        predicate, count, start, child, _ = nodes[absolute]
        branch = chain + [predicate]
        paths.extend((result, branch) for result in indices[start:start + count])
        siblings = set()
        while child:
            if child in siblings:
                raise ValueError('Cyclic sibling chain')
            siblings.add(child)
            visit(child, branch, seen | {absolute})
            child = nodes[root + child][4]

    visit(0, [], set())
    return paths


def bit_writers(obj):
    return [dict(flag=op['arguments'][1]['value']['value'], offset=op['source_offsets'][0])
            for block in obj['blocks'] for op in block['operations']
            if op.get('function_id') == 76 and len(op['arguments']) == 2 and
            op['arguments'][0]['value'].get('value') == 1 and
            op['arguments'][1]['value'].get('kind') == 'constant']


def build_document():
    from unicorn.arm_const import UC_ARM_REG_R0
    raw = (ROOT / 'unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes').read_bytes()
    document = parse(raw)
    predicates = {row['index']: row for row in document['predicates']}
    results = {row['index']: row for row in document['results']}
    oracle = RivalryConditionOracle()  # Locks code.bin SHA and executes actual TYPE mapping.
    cases, sources = [], {}

    def script(owner, token):
        path = ROOT / f'extracted/partition0/romfs/script/bin/script/{owner}.sbin2'
        sources[str(path.relative_to(ROOT))] = hashlib.sha256(path.read_bytes()).hexdigest()
        bank = Sbn2File.read(path)
        record = next(row for row in bank.records if row.dispatch_token(0) == int(token, 16))
        return record.index, build_scenario_object_ir(bank.objects[record.index])

    for girl, short, prefix in ((0, 'tkn', 't'), (1, 'kby', 'k'), (2, 'ang', 'a')):
        dream_query = f'condition_042{short}_dream_friend'
        dream_paths = query_paths(document, raw, dream_query)
        if len(dream_paths) != 1:
            raise ValueError('Expected unique original Friend dream path')
        result, dream_path = dream_paths[0]
        dream_token = results[result]['token']
        dream_object, dream = script(prefix + '042', dream_token)
        dream_guards = [predicates[index] for index in dream_path]
        dream_flags = [writer for writer in bit_writers(dream)
                       if any(p['selector'] in (18, 22, 26) and p['argument'] == writer['flag'] and
                              p['auxiliary_argument'] == 0 for p in dream_guards)]
        if len(dream_flags) != 1:
            raise ValueError('Dream completion writer is not unique')
        dream_flag = dream_flags[0]['flag']
        query = f'condition_001{short}_adv_00'
        paths = [(result, branch) for result, branch in query_paths(document, raw, query)
                 if any(predicates[index]['selector'] in (18, 22, 26) and
                        predicates[index]['argument'] == dream_flag and
                        predicates[index]['auxiliary_argument'] == 1 for index in branch)]
        if len(paths) != 3:
            raise ValueError('Dream flag does not have exactly three original ADV consumers')
        oracle.o.call(0x269EDC, (girl,))
        excluded = oracle.o.uc.reg_read(UC_ARM_REG_R0)
        for result, branch in paths:
            guards = [predicates[index] for index in branch]
            guard = next(p for p in guards if p['selector'] == 59 + girl)
            types = []
            for character_type in range(4):
                if character_type == excluded:
                    continue
                oracle.put(oracle.RELATIONS + 12 + girl * 0xA4 + 0x30, 'I', character_type)
                if oracle.evaluate(guard['selector'], guard['argument'], guard['auxiliary_argument'], guard['operand']):
                    types.append(character_type)
            if len(types) != 1:
                raise ValueError('TYPE identity is not unique')
            token = results[result]['token']
            # The token's original owner field selects the bank; do not infer
            # an object number from a display label or token subfield.
            owner = prefix + f'{(int(token, 16) >> 40) & 0xFFFF:03d}'
            obj_index, obj = script(owner, token)
            consumed = [writer for writer in bit_writers(obj)
                        if any(p['selector'] in (18, 22, 26) and p['argument'] == writer['flag'] and
                               p['auxiliary_argument'] == 0 for p in guards)]
            if len(consumed) != 1:
                raise ValueError('Scene repeat guard does not match original script writer')
            windows = [dict(flag=op['arguments'][1]['value']['value'],
                            delta=op['arguments'][0]['value']['value'], offset=op['source_offsets'][0])
                       for block in dream['blocks'] for op in block['operations']
                       if op.get('function_id') == 81 and len(op['arguments']) == 2 and
                       all(arg['value'].get('kind') == 'constant' for arg in op['arguments']) and
                       any(p['selector'] in (21, 25, 29) and p['auxiliary_argument'] == 1 and
                           p['argument'] == op['arguments'][1]['value']['value'] for p in guards)]
            if len(windows) != 1:
                raise ValueError('Dream script must produce the positive time window')
            cases.append(dict(girl=girl, character_type=types[0], condition_type=guard['argument'],
                              condition_query=query, result_index=result, predicate_path=branch,
                              token=token, script_owner=owner, object=obj_index, entry_selector=0,
                              dream_query=dream_query, dream_token=dream_token, dream_object=dream_object,
                              dream_writer=dream_flags[0], window_writer=windows[0], completion_writer=consumed[0],
                              status='SceneIdentityVerified'))
    used = sorted({index for row in cases for index in row['predicate_path']})
    return dict(schema='loveplus-friend-post-dream-evidence-v1', runtime_input=False,
                code_sha256=CODE_HASH, stat_sha256=hashlib.sha256(raw).hexdigest(),
                sources=sources, addresses=[0x40628C, 0x269EDC, 0x268D84, 0x726A30],
                cases=cases, predicates=[predicates[index] for index in used],
                scope='Dream writer / ADV consumer / TYPE / repeat-guard identity; not natural reachability or presentation')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--output', type=Path, default=ROOT / 'docs/learning/friend-post-dream-evidence-v1.json')
    parser.add_argument('--catalog', type=Path, help='Join only scene identities into an existing non-runtime catalog')
    args = parser.parse_args()
    result = build_document()
    args.output.write_text(json.dumps(result, indent=2) + '\n')
    if args.catalog is not None:
        from tools.LovePlusFriendModeBlackBoxCases import apply_post_dream_evidence
        catalog = json.loads(args.catalog.read_text())
        apply_post_dream_evidence(catalog, result)
        args.catalog.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + '\n')
    print(f'Original post-dream TYPE identities: {len(result["cases"])}')
