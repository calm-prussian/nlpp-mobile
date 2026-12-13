#!/usr/bin/env python3
"""Compile LovePlus+ DBIN2 XML sidecars into random-access SceneData v1.

The source XML remains the lossless research/editing representation.  The
mobile runtime consumes a compact length-prefixed JSON pack plus a byte-offset
index, so it never needs an XML parser or the original encrypted DBIN2 files.
"""

from __future__ import annotations

import argparse
import base64
import csv
import hashlib
import json
import struct
import sys
import xml.etree.ElementTree as ET
import zlib
from collections import Counter
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Sequence, Set, Tuple

try:
    from tools.LovePlusScriptDisassembler import FormatError, Sbn2File
    from tools.LovePlusDbin2 import DbinFile
except ImportError:
    from LovePlusScriptDisassembler import FormatError, Sbn2File
    from LovePlusDbin2 import DbinFile


SCHEMA = "loveplus-scene-data-v1"
SCHEMA_DOCUMENT = "loveplus-scene-data-schema-v1"
INDEX_SCHEMA = "loveplus-scene-data-index-v1"
VALIDATION_SCHEMA = "loveplus-scene-data-validation-v1"
PACK_MAGIC = b"LPSD"
PACK_VERSION = 1
PACK_HEADER = struct.Struct("<4sII")
RECORD_HEADER = struct.Struct("<II")


def canonical_bytes(value: object) -> bytes:
    return json.dumps(
        value,
        ensure_ascii=False,
        separators=(",", ":"),
        sort_keys=True,
    ).encode("utf-8")


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def validate_native_text(text: dict) -> None:
    encoded, length = text.get("native_utf8_base64"), text.get("native_utf8_byte_length")
    if encoded is None and length is None:
        return  # Legacy pack: unknown bytes remain unknown.
    if not isinstance(encoded, str) or type(length) is not int or length < 0:
        raise FormatError("Incomplete native text byte metadata")
    try:
        raw = base64.b64decode(encoded, validate=True)
        value = raw.decode("utf-8", errors="strict")
    except (ValueError, UnicodeError) as error:
        raise FormatError("Invalid native text UTF-8/base64") from error
    if len(raw) != length or value != text.get("value"):
        raise FormatError("Native text bytes do not match the display source")


def read_voice_ids(path: Path) -> Set[int]:
    result: Set[int] = set()
    with path.open(encoding="utf-8", newline="") as source:
        for row in csv.DictReader(source, delimiter="\t"):
            result.add(int(row["voice_id"]))
    if not result:
        raise FormatError("voice catalog is empty: {}".format(path))
    if result != set(range(max(result) + 1)):
        raise FormatError("voice catalog IDs are not contiguous from zero")
    return result


def element_int(element: ET.Element, path: str) -> int:
    value = element.findtext(path)
    if value is None:
        raise FormatError("missing integer element {}".format(path))
    return int(value)


def scene_id(bank: str, name: str) -> str:
    return "lp2:{}:{}".format(bank, name)


def object_id(scene: str, index: int) -> str:
    return "{}:object:{:04d}".format(scene, index)


def text_id(obj: str, index: int) -> str:
    return "{}:text:{:03d}".format(obj, index)


def data_record_id(obj: str, index: int) -> str:
    return "{}:record:{:03d}".format(obj, index)


def value_id(record: str, index: int) -> str:
    return "{}:value:{:02d}".format(record, index)


