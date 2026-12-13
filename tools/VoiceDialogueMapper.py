#!/usr/bin/env python3
"""Build LovePlus+ voice-ID to dialogue mappings from extracted DBIN2 XML.

The DBIN2 XML stores speaker labels and dialogue strings in ``Dialogs``.  A
line record points back into that list and contains one or more Siren voice
IDs in ``Values``.  This tool merges the NLP_01/NLP_02 script banks, preserves
multi-clip ordering, and joins every ID with the Siren package index.
"""

from __future__ import annotations

import argparse
import csv
import json
import struct
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable


@dataclass(frozen=True)
class VoiceParameters:
    words_per_frame: int
    bandwidth_mode: int
    channels: int
    base_sample_rate_khz: int

    @property
    def frame_bytes(self) -> int:
        return self.words_per_frame * 2

    @property
    def sample_rate(self) -> int:
        return self.base_sample_rate_khz * 1000 << self.bandwidth_mode

    @property
    def samples_per_frame(self) -> int:
        return 320 << self.bandwidth_mode


@dataclass(frozen=True)
class VoiceEntry:
    voice_id: int
    offset: int
    encoded_bytes: int
    frames: int
    samples: int
    duration_seconds: float


@dataclass(frozen=True)
class ClipReference:
    voice_id: int
    timing_value: int


def parse_id_list(value: str) -> set[int]:
    result: set[int] = set()
    for part in value.split(","):
        part = part.strip()
        if not part:
            continue
        if "-" in part:
            start_text, end_text = part.split("-", 1)
            start, end = int(start_text), int(end_text)
            if end < start:
                raise argparse.ArgumentTypeError(f"descending ID range: {part}")
            result.update(range(start, end + 1))
        else:
            result.add(int(part))
    return result


def read_parameters(path: Path) -> VoiceParameters:
    data = path.read_bytes()
    if len(data) != 16:
        raise ValueError(f"expected a 16-byte DPB, got {len(data)} bytes: {path}")
    values = struct.unpack("<4I", data)
    params = VoiceParameters(*values)
    if (
        params.words_per_frame <= 0
        or params.bandwidth_mode != 1
        or params.channels != 1
        or params.base_sample_rate_khz != 16
    ):
        raise ValueError(f"unsupported LovePlus+ Siren parameters: {values}")
    return params


def read_voice_index(path: Path, params: VoiceParameters) -> list[VoiceEntry]:
    data = path.read_bytes()
    if len(data) % 8:
        raise ValueError(f"index size is not divisible by 8: {path}")

    entries: list[VoiceEntry] = []
    expected_offset = 0
    for voice_id, (offset, encoded_bytes) in enumerate(struct.iter_unpack("<II", data)):
        if encoded_bytes == 0:
            if offset != expected_offset:
                raise ValueError(
                    f"terminator offset {offset} does not match data end {expected_offset}"
                )
            break
        if offset != expected_offset:
            raise ValueError(
                f"voice {voice_id} starts at {offset}, expected {expected_offset}"
            )
        if encoded_bytes % params.frame_bytes:
            raise ValueError(
                f"voice {voice_id} size {encoded_bytes} is not aligned to "
                f"{params.frame_bytes}-byte frames"
            )
        frames = encoded_bytes // params.frame_bytes
        samples = frames * params.samples_per_frame
        entries.append(
            VoiceEntry(
                voice_id=voice_id,
                offset=offset,
                encoded_bytes=encoded_bytes,
                frames=frames,
                samples=samples,
                duration_seconds=samples / params.sample_rate,
            )
        )
        expected_offset = offset + encoded_bytes
    else:
        raise ValueError("voice index has no zero-sized terminator")
    return entries


def int_text(element: ET.Element, path: str, default: int = 0) -> int:
    value = element.findtext(path)
    return default if value is None else int(value)


def clean_text(value: str) -> str:
    return value.replace("\t", " ").replace("\r", "").replace("\n", "\\n")


def compact_json(value: object) -> str:
    return json.dumps(value, ensure_ascii=False, separators=(",", ":"), sort_keys=True)


