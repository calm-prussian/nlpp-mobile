from __future__ import annotations

import copy
import importlib.util
import sys
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location(
    "LovePlusScenarioCatalogValidate",
    ROOT / "tools" / "LovePlusScenarioCatalogValidate.py",
)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC.loader is not None
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class LovePlusScenarioCatalogTests(unittest.TestCase):
    def setUp(self) -> None:
        self.catalog = MODULE.load_object(ROOT / "tools" / "scenario_catalog_m2.json")
        self.content = MODULE.load_object(ROOT / "tools" / "external_content_m2.json")

    def test_m2_catalog_resolves_all_sources_objects_entries_and_scene_data(self) -> None:
        report = MODULE.validate_catalog(ROOT, self.catalog, self.content)

        self.assertTrue(report["valid"])
        self.assertEqual(report["entries"], 7)
        self.assertGreater(report["objects"], 7)
        self.assertGreater(report["nativeCalls"], 0)
        self.assertGreater(report["tokenCalls"], 0)

    def test_duplicate_entry_identity_is_rejected(self) -> None:
        catalog = copy.deepcopy(self.catalog)
        catalog["entries"].append(copy.deepcopy(catalog["entries"][0]))

        with self.assertRaisesRegex(MODULE.CatalogError, "Duplicate scenario entry id"):
            MODULE.validate_catalog(ROOT, catalog, self.content)

    def test_missing_default_object_is_rejected(self) -> None:
        catalog = copy.deepcopy(self.catalog)
        catalog["entries"][0]["defaultObjectIndex"] = 999999

        with self.assertRaisesRegex(MODULE.CatalogError, "has no object"):
            MODULE.validate_catalog(ROOT, catalog, self.content)

    def test_unknown_dependency_file_is_rejected(self) -> None:
        catalog = copy.deepcopy(self.catalog)
        catalog["entries"][0]["dependencies"][0]["fileId"] = "missing"

        with self.assertRaisesRegex(MODULE.CatalogError, "unknown dependency"):
            MODULE.validate_catalog(ROOT, catalog, self.content)


if __name__ == "__main__":
    unittest.main()
