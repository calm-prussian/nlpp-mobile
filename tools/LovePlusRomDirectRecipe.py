#!/usr/bin/env python3
"""Zero-copyright ROM-direct recipe generator & player-time executor for rom/packs/*.lpar + rom-index.json.

Author-time (`generate`):
  Inspects a decrypted 3DS ROM (+ optional LayeredFS patch) against a frozen baseline
  resource/rom/rom-index.json (read-only) to discover exact 1-to-1 ROM source locators
  for every original 3DS asset (textures, backgrounds, event sprites, audio, BCLAN
  animations, raw binaries, NativeLipSync, NativeMotions, CapsuleGallery).
  Emits a compact, 0%-copyrighted recipe file (`tools/data/rom_direct_recipe.json.gz`)
  containing ONLY logical resource IDs and ROM extraction locators (zero pixels,
  zero audio samples, zero ROM text).

Player-time (`execute`):
  Reads the recipe and reconstructs `rom/packs/*.lpar` + `rom/rom-index.json` directly
  from the player's own 3DS ROM (both Mode A JP CCI+patch and Mode B pre-patched CN
  CCI/CIA with automatic img.bin package-shift resolution), with zero Unity, zero
  Ohana3DS, zero Unicorn, and zero extracted/ directory.
"""
from __future__ import annotations

import argparse
import concurrent.futures
import gzip
import hashlib
import io
import json
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import wave
import zipfile
import zlib
from collections import Counter, defaultdict
from pathlib import Path
from typing import Any

_TOOLS_DIR = str(Path(__file__).resolve().parent)
if _TOOLS_DIR not in sys.path:
    sys.path.insert(0, _TOOLS_DIR)

from tools.BclanBatchExtractor import parse_bclan
from tools.LovePlus3dsTextures import decode_bclim, decode_l2mgtex, decode_texi, image_to_png_bytes
from tools.LovePlusAssetPaths import ROOT
from tools.LovePlusAudioSequence import execute_bcseq, read_bcsar_sound_bindings, read_bcseq, write_execution_midi
from tools.LovePlusAudioStream import encode_vorbis, read_bcstm
from tools.LovePlusBcsarExtractor import BcsarArchive, decode_bcstm, render_midi_sf2_numpy
from tools.LovePlusRomDirectPack import LPAR_MAGIC, SCHEMA as ROM_INDEX_SCHEMA, SHARD_LIMIT_BYTES
from tools.LovePlusRomDerivedBuilders import (
    build_animated_character_glb,
    build_dream_gallery_catalog_json,
    build_dream_presentation_json,
    build_dream_runtime_catalog_json,
    build_embedded_native_materials_json,
    build_event_gallery_catalog_json,
    build_generated_mail_json,
    build_lover_quiz_catalog_json,
    build_lover_quiz_object_json,
    build_single_animated_glb,
    build_special_gallery_catalog_json,
    build_townmap_geometry_json,
    build_townmap_layout_json,
    build_townmap_motion_json,
    build_ui_layouts_json,
    merge_bclan_pane_entries,
)
from tools.LovePlusRomImage import ImgBinArchive, RomImage, darc_files
from tools.SirenVoiceSampleExtractor import DEFAULT_FFMPEG, decode_entry, read_index, read_parameters

RECIPE_SCHEMA = "loveplus-rom-direct-recipe-v1"
DEFAULT_RECIPE_PATH = Path(__file__).resolve().parent / "data/rom_direct_recipe.json.gz"
GALLERY_CROPS_PATH = Path(__file__).resolve().parent / "data/gallery-thumbnail-crops.json"

# Native raw non-PACK binary blobs inside img.bin's 0x800-sector directory (high16 logical ID, exact byte length)
_NATIVE_IMG_BLOBS: dict[str, tuple[int, int]] = {
    "LovePlusDemo/Runtime/LoverMode/sleep_refine": (0x1502, 16860),
    "LovePlusDemo/Runtime/FriendMode/condition_database": (0x1503, 801164),
}

# Recovered JPG backgrounds whose raw img.bin bytes differ only by a 46-byte header from baseline
_RECOVERED_BG_FALLBACKS: dict[str, tuple[int, str]] = {
    "LovePlusDemo/Backgrounds/Recovered/Package_00000/bg_0001_01": (0, "bg_0001_01.jpg"),
    "LovePlusDemo/Backgrounds/Recovered/Package_00000/bg_0001_31": (0, "bg_0001_31.jpg"),
}

ROMFS_VOICE_INDEX = "Plus/Sound/Siren14voice.bin"
ROMFS_VOICE_PARAMS = "Plus/Sound/Siren14Voice.dpb"
ROMFS_VOICE_BANK = "Plus/Sound/Siren14Voice.spp"

_VOICE_RES_RE = re.compile(r"^LovePlusDemo/Audio/voice_(\d{6})$")
_LOVER_QUIZ_OBJ_RE = re.compile(r"^LovePlusDemo/Runtime/LoverQuiz/([akt]937)_(\d+)$")


def _deflate_raw(payload: bytes) -> bytes:
    comp = zlib.compressobj(level=6, method=zlib.DEFLATED, wbits=-15)
    return comp.compress(payload) + comp.flush()


def _rgba_pixel_digests(img_pil: Any) -> tuple[tuple[str, int, int], tuple[str, int, int]]:
    """Return (exact_rgba_key, visible_rgba_key) where visible masks RGB=0 on alpha==0 pixels."""
    import numpy as np

    rgba = img_pil.convert("RGBA")
    w, h = rgba.size
    arr = np.asarray(rgba)
    exact = (hashlib.sha256(arr.tobytes()).hexdigest(), w, h)
    vis = arr.copy()
    vis[vis[:, :, 3] == 0] = 0
    visible = (hashlib.sha256(vis.tobytes()).hexdigest(), w, h)
    return exact, visible


def _png_bytes_pixel_digests(png_bytes: bytes) -> tuple[tuple[str, int, int], tuple[str, int, int]]:
    from PIL import Image

    with Image.open(io.BytesIO(png_bytes)) as im:
        return _rgba_pixel_digests(im)


def _canonical_json_sha(obj: Any) -> str:
    raw = json.dumps(obj, ensure_ascii=False, sort_keys=True, separators=(",", ":")).encode("utf-8")
    return hashlib.sha256(raw).hexdigest()


def _pack_group_from_pack_path(pack_path: str) -> str:
    """Extract shard group name from 'rom/packs/ui-dream-001.lpar' -> 'ui-dream'."""
    stem = Path(pack_path).stem
    return re.sub(r"-\d{3}$", "", stem)


def _read_baseline_entry(resource_root: Path, entry: dict[str, Any]) -> bytes:
    with (resource_root / entry["pack"]).open("rb") as f:
        f.seek(int(entry["offset"]))
        raw = f.read(int(entry["length"]))
    if entry.get("compression") == "deflate":
        raw = zlib.decompress(raw, -15)
    return raw


