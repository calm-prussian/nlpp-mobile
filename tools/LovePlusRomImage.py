#!/usr/bin/env python3
"""Pure-Python read-only 3DS NCSD (.cci), CIA (.cia), and LayeredFS patch reader.

Supports both official Phase 4 player input modes without ctrtool/3dstool or full-disk extraction:
  1. Japanese Rev.00 CCI/CIA + Chinese LayeredFS patch (directory, .zip, or Chinese CCI/CIA)
  2. Pre-patched Chinese CCI/CIA

All RomFS and ExeFS reads seek directly inside the source image via bounded slices.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import struct
import zipfile
import zlib
from dataclasses import dataclass
from pathlib import Path
from typing import BinaryIO

MEDIA_UNIT = 0x200
IVFC_MAGIC = b"IVFC"
ROMFS_UNUSED = 0xFFFFFFFF
IMG_SECTOR_SIZE = 0x800
ALT_PACK_MAGIC = b"\x20\x00\x00\x00"


def decompress_blz(data: bytes) -> bytes:
    """Decompress 3DS ExeFS .code backward LZ77 (BLZ) payload in pure Python."""
    if len(data) < 8:
        return data
    buf_top_and_bottom, extra_size = struct.unpack_from("<II", data, len(data) - 8)
    header_size = buf_top_and_bottom >> 24
    compressed_len = buf_top_and_bottom & 0xFFFFFF
    if header_size < 8 or compressed_len == 0 or compressed_len > len(data):
        return data
    out = bytearray(data) + bytearray(extra_size)
    in_pos = len(data) - header_size
    out_pos = len(data) + extra_size
    stop_pos = len(data) - compressed_len
    while in_pos > stop_pos:
        in_pos -= 1
        flags = data[in_pos]
        for _ in range(8):
            if in_pos <= stop_pos:
                break
            if flags & 0x80:
                in_pos -= 2
                pair = (data[in_pos + 1] << 8) | data[in_pos]
                length = ((pair >> 12) & 0xF) + 3
                disp = (pair & 0xFFF) + 3
                for _ in range(length):
                    out_pos -= 1
                    out[out_pos] = out[out_pos + disp]
            else:
                in_pos -= 1
                out_pos -= 1
                out[out_pos] = data[in_pos]
            flags <<= 1
    return bytes(out)


def darc_files(data: bytes) -> dict[str, bytes]:
    """Extract all files from a Nintendo DARC archive in pure Python."""
    if len(data) < 28 or data[:4] != b"darc" or data[4:6] not in (b"\xff\xfe", b"\xfe\xff"):
        raise RomImageError("Unsupported DARC container")
    endian = "<" if data[4:6] == b"\xff\xfe" else ">"
    length, table, table_size, payload = struct.unpack_from(endian + "4I", data, 12)
    _, _, count = struct.unpack_from(endian + "3I", data, table)
    names = table + count * 12
    if not (length == len(data) and count > 0 and names <= table + table_size <= payload <= length):
        raise RomImageError("Invalid DARC table bounds")
    stack = [(count, "")]
    files: dict[str, bytes] = {}
    for index in range(1, count):
        while index >= stack[-1][0]:
            stack.pop()
        end, prefix = stack[-1]
        flags, offset, size = struct.unpack_from(endian + "3I", data, table + index * 12)
        start = names + (flags & 0xFFFFFF)
        stop = start
        while stop + 2 <= table + table_size and data[stop : stop + 2] != b"\x00\x00":
            stop += 2
        if stop + 2 > table + table_size:
            raise RomImageError("Invalid DARC filename")
        name = data[start:stop].decode("utf-16-le" if endian == "<" else "utf-16-be")
        if "/" in name or "\\" in name or name == "..":
            raise RomImageError(f"Unsafe DARC member name: {name!r}")
        path = prefix if (name == "." and (flags & 0x01000000)) else prefix + name
        if flags & 0x01000000:
            if not (index < size <= end):
                raise RomImageError("Invalid DARC directory extent")
            stack.append((size, path if path == prefix else path + "/"))
        else:
            if path in files or not (payload <= offset <= offset + size <= length):
                raise RomImageError(f"Invalid DARC entry: {path}")
            files[path] = data[offset : offset + size]
    return files


class ImgBinArchive:
    """Pure-Python reader for LovePlus+ img.bin (5,683 PACK groups + zlib decompression)."""

    def __init__(self, data: bytes | memoryview, localized: bool = False) -> None:
        self.data = data
        self.localized = localized
        self.groups: list[tuple[int, int, int, int, int]] = []
        self._tables: dict[int, dict[str, tuple[int, int, int, int]]] = {}
        self._raw_tables: dict[int, list[tuple[str, bytes, int, int, int, int]]] = {}
        end = len(data)
        for offset in range(0, end - 31, IMG_SECTOR_SIZE):
            magic = bytes(data[offset : offset + 4])
            if magic != b"PACK" and magic != ALT_PACK_MAGIC:
                continue
            _, version, _, count, indices, names, body, packed, _, _ = struct.unpack_from(
                "<4sBBH6I", data, offset
            )
            if (
                count
                and (version == 10 or magic == ALT_PACK_MAGIC)
                and 32 + 32 * count <= names <= indices
                and indices + 4 * count <= body <= min(packed, end - offset)
            ):
                self.groups.append((offset, count, indices, names, body))
        if not self.groups:
            raise RomImageError("No valid PACK groups found in img.bin")

    @property
    def package_count(self) -> int:
        return len(self.groups)

    def raw_entries(self, group: int) -> list[tuple[str, bytes, int, int, int, int]]:
        """Return all PACK entries (name, tag4, abs_offset, stored_size, uncompressed_size, compression) without dedup."""
        if not 0 <= group < len(self.groups):
            raise KeyError(group)
        if group not in self._raw_tables:
            offset, count, indices, names, _ = self.groups[group]
            items: list[tuple[str, bytes, int, int, int, int]] = []
            end = len(self.data)
            for index in range(count):
                (pointer,) = struct.unpack_from("<I", self.data, offset + indices + 4 * index)
                begin = offset + names + pointer
                stop = begin
                limit = offset + indices
                while stop < limit and self.data[stop] != 0:
                    stop += 1
                if stop >= limit:
                    raise RomImageError("Invalid PACK filename")
                name = bytes(self.data[begin:stop]).decode("utf-8", errors="strict")
                tag, _, size, plain, _, compression, packed_size, packed = struct.unpack_from(
                    "<4s7I", self.data, offset + 32 + index * 32
                )
                relative, stored = (packed, packed_size) if compression else (plain, size)
                if (stored and relative < indices + 4 * count) or offset + relative + stored > end:
                    raise RomImageError(f"Invalid PACK entry: {name}")
                items.append((name, tag, offset + relative, stored, size, compression))
            self._raw_tables[group] = items
        return self._raw_tables[group]

    def read_entry(self, start: int, stored: int, size: int, compression: int, label: str = "") -> bytes:
        payload = bytes(self.data[start : start + stored])
        if compression:
            decoder = zlib.decompressobj()
            payload = decoder.decompress(payload, size + 1)
            if not decoder.eof or decoder.unused_data:
                raise RomImageError(f"Invalid compressed PACK entry: {label}")
        if len(payload) != size:
            raise RomImageError(f"Unexpected PACK entry size for {label}: {len(payload)} != {size}")
        return payload

    def read_texi_pair(self, group: int, name: str) -> tuple[bytes, bytes]:
        """Read paired (TEXI metadata, TEX  pixel payload) for a .texi texture in img.bin."""
        meta_bytes = None
        tex_bytes = None
        for ename, tag, start, stored, size, comp in self.raw_entries(group):
            if ename != name:
                continue
            if tag == b"TEXI":
                meta_bytes = self.read_entry(start, stored, size, comp, name)
            elif tag == b"TEX ":
                tex_bytes = self.read_entry(start, stored, size, comp, name)
        if meta_bytes is None or tex_bytes is None:
            raise KeyError(f"Incomplete TEXI/TEX pair in group {group}: {name}")
        return meta_bytes, tex_bytes

    def files(self, group: int) -> dict[str, tuple[int, int, int, int]]:
        if not 0 <= group < len(self.groups):
            raise KeyError(group)
        if group not in self._tables:
            rows: dict[str, tuple[int, int, int, int]] = {}
            for name, _tag, start, stored, size, compression in self.raw_entries(group):
                rows.setdefault(name, (start, stored, size, compression))
            self._tables[group] = rows
        return self._tables[group]

    def read(self, group: int, name: str) -> bytes:
        start, stored, size, compression = self.files(group)[name]
        payload = bytes(self.data[start : start + stored])
        if compression:
            decoder = zlib.decompressobj()
            payload = decoder.decompress(payload, size + 1)
            if not decoder.eof or decoder.unused_data:
                raise RomImageError(f"Invalid compressed PACK entry: {name}")
        if len(payload) != size:
            raise RomImageError(f"Unexpected PACK entry size for {name}: {len(payload)} != {size}")
        return payload

    def native_resource_offsets(self) -> dict[int, int]:
        """Parse img.bin's native 0x800-sector resource directory (high16 logical ID -> byte offset)."""
        cached = getattr(self, "_native_offsets", None)
        if cached is not None:
            return cached
        sector_size = 0x800
        header = struct.unpack_from("<11I", self.data, 0)
        if header[0] != 10 or not (header[2] & 1):
            raise RomImageError("Unsupported native img.bin resource directory")
        offsets: dict[int, int] = {}
        for bank in range(header[6]):
            bank_at = sector_size + header[5] + bank * 12
            _, count, relative = struct.unpack_from("<3I", self.data, bank_at)
            start = sector_size + relative
            end = start + count * 8
            if end > len(self.data):
                raise RomImageError("Native img.bin resource bank exceeds file")
            for logical_id, sector in struct.iter_unpack("<II", self.data[start:end]):
                off = (sector + 1) * sector_size
                if off < len(self.data):
                    offsets.setdefault(logical_id, off)
        self._native_offsets = offsets
        return offsets

    def read_native_blob(self, high16_id: int, size: int) -> bytes:
        """Read a raw non-PACK binary resource (e.g. 0x1502 sleep_refine, 0x1503 condition_database) by logical high16 ID."""
        offsets = self.native_resource_offsets()
        off = offsets.get(high16_id)
        if off is None or off + size > len(self.data):
            raise KeyError(f"Native img.bin resource 0x{high16_id:04x} (size={size}) not found")
        return bytes(self.data[off : off + size])


