#!/usr/bin/env python3
"""Pure-Python Nintendo 3DS BCSAR / CBNK / CWAR / CWAV unpacker and SoundFont 2 (.sf2) builder.

Extracts CSEQ, CBNK, CWAR, and CWAV payloads directly from Plus/Sound/*.bcsar inside a 3DS ROM
and synthesizes standard RIFF SoundFont 2 (.sf2) files compatible with tools/LovePlusSoundFont.py
and tools/LovePlusMidiRenderer.swift (AVFoundation / FluidSynth), without any external Windows tools.
"""
from __future__ import annotations

import array
import io
import math
import struct
import sys
import threading
import wave
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Iterable


class BcsarError(ValueError):
    pass


def _u16(b: bytes, off: int) -> int:
    return struct.unpack_from("<H", b, off)[0]


def _u32(b: bytes, off: int) -> int:
    return struct.unpack_from("<I", b, off)[0]


def _s16(b: bytes, off: int) -> int:
    return struct.unpack_from("<h", b, off)[0]


def _f32(b: bytes, off: int) -> float:
    return struct.unpack_from("<f", b, off)[0]


@dataclass(frozen=True)
class DecodedWave:
    sample_rate: int
    channels: int
    looped: bool
    loop_start: int
    loop_end: int
    pcm16_channels: tuple[bytes, ...]  # little-endian int16 bytes per channel

    @property
    def frame_count(self) -> int:
        return len(self.pcm16_channels[0]) // 2 if self.pcm16_channels else 0

    def to_wav_bytes(self) -> bytes:
        buf = io.BytesIO()
        with wave.open(buf, "wb") as w:
            w.setnchannels(self.channels)
            w.setsampwidth(2)
            w.setframerate(self.sample_rate)
            if self.channels == 1:
                w.writeframes(self.pcm16_channels[0])
            else:
                try:
                    import numpy as np

                    left_np = np.frombuffer(self.pcm16_channels[0], dtype="<i2")
                    right_np = np.frombuffer(self.pcm16_channels[1], dtype="<i2")
                    w.writeframes(np.column_stack((left_np, right_np)).tobytes())
                except Exception:
                    n = self.frame_count
                    left = struct.unpack(f"<{n}h", self.pcm16_channels[0])
                    right = struct.unpack(f"<{n}h", self.pcm16_channels[1])
                    interleaved = array.array("h", [0] * (n * 2))
                    interleaved[0::2] = array.array("h", left)
                    interleaved[1::2] = array.array("h", right)
                    if sys.byteorder != "little":
                        interleaved.byteswap()
                    w.writeframes(interleaved.tobytes())
        return buf.getvalue()


def decode_dsp_adpcm(data: bytes, sample_count: int, coefs: tuple[int, ...], hist1: int = 0, hist2: int = 0) -> bytes:
    """Decode Nintendo GC/Wii/3DS 4-bit DSP-ADPCM into little-endian PCM16 bytes."""
    out = array.array("h", [0] * sample_count)
    pos = 0
    written = 0
    h1, h2 = hist1, hist2
    n_bytes = len(data)
    while written < sample_count and pos < n_bytes:
        header = data[pos]
        pos += 1
        scale = 1 << (header & 0xF)
        c_idx = ((header >> 4) & 0x7) << 1
        c1 = coefs[c_idx]
        c2 = coefs[c_idx + 1]
        for _ in range(7):
            if written >= sample_count or pos >= n_bytes:
                break
            byte = data[pos]
            pos += 1
            n1 = (byte >> 4) & 0xF
            if n1 >= 8:
                n1 -= 16
            sample = (((n1 * scale) << 11) + 1024 + (c1 * h1 + c2 * h2)) >> 11
            if sample > 32767:
                sample = 32767
            elif sample < -32768:
                sample = -32768
            out[written] = sample
            h2 = h1
            h1 = sample
            written += 1
            if written >= sample_count:
                break
            n2 = byte & 0xF
            if n2 >= 8:
                n2 -= 16
            sample = (((n2 * scale) << 11) + 1024 + (c1 * h1 + c2 * h2)) >> 11
            if sample > 32767:
                sample = 32767
            elif sample < -32768:
                sample = -32768
            out[written] = sample
            h2 = h1
            h1 = sample
            written += 1
    if sys.byteorder != "little":
        out.byteswap()
    return out.tobytes()


