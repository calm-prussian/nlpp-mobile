#!/usr/bin/env python3
"""Build runtime random-audio contracts and deterministic random SFX variant recipes.

Implements the schema consumed by `LovePlusRandomAudioRuntimeDocument` in C#
(`Assets/LovePlusRuntime/Runtime/LovePlusRandomAudioData.cs`) and the 4-variant
deterministic fallback seeds (`__random_variant_00..03`) for random BCSEQ sound
effects, directly from the user's 3DS ROM BCSAR data.
"""
from __future__ import annotations

import hashlib
from dataclasses import asdict
from pathlib import Path
from typing import Any

from tools.LovePlusAudioRender import soundfont_natural_note_wait
from tools.LovePlusAudioSequence import execute_bcseq
from tools.LovePlusSoundFont import SoundFont

RUNTIME_CONTRACT_SCHEMA = "loveplus-random-audio-runtime-contract-v1"
DEFAULT_RANDOM_VARIANT_COUNT = 4


class PortablePcg32:
    """Cross-language deterministic PCG32 RNG matching LovePlusBcseqInterpreter.cs."""

    def __init__(self, seed: int):
        self.state = (seed + 0x853C49E6748FEA9B) & 0xFFFFFFFFFFFFFFFF
        self._next_u32()

    def _next_u32(self) -> int:
        old = self.state
        self.state = (
            old * 6364136223846793005 + 1442695040888963407
        ) & 0xFFFFFFFFFFFFFFFF
        xor_shifted = (((old >> 18) ^ old) >> 27) & 0xFFFFFFFF
        rotation = old >> 59
        return (
            (xor_shifted >> rotation)
            | (xor_shifted << ((-rotation) & 31))
        ) & 0xFFFFFFFF

    def next_inclusive(self, first: int, second: int) -> int:
        low, high = sorted((first, second))
        span = high - low + 1
        if not 0 < span <= 0xFFFFFFFF:
            raise ValueError("BCSEQ random range is outside portable RNG bounds")
        threshold = ((-span) & 0xFFFFFFFF) % span
        while True:
            value = self._next_u32()
            if value >= threshold:
                return low + value % span


def stable_random_variant_seed(archive: str, sound_index: int, variant_index: int) -> int:
    """Deterministic 64-bit seed per (archive, sound_index, variant_index)."""
    payload = f"{archive}:{sound_index}:{variant_index}".encode("ascii")
    return int.from_bytes(hashlib.sha256(payload).digest()[:8], "little")


def _command_row(command: Any) -> dict[str, Any]:
    return {
        "offset": command.offset,
        "size": command.size,
        "opcode": command.opcode,
        "extended": command.extended,
        "conditional": command.conditional,
        "argument_mode": command.argument_mode,
        "arguments": list(command.arguments),
        "time_mode": command.time_mode,
        "time_arguments": list(command.time_arguments),
        "raw_hex": command.raw_hex,
    }


def _execution_trace_hash(execution: Any, kind: str) -> str:
    digest = hashlib.sha256()
    if kind == "events":
        rows = (
            f"E|{event.tick}|{event.track}|{event.kind}|"
            f"{','.join(str(value) for value in event.values)}|"
            f"{event.source_offset}\n"
            for event in execution.events
        )
    elif kind == "tracks":
        rows = (
            f"T|{track.track}|{track.entry_offset}|{track.end_tick}|"
            f"{'-' if track.loop_start_tick is None else track.loop_start_tick}|"
            f"{'-' if track.loop_end_tick is None else track.loop_end_tick}|"
            f"{track.terminated_by}|{track.executed_command_count}\n"
            for track in execution.tracks
        )
    else:
        raise AssertionError(kind)
    for row in rows:
        digest.update(row.encode("utf-8"))
    return digest.hexdigest()


def _portable_trace(execution: Any, control_loop_iterations: int) -> dict[str, Any]:
    return {
        "control_loop_iterations": control_loop_iterations,
        "event_count": len(execution.events),
        "note_count": sum(event.kind == "note" for event in execution.events),
        "random_value_count": execution.random_value_count,
        "track_count": len(execution.tracks),
        "loop_track_count": sum(
            track.loop_start_tick is not None and track.loop_end_tick is not None
            for track in execution.tracks
        ),
        "looping_note_finish_wait_track_count": sum(
            track.terminated_by == "looping_note_finish_wait"
            for track in execution.tracks
        ),
        "duration_ticks": execution.duration_ticks,
        "track_end_tick_sum": sum(track.end_tick for track in execution.tracks),
        "event_trace_sha256": _execution_trace_hash(execution, "events"),
        "track_trace_sha256": _execution_trace_hash(execution, "tracks"),
    }


