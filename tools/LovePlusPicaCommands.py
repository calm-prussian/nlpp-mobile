"""Decode original SMAT DUMP command packets, retaining byte masks and LUT writes."""
import struct


def commands(payload):
    if len(payload) < 16 or payload[:4] != b'DUMP':
        raise ValueError('Missing original DUMP header')
    length, = struct.unpack_from('<I', payload, 4)
    if length % 8 or length > len(payload) - 16:
        raise ValueError('Invalid original GPU command length')
    words = struct.unpack_from('<' + 'I' * (length // 4), payload, 16)
    cursor = 0
    while cursor < len(words):
        if cursor + 2 > len(words):
            raise ValueError('Truncated GPU command header')
        header = words[cursor + 1]
        count = 1 + ((header >> 20) & 0x7ff)
        end = cursor + count + 1
        if end > len(words):
            raise ValueError('Truncated GPU command values')
        mask = sum(0xff << (8 * byte) for byte in range(4) if header & (1 << (16 + byte)))
        for index, value in enumerate((words[cursor], *words[cursor + 2:end])):
            yield ((header & 0xffff) + (index if header >> 31 else 0), value, mask)
        cursor = (end + 1) & ~1


class PicaCommandState:
    """Persistent GPU registers/LUT upload cursor, shared by consecutive draws.

Absence of an upload is not a reset. Unknown initial entries stay unknown,
so callers cannot silently turn a missing predecessor into a zero LUT.
``registers`` stores only a representative value; ``register_masks`` says
which bits are established by this stream. Unknown bits are not evidence
that the original GPU contained zero. An unknown LUT destination fails closed.
"""
    def __init__(self):
        self.registers = {}
        self.register_masks = {}
        self.luts = {}
        self.table = None
        self.index = None

    def apply(self, payload, on_write=None):
        for register, raw_value, mask in commands(payload):
            value = (self.registers.get(register, 0) & ~mask) | (raw_value & mask)
            self.registers[register] = value
            known = self.register_masks.get(register, 0) | mask
            self.register_masks[register] = known
            if register == 0x1c5:
                self.table = (value >> 8) & 31 if known & 0x1f00 == 0x1f00 else None
                self.index = value & 255 if known & 255 == 255 else None
            elif 0x1c8 <= register <= 0x1cf:
                if self.table is None or self.index is None:
                    raise ValueError('Unknown native LUT table or upload cursor')
                # Azahar b42d0916 PicaCore::WriteInternalReg consumes the raw
                # port word and increments the index IN lut_config. The game
                # DUMPs use full masks; partial port-mask hardware parity is
                # not inferred from the emulator implementation.
                self.luts.setdefault(self.table, [None] * 256)[self.index] = raw_value
                self.index = (self.index + 1) & 255
                self.registers[0x1c5] = (self.registers[0x1c5] & ~255) | self.index
            if on_write is not None:
                on_write(register, self)


def decode_dump(payload):
    state = PicaCommandState()
    state.apply(payload)
    for table, values in state.luts.items():
        if any(value is None for value in values):
            raise ValueError(f'Incomplete native LUT {table}')
    return state.registers, state.luts