def decode_cwav(data: bytes) -> DecodedWave:
    """Decode a Nintendo 3DS CWAV container (PCM8 / PCM16 / DSP-ADPCM) to PCM16."""
    if len(data) < 0x40 or data[:4] != b"CWAV":
        raise BcsarError("Invalid CWAV header")
    chunk_count = _u16(data, 16)
    info_off = data_off = None
    for i in range(chunk_count):
        tag = _u16(data, 20 + i * 12)
        off = _u32(data, 24 + i * 12)
        if tag == 0x7000:
            info_off = off
        elif tag == 0x7001:
            data_off = off
    if info_off is None or data_off is None:
        raise BcsarError("CWAV missing INFO or DATA chunk")

    ib = info_off + 8
    encoding = data[ib]
    looped = bool(data[ib + 1])
    sample_rate = _u32(data, ib + 4)
    loop_start = _u32(data, ib + 8)
    loop_end = _u32(data, ib + 12)
    ch_table = ib + 20
    ch_count = _u32(data, ch_table)
    data_base = data_off + 8

    channels: list[bytes] = []
    for ch in range(ch_count):
        _, rel = struct.unpack_from("<II", data, ch_table + 4 + ch * 8)
        ch_info = ch_table + rel
        _, sample_rel = struct.unpack_from("<II", data, ch_info)
        codec_tag, codec_rel = struct.unpack_from("<II", data, ch_info + 8)
        raw_start = data_base + sample_rel
        if encoding == 0:  # PCM8 signed
            raw = data[raw_start : raw_start + loop_end]
            try:
                import numpy as np

                pcm = (np.frombuffer(raw, dtype=np.int8).astype("<i2") << 8).tobytes()
            except Exception:
                unpacked = struct.unpack(f"<{len(raw)}b", raw)
                pcm = struct.pack(f"<{len(raw)}h", *(v << 8 for v in unpacked))
            channels.append(pcm)
        elif encoding == 1:  # PCM16
            channels.append(data[raw_start : raw_start + loop_end * 2])
        elif encoding == 2:  # DSP-ADPCM
            adpcm_info = ch_info + codec_rel
            coefs = struct.unpack_from("<16h", data, adpcm_info)
            # Context starts at +32: pred_scale (u16), hist1 (s16), hist2 (s16)
            hist1 = _s16(data, adpcm_info + 34)
            hist2 = _s16(data, adpcm_info + 36)
            n_frames = (loop_end + 13) // 14
            raw = data[raw_start : raw_start + n_frames * 8]
            channels.append(decode_dsp_adpcm(raw, loop_end, coefs, hist1, hist2))
        else:
            raise BcsarError(f"Unsupported CWAV encoding: {encoding}")

    return DecodedWave(
        sample_rate=sample_rate,
        channels=ch_count,
        looped=looped,
        loop_start=loop_start,
        loop_end=loop_end,
        pcm16_channels=tuple(channels),
    )


def unpack_cwar(data: bytes) -> list[bytes]:
    """Return list of raw CWAV byte buffers stored inside a CWAR wave archive."""
    if len(data) < 0x40 or data[:4] != b"CWAR":
        raise BcsarError("Invalid CWAR header")
    chunk_count = _u16(data, 16)
    info_off = file_off = None
    for i in range(chunk_count):
        tag = _u16(data, 20 + i * 12)
        off = _u32(data, 24 + i * 12)
        if tag == 0x6800:
            info_off = off
        elif tag == 0x6801:
            file_off = off
    if info_off is None or file_off is None:
        raise BcsarError("CWAR missing INFO or FILE chunk")
    count = _u32(data, info_off + 8)
    fbase = file_off + 8
    waves: list[bytes] = []
    for i in range(count):
        _, woff, wsz = struct.unpack_from("<III", data, info_off + 12 + i * 12)
        if woff == 0xFFFFFFFF or wsz == 0:
            waves.append(b"")
        else:
            waves.append(data[fbase + woff : fbase + woff + wsz])
    return waves


@dataclass(frozen=True)
class NoteRegion:
    key_lo: int
    key_hi: int
    vel_lo: int
    vel_hi: int
    wave_index: int
    orig_key: int
    volume: int
    pan: int
    pitch: float
    attack: int
    decay: int
    sustain: int
    hold: int
    release: int


def _parse_region_table(data: bytes, ref_tag: int, offset: int) -> list[tuple[int, int, int, int]]:
    """Parse CBNK Direct (0x6000), Range (0x6001), or Index (0x6002) region table.
    Returns list of (lo, hi, child_tag, child_abs_offset)."""
    if offset < 0 or offset >= len(data):
        return []
    if ref_tag == 0x6000:  # Direct: single child reference (tag, rel) at offset
        ctag, crel = struct.unpack_from("<II", data, offset)
        if ctag == 0 or crel == 0xFFFFFFFF:
            return []
        return [(0, 127, ctag, offset + crel)]
    if ref_tag == 0x6001:  # Range table: u32 count, count bytes of max values (padded to 4), count * (tag, rel)
        count = _u32(data, offset)
        keys = data[offset + 4 : offset + 4 + count]
        refs_off = offset + 4 + ((count + 3) & ~3)
        out = []
        lo = 0
        for i in range(count):
            hi = keys[i]
            ctag, crel = struct.unpack_from("<II", data, refs_off + i * 8)
            if ctag != 0 and crel != 0xFFFFFFFF:
                out.append((lo, hi, ctag, offset + crel))
            lo = hi + 1
        return out
    if ref_tag == 0x6002:  # Index table: u8 min, u8 max, u16 pad, (max-min+1) * (tag, rel)
        lo_k = data[offset]
        hi_k = data[offset + 1]
        out = []
        for idx, k in enumerate(range(lo_k, hi_k + 1)):
            ctag, crel = struct.unpack_from("<II", data, offset + 4 + idx * 8)
            if ctag != 0 and crel != 0xFFFFFFFF:
                out.append((k, k, ctag, offset + crel))
        return out
    return []


def _parse_note_info(data: bytes, offset: int) -> tuple[int, int, int, int, float, int, int, int, int, int]:
    """Parse CBNK NoteInfo (0x5902) record."""
    wave_idx = _u32(data, offset)
    attack = data[offset + 4]
    decay = data[offset + 5]
    sustain = data[offset + 6]
    hold = data[offset + 7]
    release = data[offset + 8]
    # Bytes +9..+11: interpolation / flags / padding
    orig_key = data[offset + 12]
    volume = data[offset + 13]
    pan = data[offset + 14]
    # NoteInfo pitch float is usually at +20 or +16 depending on flag bitmask in CBNK v1.0
    # In CTR CBNK 0x5902: first u32 is flag mask! Let's detect standard CTR NoteInfo flag-table layout!
    flags = _u32(data, offset)
    # Check if this is CTR flag-based NoteInfo (bits 0..10) vs flat struct:
    # Bit 0 (0x01): wave_id_index (u32), Bit 1 (0x02): attack/decay/sustain/hold/release, Bit 2 (0x04): orig_key, etc.
    if (flags & 0xFFFFF000) == 0 and (flags & 1):
        cursor = offset + 4
        wave_idx = _u32(data, cursor)
        cursor += 4
        if flags & 0x0002:  # attack/decay/sustain/hold/release (in sub-struct or inline u32)
            # Flag 0x02: ADSHR (8 bytes? Wait: CTR CBNK 0x5902 uses fixed 4-byte slots per bit!)
            pass
    return wave_idx, orig_key, volume, pan, 1.0, attack, decay, sustain, hold, release