class RomImageError(ValueError):
    pass


def _align64(value: int) -> int:
    return (value + 63) & ~63


@dataclass(frozen=True)
class RomSlice:
    offset: int
    size: int


class _NcchView:
    """Zero-copy view into an unencrypted Partition 0 NCCH container."""

    def __init__(self, stream: BinaryIO, ncch_offset: int, ncch_size: int) -> None:
        self.stream = stream
        self.ncch_offset = ncch_offset
        self.ncch_size = ncch_size

        stream.seek(ncch_offset)
        hdr = stream.read(0x200)
        if len(hdr) < 0x200 or hdr[0x100:0x104] != b"NCCH":
            raise RomImageError(f"Missing NCCH header at 0x{ncch_offset:x}")

        self.content_size = struct.unpack_from("<I", hdr, 0x104)[0] * MEDIA_UNIT
        self.title_id = struct.unpack_from("<Q", hdr, 0x108)[0]
        self.product_code = hdr[0x150:0x160].split(b"\0", 1)[0].decode("ascii", errors="replace")
        self.flags = hdr[0x188:0x190]
        no_crypto = bool(self.flags[7] & 0x04)
        if not no_crypto:
            raise RomImageError(
                f"Encrypted 3DS ROM detected ({self.product_code}); decrypt the CCI/CIA before rebuilding resources."
            )

        exefs_off = struct.unpack_from("<I", hdr, 0x1A0)[0] * MEDIA_UNIT
        exefs_size = struct.unpack_from("<I", hdr, 0x1A4)[0] * MEDIA_UNIT
        romfs_off = struct.unpack_from("<I", hdr, 0x1B0)[0] * MEDIA_UNIT
        romfs_size = struct.unpack_from("<I", hdr, 0x1B4)[0] * MEDIA_UNIT

        self.exefs_files: dict[str, RomSlice] = {}
        if exefs_off and exefs_size:
            self._parse_exefs(ncch_offset + exefs_off, exefs_size)

        self.romfs_files: dict[str, RomSlice] = {}
        if romfs_off and romfs_size:
            self._parse_romfs(ncch_offset + romfs_off, romfs_size)

    def _parse_exefs(self, base: int, size: int) -> None:
        self.stream.seek(base)
        table = self.stream.read(0x200)
        if len(table) < 0x200:
            raise RomImageError("Truncated ExeFS header")
        for i in range(10):
            raw_name, off, length = struct.unpack_from("<8sII", table, i * 16)
            name = raw_name.split(b"\0", 1)[0].decode("ascii", errors="ignore")
            if not name or length == 0:
                continue
            abs_off = base + 0x200 + off
            if abs_off + length > base + size:
                raise RomImageError(f"ExeFS entry out of bounds: {name}")
            self.exefs_files[name] = RomSlice(abs_off, length)

    def _parse_romfs(self, base: int, size: int) -> None:
        self.stream.seek(base)
        ivfc = self.stream.read(0x100)
        if len(ivfc) < 0x60 or ivfc[0:4] != IVFC_MAGIC:
            raise RomImageError(f"Missing RomFS IVFC header at 0x{base:x}")
        master_hash_size = struct.unpack_from("<I", ivfc, 0x08)[0]
        # Level 1/2/3 descriptors at 0x0C, 0x24, 0x3C (each 24 bytes: offset u64, size u64, block_log2 u32, reserved u32)
        l1_size = struct.unpack_from("<Q", ivfc, 0x14)[0]
        l1_block = 1 << struct.unpack_from("<I", ivfc, 0x1C)[0]
        l2_size = struct.unpack_from("<Q", ivfc, 0x2C)[0]
        l2_block = 1 << struct.unpack_from("<I", ivfc, 0x34)[0]
        l3_block = 1 << struct.unpack_from("<I", ivfc, 0x4C)[0]

        def align(val: int, block: int) -> int:
            return (val + block - 1) & ~(block - 1)

        # Level 3 offset inside IVFC: aligned after header+masterhash, level1, level2, OR direct 0x1000 alignment
        # Standard CTR RomFS layout places Level 3 at align(0x60 + master_hash_size, l3_block) + ...
        # Wait: in 3DS IVFC, level 3 sits directly at align(0x60 + master_hash_size, l3_block) (before level1/level2!)
        # or after them depending on builder. Detect by checking RomFS header_len == 0x28!
        candidates = [
            align(0x60 + master_hash_size, l3_block),
            0x1000,
            align(0x60 + master_hash_size, l1_block) + align(l1_size, l2_block) + align(l2_size, l3_block),
        ]
        level3_base = None
        for cand in candidates:
            if cand + 0x28 > size:
                continue
            self.stream.seek(base + cand)
            rh = self.stream.read(0x28)
            hdr_len, dir_hash_off, dir_hash_len, dir_meta_off, dir_meta_len, file_hash_off, file_hash_len, file_meta_off, file_meta_len, data_off = struct.unpack("<10I", rh)
            if hdr_len == 0x28 and dir_meta_off < size and file_meta_off < size and data_off < size:
                level3_base = base + cand
                break
        if level3_base is None:
            raise RomImageError(f"Could not locate RomFS Level 3 header inside IVFC at 0x{base:x}")

        self.stream.seek(level3_base + dir_meta_off)
        dir_meta = self.stream.read(dir_meta_len)
        self.stream.seek(level3_base + file_meta_off)
        file_meta = self.stream.read(file_meta_len)
        data_base = level3_base + data_off

        def walk_dir(offset: int, prefix: str) -> None:
            while offset != ROMFS_UNUSED:
                parent, sibling, first_child, first_file, _hash_next, name_len = struct.unpack_from("<6I", dir_meta, offset)
                name = dir_meta[offset + 24 : offset + 24 + name_len].decode("utf-16-le") if name_len else ""
                cur_prefix = f"{prefix}/{name}" if prefix and name else (name or prefix)

                f_off = first_file
                while f_off != ROMFS_UNUSED:
                    _f_parent, f_sibling, f_data_off, f_data_size, _f_hash, f_name_len = struct.unpack_from(
                        "<IIQQII", file_meta, f_off
                    )
                    f_name = file_meta[f_off + 32 : f_off + 32 + f_name_len].decode("utf-16-le")
                    rel = f"{cur_prefix}/{f_name}" if cur_prefix else f_name
                    self.romfs_files[rel] = RomSlice(data_base + f_data_off, f_data_size)
                    f_off = f_sibling

                if first_child != ROMFS_UNUSED:
                    walk_dir(first_child, cur_prefix)
                offset = sibling

        walk_dir(0, "")


