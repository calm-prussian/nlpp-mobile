"""Font handoff metadata must survive regeneration without breaking Unity references."""
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from tools import LovePlusFonts


class FontMetadataTests(unittest.TestCase):
    def test_regeneration_preserves_existing_guid_and_refreshes_import_settings(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            font = root / "family.ttf"
            meta = root / "family.ttf.meta"
            meta.write_text("fileFormatVersion: 2\nguid: existing-unity-reference\nOldImporter: {}\n")
            with patch.object(LovePlusFonts, "ROOT", root):
                LovePlusFonts.write_meta(font, "TrueTypeFontImporter:\n  includeFontData: 1\n  userData: \n", refresh=True)
            content = meta.read_text()
            self.assertIn("guid: existing-unity-reference\n", content)
            self.assertIn("includeFontData: 1", content)
            self.assertNotIn("OldImporter", content)
            self.assertTrue(all(line == line.rstrip() for line in content.splitlines()))

    def test_regular_handoff_does_not_overwrite_existing_metadata(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            asset = root / "license.txt"
            with patch.object(LovePlusFonts, "ROOT", root):
                LovePlusFonts.write_meta(asset, "TextScriptImporter: {}\n")
                meta = root / "license.txt.meta"
                original = meta.read_bytes()
                LovePlusFonts.write_meta(asset, "UnexpectedReplacement: {}\n")
                self.assertEqual(meta.read_bytes(), original)


if __name__ == "__main__":
    unittest.main()
