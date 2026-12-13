#!/usr/bin/env python3
"""Decode a LovePlus+ Siren14 voice bank to individual PCM WAV files.

By default every indexed voice is exported.  Outputs are sharded into ranges
such as ``000000-000999/voice_000123.wav`` so a single directory does not have
to contain more than 1,000 files.  Existing WAV files are validated and
skipped, which makes an interrupted export safe to resume.

Each worker reuses one temporary encoded-input path.  Each voice is still
decoded in a fresh process because the game resets Siren decoder state between
entries; concatenating entries into one codec stream would change the first
samples of subsequent voices.
"""

from __future__ import annotations

import argparse
import csv
import json
import os
import subprocess
import tempfile
import threading
import time
import wave
from concurrent.futures import ThreadPoolExecutor, as_completed
from dataclasses import dataclass, field
from datetime import datetime, timezone
from pathlib import Path
from typing import Iterable

from SirenVoiceSampleExtractor import (
    DEFAULT_FFMPEG,
    VoiceEntry,
    VoiceParameters,
    parse_ids,
    read_index,
    read_parameters,
)


# These 79 source frames contain invalid Siren codewords.  The patched decoder
# preserves their 20 ms duration with its previous-frame/zero error-concealment
# path.  Keeping the exact positions in the export metadata makes that repair
# explicit to downstream tooling.
KNOWN_CONCEALED_FRAMES: dict[int, tuple[int, ...]] = {
    34313: (30, 56),
    39628: (23, 24, 25, 26, 27, 28, 30, 31, 32, 33, 34, 35, 36, 37, 42, 43, 46, 51, 52, 53, 54, 55, 56, 57, 58),
    40957: (8,),
    47052: (18, 19),
    62510: (92,),
    67568: (37, 40),
    73524: (27, 29, 30, 31, 34, 35, 36, 38),
    74123: (12, 15, 16, 17, 20, 21, 22, 23, 27, 28, 29),
    74136: (11, 13, 14, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32),
    77563: (278, 279, 280, 281, 282, 283, 284, 286, 287, 288, 289),
}