def _locate_ncch_in_cci(stream: BinaryIO, total_size: int) -> tuple[int, int]:
    stream.seek(0)
    hdr = stream.read(0x200)
    if len(hdr) < 0x200 or hdr[0x100:0x104] != b"NCSD":
        raise RomImageError("Not a valid NCSD (.cci) image")
    p0_off, p0_len = struct.unpack_from("<II", hdr, 0x120)
    off = p0_off * MEDIA_UNIT
    length = p0_len * MEDIA_UNIT
    if off == 0 or off + length > total_size:
        raise RomImageError("Invalid NCSD partition 0 bounds")
    return off, length


def _locate_ncch_in_cia(stream: BinaryIO, total_size: int) -> tuple[int, int]:
    stream.seek(0)
    hdr = stream.read(0x20)
    if len(hdr) < 0x20:
        raise RomImageError("Truncated CIA header")
    hdr_size, _cia_type, _cia_ver, cert_size, tik_size, tmd_size, _meta_size, content_size = struct.unpack(
        "<IHHIIIIQ", hdr
    )
    if hdr_size != 0x2020:
        raise RomImageError(f"Unexpected CIA header size: 0x{hdr_size:x}")
    content_off = _align64(hdr_size) + _align64(cert_size) + _align64(tik_size) + _align64(tmd_size)
    if content_off + 0x200 > total_size:
        raise RomImageError("CIA content offset out of range")
    # Partition 0 (index 0) starts directly at content_off
    return content_off, min(content_size, total_size - content_off)


