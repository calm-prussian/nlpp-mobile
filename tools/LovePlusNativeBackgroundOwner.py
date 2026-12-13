"""Moving-background clocks and speed setters executed from code.bin.

Only the material animation call is observed, not reimplemented. Movement,
clamping, speed conversion and model-copy publication execute original ARM.
"""
import struct

from tools.LovePlusNativePhysics import PhysicsOracle


class BackgroundOwnerOracle(PhysicsOracle):
    owner = 0xb00000

    def __init__(self, scene_type=304, positions=(0., 0., 0.)):
        super().__init__()
        # This global is zero in the file image but is initialized before any
        # background instance exists. Execute the complete static initializer.
        self.call(0x751cd8)
        self.put(self.owner + 0xa6, 'h', scene_type)
        self.put(self.owner + 0xa4, 'B', 1)
        self.put(self.owner + 0x9c, '2f', 0., self.get(0x890eb4, 'f')[0])
        for screen in range(4):
            for slot, z in enumerate(positions):
                model = 0xb10000 + (screen * 3 + slot) * 0x1000
                self.put(self.owner + 0xbc + screen * 12 + slot * 4, 'I', model)
                self.put(model + 0xf4, 'f', z)

    def put(self, address, fmt, *values):
        self.uc.mem_write(address, struct.pack('<' + fmt, *values))

    def get(self, address, fmt):
        return struct.unpack('<' + fmt, self.uc.mem_read(address, struct.calcsize('<' + fmt)))

    def speed(self, value):
        # The decompiler merged this tail-called body into 0x3f2fbc.
        self.call(0x1d0094, (self.owner, value & 0xffffffff))
        return self.get(self.owner + 0xa0, 'f')[0]

    def enable(self, enabled, immediate=True):
        self.call(0x1d00d8, (self.owner, int(enabled), int(immediate)))

    def advance(self, milliseconds):
        from unicorn import UC_HOOK_CODE
        from unicorn.arm_const import (UC_ARM_REG_R0, UC_ARM_REG_R5, UC_ARM_REG_SP,
                                       UC_ARM_REG_S16, UC_ARM_REG_S0,
                                       UC_ARM_REG_PC, UC_ARM_REG_LR)
        publications = []

        def material_tick(uc, address, size, unused):
            delta = struct.unpack('<f', struct.pack('<I', uc.reg_read(UC_ARM_REG_S0)))[0]
            publications.append((uc.reg_read(UC_ARM_REG_R0) - self.owner, delta))
            uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))

        hook = self.uc.hook_add(UC_HOOK_CODE, material_tick, begin=0x69fa90, end=0x69fa90)
        try:
            self.uc.reg_write(UC_ARM_REG_R5, self.owner)
            self.uc.reg_write(UC_ARM_REG_SP, 0xe00000)
            self.uc.reg_write(UC_ARM_REG_S16, struct.unpack('<I', struct.pack('<f', milliseconds))[0])
            # Begin after platform time -> integer milliseconds conversion.
            self.uc.emu_start(0x1d0754, 0x1d07a0, count=100000)
            if self.uc.reg_read(UC_ARM_REG_PC) != 0x1d07a0:
                raise ValueError('Background owner did not reach the post-animation boundary')
        finally:
            self.uc.hook_del(hook)
        return dict(speed=self.get(self.owner + 0x9c, 'f')[0],
                    target=self.get(self.owner + 0xa0, 'f')[0],
                    positions=[[self.get(0xb100f4 + (screen * 3 + slot) * 0x1000, 'f')[0]
                                for slot in range(3)] for screen in range(4)],
                    material_ticks=publications)

    def command_speed(self, arguments):
        from unicorn.arm_const import UC_ARM_REG_R0
        # Full 1171 VM dispatcher -> scene +10c -> BG manager +5c -> owner.
        self.put(0xb50000 + 8, 'I', 0xb51000)
        self.put(0xb51000 + 0x10c, 'I', 0xb52000)
        self.put(0xb52000 + 0x54, 'I', self.get(self.owner + 0xa6, 'h')[0])
        self.put(0xb52000 + 0x5c, 'I', self.owner)
        self.put(0xb53000 + 0x18, 'I', 0xb54000)
        self.put(0xb53000 + 0x38, 'I', 1171)
        self.put(0xb54000 + 0x18, 'I', 0)
        self.put(0xb54000 + 0x20, '7I', len(arguments), *arguments,
                 *([0] * (6 - len(arguments))))
        self.call(0x3f55cc, (0xb50000, 0xb53000))
        return self.uc.reg_read(UC_ARM_REG_R0), self.get(self.owner + 0xa0, 'f')[0]

    def select(self, script_selector):
        from unicorn.arm_const import UC_ARM_REG_R4, UC_ARM_REG_R7, UC_ARM_REG_PC
        self.put(self.owner + 0x54, 'i', -1)
        self.uc.reg_write(UC_ARM_REG_R4, self.owner)
        self.uc.reg_write(UC_ARM_REG_R7, script_selector)
        # After normal-image alias conversion, before resource requests.
        self.uc.emu_start(0x5b11dc, 0x5b149c, count=1000)
        if self.uc.reg_read(UC_ARM_REG_PC) != 0x5b149c:
            raise ValueError('Background selector did not reach its resource boundary')
        return self.get(self.owner + 0x54, 'i')[0]

    def select_scene(self, scene_type):
        """Original resource transition followed by scene enable/reset order.

        0x3eab44 -> 0x5b119c -> 0x1cfaf4, then 0x5b1804 ->
        0x5b1040. Only resource I/O and model destruction are isolated.
        A negative type leaves the moving owner inactive without destroying it.
        """
        from unicorn import UC_HOOK_CODE
        from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_PC, UC_ARM_REG_LR
        requests, releases = [], []

        def service(uc, address, size, unused):
            value = uc.reg_read(UC_ARM_REG_R0)
            if address == 0x69935c:
                requests.append(value)
            elif address == 0x6992a0:
                releases.append(value)
            uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))

        hooks = [self.uc.hook_add(UC_HOOK_CODE, service, begin=a, end=a)
                 for a in (0x6a579c, 0x6992a0, 0x69935c)]
        try:
            self.call(0x1cfaf4, (self.owner, scene_type & 0xffffffff))
        finally:
            for hook in hooks:
                self.uc.hook_del(hook)
        manager = 0xb52000
        self.put(manager + 0x54, 'i', scene_type)
        self.put(manager + 0x5c, 'I', self.owner)
        if 300 <= scene_type < 322:
            self.call(0x5b1804, (manager, 1))
            self.call(0x5b1040, (manager,))
        return dict(scene_type=scene_type, requests=requests, releases=releases,
                    package=self.get(self.owner + 0xa8, 'I')[0],
                    speed=self.get(self.owner + 0x9c, 'f')[0],
                    target=self.get(self.owner + 0xa0, 'f')[0])


