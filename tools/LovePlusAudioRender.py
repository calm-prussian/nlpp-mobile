#!/usr/bin/env python3
"""Build and render the portable LovePlus+ BCSEQ audio corpus.

The build stage binds each SDNM row to its BCSAR entry offset, executes BCSEQ
control flow, resolves duration-zero notes against SF2 sample extents, writes
corrected MIDI, and records per-layer loop boundaries. The render stage uses
AVFoundation offline synthesis and FFmpeg/Vorbis to create Unity-ready assets.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import struct
import subprocess
import tempfile
from collections import Counter, OrderedDict, defaultdict
from concurrent.futures import ThreadPoolExecutor, as_completed
from dataclasses import asdict, replace
from pathlib import Path
from typing import Optional, Sequence

try:
    from .LovePlusAudioSelectorContract import ARCHIVES, read_csid
    from .LovePlusAudioSequence import (
        BcseqFile,
        FormatError,
        NaturalNoteWaitResolution,
        SequenceEvent,
        SequenceExecution,
        SequenceTrackResult,
        execute_bcseq,
        read_bcsar_sound_bindings,
        read_bcseq,
        write_execution_midi,
    )
    from .LovePlusSoundFont import SoundFont, write_portable_soundfont
except ImportError:
    from LovePlusAudioSelectorContract import ARCHIVES, read_csid
    from LovePlusAudioSequence import (
        BcseqFile,
        FormatError,
        NaturalNoteWaitResolution,
        SequenceEvent,
        SequenceExecution,
        SequenceTrackResult,
        execute_bcseq,
        read_bcsar_sound_bindings,
        read_bcseq,
        write_execution_midi,
    )
    from LovePlusSoundFont import SoundFont, write_portable_soundfont


SCHEMA = "loveplus-portable-audio-sequences-v1"


class UnresolvedNaturalNoteWait(FormatError):
    pass


def read_bcbnk_program_slots(path: Path) -> tuple[tuple[int, int], ...]:
    """Read the CBNK instrument reference table used by BCSEQ programs."""

    data = path.read_bytes()
    if len(data) < 0x40 or data[:4] != b"CBNK" or data[0x20:0x24] != b"INFO":
        raise FormatError(f"invalid CBNK header: {path}")
    info_base = 0x28
    reference_type, table_offset = struct.unpack_from("<II", data, info_base + 8)
    if reference_type != 0x101:
        raise FormatError(f"CBNK instrument table reference differs: {path}")
    table = info_base + table_offset
    if table + 4 > len(data):
        raise FormatError(f"CBNK instrument table exceeds file: {path}")
    count = struct.unpack_from("<I", data, table)[0]
    if table + 4 + count * 8 > len(data):
        raise FormatError(f"CBNK instrument references exceed file: {path}")
    return tuple(
        struct.unpack_from("<II", data, table + 4 + index * 8)
        for index in range(count)
    )


def annotate_unrenderable_program_notes(
    notes: list[dict], slots: tuple[tuple[int, int], ...], label: str
) -> None:
    """Prove missing SF2 patches are null/out-of-range CBNK programs."""

    for note in notes:
        program = int(note["program"])
        if program < 0 or program >= len(slots):
            note["reason"] = "bcbnk_program_out_of_range"
            continue
        if slots[program] == (0x5903, 0xFFFFFFFF):
            note["reason"] = "bcbnk_null_instrument_reference"
            continue
        raise FormatError(
            f"{label}: program {program} has an available CBNK instrument "
            "but no portable SoundFont patch"
        )


def soundfont_natural_note_wait(font: SoundFont):
    """Resolve C7 duration-zero waits from the exact SF2 note zones."""

    def resolve(
        track: int,
        encoded_program: int,
        key: int,
        velocity: int,
        source_offset: int,
    ) -> NaturalNoteWaitResolution:
        samples = font.resolve(encoded_program, key, velocity)
        if not samples:
            raise UnresolvedNaturalNoteWait(
                f"duration-zero note at track {track}, BCSEQ 0x{source_offset:x} "
                f"has no SF2 zone for program/key/velocity "
                f"{encoded_program}/{key}/{velocity}"
            )
        return NaturalNoteWaitResolution(
            duration_seconds=max(sample.duration_seconds for sample in samples),
            # NoteFinishWait observes the complete channel list. One looping
            # zone is enough to keep that list non-empty indefinitely.
            loops=any(sample.loops for sample in samples),
        )

    return resolve


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def safe_name(value: str) -> str:
    return "".join(character if character.isalnum() or character in "._-" else "_" for character in value)


def relative(path: Path, project: Path) -> str:
    try:
        return path.resolve().relative_to(project.resolve()).as_posix()
    except ValueError:
        return str(path.resolve())


def tempo_events(execution: SequenceExecution) -> list[tuple[int, int]]:
    by_tick: dict[int, int] = {0: 120}
    # Track zero owns global SMF tempo. If it has none, accept identical tempo
    # events from the first available track.
    preferred = [row for row in execution.events if row.track == 0 and row.kind == "tempo_bpm"]
    values = preferred or [row for row in execution.events if row.kind == "tempo_bpm"]
    for event in values:
        by_tick[event.tick] = event.values[0]
    return sorted(by_tick.items())


def seconds_at_tick(execution: SequenceExecution, target: int) -> float:
    elapsed = 0.0
    previous = 0
    bpm = 120
    for tick, new_bpm in tempo_events(execution):
        if tick > target:
            break
        elapsed += (tick - previous) * 60.0 / bpm / execution.ticks_per_quarter_note
        previous = tick
        bpm = new_bpm
    elapsed += (target - previous) * 60.0 / bpm / execution.ticks_per_quarter_note
    return elapsed


def tick_after_seconds(execution: SequenceExecution, start_tick: int, seconds: float) -> int:
    if seconds <= 0:
        return start_tick
    tempos = tempo_events(execution)
    bpm = 120
    for tick, value in tempos:
        if tick <= start_tick:
            bpm = value
        else:
            break
    tick = start_tick
    remaining = seconds
    for change_tick, new_bpm in tempos:
        if change_tick <= start_tick:
            continue
        span_seconds = (change_tick - tick) * 60.0 / bpm / execution.ticks_per_quarter_note
        if remaining <= span_seconds:
            return tick + max(1, round(remaining * bpm * execution.ticks_per_quarter_note / 60.0))
        remaining -= span_seconds
        tick = change_tick
        bpm = new_bpm
    return tick + max(1, round(remaining * bpm * execution.ticks_per_quarter_note / 60.0))


def subset_execution(execution: SequenceExecution, tracks: tuple[int, ...]) -> SequenceExecution:
    track_set = set(tracks)
    events = [row for row in execution.events if row.track in track_set]
    target_track = min(tracks)
    if not any(row.kind == "tempo_bpm" for row in events):
        for tick, bpm in tempo_events(execution):
            events.insert(0, SequenceEvent(tick, target_track, "tempo_bpm", (bpm,), -1 - tick))
    results = tuple(row for row in execution.tracks if row.track in track_set)
    return SequenceExecution(
        entry_offset=execution.entry_offset,
        ticks_per_quarter_note=execution.ticks_per_quarter_note,
        events=tuple(events),
        tracks=results,
        unsupported_opcode_counts=execution.unsupported_opcode_counts,
        random_value_count=execution.random_value_count,
    )


def resolve_zero_notes(
    execution: SequenceExecution, font: SoundFont
) -> tuple[dict[object, int], dict[SequenceEvent, list[dict]], list[dict]]:
    programs = defaultdict(int)
    durations: dict[object, int] = {}
    resolved_by_event: dict[SequenceEvent, list[dict]] = {}
    unresolved = []
    for event in execution.events:
        if event.kind == "program":
            programs[event.track] = event.values[0]
            continue
        if event.kind != "note" or event.values[2] != 0:
            continue
        program = programs[event.track]
        values = font.resolve(program, event.values[0], event.values[1])
        if not values:
            unresolved.append({
                "track": event.track,
                "source_offset": event.source_offset,
                "program": program,
                "key": event.values[0],
                "velocity": event.values[1],
            })
            continue
        seconds = max(row.duration_seconds for row in values)
        end_tick = tick_after_seconds(execution, event.tick, seconds)
        durations[event] = end_tick - event.tick
        resolved_by_event[event] = [asdict(row) for row in values]
    return durations, resolved_by_event, unresolved


def track_loop_signature(
    execution: SequenceExecution,
    track: SequenceTrackResult,
    resolved: dict[SequenceEvent, list[dict]],
) -> Optional[tuple[float, float, str]]:
    if (
        track.loop_start_tick is not None
        and track.loop_end_tick is not None
        and track.loop_end_tick > track.loop_start_tick
    ):
        return (
            seconds_at_tick(execution, track.loop_start_tick),
            seconds_at_tick(execution, track.loop_end_tick),
            "bcseq_control_flow",
        )
    sample_loops = []
    for event, samples in resolved.items():
        if event.track != track.track:
            continue
        for sample in samples:
            if sample["loops"]:
                base = seconds_at_tick(execution, event.tick)
                sample_loops.append((
                    base + float(sample["loop_start_seconds"]),
                    base + float(sample["loop_end_seconds"]),
                    "sf2_sample",
                ))
    if not sample_loops:
        return None
    first = sample_loops[0]
    if any(abs(row[0] - first[0]) > 0.001 or abs(row[1] - first[1]) > 0.001 for row in sample_loops[1:]):
        raise FormatError(f"track {track.track} contains incompatible SF2 sample loops")
    return first


def initial_soundfont_patch(font: SoundFont, execution: SequenceExecution) -> tuple[int, int]:
    candidates = []
    for event in execution.events:
        if event.kind == "program" and event.values[0] not in candidates:
            candidates.append(event.values[0])
    for encoded in candidates:
        patch = font.portable_patch(encoded)
        if patch is not None and patch[1] < 128:
            return patch
    # A percussion-only bank (SF2 bank 128) may have no corresponding melodic
    # Program event. AVAudioUnitSampler still needs one valid patch to load the
    # complete bank before the sequencer starts.
    presets = font.presets[:-1]
    if presets:
        row = next((value for value in presets if value.bank < 128), presets[0])
        encoded = row.bank * 128 + row.preset
        return encoded & 0x7F, encoded >> 7
    raise FormatError(f"SoundFont contains no presets: {font.path}")


def build_contract(
    project: Path,
    sound_root: Path,
    audio_root: Path,
    output_root: Path,
) -> dict:
    # Keeping all 644 SF2 sample payloads and every large BCSEQ object resident
    # can exceed the memory budget. A small LRU still captures the archive's
    # strong locality while the sets retain exact uniqueness statistics.
    parsed_cache: OrderedDict[str, BcseqFile] = OrderedDict()
    font_cache: OrderedDict[str, SoundFont] = OrderedDict()
    parsed_hashes = set()
    font_hashes = set()
    rows = []
    counts = Counter()
    processed_sequences = 0
    for archive, archive_info in ARCHIVES.items():
        names = read_csid(
            sound_root / f"{archive}.csidbin",
            archive_info["entry_count"],
            archive_info["csid_sha256"],
        )
        bindings = read_bcsar_sound_bindings(sound_root / f"{archive}.bcsar")
        for index, (name, binding) in enumerate(zip(names, bindings)):
            if binding.sound_kind != "sequence":
                continue
            matches = list((audio_root / "sequences" / archive).rglob(f"{name}.bcseq"))
            if len(matches) != 1:
                raise FormatError(f"{archive}/{name}: extracted BCSEQ count is {len(matches)}")
            bcseq = matches[0]
            bcseq_hash = sha256(bcseq)
            parsed = parsed_cache.get(bcseq_hash)
            if parsed is None:
                parsed = read_bcseq(bcseq)
                parsed_cache[bcseq_hash] = parsed
                if len(parsed_cache) > 16:
                    parsed_cache.popitem(last=False)
            else:
                parsed_cache.move_to_end(bcseq_hash)
            parsed_hashes.add(bcseq_hash)
            sf2_values = list(bcseq.parent.glob("*.sf2"))
            if len(sf2_values) != 1:
                raise FormatError(f"{archive}/{name}: expected one SF2")
            sf2 = sf2_values[0]
            bcbnk = sf2.with_suffix(".bcbnk")
            if not bcbnk.is_file():
                raise FormatError(f"{archive}/{name}: BCBNK is missing")
            bcbnk_slots = read_bcbnk_program_slots(bcbnk)
            sf2_hash = sha256(sf2)
            font = font_cache.get(sf2_hash)
            if font is None:
                font = SoundFont(sf2)
                font_cache[sf2_hash] = font
                if len(font_cache) > 8:
                    font_cache.popitem(last=False)
            else:
                font_cache.move_to_end(sf2_hash)
            font_hashes.add(sf2_hash)
            global_variables = [-1] * 16
            try:
                execution = execute_bcseq(
                    parsed,
                    binding.sequence_entry_offset,
                    deterministic_seed=(index | (len(archive) << 24)),
                    global_variables=global_variables,
                    natural_note_wait=soundfont_natural_note_wait(font),
                )
            except UnresolvedNaturalNoteWait:
                # Preserve the existing explicit missing-preset row instead
                # of inventing a channel lifetime for an unresolved zone.
                global_variables = [-1] * 16
                execution = execute_bcseq(
                    parsed,
                    binding.sequence_entry_offset,
                    deterministic_seed=(index | (len(archive) << 24)),
                    global_variables=global_variables,
                )
            zero_durations, resolved, unresolved = resolve_zero_notes(execution, font)
            note_count = sum(row.kind == "note" for row in execution.events)
            audible_note_count = sum(
                row.kind == "note" and row.values[1] > 0
                for row in execution.events
            )
            zero_count = sum(row.kind == "note" and row.values[2] == 0 for row in execution.events)
            row = {
                "archive": archive,
                "sound_index_zero_based": index,
                "name": name,
                "bcsar_file_id": binding.file_id,
                "bcsar_bank_index": binding.bank_index,
                "bcsar_volume": binding.volume,
                "bcseq_entry_offset": binding.sequence_entry_offset,
                "bcseq": relative(bcseq, project),
                "bcseq_sha256": bcseq_hash,
                "soundfont": relative(sf2, project),
                "soundfont_sha256": sf2_hash,
                "bcbnk": relative(bcbnk, project),
                "bcbnk_sha256": sha256(bcbnk),
                "bcbnk_program_slot_count": len(bcbnk_slots),
                "event_count": len(execution.events),
                "note_count": note_count,
                "audible_note_count": audible_note_count,
                "duration_zero_note_count": zero_count,
                "track_count": len(execution.tracks),
                "ticks_per_quarter_note": execution.ticks_per_quarter_note,
                "execution_duration_ticks": execution.duration_ticks,
                "unsupported_synthesis_opcode_counts": execution.unsupported_opcode_counts,
                "random_value_count": execution.random_value_count,
                "global_variable_writes": [
                    {"variable": variable + 16, "value": value}
                    for variable, value in enumerate(global_variables)
                    if value != -1
                ],
                "unresolved_zero_notes": unresolved,
                "layers": [],
            }
            if audible_note_count == 0:
                row["portable_status"] = "intentional_silence"
                counts["intentional_silence"] += 1
                rows.append(row)
                processed_sequences += 1
                continue
            if execution.random_value_count:
                # A fixed offline render would silently erase footstep/sample,
                # timing, pitch and ambience randomization. Keep these rows as
                # explicit BCSEQ-runtime inputs; the mobile scheduler consumes
                # the original commands and normalized SF2 sample recipes.
                row["portable_status"] = "runtime_random_bcseq"
                counts["runtime_random_bcseq"] += 1
                rows.append(row)
                processed_sequences += 1
                continue
            if unresolved:
                row["portable_status"] = "missing_soundfont_preset"
                counts["missing_soundfont_preset"] += 1
                rows.append(row)
                processed_sequences += 1
                continue

            groups: dict[Optional[tuple[int, int, str]], list[int]] = defaultdict(list)
            signatures: dict[int, Optional[tuple[float, float, str]]] = {}
            active_tracks = {
                event.track for event in execution.events
                if event.kind == "note" and event.values[1] > 0
            }
            for track in execution.tracks:
                if track.track not in active_tracks:
                    continue
                signature = track_loop_signature(execution, track, resolved)
                signatures[track.track] = signature
                key = None if signature is None else (
                    round(signature[0] * 1000), round(signature[1] * 1000), signature[2]
                )
                groups[key].append(track.track)

            layer_index = 0
            for group_key, tracks_list in sorted(
                groups.items(), key=lambda item: (item[0] is None, item[0] or (0, 0, ""))
            ):
                tracks = tuple(sorted(tracks_list))
                layer_execution = subset_execution(execution, tracks)
                sequence_dir = output_root / "midi" / archive
                suffix = "" if len(groups) == 1 else f"_layer{layer_index:02d}"
                midi = sequence_dir / f"{index:04d}_{safe_name(name)}{suffix}.mid"
                initial_program, initial_bank = initial_soundfont_patch(
                    font, layer_execution
                )
                midi_result = write_execution_midi(
                    layer_execution,
                    midi,
                    zero_note_duration_ticks={
                        event: duration for event, duration in zero_durations.items()
                        if event.track in tracks
                    },
                    program_patches={
                        event.values[0]: font.portable_patch(event.values[0])
                        for event in layer_execution.events if event.kind == "program"
                        and font.portable_patch(event.values[0]) is not None
                    },
                    initial_program_patch=(initial_program, initial_bank),
                )
                annotate_unrenderable_program_notes(
                    midi_result["unrenderable_program_notes"], bcbnk_slots,
                    f"{archive}/{name}/layer{layer_index}",
                )
                signature = signatures[tracks[0]]
                layer = {
                    "layer_index": layer_index,
                    "tracks": list(tracks),
                    "midi": relative(midi, project),
                    "midi_bytes": midi.stat().st_size,
                    "midi_sha256": sha256(midi),
                    "source_midi_track_count": midi_result["source_track_count"],
                    "rendered_source_midi_track_count": midi_result[
                        "rendered_source_track_count"
                    ],
                    "omitted_source_midi_track_count": midi_result[
                        "omitted_source_track_count"
                    ],
                    "midi_track_count": midi_result["track_count"],
                    "midi_file_track_count": midi_result["file_track_count"],
                    "program_split_track_count": midi_result["program_split_track_count"],
                    "unrenderable_program_notes": midi_result[
                        "unrenderable_program_notes"
                    ],
                    "initial_soundfont_program": initial_program,
                    "initial_soundfont_bank": initial_bank,
                    "loop": None,
                    "resolved_zero_notes": [
                        {
                            "track": event.track,
                            "source_offset": event.source_offset,
                            "key": event.values[0],
                            "velocity": event.values[1],
                            "samples": samples,
                        }
                        for event, samples in resolved.items() if event.track in tracks
                    ],
                }
                if signature is not None:
                    layer["loop"] = {
                        "start_seconds": signature[0],
                        "end_seconds": signature[1],
                        "source": signature[2],
                    }
                    counts["looping_layers"] += 1
                else:
                    counts["one_shot_layers"] += 1
                row["layers"].append(layer)
                layer_index += 1
            row["portable_status"] = "midi_ready"
            counts["midi_ready"] += 1
            counts["layers"] += len(row["layers"])
            rows.append(row)
            processed_sequences += 1
            if processed_sequences % 100 == 0:
                print(f"built {processed_sequences}/1375 sequence plans", flush=True)

    if (
        len(rows) != 1375
        or counts["intentional_silence"] != 34
        or counts["runtime_random_bcseq"] != 166
        or counts["missing_soundfont_preset"] != 2
    ):
        raise FormatError(f"portable sequence corpus invariants differ: rows={len(rows)}, {counts}")
    referenced_midi = {
        (project / layer["midi"]).resolve()
        for row in rows for layer in row["layers"]
    }
    midi_root = output_root / "midi"
    if midi_root.is_dir():
        for path in midi_root.rglob("*.mid"):
            if path.resolve() not in referenced_midi:
                path.unlink()
    return {
        "schema": SCHEMA,
        "source_archives": list(ARCHIVES),
        "sequence_count": len(rows),
        "unique_bcseq_count": len(parsed_hashes),
        "unique_soundfont_count": len(font_hashes),
        "summary": dict(sorted(counts.items())),
        "rows": rows,
        "runtime_contract": {
            "looping_layer": "play intro once, then repeat the separately rendered loop segment gaplessly",
            "one_shot_layer": "play the rendered full asset once",
            "multi_layer_sound": "start every layer on the same DSP clock; each layer owns its loop period",
            "intentional_silence": "valid original DUMMY/initialization sequence; apply any recovered global-variable writes, then complete without PCM",
            "runtime_random_bcseq": "execute original BCSEQ random/variable control flow in the mobile sample scheduler",
            "missing_soundfont_preset": "original SF2 has no referenced preset; both affected DLC rows are unused by SBN2",
        },
    }


def write_json(path: Path, value: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8") as handle:
        json.dump(value, handle, ensure_ascii=False, indent=2)
        handle.write("\n")


def compile_renderer(project: Path, cache_root: Path) -> Path:
    source = project / "tools/LovePlusMidiRenderer.swift"
    executable = cache_root / "LovePlusMidiRenderer"
    cache_root.mkdir(parents=True, exist_ok=True)
    if not executable.is_file() or executable.stat().st_mtime < source.stat().st_mtime:
        subprocess.run(["swiftc", str(source), "-o", str(executable)], check=True)
    return executable


def ffprobe_duration(path: Path) -> float:
    result = subprocess.run(
        ["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", str(path)],
        check=True,
        capture_output=True,
        text=True,
    )
    return float(result.stdout.strip())


def render_layer(
    project: Path,
    renderer: Path,
    sf2_cache: Path,
    output_root: Path,
    row: dict,
    layer: dict,
    force: bool = False,
) -> dict:
    portable_sf2 = sf2_cache / f"{row['soundfont_sha256']}.sf2"
    if not portable_sf2.is_file():
        raise FormatError(f"portable SoundFont cache is missing: {portable_sf2}")
    midi = project / layer["midi"]
    base = output_root / "sequences" / row["archive"] / (
        f"{row['sound_index_zero_based']:04d}_{safe_name(row['name'])}_layer{layer['layer_index']:02d}"
    )
    base.parent.mkdir(parents=True, exist_ok=True)
    expected_assets = []
    if layer["loop"]:
        if float(layer["loop"]["start_seconds"]) > 0.0005:
            expected_assets.append(("intro", base.with_suffix(".intro.ogg")))
        expected_assets.append(("loop", base.with_suffix(".loop.ogg")))
    else:
        expected_assets.append(("one_shot", base.with_suffix(".ogg")))
    if not force and all(
        path.is_file() and path.stat().st_size > 0 for _, path in expected_assets
    ):
        assets = []
        for role, path in expected_assets:
            assets.append({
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
            "layer_index": layer["layer_index"],
            "renderer_output": "reused validated existing assets",
            "assets": assets,
        }
    with tempfile.TemporaryDirectory(prefix="loveplus-audio-") as temporary_dir:
        wav = Path(temporary_dir) / "render.wav"
        tail = "0" if layer["loop"] else "0.25"
        result = subprocess.run(
            [
                str(renderer), str(midi), str(portable_sf2), str(wav), tail,
                str(layer["initial_soundfont_program"]),
                str(layer["initial_soundfont_bank"]),
            ],
            check=True,
            capture_output=True,
            text=True,
        )
        assets = []
        if layer["loop"]:
            start = float(layer["loop"]["start_seconds"])
            end = float(layer["loop"]["end_seconds"])
            if end <= start:
                raise FormatError(f"invalid loop extent for {row['name']}")
            if start > 0.0005:
                intro = base.with_suffix(".intro.ogg")
                subprocess.run([
                    "ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", str(wav),
                    "-af", f"atrim=start=0:end={start:.9f},asetpts=PTS-STARTPTS",
                    "-c:a", "vorbis", "-strict", "experimental", "-q:a", "5", str(intro),
                ], check=True)
                assets.append({"role": "intro", "path": relative(intro, project)})
            loop = base.with_suffix(".loop.ogg")
            subprocess.run([
                "ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", str(wav),
                "-af", f"atrim=start={start:.9f}:end={end:.9f},asetpts=PTS-STARTPTS",
                "-c:a", "vorbis", "-strict", "experimental", "-q:a", "5", str(loop),
            ], check=True)
            assets.append({"role": "loop", "path": relative(loop, project)})
        else:
            one_shot = base.with_suffix(".ogg")
            subprocess.run([
                "ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-i", str(wav),
                "-c:a", "vorbis", "-strict", "experimental", "-q:a", "5", str(one_shot),
            ], check=True)
            assets.append({"role": "one_shot", "path": relative(one_shot, project)})
    for asset in assets:
        path = project / asset["path"]
        asset.update({
            "bytes": path.stat().st_size,
            "sha256": sha256(path),
            "duration_seconds": ffprobe_duration(path),
        })
    return {
        "archive": row["archive"],
        "sound_index_zero_based": row["sound_index_zero_based"],
        "name": row["name"],
        "layer_index": layer["layer_index"],
        "renderer_output": result.stdout.strip(),
        "assets": assets,
    }


def render_contract(
    project: Path,
    contract: dict,
    output_root: Path,
    workers: int,
    force: bool = False,
) -> dict:
    cache_root = Path(tempfile.gettempdir()) / "loveplus-audio-render-v1"
    renderer = compile_renderer(project, cache_root)
    sf2_cache = cache_root / "soundfonts"
    sf2_cache.mkdir(parents=True, exist_ok=True)
    # Normalize once, serially, before worker threads. Several sounds share a
    # bank and must never race while creating the same cache file.
    unique_fonts = {}
    for row in contract["rows"]:
        if row["portable_status"] == "midi_ready":
            unique_fonts[row["soundfont_sha256"]] = project / row["soundfont"]
    for digest, source in unique_fonts.items():
        target = sf2_cache / f"{digest}.sf2"
        if not target.is_file():
            temporary = sf2_cache / f"{digest}.{source.stat().st_size}.tmp.sf2"
            write_portable_soundfont(source, temporary)
            temporary.replace(target)
    jobs = [
        (row, layer)
        for row in contract["rows"] if row["portable_status"] == "midi_ready"
        for layer in row["layers"]
    ]
    results = []
    with ThreadPoolExecutor(max_workers=max(1, workers)) as executor:
        futures = {
            executor.submit(
                render_layer,
                project,
                renderer,
                sf2_cache,
                output_root,
                row,
                layer,
                force,
            ):
            (row["archive"], row["sound_index_zero_based"], layer["layer_index"])
            for row, layer in jobs
        }
        completed = 0
        for future in as_completed(futures):
            results.append(future.result())
            completed += 1
            if completed % 100 == 0 or completed == len(jobs):
                print(f"rendered {completed}/{len(jobs)} layers", flush=True)
    results.sort(key=lambda row: (row["archive"], row["sound_index_zero_based"], row["layer_index"]))
    assets = [asset for row in results for asset in row["assets"]]
    return {
        "schema": "loveplus-portable-audio-render-v1",
        "source_contract_schema": contract["schema"],
        "rendered_layer_count": len(results),
        "asset_count": len(assets),
        "total_bytes": sum(row["bytes"] for row in assets),
        "layers": results,
    }


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "validate", "render"))
    parser.add_argument("--project", type=Path, default=Path.cwd())
    parser.add_argument("--sound-root", type=Path, default=Path("extracted/partition0/romfs/Plus/Sound"))
    parser.add_argument("--audio-root", type=Path, default=Path("resource/audio"))
    parser.add_argument("--output-root", type=Path, default=Path("resource/audio/portable"))
    parser.add_argument("--contract", type=Path, default=Path("resource/audio/audio_sequence_contract_v1.json"))
    parser.add_argument("--render-manifest", type=Path, default=Path("resource/audio/audio_render_manifest_v1.json"))
    parser.add_argument("--workers", type=int, default=4)
    parser.add_argument("--force", action="store_true")
    args = parser.parse_args(argv)
    project = args.project.resolve()
    if args.command in ("build", "validate"):
        document = build_contract(project, args.sound_root, args.audio_root, args.output_root)
        if args.command == "build":
            write_json(args.contract, document)
            print(f"wrote {args.contract}: {document['summary']}")
            return 0
        current = json.loads(args.contract.read_text(encoding="utf-8"))
        if current != document:
            raise FormatError(f"{args.contract} is stale")
        print(f"validated {args.contract}")
        return 0
    contract = json.loads(args.contract.read_text(encoding="utf-8"))
    if contract.get("schema") != SCHEMA:
        raise FormatError("audio sequence contract schema differs")
    manifest = render_contract(
        project, contract, args.output_root, args.workers, args.force
    )
    write_json(args.render_manifest, manifest)
    print(
        f"wrote {args.render_manifest}: layers={manifest['rendered_layer_count']}, "
        f"assets={manifest['asset_count']}, bytes={manifest['total_bytes']}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
