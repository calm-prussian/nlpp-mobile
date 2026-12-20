from __future__ import annotations

import json
from pathlib import Path
import unittest

from tools import LovePlusAiWardrobeExport

ROOT = Path(__file__).resolve().parents[1]


class AiWardrobeCatalogTests(unittest.TestCase):
    def test_exported_wardrobe_catalog_is_complete_and_zero_copyright(self) -> None:
        catalog_path = ROOT / "Assets/Resources/LovePlusAiWardrobeCatalog.json"
        self.assertTrue(catalog_path.is_file(), "Expected LovePlusAiWardrobeCatalog.json in Assets/Resources")
        raw = catalog_path.read_text(encoding="utf-8")
        self.assertNotIn("/" + "Users/", raw)
        self.assertNotIn("extracted/", raw)
        self.assertNotIn("C:\\", raw)

        data = json.loads(raw)
        self.assertEqual(data.get("schema"), "loveplus-ai-wardrobe-catalog-v1")
        self.assertEqual(len(data["outfits"]), 3)
        self.assertEqual(len(data["hairstyles"]), 3)
        self.assertGreaterEqual(len(data["hair_colors"]), 10)

        for girl in range(3):
            outfits = data["outfits"][girl]
            hairs = data["hairstyles"][girl]
            self.assertGreater(len(outfits), 100)
            self.assertGreaterEqual(len(hairs), 45)

            categories = {o["category"] for o in outfits}
            self.assertIn("校服", categories)
            self.assertIn("居家睡衣", categories)
            self.assertIn("泳装", categories)

            families = {h["family"] for h in hairs}
            self.assertEqual(families, {0, 1, 2})
            groups = {h["group"] for h in hairs}
            self.assertIn("马尾", groups)
            self.assertIn("双马尾", groups)
            self.assertIn("散发", groups)

    def test_builder_matches_committed_catalog(self) -> None:
        if not LovePlusAiWardrobeExport.FASHION_JSON.is_file():
            self.skipTest("Local unity_fashion_v1.json is not staged")
        rebuilt = LovePlusAiWardrobeExport.build_catalog()
        committed = json.loads((ROOT / "Assets/Resources/LovePlusAiWardrobeCatalog.json").read_text(encoding="utf-8"))
        self.assertEqual(rebuilt, committed)


if __name__ == "__main__":
    unittest.main()
