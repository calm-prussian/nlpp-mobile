#!/usr/bin/env python3
"""Extract selected LovePlus+ voice entries and decode them to PCM WAV.

The bank contains headerless 46-byte/18.4 kb/s Siren14 packets.  Each packet
is stored as 23 little-endian 16-bit words; the game's bit reader consumes the
most-significant bit of each word first, so the two bytes in every word must
be exchanged before using FFmpeg's byte-oriented bit reader.

This is not the Microsoft Siren WAV variant: it has no two-bit mode header or
per-frame CRC.  Use the bundled LovePlus-patched FFmpeg, or build FFmpeg with
the companion ``ffmpeg-loveplus-siren.patch`` file.
"""

from __future__ import annotations

import argparse
import os
import struct
import subprocess
import tempfile
import wave
from dataclasses import dataclass
from pathlib import Path


DEFAULT_FFMPEG = Path(__file__).with_name("ffmpeg-loveplus-macos-arm64")


@dataclass(frozen=True)
class VoiceParameters:
    words_per_frame: int
    bandwidth_mode: int
    channels: int
    base_sample_rate_khz: int

    @property
    def frame_bytes(self) -> int:
        return self.words_per_frame * 2

    @property
    def bit_rate(self) -> int:
        return self.words_per_frame * 800

    @property
    def bandwidth(self) -> int:
        return 7000 << self.bandwidth_mode

    @property
    def sample_rate(self) -> int:
        return self.base_sample_rate_khz * 1000 << self.bandwidth_mode

    @property
    def samples_per_frame(self) -> int:
        return 320 << self.bandwidth_mode


@dataclass(frozen=True)
class VoiceEntry:
    voice_id: int
    offset: int
    size: int


def parse_ids(value: str) -> list[int]:
    result: set[int] = set()
    for part in value.split(","):
        part = part.strip()
        if not part:
            continue
        if "-" in part:
            start_text, end_text = part.split("-", 1)
            start, end = int(start_text), int(end_text)
            if end < start:
                raise argparse.ArgumentTypeError(f"invalid descending range: {part}")
            result.update(range(start, end + 1))
        else:
            result.add(int(part))
    if not result:
        raise argparse.ArgumentTypeError("at least one voice ID is required")
    return sorted(result)


def read_parameters(path: Path) -> VoiceParameters:
    data = path.read_bytes()
    if len(data) != 16:
        raise ValueError(f"expected a 16-byte DPB, got {len(data)} bytes: {path}")

    words_per_frame, bandwidth_mode, channels, base_sample_rate_khz = struct.unpack(
        "<4I", data
    )
    if words_per_frame <= 0 or channels <= 0 or base_sample_rate_khz <= 0:
        raise ValueError(f"invalid DPB values: {struct.unpack('<4I', data)}")
    if bandwidth_mode != 1 or channels != 1 or base_sample_rate_khz != 16:
        raise ValueError(
            "this decoder build requires bandwidth mode 1, mono, and a "
            f"16 kHz base rate; got mode={bandwidth_mode}, channels={channels}, "
            f"base_khz={base_sample_rate_khz}"
        )
    return VoiceParameters(
        words_per_frame, bandwidth_mode, channels, base_sample_rate_khz
    )


def read_index(path: Path, package_size: int) -> list[VoiceEntry]:
    data = path.read_bytes()
    if len(data) % 8:
        raise ValueError(f"index size is not divisible by 8: {path}")

    entries: list[VoiceEntry] = []
    for voice_id, (offset, size) in enumerate(struct.iter_unpack("<II", data)):
        if size == 0:
            if offset != package_size:
                raise ValueError(
                    f"terminator offset {offset} does not match package size {package_size}"
                )
            break
        if offset + size > package_size:
            raise ValueError(f"voice {voice_id} exceeds the package boundary")
        if entries and offset != entries[-1].offset + entries[-1].size:
            raise ValueError(f"voice {voice_id} is not contiguous with the previous entry")
        entries.append(VoiceEntry(voice_id, offset, size))
    else:
        raise ValueError("index does not contain a zero-sized terminator")

    return entries


def _win_subprocess_kwargs() -> dict:
    if os.name != "nt":
        return {"stdin": subprocess.DEVNULL}
    kw: dict = {
        "stdin": subprocess.DEVNULL,
        "creationflags": getattr(subprocess, "CREATE_NO_WINDOW", 0x08000000),
    }
    if hasattr(subprocess, "STARTUPINFO"):
        si = subprocess.STARTUPINFO()
        si.dwFlags |= getattr(subprocess, "STARTF_USESHOWWINDOW", 1)
        si.wShowWindow = getattr(subprocess, "SW_HIDE", 0)
        kw["startupinfo"] = si
    return kw


