"""Extract the original ASR dictionary and verified dream input profiles.

Generated dictionary strings are local game data, never committed source. This
catalog records static script facts, not a claim of original game execution.
Default output preserves the P2 five-sample report; --runtime stages all60.
"""
from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import struct

from tools.LovePlusDreamGalleryCatalog import ROOT
from tools.LovePlusEventGalleryCatalog import CODE_HASH
from tools.LovePlusFocusedScriptAudit import reachable_operations
from tools.LovePlusScriptDisassembler import Sbn2File, build_scenario_object_ir

DICTIONARY_ADDRESS = 0x891924
DEFAULT_OUTPUT = ROOT / 'build/dream-text-input/catalog.json'
SAMPLES = (
    ('wedding', '14002a0000000000', 't042', 0),
    ('tanningoil', '14002a0064000000', 't042', 1),
    ('taisho', '0100560064000000', 'a086', 1),
    ('cat', '0b00560320000000', 'k086', 8),
    ('bath', '01002a01f4000000', 'a042', 5),
)


def extract_dictionary(code: bytes) -> list[dict]:
    if hashlib.sha256(code).hexdigest() != CODE_HASH:
        raise ValueError('Unverified code.bin')
    table = DICTIONARY_ADDRESS - 0x100000
    count = struct.unpack_from('<I', code, table - 4)[0]
    if count != 77:
        raise ValueError(f'Unexpected native dictionary count: {count}')
    result = []
    for index in range(count):
        address = struct.unpack_from('<I', code, table + index * 4)[0]
        start = address - 0x100000
        if not 0 <= start < len(code):
            raise ValueError(f'Out-of-range dictionary pointer {address:08x}')
        end = code.index(b'\0', start, min(len(code), start + 1024))
        encoded = code[start:end]
        result.append(dict(index=index, nativeResult=index + 1, address=f'{address:08x}',
                           text=encoded.decode('shift_jis'), sha256=hashlib.sha256(encoded).hexdigest()))
    return result


def build_catalog(root: Path = ROOT) -> dict:
    dictionary = extract_dictionary((root / 'extracted/partition0/exefs/code.bin').read_bytes())
    samples = []
    for name, token, owner, index in SAMPLES:
        path = root / f'extracted/partition0/romfs/script/bin/script/{owner}.sbin2'
        ir = build_scenario_object_ir(Sbn2File.read(path).objects[index])
        blocks = {block['label']: block for block in ir['blocks']}
        operations = reachable_operations(ir, 0)
        calls = [op for op in operations if op['op'] == 'call_native']
        query_calls = [op for op in calls if op['function_id'] in (451, 454)]
        kind = 'speech' if any(op['function_id'] == 454 for op in query_calls) else (
            'microphone' if query_calls else 'none')
        profile = dict(name=name, token=token, scriptOwner=owner, objectIndex=index, entrySelector=0,
                       sourceScriptSha256=hashlib.sha256(path.read_bytes()).hexdigest(), kind=kind,
                       commandCounts=dict(sorted(Counter(op['function_id'] for op in calls).items())),
                       inputCalls=[dict(commandId=op['function_id'], offset=op['source_offsets'][0])
                                   for op in sorted(calls, key=lambda op: op['source_offsets'][0])
                                   if 443 <= op['function_id'] <= 472],
                       queryBranches=[dict(block=block['label'], condition=block['terminator'])
                                      for block in ir['blocks']
                                      if any(op.get('function_id') in (451, 454)
                                             for op in block['operations'])])
        if name == 'wedding':
            retry_condition = blocks['L_094c']['terminator']['condition']['value']
            profile.update(correctDictionaryIndex=2, wrongDictionaryIndex=0, correctNativeResult=3,
                           noAnswerNativeResult=99, noAnswerQueryCount=150,
                           maximumAttempts=retry_condition['right']['value'], retryCondition=retry_condition,
                           successRecord=20, failedRecord=19,
                           nonQueryAsrStartOffsets=[0x198, 0x6aa, 0x9f2], queryAsrStartOffset=0x8bc)
        elif name == 'bath':
            limits = [blocks[label]['terminator']['condition']['value'] for label in ('L_03d6', 'L_0418')]
            profile.update(correctMicrophoneLevel=20, quietMicrophoneLevel=0,
                           noAnswerQueryCount=limits[0]['right']['value'] * limits[1]['right']['value'],
                           timeoutCounterConditions=limits, successRecord=10, continuationRecord=11)
        samples.append(profile)
    return dict(schema='loveplus-dream-text-input-v1', sourceCodeSha256=CODE_HASH,
                dictionaryAddress=f'{DICTIONARY_ADDRESS:08x}', dictionary=dictionary,
                samples=samples, unknowns=['Profiles cover these five routes only; other dreams remain unverified.'])


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument('--runtime', action='store_true', help='Stage all60 runtime catalog and regenerate metadata source')
    args = parser.parse_args()
    if args.runtime:
        write_runtime_catalog()
        return
    document = build_catalog()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(f'Wrote {len(document["dictionary"])} dictionary entries and 5 profiles to {args.output}')



# Result candidates checked in the original query branches; these are native
# one-based dictionary IDs, never a synthetic 'success' result.
QUERY_RESULTS = {
    'dream:0:0': [[3]], 'dream:0:2': [[1, 2]], 'dream:0:14': [list(range(30, 50)) + [66]],
    'dream:0:19': [list(range(50, 64)) + [5]], 'dream:1:0': [[11]], 'dream:1:9': [[12]],
    'dream:1:16': [list(range(15, 26))], 'dream:2:2': [[5, 63], [6, 64], [7, 65]],
    'dream:2:3': [[8], [9], [10]], 'dream:2:4': [[4]], 'dream:2:10': [[4, 28]],
    'dream:2:14': [[29]], 'dream:2:18': [[26, 27]],
}
MICROPHONE_OVERRIDES = {'dream:0:10', 'dream:2:15'}


