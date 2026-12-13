import hashlib
import json
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import patch

from tools.LovePlusCapsuleResourceAudit import ADDRESS, RESOURCE
from tools.LovePlusOfflineRelease import build_manifest, collect, organize, safe_path, verify, write_archives


class OfflineReleaseTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)

    def test_split_manifest_checks_the_runtime_catalog_against_its_payload(self):
        catalog = self.root / "catalog.json"
        payload = self.root / "sound.ogg"
        original = b"old audio"
        payload.write_bytes(original)
        catalog.write_text(json.dumps({
            "schema": "loveplus-external-content-v1", "runtimeVersion": 1, "contentVersion": "1.0.1",
            "packages": [{"id": "audio-sequences", "dependencies": [], "files": [{
                "id": "sound", "path": "audio/sound.ogg", "size": len(original),
                "sha256": hashlib.sha256(original).hexdigest(),
            }]}],
        }))
        files = {"rom/catalog.json": catalog, "rom/audio/sound.ogg": payload}
        self.assertEqual(len(build_manifest(files, "1.0.1")["files"]), 2)
        payload.write_bytes(b"new audio")
        with self.assertRaisesRegex(ValueError, "ROM content differs from catalog: audio/sound.ogg"):
            build_manifest(files, "1.0.1")

    def test_scoped_bundle_candidate_preserves_an_existing_full_index(self):
        content = self.root / "content"
        content.mkdir()
        (content / "catalog.json").write_text("{}")
        candidate = self.root / "candidate"
        (candidate / "unity").mkdir(parents=True)
        payload = b"verified prebuilt bundle"
        (candidate / "unity/runtime-000.bundle").write_bytes(payload)
        index = {"schema": "loveplus-unity-index-v1", "target": "Android",
            "assets": [{"resource": RESOURCE, "bundle": "unity/runtime-000.bundle", "address": ADDRESS}],
            "bundles": [{"path": "unity/runtime-000.bundle", "size": len(payload),
                "sha256": hashlib.sha256(payload).hexdigest()}]}
        (candidate / "unity-index.json").write_text(json.dumps(index))
        # The global build cache is deliberately absent. A scoped candidate
        # must supply every indexed bundle, with the same normal hash checks.
        with patch("tools.LovePlusOfflineRelease.package_records", return_value=[]):
            files = collect(self.root, content, compiled_root=candidate)
            self.assertEqual(files["unity/runtime-000.bundle"], candidate / "unity/runtime-000.bundle")
            source = self.root / "resource/streaming"
            source.mkdir(parents=True)
            (source / "scene.pack").write_bytes(b"old developer data without native offsets")
            (source / "source-only.txt").write_bytes(b"do not mix into frozen content")
            (candidate / "streaming").mkdir()
            frozen = candidate / "streaming/scene.pack"
            frozen.write_bytes(b"verified complete native SDL pack")
            (candidate / "audio/streaming/LovePlusAudio").mkdir(parents=True)
            audio = candidate / "audio/streaming/LovePlusAudio/test.json"
            audio.write_bytes(b"frozen audio index")
            frozen_files = collect(self.root, content, compiled_root=candidate, streaming_root=candidate)
            self.assertEqual(frozen_files["streaming/scene.pack"], frozen)
            self.assertEqual(frozen_files["audio/streaming/LovePlusAudio/test.json"], audio)
            self.assertNotIn("streaming/source-only.txt", frozen_files)
            self.assertEqual(collect(self.root, content, compiled_root=candidate)["streaming/scene.pack"], source / "scene.pack")
            with self.assertRaisesRegex(ValueError, "Frozen StreamingAssets content is missing"):
                collect(self.root, content, compiled_root=candidate, streaming_root=self.root / "missing")
            (candidate / "unity/runtime-000.bundle").write_bytes(b"changed")
            with self.assertRaisesRegex(ValueError, "Bundle differs from index"):
                collect(self.root, content, compiled_root=candidate)

    def test_home_sd_converted_content_is_in_incremental_manifest(self):
        content = self.root / "content"
        content.mkdir()
        (content / "catalog.json").write_text("{}")
        compiled = self.root / "Builds/compiled/android"
        compiled.mkdir(parents=True)
        (compiled / "unity").mkdir()
        payload = b"fixture"; (compiled / "unity/runtime-000.bundle").write_bytes(payload)
        (compiled / "unity-index.json").write_text(json.dumps({
            "schema": "loveplus-unity-index-v1", "target": "Android",
            "assets": [{"resource": RESOURCE, "bundle": "unity/runtime-000.bundle", "address": ADDRESS}],
            "bundles": [{"path": "unity/runtime-000.bundle", "size": len(payload),
                         "sha256": hashlib.sha256(payload).hexdigest()}]}))
        source = self.root / "resource/models/home-sd/native"
        source.mkdir(parents=True)
        for name in ("home_sd_contract.json", "model.glb", "face.png", "source.bch", "source.arc", "model.glb.meta"):
            (source / name).write_bytes(b"fixture")
        with patch("tools.LovePlusOfflineRelease.package_records", return_value=[]):
            files = collect(self.root, content)
        self.assertEqual({name for name in files if name.startswith("ui/home-sd/")}, {
            "ui/home-sd/native/home_sd_contract.json", "ui/home-sd/native/model.glb", "ui/home-sd/native/face.png"})

    def resources(self):
        files = {}
        for name, data in {"catalog.json": b"{}", "scripts/test.json": b'{"command":1}\n' * 1000,
                           "audio/voice/sample.lpar": bytes(range(256)) * 1024}.items():
            path = self.root / "source" / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
            files[name] = path
        return files

    def test_single_pack_byte_exact_audio_and_compressed_text(self):
        files = self.resources()
        output = self.root / "out"
        result = write_archives(files, output, "test")
        manifest = verify(output / "LovePlus-resources.lpk")
        self.assertEqual(len(result["packs"]), 1)
        self.assertEqual(manifest["group"], "all")
        self.assertEqual(manifest["requiredGroups"], ["all"])
        self.assertEqual(result["contentId"], manifest["contentId"])
        self.assertEqual({r["path"] for r in manifest["files"]}, set(files))
        with zipfile.ZipFile(output / "LovePlus-resources.lpk") as archive:
            self.assertEqual(archive.read("audio/voice/sample.lpar"), files["audio/voice/sample.lpar"].read_bytes())
            self.assertEqual(archive.getinfo("audio/voice/sample.lpar").compress_type, zipfile.ZIP_STORED)
            info = archive.getinfo("scripts/test.json")
            self.assertLess(info.compress_size, info.file_size // 2)

    def test_reproducible_and_audio_change_changes_set_identity(self):
        files = self.resources()
        first = write_archives(files, self.root / "a", "test")
        second = write_archives(files, self.root / "b", "test")
        self.assertEqual(first, second)
        files["audio/voice/sample.lpar"].write_bytes(b"new audio")
        third = write_archives(files, self.root / "c", "test")
        self.assertNotEqual(first["contentId"], third["contentId"])

    def test_path_escape_and_case_collision_rejected(self):
        for path in ("../a", "/a", "a//b", "a/./b", "a\\b", "c:/a", "a/../b", ""):
            with self.subTest(path=path), self.assertRaises(ValueError):
                safe_path(path)
        source = self.root / "x"
        source.write_bytes(b"x")
        with self.assertRaises(ValueError):
            write_archives({"Test": source, "test": source}, self.root / "out", "test")
        for name in ("receipt-all.json", "audio/.loveplus-receipt.json"):
            with self.subTest(name=name), self.assertRaises(ValueError):
                write_archives({name: source}, self.root / "out", "test")

    def test_checksum_failure_is_rejected(self):
        output = self.root / "out"
        write_archives(self.resources(), output, "test")
        path = output / "LovePlus-resources.lpk"
        with zipfile.ZipFile(path) as source:
            entries = {i.filename: source.read(i.filename) for i in source.infolist()}
        entries["catalog.json"] = b"[]"
        with zipfile.ZipFile(path, "w") as archive:
            for name, data in entries.items():
                archive.writestr(name, data)
        with self.assertRaisesRegex(ValueError, "Checksum"):
            verify(path)

    def test_complete_pack_requires_runtime_three(self):
        result = write_archives(self.resources(), self.root / 'complete', 'test')
        self.assertEqual(result['runtimeVersion'], 3)
        self.assertEqual(verify(self.root / 'complete/LovePlus-resources.lpk')['runtimeVersion'], 3)

    def test_organize_preserves_metadata_without_duplicate_import_paths(self):
        original = self.root / "Assets/Resources/LovePlusDemo"
        for name in ("UI/Startup/logo.png", "Characters/model.glb", "Shaders/test.shader"):
            path = original / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"data")
            Path(str(path) + ".meta").write_text("guid: preserve-me\n")
        legacy_capture = self.root / "resource/unity-source/Locations/School"
        legacy_capture.mkdir(parents=True)
        (legacy_capture / "bgks_00.dae").write_bytes(b"school model")
        (legacy_capture / "bgks_00.dae.meta").write_text("guid: keep-school-guid\n")
        capture_import = self.root / "Assets/LovePlusDemo/Source"
        capture_import.parent.mkdir(parents=True)
        capture_import.symlink_to("../../resource/unity-source", target_is_directory=True)
        organize(self.root)
        organize(self.root)
        self.assertEqual((self.root / "unity-assets/content/LovePlusDemo/Characters/model.glb.meta").read_text(), "guid: preserve-me\n")
        self.assertTrue((original / "UI/Startup/logo.png").exists())
        self.assertFalse((self.root / "Assets/LovePlusContent/LovePlusDemo/UI/Startup/logo.png").exists())
        self.assertFalse((original / "Characters/model.glb").exists())
        self.assertEqual(capture_import.resolve(), (self.root / "unity-assets/editor-capture").resolve())
        self.assertEqual((capture_import / "Locations/School/bgks_00.dae.meta").read_text(), "guid: keep-school-guid\n")
        self.assertFalse((self.root / "resource/unity-source").exists())


if __name__ == "__main__":
    unittest.main()
