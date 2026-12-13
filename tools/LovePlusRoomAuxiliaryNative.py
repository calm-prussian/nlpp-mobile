"""Original room scene9 auxiliary selection and ordered visibility writes.

Only resource availability and model-visible publication are boundary hooks.
Selection and setters execute original ARM; no Unity scene is used as an oracle.
"""
import json
import struct
from tools.LovePlusNativePhysics import PhysicsOracle
from tools.LovePlusNativeMaterialState import ROOT, CODE_HASH

class RoomAuxiliaryOracle(PhysicsOracle):
    owner = 0xb00000
    def __init__(self):
        super().__init__()
        self.call(0x751cd8)
        self.put(0x98, 'B', 1)
        self.put(0xa6, 'h', 0)
        self.put(0x3d4, '4B', 4, 0, 0, 0)
        self.put(0x3d8, '2B', 1, 1)
        for i in range(2): self.put(0x3c4+4*i, 'I', 0xb10000+0x1000*i)
    def put(self, offset, fmt, *values):
        self.uc.mem_write(self.owner+offset, struct.pack('<'+fmt,*values))
    def get(self, offset, fmt):
        return list(struct.unpack('<'+fmt,self.uc.mem_read(self.owner+offset,struct.calcsize('<'+fmt))))
    def select(self, scene, disabled, previous=(0,0)):
        from unicorn.arm_const import UC_ARM_REG_R7, UC_ARM_REG_PC
        self.put(0xa6,'h',scene); self.put(0x3d7,'B',disabled); self.put(0x3cc,'2I',*previous)
        self.uc.reg_write(UC_ARM_REG_R7,self.owner)
        self.uc.emu_start(0x1d147c,0x1d1530,count=1000)
        if self.uc.reg_read(UC_ARM_REG_PC)!=0x1d1530: raise ValueError('Wrong selection boundary')
        return self.get(0x3cc,'2I')
    def palette(self, month, hour, weather):
        from datetime import datetime
        from unicorn.arm_const import UC_ARM_REG_R7,UC_ARM_REG_R5,UC_ARM_REG_PC
        self.put(0x170,'q',int((datetime(2026,month,15,hour)-datetime(2000,1,1)).total_seconds()*1000))
        self.put(0x178,'I',weather);self.put(0xa6,'h',0)
        self.uc.reg_write(UC_ARM_REG_R7,self.owner);self.uc.reg_write(UC_ARM_REG_R5,0)
        self.uc.emu_start(0x1d0e78,0x1d0ef8,count=10000)
        if self.uc.reg_read(UC_ARM_REG_PC)!=0x1d0ef8:raise ValueError('Wrong palette boundary')
        return self.get(0x17c,'B')[0]
    def setter(self, address, args):
        from unicorn import UC_HOOK_CODE
        from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_PC, UC_ARM_REG_LR
        writes=[]
        def service(uc,a,size,data):
            if a==0x6a4ebc:
                target=uc.reg_read(UC_ARM_REG_R0)
                if target in (0xb10000,0xb11000): writes.append([(target-0xb10000)//0x1000,uc.reg_read(UC_ARM_REG_R1)])
            if a==0x1151c8: uc.reg_write(UC_ARM_REG_R0,1)
            uc.reg_write(UC_ARM_REG_PC,uc.reg_read(UC_ARM_REG_LR))
        hooks=[self.uc.hook_add(UC_HOOK_CODE,service,begin=a,end=a) for a in (0x6a4ebc,0x1151c8,0x6ba808)]
        try:self.call(address,(self.owner,*args))
        finally:
            for hook in hooks:self.uc.hook_del(hook)
        return dict(writes=writes,visible=self.get(0x98,'B')[0],mode=self.get(0x3d4,'B')[0],disabled=self.get(0x3d7,'B')[0],screens=self.get(0x3d8,'2B'))

def resource_rows():
    from tools.LovePlusCodeBinFashionMap import parse_package_log,resource_fields
    packages=parse_package_log(ROOT/'resource/metadata/extraction/nlpunpacker.log')
    image=(ROOT/'extracted/partition0/romfs/img.bin').read_bytes()
    oracle=RoomAuxiliaryOracle(); rows=[]
    for scene in range(9):
        model,texture=oracle.select(scene,0)
        entry=resource_fields(model,packages,image)
        rows.append(dict(scene_type=scene,model_resource=model,texture_resource=texture,
            model=f"Package_{entry['physical_package']:05d}/{entry['child_name']}".removesuffix('.mdl')))
    return rows

def build_document():
    rows=[]
    oracle=RoomAuxiliaryOracle()
    for scene in range(9):
        for disabled in (0,1):
            rows.append(dict(scene=scene,disabled=disabled,previous=[123,456],selected=oracle.select(scene,disabled,(123,456))))
    cases=[]
    for visible in (0,1):
      for disabled in (0,1):
       for mode in (0,1,2,3,4):
        for screens in ((0,0),(0,1),(1,0),(1,1)):
         for address,args in [(0x1cfea8,[m]) for m in (0,1,2,3,4)]+[(0x1d0448,[s,v]) for s in (0,1,2) for v in (0,1)]+[(0x1cedf0,[v]) for v in (0,1)]+[(0x1d0624,[v]) for v in (0,1)]+[(0x1cf0d8,[v]) for v in (0,1,2,3)]:
            oracle.put(0x98,'B',visible);oracle.put(0x3d4,'B',mode);oracle.put(0x3d7,'B',disabled);oracle.put(0x3d8,'2B',*screens)
            result=oracle.setter(address,args)
            cases.append(dict(visible=visible,disabled=disabled,mode=mode,screens=list(screens),address=address,args=args,**{'result':result}))
    return dict(code_sha256=CODE_HASH,resources=resource_rows(),selections=rows,cases=cases,
                palettes=[dict(month=m,hour=h,weather=w,palette=oracle.palette(m,h,w)) for m in range(1,13) for h in range(24) for w in (0,1,3)])

if __name__=='__main__':
    doc=build_document();(ROOT/'tools/data/room_auxiliary_native.json').write_text(json.dumps(doc,separators=(',',':'))+'\n')
    print('ROOM_AUXILIARY_ORIGINAL_PASS',len(doc['selections']),len(doc['cases']))


def render_data():
    """Generate only source selectors and original initialized colour bytes."""
    from unicorn.arm_const import UC_ARM_REG_R0
    from tools.LovePlusCodeBinFashionMap import parse_package_log,resource_fields
    packages=parse_package_log(ROOT/'resource/metadata/extraction/nlpunpacker.log')
    image=(ROOT/'extracted/partition0/romfs/img.bin').read_bytes();oracle=RoomAuxiliaryOracle()
    lines=['using System;','namespace LovePlus.Models','{','    public static class LovePlusRoomAuxiliaryData','    {',
      '        public readonly struct Source','        {','            public readonly string Model;',
      '            public readonly int TexturePackage;','            public Source(string model, int texturePackage) { Model=model; TexturePackage=texturePackage; }','        }',
      '        public static readonly Source[] Sources = {']
    for row in resource_rows():
        texture=0 if not row['texture_resource'] else resource_fields(row['texture_resource'],packages,image)['physical_package']
        lines.append(f'            new Source("{row["model"]}", {texture}),')
    lines+=['        };','        public static uint CameraMode(short selector)','        {','            switch(selector)','            {']
    seen=set()
    for index in range(32):
        mode,*values=struct.unpack('<I4h',oracle.uc.mem_read(0x7b296c+12*index,12))
        unique=[v for v in values[:3] if v not in seen];seen.update(unique)
        if not unique:continue
        lines += [f'                case {value}:' for value in unique]+[f'                    return {mode}u;']
    lines+=['                default:return uint.MaxValue;','            }','        }','        private static readonly byte[][] PeriodThresholds = {']
    for month in range(1,13):
        oracle.call(0x70d52c,(month,));index=oracle.uc.reg_read(UC_ARM_REG_R0)
        values=list(oracle.uc.mem_read(0x7e3921+index*3,3))
        lines.append('            new byte[] { '+','.join(map(str,values))+' },')
    lines += ['        };','        public static int Palette(DateTime clock,uint weather)','        {',
       '            var thresholds=PeriodThresholds[clock.Month-1];',
       '            var band=clock.Hour<thresholds[0]?2:clock.Hour<thresholds[1]?0:clock.Hour<thresholds[2]?1:2;',
       '            return weather==0?(band==1?4:3):(band==2?3:6);','        }','        public static readonly byte[][][] Constants = {']
    for palette in range(7):
        colors=[]
        for channel in range(3):
            oracle.call(0x6a0f64,(0xb30000,0x8bfbbc+palette*48+channel*16))
            raw=struct.unpack('<I',oracle.uc.mem_read(0xb30000,4))[0]
            colors.append('new byte[] { '+','.join(str((raw>>shift)&255) for shift in (24,16,8,0))+' }')
        lines.append('            new byte[][] { '+', '.join(colors)+' },')
    return '\n'.join(lines+['        };','    }','}'])+'\n'