def build_runtime_catalog(root: Path = ROOT) -> dict:
    """All sixty command domains and query sites from shipped scripts.

    Resource slot limits come from independently executed native loader calls,
    not filenames guessed from expression maxima.
    """
    manifest = json.loads((root / 'unity-assets/content/LovePlusDemo/Runtime/DreamGallery/playback-catalog.json').read_text())
    bindings = json.loads((root / 'build/dream-p3/native-bindings.json').read_text())
    binding_by_token = {p['token']: p for p in bindings['profiles']}
    profiles = []
    for entry in manifest['entries']:
        path = root / f'extracted/partition0/romfs/script/bin/script/{entry["scriptOwner"]}.sbin2'
        ir = build_scenario_object_ir(Sbn2File.read(path).objects[entry['objectIndex']])
        calls = [op for op in reachable_operations(ir, 0) if op['op'] == 'call_native' and 439 <= op['function_id'] <= 473]
        def value(expression):
            if expression['kind'] == 'constant': return expression['value']
            if expression['kind'] == 'unary' and expression.get('operator') == 'negate': return -value(expression['operand'])
            return None
        actions = sorted({value(op['arguments'][-1]['value']) for op in calls if op['function_id'] == 446})
        slots = {}
        for kind in ('eye', 'mouth'):
            rows = [b for b in binding_by_token[entry['token']]['bindings'] if b['kind'] == kind]
            slots[kind] = {str(b['slot']): len(b['acts']) for b in rows}
        queries = []
        for ordinal, query in enumerate(sorted((op for op in calls if op['function_id'] in (451, 454)), key=lambda op: op['source_offsets'][0])):
            microphone = query['function_id'] == 451 or entry['id'] in MICROPHONE_OVERRIDES
            results = [] if microphone else QUERY_RESULTS[entry['id']][ordinal]
            queries.append(dict(offset=query['source_offsets'][0], commandId=query['function_id'],
                kind='microphone' if microphone else 'speech', nativeResults=results,
                microphoneLevel=21 if entry['id'] == 'dream:2:17' else 20,
                wrongResult=next(n for n in range(1, 78) if n not in results)))
        profiles.append(dict(id=entry['id'], token=entry['token'], commands=sorted({op['function_id'] for op in calls}),
            actions=actions, slots=slots, groupedEyes=entry['index'] >= 10, queries=queries,
            otherSelectors=list(range(4)) if entry['id'] == 'dream:2:18' else sorted({value(op['arguments'][0]['value']) for op in calls if op['function_id'] == 450}),
            calls=[dict(commandId=op['function_id'], offset=op['source_offsets'][0],
                        arguments=[value(a['value']) for a in op['arguments']]) for op in calls]))
    return dict(schema='loveplus-dream-runtime-v1', sourceCodeSha256=CODE_HASH,
                dictionary=extract_dictionary((root / 'extracted/partition0/exefs/code.bin').read_bytes()), profiles=profiles)


def write_runtime_catalog(root: Path = ROOT) -> None:
    document = build_runtime_catalog(root)
    target = root / 'unity-assets/content/LovePlusDemo/Runtime/DreamGallery/runtime-catalog.json'
    target.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n')
    # Only executable metadata is generated into source; original dictionary
    # phrases remain in ignored, locally staged Resources.
    lines = ['// Generated by tools.LovePlusDreamTextInputCatalog.write_runtime_catalog.',
             'using System;', 'using System.Collections.Generic;', 'namespace LovePlus.Scenario', '{',
             '    internal sealed class LovePlusDreamProfile', '    {',
             '        public ulong Token; public ulong Commands; public uint Actions; public int[] Eyes, Mouths, OtherSelectors; public bool GroupedEyes;',
             '        public bool HasCommand(uint id) => id >= 439 && id <= 473 && (Commands & (1UL << (int)(id - 439))) != 0;',
             '        public bool HasOther(int selector) => Array.IndexOf(OtherSelectors, selector) >= 0;',
             '        public bool HasAction(int action) => action >= 0 && action < 32 && (Actions & (1u << action)) != 0;',
             '        public static readonly Dictionary<ulong, LovePlusDreamProfile> All = new Dictionary<ulong, LovePlusDreamProfile>', '        {']
    for p in document['profiles']:
        commands = sum(1 << (id - 439) for id in p['commands'])
        actions = sum(1 << n for n in p['actions'])
        def array(kind):
            slots=p['slots'][kind]
            return ','.join(str(slots.get(str(i), 0)) for i in range(max(map(int, slots), default=-1)+1))
        lines.append('            { 0x%sUL, new LovePlusDreamProfile { Token=0x%sUL, Commands=0x%xUL, Actions=0x%xu, Eyes=new int[]{%s}, Mouths=new int[]{%s}, GroupedEyes=%s, OtherSelectors=new int[]{%s} } },' % (p['token'],p['token'],commands,actions,array('eye'),array('mouth'),str(p['groupedEyes']).lower(), ','.join(map(str,p['otherSelectors']))))
    lines += ['        };', '    }', '}']
    (root / 'Assets/LovePlusRuntime/Runtime/LovePlusDreamProfile.cs').write_text('\n'.join(lines)+'\n')


if __name__ == '__main__':
    main()
