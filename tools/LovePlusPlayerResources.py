#!/usr/bin/env python3
"""Zero-Unity player and developer resource rebuild, assembly, and optimization pipeline.

Supports:
  - --group voice-wav      : Legacy exact Japanese Rev.00 CCI -> WAV group rebuild.
  - --group voice-vorbis   : Streaming CCI/CIA (+ optional patch) Siren14 -> Vorbis64 .lpar (zero 18 GiB WAV peak).
  - --group rom-direct     : Pack original 3DS ROM assets into rom/rom-index.json + .lpar shards.
  - --inspect-rom          : Verify decrypted CCI/CIA (+ optional LayeredFS/ROM patch) without full extraction.
  - --assemble             : Merge rom-dir + optional green extra-dir + optional hd-dir into a pure manifest-verified
                             resource/ tree directly packable by tools/LovePlusPlayerPack.py.
  - --optimize-candidate   : Produce a Phase 4 Android/iOS delivery candidate (pruned + compressed model/animation packs)
                             with updated catalog.json and manifest.json ready for packing or phone sync.
"""
from __future__ import annotations

import argparse
import concurrent.futures
import hashlib
import io
import json
import os
import re
import shutil
import subprocess
import tempfile
import wave
from pathlib import Path
from typing import Callable

from tools.LovePlusAssetPaths import ROOT
from tools.LovePlusPackCompress import compress_animation_pack, compress_model_pack
from tools.LovePlusPlayerPack import SCHEMA as PACK_SCHEMA, content_identity, safe_path, validate_manifest
from tools.LovePlusRomDirectPack import pack_rom_direct, verify_rom_direct
from tools.LovePlusRomImage import RomImage
from tools.SirenVoiceSampleExtractor import DEFAULT_FFMPEG, decode_entry, read_index, read_parameters

# Absolute byte ranges of the three RomFS Plus/Sound members in this exact
# unencrypted CTR-P-BLPJ dump. The full-image digest binds the layout.
CCI_SHA256 = "2d1f0e994ce9b8923f7e615ccd6660de6eb9f6acf9d417351dfdb3644ba8e627"
VOICE_INDEX = (746181632, 741240)     # Siren14voice.bin
VOICE_PARAMETERS = (746922880, 16)    # Siren14Voice.dpb
VOICE_BANK = (746922896, 687534906)   # Siren14Voice.spp

ROMFS_VOICE_INDEX = "Plus/Sound/Siren14voice.bin"
ROMFS_VOICE_PARAMS = "Plus/Sound/Siren14Voice.dpb"
ROMFS_VOICE_BANK = "Plus/Sound/Siren14Voice.spp"
DEFAULT_VOICE_SHARD_BYTES = 512 * 1024 * 1024


def _sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def rebuild_voice_wav(rom: Path, manifest: dict, output: Path, decoder: Path) -> int:
    """Legacy exact Japanese Rev.00 CCI -> WAV group rebuild."""
    validate_manifest(manifest)
    records = [r for r in manifest["files"] if r["path"].startswith("audio/voice/wav/")]
    if not records:
        raise ValueError("This manifest has no voice-wav records")
    if output.exists() or output.is_symlink():
        raise ValueError("Choose a new output folder for the rebuilt resources")
    if not decoder.is_file():
        raise ValueError("The LovePlus Siren14 FFmpeg decoder is required; pass --decoder")
    output.parent.mkdir(parents=True, exist_ok=True)
    with rom.open("rb") as image, tempfile.TemporaryDirectory(dir=output.parent) as temporary:
        digest = hashlib.sha256()
        for block in iter(lambda: image.read(1024 * 1024), b""):
            digest.update(block)
        if digest.hexdigest() != CCI_SHA256:
            raise ValueError("Unsupported CCI digest for the Japanese CTR-P-BLPJ voice recipe")
        work = Path(temporary)
        for filename, (offset, size) in (("index", VOICE_INDEX), ("parameters", VOICE_PARAMETERS)):
            image.seek(offset)
            (work / filename).write_bytes(image.read(size))
        entries = read_index(work / "index", VOICE_BANK[1])
        params = read_parameters(work / "parameters")
        stage = work / "resource"
        for record in records:
            path = Path(record["path"])
            match = re.fullmatch(r"voice_([0-9]{6})\.wav", path.name)
            if not match or int(match[1]) >= len(entries):
                raise ValueError(f"Unknown voice ID in {path}")
            entry = entries[int(match[1])]
            image.seek(VOICE_BANK[0] + entry.offset)
            wav = stage / path
            wav.parent.mkdir(parents=True, exist_ok=True)
            decode_entry(image.read(entry.size), wav, params, decoder.resolve())
            if wav.stat().st_size != record["size"] or hashlib.sha256(wav.read_bytes()).hexdigest() != record["sha256"]:
                raise ValueError(f"Rebuilt WAV differs from release: {path}. Check the decoder version.")
        stage.rename(output)
    return len(records)


def resolve_siren_decoder(explicit: Path | None = None) -> Path:
    """Resolve the LovePlus Siren14-patched FFmpeg binary across macOS, Windows, and Linux."""
    if explicit is not None and explicit.is_file():
        return explicit
    import platform as _plat

    sys_name = _plat.system().lower()
    os_tag = {"darwin": "macos", "windows": "windows", "linux": "linux"}.get(sys_name, sys_name)
    mach = _plat.machine().lower()
    arch_tag = {"arm64": "arm64", "aarch64": "arm64", "x86_64": "x64", "amd64": "x64"}.get(mach, mach)
    exe_suffix = ".exe" if os_tag == "windows" else ""
    tools_dir = Path(__file__).resolve().parent
    candidates = [
        tools_dir / "bin" / f"{os_tag}-{arch_tag}" / f"ffmpeg-loveplus{exe_suffix}",
        tools_dir / f"ffmpeg-loveplus-{os_tag}-{arch_tag}{exe_suffix}",
        DEFAULT_FFMPEG,
    ]
    for cand in candidates:
        if cand.is_file():
            return cand
    return explicit if explicit is not None else DEFAULT_FFMPEG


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