def build_fixtures():
    from tools.LovePlusNativeMaterialState import CODE_HASH
    rows = []
    for scene_type in (300, 301, 302, 303, 304, 314, 321):
        for speed in (0, 8700, 10000000, -1):
            oracle = BackgroundOwnerOracle(scene_type)
            target = oracle.speed(speed)
            samples = []
            for delta, enabled in ((0., True), (16., True), (66., True), (200., True),
                                   (1000., False), (10., True), (20000., True)):
                oracle.enable(enabled)
                samples.append(dict(milliseconds=delta, enabled=enabled, **oracle.advance(delta)))
            rows.append(dict(scene_type=scene_type, speed_request=speed, target=target, samples=samples))
    oracle = BackgroundOwnerOracle()
    transitions = []
    for scene_type, request in ((300, None), (300, 8700), (304, 600),
                                (-1, 8700), (301, None), (301, 0), (304, -1)):
        if request is not None:
            oracle.speed(request)
        transitions.append(dict(request=request, **oracle.select_scene(scene_type)))
    return dict(code_sha256=CODE_HASH, cycles=BackgroundOwnerOracle().read(0x790dc4, '22f'),
                fixtures=rows, transitions=transitions)


if __name__ == '__main__':
    import json
    from tools.LovePlusNativeMaterialState import ROOT
    path = ROOT / 'build/native-nonhead-manm/background-owner-fixtures.json'
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(build_fixtures(), separators=(',', ':')) + '\n')
    print(path)
