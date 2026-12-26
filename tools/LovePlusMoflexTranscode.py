#!/usr/bin/env python3
"""Offline Nintendo 3DS .moflex -> .mp4 transcoder and movie index builder.

Uses the project's bundled ffmpeg-loveplus binary (compiled with mobiclip video
and adpcm_ima_moflex audio decoders) or a compatible system ffmpeg to transcode
3DS .moflex clips (or stage pre-encoded .mp4 files) into `<content_root>/movies/`
with a deterministic `movies/index.json` consumed by `LovePlusMediaVideoPlayerUi`.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import platform
import re
import shutil
import subprocess
import sys
from pathlib import Path
from typing import Any, Sequence

SCHEMA = "loveplus-movies-v1"
MOFLEX_MAGIC = b"\x4c\x32\xab\xac"
DVD_ITEM_COUNT = 6
FIRST_DVD_ITEM = 30

_STEM_PATTERNS: tuple[re.Pattern[str], ...] = (
    re.compile(r"^(?:rgba8_)?dvd[_-]?0*([0-5])$", re.IGNORECASE),
    re.compile(r"^(?:movie|film)[_-]?0*([0-5])$", re.IGNORECASE),
    re.compile(r"^item[_-]?(3[0-5])$", re.IGNORECASE),
)


def _repo_root() -> Path:
    return Path(__file__).resolve().parents[1]


def _platform_bin_tag() -> str:
    sys_name = platform.system().lower()
    arch = platform.machine().lower()
    if sys_name == "darwin":
        return "macos-arm64" if "arm" in arch or "aarch64" in arch else "macos-x64"
    if sys_name == "windows":
        return "win-x64"
    return "linux-x64"


def resolve_ffmpeg(explicit: str | Path | None = None) -> Path | None:
    """Locate an ffmpeg binary preferring bundled ffmpeg-loveplus (with moflex support)."""
    candidates: list[Path] = []
    if explicit:
        candidates.append(Path(explicit))
    bin_dir = _repo_root() / "tools" / "resource_builder" / "bin" / _platform_bin_tag()
    exe_suffix = ".exe" if platform.system().lower() == "windows" else ""
    candidates.append(bin_dir / f"ffmpeg-loveplus{exe_suffix}")
    candidates.append(bin_dir / f"ffmpeg{exe_suffix}")
    which_lp = shutil.which("ffmpeg-loveplus")
    if which_lp:
        candidates.append(Path(which_lp))
    which_ff = shutil.which("ffmpeg")
    if which_ff:
        candidates.append(Path(which_ff))
    for cand in candidates:
        if cand.is_file():
            return cand.resolve()
    return None


def ffmpeg_supports_moflex(ffmpeg_path: Path | None) -> bool:
    if ffmpeg_path is None or not ffmpeg_path.is_file():
        return False
    try:
        proc = subprocess.run(
            [str(ffmpeg_path), "-hide_banner", "-codecs"],
            capture_output=True,
            text=True,
            timeout=10,
            check=False,
        )
        text = (proc.stdout or "") + (proc.stderr or "")
        return "mobiclip" in text.lower()
    except OSError:
        return False


def infer_film_slot(stem: str) -> tuple[str, int | None]:
    """Map an input filename stem to canonical (`dvd_00..dvd_05`, item 30..35) when recognized."""
    cleaned = stem.strip()
    for pat in _STEM_PATTERNS:
        m = pat.match(cleaned)
        if not m:
            continue
        raw = int(m.group(1))
        film_idx = raw - FIRST_DVD_ITEM if raw >= FIRST_DVD_ITEM else raw
        if 0 <= film_idx < DVD_ITEM_COUNT:
            return f"dvd_{film_idx:02d}", FIRST_DVD_ITEM + film_idx
    safe = re.sub(r"[^A-Za-z0-9._-]+", "_", cleaned).strip("_").lower() or "movie_00"
    return safe, None


def is_moflex_file(path: Path) -> bool:
    if not path.is_file():
        return False
    try:
        with path.open("rb") as fp:
            header = fp.read(4)
        return header == MOFLEX_MAGIC or path.suffix.lower() == ".moflex"
    except OSError:
        return False


def discover_movie_sources(inputs: Sequence[Path]) -> list[Path]:
    discovered: list[Path] = []
    seen: set[Path] = set()
    exts = {".moflex", ".mp4", ".m4v"}
    for item in inputs:
        p = Path(item)
        if not p.exists():
            continue
        if p.is_file():
            rp = p.resolve()
            if (p.suffix.lower() in exts or is_moflex_file(p)) and rp not in seen:
                seen.add(rp)
                discovered.append(p)
            continue
        for child in sorted(p.rglob("*")):
            if not child.is_file():
                continue
            if child.suffix.lower() not in exts:
                continue
            rp = child.resolve()
            if rp not in seen:
                seen.add(rp)
                discovered.append(child)
    return discovered


def _sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as fp:
        for chunk in iter(lambda: fp.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def _select_video_encoder(ffmpeg_path: Path) -> list[str]:
    try:
        proc = subprocess.run(
            [str(ffmpeg_path), "-hide_banner", "-encoders"],
            capture_output=True,
            text=True,
            timeout=10,
            check=False,
        )
        encoders = proc.stdout or ""
        if "libx264" in encoders:
            return ["-c:v", "libx264", "-preset", "fast", "-crf", "20"]
        if "h264_videotoolbox" in encoders:
            return ["-c:v", "h264_videotoolbox", "-b:v", "2500k"]
    except OSError:
        pass
    return ["-c:v", "mpeg4", "-q:v", "3"]


def transcode_moflex_to_mp4(
    source: Path,
    destination: Path,
    *,
    ffmpeg_path: Path | None = None,
) -> None:
    ff = ffmpeg_path or resolve_ffmpeg()
    if ff is None:
        raise RuntimeError("未找到可用的 ffmpeg / ffmpeg-loveplus，无法转码 .moflex 影片。")
    destination.parent.mkdir(parents=True, exist_ok=True)
    video_args = _select_video_encoder(ff)
    cmd = [
        str(ff),
        "-hide_banner",
        "-loglevel",
        "error",
        "-y",
        "-i",
        str(source),
        *video_args,
        "-pix_fmt",
        "yuv420p",
        "-c:a",
        "aac",
        "-b:a",
        "128k",
        "-movflags",
        "+faststart",
        str(destination),
    ]
    proc = subprocess.run(cmd, capture_output=True, text=True, check=False)
    if proc.returncode != 0 or not destination.is_file() or destination.stat().st_size == 0:
        detail = (proc.stderr or proc.stdout or "").strip()
        raise RuntimeError(f"转码 {source.name} 失败 (code={proc.returncode}): {detail}")


def build_movies_directory(
    inputs: Sequence[str | Path],
    output_content_root: str | Path,
    *,
    ffmpeg_path: Path | None = None,
    overwrite: bool = True,
) -> dict[str, Any]:
    """Transcode or stage movie files into `<output_content_root>/movies/` and write `index.json`."""
    content_root = Path(output_content_root)
    movies_dir = content_root / "movies"
    movies_dir.mkdir(parents=True, exist_ok=True)

    sources = discover_movie_sources([Path(x) for x in inputs])
    ff = ffmpeg_path or resolve_ffmpeg()
    entries: list[dict[str, Any]] = []
    by_id: dict[str, dict[str, Any]] = {}

    for src in sources:
        logical_id, item_id = infer_film_slot(src.stem)
        target_name = f"{logical_id}.mp4"
        target_path = movies_dir / target_name
        src_ext = src.suffix.lower()

        if target_path.exists() and not overwrite:
            pass
        elif src_ext in {".mp4", ".m4v"} and not is_moflex_file(src):
            if src.resolve() != target_path.resolve():
                shutil.copy2(src, target_path)
        else:
            transcode_moflex_to_mp4(src, target_path, ffmpeg_path=ff)

        record: dict[str, Any] = {
            "id": logical_id,
            "item": item_id,
            "file": target_name,
            "source_format": "moflex" if src_ext == ".moflex" else src_ext.lstrip("."),
            "bytes": target_path.stat().st_size,
            "sha256": _sha256_file(target_path),
        }
        by_id[logical_id] = record

    for key in sorted(by_id.keys()):
        entries.append(by_id[key])

    index_doc: dict[str, Any] = {
        "schema": SCHEMA,
        "count": len(entries),
        "entries": entries,
    }
    index_path = movies_dir / "index.json"
    index_path.write_text(json.dumps(index_doc, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return index_doc


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Transcode 3DS .moflex films to .mp4 and build movies/index.json.")
    parser.add_argument("--input", "-i", action="append", required=True, help="Input .moflex/.mp4 file or directory.")
    parser.add_argument("--output", "-o", required=True, help="Target content root directory (writes movies/ under it).")
    parser.add_argument("--ffmpeg", default=None, help="Optional explicit ffmpeg / ffmpeg-loveplus path.")
    parser.add_argument("--no-overwrite", action="store_true", help="Keep existing transcoded .mp4 files.")
    args = parser.parse_args(argv)

    ff = resolve_ffmpeg(args.ffmpeg)
    doc = build_movies_directory(
        args.input,
        args.output,
        ffmpeg_path=ff,
        overwrite=not args.no_overwrite,
    )
    print(f"Built movies/index.json with {doc['count']} entry/entries.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
