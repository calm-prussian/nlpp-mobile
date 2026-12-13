"""Original cloth-owner tables and resource-selected physics, with ARM numeric fixtures."""
import hashlib
import json
import struct
import xml.etree.ElementTree as ET
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH
from tools.LovePlusMotParser import BoneFile


class PhysicsOracle:
    def __init__(self):
        from unicorn import Uc, UC_ARCH_ARM, UC_MODE_ARM
        from unicorn.arm_const import UC_ARM_REG_C1_C0_2, UC_ARM_REG_FPEXC
        self.code = (ROOT / 'extracted/partition0/exefs/code.bin').read_bytes()
        if hashlib.sha256(self.code).hexdigest() != CODE_HASH:
            raise ValueError('Unverified code.bin')
        self.uc = Uc(UC_ARCH_ARM, UC_MODE_ARM)
        self.uc.mem_map(0x100000, 0xf00000)
        self.uc.mem_write(0x100000, self.code)
        self.uc.reg_write(UC_ARM_REG_C1_C0_2, 0xf00000)
        self.uc.reg_write(UC_ARM_REG_FPEXC, 0x40000000)

    def read(self, address, fmt):
        return struct.unpack_from('<' + fmt, self.code, address - 0x100000)

    def call(self, address, registers=(), floats=(), *, instruction_limit=100000):
        if type(instruction_limit) is not int or not 0 < instruction_limit <= 1000000:
            raise ValueError('Invalid bounded ARM instruction limit')
        from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2, UC_ARM_REG_R3, UC_ARM_REG_SP, UC_ARM_REG_LR, UC_ARM_REG_PC, UC_ARM_REG_S0
        for register, value in zip((UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2, UC_ARM_REG_R3), registers):
            self.uc.reg_write(register, value)
        for index, value in enumerate(floats):
            self.uc.reg_write(UC_ARM_REG_S0 + index, struct.unpack('<I', struct.pack('<f', value))[0])
        self.uc.reg_write(UC_ARM_REG_SP, 0xe00000)
        self.uc.reg_write(UC_ARM_REG_LR, 0xf00000)
        self.uc.emu_start(address, 0xf00000, count=instruction_limit)
        if self.uc.reg_read(UC_ARM_REG_PC) != 0xf00000:
            raise ValueError(f'Original physics did not return: {address:x}')

    def defaults(self, part):
        from unicorn import UC_HOOK_CODE
        from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_PC, UC_ARM_REG_LR
        self.uc.mem_write(0xb00000, bytes(0x20000))
        for address, value in ((0xb00000, 1), (0xb00048 + part * 4, 1)):
            self.uc.mem_write(address, struct.pack('<I', value))

        def service(uc, address, size, data):
            # Geometry is irrelevant to the native lock/recover/radius initialization.
            # Allocation and array construction retain the original owner writes.
            if address == 0x121ca0: uc.reg_write(UC_ARM_REG_R0, 0xb10000)
            elif address == 0x741174: uc.reg_write(UC_ARM_REG_R0, 0)
            uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))
        services = (0x121ca0, 0x1044c0, 0x741174, 0x6a0704, 0x6a0bc8,
                    0x120838, 0x69bd54, 0x7405bc, 0x69cb38, 0x70b798)
        handles = [self.uc.hook_add(UC_HOOK_CODE, service, begin=a, end=a) for a in services]
        try: self.call(0x169330, (0xb00000, part))
        finally:
            for handle in handles: self.uc.hook_del(handle)
        count = self.read(0x79e020 + part * 4, 'I')[0]
        rows = []
        for index in range(count):
            row = self.uc.mem_read(0xb10008 + index * 0x50, 0x50)
            rows.append(dict(id=struct.unpack_from('<I', row)[0],
                             recover=struct.unpack_from('<f', row, 0x44)[0],
                             radius=struct.unpack_from('<f', row, 0x48)[0], lock=bool(row[0x4c])))
        expected_ids = self.read(self.read(0x891420 + part * 4, 'I')[0], str(count) + 'I')
        if [row['id'] for row in rows] != list(expected_ids):
            raise ValueError('Original bone initializer/table mismatch')
        return rows

    def simulate(self, group, positions, targets, sphere_targets, capsule_targets, frames, seconds,
                 external_forces=None, gravity_direction=(0, -1, 0)):
        """Execute both native solver passes; no math/collision functions are replaced."""
        uc = self.uc
        uc.mem_write(0xb00000, bytes(0x80000))
        def put(address, fmt, *values): uc.mem_write(address, struct.pack('<' + fmt, *values))
        owner = 0xb00000
        ids = {bone['id']: index for index, bone in enumerate(group['bones'])}
        for offset, value in ((4, 1), (0xc, 0xb10000), (0x14, len(group['springs'])),
                              (0x18, 0xb11000), (0x20, len(positions)), (0x64, 0xb20000),
                              (0x44, len(sphere_targets)), (0x48, 0xb12000),
                              (0x4c, len(capsule_targets)), (0x50, 0xb13000),
                              (0x54, 0xb21000), (0x58, 0xb22000), (0x5c, 0xb23000)):
            put(owner + offset, 'I', value)
        put(owner + 0x30, '5f', group['attenuation'], group['gravity'], *gravity_direction)
        for i, bone in enumerate(group['bones']):
            ptr = 0xb30000 + i * 0x50
            put(0xb11000 + i * 4, 'I', ptr)
            put(ptr, 'II', bone['id'], i)
            put(ptr + 8, '3f', *positions[i])
            put(ptr + 0x14, '3f', *positions[i])
            put(ptr + 0x20, '3f', *[(t - p) / 5 for t, p in zip(targets[i], positions[i])])
            put(ptr + 0x44, 'ffB', bone['recover'], bone['radius'], bone['lock'])
            put(0xb20000 + i * 12, '3f', *positions[i])
        for i, spring in enumerate(group['springs']):
            ptr = 0xb40000 + i * 0x20
            a, b = ids[spring['a']], ids[spring['b']]
            length = sum((x - y) ** 2 for x, y in zip(positions[a], positions[b])) ** .5
            put(0xb10000 + i * 4, 'I', ptr)
            put(ptr + 4, 'IIffffB', 0xb30000 + a * 0x50, 0xb30000 + b * 0x50,
                length, spring['constant'], spring['damper'], spring['bind'], 1)
        for i, (sphere, target) in enumerate(zip(group['spheres'], sphere_targets)):
            ptr = 0xb50000 + i * 0x18
            put(0xb12000 + i * 4, 'I', ptr)
            put(ptr + 4, 'f', sphere['radius'])
            put(0xb21000 + i * 12, '3f', *target)
        for i, (capsule, target) in enumerate(zip(group['capsules'], capsule_targets)):
            ptr = 0xb51000 + i * 0x2c
            put(0xb13000 + i * 4, 'I', ptr)
            put(ptr + 8, 'f', capsule['radius'])
            put(0xb22000 + i * 12, '3f', *target[0])
            put(0xb23000 + i * 12, '3f', *target[1])
        results = []
        for frame in range(frames):
            force = (0, 0, 0) if external_forces is None else external_forces[frame]
            put(owner + 0x24, '3f', *force)
            for step in range(5):
                self.call(0x70ba40, (owner,), (seconds / 5,))
                self.call(0x70b528, (owner,))
            results.append([list(struct.unpack('<3f', uc.mem_read(0xb30008 + i * 0x50, 12)))
                            for i in range(len(positions))])
            # Targets are held after the first frame, matching a stopped animation.
            for i in range(len(positions)): put(0xb30020 + i * 0x50, '3f', 0, 0, 0)
        return results

    def external_force_routing(self, force, present):
        """Execute 0x16a758, including the part-7 early-return boundary."""
        self.uc.mem_write(0xb00000, bytes(0x20000))
        for part in range(8):
            address = 0xb01000 + part * 0x100
            self.uc.mem_write(0xb00048 + part * 4, struct.pack('<I', address if part in present else 0))
            self.uc.mem_write(address + 0x24, struct.pack('<3f', 7, 8, 9))
        self.uc.mem_write(0xb10000, struct.pack('<3f', *force))
        self.call(0x16a758, (0xb00000, 0xb10000))
        return [list(struct.unpack('<3f', self.uc.mem_read(0xb01024 + part * 0x100, 12))) for part in range(8)]


