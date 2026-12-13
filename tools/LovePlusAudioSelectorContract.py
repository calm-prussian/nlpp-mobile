#!/usr/bin/env python3
"""Build the exact script-sound selector and portable audio asset contract.

LovePlus+ stores its sound names in small ``SDNM``/``*.csidbin`` files. Script
selectors use the upper byte as a loaded-archive code and the lower 24 bits as
the zero-based SDNM row.  The main scenario corpus proves archive code 0x01
for LP2_CTR and 0x41 for LP2_CTR_DLC_SE_001.

This tool verifies all five name tables, binds every row to either a decoded
BCSTM WAV or a BCSEQ-derived MIDI plus its matching SF2, and scans the complete
SBN2 corpus for selector usage. It does not claim that a MIDI/SF2 pair is
already Unity-playable; that boundary is explicit in every sequence row.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import struct
import wave
from collections import Counter, defaultdict
from pathlib import Path
from typing import Optional, Sequence

try:
    from . import LovePlusScriptDisassembler as disassembler
except ImportError:  # Direct execution from the tools directory.
    import LovePlusScriptDisassembler as disassembler


SCHEMA = "loveplus-audio-selector-contract-v1"
ARCHIVES = {
    "LP2_CTR": {
        "entry_count": 1745,
        "csid_sha256": "05e14d5efd66c1e694a8a2e3c9e05a9c1951de3847b912f4dfa41350f5d5c059",
        "bcsar_sha256": "c393eab08dd7b25ffa57446d9d5e8fa97bd183e7c48d2ff5dc1e60615d0cd346",
        "scenario_archive_code": 0x01,
    },
    "LP2_CTR_DLC_SE_001": {
        "entry_count": 29,
        "csid_sha256": "7e0998f1a0b5a5f6762c049de71e7850c2781990634b4044bce9c0a6212b24ee",
        "bcsar_sha256": "0a900f196201738f504ecc1c1ad56daf65e3050ebeae42bd14a9b98ba07f195d",
        "scenario_archive_code": 0x41,
    },
    "LP2_CTR_MG1_PUZZLE": {
        "entry_count": 20,
        "csid_sha256": "9fbc1bdef8f9edc3d8028ee81ce2fd6087e7c91b62fb650b5c54a941b9ee0025",
        "bcsar_sha256": "b1adb87755a06d98e5171875706499fe2c98b95dc07e0af8fb7dda2cd94f58b2",
        "scenario_archive_code": None,
    },
    "LP2_CTR_MG2_Twinbee": {
        "entry_count": 47,
        "csid_sha256": "5e04ac957f610f4a536c7d76a50a936b975b9f49dcb70ac703c923779b838a0d",
        "bcsar_sha256": "d74a7c17046038fcfa11719aa24b87936e763c4d3e86ef67cc3a51d54fde5907",
        "scenario_archive_code": None,
    },
    "LP2_CTR_MG3_YieAr": {
        "entry_count": 24,
        "csid_sha256": "67d5acea5e6ae4505b727eeea667403f909ce2cc0381dbc2694ddf075bfe15a7",
        "bcsar_sha256": "244bd3f7d2635d7c4e54da63711ce63e1b66a44ee872e0994dd05a9b135b28a8",
        "scenario_archive_code": None,
    },
}

SELECTOR_COMMANDS = {
    9: "sdBgmCall",
    10: "sdSeCall",
    11: "sdEnvCall",
    13: "sdSeStop",
    16: "sdSeSetVol",
}
EXPECTED_CALLS = {
    "sdBgmCall": 4674,
    "sdSeCall": 17318,
    "sdEnvCall": 7770,
    "sdSeStop": 2000,
    "sdSeSetVol": 1625,
}


class FormatError(ValueError):
    pass


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def document_path(path: Path, project: Path) -> str:
    try:
        return path.resolve().relative_to(project.resolve()).as_posix()
    except ValueError:
        return str(path.resolve())


def read_csid(path: Path, expected_count: int, expected_hash: str) -> list[str]:
    data = path.read_bytes()
    if sha256(path) != expected_hash or len(data) < 17:
        raise FormatError(f"SDNM identity differs: {path}")
    if data[:4] != b"SDNM" or int.from_bytes(data[4:8], "big") != len(data):
        raise FormatError(f"invalid SDNM header: {path}")
    if data[8:12] != b"\x01\x00\x00\x00":
        raise FormatError(f"unsupported SDNM version: {path}")
    count = int.from_bytes(data[12:14], "big")
    if count != expected_count or 14 + count * 3 >= len(data):
        raise FormatError(f"unexpected SDNM row count: {path}")
    names = []
    for index in range(count):
        offset = int.from_bytes(data[14 + index * 3:17 + index * 3], "big")
        if offset < 14 + count * 3 or offset >= len(data):
            raise FormatError(f"SDNM row {index} offset is invalid: {path}")
        end = data.find(b"\0", offset)
        if end < 0:
            raise FormatError(f"SDNM row {index} is not terminated: {path}")
        try:
            name = data[offset:end].decode("ascii")
        except UnicodeDecodeError as exception:
            raise FormatError(f"SDNM row {index} is not ASCII: {path}") from exception
        if not name:
            raise FormatError(f"SDNM row {index} is empty: {path}")
        names.append(name)
    if len(set(names)) != len(names):
        raise FormatError(f"SDNM names are not unique: {path}")
    return names


def wave_metadata(path: Path) -> dict:
    with wave.open(str(path), "rb") as reader:
        frames = reader.getnframes()
        rate = reader.getframerate()
        return {
            "channels": reader.getnchannels(),
            "sample_rate": rate,
            "sample_width_bytes": reader.getsampwidth(),
            "frame_count": frames,
            "duration_milliseconds": round(frames * 1000 / rate) if rate else 0,
        }


def classify_name(name: str) -> str:
    if name.startswith(("STRM_BGM", "BGM", "BGM2")):
        return "background_music"
    if name.startswith("SAR_BG_"):
        return "environment"
    if name.startswith("STRM_VX_") or name.startswith("SAR_VX_"):
        return "archive_voice_or_vocal"
    return "sound_effect"


def read_variable_length(data: bytes, position: int) -> tuple[int, int]:
    value = 0
    for _ in range(4):
        if position >= len(data):
            raise FormatError("MIDI variable-length value is truncated")
        current = data[position]
        position += 1
        value = (value << 7) | (current & 0x7F)
        if current < 0x80:
            return value, position
    raise FormatError("MIDI variable-length value exceeds four bytes")


def midi_metadata(path: Path) -> dict:
    data = path.read_bytes()
    if len(data) < 14 or data[:4] != b"MThd" or int.from_bytes(data[4:8], "big") != 6:
        raise FormatError(f"unsupported MIDI header: {path}")
    midi_format, track_count, division = struct.unpack_from(">HHH", data, 8)
    if midi_format not in (0, 1) or track_count < 1 or division == 0 or division & 0x8000:
        raise FormatError(f"unsupported MIDI timing: {path}")
    position = 14
    maximum_tick = 0
    tempo_events = []
    loop_ticks = []
    for track_index in range(track_count):
        if data[position:position + 4] != b"MTrk" or position + 8 > len(data):
            raise FormatError(f"MIDI track {track_index} is missing: {path}")
        length = int.from_bytes(data[position + 4:position + 8], "big")
        position += 8
        end = position + length
        if end > len(data):
            raise FormatError(f"MIDI track {track_index} is truncated: {path}")
        tick = 0
        running_status = None
        while position < end:
            delta, position = read_variable_length(data, position)
            tick += delta
            if position >= end:
                raise FormatError(f"MIDI event is truncated: {path}")
            status = data[position]
            if status < 0x80:
                if running_status is None:
                    raise FormatError(f"MIDI running status is missing: {path}")
                status = running_status
            else:
                position += 1
                if status < 0xF0:
                    running_status = status
            if status == 0xFF:
                if position >= end:
                    raise FormatError(f"MIDI meta event is truncated: {path}")
                meta_type = data[position]
                position += 1
                size, position = read_variable_length(data, position)
                payload = data[position:position + size]
                position += size
                if position > end:
                    raise FormatError(f"MIDI meta payload is truncated: {path}")
                if meta_type == 0x51 and size == 3:
                    tempo_events.append((tick, int.from_bytes(payload, "big")))
                if meta_type in range(0x01, 0x08) and b"LoopStart" in payload:
                    loop_ticks.append(tick)
                running_status = None
            elif status in (0xF0, 0xF7):
                size, position = read_variable_length(data, position)
                position += size
                running_status = None
            else:
                message = status & 0xF0
                size = 1 if message in (0xC0, 0xD0) else 2
                position += size
            if position > end:
                raise FormatError(f"MIDI event payload is truncated: {path}")
        maximum_tick = max(maximum_tick, tick)
        position = end
    if position != len(data):
        raise FormatError(f"MIDI has trailing bytes: {path}")

    tempos = {0: 500_000}
    for tick, microseconds in tempo_events:
        if microseconds <= 0:
            raise FormatError(f"MIDI tempo is invalid: {path}")
        tempos[tick] = microseconds

    def seconds_at(target_tick: int) -> float:
        elapsed = 0.0
        previous_tick = 0
        tempo = 500_000
        for tick, new_tempo in sorted(tempos.items()):
            if tick > target_tick:
                break
            elapsed += (tick - previous_tick) * tempo / division / 1_000_000
            previous_tick = tick
            tempo = new_tempo
        elapsed += (target_tick - previous_tick) * tempo / division / 1_000_000
        return elapsed

    distinct_loop_ticks = sorted(set(loop_ticks))
    return {
        "format": midi_format,
        "track_count": track_count,
        "ticks_per_quarter_note": division,
        "duration_ticks": maximum_tick,
        "duration_milliseconds": round(seconds_at(maximum_tick) * 1000),
        "tempo_event_count": len(tempo_events),
        "loop_start_ticks": distinct_loop_ticks,
        "loop_start_milliseconds": [
            round(seconds_at(value) * 1000) for value in distinct_loop_ticks
        ],
        "portable_loop_policy": (
            "loop from the earliest LoopStart marker to sequence end"
            if distinct_loop_ticks else "one_shot"
        ),
    }


def scan_corpus(script_root: Path, registry_path: Path) -> dict:
    registry = disassembler.FunctionRegistry.read(registry_path)
    registry_names = {row.function_id: row.name for row in registry.functions}
    for function_id, name in SELECTOR_COMMANDS.items():
        if registry_names.get(function_id) != name:
            raise FormatError(f"NDDC function {function_id} is not {name}")

    calls: Counter[str] = Counter()
    expression_kinds: dict[str, Counter[str]] = defaultdict(Counter)
    constants: dict[str, Counter[int]] = defaultdict(Counter)
    container_count = 0
    for path in sorted(script_root.rglob("*.sbin2")):
        if path.name.startswith("._"):
            continue
        container_count += 1
        container = disassembler.Sbn2File.read(path, registry)
        for sob2 in container.objects:
            for block in disassembler.build_scenario_object_ir(sob2)["blocks"]:
                for operation in block["operations"]:
                    function_id = int(operation.get("function_id", -1))
                    if operation.get("op") != "call_native" or function_id not in SELECTOR_COMMANDS:
                        continue
                    name = SELECTOR_COMMANDS[function_id]
                    calls[name] += 1
                    if not operation["arguments"]:
                        expression_kinds[name]["no_argument"] += 1
                        continue
                    expression = operation["arguments"][-1]["value"]
                    kind = str(expression.get("kind", "unknown"))
                    expression_kinds[name][kind] += 1
                    if kind == "constant":
                        constants[name][int(expression["value"])] += 1
    if container_count != 1644 or dict(calls) != EXPECTED_CALLS:
        raise FormatError(
            f"audio corpus invariants changed: containers={container_count}, calls={dict(calls)}"
        )
    return {
        "container_count": container_count,
        "calls": calls,
        "expression_kinds": expression_kinds,
        "constants": constants,
    }


def build_document(
    sound_root: Path,
    audio_root: Path,
    script_root: Path,
    registry_path: Path,
    project: Path,
) -> dict:
    archive_rows = []
    entries = []
    selector_to_entry = {}
    archive_code_to_name = {}
    total_streams = 0
    total_sequences = 0

    for archive_name, expected in ARCHIVES.items():
        csid = sound_root / f"{archive_name}.csidbin"
        bcsar = sound_root / f"{archive_name}.bcsar"
        if sha256(bcsar) != expected["bcsar_sha256"]:
            raise FormatError(f"BCSAR identity differs: {bcsar}")
        names = read_csid(csid, expected["entry_count"], expected["csid_sha256"])
        sequence_root = audio_root / "sequences" / archive_name
        midi_by_name = {path.stem: path for path in sequence_root.rglob("*.mid")}
        archive_code = expected["scenario_archive_code"]
        if archive_code is not None:
            archive_code_to_name[int(archive_code)] = archive_name

        stream_count = 0
        sequence_count = 0
        for index, name in enumerate(names):
            selector = None if archive_code is None else (int(archive_code) << 24) | index
            row = {
                "archive": archive_name,
                "archive_code": archive_code,
                "sound_index_zero_based": index,
                "encoded_selector": selector,
                "encoded_selector_hex": None if selector is None else f"0x{selector:08x}",
                "name": name,
                "semantic_family": classify_name(name),
            }
            if name.startswith("STRM_"):
                wav = audio_root / "streams" / f"{name}.bcstm.wav"
                if not wav.is_file():
                    raise FormatError(f"decoded BCSTM is missing: {wav}")
                row.update({
                    "asset_kind": "decoded_bcstm_wav",
                    "portable_status": "pcm_ready",
                    "decoded_wav": document_path(wav, project),
                    "decoded_wav_bytes": wav.stat().st_size,
                    "decoded_wav_sha256": sha256(wav),
                    "wave": wave_metadata(wav),
                })
                stream_count += 1
                total_streams += 1
            else:
                midi = midi_by_name.get(name)
                if midi is None:
                    raise FormatError(f"BCSEQ-derived MIDI is missing: {archive_name}/{name}")
                sf2_values = list(midi.parent.glob("*.sf2"))
                bcseq = midi.with_suffix(".bcseq")
                if len(sf2_values) != 1 or not bcseq.is_file():
                    raise FormatError(f"sequence dependencies are incomplete: {midi}")
                sf2 = sf2_values[0]
                row.update({
                    "asset_kind": "bcseq_midi_soundfont",
                    "portable_status": "requires_midi_synth_or_pcm_render",
                    "bcseq": document_path(bcseq, project),
                    "midi": document_path(midi, project),
                    "soundfont": document_path(sf2, project),
                    "midi_bytes": midi.stat().st_size,
                    "soundfont_bytes": sf2.stat().st_size,
                    "sequence": midi_metadata(midi),
                })
                sequence_count += 1
                total_sequences += 1
            entries.append(row)
            if selector is not None:
                if selector in selector_to_entry:
                    raise FormatError(f"duplicate encoded selector 0x{selector:08x}")
                selector_to_entry[selector] = row

        archive_rows.append({
            "name": archive_name,
            "csidbin": document_path(csid, project),
            "csidbin_bytes": csid.stat().st_size,
            "csidbin_sha256": expected["csid_sha256"],
            "bcsar": document_path(bcsar, project),
            "bcsar_bytes": bcsar.stat().st_size,
            "bcsar_sha256": expected["bcsar_sha256"],
            "scenario_archive_code": archive_code,
            "entry_count": len(names),
            "decoded_stream_count": stream_count,
            "sequence_midi_soundfont_count": sequence_count,
        })

    corpus = scan_corpus(script_root, registry_path)
    command_rows = []
    mapped_use_count = 0
    special_values = Counter()
    used_by_selector: dict[int, Counter[str]] = defaultdict(Counter)
    for function_id, name in SELECTOR_COMMANDS.items():
        mapped = 0
        command_special = Counter()
        for value, observations in corpus["constants"][name].items():
            if value in selector_to_entry:
                mapped += observations
                mapped_use_count += observations
                used_by_selector[value][name] += observations
            else:
                command_special[value] += observations
                special_values[value] += observations
        command_rows.append({
            "function_id": function_id,
            "name": name,
            "calls": corpus["calls"][name],
            "last_argument_expression_kinds": dict(
                sorted(corpus["expression_kinds"][name].items())
            ),
            "unique_constant_values": len(corpus["constants"][name]),
            "mapped_selector_observations": mapped,
            "unmapped_constant_values": [
                {"value": value, "value_hex": f"0x{value:08x}", "observations": count}
                for value, count in command_special.most_common()
            ],
        })
    for selector, uses in used_by_selector.items():
        selector_to_entry[selector]["script_usage"] = dict(sorted(uses.items()))

    if (
        len(entries) != 1865
        or total_streams != 490
        or total_sequences != 1375
        or special_values[1001] != 64
    ):
        raise FormatError("audio selector corpus invariants changed")

    return {
        "schema": SCHEMA,
        "selector_encoding": {
            "archive_code_bits": "31..24",
            "sound_index_bits": "23..0",
            "sound_index_base": 0,
            "verified_scenario_archive_codes": {
                f"0x{code:02x}": name for code, name in sorted(archive_code_to_name.items())
            },
            "evidence": (
                "Every encoded constant used by sdBgmCall/sdSeCall/sdEnvCall in the "
                "complete scenario corpus maps by this split to the exact SDNM name."
            ),
        },
        "archives": archive_rows,
        "entry_count": len(entries),
        "decoded_stream_count": total_streams,
        "sequence_midi_soundfont_count": total_sequences,
        "entries": entries,
        "scenario_corpus": {
            "source": document_path(script_root, project),
            "container_count": corpus["container_count"],
            "commands": command_rows,
            "mapped_selector_observations": mapped_use_count,
            "special_unmapped_constants": [
                {"value": value, "value_hex": f"0x{value:08x}", "observations": count}
                for value, count in special_values.most_common()
            ],
        },
        "runtime_boundary": {
            "decoded_bcstm_wav": "directly playable PCM input for Unity/mobile transcoding",
            "bcseq_midi_soundfont": (
                "sequence and samples are fully extracted, but require a portable MIDI/SF2 "
                "synthesizer or deterministic PCM render before Unity AudioSource playback"
            ),
            "selector_1001": (
                "64 sdBgmCall uses are a special dynamic-girl BGM selector, not an SDNM row; "
                "sdBgmGirl state must resolve it before archive lookup"
            ),
            "minigame_archive_codes": (
                "the three standalone minigame SDNM tables are exact, but their archive handle "
                "codes are outside the scenario SBN2 corpus and remain intentionally unset"
            ),
        },
    }


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("build", "validate"))
    parser.add_argument("--sound-root", type=Path, default=Path("extracted/partition0/romfs/Plus/Sound"))
    parser.add_argument("--audio-root", type=Path, default=Path("resource/audio"))
    parser.add_argument("--script-root", type=Path, default=Path("extracted/partition0/romfs/script/bin"))
    parser.add_argument(
        "--registry", type=Path,
        default=Path("extracted/partition0/romfs/script/bin/script/lp2_scriptsys_funclist.bin"),
    )
    parser.add_argument(
        "--output", type=Path,
        default=Path("resource/audio/audio_selector_contract_v1.json"),
    )
    args = parser.parse_args(argv)
    project = Path.cwd()
    document = build_document(
        args.sound_root, args.audio_root, args.script_root, args.registry, project
    )
    if args.command == "build":
        write_json(args.output, document)
        print(
            f"wrote {args.output}: entries={document['entry_count']}, "
            f"streams={document['decoded_stream_count']}, "
            f"sequences={document['sequence_midi_soundfont_count']}"
        )
        return 0
    expected = json.loads(args.output.read_text(encoding="utf-8"))
    if expected != document:
        raise FormatError(f"{args.output} is stale")
    print(f"validated {args.output}: audio selector contract is reproducible")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
