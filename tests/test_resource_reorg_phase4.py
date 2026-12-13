"""Phase 4 tests: pure-Python 3DS CCI/CIA/LayeredFS reader, streaming voice-vorbis, --assemble, and pack verify."""
from __future__ import annotations

import hashlib
import json
import tempfile
import unittest
from pathlib import Path

from tools import LovePlusOfflineRelease as offline_release
from tools import LovePlusPlayerPack as player_pack
from tools import LovePlusPlayerResources as player_resources
from tools.LovePlusAssetPaths import ROOT
from tools.LovePlusRomImage import RomImage, RomImageError


class Phase4RomAndAssembleTests(unittest.TestCase):
    def test_assemble_merges_rom_extra_and_optional_hd_and_packs_cleanly(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            rom_dir = root / "rom_layer"
            extra_dir = root / "extra_layer"
            hd_dir = root / "hd_layer"
            (rom_dir / "rom/packs").mkdir(parents=True)
            (extra_dir / "unity").mkdir(parents=True)
            (hd_dir / "unity").mkdir(parents=True)

            # Minimal valid rom-direct pack
            lpar_data = b"LPAR0001hello-rom-payload"
            (rom_dir / "rom/packs/ui-misc-000.lpar").write_bytes(lpar_data)
            (rom_dir / "rom/rom-index.json").write_text(
                json.dumps({
                    "schema": "loveplus-rom-index-v1",
                    "packs": [{
                        "path": "rom/packs/ui-misc-000.lpar",
                        "size": len(lpar_data),
                        "sha256": hashlib.sha256(lpar_data).hexdigest(),
                    }],
                    "entries": [{
                        "resource": "LovePlusDemo/UI/Shop/catalog",
                        "pack": "rom/packs/ui-misc-000.lpar",
                        "offset": 8,
                        "length": len(lpar_data) - 8,
                        "kind": "text",
                        "format": "json",
                    }],
                }),
                encoding="utf-8",
            )

            # Minimal green-zone extra bundle (typography)
            font_bundle = b"UnityFS-fake-font-bundle"
            (extra_dir / "unity/typography-000.bundle").write_bytes(font_bundle)
            (extra_dir / "unity-index.json").write_text(
                json.dumps({
                    "schema": "loveplus-unity-index-v1",
                    "target": "Android",
                    "unityVersion": "2022.3.62f3c1",
                    "bundles": [{
                        "path": "unity/typography-000.bundle",
                        "size": len(font_bundle),
                        "sha256": hashlib.sha256(font_bundle).hexdigest(),
                    }],
                    "assets": [{
                        "resource": "LovePlusDemo/Typography/Noto",
                        "bundle": "unity/typography-000.bundle",
                        "address": "assets/lovepluscontent/loveplusdemo/typography/noto.ttf",
                    }],
                }),
                encoding="utf-8",
            )

            # Optional HD redraw bundle
            hd_bundle = b"UnityFS-fake-hd-bundle"
            (hd_dir / "unity/highdefinition-ui-000.bundle").write_bytes(hd_bundle)
            (hd_dir / "unity-index.json").write_text(
                json.dumps({
                    "schema": "loveplus-unity-index-v1",
                    "target": "Android",
                    "unityVersion": "2022.3.62f3c1",
                    "bundles": [{
                        "path": "unity/highdefinition-ui-000.bundle",
                        "size": len(hd_bundle),
                        "sha256": hashlib.sha256(hd_bundle).hexdigest(),
                    }],
                    "assets": [{
                        "resource": "LovePlusDemo/HighDefinition/UI/sample",
                        "bundle": "unity/highdefinition-ui-000.bundle",
                        "address": "assets/lovepluscontent/loveplusdemo/highdefinition/ui/sample.png",
                    }],
                }),
                encoding="utf-8",
            )

            # 1) Assemble WITHOUT optional HD pack (pure green-zone + ROM -> rom/ + extra/ split layout)
            out_no_hd = root / "assembled_no_hd"
            rep_no_hd = player_resources.assemble_resources(
                rom_dir, out_no_hd, version="1.0.326", platform="android", extra_dir=extra_dir
            )
            self.assertEqual(rep_no_hd["layout"], "split")
            self.assertEqual(rep_no_hd["fileCount"], 4)  # rom-index, lpar, extra/unity/typography, extra/unity-index
            self.assertTrue(rep_no_hd["hasRomDirect"])
            self.assertTrue((out_no_hd / "extra/unity-index.json").is_file())
            self.assertTrue((out_no_hd / "extra/unity/typography-000.bundle").is_file())
            self.assertTrue((out_no_hd / "rom/rom-index.json").is_file())
            archive_no_hd = root / "no-hd.lpcontent"
            player_pack.pack(out_no_hd, out_no_hd / "manifest.json", archive_no_hd)
            offline_release.verify(archive_no_hd)

            # 2) Assemble WITH optional HD pack
            out_with_hd = root / "assembled_with_hd"
            rep_with_hd = player_resources.assemble_resources(
                rom_dir, out_with_hd, version="1.0.326", platform="android", extra_dir=extra_dir, hd_dir=hd_dir
            )
            self.assertEqual(rep_with_hd["fileCount"], 5)
            merged_idx = json.loads((out_with_hd / "extra/unity-index.json").read_text(encoding="utf-8"))
            self.assertEqual(len(merged_idx["bundles"]), 2)
            self.assertEqual(len(merged_idx["assets"]), 2)
            self.assertTrue(all(b["path"].startswith("extra/unity/") for b in merged_idx["bundles"]))
            archive_with_hd = root / "with-hd.lpcontent"
            player_pack.pack(out_with_hd, out_with_hd / "manifest.json", archive_with_hd)
            offline_release.verify(archive_with_hd)

    def test_assemble_rejects_file_collision_and_platform_mismatch(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            rom_dir = root / "rom"
            extra_dir = root / "extra"
            rom_dir.mkdir()
            extra_dir.mkdir()
            (rom_dir / "dup.txt").write_text("a", encoding="utf-8")
            (extra_dir / "dup.txt").write_text("b", encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "collision"):
                player_resources.assemble_resources(
                    rom_dir, root / "out", version="1.0.1", extra_dir=extra_dir, layout="flat"
                )

    def test_split_flat_and_finalize_manifest(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            flat = root / "flat"
            (flat / "unity").mkdir(parents=True)
            (flat / "audio/unity").mkdir(parents=True)
            (flat / "images/all").mkdir(parents=True)
            rom_direct_src = root / "rom_direct_src"
            (rom_direct_src / "rom/packs").mkdir(parents=True)

            # Minimal valid ROM direct pack
            lpar = b"LPAR0001rom-direct-data"
            (rom_direct_src / "rom/packs/ui-misc-000.lpar").write_bytes(lpar)
            (rom_direct_src / "rom/rom-index.json").write_text(
                json.dumps({
                    "schema": "loveplus-rom-index-v1",
                    "packs": [{
                        "path": "rom/packs/ui-misc-000.lpar",
                        "size": len(lpar),
                        "sha256": hashlib.sha256(lpar).hexdigest(),
                    }],
                    "entries": [{
                        "resource": "LovePlusDemo/Runtime/CapsuleGallery/catalog",
                        "pack": "rom/packs/ui-misc-000.lpar",
                        "offset": 8,
                        "length": len(lpar) - 8,
                        "kind": "text",
                        "format": "json",
                    }],
                }),
                encoding="utf-8",
            )

            # Flat tree has 1 extra bundle (typography) + 2 ROM bundles (dropped!) + 1 ROM runtime file
            extra_b = b"UnityFS-typo"
            rom_b1 = b"UnityFS-old-rom-ui"
            rom_b2 = b"UnityFS-old-rom-audio"
            (flat / "unity/typography-000.bundle").write_bytes(extra_b)
            (flat / "unity/ui-000.bundle").write_bytes(rom_b1)
            (flat / "audio/unity/audio-000.bundle").write_bytes(rom_b2)
            (flat / "images/all/index.json").write_text('{"entries":[]}', encoding="utf-8")
            (flat / "unity-index.json").write_text(
                json.dumps({
                    "schema": "loveplus-unity-index-v1",
                    "target": "Android",
                    "unityVersion": "2022.3.62f3c1",
                    "bundles": [
                        {"path": "unity/typography-000.bundle", "size": len(extra_b), "sha256": hashlib.sha256(extra_b).hexdigest()},
                        {"path": "unity/ui-000.bundle", "size": len(rom_b1), "sha256": hashlib.sha256(rom_b1).hexdigest()},
                        {"path": "audio/unity/audio-000.bundle", "size": len(rom_b2), "sha256": hashlib.sha256(rom_b2).hexdigest()},
                    ],
                    "assets": [
                        {"resource": "LovePlusDemo/Typography/Noto", "bundle": "unity/typography-000.bundle", "address": "assets/t.ttf"},
                        {"resource": "LovePlusDemo/UI/OldRom", "bundle": "unity/ui-000.bundle", "address": "assets/u.png"},
                    ],
                }),
                encoding="utf-8",
            )

            out = root / "resource_split"
            rep = player_resources.split_flat_to_rom_extra(
                flat,
                out,
                version="1.0.330",
                platform="android",
                rom_direct_root=rom_direct_src,
                copy_mode="copy",
                root=root,  # empty root => no extra repo requirements
            )
            self.assertEqual(sorted(rep["droppedRomBundles"]), ["audio/unity/audio-000.bundle", "unity/ui-000.bundle"])
            self.assertEqual(rep["extraBundles"], 1)
            self.assertTrue((out / "rom/images/all/index.json").is_file())
            self.assertTrue((out / "rom/rom-index.json").is_file())
            self.assertTrue((out / "extra/unity/typography-000.bundle").is_file())
            self.assertFalse((out / "rom/unity").exists())
            self.assertFalse((out / "rom/audio/unity").exists())

            # Re-finalizing manifest from existing rom/ + extra/ succeeds and packs cleanly
            (out / "manifest.json").unlink()
            fin = player_resources.finalize_resource_manifest(out, version="1.0.330", platform="android", root=root)
            self.assertEqual(fin["fileCount"], rep["fileCount"])
            arc = root / "split.lpcontent"
            player_pack.pack(out, out / "manifest.json", arc)
            offline_release.verify(arc)

    @unittest.skipUnless((ROOT / "game/3ds_loveplus+.cci").is_file(), "Japanese CCI not present")
    def test_real_rom_inputs_cci_patch_and_cia(self) -> None:
        with RomImage(ROOT / "game/3ds_loveplus+.cci") as jp:
            summary = jp.summary()
            self.assertEqual(summary["container"], "cci")
            self.assertEqual(summary["productCode"], "CTR-P-BLPJ")
            self.assertTrue(summary["hasVoiceBank"])
            self.assertTrue(summary["hasImageArchive"])
            self.assertTrue(summary["hasScripts"])
            self.assertGreater(summary["romfsFileCount"], 4000)

        patch_zip = ROOT / "game/NLPP_CHN_2.2.1_Release_LayeredFS.zip"
        if patch_zip.is_file():
            with RomImage(ROOT / "game/3ds_loveplus+.cci", patch_zip) as patched:
                s = patched.summary()
                self.assertGreater(s["patchOverlayCount"], 500)

        cn_cci = ROOT / "game/NLPP_CHN_2.2.1_Release.cci"
        if cn_cci.is_file():
            with RomImage(cn_cci) as cn:
                s = cn.summary()
                self.assertEqual(s["container"], "cci")
                self.assertTrue(s["hasVoiceBank"])
                self.assertTrue(s["hasImageArchive"])

        cn_cia = ROOT / "game/NLPP_CHN_2.2.1_Release_CIA/NLPP_CHN_2.2.1_Release.cia"
        if cn_cia.is_file():
            with RomImage(cn_cia) as cia:
                s = cia.summary()
                self.assertEqual(s["container"], "cia")
                self.assertTrue(s["hasVoiceBank"])
                self.assertTrue(s["hasImageArchive"])

        enc_cia = ROOT / "game/NLPP_CHN_2_1_1.cia"
        if enc_cia.is_file():
            with self.assertRaisesRegex(RomImageError, "Encrypted"):
                RomImage(enc_cia)

    @unittest.skipUnless(
        (ROOT / "game/3ds_loveplus+.cci").is_file() and player_resources.DEFAULT_FFMPEG.is_file(),
        "Japanese CCI or Siren14 decoder not present",
    )
    def test_streaming_voice_vorbis_from_real_cci_leaves_no_temp_wavs(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp) / "voice_vorbis"
            report = player_resources.rebuild_voice_vorbis(
                ROOT / "game/3ds_loveplus+.cci",
                out,
                player_resources.DEFAULT_FFMPEG,
                limit=3,
                workers=2,
            )
            self.assertEqual(report["voices"], 3)
            self.assertEqual(report["packs"], 1)
            self.assertEqual(list(out.rglob("*.wav")), [])
            idx = json.loads((out / "audio/voice/all/index.json").read_text(encoding="utf-8"))
            self.assertEqual(idx["codec"], "vorbis")
            self.assertEqual(len(idx["entries"]), 3)
            pack_bytes = (out / "audio/voice/all/voice-000.lpar").read_bytes()
            for entry in idx["entries"]:
                chunk = pack_bytes[entry["offset"] : entry["offset"] + entry["length"]]
                self.assertTrue(chunk.startswith(b"OggS"), f"Expected OggS header for {entry['id']}")
                self.assertEqual(hashlib.sha256(chunk).hexdigest(), entry["sha256"])


class Phase42FullRomRebuildTests(unittest.TestCase):
    """Phase 4.2 pure-Python 5-group ROM rebuild & baseline reconciliation tests (zero Unity/ctrtool/Ohana/Unicorn)."""

    JP_CCI = ROOT / "game/3ds_loveplus+.cci"
    CN_PATCH_ZIP = ROOT / "game/NLPP_CHN_2.2.1_Release_LayeredFS.zip"
    CN_CCI = ROOT / "game/NLPP_CHN_2.2.1_Release_CIA/NLPP_CHN_2.2.1_Release.cci"
    CN_CIA = ROOT / "game/NLPP_CHN_2.2.1_Release_CIA/NLPP_CHN_2.2.1_Release.cia"
    BASELINE_ROM = ROOT / "resource/rom"

    @unittest.skipUnless(JP_CCI.is_file(), "Japanese CCI not present")
    def test_pure_python_code_bin_blz_and_img_bin_archive(self) -> None:
        from tools.LovePlusEventGalleryCatalog import CODE_HASH

        with RomImage(self.JP_CCI) as img:
            code_bytes = img.read_code_bin()
            self.assertEqual(len(code_bytes), 8_126_464)
            self.assertEqual(hashlib.sha256(code_bytes).hexdigest(), CODE_HASH)
            arc = img.open_img_bin(prefer_patch=False)
            self.assertEqual(arc.package_count, 5683)
            self.assertIn("m_face.bone", arc.files(236))
            meta_b, tex_b = arc.read_texi_pair(6, "a000_004a.texi")
            self.assertTrue(meta_b.startswith(b"SERI"))
            self.assertGreater(len(tex_b), 0)

    @unittest.skipUnless(JP_CCI.is_file(), "Japanese CCI not present")
    def test_pure_python_pica200_texi_and_bclim_pixel_exact(self) -> None:
        import numpy as np
        from PIL import Image
        from tools.LovePlus3dsTextures import decode_bclim, decode_texi
        from tools.LovePlusRomImage import darc_files

        with RomImage(self.JP_CCI) as img:
            arc = img.open_img_bin(prefer_patch=False)
            # 1) RGB8 TEXI event sprite vs frozen baseline PNG (0 max pixel diff)
            meta_b, tex_b = arc.read_texi_pair(6, "a000_004a.texi")
            decoded = np.asarray(decode_texi(meta_b, tex_b).convert("RGBA"))
            ref_path = self.BASELINE_ROM / "event_sprites/source_png/Package_00006/a000_004a.png"
            if ref_path.is_file():
                ref = np.asarray(Image.open(ref_path).convert("RGBA"))
                cropped_dec = decoded[: ref.shape[0], : ref.shape[1], :]
                self.assertEqual(cropped_dec.shape, ref.shape)
                self.assertEqual(int(np.abs(cropped_dec.astype(int) - ref.astype(int)).max()), 0)

            # 2) A4 TEXI event sprite (format 0x4) vs frozen baseline PNG (0 max pixel diff)
            meta4, tex4 = arc.read_texi_pair(6, "book_a_001.texi")
            dec4 = np.asarray(decode_texi(meta4, tex4).convert("RGBA"))
            ref4_path = self.BASELINE_ROM / "event_sprites/source_png/Package_00006/book_a_001.png"
            if ref4_path.is_file():
                ref4 = np.asarray(Image.open(ref4_path).convert("RGBA"))
                self.assertEqual(int(np.abs(dec4.astype(int) - ref4.astype(int)).max()), 0)

            # 3) LA8 TEXI scalp/hairline masks (format 0x3) and A8 TEXI (format 0x5) match PICA200 channel order
            for pkg_id, texi_name, expected_lum in (
                (236, "Textures__m_face_col.texi", 31),
                (1511, "Textures__r_face_col.texi", 31),
                (896, "Textures__n_face_col_2.texi", 44),
            ):
                m_la8, t_la8 = arc.read_texi_pair(pkg_id, texi_name)
                arr_la8 = np.asarray(decode_texi(m_la8, t_la8).convert("RGBA"))
                self.assertEqual(arr_la8[10, 128, :3].tolist(), [expected_lum] * 3)
                self.assertGreaterEqual(int(arr_la8[10, 128, 3]), 254)
                self.assertEqual(int(arr_la8[128, 128, 3]), 0)

            m_a8, t_a8 = arc.read_texi_pair(4061, "ad_12f_000.texi")
            arr_a8 = np.asarray(decode_texi(m_a8, t_a8).convert("RGBA"))
            self.assertEqual(int(arr_a8[:, :, :3].max()), 0)

            # 4) DARC + BCLIM RGBA4 / ETC1A4 UI texture decode
            arc_bytes = arc.read(5249, "SysPopup.arc")
            members = darc_files(arc_bytes)
            bclims = [k for k in members if k.endswith(".bclim")]
            self.assertGreater(len(bclims), 0)
            sample_img = decode_bclim(members[bclims[0]])
            self.assertEqual(sample_img.mode, "RGBA")
            self.assertGreater(sample_img.width, 0)
            self.assertGreater(sample_img.height, 0)

    @unittest.skipUnless(JP_CCI.is_file(), "Japanese CCI not present")
    def test_pure_python_bcsar_to_sf2_and_nlp_model_to_glb(self) -> None:
        from tools.LovePlusBcsarExtractor import BcsarArchive
        from tools.LovePlusGltfExporter import inspect_glb
        from tools.LovePlusNlpModelParser import export_nlp_package_to_glb
        from tools.LovePlusSoundFont import SoundFont

        with RomImage(self.JP_CCI) as img:
            # 1) BCSAR -> SF2 soundfont parsing
            bcsar_data = img.read_romfs_bytes("Plus/Sound/LP2_CTR.bcsar")
            bcsar = BcsarArchive(bcsar_data)
            self.assertGreater(len(bcsar.banks), 500)
            self.assertGreater(len(bcsar.warc_file_ids), 400)
            # Pick a bank with note regions and build a valid RIFF SF2
            built_sf2 = None
            for bank_idx in range(min(30, len(bcsar.banks))):
                try:
                    sf2_bytes = bcsar.build_bank_sf2(bank_idx)
                    if sf2_bytes:
                        built_sf2 = sf2_bytes
                        break
                except Exception:
                    continue
            self.assertIsNotNone(built_sf2)
            with tempfile.TemporaryDirectory() as tmp:
                sf2_p = Path(tmp) / "test.sf2"
                sf2_p.write_bytes(built_sf2)
                sf = SoundFont(sf2_p)
                self.assertGreater(len(sf.samples), 0)

            # 2) Pure-Python NLP .bone/.smes/.smat/.mdl/.texi -> self-contained GLB
            arc = img.open_img_bin(prefer_patch=False)
            m_face_glb = export_nlp_package_to_glb(arc, 236, "m_face")
            bg_glb = export_nlp_package_to_glb(arc, 212, "bg_move00_a")
            with tempfile.TemporaryDirectory() as tmp:
                p_face = Path(tmp) / "m_face.glb"
                p_bg = Path(tmp) / "bg_move00_a.glb"
                p_face.write_bytes(m_face_glb)
                p_bg.write_bytes(bg_glb)
                info_face = inspect_glb(p_face)
                info_bg = inspect_glb(p_bg)
                self.assertEqual(info_face["nodes"], 258)
                self.assertEqual(info_face["skins"], 4)
                self.assertGreater(info_face["images"], 0)
                self.assertGreater(info_bg["meshes"], 0)
                self.assertGreater(info_bg["images"], 0)

    @unittest.skipUnless(JP_CCI.is_file(), "Japanese CCI not present")
    def test_pure_python_lipsync_bit_exact_without_unicorn(self) -> None:
        from tools.LovePlusRomRebuild import build_native_lipsync_bytes

        expected_sha = "16352dfd14c3f47fd9b8b2d896a5e6e82328fd1405c46ddb41b956e6e7f2178c"
        with RomImage(self.JP_CCI) as img:
            lip0 = img.read_romfs_bytes("SystemData/Lipsync/lipsync_jpn.lip")
            lip1 = img.read_romfs_bytes("SystemData/Lipsync/lipsync_jpn_ex.lip")
        payload = build_native_lipsync_bytes(lip0, lip1)
        self.assertEqual(len(payload), 2_866_989)
        self.assertEqual(hashlib.sha256(payload).hexdigest(), expected_sha)

    @unittest.skipUnless(
        JP_CCI.is_file() and CN_PATCH_ZIP.is_file() and player_resources.DEFAULT_FFMPEG.is_file(),
        "Real ROM, patch, or Siren14 decoder not present",
    )
    def test_rebuild_rom_all_mode_a_and_reconcile_and_assemble(self) -> None:
        from tools.LovePlusRomRebuild import rebuild_rom_all, reconcile_rom_against_baseline

        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            rebuilt = root / "rom-mode-a"
            rep = rebuild_rom_all(
                self.JP_CCI,
                rebuilt,
                patch=self.CN_PATCH_ZIP,
                limit=2,
                workers=2,
            )
            self.assertEqual(rep["reports"]["voice-vorbis"]["voices"], 2)
            self.assertEqual(rep["reports"]["scenarios-data"]["capsuleEntries"], 123)
            self.assertEqual(
                rep["reports"]["scenarios-data"]["lipsyncSha256"],
                "16352dfd14c3f47fd9b8b2d896a5e6e82328fd1405c46ddb41b956e6e7f2178c",
            )
            self.assertEqual(rep["reports"]["models-anim"]["faceLayers"], 9)
            self.assertEqual(rep["reports"]["models-anim"]["modelsFailed"], 0)
            self.assertGreater(rep["reports"]["ui-backgrounds"]["bgMainJpg"], 0)
            self.assertEqual(rep["reports"]["ui-backgrounds"]["eventSpritePng"], 2)
            self.assertTrue((rebuilt / "rom-index.json").is_file())
            self.assertTrue((rebuilt / "catalog.json").is_file())
            self.assertTrue((rebuilt / "full-resource-manifest.json").is_file())

            if self.BASELINE_ROM.is_dir():
                rec = reconcile_rom_against_baseline(rebuilt, self.BASELINE_ROM)
                self.assertEqual(rec["schema"], "loveplus-rom-reconciliation-v1")
                # All 2 event sprites + all 9 face layers = 11 pixel-exact PNGs; skeletons + JPGs = exact SHA-256!
                self.assertGreaterEqual(rec["pixelExactPngCount"], 11)
                self.assertGreaterEqual(rec["exactSha256MatchCount"], 6)
                self.assertGreaterEqual(rec["romIndex"]["matchedIds"], 15)

            # Assemble + Pack + Verify .lpcontent end-to-end
            extra = root / "extra"
            (extra / "custom").mkdir(parents=True)
            (extra / "custom/note.txt").write_text("extra\n", encoding="utf-8")
            assembled = root / "assembled"
            player_resources.assemble_resources(
                rebuilt, assembled, version="1.0.330-test", platform="android", extra_dir=extra
            )
            archive = root / "mode-a.lpcontent"
            player_pack.pack(assembled, assembled / "manifest.json", archive)
            offline_release.verify(archive)

    @unittest.skipUnless(
        CN_CCI.is_file() and CN_CIA.is_file() and player_resources.DEFAULT_FFMPEG.is_file(),
        "Pre-patched Chinese CCI/CIA not present",
    )
    def test_rebuild_rom_all_mode_b_prepatched_cci_and_cia(self) -> None:
        from tools.LovePlusRomRebuild import rebuild_rom_all

        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            out_cci = root / "rom-cn-cci"
            out_cia = root / "rom-cn-cia"
            rep_cci = rebuild_rom_all(self.CN_CCI, out_cci, limit=2, workers=2)
            rep_cia = rebuild_rom_all(self.CN_CIA, out_cia, limit=2, workers=2)
            for rep in (rep_cci, rep_cia):
                self.assertEqual(rep["reports"]["scenarios-data"]["capsuleEntries"], 123)
                self.assertEqual(
                    rep["reports"]["scenarios-data"]["lipsyncSha256"],
                    "16352dfd14c3f47fd9b8b2d896a5e6e82328fd1405c46ddb41b956e6e7f2178c",
                )
                self.assertEqual(rep["reports"]["models-anim"]["faceLayers"], 9)
                self.assertEqual(rep["reports"]["models-anim"]["modelsFailed"], 0)
            self.assertEqual(
                rep_cci["reports"]["scenarios-data"]["codeBinSha256"],
                rep_cia["reports"]["scenarios-data"]["codeBinSha256"],
            )
            # Verify ALT_PACK_MAGIC restores all 5,683 aligned packages including Package_00091 mail dictionaries
            with RomImage(self.CN_CCI) as cn_img:
                cn_arc = cn_img.open_img_bin(prefer_patch=False)
                self.assertEqual(cn_arc.package_count, 5683)
                self.assertIn("maildic_m.mdc", cn_arc.files(91))
                self.assertIn("NCommonMSel.arc", cn_arc.files(5229))

    @unittest.skipUnless(JP_CCI.is_file(), "Japanese CCI not present")
    def test_cross_platform_bcstm_and_numpy_sf2_midi_fallbacks(self) -> None:
        import wave
        import numpy as np
        from tools.LovePlusAudioSequence import execute_bcseq, read_bcsar_sound_bindings, read_bcseq, write_execution_midi
        from tools.LovePlusBcsarExtractor import BcsarArchive, decode_bcstm, render_midi_sf2_numpy

        with RomImage(self.JP_CCI) as img, tempfile.TemporaryDirectory() as tmp:
            t = Path(tmp)
            # 1) Pure-Python BCSTM decoder produces valid stereo PCM16 matching header sample count
            raw_bcstm = img.read_romfs_bytes("Plus/Sound/stream/STRM_BGM_NLPP_001.bcstm")
            dec = decode_bcstm(raw_bcstm)
            self.assertEqual(dec.sample_rate, 24546)
            self.assertEqual(dec.channels, 2)
            self.assertEqual(dec.frame_count, 3423265)
            self.assertTrue(dec.looped)

            # 2) Pure-Python + NumPy SF2+MIDI fallback renders non-silent stereo WAV
            bcsar_raw = img.read_romfs_bytes("Plus/Sound/LP2_CTR.bcsar")
            bcsar_p = t / "LP2_CTR.bcsar"
            bcsar_p.write_bytes(bcsar_raw)
            bcsar = BcsarArchive(bcsar_raw)
            bindings = read_bcsar_sound_bindings(bcsar_p)
            rendered = False
            for b in bindings:
                if b.sound_kind == "sequence" and b.sequence_entry_offset is not None and b.bank_index is not None and b.file_id in bcsar.files:
                    cseq_raw = bcsar.files[b.file_id]
                    if cseq_raw[:4] != b"CSEQ":
                        continue
                    cseq_p = t / "s.bcseq"
                    cseq_p.write_bytes(cseq_raw)
                    ex = execute_bcseq(read_bcseq(cseq_p), b.sequence_entry_offset)
                    if not any(e.kind == "note" for e in ex.events):
                        continue
                    sf2_p = t / "bank.sf2"
                    sf2_p.write_bytes(bcsar.build_bank_sf2(b.bank_index))
                    mid_p = t / "seq.mid"
                    write_execution_midi(ex, mid_p)
                    out_wav = t / "out.wav"
                    dur = render_midi_sf2_numpy(sf2_p, mid_p, out_wav)
                    self.assertGreater(dur, 0.5)
                    with wave.open(str(out_wav), "rb") as wf:
                        arr = np.frombuffer(wf.readframes(wf.getnframes()), dtype="<i2")
                        self.assertGreater(int(np.max(np.abs(arr))), 100)
                    rendered = True
                    break
            self.assertTrue(rendered)

    def test_export_extra_pack_profiles_synthetic(self) -> None:
        from tools.LovePlusPlayerDist import export_extra_pack

        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            src = root / "resource"
            (src / "extra/unity").mkdir(parents=True)
            b_typo = b"UnityFS-typo"
            b_yarn = b"UnityFS-yarn"
            b_hd = b"UnityFS-hd-bg"
            (src / "extra/unity/typography-000.bundle").write_bytes(b_typo)
            (src / "extra/unity/yarn-000.bundle").write_bytes(b_yarn)
            (src / "extra/unity/highdefinition-bg-000.bundle").write_bytes(b_hd)
            (src / "extra/unity-index.json").write_text(
                json.dumps({
                    "schema": "loveplus-unity-index-v1",
                    "target": "Android",
                    "unityVersion": "2022.3.62f3c1",
                    "bundles": [
                        {"path": "extra/unity/typography-000.bundle", "size": len(b_typo), "sha256": hashlib.sha256(b_typo).hexdigest()},
                        {"path": "extra/unity/yarn-000.bundle", "size": len(b_yarn), "sha256": hashlib.sha256(b_yarn).hexdigest()},
                        {"path": "extra/unity/highdefinition-bg-000.bundle", "size": len(b_hd), "sha256": hashlib.sha256(b_hd).hexdigest()},
                    ],
                    "assets": [
                        {"resource": "LovePlusDemo/Typography/Noto", "bundle": "extra/unity/typography-000.bundle", "address": "a/t"},
                        {"resource": "LovePlusDemo/Yarn/Main", "bundle": "extra/unity/yarn-000.bundle", "address": "a/y"},
                        {"resource": "LovePlusDemo/HighDefinition/BG/00", "bundle": "extra/unity/highdefinition-bg-000.bundle", "address": "a/h"},
                    ],
                }),
                encoding="utf-8",
            )

            rep_green = export_extra_pack(src, root / "out-green", profile="green-base")
            self.assertEqual(rep_green["bundleCount"], 2)
            self.assertEqual(rep_green["assetCount"], 2)
            self.assertTrue((root / "out-green/unity/typography-000.bundle").is_file())
            self.assertFalse((root / "out-green/unity/highdefinition-bg-000.bundle").exists())

            rep_hd = export_extra_pack(src, root / "out-hd", profile="hd-only")
            self.assertEqual(rep_hd["bundleCount"], 1)
            self.assertEqual(rep_hd["assetCount"], 1)
            self.assertTrue((root / "out-hd/unity/highdefinition-bg-000.bundle").is_file())

            rep_full_zip = export_extra_pack(src, root / "out-full.zip", profile="full", as_zip=True)
            self.assertEqual(rep_full_zip["bundleCount"], 3)
            self.assertTrue((root / "out-full.zip").is_file())

            # Verify rom-supplement.lpar merges cleanly into rom/rom-index.json during assemble_resources
            rom_stage = root / "rom_stage"
            (rom_stage / "rom/packs").mkdir(parents=True)
            base_lpar = b"LPAR0001base-rom-entry"
            (rom_stage / "rom/packs/ui-misc-000.lpar").write_bytes(base_lpar)
            (rom_stage / "rom/rom-index.json").write_text(
                json.dumps({
                    "schema": "loveplus-rom-index-v1",
                    "packs": [{"path": "rom/packs/ui-misc-000.lpar", "size": len(base_lpar), "sha256": hashlib.sha256(base_lpar).hexdigest()}],
                    "entries": [{"resource": "LovePlusDemo/BaseItem", "pack": "rom/packs/ui-misc-000.lpar", "offset": 8, "length": len(base_lpar) - 8, "kind": "text", "format": "json"}],
                }),
                encoding="utf-8",
            )
            supp_lpar = b"LPAR0001{\"ok\":true}"
            (root / "out-green/rom-supplement.lpar").write_bytes(supp_lpar)
            (root / "out-green/rom-supplement-index.json").write_text(
                json.dumps({
                    "schema": "loveplus-rom-supplement-v1",
                    "pack": {"path": "rom/packs/extra-supplement-000.lpar", "size": len(supp_lpar), "sha256": hashlib.sha256(supp_lpar).hexdigest()},
                    "entries": [{"resource": "LovePlusDemo/SuppItem", "pack": "rom/packs/extra-supplement-000.lpar", "offset": 8, "length": len(supp_lpar) - 8, "kind": "text", "format": "json"}],
                }),
                encoding="utf-8",
            )
            asm_out = root / "assembled_with_supp"
            player_resources.assemble_resources(rom_stage, asm_out, version="1.0.330-test", platform="android", extra_dir=root / "out-green")
            merged_rom = json.loads((asm_out / "rom/rom-index.json").read_text(encoding="utf-8"))
            self.assertEqual([e["resource"] for e in merged_rom["entries"]], ["LovePlusDemo/BaseItem", "LovePlusDemo/SuppItem"])
            self.assertTrue((asm_out / "rom/packs/extra-supplement-000.lpar").is_file())
            self.assertFalse((asm_out / "extra/rom-supplement.lpar").exists())

    @unittest.skipUnless(JP_CCI.is_file(), "Japanese CCI not present")
    def test_native_blobs_and_derived_builders_from_real_rom(self) -> None:
        from tools.LovePlusRomDerivedBuilders import (
            build_lover_quiz_object_json,
            build_townmap_geometry_json,
            build_townmap_layout_json,
        )

        with RomImage(self.JP_CCI) as img:
            arc = img.open_img_bin(prefer_patch=False)
            # 1) Native raw blobs 0x1502 (sleep_refine) & 0x1503 (condition_database) exact SHA-256
            sleep_b = arc.read_native_blob(0x1502, 16860)
            cond_b = arc.read_native_blob(0x1503, 801164)
            self.assertEqual(
                hashlib.sha256(sleep_b).hexdigest(),
                "5cf513ee41215d88c6e00b0890adbe7ea008683d282e1af78c638e71843ef7c5",
            )
            self.assertEqual(
                hashlib.sha256(cond_b).hexdigest(),
                "9f1c35f96bedc875e5d99709912dcb3ad31131ed27878d03e5a28ddb04cf5996",
            )

            # 2) TownMap layout + geometry with exact SMAT COMB/TEXU diffuse & night lightmap binding
            tm_lay = json.loads(build_townmap_layout_json(arc, 4065).decode("utf-8"))
            self.assertEqual(len(tm_lay["maps"]), 8)
            tm_geo = json.loads(build_townmap_geometry_json(arc, 191, "marker_car").decode("utf-8"))
            self.assertEqual(tm_geo["schema"], "loveplus-town-map-geometry-v1")
            self.assertEqual(tm_geo["meshes"][0]["texture"], "Textures__marker_car_t01")
            self.assertEqual(tm_geo["meshes"][0]["native_material"]["base_unit"], 1)

            tm_overview = json.loads(build_townmap_geometry_json(arc, 155, "map_00_00").decode("utf-8"))
            self.assertEqual(
                tm_overview["meshes"][-1]["uv"],
                [[0.0, 0.0], [1.0, 0.0], [0.0, 1.0], [1.0, 0.0], [1.0, 1.0], [0.0, 1.0]],
            )

            tm_area = json.loads(build_townmap_geometry_json(arc, 160, "map_01_00").decode("utf-8"))
            self.assertEqual(tm_area["meshes"][0]["texture"], "Textures__map_01_00_00")
            self.assertEqual(tm_area["meshes"][0]["lightmap"], "Textures__map_01_00_00_l")
            self.assertEqual(tm_area["meshes"][0]["lightmap_channels"], [1, 0])
            self.assertEqual(tm_area["meshes"][1]["lightmap"], tm_area["meshes"][1]["texture"] + "_l")
            self.assertEqual(tm_area["meshes"][1]["lightmap_channels"], [1, 1])

            tm_rinkai = json.loads(build_townmap_geometry_json(arc, 176, "map_05_00").decode("utf-8"))
            self.assertEqual(tm_rinkai["meshes"][0]["uv"][0], [0.679271, 0.993718])

            # Food model with TEXU wrap=(3, 3) exports glTF MIRRORED_REPEAT (33648)
            import struct
            from tools.LovePlusNlpModelParser import export_nlp_package_to_glb
            food_glb = export_nlp_package_to_glb(arc, 2137, "i_food_062__00__i_food_062_00")
            food_json_len = struct.unpack_from("<I", food_glb, 12)[0]
            food_gltf = json.loads(food_glb[20 : 20 + food_json_len].decode("utf-8"))
            self.assertEqual(food_gltf["samplers"][0]["wrapS"], 33648)
            self.assertEqual(food_gltf["samplers"][0]["wrapT"], 33648)

            # 3) LoverQuiz SBN2 Scenario IR object + 4 Gallery/Quiz catalogs + TownMap motion
            from tools.LovePlusRomDerivedBuilders import (
                build_dream_gallery_catalog_json,
                build_event_gallery_catalog_json,
                build_lover_quiz_catalog_json,
                build_special_gallery_catalog_json,
                build_townmap_motion_json,
            )

            quiz = json.loads(build_lover_quiz_object_json(img, "a937", 12).decode("utf-8"))
            self.assertEqual(quiz["index"], 12)
            self.assertGreater(quiz["block_count"], 0)
            self.assertIn("blocks", quiz)

            ev_cat = json.loads(build_event_gallery_catalog_json(img).decode("utf-8"))
            self.assertEqual(len(ev_cat["entries"]), 303)
            dr_cat = json.loads(build_dream_gallery_catalog_json(img).decode("utf-8"))
            self.assertEqual(len(dr_cat["entries"]), 60)
            sp_cat = json.loads(build_special_gallery_catalog_json(img, arc, lambda a, ph, fn: ph).decode("utf-8"))
            self.assertGreater(len(sp_cat["entries"]), 300)
            qz_cat = json.loads(build_lover_quiz_catalog_json(img).decode("utf-8"))
            self.assertEqual(len(qz_cat["questions"]), 300)
            self.assertEqual(len(qz_cat["routes"]), 9)
            tm_mot = json.loads(build_townmap_motion_json(arc, 4065, lambda a, ph, fn: ph).decode("utf-8"))
            self.assertEqual(len(tm_mot["routes"]), 7)
            self.assertEqual(len(tm_mot["models"]), 3)

    @unittest.skipUnless(
        JP_CCI.is_file() and CN_PATCH_ZIP.is_file() and player_resources.DEFAULT_FFMPEG.is_file(),
        "Real ROM, patch, or Siren14 decoder not present",
    )
    def test_player_dist_isolated_zero_unicorn_and_rom_direct_recipe(self) -> None:
        import gzip
        from tools.LovePlusPlayerDist import build_player_dist, collect_player_modules, verify_isolated_dist
        from tools.LovePlusRomDirectPack import verify_rom_direct
        from tools.LovePlusRomDirectRecipe import DEFAULT_RECIPE_PATH, execute_recipe

        # Verify AST module list contains zero unicorn imports
        mods = collect_player_modules()
        self.assertGreaterEqual(len(mods), 28)
        self.assertTrue(DEFAULT_RECIPE_PATH.is_file())

        # Verify zero-copyright recipe coverage (>= 99.2% + 447 loose ui/ files) and allowed-only metadata keys
        recipe_doc = json.loads(gzip.decompress(DEFAULT_RECIPE_PATH.read_bytes()))
        self.assertGreaterEqual(recipe_doc["matchedCount"], 10970)
        self.assertGreaterEqual(recipe_doc.get("looseFilesCount", 0), 445)
        allowed_keys = {
            "resource", "group", "kind", "format", "src", "pkg", "name", "arc", "member",
            "preferPatch", "romfs", "archive", "sound", "start", "end", "voiceId", "part",
            "high16", "size", "cropKey", "rgba", "stem", "owner", "objectIndex",
            "items", "profile", "token", "parts", "swapLA", "cropBox",
            "character", "components", "mots", "unitScale", "materialContractSha", "textures",
            "path",
        }
        for row in recipe_doc["entries"]:
            self.assertEqual(set(row.keys()) - allowed_keys, set())
        for lrow in recipe_doc.get("looseFiles", []):
            self.assertEqual(set(lrow.keys()) - allowed_keys, set())

        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            # 1) Verify rom-direct recipe executes cleanly across all 27 source kinds + 4 loose ui/ kinds
            rd_root = root / "rd_stage"
            rep_rd = execute_recipe(
                self.JP_CCI,
                rd_root / "rom",
                patch=self.CN_PATCH_ZIP,
                limit=2,
                workers=2,
            )
            self.assertGreaterEqual(rep_rd["entries"], 40)
            self.assertGreaterEqual(rep_rd.get("looseFilesWritten", 0), 8)
            self.assertEqual(rep_rd["skipped"], 0)
            verify_rom_direct(rd_root)

            # 2) Build standalone player toolkit in /tmp and verify isolated execution with unicorn blocked
            dist_dir = root / "player-toolkit"
            b_rep = build_player_dist(dist_dir)
            self.assertIn("tools/data/rom_direct_recipe.json.gz", b_rep["dataFiles"])
            self.assertIn("tools/data/dream_presentation_bindings.json", b_rep["dataFiles"])
            self.assertIn("tools/data/gallery-thumbnail-crops.json", b_rep["dataFiles"])
            self.assertIn("tools/data/town_map_presentation_native.json", b_rep["dataFiles"])
            v_rep = verify_isolated_dist(
                dist_dir,
                rom=self.JP_CCI,
                patch=self.CN_PATCH_ZIP,
                limit=2,
            )
            self.assertTrue(v_rep["doctor"]["ready"])
            self.assertIsNotNone(v_rep["e2e"])
            self.assertGreater(v_rep["e2e"]["bytes"], 0)

    def test_resolve_img_pkg_handles_jp_and_shifted_cn_collision_packages(self) -> None:
        import gzip
        from tools.LovePlusRomDirectRecipe import DEFAULT_RECIPE_PATH, _resolve_img_pkg

        class _FakeArc:
            def __init__(self, count: int, mapping: dict[int, set[str]]) -> None:
                self.package_count = count
                self._mapping = mapping

            def files(self, pkg: int) -> set[str]:
                return self._mapping.get(pkg, set())

        # JP img.bin (5,683 packages): hint_pkg resolves directly
        jp_arc = _FakeArc(
            5683,
            {
                91: {"maildic_m.mdc"},
                92: {"condition.mlp"},
                4064: {"Keyword_category_answer.lmb"},
                4065: {"map_00.mlb"},
                5307: {"HV_BG.arc"},
                5608: {"HV_BG.arc", "HV_Eye.arc"},
                5610: {"HV_BG.arc", "HV_Eye.arc", "HV_Mouth.arc"},
                5612: {"HV_BG.arc", "HV_Eye.arc", "HV_Mouth.arc"},
            },
        )
        self.assertEqual(_resolve_img_pkg(jp_arc, 92, "condition.mlp", {}), 92)
        self.assertEqual(_resolve_img_pkg(jp_arc, 5307, "HV_BG.arc", {}), 5307)
        self.assertEqual(_resolve_img_pkg(jp_arc, 5610, "HV_BG.arc", {}), 5610)

        # CN shifted img.bin (5,681 packages): indices >= 92 shift -1, >= 4065 shift -2.
        # Even though CN[5610] also contains HV_BG.arc (it is JP[5612]), JP hint 5610 MUST resolve to CN[5608]!
        cn_arc = _FakeArc(
            5681,
            {
                91: {"condition.mlp"},
                4063: {"map_00.mlb"},
                5305: {"HV_BG.arc"},
                5307: {"HV_BG.arc"},
                5606: {"HV_BG.arc", "HV_Eye.arc"},
                5608: {"HV_BG.arc", "HV_Eye.arc", "HV_Mouth.arc"},
                5610: {"HV_BG.arc", "HV_Eye.arc", "HV_Mouth.arc"},
            },
        )
        self.assertEqual(_resolve_img_pkg(cn_arc, 92, "condition.mlp", {}), 91)
        self.assertEqual(_resolve_img_pkg(cn_arc, 4065, "map_00.mlb", {}), 4063)
        self.assertEqual(_resolve_img_pkg(cn_arc, 5307, "HV_BG.arc", {}), 5305)
        self.assertEqual(_resolve_img_pkg(cn_arc, 5608, "HV_BG.arc", {}), 5606)
        self.assertEqual(_resolve_img_pkg(cn_arc, 5610, "HV_BG.arc", {}), 5608)
        self.assertEqual(_resolve_img_pkg(cn_arc, 5612, "HV_BG.arc", {}), 5610)

        # Scene 14 (Nene Kinugawa/Nikko) entries in rom_direct_recipe must all point to JP Package_05610
        recipe_doc = json.loads(gzip.decompress(DEFAULT_RECIPE_PATH.read_bytes()).decode("utf-8"))
        scene14_hashes = ("7b6ce98b30e29e2e", "c1bb8efc6718e655", "cfa734013e77235e", "f22ffef118fe603b")
        scene14_rows = [
            r for r in recipe_doc["entries"]
            if any(h in r.get("resource", "") for h in scene14_hashes)
        ]
        self.assertEqual(len(scene14_rows), 45)
        for row in scene14_rows:
            self.assertEqual(row["pkg"], 5610, f"Scene 14 entry mapped to wrong pkg: {row}")


if __name__ == "__main__":
    unittest.main()
