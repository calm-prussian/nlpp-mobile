"""Platform-specific bundles share content but must never be mixed in a release."""
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

from tools.LovePlusCapsuleResourceAudit import ADDRESS, RESOURCE
from tools.LovePlusOfflineRelease import collect, write_archives, verify


class IosOfflineReleaseTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.content = self.root / "content"
        self.content.mkdir()
        payload = b"shared story content"
        (self.content / "story.json").write_bytes(payload)
        (self.content / "catalog.json").write_text(json.dumps({
            "schema": "loveplus-external-content-v1", "runtimeVersion": 1,
            "contentVersion": "fixture", "packages": [{"id": "story", "files": [{
                "id": "story", "path": "story.json", "size": len(payload),
                "sha256": hashlib.sha256(payload).hexdigest()}]}]}))
        for platform, target in (("android", "Android"), ("ios", "iOS")):
            folder = self.root / "Builds/compiled" / platform
            (folder / "unity").mkdir(parents=True)
            data = (target + " bundle").encode()
            (folder / "unity/test.bundle").write_bytes(data)
            (folder / "unity-index.json").write_text(json.dumps({
                "schema": "loveplus-unity-index-v1", "target": target, "assets": [{"resource": RESOURCE, "bundle": "unity/test.bundle", "address": ADDRESS}],
                "bundles": [{"path": "unity/test.bundle", "size": len(data),
                             "sha256": hashlib.sha256(data).hexdigest()}]}))

    def test_platforms_share_content_but_select_distinct_bundles_and_identities(self):
        android = collect(self.root, self.content)
        ios = collect(self.root, self.content, "ios")
        self.assertEqual(android["story.json"], ios["story.json"])
        self.assertNotEqual(android["unity/test.bundle"], ios["unity/test.bundle"])
        #These indexes belong to this isolated historical worker, not whichever
        #new consumers the Python producer checkout currently contains.
        android_release = write_archives(android, self.root / "android", "fixture", requirements_root=self.root)
        ios_release = write_archives(ios, self.root / "ios", "fixture", "ios", requirements_root=self.root)
        self.assertNotEqual(android_release["contentId"], ios_release["contentId"])
        self.assertEqual(ios_release["target"], "iOS")
        self.assertEqual(verify(self.root / "ios/LovePlus-resources.lpk")["runtimeVersion"], 3)
        notes = (self.root / "ios/安装说明.txt").read_text()
        self.assertIn("Xcode/Unity-iPhone.xcodeproj", notes)
        self.assertNotIn("安装 APK", notes)

    def test_wrong_platform_index_is_rejected_before_packaging(self):
        index = self.root / "Builds/compiled/ios/unity-index.json"
        index.write_text(index.read_text().replace('"iOS"', '"Android"'))
        with self.assertRaisesRegex(ValueError, "Build iOS"):
            collect(self.root, self.content, "ios")
        with self.assertRaisesRegex(ValueError, "target does not match"):
            write_archives(collect(self.root, self.content), self.root / "bad", "fixture", "ios")
        self.assertFalse((self.root / "bad").exists())

    def test_changed_bundle_is_rejected_even_when_size_matches(self):
        bundle = self.root / "Builds/compiled/ios/unity/test.bundle"
        bundle.write_bytes(b"x" * bundle.stat().st_size)
        with self.assertRaisesRegex(ValueError, "Bundle differs from index"):
            collect(self.root, self.content, "ios")

    def test_ios_sync_fails_before_touching_resources(self):
        result = subprocess.run([sys.executable, "-m", "tools.LovePlusOfflineRelease", "sync",
                                 "--platform", "ios", "--root", str(self.root / "missing")],
                                capture_output=True, text=True)
        self.assertEqual(result.returncode, 2)
        self.assertIn("sync uses ADB", result.stderr)
        self.assertFalse((self.root / "missing").exists())

    def test_legacy_worker_reads_its_own_output_when_both_trees_exist(self):
        builder = self.root / "Assets/LovePlusDemo/Editor/LovePlusOfflineBuilder.cs"
        builder.parent.mkdir(parents=True)
        builder.write_text('private const string Output = "resource/compiled/android";')
        current = self.root / "Builds/compiled/android"
        legacy = self.root / "resource/compiled/android"
        shutil.copytree(current, legacy)
        (current / "unity/test.bundle").write_bytes(b"stale bundle from a newer revision")

        self.assertEqual(collect(self.root, self.content)["unity/test.bundle"], legacy / "unity/test.bundle")
        with self.assertRaisesRegex(ValueError, "Bundle differs from index"):
            collect(self.root, self.content, compiled_root=current)


if __name__ == "__main__":
    unittest.main()
