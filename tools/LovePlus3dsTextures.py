#!/usr/bin/env python3
"""Pure-Python + NumPy 3DS PICA200 texture decoder (.bclim and .l2mgtex -> PIL.Image / PNG).

Decodes all 13 Nintendo 3DS PICA200 Morton-tiled GPU formats without Ohana3DS, Mono, or Windows binaries:
  - L8, A8, LA4, LA8, HILO8, RGB565, RGB8, RGBA5551, RGBA4, RGBA8, ETC1, ETC1A4, L4, A4

Supports:
  - Nintendo BCLIM (`CLIM` / `imag` footer), including swizzle flags 0 / 4 / 8 and non-Po2 crop.
  - Konami LovePlus+ L2MGTEX (0x80 header -> width, height, format, payload length).
"""
from __future__ import annotations

import io
import struct
from pathlib import Path

import numpy as np
from PIL import Image


# Standard 3DS BCLIM format IDs (from `imag` header)
BCLIM_L8 = 0
BCLIM_A8 = 1
BCLIM_LA4 = 2
BCLIM_LA8 = 3
BCLIM_HILO8 = 4
BCLIM_RGB565 = 5
BCLIM_RGB8 = 6
BCLIM_RGBA5551 = 7
BCLIM_RGBA4 = 8
BCLIM_RGBA8 = 9
BCLIM_ETC1 = 10
BCLIM_ETC1A4 = 11
BCLIM_L4 = 12
BCLIM_A4 = 13

# Konami LovePlus+ L2MGTEX / TEXI format ID -> BCLIM format ID mapping (covers all 0x0..0xD formats)
L2MGTEX_TO_BCLIM = {
    0x0: BCLIM_L4,
    0x1: BCLIM_L8,
    0x2: BCLIM_LA4,
    0x3: BCLIM_LA8,
    0x4: BCLIM_A4,
    0x5: BCLIM_A8,
    0x6: BCLIM_HILO8,
    0x7: BCLIM_RGB565,
    0x8: BCLIM_RGBA5551,
    0x9: BCLIM_RGBA4,
    0xA: BCLIM_RGBA8,
    0xB: BCLIM_RGB8,
    0xC: BCLIM_ETC1,
    0xD: BCLIM_ETC1A4,
}

# Precomputed 8x8 Morton Z-order lookup tables (pixel index 0..63 -> (x, y) inside 8x8 tile)
_MORTON_X = np.array(
    [((i & 1) | ((i >> 1) & 2) | ((i >> 2) & 4)) for i in range(64)], dtype=np.int32
)
_MORTON_Y = np.array(
    [(((i >> 1) & 1) | ((i >> 2) & 2) | ((i >> 3) & 4)) for i in range(64)], dtype=np.int32
)

# Standard ETC1 modifier table (8 codewords x 4 pixel indices)
_ETC1_MODIFIERS = np.array(
    [
        [2, 8, -2, -8],
        [5, 17, -5, -17],
        [9, 29, -9, -29],
        [13, 42, -13, -42],
        [18, 60, -18, -60],
        [24, 80, -24, -80],
        [33, 106, -33, -106],
        [47, 183, -47, -183],
    ],
    dtype=np.int32,
)


def next_power_of_two(value: int) -> int:
    result = 1
    while result < value:
        result <<= 1
    return result


def _untile_rgba(tiles_rgba: np.ndarray, width: int, height: int) -> np.ndarray:
    """Arrange (ntiles_y, ntiles_x, 64, 4) Morton-ordered RGBA pixels into (height, width, 4)."""
    ty = height // 8
    tx = width // 8
    out = np.empty((ty, 8, tx, 8, 4), dtype=np.uint8)
    # Scatter 64 Morton pixels into (8, 8)
    grid = np.empty((ty, tx, 8, 8, 4), dtype=np.uint8)
    grid[:, :, _MORTON_Y, _MORTON_X, :] = tiles_rgba.reshape(ty, tx, 64, 4)
    out = grid.transpose(0, 2, 1, 3, 4).reshape(height, width, 4)
    return out