def parse_cbnk(data: bytes) -> tuple[list[tuple[int, int]], dict[int, list[NoteRegion]]]:
    """Parse CTR CBNK wave_id list and per-program NoteRegion list."""
    if len(data) < 0x40 or data[:4] != b"CBNK":
        raise BcsarError("Invalid CBNK header")
    info_off = _u32(data, 24)
    ib = info_off + 8
    wref_off = ib + _u32(data, ib + 4)
    iref_off = ib + _u32(data, ib + 12)
    wcnt = _u32(data, wref_off)
    wave_ids = [struct.unpack_from("<II", data, wref_off + 4 + i * 8) for i in range(wcnt)]
    icnt = _u32(data, iref_off)

    programs: dict[int, list[NoteRegion]] = {}
    for prog in range(icnt):
        itag, irel = struct.unpack_from("<II", data, iref_off + 4 + prog * 8)
        if itag != 0x5900 or irel == 0xFFFFFFFF:
            continue
        inst_off = iref_off + irel
        ktag, krel = struct.unpack_from("<II", data, inst_off)
        regions: list[NoteRegion] = []
        for klo, khi, kr_tag, kr_off in _parse_region_table(data, ktag, inst_off + krel):
            if kr_tag == 0x5901:
                vtag, vrel = struct.unpack_from("<II", data, kr_off)
                vel_entries = _parse_region_table(data, vtag, kr_off + vrel)
            elif kr_tag == 0x5902:
                vel_entries = [(0, 127, kr_tag, kr_off)]
            else:
                continue
            for vlo, vhi, ntag, noff in vel_entries:
                if ntag != 0x5902:
                    continue
                wave_idx = _u32(data, noff)
                flags = _u32(data, noff + 4)
                slot = noff + 8
                orig_key = 60
                volume = 127
                pan = 64
                pitch = 1.0
                attack, decay, sustain, hold, release = 127, 127, 127, 0, 127
                # CTR CBNK NoteInfo (0x5902) bitfield table (starts at +8):
                # bit 0: origKey (u32), bit 1: volume (u32), bit 2: pan (u32), bit 3: pitch (f32),
                # bit 4: ADSHR ref (u32 tag + u32 rel), bit 5: unknown ref (8B), bit 8: keyGroup (u32), bit 9: interp (u32)
                for bit in range(16):
                    if not (flags & (1 << bit)):
                        continue
                    if slot + 4 > len(data):
                        break
                    if bit == 0:
                        orig_key = _u32(data, slot) & 0x7F
                        slot += 4
                    elif bit == 1:
                        volume = _u32(data, slot) & 0x7F
                        slot += 4
                    elif bit == 2:
                        pan = _u32(data, slot) & 0x7F
                        slot += 4
                    elif bit == 3:
                        pitch = _f32(data, slot)
                        slot += 4
                    elif bit == 4:
                        if slot + 8 <= len(data):
                            _atag, arel = struct.unpack_from("<II", data, slot)
                            if arel != 0xFFFFFFFF and noff + arel + 5 <= len(data):
                                aoff = noff + arel
                                attack, decay, sustain, hold, release = data[aoff : aoff + 5]
                        slot += 8
                    elif bit in (5, 6):
                        slot += 8
                    else:
                        slot += 4
                regions.append(
                    NoteRegion(
                        key_lo=klo,
                        key_hi=khi,
                        vel_lo=vlo,
                        vel_hi=vhi,
                        wave_index=wave_idx,
                        orig_key=orig_key,
                        volume=volume,
                        pan=pan,
                        pitch=pitch,
                        attack=attack,
                        decay=decay,
                        sustain=sustain,
                        hold=hold,
                        release=release,
                    )
                )
        if regions:
            programs[prog] = regions
    return wave_ids, programs


def _riff_chunk(tag: bytes, payload: bytes) -> bytes:
    pad = b"\x00" if (len(payload) & 1) else b""
    return tag + struct.pack("<I", len(payload)) + payload + pad


def _riff_list(list_type: bytes, children: Iterable[bytes]) -> bytes:
    body = list_type + b"".join(children)
    return _riff_chunk(b"LIST", body)