def parse_scripts(
    script_root: Path,
    banks: list[str],
    voice_count: int,
) -> tuple[list[dict[str, object]], dict[str, object]]:
    merged: dict[tuple[object, ...], dict[str, object]] = {}
    bank_stats: dict[str, dict[str, int]] = {}
    skipped_values: Counter[int] = Counter()

    for bank in banks:
        bank_path = script_root / bank
        if not bank_path.is_dir():
            raise FileNotFoundError(f"script bank was not found: {bank_path}")

        xml_paths = sorted(bank_path.glob("*.xml"))
        stats = {
            "xml_files": len(xml_paths),
            "line_references": 0,
            "clip_references": 0,
        }
        for xml_path in xml_paths:
            document = ET.parse(xml_path)
            top_entries = document.getroot().findall("./Entries/Entry")
            for entry_index, top_entry in enumerate(top_entries):
                for sdl_index, sdl in enumerate(top_entry.findall("./SDL2")):
                    dialogs = [
                        clean_text(dialog.text or "")
                        for dialog in sdl.findall("./Dialogs/Dialog")
                    ]
                    unknown = sdl.find("./Unknown")
                    if unknown is None:
                        continue
                    sdl_key = sdl.attrib.get("Key", "")

                    for line_index, line in enumerate(unknown.findall("./Entry")):
                        clips: list[ClipReference] = []
                        for value in line.findall("./Values/Entry"):
                            voice_id = int_text(value, "./Value0", -1)
                            timing_value = int_text(value, "./Value1", 0)
                            if 0 <= voice_id < voice_count:
                                clips.append(ClipReference(voice_id, timing_value))
                            else:
                                skipped_values[voice_id] += 1
                        if not clips:
                            continue

                        outer_value0 = int_text(line, "./Value0")
                        outer_value1 = int_text(line, "./Value1")
                        # Bits 14+ identify the record type. The lower 14 bits
                        # are a direct index into Dialogs for the speaker label.
                        speaker_index = outer_value0 & 0x3FFF
                        dialog_index = outer_value1 >> 16
                        dialog_flags = outer_value1 & 0xFFFF
                        if not 0 <= speaker_index < len(dialogs):
                            raise ValueError(
                                f"speaker index {speaker_index} outside 0..{len(dialogs)-1}: "
                                f"{xml_path}:{entry_index}/{sdl_index}/{line_index}"
                            )
                        if not 0 <= dialog_index < len(dialogs):
                            raise ValueError(
                                f"dialog index {dialog_index} outside 0..{len(dialogs)-1}: "
                                f"{xml_path}:{entry_index}/{sdl_index}/{line_index}"
                            )

                        speaker = dialogs[speaker_index]
                        dialog_text = dialogs[dialog_index]
                        clip_key = tuple((clip.voice_id, clip.timing_value) for clip in clips)
                        key = (
                            xml_path.stem,
                            entry_index,
                            sdl_index,
                            line_index,
                            speaker_index,
                            dialog_index,
                            dialog_flags,
                            speaker,
                            dialog_text,
                            clip_key,
                        )
                        record = merged.get(key)
                        if record is None:
                            record = {
                                "script_file": xml_path.stem,
                                "entry_index": entry_index,
                                "sdl_index": sdl_index,
                                "line_index": line_index,
                                "speaker_index": speaker_index,
                                "speaker": speaker,
                                "dialog_index": dialog_index,
                                "dialog_flags": dialog_flags,
                                "dialog_text": dialog_text,
                                "clips": clips,
                                "source_banks": set(),
                                "sdl_keys": {},
                            }
                            merged[key] = record
                        record["source_banks"].add(bank)  # type: ignore[union-attr]
                        record["sdl_keys"][bank] = sdl_key  # type: ignore[index]
                        stats["line_references"] += 1
                        stats["clip_references"] += len(clips)
        bank_stats[bank] = stats

    def sort_key(record: dict[str, object]) -> tuple[object, ...]:
        clips = record["clips"]
        return (
            record["script_file"],
            record["entry_index"],
            record["sdl_index"],
            record["line_index"],
            record["dialog_index"],
            tuple((clip.voice_id, clip.timing_value) for clip in clips),  # type: ignore[union-attr]
        )

    records = sorted(merged.values(), key=sort_key)
    for number, record in enumerate(records, 1):
        record["dialogue_id"] = f"D{number:06d}"

    skipped_summary: dict[str, object] = {
        "reference_count": sum(skipped_values.values()),
        "distinct_values": len(skipped_values),
        "minimum": min(skipped_values) if skipped_values else None,
        "maximum": max(skipped_values) if skipped_values else None,
        "most_common": skipped_values.most_common(10),
    }
    diagnostics: dict[str, object] = {
        "banks": bank_stats,
        "skipped_non_voice_values": skipped_summary,
    }
    return records, diagnostics


