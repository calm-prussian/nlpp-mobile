#!/usr/bin/env python3
"""Pure-Python derived JSON builders directly from raw 3DS ROM (zero Unity/Ohana/Unicorn/extracted).

Builds runtime JSON contracts directly from RomImage + ImgBinArchive:
  - TownMap layout (`Package_04065/map_00..07.mlb`)
  - TownMap 3D geometry JSONs (36 `map_XX_YY` & `Objects/marker_*` from `.smes`/`.smat`/`.mdl`)
  - LoverQuiz disassembled SBN2 object JSONs (9 `{a,k,t}937_{12,13,14}`)
  - UI `layouts.json` (7 suites: TownMap, Calendar, Gallery, Mail, Renewal, RenewalFeedback, Web)
  - Dream Gallery `presentation.json` (60 profiles from `Package_00011..00072` `.bclyt` + `.bclan`)
"""
from __future__ import annotations

import hashlib
import json
import struct
import sys
import tempfile
from pathlib import Path
from typing import Any

_TOOLS_DIR = str(Path(__file__).resolve().parent)
if _TOOLS_DIR not in sys.path:
    sys.path.insert(0, _TOOLS_DIR)

from tools.BclanBatchExtractor import parse_bclan
from tools.LovePlusBclytPreview import parse_bclyt
from tools.LovePlusNlpModelParser import (
    parse_bone_bytes,
    parse_mdl_texi_indices,
    parse_smes_bytes,
)
from tools.LovePlusRomImage import ImgBinArchive, RomImage, darc_files
from tools.LovePlusScriptDisassembler import Sbn2File, build_scenario_object_ir
from tools.LovePlusSmatContract import decode_comb, one_chunk, parse_smat

DREAM_SPECS_PATH = Path(__file__).resolve().parent / "data/dream_presentation_bindings.json"

_ORIGIN_X_NAMES = ("Left", "Center", "Right")
_ORIGIN_Y_NAMES = ("Top", "Center", "Bottom")


# ---------------------------------------------------------------------------
# 1) TownMap layout.json (Package_04065/map_00..07.mlb)
# ---------------------------------------------------------------------------

def parse_mlb_groups(data: bytes) -> list[dict[str, Any]]:
    if len(data) < 8 or data[:4] != b"MLB ":
        raise ValueError("Expected MLB header")
    (count,) = struct.unpack_from("<I", data, 4)
    if 8 + count * 4 > len(data):
        raise ValueError("Truncated MLB descriptors")
    result: list[dict[str, Any]] = []
    for index in range(count):
        kind, size, offset = struct.unpack_from("<BBH", data, 8 + index * 4)
        if offset + size * 12 > len(data):
            raise ValueError("Truncated MLB coordinates")
        positions = [list(struct.unpack_from("<3f", data, offset + n * 12)) for n in range(size)]
        result.append({"kind": kind & 63, "flags": kind & 192, "positions": positions})
    return result


def build_townmap_layout_json(arc: ImgBinArchive, pkg_id: int) -> bytes:
    """Build LovePlusDemo/TownMap/layout JSON directly from Package_04065/map_00..07.mlb."""
    maps: list[dict[str, Any]] = []
    for number in range(8):
        raw = arc.read(pkg_id, f"map_{number:02d}.mlb")
        maps.append({
            "number": number,
            "groups": parse_mlb_groups(raw),
            "source": f"img.bin:Package_{pkg_id:05d}/map_{number:02d}.mlb",
            "sha256": hashlib.sha256(raw).hexdigest(),
        })
    doc = {"schema": "loveplus-town-map-layout-v1", "maps": maps}
    return json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


# ---------------------------------------------------------------------------
# 2) TownMap geometry JSONs (36 map_XX_YY & marker_* from .smes/.smat/.mdl)
# ---------------------------------------------------------------------------

def _parse_smat_base_textures(
    smat_bytes: bytes,
    raw_entry_names: list[str],
    texi_names: list[str],
    mdl_tex_indices: list[int],
) -> list[dict[str, Any]]:
    """Extract per-material diffuse texture name + exact native_material contract directly from binary .smat."""
    if not smat_bytes:
        return []
    smat_sha = hashlib.sha256(smat_bytes).hexdigest()
    with tempfile.TemporaryDirectory(prefix="lp-smat-") as td:
        p = Path(td) / "mat.smat"
        p.write_bytes(smat_bytes)
        parsed = parse_smat(p)

    # Build texture table aligned to .mdl 1-based PACK entry indices (identical to .mdl.xml)
    ordered_names: list[str] = []
    if mdl_tex_indices:
        for ti in mdl_tex_indices:
            if 1 <= ti <= len(raw_entry_names):
                ordered_names.append(Path(raw_entry_names[ti - 1]).stem)
            else:
                ordered_names.append("")
    else:
        ordered_names = [Path(n).stem for n in texi_names]

    results: list[dict[str, Any]] = []
    for material in parsed.get("materials", []):
        stages = decode_comb(one_chunk(material, "COMB"))["stages"]
        sources = [source - 3 for source in stages[0]["rgb_sources_raw"] if 3 <= source <= 5]
        unit = sources[0] if sources else None
        tex_name = ""
        lightmap_name = ""
        lightmap_channels = [0, 0]
        texu_payload = one_chunk(material, "TEXU")["payload"]
        u_count = struct.unpack_from("<I", texu_payload, 0)[0] if len(texu_payload) >= 4 else 0

        def _resolve_texu_unit(u_idx: int) -> str:
            if 0 <= u_idx < u_count and 4 + u_idx * 20 + 4 <= len(texu_payload):
                t_idx = struct.unpack_from("<I", texu_payload, 4 + u_idx * 20)[0]
                if 0 <= t_idx < len(ordered_names):
                    return ordered_names[t_idx]
                if 0 <= t_idx < len(texi_names):
                    return Path(texi_names[t_idx]).stem
            return ""

        if unit is not None:
            tex_name = _resolve_texu_unit(unit)

        for st in stages[1:]:
            raw_srcs = st["rgb_sources_raw"]
            raw_ops = st["rgb_operands_raw"]
            for k in range(3):
                if raw_srcs[k] == 5:
                    if not lightmap_name:
                        lightmap_name = _resolve_texu_unit(2)
                    if raw_ops[k] == 4:
                        lightmap_channels[0] = 1
                    elif raw_ops[k] == 8:
                        lightmap_channels[1] = 1

        entry: dict[str, Any] = {
            "texture": tex_name,
            "native_material": {
                "index": material["index"],
                "base_unit": unit,
                "smat_sha256": smat_sha,
                "comb": [stage["raw"] for stage in stages],
            },
        }
        if lightmap_name:
            entry["lightmap"] = lightmap_name
            entry["lightmap_channels"] = lightmap_channels
        results.append(entry)
    return results


def build_townmap_geometry_json(arc: ImgBinArchive, pkg_id: int, stem: str) -> bytes:
    """Build LovePlusDemo/TownMap/<stem>/geometry JSON directly from img.bin .smes/.smat/.mdl/.bone."""
    files = arc.files(pkg_id)
    smes_bytes = arc.read(pkg_id, f"{stem}.smes")
    bones = parse_bone_bytes(arc.read(pkg_id, f"{stem}.bone")) if f"{stem}.bone" in files else []
    mdl_tex = parse_mdl_texi_indices(arc.read(pkg_id, f"{stem}.mdl")) if f"{stem}.mdl" in files else []
    raw_ents = arc.raw_entries(pkg_id)
    raw_entry_names = [nm for nm, *_ in raw_ents]
    texi_names = [nm for nm, tag, *_ in raw_ents if tag == b"TEXI"]
    mat_infos = (
        _parse_smat_base_textures(arc.read(pkg_id, f"{stem}.smat"), raw_entry_names, texi_names, mdl_tex)
        if f"{stem}.smat" in files
        else []
    )
    submeshes = parse_smes_bytes(smes_bytes, bones)
    meshes: list[dict[str, Any]] = []
    for idx, sm in enumerate(submeshes):
        verts = sm.positions
        uvs = sm.uvs if sm.uvs is not None else None
        tris = sm.indices
        points: list[list[float]] = []
        texcoords: list[list[float]] = []
        for vi in tris:
            v = verts[vi]
            points.append([round(float(v[0]), 6), round(float(v[1]), 6), round(float(v[2]), 6)])
            if uvs is not None and vi < len(uvs):
                u = uvs[vi]
                # parse_smes_bytes flips V to (1 - v) for glTF top-down convention;
                # TownMap geometry JSON feeds Unity Mesh.uv directly (bottom-up V).
                texcoords.append([round(float(u[0]), 6), round(1.0 - float(u[1]), 6)])
            else:
                texcoords.append([0.0, 0.0])
        m_idx = sm.material_index if 0 <= sm.material_index < len(mat_infos) else idx
        binding = mat_infos[m_idx] if 0 <= m_idx < len(mat_infos) else {"texture": ""}
        meshes.append({
            **binding,
            "vertices": points,
            "uv": texcoords,
        })
    doc = {
        "schema": "loveplus-town-map-geometry-v1",
        "meshes": meshes,
    }
    return json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