def build_sf2(
    bank_name: str,
    programs: dict[int, list[NoteRegion]],
    wave_ids: list[tuple[int, int]],
    wave_resolver,
    decoded_resolver=None,
) -> bytes:
    """Build a standard RIFF SoundFont 2 (.sf2) from parsed CBNK programs and decoded CWAV waves."""
    # Collect unique wave_index values actually referenced
    used_indices = sorted({r.wave_index for regs in programs.values() for r in regs if 0 <= r.wave_index < len(wave_ids)})
    smpl_data = bytearray()
    shdr_records: list[bytes] = []
    # Map wave_index -> list of (sf2_sample_index, channel_role: 0=mono, 1=left, 2=right, DecodedWave)
    wave_to_samples: dict[int, list[tuple[int, int, DecodedWave]]] = {}

    for widx in used_indices:
        warc_id, wid = wave_ids[widx]
        if decoded_resolver is not None:
            dw = decoded_resolver(warc_id & 0xFFFFFF, wid)
            if dw is None:
                continue
        else:
            cwav_bytes = wave_resolver(warc_id & 0xFFFFFF, wid)
            if not cwav_bytes:
                continue
            dw = decode_cwav(cwav_bytes)
        if dw.frame_count == 0:
            continue
        ch_list: list[tuple[int, int, DecodedWave]] = []
        base_sidx = len(shdr_records)
        for ch in range(dw.channels):
            start_frame = len(smpl_data) // 2
            smpl_data.extend(dw.pcm16_channels[ch])
            # SF2 spec requires 46 zero sample frames after each sample
            smpl_data.extend(b"\x00" * (46 * 2))
            end_frame = start_frame + dw.frame_count
            ls = start_frame + min(dw.loop_start, max(0, dw.frame_count - 1))
            le = start_frame + min(dw.loop_end, dw.frame_count)
            if le <= ls:
                le = min(end_frame, ls + 1)
            sname = f"w{widx:03d}_{ch}".encode("ascii")[:20].ljust(20, b"\x00")
            if dw.channels == 1:
                stype, slink = 1, 0  # monoSample
            elif ch == 0:
                stype, slink = 4, base_sidx + 1  # leftSample
            else:
                stype, slink = 2, base_sidx  # rightSample
            shdr_records.append(
                struct.pack(
                    "<20sIIIIIBbHH",
                    sname,
                    start_frame,
                    end_frame,
                    ls,
                    le,
                    dw.sample_rate,
                    60,
                    0,
                    slink,
                    stype,
                )
            )
            ch_list.append((base_sidx + ch, stype, dw))
        wave_to_samples[widx] = ch_list

    # Terminal EOS sample header
    shdr_records.append(struct.pack("<20sIIIIIBbHH", b"EOS".ljust(20, b"\x00"), 0, 0, 0, 0, 0, 0, 0, 0, 0))

    phdr_records: list[bytes] = []
    pbag_records: list[bytes] = []
    pgen_records: list[bytes] = []
    inst_records: list[bytes] = []
    ibag_records: list[bytes] = []
    igen_records: list[bytes] = []

    for prog in sorted(programs):
        regs = [r for r in programs[prog] if r.wave_index in wave_to_samples]
        if not regs:
            continue
        inst_idx = len(inst_records)
        pname = f"prog_{prog:03d}".encode("ascii")[:20].ljust(20, b"\x00")
        # Preserve the CTR CBNK program ID directly in phdr.wPreset (including IDs >= 128),
        # matching LovePlusSoundFont.py and LovePlusRandomAudioData.cs.
        # write_portable_soundfont() normalizes these into MIDI bank/program pairs for synth playback.
        bank_num = 0
        preset_num = prog
        phdr_records.append(struct.pack("<20sHHHIII", pname, preset_num, bank_num, len(pbag_records), 0, 0, 0))
        pbag_records.append(struct.pack("<HH", len(pgen_records), 0))
        pgen_records.append(struct.pack("<HH", 41, inst_idx))  # instrument generator = 41

        inst_records.append(struct.pack("<20sH", pname, len(ibag_records)))
        for reg in regs:
            for sidx, stype, dw in wave_to_samples[reg.wave_index]:
                ibag_records.append(struct.pack("<HH", len(igen_records), 0))
                # keyRange (43)
                igen_records.append(struct.pack("<HBB", 43, reg.key_lo & 0x7F, reg.key_hi & 0x7F))
                # velRange (44)
                igen_records.append(struct.pack("<HBB", 44, reg.vel_lo & 0x7F, reg.vel_hi & 0x7F))
                # pan (17)
                if stype == 4:
                    pan_val = -500
                elif stype == 2:
                    pan_val = 500
                else:
                    pan_val = int(round((reg.pan - 64) * 500 / 64))
                    pan_val = max(-500, min(500, pan_val))
                igen_records.append(struct.pack("<Hh", 17, pan_val))
                # initialAttenuation (48) in centibels
                if 0 < reg.volume < 127:
                    atten_cb = int(round(-200.0 * math.log10(reg.volume / 127.0)))
                    atten_cb = max(0, min(1440, atten_cb))
                    igen_records.append(struct.pack("<HH", 48, atten_cb))
                # sampleModes (54): 1 = continuous loop, 0 = no loop
                igen_records.append(struct.pack("<HH", 54, 1 if dw.looped else 0))
                # overridingRootKey (58)
                igen_records.append(struct.pack("<HH", 58, reg.orig_key & 0x7F))
                # sampleID (53) MUST be last generator in zone
                igen_records.append(struct.pack("<HH", 53, sidx))

    # Terminal records
    phdr_records.append(struct.pack("<20sHHHIII", b"EOP".ljust(20, b"\x00"), 0, 0, len(pbag_records), 0, 0, 0))
    pbag_records.append(struct.pack("<HH", len(pgen_records), 0))
    pgen_records.append(struct.pack("<HH", 0, 0))
    inst_records.append(struct.pack("<20sH", b"EOI".ljust(20, b"\x00"), len(ibag_records)))
    ibag_records.append(struct.pack("<HH", len(igen_records), 0))
    igen_records.append(struct.pack("<HH", 0, 0))
    pmod_bytes = struct.pack("<HHhHH", 0, 0, 0, 0, 0)
    imod_bytes = struct.pack("<HHhHH", 0, 0, 0, 0, 0)

    info_list = _riff_list(
        b"INFO",
        [
            _riff_chunk(b"ifil", struct.pack("<HH", 2, 1)),
            _riff_chunk(b"isng", b"EMU8000\x00"),
            _riff_chunk(b"INAM", bank_name.encode("ascii", "replace") + b"\x00"),
        ],
    )
    sdta_list = _riff_list(b"sdta", [_riff_chunk(b"smpl", bytes(smpl_data))])
    pdta_list = _riff_list(
        b"pdta",
        [
            _riff_chunk(b"phdr", b"".join(phdr_records)),
            _riff_chunk(b"pbag", b"".join(pbag_records)),
            _riff_chunk(b"pmod", pmod_bytes),
            _riff_chunk(b"pgen", b"".join(pgen_records)),
            _riff_chunk(b"inst", b"".join(inst_records)),
            _riff_chunk(b"ibag", b"".join(ibag_records)),
            _riff_chunk(b"imod", imod_bytes),
            _riff_chunk(b"igen", b"".join(igen_records)),
            _riff_chunk(b"shdr", b"".join(shdr_records)),
        ],
    )
    return _riff_chunk(b"RIFF", b"sfbk" + info_list + sdta_list + pdta_list)