def _detect_vorbis_encoder(oggenc: str = "oggenc", *, prefer_ffmpeg: bool = False) -> tuple[str, str]:
    """Return Vorbis encoder tuple: ('oggenc'|'ffmpeg-libvorbis'|'ffmpeg-vorbis', path).

    When `prefer_ffmpeg=True` (cross-platform deterministic Resource Builder mode),
    ignores host-specific `oggenc` binaries so macOS and Windows always use the
    identical bundled FFmpeg + static libvorbis pipeline.
    """
    if not prefer_ffmpeg:
        oggenc_bin = shutil.which(oggenc)
        if oggenc_bin is not None:
            return "oggenc", oggenc_bin
    ffmpeg_bin = shutil.which("ffmpeg")
    if ffmpeg_bin is not None:
        probe = subprocess.run(
            [ffmpeg_bin, "-nostdin", "-hide_banner", "-encoders"],
            capture_output=True,
            text=True,
            **_win_no_window_kwargs(),
        )
        if "libvorbis" in (probe.stdout or ""):
            return "ffmpeg-libvorbis", ffmpeg_bin
        return "ffmpeg-vorbis", ffmpeg_bin
    if prefer_ffmpeg:
        oggenc_bin = shutil.which(oggenc)
        if oggenc_bin is not None:
            return "oggenc", oggenc_bin
    raise ValueError(f"Required Vorbis encoder not found on PATH: install '{oggenc}' (vorbis-tools) or 'ffmpeg'")