def generate_recipe(
    rom: Path,
    baseline_resource: Path,
    output_recipe: Path,
    *,
    patch: Path | None = None,
    workers: int = 8,
) -> dict[str, Any]:
    """Author-time: discover exact 1-to-1 ROM source locators for resource/rom/rom-index.json."""
    baseline_resource = baseline_resource.resolve()
    idx_path = baseline_resource / "rom/rom-index.json"
    if not idx_path.is_file():
        raise ValueError(f"Baseline rom-index.json not found: {idx_path}")
    idx_doc = json.loads(idx_path.read_text(encoding="utf-8"))
    entries: list[dict[str, Any]] = idx_doc.get("entries", [])

    # 1) Index baseline entries by matchable fingerprints
    raw_sha_targets: dict[str, list[dict[str, Any]]] = defaultdict(list)
    png_pix_targets: dict[tuple[str, int, int], list[dict[str, Any]]] = defaultdict(list)
    png_vis_targets: dict[tuple[str, int, int], list[dict[str, Any]]] = defaultdict(list)
    bclan_sha_targets: dict[str, list[dict[str, Any]]] = defaultdict(list)

    matched: dict[str, dict[str, Any]] = {}
    loose_matched: dict[str, dict[str, Any]] = {}
    unmatched_meta: dict[str, dict[str, Any]] = {}

    def _record_match(entry: dict[str, Any], src: str, locator: dict[str, Any]) -> None:
        if "_loosePath" in entry:
            lp = entry["_loosePath"]
            if lp in loose_matched:
                return
            loose_matched[lp] = {"path": lp, "src": src, **locator}
            return
        rid = entry["resource"]
        if rid in matched:
            return
        matched[rid] = {
            "resource": rid,
            "group": _pack_group_from_pack_path(entry["pack"]),
            "kind": entry["kind"],
            "format": entry["format"],
            "src": src,
            **locator,
        }

    # Pre-match deterministic named builders, native blobs, Gallery thumbnails, & audio rules first
    gallery_crops: dict[str, dict[str, Any]] = {}
    if GALLERY_CROPS_PATH.is_file():
        gallery_crops = json.loads(GALLERY_CROPS_PATH.read_text(encoding="utf-8")).get("crops", {})

    png_entries: list[dict[str, Any]] = []
    for e in entries:
        rid = e["resource"]
        kind = e["kind"]
        fmt = e["format"]
        unmatched_meta[rid] = e

        if rid == "LovePlusDemo/NativeLipSync":
            _record_match(e, "lipsync", {})
            continue
        if rid == "LovePlusDemo/Runtime/CapsuleGallery/catalog":
            _record_match(e, "capsule_gallery", {})
            continue
        if rid == "LovePlusDemo/Runtime/Mail/generated_mail":
            _record_match(e, "generated_mail", {"pkg": 91})
            continue
        if rid == "LovePlusDemo/Runtime/DreamGallery/runtime-catalog":
            _record_match(e, "dream_runtime_catalog", {})
            continue
        if rid == "LovePlusDemo/Characters/NativeMotions":
            _record_match(e, "native_motions_zip", {})
            continue
        if rid == "LovePlusDemo/TownMap/layout":
            _record_match(e, "townmap_layout", {"pkg": 4065})
            continue
        m_quiz = _LOVER_QUIZ_OBJ_RE.match(rid)
        if m_quiz and kind == "text" and fmt == "json":
            _record_match(e, "lover_quiz_sbn2", {"owner": m_quiz.group(1), "objectIndex": int(m_quiz.group(2))})
            continue
        if rid in _NATIVE_IMG_BLOBS:
            hid, sz = _NATIVE_IMG_BLOBS[rid]
            _record_match(e, "img_native_blob", {"high16": hid, "size": sz})
            continue
        if rid in _RECOVERED_BG_FALLBACKS:
            pkg_id, fn = _RECOVERED_BG_FALLBACKS[rid]
            _record_match(e, "img_raw", {"pkg": pkg_id, "name": fn, "preferPatch": False})
            continue
        if rid.startswith("LovePlusDemo/UI/Gallery/Thumbnails/") and kind == "texture" and fmt == "png":
            crop_key = rid[len("LovePlusDemo/UI/Gallery/Thumbnails/") :] + ".png"
            crop_spec = gallery_crops.get(crop_key)
            if crop_spec is not None:
                if crop_spec.get("kind") == "cg":
                    _record_match(e, "gallery_thumb_cg", {"cropKey": crop_key})
                    continue
                if crop_spec.get("kind") == "dream":
                    _record_match(e, "gallery_thumb_dream", {"cropKey": crop_key})
                    continue
        m_voice = _VOICE_RES_RE.match(rid)
        if m_voice and kind == "audio" and fmt == "wav":
            _record_match(e, "siren14_wav", {"voiceId": int(m_voice.group(1))})
            continue
        if rid == "LovePlusDemo/Audio/Title/STRM_BGM_NLPP_001_intro":
            _record_match(e, "bcstm_ogg", {"romfs": "Plus/Sound/stream/STRM_BGM_NLPP_001.bcstm", "part": "intro"})
            continue
        if rid == "LovePlusDemo/Audio/Title/STRM_BGM_NLPP_001_loop":
            _record_match(e, "bcstm_ogg", {"romfs": "Plus/Sound/stream/STRM_BGM_NLPP_001.bcstm", "part": "loop"})
            continue
        if kind == "audio" and fmt == "ogg" and Path(rid).name.startswith("SAR_SE_"):
            _record_match(e, "bcsar_sfx_ogg", {"archive": "LP2_CTR", "sound": Path(rid).name})
            continue

        if kind == "texture" and fmt == "png":
            png_entries.append(e)
            continue

        raw = _read_baseline_entry(baseline_resource, e)
        raw_sha_targets[hashlib.sha256(raw).hexdigest()].append(e)
        if kind == "text" and fmt == "json" and rid.endswith(".bclan"):
            try:
                parsed = json.loads(raw.decode("utf-8"))
                if parsed.get("format") == "BCLAN":
                    bclan_sha_targets[_canonical_json_sha(parsed)].append(e)
            except Exception:
                pass

    # Hash all 9,772 baseline PNGs in parallel by decoded RGBA pixels (exact + alpha-masked visible)
    def _hash_baseline_png(e: dict[str, Any]) -> tuple[dict[str, Any], tuple[str, int, int], tuple[str, int, int]]:
        raw = _read_baseline_entry(baseline_resource, e)
        exact_k, vis_k = _png_bytes_pixel_digests(raw)
        return e, exact_k, vis_k

    with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, workers)) as pool:
        for e, exact_k, vis_k in pool.map(_hash_baseline_png, png_entries):
            png_pix_targets[exact_k].append(e)
            png_vis_targets[vis_k].append(e)

    # Also register loose runtime ui/ PNGs & BCLAN JSONs so they match in the exact same ROM pass
    loose_ui_root = baseline_resource / "rom/ui"
    loose_png_entries: list[dict[str, Any]] = []
    if loose_ui_root.is_dir():
        for lp in sorted(loose_ui_root.rglob("*")):
            if not lp.is_file():
                continue
            rel = lp.relative_to(baseline_resource / "rom").as_posix()
            if lp.suffix == ".png":
                raw = lp.read_bytes()
                le = {"_loosePath": rel, "resource": rel, "_rawPath": str(lp)}
                loose_png_entries.append(le)
                exact_k, vis_k = _png_bytes_pixel_digests(raw)
                png_pix_targets[exact_k].append(le)
                png_vis_targets[vis_k].append(le)
            elif lp.name.endswith(".bclan.json"):
                try:
                    parsed = json.loads(lp.read_text(encoding="utf-8"))
                    if isinstance(parsed, dict) and parsed.get("format") == "BCLAN":
                        le = {"_loosePath": rel, "resource": rel}
                        bclan_sha_targets[_canonical_json_sha(parsed)].append(le)
                except Exception:
                    pass

    # 2) Scan RomFS + img.bin (both base and patched) once to resolve all locators
    with RomImage(rom, patch) as img:
        # 2a) RomFS raw files (check patched first, then base)
        for rel in img.list_romfs_files():
            if rel.endswith("img.bin") or Path(rel).name.startswith("._"):
                continue
            for prefer_patch in ((True, False) if patch is not None else (False,)):
                try:
                    raw = img.read_romfs_bytes(rel) if prefer_patch else img.read_base_romfs_bytes(rel)
                except Exception:
                    continue
                sha = hashlib.sha256(raw).hexdigest()
                if sha in raw_sha_targets:
                    for e in raw_sha_targets[sha]:
                        _record_match(e, "romfs_raw", {"romfs": rel, "preferPatch": prefer_patch})

        # 2b) img.bin scan (prefer patched img.bin for localized textures/layouts, also check base img.bin!)
        arcs_to_scan: list[tuple[bool, ImgBinArchive]] = []
        if patch is not None and img.has_patch_img_bin():
            arcs_to_scan.append((True, img.open_img_bin(prefer_patch=True)))
        arcs_to_scan.append((False, img.open_img_bin(prefer_patch=False)))

        for prefer_patch, arc in arcs_to_scan:
            # First pass: raw entries + collect TEXI pairs, L2MGTEX files, & DARC archives
            texi_jobs: list[tuple[int, str, bytes, bytes]] = []
            l2mgtex_jobs: list[tuple[int, str, bytes]] = []
            darc_jobs: list[tuple[int, str, bytes]] = []
            for g in range(arc.package_count):
                seen_texi: set[str] = set()
                for name, tag, *_ in arc.raw_entries(g):
                    if tag == b"TEXI" and name not in seen_texi:
                        seen_texi.add(name)
                        try:
                            meta_b, tex_b = arc.read_texi_pair(g, name)
                            texi_jobs.append((g, name, meta_b, tex_b))
                        except KeyError:
                            pass
                        continue
                    if tag == b"TEX ":
                        continue
                    raw = arc.read(g, name)
                    sha = hashlib.sha256(raw).hexdigest()
                    if sha in raw_sha_targets:
                        for e in raw_sha_targets[sha]:
                            _record_match(e, "img_raw", {"pkg": g, "name": name, "preferPatch": prefer_patch})
                    if name.endswith(".arc") and raw[:4] == b"darc":
                        darc_jobs.append((g, name, raw))
                    elif name.endswith(".l2mgtex"):
                        l2mgtex_jobs.append((g, name, raw))

            def _lookup_png_hits(im_pil: Any) -> list[dict[str, Any]]:
                exact_k, vis_k = _rgba_pixel_digests(im_pil)
                return png_pix_targets.get(exact_k) or png_vis_targets.get(vis_k) or []

            # Parallel TEXI pixel matching
            def _scan_texi(item: tuple[int, str, bytes, bytes]) -> list[tuple[dict[str, Any], dict[str, Any]]]:
                g, name, meta_b, tex_b = item
                try:
                    hits = _lookup_png_hits(decode_texi(meta_b, tex_b))
                except Exception:
                    return []
                return [(e, {"pkg": g, "name": name, "preferPatch": prefer_patch}) for e in hits]

            with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, workers)) as pool:
                for hit_list in pool.map(_scan_texi, texi_jobs):
                    for e, loc in hit_list:
                        _record_match(e, "texi_png", loc)

            # Parallel L2MGTEX pixel matching (1,358 standalone textures, e.g. Gallery thumbnails/special/diary!)
            def _scan_l2mgtex(item: tuple[int, str, bytes]) -> list[tuple[dict[str, Any], dict[str, Any]]]:
                g, name, raw = item
                try:
                    hits = _lookup_png_hits(decode_l2mgtex(raw))
                except Exception:
                    return []
                return [(e, {"pkg": g, "name": name, "preferPatch": prefer_patch}) for e in hits]

            with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, workers)) as pool:
                for hit_list in pool.map(_scan_l2mgtex, l2mgtex_jobs):
                    for e, loc in hit_list:
                        _record_match(e, "l2mgtex_png", loc)

            # Parallel DARC (.bclim PNG + .bclan JSON + raw member) matching
            def _scan_darc(item: tuple[int, str, bytes]) -> list[tuple[dict[str, Any], str, dict[str, Any]]]:
                g, arc_name, raw_arc = item
                out_hits: list[tuple[dict[str, Any], str, dict[str, Any]]] = []
                try:
                    members = darc_files(raw_arc)
                except Exception:
                    return out_hits
                for mname, mbytes in members.items():
                    if mname.endswith(".bclim"):
                        try:
                            hits = _lookup_png_hits(decode_bclim(mbytes))
                        except Exception:
                            continue
                        if hits:
                            for e in hits:
                                out_hits.append((e, "bclim_png", {
                                    "pkg": g, "arc": arc_name, "member": mname, "preferPatch": prefer_patch
                                }))
                    elif mname.endswith(".bclan") and bclan_sha_targets:
                        try:
                            parsed = parse_bclan(mbytes)
                            csha = _canonical_json_sha(parsed)
                        except Exception:
                            continue
                        hits = bclan_sha_targets.get(csha)
                        if hits:
                            for e in hits:
                                out_hits.append((e, "bclan_json", {
                                    "pkg": g, "arc": arc_name, "member": mname, "preferPatch": prefer_patch
                                }))
                    else:
                        sha = hashlib.sha256(mbytes).hexdigest()
                        hits = raw_sha_targets.get(sha)
                        if hits:
                            for e in hits:
                                out_hits.append((e, "darc_raw", {
                                    "pkg": g, "arc": arc_name, "member": mname, "preferPatch": prefer_patch
                                }))
                return out_hits

            with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, workers)) as pool:
                for hit_list in pool.map(_scan_darc, darc_jobs):
                    for e, src, loc in hit_list:
                        _record_match(e, src, loc)

        # 2d) Derived JSON builders directly from img.bin: TownMap geometry (36), UI layouts.json (7), Dream presentations (60)
        base_arc_only = img.open_img_bin(prefer_patch=False)
        smes_by_stem: dict[str, int] = {}
        for g in range(base_arc_only.package_count):
            for fn in base_arc_only.files(g):
                if fn.endswith(".smes"):
                    smes_by_stem.setdefault(fn[:-5], g)

        # TownMap geometry JSONs (map_XX_YY & Objects/marker_*)
        for e in entries:
            rid = e["resource"]
            if rid in matched or not (rid.startswith("LovePlusDemo/TownMap/") and rid.endswith("/geometry")):
                continue
            stem = rid.split("/")[-2]
            if stem in smes_by_stem:
                _record_match(e, "townmap_geometry", {"pkg": smes_by_stem[stem], "stem": stem})

        # Index all .bclyt (by raw SHA-256 & by (pkg, sha) & by (pkg, folder_stem, blyt_stem)) and .bclan members across base img.bin DARCs
        bclyt_by_sha: dict[str, tuple[int, str, str]] = {}
        bclyt_by_pkg_sha: dict[tuple[int, str], tuple[str, str]] = {}
        bclyt_by_pkg_stem: dict[tuple[int, str, str], tuple[str, str]] = {}
        bclan_by_pkg_arc_csha: dict[tuple[int, str, str], str] = {}
        for g in range(base_arc_only.package_count):
            for fn in base_arc_only.files(g):
                if not fn.endswith(".arc"):
                    continue
                raw_arc = base_arc_only.read(g, fn)
                if raw_arc[:4] != b"darc":
                    continue
                try:
                    members = darc_files(raw_arc)
                except Exception:
                    continue
                arc_stem = Path(fn).stem
                for mname, mbytes in members.items():
                    if mname.endswith(".bclyt"):
                        bsha = hashlib.sha256(mbytes).hexdigest()
                        bclyt_by_sha.setdefault(bsha, (g, fn, mname))
                        bclyt_by_pkg_sha.setdefault((g, bsha), (fn, mname))
                        bclyt_by_pkg_stem.setdefault((g, arc_stem, Path(mname).stem), (fn, mname))
                    elif mname.endswith(".bclan") and (10 <= g <= 75):
                        try:
                            csha = _canonical_json_sha(merge_bclan_pane_entries(parse_bclan(mbytes)))
                            bclan_by_pkg_arc_csha[(g, fn, csha)] = mname
                        except Exception:
                            pass

        # UI layouts.json (7 suites)
        for e in entries:
            rid = e["resource"]
            if rid in matched or not (rid.startswith("LovePlusDemo/UI/") and rid.endswith("/layouts") and e["kind"] == "text"):
                continue
            doc = json.loads(_read_baseline_entry(baseline_resource, e).decode("utf-8"))
            if not isinstance(doc, dict) or not isinstance(doc.get("layouts"), list):
                continue
            layout_items: list[dict[str, Any]] = []
            ok_all = True
            for lrow in doc["layouts"]:
                lsha = lrow.get("sha256")
                hit = bclyt_by_sha.get(lsha) if lsha else None
                if hit is None:
                    # Fallback via source path 'Package_XXXXX/<folder>/blyt/<stem>.tclyt'
                    src_s = lrow.get("layout", {}).get("source", "")
                    m_src = re.search(r"Package_(\d+)/([^/]+)/blyt/([^/.]+)", src_s)
                    if m_src:
                        pg, fld, bst = int(m_src.group(1)), m_src.group(2), m_src.group(3)
                        loc2 = bclyt_by_pkg_stem.get((pg, fld, bst))
                        if loc2:
                            hit = (pg, loc2[0], loc2[1])
                if hit is None:
                    ok_all = False
                    break
                layout_items.append({
                    "name": lrow["name"],
                    "pkg": hit[0],
                    "arc": hit[1],
                    "member": hit[2],
                })
            if ok_all and layout_items:
                _record_match(e, "ui_layouts_json", {"items": layout_items})

        # Dream Gallery presentation.json (60 profiles)
        for e in entries:
            rid = e["resource"]
            if rid in matched or not (rid.startswith("LovePlusDemo/UI/Dream/") and rid.endswith("/presentation") and e["kind"] == "text"):
                continue
            doc = json.loads(_read_baseline_entry(baseline_resource, e).decode("utf-8"))
            if doc.get("schema") != "loveplus-dream-presentation-v1":
                continue
            part_items: list[dict[str, Any]] = []
            ok_all = True
            for part in doc.get("parts", []):
                psha = part.get("source_sha256")
                ppkg = int(part.get("package", -1))
                loc_p = bclyt_by_pkg_sha.get((ppkg, psha)) if (psha and ppkg >= 0) else None
                hit = (ppkg, loc_p[0], loc_p[1]) if loc_p else (bclyt_by_sha.get(psha) if psha else None)
                if hit is None:
                    ok_all = False
                    break
                pg, arc_fn, blyt_mem = hit
                act_mems: list[str] = []
                for act_obj in part.get("acts", []):
                    csha = _canonical_json_sha(act_obj)
                    am = bclan_by_pkg_arc_csha.get((pg, arc_fn, csha))
                    if am is None:
                        ok_all = False
                        break
                    act_mems.append(am)
                if not ok_all:
                    break
                part_items.append({
                    "name": part["name"],
                    "pkg": pg,
                    "arc": arc_fn,
                    "blyt": blyt_mem,
                    "acts": act_mems,
                })
            if ok_all and part_items:
                _record_match(e, "dream_presentation_json", {
                    "profile": doc["dream"],
                    "token": doc["token"],
                    "parts": part_items,
                })

        # 2c) 1x1 solid-color placeholder PNGs (0% copyrighted dummy pixels) + near-exact PNG pass
        # Near-exact pass captures Ohana3DS / GDI+ premultiplied-alpha low-alpha rounding (mean <= 1.5, opaque max <= 2).
        remaining_pngs = [e for e in png_entries if e["resource"] not in matched]
        remaining_loose_pngs = [e for e in loose_png_entries if e["_loosePath"] not in loose_matched]
        if remaining_pngs or remaining_loose_pngs:
            import numpy as np
            from PIL import Image

            def _norm_stem(s: str) -> str:
                s = s.lower()
                for suf in ("_rgba4_new", "_rgba4", "_etc1a4", "_etc1", "_rgb8", "_rgba8"):
                    if s.endswith(suf):
                        s = s[: -len(suf)]
                return s

            by_stem_size: dict[tuple[str, int, int], list[tuple[dict[str, Any], Any]]] = defaultdict(list)
            for e in remaining_pngs + remaining_loose_pngs:
                raw = Path(e["_rawPath"]).read_bytes() if "_rawPath" in e else _read_baseline_entry(baseline_resource, e)
                with Image.open(io.BytesIO(raw)) as im:
                    if im.size == (1, 1):
                        rgba_px = list(im.convert("RGBA").getpixel((0, 0)))
                        _record_match(e, "solid_1x1_png", {"rgba": rgba_px})
                        continue
                    arr = np.asarray(im.convert("RGBA")).copy()
                arr[arr[:, :, 3] == 0] = 0
                stem = _norm_stem(Path(e["resource"]).stem if "_loosePath" in e else Path(e["resource"]).name)
                by_stem_size[(stem, arr.shape[1], arr.shape[0])].append((e, arr))

            wanted_stems = {k[0] for k in by_stem_size}

            def _try_near_match(stem: str, im_pil: Any, src: str, loc: dict[str, Any]) -> None:
                w, h = im_pil.size
                cands = by_stem_size.get((_norm_stem(stem), w, h))
                if not cands:
                    return
                arr = np.asarray(im_pil.convert("RGBA")).copy()
                arr[arr[:, :, 3] == 0] = 0
                for e, ref_arr in cands:
                    if ("_loosePath" in e and e["_loosePath"] in loose_matched) or ("_loosePath" not in e and e["resource"] in matched):
                        continue
                    diff = np.abs(arr.astype(np.int16) - ref_arr.astype(np.int16))
                    # Alpha channel must match tightly (<=2); opaque/semi-opaque RGB <= 2; overall mean <= 1.5
                    alpha_max = int(diff[:, :, 3].max())
                    if alpha_max > 2:
                        continue
                    hi_mask = ref_arr[:, :, 3] >= 128
                    hi_max = int(diff[hi_mask].max()) if np.any(hi_mask) else 0
                    if hi_max <= 2 and float(diff.mean()) <= 1.5:
                        _record_match(e, src, loc)

            for prefer_patch, arc in arcs_to_scan:
                for g in range(arc.package_count):
                    seen_t: set[str] = set()
                    for name, tag, *_ in arc.raw_entries(g):
                        if tag == b"TEXI" and name not in seen_t:
                            seen_t.add(name)
                            stem = _norm_stem(Path(name).stem)
                            if stem in wanted_stems:
                                try:
                                    meta_b, tex_b = arc.read_texi_pair(g, name)
                                    _try_near_match(stem, decode_texi(meta_b, tex_b), "texi_png", {"pkg": g, "name": name, "preferPatch": prefer_patch})
                                except Exception:
                                    pass
                        elif name.endswith(".arc"):
                            raw_arc = arc.read(g, name)
                            if raw_arc[:4] != b"darc":
                                continue
                            try:
                                members = darc_files(raw_arc)
                            except Exception:
                                continue
                            for mname, mbytes in members.items():
                                if not mname.endswith(".bclim"):
                                    continue
                                mstem = _norm_stem(Path(mname).stem)
                                if mstem not in wanted_stems:
                                    continue
                                try:
                                    im_dec = decode_bclim(mbytes)
                                    _try_near_match(
                                        mstem,
                                        im_dec,
                                        "bclim_png",
                                        {"pkg": g, "arc": name, "member": mname, "preferPatch": prefer_patch},
                                    )
                                    # Also test L<->A swap for rare LA8 assets (e.g. Opt_Window_num)
                                    arr_d = np.asarray(im_dec.convert("RGBA"))
                                    swapped = Image.fromarray(
                                        np.stack([arr_d[:, :, 3], arr_d[:, :, 3], arr_d[:, :, 3], arr_d[:, :, 0]], axis=2)
                                    )
                                    _try_near_match(
                                        mstem,
                                        swapped,
                                        "bclim_png",
                                        {"pkg": g, "arc": name, "member": mname, "preferPatch": prefer_patch, "swapLA": True},
                                    )
                                except Exception:
                                    pass

        # 2d) Exact TEXI/BCLIM crop slices (DialogueFixed dat_talkwin_* slices)
        crop_specs = [
            ("LovePlusDemo/UI/DialogueFixed/dat_talkwin_base_00_crop", "LovePlusDemo/UI/Dialogue/dat_talkwin_base_00", [0, 0, 32, 72]),
            ("LovePlusDemo/UI/DialogueFixed/dat_talkwin_base_01_crop", "LovePlusDemo/UI/Dialogue/dat_talkwin_base_01", [0, 0, 32, 72]),
            ("LovePlusDemo/UI/DialogueFixed/dat_talkwin_accent", "LovePlusDemo/UI/Dialogue/dat_talkwin_base_01", [0, 2, 32, 4]),
            ("LovePlusDemo/UI/DialogueFixed/dat_talkwin_body", "LovePlusDemo/UI/Dialogue/dat_talkwin_base_01", [0, 8, 32, 66]),
        ]
        for rid_c, parent_rid, box in crop_specs:
            if rid_c in unmatched_meta and rid_c not in matched and parent_rid in matched:
                pr = matched[parent_rid]
                if pr.get("src") == "texi_png":
                    _record_match(
                        unmatched_meta[rid_c],
                        "texi_png",
                        {
                            "pkg": pr["pkg"],
                            "name": pr["name"],
                            "preferPatch": pr.get("preferPatch", False),
                            "cropBox": box,
                        },
                    )
                elif pr.get("src") == "bclim_png":
                    _record_match(
                        unmatched_meta[rid_c],
                        "bclim_crop_png",
                        {
                            "pkg": pr["pkg"],
                            "arc": pr["arc"],
                            "member": pr["member"],
                            "preferPatch": pr.get("preferPatch", False),
                            "cropBox": box,
                        },
                    )

        # 2e) 4 Game-Text Gallery/Quiz Catalogs + TownMap motion (100% pure-Python from code.bin/TRB/img.bin)
        for rid_cat, src_kind, extra_loc in (
            ("LovePlusDemo/Runtime/EventGallery/catalog", "event_gallery_catalog", {}),
            ("LovePlusDemo/Runtime/DreamGallery/catalog", "dream_gallery_catalog", {}),
            ("LovePlusDemo/Runtime/SpecialGallery/catalog", "special_gallery_catalog", {}),
            ("LovePlusDemo/Runtime/LoverQuiz/catalog", "lover_quiz_catalog", {}),
            ("LovePlusDemo/TownMap/motion", "townmap_motion", {"pkg": 4065}),
        ):
            if rid_cat in unmatched_meta and rid_cat not in matched:
                _record_match(unmatched_meta[rid_cat], src_kind, extra_loc)

        # 2f) All 8 pre-animated multi-component Character GLBs (built purely from img.bin .bone/.smes/.smat/.mdl/.texi + .mot)
        for e in entries:
            rid = e["resource"]
            if rid in matched or e["format"] != "glb":
                continue
            raw_glb = _read_baseline_entry(baseline_resource, e)
            if len(raw_glb) < 20 or raw_glb[:4] != b"glTF":
                continue
            jlen = struct.unpack_from("<I", raw_glb, 12)[0]
            gltf = json.loads(raw_glb[20 : 20 + jlen].decode("utf-8"))
            ex = gltf.get("extras", {})
            comps_spec: list[dict[str, Any]] = []
            ok_glb = True
            for c in ex.get("components", []):
                m_c = re.search(r"Package_(\d+)/([^/.]+)\.bone", c.get("sourceBone", ""))
                if not m_c:
                    ok_glb = False
                    break
                comps_spec.append({"role": c["role"], "pkg": int(m_c.group(1)), "stem": m_c.group(2)})
            mots_spec: list[dict[str, Any]] = []
            for ms in ex.get("sourceMots", []):
                m_m = re.search(r"Package_(\d+)/([^/]+\.mot)", ms)
                if m_m:
                    mots_spec.append({"pkg": int(m_m.group(1)), "name": m_m.group(2)})
            if ok_glb and comps_spec and mots_spec:
                _record_match(
                    e,
                    "animated_character_glb",
                    {
                        "character": ex.get("character", "manaka"),
                        "components": comps_spec,
                        "mots": mots_spec,
                        "unitScale": float(ex.get("unitScale", 0.01)),
                    },
                )

        # 2g) LovePlusDemo/Characters/NativeMaterials (built purely from the 8 GLBs + img.bin TEXIs)
        nm_rid = "LovePlusDemo/Characters/NativeMaterials"
        if nm_rid in unmatched_meta and nm_rid not in matched:
            nm_doc = json.loads(_read_baseline_entry(baseline_resource, unmatched_meta[nm_rid]).decode("utf-8"))
            tex_specs: list[dict[str, Any]] = []
            for key_path in sorted(nm_doc.get("textures", {}).keys()):
                m_t = re.search(r"Package_(\d+)/([^/]+)\.png$", key_path)
                if m_t:
                    stem_no_mip = re.sub(r"\.mip\d+X\d+$", "", m_t.group(2))
                    tex_specs.append({
                        "path": key_path,
                        "pkg": int(m_t.group(1)),
                        "texi": stem_no_mip + ".texi",
                    })
            if tex_specs:
                _record_match(
                    unmatched_meta[nm_rid],
                    "embedded_native_materials",
                    {
                        "materialContractSha": nm_doc.get("material_contract_sha256", ""),
                        "textures": tex_specs,
                    },
                )

        # 2h) Loose runtime SD animated GLBs in rom/ui/ (40 GLBs: home-sd + story-result)
        if loose_ui_root.is_dir():
            for glb_p in sorted(loose_ui_root.rglob("*.glb")):
                rel = glb_p.relative_to(baseline_resource / "rom").as_posix()
                if rel in loose_matched:
                    continue
                raw_glb = glb_p.read_bytes()
                if len(raw_glb) < 20 or raw_glb[:4] != b"glTF":
                    continue
                jlen = struct.unpack_from("<I", raw_glb, 12)[0]
                gltf = json.loads(raw_glb[20 : 20 + jlen].decode("utf-8"))
                ex = gltf.get("extras", {})
                m_b = re.search(r"Package_(\d+)/([^/.]+)\.bone", ex.get("sourceBone", ""))
                if not m_b:
                    continue
                mots_spec: list[dict[str, Any]] = []
                for ms in ex.get("sourceMots", []):
                    m_m = re.search(r"Package_(\d+)/([^/]+\.mot)", ms)
                    if m_m:
                        mots_spec.append({"pkg": int(m_m.group(1)), "name": m_m.group(2)})
                loose_matched[rel] = {
                    "path": rel,
                    "src": "single_animated_glb",
                    "pkg": int(m_b.group(1)),
                    "stem": m_b.group(2),
                    "mots": mots_spec,
                    "unitScale": float(ex.get("unitScale", 0.01)),
                }

    # Summarize coverage & unmatched entries
    unmatched_ids = sorted(set(unmatched_meta) - set(matched))
    by_src = Counter(row["src"] for row in matched.values())
    loose_by_src = Counter(row["src"] for row in loose_matched.values())
    unmatched_by_group = Counter(_pack_group_from_pack_path(unmatched_meta[r]["pack"]) for r in unmatched_ids)
    unmatched_by_kind = Counter((unmatched_meta[r]["kind"], unmatched_meta[r]["format"]) for r in unmatched_ids)

    recipe_doc = {
        "schema": RECIPE_SCHEMA,
        "totalBaselineEntries": len(entries),
        "matchedCount": len(matched),
        "unmatchedCount": len(unmatched_ids),
        "bySourceKind": dict(by_src),
        "entries": [matched[k] for k in sorted(matched)],
        "looseFilesCount": len(loose_matched),
        "looseFilesBySourceKind": dict(loose_by_src),
        "looseFiles": [loose_matched[k] for k in sorted(loose_matched)],
    }
    output_recipe.parent.mkdir(parents=True, exist_ok=True)
    raw_json = json.dumps(recipe_doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    if output_recipe.suffix == ".gz":
        output_recipe.write_bytes(gzip.compress(raw_json, compresslevel=9))
    else:
        output_recipe.write_bytes(raw_json)

    return {
        "output": str(output_recipe),
        "recipeBytes": output_recipe.stat().st_size,
        "totalBaselineEntries": len(entries),
        "matchedCount": len(matched),
        "unmatchedCount": len(unmatched_ids),
        "coveragePct": round(100.0 * len(matched) / max(1, len(entries)), 2),
        "bySourceKind": dict(by_src),
        "looseFilesCount": len(loose_matched),
        "looseFilesBySourceKind": dict(loose_by_src),
        "unmatchedByGroup": dict(unmatched_by_group),
        "unmatchedByKind": {f"{k}/{f}": v for (k, f), v in unmatched_by_kind.items()},
        "sampleUnmatched": unmatched_ids[:40],
    }


def _jp_pkg_shift(arc: ImgBinArchive, hint_pkg: int) -> int:
    """Return the JP (5,683-pkg) -> shifted CN (5,681-pkg) index delta for ``hint_pkg``.

    The CN fan-translation ``img.bin`` omits two JP packages (``Package_00091``
    ``maildic_*.mdc`` and ``Package_04064`` ``Keyword_category_*.lmb``), shifting
    indices ``>= 92`` by ``-1`` and indices ``>= 4065`` by ``-2``. Adjusting the
    hint before probing prevents silent collisions when neighboring packages
    share identical archive filenames (e.g. ``HV_BG.arc`` / ``HV_Eye.arc`` /
    ``HV_Mouth.arc`` across TravelDream and Overnight rooms).
    """
    if arc.package_count >= 5683:
        return 0
    shift = 0
    if hint_pkg >= 92 and arc.package_count > 91:
        f91 = arc.files(91)
        if "maildic_m.mdc" not in f91 and "condition.mlp" in f91:
            shift -= 1
    if hint_pkg >= 4065 and arc.package_count > 4063:
        f4063 = arc.files(4063)
        if "Keyword_category_answer.lmb" not in f4063 and "map_00.mlb" in f4063:
            shift -= 1
    return shift


def _resolve_img_pkg(
    arc: ImgBinArchive,
    hint_pkg: int,
    filename: str,
    file_index: dict[str, list[int]],
) -> int | None:
    """Resolve an img.bin package index cleanly across both JP (5,683 pkgs) and shifted CN (5,681 pkgs) archives."""
    adjusted = hint_pkg + _jp_pkg_shift(arc, hint_pkg)
    if 0 <= adjusted < arc.package_count and filename in arc.files(adjusted):
        return adjusted
    if adjusted != hint_pkg and 0 <= hint_pkg < arc.package_count and filename in arc.files(hint_pkg):
        return hint_pkg
    for delta in (-1, -2, 1, 2, -3, 3):
        cand = adjusted + delta
        if 0 <= cand < arc.package_count and filename in arc.files(cand):
            return cand
    cands = file_index.get(filename)
    if cands:
        # Pick the candidate closest to adjusted
        return min(cands, key=lambda g: abs(g - adjusted))
    return None


def _encode_wav_bytes_to_ogg(wav_bytes: bytes, work: Path, stem: str, start: float = 0.0, end: float | None = None) -> bytes:
    with tempfile.TemporaryDirectory(prefix="rd-ogg-", dir=work) as td:
        wav_p = Path(td) / f"{stem}.wav"
        ogg_p = Path(td) / f"{stem}.ogg"
        wav_p.write_bytes(wav_bytes)
        encode_vorbis(wav_p, ogg_p, start, end)
        return ogg_p.read_bytes()


ROM_INDEX_PATCH_SCHEMA = "loveplus-rom-index-patch-v1"


def merge_rom_index_patch(base_index: dict[str, Any], patch_index: dict[str, Any]) -> tuple[dict[str, Any], list[str]]:
    """Merge a partial `rom-index.patch.json` (or partial `rom-index.json`) into an existing `rom-index.json`.

    Returns `(merged_index_doc, obsolete_pack_rel_paths_to_delete)`.
    """
    replaced_packs = {str(p) for p in (patch_index.get("replacedPacks") or []) if p}
    replaced_groups = {str(g) for g in (patch_index.get("replacedGroups") or []) if g}
    incoming_packs = [dict(p) for p in (patch_index.get("packs") or []) if isinstance(p, dict) and p.get("path")]
    incoming_pack_paths = {str(p["path"]) for p in incoming_packs}
    replaced_packs |= incoming_pack_paths

    def _is_evicted_pack(pack_path: str) -> bool:
        if pack_path in replaced_packs:
            return True
        if replaced_groups:
            fname = Path(pack_path).name
            for grp in replaced_groups:
                prefix = f"{grp}-"
                if fname.startswith(prefix) and fname.endswith(".lpar") and fname[len(prefix) : -5].isdigit():
                    return True
        return False

    evicted_pack_paths: set[str] = set()
    kept_packs: list[dict[str, Any]] = []
    for prec in base_index.get("packs") or []:
        if not isinstance(prec, dict) or not prec.get("path"):
            continue
        ppath = str(prec["path"])
        if _is_evicted_pack(ppath):
            evicted_pack_paths.add(ppath)
        else:
            kept_packs.append(dict(prec))

    incoming_entries = [dict(e) for e in (patch_index.get("entries") or []) if isinstance(e, dict) and e.get("resource")]
    incoming_rids = {str(e["resource"]) for e in incoming_entries}

    kept_entries: list[dict[str, Any]] = []
    for erec in base_index.get("entries") or []:
        if not isinstance(erec, dict) or not erec.get("resource"):
            continue
        rid = str(erec["resource"])
        epack = str(erec.get("pack") or "")
        if rid in incoming_rids or (epack and epack in evicted_pack_paths):
            continue
        kept_entries.append(dict(erec))

    merged_packs = sorted(kept_packs + incoming_packs, key=lambda r: str(r["path"]))
    merged_entries = sorted(kept_entries + incoming_entries, key=lambda r: str(r["resource"]))
    obsolete = sorted(evicted_pack_paths - incoming_pack_paths)
    return (
        {
            "schema": base_index.get("schema") or ROM_INDEX_SCHEMA,
            "packs": merged_packs,
            "entries": merged_entries,
        },
        obsolete,
    )


def execute_recipe(
    rom: Path,
    output_rom_dir: Path,
    *,
    patch: Path | None = None,
    recipe_path: Path = DEFAULT_RECIPE_PATH,
    decoder: Path = DEFAULT_FFMPEG,
    limit: int | None = None,
    workers: int = 4,
    extra_items: list[tuple[str, str, str, str, bytes]] | None = None,
    skip_groups: set[str] | frozenset[str] | None = None,
    skip_unchanged_loose_glbs: bool = False,
    emit_patch_index: bool = False,
) -> dict[str, Any]:
    """Player-time: rebuild rom/packs/*.lpar + rom/rom-index.json directly from a 3DS ROM via the recipe.

    extra_items: optional list of (group, resource, kind, format, raw_bytes) merged in when not already present.
    """
    from tools.LovePlusPlayerResources import resolve_siren_decoder
    from tools.LovePlusRomRebuild import build_native_lipsync_bytes

    if not recipe_path.is_file():
        raise ValueError(f"ROM-direct recipe not found: {recipe_path}")
    raw_r = recipe_path.read_bytes()
    recipe = json.loads((gzip.decompress(raw_r) if recipe_path.suffix == ".gz" else raw_r).decode("utf-8"))
    all_rows: list[dict[str, Any]] = recipe.get("entries", [])
    if skip_groups:
        all_rows = [r for r in all_rows if r.get("group") not in skip_groups]
    all_rows_by_id: dict[str, dict[str, Any]] = {r["resource"]: r for r in all_rows}
    rows = all_rows
    if limit is not None:
        # When running limited smoke tests, sample a balanced mix across source kinds!
        picked: list[dict[str, Any]] = []
        seen_src: Counter[str] = Counter()
        for r in all_rows:
            if seen_src[r["src"]] < limit:
                picked.append(r)
                seen_src[r["src"]] += 1
        rows = picked

    output_rom_dir.mkdir(parents=True, exist_ok=True)
    packs_dir = output_rom_dir / "packs"
    packs_dir.mkdir(parents=True, exist_ok=True)

    resolved_decoder = resolve_siren_decoder(decoder)
    built: dict[str, tuple[str, str, str, bytes]] = {}  # resource -> (group, kind, fmt, raw_bytes)
    skipped: list[str] = []

    with RomImage(rom, patch) as img, tempfile.TemporaryDirectory(prefix="lp-rd-") as tmp_root:
        work = Path(tmp_root)
        base_arc = img.open_img_bin(prefer_patch=False)
        patch_arc = img.open_img_bin(prefer_patch=True) if (patch is not None and img.has_patch_img_bin()) else base_arc

        # Build fast filename -> [pkg_ids] index lazily only when a package hint misses (e.g. Mode B CN ROM)
        file_indices: dict[int, dict[str, list[int]]] = {}

        def _get_file_index(arc: ImgBinArchive) -> dict[str, list[int]]:
            key = id(arc)
            if key not in file_indices:
                fi: dict[str, list[int]] = defaultdict(list)
                for g in range(arc.package_count):
                    for fn in arc.files(g):
                        fi[fn].append(g)
                file_indices[key] = fi
            return file_indices[key]

        def _pick_arc(prefer_patch: bool) -> ImgBinArchive:
            return patch_arc if prefer_patch else base_arc

        # Pre-group DARC, TEXI, L2MGTEX, voice, audio, gallery thumbnail, & character GLB rows
        darc_groups: dict[tuple[bool, int, str], list[dict[str, Any]]] = defaultdict(list)
        texi_rows: list[dict[str, Any]] = []
        l2mgtex_rows: list[dict[str, Any]] = []
        voice_rows: list[dict[str, Any]] = []
        bcstm_rows: list[dict[str, Any]] = []
        sfx_rows: list[dict[str, Any]] = []
        thumb_cg_rows: list[dict[str, Any]] = []
        thumb_dream_rows: list[dict[str, Any]] = []
        char_glb_rows: list[dict[str, Any]] = []
        native_mat_rows: list[dict[str, Any]] = []

        for r in rows:
            src = r["src"]
            rid = r["resource"]
            grp = r["group"]
            kind = r["kind"]
            fmt = r["format"]

            if src == "lipsync":
                lip0 = img.read_romfs_bytes("SystemData/Lipsync/lipsync_jpn.lip")
                lip1 = img.read_romfs_bytes("SystemData/Lipsync/lipsync_jpn_ex.lip")
                built[rid] = (grp, kind, fmt, build_native_lipsync_bytes(lip0, lip1))
            elif src == "img_native_blob":
                try:
                    raw_blob = base_arc.read_native_blob(int(r["high16"]), int(r["size"]))
                    built[rid] = (grp, kind, fmt, raw_blob)
                except Exception:
                    skipped.append(rid)
            elif src == "solid_1x1_png":
                from PIL import Image

                px = tuple(int(c) for c in r["rgba"])
                built[rid] = (grp, kind, fmt, image_to_png_bytes(Image.new("RGBA", (1, 1), px)))
            elif src == "townmap_layout":
                g = _resolve_img_pkg(base_arc, int(r["pkg"]), "map_00.mlb", _get_file_index(base_arc))
                if g is not None:
                    built[rid] = (grp, kind, fmt, build_townmap_layout_json(base_arc, g))
                else:
                    skipped.append(rid)
            elif src == "townmap_geometry":
                g = _resolve_img_pkg(base_arc, int(r["pkg"]), f"{r['stem']}.smes", _get_file_index(base_arc))
                if g is not None:
                    built[rid] = (grp, kind, fmt, build_townmap_geometry_json(base_arc, g, r["stem"]))
                else:
                    skipped.append(rid)
            elif src == "lover_quiz_sbn2":
                try:
                    built[rid] = (grp, kind, fmt, build_lover_quiz_object_json(img, r["owner"], int(r["objectIndex"])))
                except Exception:
                    skipped.append(rid)
            elif src == "ui_layouts_json":
                built[rid] = (
                    grp,
                    kind,
                    fmt,
                    build_ui_layouts_json(
                        base_arc,
                        r["items"],
                        lambda a, ph, fn: _resolve_img_pkg(a, ph, fn, _get_file_index(a)),
                        resource_id=rid,
                        code_bytes=img.read_code_bin() if rid == "LovePlusDemo/UI/Mail/layouts" else None,
                    ),
                )
            elif src == "dream_presentation_json":
                built[rid] = (
                    grp,
                    kind,
                    fmt,
                    build_dream_presentation_json(
                        base_arc,
                        r["profile"],
                        r["token"],
                        r["parts"],
                        lambda a, ph, fn: _resolve_img_pkg(a, ph, fn, _get_file_index(a)),
                    ),
                )
            elif src == "event_gallery_catalog":
                built[rid] = (grp, kind, fmt, build_event_gallery_catalog_json(img))
            elif src == "dream_gallery_catalog":
                built[rid] = (grp, kind, fmt, build_dream_gallery_catalog_json(img))
            elif src == "dream_runtime_catalog":
                built[rid] = (grp, kind, fmt, build_dream_runtime_catalog_json(img))
            elif src == "generated_mail":
                mail_arc = _pick_arc(True)
                built[rid] = (
                    grp,
                    kind,
                    fmt,
                    build_generated_mail_json(
                        img,
                        mail_arc,
                        lambda a, ph, fn: _resolve_img_pkg(a, ph, fn, _get_file_index(a)),
                        pkg_hint=int(r.get("pkg", 91)),
                    ),
                )
            elif src == "special_gallery_catalog":
                built[rid] = (
                    grp,
                    kind,
                    fmt,
                    build_special_gallery_catalog_json(
                        img,
                        base_arc,
                        lambda a, ph, fn: _resolve_img_pkg(a, ph, fn, _get_file_index(a)),
                    ),
                )
            elif src == "lover_quiz_catalog":
                built[rid] = (grp, kind, fmt, build_lover_quiz_catalog_json(img))
            elif src == "townmap_motion":
                built[rid] = (
                    grp,
                    kind,
                    fmt,
                    build_townmap_motion_json(
                        base_arc,
                        int(r["pkg"]),
                        lambda a, ph, fn: _resolve_img_pkg(a, ph, fn, _get_file_index(a)),
                    ),
                )
            elif src == "animated_character_glb":
                char_glb_rows.append(r)
            elif src == "embedded_native_materials":
                native_mat_rows.append(r)
            elif src == "capsule_gallery":
                # Reuse pre-generated CapsuleGallery if passed via extra_items, otherwise generate on demand
                if extra_items and any(x[1] == rid for x in extra_items):
                    continue
                # Generated cleanly from code.bin + TRB + sbin2
                from tools.LovePlusRomRebuild import rebuild_scenarios_data

                with tempfile.TemporaryDirectory(prefix="rd-cap-", dir=work) as cd:
                    rebuild_scenarios_data(rom, Path(cd), patch=patch, limit=1)
                    cap_p = Path(cd) / "native/CapsuleGallery_catalog.json"
                    if cap_p.is_file():
                        built[rid] = (grp, kind, fmt, cap_p.read_bytes())
            elif src == "native_motions_zip":
                buf = io.BytesIO()
                with zipfile.ZipFile(buf, "w", compression=zipfile.ZIP_STORED) as zf:
                    for g in range(base_arc.package_count):
                        pkg_name = f"Package_{g:05d}"
                        for fn in sorted(base_arc.files(g)):
                            if fn.endswith(".mot"):
                                raw_mot = base_arc.read(g, fn)
                                if len(raw_mot) > 0:
                                    zf.writestr(f"{pkg_name}/{fn}", raw_mot)
                built[rid] = (grp, kind, fmt, buf.getvalue())
            elif src == "romfs_raw":
                rel = r["romfs"]
                try:
                    raw = img.read_romfs_bytes(rel) if r.get("preferPatch", False) else img.read_base_romfs_bytes(rel)
                    built[rid] = (grp, kind, fmt, raw)
                except Exception:
                    skipped.append(rid)
            elif src == "img_raw":
                prefer_p = bool(r.get("preferPatch", False))
                arc = _pick_arc(prefer_p)
                g = _resolve_img_pkg(arc, int(r["pkg"]), r["name"], _get_file_index(arc))
                if g is None and prefer_p:
                    arc = base_arc
                    g = _resolve_img_pkg(arc, int(r["pkg"]), r["name"], _get_file_index(arc))
                if g is not None:
                    built[rid] = (grp, kind, fmt, arc.read(g, r["name"]))
                else:
                    skipped.append(rid)
            elif src == "texi_png":
                texi_rows.append(r)
            elif src == "l2mgtex_png":
                l2mgtex_rows.append(r)
            elif src in ("bclim_png", "bclim_crop_png", "bclan_json", "darc_raw"):
                darc_groups[(bool(r.get("preferPatch", False)), int(r["pkg"]), r["arc"])].append(r)
            elif src == "siren14_wav":
                voice_rows.append(r)
            elif src == "bcstm_ogg":
                bcstm_rows.append(r)
            elif src == "bcsar_sfx_ogg":
                sfx_rows.append(r)
            elif src == "gallery_thumb_cg":
                thumb_cg_rows.append(r)
            elif src == "gallery_thumb_dream":
                thumb_dream_rows.append(r)

        # Decode TEXI PNGs in parallel
        texi_payloads: list[tuple[dict[str, Any], bytes, bytes]] = []
        for r in texi_rows:
            prefer_p = bool(r.get("preferPatch", False))
            arc = _pick_arc(prefer_p)
            g = _resolve_img_pkg(arc, int(r["pkg"]), r["name"], _get_file_index(arc))
            if g is None and prefer_p:
                arc = base_arc
                g = _resolve_img_pkg(arc, int(r["pkg"]), r["name"], _get_file_index(arc))
            if g is None:
                skipped.append(r["resource"])
                continue
            try:
                meta_b, tex_b = arc.read_texi_pair(g, r["name"])
                texi_payloads.append((r, meta_b, tex_b))
            except KeyError:
                skipped.append(r["resource"])

        def _run_texi(item: tuple[dict[str, Any], bytes, bytes]) -> tuple[dict[str, Any], bytes]:
            r, meta_b, tex_b = item
            im = decode_texi(meta_b, tex_b)
            if "cropBox" in r:
                im = im.crop(tuple(int(v) for v in r["cropBox"]))
            return r, image_to_png_bytes(im)

        with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, workers)) as pool:
            for r, png_b in pool.map(_run_texi, texi_payloads):
                built[r["resource"]] = (r["group"], r["kind"], r["format"], png_b)

        # Decode L2MGTEX PNGs in parallel
        l2_payloads: list[tuple[dict[str, Any], bytes]] = []
        for r in l2mgtex_rows:
            prefer_p = bool(r.get("preferPatch", False))
            arc = _pick_arc(prefer_p)
            g = _resolve_img_pkg(arc, int(r["pkg"]), r["name"], _get_file_index(arc))
            if g is None and prefer_p:
                arc = base_arc
                g = _resolve_img_pkg(arc, int(r["pkg"]), r["name"], _get_file_index(arc))
            if g is None:
                skipped.append(r["resource"])
                continue
            l2_payloads.append((r, arc.read(g, r["name"])))

        def _run_l2(item: tuple[dict[str, Any], bytes]) -> tuple[dict[str, Any], bytes]:
            r, raw_l2 = item
            return r, image_to_png_bytes(decode_l2mgtex(raw_l2))

        with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, workers)) as pool:
            for r, png_b in pool.map(_run_l2, l2_payloads):
                built[r["resource"]] = (r["group"], r["kind"], r["format"], png_b)

        # Decode DARC groups in parallel (each DARC extracted once!)
        darc_work_items: list[tuple[bytes, list[dict[str, Any]]]] = []
        for (prefer_patch, hint_pkg, arc_name), group_rows in darc_groups.items():
            arc = _pick_arc(prefer_patch)
            g = _resolve_img_pkg(arc, hint_pkg, arc_name, _get_file_index(arc))
            if g is None and prefer_patch:
                arc = base_arc
                g = _resolve_img_pkg(arc, hint_pkg, arc_name, _get_file_index(arc))
            if g is None:
                skipped.extend(r["resource"] for r in group_rows)
                continue
            darc_work_items.append((arc.read(g, arc_name), group_rows))

        def _run_darc_group(item: tuple[bytes, list[dict[str, Any]]]) -> list[tuple[dict[str, Any], bytes | None]]:
            raw_arc, group_rows = item
            out_list: list[tuple[dict[str, Any], bytes | None]] = []
            try:
                members = darc_files(raw_arc)
            except Exception:
                return [(r, None) for r in group_rows]
            # Cache decoded members within the same DARC (multiple logical IDs can alias the same texture)
            member_cache: dict[tuple[str, str, bool, tuple[int, ...] | None], bytes] = {}
            for r in group_rows:
                mname = r["member"]
                src = r["src"]
                swap_la = bool(r.get("swapLA", False))
                crop_box = tuple(int(v) for v in r["cropBox"]) if "cropBox" in r else None
                ckey = (src, mname, swap_la, crop_box)
                if ckey in member_cache:
                    out_list.append((r, member_cache[ckey]))
                    continue
                mbytes = members.get(mname)
                if mbytes is None:
                    out_list.append((r, None))
                    continue
                try:
                    if src == "bclim_png":
                        im = decode_bclim(mbytes)
                        if swap_la:
                            import numpy as np
                            from PIL import Image

                            arr_d = np.asarray(im.convert("RGBA"))
                            im = Image.fromarray(
                                np.stack([arr_d[:, :, 3], arr_d[:, :, 3], arr_d[:, :, 3], arr_d[:, :, 0]], axis=2)
                            )
                        payload = image_to_png_bytes(im)
                    elif src == "bclim_crop_png":
                        im = decode_bclim(mbytes)
                        if crop_box is not None and len(crop_box) == 4:
                            im = im.crop(crop_box)
                        payload = image_to_png_bytes(im)
                    elif src == "bclan_json":
                        payload = json.dumps(parse_bclan(mbytes), ensure_ascii=False, separators=(",", ":")).encode("utf-8")
                    else:
                        payload = mbytes
                    member_cache[ckey] = payload
                    out_list.append((r, payload))
                except Exception:
                    out_list.append((r, None))
            return out_list

        with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, workers)) as pool:
            for res_list in pool.map(_run_darc_group, darc_work_items):
                for r, payload in res_list:
                    if payload is not None:
                        built[r["resource"]] = (r["group"], r["kind"], r["format"], payload)
                    else:
                        skipped.append(r["resource"])

        # Decode Siren14 opening/reaction WAVs (239 voices)
        if voice_rows and resolved_decoder.is_file():
            idx_p = work / "Siren14voice.bin"
            dpb_p = work / "Siren14Voice.dpb"
            idx_p.write_bytes(img.read_romfs_bytes(ROMFS_VOICE_INDEX))
            dpb_p.write_bytes(img.read_romfs_bytes(ROMFS_VOICE_PARAMS))
            v_entries = read_index(idx_p, img.romfs_size(ROMFS_VOICE_BANK))
            v_params = read_parameters(dpb_p)
            v_jobs: list[tuple[dict[str, Any], bytes]] = []
            for r in voice_rows:
                vid = int(r["voiceId"])
                if 0 <= vid < len(v_entries):
                    ve = v_entries[vid]
                    v_jobs.append((r, img.read_romfs_slice(ROMFS_VOICE_BANK, ve.offset, ve.size)))
                else:
                    skipped.append(r["resource"])

            def _run_voice(item: tuple[dict[str, Any], bytes]) -> tuple[dict[str, Any], bytes]:
                r, raw_siren = item
                wav_p = work / f"rd_v_{int(r['voiceId']):06d}.wav"
                try:
                    decode_entry(raw_siren, wav_p, v_params, resolved_decoder.resolve())
                    return r, wav_p.read_bytes()
                finally:
                    wav_p.unlink(missing_ok=True)

            with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, workers)) as pool:
                for r, wav_b in pool.map(_run_voice, v_jobs):
                    built[r["resource"]] = (r["group"], r["kind"], r["format"], wav_b)

        # Decode BCSTM -> OGG (uses pure-Python decode_bcstm, zero vgmstream-cli!)
        if bcstm_rows and shutil.which("ffmpeg") is not None:
            by_romfs: dict[str, list[dict[str, Any]]] = defaultdict(list)
            for r in bcstm_rows:
                by_romfs[r["romfs"]].append(r)
            for rel, sub_rows in by_romfs.items():
                raw_bcstm = img.read_romfs_bytes(rel)
                bcstm_p = work / Path(rel).name
                bcstm_p.write_bytes(raw_bcstm)
                info = read_bcstm(bcstm_p)
                wav_b = decode_bcstm(raw_bcstm).to_wav_bytes()
                start_s = info.loop_start_seconds or 0.0
                for r in sub_rows:
                    part = r.get("part", "one_shot")
                    if part == "intro":
                        ogg_b = _encode_wav_bytes_to_ogg(wav_b, work, "intro", 0.0, start_s)
                    elif part == "loop":
                        ogg_b = _encode_wav_bytes_to_ogg(wav_b, work, "loop", start_s, info.duration_seconds)
                    else:
                        ogg_b = _encode_wav_bytes_to_ogg(wav_b, work, "one")
                    built[r["resource"]] = (r["group"], r["kind"], r["format"], ogg_b)

        # Decode BCSAR SFX -> OGG (checks CWAV/WSD first, then CSEQ via pure-Python SF2+MIDI!)
        if sfx_rows and shutil.which("ffmpeg") is not None:
            bcsar_raw = img.read_romfs_bytes("Plus/Sound/LP2_CTR.bcsar")
            bcsar_p = work / "LP2_CTR.bcsar"
            bcsar_p.write_bytes(bcsar_raw)
            bcsar = BcsarArchive(bcsar_raw, "LP2_CTR")
            wsd_map = bcsar.extract_wave_sounds()
            # Also map sequence bindings by sound name if any SFX is sequence-based
            csid_p = work / "LP2_CTR.csidbin"
            csid_p.write_bytes(img.read_romfs_bytes("Plus/Sound/LP2_CTR.csidbin"))
            from tools.LovePlusAudioSelectorContract import ARCHIVES, read_csid

            names = read_csid(csid_p, ARCHIVES["LP2_CTR"]["entry_count"], ARCHIVES["LP2_CTR"]["csid_sha256"])
            bindings = read_bcsar_sound_bindings(bcsar_p)
            seq_by_name = {
                nm: bindings[i]
                for i, nm in enumerate(names)
                if bindings[i].sound_kind == "sequence" and bindings[i].bank_index is not None and bindings[i].sequence_entry_offset is not None
            }
            for r in sfx_rows:
                sname = r["sound"]
                if sname in wsd_map:
                    ogg_b = _encode_wav_bytes_to_ogg(wsd_map[sname].to_wav_bytes(), work, sname)
                    built[r["resource"]] = (r["group"], r["kind"], r["format"], ogg_b)
                elif sname in seq_by_name:
                    b = seq_by_name[sname]
                    cseq_raw = bcsar.files.get(b.file_id, b"")
                    if cseq_raw[:4] == b"CSEQ":
                        cseq_p = work / f"{sname}.bcseq"
                        sf2_p = work / f"{sname}.sf2"
                        mid_p = work / f"{sname}.mid"
                        wav_p = work / f"{sname}.wav"
                        cseq_p.write_bytes(cseq_raw)
                        sf2_p.write_bytes(bcsar.build_bank_sf2(b.bank_index))
                        from tools.LovePlusAudioRender import (
                            initial_soundfont_patch,
                            resolve_zero_notes,
                            soundfont_natural_note_wait,
                        )
                        from tools.LovePlusSoundFont import SoundFont

                        sf = SoundFont(sf2_p)
                        ex = execute_bcseq(
                            read_bcseq(cseq_p),
                            b.sequence_entry_offset,
                            natural_note_wait=soundfont_natural_note_wait(sf),
                        )
                        zero_durations, _, _ = resolve_zero_notes(ex, sf)
                        init_p, init_b = initial_soundfont_patch(sf, ex)
                        write_execution_midi(
                            ex,
                            mid_p,
                            zero_note_duration_ticks=zero_durations,
                            program_patches={
                                ev.values[0]: sf.portable_patch(ev.values[0])
                                for ev in ex.events
                                if ev.kind == "program" and sf.portable_patch(ev.values[0]) is not None
                            },
                            initial_program_patch=(init_p, init_b),
                        )
                        render_midi_sf2_numpy(sf2_p, mid_p, wav_p)
                        ogg_b = _encode_wav_bytes_to_ogg(wav_p.read_bytes(), work, sname)
                        built[r["resource"]] = (r["group"], r["kind"], r["format"], ogg_b)
                    else:
                        skipped.append(r["resource"])
                else:
                    skipped.append(r["resource"])

        # Compose Gallery Thumbnails (429 Special CG + 60 Dream) purely from ROM images + gallery-thumbnail-crops.json
        if (thumb_cg_rows or thumb_dream_rows) and GALLERY_CROPS_PATH.is_file():
            from PIL import Image, ImageChops
            from tools.LovePlusBclytPreview import parse_bclyt

            crops_doc = json.loads(GALLERY_CROPS_PATH.read_text(encoding="utf-8"))
            thumb_size = int(crops_doc.get("size", 256))
            crops_map = crops_doc.get("crops", {})

            def _decode_single_recipe_row(src_row: dict[str, Any]) -> bytes | None:
                s_rid = src_row["resource"]
                if s_rid in built:
                    return built[s_rid][3]
                s_src = src_row["src"]
                arc = _pick_arc(bool(src_row.get("preferPatch", False)))
                if s_src == "bclim_png":
                    g = _resolve_img_pkg(arc, int(src_row["pkg"]), src_row["arc"], _get_file_index(arc))
                    if g is None:
                        return None
                    mbytes = darc_files(arc.read(g, src_row["arc"])).get(src_row["member"])
                    return image_to_png_bytes(decode_bclim(mbytes)) if mbytes else None
                if s_src == "texi_png":
                    g = _resolve_img_pkg(arc, int(src_row["pkg"]), src_row["name"], _get_file_index(arc))
                    if g is None:
                        return None
                    mb, tb = arc.read_texi_pair(g, src_row["name"])
                    return image_to_png_bytes(decode_texi(mb, tb))
                if s_src == "l2mgtex_png":
                    g = _resolve_img_pkg(arc, int(src_row["pkg"]), src_row["name"], _get_file_index(arc))
                    if g is None:
                        return None
                    return image_to_png_bytes(decode_l2mgtex(arc.read(g, src_row["name"])))
                return None

            def _finish_thumb(im_rgb: Any, spec: dict[str, Any]) -> bytes:
                rot = int(spec.get("rotation", 0))
                if rot:
                    im_rgb = im_rgb.rotate(rot, expand=True)
                x0, y0, x1, y1 = spec["crop"]
                cropped = im_rgb.crop((x0, y0, min(x1, im_rgb.width), min(y1, im_rgb.height)))
                resized = cropped.resize((thumb_size, thumb_size), Image.Resampling.LANCZOS)
                buf = io.BytesIO()
                resized.save(buf, format="PNG")
                return buf.getvalue()

            for r in thumb_cg_rows:
                spec = crops_map.get(r["cropKey"])
                if not spec:
                    skipped.append(r["resource"])
                    continue
                tex_name = spec["texture"]
                src_row = all_rows_by_id.get(f"LovePlusDemo/UI/Gallery/Special/Images/{tex_name}")
                src_png = _decode_single_recipe_row(src_row) if src_row else None
                if not src_png:
                    skipped.append(r["resource"])
                    continue
                with Image.open(io.BytesIO(src_png)) as im:
                    base_rgb = im.convert("RGB").crop((0, 0, int(spec["width"]), int(spec["height"])))
                built[r["resource"]] = (r["group"], r["kind"], r["format"], _finish_thumb(base_rgb, spec))

            def _compose_dream(pkg_hint: int) -> Any:
                canvas = Image.new("RGBA", (1536, 1536), (255, 255, 255, 255))
                g = _resolve_img_pkg(base_arc, pkg_hint, "HV_BG.arc", _get_file_index(base_arc))
                if g is None:
                    return None
                pkg_files = base_arc.files(g)

                def _render_folder(folder: str, blyt_name: str, offset: tuple[float, float] = (0.0, 0.0)) -> None:
                    arc_name = f"{folder}.arc"
                    if arc_name not in pkg_files:
                        return
                    members = darc_files(base_arc.read(g, arc_name))
                    blyt_raw = members.get(f"blyt/{blyt_name}.bclyt")
                    if not blyt_raw:
                        return
                    doc = parse_bclyt(blyt_raw)
                    mats = doc["materials"]
                    panes = doc["panes"]
                    pos_map: dict[int, tuple[float, float]] = {}
                    vis_map: dict[int, bool] = {}
                    scl_map: dict[int, tuple[float, float]] = {}
                    for pane in panes:
                        pid = pane["id"]
                        par = pane["parent"]
                        px, py = pos_map.get(par, offset) if par is not None else offset
                        sx, sy = scl_map.get(par, (1.0, 1.0)) if par is not None else (1.0, 1.0)
                        x, y = px + pane["x"] * sx, py + pane["y"] * sy
                        cur_sx, cur_sy = sx * pane["scale_x"], sy * pane["scale_y"]
                        pos_map[pid] = (x, y)
                        scl_map[pid] = (cur_sx, cur_sy)
                        vis = (vis_map.get(par, True) if par is not None else True) and pane["visible"] and bool(pane["alpha"])
                        vis_map[pid] = vis
                        if not vis:
                            continue
                        if pane["type"] == "pic1" and pane["material"] is not None:
                            mat = mats[pane["material"]]
                            if mat["maps"]:
                                tex_ref = mat["maps"][0]["texture"]
                                tex_stem = Path(tex_ref).stem
                                mb = members.get(f"timg/{tex_stem}.bclim") or members.get(f"timg/{tex_ref}")
                                if mb:
                                    layer = decode_bclim(mb).convert("RGBA")
                                    sz = (max(1, round(pane["width"] * abs(cur_sx))), max(1, round(pane["height"] * abs(cur_sy))))
                                    layer = layer.resize(sz, Image.Resampling.LANCZOS)
                                    if pane["scale_x"] < 0:
                                        layer = layer.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
                                    if pane["scale_y"] < 0:
                                        layer = layer.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                                    if pane["rotation_z"]:
                                        layer = layer.rotate(pane["rotation_z"], Image.Resampling.BICUBIC, expand=True)
                                    color_a = pane["colors"][0][3] if pane.get("colors") else 255
                                    opacity = pane["alpha"] * color_a / 65025.0
                                    if opacity < 1.0:
                                        layer.putalpha(layer.getchannel("A").point(lambda v: round(v * opacity)))
                                    paste_xy = (round(768 + x - layer.width / 2), round(768 - y - layer.height / 2))
                                    if (pkg_hint, pane["name"]) in {(24, "Pic_BG04"), (32, "Pic_BG02"), (32, "Pic_BG03"), (32, "Pic_BG04"), (65, "Pic_A_EF")}:
                                        patch_im = canvas.crop((paste_xy[0], paste_xy[1], paste_xy[0] + layer.width, paste_xy[1] + layer.height))
                                        canvas.paste(ImageChops.screen(patch_im.convert("RGB"), layer.convert("RGB")).convert("RGBA"), paste_xy)
                                    else:
                                        canvas.alpha_composite(layer, paste_xy)
                        if pane["name"].startswith(("Pos_Eye", "Pos_Mouth")):
                            part = pane["name"][4:]
                            _render_folder("HV_" + part, part, (x, y))

                _render_folder("HV_BG", "BG")
                return canvas.convert("RGB")

            for r in thumb_dream_rows:
                spec = crops_map.get(r["cropKey"])
                if not spec:
                    skipped.append(r["resource"])
                    continue
                im_rgb = _compose_dream(int(spec["package"]))
                if im_rgb is None:
                    skipped.append(r["resource"])
                    continue
                built[r["resource"]] = (r["group"], r["kind"], r["format"], _finish_thumb(im_rgb, spec))

        # Assemble pre-animated multi-component Character GLBs (8 GLBs) purely from img.bin
        rebuilt_glbs: dict[str, bytes] = {}
        if char_glb_rows:
            _res_fn = lambda a, ph, fn: _resolve_img_pkg(a, ph, fn, _get_file_index(a))
            for r in char_glb_rows:
                try:
                    glb_bytes = build_animated_character_glb(
                        base_arc,
                        r["character"],
                        r["components"],
                        r["mots"],
                        _res_fn,
                        unit_scale=float(r.get("unitScale", 0.01)),
                    )
                    built[r["resource"]] = (r["group"], r["kind"], r["format"], glb_bytes)
                    rebuilt_glbs[r["resource"]] = glb_bytes
                except Exception:
                    skipped.append(r["resource"])

        # Sync the 3 opening_presentation_animated GLBs into performance/models/ (already built above, 0 extra cost)
        for ch_name in ("manaka", "nene", "rinko"):
            op_rid = f"LovePlusDemo/Characters/{ch_name}_opening_presentation_animated"
            if op_rid in rebuilt_glbs:
                pm_dst = output_rom_dir / "performance/models" / f"{ch_name}_opening_presentation_animated.glb"
                pm_dst.parent.mkdir(parents=True, exist_ok=True)
                pm_dst.write_bytes(rebuilt_glbs[op_rid])

        # Materialize loose runtime ui/ files (40 SD animated GLBs, 270 PNGs, 137 BCLAN JSONs) directly from img.bin
        loose_written = 0
        loose_rows_all = list(recipe.get("looseFiles", []))
        if skip_unchanged_loose_glbs:
            loose_rows_all = [lr for lr in loose_rows_all if lr.get("src") != "single_animated_glb"]
        if limit is not None and loose_rows_all:
            l_by_src: dict[str, list[dict[str, Any]]] = defaultdict(list)
            for lr in loose_rows_all:
                l_by_src[lr["src"]].append(lr)
            loose_rows: list[dict[str, Any]] = []
            for sk in sorted(l_by_src):
                loose_rows.extend(l_by_src[sk][:limit])
        else:
            loose_rows = loose_rows_all

        if loose_rows:
            _res_fn = lambda a, ph, fn: _resolve_img_pkg(a, ph, fn, _get_file_index(a))
            loose_darc_cache: dict[tuple[bool, int, str], dict[str, bytes]] = {}
            for lr in loose_rows:
                lsrc = lr["src"]
                dst_p = output_rom_dir / lr["path"]
                dst_p.parent.mkdir(parents=True, exist_ok=True)
                try:
                    if lsrc == "single_animated_glb":
                        raw_l = build_single_animated_glb(
                            base_arc,
                            int(lr["pkg"]),
                            lr["stem"],
                            lr["mots"],
                            _res_fn,
                            unit_scale=float(lr.get("unitScale", 0.01)),
                        )
                    elif lsrc == "texi_png":
                        arc_l = _pick_arc(bool(lr.get("preferPatch", False)))
                        g = _resolve_img_pkg(arc_l, int(lr["pkg"]), lr["name"], _get_file_index(arc_l))
                        if g is None:
                            skipped.append(lr["path"])
                            continue
                        meta_b, tex_b = arc_l.read_texi_pair(g, lr["name"])
                        raw_l = image_to_png_bytes(decode_texi(meta_b, tex_b))
                    elif lsrc == "l2mgtex_png":
                        arc_l = _pick_arc(bool(lr.get("preferPatch", False)))
                        g = _resolve_img_pkg(arc_l, int(lr["pkg"]), lr["name"], _get_file_index(arc_l))
                        if g is None:
                            skipped.append(lr["path"])
                            continue
                        raw_l = image_to_png_bytes(decode_l2mgtex(arc_l.read(g, lr["name"])))
                    elif lsrc in ("bclim_png", "bclan_json"):
                        pp = bool(lr.get("preferPatch", False))
                        arc_l = _pick_arc(pp)
                        g = _resolve_img_pkg(arc_l, int(lr["pkg"]), lr["arc"], _get_file_index(arc_l))
                        if g is None:
                            skipped.append(lr["path"])
                            continue
                        ck = (pp, g, lr["arc"])
                        if ck not in loose_darc_cache:
                            loose_darc_cache[ck] = darc_files(arc_l.read(g, lr["arc"]))
                        mb = loose_darc_cache[ck].get(lr["member"])
                        if mb is None:
                            skipped.append(lr["path"])
                            continue
                        if lsrc == "bclim_png":
                            raw_l = image_to_png_bytes(decode_bclim(mb))
                        else:
                            raw_l = json.dumps(parse_bclan(mb), ensure_ascii=False, separators=(",", ":")).encode("utf-8")
                    elif lsrc == "solid_1x1_png":
                        from PIL import Image

                        px = tuple(int(c) for c in lr["rgba"])
                        raw_l = image_to_png_bytes(Image.new("RGBA", (1, 1), px))
                    else:
                        skipped.append(lr["path"])
                        continue
                    dst_p.write_bytes(raw_l)
                    loose_written += 1
                except Exception:
                    skipped.append(lr["path"])

        # Build Characters/NativeMaterials purely from the rebuilt GLBs + img.bin TEXIs
        if native_mat_rows:
            from tools.LovePlusRomDerivedBuilders import canonical_code_sha256

            _res_fn = lambda a, ph, fn: _resolve_img_pkg(a, ph, fn, _get_file_index(a))
            code_sha = canonical_code_sha256(img.read_code_bin())
            for r in native_mat_rows:
                try:
                    nm_bytes = build_embedded_native_materials_json(
                        base_arc,
                        rebuilt_glbs,
                        r["textures"],
                        r.get("materialContractSha", ""),
                        code_sha,
                        _res_fn,
                    )
                    built[r["resource"]] = (r["group"], r["kind"], r["format"], nm_bytes)
                except Exception:
                    skipped.append(r["resource"])

    # Merge any caller-provided extra_items (e.g. CapsuleGallery already built in stage)
    if extra_items:
        for grp, rid, kind, fmt, raw in extra_items:
            if skip_groups and grp in skip_groups:
                continue
            if rid not in built:
                built[rid] = (grp, kind, fmt, raw)

    # Pack all built items into per-group 64 MiB sharded .lpar packs + rom-index.json
    by_group: dict[str, list[tuple[str, str, str, bytes]]] = defaultdict(list)
    for rid, (grp, kind, fmt, raw) in sorted(built.items()):
        by_group[grp].append((rid, kind, fmt, raw))

    packs_meta: list[dict[str, Any]] = []
    index_entries: list[dict[str, Any]] = []
    total_raw = 0
    total_stored = 0

    for grp in sorted(by_group):
        shard_idx = 0
        shard_rel = f"rom/packs/{grp}-{shard_idx:03d}.lpar"
        shard_path = packs_dir / f"{grp}-{shard_idx:03d}.lpar"
        fh = shard_path.open("wb")
        fh.write(LPAR_MAGIC)
        hasher = hashlib.sha256(LPAR_MAGIC)
        shard_size = len(LPAR_MAGIC)

        def _finish_shard() -> None:
            fh.close()
            packs_meta.append({
                "path": shard_rel,
                "size": shard_path.stat().st_size,
                "sha256": hasher.hexdigest(),
            })

        for rid, kind, fmt, raw in by_group[grp]:
            total_raw += len(raw)
            if fmt in ("json", "bytes", "glb", "wav"):
                comp = _deflate_raw(raw)
                if len(comp) < len(raw):
                    payload, comp_kind = comp, "deflate"
                else:
                    payload, comp_kind = raw, "none"
            else:
                payload, comp_kind = raw, "none"

            if shard_size > len(LPAR_MAGIC) and shard_size + len(payload) > SHARD_LIMIT_BYTES:
                _finish_shard()
                shard_idx += 1
                shard_rel = f"rom/packs/{grp}-{shard_idx:03d}.lpar"
                shard_path = packs_dir / f"{grp}-{shard_idx:03d}.lpar"
                fh = shard_path.open("wb")
                fh.write(LPAR_MAGIC)
                hasher = hashlib.sha256(LPAR_MAGIC)
                shard_size = len(LPAR_MAGIC)

            offset = shard_size
            fh.write(payload)
            hasher.update(payload)
            shard_size += len(payload)
            total_stored += len(payload)
            rec: dict[str, Any] = {
                "resource": rid,
                "pack": shard_rel,
                "offset": offset,
                "length": len(payload),
                "kind": kind,
                "format": fmt,
            }
            if comp_kind != "none":
                rec["compression"] = comp_kind
                rec["uncompressedLength"] = len(raw)
            index_entries.append(rec)

        _finish_shard()

    index_entries.sort(key=lambda r: r["resource"])
    packs_meta.sort(key=lambda r: r["path"])
    if emit_patch_index:
        patch_doc = {
            "schema": ROM_INDEX_PATCH_SCHEMA,
            "replacedGroups": sorted(by_group.keys()),
            "replacedPacks": [p["path"] for p in packs_meta],
            "packs": packs_meta,
            "entries": index_entries,
        }
        (output_rom_dir / "rom-index.patch.json").write_text(
            json.dumps(patch_doc, ensure_ascii=False, separators=(",", ":")) + "\n",
            encoding="utf-8",
        )
    else:
        index_doc = {
            "schema": ROM_INDEX_SCHEMA,
            "packs": packs_meta,
            "entries": index_entries,
        }
        (output_rom_dir / "rom-index.json").write_text(
            json.dumps(index_doc, ensure_ascii=False, separators=(",", ":")) + "\n",
            encoding="utf-8",
        )
    return {
        "packs": len(packs_meta),
        "entries": len(index_entries),
        "looseFilesWritten": loose_written,
        "skipped": len(skipped),
        "rawBytes": total_raw,
        "storedBytes": total_stored,
        "sampleSkipped": skipped[:10],
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_gen = sub.add_parser("generate", help="Author-time: generate 0%-copyrighted rom-direct recipe from ROM + baseline")
    p_gen.add_argument("--rom", type=Path, required=True)
    p_gen.add_argument("--patch", type=Path)
    p_gen.add_argument("--baseline", type=Path, default=ROOT / "resource")
    p_gen.add_argument("--output", type=Path, default=DEFAULT_RECIPE_PATH)
    p_gen.add_argument("--workers", type=int, default=8)

    p_exec = sub.add_parser("execute", help="Player-time: rebuild rom/packs/*.lpar + rom-index.json from ROM + recipe")
    p_exec.add_argument("--rom", type=Path, required=True)
    p_exec.add_argument("--patch", type=Path)
    p_exec.add_argument("--recipe", type=Path, default=DEFAULT_RECIPE_PATH)
    p_exec.add_argument("--decoder", type=Path, default=DEFAULT_FFMPEG)
    p_exec.add_argument("--output", type=Path, required=True)
    p_exec.add_argument("--limit", type=int)
    p_exec.add_argument("--workers", type=int, default=4)

    args = parser.parse_args(argv)
    if args.cmd == "generate":
        rep = generate_recipe(args.rom, args.baseline, args.output, patch=args.patch, workers=args.workers)
    else:
        rep = execute_recipe(
            args.rom,
            args.output,
            patch=args.patch,
            recipe_path=args.recipe,
            decoder=args.decoder,
            limit=args.limit,
            workers=args.workers,
        )
    print(json.dumps(rep, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