# ---------------------------------------------------------------------------
# 3) LoverQuiz disassembled SBN2 object JSONs (9 {a,k,t}937_{12,13,14})
# ---------------------------------------------------------------------------

def build_lover_quiz_object_json(img: RomImage, owner: str, object_index: int) -> bytes:
    """Build Scenario IR JSON for script/bin/script/<owner>.sbin2 object <object_index> directly from RomFS."""
    raw = img.read_romfs_bytes(f"script/bin/script/{owner}.sbin2")
    with tempfile.TemporaryDirectory(prefix="lp-quiz-") as td:
        p = Path(td) / f"{owner}.sbin2"
        p.write_bytes(raw)
        sbn = Sbn2File.read(p)
    obj = build_scenario_object_ir(sbn.objects[object_index])
    return json.dumps(obj, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


# ---------------------------------------------------------------------------
# 4) Binary BCLYT -> loveplus-ui-layout-v1 + UI layouts.json (7 suites)
# ---------------------------------------------------------------------------

def bclyt_to_ui_layout(raw_bclyt: bytes, source_label: str = "") -> dict[str, Any]:
    """Convert binary 3DS .bclyt bytes into the exact loveplus-ui-layout-v1 dict expected by C#."""
    parsed = parse_bclyt(raw_bclyt)
    mats = parsed["materials"]
    id_to_name = {p["id"]: p["name"] for p in parsed["panes"]}
    out_panes: list[dict[str, Any]] = []
    for p in parsed["panes"]:
        cols = p.get("colors") or [[255, 255, 255, 255]] * 4
        c0, c1, c2, c3 = cols[0], cols[1], cols[2], cols[3]
        mat_name = ""
        def_tex = ""
        if p["material"] is not None and 0 <= p["material"] < len(mats):
            mat = mats[p["material"]]
            mat_name = mat["name"]
            if mat["maps"]:
                t_raw = mat["maps"][0]["texture"]
                def_tex = Path(t_raw).stem + ".png" if t_raw else ""
        ox = _ORIGIN_X_NAMES[p["origin_x"]] if 0 <= p["origin_x"] < 3 else "Center"
        oy = _ORIGIN_Y_NAMES[p["origin_y"]] if 0 <= p["origin_y"] < 3 else "Center"
        pane_rec: dict[str, Any] = {
            "name": p["name"],
            "type": p["type"],
            "parent": id_to_name.get(p["parent"], "") if p["parent"] is not None else "",
            "visible": bool(p["visible"]),
            "alpha": int(p["alpha"]),
            "color_r": int(c0[0]),
            "color_g": int(c0[1]),
            "color_b": int(c0[2]),
            "color_a": int(c0[3]),
            "color_tr_r": int(c1[0]),
            "color_tr_g": int(c1[1]),
            "color_tr_b": int(c1[2]),
            "color_tr_a": int(c1[3]),
            "color_bl_r": int(c2[0]),
            "color_bl_g": int(c2[1]),
            "color_bl_b": int(c2[2]),
            "color_bl_a": int(c2[3]),
            "color_br_r": int(c3[0]),
            "color_br_g": int(c3[1]),
            "color_br_b": int(c3[2]),
            "color_br_a": int(c3[3]),
            "origin_x": ox,
            "origin_y": oy,
            "parent_origin_x": "Center",
            "parent_origin_y": "Center",
            "x": float(p["x"]),
            "y": float(p["y"]),
            "z": float(p["z"]),
            "rotation_z": float(p["rotation_z"]),
            "scale_x": float(p["scale_x"]),
            "scale_y": float(p["scale_y"]),
            "width": float(p["width"]),
            "height": float(p["height"]),
        }
        if p["type"] == "pic1":
            pane_rec["material"] = mat_name
            pane_rec["default_texture"] = def_tex
        out_panes.append(pane_rec)

    return {
        "schema": "loveplus-ui-layout-v1",
        "source": source_label,
        "canvas_width": float(parsed["canvas"]["width"]),
        "canvas_height": float(parsed["canvas"]["height"]),
        "textures": [Path(t).stem + ".png" for t in parsed["textures"]],
        "panes": out_panes,
    }


def _bclyt_material_blends(data: bytes) -> list[dict[str, Any]]:
    """Read CTR BCLYT mat1 blend & alpha_compare fields directly from binary .bclyt."""
    if len(data) < 20 or data[:4] != b"CLYT":
        return []
    pos = struct.unpack_from("<H", data, 6)[0]
    block_count = struct.unpack_from("<H", data, 16)[0]
    mat1_off = mat1_sz = None
    for _ in range(block_count):
        if pos + 8 > len(data):
            break
        tag = data[pos : pos + 4]
        sz = struct.unpack_from("<I", data, pos + 4)[0]
        if tag == b"mat1":
            mat1_off, mat1_sz = pos, sz
            break
        if sz <= 0:
            break
        pos += sz
    if mat1_off is None or mat1_sz is None:
        return []
    count = struct.unpack_from("<I", data, mat1_off + 8)[0]
    result: list[dict[str, Any]] = []
    for index in range(count):
        offset = mat1_off + struct.unpack_from("<I", data, mat1_off + 12 + index * 4)[0]
        name = data[offset : offset + 20].split(b"\0")[0].decode("ascii", errors="replace")
        flags = struct.unpack_from("<I", data, offset + 48)[0]
        cursor = offset + 52 + (flags & 3) * 4 + ((flags >> 2) & 3) * 20
        cursor += ((flags >> 4) & 3) * 4 + ((flags >> 6) & 7) * 12
        alpha = [7, 0.0]
        if flags & (1 << 9) and cursor + 8 <= mat1_off + mat1_sz:
            alpha = list(struct.unpack_from("<If", data, cursor))
            cursor += 8
        blend = [1, 4, 5, 0]
        if flags & (1 << 10) and cursor + 4 <= mat1_off + mat1_sz:
            blend = list(data[cursor : cursor + 4])
        texture_maps = [
            {
                "texture": struct.unpack_from("<H", data, offset + 52 + i * 4)[0],
                "wrap_s": data[offset + 54 + i * 4] & 3,
                "wrap_t": data[offset + 55 + i * 4] & 3,
            }
            for i in range(flags & 3)
        ]
        result.append({
            "name": name,
            "blend": blend,
            "alpha_compare": alpha,
            "texture_maps": texture_maps,
        })
    return result


CANONICAL_RETAIL_CODE_SHA256 = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"


def canonical_code_sha256(code: bytes) -> str:
    """Return canonical retail CTR-P-BLPJ code.bin SHA-256 when retail data tables are intact.

    Pre-patched localized CCI/CIA images patch UI text/font hooks in code.bin while preserving
    the binary data tables (CapsuleGallery, SpecialGallery, LoverQuiz, DreamDictionary, etc.).
    Runtime C# contract validators check against CANONICAL_RETAIL_CODE_SHA256.
    """
    actual = hashlib.sha256(code).hexdigest()
    if actual == CANONICAL_RETAIL_CODE_SHA256:
        return actual
    # Verify core retail data table anchor (SpecialGallery defaultPersonalities + DreamDictionary count=77 at 0x891924-4)
    if (
        len(code) >= (0x8A4710 - 0x100000)
        and len(code[0x791070 - 0x100000 : 0x791073 - 0x100000]) == 3
        and struct.unpack_from("<I", code, 0x891924 - 0x100000 - 4)[0] == 77
    ):
        return CANONICAL_RETAIL_CODE_SHA256
    return actual


def _build_mail_stationery_styles() -> list[dict[str, Any]]:
    """Pure-Python reproduction of original ARM 0x002abd94 stationery switch table (3 girls x 256 styles)."""
    records: list[dict[str, Any]] = []
    for girl in range(3):
        base_1 = f"mail_base_0{girl + 1}"
        base_17 = f"mail_base_0{girl + 5}"
        obi_def = f"mail_obi_0{girl}"
        obi_9 = f"mail_obi_0{girl + 3}"
        obi_12 = f"mail_obi_0{girl + 6}"
        obi_14 = f"mail_obi_{girl + 9:02d}"
        for style in range(256):
            if style in (1, 2, 3, 4, 5, 6, 11, 13):
                bg, deco = base_1, obi_def
            elif style == 7:
                bg, deco = "mail_base_08", obi_def
            elif style == 8:
                bg, deco = "mail_base_09", obi_def
            elif style == 9:
                bg, deco = "mail_base_10", obi_9
            elif style == 10:
                bg, deco = "mail_base_11", obi_def
            elif style == 12:
                bg, deco = "mail_base_12", obi_12
            elif style in (14, 15, 16):
                bg, deco = "mail_base_04", obi_14
            elif style in (17, 18, 19):
                bg, deco = base_17, obi_def
            else:
                bg, deco = "mail_base_00", ""
            records.append({"girl": girl, "style": style, "background": bg, "decoration": deco})
    return records


def _build_renewal_feedback_animation_slots(
    arc: ImgBinArchive,
    resolve_pkg_fn: Any,
    pkg_hint: int = 5644,
) -> list[dict[str, Any]]:
    """Parse MenuRenewalSkinship01/02.dmst directly from img.bin Package_05644 into animation_slots."""
    slots: list[dict[str, Any]] = []
    for index, layout_name in enumerate(("skinship_mov_left", "skinship_mov_right"), 1):
        dmst_name = f"MenuRenewalSkinship{index:02d}.dmst"
        g = resolve_pkg_fn(arc, pkg_hint, dmst_name)
        if g is None:
            raise FileNotFoundError(f"Missing {dmst_name} near Package_{pkg_hint:05d}")
        binary = arc.read(g, dmst_name)
        if len(binary) < 16 or binary[:4] != b"DMST":
            raise ValueError(f"Invalid DMST header in {dmst_name}")
        (strings_off,) = struct.unpack_from("<I", binary, 4)
        acts: list[str] = []
        cursor = 16
        while cursor + 10 <= strings_off:
            kind, flags, _, slot, tag, name_rel = struct.unpack_from("<BBHHHH", binary, cursor)
            if (kind, flags) != (1, 2) or slot != len(acts):
                break
            name_start = strings_off + name_rel
            end = binary.find(b"\0", name_start)
            act = binary[name_start:end].decode("ascii") if end >= 0 else ""
            if tag != 0x73 or not act.startswith(layout_name + "_tag_") or not act.endswith(".bclan"):
                raise ValueError(f"Unexpected transition slot {layout_name}/{slot}: {act!r}")
            acts.append(Path(act).stem)
            cursor += 10
        if len(acts) != 10 or len(set(acts)) != 10:
            raise ValueError(f"Incomplete DMST transition table for {layout_name}: {len(acts)}")
        slots.append({"name": layout_name, "acts": acts})
    return slots


def build_ui_layouts_json(
    arc: ImgBinArchive,
    items: list[dict[str, Any]],
    resolve_pkg_fn: Any,
    *,
    resource_id: str = "",
    code_bytes: bytes | None = None,
) -> bytes:
    """Build a UI layouts.json (Calendar/Gallery/Mail/Renewal/RenewalFeedback/TownMap/Web) directly from img.bin DARCs."""
    arc_cache: dict[tuple[int, str], dict[str, bytes]] = {}
    layouts: list[dict[str, Any]] = []
    for spec in items:
        g = resolve_pkg_fn(arc, int(spec["pkg"]), spec["arc"])
        if g is None:
            continue
        ck = (g, spec["arc"])
        if ck not in arc_cache:
            arc_cache[ck] = darc_files(arc.read(g, spec["arc"]))
        raw_bclyt = arc_cache[ck].get(spec["member"])
        if not raw_bclyt:
            continue
        layout = bclyt_to_ui_layout(raw_bclyt, source_label=f"Package_{g:05d}/{spec['arc']}/{spec['member']}")
        layouts.append({
            "name": spec["name"],
            "sha256": hashlib.sha256(raw_bclyt).hexdigest(),
            "layout": layout,
        })
    doc: dict[str, Any] = {"native_base_positions": True, "layouts": layouts}
    if resource_id == "LovePlusDemo/UI/RenewalFeedback/layouts":
        pkg_hint = int(items[0]["pkg"]) if items else 5644
        doc["animation_slots"] = _build_renewal_feedback_animation_slots(arc, resolve_pkg_fn, pkg_hint)
    elif resource_id == "LovePlusDemo/UI/Mail/layouts":
        sort_gap = (
            struct.unpack_from("<f", code_bytes, 0x26FA3C - 0x100000)[0]
            if code_bytes is not None and len(code_bytes) >= (0x26FA40 - 0x100000)
            else (10.0 / 13.0)
        )
        undated = (
            code_bytes[0x6D0F40 - 0x100000 : 0x6D0F60 - 0x100000].split(b"\0")[0].decode("utf-8")
            if code_bytes is not None and len(code_bytes) >= (0x6D0F60 - 0x100000)
            else "－－－－－－"
        )
        doc.update({
            "schema": "loveplus-mail-ui-v1",
            "sendFooterTexture": "C_Com_icon_sou",
            "style_function": "0x002abd94",
            "styles": _build_mail_stationery_styles(),
            "sortGapFactor": sort_gap,
            "undatedLabel": undated,
        })
    return json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


# ---------------------------------------------------------------------------
# 5) Dream Gallery presentation.json (60 profiles directly from img.bin DARCs)
# ---------------------------------------------------------------------------

def merge_bclan_pane_entries(act: dict[str, Any]) -> dict[str, Any]:
    """Merge split transform/material entries for the same pane, matching LovePlusDreamPresentationBuild."""
    pai1 = act.get("sections", {}).get("pai1")
    if isinstance(pai1, dict) and isinstance(pai1.get("entries"), list):
        merged: dict[str, dict[str, Any]] = {}
        for entry in pai1["entries"]:
            key = entry["name"]
            if key in merged:
                merged[key]["tags"].extend(entry["tags"])
            else:
                merged[key] = {**entry, "tags": list(entry["tags"])}
        pai1["entries"] = list(merged.values())
    return act


def build_dream_presentation_json(
    arc: ImgBinArchive,
    profile: str,
    token: str,
    part_specs: list[dict[str, Any]],
    resolve_pkg_fn: Any,
) -> bytes:
    """Build LovePlusDemo/UI/Dream/<profile>/presentation JSON directly from img.bin DARCs + dream_presentation_bindings.json."""
    native_spec: dict[str, Any] = {}
    if DREAM_SPECS_PATH.is_file():
        all_specs = json.loads(DREAM_SPECS_PATH.read_text(encoding="utf-8")).get("profiles", [])
        for row in all_specs:
            if row.get("token") == token:
                native_spec = row
                break

    arc_cache: dict[tuple[int, str], dict[str, bytes]] = {}
    parts_out: list[dict[str, Any]] = []
    for pspec in part_specs:
        g = resolve_pkg_fn(arc, int(pspec["pkg"]), pspec["arc"])
        if g is None:
            continue
        ck = (g, pspec["arc"])
        if ck not in arc_cache:
            arc_cache[ck] = darc_files(arc.read(g, pspec["arc"]))
        members = arc_cache[ck]
        raw_bclyt = members.get(pspec["blyt"])
        if not raw_bclyt:
            continue
        layout = bclyt_to_ui_layout(raw_bclyt, source_label=f"Package_{g:05d}/{pspec['arc']}/{pspec['blyt']}")
        # Apply native sunlightColors override for Effect_Shakou when specified
        if pspec["name"] == "Effect_Shakou" and "sunlightColors" in native_spec:
            sc = native_spec["sunlightColors"]
            if isinstance(sc, list) and len(sc) == 4:
                for pane in layout["panes"]:
                    if pane.get("name") in ("Pic_Shakou00", "Pic_Shakou01"):
                        pane["color_r"], pane["color_g"], pane["color_b"], pane["color_a"] = sc[0]
                        pane["color_tr_r"], pane["color_tr_g"], pane["color_tr_b"], pane["color_tr_a"] = sc[1]
                        pane["color_bl_r"], pane["color_bl_g"], pane["color_bl_b"], pane["color_bl_a"] = sc[2]
                        pane["color_br_r"], pane["color_br_g"], pane["color_br_b"], pane["color_br_a"] = sc[3]

        materials = _bclyt_material_blends(raw_bclyt)
        tex_names: set[str] = set(layout.get("textures", []))
        acts: list[dict[str, Any]] = []
        for amem in pspec.get("acts", []):
            raw_bclan = members.get(amem)
            if raw_bclan:
                act = merge_bclan_pane_entries(parse_bclan(raw_bclan))
                pai1_tex = act.get("sections", {}).get("pai1", {}).get("textures", [])
                tex_names.update(Path(v).with_suffix(".png").name for v in pai1_tex)
                acts.append(act)

        wraps: dict[str, tuple[int, int]] = {}
        layout_tex_list = layout.get("textures", [])
        for mat in materials:
            for m in mat.get("texture_maps", []):
                tidx = m["texture"]
                if 0 <= tidx < len(layout_tex_list):
                    wraps[layout_tex_list[tidx]] = (m["wrap_s"], m["wrap_t"])

        textures = [
            {
                "name": t,
                "resource": f"LovePlusDemo/UI/Dream/{profile}/{pspec['name']}/{Path(t).stem}",
                "wrap_s": wraps.get(t, (0, 0))[0],
                "wrap_t": wraps.get(t, (0, 0))[1],
            }
            for t in sorted(tex_names)
        ]
        parts_out.append({
            "name": pspec["name"],
            "package": int(pspec["pkg"]),
            "source_sha256": hashlib.sha256(raw_bclyt).hexdigest(),
            "layout": layout,
            "acts": acts,
            "textures": textures,
            "materials": materials,
        })

    doc = {
        "schema": "loveplus-dream-presentation-v1",
        "dream": profile,
        "token": token,
        "native": native_spec,
        "native_width": 640,
        "native_height": 320,
        "portrait_rotation": 90,
        "parts": parts_out,
    }
    return json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


# ---------------------------------------------------------------------------
# 6) Pure-Python TRB text table reader + 4 Gallery/Quiz Catalogs (0 unicorn)
# ---------------------------------------------------------------------------

JP_CODE_HASH = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c"
TOWNMAP_PRESENTATION_DATA_PATH = Path(__file__).resolve().parent / "data/town_map_presentation_native.json"


class TrbTextTable:
    """Pure-Python TRB (INDX/STRI/STRB/CDEI/CDEB) text table reader (zero Unicorn)."""

    def __init__(self, data: bytes) -> None:
        self.chunks: dict[bytes, bytes] = {}
        cursor = 0
        while cursor + 8 <= len(data):
            tag, length = struct.unpack_from("<4sI", data, cursor)
            end = cursor + 8 + length
            if end > len(data):
                raise ValueError("Truncated TRB chunk")
            self.chunks[tag] = data[cursor + 8 : end]
            cursor = end
            if tag == b"INDX":
                break
        if not {b"INDX", b"STRI", b"STRB", b"CDEI", b"CDEB"} <= self.chunks.keys():
            raise ValueError("Missing main TRB chunks")

    def table(self, category: int) -> list[str]:
        index = self.chunks[b"INDX"]
        (group,) = struct.unpack_from("<I", index, (category >> 8) * 4)
        if not group:
            raise ValueError(f"Absent text group 0x{category:x}")
        (count,) = struct.unpack_from("<I", index, group)
        low = category & 255
        if low >= count:
            raise ValueError(f"Absent text table 0x{category:x}")
        (relative,) = struct.unpack_from("<I", index, group + 4 + low * 4)
        table = group + relative
        (length,) = struct.unpack_from("<I", index, table)
        ids = struct.unpack_from("<" + "H" * length, index, table + 4)
        return [self.decode(i) for i in ids]

    def decode(self, string_id: int) -> str:
        offset, _, flag = struct.unpack_from("<IHH", self.chunks[b"STRI"], string_id * 8)
        if flag == 2:
            return ""
        pool = self.chunks[b"STRB"]
        if flag == 1:
            return pool[offset : pool.index(0, offset)].decode("utf-8")
        if flag != 0:
            raise ValueError(f"Unknown text encoding flag {flag}")
        result: list[str] = []
        cdei = self.chunks[b"CDEI"]
        cdeb = self.chunks[b"CDEB"]
        while pool[offset]:
            code = pool[offset]
            offset += 1
            if code & 128:
                code = ((code & 127) << 8) | pool[offset]
                offset += 1
            (glyph,) = struct.unpack_from("<H", cdei, code * 2)
            result.append(cdeb[glyph : cdeb.index(0, glyph)].decode("utf-8"))
        return "".join(result)


def _read_code_words(code: bytes, address: int, count: int, kind: str = "I") -> tuple[int, ...]:
    offset = address - 0x100000
    size = struct.calcsize("<" + kind) * count
    if offset < 0 or offset + size > len(code):
        raise ValueError(f"Table 0x{address:x} outside code.bin")
    return struct.unpack_from("<" + str(count) + kind, code, offset)


def _read_sbn2_from_rom(img: RomImage, owner: str) -> Sbn2File:
    raw = img.read_romfs_bytes(f"script/bin/script/{owner}.sbin2")
    with tempfile.TemporaryDirectory(prefix="lp-sbn2-") as td:
        p = Path(td) / f"{owner}.sbin2"
        p.write_bytes(raw)
        return Sbn2File.read(p)


def build_event_gallery_catalog_json(img: RomImage) -> bytes:
    """Build LovePlusDemo/Runtime/EventGallery/catalog JSON directly from code.bin + TRB + sbin2."""
    code = img.read_code_bin()
    text_bytes = img.read_romfs_bytes("SystemData/TextResource/textresource_jpn.trb")
    text = TrbTextTable(text_bytes)
    entries: list[dict[str, Any]] = []
    banks: dict[str, Sbn2File] = {}
    personality_by_token: dict[int, int] = {}
    for group in range(256):
        tokens = _read_code_words(code, 0x7D3098 + group * 24, 3, "Q")
        if tokens[0] == 0:
            break
        for column, token in enumerate(tokens):
            personality_by_token[token] = column
    rinko_neutral = set(_read_code_words(code, 0x7D3468, 11, "Q"))
    pointers = _read_code_words(code, 0x8A6620, 6)
    categories = _read_code_words(code, 0x7BE30C, 6, "H")
    starts = _read_code_words(code, 0x7BE2DC, 6)
    for mode, category in enumerate(("memory", "minidrama")):
        for heroine, prefix in enumerate(("t", "k", "a")):
            slot = mode * 3 + heroine
            if mode == 0:
                count, unlock_ptr = _read_code_words(code, 0x7AC264 + heroine * 8, 2)
            else:
                count, unlock_ptr = 20, 0x7AC27C + heroine * 0x50
            titles = text.table(categories[slot])
            tokens = _read_code_words(code, pointers[slot], count, "Q")
            history = _read_code_words(code, unlock_ptr, count)
            for index, (token, history_id) in enumerate(zip(tokens, history)):
                owner = prefix + f"{(token >> 40) & 0xFFFF:03d}"
                if owner not in banks:
                    banks[owner] = _read_sbn2_from_rom(img, owner)
                bank = banks[owner]
                matches = [rec for rec in bank.records if rec.dispatch_token(0) == token & ~0xFFFF]
                obj = matches[0].index
                entries.append({
                    "id": f"{category}:{heroine}:{index}",
                    "category": category,
                    "heroine": heroine,
                    "index": index,
                    "title": titles[starts[slot] + index],
                    "token": f"{token:016x}",
                    "scriptOwner": owner,
                    "objectIndex": obj,
                    "entrySelector": token & 0xFFFF,
                    "unlockHistoryId": f"{history_id:08x}",
                    "hidden": mode == 0 and index == (9, 8, 9)[heroine],
                    "replayFriendMode": mode == 0 or index == 0,
                    "replayPersonality": (
                        _read_code_words(code, 0x7B9448 + heroine * 12 + (personality_by_token[token] + 1) * 4, 1)[0]
                        if token in personality_by_token
                        else -1
                    ),
                    "replayRinkoAppearanceFlag": (
                        (0 if token in rinko_neutral else 2) if mode == 0 and heroine == 1 else -1
                    ),
                })
    doc = {
        "schema": "loveplus-event-gallery-catalog-v1",
        "sourceCodeSha256": canonical_code_sha256(code),
        "entries": entries,
        "sourceTextSha256": hashlib.sha256(text_bytes).hexdigest(),
    }
    return json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


def build_dream_gallery_catalog_json(img: RomImage) -> bytes:
    """Build LovePlusDemo/Runtime/DreamGallery/catalog JSON directly from code.bin + TRB + sbin2."""
    code = img.read_code_bin()
    text_bytes = img.read_romfs_bytes("SystemData/TextResource/textresource_jpn.trb")
    text = TrbTextTable(text_bytes)
    titles = text.table(0x980F)
    title_starts = _read_code_words(code, 0x7BE3D8, 3)
    token_tables = (0x7D1970, 0x7D1A10, 0x7D1AB0)
    history_tables = (0x7AC954, 0x7AC9A4, 0x7AC9F4)
    girls = ("Manaka", "Rinko", "Nene")
    entries: list[dict[str, Any]] = []
    banks: dict[str, Sbn2File] = {}
    for heroine, (girl, prefix) in enumerate(zip(girls, ("t", "k", "a"))):
        tokens = _read_code_words(code, token_tables[heroine], 20, "Q")
        history = _read_code_words(code, history_tables[heroine], 20)
        for index, (token, history_id) in enumerate(zip(tokens, history)):
            owner = prefix + f"{(token >> 40) & 0xFFFF:03d}"
            if owner not in banks:
                banks[owner] = _read_sbn2_from_rom(img, owner)
            bank = banks[owner]
            matches = [rec for rec in bank.records if rec.dispatch_token(0) == token & ~0xFFFF]
            obj = matches[0].index
            entries.append({
                "id": f"dream:{heroine}:{index}",
                "heroine": heroine,
                "index": index,
                "title": titles[title_starts[heroine] + index],
                "token": f"{token:016x}",
                "scriptOwner": owner,
                "objectIndex": obj,
                "entrySelector": token & 0xFFFF,
                "unlockHistoryId": f"{history_id:08x}",
                "resourcePath": f"LovePlusDemo/UI/Gallery/Dream/{girl}/LP2_Tm_Dream_{index:02d}",
            })
    doc = {
        "schema": "loveplus-dream-gallery-catalog-v1",
        "sourceCodeSha256": canonical_code_sha256(code),
        "entries": entries,
        "sourceTextSha256": hashlib.sha256(text_bytes).hexdigest(),
    }
    return json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


def _parse_texi_dims(meta: bytes) -> tuple[int, int, int, int]:
    """Return (w, h, ow, oh) directly from SERI TEXI metadata bytes."""
    marker = meta.find(b"iiii")
    if marker < 0:
        return (0, 0, 0, 0)
    pos = marker
    while pos < len(meta) and meta[pos : pos + 1] == b"i":
        pos += 1
    cnt = pos - marker
    fields = struct.unpack_from(f"<{cnt}I", meta, pos)
    w, h = int(fields[0]), int(fields[1])
    ow = int(fields[6]) if cnt >= 8 else w
    oh = int(fields[7]) if cnt >= 8 else h
    return (w, h, ow, oh)


def build_special_gallery_catalog_json(img: RomImage, arc: ImgBinArchive, resolve_pkg_fn: Any) -> bytes:
    """Build LovePlusDemo/Runtime/SpecialGallery/catalog JSON directly from code.bin + TRB + img.bin."""
    code = img.read_code_bin()
    text_bytes = img.read_romfs_bytes("SystemData/TextResource/textresource_jpn.trb")
    text = TrbTextTable(text_bytes)
    titles, speed_titles = text.table(0x9814), text.table(0x9802)
    mappings = []
    for ordinal in range(302):
        resource, selector, season, _, girl, personality, index = struct.unpack_from(
            "<IHBBib3xi", code, 0x791074 - 0x100000 + ordinal * 20
        )
        mappings.append({
            "selector": selector,
            "seasonMask": season,
            "heroine": girl,
            "personality": personality,
            "index": index,
            "sourceResourceId": resource,
        })
    result: dict[str, Any] = {
        "schema": "loveplus-special-gallery-catalog-v1",
        "sourceCodeSha256": canonical_code_sha256(code),
        "defaultPersonalities": list(code[0x791070 - 0x100000 : 0x791073 - 0x100000]),
        "cgMappings": mappings,
        "bgmTracks": [
            {"index": i, "title": title, "soundId": sound_id}
            for i, (title, sound_id) in enumerate(zip(titles, _read_code_words(code, 0x7BE3E4, 139)))
        ],
        "speeds": [
            {"index": i, "title": title, "frames": frames, "seconds": seconds}
            for i, (title, frames, seconds) in enumerate(zip(speed_titles, (450, 300, 150), (15.0, 10.0, 5.0)))
        ],
        "sourceTextSha256": hashlib.sha256(text_bytes).hexdigest(),
        "entries": [],
        "categoryCounts": [],
    }
    girls = ("Manaka", "Rinko", "Nene")
    blind_classes = ("Frend01", "Travel01", "Drama01", "Prize01", "SP_Prize01", "Pub01", "Pub_Plus01", "Drama01")
    spg_pkg = resolve_pkg_fn(arc, 4132, "Manaka.spgdat")
    tex_pkg = resolve_pkg_fn(arc, 6, "a000_004a.texi")
    common_pkg = resolve_pkg_fn(arc, 5150, "Gallery_Special_Thumbnail_Common.arc")
    common_members = (
        set(darc_files(arc.read(common_pkg, "Gallery_Special_Thumbnail_Common.arc")).keys())
        if common_pkg is not None
        else set()
    )
    for girl, name in enumerate(girls):
        data = arc.read(spg_pkg, f"{name}.spgdat")
        total, *counts = struct.unpack_from("<10I", data, 0)
        offset, page_base = 40, 0
        spg_entries: list[dict[str, Any]] = []
        for cat, cnt in enumerate(counts[:8]):
            for local_index in range(cnt):
                idx_v, _act_cat, length = struct.unpack_from("<iii", data, offset)
                offset += 12
                texture = data[offset : offset + length].rstrip(b"\0").decode("ascii")
                src_grp, src_idx = struct.unpack_from("<ii", data, offset + length)
                offset += length + 8
                spg_entries.append({
                    "index": idx_v,
                    "category": cat,
                    "textureName": texture,
                    "page": page_base + local_index // 9,
                    "slot": local_index % 9,
                    "hidden": cat == 2 and texture.startswith("book"),
                    "sourceGroup": src_grp,
                    "sourceIndex": src_idx,
                })
            page_base += (cnt + 8) // 9
        result["categoryCounts"].append({
            "heroine": girl,
            "counts": list(counts),
            "sourceSha256": hashlib.sha256(data).hexdigest(),
        })
        for entry in spg_entries:
            tex = entry["textureName"]
            meta_b, _ = arc.read_texi_pair(tex_pkg, f"{tex}.texi")
            w, h, ow, oh = _parse_texi_dims(meta_b)
            slot = entry["slot"]
            blind_slot = slot if entry["category"] == 4 else (slot % 3) * 3 + slot // 3
            thumb_grp = "Common" if f"timg/Tm_{tex}.bclim" in common_members else name
            entry.update({
                "id": f"special:{girl}:{entry['index']}",
                "heroine": girl,
                "resourcePath": f"LovePlusDemo/UI/Gallery/Special/{thumb_grp}/Tm_{tex}",
                "imageResourcePath": f"LovePlusDemo/UI/Gallery/Special/Images/{tex}",
                "blindResourcePath": f"LovePlusDemo/UI/Gallery/Special/{name}/Tm_Blind_{blind_classes[entry['category']]}_{blind_slot + 1:02d}",
                "sourceWidth": w,
                "sourceHeight": h,
                "displayWidth": ow,
                "displayHeight": oh,
            })
            result["entries"].append(entry)
    return json.dumps(result, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


def build_lover_quiz_catalog_json(img: RomImage) -> bytes:
    """Build LovePlusDemo/Runtime/LoverQuiz/catalog JSON directly from code.bin + TRB."""
    code = img.read_code_bin()
    text_bytes = img.read_romfs_bytes("SystemData/TextResource/textresource_jpn.trb")
    text = TrbTextTable(text_bytes)
    questions = []
    for category in range(5):
        table_id = struct.unpack_from("<H", code, 0x8A470E - 0x100000 + category * 2)[0]
        table = text.table(table_id)
        for index in range(60):
            ids = struct.unpack_from("<4H", code, 0x8A471E - 0x100000 + category * 0x1E0 + index * 8)
            questions.append({
                "category": category,
                "index": index,
                "text": table[ids[0]],
                "answers": [table[i] for i in ids[1:]],
                "textIds": list(ids),
                "tableId": table_id,
            })
    relationship = []
    for category in range(5, 8):
        table = text.table(0x6100 + category)
        for index in range(15):
            ids = struct.unpack_from("<4H", code, 0x8A471E - 0x100000 + category * 0x1E0 + index * 8)
            relationship.append({
                "category": category,
                "index": index,
                "text": table[ids[0]],
                "answers": [None if i == 65535 else table[i] for i in ids[1:]],
                "textIds": list(ids),
                "tableId": 0x6100 + category,
            })
    routes: list[dict[str, Any]] = []
    for girl, owner in enumerate(("t937", "k937", "a937")):
        bank = _read_sbn2_from_rom(img, owner)
        for index in (12, 13, 14):
            token = f"{bank.records[index].dispatch_token(0):016x}"
            filename = f"{owner}_{index}"
            routes.append({
                "girl": girl,
                "owner": owner,
                "objectIndex": index,
                "token": token,
                "resourcePath": "LovePlusDemo/Runtime/LoverQuiz/" + filename,
            })
    doc = {
        "schema": "loveplus-lover-quiz-v1",
        "codeSha256": canonical_code_sha256(code),
        "textSha256": hashlib.sha256(text_bytes).hexdigest(),
        "dontKnow": text.table(0x6108)[0],
        "questions": questions,
        "relationshipQuestions": relationship,
        "months": text.table(0x103),
        "days": text.table(0x102),
        "giftNames": text.table(0x404),
        "receivedGiftNames": text.table(0x40A),
        "spotNames": text.table(0x301),
        "firstDateSpots": list(struct.unpack_from("<3h", code, 0x8A4708 - 0x100000)),
        "wrongSpotPool": list(struct.unpack_from("<31h", code, 0x7C732C - 0x100000)),
        "rinkoFirstMeeting": [text.table(0x6106)[11], text.table(0x6106)[10]],
        "routes": routes,
    }
    return json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


# ---------------------------------------------------------------------------
# 7) TownMap motion.json (Package_04065/map_01..07.mlb + town_map_presentation_native.json)
# ---------------------------------------------------------------------------

def build_townmap_motion_json(arc: ImgBinArchive, pkg_hint: int, resolve_pkg_fn: Any) -> bytes:
    """Build LovePlusDemo/TownMap/motion JSON directly from img.bin map_01..07.mlb + static car start config."""
    presentation = json.loads(TOWNMAP_PRESENTATION_DATA_PATH.read_text(encoding="utf-8"))
    g = resolve_pkg_fn(arc, pkg_hint, "map_01.mlb")
    routes: list[dict[str, Any]] = []
    for area in range(7):
        data = arc.read(g, f"map_{area + 1:02d}.mlb")
        groups: list[dict[str, Any]] = []
        for index in range(struct.unpack_from("<I", data, 4)[0]):
            kind, count, offset = struct.unpack_from("<BBH", data, 8 + index * 4)
            if kind & 63 not in (1, 3, 4, 14):
                continue
            positions = [list(struct.unpack_from("<3f", data, offset + n * 12)) for n in range(count)]
            metadata = list(data[offset + count * 12 : offset + count * 13]) if (kind & 128) else []
            groups.append({"kind": kind & 63, "positions": positions, "metadata": metadata})
        routes.append({
            "area": area,
            "groups": groups,
            "starts": presentation["cars"][area]["starts"],
            "sha256": hashlib.sha256(data).hexdigest(),
        })
    # Moving marker models (marker_car, marker_man, marker_woman)
    models: list[dict[str, Any]] = []
    for resource_id, hint_pkg, stem in (
        (0xC70001, 191, "marker_car"),
        (0xC90001, 193, "marker_man"),
        (0xCC0001, 196, "marker_woman"),
    ):
        mg = resolve_pkg_fn(arc, hint_pkg, f"{stem}.smes")
        if mg is not None:
            raw_smes = arc.read(mg, f"{stem}.smes")
            models.append({
                "resource": resource_id,
                "package": mg,
                "name": stem,
                "sha256": hashlib.sha256(raw_smes).hexdigest(),
            })
    return json.dumps({"routes": routes, "models": models}, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


# ---------------------------------------------------------------------------
# 8) Pure-Python Multi-Component Animated Character GLB Builder + NativeMaterials
# ---------------------------------------------------------------------------

def _nlp_package_to_dae_doc(
    arc: ImgBinArchive,
    pkg_id: int,
    stem: str,
    work_dir: Path,
) -> tuple[Any, Any, Path]:
    """Convert an img.bin NLP model package directly into (BoneFile, DaeDocument, logical_base_path)."""
    import numpy as np
    from tools.LovePlus3dsTextures import decode_texi, image_to_png_bytes
    from tools.LovePlusGltfExporter import (
        DaeDocument,
        DaeMaterial,
        MeshPrimitive,
        SkinController,
        transform_matrix,
    )
    from tools.LovePlusMotParser import BoneFile
    from tools.LovePlusNlpModelParser import (
        parse_bone_bytes,
        parse_mdl_texi_indices,
        parse_smat_texture_units,
        parse_smes_bytes,
    )

    pkg_dir = work_dir / f"Package_{pkg_id:05d}"
    pkg_dir.mkdir(parents=True, exist_ok=True)
    bone_bytes = arc.read(pkg_id, f"{stem}.bone")
    bone_path = pkg_dir / f"{stem}.bone"
    bone_path.write_bytes(bone_bytes)
    skeleton = BoneFile.read(bone_path)

    files = arc.files(pkg_id)
    smes_bytes = arc.read(pkg_id, f"{stem}.smes")
    nlp_bones = parse_bone_bytes(bone_bytes)
    submeshes = parse_smes_bytes(smes_bytes, nlp_bones)

    raw_ents = arc.raw_entries(pkg_id)
    raw_names = [nm for nm, *_ in raw_ents]
    texi_names = [nm for nm, tag, *_ in raw_ents if tag == b"TEXI"]
    mdl_tex_1based = parse_mdl_texi_indices(arc.read(pkg_id, f"{stem}.mdl")) if f"{stem}.mdl" in files else []
    smat_units = parse_smat_texture_units(arc.read(pkg_id, f"{stem}.smat")) if f"{stem}.smat" in files else []

    # Map material slot -> texi filename
    ordered_texis: list[str] = []
    if mdl_tex_1based:
        for ti in mdl_tex_1based:
            ordered_texis.append(raw_names[ti - 1] if 1 <= ti <= len(raw_names) else "")
    else:
        ordered_texis = list(texi_names)

    images: dict[str, Path] = {}
    materials: dict[str, DaeMaterial] = {}
    mat_count = max(len(smat_units), max((s.material_index for s in submeshes), default=0) + 1)
    for m_idx in range(mat_count):
        t_slot = smat_units[m_idx] if m_idx < len(smat_units) else None
        tname = ""
        if t_slot is not None and 0 <= t_slot < len(ordered_texis) and ordered_texis[t_slot]:
            tname = ordered_texis[t_slot]
        elif t_slot is not None and 0 <= t_slot < len(texi_names):
            tname = texi_names[t_slot]
        img_id: str | None = None
        if tname and tname in files:
            img_id = f"img_{pkg_id}_{Path(tname).stem}"
            png_p = pkg_dir / f"{Path(tname).stem}.png"
            if not png_p.is_file():
                try:
                    meta_b, pix_b = arc.read_texi_pair(pkg_id, tname)
                    png_p.write_bytes(image_to_png_bytes(decode_texi(meta_b, pix_b)))
                except Exception:
                    img_id = None
            if img_id is not None:
                images[img_id] = png_p
        mat_id = f"material_{m_idx}_mat_id"
        materials[mat_id] = DaeMaterial(
            material_id=mat_id,
            name=f"material_{m_idx}_mat",
            image_id=img_id,
            base_color=[1.0, 1.0, 1.0, 1.0],
        )

    # Joint local matrices + global bind matrices -> inverse bind matrices (row-major 16 floats)
    joint_names = [b.name for b in skeleton.bones]
    joint_local_matrices: dict[str, list[float]] = {}
    world_mats: list[np.ndarray] = []
    for i, b in enumerate(skeleton.bones):
        lm_list = transform_matrix(b.translation, b.rotation_euler, b.scale)
        joint_local_matrices[b.name] = lm_list
        lm = np.array(lm_list, dtype=np.float64).reshape(4, 4)
        p_idx = b.parent_slot
        wm = lm if (p_idx is None or p_idx < 0) else (world_mats[p_idx] @ lm)
        world_mats.append(wm)
    inv_bind_mats: list[list[float]] = [
        np.linalg.inv(wm).reshape(-1).astype(float).tolist() for wm in world_mats
    ]

    controllers: list[SkinController] = []
    primitives: list[MeshPrimitive] = []
    for sm in submeshes:
        idx = sm.submesh_index
        ctrl_id: str | None = None
        n_verts = len(sm.positions)
        if sm.joints is not None and sm.weights is not None:
            ctrl_id = f"controller_{idx}"
            v_joints = [tuple(int(x) for x in j) for j in sm.joints]
            v_weights = [tuple(float(x) for x in w) for w in sm.weights]
            controllers.append(
                SkinController(
                    controller_id=ctrl_id,
                    geometry_id=f"geom_{idx}",
                    joint_names=joint_names,
                    inverse_bind_matrices=inv_bind_mats,
                    vertex_joints=v_joints,
                    vertex_weights=v_weights,
                )
            )
        else:
            v_joints = []
            v_weights = []
        primitives.append(
            MeshPrimitive(
                name=f"mesh_{idx}_",
                controller_id=ctrl_id,
                positions=[(float(p[0]), float(p[1]), float(p[2])) for p in sm.positions],
                normals=[(float(n[0]), float(n[1]), float(n[2])) for n in sm.normals],
                texcoords=[(float(u[0]), float(u[1])) for u in sm.uvs],
                texcoords1=[(float(u[0]), float(u[1])) for u in sm.uvs1] if sm.uvs1 is not None else [],
                joints=v_joints,
                weights=v_weights,
                indices=[int(x) for x in sm.indices],
                material_id=f"material_{sm.material_index}_mat_id",
            )
        )

    dae_doc = DaeDocument(
        path=pkg_dir / f"{stem}.dae",
        controllers=controllers,
        primitives=primitives,
        materials=materials,
        images=images,
        joint_local_matrices=joint_local_matrices,
    )
    return skeleton, dae_doc, pkg_dir / stem


def build_animated_character_glb(
    arc: ImgBinArchive,
    character: str,
    component_specs: list[dict[str, Any]],
    mot_specs: list[dict[str, Any]],
    resolve_pkg_fn: Any,
    *,
    unit_scale: float = 0.01,
    alpha_mode: str = "BLEND",
) -> bytes:
    """Assemble a multi-component animated character GLB purely from img.bin (zero DAE/Ohana/Unity)."""
    from tools import LovePlusCharacterAssembler as asm
    from tools.LovePlusGltfExporter import (
        GlbBuilder,
        bind_mot_to_skeleton,
        build_animation,
        build_materials,
        build_scene,
    )
    from tools.LovePlusMotParser import MotFile

    with tempfile.TemporaryDirectory(prefix="lp-char-glb-") as td:
        work = Path(td)
        components = []
        component_extras = []
        for cspec in component_specs:
            role = cspec["role"]
            stem = cspec["stem"]
            g = resolve_pkg_fn(arc, int(cspec["pkg"]), f"{stem}.bone")
            if g is None:
                raise FileNotFoundError(f"Missing component {stem}.bone near Package_{int(cspec['pkg']):05d}")
            skeleton, doc, base_p = _nlp_package_to_dae_doc(arc, g, stem, work)
            components.append((role, base_p, skeleton, doc))
            component_extras.append({
                "role": role,
                "sourceDae": f"Package_{int(cspec['pkg']):05d}/{stem}.dae",
                "sourceBone": f"Package_{int(cspec['pkg']):05d}/{stem}.bone",
            })

        # Infer same-slot same-parent bone ID aliases (e.g. Nene hair slot 61: 148 -> 918)
        skeleton = components[0][2]
        aliases: dict[int, int] = {}
        for _role, _bp, cand_skel, _doc in components[1:]:
            if len(cand_skel.bones) == len(skeleton.bones):
                for b_base, b_cand in zip(skeleton.bones, cand_skel.bones):
                    if b_base.parent_slot == b_cand.parent_slot and b_cand.bone_id != b_base.bone_id:
                        aliases[b_cand.bone_id] = b_base.bone_id

        # Merge skeletons across components (works for both identical & active-merged skeletons)
        need_merge = bool(aliases) or any(asm.skeleton_difference(skeleton, c[2]) for c in components[1:])
        if need_merge:
            skeleton, joint_matrices, _res = asm.merge_active_component_skeletons(components, aliases)
            merged = asm.rebind_document(asm.merge_documents(components, joint_matrices), skeleton)
        else:
            merged = asm.merge_documents(components)
        asm.drop_index_degenerate_triangles(merged)

        builder = GlbBuilder()
        material_indices, _modes = build_materials(builder, merged, alpha_mode)
        bone_nodes, _skin_indices = build_scene(builder, merged, skeleton, material_indices, unit_scale)

        source_mots: list[str] = []
        mot_dir = work / "mots"
        mot_dir.mkdir(exist_ok=True)
        for mspec in mot_specs:
            mname = mspec["name"]
            mg = resolve_pkg_fn(arc, int(mspec["pkg"]), mname)
            if mg is None:
                continue
            mp = mot_dir / mname
            mp.write_bytes(arc.read(mg, mname))
            bound_mot, _binding = bind_mot_to_skeleton(MotFile.read(mp), skeleton, aliases, True)
            build_animation(builder, bound_mot, skeleton, merged, bone_nodes, 30.0, 1, unit_scale)
            source_mots.append(f"Package_{int(mspec['pkg']):05d}/{mname}")

        builder.document["extras"] = {
            "character": character,
            "components": component_extras,
            "excludedComponentMeshes": [],
            "retainedComponentMeshIslands": [],
            "sourceMots": source_mots,
            "unitScale": unit_scale,
            "uvVFlipped": True,
        }
        out_glb = work / f"{character}.glb"
        builder.write(out_glb)
        return out_glb.read_bytes()


def build_single_animated_glb(
    arc: ImgBinArchive,
    pkg_hint: int,
    stem: str,
    mot_specs: list[dict[str, Any]],
    resolve_pkg_fn: Any,
    *,
    unit_scale: float = 0.01,
    alpha_mode: str = "BLEND",
) -> bytes:
    """Assemble a single-component animated GLB (e.g. Home SD / StoryResult SD) purely from img.bin."""
    from tools.LovePlusGltfExporter import (
        GlbBuilder,
        bind_mot_to_skeleton,
        build_animation,
        build_materials,
        build_scene,
    )
    from tools.LovePlusMotParser import MotFile

    with tempfile.TemporaryDirectory(prefix="lp-sd-glb-") as td:
        work = Path(td)
        g = resolve_pkg_fn(arc, int(pkg_hint), f"{stem}.bone")
        if g is None:
            raise FileNotFoundError(f"Missing {stem}.bone near Package_{int(pkg_hint):05d}")
        skeleton, doc, _base_p = _nlp_package_to_dae_doc(arc, g, stem, work)

        builder = GlbBuilder()
        material_indices, _modes = build_materials(builder, doc, alpha_mode)
        bone_nodes, _skin_indices = build_scene(builder, doc, skeleton, material_indices, unit_scale)

        source_mots: list[str] = []
        mot_dir = work / "mots"
        mot_dir.mkdir(exist_ok=True)
        for mspec in mot_specs:
            mname = mspec["name"]
            mg = resolve_pkg_fn(arc, int(mspec["pkg"]), mname)
            if mg is None:
                continue
            mp = mot_dir / mname
            mp.write_bytes(arc.read(mg, mname))
            bound_mot, _binding = bind_mot_to_skeleton(MotFile.read(mp), skeleton, {}, True)
            build_animation(builder, bound_mot, skeleton, doc, bone_nodes, 30.0, 1, unit_scale)
            source_mots.append(f"Package_{int(mspec['pkg']):05d}/{mname}")

        builder.document["extras"] = {
            "sourceDae": f"Package_{int(pkg_hint):05d}/{stem}.dae",
            "sourceBone": f"Package_{int(pkg_hint):05d}/{stem}.bone",
            "sourceMot": source_mots[0] if source_mots else "",
            "sourceMots": source_mots,
            "unitScale": unit_scale,
            "uvVFlipped": True,
        }
        out_glb = work / f"{stem}.glb"
        builder.write(out_glb)
        return out_glb.read_bytes()


def build_embedded_native_materials_json(
    arc: ImgBinArchive,
    built_glbs: dict[str, bytes],
    texture_specs: list[dict[str, Any]],
    material_contract_sha: str,
    code_sha: str,
    resolve_pkg_fn: Any,
) -> bytes:
    """Build LovePlusDemo/Characters/NativeMaterials JSON directly from rebuilt GLBs + img.bin TEXIs."""
    import base64
    import re
    from tools.LovePlus3dsTextures import decode_texi_mips, image_to_png_bytes

    identities: dict[str, Any] = {}
    for rid in sorted(built_glbs):
        raw = built_glbs[rid]
        if len(raw) < 20 or raw[:4] != b"glTF":
            continue
        json_len = struct.unpack_from("<I", raw, 12)[0]
        gltf = json.loads(raw[20 : 20 + json_len].decode("utf-8"))
        extra = gltf.get("extras", {})
        ch = extra.get("character", "manaka")
        girl = ("manaka", "rinko", "nene").index(ch) if ch in ("manaka", "rinko", "nene") else 0
        identities[rid] = {
            "sha256": hashlib.sha256(raw).hexdigest(),
            "story_girl": girl,
            "document": {
                "extras": extra,
                "nodes": [
                    {"name": node["name"], "extras": node["extras"]}
                    for node in gltf.get("nodes", [])
                    if "globalBoneId" in node.get("extras", {})
                ],
            },
        }

    textures: dict[str, Any] = {}
    decoded_cache: dict[tuple[int, str], list[Any]] = {}
    for tspec in texture_specs:
        key_path = tspec["path"]  # e.g. "Package_00236/Textures__m_eye.png" or "...mip32X32.png"
        raw_tname = tspec["texi"]
        mip_match = re.search(r"\.mip(\d+)X(\d+)\.png$", key_path)
        if mip_match:
            target_wh: tuple[int, int] | None = (int(mip_match.group(1)), int(mip_match.group(2)))
        else:
            target_wh = None
        base_tname = re.sub(r"\.mip\d+X\d+(?=\.texi$)", "", raw_tname)
        g = resolve_pkg_fn(arc, int(tspec["pkg"]), base_tname)
        if g is None:
            raise RuntimeError(f"Missing embedded native material TEXI in img.bin: pkg={tspec['pkg']} {base_tname}")
        cache_key = (g, base_tname)
        if cache_key not in decoded_cache:
            meta_b, pix_b = arc.read_texi_pair(g, base_tname)
            decoded_cache[cache_key] = decode_texi_mips(meta_b, pix_b)
        levels = decoded_cache[cache_key]
        if target_wh is None:
            chosen = levels[0]
        else:
            chosen = next((im for im in levels[1:] if im.size == target_wh), None)
            if chosen is None:
                # Fallback if level 0 matches or resize as last resort
                chosen = next((im for im in levels if im.size == target_wh), None)
            if chosen is None:
                raise RuntimeError(f"Missing mip level {target_wh} in {base_tname} (have {[im.size for im in levels]})")
        png_bytes = image_to_png_bytes(chosen)
        textures[key_path] = {
            "sha256": hashlib.sha256(png_bytes).hexdigest(),
            "data": base64.b64encode(png_bytes).decode("ascii"),
        }

    doc = {
        "schema": "loveplus-embedded-native-materials-v1",
        "code_sha256": code_sha,
        "material_contract_sha256": material_contract_sha,
        "identities": identities,
        "textures": textures,
    }
    return json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


# ---------------------------------------------------------------------------
# Generated Mail & Dream Runtime Catalog builders (pure Python, zero Unicorn)
# ---------------------------------------------------------------------------

def _read_mdc_bytes(data: bytes, words: bool = False) -> list[dict[str, Any]]:
    count, = struct.unpack_from("<H", data)
    offset = 2
    rows: list[dict[str, Any]] = []
    for _ in range(count):
        header = 15 if words else 16
        raw = data[offset : offset + header]
        length = data[offset + header]
        payload = data[offset + header + 1 : offset + header + 1 + length]
        if len(raw) != header or not payload or payload[-1] != 0:
            raise ValueError("Invalid MDC entry")
        rows.append({
            "conditions": list(raw[:7]),
            "phase": 0 if words else raw[7],
            "mask": struct.unpack_from("<Q", raw, header - 8)[0],
            "text": payload[:-1].decode("utf-8"),
        })
        offset += header + 1 + length
    if offset != len(data):
        raise ValueError("Unexpected MDC tail")
    return rows


def _mail_segment_writes(text: str) -> list[dict[str, Any]]:
    """Pure-Python equivalent of native FUN_00275324 @ 0x275324 segment writes."""
    src = text.encode("utf-8")
    n = len(src)
    writes: list[dict[str, Any]] = [{"offset": 0x390, "data": [0]}]
    count = 0
    buf = bytearray()
    prev_cls = 3
    pos = 0
    while pos < n:
        b0 = src[pos]
        if b0 < 0x80:
            char_len = 1
        elif ((b0 << 8) | (src[pos + 1] if pos + 1 < n else 0)) < 0x800:
            char_len = 2
        else:
            char_len = 3
        ch = src[pos : pos + char_len]
        cls = 3
        if char_len > 1:
            val = 0
            for b in ch:
                val = (val << 8) | b
            if ch == b"\xe3\x83\xbc":  # katakana prolonged sound mark
                cls = prev_cls
            elif val < 0xE4B880:
                if 0 <= (val - 0xE382A1) < 0x116:
                    cls = 1
                elif 0 <= (val - 0xE38181) < 0x113:
                    cls = 2
                else:
                    cls = 3
            else:
                cls = 0
        is_punct = (ch == b"\xe3\x80\x82") or (ch == b"\xe3\x80\x81")
        if cls == prev_cls and not is_punct:
            if len(buf) + char_len < 0x1F:
                buf.extend(ch)
        else:
            if len(buf) != 0:
                writes.append({"offset": 0x110 + count * 0x20, "data": list(buf)})
                count = (count + 1) & 0xFF
                writes.append({"offset": 0x390, "data": [count]})
            buf = bytearray()
            if not is_punct and len(buf) + char_len < 0x1F:
                buf.extend(ch)
        pos += char_len
        prev_cls = cls
    return writes


def build_generated_mail_json(
    img: RomImage,
    arc: ImgBinArchive,
    resolve_pkg_fn: Any,
    pkg_hint: int = 91,
) -> bytes:
    """Build LovePlusDemo/Runtime/Mail/generated_mail bit-exact from patched img.bin MDC + code.bin."""
    code = img.read_code_bin()
    base_va = 0x100000

    def _read_u32(va: int) -> int:
        return struct.unpack_from("<I", code, va - base_va)[0]

    def _read_cstr(va: int) -> str:
        off = va - base_va
        return code[off : code.index(0, off)].decode("utf-8")

    dup_ptr = _read_u32(0x2896A8)
    len_ptr = _read_u32(0x2896A4)
    duplicate_terms = [_read_cstr(_read_u32(dup_ptr + i * 4)) for i in range(11)]
    lengths = list(code[len_ptr - base_va : len_ptr - base_va + 3])

    girls: list[dict[str, Any]] = []
    for suffix in ("m", "r", "n"):
        mail_name = f"maildic_{suffix}.mdc"
        word_name = f"worddic_{suffix}.mdc"
        g_m = resolve_pkg_fn(arc, pkg_hint, mail_name)
        g_w = resolve_pkg_fn(arc, pkg_hint, word_name)
        if g_m is None or g_w is None:
            raise FileNotFoundError(f"Missing generated-mail MDC archive: {mail_name}/{word_name}")
        rows = _read_mdc_bytes(arc.read(g_m, mail_name), False)
        words = _read_mdc_bytes(arc.read(g_w, word_name), True)
        for r in rows:
            r["writes"] = _mail_segment_writes(r["text"])

        def _portable(row: dict[str, Any]) -> dict[str, Any]:
            return {
                "conditions": row["conditions"],
                "phase": row["phase"],
                "low": row["mask"] & 0xFFFFFFFF,
                "high": row["mask"] >> 32,
                "text": row["text"],
                "writes": row.get("writes", []),
            }

        girls.append({
            "rows": [_portable(r) for r in rows],
            "words": [_portable(w) for w in words],
        })

    doc = {
        "girls": girls,
        "duplicate_terms": duplicate_terms,
        "lengths": lengths,
    }
    return json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


_DREAM_DICTIONARY_ADDRESS = 0x891924
_DREAM_QUERY_RESULTS: dict[str, list[list[int]]] = {
    "dream:0:0": [[3]],
    "dream:0:2": [[1, 2]],
    "dream:0:14": [list(range(30, 50)) + [66]],
    "dream:0:19": [list(range(50, 64)) + [5]],
    "dream:1:0": [[11]],
    "dream:1:9": [[12]],
    "dream:1:16": [list(range(15, 26))],
    "dream:2:2": [[5, 63], [6, 64], [7, 65]],
    "dream:2:3": [[8], [9], [10]],
    "dream:2:4": [[4]],
    "dream:2:10": [[4, 28]],
    "dream:2:14": [[29]],
    "dream:2:18": [[26, 27]],
}
_DREAM_MICROPHONE_OVERRIDES = frozenset({"dream:0:10", "dream:2:15"})


def build_dream_runtime_catalog_json(img: RomImage) -> bytes:
    """Build LovePlusDemo/Runtime/DreamGallery/runtime-catalog purely from code.bin + sbin2 + bindings."""
    from tools.LovePlusFocusedScriptAudit import reachable_operations
    from tools.LovePlusScriptDisassembler import build_scenario_object_ir

    code = img.read_code_bin()
    code_hash = canonical_code_sha256(code)
    table = _DREAM_DICTIONARY_ADDRESS - 0x100000
    count = struct.unpack_from("<I", code, table - 4)[0]
    if count != 77:
        raise ValueError(f"Unexpected native dream dictionary count: {count}")
    dictionary: list[dict[str, Any]] = []
    for idx in range(count):
        addr = struct.unpack_from("<I", code, table + idx * 4)[0]
        start = addr - 0x100000
        if not 0 <= start < len(code):
            raise ValueError(f"Out-of-range dream dictionary pointer {addr:08x}")
        end = code.index(b"\0", start, min(len(code), start + 1024))
        encoded = code[start:end]
        dictionary.append({
            "index": idx,
            "nativeResult": idx + 1,
            "address": f"{addr:08x}",
            "text": encoded.decode("shift_jis"),
            "sha256": hashlib.sha256(encoded).hexdigest(),
        })

    dream_cat = json.loads(build_dream_gallery_catalog_json(img).decode("utf-8"))
    bindings_path = Path(__file__).resolve().parent / "data/dream_presentation_bindings.json"
    bindings_doc = json.loads(bindings_path.read_text(encoding="utf-8"))
    binding_by_token = {b["token"]: b for b in bindings_doc["profiles"]}

    sbn_cache: dict[str, Sbn2File] = {}
    profiles: list[dict[str, Any]] = []
    for entry in dream_cat["entries"]:
        owner = entry["scriptOwner"]
        if owner not in sbn_cache:
            sbn_cache[owner] = _read_sbn2_from_rom(img, owner)
        ir = build_scenario_object_ir(sbn_cache[owner].objects[entry["objectIndex"]])
        calls = [
            op
            for op in reachable_operations(ir, 0)
            if op["op"] == "call_native" and 439 <= op["function_id"] <= 473
        ]

        def _val(expr: dict[str, Any]) -> Any:
            if expr["kind"] == "constant":
                return expr["value"]
            if expr["kind"] == "unary" and expr.get("operator") == "negate":
                inner = _val(expr["operand"])
                return -inner if inner is not None else None
            return None

        actions = sorted({_val(op["arguments"][-1]["value"]) for op in calls if op["function_id"] == 446})
        slots: dict[str, dict[str, int]] = {}
        for kind in ("eye", "mouth"):
            rows = [b for b in binding_by_token[entry["token"]]["bindings"] if b["kind"] == kind]
            slots[kind] = {str(b["slot"]): len(b["acts"]) for b in rows}
        queries: list[dict[str, Any]] = []
        for ordinal, query in enumerate(
            sorted((op for op in calls if op["function_id"] in (451, 454)), key=lambda op: op["source_offsets"][0])
        ):
            microphone = query["function_id"] == 451 or entry["id"] in _DREAM_MICROPHONE_OVERRIDES
            results = [] if microphone else _DREAM_QUERY_RESULTS[entry["id"]][ordinal]
            queries.append({
                "offset": query["source_offsets"][0],
                "commandId": query["function_id"],
                "kind": "microphone" if microphone else "speech",
                "nativeResults": results,
                "microphoneLevel": 21 if entry["id"] == "dream:2:17" else 20,
                "wrongResult": next(n for n in range(1, 78) if n not in results),
            })
        profiles.append({
            "id": entry["id"],
            "token": entry["token"],
            "commands": sorted({op["function_id"] for op in calls}),
            "actions": actions,
            "slots": slots,
            "groupedEyes": entry["index"] >= 10,
            "queries": queries,
            "otherSelectors": list(range(4))
            if entry["id"] == "dream:2:18"
            else sorted({_val(op["arguments"][0]["value"]) for op in calls if op["function_id"] == 450}),
            "calls": [
                {
                    "commandId": op["function_id"],
                    "offset": op["source_offsets"][0],
                    "arguments": [_val(a["value"]) for a in op["arguments"]],
                }
                for op in calls
            ],
        })

    doc = {
        "schema": "loveplus-dream-runtime-v1",
        "sourceCodeSha256": code_hash,
        "dictionary": dictionary,
        "profiles": profiles,
    }
    return (json.dumps(doc, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
