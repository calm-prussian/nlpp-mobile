import importlib.util
import json
import sys
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / "tools"
TOOL = TOOLS / "LovePlusSceneData.py"
SCRIPT_ROOT = ROOT / "extracted" / "partition0" / "romfs" / "script" / "bin"
DIALOGUE_ROOT = ROOT / "resource" / "text" / "dialogue"
RESOURCE = ROOT / "resource" / "scripts" / "scene_data"
SCHEMA = RESOURCE / "scene_data_schema_v1.json"
INDEX = RESOURCE / "scene_data_index_v1.json"
PACK = RESOURCE / "loveplus_scene_data_v1.pack"
VALIDATION = RESOURCE / "scene_data_validation_v1.json"


sys.path.insert(0, str(TOOLS))
spec = importlib.util.spec_from_file_location("loveplus_scene_data", TOOL)
assert spec is not None and spec.loader is not None
module = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = module
spec.loader.exec_module(module)


class SceneDataTests(unittest.TestCase):
    def test_generated_schema_covers_complete_dbin2_corpus(self) -> None:
        schema = json.loads(SCHEMA.read_text())
        totals = schema["totals"]
        self.assertEqual(schema["schema"], "loveplus-scene-data-schema-v1")
        self.assertEqual(totals["scenes"], 1645)
        self.assertEqual(totals["paired_scenes"], 1644)
        self.assertEqual(totals["unpaired_scenes"], 1)
        self.assertEqual(totals["objects"], 118520)
        self.assertEqual(totals["paired_objects"], 118518)
        self.assertEqual(totals["texts"], 509148)
        self.assertEqual(totals["records"], 363470)
        self.assertEqual(totals["dialogue_records"], 348789)
        self.assertEqual(totals["choice_option_records"], 14681)
        self.assertEqual(totals["value_pairs"], 222596)
        self.assertEqual(totals["voice_references"], 217191)
        self.assertTrue(all(schema["invariants"].values()))

    def test_validates_pack_index_hashes_ids_and_references(self) -> None:
        report = module.validate_outputs(SCHEMA, INDEX, PACK)
        stored = json.loads(VALIDATION.read_text())
        self.assertEqual(report, stored)
        self.assertEqual(report["totals"]["scenes"], 1645)
        self.assertTrue(all(report["invariants"].values()))

    def test_random_access_object_links_text_voice_and_scenario(self) -> None:
        scene = module.extract_scene(INDEX, PACK, "lp2:NLP_01:a035")
        obj = scene["objects"][12]
        self.assertEqual(obj["id"], "lp2:NLP_01:a035:object:0012")
        self.assertEqual(obj["scenario"]["object_index"], 12)
        self.assertEqual(obj["scenario"]["entry_selectors"], [0])
        line = obj["records"][0]
        self.assertEqual(line["kind"], "dialogue")
        self.assertEqual(line["speaker_text_id"], obj["texts"][0]["id"])
        self.assertEqual(line["dialogue_text_id"], obj["texts"][1]["id"])
        voice = line["values"][0]["voice"]
        self.assertEqual(voice["voice_id"], 66456)
        self.assertEqual(
            voice["wav"],
            "audio/voice/wav/066000-066999/voice_066456.wav",
        )


if __name__ == "__main__":
    unittest.main()