def may_have_control_flow_loop(parsed: Any, entry_offset: int) -> bool:
    """Conservative entry graph test independent of sampled random outcomes."""
    commands = parsed.commands_by_offset()
    pending = [entry_offset]
    seen: set[int] = set()
    while pending:
        pc = pending.pop()
        if pc in seen or pc not in commands:
            continue
        seen.add(pc)
        command = commands[pc]
        next_pc = pc + command.size
        if command.extended:
            pending.append(next_pc)
        elif command.opcode == 0x88:
            pending.extend((next_pc, command.arguments[1]))
        elif command.opcode == 0x89:
            if command.arguments[0] <= pc:
                return True
            pending.append(command.arguments[0])
            if command.conditional:
                pending.append(next_pc)
        elif command.opcode == 0x8A:
            pending.extend((next_pc, command.arguments[0]))
        elif command.opcode == 0xD4:
            if command.argument_mode != "literal" or command.arguments[0] == 0:
                return True
            pending.append(next_pc)
        elif command.opcode not in (0xFD, 0xFF):
            pending.append(next_pc)
        if command.conditional:
            pending.append(next_pc)
    return False


def build_random_audio_runtime_contract(
    random_rows: list[dict[str, Any]],
    *,
    cseq_by_hash: dict[str, tuple[Any, int, list[str]]],
    sf_by_hash: dict[str, tuple[SoundFont, int, str]],
    strict_corpus_totals: bool = True,
) -> dict[str, Any]:
    """Assemble `random_audio_runtime_contract_v1.json` matching Unity C# validation.

    Parameters
    ----------
    random_rows:
        Each dict must contain:
        `archive`, `sound_index_zero_based`, `name`, `bcseq_sha256`,
        `bcseq_entry_offset`, `soundfont_sha256`, `seed_zero_random_value_count`.
    cseq_by_hash:
        Mapping `bcseq_sha256 -> (parsed_bcseq, raw_byte_size, sorted_source_aliases)`.
    sf_by_hash:
        Mapping `soundfont_sha256 -> (SoundFont_obj, raw_byte_size, logical_source_label)`.
    strict_corpus_totals:
        When True (full ROM build), asserts the verified retail corpus totals
        (`166` rows, `9` BCSEQ files, `43` SoundFonts, `5059` commands, `9254` bindings).
    """
    soundfont_sequences: dict[str, set[str]] = {}
    used_cseq_hashes: set[str] = set()
    used_sf_hashes: set[str] = set()
    for row in random_rows:
        csha = str(row["bcseq_sha256"])
        ssha = str(row["soundfont_sha256"])
        used_cseq_hashes.add(csha)
        used_sf_hashes.add(ssha)
        soundfont_sequences.setdefault(ssha, set()).add(csha)

    sequences: list[dict[str, Any]] = []
    parsed_by_hash: dict[str, Any] = {}
    for digest in sorted(used_cseq_hashes):
        parsed, raw_size, aliases = cseq_by_hash[digest]
        parsed_by_hash[digest] = parsed
        sorted_aliases = sorted(set(aliases)) if aliases else [f"bcsar/{digest}.bcseq"]
        sequences.append({
            "sha256": digest,
            "representative_source": sorted_aliases[0],
            "source_aliases": sorted_aliases,
            "bytes": int(raw_size),
            "version": int(parsed.version),
            "payload_bytes": int(parsed.payload_length),
            "labels": [asdict(label) for label in parsed.labels],
            "commands": [_command_row(command) for command in parsed.commands],
        })

    soundfonts: list[dict[str, Any]] = []
    fonts_by_hash: dict[str, SoundFont] = {}
    for digest in sorted(used_sf_hashes):
        font, raw_size, source_label = sf_by_hash[digest]
        fonts_by_hash[digest] = font
        note_inputs = sorted({
            (command.opcode, command.arguments[0])
            for sequence_hash in soundfont_sequences[digest]
            for command in parsed_by_hash[sequence_hash].commands
            if not command.extended and command.opcode < 0x80
        })
        encoded_programs = {0}
        for preset in font.presets[:-1]:
            encoded_programs.add(preset.preset)
            encoded_programs.add(preset.bank * 128 + preset.preset)
        bindings: list[dict[str, Any]] = []
        for encoded_program in sorted(encoded_programs):
            for key, velocity in note_inputs:
                samples = font.resolve(encoded_program, key, velocity)
                if samples:
                    bindings.append({
                        "encoded_program": encoded_program,
                        "key": key,
                        "velocity": velocity,
                        "samples": [asdict(sample) for sample in samples],
                    })
        if not bindings:
            raise ValueError(f"Random SoundFont has no resolved note bindings: {source_label}")
        soundfonts.append({
            "sha256": digest,
            "source": source_label,
            "bytes": int(raw_size),
            "runtime_path": f"random_source/soundfonts/{digest}.sf2",
            "sample_data_offset": int(font.sample_data_offset),
            "sample_data_bytes": int(font.sample_data_length),
            "sample_frame_count": int(font.sample_frame_count),
            "sample_pcm_sha256": str(font.sample_pcm_sha256),
            "sample_header_count": len(font.samples) - 1,
            "preset_count": len(font.presets) - 1,
            "note_input_count": len(note_inputs),
            "bindings": bindings,
        })

    valid_programs_by_soundfont = {
        sf_entry["sha256"]: {b["encoded_program"] for b in sf_entry["bindings"]}
        for sf_entry in soundfonts
    }
    command_offsets = {
        digest: {command.offset for command in parsed.commands}
        for digest, parsed in parsed_by_hash.items()
    }

    runtime_rows: list[dict[str, Any]] = []
    for row in random_rows:
        csha = str(row["bcseq_sha256"])
        ssha = str(row["soundfont_sha256"])
        entry_off = int(row["bcseq_entry_offset"])
        if entry_off not in command_offsets[csha]:
            raise ValueError(f"Random BCSEQ entry offset is not a command: {row['name']}")
        archive = str(row["archive"])
        sound_index = int(row["sound_index_zero_based"])
        selector = ((65 if archive == "LP2_CTR_DLC_SE_001" else 1) << 24) | sound_index
        rng = PortablePcg32(selector)
        nat_wait = soundfont_natural_note_wait(fonts_by_hash[ssha])
        execution = execute_bcseq(
            parsed_by_hash[csha],
            entry_off,
            random_inclusive=rng.next_inclusive,
            natural_note_wait=nat_wait,
        )
        resume_execution = None
        if execution.continuation is not None:
            resume_execution = execute_bcseq(
                parsed_by_hash[csha],
                entry_off,
                random_inclusive=rng.next_inclusive,
                natural_note_wait=nat_wait,
                continuation=execution.continuation,
            )
        continuation_rng = PortablePcg32(selector)
        continuation_execution = execute_bcseq(
            parsed_by_hash[csha],
            entry_off,
            random_inclusive=continuation_rng.next_inclusive,
            natural_note_wait=nat_wait,
            control_loop_iterations=2,
        )
        valid_programs = valid_programs_by_soundfont[ssha]
        initial_program = next(
            (
                event.values[0]
                for event in execution.events
                if event.kind == "program" and event.values[0] in valid_programs
            ),
            min(valid_programs),
        )
        runtime_rows.append({
            "archive": archive,
            "sound_index_zero_based": sound_index,
            "name": str(row["name"]),
            "bcseq_sha256": csha,
            "bcseq_entry_offset": entry_off,
            "soundfont_sha256": ssha,
            "initial_soundfont_encoded_program": int(initial_program),
            "seed_zero_random_value_count": int(row["seed_zero_random_value_count"]),
            "portable_pcg32_seed": int(selector),
            "may_have_control_flow_loop": may_have_control_flow_loop(parsed_by_hash[csha], entry_off),
            "portable_trace": _portable_trace(execution, 1),
            "portable_resume_trace": (
                None if resume_execution is None else _portable_trace(resume_execution, 1)
            ),
            "portable_continuation_trace": _portable_trace(continuation_execution, 2),
        })

    command_count = sum(len(s["commands"]) for s in sequences)
    sample_binding_count = sum(len(sf["bindings"]) for sf in soundfonts)
    if strict_corpus_totals:
        if (
            len(runtime_rows) != 166
            or len(sequences) != 9
            or len(soundfonts) != 43
            or command_count != 5059
            or sample_binding_count != 9254
        ):
            raise ValueError(
                "Random audio runtime contract totals differ from verified Unity corpus: "
                f"rows={len(runtime_rows)}, sequences={len(sequences)}, "
                f"soundfonts={len(soundfonts)}, commands={command_count}, "
                f"bindings={sample_binding_count}"
            )

    return {
        "schema": RUNTIME_CONTRACT_SCHEMA,
        "source_contract_schema": "loveplus-portable-audio-sequences-v1",
        "row_count": len(runtime_rows),
        "sequence_file_count": len(sequences),
        "soundfont_count": len(soundfonts),
        "command_count": command_count,
        "sample_binding_count": sample_binding_count,
        "rows": runtime_rows,
        "sequences": sequences,
        "soundfonts": soundfonts,
        "runtime_boundary": {
            "exact": "hash-locked BCSEQ commands, entry offsets, SoundFont PCM extents, sample loops, tuning, and resolved program/key/velocity zones",
            "not_yet_exact": "Nintendo RNG state/algorithm (portable PCG32 is validation-only), concurrent track evaluation order, SoundFont envelopes/effects, and Android sample scheduling",
            "fallback_relationship": "the four rendered variants remain audible fallback data and are not evidence for original runtime random values",
        },
    }