def write_tsv(path: Path, fieldnames: list[str], rows: Iterable[dict[str, object]]) -> None:
    with path.open("w", encoding="utf-8", newline="") as output:
        writer = csv.DictWriter(
            output,
            fieldnames=fieldnames,
            delimiter="\t",
            lineterminator="\n",
            extrasaction="ignore",
        )
        writer.writeheader()
        writer.writerows(rows)


def build_outputs(
    output_dir: Path,
    records: list[dict[str, object]],
    voices: list[VoiceEntry],
    params: VoiceParameters,
    known_silence_ids: set[int],
    diagnostics: dict[str, object],
) -> dict[str, object]:
    output_dir.mkdir(parents=True, exist_ok=True)
    usages: list[dict[str, object]] = []
    dialogue_rows: list[dict[str, object]] = []
    usage_by_voice: dict[int, list[dict[str, object]]] = defaultdict(list)
    speaker_dialogues: dict[str, set[str]] = defaultdict(set)
    speaker_voices: dict[str, set[int]] = defaultdict(set)
    speaker_clips: Counter[str] = Counter()
    multi_clip_lines: Counter[int] = Counter()

    for record in records:
        clips: list[ClipReference] = record["clips"]  # type: ignore[assignment]
        dialogue_id = str(record["dialogue_id"])
        source_banks = ",".join(sorted(record["source_banks"]))  # type: ignore[arg-type]
        speaker = str(record["speaker"])
        dialog_text = str(record["dialog_text"])
        sequence = [
            {
                "voice_id": clip.voice_id,
                "timing_value": clip.timing_value,
                "duration_seconds": round(voices[clip.voice_id].duration_seconds, 6),
            }
            for clip in clips
        ]
        dialogue_rows.append(
            {
                "dialogue_id": dialogue_id,
                "source_banks": source_banks,
                "script_file": record["script_file"],
                "entry_index": record["entry_index"],
                "sdl_index": record["sdl_index"],
                "line_index": record["line_index"],
                "sdl_keys": compact_json(record["sdl_keys"]),
                "speaker_index": record["speaker_index"],
                "speaker": speaker,
                "dialog_index": record["dialog_index"],
                "dialog_flags": record["dialog_flags"],
                "dialog_text": dialog_text,
                "clip_count": len(clips),
                "voice_ids": ",".join(str(clip.voice_id) for clip in clips),
                "voice_sequence": compact_json(sequence),
            }
        )
        multi_clip_lines[len(clips)] += 1
        speaker_dialogues[speaker].add(dialogue_id)

        for clip_index, clip in enumerate(clips):
            usage = {
                "voice_id": clip.voice_id,
                "dialogue_id": dialogue_id,
                "clip_index": clip_index,
                "timing_value": clip.timing_value,
                "source_banks": source_banks,
                "script_file": record["script_file"],
                "entry_index": record["entry_index"],
                "sdl_index": record["sdl_index"],
                "line_index": record["line_index"],
                "speaker": speaker,
                "dialog_index": record["dialog_index"],
                "dialog_text": dialog_text,
            }
            usages.append(usage)
            usage_by_voice[clip.voice_id].append(usage)
            speaker_voices[speaker].add(clip.voice_id)
            speaker_clips[speaker] += 1

    usages.sort(key=lambda row: (int(row["voice_id"]), str(row["dialogue_id"]), int(row["clip_index"])))

    known_silence_ids = {voice_id for voice_id in known_silence_ids if 0 <= voice_id < len(voices)}
    catalog_rows: list[dict[str, object]] = []
    unmapped_rows: list[dict[str, object]] = []
    multi_context_rows: list[dict[str, object]] = []
    for voice in voices:
        voice_usages = usage_by_voice.get(voice.voice_id, [])
        dialogue_ids = sorted({str(usage["dialogue_id"]) for usage in voice_usages})
        speakers = sorted({str(usage["speaker"]) for usage in voice_usages})
        texts = sorted({str(usage["dialog_text"]) for usage in voice_usages})
        is_known_silence = voice.voice_id in known_silence_ids
        if is_known_silence:
            mapping_status = "known_silence"
        elif voice_usages:
            mapping_status = "dialogue_referenced"
        else:
            mapping_status = "unmapped"
        row = {
            "voice_id": voice.voice_id,
            "offset": voice.offset,
            "encoded_bytes": voice.encoded_bytes,
            "frames": voice.frames,
            "samples": voice.samples,
            "duration_seconds": f"{voice.duration_seconds:.6f}",
            "mapping_status": mapping_status,
            "is_known_silence": int(is_known_silence),
            "reference_count": len(voice_usages),
            "dialogue_count": len(dialogue_ids),
            "speakers": "|".join(speakers),
            "first_dialogue_id": dialogue_ids[0] if dialogue_ids else "",
            "text_examples": compact_json([] if is_known_silence else texts[:3]),
        }
        catalog_rows.append(row)
        if not voice_usages:
            unmapped_rows.append(
                {
                    "voice_id": voice.voice_id,
                    "offset": voice.offset,
                    "encoded_bytes": voice.encoded_bytes,
                    "frames": voice.frames,
                    "duration_seconds": f"{voice.duration_seconds:.6f}",
                }
            )
        if not is_known_silence and (len(texts) > 1 or len(speakers) > 1):
            multi_context_rows.append(
                {
                    "voice_id": voice.voice_id,
                    "reference_count": len(voice_usages),
                    "dialogue_count": len(dialogue_ids),
                    "speaker_count": len(speakers),
                    "speakers": "|".join(speakers),
                    "distinct_text_count": len(texts),
                    "text_examples": compact_json(texts[:5]),
                }
            )

    speaker_rows = [
        {
            "speaker": speaker,
            "dialogue_count": len(speaker_dialogues[speaker]),
            "clip_reference_count": speaker_clips[speaker],
            "unique_voice_ids": len(speaker_voices[speaker]),
        }
        for speaker in sorted(speaker_clips, key=lambda item: (-speaker_clips[item], item))
    ]

    write_tsv(
        output_dir / "dialogue_voice_map.tsv",
        [
            "dialogue_id",
            "source_banks",
            "script_file",
            "entry_index",
            "sdl_index",
            "line_index",
            "sdl_keys",
            "speaker_index",
            "speaker",
            "dialog_index",
            "dialog_flags",
            "dialog_text",
            "clip_count",
            "voice_ids",
            "voice_sequence",
        ],
        dialogue_rows,
    )
    write_tsv(
        output_dir / "voice_usage.tsv",
        [
            "voice_id",
            "dialogue_id",
            "clip_index",
            "timing_value",
            "source_banks",
            "script_file",
            "entry_index",
            "sdl_index",
            "line_index",
            "speaker",
            "dialog_index",
            "dialog_text",
        ],
        usages,
    )
    write_tsv(
        output_dir / "voice_catalog.tsv",
        [
            "voice_id",
            "offset",
            "encoded_bytes",
            "frames",
            "samples",
            "duration_seconds",
            "mapping_status",
            "is_known_silence",
            "reference_count",
            "dialogue_count",
            "speakers",
            "first_dialogue_id",
            "text_examples",
        ],
        catalog_rows,
    )
    write_tsv(
        output_dir / "unmapped_voice_ids.tsv",
        ["voice_id", "offset", "encoded_bytes", "frames", "duration_seconds"],
        unmapped_rows,
    )
    write_tsv(
        output_dir / "multi_context_voice_ids.tsv",
        [
            "voice_id",
            "reference_count",
            "dialogue_count",
            "speaker_count",
            "speakers",
            "distinct_text_count",
            "text_examples",
        ],
        multi_context_rows,
    )
    write_tsv(
        output_dir / "speaker_summary.tsv",
        ["speaker", "dialogue_count", "clip_reference_count", "unique_voice_ids"],
        speaker_rows,
    )

    mapped_ids = set(usage_by_voice)
    summary: dict[str, object] = {
        "voice_count": len(voices),
        "dialogue_rows": len(dialogue_rows),
        "clip_references": len(usages),
        "unique_dialogue_voice_ids": len(mapped_ids),
        "mapping_coverage": len(mapped_ids) / len(voices),
        "unmapped_voice_ids": len(unmapped_rows),
        "known_silence_ids": sorted(known_silence_ids),
        "multi_context_voice_ids": len(multi_context_rows),
        "multi_clip_distribution": {
            str(count): lines for count, lines in sorted(multi_clip_lines.items())
        },
        "siren": {
            "frame_bytes": params.frame_bytes,
            "samples_per_frame": params.samples_per_frame,
            "sample_rate": params.sample_rate,
        },
        "diagnostics": diagnostics,
    }
    (output_dir / "summary.json").write_text(
        json.dumps(summary, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
        encoding="utf-8",
    )

    readme = f"""# LovePlus+ voice/dialogue mapping

This directory was generated by `tools/VoiceDialogueMapper.py`.

## Results

- Voice bank entries: {len(voices):,}
- Dialogue rows with voice: {len(dialogue_rows):,}
- Voice clip references: {len(usages):,}
- Unique directly mapped voice IDs: {len(mapped_ids):,}
- Direct mapping coverage: {len(mapped_ids) / len(voices):.2%}
- Unmapped voice IDs: {len(unmapped_rows):,}

## Files

- `dialogue_voice_map.tsv`: one row per voiced dialogue line, preserving its ordered clip sequence.
- `voice_usage.tsv`: one row per use of a voice ID, sorted by voice ID.
- `voice_catalog.tsv`: all voice IDs joined with package offset, size, duration and mapping status.
- `unmapped_voice_ids.tsv`: IDs not directly referenced by these DBIN2 dialogue tables.
- `multi_context_voice_ids.tsv`: reused IDs that occur under multiple texts or speakers.
- `speaker_summary.tsv`: aggregate counts per speaker label.
- `summary.json`: machine-readable totals and diagnostics.

## XML field interpretation

```text
speaker_index = outer Value0 & 0x3fff
speaker       = Dialogs[speaker_index]
dialog_index  = outer Value1 >> 16
dialog_text   = Dialogs[dialog_index]
voice_id      = Values/Entry/Value0
timing_value  = Values/Entry/Value1
```

`timing_value` is preserved exactly. Its distribution and countdown sequences
strongly suggest a millisecond spacing/delay parameter, but the field is kept
raw until its runtime consumer is fully named.

Some dialogue lines are assembled from multiple voice IDs. Do not reduce this
data to a one-to-one `voice_id -> text` dictionary. ID 84863 was independently
decoded and verified as 0.46 seconds of digital silence; it is marked
`known_silence` rather than assigned the surrounding line text.
"""
    (output_dir / "README.md").write_text(readme, encoding="utf-8")
    return summary


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--script-root",
        required=True,
        type=Path,
        help="directory containing NLP_01 and NLP_02",
    )
    parser.add_argument(
        "--banks",
        default="NLP_01,NLP_02",
        help="comma-separated script banks (default: NLP_01,NLP_02)",
    )
    parser.add_argument("--index", required=True, type=Path, help="Siren14voice.bin")
    parser.add_argument("--params", required=True, type=Path, help="Siren14Voice.dpb")
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument(
        "--known-silence-ids",
        type=parse_id_list,
        default={84863},
        help="verified silence IDs/ranges (default: 84863)",
    )
    args = parser.parse_args()

    banks = [bank.strip() for bank in args.banks.split(",") if bank.strip()]
    if not banks:
        raise ValueError("at least one script bank is required")

    params = read_parameters(args.params)
    voices = read_voice_index(args.index, params)
    records, diagnostics = parse_scripts(args.script_root, banks, len(voices))
    summary = build_outputs(
        args.output,
        records,
        voices,
        params,
        args.known_silence_ids,
        diagnostics,
    )
    print(
        f"mapped {summary['unique_dialogue_voice_ids']:,}/{summary['voice_count']:,} "
        f"voice IDs across {summary['dialogue_rows']:,} dialogue rows; "
        f"outputs: {args.output}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
