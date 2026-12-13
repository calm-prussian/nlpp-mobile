"""Execute TEXU filtering conversion and renderer texture state in original ARM."""
import struct
from tools.LovePlusNativePhysics import PhysicsOracle


class SamplerOracle(PhysicsOracle):
    def state(self, minimum, magnification, levels, bias_raw=0, minimum_lod=0):
        from unicorn.arm_const import UC_ARM_REG_R4, UC_ARM_REG_R5, UC_ARM_REG_PC
        uc = self.uc
        uc.mem_write(0x9ba000, bytes(0x2000))
        uc.mem_write(0xb00000, bytes(0x20000))
        # 0x68f85c constructs the material via 0x68d9cc, whose 0x68da00
        # array constructor invokes 0x6a3ea8 for each TEXU state. Execute it:
        # +0x10 defaults to LINEAR mip interpolation, retained by raw 0/3.
        self.call(0x6a3ea8, (0xb01020,))
        # Run the actual min/mag switch inside 0x68f58c.
        uc.mem_write(0xb10008, bytes((minimum, magnification)))
        uc.reg_write(UC_ARM_REG_R4, 0xb01020)
        uc.reg_write(UC_ARM_REG_R5, 0xb10004)
        uc.emu_start(0x68fbe0, 0x68fc54, count=100)
        if uc.reg_read(UC_ARM_REG_PC) != 0x68fc54:
            raise ValueError('Native sampler parser did not terminate')
        # TEXU +12 is converted from unsigned integer to float, NOT bitcast;
        # +16 is truncated to a byte. Execute the original tail separately.
        uc.mem_write(0xb1000c, struct.pack('<II', bias_raw, minimum_lod))
        uc.reg_write(UC_ARM_REG_R5, 0xb1000c)
        uc.emu_start(0x68fcc4, 0x68fce0, count=100)
        # Texture descriptor: width/height, native allocation, RGBA8, mip count,
        # identity. Only address translation is stubbed; state writer is intact.
        uc.mem_write(0xb01014, struct.pack('<I', 0xb02000))
        for offset, value in ((0, 64), (4, 64), (0x18, 0xc00000), (0x1c, 0),
                              (0x28, levels), (0x38, 1)):
            uc.mem_write(0xb02000 + offset, struct.pack('<I', value))
        self.call(0x11aff8, (0xa07054,))
        uc.mem_write(0x8bb900, struct.pack('<I', 1))
        self.call(0x11e520, (0xb00000, 0xb01000, 0))
        # This is the state consumed by native 0x127760 GPU packet writer.
        state = bytes(uc.mem_read(0xa07054, 0x24))
        # Execute the actual texture-unit packet, including signed fixed-point
        # bias conversion and the no-mipmap branch that suppresses LOD state.
        self.call(0x12156c, (0xa07054, 0xb10000, 0))
        lod, = struct.unpack('<I', uc.mem_read(0xb10018, 4))
        bias = lod & 0x1fff
        if bias & 0x1000: bias -= 0x2000
        return dict(min_filter=state[12], mag_filter=state[11],
                    min_lod=(lod >> 24) & 15, max_lod=(lod >> 16) & 15,
                    lod_bias=bias / 256.)


def filter_table():
    oracle = SamplerOracle()
    return [[oracle.state(minimum, magnification, levels)
             for levels in (1, 4)] for minimum in range(6) for magnification in range(2)]