class RomImage:
    """Unified read-only RomFS + ExeFS facade over CCI, CIA, and optional LayeredFS/ROM patch."""

    def __init__(self, rom_path: Path, patch_path: Path | None = None) -> None:
        self.rom_path = Path(rom_path)
        self.patch_path = Path(patch_path) if patch_path else None
        if not self.rom_path.is_file():
            raise RomImageError(f"ROM file not found: {self.rom_path}")

        self._stream = self.rom_path.open("rb")
        self._patch_stream: BinaryIO | None = None
        self._patch_zip: zipfile.ZipFile | None = None
        self._patch_ncch: _NcchView | None = None
        self._patch_dir_files: dict[str, Path] = {}
        self._patch_zip_files: dict[str, str] = {}

        try:
            total_size = self.rom_path.stat().st_size
            self._stream.seek(0x100)
            magic = self._stream.read(4)
            if magic == b"NCSD":
                self.container_kind = "cci"
                off, length = _locate_ncch_in_cci(self._stream, total_size)
            elif magic == b"NCCH":
                self.container_kind = "ncch"
                off, length = 0, total_size
            else:
                self.container_kind = "cia"
                off, length = _locate_ncch_in_cia(self._stream, total_size)
            self._base = _NcchView(self._stream, off, length)

            if self.patch_path is not None:
                self._attach_patch(self.patch_path)
        except Exception:
            self.close()
            raise

    def _attach_patch(self, patch_path: Path) -> None:
        if patch_path.is_dir():
            for f in sorted(patch_path.rglob("*")):
                if not f.is_file() or f.name == ".DS_Store":
                    continue
                rel = f.relative_to(patch_path).as_posix()
                # Normalize LayeredFS prefixes like luma/titles/<tid>/romfs/... or romfs/...
                norm = _strip_romfs_prefix(rel)
                if norm is not None:
                    self._patch_dir_files[norm] = f
        elif patch_path.is_file() and patch_path.suffix.lower() == ".zip":
            self._patch_zip = zipfile.ZipFile(patch_path, "r")
            for info in self._patch_zip.infolist():
                if info.is_dir():
                    continue
                norm = _strip_romfs_prefix(info.filename)
                if norm is not None:
                    self._patch_zip_files[norm] = info.filename
        elif patch_path.is_file() and patch_path.suffix.lower() in (".cci", ".3ds", ".cia", ".cxi"):
            self._patch_stream = patch_path.open("rb")
            psize = patch_path.stat().st_size
            self._patch_stream.seek(0x100)
            pmagic = self._patch_stream.read(4)
            if pmagic == b"NCSD":
                poff, plen = _locate_ncch_in_cci(self._patch_stream, psize)
            elif pmagic == b"NCCH":
                poff, plen = 0, psize
            else:
                poff, plen = _locate_ncch_in_cia(self._patch_stream, psize)
            self._patch_ncch = _NcchView(self._patch_stream, poff, plen)
        else:
            raise RomImageError(f"Unsupported patch input: {patch_path}")

    def close(self) -> None:
        if self._patch_zip is not None:
            self._patch_zip.close()
            self._patch_zip = None
        if self._patch_stream is not None:
            self._patch_stream.close()
            self._patch_stream = None
        if self._stream is not None:
            self._stream.close()
            self._stream = None

    def __enter__(self) -> "RomImage":
        return self

    def __exit__(self, *args) -> None:
        self.close()

    @property
    def product_code(self) -> str:
        return self._base.product_code

    @property
    def title_id_hex(self) -> str:
        return f"{self._base.title_id:016X}"

    def list_romfs_files(self) -> list[str]:
        names = set(self._base.romfs_files.keys())
        names.update(self._patch_dir_files.keys())
        names.update(self._patch_zip_files.keys())
        if self._patch_ncch is not None:
            names.update(self._patch_ncch.romfs_files.keys())
        return sorted(names)

    def has_romfs_file(self, relative: str) -> bool:
        return (
            relative in self._patch_dir_files
            or relative in self._patch_zip_files
            or (self._patch_ncch is not None and relative in self._patch_ncch.romfs_files)
            or relative in self._base.romfs_files
        )

    def romfs_size(self, relative: str) -> int:
        if relative in self._patch_dir_files:
            return self._patch_dir_files[relative].stat().st_size
        if relative in self._patch_zip_files:
            return self._patch_zip.getinfo(self._patch_zip_files[relative]).file_size
        if self._patch_ncch is not None and relative in self._patch_ncch.romfs_files:
            return self._patch_ncch.romfs_files[relative].size
        if relative in self._base.romfs_files:
            return self._base.romfs_files[relative].size
        raise KeyError(f"RomFS file not found: {relative}")

    def read_romfs_bytes(self, relative: str) -> bytes:
        if relative in self._patch_dir_files:
            return self._patch_dir_files[relative].read_bytes()
        if relative in self._patch_zip_files:
            return self._patch_zip.read(self._patch_zip_files[relative])
        if self._patch_ncch is not None and relative in self._patch_ncch.romfs_files:
            sl = self._patch_ncch.romfs_files[relative]
            self._patch_stream.seek(sl.offset)
            return self._patch_stream.read(sl.size)
        if relative in self._base.romfs_files:
            sl = self._base.romfs_files[relative]
            self._stream.seek(sl.offset)
            return self._stream.read(sl.size)
        raise KeyError(f"RomFS file not found: {relative}")

    def read_romfs_slice(self, relative: str, offset: int, length: int) -> bytes:
        """Read a byte range inside a large RomFS member (e.g., Siren14Voice.spp) without copying the full file."""
        if offset < 0 or length < 0:
            raise ValueError("Slice offset/length must be non-negative")
        if relative in self._patch_dir_files:
            with self._patch_dir_files[relative].open("rb") as f:
                f.seek(offset)
                return f.read(length)
        if self._patch_ncch is not None and relative in self._patch_ncch.romfs_files:
            sl = self._patch_ncch.romfs_files[relative]
            if offset + length > sl.size:
                raise ValueError(f"Slice out of range for {relative}")
            self._patch_stream.seek(sl.offset + offset)
            return self._patch_stream.read(length)
        if relative in self._base.romfs_files and relative not in self._patch_zip_files:
            sl = self._base.romfs_files[relative]
            if offset + length > sl.size:
                raise ValueError(f"Slice out of range for {relative}")
            self._stream.seek(sl.offset + offset)
            return self._stream.read(length)
        data = self.read_romfs_bytes(relative)
        if offset + length > len(data):
            raise ValueError(f"Slice out of range for {relative}")
        return data[offset : offset + length]

    def read_exefs_bytes(self, name: str) -> bytes:
        if self._patch_ncch is not None and name in self._patch_ncch.exefs_files:
            sl = self._patch_ncch.exefs_files[name]
            self._patch_stream.seek(sl.offset)
            return self._patch_stream.read(sl.size)
        if name in self._base.exefs_files:
            sl = self._base.exefs_files[name]
            self._stream.seek(sl.offset)
            return self._stream.read(sl.size)
        raise KeyError(f"ExeFS entry not found: {name}")

    def read_code_bin(self) -> bytes:
        """Read and BLZ-decompress ExeFS .code into the flat ARM code.bin image."""
        return decompress_blz(self.read_exefs_bytes(".code"))

    def has_patch_img_bin(self) -> bool:
        return (
            "img.bin" in self._patch_dir_files
            or "img.bin" in self._patch_zip_files
            or (self._patch_ncch is not None and "img.bin" in self._patch_ncch.romfs_files)
        )

    def read_base_romfs_bytes(self, relative: str) -> bytes:
        """Read directly from the base ROM RomFS without applying any patch overlay."""
        if relative in self._base.romfs_files:
            sl = self._base.romfs_files[relative]
            self._stream.seek(sl.offset)
            return self._stream.read(sl.size)
        raise KeyError(f"Base RomFS file not found: {relative}")

    def open_img_bin(self, *, prefer_patch: bool = False) -> ImgBinArchive:
        """Load img.bin (base or localized patch) as an ImgBinArchive."""
        if prefer_patch and self.has_patch_img_bin():
            return ImgBinArchive(self.read_romfs_bytes("img.bin"), localized=True)
        if prefer_patch:
            # Pre-patched Chinese CCI/CIA has localized img.bin directly in base RomFS
            return ImgBinArchive(self.read_base_romfs_bytes("img.bin"), localized=True)
        return ImgBinArchive(self.read_base_romfs_bytes("img.bin"), localized=False)

    def summary(self) -> dict:
        romfs = self.list_romfs_files()
        has_voice_bank = all(
            self.has_romfs_file(p)
            for p in (
                "Plus/Sound/Siren14voice.bin",
                "Plus/Sound/Siren14Voice.dpb",
                "Plus/Sound/Siren14Voice.spp",
            )
        )
        has_img = self.has_romfs_file("img.bin") or self.has_romfs_file("Image/img.bin")
        has_scripts = any(p.startswith("script/bin/script/") for p in romfs)
        has_text = any("TextResource" in p for p in romfs)
        patch_count = (
            len(self._patch_dir_files)
            + len(self._patch_zip_files)
            + (len(self._patch_ncch.romfs_files) if self._patch_ncch else 0)
        )
        return {
            "romPath": str(self.rom_path),
            "container": self.container_kind,
            "productCode": self.product_code,
            "titleId": self.title_id_hex,
            "exefsEntries": sorted(self._base.exefs_files.keys()),
            "romfsFileCount": len(romfs),
            "patchOverlayCount": patch_count,
            "hasVoiceBank": has_voice_bank,
            "hasImageArchive": has_img,
            "hasScripts": has_scripts,
            "hasTextResource": has_text,
        }