def read_parameters(path):
    def value(node):
        kind = node.attrib.get('{http://www.w3.org/2001/XMLSchema-instance}type', '')
        if kind == 'NestedArray':
            children = node.findall('./Values/Parameter')
            if children and all('Name' in child.attrib for child in children):
                return {child.attrib['Name']: value(child) for child in children}
            return [value(child) for child in children]
        raw = node.findtext('Value')
        if kind == 'Float': return float(raw)
        if kind == 'Integer': return int(raw)
        if kind == 'Boolean': return raw == 'true'
        if kind == 'StringArray': return [item.text for item in node.findall('./Values/Value')]
        return raw
    return {node.attrib['Name']: value(node) for node in ET.parse(path).getroot().findall('./Parameters/Parameter')
            if 'Name' in node.attrib}


def build_document():
    oracle = PhysicsOracle()
    defaults = []
    for part in range(8):
        count = oracle.read(0x79e040 + part * 4, 'I')[0]
        pairs = oracle.read(oracle.read(0x891440 + part * 4, 'I')[0], str(count * 2) + 'I')
        springs = [dict(a=pairs[i * 2], b=pairs[i * 2 + 1], constant=160, damper=40, bind=1)
                   for i in range(count)]  # 0x70c6cc constructor, verified by fixtures.
        spheres, capsules = [], []
        for base, table, size, output in ((0x8914a0, 0x891598, 0x18, spheres),
                                          (0x8914e8, 0x8915b8, 0x2c, capsules)):
            n = oracle.read((0x79e060 if size == 0x18 else 0x79e080) + part * 4, 'I')[0]
            indices = oracle.read(oracle.read(table + part * 4, 'I')[0], str(n) + 'B') if n else ()
            for index in indices:
                data = oracle.read(base + size * index, str(size // 4) + 'I')
                output.append(dict(index=index, a=data[0], b=data[1] if size == 0x2c else data[0],
                                   radius=struct.unpack('<f', struct.pack('<I', data[2 if size == 0x2c else 1]))[0]))
        defaults.append(dict(part=part, bones=oracle.defaults(part), springs=springs,
                             spheres=spheres, capsules=capsules,
                             attenuation=oracle.read(0x891460 + part * 4, 'f')[0],
                             gravity=oracle.read(0x891480 + part * 4, 'f')[0]))
    # 0x1696c8 runs after resource overrides for every character. Part 7 is
    # enabled from these original per-girl tables, without a cloth YAML file.
    character_groups = []
    for girl in range(3):
        group = json.loads(json.dumps(defaults[7]))
        group['source'] = f'code.bin:001696c8/girl-{girl}'
        for i, bone in enumerate(group['bones']):
            recover, radius, locked = oracle.read(0x79de58 + girl * 0x3c + i * 12, 'ffI')
            bone.update(recover=recover, radius=radius, lock=bool(locked))
        for i, spring in enumerate(group['springs']):
            constant, damper, bind = oracle.read(0x79df0c + girl * 0x54 + i * 12, 'fff')
            spring.update(constant=constant, damper=damper, bind=bind)
        group['gravity'] = oracle.read(0x79e008 + girl * 4, 'f')[0]
        group['attenuation'] = oracle.read(0x79e014 + girl * 4, 'f')[0]
        character_groups.append(group)
    models = {}
    image = ROOT / 'extracted/partition0/romfs/Image'
    for path in sorted(image.glob('*/index.yaml.xml')):
        index = read_parameters(path)
        if not index.get('cloth'): continue
        groups = []
        for name in index['cloth']:
            parameters = read_parameters(path.parent / (name + '.xml'))
            group = json.loads(json.dumps(defaults[parameters['part']]))
            for source, target in (('bone', 'bones'), ('spring', 'springs'),
                                   ('sphere', 'spheres'), ('capsule', 'capsules')):
                # 0x169b74 deliberately skips collider overrides for part 1.
                if parameters['part'] == 1 and source in ('sphere', 'capsule'): continue
                for row, override in zip(group[target], parameters.get(source, [])):
                    row.update(override)
            for scalar in ('gravity', 'attenuation'):
                if scalar in parameters: group[scalar] = parameters[scalar]
            group['source'] = path.parent.name + '/' + name
            group['overrides'] = parameters
            groups.append(group)
        for model in index.get('model', []):
            bone = path.parent / (model.removesuffix('.mdl') + '.bone')
            if not bone.exists() or not bone.stat().st_size: continue
            skeleton = BoneFile.read(bone)
            models[path.parent.name + '/' + bone.stem] = dict(
                bone_ids=[bone.bone_id for bone in skeleton.bones], groups=groups)
    from tools.LovePlusNativePhysicsReset import controller_references
    references = controller_references({bone['id'] for group in defaults for bone in group['bones']})
    return dict(schema='loveplus-native-physics-v1', code_sha256=CODE_HASH, substeps=5,
                maximum_frame_milliseconds=struct.unpack('<f', struct.pack('<I', 0x428551ec))[0],
                defaults=defaults, character_groups=character_groups, models=models,
                controller_references=references)


def runtime_document(document):
    """Project the original audit data onto the existing runtime owner contract.

    Keep defaults, update order, every partial override and character parameters.
    Per-model resolved groups/bone IDs are audit data, not runtime owner inputs:
    SourceGroup reads only part/source/overrides and applies them to owner copies.
    The full document remains available to the ARM fixture generator.
    """
    return dict(document, models={
        model: dict(groups=[{key: group[key] for key in ('part', 'source', 'overrides')}
                            for group in value['groups']])
        for model, value in document['models'].items()
    })


if __name__ == '__main__':
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--fixtures', action='store_true')
    args = parser.parse_args()
    document = build_document()
    if args.fixtures:
        oracle = PhysicsOracle()
        fixtures = []
        resource_groups = {}
        for model in document['models'].values():
            for group in model['groups']: resource_groups.setdefault(group['part'], group)
        for group in document['defaults'] + list(resource_groups.values()) + document['character_groups']:
            for seconds in (1 / 30, 1 / 60):
                positions = [[i % 3 * 4., 25. - i * 2., i % 2 * 3.] for i in range(len(group['bones']))]
                targets = [[p[0] + 2, p[1] + 1, p[2] - 1] for p in positions]
                spheres = [[0., 16., 0.] for _ in group['spheres']]
                capsules = [[[0., 25., 0.], [0., 5., 0.]] for _ in group['capsules']]
                fixtures.append(dict(group=group, positions=positions, targets=targets, spheres=spheres,
                                     capsules=capsules, seconds=seconds,
                                     expected=oracle.simulate(group, positions, targets, spheres, capsules, 12, seconds)))
        path = ROOT / 'build/native-physics/arm-fixtures.json'
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(fixtures, separators=(',', ':')))
        print(f'Original physics fixtures: {len(fixtures)} x 12 frames')
        # Quaternion/matrix branch includes anti-parallel directions and the
        # original up/right fallback axes. Initialize the axis accessors' cache.
        for flag, address, axis in ((0x8ab4bc, 0x9a52b8, (0, 1, 0)), (0x8ab4b8, 0x9a52ac, (1, 0, 0))):
            oracle.uc.mem_write(flag, struct.pack('<I', 1))
            oracle.uc.mem_write(address, struct.pack('<3f', *axis))
        rotations = []
        for a, b in (((0, 1, 0), (1, 0, 0)), ((1, 2, 3), (-3, 1, 2)),
                     ((0, 1, 0), (0, -1, 0)), ((1, 0, 0), (-1, 0, 0)), ((0, 1, 0), (0, 1, 0))):
            oracle.uc.mem_write(0xb01000, struct.pack('<3f', *a))
            oracle.uc.mem_write(0xb02000, struct.pack('<3f', *b))
            oracle.call(0x69ba58, (0xb00000, 0xb01000, 0xb02000))
            rotations.append(dict(a=a, b=b, matrix=struct.unpack('<16f', oracle.uc.mem_read(0xb00000, 64))))
        path.with_name('rotation-fixtures.json').write_text(json.dumps(rotations))
    else:
        path = ROOT / 'unity-assets/bootstrap/LovePlusDemo/NativePhysics.json'
        path.write_text(json.dumps(runtime_document(document), separators=(',', ':')))
        print(f'Original cloth resources: {len(document["models"])} models')
