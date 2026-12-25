import tempfile
import unittest
from pathlib import Path
from unittest.mock import Mock

from tools.LovePlusRomRebuild import export_minigame_layouts


class MinigameLayoutsTest(unittest.TestCase):
    def test_layouts_are_preserved_and_separate_from_images(self):
        archive = Mock()
        archive.raw_entries.return_value = [
            ("Scene.l2rg", b"L2RG"), ("Blank.l2rg", b"L2RG"), ("other.l2rg", b"TEXI")
        ]
        archive.read.side_effect = [b"sample", b""]
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.assertEqual(export_minigame_layouts(archive, 115, root), 1)
            target = root / "ui/minigames/Package_00115/Scene.l2rg"
            self.assertEqual(list(root.rglob("*.l2rg")), [target])
            self.assertEqual(target.read_bytes(), b"sample")

    def test_rejects_unsafe_member(self):
        archive = Mock()
        archive.raw_entries.return_value = [("../bad.l2rg", b"L2RG")]
        with tempfile.TemporaryDirectory() as directory, self.assertRaises(ValueError):
            export_minigame_layouts(archive, 115, Path(directory))
        archive.read.assert_not_called()

    def test_twinbee_stage_and_disguised_map_textures_are_exported(self):
        from PIL import Image
        from unittest.mock import patch

        archive = Mock()
        archive.raw_entries.return_value = [
            ("EventTable_Stage1.twbdat", b"DATA"),
            ("stage1.twbpat", b"DATA"),
            ("Map01.twbdat", b"DATA"),
        ]
        archive.read.side_effect = [b"events", b"patterns", b"raw-l2mgtex"]
        fake_img = Image.new("RGBA", (16, 16), (255, 0, 0, 255))
        with tempfile.TemporaryDirectory() as directory, patch(
            "tools.LovePlusRomRebuild.decode_l2mgtex", return_value=fake_img
        ):
            root = Path(directory)
            self.assertEqual(export_minigame_layouts(archive, 135, root), 3)
            pkg = root / "ui/minigames/Package_00135"
            self.assertEqual((pkg / "EventTable_Stage1.twbdat").read_bytes(), b"events")
            self.assertEqual((pkg / "stage1.twbpat").read_bytes(), b"patterns")
            self.assertTrue((pkg / "Map01.png").is_file())
            self.assertEqual((pkg / "Map01.png").read_bytes()[:4], b"\x89PNG")
