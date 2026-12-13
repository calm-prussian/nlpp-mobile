#!/usr/bin/env python3
"""Pure-Python Konami New Love Plus+ (.mdl/.smes/.smat/.bone/.texi) -> glTF 2.0 (.glb) exporter.

Parses original 3DS img.bin model packages directly into self-contained glTF 2.0 binary (.glb)
with full skeleton hierarchy, inverse bind matrices, JOINTS_0/WEIGHTS_0 skinning, POSITION/NORMAL/TEXCOORD_0,
materials, and embedded PNG textures decoded via tools/LovePlus3dsTextures.py.
Requires zero Ohana3DS, zero Mono, and zero COLLADA (.dae) intermediate files.
"""
from __future__ import annotations

import json
import math
import struct
from dataclasses import dataclass
from pathlib import Path
from typing import Any

import numpy as np

from tools.LovePlus3dsTextures import decode_texi, image_to_png_bytes
from tools.LovePlusMotParser import collada_gltf_euler_to_quaternion
from tools.LovePlusRomImage import ImgBinArchive


ARRAY_BUFFER = 34962
ELEMENT_ARRAY_BUFFER = 34963
UNSIGNED_BYTE = 5121
UNSIGNED_SHORT = 5123
UNSIGNED_INT = 5125
FLOAT = 5126


@dataclass(frozen=True)
class NlpBone:
    index: int
    bone_id: int
    name: str
    parent_id: int
    translation: tuple[float, float, float]
    rotation: tuple[float, float, float]
    scale: tuple[float, float, float]


@dataclass
class NlpSubmesh:
    submesh_index: int
    material_index: int
    positions: np.ndarray     # (N, 3) float32
    normals: np.ndarray       # (N, 3) float32
    uvs: np.ndarray           # (N, 2) float32
    uvs1: np.ndarray | None   # (N, 2) float32 (secondary UV / lightmap when uv_count >= 2)
    joints: np.ndarray | None # (N, 4) uint16
    weights: np.ndarray | None# (N, 4) float32
    indices: np.ndarray       # (M,) uint32


def parse_bone_bytes(data: bytes) -> list[NlpBone]:
    """Parse a LovePlus+ BONE binary file (including original global BONE IDs)."""
    if len(data) < 20 or data[:4] != b"BONE":
        raise ValueError("Invalid BONE header")
    count, id_off, parent_off, trs_off = struct.unpack_from("<4I", data, 4)
    bones: list[NlpBone] = []
    for i in range(count):
        (bone_id,) = struct.unpack_from("<I", data, id_off + i * 4)
        (parent_id,) = struct.unpack_from("<i", data, parent_off + i * 4)
        tx, ty, tz, rx, ry, rz, sx, sy, sz = struct.unpack_from("<9f", data, trs_off + i * 0x24)
        bones.append(NlpBone(i, bone_id, f"bone_{i}", parent_id, (tx, ty, tz), (rx, ry, rz), (sx, sy, sz)))
    return bones


def _build_node_binding(bones: list[NlpBone]) -> list[int]:
    """Build DFS skeleton index -> bone slot table matching Ohana3DS Mesh.buildNodeBinding."""
    if not bones:
        return []
    children: dict[int, list[int]] = {}
    for b in bones:
        children.setdefault(b.parent_id, []).append(b.index)
    order: list[int] = []

    def dfs(idx: int) -> None:
        order.append(idx)
        for child in children.get(idx, ()):
            dfs(child)

    dfs(0)
    return order


