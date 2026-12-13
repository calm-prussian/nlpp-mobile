import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
TOOL = ROOT / "tools" / "LovePlusDialogueMarkupCatalog.py"
OUTPUT = ROOT / "resource/text/dialogue_markup_catalog_v1.json"


class DialogueMarkupCatalogTests(unittest.TestCase):
    def test_corpus_inventory_and_profile_contract(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "catalog.json"
            subprocess.run(
                [sys.executable, str(TOOL), "build", "--output", str(output)],
                cwd=ROOT,
                check=True,
                capture_output=True,
                text=True,
            )
            document = json.loads(output.read_text(encoding="utf-8"))
        self.assertEqual(document["schema"], "loveplus-dialogue-markup-catalog-v1")
        self.assertEqual(document["xml_files"], 1645)
        self.assertEqual(document["dialogue_texts"], 509148)
        self.assertEqual(document["token_occurrences"], 29681)
        self.assertEqual(document["unique_tokens"], 42)
        rows = {row["token"]: row for row in document["tokens"]}
        self.assertEqual(rows["主人公＊"]["runtime_semantic"], "player_called_name")
        self.assertEqual(rows["苗字"]["runtime_semantic"], "player_family_name")
        self.assertEqual(rows["名前"]["runtime_semantic"], "player_given_name")
        self.assertEqual(rows["デート場所"]["runtime_semantic"], "unresolved")
        glyphs = {row["marker"]: row for row in document["glyph_markers"]}
        self.assertEqual(glyphs["●"]["count"], 8656)
        self.assertEqual(glyphs["▼"]["count"], 2951)
        self.assertEqual(glyphs["○"]["count"], 342074)

    def test_checked_catalog_is_reproducible(self) -> None:
        subprocess.run(
            [sys.executable, str(TOOL), "validate", str(OUTPUT)],
            cwd=ROOT,
            check=True,
            capture_output=True,
            text=True,
        )


if __name__ == "__main__":
    unittest.main()