def _decode_etc1_blocks(blocks_u64: np.ndarray, alpha_u64: np.ndarray | None, width: int, height: int) -> np.ndarray:
    """Vectorized NumPy ETC1 / ETC1A4 decoder for 3DS PICA200 tiled 8x8 super-blocks (4 x 4x4 sub-blocks)."""
    ty = height // 8
    tx = width // 8
    n = ty * tx * 4
    blk = blocks_u64.reshape(n)

    # Extract header fields from the 64-bit little-endian ETC1 block (high 32 bits = header, low 32 bits = pixel bits)
    high = (blk >> 32).astype(np.uint32)
    low = (blk & 0xFFFFFFFF).astype(np.uint32)

    flip = (high & 1) != 0
    diff = (high & 2) != 0
    table2 = ((high >> 2) & 7).astype(np.int32)
    table1 = ((high >> 5) & 7).astype(np.int32)

    # Individual mode (4-bit colors)
    r1_i = ((high >> 28) & 0xF).astype(np.int32)
    r2_i = ((high >> 24) & 0xF).astype(np.int32)
    g1_i = ((high >> 20) & 0xF).astype(np.int32)
    g2_i = ((high >> 16) & 0xF).astype(np.int32)
    b1_i = ((high >> 12) & 0xF).astype(np.int32)
    b2_i = ((high >> 8) & 0xF).astype(np.int32)

    r1_i = (r1_i << 4) | r1_i
    r2_i = (r2_i << 4) | r2_i
    g1_i = (g1_i << 4) | g1_i
    g2_i = (g2_i << 4) | g2_i
    b1_i = (b1_i << 4) | b1_i
    b2_i = (b2_i << 4) | b2_i

    # Differential mode (5-bit base + 3-bit signed delta)
    def _sign3(v: np.ndarray) -> np.ndarray:
        return np.where(v >= 4, v - 8, v)

    r1_5 = ((high >> 27) & 0x1F).astype(np.int32)
    dr = _sign3(((high >> 24) & 0x7).astype(np.int32))
    g1_5 = ((high >> 19) & 0x1F).astype(np.int32)
    dg = _sign3(((high >> 16) & 0x7).astype(np.int32))
    b1_5 = ((high >> 11) & 0x1F).astype(np.int32)
    db = _sign3(((high >> 8) & 0x7).astype(np.int32))

    r2_5 = np.clip(r1_5 + dr, 0, 31)
    g2_5 = np.clip(g1_5 + dg, 0, 31)
    b2_5 = np.clip(b1_5 + db, 0, 31)

    r1_d = (r1_5 << 3) | (r1_5 >> 2)
    g1_d = (g1_5 << 3) | (g1_5 >> 2)
    b1_d = (b1_5 << 3) | (b1_5 >> 2)
    r2_d = (r2_5 << 3) | (r2_5 >> 2)
    g2_d = (g2_5 << 3) | (g2_5 >> 2)
    b2_d = (b2_5 << 3) | (b2_5 >> 2)

    r1 = np.where(diff, r1_d, r1_i)
    g1 = np.where(diff, g1_d, g1_i)
    b1 = np.where(diff, b1_d, b1_i)
    r2 = np.where(diff, r2_d, r2_i)
    g2 = np.where(diff, g2_d, g2_i)
    b2 = np.where(diff, b2_d, b2_i)

    # Pixel indices inside 4x4 block: ETC1 indexes column-major (x*4 + y)
    # Build pixel index 0..15 for (y, x)
    yy, xx = np.meshgrid(np.arange(4, dtype=np.int32), np.arange(4, dtype=np.int32), indexing="ij")
    pix_idx = (xx * 4 + yy).reshape(16)  # shape (16,)

    # Extract 2-bit selector per pixel: bit0 = (low >> pix_idx) & 1, bit1 = (low >> (pix_idx + 16)) & 1
    # Modifier index mapping in ETC1: (msb<<1)|lsb -> {0: 0 (+small), 1: 1 (+large), 2: 2 (-small), 3: 3 (-large)}
    shifts = pix_idx[None, :]  # (1, 16)
    low2 = low[:, None]
    lsb = ((low2 >> shifts) & 1).astype(np.int32)
    msb = ((low2 >> (shifts + 16)) & 1).astype(np.int32)
    sel = (msb << 1) | lsb  # (n, 16)

    # Subblock ownership per pixel:
    # flip=False -> left half (x < 2) uses subblock 1, right half (x >= 2) uses subblock 2
    # flip=True  -> top half (y < 2) uses subblock 1, bottom half (y >= 2) uses subblock 2
    is_sub2_noflip = (xx.reshape(16) >= 2)[None, :]
    is_sub2_flip = (yy.reshape(16) >= 2)[None, :]
    is_sub2 = np.where(flip[:, None], is_sub2_flip, is_sub2_noflip)

    tbl = np.where(is_sub2, table2[:, None], table1[:, None])
    mod = _ETC1_MODIFIERS[tbl, sel]  # (n, 16)

    br = np.where(is_sub2, r2[:, None], r1[:, None])
    bg = np.where(is_sub2, g2[:, None], g1[:, None])
    bb = np.where(is_sub2, b2[:, None], b1[:, None])

    out_r = np.clip(br + mod, 0, 255).astype(np.uint8)
    out_g = np.clip(bg + mod, 0, 255).astype(np.uint8)
    out_b = np.clip(bb + mod, 0, 255).astype(np.uint8)

    if alpha_u64 is not None:
        a64 = alpha_u64.reshape(n)[:, None]
        a4 = ((a64 >> (shifts.astype(np.uint64) * np.uint64(4))) & np.uint64(0xF)).astype(np.uint8)
        out_a = (a4 << 4) | a4
    else:
        out_a = np.full((n, 16), 255, dtype=np.uint8)

    # Stack (n, 4, 4, 4) -> 8x8 tiles (each 8x8 tile has 4 sub-blocks in Z-order: (0,0),(4,0),(0,4),(4,4))
    sub = np.stack([out_r, out_g, out_b, out_a], axis=-1).reshape(ty, tx, 2, 2, 4, 4, 4)
    # sub axis order: (ty, tx, sub_y, sub_x, py, px, rgba) -> (ty, sub_y, py, tx, sub_x, px, rgba)
    img = sub.transpose(0, 2, 4, 1, 3, 5, 6).reshape(height, width, 4)
    return img