def parse_mdl_meshname_ids(mdl_bytes: bytes) -> list[int]:
    """Extract ordered logical mesh IDs (SERI 'meshname' IntegerArray) from a binary .mdl."""
    if len(mdl_bytes) < 20 or mdl_bytes[:4] != b"SERI":
        return []
    val_base = 4 + struct.unpack_from("<I", mdl_bytes, 4)[0]
    field_count = struct.unpack_from("<H", mdl_bytes, 8)[0]
    if field_count < 5 or val_base >= len(mdl_bytes):
        return []
    # Field 4 (0-based) in SERI model header ('siii' + 'a'...) is the meshname integer array.
    _key, val_rel = struct.unpack_from("<HH", mdl_bytes, 10 + 4 * 4)
    arr_pos = val_base + val_rel
    if arr_pos + 4 > len(mdl_bytes) or mdl_bytes[arr_pos : arr_pos + 2] != b"i\x00":
        return []
    cnt = struct.unpack_from("<H", mdl_bytes, arr_pos + 2)[0]
    if arr_pos + 4 + cnt * 2 > len(mdl_bytes):
        return []
    vals: list[int] = []
    for k in range(cnt):
        rel = struct.unpack_from("<H", mdl_bytes, arr_pos + 4 + k * 2)[0]
        abs_off = val_base + rel
        if abs_off + 4 <= len(mdl_bytes):
            vals.append(struct.unpack_from("<I", mdl_bytes, abs_off)[0])
    return vals


def parse_mdl_texi_indices(mdl_bytes: bytes) -> list[int]:
    """Extract ordered 1-based PACK entry indices of .texi files from a binary SERI .mdl."""
    if len(mdl_bytes) < 20 or mdl_bytes[:4] != b"SERI":
        return []
    # Find 'siiiaaa' type signature; the 3rd 'a' array holds the texi PACK entry indices (0-based or 1-based)
    sig_pos = mdl_bytes.find(b"siiiaaa")
    if sig_pos < 0:
        return []
    # SERI header: b"SERI" + u32(val_base_from_byte_4) + u16(field_count) + ...
    val_base = 4 + struct.unpack_from("<I", mdl_bytes, 4)[0]
    field_count = struct.unpack_from("<H", mdl_bytes, 8)[0]
    if field_count < 7 or val_base >= len(mdl_bytes):
        return []
    # Locate the 'i\x00' array headers after val_base; the 3rd (last) holds the 1-based PACK entry indices of .texi files
    arr_positions: list[tuple[int, int]] = []
    pos = val_base
    while pos + 4 <= len(mdl_bytes):
        if mdl_bytes[pos : pos + 2] == b"i\x00":
            cnt = struct.unpack_from("<H", mdl_bytes, pos + 2)[0]
            if 0 < cnt <= 256 and pos + 4 + cnt * 2 <= len(mdl_bytes):
                arr_positions.append((pos, cnt))
        pos += 1
    if not arr_positions:
        return []
    arr_pos, cnt = arr_positions[-1]
    vals: list[int] = []
    for k in range(cnt):
        rel = struct.unpack_from("<H", mdl_bytes, arr_pos + 4 + k * 2)[0]
        abs_off = val_base + rel
        if abs_off + 4 <= len(mdl_bytes):
            vals.append(struct.unpack_from("<I", mdl_bytes, abs_off)[0])
    return vals


def _gltf_wrap_mode(pica_wrap: int) -> int:
    # PICA200 TEXU wrap: 0=clamp_to_edge, 1=clamp_to_border, 2=repeat, 3=mirrored_repeat
    if pica_wrap in (0, 1):
        return 33071  # CLAMP_TO_EDGE
    if pica_wrap == 3:
        return 33648  # MIRRORED_REPEAT
    return 10497  # REPEAT


def parse_smat_texture_samplers(smat_bytes: bytes) -> list[tuple[int, int, int] | None]:
    """Parse SMAT material table -> (tex_index, wrap_u, wrap_v) of unit 0 per material."""
    if len(smat_bytes) < 8 or smat_bytes[:4] != b"SMAT":
        return []
    mat_count = struct.unpack_from("<I", smat_bytes, 4)[0]
    result: list[tuple[int, int, int] | None] = []
    for m in range(mat_count):
        off = struct.unpack_from("<I", smat_bytes, 8 + m * 4)[0]
        tex0_info: tuple[int, int, int] | None = None
        cursor = off
        while cursor + 8 <= len(smat_bytes):
            magic = smat_bytes[cursor : cursor + 4]
            sec_len = struct.unpack_from("<I", smat_bytes, cursor + 4)[0]
            body = cursor + 8
            if magic == b"TEXU" and body + 4 <= len(smat_bytes):
                units = struct.unpack_from("<I", smat_bytes, body)[0]
                if units > 0 and body + 16 <= len(smat_bytes):
                    tex_idx = struct.unpack_from("<I", smat_bytes, body + 4)[0]
                    wrap_u = smat_bytes[body + 14]
                    wrap_v = smat_bytes[body + 15]
                    tex0_info = (tex_idx, wrap_u, wrap_v)
                elif units > 0 and body + 8 <= len(smat_bytes):
                    tex_idx = struct.unpack_from("<I", smat_bytes, body + 4)[0]
                    tex0_info = (tex_idx, 2, 2)
            elif magic not in (b"STAT", b"MATC", b"TEXU", b"COMB", b"LUTS"):
                break
            cursor = body + sec_len
        result.append(tex0_info)
    return result


