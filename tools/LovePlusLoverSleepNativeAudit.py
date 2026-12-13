"""Execute unchanged Lover refine traversal and picker ARM against controlled inputs.

Only resource IO, predicate-owner callback, allocation/free, profiling clock and bounded RNG are
substituted. This does not claim an original naturally played Lover save.
"""
from __future__ import annotations
import argparse
import json
import struct
from pathlib import Path
from tools.LovePlusLoverSleepContract import ROOT, REFINE_QUERY, read_refine, build
from tools.LovePlusNativePhysics import PhysicsOracle


def audit(identity_flags=None) -> dict:
    if identity_flags not in (None, 'none', 'even', 'all'):
        raise ValueError('Unsupported identity-bit input')
    from unicorn import UC_HOOK_CODE
    from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2, UC_ARM_REG_R3, UC_ARM_REG_PC, UC_ARM_REG_LR, UC_ARM_REG_SP
    oracle = PhysicsOracle()
    uc = oracle.uc
    owner, backend, snapshot, rows, recent, allocation, resource = (0xb00000, 0xb01000, 0xb02000, 0xb03000, 0xb04000, 0xb05000, 0xb10000)
    rng_draws, draw, resource_requests, flag_reads = [], 0, [], []
    allowed = set()
    current_resource = 0x15020000
    def put(address, fmt, *values): uc.mem_write(address, struct.pack('<' + fmt, *values))
    def service(machine, address, _size, _data):
        nonlocal current_resource
        if address == 0x742f20:
            machine.reg_write(UC_ARM_REG_R0, snapshot)
        elif address in (0x121ca0, 0x1152e0):
            machine.reg_write(UC_ARM_REG_R0, allocation)
        elif address == 0x6ebcb4:
            bound = machine.reg_read(UC_ARM_REG_R1)
            if not 0 <= draw < bound: raise ValueError('Invalid controlled RNG draw')
            rng_draws.append(bound)
            machine.reg_write(UC_ARM_REG_R0, draw)
        elif address == 0x12a054:
            current_resource = machine.reg_read(UC_ARM_REG_R1)
            resource_requests.append(current_resource)
        elif address == 0x12a218:
            machine.reg_write(UC_ARM_REG_R0, resource if current_resource == 0x15020000 else 0xb30000)
        elif address == 0x69dd18:
            machine.mem_write(machine.reg_read(UC_ARM_REG_R0),bytes(8))
        elif address == 0x726138:
            identity = machine.reg_read(UC_ARM_REG_R1)
            value = 0 if identity_flags == 'none' else int(identity & 1) if identity_flags == 'even' else 1
            flag_reads.append([identity, value])
            machine.reg_write(UC_ARM_REG_R0, value)
        elif address == 0xf01000:
            operand = struct.unpack('<I', machine.mem_read(machine.reg_read(UC_ARM_REG_SP), 4))[0]
            key = (machine.reg_read(UC_ARM_REG_R1), operand, machine.reg_read(UC_ARM_REG_R2), machine.reg_read(UC_ARM_REG_R3))
            machine.reg_write(UC_ARM_REG_R0, int(key in allowed))
        machine.reg_write(UC_ARM_REG_PC, machine.reg_read(UC_ARM_REG_LR))
    services = (0x742f20, 0x121ca0, 0x2fcd88, 0x6ebcb4, 0x12a054, 0x12a218, 0x12a080, 0xf01000, 0xf01004, 0x1152e0, 0x129ed4, 0x69dd18, 0x726138)
    handles = [uc.hook_add(UC_HOOK_CODE, service, begin=a, end=a) for a in services]
    picker_cases = [
        ('single_recent_flagged', [(11, 4, 1)], [11], 0, 11, 4, []),
        ('remove_recent', [(11, 3, 0), (22, 4, 0)], [11], 0, 22, 4, []),
        ('remove_flagged', [(11, 3, 1), (22, 21, 0)], [], 0, 22, 21, []),
        ('all_recent_fallback', [(11, 3, 0), (22, 4, 0)], [11,22], 1, 22, 4, [2]),
        ('all_flagged_fallback', [(11, 3, 1), (22, 21, 1)], [], 0, 11, 3, [2]),
        ('filtered_random', [(11, 3, 0), (22, 4, 0), (33, 21, 1)], [], 1, 22, 4, [2]),
        ('recent_zero_terminates', [(11, 3, 0), (22, 4, 0)], [0,22], 1, 22, 4, [2]),
        ('recent_limit_sixteen', [(11, 3, 0), (22, 4, 0)], list(range(100,116)) + [22], 1, 22, 4, [2]),
    ]
    picker = []
    try:
        for name, candidates, history, draw, expected, subtype, bounds in picker_cases:
            uc.mem_write(owner, bytes(0x10000)); rng_draws.clear()
            put(owner + 8, 'I', backend); put(owner + 0x10, 'I', len(candidates))
            put(backend + 0xb4, 'I', recent); put(snapshot, 'iI', 90, rows)
            for i, (token, kind, flag) in enumerate(candidates): put(rows + i * 16, 'QIB3x', token, kind, flag)
            for i, token in enumerate(history): put(recent + i * 8, 'Q', token)
            oracle.call(0x40cb94, (owner, 1))
            token = uc.reg_read(UC_ARM_REG_R0) | uc.reg_read(UC_ARM_REG_R1) << 32
            actual_kind = uc.mem_read(owner + 0x20, 1)[0]
            assert (token, actual_kind, rng_draws) == (expected, subtype, bounds), (name, token, actual_kind, rng_draws)
            picker.append(dict(name=name, token=token, subtype=actual_kind, rngBounds=list(rng_draws)))
        refine = []
        for girl in (1,2,3):
            for enabled, special in ((False,False),(True,False),(True,True)):
                uc.mem_write(owner, bytes(0x10000)); uc.mem_write(resource, read_refine())
                put(owner, 'I', backend); put(backend, 'I', backend+0x100)
                put(backend+0x108,'I',0xf01000)
                query=owner+0x100; uc.mem_write(query,(REFINE_QUERY+'\0').encode('ascii'))
                output=owner+0x500; put(owner+0x200,'I',output)
                allowed={(6,0,girl,0),(6,1,0,0)}
                if enabled: allowed.add((35,0,5,0))
                if special: allowed.update(((31,0,0x0400000b,0),(67+girl,2,2,0)))
                oracle.call(0x6f2d70,(owner,query,owner+0x200,64))
                count=uc.reg_read(UC_ARM_REG_R0)
                typed=[struct.unpack('<II',uc.mem_read(output+i*8,8)) for i in range(count)]
                assert count == (0 if not enabled else 7 if special else 6), (girl,enabled,special,typed)
                if enabled:
                    assert [t for t,h in typed] == ([3,3,4,21,21,21,21] if special else [3,3,21,21,21,21])
                refine.append(dict(girl=girl, enabled=enabled, special=special, typedQueries=[dict(subtype=t,hash=f'{h:08x}') for t,h in typed]))
        assert resource_requests and all(r==0x15020000 for r in resource_requests)
        # Controlled predicate-owner fixtures still execute original STAT parser,
        # graph, token validation, descriptor cap and cross-query priority reset.
        contract = build(); queries = {q['hash']: q for q in contract['queries']}
        def key(p): return (p['selector'], p['operand'] & 0xffffffff, p['argument'], p['auxiliary'])
        dream = queries['8c08f669']; ordinary = queries['e7571d6b']
        target = dream['paths'][0]
        predicate_map = {p['index']: p for p in dream['predicates']}
        base_allowed = {key(predicate_map[i]) for i in target['predicatePath']}
        ordinary_map = {p['index']: p for p in ordinary['predicates']}
        extra = {key(ordinary_map[i]) for i in ordinary['paths'][0]['predicatePath']}
        priority = []
        for scenario in ("dream_only", "dream_and_ordinary", "ordinary_only", "higher_dream"):
            suppress = scenario == "ordinary_only"
            uc.mem_write(owner, bytes(0x10000))
            uc.mem_write(0xb30000, (ROOT/'unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes').read_bytes())
            allowed = extra if suppress else base_allowed | extra if scenario == "dream_and_ordinary" else base_allowed
            if scenario == "higher_dream":
                higher = next(p for p in dream['paths'] if p['priority']==110)
                allowed = base_allowed | {key(predicate_map[i]) for i in higher['predicatePath']}
            allowed.update(((35,0,5,0),(6,0,1,0),(6,1,0,0),(31,0,0x0400000b,0),(68,2,2,0)))
            put(owner,'I',backend); put(backend,'I',backend+0x100)
            put(backend+0x108,'III',0xf01000,0xf01004,0xf01004)
            uc.mem_write(resource,read_refine())
            query=owner+0x100; uc.mem_write(query,(REFINE_QUERY+'\0').encode('ascii'))
            output=owner+0x500; put(owner+0x200,'I',output)
            oracle.call(0x6f2d70,(owner,query,owner+0x200,64))
            typed=[struct.unpack('<II',uc.mem_read(output+i*8,8)) for i in range(uc.reg_read(UC_ARM_REG_R0))]
            descriptors=0xb06000; types=0xb08000
            for i,(t,h) in enumerate(typed):
                put(descriptors+i*0x104+0x100,'I',h); put(types+i*4,'I',t)
            put(owner+8,'I',rows)
            put(0xb20000,'II',0x81d8e0,0xb21000)
            put(0xe00000,'5I',backend,0xb20000 if identity_flags is not None else 0,types,1,0)
            flag_reads.clear()
            try: oracle.call(0x6f0908,(owner,descriptors,len(typed),0xffffff9c),instruction_limit=1000000)
            except Exception as error: raise RuntimeError(f"collector PC={uc.reg_read(UC_ARM_REG_PC):08x}") from error
            count=uc.reg_read(UC_ARM_REG_R0)
            picked=[struct.unpack('<QIB3x',uc.mem_read(rows+i*16,16)) for i in range(count)]
            selected_priority=struct.unpack('<i',uc.mem_read(owner+4,4))[0]
            assert count>0, (suppress, picked)
            if suppress: assert selected_priority==90 and all(t==4 for token,t,flag in picked), picked
            else: assert selected_priority == (110 if scenario == "higher_dream" else 100) and all(t==3 for token,t,flag in picked), picked
            priority.append(dict(name=scenario,allowedPredicates=sorted(allowed),priority=selected_priority,results=[dict(token=f'{token:016x}',subtype=t,flag=flag) for token,t,flag in picked]))
            if identity_flags is not None:
                put(0xb24008,'I',backend); put(0xb24010,'I',count); put(snapshot,'iI',selected_priority,rows)
                rng_draws.clear(); draw = 0
                oracle.call(0x40cb94,(0xb24000,1))
                chosen = uc.reg_read(UC_ARM_REG_R0) | uc.reg_read(UC_ARM_REG_R1) << 32
                priority[-1].update(identityFlags=identity_flags, flag_reads=list(flag_reads), selected=f'{chosen:016x}',
                    selectedSubtype=uc.mem_read(0xb24020,1)[0], pickerBounds=list(rng_draws))
    finally:
        for handle in handles: uc.hook_del(handle)
    return dict(scope=__doc__, pickerAddress='0040cb94', refineAddress='006f2d70', picker=picker, refine=refine, priority=priority)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output',type=Path,default=ROOT/'build/lover-sleep-native-report.json')
    args=parser.parse_args(); result=audit()
    args.output.parent.mkdir(parents=True,exist_ok=True)
    args.output.write_text(json.dumps(result,indent=2)+'\n')
    print(f"Original ARM: {len(result['picker'])} picker and {len(result['refine'])} refine and {len(result['priority'])} priority fixtures passed")

if __name__=='__main__': main()
