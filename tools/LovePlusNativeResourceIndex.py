"""Native img.bin resource directory, independent of extraction order.

code.bin 0x00107548 reads the header, 0x00107604 relocates directory pointers,
and 0x00126a8c binary-searches the high16 ID, returning (sector + 1) * 0x800.
The low16 is a one-based PACK descriptor index (0x00129b80).
"""
from __future__ import annotations

import argparse
import hashlib
import json
import struct
from pathlib import Path

SECTOR_SIZE = 0x800


class NativeFashionFunctions:
    """Execute pure original Fashion lookups, without translating switch cases."""
    def __init__(self, code: bytes):
        from unicorn import Uc, UC_ARCH_ARM, UC_MODE_ARM
        from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_LR, UC_ARM_REG_SP, UC_ARM_REG_PC
        self.r0, self.lr, self.sp, self.pc = UC_ARM_REG_R0, UC_ARM_REG_LR, UC_ARM_REG_SP, UC_ARM_REG_PC
        self.machine = Uc(UC_ARCH_ARM, UC_MODE_ARM)
        self.machine.mem_map(0x100000, 0xF00000)
        self.machine.mem_write(0x100000, code)

    def body_lower_slot_count(self, resource_id: int) -> int:
        # 0x005bb510/0x005bb618: capacity = 12 - FUN_0042419c(body resource).
        self.machine.reg_write(self.sp, 0x00E00000)
        self.machine.reg_write(self.lr, 0x00F00000)
        self.machine.reg_write(self.r0, resource_id)
        self.machine.emu_start(0x0042419C, 0x00F00000, count=10000)
        if self.machine.reg_read(self.pc) != 0x00F00000:
            raise ValueError("Original lower-slot capacity lookup did not complete")
        result = 12 - self.machine.reg_read(self.r0)
        if not 0 <= result <= 7:
            raise ValueError(f"Invalid native lower-slot capacity: {result}")
        return result

    def lower_resource_slots(self, girl: int, selector: int, variant: int, capacity: int):
        """Run the original renderer's slot loop, intercepting only load enqueue.

        The resource/auxiliary lookup functions and all slot writes execute
        original instructions. The enqueue operation is outside this test seam.
        """
        from unicorn import UC_HOOK_CODE
        from unicorn.arm_const import UC_ARM_REG_R4, UC_ARM_REG_PC
        owner, stack = 0x00C00000, 0x00E00000
        self.machine.mem_write(owner, bytes(0x800))
        self.machine.mem_write(owner + 0xB0, struct.pack("<hB", selector, variant))
        self.machine.mem_write(owner + 0x2E4, struct.pack("<I", girl))
        self.machine.mem_write(stack, struct.pack("<II", capacity, 0))
        self.machine.reg_write(self.sp, stack)
        self.machine.reg_write(UC_ARM_REG_R4, owner)

        def enqueue(machine, address, size, unused):
            machine.reg_write(UC_ARM_REG_PC, machine.reg_read(self.lr))

        hook = self.machine.hook_add(UC_HOOK_CODE, enqueue, begin=0x0021F624, end=0x0021F624)
        try:
            self.machine.emu_start(0x005BB61C, 0x005BB68C, count=100000)
            if self.machine.reg_read(UC_ARM_REG_PC) != 0x005BB68C:
                raise ValueError("Original lower-slot loop did not complete")
            return [struct.unpack("<II", self.machine.mem_read(owner + 0x1C + (11 - index) * 8, 8))
                    for index in range(capacity)]
        finally:
            self.machine.hook_del(hook)