def decode_pica200(data: bytes, width: int, height: int, fmt: int) -> np.ndarray:
    """Decode a 3DS PICA200 Morton-tiled texture buffer into an (height, width, 4) RGBA uint8 array."""
    if width <= 0 or height <= 0 or (width % 8) != 0 or (height % 8) != 0:
        raise ValueError(f"PICA200 tiled dimensions must be positive multiples of 8: {width}x{height}")
    pixels = width * height
    ty, tx = height // 8, width // 8

    if fmt == BCLIM_RGBA8:
        arr = np.frombuffer(data, dtype=np.uint8, count=pixels * 4).reshape(pixels, 4)
        # 3DS RGBA8 is stored as ABGR in little-endian bytes
        rgba = arr[:, [3, 2, 1, 0]]
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_RGB8:
        arr = np.frombuffer(data, dtype=np.uint8, count=pixels * 3).reshape(pixels, 3)
        rgba = np.empty((pixels, 4), dtype=np.uint8)
        rgba[:, 0] = arr[:, 2]
        rgba[:, 1] = arr[:, 1]
        rgba[:, 2] = arr[:, 0]
        rgba[:, 3] = 255
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_RGBA5551:
        val = np.frombuffer(data, dtype="<u2", count=pixels)
        r = ((val >> 11) & 0x1F).astype(np.uint8)
        g = ((val >> 6) & 0x1F).astype(np.uint8)
        b = ((val >> 1) & 0x1F).astype(np.uint8)
        a = (val & 1).astype(np.uint8) * np.uint8(255)
        rgba = np.stack([(r << 3) | (r >> 2), (g << 3) | (g >> 2), (b << 3) | (b >> 2), a], axis=-1)
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_RGB565:
        val = np.frombuffer(data, dtype="<u2", count=pixels)
        r = ((val >> 11) & 0x1F).astype(np.uint8)
        g = ((val >> 5) & 0x3F).astype(np.uint8)
        b = (val & 0x1F).astype(np.uint8)
        rgba = np.stack(
            [(r << 3) | (r >> 2), (g << 2) | (g >> 4), (b << 3) | (b >> 2), np.full(pixels, 255, dtype=np.uint8)],
            axis=-1,
        )
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_RGBA4:
        val = np.frombuffer(data, dtype="<u2", count=pixels)
        r = ((val >> 12) & 0xF).astype(np.uint8)
        g = ((val >> 8) & 0xF).astype(np.uint8)
        b = ((val >> 4) & 0xF).astype(np.uint8)
        a = (val & 0xF).astype(np.uint8)
        rgba = np.stack([(r << 4) | r, (g << 4) | g, (b << 4) | b, (a << 4) | a], axis=-1)
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_LA8:
        arr = np.frombuffer(data, dtype=np.uint8, count=pixels * 2).reshape(pixels, 2)
        a = arr[:, 0]
        l = arr[:, 1]
        rgba = np.stack([l, l, l, a], axis=-1)
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_HILO8:
        arr = np.frombuffer(data, dtype=np.uint8, count=pixels * 2).reshape(pixels, 2)
        rgba = np.stack([arr[:, 1], arr[:, 0], np.zeros(pixels, dtype=np.uint8), np.full(pixels, 255, dtype=np.uint8)], axis=-1)
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_L8:
        l = np.frombuffer(data, dtype=np.uint8, count=pixels)
        rgba = np.stack([l, l, l, np.full(pixels, 255, dtype=np.uint8)], axis=-1)
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_A8:
        a = np.frombuffer(data, dtype=np.uint8, count=pixels)
        z = np.zeros(pixels, dtype=np.uint8)
        rgba = np.stack([z, z, z, a], axis=-1)
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_LA4:
        val = np.frombuffer(data, dtype=np.uint8, count=pixels)
        l = ((val >> 4) & 0xF) * np.uint8(17)
        a = (val & 0xF) * np.uint8(17)
        rgba = np.stack([l, l, l, a], axis=-1)
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_L4:
        raw = np.frombuffer(data, dtype=np.uint8, count=pixels // 2)
        lo = (raw & 0xF) * np.uint8(17)
        hi = ((raw >> 4) & 0xF) * np.uint8(17)
        l = np.empty(pixels, dtype=np.uint8)
        l[0::2] = lo
        l[1::2] = hi
        rgba = np.stack([l, l, l, np.full(pixels, 255, dtype=np.uint8)], axis=-1)
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_A4:
        raw = np.frombuffer(data, dtype=np.uint8, count=pixels // 2)
        lo = (raw & 0xF) * np.uint8(17)
        hi = ((raw >> 4) & 0xF) * np.uint8(17)
        a = np.empty(pixels, dtype=np.uint8)
        a[0::2] = lo
        a[1::2] = hi
        z = np.zeros(pixels, dtype=np.uint8)
        rgba = np.stack([z, z, z, a], axis=-1)
        return _untile_rgba(rgba, width, height)

    if fmt == BCLIM_ETC1:
        blocks = np.frombuffer(data, dtype="<u8", count=ty * tx * 4)
        return _decode_etc1_blocks(blocks, None, width, height)

    if fmt == BCLIM_ETC1A4:
        pairs = np.frombuffer(data, dtype="<u8", count=ty * tx * 8).reshape(ty * tx * 4, 2)
        return _decode_etc1_blocks(pairs[:, 1], pairs[:, 0], width, height)

    raise ValueError(f"Unsupported PICA200 texture format: {fmt}")


def decode_bclim(data: bytes) -> Image.Image:
    """Decode a Nintendo 3DS BCLIM file to an RGBA PIL.Image."""
    if len(data) < 0x28:
        raise ValueError("Truncated BCLIM data")
    clim_off = len(data) - 0x28
    if data[clim_off : clim_off + 4] != b"CLIM":
        raise ValueError("Missing CLIM footer")
    imag_off = len(data) - 0x14
    if data[imag_off : imag_off + 4] != b"imag":
        raise ValueError("Missing imag footer in BCLIM")
    width, height, fmt_and_flags, payload_len = struct.unpack_from("<HHII", data, imag_off + 8)
    fmt = fmt_and_flags & 0xFF
    swizzle = (fmt_and_flags >> 8) & 0xFF
    payload_start = clim_off - payload_len
    if payload_start < 0:
        raise ValueError("BCLIM payload exceeds file length")
    payload = data[payload_start : payload_start + payload_len]

    # BCLIM swizzle 4/8 transposes tile dimensions before rotating back
    raw_w, raw_h = (height, width) if swizzle in (4, 8) else (width, height)
    padded_w = max(8, next_power_of_two(raw_w))
    padded_h = max(8, next_power_of_two(raw_h))
    bpp_map = {
        BCLIM_RGBA8: (4, 1),
        BCLIM_RGB8: (3, 1),
        BCLIM_RGBA5551: (2, 1),
        BCLIM_RGB565: (2, 1),
        BCLIM_RGBA4: (2, 1),
        BCLIM_LA8: (2, 1),
        BCLIM_HILO8: (2, 1),
        BCLIM_L8: (1, 1),
        BCLIM_A8: (1, 1),
        BCLIM_LA4: (1, 1),
        BCLIM_L4: (1, 2),
        BCLIM_A4: (1, 2),
        BCLIM_ETC1: (1, 2),
        BCLIM_ETC1A4: (1, 1),
    }
    if fmt in bpp_map:
        bn, bd = bpp_map[fmt]
        if len(payload) < (padded_w * padded_h * bn) // bd:
            aligned_w = max(8, (raw_w + 7) & ~7)
            aligned_h = max(8, (raw_h + 7) & ~7)
            if len(payload) >= (aligned_w * aligned_h * bn) // bd:
                padded_w, padded_h = aligned_w, aligned_h

    rgba = decode_pica200(payload, padded_w, padded_h, fmt)
    if swizzle == 4:
        # 90 deg CCW transpose
        rgba = np.rot90(rgba, k=1)
    elif swizzle == 8:
        # 90 deg CW transpose
        rgba = np.rot90(rgba, k=3)
    # BCLIM stores origin at bottom-left for standard (Ohana flips vertically? Wait: verify against real samples!)
    # Standard 3DS BCLIM is top-to-bottom after Morton untile when cropped from top-left!
    cropped = rgba[:height, :width, :]
    return Image.fromarray(cropped)


def decode_l2mgtex(data: bytes) -> Image.Image:
    """Decode a Konami LovePlus+ .l2mgtex texture to an RGBA PIL.Image."""
    if len(data) < 0x80:
        raise ValueError("Truncated L2MGTEX data")
    width, height, source_fmt, data_len = struct.unpack_from("<4I", data, 0)
    if source_fmt not in L2MGTEX_TO_BCLIM:
        raise ValueError(f"Unsupported L2MGTEX format: 0x{source_fmt:x}")
    if 0x80 + data_len > len(data):
        raise ValueError("L2MGTEX payload exceeds file length")
    bclim_fmt = L2MGTEX_TO_BCLIM[source_fmt]
    padded_w = max(8, next_power_of_two(width))
    padded_h = max(8, next_power_of_two(height))
    # L2MGTEX buffers can be exact multiples of 8 (not necessarily next Po2)
    if width % 8 == 0 and height % 8 == 0:
        # Check whether payload size matches width*height vs padded_w*padded_h
        bpp_num, bpp_den = _BPP_MAP[bclim_fmt]
        exact_bytes = (width * height * bpp_num) // bpp_den
        if data_len >= exact_bytes and data_len < (padded_w * padded_h * bpp_num) // bpp_den:
            padded_w, padded_h = width, height
    rgba = decode_pica200(data[0x80 : 0x80 + data_len], padded_w, padded_h, bclim_fmt)
    cropped = rgba[:height, :width, :]
    return Image.fromarray(cropped)


_BPP_MAP: dict[int, tuple[int, int]] = {
    BCLIM_RGBA8: (4, 1),
    BCLIM_RGB8: (3, 1),
    BCLIM_RGBA5551: (2, 1),
    BCLIM_RGB565: (2, 1),
    BCLIM_RGBA4: (2, 1),
    BCLIM_LA8: (2, 1),
    BCLIM_HILO8: (2, 1),
    BCLIM_L8: (1, 1),
    BCLIM_A8: (1, 1),
    BCLIM_LA4: (1, 1),
    BCLIM_ETC1A4: (1, 1),
    BCLIM_L4: (1, 2),
    BCLIM_A4: (1, 2),
    BCLIM_ETC1: (1, 2),
}


def decode_texi_mips(meta: bytes, pixels: bytes) -> list[Image.Image]:
    """Decode all mipmap levels (level 0 + levels 1..N-1) from a LovePlus+ SERI TEXI + TEX pair."""
    if len(meta) < 20 or meta[:4] != b"SERI":
        raise ValueError("Invalid TEXI SERI header")
    marker = meta.find(b"iiii")
    if marker < 0:
        raise ValueError("Missing SERI integer array descriptor in TEXI")
    pos = marker
    while pos < len(meta) and meta[pos : pos + 1] == b"i":
        pos += 1
    field_count = pos - marker
    if field_count < 4 or pos + field_count * 4 > len(meta):
        raise ValueError("Truncated TEXI integer fields")
    fields = struct.unpack_from(f"<{field_count}I", meta, pos)
    width, height, mip_count, source_fmt = fields[0], fields[1], max(1, fields[2]), fields[3]
    if source_fmt not in L2MGTEX_TO_BCLIM:
        raise ValueError(f"Unsupported TEXI format: 0x{source_fmt:x}")
    bclim_fmt = L2MGTEX_TO_BCLIM[source_fmt]
    bn, bd = _BPP_MAP[bclim_fmt]
    padded_w = max(8, next_power_of_two(width))
    padded_h = max(8, next_power_of_two(height))

    levels: list[Image.Image] = []
    offset = 0
    for lvl in range(mip_count):
        lw = max(1, width >> lvl)
        lh = max(1, height >> lvl)
        pw = max(8, padded_w >> lvl)
        ph = max(8, padded_h >> lvl)
        lvl_bytes = (pw * ph * bn) // bd
        if lvl == 0 and offset + lvl_bytes > len(pixels):
            # Fallback if single-level buffer is shorter than padded Po2
            lvl_bytes = len(pixels)
        elif offset + lvl_bytes > len(pixels):
            break
        rgba = decode_pica200(pixels[offset : offset + lvl_bytes], pw, ph, bclim_fmt)
        offset += lvl_bytes
        levels.append(Image.fromarray(rgba[:lh, :lw, :]))
    if not levels:
        raise ValueError("No decodable mip levels in TEXI")
    return levels


def decode_texi(meta: bytes, pixels: bytes) -> Image.Image:
    """Decode level 0 of a LovePlus+ SERI TEXI metadata + TEX pixel buffer pair into an RGBA PIL.Image."""
    return decode_texi_mips(meta, pixels)[0]


def image_to_png_bytes(img: Image.Image) -> bytes:
    buf = io.BytesIO()
    img.save(buf, format="PNG")
    return buf.getvalue()
