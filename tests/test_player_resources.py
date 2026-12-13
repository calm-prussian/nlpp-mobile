import hashlib
import json
import tempfile
import unittest
from pathlib import Path

from tools.LovePlusOfflineRelease import build_manifest, verify
from tools.LovePlusPlayerPack import pack
from tools.LovePlusPlayerResources import rebuild_voice_wav


class PlayerResourceTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.resource = self.root / "resource"
        self.resource.mkdir()
        self.file = self.resource / "one.json"
        self.file.write_bytes(b"fixture")
        self.manifest = build_manifest({"one.json": self.file}, "1.0.1")
        self.spec = self.root / "manifest.json"
        self.spec.write_text(json.dumps(self.manifest))
        self.output = self.root / "test.lpk"

    def test_matches_frozen_identity_and_fails_closed_on_changed_bytes(self):
        pack(self.resource, self.spec, self.output)
        self.assertEqual(verify(self.output), self.manifest)
        initial = self.output.read_bytes()
        self.file.write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "during packing"):
            pack(self.resource, self.spec, self.output)
        self.assertEqual(self.output.read_bytes(), initial)
        self.assertFalse(list(self.root.glob("*.partial")))

    def test_unexpected_missing_and_linked_files(self):
        extra = self.resource / "unexpected.meta"
        extra.touch()
        with self.assertRaisesRegex(ValueError, "Unexpected resource"):
            pack(self.resource, self.spec, self.output)
        extra.unlink()
        self.file.unlink()
        with self.assertRaisesRegex(ValueError, "Missing 1 resources"):
            pack(self.resource, self.spec, self.output)
        self.file.symlink_to(self.spec)
        with self.assertRaisesRegex(ValueError, "regular file"):
            pack(self.resource, self.spec, self.output)

    def test_in_tree_manifest_must_match_and_wrong_identity_fails(self):
        companion = self.resource / "manifest.json"
        companion.write_text("{}")
        with self.assertRaisesRegex(ValueError, "folder manifest differs"):
            pack(self.resource, self.spec, self.output)
        companion.write_bytes(self.spec.read_bytes())
        pack(self.resource, self.spec, self.output)
        self.manifest["contentId"] = hashlib.sha256(b"other").hexdigest()
        self.spec.write_text(json.dumps(self.manifest))
        with self.assertRaisesRegex(ValueError, "contentId mismatch"):
            pack(self.resource, self.spec, self.output)

    def test_unknown_rom_never_publishes_partial_resource(self):
        manifest = build_manifest({"audio/voice/wav/000000-000999/voice_000000.wav": self.file}, "1.0.1")
        destination = self.root / "generated"
        with self.assertRaisesRegex(ValueError, "Unsupported CCI"):
            rebuild_voice_wav(self.file, manifest, destination, self.spec)
        self.assertFalse(destination.exists())