def parse_smat_texture_units(smat_bytes: bytes) -> list[int | None]:
    """Parse SMAT material table -> primary texture index (unit 0) per material."""
    return [info[0] if info is not None else None for info in parse_smat_texture_samplers(smat_bytes)]


def parse_smes_bytes(smes_bytes: bytes, bones: list[NlpBone]) -> list[NlpSubmesh]:
    """Parse Konami LovePlus+ SMES mesh binary into submeshes with vertex attributes and triangle indices."""
    if len(smes_bytes) < 12 or smes_bytes[:4] != b"SMES":
        raise ValueError("Invalid SMES header")
    _data_off, mesh_count = struct.unpack_from("<II", smes_bytes, 4)
    node_binding = _build_node_binding(bones)
    has_skel = len(bones) > 0
    submeshes: list[NlpSubmesh] = []

    descs = [struct.unpack_from("<8I", smes_bytes, 0xC + m_idx * 0x20) for m_idx in range(mesh_count)]

    for m_idx, desc in enumerate(descs):
        uv_count, _v3_off, _attr_cnt, prim_cnt, vb_off, idx_sec_off, _prio, mat_idx = desc
        if prim_cnt == 0:
            continue
        vertex_stride = (idx_sec_off - vb_off) // prim_cnt
        if vertex_stride < 44:
            continue
        has_uv1 = uv_count >= 2 and vertex_stride >= 52
        limit_off = descs[m_idx + 1][4] if m_idx + 1 < mesh_count else len(smes_bytes)

        # One SMES submesh can contain multiple PICA200 (SKIN, BONI, IDX ) draw batches,
        # each with its own hardware bone palette (`nodes`) and skin_mode.
        skin_mode = 0
        nodes: list[int] = []
        batches: list[tuple[int, list[int], list[int]]] = []
        cursor = idx_sec_off
        while cursor + 8 <= limit_off:
            magic = smes_bytes[cursor : cursor + 4]
            sec_len = struct.unpack_from("<I", smes_bytes, cursor + 4)[0]
            body = cursor + 8
            if magic == b"SKIN" and body + 4 <= limit_off:
                skin_mode = struct.unpack_from("<I", smes_bytes, body)[0]
            elif magic == b"BONI" and body + 2 <= limit_off:
                ncnt = struct.unpack_from("<H", smes_bytes, body)[0]
                nodes = list(struct.unpack_from(f"<{ncnt}H", smes_bytes, body + 2))
            elif magic == b"IDX " and body + 4 <= limit_off:
                _u, icnt = struct.unpack_from("<HH", smes_bytes, body)
                batch_idx = list(struct.unpack_from(f"<{icnt}H", smes_bytes, body + 4))
                if batch_idx:
                    batches.append((skin_mode, list(nodes), batch_idx))
            else:
                break
            cursor = body + sec_len

        if not batches:
            continue

        # Build compact per-(batch, src_vertex) output vertices so every batch resolves
        # its local BONI palette cleanly even when seam vertices appear in >1 batch.
        skin_offset = 52 if has_uv1 else 44
        submesh_skinned = bool(has_skel and any(b_nodes for _, b_nodes, _ in batches) and vertex_stride >= skin_offset + 20)

        out_indices: list[int] = []
        vert_specs: list[tuple[int, int, list[int]]] = []
        for b_smode, b_nodes, b_indices in batches:
            local_map: dict[int, int] = {}
            for sv in b_indices:
                if sv >= prim_cnt:
                    continue
                ov = local_map.get(sv)
                if ov is None:
                    ov = len(vert_specs)
                    local_map[sv] = ov
                    vert_specs.append((sv, b_smode, b_nodes))
                out_indices.append(ov)

        out_vcnt = len(vert_specs)
        if out_vcnt == 0 or not out_indices:
            continue

        pos_arr = np.zeros((out_vcnt, 3), dtype=np.float32)
        nrm_arr = np.zeros((out_vcnt, 3), dtype=np.float32)
        uv_arr = np.zeros((out_vcnt, 2), dtype=np.float32)
        uv1_arr = np.zeros((out_vcnt, 2), dtype=np.float32) if has_uv1 else None
        jnt_arr = np.zeros((out_vcnt, 4), dtype=np.uint16) if submesh_skinned else None
        wgt_arr = np.zeros((out_vcnt, 4), dtype=np.float32) if submesh_skinned else None

        for ov, (v, b_smode, b_nodes) in enumerate(vert_specs):
            vo = vb_off + v * vertex_stride
            px, py, pz, nx, ny, nz, _tx, _ty, _tz, u, v_coord = struct.unpack_from("<11f", smes_bytes, vo)
            pos_arr[ov] = (px, py, pz)
            nlen = math.sqrt(nx * nx + ny * ny + nz * nz)
            nrm_arr[ov] = (nx / nlen, ny / nlen, nz / nlen) if nlen > 1e-6 else (0.0, 1.0, 0.0)
            uv_arr[ov] = (u, 1.0 - v_coord)
            if has_uv1:
                u1, v1 = struct.unpack_from("<2f", smes_bytes, vo + 44)
                uv1_arr[ov] = (u1, 1.0 - v1)

            if submesh_skinned:
                b0, b1, b2, b3 = smes_bytes[vo + skin_offset : vo + skin_offset + 4]
                w0, w1, w2, w3 = struct.unpack_from("<4f", smes_bytes, vo + skin_offset + 4)
                j = [0, 0, 0, 0]
                w = [0.0, 0.0, 0.0, 0.0]
                if b_nodes:
                    if b0 < len(b_nodes) and b_nodes[b0] < len(node_binding):
                        j[0] = node_binding[b_nodes[b0]]
                        w[0] = w0
                    if b_smode > 0:
                        for slot_i, (bi, wi) in enumerate(((b1, w1), (b2, w2), (b3, w3)), 1):
                            if bi < len(b_nodes) and b_nodes[bi] < len(node_binding) and wi > 0.0:
                                j[slot_i] = node_binding[b_nodes[bi]]
                                w[slot_i] = wi
                wsum = sum(w)
                if wsum > 1e-6:
                    w = [x / wsum for x in w]
                else:
                    w = [1.0, 0.0, 0.0, 0.0]
                jnt_arr[ov] = j
                wgt_arr[ov] = w

        idx_arr = np.array(out_indices, dtype=np.uint32)
        submeshes.append(NlpSubmesh(m_idx, mat_idx, pos_arr, nrm_arr, uv_arr, uv1_arr, jnt_arr, wgt_arr, idx_arr))
    return submeshes