def voice_wav_path(voice: int) -> str:
    group_start = (voice // 1000) * 1000
    return "audio/voice/wav/{:06d}-{:06d}/voice_{:06d}.wav".format(
        group_start, group_start + 999, voice
    )


def require_exact_children(element: ET.Element, names: Sequence[str], label: str) -> None:
    actual = [child.tag for child in element]
    if actual != list(names):
        raise FormatError("{} children are {!r}, expected {!r}".format(label, actual, list(names)))


def build_scene(
    xml_path: Path,
    dialogue_root: Path,
    script_root: Path,
    voice_ids: Set[int],
    raw_dialogue_roots: Sequence[Path] = (),
) -> Tuple[dict, Counter[str]]:
    bank = xml_path.parent.name
    name = xml_path.stem
    sid = scene_id(bank, name)
    root = ET.parse(xml_path).getroot()
    if root.tag != "DBIN2":
        raise FormatError("not a DBIN2 XML document: {}".format(xml_path))
    require_exact_children(root, ["Entries"], str(xml_path))
    entries_element = root.find("./Entries")
    if entries_element is None:
        raise FormatError("DBIN2 has no Entries: {}".format(xml_path))
    entries = entries_element.findall("./Entry")
    declared_count = int(root.attrib["Unknown"])
    if declared_count != len(entries):
        raise FormatError(
            "DBIN2 declared {} entries but has {}: {}".format(
                declared_count, len(entries), xml_path
            )
        )

    raw_source = None
    if raw_dialogue_roots:
        candidates = [directory / bank / (name + ".dbin2") for directory in raw_dialogue_roots]
        for candidate in candidates:
            if not candidate.is_file():
                continue
            decoded = DbinFile.read(candidate)
            try:
                decoded.verify_xml(root)
            except FormatError:
                continue
            raw_source = decoded
            break
        if raw_source is None:
            raise FormatError("No raw DBIN2 matches this XML: {}".format(xml_path))

    sbin_path = script_root / bank / "{}.sbin2".format(name)
    container = Sbn2File.read(sbin_path) if sbin_path.is_file() else None
    if container is not None and len(container.objects) != len(entries):
        raise FormatError(
            "SBN2/DBIN2 object count mismatch {} vs {}: {}".format(
                len(container.objects), len(entries), xml_path
            )
        )
    if container is None and not (bank == "script" and name == "t977"):
        raise FormatError("DBIN2 has no paired SBN2: {}".format(xml_path))

    stats: Counter[str] = Counter()
    stats["scenes"] = 1
    stats["paired_scenes" if container is not None else "unpaired_scenes"] = 1
    objects = []
    for entry_index, entry in enumerate(entries):
        if set(entry.attrib) != {"Unknown0", "Unknown1"}:
            raise FormatError("unexpected DBIN2 Entry attributes: {}".format(xml_path))
        sdls = entry.findall("./SDL2")
        if len(sdls) != 1:
            raise FormatError("DBIN2 Entry does not contain exactly one SDL2: {}".format(xml_path))
        sdl = sdls[0]
        require_exact_children(sdl, ["Unknown", "Dialogs"], str(xml_path))
        unknown = sdl.find("./Unknown")
        dialogs_element = sdl.find("./Dialogs")
        if unknown is None or dialogs_element is None:
            raise FormatError("SDL2 is missing Unknown/Dialogs: {}".format(xml_path))

        oid = object_id(sid, entry_index)
        dialogs = [dialog.text or "" for dialog in dialogs_element.findall("./Dialog")]
        texts = [
            {"id": text_id(oid, index), "index": index, "value": value}
            for index, value in enumerate(dialogs)
        ]
        if raw_source is not None:
            for text, raw in zip(texts, raw_source.objects[entry_index].texts):
                text.update(native_utf8_base64=base64.b64encode(raw.encoded).decode("ascii"),
                            native_utf8_byte_length=len(raw.encoded), native_sdl_offset=raw.offset)
        records = []
        for record_index, record in enumerate(unknown.findall("./Entry")):
            require_exact_children(record, ["Values", "Value0", "Value1"], str(xml_path))
            rid = data_record_id(oid, record_index)
            raw_value0 = element_int(record, "./Value0")
            raw_value1 = element_int(record, "./Value1")
            record_type = raw_value0 >> 14
            primary_text_index = raw_value0 & 0x3FFF
            if not 0 <= primary_text_index < len(dialogs):
                raise FormatError(
                    "record primary text index {} is outside {} texts: {}".format(
                        primary_text_index, len(dialogs), rid
                    )
                )

            normalized = {
                "id": rid,
                "index": record_index,
                "record_type": record_type,
                "raw_value0": raw_value0,
                "raw_value1": raw_value1,
                "values": [],
            }
            if record_type == 9:
                dialogue_index = raw_value1 >> 16
                if not 0 <= dialogue_index < len(dialogs):
                    raise FormatError(
                        "dialogue index {} is outside {} texts: {}".format(
                            dialogue_index, len(dialogs), rid
                        )
                    )
                normalized.update(
                    {
                        "kind": "dialogue",
                        "kind_evidence": "verified_by_complete_corpus_and_voice_mapping",
                        "speaker_text_id": text_id(oid, primary_text_index),
                        "speaker_text_index": primary_text_index,
                        "dialogue_text_id": text_id(oid, dialogue_index),
                        "dialogue_text_index": dialogue_index,
                        "dialogue_flags": raw_value1 & 0xFFFF,
                    }
                )
                stats["dialogue_records"] += 1
            elif record_type == 4:
                normalized.update(
                    {
                        "kind": "choice_option",
                        "kind_evidence": "high-confidence_from_text_and_link_patterns",
                        "option_text_id": text_id(oid, primary_text_index),
                        "option_text_index": primary_text_index,
                        "raw_next_or_flags": raw_value1,
                        "next_token_type_candidate": raw_value1 >> 14,
                        "next_text_index_candidate": raw_value1 & 0x3FFF,
                    }
                )
                stats["choice_option_records"] += 1
            else:
                raise FormatError("unexpected DBIN2 record type {}: {}".format(record_type, rid))

            values_element = record.find("./Values")
            assert values_element is not None
            for item_index, item in enumerate(values_element.findall("./Entry")):
                require_exact_children(item, ["Value0", "Value1"], str(xml_path))
                first = element_int(item, "./Value0")
                second = element_int(item, "./Value1")
                normalized_value = {
                    "id": value_id(rid, item_index),
                    "index": item_index,
                    "raw_value0": first,
                    "raw_value1": second,
                }
                if first in voice_ids:
                    normalized_value["voice"] = {
                        "voice_id": first,
                        "timing_value": second,
                        "wav": voice_wav_path(first),
                        "evidence": "direct_valid_siren_id",
                    }
                    stats["voice_references"] += 1
                else:
                    normalized_value["voice"] = None
                    stats["non_voice_value_pairs"] += 1
                normalized["values"].append(normalized_value)
                stats["value_pairs"] += 1
            records.append(normalized)
            stats["records"] += 1

        scenario = None
        if container is not None:
            sob2 = container.objects[entry_index]
            scenario = {
                "container": "scripts/{}/{}.sbin2".format(bank, name),
                "object_index": entry_index,
                "scenario_ir_object_id": oid,
                "entry_selectors": [entry.selector for entry in sob2.entry_points],
                "instruction_count": len(sob2.instructions),
            }
        objects.append(
            {
                "id": oid,
                "index": entry_index,
                "dbin_unknown0": int(entry.attrib["Unknown0"]),
                "dbin_unknown1": int(entry.attrib["Unknown1"]),
                "sdl_key": int(sdl.attrib["Key"]),
                "scenario": scenario,
                "texts": texts,
                "records": records,
            }
        )
        stats["objects"] += 1
        stats["paired_objects" if scenario is not None else "unpaired_objects"] += 1
        stats["texts"] += len(texts)

    scene = {
        "schema": SCHEMA,
        "id": sid,
        "bank": bank,
        "name": name,
        "pairing_status": "paired" if container is not None else "unpaired_data_only",
        "source": {
            "dbin_xml": str(xml_path.relative_to(dialogue_root.parent.parent)),
            "dbin_xml_sha256": sha256_bytes(xml_path.read_bytes()),
            "sbin2": None
            if container is None
            else "scripts/{}/{}.sbin2".format(bank, name),
        },
        "dbin_key": int(root.attrib["Key"]),
        "dbin_declared_entry_count": declared_count,
        "objects": objects,
    }
    if raw_source is not None:
        scene["source"]["dbin_binary_sha256"] = raw_source.sha256
        scene["source"]["dbin_binary_format"] = "DBN2/SDL2"
    return scene, stats


def scene_paths(dialogue_root: Path) -> List[Path]:
    paths = sorted(dialogue_root.rglob("*.xml"), key=lambda path: (path.parent.name, path.stem))
    if not paths:
        raise FormatError("no DBIN2 XML files under {}".format(dialogue_root))
    return paths


def build_schema_document(totals: Counter[str], voice_count: int) -> dict:
    return {
        "schema": SCHEMA_DOCUMENT,
        "scene_schema": SCHEMA,
        "pack": {
            "magic_ascii": PACK_MAGIC.decode("ascii"),
            "version": PACK_VERSION,
            "header": "<4s magic, u32le version, u32le scene_count>",
            "record": "<u32le compressed length, u32le JSON length, zlib payload>",
            "compression": "each scene is an independent zlib stream",
            "random_access": "index offset points directly to one compressed scene payload",
        },
        "stable_ids": {
            "scene": "lp2:{bank}:{file_stem}",
            "object": "{scene_id}:object:{source_entry_index:04d}",
            "text": "{object_id}:text:{source_dialog_index:03d}",
            "record": "{object_id}:record:{source_record_index:03d}",
            "value": "{record_id}:value:{source_value_index:02d}",
            "stability": "IDs are source-order identities and stable for this CCI/version",
        },
        "record_contract": {
            "type_9": {
                "kind": "dialogue",
                "primary_text": "raw_value0 & 0x3fff is speaker text index",
                "dialogue_text": "raw_value1 >> 16",
                "flags": "raw_value1 & 0xffff",
                "evidence": "verified across all {} type-9 records in this build".format(
                    totals["dialogue_records"]
                ),
            },
            "type_4": {
                "kind": "choice_option",
                "option_text": "raw_value0 & 0x3fff",
                "link": "raw_value1 preserved; grouping/final-link semantics not frozen",
                "evidence": "high-confidence across all {} type-4 records in this build".format(
                    totals["choice_option_records"]
                ),
            },
            "value_pair": {
                "raw": "Value0/Value1 are always preserved",
                "voice": "when Value0 is a valid Siren ID, expose voice_id/timing/WAV reference",
            },
        },
        "totals": dict(sorted(totals.items())),
        "voice_catalog_count": voice_count,
        "invariants": {
            "all_source_xml_files_use_one_tree_shape": True,
            "root_declared_count_equals_entry_count": True,
            "every_entry_contains_exactly_one_sdl2": True,
            "all_paired_sbin2_dbin2_object_counts_match": True,
            "only_script_t977_is_unpaired": True,
            "all_type_9_dialogue_references_are_in_bounds": True,
            "all_type_4_option_text_references_are_in_bounds": True,
            "all_source_numeric_fields_and_strings_are_preserved": True,
        },
    }


def build_outputs(
    dialogue_root: Path,
    script_root: Path,
    voice_catalog: Path,
    output_dir: Path,
    raw_dialogue_roots: Sequence[Path] = (),
) -> dict:
    voice_ids = read_voice_ids(voice_catalog)
    paths = scene_paths(dialogue_root)
    output_dir.mkdir(parents=True, exist_ok=True)
    pack_path = output_dir / "loveplus_scene_data_v1.pack"
    index_entries = []
    totals: Counter[str] = Counter()
    sample_scene = None

    with pack_path.open("wb") as pack:
        pack.write(PACK_HEADER.pack(PACK_MAGIC, PACK_VERSION, len(paths)))
        for xml_path in paths:
            scene, scene_stats = build_scene(
                xml_path, dialogue_root, script_root, voice_ids, raw_dialogue_roots
            )
            totals.update(scene_stats)
            payload = canonical_bytes(scene)
            compressed = zlib.compress(payload, level=9)
            pack.write(RECORD_HEADER.pack(len(compressed), len(payload)))
            offset = pack.tell()
            pack.write(compressed)
            index_entries.append(
                {
                    "scene_id": scene["id"],
                    "bank": scene["bank"],
                    "name": scene["name"],
                    "pairing_status": scene["pairing_status"],
                    "object_count": len(scene["objects"]),
                    "offset": offset,
                    "length": len(compressed),
                    "uncompressed_length": len(payload),
                    "sha256": sha256_bytes(payload),
                }
            )
            if sample_scene is None and scene["objects"]:
                sample_scene = scene
            if scene["id"] == "lp2:NLP_01:a035":
                sample_scene = scene

    index = {
        "schema": INDEX_SCHEMA,
        "pack": pack_path.name,
        "pack_sha256": sha256_bytes(pack_path.read_bytes()),
        "scene_count": len(index_entries),
        "entries": index_entries,
    }
    schema = build_schema_document(totals, len(voice_ids))
    (output_dir / "scene_data_index_v1.json").write_text(
        json.dumps(index, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
        encoding="utf-8",
    )
    (output_dir / "scene_data_schema_v1.json").write_text(
        json.dumps(schema, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
        encoding="utf-8",
    )

    if sample_scene is None:
        raise FormatError("no SceneData scene with objects was found")
    sample_object_index = 12 if sample_scene["id"] == "lp2:NLP_01:a035" else 0
    sample_object = sample_scene["objects"][sample_object_index]
    sample = {
        "schema": "loveplus-scene-data-sample-v1",
        "scene_id": sample_scene["id"],
        "object": sample_object,
    }
    sample_name = "{}_{}_object{}.scene.json".format(
        sample_scene["bank"], sample_scene["name"], sample_object_index
    )
    sample_path = output_dir / "samples" / sample_name
    sample_path.parent.mkdir(parents=True, exist_ok=True)
    sample_path.write_text(
        json.dumps(sample, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
        encoding="utf-8",
    )
    return {"schema": schema, "index": index, "pack": pack_path}


def read_pack_record(pack, entry: dict, expected_offset: int) -> Tuple[dict, int]:
    header = pack.read(RECORD_HEADER.size)
    if len(header) != RECORD_HEADER.size:
        raise FormatError("truncated SceneData record header")
    length, uncompressed_length = RECORD_HEADER.unpack(header)
    payload_offset = pack.tell()
    if payload_offset != expected_offset or payload_offset != int(entry["offset"]):
        raise FormatError("SceneData index offset mismatch for {}".format(entry["scene_id"]))
    if length != int(entry["length"]):
        raise FormatError("SceneData index length mismatch for {}".format(entry["scene_id"]))
    if uncompressed_length != int(entry["uncompressed_length"]):
        raise FormatError("SceneData uncompressed length mismatch for {}".format(entry["scene_id"]))
    compressed = pack.read(length)
    if len(compressed) != length:
        raise FormatError("truncated SceneData payload for {}".format(entry["scene_id"]))
    try:
        payload = zlib.decompress(compressed)
    except zlib.error as exception:
        raise FormatError("invalid SceneData zlib payload for {}".format(entry["scene_id"])) from exception
    if len(payload) != uncompressed_length:
        raise FormatError("SceneData decompressed length mismatch for {}".format(entry["scene_id"]))
    if sha256_bytes(payload) != entry["sha256"]:
        raise FormatError("SceneData payload checksum mismatch for {}".format(entry["scene_id"]))
    return json.loads(payload), pack.tell()


def validate_outputs(schema_path: Path, index_path: Path, pack_path: Path) -> dict:
    schema = json.loads(schema_path.read_text(encoding="utf-8"))
    index = json.loads(index_path.read_text(encoding="utf-8"))
    if schema.get("schema") != SCHEMA_DOCUMENT:
        raise FormatError("unsupported SceneData schema document")
    if index.get("schema") != INDEX_SCHEMA:
        raise FormatError("unsupported SceneData index")
    if sha256_bytes(pack_path.read_bytes()) != index.get("pack_sha256"):
        raise FormatError("SceneData pack checksum mismatch")
    entries = index.get("entries", [])
    if len(entries) != int(index.get("scene_count", -1)):
        raise FormatError("SceneData index count mismatch")

    totals: Counter[str] = Counter()
    seen_scene_ids = set()
    with pack_path.open("rb") as pack:
        header = pack.read(PACK_HEADER.size)
        if len(header) != PACK_HEADER.size:
            raise FormatError("truncated SceneData pack header")
        magic, version, count = PACK_HEADER.unpack(header)
        if magic != PACK_MAGIC or version != PACK_VERSION or count != len(entries):
            raise FormatError("invalid SceneData pack header")
        next_position = PACK_HEADER.size
        for entry in entries:
            if pack.tell() != next_position:
                raise FormatError("SceneData records are not contiguous")
            scene, next_position = read_pack_record(
                pack, entry, next_position + RECORD_HEADER.size
            )
            sid = scene.get("id")
            if sid != entry.get("scene_id") or sid in seen_scene_ids:
                raise FormatError("duplicate or mismatched SceneData scene ID")
            seen_scene_ids.add(sid)
            if scene.get("schema") != SCHEMA:
                raise FormatError("unexpected scene payload schema")
            totals["scenes"] += 1
            paired = scene.get("pairing_status") == "paired"
            totals["paired_scenes" if paired else "unpaired_scenes"] += 1
            for object_index, obj in enumerate(scene["objects"]):
                expected_oid = object_id(sid, object_index)
                if obj.get("id") != expected_oid or int(obj.get("index", -1)) != object_index:
                    raise FormatError("SceneData object identity mismatch")
                scenario = obj.get("scenario")
                totals["objects"] += 1
                totals["paired_objects" if scenario is not None else "unpaired_objects"] += 1
                texts = obj["texts"]
                totals["texts"] += len(texts)
                for text_index, text in enumerate(texts):
                    validate_native_text(text)
                    if text.get("id") != text_id(expected_oid, text_index):
                        raise FormatError("SceneData text identity mismatch")
                for record_index, record in enumerate(obj["records"]):
                    rid = data_record_id(expected_oid, record_index)
                    if record.get("id") != rid:
                        raise FormatError("SceneData record identity mismatch")
                    kind = record.get("kind")
                    if kind == "dialogue":
                        totals["dialogue_records"] += 1
                        for key in ("speaker_text_index", "dialogue_text_index"):
                            if not 0 <= int(record[key]) < len(texts):
                                raise FormatError("SceneData dialogue reference is out of bounds")
                    elif kind == "choice_option":
                        totals["choice_option_records"] += 1
                        if not 0 <= int(record["option_text_index"]) < len(texts):
                            raise FormatError("SceneData choice reference is out of bounds")
                    else:
                        raise FormatError("unknown SceneData record kind")
                    totals["records"] += 1
                    for item_index, item in enumerate(record["values"]):
                        if item.get("id") != value_id(rid, item_index):
                            raise FormatError("SceneData value identity mismatch")
                        totals["value_pairs"] += 1
                        if item.get("voice") is None:
                            totals["non_voice_value_pairs"] += 1
                        else:
                            totals["voice_references"] += 1
        if pack.read(1):
            raise FormatError("SceneData pack has trailing bytes")

    expected_totals = schema.get("totals")
    actual_totals = dict(sorted(totals.items()))
    if actual_totals != expected_totals:
        raise FormatError(
            "SceneData totals mismatch: actual {!r}, expected {!r}".format(
                actual_totals, expected_totals
            )
        )
    return {
        "schema": VALIDATION_SCHEMA,
        "scene_schema": schema["scene_schema"],
        "pack_sha256": index["pack_sha256"],
        "totals": actual_totals,
        "invariants": {
            "pack_header_and_record_boundaries_are_valid": True,
            "index_offsets_lengths_and_hashes_match": True,
            "scene_object_text_record_and_value_ids_are_unique_and_stable": True,
            "dialogue_and_choice_text_references_are_in_bounds": True,
            "pack_totals_match_source_build_totals": True,
            "no_xml_is_required_at_runtime": True,
        },
    }


def extract_scene(index_path: Path, pack_path: Path, requested_scene_id: str) -> dict:
    index = json.loads(index_path.read_text(encoding="utf-8"))
    entry = next(
        (item for item in index["entries"] if item["scene_id"] == requested_scene_id),
        None,
    )
    if entry is None:
        raise FormatError("scene ID is not in index: {}".format(requested_scene_id))
    with pack_path.open("rb") as pack:
        pack.seek(int(entry["offset"]) - RECORD_HEADER.size)
        scene, _ = read_pack_record(pack, entry, int(entry["offset"]))
    return scene


def build_command(args: argparse.Namespace) -> int:
    outputs = build_outputs(
        args.dialogue_root, args.script_root, args.voice_catalog, args.output_dir,
        args.raw_dialogue_root
    )
    validation = validate_outputs(
        args.output_dir / "scene_data_schema_v1.json",
        args.output_dir / "scene_data_index_v1.json",
        outputs["pack"],
    )
    validation_path = args.output_dir / "scene_data_validation_v1.json"
    validation_path.write_text(
        json.dumps(validation, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
        encoding="utf-8",
    )
    print(
        "built SceneData for {} scenes, {} objects, {} texts, {} records".format(
            validation["totals"]["scenes"],
            validation["totals"]["objects"],
            validation["totals"]["texts"],
            validation["totals"]["records"],
        )
    )
    return 0


def validate_command(args: argparse.Namespace) -> int:
    report = validate_outputs(args.schema, args.index, args.pack)
    text = json.dumps(report, ensure_ascii=False, indent=2, sort_keys=True) + "\n"
    if args.output is None:
        sys.stdout.write(text)
    else:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(text, encoding="utf-8")
        print("validated SceneData pack for {} scenes".format(report["totals"]["scenes"]))
    return 0


def extract_command(args: argparse.Namespace) -> int:
    scene = extract_scene(args.index, args.pack, args.scene_id)
    if args.object is not None:
        if not 0 <= args.object < len(scene["objects"]):
            raise FormatError("object index is outside the scene")
        scene = {
            "schema": "loveplus-scene-data-extract-v1",
            "scene_id": scene["id"],
            "object": scene["objects"][args.object],
        }
    text = json.dumps(scene, ensure_ascii=False, indent=2, sort_keys=True) + "\n"
    if args.output is None:
        sys.stdout.write(text)
    else:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(text, encoding="utf-8")
    return 0


def build_argument_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    build = subparsers.add_parser("build", help="compile all DBIN2 XML into SceneData")
    build.add_argument("--dialogue-root", required=True, type=Path)
    build.add_argument("--script-root", required=True, type=Path)
    build.add_argument("--voice-catalog", required=True, type=Path)
    build.add_argument("--output-dir", required=True, type=Path)
    build.add_argument("--raw-dialogue-root", action="append", default=[], type=Path,
                       help="Ordered raw DBIN2 roots; require a complete XML match before attaching UTF-8 byte metadata")
    build.set_defaults(handler=build_command)

    validate = subparsers.add_parser("validate", help="validate an existing SceneData pack")
    validate.add_argument("--schema", required=True, type=Path)
    validate.add_argument("--index", required=True, type=Path)
    validate.add_argument("--pack", required=True, type=Path)
    validate.add_argument("--output", "-o", type=Path)
    validate.set_defaults(handler=validate_command)

    extract = subparsers.add_parser("extract", help="random-access one scene or object")
    extract.add_argument("--index", required=True, type=Path)
    extract.add_argument("--pack", required=True, type=Path)
    extract.add_argument("--scene-id", required=True)
    extract.add_argument("--object", type=int)
    extract.add_argument("--output", "-o", type=Path)
    extract.set_defaults(handler=extract_command)
    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_argument_parser()
    args = parser.parse_args(argv)
    try:
        return args.handler(args)
    except (FormatError, FileNotFoundError, OSError, ET.ParseError, ValueError) as exception:
        parser.exit(2, "error: {}\n".format(exception))


if __name__ == "__main__":
    raise SystemExit(main())
