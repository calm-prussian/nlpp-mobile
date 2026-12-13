#!/usr/bin/env python3
"""Read the SF2 preset/instrument/sample relationships used by LovePlus+.

Only standard SoundFont 2 RIFF structures are consumed.  The parser resolves a
MIDI bank/program/key to the exact sample header(s), including generator-based
address offsets, root key, tuning and loop points.  This is needed because a
BCSEQ note duration of zero means that the sampler owns the note lifetime; it
does not mean an immediate same-tick note-off.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import struct
from dataclasses import asdict, dataclass
from pathlib import Path
from typing import Iterable, Optional, Sequence


class FormatError(ValueError):
    pass


@dataclass(frozen=True)
class Generator:
    operator: int
    amount_unsigned: int
    amount_signed: int

    @property
    def range(self) -> tuple[int, int]:
        return self.amount_unsigned & 0xFF, self.amount_unsigned >> 8


@dataclass(frozen=True)
class SampleHeader:
    index: int
    name: str
    start: int
    end: int
    loop_start: int
    loop_end: int
    sample_rate: int
    original_pitch: int
    pitch_correction_cents: int
    sample_link: int
    sample_type: int


@dataclass(frozen=True)
class ResolvedSample:
    preset: int
    bank: int
    key: int
    velocity: int
    instrument_index: int
    sample_index: int
    sample_name: str
    sample_link: int
    sample_type: int
    start_frame: int
    end_frame: int
    loop_start_frame: int
    loop_end_frame: int
    sample_rate: int
    root_key: int
    coarse_tune_semitones: int
    fine_tune_cents: int
    pitch_correction_cents: int
    pan_units: int
    initial_attenuation_centibels: int
    exclusive_class: int
    playback_ratio: float
    duration_seconds: float
    loop_start_seconds: Optional[float]
    loop_end_seconds: Optional[float]
    sample_mode: int
    loops: bool


@dataclass(frozen=True)
class _PresetHeader:
    name: str
    preset: int
    bank: int
    bag_index: int


@dataclass(frozen=True)
class _InstrumentHeader:
    name: str
    bag_index: int


def _name(value: bytes) -> str:
    return value.split(b"\0", 1)[0].decode("ascii", errors="strict")


def _riff_chunks(data: bytes, start: int, end: int) -> Iterable[tuple[bytes, int, int]]:
    position = start
    while position < end:
        if position + 8 > end:
            raise FormatError(f"RIFF chunk header truncated at 0x{position:x}")
        tag = data[position:position + 4]
        size = struct.unpack_from("<I", data, position + 4)[0]
        payload = position + 8
        payload_end = payload + size
        if payload_end > end:
            raise FormatError(f"RIFF chunk {tag!r} exceeds parent")
        yield tag, payload, payload_end
        position = payload_end + (size & 1)
    if position != end + ((end - start) & 0):
        # Parent LIST sizes in the extracted corpus are already even. The
        # explicit child checks above provide the useful truncation error.
        pass


class SoundFont:
    def __init__(self, path: Path):
        self.path = path
        self.data = path.read_bytes()
        if len(self.data) < 12 or self.data[:4] != b"RIFF" or self.data[8:12] != b"sfbk":
            raise FormatError(f"invalid SoundFont RIFF header: {path}")
        if struct.unpack_from("<I", self.data, 4)[0] + 8 != len(self.data):
            raise FormatError(f"SoundFont RIFF length differs: {path}")
        pdta: dict[bytes, bytes] = {}
        sample_data_offset = None
        sample_data_length = None
        for tag, payload, end in _riff_chunks(self.data, 12, len(self.data)):
            if tag != b"LIST" or end - payload < 4:
                continue
            list_type = self.data[payload:payload + 4]
            if list_type == b"pdta":
                for child_tag, child_payload, child_end in _riff_chunks(
                    self.data, payload + 4, end
                ):
                    pdta[child_tag] = self.data[child_payload:child_end]
            elif list_type == b"sdta":
                for child_tag, child_payload, child_end in _riff_chunks(
                    self.data, payload + 4, end
                ):
                    if child_tag == b"smpl":
                        if sample_data_offset is not None:
                            raise FormatError(f"SoundFont has duplicate smpl chunks: {path}")
                        sample_data_offset = child_payload
                        sample_data_length = child_end - child_payload
        required = {b"phdr", b"pbag", b"pgen", b"inst", b"ibag", b"igen", b"shdr"}
        if not required.issubset(pdta):
            raise FormatError(f"SoundFont pdta tables are incomplete: {path}")
        if sample_data_offset is None or sample_data_length is None or sample_data_length % 2:
            raise FormatError(f"SoundFont sample PCM chunk is missing or malformed: {path}")
        self.sample_data_offset = sample_data_offset
        self.sample_data_length = sample_data_length
        self.sample_frame_count = sample_data_length // 2
        self.sample_pcm_sha256 = hashlib.sha256(
            self.data[sample_data_offset:sample_data_offset + sample_data_length]
        ).hexdigest()
        self.presets = self._parse_presets(pdta[b"phdr"])
        self.pbags = self._parse_bags(pdta[b"pbag"])
        self.pgens = self._parse_generators(pdta[b"pgen"])
        self.instruments = self._parse_instruments(pdta[b"inst"])
        self.ibags = self._parse_bags(pdta[b"ibag"])
        self.igens = self._parse_generators(pdta[b"igen"])
        self.samples = self._parse_samples(pdta[b"shdr"])
        if any(
            sample.end > self.sample_frame_count
            for sample in self.samples[:-1]
        ):
            raise FormatError(f"SoundFont sample header exceeds smpl PCM: {path}")

    @staticmethod
    def _parse_presets(data: bytes) -> list[_PresetHeader]:
        if len(data) % 38:
            raise FormatError("SoundFont phdr size is invalid")
        values = []
        for position in range(0, len(data), 38):
            name, preset, bank, bag = struct.unpack_from("<20sHHH", data, position)
            values.append(_PresetHeader(_name(name), preset, bank, bag))
        if not values or values[-1].name != "EOP":
            raise FormatError("SoundFont terminal EOP preset is missing")
        return values

    @staticmethod
    def _parse_instruments(data: bytes) -> list[_InstrumentHeader]:
        if len(data) % 22:
            raise FormatError("SoundFont inst size is invalid")
        values = []
        for position in range(0, len(data), 22):
            name, bag = struct.unpack_from("<20sH", data, position)
            values.append(_InstrumentHeader(_name(name), bag))
        if not values or values[-1].name != "EOI":
            raise FormatError("SoundFont terminal EOI instrument is missing")
        return values

    @staticmethod
    def _parse_bags(data: bytes) -> list[tuple[int, int]]:
        if len(data) % 4:
            raise FormatError("SoundFont bag size is invalid")
        return [struct.unpack_from("<HH", data, position) for position in range(0, len(data), 4)]

    @staticmethod
    def _parse_generators(data: bytes) -> list[Generator]:
        if len(data) % 4:
            raise FormatError("SoundFont generator size is invalid")
        values = []
        for position in range(0, len(data), 4):
            operator, unsigned = struct.unpack_from("<HH", data, position)
            signed = struct.unpack_from("<h", data, position + 2)[0]
            values.append(Generator(operator, unsigned, signed))
        return values

    @staticmethod
    def _parse_samples(data: bytes) -> list[SampleHeader]:
        if len(data) % 46:
            raise FormatError("SoundFont shdr size is invalid")
        values = []
        for index, position in enumerate(range(0, len(data), 46)):
            row = struct.unpack_from("<20sIIIIIBbHH", data, position)
            values.append(SampleHeader(
                index=index,
                name=_name(row[0]),
                start=row[1],
                end=row[2],
                loop_start=row[3],
                loop_end=row[4],
                sample_rate=row[5],
                original_pitch=row[6],
                pitch_correction_cents=row[7],
                sample_link=row[8],
                sample_type=row[9],
            ))
        if not values or values[-1].name != "EOS":
            raise FormatError("SoundFont terminal EOS sample is missing")
        return values

    @staticmethod
    def _zone_generators(
        bags: list[tuple[int, int]], generators: list[Generator], bag_index: int
    ) -> list[Generator]:
        if bag_index < 0 or bag_index + 1 >= len(bags):
            raise FormatError(f"SoundFont bag index {bag_index} is invalid")
        start = bags[bag_index][0]
        end = bags[bag_index + 1][0]
        if start > end or end > len(generators):
            raise FormatError("SoundFont generator range is invalid")
        return generators[start:end]

    @staticmethod
    def _matches(generators: list[Generator], key: int, velocity: int) -> bool:
        for generator in generators:
            if generator.operator == 43:
                low, high = generator.range
                if not low <= key <= high:
                    return False
            elif generator.operator == 44:
                low, high = generator.range
                if not low <= velocity <= high:
                    return False
        return True

    @staticmethod
    def _combined(*zones: list[Generator]) -> dict[int, Generator]:
        # Later/local zones override their global parents for singleton
        # generators. Address and tuning offsets are summed separately below.
        result = {}
        for zone in zones:
            for generator in zone:
                result[generator.operator] = generator
        return result

    @staticmethod
    def _sum(zones: tuple[list[Generator], ...], operators: tuple[int, ...]) -> int:
        return sum(
            generator.amount_signed
            for zone in zones
            for generator in zone
            if generator.operator in operators
        )

    def portable_patch(self, encoded_program: int) -> Optional[tuple[int, int]]:
        exact = [
            row for row in self.presets[:-1] if row.preset == encoded_program
        ]
        if exact:
            row = next((value for value in exact if value.bank == 0), exact[0])
            combined = row.bank * 128 + row.preset
            return combined & 0x7F, combined >> 7
        preset_number = encoded_program & 0x7F
        bank = encoded_program >> 7
        if any(
            row.preset == preset_number and row.bank == bank
            for row in self.presets[:-1]
        ):
            return preset_number, bank
        return None

    def resolve(self, encoded_program: int, key: int, velocity: int) -> list[ResolvedSample]:
        preset_number = encoded_program & 0x7F
        bank = encoded_program >> 7
        portable_patch = self.portable_patch(encoded_program)
        # Caesar preserved the CTR CBNK program id directly in phdr.wPreset,
        # including ids above MIDI's 0..127 range. Resolve that lossless form
        # first; the portable-SF2 writer later normalizes it to bank/program.
        matches = [
            (index, row) for index, row in enumerate(self.presets[:-1])
            if row.preset == encoded_program
        ]
        if any(row.bank == 0 for _, row in matches):
            matches = [(index, row) for index, row in matches if row.bank == 0]
        if not matches:
            matches = [
                (index, row) for index, row in enumerate(self.presets[:-1])
                if row.preset == preset_number and row.bank == bank
            ]
        resolved = []
        for preset_index, preset in matches:
            preset_bag_end = self.presets[preset_index + 1].bag_index
            preset_global: list[Generator] = []
            for pbag in range(preset.bag_index, preset_bag_end):
                pzone = self._zone_generators(self.pbags, self.pgens, pbag)
                instrument_generators = [row for row in pzone if row.operator == 41]
                if not instrument_generators:
                    preset_global = pzone
                    continue
                if not self._matches(preset_global + pzone, key, velocity):
                    continue
                instrument_index = instrument_generators[-1].amount_unsigned
                if instrument_index + 1 >= len(self.instruments):
                    raise FormatError("SoundFont instrument index is invalid")
                instrument = self.instruments[instrument_index]
                instrument_end = self.instruments[instrument_index + 1].bag_index
                instrument_global: list[Generator] = []
                for ibag in range(instrument.bag_index, instrument_end):
                    izone = self._zone_generators(self.ibags, self.igens, ibag)
                    sample_generators = [row for row in izone if row.operator == 53]
                    if not sample_generators:
                        instrument_global = izone
                        continue
                    zones = (preset_global, pzone, instrument_global, izone)
                    if not self._matches([row for zone in zones for row in zone], key, velocity):
                        continue
                    merged = self._combined(*zones)
                    sample_index = sample_generators[-1].amount_unsigned
                    if sample_index >= len(self.samples) - 1:
                        raise FormatError("SoundFont sample index is invalid")
                    sample = self.samples[sample_index]
                    start = sample.start + self._sum(zones, (0,)) + self._sum(zones, (4,)) * 32768
                    end = sample.end + self._sum(zones, (1,)) + self._sum(zones, (12,)) * 32768
                    loop_start = sample.loop_start + self._sum(zones, (2,)) + self._sum(zones, (45,)) * 32768
                    loop_end = sample.loop_end + self._sum(zones, (3,)) + self._sum(zones, (50,)) * 32768
                    if not 0 <= start < end or sample.sample_rate <= 0:
                        raise FormatError("SoundFont resolved sample extent is invalid")
                    root = merged.get(58)
                    root_key = (
                        root.amount_unsigned & 0xFF
                        if root is not None and (root.amount_unsigned & 0xFF) <= 127
                        else sample.original_pitch
                    )
                    coarse = self._sum(zones, (51,))
                    fine = self._sum(zones, (52,))
                    scale = merged.get(56)
                    scale_cents = 100 if scale is None else scale.amount_signed
                    cents = (
                        (key - root_key) * scale_cents
                        + coarse * 100
                        + fine
                        - sample.pitch_correction_cents
                    )
                    ratio = 2.0 ** (cents / 1200.0)
                    duration = (end - start) / sample.sample_rate / ratio
                    mode = merged.get(54)
                    sample_mode = 0 if mode is None else mode.amount_unsigned
                    exclusive = merged.get(57)
                    loops = (sample_mode & 0x3) in (1, 3) and start <= loop_start < loop_end <= end
                    loop_start_seconds = (
                        (loop_start - start) / sample.sample_rate / ratio if loops else None
                    )
                    loop_end_seconds = (
                        (loop_end - start) / sample.sample_rate / ratio if loops else None
                    )
                    resolved.append(ResolvedSample(
                        preset=(preset_number if portable_patch is None else portable_patch[0]),
                        bank=(bank if portable_patch is None else portable_patch[1]),
                        key=key,
                        velocity=velocity,
                        instrument_index=instrument_index,
                        sample_index=sample_index,
                        sample_name=sample.name,
                        sample_link=sample.sample_link,
                        sample_type=sample.sample_type,
                        start_frame=start,
                        end_frame=end,
                        loop_start_frame=loop_start,
                        loop_end_frame=loop_end,
                        sample_rate=sample.sample_rate,
                        root_key=root_key,
                        coarse_tune_semitones=coarse,
                        fine_tune_cents=fine,
                        pitch_correction_cents=sample.pitch_correction_cents,
                        pan_units=self._sum(zones, (17,)),
                        initial_attenuation_centibels=self._sum(zones, (48,)),
                        exclusive_class=(
                            0 if exclusive is None else exclusive.amount_unsigned
                        ),
                        playback_ratio=ratio,
                        duration_seconds=duration,
                        loop_start_seconds=loop_start_seconds,
                        loop_end_seconds=loop_end_seconds,
                        sample_mode=sample_mode,
                        loops=loops,
                    ))
        return resolved


def write_portable_soundfont(source: Path, output: Path) -> dict:
    """Normalize Caesar's >127 preset ids into MIDI bank/program fields.

    CTR CBNK program ids are 16-bit. Caesar stored them losslessly in SF2's
    ``wPreset`` even when they exceeded the MIDI limit. MIDI encodes the same
    value as ``bank * 128 + program``; this mechanical rewrite makes the SF2
    selectable by AVAudioUnitSampler/FluidSynth without touching samples,
    instruments, zones or generators.
    """

    data = bytearray(source.read_bytes())
    if len(data) < 12 or data[:4] != b"RIFF" or data[8:12] != b"sfbk":
        raise FormatError(f"invalid SoundFont RIFF header: {source}")
    phdr_range = None
    for tag, payload, end in _riff_chunks(data, 12, len(data)):
        if tag != b"LIST" or end - payload < 4 or data[payload:payload + 4] != b"pdta":
            continue
        for child_tag, child_payload, child_end in _riff_chunks(data, payload + 4, end):
            if child_tag == b"phdr":
                phdr_range = (child_payload, child_end)
    if phdr_range is None or (phdr_range[1] - phdr_range[0]) % 38:
        raise FormatError(f"SoundFont phdr is missing/invalid: {source}")
    rows = (phdr_range[1] - phdr_range[0]) // 38
    normalized = 0
    identities = set()
    mappings = []
    for index in range(rows - 1):
        position = phdr_range[0] + index * 38
        original_preset, original_bank = struct.unpack_from("<HH", data, position + 20)
        encoded = original_bank * 128 + original_preset
        preset = encoded & 0x7F
        bank = encoded >> 7
        identity = (bank, preset)
        if identity in identities:
            raise FormatError(
                f"normalizing SF2 creates duplicate bank/program {identity}: {source}"
            )
        identities.add(identity)
        struct.pack_into("<HH", data, position + 20, preset, bank)
        if (preset, bank) != (original_preset, original_bank):
            normalized += 1
            mappings.append({
                "encoded_program": encoded,
                "original_preset": original_preset,
                "original_bank": original_bank,
                "portable_preset": preset,
                "portable_bank": bank,
            })
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_bytes(data)
    # Parse the result as an independent structural validation.
    SoundFont(output)
    return {
        "source": str(source),
        "output": str(output),
        "preset_count": rows - 1,
        "normalized_preset_count": normalized,
        "mappings": mappings,
    }


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--normalize-output", type=Path)
    parser.add_argument("soundfont", type=Path)
    parser.add_argument("program", type=int, nargs="?")
    parser.add_argument("key", type=int, nargs="?")
    parser.add_argument("--velocity", type=int, default=127)
    args = parser.parse_args(argv)
    if args.normalize_output:
        print(json.dumps(
            write_portable_soundfont(args.soundfont, args.normalize_output), indent=2
        ))
        return 0
    if args.program is None or args.key is None:
        parser.error("program and key are required unless --normalize-output is used")
    font = SoundFont(args.soundfont)
    values = font.resolve(args.program, args.key, args.velocity)
    print(json.dumps([asdict(row) for row in values], indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
