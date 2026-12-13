"""Material animation target binding and original ARM per-frame output."""
import json
import struct
import xml.etree.ElementTree as ET
from tools.LovePlusNativePhysics import PhysicsOracle
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH
from tools.LovePlusSmatContract import parse_smat, one_chunk


class ManmOracle(PhysicsOracle):
    def simulate(self, path, matc, frames):
        return [dict(frame=row['frame'], delta=row['delta'], colors={int(k): v for k,v in row['targets'][0]['colors'].items()})
                for row in self.simulate_targets(path, [matc], frames)]

    def simulate_targets(self, path, matcs, frames):
        from unicorn import UC_HOOK_CODE
        from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2, UC_ARM_REG_PC, UC_ARM_REG_LR
        uc = self.uc
        uc.mem_write(0xb00000, bytes(0x60000))
        raw = bytearray(path.read_bytes())
        count, keys = struct.unpack_from('<II', raw, 12)
        if count != len(matcs): raise ValueError('MATC target count differs from MANM')
        for target in range(count):
            offset, = struct.unpack_from('<I', raw, 0x1c + target * 12)
            struct.pack_into('<I', raw, 0x1c + target * 12, 0xb20000+offset)
        struct.pack_into('<I', raw, 16, 0xb20000+keys)
        uc.mem_write(0xb20000, bytes(raw))
        uc.mem_write(0xb00004, struct.pack('<I', 0xb20014))
        uc.mem_write(0xb00010, struct.pack('<I', 0xb40000))
        factor = struct.unpack('<f', struct.pack('<I', 0x3b808081))[0]
        output = []
        for target, matc in enumerate(matcs):
            colors = [matc[(5+i)*4:(6+i)*4][::-1] for i in range(6)]
            colors += [matc[i*4:(i+1)*4][::-1] for i in range(5)]
            values = struct.pack('<44f', *[channel*factor for color in colors for channel in color])
            state = 0xb40000 + target * 0x1fc
            uc.mem_write(state + 0xc, values)
            uc.mem_write(state + 0x104, values)
            for unit in range(3):
                # 0x69f3c0 initializes both live and reset-cache UV matrices.
                self.call(0x69cfd8, (state + 0xbc + unit * 24,))
                self.call(0x69cfd8, (state + 0x1b4 + unit * 24,))
            output.append(dict(colors={}, uv={}))
        def service(uc, address, size, data):
            if address == 0x12a218: uc.reg_write(UC_ARM_REG_R0, 0xb20000)
            elif address == 0x74123c: uc.reg_write(UC_ARM_REG_R0, 0)
            elif address == 0x6b4900:
                index = uc.reg_read(UC_ARM_REG_R1)
                target = (uc.reg_read(UC_ARM_REG_R0) - 0xb40000) // 0x1fc
                output[target]['colors'][index] = list(struct.pack('<I', uc.reg_read(UC_ARM_REG_R2))[::-1])
            elif address == 0x6b37a0:
                target = (uc.reg_read(UC_ARM_REG_R0) - 0xb40000) // 0x1fc
                output[target]['uv'][uc.reg_read(UC_ARM_REG_R1)] = list(struct.unpack('<6f', uc.mem_read(uc.reg_read(UC_ARM_REG_R2), 24)))
            else: raise ValueError('Unexpected MANM service')
            uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))
        hooks = [uc.hook_add(UC_HOOK_CODE, service, begin=a,end=a)
                 for a in (0x12a218,0x74123c,0x6b4900,0x6b37a0)]
        rows = []
        try:
            for delta in frames:
                frame, = struct.unpack('<f', uc.mem_read(0xb00000,4))
                self.call(0x69fa90,(0xb00000,), (delta,))
                rows.append(dict(frame=frame,delta=delta,targets=json.loads(json.dumps(output))))
        finally:
            for hook in hooks: uc.hook_del(hook)
        return rows


def head_bindings():
    from tools.LovePlusCodeBinFashionMap import parse_package_log, resource_fields
    oracle = PhysicsOracle()
    image = (ROOT/'extracted/partition0/romfs/img.bin').read_bytes()
    packages = parse_package_log(ROOT/'resource/metadata/extraction/nlpunpacker.log')
    rows = []
    for resource in oracle.read(0x79d718,'3I'):
        entry = resource_fields(resource,packages,image)
        path = ROOT/'extracted/partition0/romfs/Image'/f"Package_{entry['physical_package']:05d}"/entry['child_name']
        raw = path.read_bytes()
        target, = struct.unpack_from('<I',raw,20)
        matches=[]
        for mdl in path.parent.glob('*.mdl.xml'):
            symbols = [int(v.text) for v in ET.parse(mdl).getroot().findall("./Parameters/Parameter[@Name='matname']/Values/Value")]
            if target in symbols: matches.append((mdl,symbols.index(target)))
        if len(matches)!=1: raise ValueError('Ambiguous MANM target')
        mdl,slot=matches[0]
        model=mdl.parent.name+'/'+mdl.name.removesuffix('.mdl.xml')
        rows.append(dict(model=model,slot=slot,animation=path.parent.name+'/'+path.name,
                         source_resource=resource,target=target))
    return rows


def build_document():
    from tools.LovePlusManmParser import ManmFile
    from unicorn.arm_const import UC_ARM_REG_R0
    oracle=PhysicsOracle()
    enabled=[]
    for face in range(64):
        oracle.call(0x252010,(face,0))
        enabled.append(bool(oracle.uc.reg_read(UC_ARM_REG_R0)))
    rows=[]
    for binding in head_bindings():
        clip=ManmFile.read(ROOT/'extracted/partition0/romfs/Image'/binding['animation'])
        tracks=[]
        for track in clip.targets[0].tracks:
            if not 1 <= track.parameter_id <= 24:
                raise ValueError('Head MANM requires non-constant animation support')
            tracks.append(dict(parameter=track.parameter_id,keys=[
                [key.frame,key.value,key.incoming_tangent,key.outgoing_tangent] for key in track.keys]))
        rows.append(dict(**binding,duration=clip.duration_frames,tracks=tracks))
    return dict(schema='loveplus-native-head-manm-v1',code_sha256=CODE_HASH,
                frames_per_second=oracle.read(0x890fac,'f')[0],
                maximum_step_ms=oracle.read(0x5bdb30,'f')[0],
                face_enabled=enabled,bindings=rows)


if __name__=='__main__':
    document=build_document()
    output=ROOT/'unity-assets/bootstrap/LovePlusDemo/NativeHeadManm.json'
    output.write_text(json.dumps(document,separators=(',',':'))+'\n')
    oracle=ManmOracle()
    rows=[]
    for binding in head_bindings():
        path=ROOT/'extracted/partition0/romfs/Image'/binding['animation']
        smat=ROOT/'extracted/partition0/romfs/Image'/(binding['model']+'.smat')
        matc=one_chunk(parse_smat(smat)['materials'][binding['slot']],'MATC')['payload']
        rows.append(dict(**binding, samples=oracle.simulate(path,matc,[.5]*125)))
    output=ROOT/'build/native-manm/fixtures.json'
    output.parent.mkdir(parents=True,exist_ok=True)
    output.write_text(json.dumps(rows)+'\n')
