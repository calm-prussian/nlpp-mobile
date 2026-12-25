#!/usr/bin/env python3
"""Zero-loss fallback raw ROM archiver & v1.0->v1.1 delta asset extractor.

Packs every remaining untranscoded / raw binary table, script bytecode (NLP_01 / NLP_02 /
common.sobj2 / lp2_scriptsys_funclist.bin), UI layout (.bclyt), UI animation (.bclan),
menu state (.dmst), dictionary (all2_u.bin), non-PACK native img.bin sector blobs, and
all proprietary img.bin data formats (.yaml, .vlbin, .rvbin, .lmb, .cdb, .tmb, .rnskspbin,
.olua, .mobin, .meta, .sealdat, .fsp, .bgp, .btbl, .smat, .mdl, .shbin, etc.) into
compact Deflate-compressed LPAR shards under `rom/raw-archive/`.

Ensures 100% of original 3DS ROM data is preserved in `.lpk` so future client updates
never require players to re-extract or rebuild their ROM resources.
"""
from __future__ import annotations

import hashlib
import json
import shutil
import subprocess
import tempfile
import zlib
from pathlib import Path
from typing import Any, Callable

from tools.LovePlus3dsTextures import decode_bclim, decode_l2mgtex, image_to_png_bytes
from tools.LovePlusAudioSelectorContract import ARCHIVES, read_csid
from tools.LovePlusAudioSequence import read_bcsar_sound_bindings
from tools.LovePlusAudioStream import encode_vorbis, read_bcstm
from tools.LovePlusBcsarExtractor import decode_bcstm
from tools.LovePlusFullResourcePack import build as build_lpar_library
from tools.LovePlusRomDirectPack import LPAR_MAGIC, SHARD_LIMIT_BYTES
from tools.LovePlusRomImage import ImgBinArchive, RomImage, darc_files

RAW_TAIL_SCHEMA = "loveplus-rom-raw-tail-v1"

# Tags in img.bin whose heavy pixel/geometry/motion/container payloads are already unpacked
# into dedicated runtime stores (images/all, backgrounds, models/runtime/all, performance/all, darc/*).
_SKIPPED_HEAVY_IMG_TAGS = frozenset({
    b"TEX ",
    b"JPG ",
    b"L2MG",
    b"SMES",
    b"MOT ",
    b"BONE",
})


def _deflate_raw(payload: bytes, level: int = 6) -> bytes:
    comp = zlib.compressobj(level=level, method=zlib.DEFLATED, wbits=-15)
    return comp.compress(payload) + comp.flush()


def _sha256_bytes(payload: bytes) -> str:
    return hashlib.sha256(payload).hexdigest()


def _is_already_transcoded_heavy_romfs(rel_posix: str) -> bool:
    """Return True only for multi-hundred-MB containers already 100% unpacked in other rom/ groups."""
    if rel_posix in (
        "dummy",
        "img.bin",
        "Image/img.bin",
        "Plus/Sound/Siren14Voice.spp",
        "Plus/Sound/Siren14voice.bin",
        "Plus/Sound/LP2_CTR.bcsar",
    ):
        return True
    if rel_posix.startswith("Plus/Sound/stream/") and rel_posix.lower().endswith(".bcstm"):
        return True
    if rel_posix.startswith("script/bin/") and rel_posix.lower().endswith(".dbin2"):
        return True
    if rel_posix.startswith("script/bin/script/") and rel_posix.lower().endswith(".sbin2"):
        return True
    return False


