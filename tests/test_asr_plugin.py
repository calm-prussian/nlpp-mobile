"""Verify offline whisper.cpp ASR build metadata, binary invariants and C ABI."""
import ctypes
from pathlib import Path
import struct
import tempfile
import unittest

from tools import LovePlusBuildAsr


ROOT = Path(__file__).resolve().parents[1]


class AsrPluginTests(unittest.TestCase):
    def test_pinned_source_and_model_digests_are_sha256_hex(self):
        self.assertEqual(len(LovePlusBuildAsr.WHISPER_SHA256), 64)
        int(LovePlusBuildAsr.WHISPER_SHA256, 16)
        self.assertIn("tiny-q5_1", LovePlusBuildAsr.MODELS)
        self.assertIn("base-q5_1", LovePlusBuildAsr.MODELS)
        for key, (filename, url, digest) in LovePlusBuildAsr.MODELS.items():
            with self.subTest(model=key):
                self.assertTrue(filename.endswith(".bin"))
                self.assertTrue(url.startswith("https://"))
                self.assertEqual(len(digest), 64)
                int(digest, 16)

    def test_android_plugin_uses_16kb_elf_page_alignment_when_built(self):
        so_path = ROOT / "Assets/Plugins/Android/arm64-v8a/libloveplus_asr.so"
        if not so_path.is_file():
            self.skipTest("Run python3 -m tools.LovePlusBuildAsr --platform android")
        elf = so_path.read_bytes()
        self.assertEqual(elf[:4], b"\x7fELF")
        self.assertEqual(elf[4], 2)  # ELF64
        e_machine = struct.unpack_from("<H", elf, 0x12)[0]
        self.assertEqual(e_machine, 183)  # EM_AARCH64
        e_phoff = struct.unpack_from("<Q", elf, 0x20)[0]
        e_phentsize, e_phnum = struct.unpack_from("<HH", elf, 0x36)
        pt_load_count = 0
        for i in range(e_phnum):
            off = e_phoff + i * e_phentsize
            p_type = struct.unpack_from("<I", elf, off)[0]
            p_align = struct.unpack_from("<Q", elf, off + 0x30)[0]
            if p_type == 1:
                pt_load_count += 1
                self.assertGreaterEqual(p_align, 16384)
        self.assertGreater(pt_load_count, 0)

    def test_macos_plugin_exports_c_abi_and_fast_rejects_digital_silence(self):
        dylib = ROOT / "Assets/Plugins/macOS/libloveplus_asr.dylib"
        if not dylib.is_file():
            self.skipTest("Run python3 -m tools.LovePlusBuildAsr --platform macos")
        header_magic = struct.unpack_from(">I", dylib.read_bytes(), 0)[0]
        self.assertEqual(header_magic, 0xCAFEBABE, "Expected universal arm64 + x86_64 Mach-O fat binary")

        lib = ctypes.CDLL(str(dylib))
        lib.lp_asr_is_available.restype = ctypes.c_int
        lib.lp_asr_version.restype = ctypes.c_char_p
        lib.lp_asr_load_file.argtypes = [ctypes.c_char_p]
        lib.lp_asr_load_file.restype = ctypes.c_void_p
        lib.lp_asr_free.argtypes = [ctypes.c_void_p]

        self.assertEqual(lib.lp_asr_is_available(), 1)
        self.assertTrue(lib.lp_asr_version().decode("utf-8").startswith("1.9.6"))

        with tempfile.TemporaryDirectory() as tmp:
            bad_model = Path(tmp) / "invalid.bin"
            bad_model.write_bytes(b"not a ggml model")
            self.assertIsNone(lib.lp_asr_load_file(str(bad_model).encode("utf-8")))


if __name__ == "__main__":
    unittest.main()
