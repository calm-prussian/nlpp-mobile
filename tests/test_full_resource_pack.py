import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / "tools"
TOOL = TOOLS / "LovePlusFullResourcePack.py"
sys.path.insert(0, str(TOOLS))
spec = importlib.util.spec_from_file_location("loveplus_full_resource_pack", TOOL)
assert spec is not None and spec.loader is not None
module = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = module
spec.loader.exec_module(module)


class FullResourcePackTests(unittest.TestCase):
    def test_builds_deterministic_shards_and_validates_hashes(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "source"
            output = Path(temporary) / "output"
            root.mkdir()
            (root / "a.png").write_bytes(b"abc")
            (root / "b.png").write_bytes(b"defg")
            (root / "ignored.txt").write_text("ignored")

            document = module.build("image", root, [".png"], output, 5)

            self.assertEqual(document["entry_count"], 2)
            self.assertEqual(document["total_bytes"], 7)
            self.assertEqual(len(document["packs"]), 2)
            self.assertEqual([entry["id"] for entry in document["entries"]], ["a.png", "b.png"])
            result = module.validate(output / "index.json", output, deep=True)
            self.assertTrue(result["valid"])
            self.assertEqual(result["pack_count"], 2)

    def test_voice_ids_come_from_filenames(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "source"
            output = Path(temporary) / "output"
            root.mkdir()
            (root / "voice_000123.wav").write_bytes(b"RIFF")

            document = module.build("voice", root, ["wav"], output, 100)

            self.assertEqual(document["entries"][0]["id"], "000123")
            stored = json.loads((output / "index.json").read_text())
            self.assertEqual(stored["kind"], "voice")


if __name__ == "__main__":
    unittest.main()