def export_minigame_layouts_for_group(archive: ImgBinArchive, group: int, output_rom_dir: Path) -> int:
    """Export minigame layouts (.l2rg) and TwinBee stage/map files (.twbdat, .twbpat, decoded Map*.png)."""
    count = 0
    for name, tag, *_ in archive.raw_entries(group):
        lower = name.lower()
        is_l2rg = tag == b"L2RG" and lower.endswith(".l2rg")
        is_twb = tag != b"TEXI" and lower.endswith((".twbdat", ".twbpat"))
        if not (is_l2rg or is_twb):
            continue
        if Path(name).name != name or "\\" in name or "/" in name or ":" in name:
            raise ValueError(f"Invalid minigame layout name: {name!r}")
        data = archive.read(group, name)
        if not data:
            continue
        pkg_dir = output_rom_dir / "ui/minigames" / f"Package_{group:05d}"
        pkg_dir.mkdir(parents=True, exist_ok=True)
        # Always write the raw binary (.l2rg / .twbdat / .twbpat)
        (pkg_dir / name).write_bytes(data)
        count += 1
        # For Map*.twbdat, also emit the decoded PNG alongside the raw file so both readers work seamlessly
        if is_twb and lower.startswith("map") and lower.endswith(".twbdat"):
            png_bytes = image_to_png_bytes(decode_l2mgtex(data))
            (pkg_dir / f"{Path(name).stem}.png").write_bytes(png_bytes)
            count += 1
    return count


def export_all_minigame_layouts(
    rom: Path,
    output_rom_dir: Path,
    *,
    patch: Path | None = None,
    limit: int | None = None,
) -> int:
    """Export all minigame layout/stage assets across img.bin PACKs 93..154."""
    written = 0
    with RomImage(rom, patch) as img:
        base_arc = img.open_img_bin(prefer_patch=False)
        pkgs = [g for g in range(93, min(155, base_arc.package_count))]
        if limit is not None:
            pkgs = pkgs[:limit]
        for g in pkgs:
            written += export_minigame_layouts_for_group(base_arc, g, output_rom_dir)
    return written


def export_unreferenced_bcstm_streams(
    rom: Path,
    output_rom_dir: Path,
    *,
    patch: Path | None = None,
    limit: int | None = None,
    deterministic_cross_platform: bool = True,
    vgmstream: str = "vgmstream-cli",
) -> list[dict[str, Any]]:
    """Transcode any RomFS Plus/Sound/stream/*.bcstm files not referenced by BCSAR CSID STRM_ entries."""
    use_vgmstream = (not deterministic_cross_platform) and (shutil.which(vgmstream) is not None)
    streams_dir = output_rom_dir / "audio/portable/streams"
    streams_dir.mkdir(parents=True, exist_ok=True)
    results: list[dict[str, Any]] = []

    with RomImage(rom, patch) as img, tempfile.TemporaryDirectory(prefix="lp-unref-bcstm-") as tmp:
        work = Path(tmp)
        referenced: set[str] = set()
        for arc_name, expected in ARCHIVES.items():
            csid_rel = f"Plus/Sound/{arc_name}.csidbin"
            bcsar_rel = f"Plus/Sound/{arc_name}.bcsar"
            if not (img.has_romfs_file(csid_rel) and img.has_romfs_file(bcsar_rel)):
                continue
            csid_p = work / f"{arc_name}.csidbin"
            bcsar_p = work / f"{arc_name}.bcsar"
            csid_p.write_bytes(img.read_romfs_bytes(csid_rel))
            bcsar_p.write_bytes(img.read_romfs_bytes(bcsar_rel))
            try:
                names = read_csid(csid_p, expected["entry_count"], expected["csid_sha256"])
                bindings = read_bcsar_sound_bindings(bcsar_p)
                for idx, nm in enumerate(names):
                    if idx < len(bindings) and nm.startswith("STRM_") and bindings[idx].sound_kind == "stream":
                        referenced.add(nm)
            except Exception:
                continue

        all_bcstm = sorted(
            p for p in img.list_romfs_files()
            if p.startswith("Plus/Sound/stream/")
            and p.lower().endswith(".bcstm")
            and not Path(p).name.startswith("._")
        )
        unref = [p for p in all_bcstm if Path(p).stem not in referenced]
        if limit is not None:
            unref = unref[:limit]

        for idx_u, rom_rel in enumerate(unref):
            stem = Path(rom_rel).stem
            raw_bcstm = img.read_romfs_bytes(rom_rel)
            bcstm_file = work / f"{stem}.bcstm"
            wav_file = work / f"{stem}.wav"
            bcstm_file.write_bytes(raw_bcstm)
            info = read_bcstm(bcstm_file)
            if use_vgmstream:
                subprocess.run([vgmstream, "-i", "-o", str(wav_file), str(bcstm_file)], check=True, capture_output=True)
            else:
                wav_file.write_bytes(decode_bcstm(raw_bcstm).to_wav_bytes())

            base = streams_dir / stem
            targets: list[tuple[str, Path, float, float | None]] = []
            if info.looped:
                start_s = info.loop_start_seconds or 0.0
                if start_s > 0.0005:
                    targets.append(("intro", base.with_suffix(".intro.ogg"), 0.0, start_s))
                targets.append(("loop", base.with_suffix(".loop.ogg"), start_s, info.duration_seconds))
            else:
                targets.append(("one_shot", base.with_suffix(".ogg"), 0.0, None))

            assets: list[dict[str, Any]] = []
            for role, dst_p, st_s, end_s in targets:
                tmp_ogg = dst_p.with_name(f".{dst_p.name}.tmp.ogg")
                try:
                    encode_vorbis(wav_file, tmp_ogg, st_s, end_s, serial_offset=9000 + idx_u + 1)
                    tmp_ogg.replace(dst_p)
                finally:
                    tmp_ogg.unlink(missing_ok=True)
                assets.append({
                    "role": role,
                    "path": dst_p.relative_to(output_rom_dir).as_posix(),
                    "bytes": dst_p.stat().st_size,
                })
            wav_file.unlink(missing_ok=True)
            bcstm_file.unlink(missing_ok=True)
            results.append({
                "archive": "ROMFS_UNREFERENCED",
                "sound_index_zero_based": -1,
                "name": stem,
                "looped": info.looped,
                "sample_rate": info.sample_rate,
                "channels": info.channels,
                "duration_seconds": info.duration_seconds,
                "assets": assets,
            })
    return results


