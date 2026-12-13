"""Extract mail stationery bindings by executing original 0x2abd94 ARM.

Only the external UI scene/texture services are stubbed. The byte switch,
girl selection, visibility branches and original resource strings run intact.
"""
import struct

from tools.LovePlusNativePhysics import PhysicsOracle


def extract_styles():
    from unicorn import UC_HOOK_CODE
    from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R3, UC_ARM_REG_LR, UC_ARM_REG_PC
    oracle = PhysicsOracle()
    uc = oracle.uc
    current = {}
    pane = ['']

    def string(address):
        return bytes(uc.mem_read(address, 64)).split(b'\0')[0].decode('ascii')

    def service(uc, address, size, data):
        if address == 0x6c5e00:
            uc.reg_write(UC_ARM_REG_R0, 0xb02000)
        elif address == 0x6eba00:
            pane[0] = string(uc.reg_read(UC_ARM_REG_R1))
            uc.reg_write(UC_ARM_REG_R0, 1)
        elif address == 0x6e8720:
            current[pane[0]] = string(uc.reg_read(UC_ARM_REG_R3))
        elif address == 0x6e7d18 and uc.reg_read(UC_ARM_REG_R1) == 0:
            current[pane[0]] = ''
        uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))

    for address in (0x6c5e00, 0x6e8b54, 0x6c6614, 0x6eba00, 0x6e7d18, 0x6e8720, 0x6c67dc):
        uc.hook_add(UC_HOOK_CODE, service, begin=address, end=address)
    ui_global = oracle.read(0x2abfe4, 'I')[0]
    uc.mem_write(ui_global, struct.pack('<I', 0xb03000))
    records = []
    for girl in range(3):
        uc.mem_write(0xb01000, struct.pack('<III', 0xb01100, 0, girl))
        for style in range(256):
            current.clear()
            uc.mem_write(0xb0111e, bytes([style]))
            oracle.call(0x2abd94, (0xb00000, 0xb01000))
            records.append(dict(girl=girl, style=style,
                                background=current['Pic_Baloon_Base'],
                                decoration=current['Pic_Deco_U']))
    return records
