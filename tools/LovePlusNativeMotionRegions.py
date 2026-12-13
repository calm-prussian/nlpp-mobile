"""Original region-controller transitions, with resource allocation isolated.

0x221480/0x221258/0x223098 and the animation clocks execute unchanged.
Resource construction is represented by the exact descriptor layout, while
model-independent pose-buffer allocation and reference counting are omitted.
The lower-body auxiliary selection (0x222eb0) also executes unchanged.
Its clock synchronization is exposed separately through sync_auxiliary().
"""
import json
import struct
from tools.LovePlusNativePhysics import PhysicsOracle
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH


class RegionOracle(PhysicsOracle):
    def __init__(self):
        super().__init__()
        from unicorn import UC_HOOK_CODE
        from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2, UC_ARM_REG_S0, UC_ARM_REG_PC, UC_ARM_REG_LR
        self.uc.mem_write(0xb00000, bytes(0x100000))
        self.next_descriptor = 0xb10000
        self.durations = {}
        self.resources_by_object = {}
        self.put(0xbc0008, 'I', 0x74123c)
        self.empty = self.descriptor(0)
        for offset in (0x20, 0x28, 0x30, 0x58, 0x60, 0x68, 0x80, 0xa0, 0xac):
            self.put(0xb00000 + offset, 'I', self.empty)

        def service(uc, address, size, unused):
            a, b, c = [uc.reg_read(r) for r in (UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2)]
            if address == 0x6a16e0:
                speed = struct.unpack('<f', struct.pack('<I', uc.reg_read(UC_ARM_REG_S0)))[0]
                self.put(a, '2I', self.descriptor(b, c, speed), 0)
            elif address == 0x6a1618:
                self.put(a, '2I', self.empty, 0)
            elif address == 0x78a308:
                uc.mem_write(a, bytes(uc.mem_read(b, 8)))
            elif address == 0x1151c8 or address == 0x69935c:
                uc.reg_write(UC_ARM_REG_R0, 1)
            elif address == 0x74123c:
                uc.reg_write(UC_ARM_REG_R0, self.durations[self.resources_by_object[a]])
            uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))

        self.hooks = [self.uc.hook_add(UC_HOOK_CODE, service, begin=a, end=a) for a in
                      (0x6a16e0, 0x6a1618, 0x78a308, 0x78a2b8,
                       0x1151c8, 0x69935c, 0x6992a0, 0x74123c)]

    def put(self, address, fmt, *values):
        self.uc.mem_write(address, struct.pack('<' + fmt, *values))

    def get(self, address, fmt):
        return struct.unpack('<' + fmt, self.uc.mem_read(address, struct.calcsize('<' + fmt)))

    def descriptor(self, first, second=0, speed=1):
        pointer = self.next_descriptor
        self.next_descriptor += 0x100
        if self.next_descriptor >= 0xbb0000:
            raise ValueError('Region oracle descriptor arena exhausted')
        self.put(pointer + 0x10, 'f2I', 0, pointer + 0x1c, pointer + 0x38)
        for slot, resource in enumerate((first, second)):
            clock = pointer + 0x1c + slot * 0x1c
            obj = pointer + 0x80 + slot * 0x10
            self.put(obj, 'I', 0xbc0000)
            self.resources_by_object[obj] = resource
            self.durations.setdefault(resource, 10)
            self.put(clock, '3I2f2I', obj if resource else 0, 0, resource, speed, 0, 2, 0)
        return pointer

    def set_base(self, resource, frame):
        descriptor, = self.get(0xb00008, 'I')
        if not descriptor:
            descriptor = self.descriptor(resource)
            self.put(0xb00008, 'I', descriptor)
        self.put(descriptor + 0x24, 'I', resource)
        self.resources_by_object[self.get(descriptor + 0x1c, 'I')[0]] = resource
        self.durations.setdefault(resource, 10)
        self.put(descriptor + 0x2c, 'f', frame)

    def select(self, region, selector, blend):
        self.call(0x221480 if region == 0 else 0x221258,
                  (0xb00000, selector), (blend,))

    def set_body(self, first, second=0, frames=(0, 0), weight=0):
        descriptor = self.descriptor(first, second)
        self.put(0xb00008, 'I', descriptor)
        self.put(descriptor + 0x2c, 'f', frames[0])
        self.put(descriptor + 0x48, 'f', frames[1])
        self.put(descriptor + 0x10, 'f', weight)
        self.call(0x222eb0, (0xb00000, 1))

    def sync_auxiliary(self):
        self.call(0x21fbe0, (0xb00000,))
        return dict(descriptor=self.read_descriptor(self.get(0xb000ac, 'I')[0]),
                    animation_driven=bool(self.get(0xb001e6, 'B')[0]))

    def release(self, package):
        self.call(0x2237b0, (0xb00000, package & 0xffffffff))
        return self.snapshot()

    def read_descriptor(self, pointer):
        if not pointer or pointer == self.empty:
            return None
        clocks = []
        for clock_offset in (0x1c, 0x38):
            resource, speed, frame, flags = self.get(pointer + clock_offset + 8, 'IffI')
            clocks.append(dict(resource=resource, frame=frame, flags=flags))
        return dict(first=clocks[0], second=clocks[1], weight=self.get(pointer + 0x10, 'f')[0])

    def tick(self, milliseconds, body_blending=False):
        self.put(0xb001e2, 'B', body_blending)
        self.call(0x223098, (0xb00000,), (milliseconds, milliseconds * 30 * .001))
        return self.snapshot()

    def snapshot(self):
        rows = []
        for offset in (0x10, 0x48):
            owner = 0xb00000 + offset
            descriptors = []
            for slot in (0x10, 0x18, 0x20):
                pointer, = self.get(owner + slot, 'I')
                descriptors.append(self.read_descriptor(pointer))
            rows.append(dict(selector=self.get(owner, 'I')[0],
                             duration=self.get(owner + 8, 'f')[0],
                             elapsed=self.get(owner + 12, 'f')[0],
                             transitioning=bool(self.get(owner + 0x32, 'B')[0]),
                             pending=bool(self.get(owner + 0x33, 'B')[0]),
                             descriptors=descriptors))
        return rows


