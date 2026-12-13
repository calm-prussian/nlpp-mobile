"""Regression tests for upright ROM backgrounds, cropped event CGs, deduplicated CGs, and zero-bundle loose extra/ assembly."""
import io
import json
import tempfile
import unittest
from pathlib import Path

from PIL import Image

from tools.LovePlusPlayerResources import assemble_resources
from tools.LovePlusRomRebuild import crop_event_sprite_padding, rotate_background_upright

ROOT = Path(__file__).resolve().parents[1]


class RomImageNormalizationTests(unittest.TestCase):
    def test_rotate_background_upright_turns_sideways_ccw_90_and_is_idempotent(self):
        # Simulate 3DS sideways 512x672 JPEG: ceiling (blue) on RIGHT edge, floor (green) on LEFT edge.
        img = Image.new("RGB", (512, 672), (200, 200, 200))
        for y in range(672):
            for x in range(460, 512):
                img.putpixel((x, y), (20, 80, 220))  # right -> must rotate to TOP
            for x in range(0, 52):
                img.putpixel((x, y), (30, 180, 60))  # left -> must rotate to BOTTOM
        buf = io.BytesIO()
        img.save(buf, format="JPEG", quality=95, subsampling=0)
        raw = buf.getvalue()

        upright_bytes = rotate_background_upright(raw)
        with Image.open(io.BytesIO(upright_bytes)) as out:
            self.assertEqual(out.size, (672, 512))
            top_px = out.getpixel((336, 10))
            bottom_px = out.getpixel((336, 500))
            self.assertGreater(top_px[2], 180, f"Expected ceiling blue at top, got {top_px}")
            self.assertGreater(bottom_px[1], 140, f"Expected floor green at bottom, got {bottom_px}")

        # Calling again on an already-upright image must be a no-op (no double rotation).
        self.assertEqual(rotate_background_upright(upright_bytes), upright_bytes)

    def test_crop_event_sprite_padding_removes_right_edge_smear(self):
        # Standard 512x512 event CG with 384x512 valid content + 128px clamped right edge.
        img = Image.new("RGBA", (512, 512), (0, 0, 0, 255))
        for y in range(512):
            for x in range(384):
                img.putpixel((x, y), (x % 256, y % 256, 120, 255))
            edge = img.getpixel((383, y))
            for x in range(384, 512):
                img.putpixel((x, y), edge)
        cropped = crop_event_sprite_padding(img)
        self.assertEqual(cropped.size, (384, 512))
        self.assertEqual(cropped.getpixel((383, 100)), img.getpixel((383, 100)))

        # Unpadded 512x512 image stays 512x512.
        full = Image.new("RGBA", (512, 512), (0, 0, 0, 255))
        for y in range(0, 512, 4):
            for x in range(512):
                full.putpixel((x, y), (x % 256, (x + y) % 256, 50, 255))
        self.assertEqual(crop_event_sprite_padding(full).size, (512, 512))

        # 8x8 placeholder stays 8x8.
        tiny = Image.new("RGBA", (8, 8), (0, 0, 0, 0))
        self.assertEqual(crop_event_sprite_padding(tiny).size, (8, 8))

    def test_rom_rebuild_no_longer_writes_duplicate_streaming_event_sprites(self):
        src = (ROOT / "tools/LovePlusRomRebuild.py").read_text(encoding="utf-8")
        self.assertNotIn("streaming/LovePlusDemo/EventSprites", src)

    def test_decode_texi_la8_and_a8_match_pica200_hardware_channel_order(self):
        import struct
        from tools.LovePlus3dsTextures import decode_texi, decode_texi_mips

        # PICA200 LA8 (TEXI format 0x3, code.bin 0x0011e61c -> HW fmt 5):
        # byte 0 = Alpha, byte 1 = Luminance (e.g. scalp mask L=31, A=255 at top, A=0 at center).
        meta_la8 = b"SERI\x00\x00\x00\x00iiii" + struct.pack("<4I", 16, 16, 2, 0x3)
        # Mip 0: 16x16 (4 tiles of 8x8 = 256 pixels). First 2 tiles (top 8 rows): A=255, L=31; bottom 2 tiles: A=0, L=31.
        mip0_la8 = (b"\xff\x1f" * 128) + (b"\x00\x1f" * 128)
        # Mip 1: 8x8 (1 tile = 64 pixels): A=128, L=31.
        mip1_la8 = b"\x80\x1f" * 64
        levels = decode_texi_mips(meta_la8, mip0_la8 + mip1_la8)
        self.assertEqual(len(levels), 2)
        self.assertEqual(levels[0].size, (16, 16))
        self.assertEqual(levels[0].getpixel((4, 2)), (31, 31, 31, 255))
        self.assertEqual(levels[0].getpixel((4, 12)), (31, 31, 31, 0))
        self.assertEqual(levels[1].size, (8, 8))
        self.assertEqual(levels[1].getpixel((2, 2)), (31, 31, 31, 128))

        # PICA200 A8 (TEXI format 0x5, code.bin 0x0011e62c -> HW fmt 8): RGB=0, Alpha=byte.
        meta_a8 = b"SERI\x00\x00\x00\x00iiii" + struct.pack("<4I", 8, 8, 1, 0x5)
        pix_a8 = bytes([200] * 64)
        im_a8 = decode_texi(meta_a8, pix_a8)
        self.assertEqual(im_a8.getpixel((0, 0)), (0, 0, 0, 200))

    def test_smat_texture_samplers_preserve_mirrored_repeat_and_clamp(self):
        import struct
        from tools.LovePlusNlpModelParser import _gltf_wrap_mode, parse_smat_texture_samplers

        def make_texu(tex_idx: int, wrap_u: int, wrap_v: int) -> bytes:
            unit = struct.pack("<IIBBBBII", tex_idx, 0, 1, 1, wrap_u, wrap_v, 0, 0)
            payload = struct.pack("<I", 1) + unit
            return b"TEXU" + struct.pack("<I", len(payload)) + payload + b"END " + struct.pack("<I", 0)

        m0 = make_texu(0, 3, 3)  # mirrored_repeat
        m1 = make_texu(1, 0, 2)  # clamp_u, repeat_v
        header_len = 8 + 2 * 4
        smat = b"SMAT" + struct.pack("<III", 2, header_len, header_len + len(m0)) + m0 + m1
        parsed = parse_smat_texture_samplers(smat)
        self.assertEqual(parsed, [(0, 3, 3), (1, 0, 2)])
        self.assertEqual(_gltf_wrap_mode(3), 33648)
        self.assertEqual(_gltf_wrap_mode(0), 33071)
        self.assertEqual(_gltf_wrap_mode(2), 10497)


