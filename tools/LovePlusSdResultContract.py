#!/usr/bin/env python3
"""Recover SD result motions, facial keys and sound cues from the original ROM.

Unlike a physical Package_N directory, a native resource ID indexes img.bin's
resident table and archive-sector map. Empty/non-PACK entries make N+1 invalid
in this region. Never infer a filename from a resource ID's numeric suffix.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import xml.etree.ElementTree as ET

from LovePlusPackageGroupContract import extraction_index, read_c_string
from LovePlusStoryActionContract import EXPECTED_CODE_SHA256
from LovePlusEventSpriteContract import EXPECTED_IMG_SHA256
from LovePlusMotParser import BoneFile, MotFile, sample_pose
from LovePlusGltfExporter import matrix_multiply, transform_matrix

SCHEMA = "loveplus-sd-result-contract-v1"
STATE_TABLE = 0x007cc560
EFFECT_TABLE = 0x007ccb6c
MODEL_UNIT_SCALE = 0.01  # Same game-unit -> metre conversion as the SD GLB exporter.


def evaluation_frames(root, motion_source):
    """Evaluation quad bone shared by the 15 original effect skeletons.

    Preserve the full parent transform: failure effects move their parent too.
    No grade-to-side mapping or mirrored replacement texture is involved.
    """
    path = root / motion_source
    skeleton = BoneFile.read(path.with_suffix(".bone"))
    motion = MotFile.read(path)
    bubble = skeleton.by_id[14316]
    frames = []
    for frame in range(int(motion.frame_count) + 1):
        poses = sample_pose(motion, skeleton, frame)["bones"]
        matrices = {}

        def world(slot):
            if slot not in matrices:
                pose = poses[slot]
                t = pose["transform"]
                local = transform_matrix(t["translation"], t["rotation_euler_radians"], t["scale"])
                parent = pose["parent_slot"]
                matrices[slot] = matrix_multiply(world(parent), local) if parent >= 0 else local
            return matrices[slot]

        matrix = world(bubble.slot)
        frames.append({"position": [matrix[i] * MODEL_UNIT_SCALE for i in (3, 7, 11)],
                       "scale": sum(matrix[i * 4] ** 2 for i in range(3)) ** 0.5})
    return frames


class OriginalArchive:
    def __init__(self, root):
        self.root = root
        self.path = root / "extracted/partition0/romfs/img.bin"
        with self.path.open("rb") as stream:
            digest = hashlib.sha256()
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(block)
            if digest.hexdigest() != EXPECTED_IMG_SHA256:
                raise ValueError("img.bin differs from the verified build")
            stream.seek(0)
            header = struct.unpack("<11I", stream.read(44))
            # FUN_00107604 relocates the tables relative to the resident block.
            self.resident_base = 0x800
            stream.seek(self.resident_base + header[5])
            archive, count, pairs_offset = struct.unpack("<3I", stream.read(12))
            if archive != 0:
                raise ValueError("unsupported archive index")
            stream.seek(self.resident_base + pairs_offset)
            self.sectors = dict(struct.unpack("<2I", stream.read(8)) for _ in range(count))
        offsets, _ = extraction_index(root / "resource/metadata/extraction/nlpunpacker.log")
        self.physical = {offset: package for package, offset in offsets.items()}
        self.packages = {}

    def package(self, native):
        if native in self.packages:
            return self.packages[native]
        offset = (self.sectors[native] + 1) * 0x800
        physical = self.physical[offset]
        with self.path.open("rb") as stream:
            stream.seek(offset)
            header = struct.unpack("<4sBBH6I", stream.read(32))
            magic, version, _, count, offsets_pos, names_pos, data_pos, _, _, _ = header
            if magic != b"PACK" or version != 10 or names_pos < 32 + count * 32:
                raise ValueError(f"invalid PACK at {offset:#x}")
            stream.seek(offset + names_pos)
            names = stream.read(offsets_pos - names_pos)
            indices = struct.unpack(f"<{count}I", stream.read(count * 4))
        result = (physical, [read_c_string(names, i) for i in indices])
        self.packages[native] = result
        return result

    def resolve(self, resource, converted_suffix=None):
        physical, names = self.package(resource >> 16)
        index = (resource & 0xffff) - 1
        if not 0 <= index < len(names):
            raise ValueError(f"invalid descriptor {resource:#x}")
        path = Path("extracted/partition0/romfs/Image") / f"Package_{physical:05d}" / names[index]
        if converted_suffix:
            path = path.with_suffix(converted_suffix)
        if not (self.root / path).is_file():
            raise ValueError(f"missing original converted resource: {path}")
        return path.as_posix()


def build_document(root: Path) -> dict:
    code = (root / "extracted/partition0/exefs/code.bin").read_bytes()
    if hashlib.sha256(code).hexdigest() != EXPECTED_CODE_SHA256:
        raise ValueError("code.bin differs from the verified build")
    archive = OriginalArchive(root)

    def words(address, count):
        return struct.unpack_from(f"<{count}I", code, address - 0x100000)

    def number(address):
        return struct.unpack_from("<f", code, address - 0x100000)[0]

    def face(frame, base, opened, closed):
        row = {"frame": frame}
        for key, resource in (("base", base), ("open", opened), ("closed", closed)):
            source = archive.resolve(resource, ".png")
            row[key + "Source"] = source
            row[key + "Texture"] = f"faces/{resource:08x}.png"
        return row

    results = []
    for heroine in range(3):
        # FUN_00181720 and SD model table distinguish M/R/N (not M/N/R).
        for grade in range(5):
            # FUN_004e3760 switch: grade 0..4 -> SD state 9..5.
            state = 9 - grade
            address = STATE_TABLE + heroine * 0x200 + state * 0x20
            motion, base, opened, closed, facial, effect, cues, cue_count = words(address, 8)
            motion_source = archive.resolve(motion)
            facial_source = archive.resolve(facial, ".yaml.xml")
            faces = [face(0, base, opened, closed)]
            tree = ET.parse(root / facial_source)
            # Original maximum is five facial key records, FUN_0018081c.
            key_nodes = tree.findall("./Parameters/Parameter[@Name='face']/Values/Parameter")
            if not 0 < len(key_nodes) <= 5:
                raise ValueError(f"unexpected facial key count: {facial_source}")
            for node in key_nodes:
                values = {p.attrib["Name"]: int(p.findtext("Value"))
                          for p in node.findall("./Values/Parameter")}
                prefix = facial & 0xffff0000
                key = face(values["frame"], prefix | values["base"],
                           prefix | values["open"], prefix | values["close"])
                if key["frame"] == 0:
                    faces[0] = key
                else:
                    faces.append(key)
            effect_model, effect_motion, material_motion, sound_frame, sound = words(
                EFFECT_TABLE + effect * 20, 5)
            effect_source = archive.resolve(effect_model, ".mdl.xml")
            physical, names = archive.package(effect_model >> 16)
            textures = sorted({name for name in names if "Eva" in name and name.endswith(".texi")})
            # Use the actual TEXI image referenced by the effect MDL, not a
            # stale additional SERI texture-name descriptor in the same PACK.
            effect_xml = (root / effect_source).read_text()
            referenced = [t for t in textures if t.removeprefix("Textures__").removesuffix(".texi") in effect_xml]
            if len(referenced) != 1:
                raise ValueError(f"ambiguous evaluation texture: {effect_source}: {referenced}")
            evaluation_source = str(Path(effect_source).parent / Path(referenced[0]).with_suffix(".png"))
            results.append({
                "heroine": heroine, "grade": grade, "state": state,
                "tableAddress": f"0x{address:08x}", "motionResource": motion,
                "motion": Path(motion_source).stem, "motionSource": motion_source,
                "durationFrames": MotFile.read(root / motion_source).frame_count,
                "loop": False, "facialSource": facial_source, "faces": faces,
                "sounds": [{"frame": f, "selector": s} for f, s in
                           (words(cues + i * 8, 2) for i in range(cue_count))],
                "effectResource": effect_model,
                "effectMotionSource": archive.resolve(effect_motion),
                "evaluationFrames": evaluation_frames(root, archive.resolve(effect_motion)),
                "evaluationPositionUnits": "metres",
                "effectMaterialResource": material_motion,
                "evaluationSource": evaluation_source,
                "evaluationTexture": f"evaluation/{effect}.png",
                "evaluationSoundFrame": sound_frame, "evaluationSound": sound,
            })
    models = []
    for heroine in range(3):
        for summer in (True, False):
            # FriendMode vtable+0x84 -> FUN_004e2a8c. Its date helper
            # FUN_00424140(date,1) returns zero only in season 1 (June-August,
            # FUN_0070d52c). Do not use the different LoverMode outfit resolver.
            selector = (21 if summer else 24) + heroine
            resource = words(0x8a5c30 + selector * 28, 7)[1]
            model_source = archive.resolve(resource, ".mdl.xml")
            base = model_source.removesuffix(".mdl.xml")
            models.append({"heroine": heroine, "selector": selector,
                           "months": [m for m in range(1, 13) if (6 <= m <= 8) == summer],
                           "resource": resource, "source": model_source,
                           "daeSource": base + ".dae", "boneSource": base + ".bone",
                           "model": "models/" + Path(base).name + ".glb"})
    return {
        "schema": SCHEMA, "codeSha256": EXPECTED_CODE_SHA256,
        "imageSha256": EXPECTED_IMG_SHA256,
        # SDCharacterEffect dt conversion literal at 0x002300d0 is frames/ms.
        "framesPerSecond": round(number(0x2300d0) * 1000, 5),
        "heartStartMilliseconds": number(0x4e3c04),
        "meterStartMilliseconds": number(0x4e3c08),
        "finishMilliseconds": number(0x4e3c00),
        "maxDeltaMilliseconds": number(0x4e3bf8),
        "blinkMinimumMilliseconds": number(0x1810a0),
        "blinkRandomMilliseconds": number(0x1810a4),
        "models": models,
        "results": results,
    }


def stage_document(root, document, destination):
    destination.mkdir(parents=True, exist_ok=True)
    for row in document["results"]:
        for face in row["faces"]:
            for key in ("base", "open", "closed"):
                target = destination / face[key + "Texture"]
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(root / face[key + "Source"], target)
        target = destination / row["evaluationTexture"]
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(root / row["evaluationSource"], target)
    (destination / "sd_result_contract.json").write_text(
        json.dumps(document, ensure_ascii=False, indent=2) + "\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--export-models", action="store_true")
    args = parser.parse_args()
    root = args.root.resolve()
    document = build_document(root)
    destination = root / "resource/models/story-results/native"
    stage_document(root, document, destination)
    if args.export_models:
        for model in document["models"]:
            model_path = destination / model["model"]
            model_path.parent.mkdir(parents=True, exist_ok=True)
            report_path = model_path.with_suffix(".report.json")
            rows = [r for r in document["results"] if r["heroine"] == model["heroine"]]
            command = [sys.executable, str(root / "tools/LovePlusGltfExporter.py"),
                       "--dae", str(root / model["daeSource"]),
                       "--bone", str(root / model["boneSource"]),
                       "--mot", str(root / rows[0]["motionSource"]),
                       "--fps", str(document["framesPerSecond"]),
                       "--unit-scale", str(MODEL_UNIT_SCALE),
                       "--allow-partial-animation",
                       "--output", str(model_path),
                       "--report", str(report_path)]
            for row in rows[1:]:
                command.extend(("--additional-mot", str(root / row["motionSource"])))
            subprocess.run(command, check=True, cwd=root)
    print(f"Recovered {len(document['results'])} native SD result selections: {destination}")


if __name__ == "__main__":
    main()