def fixtures():
    import math
    def texel(level, x, y):
        size = max(1, 8 >> level)
        return [(x % size) / 8, (y % size) / 8, level / 4, 1]
    def sample(level, uv, linear):
        size = max(1, 8 >> level)
        if not linear: return texel(level, math.floor(uv[0]*size), math.floor(uv[1]*size))
        x, y = [value*size-.5 for value in uv]
        ix, iy = math.floor(x), math.floor(y)
        result = [0.] * 4
        for dx, wx in ((0, 1-(x-ix)), (1, x-ix)):
            for dy, wy in ((0, 1-(y-iy)), (1, y-iy)):
                for channel, value in enumerate(texel(level, ix+dx, iy+dy)):
                    result[channel] += value * wx * wy
        return result
    oracle = SamplerOracle()
    rows = []
    for minimum in range(6):
        for magnification in range(2):
            state = oracle.state(minimum, magnification, 4)
            for lod in (-1, 0, .4, 1.6, 4):
                for uv in ((.3,.7), (-.02,1.01), (.501,.125)):
                    linear = magnification != 0 if lod <= 0 else state['min_filter'] >= 3
                    level = max(0, min(3, lod))
                    if state['min_filter'] in (2,5):
                        first = math.floor(level)
                        a, b = sample(first, uv, linear), sample(min(first+1,3), uv, linear)
                        expected = [x+(y-x)*(level-first) for x,y in zip(a,b)]
                    else: expected = sample(math.floor(level+.5), uv, linear)
                    rows.append(dict(state=[state[k] for k in ('min_filter','mag_filter','min_lod','max_lod')],
                                     uv=uv,lod=lod,expected=expected))
    return rows


def biased_fixtures():
    # Reuse the independently sampled mip texels, changing only the LOD
    # supplied by original TEXU -> material -> GPU packet conversion.
    rows = []
    oracle = SamplerOracle()
    for minimum_lod, bias in ((0, 1), (1, 0), (2, 2)):
        for minimum in range(6):
            for magnification in range(2):
                state = oracle.state(minimum, magnification, 4, bias, minimum_lod)
                # Existing fixture sampler contains the interpolation reference.
                for row in fixtures_with_state(state): rows.append(row)
    return rows


def fixtures_with_state(state):
    import math
    def texel(level, x, y):
        size = max(1, 8 >> level)
        return [(x % size) / 8, (y % size) / 8, level / 4, 1]
    def sample(level, uv, linear):
        size = max(1, 8 >> level)
        if not linear: return texel(level, math.floor(uv[0]*size), math.floor(uv[1]*size))
        x, y = [value*size-.5 for value in uv]
        ix, iy = math.floor(x), math.floor(y)
        values = [0.] * 4
        for dx, wx in ((0, 1-(x-ix)), (1, x-ix)):
            for dy, wy in ((0, 1-(y-iy)), (1, y-iy)):
                for channel, value in enumerate(texel(level, ix+dx, iy+dy)):
                    values[channel] += value * wx * wy
        return values
    result=[]
    for lod in (-2, -.5, .4, 1.6, 4):
        for uv in ((.3,.7), (-.02,1.01), (.501,.125)):
            biased = lod + state['lod_bias']
            linear = state['mag_filter'] != 0 if biased <= 0 else state['min_filter'] >= 3
            level = max(state['min_lod'], min(state['max_lod'], biased))
            if state['min_filter'] in (2,5):
                first=math.floor(level)
                a,b=sample(first,uv,linear),sample(min(first+1,state['max_lod']),uv,linear)
                expected=[x+(y-x)*(level-first) for x,y in zip(a,b)]
            else: expected=sample(math.floor(level+.5),uv,linear)
            result.append(dict(state=[state[k] for k in ('min_filter','mag_filter','min_lod','max_lod')],
                               uv=uv,lod=lod,bias=state['lod_bias'],expected=expected))
    return result


if __name__ == '__main__':
    import json
    from tools.LovePlusNativeMaterialState import ROOT
    output = ROOT / 'build/native-sampler/gpu-fixtures.json'
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(fixtures() + biased_fixtures()) + '\n')
    oracle = SamplerOracle()
    output.with_name('replacement-fixtures.json').write_text(json.dumps({
        f'{minimum}:{magnification}:{levels}': oracle.state(minimum, magnification, levels)
        for minimum in range(6) for magnification in range(2) for levels in (1, 4)}) + '\n')
