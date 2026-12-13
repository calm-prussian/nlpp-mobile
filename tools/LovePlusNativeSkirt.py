"""Derive skirt resource selection and clock policy from unchanged code.bin.

No filename or motion-selector pattern is used for selection. PACK descriptors
enumerate the inputs; 0x202334 / 0x220130 choose the auxiliary resources.
0x21fbe0 supplies the per-resource hold/frame-offset behavior.
"""
import json
import struct

from tools.LovePlusNativeMotionRegions import RegionOracle
from tools.LovePlusNativePhysics import PhysicsOracle
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH


class MotPoseOracle(PhysicsOracle):
    """Run 0x7409d4 + 0x69b3ec without replacing any sampling/math calls.

    SMOT's relocated MOT pointers and an explicit BONE reference pose are
    inputs. Output is the native translation/scale/Euler/quaternion structure.
    """

    def bind(self, payload):
        data = bytearray(payload)
        if data[:4] != b'MOT ':
            raise ValueError('Expected original MOT bytes')
        count, = struct.unpack_from('<I', data, 8)
        base = 0xb10000
        for offset in (12, 20, 24, *range(28, 28 + count * 4, 4)):
            value, = struct.unpack_from('<I', data, offset)
            if value:
                struct.pack_into('<I', data, offset, base + value)
        self.uc.mem_write(base, bytes(data))
        self.uc.mem_write(0xb00008, struct.pack('<I', base))

    def sample(self, index, frame, bone):
        self.uc.mem_write(0xb01000, struct.pack('<9f',
            *bone.translation, *bone.rotation_euler, *bone.scale))
        self.call(0x7409d4, (0xb02000, 0xb00000, index, 0xb01000), (frame,))
        return struct.unpack('<13f', self.uc.mem_read(0xb02000, 52))


def resource_catalog():
    from tools.LovePlusCodeBinFashionMap import parse_package_log, resource_fields
    from tools.LovePlusNativeResourceIndex import NativeResourceIndex
    image = (ROOT / 'extracted/partition0/romfs/img.bin').read_bytes()
    packages = parse_package_log(ROOT / 'resource/metadata/extraction/nlpunpacker.log')
    rows = {}
    for logical, offset in NativeResourceIndex(image).offsets.items():
        if image[offset:offset + 4] != b'PACK':
            continue
        count, = struct.unpack_from('<H', image, offset + 6)
        for index in range(count):
            if image[offset + 32 + index * 32:offset + 36 + index * 32] != b'MOT ':
                continue
            resource = logical << 16 | (index + 1)
            entry = resource_fields(resource, packages, image)
            path = f"Package_{entry['physical_package']:05d}/{entry['child_name']}"
            source = ROOT / 'extracted/partition0/romfs/Image' / path
            if not source.exists() or source.stat().st_size == 0:
                continue
            duration, = struct.unpack_from('<I', source.read_bytes(), 16)
            rows[resource] = dict(resource=resource, animation='mot:' + path, duration=duration)
    return rows


def clock_policy(resource):
    oracle = RegionOracle()
    oracle.set_body(0x12340001, 0x12340002, frames=(0, 0))
    oracle.durations[resource] = 20000
    # 0x21fbe0 guards the *whole descriptor* when first == fallback.
    # Probe the second clock with a non-fallback first so fallback's own
    # clock policy is not confused with that descriptor-level early return.
    descriptor = oracle.descriptor(0xe010007, resource)
    oracle.put(0xb000ac, 'I', descriptor)
    body = oracle.get(0xb00008, 'I')[0]

    def sample(frame):
        oracle.put(body + 0x48, 'f', frame)
        oracle.put(descriptor + 0x48, 'f', 17.25)
        result = oracle.sync_auxiliary()
        return result['descriptor']['second']['frame']

    maximum = sample(10000.75)
    if maximum == 17.25:
        assert all(sample(frame) == 17.25 for frame in (0, 1, 40, 210, 360))
        return dict(hold=True, offset=0)
    offset = 10000 - maximum
    assert offset >= 0 and int(offset) == offset
    for frame in (0, max(0, offset - 1), offset, offset + .75, offset + 1, 1000.5):
        expected = 17.25 if frame < offset else int(frame) - offset
        assert sample(frame) == expected, (resource, frame, sample(frame), expected)
    return dict(hold=False, offset=int(offset))


def build_document():
    from unicorn.arm_const import UC_ARM_REG_R0
    oracle = PhysicsOracle()
    resources = resource_catalog()
    fallback, = oracle.read(0x223058, 'I')
    mappings = []
    auxiliaries = {fallback}
    for resource, row in sorted(resources.items()):
        oracle.call(0x202334, (resource, 1))
        auxiliary = oracle.uc.reg_read(UC_ARM_REG_R0)
        if auxiliary == 0:
            oracle.call(0x220130, (resource,))
            index = oracle.uc.reg_read(UC_ARM_REG_R0)
            auxiliary = fallback if index == 0xffffffff else oracle.read(0x79e3c4 + index * 4, 'I')[0]
        if auxiliary not in resources:
            raise ValueError(f'Native skirt resource missing: {resource:x} -> {auxiliary:x}')
        mappings.append(dict(**row, auxiliary=auxiliary))
        auxiliaries.add(auxiliary)
    return dict(schema='loveplus-native-skirt-v1', code_sha256=CODE_HASH, fallback=fallback,
                resources=mappings, auxiliaries=[dict(**resources[key], **clock_policy(key))
                for key in sorted(auxiliaries)])


def fixtures():
    document = build_document()
    rows = []
    for lower in range(14):
        for blend in (0, 100):
            oracle = RegionOracle()
            oracle.set_body(0xa710001, 0xa720001, (5.75, 3.75), .4)
            steps = []
            for index in range(12):
                if index == 0: oracle.select(1, lower, blend)
                if index == 6: oracle.select(1, 0, blend)
                oracle.tick(25)
                steps.append(oracle.sync_auxiliary())
            rows.append(dict(lower=lower, blend=blend, steps=steps))
    return dict(sequences=rows, resources=document['auxiliaries'])


def release_fixtures():
    rows = []
    for region in (0, 1):
        for body in (0xa710001, 0xa710002):
            for selector in (0, 2):
                for group in (0xa710000, 0xe020000, 0xffff0000, 0):
                    oracle = RegionOracle()
                    oracle.set_base(body, 3.75)
                    oracle.select(region, 1, 0)
                    oracle.tick(25)
                    oracle.select(region, selector, 100)
                    oracle.tick(25)
                    expected = oracle.release(group)[region]
                    rows.append(dict(region=region, body=body, selector=selector, group=group, expected=expected))
    return rows


if __name__ == '__main__':
    target = ROOT / 'unity-assets/bootstrap/LovePlusDemo/NativeSkirt.json'
    target.write_text(json.dumps(build_document(), separators=(',', ':')) + '\n')
    target = ROOT / 'build/native-motion/skirt-fixtures.json'
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(json.dumps(fixtures(), separators=(',', ':')) + '\n')
    target = ROOT / 'build/native-motion/release-fixtures.json'
    target.write_text(json.dumps(release_fixtures(), separators=(',', ':')) + '\n')