def build_localized_image_patch_overlay(
    rom: Path,
    output_rom_dir: Path,
    *,
    patch: Path | None = None,
    limit: int | None = None,
) -> dict[str, Any]:
    """Build `rom/images/patch-overlay/` containing localized Chinese UI `.bclim` PNGs when a patch img.bin is present.

    Keeps the 550+ MiB `images/all/image-000.lpar` shard completely untouched in v1.0 -> v1.1 delta packs
    while allowing Mode A (Japanese ROM + Chinese LayeredFS patch) installations to resolve localized UI textures.
    """
    with RomImage(rom, patch) as img, tempfile.TemporaryDirectory(prefix="lp-img-overlay-") as tmp:
        if not img.has_patch_img_bin():
            return {"entryCount": 0, "packCount": 0, "totalBytes": 0}
        patch_arc = img.open_img_bin(prefer_patch=True)
        base_arc = img.open_img_bin(prefer_patch=False)
        stage_png_root = Path(tmp) / "pngs"
        stage_png_root.mkdir(parents=True, exist_ok=True)

        decoded_count = 0
        max_pkgs = min(patch_arc.package_count, base_arc.package_count)
        for g in range(max_pkgs):
            if limit is not None and decoded_count >= limit:
                break
            p_files = patch_arc.files(g)
            b_files = base_arc.files(g)
            pkg_name = f"Package_{g:05d}"
            for fn, (ps, pst, _psz, _pc) in sorted(p_files.items()):
                if not fn.endswith(".arc") or fn not in b_files:
                    continue
                bs, bst, _bsz, _bc = b_files[fn]
                if pst == bst and bytes(patch_arc.data[ps : ps + pst]) == bytes(base_arc.data[bs : bs + bst]):
                    continue
                raw_p = patch_arc.read(g, fn)
                raw_b = base_arc.read(g, fn)
                if raw_p[:4] != b"darc" or raw_b[:4] != b"darc":
                    continue
                try:
                    p_members = darc_files(raw_p)
                    b_members = darc_files(raw_b)
                except Exception:
                    continue
                arc_stem = Path(fn).stem
                for mname, mbytes in sorted(p_members.items()):
                    if not mname.endswith(".bclim") or b_members.get(mname) == mbytes:
                        continue
                    if limit is not None and decoded_count >= limit:
                        break
                    try:
                        png_b = image_to_png_bytes(decode_bclim(mbytes))
                    except Exception:
                        continue
                    rel = f"{pkg_name}/{arc_stem}/{mname[:-6]}.png"
                    dst = stage_png_root / rel
                    dst.parent.mkdir(parents=True, exist_ok=True)
                    dst.write_bytes(png_b)
                    decoded_count += 1

        if decoded_count == 0:
            return {"entryCount": 0, "packCount": 0, "totalBytes": 0}

        overlay_dir = output_rom_dir / "images/patch-overlay"
        idx_doc = build_lpar_library("image-patch", stage_png_root, (".png",), overlay_dir)
        idx_doc["source_root"] = "logical://romfs/Image#patch-overlay"
        (overlay_dir / "index.json").write_text(
            json.dumps(idx_doc, ensure_ascii=False, separators=(",", ":"), sort_keys=True) + "\n",
            encoding="utf-8",
        )
        return {
            "entryCount": int(idx_doc.get("entry_count", 0)),
            "packCount": len(idx_doc.get("packs", [])),
            "totalBytes": int(idx_doc.get("total_bytes", 0)),
        }