class BcsarArchive:
    """Pure-Python reader for Nintendo 3DS BCSAR (.bcsar) sound archives."""

    def __init__(self, data: bytes, name: str = "") -> None:
        if len(data) < 64 or data[:4] != b"CSAR":
            raise BcsarError(f"Invalid BCSAR header: {name}")
        self.data = data
        self.name = name
        chunk_count = _u16(data, 16)
        strg_off = info_off = file_off = None
        for i in range(chunk_count):
            tag = _u16(data, 20 + i * 12)
            off = _u32(data, 24 + i * 12)
            if tag == 0x2000:
                strg_off = off
            elif tag == 0x2001:
                info_off = off
            elif tag == 0x2002:
                file_off = off
        if strg_off is None or info_off is None or file_off is None:
            raise BcsarError(f"BCSAR missing STRG/INFO/FILE chunks: {name}")
        self._strg_off = strg_off
        self._info_base = info_off + 8
        self._file_base = file_off + 8

        # Parse STRG string table
        str_tbl = strg_off + 8 + _u32(data, strg_off + 8 + 4)
        str_cnt = _u32(data, str_tbl)
        self.strings: list[str] = []
        for i in range(str_cnt):
            _, srel, slen = struct.unpack_from("<III", data, str_tbl + 4 + i * 12)
            self.strings.append(data[str_tbl + srel : str_tbl + srel + slen].rstrip(b"\x00").decode("utf-8", "replace"))

        # Locate sub-tables by tag in INFO header
        subtables: dict[int, int] = {}
        for i in range(8):
            tag = _u32(data, self._info_base + i * 8)
            rel = _u32(data, self._info_base + i * 8 + 4)
            if rel != 0xFFFFFFFF:
                subtables[tag] = self._info_base + rel
        self._subtables = subtables

        # Extract internal file table (tag 0x2106)
        self.files: dict[int, bytes] = {}
        ftbl = subtables[0x2106]
        fcnt = _u32(data, ftbl)
        for fid in range(fcnt):
            _, rel = struct.unpack_from("<II", data, ftbl + 4 + fid * 8)
            rec = ftbl + rel
            loc_tag, loc_rel = struct.unpack_from("<II", data, rec)
            if loc_tag == 0x220C:
                loc = rec + loc_rel
                _, foff, fsz = struct.unpack_from("<III", data, loc)
                if foff != 0xFFFFFFFF and fsz > 0:
                    self.files[fid] = data[self._file_base + foff : self._file_base + foff + fsz]

        # Parse Wave Archive table (tag 0x2103) -> warc_idx -> file_id
        self.warc_file_ids: list[int] = []
        if 0x2103 in subtables:
            wtbl = subtables[0x2103]
            wcnt = _u32(data, wtbl)
            for idx in range(wcnt):
                _, rel = struct.unpack_from("<II", data, wtbl + 4 + idx * 8)
                self.warc_file_ids.append(_u32(data, wtbl + rel))

        # Parse Bank table (tag 0x2101) -> bank_idx -> (file_id, name)
        self.banks: list[tuple[int, str]] = []
        if 0x2101 in subtables:
            btbl = subtables[0x2101]
            bcnt = _u32(data, btbl)
            for idx in range(bcnt):
                _, rel = struct.unpack_from("<II", data, btbl + 4 + idx * 8)
                rec = btbl + rel
                bfid = _u32(data, rec)
                # Bank name string index is usually at rec + 20 if flags bit 0 set
                bname = f"bank_{idx:03d}"
                flags = _u32(data, rec + 12)
                if flags & 1:
                    sidx = _u32(data, rec + 16)
                    if 0 <= sidx < len(self.strings):
                        bname = self.strings[sidx]
                self.banks.append((bfid, bname))

        # Cache unpacked CWAR wave lists and decoded CWAV waveforms across banks
        self._cwar_cache: dict[int, list[bytes]] = {}
        self._decoded_cwav_cache: dict[tuple[int, int], DecodedWave | None] = {}

    def get_cwar_waves(self, warc_index: int) -> list[bytes]:
        if warc_index not in self._cwar_cache:
            if not (0 <= warc_index < len(self.warc_file_ids)):
                return []
            fid = self.warc_file_ids[warc_index]
            raw = self.files.get(fid, b"")
            self._cwar_cache[warc_index] = unpack_cwar(raw) if raw[:4] == b"CWAR" else []
        return self._cwar_cache[warc_index]

    def get_decoded_wave(self, warc_index: int, wave_index: int) -> DecodedWave | None:
        key = (warc_index, wave_index)
        if key not in self._decoded_cwav_cache:
            waves = self.get_cwar_waves(warc_index)
            if 0 <= wave_index < len(waves) and waves[wave_index]:
                self._decoded_cwav_cache[key] = decode_cwav(waves[wave_index])
            else:
                self._decoded_cwav_cache[key] = None
        return self._decoded_cwav_cache[key]

    def build_bank_sf2(self, bank_index: int) -> bytes:
        bfid, bname = self.banks[bank_index]
        cbnk = self.files.get(bfid, b"")
        if cbnk[:4] != b"CBNK":
            raise BcsarError(f"Bank {bank_index} (file {bfid}) is not a CBNK")
        wave_ids, programs = parse_cbnk(cbnk)

        def resolve(warc_idx: int, wave_idx: int) -> bytes:
            waves = self.get_cwar_waves(warc_idx)
            return waves[wave_idx] if 0 <= wave_idx < len(waves) else b""

        return build_sf2(bname, programs, wave_ids, resolve, decoded_resolver=self.get_decoded_wave)

    def extract_wave_sounds(self) -> dict[str, DecodedWave]:
        """Decode all wave_sound (WSD / CWAV) SFX rows by sound name."""
        result: dict[str, DecodedWave] = {}
        stbl = self._subtables[0x2100]
        scnt = _u32(data := self.data, stbl)
        for idx in range(scnt):
            _, rel = struct.unpack_from("<II", data, stbl + 4 + idx * 8)
            rec = stbl + rel
            fid = _u32(data, rec)
            kind_id = _u32(data, rec + 12)
            if kind_id != 0x2202:  # wave_sound
                continue
            sidx = _u32(data, rec + 24)
            sname = self.strings[sidx] if 0 <= sidx < len(self.strings) else f"wsd_{idx:04d}"
            wsd = self.files.get(fid, b"")
            if wsd[:4] == b"CWAV":
                result[sname] = decode_cwav(wsd)
            elif wsd[:4] == b"CWSD":
                # CWSD references (warc_index, wave_index) inside its INFO wave_id table
                w_info = _u32(wsd, 24)
                w_base = w_info + 8
                wid_tbl = w_base + _u32(wsd, w_base + 4)
                if _u32(wsd, wid_tbl) > 0:
                    warc_id, wid = struct.unpack_from("<II", wsd, wid_tbl + 4)
                    waves = self.get_cwar_waves(warc_id & 0xFFFFFF)
                    if 0 <= wid < len(waves) and waves[wid][:4] == b"CWAV":
                        result[sname] = decode_cwav(waves[wid])
        return result