def build_document():
    from tools.LovePlusCodeBinFashionMap import parse_package_log, resource_fields
    image = (ROOT/'extracted/partition0/romfs/img.bin').read_bytes()
    packages = parse_package_log(ROOT/'resource/metadata/extraction/nlpunpacker.log')
    oracle = PhysicsOracle()
    regions = []
    for table, count in ((0x79e334, 16), (0x79e374, 14)):
        rows = []
        for resource in oracle.read(table, str(count) + 'I'):
            if not resource:
                rows.append(None)
                continue
            entry = resource_fields(resource, packages, image)
            path = f"Package_{entry['physical_package']:05d}/{entry['child_name']}"
            duration, = struct.unpack_from('<I', (ROOT/'extracted/partition0/romfs/Image'/path).read_bytes(), 16)
            rows.append(dict(resource=resource, animation='mot:' + path, duration=duration))
        regions.append(rows)
    return dict(schema='loveplus-native-motion-regions-v1', code_sha256=CODE_HASH, regions=regions)


def fixtures():
    results = []
    for region in (0, 1):
        for duration in (0, 50, 200):
            for commands in ({0: 1, 8: 2, 16: 0}, {0: 1, 1: 2, 2: 0}, {0: 1, 1: 1, 5: 3}):
                oracle = RegionOracle()
                steps = []
                for index in range(30):
                    base_frame = (index * .75) % 10
                    oracle.set_base(0x12340001, base_frame)
                    selector = commands.get(index)
                    if selector is not None: oracle.select(region, selector, duration)
                    state = oracle.tick(25, body_blending=index < 2)
                    steps.append(dict(base_frame=base_frame, selector=selector,
                                      body_blending=index < 2, expected=state[region]))
                results.append(dict(region=region, duration=duration, steps=steps))
    return results


if __name__ == '__main__':
    path = ROOT/'unity-assets/bootstrap/LovePlusDemo/NativeMotionRegions.json'
    path.write_text(json.dumps(build_document(), separators=(',', ':')) + '\n')
    path = ROOT/'build/native-motion/region-fixtures.json'
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(fixtures(), separators=(',', ':')) + '\n')
