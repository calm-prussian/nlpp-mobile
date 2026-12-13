"""Recover Title UI slots and observe the locked retail ARM animation dispatch.

The oracle replaces only UI/render endpoints, input predicates and the reported
one-shot completion. It executes the original line state machines and UI event
handlers. These probes establish dispatch and waiting, not rendered pixels or
the natural reachability of DateEdit.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import struct
from pathlib import Path

try:
    import unicorn as uc
    from unicorn import arm_const as arm
except ModuleNotFoundError:
    # The UI generator reuses the DMST reader without running an ARM oracle.
    uc = arm = None


ROOT = Path(__file__).resolve().parents[1]
CODE_SHA256 = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"
BASE = 0x100000
TITLE_PACKAGE = "partition0/romfs/Image/Package_05251"
BACKGROUND_PACKAGE = "partition0/romfs/Image/Package_05531/Title_BG"


def parse_title_dmst(binary: bytes) -> list[dict]:
    if binary[:4] != b"DMST":
        raise ValueError("Expected original Title DMST")
    strings, = struct.unpack_from("<I", binary, 4)
    if not 10 <= strings < len(binary):
        raise ValueError("Invalid Title DMST string section")

    def read_string(offset: int) -> str:
        start = strings + offset
        end = binary.find(b"\0", start)
        if not strings <= start <= end < len(binary):
            raise ValueError("Invalid Title DMST string reference")
        return binary[start:end].decode("ascii")

    cursor = 10
    controls = []
    while cursor < strings:
        kind, flags = struct.unpack_from("<BB", binary, cursor)
        if (kind, flags) == (0, 0):
            _, anchor, layout = struct.unpack_from("<HHH", binary, cursor)
            controls.append(dict(control=len(controls), anchor=read_string(anchor),
                                 layout=read_string(layout), acts=[], textures=[]))
            cursor += 6
        elif (kind, flags) == (1, 2) and controls:
            _, _, numeric_tag, slot, string_tag, name = struct.unpack_from("<BBHHHH", binary, cursor)
            if numeric_tag != 0x6E or string_tag != 0x73 or slot != len(controls[-1]["acts"]):
                raise ValueError("Unexpected Title DMST animation slot")
            controls[-1]["acts"].append(read_string(name))
            cursor += 10
        elif (kind, flags) == (8, 3) and controls:
            _, _, tag1, pane, tag2, texture_slot, tag3, name = struct.unpack_from("<BB6H", binary, cursor)
            if (tag1, tag2, tag3) != (0x73, 0x6E, 0x73):
                raise ValueError("Unexpected Title DMST texture binding")
            controls[-1]["textures"].append(dict(pane=read_string(pane), slot=texture_slot,
                                                 texture=read_string(name)))
            cursor += 14
        else:
            raise ValueError(f"Unsupported Title DMST operation at {cursor:#x}: {kind}/{flags}")
    if cursor != strings:
        raise ValueError("Title DMST operation crossed string section")
    return controls


class NativeTitleUi:
    OWNER = 0x1001000
    CONTROLS = 0x1002000
    VTABLE = 0x1006000
    BG_MANAGER = 0x1007000
    STACK = 0x10E0000
    STOP = 0x10F0000
    VIRTUAL = STOP + 0x100

    def __init__(self, code: bytes):
        if hashlib.sha256(code).hexdigest() != CODE_SHA256:
            raise ValueError("Unverified original code.bin")
        if uc is None:
            raise RuntimeError("Title UI ARM audit requires tools/requirements-native-audit.txt")
        self.machine = m = uc.Uc(uc.UC_ARCH_ARM, uc.UC_MODE_ARM)
        m.mem_map(BASE, 0x900000)
        m.mem_write(BASE, code)
        m.mem_map(0x1000000, 0x100000)
        m.reg_write(arm.UC_ARM_REG_C1_C0_2, 0xF << 20)
        m.reg_write(arm.UC_ARM_REG_FPEXC, 1 << 30)
        self.finished = False
        self.operations: list[dict] = []
        self.sampled_frames: list[float] = []
        for address in (0x378094, 0x377E68, 0x6C5E00, 0x6C31CC, 0x6C6E84,
                        0x34E5E8, 0x748518, self.VIRTUAL, 0x6C7B94, 0x6C7C14,
                        0x2EED80, 0x6C7B7C, 0x6BD3F0, 0x6BD404,
                        0x6DB4B4, 0x34F528, 0x5E0128, 0x1044C0,
                        0x2E87E4, 0x6EB7BC, 0x6EB62C):
            m.hook_add(uc.UC_HOOK_CODE, self._endpoint, begin=address, end=address)
        self.reset_owner()

    def reset_owner(self):
        m = self.machine
        m.mem_write(self.OWNER, bytes(0x200))
        self.word(self.OWNER, self.VTABLE)
        self.word(0x8BFA50, self.BG_MANAGER)
        for offset in (0x44, 0x50, 0x54):
            self.word(self.VTABLE + offset, self.VIRTUAL)
        for index in range(7):
            self.word(self.CONTROLS + index * 0x100 + 0x24, index)
        self.operations.clear()

    def word(self, address: int, value: int):
        self.machine.mem_write(address, struct.pack("<I", value))

    def _endpoint(self, machine, address, size, data):
        args = [machine.reg_read(arm.UC_ARM_REG_R0 + index) for index in range(4)]
        result = 0
        if address == 0x6C5E00:
            result = self.CONTROLS + args[3] * 0x100
        elif address in (0x6C31CC, 0x378094):
            self.operations.append(dict(control=(args[0] - self.CONTROLS) // 0x100,
                                        act=args[1]))
        elif address == 0x377E68:
            result = int(self.finished)
        elif address in (0x6BD3F0, 0x6BD404):
            result = 1  # Explicit pressed/released event input.
        elif address in (0x5E0128, 0x2E87E4):
            result = self.OWNER
        elif address == 0x1044C0:
            result = args[0]  # Array storage, already zeroed; constructor writes direction bytes.
        elif address == 0x6EB7BC:
            machine.reg_write(arm.UC_ARM_REG_S0, struct.unpack("<I", struct.pack("<f", 21.0))[0])
        elif address == 0x6EB62C:
            self.sampled_frames.append(struct.unpack("<f", struct.pack("<I", machine.reg_read(arm.UC_ARM_REG_S0)))[0])
        machine.reg_write(arm.UC_ARM_REG_R0, result)
        machine.reg_write(arm.UC_ARM_REG_PC, machine.reg_read(arm.UC_ARM_REG_LR))

    def call(self, address: int, *arguments: int) -> int:
        m = self.machine
        m.mem_write(self.STACK, bytes(64))
        m.reg_write(arm.UC_ARM_REG_SP, self.STACK)
        m.reg_write(arm.UC_ARM_REG_LR, self.STOP)
        for index in range(4):
            m.reg_write(arm.UC_ARM_REG_R0 + index, arguments[index] if index < len(arguments) else 0)
        m.emu_start(address, self.STOP, count=10000)
        if m.reg_read(arm.UC_ARM_REG_PC) != self.STOP:
            raise ValueError(f"Original Title UI did not return: {m.reg_read(arm.UC_ARM_REG_PC):08x}")
        return m.reg_read(arm.UC_ARM_REG_R0)

    def directions(self) -> list[int]:
        self.reset_owner()
        self.call(0x16BC18, self.OWNER)
        return [self.machine.mem_read(self.OWNER + 0x5C + index * 0x24, 1)[0]
                for index in range(2)]

    def control_timing(self) -> dict:
        self.reset_owner()
        self.call(0x2EEE30)
        duration, = struct.unpack("<I", self.machine.mem_read(self.OWNER + 0x2C, 4))
        self.word(self.OWNER + 0x2C, self.CONTROLS)
        self.word(self.CONTROLS, 0)
        self.word(self.CONTROLS + 4, self.CONTROLS + 0x100)
        self.sampled_frames.clear()
        for tick in range(duration + 1):
            self.machine.reg_write(arm.UC_ARM_REG_S0, struct.unpack("<I", struct.pack("<f", tick / duration))[0])
            self.call(0x6C33A8, self.OWNER)
        return dict(constructor="0x002eee30", sampling="0x006c33a8", duration_ticks=duration,
                    resource_frames=21, sampled_frames=list(self.sampled_frames))

    def pane_alpha_tree(self, root_transmits: bool, child_transmits: bool) -> dict:
        """Execute the original accumulation and recursion on a three-pane tree.

        Internal pane flag 0x80 skips only matrix calculation. No alpha code or
        child dispatch is replaced; each child virtual+5c calls 006455dc again.
        """
        m = self.machine
        root, child, leaf, vtable, context = (0x1008000, 0x1008200, 0x1008400,
                                             0x1008600, 0x1008800)
        m.mem_write(vtable, bytes(0x100))
        self.word(vtable + 0x5C, 0x6455DC)
        authored = [64, 128, 255]
        transmits = [root_transmits, child_transmits, False]
        for index, (pane, parent) in enumerate(((root, 0), (child, root), (leaf, child))):
            m.mem_write(pane, bytes(0x200))
            self.word(pane, vtable)
            self.word(pane + 0xC, parent)
            self.word(pane + 0x14, pane + 0x14)  # Empty child-list sentinel.
            m.mem_write(pane + 0xB4, bytes((authored[index], 255, 0,
                                           0x81 | (2 if transmits[index] else 0))))
        self.word(root + 0x14, child + 4)
        self.word(child + 4, root + 0x14)
        self.word(child + 0x14, leaf + 4)
        self.word(leaf + 4, child + 0x14)
        m.mem_write(context, bytes(0x100))
        m.mem_write(context + 0x7C, struct.pack("<f", 1.0))
        self.call(0x6455DC, root, context)
        return dict(function="0x006455dc", authored_alpha=authored, transmit_alpha=transmits,
                    effective_alpha=[m.mem_read(pane + 0xB5, 1)[0] for pane in (root, child, leaf)],
                    restored_context_alpha=struct.unpack("<f", m.mem_read(context + 0x7C, 4))[0],
                    restored_context_flags=m.mem_read(context + 0x88, 1)[0])

    def line_trace(self, horizontal: bool, index: int) -> dict:
        self.reset_owner()
        m = self.machine
        if horizontal:
            self.word(self.OWNER + 0x14, self.CONTROLS)
            m.mem_write(self.OWNER + 3, bytes([4, index]))
            function, state_offset, request_offset, close = 0x16AB3C, 2, 4, 4
        else:
            self.word(self.OWNER + 0x18, self.CONTROLS)
            m.mem_write(self.OWNER, bytes([index]))
            m.mem_write(self.OWNER + 6, b"\x01")
            function, state_offset, request_offset, close = 0x16AD40, 5, 6, 0
        phases = []

        def tick(name: str, complete: bool):
            self.finished = complete
            self.operations.clear()
            self.call(function, self.OWNER)
            phases.append(dict(phase=name, complete=complete,
                               state=m.mem_read(self.OWNER + state_offset, 1)[0],
                               acts=[op["act"] for op in self.operations]))

        tick("enter", False)
        tick("wait_enter", False)
        tick("idle", True)
        m.mem_write(self.OWNER + request_offset, bytes([close]))
        tick("exit", False)
        tick("wait_exit", False)
        tick("reset", True)
        return dict(function=f"0x{function:08x}", index=index, phases=phases)

    def control_trace(self, event: str, address: int, tick: int = 0, duration: int = 20) -> dict:
        self.reset_owner()
        m = self.machine
        m.mem_write(self.OWNER + 0x5D, b"\x01")
        self.word(self.OWNER + 0x70, 0xFFFFFFFF)
        selected = self.CONTROLS + 0x200
        self.word(self.OWNER + 0x74, selected)
        if event in ("menu_focus", "menu_confirm"):
            args = (self.OWNER, selected)
        elif event == "menu_unfocus":
            args = (self.OWNER, selected, 0)
        else:
            args = (self.OWNER, tick, duration)
        result = self.call(address, *args)
        return dict(event=event, function=f"0x{address:08x}", tick=tick, duration=duration,
                    result=result, operations=list(self.operations))


def build_document(root: Path = ROOT) -> dict:
    code_path = root / "extracted/partition0/exefs/code.bin"
    code = code_path.read_bytes()
    native = NativeTitleUi(code)
    sources = {"extracted/partition0/exefs/code.bin": CODE_SHA256}
    descriptors = []
    for name in ("MenuTitle01", "MenuTitle02", "MenuTitleCopyright"):
        path = root / "extracted" / TITLE_PACKAGE / f"{name}.dmst"
        data = path.read_bytes()
        sources[path.relative_to(root).as_posix()] = hashlib.sha256(data).hexdigest()
        descriptors.append(dict(name=name, controls=parse_title_dmst(data)))
    animations = []
    for package in (Path(TITLE_PACKAGE) / "Title", Path(BACKGROUND_PACKAGE)):
        directory = root / "extracted" / package / "anim"
        for original in sorted(directory.glob("*.bclan")):
            binary = original.read_bytes()
            offset = binary.index(b"pai1")
            sources[original.relative_to(root).as_posix()] = hashlib.sha256(binary).hexdigest()
            animations.append(dict(name=original.name, package=package.as_posix(),
                                   frames=struct.unpack_from("<H", binary, offset + 8)[0],
                                   loop=bool(binary[offset + 10])))
    word = lambda address: struct.unpack_from("<I", code, address - BASE)[0]
    tables = {}
    for name, address, count in (("horizontal", 0x791028, 4), ("vertical", 0x791058, 2)):
        tables[name] = [dict(index=index, idle=word(address + index * 12),
                             enter=word(address + index * 12 + 4), exit=word(address + index * 12 + 8))
                        for index in range(count)]
    events = [native.control_trace(name, address, tick) for name, address, tick in (
        ("title_begin", 0x2BDDA8, 0),
        ("title_fade_start", 0x2BDA44, 0),
        ("touch_press", 0x2BD91C, 0),
        ("touch_release", 0x2BDC18, 0),
        ("touch_reset", 0x2BDE64, 0),
        ("menu_enter_start", 0x2BE1B4, 0),
        ("menu_enter_complete", 0x2BE1B4, 20),
        ("menu_exit_start", 0x2BE24C, 0),
        ("menu_exit_complete", 0x2BE24C, 20),
        ("menu_focus", 0x2BE0EC, 0),
        ("menu_unfocus", 0x2BE59C, 0),
        ("menu_confirm", 0x2BE51C, 0),
    )]
    return dict(schema="loveplus-title-ui-native-v1", sources=sources, descriptors=descriptors,
                animations=animations, line_tables=tables, screen_directions=native.directions(),
                control_timing=native.control_timing(),
                pane_alpha_probes=[native.pane_alpha_tree(root_transmits, child_transmits)
                                   for root_transmits, child_transmits in
                                   ((False, False), (True, False), (True, True))],
                horizontal_probes=[native.line_trace(True, index) for index in range(4)],
                vertical_probes=[native.line_trace(False, index) for index in range(2)],
                control_probes=events,
                limits=["UI/render endpoints and input predicates are stubbed; pixels are not observed.",
                        "One-shot readiness is an explicit probe input; original state waits are executed.",
                        "Menu tick/duration values probe the caller progress contract, not a frame-count claim.",
                        "Pane alpha probes skip matrix calculation using internal flag 0x80; alpha accumulation and recursive child dispatch execute unchanged.",
                        "Screen 0/1 directions are original; the port keeps a combined Title/Girl screen.",
                        "Existence of an animation or DMST slot does not establish a natural caller."])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT / "tools/data/title_ui_native.json")
    args = parser.parse_args()
    result = build_document()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n")
    print(json.dumps(dict(output=str(args.output), descriptors=len(result["descriptors"]),
                          animations=len(result["animations"]),
                          probes=len(result["control_probes"]) + 6 + len(result["pane_alpha_probes"]))))


if __name__ == "__main__":
    main()