class NativeResourceIndex:
    def __init__(self, image: bytes):
        header = struct.unpack_from("<11I", image)
        if header[0] != 10 or not header[2] & 1:
            raise ValueError("Unsupported native img.bin resource directory")
        self.header = header
        self.banks: list[dict[int, int]] = []
        self.offsets: dict[int, int] = {}
        for bank in range(header[6]):
            bank_at = SECTOR_SIZE + header[5] + bank * 12
            _, count, relative = struct.unpack_from("<3I", image, bank_at)
            start = SECTOR_SIZE + relative
            end = start + count * 8
            if end > len(image):
                raise ValueError("Native img.bin resource bank exceeds file")
            rows = list(struct.iter_unpack("<II", image[start:end]))
            if any(a[0] >= b[0] for a, b in zip(rows, rows[1:])):
                raise ValueError("Native resource bank is not strictly sorted")
            entries = {}
            for logical_id, sector in rows:
                offset = (sector + 1) * SECTOR_SIZE
                if offset >= len(image):
                    raise ValueError("Native resource sector exceeds img.bin")
                entries[logical_id] = offset
                # The native function stops at the first matching bank.
                self.offsets.setdefault(logical_id, offset)
            self.banks.append(entries)

    def package_offset(self, resource_id: int) -> int | None:
        return self.offsets.get(resource_id >> 16)


def verify_original_arm(code: bytes, image: bytes) -> dict:
    """Execute the unmodified lookup for every logical ID, including holes.

    Unicorn is an offline contract-generation/audit dependency, never a Unity
    runtime dependency. No function is stubbed and no lookup result is patched.
    """
    from unicorn import Uc, UC_ARCH_ARM, UC_MODE_ARM
    from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_LR, UC_ARM_REG_SP, UC_ARM_REG_PC

    index = NativeResourceIndex(image)
    machine = Uc(UC_ARCH_ARM, UC_MODE_ARM)
    machine.mem_map(0x100000, 0xF00000)
    machine.mem_write(0x100000, code)
    table_address = 0x10000000
    table_length = index.header[1] * SECTOR_SIZE
    machine.mem_map(table_address, (table_length + 0xFFF) & ~0xFFF)
    machine.mem_write(table_address, image[SECTOR_SIZE:SECTOR_SIZE + table_length])
    bank_address = table_address + index.header[5]
    for bank in range(index.header[6]):
        pointer_at = bank_address + bank * 12 + 8
        relative = struct.unpack("<I", machine.mem_read(pointer_at, 4))[0]
        machine.mem_write(pointer_at, struct.pack("<I", relative + table_address))
    for address, value in (
        (0x009A3DD4, index.header[2]),
        (0x009A3DE0, bank_address),
        (0x009A3DE4, index.header[6]),
        (0x009A3DFC, SECTOR_SIZE),
    ):
        machine.mem_write(address, struct.pack("<I", value))
    stop = 0x00F00000
    checked = 0
    for logical_id in range(index.header[4] + 1):
        machine.reg_write(UC_ARM_REG_SP, 0x00E00000)
        machine.reg_write(UC_ARM_REG_LR, stop)
        machine.reg_write(UC_ARM_REG_R0, logical_id << 16 | 1)
        machine.emu_start(0x00126A8C, stop, count=10000)
        if machine.reg_read(UC_ARM_REG_PC) != stop:
            raise ValueError(f"Original resource lookup did not complete: {logical_id}")
        actual = machine.reg_read(UC_ARM_REG_R0)
        expected = index.offsets.get(logical_id, SECTOR_SIZE)
        if actual != expected:
            raise AssertionError(f"Native directory mismatch {logical_id}: {actual:#x} != {expected:#x}")
        checked += 1
    return {
        "code_sha256": hashlib.sha256(code).hexdigest(),
        "image_sha256": hashlib.sha256(image).hexdigest(),
        "native_function": "0x00126a8c",
        "function_sha256": hashlib.sha256(code[0x26A8C:0x26B44]).hexdigest(),
        "logical_ids_checked_including_holes": checked,
        "directory_entries": len(index.offsets),
        "mismatches": 0,
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--code", type=Path, default=Path("extracted/partition0/exefs/code.bin"))
    parser.add_argument("--image", type=Path, default=Path("extracted/partition0/romfs/img.bin"))
    arguments = parser.parse_args()
    print(json.dumps(verify_original_arm(arguments.code.read_bytes(), arguments.image.read_bytes()), indent=2))