class LooseExtraAssemblyTests(unittest.TestCase):
    def test_assemble_loose_extra_and_hd_without_unity_bundles(self):
        with tempfile.TemporaryDirectory() as tmp:
            t = Path(tmp)
            rom_dir = t / "rom"
            (rom_dir / "backgrounds/source_jpeg/Package_00000").mkdir(parents=True)
            (rom_dir / "backgrounds/source_jpeg/Package_00000/bg_0000_00.jpg").write_bytes(b"sd-bg")

            extra_dir = t / "extra_in"
            (extra_dir / "Typography").mkdir(parents=True)
            (extra_dir / "Typography/chill-round-m.ttf").write_bytes(b"fake-ttf")
            (extra_dir / "HighDefinition/UI").mkdir(parents=True)
            (extra_dir / "HighDefinition/UI/catalog.json").write_text('{"entries":[]}', encoding="utf-8")
            (extra_dir / "HighDefinition/UI/btn.png").write_bytes(b"base-ui")

            hd_dir = t / "hd_in"
            (hd_dir / "Backgrounds").mkdir(parents=True)
            (hd_dir / "Backgrounds/bg_0000_00.jpg").write_bytes(b"hd-bg")
            (hd_dir / "EventSprites").mkdir(parents=True)
            (hd_dir / "EventSprites/t000_104a.png").write_bytes(b"hd-cg")
            (hd_dir / "UI").mkdir(parents=True)
            (hd_dir / "UI/btn.png").write_bytes(b"override-ui")

            out_dir = t / "assembled"
            rep = assemble_resources(
                rom_dir,
                out_dir,
                version="1.0.999",
                platform="android",
                extra_dir=extra_dir,
                hd_dir=hd_dir,
            )
            self.assertFalse(rep["hasUnityIndex"])
            self.assertTrue((out_dir / "extra/Typography/chill-round-m.ttf").is_file())
            self.assertTrue((out_dir / "extra/HighDefinition/Backgrounds/bg_0000_00.jpg").is_file())
            self.assertTrue((out_dir / "extra/HighDefinition/EventSprites/t000_104a.png").is_file())
            self.assertTrue((out_dir / "extra/HighDefinition/UI/catalog.json").is_file())
            # User --hd UI PNG cleanly overrides --extra UI PNG.
            self.assertEqual((out_dir / "extra/HighDefinition/UI/btn.png").read_bytes(), b"override-ui")
            manifest = json.loads((out_dir / "manifest.json").read_text(encoding="utf-8"))
            paths = {r["path"] for r in manifest["files"]}
            self.assertIn("extra/Typography/chill-round-m.ttf", paths)
            self.assertIn("extra/HighDefinition/Backgrounds/bg_0000_00.jpg", paths)
            self.assertIn("extra/HighDefinition/EventSprites/t000_104a.png", paths)
            self.assertFalse(any(p.endswith(".bundle") for p in paths))


if __name__ == "__main__":
    unittest.main()