@dataclass
class Progress:
    total: int
    started_at: float = field(default_factory=time.monotonic)
    decoded: int = 0
    existing: int = 0
    failed: int = 0
    _completed: int = 0
    _last_report: float = field(default_factory=time.monotonic)
    _lock: threading.Lock = field(default_factory=threading.Lock)
    _report_step: int = field(init=False)
    _next_report: int = field(init=False)

    def __post_init__(self) -> None:
        # About 100 percentage updates for a full bank, aligned with the
        # 25-entry work chunks; small selections still report at completion.
        self._report_step = max(250, ((self.total // 100 + 24) // 25) * 25)
        self._next_report = self._report_step

    def record_many(self, results: list[tuple[int, str, str]]) -> None:
        with self._lock:
            for _, status, _ in results:
                self._completed += 1
                if status == "decoded":
                    self.decoded += 1
                elif status == "existing":
                    self.existing += 1
                else:
                    self.failed += 1

            now = time.monotonic()
            if (
                self._completed == self.total
                or self._completed >= self._next_report
                or now - self._last_report >= 5.0
            ):
                elapsed = max(now - self.started_at, 0.001)
                rate = self._completed / elapsed
                remaining = (self.total - self._completed) / rate if rate else 0.0
                print(
                    f"progress {self._completed:,}/{self.total:,} "
                    f"({self._completed / self.total:.1%}); "
                    f"decoded={self.decoded:,}, existing={self.existing:,}, "
                    f"failed={self.failed:,}; {rate:.1f} voices/s, "
                    f"ETA={remaining / 60:.1f} min",
                    flush=True,
                )
                self._last_report = now
                while self._next_report <= self._completed:
                    self._next_report += self._report_step


def chunked(values: list[int], size: int) -> Iterable[list[int]]:
    for start in range(0, len(values), size):
        yield values[start : start + size]


def output_path_for(
    output_root: Path,
    voice_id: int,
    voice_count: int,
    shard_size: int,
) -> Path:
    shard_start = voice_id // shard_size * shard_size
    shard_end = min(shard_start + shard_size - 1, voice_count - 1)
    shard = f"{shard_start:06d}-{shard_end:06d}"
    return output_root / shard / f"voice_{voice_id:06d}.wav"


def expected_wav_properties(
    entry: VoiceEntry,
    params: VoiceParameters,
) -> tuple[int, int, int, int]:
    frames = entry.size // params.frame_bytes
    samples = frames * params.samples_per_frame
    return params.channels, 2, params.sample_rate, samples


def inspect_wav(path: Path) -> tuple[int, int, int, int]:
    with wave.open(str(path), "rb") as wav:
        return (
            wav.getnchannels(),
            wav.getsampwidth(),
            wav.getframerate(),
            wav.getnframes(),
        )


def is_valid_wav(
    path: Path,
    entry: VoiceEntry,
    params: VoiceParameters,
) -> bool:
    if not path.is_file():
        return False
    try:
        return inspect_wav(path) == expected_wav_properties(entry, params)
    except (EOFError, OSError, wave.Error):
        return False


def swap_word_bytes(encoded: bytes) -> bytes:
    """Convert little-endian 16-bit Siren words to FFmpeg byte order."""

    swapped = bytearray(len(encoded))
    swapped[0::2] = encoded[1::2]
    swapped[1::2] = encoded[0::2]
    return bytes(swapped)


def decode_one(
    package_fd: int,
    entry: VoiceEntry,
    output_path: Path,
    params: VoiceParameters,
    ffmpeg: Path,
    overwrite: bool,
    temp_root: Path,
) -> tuple[int, str, str]:
    if not overwrite and is_valid_wav(output_path, entry, params):
        return entry.voice_id, "existing", ""

    output_path.parent.mkdir(parents=True, exist_ok=True)
    temp_path = output_path.with_name(
        f".{output_path.stem}.{os.getpid()}.{threading.get_ident()}.part.wav"
    )
    encoded_path = temp_root / f"worker-{threading.get_ident()}.siren"
    try:
        encoded = os.pread(package_fd, entry.size, entry.offset)
        if len(encoded) != entry.size:
            raise EOFError(
                f"short package read at {entry.offset}: {len(encoded)} != {entry.size}"
            )

        encoded_path.write_bytes(swap_word_bytes(encoded))
        completed = subprocess.run(
            [
                str(ffmpeg),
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
                "-threads",
                "1",
                "-c:a",
                "pcm_s16le",
                str(temp_path),
            ],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.PIPE,
        )
        if completed.returncode:
            stderr = completed.stderr.decode("utf-8", errors="replace").strip()
            raise RuntimeError(f"FFmpeg exited {completed.returncode}: {stderr}")

        actual = inspect_wav(temp_path)
        expected = expected_wav_properties(entry, params)
        if actual != expected:
            raise ValueError(f"decoded WAV properties {actual}; expected {expected}")
        os.replace(temp_path, output_path)
        return entry.voice_id, "decoded", ""
    except Exception as exc:  # keep the batch running and report every failed ID
        try:
            temp_path.unlink(missing_ok=True)
        except OSError:
            pass
        return entry.voice_id, "failed", f"{type(exc).__name__}: {exc}"


def decode_chunk(
    package_fd: int,
    ids: list[int],
    entries: list[VoiceEntry],
    output_root: Path,
    params: VoiceParameters,
    ffmpeg: Path,
    overwrite: bool,
    shard_size: int,
    temp_root: Path,
) -> list[tuple[int, str, str]]:
    results: list[tuple[int, str, str]] = []
    for voice_id in ids:
        output_path = output_path_for(
            output_root, voice_id, len(entries), shard_size
        )
        results.append(
            decode_one(
                package_fd,
                entries[voice_id],
                output_path,
                params,
                ffmpeg,
                overwrite,
                temp_root,
            )
        )
    return results


def atomic_write_text(path: Path, text: str) -> None:
    temp_path = path.with_name(f".{path.name}.tmp")
    temp_path.write_text(text, encoding="utf-8")
    os.replace(temp_path, path)


def write_manifest(
    path: Path,
    selected_ids: list[int],
    entries: list[VoiceEntry],
    params: VoiceParameters,
    output_root: Path,
    shard_size: int,
    statuses: dict[int, str],
) -> None:
    temp_path = path.with_name(f".{path.name}.tmp")
    with temp_path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream, delimiter="\t", lineterminator="\n")
        writer.writerow(
            [
                "voice_id",
                "offset",
                "encoded_bytes",
                "frames",
                "samples",
                "duration_seconds",
                "wav",
                "concealed_frame_indexes",
                "run_status",
            ]
        )
        for voice_id in selected_ids:
            entry = entries[voice_id]
            frames = entry.size // params.frame_bytes
            samples = frames * params.samples_per_frame
            wav_path = output_path_for(
                output_root, voice_id, len(entries), shard_size
            )
            writer.writerow(
                [
                    voice_id,
                    entry.offset,
                    entry.size,
                    frames,
                    samples,
                    f"{samples / params.sample_rate:.6f}",
                    wav_path.relative_to(output_root).as_posix(),
                    ",".join(map(str, KNOWN_CONCEALED_FRAMES.get(voice_id, ()))),
                    statuses[voice_id],
                ]
            )
    os.replace(temp_path, path)


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", required=True, type=Path, help="Siren14Voice.spp")
    parser.add_argument("--index", required=True, type=Path, help="Siren14voice.bin")
    parser.add_argument("--params", required=True, type=Path, help="Siren14Voice.dpb")
    parser.add_argument("--output", required=True, type=Path, help="output directory")
    parser.add_argument(
        "--ids",
        type=parse_ids,
        help="optional subset such as 0,1,2 or 10-15; default: entire bank",
    )
    parser.add_argument(
        "--ffmpeg",
        type=Path,
        default=DEFAULT_FFMPEG,
        help=f"patched FFmpeg executable (default: {DEFAULT_FFMPEG})",
    )
    parser.add_argument(
        "--workers",
        type=int,
        default=min(12, os.cpu_count() or 4),
        help="parallel FFmpeg processes (default: min(12, CPU count))",
    )
    parser.add_argument(
        "--shard-size",
        type=int,
        default=1000,
        help="maximum voice IDs per output directory (default: 1000)",
    )
    parser.add_argument(
        "--overwrite",
        action="store_true",
        help="decode valid existing WAV files again instead of resuming",
    )
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    if args.workers <= 0:
        raise ValueError("--workers must be greater than zero")
    if args.shard_size <= 0:
        raise ValueError("--shard-size must be greater than zero")

    ffmpeg = args.ffmpeg.expanduser().resolve()
    if not ffmpeg.is_file() or not os.access(ffmpeg, os.X_OK):
        raise FileNotFoundError(f"patched FFmpeg is missing or not executable: {ffmpeg}")

    package = args.package.expanduser().resolve()
    index = args.index.expanduser().resolve()
    params_path = args.params.expanduser().resolve()
    output_root = args.output.expanduser().resolve()
    output_root.mkdir(parents=True, exist_ok=True)

    params = read_parameters(params_path)
    entries = read_index(index, package.stat().st_size)
    misaligned = [entry.voice_id for entry in entries if entry.size % params.frame_bytes]
    if misaligned:
        raise ValueError(
            f"{len(misaligned)} entries are not aligned to {params.frame_bytes} bytes"
        )

    selected_ids = args.ids if args.ids is not None else list(range(len(entries)))
    invalid = [voice_id for voice_id in selected_ids if not 0 <= voice_id < len(entries)]
    if invalid:
        raise IndexError(
            f"voice IDs outside 0..{len(entries) - 1}: {invalid[:8]}"
        )

    total_frames = sum(entries[voice_id].size for voice_id in selected_ids) // params.frame_bytes
    total_samples = total_frames * params.samples_per_frame
    print(
        f"bank={len(entries):,} voices; selected={len(selected_ids):,}; "
        f"audio={total_samples / params.sample_rate / 3600:.3f} hours; "
        f"PCM payload={total_samples * params.channels * 2 / 1024**3:.3f} GiB; "
        f"workers={args.workers}; output={output_root}",
        flush=True,
    )

    started_wall = datetime.now(timezone.utc)
    started_monotonic = time.monotonic()
    progress = Progress(len(selected_ids))
    statuses: dict[int, str] = {}
    failures: list[tuple[int, str]] = []
    package_fd = os.open(package, os.O_RDONLY)
    try:
        with tempfile.TemporaryDirectory(prefix="loveplus-siren-batch-") as temp_dir:
            temp_root = Path(temp_dir)
            with ThreadPoolExecutor(max_workers=args.workers) as executor:
                futures = [
                    executor.submit(
                        decode_chunk,
                        package_fd,
                        ids,
                        entries,
                        output_root,
                        params,
                        ffmpeg,
                        args.overwrite,
                        args.shard_size,
                        temp_root,
                    )
                    for ids in chunked(selected_ids, 25)
                ]
                for future in as_completed(futures):
                    results = future.result()
                    for voice_id, status, error in results:
                        statuses[voice_id] = status
                        if status == "failed":
                            failures.append((voice_id, error))
                    progress.record_many(results)
    finally:
        os.close(package_fd)

    failures.sort()
    if failures:
        failure_lines = ["voice_id\terror"] + [
            f"{voice_id}\t{error.replace(chr(9), ' ').replace(chr(10), ' ')}"
            for voice_id, error in failures
        ]
        atomic_write_text(
            output_root / "failures.tsv", "\n".join(failure_lines) + "\n"
        )
    else:
        (output_root / "failures.tsv").unlink(missing_ok=True)

    selected_concealment = {
        voice_id: KNOWN_CONCEALED_FRAMES[voice_id]
        for voice_id in selected_ids
        if voice_id in KNOWN_CONCEALED_FRAMES
    }
    concealment_lines = ["voice_id\tconcealed_frame_count\tframe_indexes"] + [
        f"{voice_id}\t{len(frame_indexes)}\t{','.join(map(str, frame_indexes))}"
        for voice_id, frame_indexes in selected_concealment.items()
    ]
    atomic_write_text(
        output_root / "concealed_voice_ids.tsv",
        "\n".join(concealment_lines) + "\n",
    )

    write_manifest(
        output_root / "manifest.tsv",
        selected_ids,
        entries,
        params,
        output_root,
        args.shard_size,
        statuses,
    )

    elapsed = time.monotonic() - started_monotonic
    finished_wall = datetime.now(timezone.utc)
    actual_wav_bytes = sum(
        output_path_for(output_root, voice_id, len(entries), args.shard_size).stat().st_size
        for voice_id in selected_ids
        if statuses.get(voice_id) != "failed"
    )
    summary = {
        "success": not failures,
        "bank_voice_count": len(entries),
        "selected_voice_count": len(selected_ids),
        "decoded_this_run": progress.decoded,
        "valid_existing": progress.existing,
        "failed": progress.failed,
        "concealed_voice_count": len(selected_concealment),
        "concealed_frame_count": sum(map(len, selected_concealment.values())),
        "concealed_voice_ids": list(selected_concealment),
        "sample_rate": params.sample_rate,
        "channels": params.channels,
        "sample_width_bytes": 2,
        "frame_bytes": params.frame_bytes,
        "samples_per_frame": params.samples_per_frame,
        "total_frames": total_frames,
        "total_samples": total_samples,
        "total_duration_seconds": total_samples / params.sample_rate,
        "total_duration_hours": total_samples / params.sample_rate / 3600,
        "actual_wav_bytes": actual_wav_bytes,
        "shard_size": args.shard_size,
        "workers": args.workers,
        "started_utc": started_wall.isoformat(),
        "finished_utc": finished_wall.isoformat(),
        "elapsed_seconds": elapsed,
        "package": str(package),
        "index": str(index),
        "params": str(params_path),
        "ffmpeg": str(ffmpeg),
    }
    atomic_write_text(
        output_root / "summary.json",
        json.dumps(summary, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
    )

    print(
        f"finished in {elapsed / 60:.2f} min: decoded={progress.decoded:,}, "
        f"existing={progress.existing:,}, failed={progress.failed:,}; "
        f"WAV bytes={actual_wav_bytes / 1024**3:.3f} GiB",
        flush=True,
    )
    return 1 if failures else 0


if __name__ == "__main__":
    raise SystemExit(main())
