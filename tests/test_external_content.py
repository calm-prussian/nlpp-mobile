from __future__ import annotations

import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location(
    "LovePlusExternalContent", ROOT / "tools" / "LovePlusExternalContent.py"
)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC.loader is not None
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


def source_spec() -> dict[str, object]:
    return {
        "schema": "loveplus-content-source-v1",
        "contentVersion": "m1-test",
        "packages": [
            {
                "id": "core",
                "dependencies": [],
                "files": [
                    {
                        "id": "scenario-index",
                        "source": "input/index.json",
                        "path": "scenarios/index.json",
                    },
                    {
                        "id": "opening-script",
                        "source": "input/opening.json",
                        "path": "scenarios/opening.json",
                    },
                ],
            },
            {
                "id": "audio-smoke",
                "dependencies": ["core"],
                "files": [
                    {
                        "id": "bgm-smoke",
                        "source": "input/bgm.ogg",
                        "path": "audio/bgm.ogg",
                    }
                ],
            },
        ],
    }


class LovePlusExternalContentTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "input").mkdir()
        (self.root / "input" / "index.json").write_text(
            '{"scenarios":["opening"]}', encoding="utf-8"
        )
        (self.root / "input" / "opening.json").write_text(
            '{"commands":[]}', encoding="utf-8"
        )
        (self.root / "input" / "bgm.ogg").write_bytes(b"OggS-smoke")
        (self.root / "input" / "images").mkdir()
        (self.root / "input" / "images" / "a.jpg").write_bytes(b"jpeg-a")
        (self.root / "input" / "images" / "ignore.txt").write_text(
            "ignored", encoding="utf-8"
        )
        self.output = self.root / "LovePlusContent" / "v1"

    def tearDown(self) -> None:
        self.temporary.cleanup()

    def build(self) -> dict[str, object]:
        return MODULE.build_content(self.root, self.output, source_spec())

    def test_build_writes_catalog_and_verifiable_files(self) -> None:
        catalog = self.build()

        self.assertEqual(catalog["schema"], "loveplus-external-content-v1")
        self.assertEqual(catalog["runtimeVersion"], 1)
        self.assertEqual(catalog["contentVersion"], "m1-test")
        self.assertTrue((self.output / "scenarios" / "opening.json").is_file())
        self.assertEqual(MODULE.validate_content(self.output)["status"], "available")
        catalog_on_disk = json.loads(
            (self.output / "catalog.json").read_text(encoding="utf-8")
        )
        opening = catalog_on_disk["packages"][0]["files"][1]
        self.assertEqual(opening["size"], len(b'{"commands":[]}'))
        self.assertEqual(len(opening["sha256"]), 64)

    def test_refresh_content_file_updates_only_one_explicit_catalog_row(self) -> None:
        self.build()
        specification = source_spec()
        specification["contentVersion"] = "m1-test-refresh"
        replacement = b'{"commands":["fashion"]}'
        (self.root / "input" / "opening.json").write_bytes(replacement)

        result = MODULE.refresh_content_file(
            self.root,
            self.output,
            specification,
            "core",
            "opening-script",
        )

        self.assertEqual(result["contentVersion"], "m1-test-refresh")
        self.assertEqual(result["size"], len(replacement))
        self.assertEqual(
            (self.output / "scenarios" / "opening.json").read_bytes(),
            replacement,
        )
        catalog = json.loads(
            (self.output / "catalog.json").read_text(encoding="utf-8")
        )
        self.assertEqual(catalog["contentVersion"], "m1-test-refresh")
        self.assertEqual(MODULE.validate_content(self.output)["status"], "available")

    def test_source_tree_expands_matching_files_into_individual_catalog_rows(self) -> None:
        specification = source_spec()
        specification["packages"].append(
            {
                "id": "backgrounds",
                "dependencies": [],
                "trees": [
                    {
                        "idPrefix": "background-",
                        "source": "input/images",
                        "path": "backgrounds/source_jpeg",
                        "pattern": "**/*.jpg",
                    }
                ],
            }
        )

        catalog = MODULE.build_content(self.root, self.output, specification)

        package = next(item for item in catalog["packages"] if item["id"] == "backgrounds")
        self.assertEqual(
            package["files"],
            [
                {
                    "id": "background-a.jpg",
                    "path": "backgrounds/source_jpeg/a.jpg",
                    "size": 6,
                    "sha256": MODULE.sha256_file(
                        self.root / "input" / "images" / "a.jpg"
                    ),
                }
            ],
        )
        self.assertFalse(
            (self.output / "backgrounds" / "source_jpeg" / "ignore.txt").exists()
        )

    def test_empty_or_escaping_source_tree_is_rejected(self) -> None:
        specification = source_spec()
        specification["packages"].append(
            {
                "id": "empty-tree",
                "trees": [
                    {
                        "idPrefix": "empty-",
                        "source": "input/images",
                        "pattern": "**/*.png",
                    }
                ],
            }
        )
        with self.assertRaisesRegex(MODULE.ContentError, "no matching"):
            MODULE.build_content(self.root, self.output, specification)

        specification["packages"][-1]["trees"][0]["pattern"] = "../*.jpg"
        with self.assertRaisesRegex(MODULE.ContentError, "Unsafe"):
            MODULE.build_content(self.root, self.output, specification)

    def test_missing_file_is_reported_with_package_and_logical_id(self) -> None:
        self.build()
        (self.output / "scenarios" / "opening.json").unlink()

        report = MODULE.validate_content(self.output)

        self.assertEqual(report["status"], "unavailable")
        issue = next(item for item in report["files"] if item["status"] == "missing")
        self.assertEqual(issue["packageId"], "core")
        self.assertEqual(issue["fileId"], "opening-script")

    def test_same_size_tamper_is_reported_as_hash_mismatch(self) -> None:
        self.build()
        opening = self.output / "scenarios" / "opening.json"
        opening.write_bytes(b"x" * opening.stat().st_size)

        report = MODULE.validate_content(self.output)

        issue = next(
            item for item in report["files"] if item["fileId"] == "opening-script"
        )
        self.assertEqual(issue["status"], "hash_mismatch")

    def test_unsafe_catalog_path_is_rejected_before_file_access(self) -> None:
        self.build()
        catalog_path = self.output / "catalog.json"
        catalog = json.loads(catalog_path.read_text(encoding="utf-8"))
        catalog["packages"][0]["files"][0]["path"] = "../outside.bin"
        catalog_path.write_text(json.dumps(catalog), encoding="utf-8")

        report = MODULE.validate_content(self.output)

        self.assertEqual(report["status"], "invalid_catalog")
        self.assertIn("unsafe", report["catalogError"].lower())

    def test_runtime_version_mismatch_is_reported_separately(self) -> None:
        self.build()
        catalog_path = self.output / "catalog.json"
        catalog = json.loads(catalog_path.read_text(encoding="utf-8"))
        catalog["runtimeVersion"] = 99
        catalog_path.write_text(json.dumps(catalog), encoding="utf-8")

        report = MODULE.validate_content(self.output)

        self.assertEqual(report["status"], "version_mismatch")
        self.assertIn("runtime version", report["catalogError"].lower())

    def test_unknown_dependency_and_dependency_cycle_are_rejected(self) -> None:
        self.build()
        catalog_path = self.output / "catalog.json"
        catalog = json.loads(catalog_path.read_text(encoding="utf-8"))
        catalog["packages"][0]["dependencies"] = ["missing-package"]
        catalog_path.write_text(json.dumps(catalog), encoding="utf-8")
        self.assertEqual(
            MODULE.validate_content(self.output)["status"], "invalid_catalog"
        )

        catalog["packages"][0]["dependencies"] = ["audio-smoke"]
        catalog_path.write_text(json.dumps(catalog), encoding="utf-8")
        cycle_report = MODULE.validate_content(self.output)
        self.assertEqual(cycle_report["status"], "invalid_catalog")
        self.assertIn("cycle", cycle_report["catalogError"].lower())

    def test_package_order_does_not_change_dependency_availability(self) -> None:
        self.build()
        catalog_path = self.output / "catalog.json"
        catalog = json.loads(catalog_path.read_text(encoding="utf-8"))
        catalog["packages"].reverse()
        catalog_path.write_text(json.dumps(catalog), encoding="utf-8")

        report = MODULE.validate_content(self.output)

        self.assertEqual(report["status"], "available")
        self.assertTrue(all(item["status"] == "available" for item in report["packages"]))

    def test_sync_plan_only_pushes_changed_files_and_catalog_last(self) -> None:
        catalog = self.build()
        remote_catalog = json.loads(json.dumps(catalog))
        remote_sizes = {
            "scenarios/index.json": len(b'{"scenarios":["opening"]}'),
            "scenarios/opening.json": 1,
            "audio/bgm.ogg": len(b"OggS-smoke"),
        }

        plan = MODULE.plan_sync(catalog, remote_catalog, remote_sizes)

        self.assertEqual(plan["push"], ["scenarios/opening.json"])
        self.assertEqual(plan["finalize"], "catalog.json")

    def test_sync_plan_repairs_same_size_remote_hash_mismatch(self) -> None:
        catalog = self.build()
        remote_sizes = {
            record["path"]: record["size"]
            for package in catalog["packages"]
            for record in package["files"]
        }
        remote_hashes = {
            record["path"]: record["sha256"]
            for package in catalog["packages"]
            for record in package["files"]
        }
        remote_hashes["scenarios/opening.json"] = "0" * 64

        plan = MODULE.plan_sync(catalog, catalog, remote_sizes, remote_hashes)

        self.assertEqual(plan["push"], ["scenarios/opening.json"])

    def test_complete_large_package_is_grouped_for_initial_adb_push(self) -> None:
        files = [
            {
                "id": f"image-{index}",
                "path": f"backgrounds/source_jpeg/image-{index}.jpg",
                "size": 1,
                "sha256": "0" * 64,
            }
            for index in range(16)
        ]
        catalog = {
            "schema": "loveplus-external-content-v1",
            "runtimeVersion": 1,
            "contentVersion": "group-test",
            "packages": [
                {"id": "background-images", "dependencies": [], "files": files}
            ],
        }
        directory = self.root / "backgrounds" / "source_jpeg"
        directory.mkdir(parents=True)

        groups, individual = MODULE.group_complete_package_pushes(
            catalog, [record["path"] for record in files], self.root
        )

        self.assertEqual(individual, [])
        self.assertEqual(
            groups,
            [
                {
                    "packageId": "background-images",
                    "path": "backgrounds/source_jpeg",
                    "fileCount": 16,
                }
            ],
        )

    def test_partial_large_package_keeps_changed_files_individual(self) -> None:
        files = [
            {
                "id": f"image-{index}",
                "path": f"backgrounds/source_jpeg/image-{index}.jpg",
                "size": 1,
                "sha256": "0" * 64,
            }
            for index in range(16)
        ]
        catalog = {
            "schema": "loveplus-external-content-v1",
            "runtimeVersion": 1,
            "contentVersion": "group-test",
            "packages": [
                {"id": "background-images", "dependencies": [], "files": files}
            ],
        }
        directory = self.root / "backgrounds" / "source_jpeg"
        directory.mkdir(parents=True)

        groups, individual = MODULE.group_complete_package_pushes(
            catalog, [files[3]["path"]], self.root
        )

        self.assertEqual(groups, [])
        self.assertEqual(individual, [files[3]["path"]])

    def test_android_device_root_matches_debug_runner_persistent_data_layout(self) -> None:
        self.assertEqual(
            MODULE.default_device_root("dev.loveplus.mobile.debugrunner"),
            "/sdcard/Android/data/dev.loveplus.mobile.debugrunner/files/LovePlusContent/v1",
        )

    def test_adb_sync_defaults_to_the_independent_debug_package(self) -> None:
        arguments = MODULE.parser().parse_args(["adb-sync", "content"])
        self.assertEqual(arguments.package, "dev.loveplus.mobile.debugrunner")


if __name__ == "__main__":
    unittest.main()