def decode_entry(
    encoded: bytes,
    output_path: Path,
    params: VoiceParameters,
    ffmpeg: Path,
) -> tuple[int, int]:
    if len(encoded) % params.frame_bytes:
        raise ValueError(
            f"encoded size {len(encoded)} is not divisible by frame size {params.frame_bytes}"
        )
    frame_count = len(encoded) // params.frame_bytes
    expected_samples = frame_count * params.samples_per_frame

    # ARM ldrsh reads little-endian words, while the codec extracts bit 15
    # first.  FFmpeg extracts byte 0 first, so exchange each byte pair.
    decoder_input = bytearray(encoded)
    decoder_input[0::2] = encoded[1::2]
    decoder_input[1::2] = encoded[0::2]

    output_path.parent.mkdir(parents=True, exist_ok=True)
    encoded_path = output_path.with_name(f"{output_path.name}.siren")
    try:
        encoded_path.write_bytes(decoder_input)
        cmd = [
            str(ffmpeg),
            "-nostdin",
            "-y",
            "-hide_banner",
            "-loglevel",
            "error",
            "-f",
            "g722",
            "-raw_packet_size",
            str(params.frame_bytes),
            "-c:a",
            "siren",
            "-i",
            str(encoded_path),
            "-map",
            "0:a:0",
            "-c:a",
            "pcm_s16le",
            str(output_path),
        ]
        last_err = ""
        for attempt in range(3):
            completed = subprocess.run(
                cmd,
                capture_output=True,
                text=True,
                **_win_subprocess_kwargs(),
            )
            if completed.returncode == 0:
                break
            rc_hex = f"0x{completed.returncode & 0xFFFFFFFF:08X}"
            detail = (completed.stderr or completed.stdout or "").strip()
            last_err = f"{detail} (exit {completed.returncode} / {rc_hex})".strip()
            if attempt < 2:
                import time

                time.sleep(0.05 * (attempt + 1))
        else:
            raise RuntimeError(f"FFmpeg failed: {last_err}")
    finally:
        encoded_path.unlink(missing_ok=True)

    with wave.open(str(output_path), "rb") as output:
        actual = (
            output.getnchannels(),
            output.getsampwidth(),
            output.getframerate(),
            output.getnframes(),
        )
    expected = (params.channels, 2, params.sample_rate, expected_samples)
    if actual != expected:
        raise ValueError(f"decoded WAV properties {actual}; expected {expected}")
    return frame_count, expected_samples


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", required=True, type=Path, help="Siren14Voice.spp")
    parser.add_argument("--index", required=True, type=Path, help="Siren14voice.bin")
    parser.add_argument("--params", required=True, type=Path, help="Siren14Voice.dpb")
    parser.add_argument("--ids", required=True, type=parse_ids, help="IDs such as 0,1,2 or 10-15")
    parser.add_argument("--output", required=True, type=Path, help="output directory")
    parser.add_argument(
        "--ffmpeg",
        type=Path,
        default=DEFAULT_FFMPEG,
        help=f"patched FFmpeg executable (default: {DEFAULT_FFMPEG})",
    )
    parser.add_argument("--keep-encoded", action="store_true", help="also save raw .siren entries")
    args = parser.parse_args()

    ffmpeg = args.ffmpeg.expanduser().resolve()
    if not ffmpeg.is_file():
        raise FileNotFoundError(
            f"patched FFmpeg was not found: {ffmpeg}; stock FFmpeg rejects this "
            "LovePlus+ Siren14 profile"
        )

    params = read_parameters(args.params)
    package_size = args.package.stat().st_size
    entries = read_index(args.index, package_size)
    misaligned = [entry.voice_id for entry in entries if entry.size % params.frame_bytes]
    if misaligned:
        preview = ", ".join(map(str, misaligned[:8]))
        raise ValueError(
            f"{len(misaligned)} voice entries are not aligned to "
            f"{params.frame_bytes}-byte frames; first IDs: {preview}"
        )
    args.output.mkdir(parents=True, exist_ok=True)

    rows = ["voice_id\toffset\tencoded_bytes\tframes\tsamples\tduration_seconds\twav"]
    with args.package.open("rb") as package:
        for voice_id in args.ids:
            if not 0 <= voice_id < len(entries):
                raise IndexError(f"voice ID {voice_id} is outside 0..{len(entries) - 1}")
            entry = entries[voice_id]
            package.seek(entry.offset)
            encoded = package.read(entry.size)
            if len(encoded) != entry.size:
                raise EOFError(f"short read for voice {voice_id}")

            stem = f"voice_{voice_id:06d}"
            wav_path = args.output / f"{stem}.wav"
            frames, samples = decode_entry(encoded, wav_path, params, ffmpeg)
            if args.keep_encoded:
                (args.output / f"{stem}.siren").write_bytes(encoded)
            rows.append(
                f"{voice_id}\t{entry.offset}\t{entry.size}\t{frames}\t{samples}\t"
                f"{samples / params.sample_rate:.6f}\t{wav_path.name}"
            )
            print(f"decoded {voice_id}: {wav_path} ({samples / params.sample_rate:.3f}s)")

    (args.output / "manifest.tsv").write_text("\n".join(rows) + "\n", encoding="utf-8")
    print(
        f"bank: {len(entries)} voices; frame={params.frame_bytes} bytes; "
        f"Siren={params.bit_rate} bit/s/{params.bandwidth} Hz bandwidth; "
        f"PCM={params.sample_rate} Hz/{params.channels} channel(s)"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