def rebuild_voice_vorbis(
    rom: Path,
    output: Path,
    decoder: Path,
    *,
    patch: Path | None = None,
    limit: int | None = None,
    workers: int = 4,
    shard_bytes: int = DEFAULT_VOICE_SHARD_BYTES,
    oggenc: str = "oggenc",
    prefer_ffmpeg: bool = False,
    on_progress: Callable[[int, int], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
    checkpoint_dir: Path | None = None,
) -> dict:
    """Stream Siren14 voices from any decrypted CCI/CIA directly into Vorbis 64 .lpar shards.

    Each voice is decoded to a temporary WAV, immediately encoded to Vorbis64 (using
    bundled ffmpeg libvorbis with deterministic serial_offset = id + 1, or oggenc when
    prefer_ffmpeg is False), and the temporary WAV is deleted right away (avoiding the
    18 GiB WAV peak).

    When `checkpoint_dir` is supplied, completed shards and open-shard byte offsets are persisted
    atomically so an interrupted build resumes seamlessly with byte-identical output.
    """
    if output.exists() or output.is_symlink():
        raise ValueError("Choose a new output folder for rebuilt Vorbis voices")
    decoder = resolve_siren_decoder(decoder)
    if not decoder.is_file():
        raise ValueError(
            "The LovePlus Siren14 FFmpeg decoder is required; pass --decoder or place "
            "ffmpeg-loveplus-<os>-<arch> next to the tool scripts"
        )
    encoder_kind, encoder_bin = _detect_vorbis_encoder(oggenc, prefer_ffmpeg=prefer_ffmpeg)

    output.parent.mkdir(parents=True, exist_ok=True)
    with RomImage(rom, patch) as img, tempfile.TemporaryDirectory(dir=output.parent) as tmp_root:
        work = Path(tmp_root)
        idx_path = work / "Siren14voice.bin"
        dpb_path = work / "Siren14Voice.dpb"
        idx_path.write_bytes(img.read_romfs_bytes(ROMFS_VOICE_INDEX))
        dpb_path.write_bytes(img.read_romfs_bytes(ROMFS_VOICE_PARAMS))
        bank_size = img.romfs_size(ROMFS_VOICE_BANK)
        entries = read_index(idx_path, bank_size)
        params = read_parameters(dpb_path)

        selected = list(enumerate(entries))
        if limit is not None:
            selected = selected[:limit]

        # Extract raw Siren14 payloads sequentially from the single ROM stream, then decode+encode in parallel.
        def convert_one(item: tuple[int, bytes]) -> tuple[str, bytes, int, int, int]:
            vid, raw_siren = item
            local_wav = work / f"v_{vid:06d}.wav"
            local_ogg = work / f"v_{vid:06d}.ogg"
            try:
                decode_entry(raw_siren, local_wav, params, decoder.resolve())
                with wave.open(str(local_wav), "rb") as w:
                    frames, channels, rate = w.getnframes(), w.getnchannels(), w.getframerate()
                    if w.getsampwidth() != 2:
                        raise ValueError(f"Expected PCM16 WAV for voice {vid:06d}")
                if encoder_kind == "oggenc":
                    subprocess.run(
                        [encoder_bin, "-Q", "-b", "64", "-s", str(vid + 1), "-o", str(local_ogg), str(local_wav)],
                        check=True,
                        capture_output=True,
                        **_win_no_window_kwargs(),
                    )
                elif encoder_kind == "ffmpeg-libvorbis":
                    subprocess.run(
                        [
                            encoder_bin,
                            "-nostdin",
                            "-y",
                            "-hide_banner",
                            "-loglevel",
                            "error",
                            "-i",
                            str(local_wav),
                            "-c:a",
                            "libvorbis",
                            "-b:a",
                            "64k",
                            "-fflags",
                            "+bitexact",
                            "-flags:a",
                            "+bitexact",
                            "-serial_offset",
                            str(vid + 1),
                            str(local_ogg),
                        ],
                        check=True,
                        capture_output=True,
                        **_win_no_window_kwargs(),
                    )
                else:
                    subprocess.run(
                        [encoder_bin, "-nostdin", "-y", "-hide_banner", "-loglevel", "error", "-i", str(local_wav), "-ac", "2", "-c:a", "vorbis", "-strict", "experimental", "-b:a", "64k", str(local_ogg)],
                        check=True,
                        capture_output=True,
                        **_win_no_window_kwargs(),
                    )
                ogg_bytes = local_ogg.read_bytes()
                return f"{vid:06d}", ogg_bytes, frames, channels, rate
            finally:
                local_wav.unlink(missing_ok=True)
                local_ogg.unlink(missing_ok=True)

        if checkpoint_dir is not None:
            checkpoint_dir.mkdir(parents=True, exist_ok=True)
            stage = checkpoint_dir / "stage"
            ckpt_file: Path | None = checkpoint_dir / "voice_checkpoint.json"
        else:
            stage = work / "stage"
            ckpt_file = None
        voice_dir = stage / "audio/voice/all"
        voice_dir.mkdir(parents=True, exist_ok=True)

        packs: list[dict] = []
        index_entries: list[dict] = []
        pack_stream = None
        pack_name = ""
        pack_size = 0
        pack_count = 0
        pack_hasher = None
        total_ogg_bytes = 0
        total_selected = len(selected)
        resume_start = 0

        # Attempt to restore prior voice checkpoint if available and valid
        if ckpt_file is not None and ckpt_file.is_file():
            try:
                ckpt = json.loads(ckpt_file.read_text(encoding="utf-8"))
                next_idx = int(ckpt.get("nextIndex", -1))
                saved_entries = ckpt.get("entries", [])
                saved_packs = ckpt.get("completedPacks", [])
                open_pack = ckpt.get("openPack")
                if (
                    ckpt.get("totalSelected") != total_selected
                    or ckpt.get("shardBytes") != shard_bytes
                    or not (0 <= next_idx <= total_selected)
                    or len(saved_entries) != next_idx
                ):
                    raise ValueError("Voice checkpoint parameters mismatch")
                for p_rec in saved_packs:
                    pf = voice_dir / p_rec["name"]
                    if not pf.is_file() or pf.stat().st_size != int(p_rec["length"]):
                        raise ValueError(f"Missing or truncated voice shard: {p_rec['name']}")
                if open_pack is not None:
                    op_name = str(open_pack["name"])
                    op_size = int(open_pack["size"])
                    op_count = int(open_pack["count"])
                    opf = voice_dir / op_name
                    if not opf.is_file() or opf.stat().st_size < op_size:
                        raise ValueError(f"Missing or truncated open voice shard: {op_name}")
                    op_fh = opf.open("r+b")
                    op_fh.truncate(op_size)
                    op_fh.seek(0)
                    op_hash = hashlib.sha256()
                    remaining = op_size
                    while remaining > 0:
                        chunk = op_fh.read(min(1024 * 1024, remaining))
                        if not chunk:
                            break
                        op_hash.update(chunk)
                        remaining -= len(chunk)
                    op_fh.seek(op_size)
                    pack_stream = op_fh
                    pack_name = op_name
                    pack_size = op_size
                    pack_count = op_count
                    pack_hasher = op_hash
                packs = list(saved_packs)
                index_entries = list(saved_entries)
                total_ogg_bytes = sum(int(e["length"]) for e in index_entries)
                resume_start = next_idx
                if on_progress is not None and resume_start > 0:
                    on_progress(resume_start, total_selected)
            except Exception:
                if pack_stream is not None:
                    pack_stream.close()
                    pack_stream = None
                shutil.rmtree(stage, ignore_errors=True)
                ckpt_file.unlink(missing_ok=True)
                voice_dir.mkdir(parents=True, exist_ok=True)
                packs = []
                index_entries = []
                pack_name = ""
                pack_size = 0
                pack_count = 0
                pack_hasher = None
                total_ogg_bytes = 0
                resume_start = 0

        def save_checkpoint() -> None:
            if ckpt_file is None:
                return
            if pack_stream is not None:
                pack_stream.flush()
            doc = {
                "schema": "loveplus-voice-checkpoint-v1",
                "totalSelected": total_selected,
                "shardBytes": shard_bytes,
                "nextIndex": len(index_entries),
                "completedPacks": packs,
                "openPack": (
                    {"name": pack_name, "size": pack_size, "count": pack_count}
                    if pack_stream is not None
                    else None
                ),
                "entries": index_entries,
            }
            tmp_ckpt = ckpt_file.with_suffix(".json.tmp")
            tmp_ckpt.write_text(json.dumps(doc, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
            tmp_ckpt.replace(ckpt_file)

        def close_pack() -> None:
            nonlocal pack_stream, pack_size, pack_count, pack_hasher
            if pack_stream is None:
                return
            pack_stream.close()
            packs.append({
                "name": pack_name,
                "length": pack_size,
                "entry_count": pack_count,
                "sha256": pack_hasher.hexdigest(),
            })
            pack_stream = None
            pack_size = 0
            pack_count = 0
            pack_hasher = None

        batch_size = max(1, workers * 4)
        last_ckpt_count = resume_start
        completed_normally = False
        try:
            with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, workers)) as pool:
                for start in range(resume_start, total_selected, batch_size):
                    if is_cancelled is not None and is_cancelled():
                        raise InterruptedError("构建已取消")
                    batch_slice = selected[start : start + batch_size]
                    raw_items = [
                        (vid, img.read_romfs_slice(ROMFS_VOICE_BANK, e.offset, e.size))
                        for vid, e in batch_slice
                    ]
                    for vid_str, ogg_bytes, frames, channels, rate in pool.map(convert_one, raw_items):
                        if is_cancelled is not None and is_cancelled():
                            raise InterruptedError("构建已取消")
                        if pack_stream is None or (pack_size and pack_size + len(ogg_bytes) > shard_bytes):
                            close_pack()
                            pack_name = f"voice-{len(packs):03d}.lpar"
                            pack_stream = (voice_dir / pack_name).open("wb")
                            pack_hasher = hashlib.sha256()
                        offset = pack_size
                        pack_stream.write(ogg_bytes)
                        pack_hasher.update(ogg_bytes)
                        pack_size += len(ogg_bytes)
                        pack_count += 1
                        total_ogg_bytes += len(ogg_bytes)
                        index_entries.append({
                            "id": vid_str,
                            "path": f"voice_{vid_str}.ogg",
                            "pack": pack_name,
                            "offset": offset,
                            "length": len(ogg_bytes),
                            "sha256": hashlib.sha256(ogg_bytes).hexdigest(),
                            "codec": "vorbis",
                            "frames": frames,
                            "channels": channels,
                            "sampleRate": rate,
                        })
                    if on_progress is not None:
                        on_progress(len(index_entries), total_selected)
                    if ckpt_file is not None and len(index_entries) - last_ckpt_count >= 512:
                        save_checkpoint()
                        last_ckpt_count = len(index_entries)
            completed_normally = True
        except BaseException:
            if ckpt_file is not None and len(index_entries) > 0:
                try:
                    save_checkpoint()
                except Exception:
                    pass
            raise
        finally:
            if completed_normally:
                close_pack()
            elif pack_stream is not None:
                pack_stream.close()
                pack_stream = None

        index_doc = {
            "schema": "loveplus-full-resource-index-v1",
            "kind": "voice",
            "codec": "vorbis",
            "source_root": "logical://romfs/Plus/Sound/Siren14Voice.spp",
            "entry_count": len(index_entries),
            "pack_count": len(packs),
            "total_bytes": total_ogg_bytes,
            "packs": packs,
            "entries": index_entries,
        }
        (voice_dir / "index.json").write_text(
            json.dumps(index_doc, ensure_ascii=False, separators=(",", ":")) + "\n",
            encoding="utf-8",
        )
        if ckpt_file is not None:
            ckpt_file.unlink(missing_ok=True)
        stage.rename(output)

    return {
        "group": "voice-vorbis",
        "voices": len(index_entries),
        "packs": len(packs),
        "totalBytes": total_ogg_bytes,
        "output": str(output),
    }


def _merge_unity_indexes(indexes: list[dict]) -> dict:
    if not indexes:
        raise ValueError("No unity-index.json documents to merge")
    base = indexes[0]
    schema = base.get("schema")
    target = base.get("target")
    unity_version = base.get("unityVersion")
    if schema != "loveplus-unity-index-v1":
        raise ValueError(f"Unsupported unity-index schema: {schema}")
    bundles_by_path: dict[str, dict] = {}
    assets_by_res: dict[str, dict] = {}
    for idx in indexes:
        if idx.get("schema") != schema or idx.get("target") != target:
            raise ValueError(
                f"Incompatible unity-index target/schema: expected {target}/{schema}, got {idx.get('target')}/{idx.get('schema')}"
            )
        for b in idx.get("bundles", []):
            p = safe_path(b["path"])
            if p in bundles_by_path:
                raise ValueError(f"Duplicate bundle across assembled layers: {p}")
            bundles_by_path[p] = b
        for a in idx.get("assets", []):
            r = a["resource"]
            if r in assets_by_res:
                raise ValueError(f"Duplicate Unity logical resource across assembled layers: {r}")
            assets_by_res[r] = a
    return {
        "schema": schema,
        "target": target,
        "unityVersion": unity_version,
        "bundles": [bundles_by_path[k] for k in sorted(bundles_by_path)],
        "assets": [assets_by_res[k] for k in sorted(assets_by_res)],
    }


def _walk_regular_files(layer_root: Path) -> list[tuple[str, Path]]:
    found: list[tuple[str, Path]] = []
    for dirpath, dirnames, filenames in os.walk(layer_root):
        for d in dirnames:
            if (Path(dirpath) / d).is_symlink():
                raise ValueError(f"Unexpected directory symlink in assembly input: {Path(dirpath) / d}")
        for fn in filenames:
            if fn == ".DS_Store":
                continue
            full = Path(dirpath) / fn
            if full.is_symlink() or not full.is_file():
                raise ValueError(f"Expected a regular file in assembly input: {full}")
            rel = safe_path(full.relative_to(layer_root).as_posix())
            if rel == "manifest.json" or rel.startswith("receipt-") or rel == "audio/.loveplus-receipt.json":
                continue
            found.append((rel, full))
    return found


EXTRA_BUNDLE_PREFIXES = (
    "unity/typography-",
    "unity/highdefinition-",
    "unity/yarn-",
    "extra/unity/typography-",
    "extra/unity/highdefinition-",
    "extra/unity/yarn-",
)


def _copy_independent(src: Path, dst: Path, mode: str = "clone") -> None:
    """Copy a file as an independent regular file (APFS CoW clone on macOS, never a symlink or hardlink)."""
    dst.parent.mkdir(parents=True, exist_ok=True)
    if mode == "hardlink":
        try:
            os.link(src, dst)
            return
        except OSError:
            pass
    elif mode == "clone":
        res = subprocess.run(["cp", "-c", str(src), str(dst)], capture_output=True)
        if res.returncode == 0:
            return
    shutil.copy2(src, dst)


def _rewrite_unity_index_prefix(idx: dict, bundle_prefix: str) -> dict:
    """Rewrite bundle paths inside a unity-index.json dict to start with bundle_prefix (e.g. 'extra/')."""
    if not bundle_prefix:
        return idx
    norm_prefix = bundle_prefix.rstrip("/") + "/"
    bundles = []
    for b in idx.get("bundles", []):
        bp = safe_path(b["path"])
        new_bp = bp if bp.startswith(norm_prefix) else norm_prefix + bp
        nb = dict(b)
        nb["path"] = new_bp
        bundles.append(nb)
    assets = []
    for a in idx.get("assets", []):
        bp = safe_path(a["bundle"])
        new_bp = bp if bp.startswith(norm_prefix) else norm_prefix + bp
        na = dict(a)
        na["bundle"] = new_bp
        assets.append(na)
    return {
        "schema": idx.get("schema"),
        "target": idx.get("target"),
        "unityVersion": idx.get("unityVersion"),
        "bundles": bundles,
        "assets": assets,
    }


def _normalize_extra_dest(layer_name: str, rel: str, layout: str) -> str:
    """Normalize loose extra/ and hd/ file paths into canonical extra/ locations.

    Allows users to drop loose images/fonts directly under --extra or --hd without Unity bundles:
      - --hd with Backgrounds/<x>.jpg   -> extra/HighDefinition/Backgrounds/<x>.jpg
      - --hd with EventSprites/<x>.png  -> extra/HighDefinition/EventSprites/<x>.png
      - --hd with UI/<x>.png            -> extra/HighDefinition/UI/<x>.png
      - --extra with Typography/<x>.ttf -> extra/Typography/<x>.ttf
      - --extra with Fonts/<x>.otf      -> extra/Fonts/<x>.otf
      - Canonical HighDefinition/... or LovePlusDemo/... paths are preserved directly under extra/.
    """
    clean = rel[6:] if rel.startswith("extra/") else rel
    if layer_name == "hd":
        if clean.startswith(("Backgrounds/", "EventSprites/", "UI/")):
            clean = f"HighDefinition/{clean}"
    if layout == "split":
        if layer_name == "rom":
            return rel if rel.startswith("rom/") else f"rom/{rel}"
        return f"extra/{clean}"
    return clean


def assemble_resources(
    rom_dir: Path,
    output: Path,
    *,
    version: str,
    platform: str = "android",
    extra_dir: Path | None = None,
    hd_dir: Path | None = None,
    copy_mode: str = "copy",
    layout: str = "split",
) -> dict:
    """Merge locally generated rom_dir + optional extra_dir + optional hd_dir into a pure resource/ directory.

    When layout='split' (default), produces the canonical two-folder delivery tree:
      resource/
        rom/          (100% original 3DS ROM assets + rom/rom-index.json + rom/packs/*.lpar)
        extra/        (loose Typography/*.ttf|.otf, HighDefinition/{Backgrounds,EventSprites,UI}/*, optional yarn bundle)
        manifest.json
    """
    if output.exists() or output.is_symlink():
        raise ValueError(f"Choose a new output directory for assembled resources: {output}")
    if layout not in ("split", "flat"):
        raise ValueError(f"Unsupported assembly layout: {layout}")
    layers: list[tuple[str, Path]] = [("rom", rom_dir.resolve())]
    if extra_dir is not None:
        layers.append(("extra", extra_dir.resolve()))
    if hd_dir is not None:
        layers.append(("hd", hd_dir.resolve()))
    for name, path in layers:
        if not path.is_dir():
            raise ValueError(f"Missing assembly layer '{name}': {path}")

    files_map: dict[str, Path] = {}
    file_owners: dict[str, str] = {}
    unity_indexes: list[dict] = []
    rom_supplements: list[tuple[Path, Path]] = []  # (lpar_path, index_json_path)
    loose_supplements: list[Path] = []  # rom-loose-supplement.zip paths
    layer_counts: dict[str, int] = {}

    for layer_name, layer_root in layers:
        count = 0
        supp_idx_p: Path | None = None
        supp_lpar_p: Path | None = None
        for rel, full in _walk_regular_files(layer_root):
            if rel in ("unity-index.json", "extra/unity-index.json"):
                idx_doc = json.loads(full.read_text(encoding="utf-8"))
                if layout == "split":
                    idx_doc = _rewrite_unity_index_prefix(idx_doc, "extra")
                unity_indexes.append(idx_doc)
                continue
            if layer_name != "rom" and rel in ("rom-supplement-index.json", "extra/rom-supplement-index.json"):
                supp_idx_p = full
                continue
            if layer_name != "rom" and rel in ("rom-supplement.lpar", "extra/rom-supplement.lpar"):
                supp_lpar_p = full
                continue
            if layer_name != "rom" and rel in ("rom-loose-supplement.zip", "extra/rom-loose-supplement.zip"):
                loose_supplements.append(full)
                continue
            dest_rel = _normalize_extra_dest(layer_name, rel, layout)
            if dest_rel in files_map:
                # Allow user --hd layer to cleanly override files from --extra (e.g. custom HD UI/BG/CG).
                if layer_name == "hd" and file_owners.get(dest_rel) == "extra":
                    files_map[dest_rel] = full
                    file_owners[dest_rel] = layer_name
                    count += 1
                    continue
                raise ValueError(f"File collision across layers ({layer_name}): {dest_rel}")
            files_map[dest_rel] = full
            file_owners[dest_rel] = layer_name
            count += 1
        if supp_idx_p is not None and supp_lpar_p is not None:
            rom_supplements.append((supp_lpar_p, supp_idx_p))
        layer_counts[layer_name] = count

    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as tmp_root:
        stage = Path(tmp_root) / "resource"
        stage.mkdir(parents=True, exist_ok=True)
        staged_files: dict[str, Path] = {}
        for rel, src in sorted(files_map.items()):
            dst = stage / rel
            _copy_independent(src, dst, copy_mode)
            staged_files[rel] = dst

        if unity_indexes:
            merged = _merge_unity_indexes(unity_indexes)
            # Verify every referenced bundle exists in staged_files
            for b in merged["bundles"]:
                bp = b["path"]
                if bp not in staged_files:
                    raise ValueError(f"Merged unity-index.json references missing bundle: {bp}")
            idx_rel = "extra/unity-index.json" if layout == "split" else "unity-index.json"
            idx_path = stage / idx_rel
            idx_path.parent.mkdir(parents=True, exist_ok=True)
            idx_path.write_text(json.dumps(merged, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
            staged_files[idx_rel] = idx_path

        if loose_supplements:
            import zipfile

            for lz_path in loose_supplements:
                with zipfile.ZipFile(lz_path, "r") as zf:
                    for member in zf.namelist():
                        norm = safe_path(member)
                        dest_rel = norm if (layout != "split" or norm.startswith("rom/")) else f"rom/{norm}"
                        if dest_rel in staged_files:
                            continue
                        dst = stage / dest_rel
                        dst.parent.mkdir(parents=True, exist_ok=True)
                        dst.write_bytes(zf.read(member))
                        staged_files[dest_rel] = dst

            # Align rebuilt random_source/soundfonts/*.sf2 filenames to random_audio_runtime_contract_v1.json
            contract_rel = "rom/audio/streaming/LovePlusAudio/random_source/random_audio_runtime_contract_v1.json"
            report_rel = "rom/audio/rom_audio_rebuild_report.json"
            if contract_rel in staged_files and report_rel in staged_files:
                c_doc = json.loads(staged_files[contract_rel].read_text(encoding="utf-8"))
                r_doc = json.loads(staged_files[report_rel].read_text(encoding="utf-8"))
                local_by_key = {
                    (row["archive"], int(row["sound_index_zero_based"])): row["soundfont_sha256"]
                    for row in r_doc.get("randomRows", [])
                }
                sf2_dir_rel = "rom/audio/streaming/LovePlusAudio/random_source/soundfonts"
                for crow in c_doc.get("rows", []):
                    key = (crow["archive"], int(crow["sound_index_zero_based"]))
                    local_sha = local_by_key.get(key)
                    target_sha = crow.get("soundfont_sha256")
                    if not local_sha or not target_sha or local_sha == target_sha:
                        continue
                    src_rel = f"{sf2_dir_rel}/{local_sha}.sf2"
                    dst_rel = f"{sf2_dir_rel}/{target_sha}.sf2"
                    if src_rel in staged_files and dst_rel not in staged_files:
                        dst_p = stage / dst_rel
                        _copy_independent(staged_files[src_rel], dst_p, copy_mode)
                        staged_files[dst_rel] = dst_p

        if "rom/rom-index.json" in staged_files:
            if rom_supplements:
                rom_idx_path = staged_files["rom/rom-index.json"]
                rom_idx = json.loads(rom_idx_path.read_text(encoding="utf-8"))
                existing_rids = {e["resource"] for e in rom_idx.get("entries", [])}
                packs_list = list(rom_idx.get("packs", []))
                entries_list = list(rom_idx.get("entries", []))
                for s_i, (supp_lpar_p, supp_idx_p) in enumerate(rom_supplements):
                    supp_doc = json.loads(supp_idx_p.read_text(encoding="utf-8"))
                    pack_rel = f"rom/packs/extra-supplement-{s_i:03d}.lpar"
                    pack_dst = stage / pack_rel
                    _copy_independent(supp_lpar_p, pack_dst, copy_mode)
                    staged_files[pack_rel] = pack_dst
                    packs_list.append({
                        "path": pack_rel,
                        "size": pack_dst.stat().st_size,
                        "sha256": _sha256_file(pack_dst),
                    })
                    for se in supp_doc.get("entries", []):
                        if se["resource"] not in existing_rids:
                            ne = dict(se)
                            ne["pack"] = pack_rel
                            entries_list.append(ne)
                            existing_rids.add(se["resource"])
                rom_idx["packs"] = sorted(packs_list, key=lambda r: r["path"])
                rom_idx["entries"] = sorted(entries_list, key=lambda r: r["resource"])
                rom_idx_path.write_text(
                    json.dumps(rom_idx, ensure_ascii=False, separators=(",", ":")) + "\n",
                    encoding="utf-8",
                )
            verify_rom_direct(stage)

        records = []
        total_bytes = 0
        for rel in sorted(staged_files):
            p = staged_files[rel]
            sz = p.stat().st_size
            total_bytes += sz
            records.append({"path": rel, "size": sz, "sha256": _sha256_file(p)})
        manifest = {
            "schema": PACK_SCHEMA,
            "runtimeVersion": 3,
            "platform": platform,
            "contentVersion": version,
            "group": "all",
            "requiredGroups": ["all"],
            "totalBytes": total_bytes,
            "contentId": content_identity(version, records),
            "files": records,
        }
        validate_manifest(manifest)
        (stage / "manifest.json").write_text(
            json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
        )
        stage.rename(output)

    return {
        "output": str(output),
        "layout": layout,
        "version": version,
        "platform": platform,
        "contentId": manifest["contentId"],
        "fileCount": len(manifest["files"]),
        "totalBytes": manifest["totalBytes"],
        "layerCounts": layer_counts,
        "hasUnityIndex": bool(unity_indexes),
        "hasRomDirect": (output / "rom/rom-index.json").is_file(),
    }


def split_flat_to_rom_extra(
    source_dir: Path,
    output_dir: Path,
    *,
    version: str,
    platform: str = "android",
    rom_direct_root: Path | None = None,
    copy_mode: str = "clone",
    root: Path = ROOT,
) -> dict:
    """Convert a flat delivery resource/ directory into the canonical rom/ + extra/ + manifest.json layout.

    - All 16 old ROM Unity AssetBundles are DROPPED and replaced by rom/rom-index.json + rom/packs/*.lpar.
    - Only purely non-ROM extra bundles (typography-*, highdefinition-*, yarn-*) move to extra/unity/.
    - All ROM runtime data (catalog.json, audio/voice, images/all, models, performance, scenarios, streaming, etc.)
      moves to rom/.
    - Every output file is an independent regular file (zero symlinks, zero external hardlinks).
    """
    source_dir = source_dir.resolve()
    if output_dir.exists() or output_dir.is_symlink():
        raise ValueError(f"Choose a new output directory: {output_dir}")
    unity_index_path = source_dir / "unity-index.json"
    if not unity_index_path.is_file():
        raise ValueError(f"Expected flat resource directory containing unity-index.json: {source_dir}")
    unity_index = json.loads(unity_index_path.read_text(encoding="utf-8"))

    extra_bundles = []
    extra_bundle_paths: set[str] = set()
    dropped_rom_bundles: list[str] = []
    for b in unity_index.get("bundles", []):
        bp = safe_path(b["path"])
        if any(bp.startswith(p) for p in EXTRA_BUNDLE_PREFIXES):
            nb = dict(b)
            nb["path"] = bp if bp.startswith("extra/") else f"extra/{bp}"
            extra_bundles.append(nb)
            extra_bundle_paths.add(bp)
        else:
            dropped_rom_bundles.append(bp)

    extra_assets = []
    for a in unity_index.get("assets", []):
        bp = safe_path(a["bundle"])
        if bp in extra_bundle_paths:
            na = dict(a)
            na["bundle"] = bp if bp.startswith("extra/") else f"extra/{bp}"
            extra_assets.append(na)

    output_dir.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output_dir.parent) as tmp_root:
        stage = Path(tmp_root) / "resource"
        stage.mkdir(parents=True, exist_ok=True)
        staged_files: dict[str, Path] = {}

        # 1) Copy/clone all non-bundle ROM runtime files into stage/rom/ and extra bundles into stage/extra/
        for rel, src in _walk_regular_files(source_dir):
            if rel == "unity-index.json":
                continue
            if rel in dropped_rom_bundles:
                continue
            if rel in extra_bundle_paths:
                dest_rel = rel if rel.startswith("extra/") else f"extra/{rel}"
            else:
                dest_rel = rel if rel.startswith("rom/") else f"rom/{rel}"
            dst = stage / dest_rel
            _copy_independent(src, dst, copy_mode)
            staged_files[dest_rel] = dst

        # 2) Write extra/unity-index.json (ONLY non-ROM extra bundles)
        extra_index_doc = {
            "schema": unity_index["schema"],
            "target": unity_index["target"],
            "unityVersion": unity_index["unityVersion"],
            "bundles": sorted(extra_bundles, key=lambda r: r["path"]),
            "assets": sorted(extra_assets, key=lambda r: r["resource"]),
        }
        extra_index_path = stage / "extra/unity-index.json"
        extra_index_path.parent.mkdir(parents=True, exist_ok=True)
        extra_index_path.write_text(
            json.dumps(extra_index_doc, ensure_ascii=False, separators=(",", ":")) + "\n",
            encoding="utf-8",
        )
        staged_files["extra/unity-index.json"] = extra_index_path

        # 3) Install rom/rom-index.json + rom/packs/*.lpar
        if rom_direct_root is not None and (rom_direct_root / "rom/rom-index.json").is_file():
            for rel, src in _walk_regular_files(rom_direct_root / "rom"):
                dest_rel = f"rom/{rel}"
                if dest_rel in staged_files:
                    raise ValueError(f"ROM direct file collides with existing rom/ path: {dest_rel}")
                dst = stage / dest_rel
                _copy_independent(src, dst, copy_mode)
                staged_files[dest_rel] = dst
        else:
            pack_rom_direct(stage, root=root)
            for rel, src in _walk_regular_files(stage / "rom"):
                dest_rel = f"rom/{rel}"
                staged_files[dest_rel] = src

        verify_rom_direct(stage)

        # 4) Build & validate runtime v3 manifest.json covering every file in rom/ + extra/
        from tools.LovePlusOfflineRelease import build_manifest

        manifest = build_manifest(staged_files, version, platform, requirements_root=root)
        validate_manifest(manifest)
        (stage / "manifest.json").write_text(
            json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
        )
        stage.rename(output_dir)

    rom_bytes = sum(r["size"] for r in manifest["files"] if r["path"].startswith("rom/"))
    extra_bytes = sum(r["size"] for r in manifest["files"] if r["path"].startswith("extra/"))
    rom_files = sum(1 for r in manifest["files"] if r["path"].startswith("rom/"))
    extra_files = sum(1 for r in manifest["files"] if r["path"].startswith("extra/"))
    return {
        "output": str(output_dir),
        "version": version,
        "platform": platform,
        "contentId": manifest["contentId"],
        "fileCount": len(manifest["files"]),
        "totalBytes": manifest["totalBytes"],
        "romFiles": rom_files,
        "romBytes": rom_bytes,
        "extraFiles": extra_files,
        "extraBytes": extra_bytes,
        "extraBundles": len(extra_bundles),
        "droppedRomBundles": dropped_rom_bundles,
    }


def finalize_resource_manifest(
    resource_dir: Path,
    *,
    version: str,
    platform: str = "android",
    root: Path = ROOT,
) -> dict:
    """Scan an existing resource/ directory (rom/ + optional extra/), verify integrity, and write manifest.json."""
    resource_dir = resource_dir.resolve()
    if not resource_dir.is_dir():
        raise ValueError(f"Resource directory not found: {resource_dir}")
    files_map = dict(_walk_regular_files(resource_dir))
    if "rom/rom-index.json" in files_map:
        verify_rom_direct(resource_dir)
    from tools.LovePlusOfflineRelease import build_manifest

    manifest = build_manifest(files_map, version, platform, requirements_root=root)
    validate_manifest(manifest)
    (resource_dir / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    return {
        "resource": str(resource_dir),
        "version": version,
        "platform": platform,
        "contentId": manifest["contentId"],
        "fileCount": len(manifest["files"]),
        "totalBytes": manifest["totalBytes"],
    }


def optimize_delivery_candidate(
    source_dir: Path,
    output_dir: Path,
    *,
    version: str,
    platform: str = "android",
    compress_packs: bool = True,
) -> dict:
    """Produce a verified Phase 4 optimized Android/iOS delivery tree from a Phase 1 pruned candidate.

    Compresses model-assets.pack and loveplus_animations.lpap per-entry (updating catalog.json and
    manifest.json hashes/sizes) while preserving every other file via hardlink/copy.
    """
    source_dir = source_dir.resolve()
    if output_dir.exists() or output_dir.is_symlink():
        raise ValueError(f"Choose a new output directory: {output_dir}")
    manifest_src = json.loads((source_dir / "manifest.json").read_text(encoding="utf-8"))
    validate_manifest(manifest_src)

    output_dir.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output_dir.parent) as tmp_root:
        stage = Path(tmp_root) / "resource"
        stage.mkdir(parents=True, exist_ok=True)

        skip_copy = set()
        model_pack_rel = "models/runtime/all/model-assets.pack"
        model_cat_rel = "models/runtime/all/catalog.json"
        anim_pack_rel = "performance/all/loveplus_animations.lpap"
        if compress_packs:
            if (source_dir / model_pack_rel).is_file() and (source_dir / model_cat_rel).is_file():
                skip_copy.update({model_pack_rel, model_cat_rel})
            if (source_dir / anim_pack_rel).is_file():
                skip_copy.add(anim_pack_rel)
        if (source_dir / "catalog.json").is_file():
            skip_copy.add("catalog.json")

        staged_files: dict[str, Path] = {}
        for rec in manifest_src["files"]:
            rel = safe_path(rec["path"])
            if rel in skip_copy:
                continue
            src = source_dir / rel
            dst = stage / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            try:
                os.link(src, dst)
            except OSError:
                shutil.copy2(src, dst)
            staged_files[rel] = dst

        compression_reports: list[dict] = []
        if model_pack_rel in skip_copy:
            m_rep = compress_model_pack(
                source_dir / model_pack_rel,
                source_dir / model_cat_rel,
                stage / model_pack_rel,
                stage / model_cat_rel,
            )
            compression_reports.append(m_rep)
            staged_files[model_pack_rel] = stage / model_pack_rel
            staged_files[model_cat_rel] = stage / model_cat_rel

        if anim_pack_rel in skip_copy:
            a_rep = compress_animation_pack(
                source_dir / anim_pack_rel,
                stage / anim_pack_rel,
            )
            compression_reports.append(a_rep)
            staged_files[anim_pack_rel] = stage / anim_pack_rel

        # Update catalog.json file sizes & SHA-256 digests for recompressed entries
        if (source_dir / "catalog.json").is_file():
            cat_doc = json.loads((source_dir / "catalog.json").read_text(encoding="utf-8"))
            cat_doc["contentVersion"] = version
            for pkg in cat_doc.get("packages", []):
                for f in pkg.get("files", []):
                    p = f.get("path")
                    if p in (model_pack_rel, model_cat_rel, anim_pack_rel) and p in staged_files:
                        f["size"] = staged_files[p].stat().st_size
                        f["sha256"] = _sha256_file(staged_files[p])
            cat_dst = stage / "catalog.json"
            cat_dst.write_text(json.dumps(cat_doc, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            staged_files["catalog.json"] = cat_dst

        from tools.LovePlusOfflineRelease import build_manifest

        manifest_new = build_manifest(staged_files, version, platform)
        validate_manifest(manifest_new)
        (stage / "manifest.json").write_text(
            json.dumps(manifest_new, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
        )
        stage.rename(output_dir)

    return {
        "sourceBytes": manifest_src["totalBytes"],
        "outputBytes": manifest_new["totalBytes"],
        "savedBytes": manifest_src["totalBytes"] - manifest_new["totalBytes"],
        "fileCount": len(manifest_new["files"]),
        "contentId": manifest_new["contentId"],
        "version": version,
        "platform": platform,
        "output": str(output_dir),
        "compressionReports": compression_reports,
    }


def main(argv: list[str] | None = None) -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument(
        "--group",
        choices=[
            "voice-wav",
            "voice-vorbis",
            "audio-bgm",
            "scenarios-data",
            "models-anim",
            "ui-backgrounds",
            "rom-direct",
            "rom-direct-rom",
        ],
    )
    mode.add_argument("--inspect-rom", action="store_true")
    mode.add_argument("--rebuild-rom", action="store_true")
    mode.add_argument("--reconcile-rom", action="store_true")
    mode.add_argument("--assemble", action="store_true")
    mode.add_argument("--optimize-candidate", action="store_true")
    mode.add_argument("--split-rom-extra", action="store_true")
    mode.add_argument("--finalize-manifest", action="store_true")

    parser.add_argument("--rom", type=Path)
    parser.add_argument("--patch", type=Path)
    parser.add_argument("--manifest", type=Path)
    parser.add_argument("--output", type=Path)
    parser.add_argument("--baseline", type=Path)
    parser.add_argument("--groups", help="Comma-separated subset of groups for --rebuild-rom")
    parser.add_argument("--decoder", type=Path, default=DEFAULT_FFMPEG)
    parser.add_argument("--limit", type=int)
    parser.add_argument("--workers", type=int, default=4)

    parser.add_argument("--rom-dir", type=Path)
    parser.add_argument("--rom-direct-root", type=Path)
    parser.add_argument("--extra-dir", type=Path)
    parser.add_argument("--hd-dir", type=Path)
    parser.add_argument("--source", type=Path)
    parser.add_argument("--version", default="1.0.330")
    parser.add_argument("--platform", choices=["android", "ios"], default="android")
    parser.add_argument("--copy-mode", choices=["copy", "clone", "hardlink"], default="copy")
    parser.add_argument("--layout", choices=["split", "flat"], default="split")

    args = parser.parse_args(argv)
    try:
        if args.inspect_rom:
            if not args.rom:
                raise ValueError("--inspect-rom requires --rom")
            with RomImage(args.rom, args.patch) as img:
                print(json.dumps(img.summary(), ensure_ascii=False, indent=2))
            return

        if args.group == "voice-wav":
            if not args.rom or not args.manifest or not args.output:
                raise ValueError("--group voice-wav requires --rom, --manifest, and --output")
            count = rebuild_voice_wav(
                args.rom, json.loads(args.manifest.read_text(encoding="utf-8")), args.output, args.decoder
            )
            print(f"Rebuilt {count} voice WAV files in {args.output}. This is a partial resource tree.")
            return

        if args.group == "voice-vorbis":
            if not args.rom or not args.output:
                raise ValueError("--group voice-vorbis requires --rom and --output")
            report = rebuild_voice_vorbis(
                args.rom,
                args.output,
                args.decoder,
                patch=args.patch,
                limit=args.limit,
                workers=args.workers,
            )
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return

        if args.group in ("audio-bgm", "scenarios-data", "models-anim", "ui-backgrounds"):
            if not args.rom or not args.output:
                raise ValueError(f"--group {args.group} requires --rom and --output")
            from tools import LovePlusRomRebuild as rom_rebuild
            if args.group == "audio-bgm":
                report = rom_rebuild.rebuild_audio_bgm(
                    args.rom, args.output, patch=args.patch, limit=args.limit, workers=args.workers
                )
            elif args.group == "scenarios-data":
                report = rom_rebuild.rebuild_scenarios_data(
                    args.rom, args.output, patch=args.patch, limit=args.limit
                )
            elif args.group == "models-anim":
                report = rom_rebuild.rebuild_models_anim(
                    args.rom, args.output, patch=args.patch, limit=args.limit, workers=args.workers
                )
            else:
                report = rom_rebuild.rebuild_ui_backgrounds(
                    args.rom, args.output, patch=args.patch, limit=args.limit, workers=args.workers
                )
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return

        if args.rebuild_rom:
            if not args.rom or not args.output:
                raise ValueError("--rebuild-rom requires --rom and --output")
            from tools import LovePlusRomRebuild as rom_rebuild
            selected_groups = (
                tuple(g.strip() for g in args.groups.split(",") if g.strip())
                if args.groups
                else rom_rebuild.ALL_GROUPS
            )
            report = rom_rebuild.rebuild_rom_all(
                args.rom,
                args.output,
                patch=args.patch,
                decoder=args.decoder,
                groups=selected_groups,
                limit=args.limit,
                workers=args.workers,
                version=args.version,
            )
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return

        if args.reconcile_rom:
            if not args.source or not args.baseline:
                raise ValueError("--reconcile-rom requires --source and --baseline")
            from tools import LovePlusRomRebuild as rom_rebuild
            report = rom_rebuild.reconcile_rom_against_baseline(args.source, args.baseline)
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return

        if args.group == "rom-direct-rom":
            if not args.rom or not args.output:
                raise ValueError("--group rom-direct-rom requires --rom and --output")
            from tools.LovePlusRomDirectRecipe import execute_recipe
            report = execute_recipe(
                args.rom,
                args.output,
                patch=args.patch,
                decoder=args.decoder,
                limit=args.limit,
                workers=args.workers,
            )
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return

        if args.group == "rom-direct":
            if not args.output:
                raise ValueError("--group rom-direct requires --output")
            report = pack_rom_direct(args.output, root=ROOT)
            verify_rom_direct(args.output)
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return

        if args.assemble:
            if not args.rom_dir or not args.output:
                raise ValueError("--assemble requires --rom-dir and --output")
            report = assemble_resources(
                args.rom_dir,
                args.output,
                version=args.version,
                platform=args.platform,
                extra_dir=args.extra_dir,
                hd_dir=args.hd_dir,
                copy_mode=args.copy_mode,
                layout=args.layout,
            )
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return

        if args.split_rom_extra:
            if not args.source or not args.output:
                raise ValueError("--split-rom-extra requires --source and --output")
            report = split_flat_to_rom_extra(
                args.source,
                args.output,
                version=args.version,
                platform=args.platform,
                rom_direct_root=args.rom_direct_root,
                copy_mode=args.copy_mode,
            )
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return

        if args.finalize_manifest:
            if not args.source:
                raise ValueError("--finalize-manifest requires --source")
            report = finalize_resource_manifest(
                args.source,
                version=args.version,
                platform=args.platform,
            )
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return

        if args.optimize_candidate:
            if not args.source or not args.output:
                raise ValueError("--optimize-candidate requires --source and --output")
            report = optimize_delivery_candidate(
                args.source,
                args.output,
                version=args.version,
                platform=args.platform,
            )
            print(json.dumps(report, ensure_ascii=False, indent=2))
            return
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()