def _euler_mat4(tx: float, ty: float, tz: float, rx: float, ry: float, rz: float, sx: float, sy: float, sz: float) -> np.ndarray:
    qx, qy, qz, qw = collada_gltf_euler_to_quaternion((rx, ry, rz))
    xx, yy, zz = qx * qx, qy * qy, qz * qz
    xy, xz, yz = qx * qy, qx * qz, qy * qz
    wx, wy, wz = qw * qx, qw * qy, qw * qz
    m = np.eye(4, dtype=np.float64)
    m[0, 0] = (1.0 - 2.0 * (yy + zz)) * sx
    m[0, 1] = (2.0 * (xy - wz)) * sy
    m[0, 2] = (2.0 * (xz + wy)) * sz
    m[1, 0] = (2.0 * (xy + wz)) * sx
    m[1, 1] = (1.0 - 2.0 * (xx + zz)) * sy
    m[1, 2] = (2.0 * (yz - wx)) * sz
    m[2, 0] = (2.0 * (xz - wy)) * sx
    m[2, 1] = (2.0 * (yz + wx)) * sy
    m[2, 2] = (1.0 - 2.0 * (xx + yy)) * sz
    m[0, 3], m[1, 3], m[2, 3] = tx, ty, tz
    return m


def _normalize_quat(q: tuple[float, float, float, float]) -> list[float]:
    qx, qy, qz, qw = q
    n = math.sqrt(qx * qx + qy * qy + qz * qz + qw * qw)
    if n <= 1e-12:
        return [0.0, 0.0, 0.0, 1.0]
    return [qx / n, qy / n, qz / n, qw / n]