def build_rom_raw_tail(
    rom: Path,
    output_rom_dir: Path,
    *,
    patch: Path | None = None,
    limit: int | None = None,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> dict[str, Any]:
    """Pack 100% of untranscoded/raw 3DS ROM assets into `rom/raw-archive/raw-tail-*.lpar` + `index.json`."""

    def _check_cancel() -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("构建已取消")

    def _report(frac: float, msg: str) -> None:
        _check_cancel()
        if on_progress is not None:
            on_progress(max(0.0, min(1.0, frac)), msg)

    raw_items: dict[str, bytes] = {}
    counts: dict[str, int] = {
        "romfs": 0,
        "romfsBase": 0,
        "exefs": 0,
        "imgNative": 0,
        "imgPack": 0,
        "imgPackBase": 0,
        "darc": 0,
        "darcBase": 0,
    }

    with RomImage(rom, patch) as img:
        _report(0.05, "正在收集 RomFS 与 ExeFS 原始数据表及脚本库…")
        all_romfs = [p for p in img.list_romfs_files() if not Path(p).name.startswith("._")]
        if limit is not None:
            all_romfs = all_romfs[: max(24, limit * 8)]
        for rel in all_romfs:
            _check_cancel()
            if _is_already_transcoded_heavy_romfs(rel):
                continue
            data = img.read_romfs_bytes(rel)
            if not data:
                continue
            raw_items[f"romfs/{rel}"] = data
            counts["romfs"] += 1
            try:
                base_data = img.read_base_romfs_bytes(rel)
                if base_data and base_data != data:
                    raw_items[f"romfs-base/{rel}"] = base_data
                    counts["romfsBase"] += 1
            except KeyError:
                pass

        for ex_name in img.summary().get("exefsEntries", []):
            if ex_name == ".code":
                continue
            try:
                ex_bytes = img.read_exefs_bytes(ex_name)
            except KeyError:
                continue
            if ex_bytes:
                clean_ex = ex_name.lstrip(".") or ex_name
                raw_items[f"exefs/{clean_ex}"] = ex_bytes
                counts["exefs"] += 1

        _report(0.20, "正在扫描 img.bin 扇区表与全量 PACK / DARC 布局动画数据…")
        has_patch_img = img.has_patch_img_bin()
        active_arc = img.open_img_bin(prefer_patch=True)
        base_arc = img.open_img_bin(prefer_patch=False) if has_patch_img else active_arc

        # Non-PACK native 0x800-sector blobs in img.bin
        try:
            pack_offs = {off for off, *_ in base_arc.groups}
            nat_offs = base_arc.native_resource_offsets()
            starts = sorted(set(pack_offs) | set(nat_offs.values()) | {len(base_arc.data)})
            next_off = {starts[i]: starts[i + 1] for i in range(len(starts) - 1)}
            for lid, off in sorted(nat_offs.items()):
                if off in pack_offs:
                    continue
                span = next_off.get(off, len(base_arc.data)) - off
                if span <= 0:
                    continue
                blob = bytes(base_arc.data[off : off + span])
                if blob[:4] == b"PACK":
                    continue
                raw_items[f"img-native/0x{lid:08x}"] = blob
                counts["imgNative"] += 1
        except Exception:
            # Synthetic unit-test img.bin fixtures may omit the 0x800 native directory header
            pass

        pkg_indices = list(range(active_arc.package_count))
        if limit is not None:
            pkg_indices = pkg_indices[: max(16, limit * 4)]

        total_pkgs = max(1, len(pkg_indices))
        for idx_p, g in enumerate(pkg_indices):
            if idx_p % 256 == 0:
                _report(
                    0.20 + 0.55 * (idx_p / total_pkgs),
                    f"正在提取 img.bin 兜底数据 ({idx_p:,} / {total_pkgs:,})…",
                )
            pkg_name = f"Package_{g:05d}"
            base_files = base_arc.files(g) if (has_patch_img and g < base_arc.package_count) else {}
            seen_in_pkg: set[tuple[str, bytes]] = set()

            for fn, tag, start, stored, size, comp in active_arc.raw_entries(g):
                if size <= 0 or tag in _SKIPPED_HEAVY_IMG_TAGS:
                    continue
                if (fn, tag) in seen_in_pkg:
                    continue
                seen_in_pkg.add((fn, tag))

                if tag == b"ARC " or fn.endswith(".arc"):
                    raw_arc = active_arc.read_entry(start, stored, size, comp, fn)
                    if raw_arc[:4] != b"darc":
                        continue
                    try:
                        members = darc_files(raw_arc)
                    except Exception:
                        continue
                    base_members: dict[str, bytes] = {}
                    if has_patch_img and fn in base_files:
                        bs, bst, bsz, bcomp = base_files[fn]
                        if bst != stored or bytes(base_arc.data[bs : bs + bst]) != bytes(active_arc.data[start : start + stored]):
                            try:
                                b_arc_raw = base_arc.read_entry(bs, bst, bsz, bcomp, fn)
                                if b_arc_raw[:4] == b"darc":
                                    base_members = darc_files(b_arc_raw)
                            except Exception:
                                base_members = {}

                    for mname, mbytes in members.items():
                        if not mbytes or mname.lower().endswith(".bclim"):
                            continue
                        raw_items[f"darc/{pkg_name}/{fn}/{mname}"] = mbytes
                        counts["darc"] += 1
                        b_mbytes = base_members.get(mname)
                        if b_mbytes and b_mbytes != mbytes:
                            raw_items[f"darc-base/{pkg_name}/{fn}/{mname}"] = b_mbytes
                            counts["darcBase"] += 1
                    continue

                payload = active_arc.read_entry(start, stored, size, comp, fn)
                key_suffix = f"{fn}#TEXI" if (tag == b"TEXI" and not fn.lower().endswith(".texi")) else fn
                item_key = f"img/{pkg_name}/{key_suffix}"
                if item_key in raw_items:
                    tag_label = tag.decode("latin1", errors="replace").strip() or "RAW"
                    item_key = f"img/{pkg_name}/{fn}#{tag_label}"
                raw_items[item_key] = payload
                counts["imgPack"] += 1

                if has_patch_img and fn in base_files and tag != b"TEXI":
                    bs, bst, bsz, bcomp = base_files[fn]
                    if bst != stored or bytes(base_arc.data[bs : bs + bst]) != bytes(active_arc.data[start : start + stored]):
                        try:
                            b_payload = base_arc.read_entry(bs, bst, bsz, bcomp, fn)
                            if b_payload and b_payload != payload:
                                raw_items[f"img-base/{pkg_name}/{key_suffix}"] = b_payload
                                counts["imgPackBase"] += 1
                        except Exception:
                            pass

    # Write deterministic Deflate-compressed LPAR shards under rom/raw-archive/
    out_dir = output_rom_dir / "raw-archive"
    if out_dir.exists():
        shutil.rmtree(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)

    sorted_keys = sorted(raw_items.keys())
    packs_meta: list[dict[str, Any]] = []
    entries_meta: list[dict[str, Any]] = []
    total_raw_bytes = 0
    total_stored_bytes = 0

    if sorted_keys:
        shard_idx = 0
        shard_name = f"raw-tail-{shard_idx:03d}.lpar"
        shard_rel = f"rom/raw-archive/{shard_name}"
        shard_path = out_dir / shard_name
        fh = shard_path.open("wb")
        fh.write(LPAR_MAGIC)
        pack_hasher = hashlib.sha256(LPAR_MAGIC)
        shard_size = len(LPAR_MAGIC)
        shard_entries = 0

        def _close_shard() -> None:
            fh.close()
            packs_meta.append({
                "path": shard_rel,
                "size": shard_path.stat().st_size,
                "entryCount": shard_entries,
                "sha256": pack_hasher.hexdigest(),
            })

        total_items = len(sorted_keys)
        try:
            for idx_k, key in enumerate(sorted_keys):
                if idx_k % 1024 == 0:
                    _report(
                        0.75 + 0.23 * (idx_k / total_items),
                        f"正在压缩并写入全量兜底分片 ({idx_k:,} / {total_items:,})…",
                    )
                raw = raw_items[key]
                raw_len = len(raw)
                raw_sha = _sha256_bytes(raw)
                comp = _deflate_raw(raw)
                if len(comp) < raw_len:
                    stored_payload, comp_kind = comp, "deflate"
                else:
                    stored_payload, comp_kind = raw, "none"

                if shard_size > len(LPAR_MAGIC) and shard_size + len(stored_payload) > SHARD_LIMIT_BYTES:
                    _close_shard()
                    shard_idx += 1
                    shard_name = f"raw-tail-{shard_idx:03d}.lpar"
                    shard_rel = f"rom/raw-archive/{shard_name}"
                    shard_path = out_dir / shard_name
                    fh = shard_path.open("wb")
                    fh.write(LPAR_MAGIC)
                    pack_hasher = hashlib.sha256(LPAR_MAGIC)
                    shard_size = len(LPAR_MAGIC)
                    shard_entries = 0

                offset = shard_size
                fh.write(stored_payload)
                pack_hasher.update(stored_payload)
                shard_size += len(stored_payload)
                shard_entries += 1
                total_raw_bytes += raw_len
                total_stored_bytes += len(stored_payload)

                rec: dict[str, Any] = {
                    "key": key,
                    "pack": shard_rel,
                    "offset": offset,
                    "length": len(stored_payload),
                    "uncompressedLength": raw_len,
                    "sha256": raw_sha,
                }
                if comp_kind != "none":
                    rec["compression"] = comp_kind
                entries_meta.append(rec)
        finally:
            if not fh.closed:
                _close_shard()

    index_doc = {
        "schema": RAW_TAIL_SCHEMA,
        "entryCount": len(entries_meta),
        "rawBytes": total_raw_bytes,
        "storedBytes": total_stored_bytes,
        "categories": counts,
        "packs": packs_meta,
        "entries": entries_meta,
    }
    (out_dir / "index.json").write_text(
        json.dumps(index_doc, ensure_ascii=False, separators=(",", ":")) + "\n",
        encoding="utf-8",
    )
    _report(1.0, f"全量兜底归档构建完成（共 {len(entries_meta):,} 项）")
    return {
        "packs": len(packs_meta),
        "entries": len(entries_meta),
        "rawBytes": total_raw_bytes,
        "storedBytes": total_stored_bytes,
        "categories": counts,
    }


def verify_rom_raw_tail(rom_dir: Path, *, deep: bool = False) -> dict[str, Any]:
    """Verify `rom/raw-archive/index.json` and all `raw-tail-*.lpar` shard bounds (and optional SHA-256)."""
    rom_dir = Path(rom_dir).resolve()
    idx_path = rom_dir / "raw-archive/index.json"
    if not idx_path.is_file():
        raise ValueError(f"Missing raw-archive index: {idx_path}")
    doc = json.loads(idx_path.read_text(encoding="utf-8"))
    if doc.get("schema") != RAW_TAIL_SCHEMA:
        raise ValueError(f"Unsupported raw-archive schema: {doc.get('schema')!r}")
    packs = doc.get("packs", [])
    entries = doc.get("entries", [])
    if len(entries) != int(doc.get("entryCount", -1)):
        raise ValueError("raw-archive entryCount mismatch")

    pack_files: dict[str, tuple[Path, int]] = {}
    for prec in packs:
        rel_p = str(prec["path"])
        local_rel = rel_p[4:] if rel_p.startswith("rom/") else rel_p
        pf = rom_dir / local_rel
        if not pf.is_file():
            raise ValueError(f"Missing raw-archive shard: {rel_p}")
        sz = pf.stat().st_size
        if sz != int(prec["size"]):
            raise ValueError(f"raw-archive shard size mismatch: {rel_p}")
        with pf.open("rb") as fh:
            if fh.read(len(LPAR_MAGIC)) != LPAR_MAGIC:
                raise ValueError(f"Invalid LPAR magic in {rel_p}")
        pack_files[rel_p] = (pf, sz)

    seen_keys: set[str] = set()
    for erec in entries:
        key = str(erec["key"])
        if key in seen_keys:
            raise ValueError(f"Duplicate raw-archive key: {key}")
        seen_keys.add(key)
        pk = str(erec["pack"])
        if pk not in pack_files:
            raise ValueError(f"Unknown raw-archive shard {pk} for {key}")
        pf, psz = pack_files[pk]
        off = int(erec["offset"])
        length = int(erec["length"])
        if off < len(LPAR_MAGIC) or length < 0 or off + length > psz:
            raise ValueError(f"Out-of-bounds raw-archive slice for {key}")
        if deep:
            payload = read_raw_tail_entry(rom_dir, key, _cached_index=doc)
            if len(payload) != int(erec["uncompressedLength"]) or _sha256_bytes(payload) != erec["sha256"]:
                raise ValueError(f"Corrupted raw-archive payload for {key}")

    return {
        "valid": True,
        "entryCount": len(entries),
        "packCount": len(packs),
        "storedBytes": int(doc.get("storedBytes", 0)),
    }


def read_raw_tail_entry(rom_dir: Path, key: str, *, _cached_index: dict[str, Any] | None = None) -> bytes:
    """Read and decompress a single raw ROM asset by logical key from `rom/raw-archive/`."""
    rom_dir = Path(rom_dir).resolve()
    doc = _cached_index or json.loads((rom_dir / "raw-archive/index.json").read_text(encoding="utf-8"))
    target = next((e for e in doc.get("entries", []) if e.get("key") == key), None)
    if target is None:
        raise KeyError(f"Raw ROM asset not found: {key}")
    rel_p = str(target["pack"])
    local_rel = rel_p[4:] if rel_p.startswith("rom/") else rel_p
    pack_path = rom_dir / local_rel
    with pack_path.open("rb") as fh:
        fh.seek(int(target["offset"]))
        raw = fh.read(int(target["length"]))
    comp = str(target.get("compression", "none"))
    if comp == "deflate":
        raw = zlib.decompress(raw, -15)
    elif comp == "gzip":
        import gzip
        raw = gzip.decompress(raw)
    return raw
