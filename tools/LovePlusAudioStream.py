#!/usr/bin/env python3
"""Parse BCSTM loop metadata and render LovePlus+ streams for Unity/mobile."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import struct
import subprocess
import threading
import wave
from concurrent.futures import ThreadPoolExecutor, as_completed
from dataclasses import asdict, dataclass
from pathlib import Path
from typing import Optional, Sequence

try:
    from .LovePlusAudioSelectorContract import ARCHIVES, read_csid
    from .LovePlusAudioSequence import read_bcsar_sound_bindings
except ImportError:
    from LovePlusAudioSelectorContract import ARCHIVES, read_csid
    from LovePlusAudioSequence import read_bcsar_sound_bindings


SCHEMA = "loveplus-portable-audio-streams-v1"


class FormatError(ValueError):
    pass


@dataclass(frozen=True)
class BcstmInfo:
    codec: int
    looped: bool
    channels: int
    sample_rate: int
    loop_start_frame: int
    frame_count: int

    @property
    def duration_seconds(self) -> float:
        return self.frame_count / self.sample_rate

    @property
    def loop_start_seconds(self) -> Optional[float]:
        return self.loop_start_frame / self.sample_rate if self.looped else None


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def relative(path: Path, project: Path) -> str:
    try:
        return path.resolve().relative_to(project.resolve()).as_posix()
    except ValueError:
        return str(path.resolve())


def read_bcstm(path: Path) -> BcstmInfo:
    data = path.read_bytes()
    if len(data) < 0x80 or data[:4] != b"CSTM" or data[4:8] != b"\xff\xfe\x40\x00":
        raise FormatError(f"invalid BCSTM header: {path}")
    if struct.unpack_from("<I", data, 12)[0] != len(data):
        raise FormatError(f"BCSTM length differs: {path}")
    chunk_count = struct.unpack_from("<H", data, 16)[0]
    info_offset = None
    position = 20
    for _ in range(chunk_count):
        tag, offset, length = struct.unpack_from("<III", data, position)
        position += 12
        if offset + length > len(data):
            raise FormatError(f"BCSTM chunk exceeds file: {path}")
        if tag == 0x4000:
            info_offset = offset
    if info_offset is None or data[info_offset:info_offset + 4] != b"INFO":
        raise FormatError(f"BCSTM INFO chunk is missing: {path}")
    info_base = info_offset + 8
    if struct.unpack_from("<I", data, info_base)[0] != 0x4100:
        raise FormatError(f"BCSTM stream-info reference differs: {path}")
    stream_info = info_base + struct.unpack_from("<I", data, info_base + 4)[0]
    codec, loop, channels, region_count = data[stream_info:stream_info + 4]
    sample_rate, loop_start, frame_count = struct.unpack_from("<III", data, stream_info + 4)
    if codec != 2 or loop not in (0, 1) or channels not in (1, 2) or region_count != 0:
        raise FormatError(f"unsupported BCSTM stream layout: {path}")
    if sample_rate <= 0 or frame_count <= 0 or loop_start >= frame_count:
        raise FormatError(f"invalid BCSTM sample extent: {path}")
    return BcstmInfo(codec, bool(loop), channels, sample_rate, loop_start, frame_count)


def _win_no_window_kwargs() -> dict:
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


def ffprobe_duration(path: Path) -> float:
    result = subprocess.run(
        ["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", str(path)],
        check=True,
        capture_output=True,
        text=True,
        **_win_no_window_kwargs(),
    )
    return float(result.stdout.strip())


_FFMPEG_LIBVORBIS_LOCK = threading.Lock()
_FFMPEG_LIBVORBIS_CACHE: dict[str, bool] = {}


def ffmpeg_has_libvorbis(ffmpeg_bin: str | None = None) -> bool:
    """Return True if the active ffmpeg binary includes the libvorbis encoder."""
    resolved = ffmpeg_bin or shutil.which("ffmpeg") or "ffmpeg"
    with _FFMPEG_LIBVORBIS_LOCK:
        cached = _FFMPEG_LIBVORBIS_CACHE.get(resolved)
        if cached is not None:
            return cached
    has_lv = False
    try:
        probe = subprocess.run(
            [resolved, "-nostdin", "-hide_banner", "-encoders"],
            capture_output=True,
            text=True,
            check=False,
            **_win_no_window_kwargs(),
        )
        has_lv = "libvorbis" in (probe.stdout or "")
    except Exception:
        has_lv = False
    with _FFMPEG_LIBVORBIS_LOCK:
        _FFMPEG_LIBVORBIS_CACHE[resolved] = has_lv
    return has_lv


def encode_vorbis(
    source: Path,
    output: Path,
    start: float = 0,
    end: Optional[float] = None,
    *,
    serial_offset: int = 1,
) -> None:
    output.parent.mkdir(parents=True, exist_ok=True)
    ffmpeg_bin = shutil.which("ffmpeg") or "ffmpeg"
    command = [ffmpeg_bin, "-nostdin", "-y", "-hide_banner", "-loglevel", "error", "-i", str(source)]
    if start > 0 or end is not None:
        stop = "" if end is None else f":end={end:.9f}"
        command += ["-af", f"atrim=start={start:.9f}{stop},asetpts=PTS-STARTPTS"]
    # Apple's AVAudioPlayer/Unity both accept stereo Vorbis. Prefer Xiph libvorbis
    # with bitexact + deterministic serial_offset for Mac/Windows parity; fall back
    # to FFmpeg's native Vorbis encoder only if libvorbis is absent.
    if ffmpeg_has_libvorbis(ffmpeg_bin):
        command += [
            "-ac", "2",
            "-c:a", "libvorbis",
            "-q:a", "5",
            "-fflags", "+bitexact",
            "-flags:a", "+bitexact",
            "-serial_offset", str(max(1, int(serial_offset))),
            str(output),
        ]
    else:
        command += ["-ac", "2", "-c:a", "vorbis", "-strict", "experimental", "-q:a", "5", str(output)]
    try:
        subprocess.run(command, check=True, capture_output=True, text=True, **_win_no_window_kwargs())
    except subprocess.CalledProcessError as error:
        details = (error.stderr or error.stdout or "ffmpeg failed").strip()
        raise FormatError(f"Vorbis encode failed for {source.name}: {details[-1200:]}") from error


def render_one(project: Path, output_root: Path, row: dict) -> dict:
    source = project / row["decoded_wav"]
    base = output_root / "streams" / row["name"]
    assets = []
    if row["looped"]:
        start = row["loop_start_seconds"]
        if start > 0.0005:
            intro = base.with_suffix(".intro.ogg")
            encode_vorbis(source, intro, 0, start)
            assets.append(("intro", intro))
        loop = base.with_suffix(".loop.ogg")
        encode_vorbis(source, loop, start, row["duration_seconds"])
        assets.append(("loop", loop))
    else:
        one_shot = base.with_suffix(".ogg")
        encode_vorbis(source, one_shot)
        assets.append(("one_shot", one_shot))
    values = []
    for role, path in assets:
        values.append({
            "role": role,
            "path": relative(path, project),
            "bytes": path.stat().st_size,
            "sha256": sha256(path),
            "duration_seconds": ffprobe_duration(path),
        })
    return {
        "archive": row["archive"],
        "sound_index_zero_based": row["sound_index_zero_based"],
        "name": row["name"],
        "renderer": "ffmpeg_vorbis_q5_stereo_from_hash_locked_bcstm_wav",
        "source_bcstm_sha256": row["bcstm_sha256"],
        "source_decoded_wav_sha256": row["decoded_wav_sha256"],
        "assets": values,
    }


def build_rows(project: Path, sound_root: Path, audio_root: Path) -> list[dict]:
    values = []
    for archive, expected in ARCHIVES.items():
        names = read_csid(
            sound_root / f"{archive}.csidbin",
            expected["entry_count"],
            expected["csid_sha256"],
        )
        bindings = read_bcsar_sound_bindings(sound_root / f"{archive}.bcsar")
        if len(bindings) != len(names):
            raise FormatError(f"BCSAR/SDNM row count differs: {archive}")
        for index, name in enumerate(names):
            if not name.startswith("STRM_"):
                continue
            binding = bindings[index]
            if binding.sound_kind != "stream":
                raise FormatError(
                    f"BCSAR row {index} is not a stream: {archive}/{name}"
                )
            bcstm = sound_root / "stream" / f"{name}.bcstm"
            wav = audio_root / "streams" / f"{name}.bcstm.wav"
            if not bcstm.is_file() or not wav.is_file():
                raise FormatError(f"stream source/decoded WAV is missing: {archive}/{name}")
            info = read_bcstm(bcstm)
            with wave.open(str(wav), "rb") as reader:
                if (
                    reader.getnchannels() != info.channels
                    or reader.getframerate() != info.sample_rate
                    or reader.getnframes() != info.frame_count
                    or reader.getsampwidth() != 2
                ):
                    raise FormatError(f"decoded WAV differs from BCSTM metadata: {wav}")
            values.append({
                "archive": archive,
                "sound_index_zero_based": index,
                "name": name,
                "bcsar_file_id": binding.file_id,
                "bcsar_volume": binding.volume,
                "bcstm": relative(bcstm, project),
                "bcstm_sha256": sha256(bcstm),
                "decoded_wav": relative(wav, project),
                "decoded_wav_sha256": sha256(wav),
                **asdict(info),
                "duration_seconds": info.duration_seconds,
                "loop_start_seconds": info.loop_start_seconds,
            })
    if len(values) != 490:
        raise FormatError(f"expected 490 CSID stream rows, got {len(values)}")
    return values


def write_json(path: Path, value: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8") as handle:
        json.dump(value, handle, ensure_ascii=False, indent=2)
        handle.write("\n")


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "render", "validate"))
    parser.add_argument("--project", type=Path, default=Path.cwd())
    parser.add_argument("--sound-root", type=Path, default=Path("extracted/partition0/romfs/Plus/Sound"))
    parser.add_argument("--audio-root", type=Path, default=Path("resource/audio"))
    parser.add_argument("--output-root", type=Path, default=Path("resource/audio/portable"))
    parser.add_argument("--contract", type=Path, default=Path("resource/audio/audio_stream_contract_v1.json"))
    parser.add_argument("--manifest", type=Path, default=Path("resource/audio/audio_stream_render_manifest_v1.json"))
    parser.add_argument("--workers", type=int, default=4)
    args = parser.parse_args(argv)
    project = args.project.resolve()
    rows = build_rows(project, args.sound_root, args.audio_root)
    document = {
        "schema": SCHEMA,
        "stream_count": len(rows),
        "looped_stream_count": sum(row["looped"] for row in rows),
        "rows": rows,
    }
    if args.command == "build":
        write_json(args.contract, document)
        print(f"wrote {args.contract}: streams={len(rows)}, looped={document['looped_stream_count']}")
        return 0
    if args.command == "validate":
        current = json.loads(args.contract.read_text(encoding="utf-8"))
        if current != document:
            raise FormatError(f"{args.contract} is stale")
        print(f"validated {args.contract}")
        return 0
    results = []
    with ThreadPoolExecutor(max_workers=max(1, args.workers)) as executor:
        futures = [executor.submit(render_one, project, args.output_root, row) for row in rows]
        for count, future in enumerate(as_completed(futures), 1):
            results.append(future.result())
            if count % 100 == 0 or count == len(futures):
                print(f"rendered {count}/{len(futures)} streams", flush=True)
    results.sort(key=lambda row: (row["archive"], row["sound_index_zero_based"]))
    assets = [asset for row in results for asset in row["assets"]]
    manifest = {
        "schema": "loveplus-portable-audio-stream-render-v1",
        "source_contract_schema": SCHEMA,
        "rendered_stream_count": len(results),
        "asset_count": len(assets),
        "total_bytes": sum(row["bytes"] for row in assets),
        "streams": results,
    }
    write_json(args.manifest, manifest)
    print(f"wrote {args.manifest}: assets={len(assets)}, bytes={manifest['total_bytes']}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