def _rgba_alpha_mode(rgba_arr: np.ndarray) -> str:
    alpha = rgba_arr[:, :, 3]
    if bool(np.all(alpha == 255)):
        return "OPAQUE"
    if bool(np.any((alpha != 0) & (alpha != 255))):
        return "BLEND"
    return "MASK"


def export_nlp_package_to_glb(
    arc: ImgBinArchive,
    group: int,
    stem: str,
    *,
    unit_scale: float = 0.01,
    domain: str | None = None,
    component_role: str | None = None,
    character: str | None = None,
) -> bytes:
    """Export a single NLP model (stem.smes + optional stem.bone/smat/mdl/texi) directly from img.bin to GLB bytes.

    Matches the LovePlusModelDebugBuild / LovePlusGltfExporter runtime contract:
    - unitScale=0.01 applied to vertex positions, bone translations, and inverseBindMatrices
    - node['extras'] = {'globalBoneId': bone.bone_id, 'boneSlot': bone.index} on every skeleton bone
    - one mesh ('mesh_{i}_') and one mesh node ('{role}::mesh_{i}__node') per SMES submesh
    - material names 'material_{m}_mat', doubleSided=True, baseColorFactor=[1,1,1,1], AUTO PNG alphaMode
    - top-level glTF 'extras' recording sourceDae, sourceBone, package, modelName, domain, componentRole, character
    """
    from tools.LovePlusModelCatalog import classify_name

    if domain is None or component_role is None:
        cls = classify_name(stem)
        if domain is None:
            domain = str(cls.get("domain") or "prop")
        if component_role is None:
            component_role = str(cls.get("component_role") or "object_prop")
        if character is None:
            character = cls.get("character") or None

    files = arc.files(group)
    smes_name = f"{stem}.smes"
    if smes_name not in files:
        raise KeyError(f"Missing {smes_name} in Package_{group:05d}")

    bones: list[NlpBone] = []
    if f"{stem}.bone" in files:
        bone_raw = arc.read(group, f"{stem}.bone")
        if len(bone_raw) >= 16 and bone_raw[:4] == b"BONE":
            bones = parse_bone_bytes(bone_raw)

    submeshes = parse_smes_bytes(arc.read(group, smes_name), bones)
    if not submeshes:
        raise ValueError(f"Model {stem} in Package_{group:05d} has no mesh primitives")

    mat_tex_samplers = parse_smat_texture_samplers(arc.read(group, f"{stem}.smat")) if f"{stem}.smat" in files else []
    mat_tex_units = [info[0] if info is not None else None for info in mat_tex_samplers]
    raw_entries = arc.raw_entries(group)
    # Build ordered .texi list referenced by .mdl (or fallback to package TEXI entries)
    texi_names: list[str] = []
    if f"{stem}.mdl" in files:
        for p_idx in parse_mdl_texi_indices(arc.read(group, f"{stem}.mdl")):
            # PACK indices in .mdl are 1-based into raw_entries (or 0-based); check safely
            if 1 <= p_idx <= len(raw_entries) and raw_entries[p_idx - 1][0].endswith(".texi"):
                texi_names.append(raw_entries[p_idx - 1][0])
            elif 0 <= p_idx < len(raw_entries) and raw_entries[p_idx][0].endswith(".texi"):
                texi_names.append(raw_entries[p_idx][0])
    if not texi_names:
        texi_names = sorted({nm for nm, tag, *_ in raw_entries if tag == b"TEXI"})

    bin_buf = bytearray()
    buffer_views: list[dict[str, Any]] = []
    accessors: list[dict[str, Any]] = []
    images_json: list[dict[str, Any]] = []
    textures_json: list[dict[str, Any]] = []
    materials_json: list[dict[str, Any]] = []

    def add_view(raw: bytes, target: int | None = None) -> int:
        while len(bin_buf) % 4:
            bin_buf.append(0)
        off = len(bin_buf)
        bin_buf.extend(raw)
        bv: dict[str, Any] = {"buffer": 0, "byteOffset": off, "byteLength": len(raw)}
        if target is not None:
            bv["target"] = target
        idx = len(buffer_views)
        buffer_views.append(bv)
        return idx

    def add_accessor(bv_idx: int, comp_type: int, count: int, acc_type: str, min_v=None, max_v=None) -> int:
        acc: dict[str, Any] = {
            "bufferView": bv_idx,
            "componentType": comp_type,
            "count": count,
            "type": acc_type,
        }
        if min_v is not None:
            acc["min"] = min_v
        if max_v is not None:
            acc["max"] = max_v
        idx = len(accessors)
        accessors.append(acc)
        return idx

    # Decode referenced textures -> embedded PNG bufferViews + AUTO alphaMode + exact TEXU wrap samplers
    texi_to_img_idx: dict[int, tuple[int, str]] = {}
    texi_alpha_mode: dict[int, str] = {}
    samplers_json: list[dict[str, int]] = []
    sampler_key_to_idx: dict[tuple[int, int], int] = {}
    tex_and_sampler_to_gltf_tex: dict[tuple[int, int], int] = {}
    needed_tex_indices = {t for t in mat_tex_units if t is not None and 0 <= t < len(texi_names)}
    for tidx in sorted(needed_tex_indices):
        tname = texi_names[tidx]
        try:
            meta_b, pix_b = arc.read_texi_pair(group, tname)
            im = decode_texi(meta_b, pix_b).convert("RGBA")
            texi_alpha_mode[tidx] = _rgba_alpha_mode(np.asarray(im))
            png_bytes = image_to_png_bytes(im)
            bv = add_view(png_bytes)
            img_idx = len(images_json)
            stem_tex = Path(tname).stem
            images_json.append({"name": stem_tex, "bufferView": bv, "mimeType": "image/png"})
            texi_to_img_idx[tidx] = (img_idx, stem_tex)
        except Exception:
            pass

    def get_gltf_texture_index(tidx: int, wrap_u: int, wrap_v: int) -> int:
        wrap_s = _gltf_wrap_mode(wrap_u)
        wrap_t = _gltf_wrap_mode(wrap_v)
        skey = (wrap_s, wrap_t)
        s_idx = sampler_key_to_idx.get(skey)
        if s_idx is None:
            s_idx = len(samplers_json)
            samplers_json.append({"magFilter": 9729, "minFilter": 9987, "wrapS": wrap_s, "wrapT": wrap_t})
            sampler_key_to_idx[skey] = s_idx
        tkey = (tidx, s_idx)
        tex_idx = tex_and_sampler_to_gltf_tex.get(tkey)
        if tex_idx is None:
            img_idx, stem_tex = texi_to_img_idx[tidx]
            tex_idx = len(textures_json)
            textures_json.append({"name": stem_tex, "sampler": s_idx, "source": img_idx})
            tex_and_sampler_to_gltf_tex[tkey] = tex_idx
        return tex_idx

    mat_count = max(len(mat_tex_units), max((s.material_index for s in submeshes), default=0) + 1)
    for m in range(mat_count):
        pbr: dict[str, Any] = {
            "baseColorFactor": [1.0, 1.0, 1.0, 1.0],
            "metallicFactor": 0.0,
            "roughnessFactor": 1.0,
        }
        sinfo = mat_tex_samplers[m] if m < len(mat_tex_samplers) else None
        tidx = sinfo[0] if sinfo is not None else None
        alpha_mode = "OPAQUE"
        if tidx is not None and tidx in texi_to_img_idx:
            pbr["baseColorTexture"] = {"index": get_gltf_texture_index(tidx, sinfo[1], sinfo[2])}
            alpha_mode = texi_alpha_mode.get(tidx, "OPAQUE")
        mat_obj: dict[str, Any] = {
            "name": f"material_{m}_mat",
            "pbrMetallicRoughness": pbr,
            "doubleSided": True,
        }
        if alpha_mode != "OPAQUE":
            mat_obj["alphaMode"] = alpha_mode
            if alpha_mode == "MASK":
                mat_obj["alphaCutoff"] = 0.5
        materials_json.append(mat_obj)

    # Build skeleton nodes & inverse bind matrices first when any submesh is skinned
    nodes_json: list[dict[str, Any]] = []
    skins_json: list[dict[str, Any]] = []
    meshes_json: list[dict[str, Any]] = []
    scene_roots: list[int] = []
    has_skinned = bool(bones and any(sm.joints is not None and sm.weights is not None for sm in submeshes))
    ibm_acc: int | None = None
    root_joint: int | None = None

    if has_skinned:
        local_mats = [_euler_mat4(*b.translation, *b.rotation, *b.scale) for b in bones]
        world_mats: list[np.ndarray | None] = [None] * len(bones)

        def get_world(bi: int) -> np.ndarray:
            if world_mats[bi] is None:
                p = bones[bi].parent_id
                world_mats[bi] = local_mats[bi] if p < 0 or p >= len(bones) else (get_world(p) @ local_mats[bi])
            return world_mats[bi]

        inv_bind = bytearray()
        children_map: dict[int, list[int]] = {}
        for b in bones:
            if 0 <= b.parent_id < len(bones):
                children_map.setdefault(b.parent_id, []).append(b.index)
        for b in bones:
            q = _normalize_quat(collada_gltf_euler_to_quaternion(b.rotation))
            node: dict[str, Any] = {
                "name": b.name,
                "translation": [b.translation[0] * unit_scale, b.translation[1] * unit_scale, b.translation[2] * unit_scale],
                "rotation": q,
                "scale": list(b.scale),
                "extras": {
                    "globalBoneId": int(b.bone_id),
                    "boneSlot": int(b.index),
                },
            }
            if b.index in children_map:
                node["children"] = children_map[b.index]
            nodes_json.append(node)
            if b.parent_id < 0 or b.parent_id >= len(bones):
                scene_roots.append(b.index)
                if root_joint is None:
                    root_joint = b.index
            wm = get_world(b.index)
            try:
                ibm = np.linalg.inv(wm).copy()
            except np.linalg.LinAlgError:
                ibm = np.eye(4, dtype=np.float64)
            ibm[:3, 3] *= unit_scale
            # glTF MAT4 is column-major float32
            inv_bind.extend(ibm.T.astype(np.float32).tobytes())

        ibm_bv = add_view(bytes(inv_bind))
        ibm_acc = add_accessor(ibm_bv, FLOAT, len(bones), "MAT4")

    # Build one mesh + one mesh node per SMES submesh (preserving SMES submesh_index for logical_mesh_ids)
    joint_joints = list(range(len(bones)))
    use_u8_joints = len(bones) <= 256
    for sm in submeshes:
        scaled_pos = (sm.positions.astype(np.float64) * unit_scale).astype(np.float32)
        pos_bv = add_view(scaled_pos.tobytes(), ARRAY_BUFFER)
        pos_acc = add_accessor(
            pos_bv, FLOAT, len(scaled_pos), "VEC3",
            scaled_pos.min(axis=0).astype(float).tolist(),
            scaled_pos.max(axis=0).astype(float).tolist(),
        )
        nrm_bv = add_view(sm.normals.tobytes(), ARRAY_BUFFER)
        nrm_acc = add_accessor(nrm_bv, FLOAT, len(sm.normals), "VEC3")
        uv_bv = add_view(sm.uvs.tobytes(), ARRAY_BUFFER)
        uv_acc = add_accessor(uv_bv, FLOAT, len(sm.uvs), "VEC2")
        attrs: dict[str, int] = {"POSITION": pos_acc, "NORMAL": nrm_acc, "TEXCOORD_0": uv_acc}
        if sm.uvs1 is not None:
            uv1_bv = add_view(sm.uvs1.tobytes(), ARRAY_BUFFER)
            attrs["TEXCOORD_1"] = add_accessor(uv1_bv, FLOAT, len(sm.uvs1), "VEC2")
        skin_idx: int | None = None
        if has_skinned and sm.joints is not None and sm.weights is not None and ibm_acc is not None:
            if use_u8_joints:
                j_bv = add_view(sm.joints.astype(np.uint8).tobytes(), ARRAY_BUFFER)
                attrs["JOINTS_0"] = add_accessor(j_bv, UNSIGNED_BYTE, len(sm.joints), "VEC4")
            else:
                j_bv = add_view(sm.joints.tobytes(), ARRAY_BUFFER)
                attrs["JOINTS_0"] = add_accessor(j_bv, UNSIGNED_SHORT, len(sm.joints), "VEC4")
            w_bv = add_view(sm.weights.tobytes(), ARRAY_BUFFER)
            attrs["WEIGHTS_0"] = add_accessor(w_bv, FLOAT, len(sm.weights), "VEC4")
            skin_idx = len(skins_json)
            skin_obj: dict[str, Any] = {
                "name": f"controller_{sm.submesh_index}",
                "joints": joint_joints,
                "inverseBindMatrices": ibm_acc,
            }
            if root_joint is not None:
                skin_obj["skeleton"] = root_joint
            skins_json.append(skin_obj)

        max_idx = int(sm.indices.max()) if len(sm.indices) else 0
        if max_idx <= 65535:
            idx_bv = add_view(sm.indices.astype(np.uint16).tobytes(), ELEMENT_ARRAY_BUFFER)
            idx_acc = add_accessor(idx_bv, UNSIGNED_SHORT, len(sm.indices), "SCALAR")
        else:
            idx_bv = add_view(sm.indices.tobytes(), ELEMENT_ARRAY_BUFFER)
            idx_acc = add_accessor(idx_bv, UNSIGNED_INT, len(sm.indices), "SCALAR")

        prim = {
            "attributes": attrs,
            "indices": idx_acc,
            "material": min(sm.material_index, len(materials_json) - 1),
            "mode": 4,
        }
        mesh_idx = len(meshes_json)
        mesh_name = f"mesh_{sm.submesh_index}_"
        meshes_json.append({"name": mesh_name, "primitives": [prim]})
        mesh_node_idx = len(nodes_json)
        mesh_node: dict[str, Any] = {
            "name": f"{component_role}::{mesh_name}_node",
            "mesh": mesh_idx,
        }
        if skin_idx is not None:
            mesh_node["skin"] = skin_idx
        nodes_json.append(mesh_node)
        scene_roots.append(mesh_node_idx)

    while len(bin_buf) % 4:
        bin_buf.append(0)

    pkg_label = f"Package_{group:05d}"
    gltf: dict[str, Any] = {
        "asset": {"version": "2.0", "generator": "LovePlusNlpModelParser"},
        "scene": 0,
        "scenes": [{"name": "LovePlus Scene", "nodes": scene_roots}],
        "nodes": nodes_json,
        "meshes": meshes_json,
        "materials": materials_json,
        "accessors": accessors,
        "bufferViews": buffer_views,
        "buffers": [{"byteLength": len(bin_buf)}],
        "extras": {
            "sourceDae": f"{pkg_label}/{stem}.dae",
            "sourceBone": f"{pkg_label}/{stem}.bone",
            "package": pkg_label,
            "modelName": stem,
            "domain": domain,
            "componentRole": component_role,
            "character": character or None,
            "unitScale": unit_scale,
            "uvVFlipped": True,
        },
    }
    if images_json and textures_json:
        gltf["images"] = images_json
        gltf["textures"] = textures_json
        gltf["samplers"] = samplers_json or [{"magFilter": 9729, "minFilter": 9987, "wrapS": 10497, "wrapT": 10497}]
    if skins_json:
        gltf["skins"] = skins_json

    json_bytes = json.dumps(gltf, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    while len(json_bytes) % 4:
        json_bytes += b" "

    total_len = 12 + 8 + len(json_bytes) + 8 + len(bin_buf)
    header = struct.pack("<3I", 0x46546C67, 2, total_len)
    json_chunk = struct.pack("<2I", len(json_bytes), 0x4E4F534A) + json_bytes
    bin_chunk = struct.pack("<2I", len(bin_buf), 0x004E4942) + bytes(bin_buf)
    return header + json_chunk + bin_chunk
