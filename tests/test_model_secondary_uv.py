import json
import struct
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / "tools"

import sys

sys.path.insert(0, str(TOOLS))

from LovePlusGltfExporter import (  # noqa: E402
    GlbBuilder,
    build_materials,
    build_scene,
    read_dae,
)
from LovePlusModelDebugBuild import attach_smes_secondary_texcoords  # noqa: E402
from LovePlusMotParser import BoneFile  # noqa: E402


class ModelSecondaryUvTests(unittest.TestCase):
    def test_dynamic_background_preserves_original_second_uv_set(self) -> None:
        source = (
            ROOT
            / "resource/models/source_packages/Package_00212/bg_move00_b"
        )
        skeleton = BoneFile.read(source.with_suffix(".bone"))
        dae = read_dae(source.with_suffix(".dae"), skeleton, True)

        attached = attach_smes_secondary_texcoords(
            dae, source.with_suffix(".smes"), True
        )

        self.assertEqual(attached, 5)
        material_five = next(
            primitive
            for primitive in dae.primitives
            if primitive.material_id == "material_5_mat_id"
        )
        self.assertEqual(len(material_five.texcoords1), len(material_five.texcoords))
        self.assertTrue(
            any(
                max(abs(a - b) for a, b in zip(first, second)) > 0.1
                for first, second in zip(
                    material_five.texcoords, material_five.texcoords1
                )
            )
        )

        builder = GlbBuilder()
        material_indices, _ = build_materials(builder, dae, "AUTO")
        build_scene(builder, dae, skeleton, material_indices, 0.01)
        mesh = next(
            mesh
            for mesh in builder.document["meshes"]
            if mesh["name"] == material_five.name
        )
        self.assertIn("TEXCOORD_1", mesh["primitives"][0]["attributes"])


if __name__ == "__main__":
    unittest.main()
