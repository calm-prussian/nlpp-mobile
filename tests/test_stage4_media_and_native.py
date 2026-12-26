"""Stage 4 unit tests for .moflex -> .mp4 movie indexing and C++17 native animation C ABI."""
from __future__ import annotations

import ctypes
import json
import platform
import struct
import tempfile
import unittest
from pathlib import Path

from tools import LovePlusMoflexTranscode


ROOT = Path(__file__).resolve().parents[1]


class _NativeBoundTrack(ctypes.Structure):
    _fields_ = [
        ("track_index", ctypes.c_int32),
        ("base_tx", ctypes.c_float),
        ("base_ty", ctypes.c_float),
        ("base_tz", ctypes.c_float),
        ("base_rx", ctypes.c_float),
        ("base_ry", ctypes.c_float),
        ("base_rz", ctypes.c_float),
        ("base_sx", ctypes.c_float),
        ("base_sy", ctypes.c_float),
        ("base_sz", ctypes.c_float),
    ]


class _NativeUnityPose(ctypes.Structure):
    _fields_ = [
        ("px", ctypes.c_float),
        ("py", ctypes.c_float),
        ("pz", ctypes.c_float),
        ("qx", ctypes.c_float),
        ("qy", ctypes.c_float),
        ("qz", ctypes.c_float),
        ("qw", ctypes.c_float),
        ("sx", ctypes.c_float),
        ("sy", ctypes.c_float),
        ("sz", ctypes.c_float),
    ]


class Stage4MediaAndNativeTests(unittest.TestCase):
    def test_infer_film_slot_mappings(self):
        self.assertEqual(LovePlusMoflexTranscode.infer_film_slot("dvd_00"), ("dvd_00", 30))
        self.assertEqual(LovePlusMoflexTranscode.infer_film_slot("rgba8_dvd_005"), ("dvd_05", 35))
        self.assertEqual(LovePlusMoflexTranscode.infer_film_slot("movie_03"), ("dvd_03", 33))
        self.assertEqual(LovePlusMoflexTranscode.infer_film_slot("item_34"), ("dvd_04", 34))
        self.assertEqual(LovePlusMoflexTranscode.infer_film_slot("opening_pv"), ("opening_pv", None))

    def test_build_movies_directory_stages_mp4_and_writes_index(self):
        with tempfile.TemporaryDirectory() as tmp:
            tmp_path = Path(tmp)
            src_dir = tmp_path / "src"
            out_root = tmp_path / "content"
            src_dir.mkdir(parents=True)
            sample_mp4 = src_dir / "rgba8_dvd_002.mp4"
            sample_mp4.write_bytes(b"\x00\x00\x00\x18ftypmp42\x00\x00\x00\x00mp42isom")

            doc = LovePlusMoflexTranscode.build_movies_directory([src_dir], out_root)
            self.assertEqual(doc["schema"], "loveplus-movies-v1")
            self.assertEqual(doc["count"], 1)
            self.assertEqual(doc["entries"][0]["id"], "dvd_02")
            self.assertEqual(doc["entries"][0]["item"], 32)
            self.assertTrue((out_root / "movies" / "dvd_02.mp4").is_file())

            persisted = json.loads((out_root / "movies" / "index.json").read_text(encoding="utf-8"))
            self.assertEqual(persisted["count"], 1)

    def test_native_animation_c_abi_when_host_plugin_present(self):
        if platform.system().lower() != "darwin":
            self.skipTest("macOS host dylib check applies only on darwin")
        dylib = ROOT / "Assets/Plugins/macOS/libloveplus_anim.dylib"
        if not dylib.is_file():
            self.skipTest("libloveplus_anim.dylib not built in current workspace")

        lib = ctypes.CDLL(str(dylib))
        lib.loveplus_anim_abi_version.restype = ctypes.c_uint32
        self.assertEqual(lib.loveplus_anim_abi_version(), 1)

        lib.loveplus_anim_mot_parse.argtypes = [
            ctypes.c_char_p,
            ctypes.c_size_t,
            ctypes.POINTER(ctypes.c_uint32),
            ctypes.POINTER(ctypes.c_uint32),
        ]
        lib.loveplus_anim_mot_parse.restype = ctypes.c_void_p
        lib.loveplus_anim_mot_destroy.argtypes = [ctypes.c_void_p]
        lib.loveplus_anim_mot_sample_unity_batch.argtypes = [
            ctypes.c_void_p,
            ctypes.c_float,
            ctypes.POINTER(_NativeBoundTrack),
            ctypes.c_uint32,
            ctypes.POINTER(_NativeUnityPose),
        ]
        lib.loveplus_anim_mot_sample_unity_batch.restype = ctypes.c_int32

        mot = bytearray(b"MOT ")
        mot += struct.pack("<6I", 1, 1, 0x58, 20, 0x38, 0x50)
        mot += struct.pack("<I", 0x20)
        mot += struct.pack("<4H", 2, 0x0110, 0, 20)
        mot += struct.pack("<4I", 0x80000000, 0, 0x80000001, 1)
        mot += struct.pack("<6f", 0.0, 0.0, 0.0, 0.5, 0.0, 0.0)
        mot += struct.pack("<2f", 10.0, 30.0)
        mot += struct.pack("<I", 42)

        dur = ctypes.c_uint32(0)
        tracks = ctypes.c_uint32(0)
        raw_bytes = bytes(mot)
        handle = lib.loveplus_anim_mot_parse(raw_bytes, len(raw_bytes), ctypes.byref(dur), ctypes.byref(tracks))
        self.assertIsNotNone(handle)
        self.assertNotEqual(handle, 0)
        try:
            self.assertEqual(dur.value, 20)
            self.assertEqual(tracks.value, 1)
            binding = _NativeBoundTrack(0, 0.0, 5.0, -2.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0)
            pose = _NativeUnityPose()
            rc = lib.loveplus_anim_mot_sample_unity_batch(
                handle, ctypes.c_float(10.0), ctypes.byref(binding), 1, ctypes.byref(pose)
            )
            self.assertEqual(rc, 0)
            self.assertAlmostEqual(pose.px, -0.20, places=5)
            self.assertAlmostEqual(pose.py, 0.05, places=5)
            self.assertAlmostEqual(pose.pz, -0.02, places=5)
        finally:
            lib.loveplus_anim_mot_destroy(handle)


if __name__ == "__main__":
    unittest.main()