def decode_bcstm(data: bytes) -> DecodedWave:
    """Pure-Python Nintendo 3DS CSTM (BCSTM) decoder (PCM8 / PCM16 / DSP-ADPCM -> PCM16 DecodedWave).

    Serves as a zero-dependency cross-platform fallback when vgmstream-cli is not installed.
    """
    if len(data) < 0x80 or data[:4] != b"CSTM":
        raise BcsarError("Invalid BCSTM header")
    chunk_count = _u16(data, 16)
    info_off = data_off = None
    for i in range(chunk_count):
        tag, off, _sz = struct.unpack_from("<III", data, 20 + i * 12)
        if tag == 0x4000:
            info_off = off
        elif tag == 0x4002:
            data_off = off
    if info_off is None or data_off is None or data[info_off : info_off + 4] != b"INFO" or data[data_off : data_off + 4] != b"DATA":
        raise BcsarError("Missing INFO or DATA chunk in BCSTM")

    ib = info_off + 8
    si = ib + _u32(data, ib + 4)
    ch_tbl = ib + _u32(data, ib + 20)

    codec, loop_flag, channels, _regions = data[si : si + 4]
    (
        sample_rate,
        loop_start,
        frame_count,
        block_count,
        block_size,
        block_samples,
        last_block_size,
        last_block_samples,
        last_block_padded_size,
    ) = struct.unpack_from("<IIIIIIIII", data, si + 4)
    # Sample data reference sits at si + 48 (tag 0x1F00 + rel offset from data_off + 8)
    sample_data_rel = _u32(data, si + 52)
    pcm_base = data_off + 8 + sample_data_rel

    ch_count = _u32(data, ch_tbl)
    if ch_count != channels or channels <= 0:
        raise BcsarError(f"BCSTM channel count mismatch: header={channels}, table={ch_count}")

    # Collect per-channel DSP-ADPCM coefficients and initial history
    ch_dsp: list[tuple[tuple[int, ...], int, int]] = []
    for ch in range(channels):
        _, ch_rel = struct.unpack_from("<II", data, ch_tbl + 4 + ch * 8)
        ch_rec = ch_tbl + ch_rel
        dsp_tag, dsp_rel = struct.unpack_from("<II", data, ch_rec)
        if codec == 2:
            if dsp_tag != 0x0300:
                raise BcsarError(f"Expected DSP-ADPCM info (0x0300), got 0x{dsp_tag:x}")
            dsp_off = ch_rec + dsp_rel
            coefs = struct.unpack_from("<16h", data, dsp_off)
            h1, h2 = struct.unpack_from("<hh", data, dsp_off + 34)
            ch_dsp.append((coefs, h1, h2))
        else:
            ch_dsp.append(((), 0, 0))

    # Concatenate per-channel raw block streams, then decode once per channel (preserves continuous ADPCM state)
    ch_streams = [bytearray() for _ in range(channels)]
    cursor = pcm_base
    for blk in range(block_count):
        is_last = blk == block_count - 1
        b_size = last_block_size if is_last else block_size
        b_stride = last_block_padded_size if is_last else block_size
        for ch in range(channels):
            ch_streams[ch].extend(data[cursor : cursor + b_size])
            cursor += b_stride

    per_channel: list[bytes] = []
    for ch in range(channels):
        raw_ch = bytes(ch_streams[ch])
        if codec == 0:
            pcm = bytearray(frame_count * 2)
            for idx, b in enumerate(raw_ch[:frame_count]):
                val = ((b - 256) if b >= 128 else b) * 256
                struct.pack_into("<h", pcm, idx * 2, val)
            per_channel.append(bytes(pcm))
        elif codec == 1:
            per_channel.append(raw_ch[: frame_count * 2])
        elif codec == 2:
            coefs, h1, h2 = ch_dsp[ch]
            per_channel.append(decode_dsp_adpcm(raw_ch, frame_count, coefs, h1, h2))
        else:
            raise BcsarError(f"Unsupported BCSTM codec: {codec}")

    return DecodedWave(
        sample_rate=sample_rate,
        channels=channels,
        looped=bool(loop_flag),
        loop_start=loop_start,
        loop_end=frame_count,
        pcm16_channels=tuple(per_channel),
    )


