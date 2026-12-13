#!/usr/bin/env python3
"""Parse LovePlus+ BCSAR sequence bindings and BCSEQ command streams.

The earlier Caesar extraction correctly recovered the binary sequence and its
sound bank, but it converted every BCSAR sound row from BCSEQ offset zero.  A
single BCSEQ file is often shared by hundreds of named sounds.  The real entry
offset lives in the BCSAR sound record, so ignoring it makes those rows all
produce the same MIDI.

This module keeps the two layers separate:

* :func:`read_bcsar_sound_bindings` recovers the exact file id, BCSEQ entry
  offset and bank id for every SDNM/CSID row.
* :func:`read_bcseq` parses the complete command stream, including Nintendo's
  conditional/time/argument prefixes, calls, jumps, loops and variable ops.

No playback semantics are guessed here.  The parsed representation is the
lossless input used by the deterministic sequence executor and renderer.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import random
import struct
from collections import Counter, defaultdict
from dataclasses import asdict, dataclass
from pathlib import Path
from typing import Callable, Optional, Sequence


SCHEMA = "loveplus-bcseq-analysis-v1"


class FormatError(ValueError):
    pass


def _u16(data: bytes, offset: int) -> int:
    if offset < 0 or offset + 2 > len(data):
        raise FormatError(f"u16 outside file at 0x{offset:x}")
    return struct.unpack_from("<H", data, offset)[0]


def _s16(data: bytes, offset: int) -> int:
    if offset < 0 or offset + 2 > len(data):
        raise FormatError(f"s16 outside file at 0x{offset:x}")
    return struct.unpack_from("<h", data, offset)[0]


def _u24(data: bytes, offset: int) -> int:
    if offset < 0 or offset + 3 > len(data):
        raise FormatError(f"u24 outside file at 0x{offset:x}")
    # Fixed-width values inside the BCSEQ command bytecode are big-endian,
    # even though the CSEQ container/header itself is little-endian.
    return int.from_bytes(data[offset:offset + 3], "big")


def _u32(data: bytes, offset: int) -> int:
    if offset < 0 or offset + 4 > len(data):
        raise FormatError(f"u32 outside file at 0x{offset:x}")
    return struct.unpack_from("<I", data, offset)[0]


def _s8(data: bytes, offset: int) -> int:
    if offset < 0 or offset >= len(data):
        raise FormatError(f"s8 outside file at 0x{offset:x}")
    return struct.unpack_from("<b", data, offset)[0]


def _sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


@dataclass(frozen=True)
class SoundBinding:
    sound_index: int
    sound_kind: str
    file_id: int
    name_string_index: int
    volume: int
    sequence_entry_offset: Optional[int]
    bank_index: Optional[int]
    record_offset: int


@dataclass(frozen=True)
class BcseqLabel:
    offset: int
    name: str


@dataclass(frozen=True)
class BcseqCommand:
    offset: int
    size: int
    opcode: int
    arguments: tuple[int, ...]
    extended: bool = False
    conditional: bool = False
    argument_mode: str = "literal"
    time_mode: Optional[str] = None
    time_arguments: tuple[int, ...] = ()
    raw_hex: str = ""

    @property
    def key(self) -> str:
        prefix = "extended_" if self.extended else "opcode_"
        return f"{prefix}0x{self.opcode:02x}"


@dataclass(frozen=True)
class BcseqFile:
    path: str
    sha256: str
    version: int
    data_offset: int
    data_length: int
    payload_length: int
    labels: tuple[BcseqLabel, ...]
    commands: tuple[BcseqCommand, ...]

    def commands_by_offset(self) -> dict[int, BcseqCommand]:
        return {command.offset: command for command in self.commands}


@dataclass(frozen=True)
class SequenceEvent:
    tick: int
    track: int
    kind: str
    values: tuple[int, ...]
    source_offset: int


@dataclass(frozen=True)
class SequenceTrackResult:
    track: int
    entry_offset: int
    end_tick: int
    loop_start_tick: Optional[int]
    loop_end_tick: Optional[int]
    terminated_by: str
    executed_command_count: int


@dataclass(frozen=True)
class NaturalNoteWaitResolution:
    """Sampler lifetime used by C7 NoteWait for a duration-zero note.

    A looping channel never empties without an external note-off, so the CSEQ
    track remains suspended. A one-shot channel resumes after its natural
    sample extent. SoundFont envelope/effect parity remains a renderer
    boundary; this value is the recovered sample-zone extent.
    """

    duration_seconds: float
    loops: bool


@dataclass(frozen=True)
class SequenceLoopContinuation:
    start_offset: int
    start_tick: int
    remaining: int


@dataclass(frozen=True)
class SequenceTrackContinuation:
    track: int
    entry_offset: int
    resume_offset: int
    tick: int
    note_wait: bool
    current_program: int
    condition: bool
    call_stack: tuple[int, ...]
    loop_stack: tuple[SequenceLoopContinuation, ...]


@dataclass(frozen=True)
class SequenceContinuation:
    entry_offset: int
    ticks_per_quarter_note: int
    tempo_bpm: int
    enabled_tracks: int
    track_offsets: tuple[tuple[int, int], ...]
    started_tracks: tuple[int, ...]
    local_variables: tuple[int, ...]
    global_variables: tuple[int, ...]
    track_variables: tuple[tuple[int, tuple[int, ...]], ...]
    tracks: tuple[SequenceTrackContinuation, ...]
    random_state: Optional[object]


@dataclass(frozen=True)
class SequenceExecution:
    entry_offset: int
    ticks_per_quarter_note: int
    events: tuple[SequenceEvent, ...]
    tracks: tuple[SequenceTrackResult, ...]
    unsupported_opcode_counts: dict[str, int]
    random_value_count: int
    continuation: Optional[SequenceContinuation] = None

    @property
    def duration_ticks(self) -> int:
        event_ends = [event.tick for event in self.events]
        event_ends.extend(
            event.tick + event.values[2]
            for event in self.events
            if event.kind == "note" and len(event.values) >= 3
        )
        event_ends.extend(track.end_tick for track in self.tracks)
        return max(event_ends, default=0)


def read_bcsar_sound_bindings(path: Path) -> list[SoundBinding]:
    """Read the INFO sound table used by the matching CSID/SDNM row order.

    For a sequence record, the bank-reference table address is exactly the
    address used by the original archive reader.  The twelve bytes immediately
    before it are the sequence-specific structure; its middle u32 is the BCSEQ
    entry offset.  This relationship is verified against every LovePlus+
    sequence row and every recovered BCSEQ command boundary by ``analyze``.
    """

    data = path.read_bytes()
    if len(data) < 64 or data[:4] != b"CSAR" or data[4:8] != b"\xff\xfe\x40\x00":
        raise FormatError(f"invalid BCSAR header: {path}")
    if _u32(data, 12) != len(data):
        raise FormatError(f"BCSAR length differs: {path}")
    chunk_count = _u32(data, 16)
    info_offset = None
    position = 20
    for _ in range(chunk_count):
        tag = _u32(data, position)
        offset = _u32(data, position + 4)
        length = _u32(data, position + 8)
        position += 12
        if offset + length > len(data):
            raise FormatError(f"BCSAR chunk outside file: {path}")
        if tag == 0x2001:
            info_offset = offset
    if info_offset is None or data[info_offset:info_offset + 4] != b"INFO":
        raise FormatError(f"BCSAR INFO chunk is missing: {path}")

    info_base = info_offset + 8
    sound_table_offset = None
    for index in range(8):
        tag = _u32(data, info_base + index * 8)
        offset = _u32(data, info_base + index * 8 + 4)
        if tag == 0x2100:
            sound_table_offset = info_base + offset
    if sound_table_offset is None:
        raise FormatError(f"BCSAR sound table is missing: {path}")

    count = _u32(data, sound_table_offset)
    bindings = []
    for index in range(count):
        ref = sound_table_offset + 4 + index * 8
        if _u32(data, ref) != 0x2200:
            raise FormatError(f"BCSAR sound row {index} has an invalid reference")
        record = sound_table_offset + _u32(data, ref + 4)
        file_id = _u32(data, record)
        volume = _u32(data, record + 8) & 0xFF
        kind_id = _u32(data, record + 12)
        detail_offset = _u32(data, record + 16)
        name_string_index = _u32(data, record + 24)
        entry_offset = None
        bank_index = None
        if kind_id == 0x2201:
            kind = "stream"
        elif kind_id == 0x2202:
            kind = "wave_sound"
        elif kind_id == 0x2203:
            kind = "sequence"
            # The archive's own reader resolves the bank table from the byte
            # after the seven common dwords.  The sequence detail is the
            # preceding 12-byte structure: flags, start offset, priority.
            bank_table = record + 28 + detail_offset
            sequence_detail = bank_table - 16
            entry_offset = _u32(data, sequence_detail + 4)
            bank_index = _u16(data, bank_table)
        else:
            raise FormatError(
                f"BCSAR sound row {index} has unsupported kind 0x{kind_id:04x}"
            )
        bindings.append(SoundBinding(
            sound_index=index,
            sound_kind=kind,
            file_id=file_id,
            name_string_index=name_string_index,
            volume=volume,
            sequence_entry_offset=entry_offset,
            bank_index=bank_index,
            record_offset=record,
        ))
    return bindings


class _Reader:
    def __init__(self, data: bytes, position: int, end: int):
        self.data = data
        self.position = position
        self.end = end

    def require(self, size: int) -> None:
        if size < 0 or self.position + size > self.end:
            raise FormatError(f"BCSEQ command truncated at 0x{self.position:x}")

    def u8(self) -> int:
        self.require(1)
        value = self.data[self.position]
        self.position += 1
        return value

    def s8(self) -> int:
        self.require(1)
        value = _s8(self.data, self.position)
        self.position += 1
        return value

    def u16(self) -> int:
        self.require(2)
        value = struct.unpack_from(">H", self.data, self.position)[0]
        self.position += 2
        return value

    def s16(self) -> int:
        self.require(2)
        value = struct.unpack_from(">h", self.data, self.position)[0]
        self.position += 2
        return value

    def u24(self) -> int:
        self.require(3)
        value = _u24(self.data, self.position)
        self.position += 3
        return value

    def varint(self) -> int:
        value = 0
        for _ in range(5):
            byte = self.u8()
            value = (value << 7) | (byte & 0x7F)
            if byte < 0x80:
                return value
        raise FormatError(f"BCSEQ varint is too long at 0x{self.position:x}")


def _read_mode_arguments(reader: _Reader, mode: str, default: str) -> tuple[int, ...]:
    actual = default if mode == "literal" else mode
    if actual == "u8":
        return (reader.u8(),)
    if actual == "s8":
        return (reader.s8(),)
    if actual == "u16":
        return (reader.u16(),)
    if actual == "s16":
        return (reader.s16(),)
    if actual == "varint":
        return (reader.varint(),)
    if actual == "random":
        return (reader.s16(), reader.s16())
    if actual == "variable":
        return (reader.u8(),)
    raise AssertionError(actual)


def _read_command(data: bytes, start: int, payload_start: int, payload_end: int) -> BcseqCommand:
    reader = _Reader(data, start, payload_end)
    conditional = False
    time_mode = None
    argument_mode = "literal"

    status = reader.u8()
    if status == 0xA2:
        conditional = True
        status = reader.u8()
    if status in (0xA3, 0xA4, 0xA5):
        time_mode = {0xA3: "s16", 0xA4: "random", 0xA5: "variable"}[status]
        status = reader.u8()
    if status in (0xA0, 0xA1):
        argument_mode = {0xA0: "random", 0xA1: "variable"}[status]
        status = reader.u8()

    opcode = status
    extended = False
    arguments: tuple[int, ...]
    if opcode < 0x80:
        velocity = reader.u8()
        arguments = (velocity,) + _read_mode_arguments(
            reader, argument_mode, "varint"
        )
    elif opcode in (0x80, 0x81):
        arguments = _read_mode_arguments(reader, argument_mode, "varint")
    elif opcode == 0x88:
        arguments = (reader.u8(), reader.u24())
    elif opcode in (0x89, 0x8A):
        arguments = (reader.u24(),)
    elif opcode in (0x90, 0x96):
        arguments = (reader.u16(),)
    elif 0xB0 <= opcode <= 0xDF:
        if opcode in (0xB1, 0xC3, 0xC4, 0xD0, 0xD1, 0xD2, 0xD3):
            arguments = _read_mode_arguments(reader, argument_mode, "s8")
        elif opcode in (0xB2, 0xBF, 0xC7, 0xC8, 0xC9, 0xCE, 0xDF, 0xCC):
            arguments = (reader.u8(),)
        elif opcode == 0xD6:
            arguments = (reader.u8(),)
        else:
            arguments = _read_mode_arguments(reader, argument_mode, "u8")
    elif opcode in (0xE0, 0xE1, 0xE3, 0xE4):
        arguments = _read_mode_arguments(reader, argument_mode, "s16")
    elif opcode == 0xF0:
        extended = True
        opcode = reader.u8()
        if 0x80 <= opcode <= 0x8B or 0x90 <= opcode <= 0x95:
            arguments = (reader.u8(),) + _read_mode_arguments(
                reader, argument_mode, "s16"
            )
        elif opcode in (0xA4, 0xAA, 0xB0):
            arguments = (reader.u8(),)
        elif 0xA0 <= opcode <= 0xB1:
            arguments = _read_mode_arguments(reader, argument_mode, "u8")
        elif opcode == 0xE0:
            arguments = _read_mode_arguments(reader, argument_mode, "u16")
        elif 0xE1 <= opcode <= 0xE6:
            arguments = _read_mode_arguments(reader, argument_mode, "s16")
        else:
            raise FormatError(
                f"unsupported BCSEQ extended opcode 0x{opcode:02x} "
                f"at payload offset 0x{start - payload_start:x}"
            )
    elif opcode in (0xFB, 0xFC, 0xFD, 0xFF):
        arguments = ()
    elif opcode == 0xFE:
        arguments = (reader.u16(),)
    else:
        raise FormatError(
            f"unsupported BCSEQ opcode 0x{opcode:02x} "
            f"at payload offset 0x{start - payload_start:x}"
        )

    time_arguments = ()
    if time_mode is not None:
        time_arguments = _read_mode_arguments(reader, time_mode, time_mode)
    raw = data[start:reader.position]
    return BcseqCommand(
        offset=start - payload_start,
        size=len(raw),
        opcode=opcode,
        arguments=arguments,
        extended=extended,
        conditional=conditional,
        argument_mode=argument_mode,
        time_mode=time_mode,
        time_arguments=time_arguments,
        raw_hex=raw.hex(),
    )


def read_bcseq(path: Path) -> BcseqFile:
    data = path.read_bytes()
    if len(data) < 64 or data[:4] != b"CSEQ" or data[4:8] != b"\xff\xfe\x40\x00":
        raise FormatError(f"invalid BCSEQ header: {path}")
    version = _u32(data, 8)
    if _u32(data, 12) != len(data) or _u32(data, 16) != 2:
        raise FormatError(f"BCSEQ header length/chunk count differs: {path}")
    if _u32(data, 20) != 0x5000 or _u32(data, 32) != 0x5001:
        raise FormatError(f"BCSEQ chunk references differ: {path}")
    data_offset, data_length = _u32(data, 24), _u32(data, 28)
    label_offset, label_length = _u32(data, 36), _u32(data, 40)
    if (
        data_offset + data_length > len(data)
        or label_offset + label_length > len(data)
        or data[data_offset:data_offset + 4] != b"DATA"
        or data[label_offset:label_offset + 4] != b"LABL"
        or _u32(data, data_offset + 4) != data_length
        or _u32(data, label_offset + 4) != label_length
    ):
        raise FormatError(f"BCSEQ DATA/LABL chunks are invalid: {path}")

    payload_start = data_offset + 8
    payload_end = data_offset + data_length
    labels = []
    label_count = _u32(data, label_offset + 8)
    for index in range(label_count):
        reference = label_offset + 12 + index * 8
        if _u32(data, reference) != 0x5100:
            raise FormatError(f"BCSEQ label reference {index} is invalid: {path}")
        record = label_offset + 8 + _u32(data, reference + 4)
        if _u32(data, record) != 0x1F00:
            raise FormatError(f"BCSEQ label record {index} is invalid: {path}")
        command_offset = _u32(data, record + 4)
        size = _u32(data, record + 8)
        name_bytes = data[record + 12:record + 12 + size]
        if len(name_bytes) != size:
            raise FormatError(f"BCSEQ label {index} is truncated: {path}")
        try:
            name = name_bytes.decode("utf-8")
        except UnicodeDecodeError as exception:
            raise FormatError(f"BCSEQ label {index} is not UTF-8: {path}") from exception
        labels.append(BcseqLabel(command_offset, name))

    commands = []
    position = payload_start
    while position < payload_end:
        # DATA chunks are 32-byte aligned.  Zero padding follows the final
        # EndTrack command and is not part of the command stream.
        if (
            commands
            and not commands[-1].extended
            and commands[-1].opcode == 0xFF
            and not any(data[position:payload_end])
        ):
            break
        command = _read_command(data, position, payload_start, payload_end)
        commands.append(command)
        position += command.size
    if position != payload_end and any(data[position:payload_end]):
        raise FormatError(f"BCSEQ command alignment differs: {path}")
    offsets = {command.offset for command in commands}
    for label in labels:
        if label.offset not in offsets:
            raise FormatError(
                f"BCSEQ label {label.name!r} target 0x{label.offset:x} is not a command"
            )
    for command in commands:
        if not command.extended and command.opcode in (0x88, 0x89, 0x8A):
            target = command.arguments[-1]
            if target not in offsets:
                raise FormatError(
                    f"BCSEQ branch target 0x{target:x} is not a command: {path}"
                )
    return BcseqFile(
        path=str(path),
        sha256=_sha256(path),
        version=version,
        data_offset=data_offset,
        data_length=data_length,
        payload_length=payload_end - payload_start,
        labels=tuple(labels),
        commands=tuple(commands),
    )


def _clamp_midi(value: int) -> int:
    return max(0, min(127, int(value)))


def _signed_16(value: int) -> int:
    return ((int(value) + 0x8000) & 0xFFFF) - 0x8000


def execute_bcseq(
    parsed: BcseqFile,
    entry_offset: int,
    *,
    deterministic_seed: int = 0,
    random_inclusive: Optional[Callable[[int, int], int]] = None,
    global_variables: Optional[list[int]] = None,
    natural_note_wait: Optional[
        Callable[[int, int, int, int, int], NaturalNoteWaitResolution]
    ] = None,
    initial_program: int = 0,
    control_loop_iterations: int = 1,
    continuation: Optional[SequenceContinuation] = None,
    continuation_tracks: Optional[Sequence[int]] = None,
    maximum_commands_per_track: int = 2_000_000,
) -> SequenceExecution:
    """Execute one named BCSAR entry into a deterministic, portable event IR.

    Infinite Nintendo loops are executed exactly once and represented by
    ``loop_start_tick``/``loop_end_tick``. Random argument commands use a stable
    seed so generated mobile assets are reproducible. The IR intentionally
    preserves duration-zero notes; the SF2/sample binding stage decides their
    natural one-shot or loop extent rather than inventing a BCSEQ duration.
    When ``natural_note_wait`` is supplied, it receives track, current encoded
    program, key, velocity and BCSEQ source offset. A looping duration-zero
    note suspends that track at ``looping_note_finish_wait``; a one-shot note
    advances by its recovered natural extent before control flow resumes.
    ``global_variables`` is the mutable 16-value Nintendo global bank and may
    be shared across calls; local and per-track banks are reset to -1 for each
    sequence player.
    """

    if control_loop_iterations < 1:
        raise FormatError("BCSEQ control-loop iteration count must be positive")
    if continuation is not None and continuation.entry_offset != entry_offset:
        raise FormatError("BCSEQ continuation entry offset differs")
    selected_continuation_tracks = (
        None if continuation_tracks is None else set(continuation_tracks)
    )
    if continuation is None and selected_continuation_tracks is not None:
        raise FormatError("BCSEQ continuation track selection has no continuation")
    commands = parsed.commands_by_offset()
    if entry_offset not in commands:
        raise FormatError(f"BCSEQ entry 0x{entry_offset:x} is not a command")
    rng = random.Random(deterministic_seed)
    if continuation is not None and random_inclusive is None:
        if continuation.random_state is None:
            raise FormatError("BCSEQ continuation has no default RNG state")
        rng.setstate(continuation.random_state)

    def next_random(first: int, second: int) -> int:
        if random_inclusive is not None:
            return random_inclusive(first, second)
        low, high = sorted((first, second))
        return rng.randint(low, high)
    if global_variables is None:
        global_variables = list(
            continuation.global_variables
            if continuation is not None else (-1,) * 16
        )
    elif len(global_variables) != 16 or any(
        value < -0x8000 or value > 0x7FFF for value in global_variables
    ):
        raise FormatError("BCSEQ global variable bank must contain 16 signed values")
    local_variables = list(
        continuation.local_variables
        if continuation is not None else (-1,) * 16
    )
    track_variables: dict[int, list[int]] = (
        {
            track: list(values)
            for track, values in continuation.track_variables
        }
        if continuation is not None else {}
    )
    ticks_per_quarter = (
        continuation.ticks_per_quarter_note if continuation is not None else 48
    )
    tempo_bpm = continuation.tempo_bpm if continuation is not None else 120
    events: list[SequenceEvent] = []
    track_results: list[SequenceTrackResult] = []
    track_offsets: dict[int, int] = (
        dict(continuation.track_offsets) if continuation is not None else {}
    )
    enabled_tracks = continuation.enabled_tracks if continuation is not None else 0xFFFF
    started_tracks = set(
        continuation.started_tracks if continuation is not None else ()
    )
    next_track_states: list[SequenceTrackContinuation] = []
    unsupported: Counter[str] = Counter()
    random_value_count = 0

    def variable_bank(track: int, variable: int) -> tuple[list[int], int]:
        variable &= 0xFF
        if variable < 16:
            return local_variables, variable
        if variable < 32:
            return global_variables, variable - 16
        if variable < 48:
            return track_variables.setdefault(track, [-1] * 16), variable - 32
        raise FormatError(f"BCSEQ variable index {variable} is outside 0..47")

    def get_variable(track: int, variable: int) -> int:
        bank, index = variable_bank(track, variable)
        return bank[index]

    def set_variable(track: int, variable: int, value: int) -> None:
        bank, index = variable_bank(track, variable)
        bank[index] = _signed_16(value)

    def resolve(track: int, values: tuple[int, ...], mode: str) -> int:
        nonlocal random_value_count
        if mode == "literal":
            if len(values) != 1:
                raise FormatError(f"literal argument has {len(values)} values")
            return values[0]
        if mode == "variable":
            if len(values) != 1:
                raise FormatError("variable argument is malformed")
            return get_variable(track, values[0])
        if mode == "random":
            if len(values) != 2:
                raise FormatError("random argument is malformed")
            random_value_count += 1
            return next_random(values[0], values[1])
        raise FormatError(f"unknown BCSEQ argument mode {mode}")

    def primary(track: int, command: BcseqCommand, start: int = 0) -> int:
        return resolve(track, command.arguments[start:], command.argument_mode)

    def append_event(
        tick: int, track: int, kind: str, values: tuple[int, ...], source: int
    ) -> None:
        events.append(SequenceEvent(tick, track, kind, values, source))

    def execute_track(
        track: int,
        start_offset: int,
        resume: Optional[SequenceTrackContinuation] = None,
    ) -> None:
        nonlocal ticks_per_quarter, tempo_bpm, enabled_tracks, random_value_count
        tick = resume.tick if resume is not None else 0
        pc = resume.resume_offset if resume is not None else start_offset
        # CTR/Cafe sequence tracks start with C7 NoteWait enabled. A C7
        # command may override it later, but all LovePlus+ random entries play
        # their first note before any such override.
        note_wait = resume.note_wait if resume is not None else True
        current_program = (
            resume.current_program if resume is not None else initial_program
        )
        # Nintendo's comparison flag belongs to the track, not the player.
        condition = resume.condition if resume is not None else True
        current_track_variables = track_variables.setdefault(track, [-1] * 16)
        call_stack: list[int] = list(resume.call_stack) if resume is not None else []
        loop_stack: list[dict[str, int]] = (
            [
                {
                    "start": row.start_offset,
                    "start_tick": row.start_tick,
                    "remaining": row.remaining,
                }
                for row in resume.loop_stack
            ]
            if resume is not None else []
        )
        first_tick_by_pc: dict[int, int] = {}
        seen_states: dict[tuple, tuple[int, int]] = {}
        executed = 0
        loop_start_tick = tick if resume is not None else None
        loop_end_tick = None
        terminated_by = "end_track"
        completed_control_loops = 0
        resume_offset = None

        while True:
            if executed >= maximum_commands_per_track:
                raise FormatError(
                    f"BCSEQ track {track} exceeded command limit at 0x{pc:x}"
                )
            command = commands.get(pc)
            if command is None:
                raise FormatError(f"BCSEQ execution reached non-command 0x{pc:x}")
            first_tick_by_pc.setdefault(pc, tick)
            state_key = (
                pc,
                tuple(call_stack),
                tuple((row["start"], row["remaining"]) for row in loop_stack),
                note_wait,
                current_program,
                condition,
                tuple(local_variables),
                tuple(global_variables),
                tuple(current_track_variables),
            )
            if state_key in seen_states:
                repeated_tick = seen_states[state_key][0]
                if loop_start_tick is None:
                    loop_start_tick = repeated_tick
                completed_control_loops += 1
                if completed_control_loops < control_loop_iterations:
                    # Resume at the same machine state without replaying the
                    # entry prefix. RNG, variables and stacks remain live;
                    # only single-cycle repetition detection is reset.
                    seen_states.clear()
                    first_tick_by_pc.clear()
                    continue
                loop_end_tick = tick
                terminated_by = "repeated_machine_state"
                resume_offset = pc
                break
            seen_states[state_key] = (tick, executed)
            executed += 1
            next_pc = pc + command.size

            if command.conditional and not condition:
                pc = next_pc
                continue

            if command.extended:
                opcode = command.opcode
                if 0x80 <= opcode <= 0x8B:
                    variable = command.arguments[0] & 0xFF
                    operand = resolve(
                        track, command.arguments[1:], command.argument_mode
                    )
                    old = get_variable(track, variable)
                    if opcode == 0x80:
                        value = operand
                    elif opcode == 0x81:
                        value = old + operand
                    elif opcode == 0x82:
                        value = old - operand
                    elif opcode == 0x83:
                        value = old * operand
                    elif opcode == 0x84:
                        value = old if operand == 0 else int(old / operand)
                    elif opcode == 0x85:
                        value = old << operand if operand >= 0 else old >> -operand
                    elif opcode == 0x86:
                        high = max(0, operand)
                        random_value_count += 1
                        value = next_random(0, high)
                    elif opcode == 0x87:
                        value = old & operand
                    elif opcode == 0x88:
                        value = old | operand
                    elif opcode == 0x89:
                        value = old ^ operand
                    elif opcode == 0x8A:
                        value = ~old
                    else:
                        value = old if operand == 0 else old % operand
                    set_variable(track, variable, value)
                elif 0x90 <= opcode <= 0x95:
                    variable = command.arguments[0] & 0xFF
                    operand = resolve(
                        track, command.arguments[1:], command.argument_mode
                    )
                    left = get_variable(track, variable)
                    condition = {
                        0x90: left == operand,
                        0x91: left >= operand,
                        0x92: left > operand,
                        0x93: left <= operand,
                        0x94: left < operand,
                        0x95: left != operand,
                    }[opcode]
                else:
                    unsupported[command.key] += 1
                pc = next_pc
                continue

            opcode = command.opcode
            if opcode < 0x80:
                duration = resolve(
                    track, command.arguments[1:], command.argument_mode
                )
                duration = max(0, duration)
                append_event(
                    tick,
                    track,
                    "note",
                    (opcode, _clamp_midi(command.arguments[0]), duration),
                    command.offset,
                )
                if note_wait:
                    if duration > 0:
                        tick += duration
                    elif natural_note_wait is not None:
                        lifetime = natural_note_wait(
                            track,
                            current_program,
                            opcode,
                            _clamp_midi(command.arguments[0]),
                            command.offset,
                        )
                        if lifetime.loops:
                            terminated_by = "looping_note_finish_wait"
                            break
                        if lifetime.duration_seconds <= 0:
                            raise FormatError(
                                "duration-zero natural note wait must have a "
                                "positive one-shot extent"
                            )
                        tick += max(1, round(
                            lifetime.duration_seconds
                            * tempo_bpm
                            * ticks_per_quarter
                            / 60.0
                        ))
            elif opcode == 0x80:
                tick += max(0, primary(track, command))
            elif opcode == 0x81:
                current_program = primary(track, command)
                append_event(tick, track, "program", (current_program,), pc)
            elif opcode == 0x88:
                child_track, child_offset = command.arguments
                if 0 <= child_track < 16:
                    track_offsets[child_track] = child_offset
            elif opcode == 0x89:
                target = command.arguments[0]
                if target in first_tick_by_pc and not command.conditional:
                    if loop_start_tick is None:
                        loop_start_tick = first_tick_by_pc[target]
                    completed_control_loops += 1
                    if completed_control_loops < control_loop_iterations:
                        pc = target
                        seen_states.clear()
                        first_tick_by_pc.clear()
                        continue
                    loop_end_tick = tick
                    terminated_by = "backward_jump_loop"
                    resume_offset = target
                    break
                pc = target
                continue
            elif opcode == 0x8A:
                call_stack.append(next_pc)
                pc = command.arguments[0]
                continue
            elif opcode == 0xB0:
                value = primary(track, command)
                if value > 0:
                    ticks_per_quarter = value
            elif opcode == 0xC0:
                append_event(tick, track, "pan", (_clamp_midi(primary(track, command)),), pc)
            elif opcode == 0xC1:
                append_event(tick, track, "volume", (_clamp_midi(primary(track, command)),), pc)
            elif opcode == 0xC2:
                append_event(tick, track, "master_volume", (_clamp_midi(primary(track, command)),), pc)
            elif opcode == 0xC3:
                append_event(tick, track, "transpose", (primary(track, command),), pc)
            elif opcode == 0xC4:
                append_event(tick, track, "pitch_bend", (primary(track, command),), pc)
            elif opcode == 0xC5:
                append_event(tick, track, "pitch_bend_range", (primary(track, command),), pc)
            elif opcode == 0xC7:
                note_wait = bool(command.arguments[0])
            elif opcode == 0xC9:
                append_event(tick, track, "portamento_control", (command.arguments[0],), pc)
            elif opcode == 0xCA:
                append_event(tick, track, "modulation", (_clamp_midi(primary(track, command)),), pc)
            elif opcode == 0xCB:
                append_event(tick, track, "vibrato_rate", (primary(track, command),), pc)
            elif opcode == 0xCD:
                append_event(tick, track, "vibrato_depth", (primary(track, command),), pc)
            elif opcode == 0xCE:
                append_event(tick, track, "portamento", (command.arguments[0],), pc)
            elif opcode == 0xCF:
                append_event(tick, track, "portamento_time", (primary(track, command),), pc)
            elif opcode in (0xD0, 0xD1, 0xD2, 0xD3):
                name = {0xD0: "attack", 0xD1: "decay", 0xD2: "sustain", 0xD3: "release"}[opcode]
                append_event(tick, track, name, (primary(track, command),), pc)
            elif opcode == 0xD4:
                loop_stack.append({
                    "start": next_pc,
                    "start_tick": tick,
                    "remaining": max(0, primary(track, command)),
                })
            elif opcode == 0xD5:
                append_event(tick, track, "expression", (_clamp_midi(primary(track, command)),), pc)
            elif opcode == 0xDF:
                append_event(tick, track, "sustain_pedal", (command.arguments[0],), pc)
            elif opcode == 0xE0:
                append_event(tick, track, "vibrato_delay", (primary(track, command),), pc)
            elif opcode == 0xE1:
                tempo = primary(track, command)
                if tempo > 0:
                    tempo_bpm = tempo
                    append_event(tick, track, "tempo_bpm", (tempo,), pc)
            elif opcode == 0xE3:
                append_event(tick, track, "sweep_pitch", (primary(track, command),), pc)
            elif opcode == 0xFC:
                if not loop_stack:
                    unsupported["loop_end_without_start"] += 1
                else:
                    row = loop_stack[-1]
                    if row["remaining"] == 0:
                        if loop_start_tick is None:
                            loop_start_tick = row["start_tick"]
                        completed_control_loops += 1
                        if completed_control_loops < control_loop_iterations:
                            pc = row["start"]
                            seen_states.clear()
                            first_tick_by_pc.clear()
                            continue
                        loop_end_tick = tick
                        terminated_by = "infinite_loop_command"
                        resume_offset = row["start"]
                        break
                    row["remaining"] -= 1
                    if row["remaining"] > 0:
                        pc = row["start"]
                        continue
                    loop_stack.pop()
            elif opcode == 0xFD:
                if not call_stack:
                    terminated_by = "return_without_caller"
                    break
                pc = call_stack.pop()
                continue
            elif opcode == 0xFE:
                enabled_tracks = command.arguments[0]
            elif opcode == 0xFF:
                terminated_by = "end_track"
                break
            else:
                # These affect synthesis/effects but not sequence timing or
                # control flow. Preserve their exact count as an explicit
                # renderer boundary rather than silently claiming support.
                unsupported[command.key] += 1
            pc = next_pc

        track_results.append(SequenceTrackResult(
            track=track,
            entry_offset=start_offset,
            end_tick=tick,
            loop_start_tick=loop_start_tick,
            loop_end_tick=loop_end_tick,
            terminated_by=terminated_by,
            executed_command_count=executed,
        ))
        if resume_offset is not None:
            next_track_states.append(SequenceTrackContinuation(
                track=track,
                entry_offset=start_offset,
                resume_offset=resume_offset,
                tick=tick,
                note_wait=note_wait,
                current_program=current_program,
                condition=condition,
                call_stack=tuple(call_stack),
                loop_stack=tuple(
                    SequenceLoopContinuation(
                        start_offset=row["start"],
                        start_tick=row["start_tick"],
                        remaining=row["remaining"],
                    )
                    for row in loop_stack
                ),
            ))

    if continuation is None:
        execute_track(0, entry_offset)
        started_tracks.add(0)
    else:
        for state in sorted(continuation.tracks, key=lambda value: value.track):
            if (
                selected_continuation_tracks is None
                or state.track in selected_continuation_tracks
            ):
                execute_track(state.track, state.entry_offset, state)
            else:
                next_track_states.append(state)
    # OpenTrack commands may register a track during either the entry prefix or
    # a resumed loop. Start every newly enabled track once; terminal tracks are
    # retained in ``started_tracks`` and are never replayed on continuation.
    while True:
        pending_tracks = [
            track for track in sorted(track_offsets)
            if track not in started_tracks and enabled_tracks & (1 << track)
        ]
        if not pending_tracks:
            break
        for track in pending_tracks:
            started_tracks.add(track)
            execute_track(track, track_offsets[track])

    next_continuation = None
    if next_track_states:
        next_continuation = SequenceContinuation(
            entry_offset=entry_offset,
            ticks_per_quarter_note=ticks_per_quarter,
            tempo_bpm=tempo_bpm,
            enabled_tracks=enabled_tracks,
            track_offsets=tuple(sorted(track_offsets.items())),
            started_tracks=tuple(sorted(started_tracks)),
            local_variables=tuple(local_variables),
            global_variables=tuple(global_variables),
            track_variables=tuple(
                (track, tuple(values))
                for track, values in sorted(track_variables.items())
            ),
            tracks=tuple(sorted(next_track_states, key=lambda value: value.track)),
            random_state=None if random_inclusive is not None else rng.getstate(),
        )

    return SequenceExecution(
        entry_offset=entry_offset,
        ticks_per_quarter_note=ticks_per_quarter,
        # Tracks are executed in numeric order and events remain in exact
        # execution order within a track. This matters when several zero-delta
        # program/control/note events share one tick.
        events=tuple(events),
        tracks=tuple(sorted(track_results, key=lambda row: row.track)),
        unsupported_opcode_counts=dict(sorted(unsupported.items())),
        random_value_count=random_value_count,
        continuation=next_continuation,
    )


def _midi_varint(value: int) -> bytes:
    if value < 0 or value > 0x0FFFFFFF:
        raise FormatError(f"MIDI delta value {value} is outside range")
    result = [value & 0x7F]
    value >>= 7
    while value:
        result.append(0x80 | (value & 0x7F))
        value >>= 7
    return bytes(reversed(result))


def write_execution_midi(
    execution: SequenceExecution,
    output: Path,
    *,
    zero_note_duration_ticks: Optional[dict[object, int]] = None,
    program_patches: Optional[dict[int, tuple[int, int]]] = None,
    initial_program_patch: Optional[tuple[int, int]] = None,
) -> dict:
    """Write the executed event IR as deterministic format-1 Standard MIDI.

    ``zero_note_duration_ticks`` is keyed by ``(track, source_offset)`` and is
    mandatory for each duration-zero note. Values come from the resolved SF2
    sample extent, never from an arbitrary fallback.

    AVAudioUnitSampler is monotimbral.  When one BCSEQ track changes program,
    emit one fixed-patch MIDI lane per patch used by its notes.  Controllers
    are copied to every lane from the source track and each note-off stays on
    the lane selected by its note-on.  This preserves overlapping tails and
    avoids the old cross-program sampler corruption.
    """

    zero_note_duration_ticks = zero_note_duration_ticks or {}
    strict_program_patches = program_patches is not None
    program_patches = program_patches or {}
    initial_program_patch = initial_program_patch or (0, 0)

    def patch_for(encoded: int) -> Optional[tuple[int, int]]:
        value = max(0, encoded)
        if strict_program_patches:
            return program_patches.get(value)
        return program_patches.get(value, (value & 0x7F, value >> 7))

    current_program: dict[int, int] = {}
    note_patches: dict[SequenceEvent, Optional[tuple[int, int]]] = {}
    patches_by_track: dict[int, list[tuple[int, int]]] = defaultdict(list)
    source_note_tracks = set()
    unrenderable_program_notes = []
    for event in execution.events:
        if event.kind == "program":
            current_program[event.track] = event.values[0]
            continue
        if event.kind != "note":
            continue
        if event.values[1] == 0:
            # MIDI velocity zero is note-off semantics. BCSEQ uses this for
            # DUMMY/initialization rows; it must not create an audible lane.
            continue
        source_note_tracks.add(event.track)
        encoded_program = current_program.get(event.track)
        patch = (
            patch_for(encoded_program)
            if encoded_program is not None else initial_program_patch
        )
        note_patches[event] = patch
        if patch is None:
            unrenderable_program_notes.append({
                "track": event.track,
                "source_offset": event.source_offset,
                "program": encoded_program,
                "key": event.values[0],
                "velocity": event.values[1],
            })
            continue
        if patch not in patches_by_track[event.track]:
            patches_by_track[event.track].append(patch)

    lanes = [
        (track, patch)
        for track in sorted(patches_by_track)
        for patch in patches_by_track[track]
    ]
    source_events: dict[tuple[int, tuple[int, int]], list[tuple[int, int, bytes]]] = (
        defaultdict(list)
    )
    event_order = 0

    def add(
        lane: tuple[int, tuple[int, int]],
        tick: int,
        payload: bytes,
        priority: int = 10,
    ) -> None:
        nonlocal event_order
        source_events[lane].append((
            tick, priority * 1_000_000 + event_order, payload
        ))
        event_order += 1

    def add_to_track_lanes(
        track: int,
        tick: int,
        payload: bytes,
        priority: int = 10,
    ) -> None:
        for patch in patches_by_track.get(track, ()):
            add((track, patch), tick, payload, priority)

    for lane in lanes:
        _, (program, bank) = lane
        channel = lane[0] & 0x0F
        add(lane, 0, bytes((0xB0 | channel, 0, (bank >> 7) & 0x7F)), 10)
        add(lane, 0, bytes((0xB0 | channel, 32, bank & 0x7F)), 11)
        add(lane, 0, bytes((0xC0 | channel, program & 0x7F)), 12)

    for event in execution.events:
        track = event.track
        channel = track & 0x0F
        kind = event.kind
        values = event.values
        if kind == "note":
            if values[1] == 0:
                continue
            if note_patches[event] is None:
                # A null BCBNK instrument has no SoundFont preset and is
                # intentionally silent. Keep it explicit in the contract
                # instead of falling through to an unrelated sampler patch.
                continue
            key, velocity, duration = values
            if duration == 0:
                duration = zero_note_duration_ticks.get(
                    event,
                    zero_note_duration_ticks.get((track, event.source_offset), 0),
                )
                if duration <= 0:
                    raise FormatError(
                        f"duration-zero note at track {track}, BCSEQ 0x{event.source_offset:x} "
                        "has no resolved SF2 lifetime"
                    )
            lane = (track, note_patches[event])
            add(lane, event.tick, bytes((0x90 | channel, key, velocity)), 20)
            add(lane, event.tick + duration, bytes((0x80 | channel, key, 0)), 5)
        elif kind == "program":
            # Fixed patch selection was emitted at tick zero for each lane.
            continue
        elif kind == "tempo_bpm":
            if not lanes:
                continue
            bpm = values[0]
            microseconds = max(1, round(60_000_000 / bpm))
            tempo_lane = (
                (track, patches_by_track[track][0])
                if patches_by_track.get(track) else lanes[0]
            )
            add(tempo_lane, event.tick,
                b"\xff\x51\x03" + microseconds.to_bytes(3, "big"), 1)
        elif kind in ("volume", "pan", "expression", "modulation"):
            controller = {"volume": 7, "pan": 10, "expression": 11, "modulation": 1}[kind]
            add_to_track_lanes(
                track, event.tick,
                bytes((0xB0 | channel, controller, _clamp_midi(values[0]))))
        elif kind == "pitch_bend":
            bend = max(0, min(16383, 8192 + values[0] * 64))
            add_to_track_lanes(
                track, event.tick,
                bytes((0xE0 | channel, bend & 0x7F, (bend >> 7) & 0x7F)))
        elif kind in ("pitch_bend_range", "transpose"):
            parameter = 0 if kind == "pitch_bend_range" else 2
            value = values[0] if kind == "pitch_bend_range" else values[0] + 64
            add_to_track_lanes(track, event.tick, bytes((0xB0 | channel, 101, 0)))
            add_to_track_lanes(
                track, event.tick, bytes((0xB0 | channel, 100, parameter)))
            add_to_track_lanes(
                track, event.tick, bytes((0xB0 | channel, 6, _clamp_midi(value))))
        elif kind in (
            "portamento_control", "portamento", "portamento_time", "sustain_pedal",
            "vibrato_rate", "vibrato_depth", "vibrato_delay", "attack", "decay",
            "release",
        ):
            controller = {
                "portamento_control": 84,
                "portamento": 65,
                "portamento_time": 5,
                "sustain_pedal": 64,
                "vibrato_rate": 76,
                "vibrato_depth": 77,
                "vibrato_delay": 78,
                "attack": 73,
                "decay": 75,
                "release": 72,
            }[kind]
            value = values[0]
            if kind in ("vibrato_rate", "vibrato_depth", "vibrato_delay", "attack", "decay", "release"):
                value = value // 2 + 64
            elif kind == "portamento":
                value = 127 if value else 0
            add_to_track_lanes(
                track, event.tick,
                bytes((0xB0 | channel, controller, _clamp_midi(value))))
        elif kind == "master_volume":
            value14 = round(_clamp_midi(values[0]) * 16383 / 127)
            payload = bytes((0xF0, 0x07, 0x7F, 0x7F, 0x04, 0x01, value14 & 0x7F, (value14 >> 7) & 0x7F, 0xF7))
            for lane in lanes:
                add(lane, event.tick, payload)
        # sustain/sweep and platform-specific synthesis parameters remain in
        # the event IR/contract; standard MIDI has no lossless equivalent.

    for track_result in execution.tracks:
        if track_result.track not in patches_by_track:
            continue
        lane = (track_result.track, patches_by_track[track_result.track][0])
        if track_result.loop_start_tick is not None:
            text = b"LoopStart"
            add(
                lane,
                track_result.loop_start_tick,
                b"\xff\x06" + _midi_varint(len(text)) + text,
                2,
            )
        if track_result.loop_end_tick is not None:
            text = b"LoopEnd"
            add(
                lane,
                track_result.loop_end_tick,
                b"\xff\x06" + _midi_varint(len(text)) + text,
                30,
            )

    chunks = []
    for lane in lanes:
        track = lane[0]
        values = sorted(source_events.get(lane, []), key=lambda row: (row[0], row[1]))
        track_result = next((row for row in execution.tracks if row.track == track), None)
        end_tick = 0 if track_result is None else track_result.end_tick
        if values:
            end_tick = max(end_tick, max(row[0] for row in values))
        previous = 0
        body = bytearray()
        for tick, _, payload in values:
            body += _midi_varint(tick - previous)
            body += payload
            previous = tick
        body += _midi_varint(end_tick - previous)
        body += b"\xff\x2f\x00"
        chunks.append(b"MTrk" + len(body).to_bytes(4, "big") + body)
    if not chunks:
        # Keep an intentionally silent/dummy sound as a valid zero-duration
        # MIDI file, while the renderer contract marks it non-renderable.
        body = b"\x00\xff\x2f\x00"
        chunks.append(b"MTrk" + len(body).to_bytes(4, "big") + body)
    header = b"MThd\x00\x00\x00\x06" + struct.pack(
        ">HHH", 1 if len(chunks) > 1 else 0, len(chunks), execution.ticks_per_quarter_note
    )
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_bytes(header + b"".join(chunks))
    return {
        "output": str(output),
        "track_count": len(lanes),
        "file_track_count": len(chunks),
        "source_track_count": len(source_note_tracks),
        "rendered_source_track_count": len(patches_by_track),
        "omitted_source_track_count": len(source_note_tracks) - len(patches_by_track),
        "program_split_track_count": len(lanes) - len(patches_by_track),
        "unrenderable_program_notes": unrenderable_program_notes,
        "ticks_per_quarter_note": execution.ticks_per_quarter_note,
        "duration_ticks": max((row.end_tick for row in execution.tracks), default=0),
        "bytes": output.stat().st_size,
    }


def analyze_archive(sound_root: Path, audio_root: Path, archive: str, names: list[str]) -> dict:
    bcsar = sound_root / f"{archive}.bcsar"
    bindings = read_bcsar_sound_bindings(bcsar)
    if len(bindings) != len(names):
        raise FormatError(
            f"{archive}: BCSAR rows={len(bindings)} but SDNM rows={len(names)}"
        )
    sequence_root = audio_root / "sequences" / archive
    parsed_by_hash: dict[str, BcseqFile] = {}
    opcode_counts: Counter[str] = Counter()
    entry_offsets: Counter[int] = Counter()
    rows = []
    for binding, name in zip(bindings, names):
        row = asdict(binding)
        row["name"] = name
        if binding.sound_kind == "sequence":
            matches = list(sequence_root.rglob(f"{name}.bcseq"))
            if len(matches) != 1:
                raise FormatError(f"{archive}/{name}: expected one extracted BCSEQ")
            path = matches[0]
            digest = _sha256(path)
            parsed = parsed_by_hash.get(digest)
            if parsed is None:
                parsed = read_bcseq(path)
                parsed_by_hash[digest] = parsed
                opcode_counts.update(command.key for command in parsed.commands)
            offsets = parsed.commands_by_offset()
            if binding.sequence_entry_offset not in offsets:
                raise FormatError(
                    f"{archive}/{name}: entry 0x{binding.sequence_entry_offset:x} "
                    "is not a BCSEQ command boundary"
                )
            entry_offsets[binding.sequence_entry_offset or 0] += 1
            row.update({
                "bcseq": str(path),
                "bcseq_sha256": digest,
                "entry_opcode": offsets[binding.sequence_entry_offset].key,
            })
        rows.append(row)
    return {
        "archive": archive,
        "bcsar": str(bcsar),
        "sound_rows": len(rows),
        "sequence_rows": sum(row["sound_kind"] == "sequence" for row in rows),
        "stream_rows": sum(row["sound_kind"] == "stream" for row in rows),
        "unique_bcseq_files": len(parsed_by_hash),
        "nonzero_sequence_entry_rows": sum(
            row.get("sequence_entry_offset") not in (None, 0) for row in rows
        ),
        "unique_sequence_entry_offsets": len(entry_offsets),
        "opcode_counts_in_unique_bcseq": dict(sorted(opcode_counts.items())),
        "rows": rows,
    }


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    inspect_parser = subparsers.add_parser("inspect", help="dump one BCSEQ as JSON")
    inspect_parser.add_argument("bcseq", type=Path)
    inspect_parser.add_argument("--output", type=Path)
    bindings_parser = subparsers.add_parser("bindings", help="dump BCSAR sound bindings")
    bindings_parser.add_argument("bcsar", type=Path)
    bindings_parser.add_argument("--output", type=Path)
    args = parser.parse_args(argv)
    if args.command == "inspect":
        parsed = read_bcseq(args.bcseq)
        value = asdict(parsed)
    else:
        value = [asdict(row) for row in read_bcsar_sound_bindings(args.bcsar)]
    if args.output:
        write_json(args.output, value)
        print(f"wrote {args.output}")
    else:
        print(json.dumps(value, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
