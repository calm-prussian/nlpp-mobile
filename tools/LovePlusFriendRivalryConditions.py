"""Execute actual 40628c/72b2c0 rivalry and type-phase predicates.

No callback or comparison is substituted. Explicit component scores/types are
inputs, not natural save states. Mapping tables are recovered by execution of
the original switch/getters; guide/CSV data is never consumed.
"""
import argparse
import itertools
import json
import struct
from pathlib import Path

from tools.LovePlusNativeMaterialState import CODE_HASH
from tools.LovePlusNativePhysics import PhysicsOracle
from tools.LovePlusFriendConditionContract import chunks, name_hash


class RivalryConditionOracle:
    CONTEXT = 0xB00000
    RELATIONS = 0xB10000
    HANDLED = 0xB20000

    def __init__(self):
        from unicorn import UC_HOOK_CODE
        from unicorn.arm_const import UC_ARM_REG_R1
        self.o = PhysicsOracle()
        self.getter_indices = []
        self.put(self.CONTEXT + 0x2C, 'I', self.RELATIONS)
        self.put(self.CONTEXT + 0xB8, 'B', 1)  # Actual Friend callback mode.
        self.put(self.RELATIONS + 0x6B4, 'B', 1)
        self.flag_owner, self.flag_groups = 0xB30000, 0xB31000
        self.put(self.CONTEXT + 0x30, 'I', self.flag_owner)
        self.put(self.flag_owner + 0xC, 'I', self.flag_groups)
        for index in range(8):
            self.put(self.flag_groups + index * 4, 'I', 0xB40000 + index * 0x10000)

        def observe_getter(uc, address, size, data):
            self.getter_indices.append(uc.reg_read(UC_ARM_REG_R1))

        self.o.uc.hook_add(UC_HOOK_CODE, observe_getter, begin=0x268FA8, end=0x268FA8)

    def put(self, address, fmt, *values):
        self.o.uc.mem_write(address, struct.pack('<' + fmt, *values))

    def evaluate(self, selector, argument, auxiliary, operand, scores=(0, 0, 0), states=(0, 0, 0)):
        from unicorn.arm_const import UC_ARM_REG_R0
        for girl in range(3):
            record = self.RELATIONS + 0xC + girl * 0xA4
            self.put(record + 0x5C, 'h', scores[girl])
            self.put(record + 0xA0, 'I', states[girl])
            self.put(record + 0x38, 'I', girl)
        self.getter_indices.clear()
        self.put(self.HANDLED, 'B', 0)
        self.put(0xE00000, 'II', operand & 0xFFFFFFFF, self.HANDLED)
        self.o.call(0x40628C, (self.CONTEXT, selector, argument, auxiliary))
        if bytes(self.o.uc.mem_read(self.HANDLED, 1)) != b'\x01':
            raise ValueError('Original callback did not handle predicate')
        return bool(self.o.uc.reg_read(UC_ARM_REG_R0))

    def stage_flags(self, girl, met, refused):
        # Original bank layout and real bit setter/getters are retained. The
        # input is explicitly flags, not substituted availability functions.
        self.o.uc.mem_write(0xB40000, bytes(0x80000))
        rows = self.o.read(0x892734 + girl * 4, 'I')[0]
        first_ids = self.o.read(rows + 4, 'I')[0]
        introduction = self.o.read(first_ids, 'I')[0]
        refusal = self.o.read(0x7AC00C + girl * 4, 'I')[0]
        flags = ([introduction] if met else []) + ([refusal] if refused else [])
        for flag in flags:
            self.o.call(0x25C33C, (self.flag_owner, flag, 1))
        return flags


def tables(oracle):
    pairs = []
    for index in range(6):
        oracle.evaluate(110, index, 0, 0)
        if len(oracle.getter_indices) != 2:
            raise ValueError('Original pair switch did not visit two records')
        pairs.append(list(oracle.getter_indices))
    phases = []
    for state in range(8):
        matches = [value for value in range(4)
                   if oracle.evaluate(112, value, 0, 0, states=(state, 0, 0))]
        if len(matches) != 1:
            raise ValueError('Original phase switch has no unique result')
        phases.append(matches[0])
    missing = [value for value in range(4) if oracle.evaluate(112, value, 3, 0)]
    invalid = [value for value in range(4)
               if oracle.evaluate(112, value, 0, 0, states=(0xFFFFFFFF, 0, 0))]
    if len(missing) != 1 or len(invalid) != 1:
        raise ValueError('Original phase fallback has no unique result')
    return dict(pairs=pairs, phases=phases, missing_phase=missing[0], invalid_phase=invalid[0])