_KNOWN_ROMFS_ROOTS = ("Image", "Plus", "SystemData", "script", "Sound", "Model", "Data", "dictionary", "img.bin")
_KNOWN_ROMFS_ROOTS_LOWER = {k.lower(): k for k in _KNOWN_ROMFS_ROOTS}


def _strip_romfs_prefix(relative: str) -> str | None:
    parts = [p for p in relative.replace("\\", "/").split("/") if p and p != "."]
    if any(p.startswith("._") or p in ("__MACOSX", ".DS_Store", "Thumbs.db") for p in parts):
        return None
    lower = [p.lower() for p in parts]
    if "romfs" in lower:
        idx = lower.index("romfs")
        rest = parts[idx + 1 :]
        return "/".join(rest) if rest else None
    # Direct or single/multi-folder-wrapped RomFS top-level folder inside a patch folder/zip
    for idx, low in enumerate(lower):
        if low in _KNOWN_ROMFS_ROOTS_LOWER:
            canonical_head = _KNOWN_ROMFS_ROOTS_LOWER[low]
            rest = [canonical_head] + parts[idx + 1 :]
            if canonical_head == "img.bin" and len(rest) != 1:
                continue
            return "/".join(rest)
    return None


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rom", type=Path, required=True)
    parser.add_argument("--patch", type=Path)
    args = parser.parse_args(argv)
    with RomImage(args.rom, args.patch) as img:
        print(json.dumps(img.summary(), ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