_SF2_NUMPY_CACHE_LOCK = threading.Lock()
_SF2_NUMPY_CACHE: dict[tuple[str, int, int], tuple[Any, Any, int]] = {}


def _load_cached_sf2_pcm(sf2_path: Path) -> tuple[Any, Any, int]:
    """Thread-safe cache of parsed SoundFont + float32 PCM buffer for fast parallel MIDI rendering."""
    import numpy as np
    from tools.LovePlusSoundFont import SoundFont

    st = sf2_path.stat()
    key = (str(sf2_path.resolve()), st.st_size, st.st_mtime_ns)
    with _SF2_NUMPY_CACHE_LOCK:
        cached = _SF2_NUMPY_CACHE.get(key)
        if cached is not None:
            return cached
    sf = SoundFont(sf2_path)
    pcm_bytes = sf.data[sf.sample_data_offset : sf.sample_data_offset + sf.sample_data_length]
    pcm_arr = np.frombuffer(pcm_bytes, dtype="<i2").astype(np.float32) / 32768.0
    fallback_prog = 0
    if getattr(sf, "presets", None):
        first_p = sf.presets[0]
        fallback_prog = (first_p.bank << 7) | first_p.preset
    entry = (sf, pcm_arr, fallback_prog)
    with _SF2_NUMPY_CACHE_LOCK:
        if len(_SF2_NUMPY_CACHE) > 96:
            _SF2_NUMPY_CACHE.clear()
        _SF2_NUMPY_CACHE[key] = entry
    return entry