def build_document():
    oracle = RivalryConditionOracle()
    mapping = tables(oracle)
    cases = []

    def emit(selector, argument, auxiliary, operand, scores, states):
        cases.append(dict(selector=selector, argument=argument, auxiliary=auxiliary,
                          operand=operand, scores=list(scores), states=list(states),
                          expected=oracle.evaluate(selector, argument, auxiliary, operand, scores, states)))

    for selector, pair, scores, auxiliary, operand in itertools.product(
            (110, 111), (*range(7), 0xFFFFFFFF),
            ((0, 0, 0), (140, 120, 100), (100, 120, 140), (255, 0, 255), (201, 200, 200)),
            (0, 20, 0xFFFFFFFF, 0x10000, 0x80000000), range(8)):
        emit(selector, pair, auxiliary, operand, scores, (0, 0, 0))
    for girl, state, argument, operand in itertools.product(
            (*range(4), 0xFFFFFFFF), (*range(8), 8, 0xFFFFFFFF),
            (*range(5), 0x10003, 0xFFFFFFFF), range(8)):
        emit(112, argument, girl, operand, (0, 0, 0), (state, state, state))
    for girl, met, refused, score, argument, operand in itertools.product(
            range(3), (False, True), (False, True), (0, 40, 80, 120, 200, 255),
            (0, 1, 5, 18, 0x10001), range(6)):
        flags = oracle.stage_flags(girl, met, refused)
        emit(104 + girl, argument, 0, operand, (score, score, score), (0, 0, 0))
        cases[-1]['flags'] = flags
    return dict(code_sha256=CODE_HASH, mapping=mapping, cases=cases,
                paired_query_cases=paired_query_cases(oracle),
                scope='Friend mode predicates 104..106/110..112; controlled component inputs, not natural triggers')


def paired_query_cases(oracle):
    # Isolate the real coupled 110/111 guards in the original 920 graph.
    # Other predicates are explicitly controlled true, NOT naturally eligible.
    root = Path(__file__).resolve().parents[1]
    sections = chunks((root / 'unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes').read_bytes())
    nodes = list(struct.iter_unpack('<5H', sections['NODE']))
    predicates = list(struct.iter_unpack('<hhII', sections['COND']))
    results = list(struct.iter_unpack('<QIhBB', sections['SINF']))
    indices = list(struct.unpack('<25352H', sections['U16B']))
    roots = dict(struct.iter_unpack('<II', sections['NPOS']))
    rows = []
    for code, scores in itertools.product(('tkn', 'kby', 'ang'),
            ((120, 120, 120), (140, 120, 100), (100, 120, 140),
             (120, 120, 100), (120, 100, 120), (100, 120, 120))):
        name = 'condition_920' + code + '_friend_interrupt_encounter'
        base = roots[name_hash(name)] // 10
        emitted = set()

        def visit(relative):
            index, count, offset, child, _ = nodes[base + relative]
            selector, operand, argument, auxiliary = predicates[index]
            if selector in (110, 111) and not oracle.evaluate(selector, argument, auxiliary, operand, scores):
                return
            emitted.update(f'0x{results[i][0]:016x}' for i in indices[offset:offset + count])
            while child:
                visit(child)
                child = nodes[base + child][4]

        visit(0)
        rows.append(dict(query=name, scores=list(scores), expected_tokens=sorted(emitted),
                         controlled_true='all predicates except original 110/111'))
    return rows


def csharp(mapping):
    pairs = ',\n'.join('            { ' + ', '.join(map(str, pair)) + ' }' for pair in mapping['pairs'])
    phases = ', '.join(map(str, mapping['phases']))
    return f'''// Generated by tools/LovePlusFriendRivalryConditions.py from original ARM execution.
// 40628c -> 72b2c0 / 268fa8; phase switch 409594..409604. No guide input.
namespace LovePlus.Scenario
{{
    internal static class LovePlusFriendRivalryConditionTable
    {{
        internal static readonly int[,] Pairs =
        {{
{pairs}
        }};
        internal static readonly uint[] CharacterTypePhases = {{ {phases} }};
        internal const uint MissingRecordPhase = {mapping['missing_phase']}u;
        internal const uint InvalidStatePhase = {mapping['invalid_phase']}u;
    }}
}}
'''


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--output', type=Path, default=Path('build/friend-rivalry-condition-cases.json'))
    parser.add_argument('--csharp-output', type=Path, default=Path(
        'Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusFriendRivalryConditionTable.Generated.cs'))
    args = parser.parse_args()
    document = build_document()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(document, indent=2) + '\n')
    args.csharp_output.write_text(csharp(document['mapping']))
    print(f'Original rivalry/phase predicates: {len(document["cases"])} cases')


if __name__ == '__main__':
    main()
