import json
import math
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / "tools"
sys.path.insert(0, str(TOOLS))

from LovePlusAnimationRuntime import (  # noqa: E402
    AnimationPack,
    apply_numeric_contributions,
)
from LovePlusManmParser import ManmFile  # noqa: E402
from LovePlusMotParser import MotFile  # noqa: E402


RUNTIME_TOOL = TOOLS / "LovePlusAnimationRuntime.py"
PACK = ROOT / "resource" / "animations" / "runtime" / "loveplus_animations.lpap"
MANIFEST = (
    ROOT
    / "resource"
    / "animations"
    / "runtime"
    / "characters"
    / "manaka.animation-manifest.json"
)
STATE = (
    ROOT
    / "resource"
    / "animations"
    / "runtime"
    / "samples"
    / "manaka_layered_state.json"
)
MODEL_ROOT = ROOT / "resource" / "models" / "source_packages"
FULL_SKELETON = MODEL_ROOT / "Package_04077" / "m_body_00.bone"


class AnimationRuntimeTests(unittest.TestCase):
    def test_lpap_payloads_decode_directly_from_memory(self) -> None:
        pack = AnimationPack(PACK)
        mot_id = "mot:Package_02829/m_08130_00.mot"
        manm_id = "manm:Package_00236/m_head_01.manm"

        mot_entry, mot_payload = pack.read_payload(mot_id)
        mot = MotFile.from_bytes(mot_payload, Path(mot_entry["source_relative_path"]))
        self.assertEqual(mot.frame_count, 141)
        self.assertEqual(len(mot.tracks), 60)

        manm_entry, manm_payload = pack.read_payload(manm_id)
        manm = ManmFile.from_bytes(manm_payload, Path(manm_entry["source_relative_path"]))
        self.assertEqual(manm.duration_frames, 60)
        self.assertEqual(manm.track_count, 2)

    def test_layer_blend_uses_residual_weight_and_shortest_rotation_path(self) -> None:
        self.assertAlmostEqual(
            apply_numeric_contributions(10.0, [(0.25, 30.0), (0.25, 50.0)], False),
            25.0,
        )
        source = math.radians(179.0)
        target = math.radians(-179.0)
        blended = apply_numeric_contributions(source, [(0.5, target)], True)
        self.assertAlmostEqual(math.degrees(blended), 180.0, places=5)

    def test_manifests_expose_runtime_attachment_channels_without_fake_bones(self) -> None:
        manifest = json.loads(MANIFEST.read_text())
        self.assertEqual(manifest["clip_count"], 2040)
        self.assertEqual(manifest["deferred_clip_count"], 0)
        self.assertEqual(manifest["auxiliary_channel_clip_count"], 71)
        self.assertEqual(
            manifest["auxiliary_channel_clip_counts_by_layer"],
            {"body": 70, "upper_body": 1},
        )
        auxiliary_ids = {
            bone_id
            for values in manifest["auxiliary_channel_ids_by_clip"].values()
            for bone_id in values
        }
        self.assertEqual(len(auxiliary_ids), 26)

    def test_runtime_evaluates_character_and_auxiliary_tracks_side_by_side(self) -> None:
        state = {
            "schema": "loveplus-animation-state-v1",
            "character": "manaka",
            "layers": {
                "body": [
                    {
                        "clip": "mot:Package_03092/m_31024_00.mot",
                        "frame": 0,
                        "weight": 1,
                        "loop": False,
                    }
                ]
            },
        }
        with tempfile.TemporaryDirectory() as temporary_directory:
            state_path = Path(temporary_directory) / "state.json"
            output = Path(temporary_directory) / "pose.json"
            state_path.write_text(json.dumps(state), encoding="utf-8")
            subprocess.run(
                [
                    sys.executable,
                    str(RUNTIME_TOOL),
                    "sample",
                    str(MANIFEST),
                    "--model-root",
                    str(MODEL_ROOT),
                    "--skeleton",
                    str(FULL_SKELETON),
                    "--state",
                    str(state_path),
                    "--output",
                    str(output),
                ],
                cwd=ROOT,
                check=True,
                capture_output=True,
                text=True,
            )
            pose = json.loads(output.read_text())

        self.assertGreater(pose["animated_bone_count"], 0)
        self.assertEqual(
            [row["runtime_channel_id"] for row in pose["auxiliary_channels"]],
            [955, 956],
        )
        self.assertTrue(all(
            row["parent_and_bind_transform_status"] == "not_encoded_and_unknown"
            for row in pose["auxiliary_channels"]
        ))

    def test_cli_evaluates_all_nine_layers_on_complete_manaka_skeleton(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            output = Path(temporary_directory) / "pose.json"
            subprocess.run(
                [
                    sys.executable,
                    str(RUNTIME_TOOL),
                    "sample",
                    str(MANIFEST),
                    "--model-root",
                    str(MODEL_ROOT),
                    "--skeleton",
                    str(FULL_SKELETON),
                    "--state",
                    str(STATE),
                    "--output",
                    str(output),
                ],
                cwd=ROOT,
                check=True,
                capture_output=True,
                text=True,
            )
            pose = json.loads(output.read_text())

        self.assertEqual(pose["schema"], "loveplus-layered-pose-v1")
        self.assertEqual(pose["bone_count"], 254)
        self.assertEqual(len(pose["evaluated_layers"]), 9)
        self.assertEqual(len(pose["material_parameters"]), 2)
        self.assertGreater(pose["animated_bone_count"], 100)
        for bone in pose["bones"]:
            quaternion = bone["transform"]["collada_gltf_quaternion_xyzw"]
            self.assertAlmostEqual(sum(value * value for value in quaternion), 1.0, places=5)


if __name__ == "__main__":
    unittest.main()