def render_midi_sf2_numpy(
    sf2_path: Path,
    midi_path: Path,
    wav_out: Path,
    sample_rate: int = 44100,
    *,
    initial_program: int = 0,
    initial_bank: int = 0,
    tail_seconds: float = 0.25,
) -> float:
    """Cross-platform pure-Python + NumPy SoundFont2 + SMF MIDI offline synthesizer.

    Produces identical stereo 16-bit PCM WAV output across macOS, Windows, and Linux.
    """
    import numpy as np

    raw_midi = midi_path.read_bytes()
    if len(raw_midi) < 14 or raw_midi[:4] != b"MThd":
        raise BcsarError(f"Invalid MIDI header: {midi_path}")
    _fmt, ntracks, division = struct.unpack_from(">HHH", raw_midi, 8)
    if division & 0x8000:
        raise BcsarError("SMPTE MIDI time division is not supported")

    def _read_vlq(buf: bytes, pos: int) -> tuple[int, int]:
        val = 0
        while True:
            b = buf[pos]
            pos += 1
            val = (val << 7) | (b & 0x7F)
            if not (b & 0x80):
                return val, pos

    # Parse all tracks into (tick, kind, data)
    events: list[tuple[int, str, Any]] = []
    pos = 8 + struct.unpack_from(">I", raw_midi, 4)[0]
    for _ in range(ntracks):
        if pos + 8 > len(raw_midi) or raw_midi[pos : pos + 4] != b"MTrk":
            break
        trk_len = struct.unpack_from(">I", raw_midi, pos + 4)[0]
        pos += 8
        end = min(len(raw_midi), pos + trk_len)
        tick = 0
        running = 0
        while pos < end:
            delta, pos = _read_vlq(raw_midi, pos)
            tick += delta
            if pos >= end:
                break
            status = raw_midi[pos]
            if status & 0x80:
                pos += 1
                if status < 0xF0:
                    running = status
            else:
                status = running
            if status == 0xFF:
                meta_type = raw_midi[pos]
                pos += 1
                mlen, pos = _read_vlq(raw_midi, pos)
                mdata = raw_midi[pos : pos + mlen]
                pos += mlen
                if meta_type == 0x51 and len(mdata) == 3:
                    us_per_qn = (mdata[0] << 16) | (mdata[1] << 8) | mdata[2]
                    events.append((tick, "tempo", us_per_qn))
            elif status in (0xF0, 0xF7):
                slen, pos = _read_vlq(raw_midi, pos)
                pos += slen
            else:
                cmd = status & 0xF0
                ch = status & 0x0F
                if cmd in (0xC0, 0xD0):
                    d1 = raw_midi[pos]
                    pos += 1
                    if cmd == 0xC0:
                        events.append((tick, "program", (ch, d1)))
                else:
                    d1, d2 = raw_midi[pos], raw_midi[pos + 1]
                    pos += 2
                    if cmd == 0x90 and d2 > 0:
                        events.append((tick, "note_on", (ch, d1, d2)))
                    elif cmd == 0x80 or (cmd == 0x90 and d2 == 0):
                        events.append((tick, "note_off", (ch, d1)))
                    elif cmd == 0xB0:
                        events.append((tick, "cc", (ch, d1, d2)))
        pos = end

    events.sort(key=lambda e: e[0])
    # Convert ticks to seconds using tempo map
    cur_tick = 0
    cur_sec = 0.0
    us_per_qn = 500_000.0
    timed: list[tuple[float, str, Any]] = []
    for tick, kind, payload in events:
        if tick > cur_tick:
            cur_sec += ((tick - cur_tick) / division) * (us_per_qn / 1_000_000.0)
            cur_tick = tick
        if kind == "tempo":
            us_per_qn = float(payload)
        else:
            timed.append((cur_sec, kind, payload))

    # Pair note_on / note_off into concrete notes with channel state
    ch_prog = [initial_program & 0x7F] * 16
    ch_bank = [initial_bank & 0x7F] * 16
    ch_vol = [100] * 16
    ch_expr = [127] * 16
    ch_pan = [64] * 16
    active: dict[tuple[int, int], list[tuple[float, int, int, float, float]]] = {}
    notes: list[tuple[float, float, int, int, int, float, float]] = []

    for t, kind, payload in timed:
        if kind == "program":
            ch, p = payload
            ch_prog[ch] = p
        elif kind == "cc":
            ch, cc, val = payload
            if cc == 0:
                ch_bank[ch] = val
            elif cc == 7:
                ch_vol[ch] = val
            elif cc == 11:
                ch_expr[ch] = val
            elif cc == 10:
                ch_pan[ch] = val
        elif kind == "note_on":
            ch, key, vel = payload
            enc = (ch_bank[ch] << 7) | ch_prog[ch]
            gain = (ch_vol[ch] / 127.0) * (ch_expr[ch] / 127.0) * (vel / 127.0)
            pan = (ch_pan[ch] - 64.0) / 64.0
            active.setdefault((ch, key), []).append((t, enc, vel, gain, pan))
        elif kind == "note_off":
            ch, key = payload
            stack = active.get((ch, key))
            if stack:
                t0, enc, vel, gain, pan = stack.pop(0)
                notes.append((t0, max(t, t0 + 0.01), enc, key, vel, gain, pan))

    end_time = max((t for t, _, _ in timed), default=0.0)
    for (ch, key), stack in active.items():
        for t0, enc, vel, gain, pan in stack:
            notes.append((t0, max(end_time, t0 + 0.25), enc, key, vel, gain, pan))

    sf, pcm_arr, fallback_prog = _load_cached_sf2_pcm(sf2_path)
    total_dur = max((n[1] for n in notes), default=end_time) + max(0.0, float(tail_seconds))
    total_frames = max(1, int(total_dur * sample_rate))
    mix = np.zeros((total_frames, 2), dtype=np.float32)

    for t0, t1, enc, key, vel, gain, pan in notes:
        resolved = sf.resolve(enc, key, vel) or sf.resolve(fallback_prog, key, vel)
        if not resolved:
            continue
        start_idx = int(t0 * sample_rate)
        rel_sec = 0.08
        for rs in resolved:
            s_start = rs.start_frame
            s_end = rs.end_frame
            if s_end <= s_start or s_end > len(pcm_arr):
                continue
            seg = pcm_arr[s_start:s_end]
            ratio = (rs.sample_rate / float(sample_rate)) * float(rs.playback_ratio)
            if ratio <= 0:
                continue
            note_frames = max(1, int((t1 - t0 + rel_sec) * sample_rate))
            if start_idx + note_frames > total_frames:
                note_frames = total_frames - start_idx
            if note_frames <= 0:
                continue
            positions = np.arange(note_frames, dtype=np.float64) * ratio
            if rs.loops and rs.loop_end_frame > rs.loop_start_frame:
                ls = float(rs.loop_start_frame - s_start)
                le = float(rs.loop_end_frame - s_start)
                loop_len = le - ls
                if loop_len > 1.0:
                    mask = positions >= le
                    positions[mask] = ls + np.mod(positions[mask] - ls, loop_len)
            else:
                valid = positions < (len(seg) - 1)
                note_frames = int(np.count_nonzero(valid))
                if note_frames <= 0:
                    continue
                positions = positions[:note_frames]

            idx0 = np.clip(positions.astype(np.int64), 0, len(seg) - 2)
            frac = (positions - idx0).astype(np.float32)
            rendered = seg[idx0] * (1.0 - frac) + seg[idx0 + 1] * frac

            # Apply smooth fade-out release over the tail
            hold_frames = max(0, int((t1 - t0) * sample_rate))
            if note_frames > hold_frames:
                rel_len = note_frames - hold_frames
                env = np.ones(note_frames, dtype=np.float32)
                env[hold_frames:] = np.linspace(1.0, 0.0, rel_len, dtype=np.float32)
                rendered = rendered * env

            atten = 10.0 ** (-max(0, rs.initial_attenuation_centibels) / 200.0)
            eff_gain = float(gain) * atten * 0.35
            pan_eff = max(-1.0, min(1.0, float(pan) + (rs.pan_units / 500.0)))
            l_gain = eff_gain * (0.5 * (1.0 - pan_eff)) ** 0.5
            r_gain = eff_gain * (0.5 * (1.0 + pan_eff)) ** 0.5
            mix[start_idx : start_idx + note_frames, 0] += rendered * l_gain
            mix[start_idx : start_idx + note_frames, 1] += rendered * r_gain

    peak = float(np.max(np.abs(mix)))
    if peak > 0.98:
        mix *= 0.98 / peak
    pcm16 = np.clip(mix * 32767.0, -32768.0, 32767.0).astype("<i2").tobytes()
    wav_out.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(wav_out), "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(sample_rate)
        wf.writeframes(pcm16)
    return total_frames / float(sample_rate)
