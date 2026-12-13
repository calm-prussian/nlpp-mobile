"""Unit tests for the 5-step Resource Builder engine, .lpk format, and App/Resource version contract."""
from __future__ import annotations

import hashlib
import json
import struct
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

from unittest.mock import patch

from tools.LovePlusPlayerPack import verify_lpk
from tools.LovePlusRomDirectPack import LPAR_MAGIC, SCHEMA as ROM_INDEX_SCHEMA
from tools.resource_builder import (
    BuilderError,
    build_final_resource_lpk,
    clear_rom_checkpoint,
    create_extra_lpk,
    inspect_rom_checkpoint,
    load_resource_contract,
    run_rom_rebuild_step,
    validate_extra_input,
    validate_patch_input,
    validate_rom_file,
)

ROOT = Path(__file__).resolve().parents[1]


def _build_synthetic_ncch(
    *,
    encrypted: bool = False,
    product_code: str = "CTR-P-BLPJ",
    title_id: int = 0x00040000000F4E00,
    romfs_entries: dict[str, bytes] | None = None,
    include_code: bool = True,
) -> bytes:
    """Construct a minimal valid 3DS NCCH image in memory for fast, zero-copyright ROM validation tests."""
    media = 0x200
    if romfs_entries is None:
        romfs_entries = {
            "img.bin": b"PACK_DUMMY",
            "Plus/Sound/Siren14voice.bin": b"IDX",
            "Plus/Sound/Siren14Voice.dpb": b"0" * 16,
            "Plus/Sound/Siren14Voice.spp": b"SPP",
            "Plus/Sound/NLPP.bcsar": b"CSAR",
            "script/bin/script/p000.sbin2": b"SBN2",
            "SystemData/TextResource/textresource_jpn.trb": b"TRB",
        }

    # Build ExeFS section
    exefs_hdr = bytearray(0x200)
    exefs_body = bytearray()
    if include_code:
        code_payload = b"\x00\x00\x00\x00" * 4
        struct.pack_into("<8sII", exefs_hdr, 0, b".code\x00\x00\x00", 0, len(code_payload))
        exefs_body.extend(code_payload)
    while len(exefs_body) % media:
        exefs_body.append(0)
    exefs_bytes = bytes(exefs_hdr + exefs_body)

    # Build flat RomFS Level 3 directory/file metadata tables
    dirs: dict[str, list[str]] = {"": []}
    files_in_dir: dict[str, list[tuple[str, bytes]]] = {"": []}
    for rel, data in sorted(romfs_entries.items()):
        parts = rel.split("/")
        cur = ""
        for seg in parts[:-1]:
            nxt = f"{cur}/{seg}" if cur else seg
            if nxt not in dirs:
                dirs[cur].append(nxt)
                dirs[nxt] = []
                files_in_dir[nxt] = []
            cur = nxt
        files_in_dir[cur].append((parts[-1], data))

    # Compute dir offsets first
    dir_order = [""]
    queue = [""]
    while queue:
        d = queue.pop(0)
        for ch in dirs[d]:
            dir_order.append(ch)
            queue.append(ch)

    dir_offsets: dict[str, int] = {}
    cursor = 0
    for d in dir_order:
        dir_offsets[d] = cursor
        name_u16 = (d.split("/")[-1] if d else "").encode("utf-16-le")
        rec_len = 24 + ((len(name_u16) + 3) & ~3)
        cursor += rec_len

    file_meta = bytearray()
    file_data = bytearray()
    first_file_of_dir: dict[str, int] = {}
    for d in dir_order:
        items = files_in_dir[d]
        if not items:
            first_file_of_dir[d] = 0xFFFFFFFF
            continue
        offsets_f = []
        f_cur = len(file_meta)
        for fname, _fdata in items:
            offsets_f.append(f_cur)
            u16 = fname.encode("utf-16-le")
            f_cur += 32 + ((len(u16) + 3) & ~3)
        first_file_of_dir[d] = offsets_f[0]
        for idx, (fname, fdata) in enumerate(items):
            sib = offsets_f[idx + 1] if idx + 1 < len(offsets_f) else 0xFFFFFFFF
            u16 = fname.encode("utf-16-le")
            d_off = len(file_data)
            file_data.extend(fdata)
            while len(file_data) % 16:
                file_data.append(0)
            rec = bytearray(32 + ((len(u16) + 3) & ~3))
            struct.pack_into("<IIQQII", rec, 0, dir_offsets[d], sib, d_off, len(fdata), 0xFFFFFFFF, len(u16))
            rec[32 : 32 + len(u16)] = u16
            file_meta.extend(rec)

    dir_meta = bytearray()
    for d in dir_order:
        parent = "" if "/" not in d else d.rsplit("/", 1)[0]
        parent_off = 0 if d == "" else dir_offsets[parent]
        sib_off = 0xFFFFFFFF
        if d != "":
            ch_list = dirs[parent]
            pos = ch_list.index(d)
            if pos + 1 < len(ch_list):
                sib_off = dir_offsets[ch_list[pos + 1]]
        first_child = dir_offsets[dirs[d][0]] if dirs[d] else 0xFFFFFFFF
        name_u16 = (d.split("/")[-1] if d else "").encode("utf-16-le")
        rec = bytearray(24 + ((len(name_u16) + 3) & ~3))
        struct.pack_into("<6I", rec, 0, parent_off, sib_off, first_child, first_file_of_dir[d], 0xFFFFFFFF, len(name_u16))
        rec[24 : 24 + len(name_u16)] = name_u16
        dir_meta.extend(rec)

    dir_hash = b"\xff\xff\xff\xff"
    file_hash = b"\xff\xff\xff\xff"
    hdr_len = 0x28
    d_hash_off = hdr_len
    d_meta_off = d_hash_off + len(dir_hash)
    f_hash_off = d_meta_off + len(dir_meta)
    f_meta_off = f_hash_off + len(file_hash)
    data_off = (f_meta_off + len(file_meta) + 15) & ~15
    l3_header = struct.pack(
        "<10I",
        hdr_len,
        d_hash_off,
        len(dir_hash),
        d_meta_off,
        len(dir_meta),
        f_hash_off,
        len(file_hash),
        f_meta_off,
        len(file_meta),
        data_off,
    )
    level3 = bytearray(data_off)
    level3[0:hdr_len] = l3_header
    level3[d_hash_off : d_hash_off + len(dir_hash)] = dir_hash
    level3[d_meta_off : d_meta_off + len(dir_meta)] = dir_meta
    level3[f_hash_off : f_hash_off + len(file_hash)] = file_hash
    level3[f_meta_off : f_meta_off + len(file_meta)] = file_meta
    level3.extend(file_data)

    # Wrap Level 3 at offset 0x1000 inside an IVFC container
    ivfc = bytearray(0x1000)
    ivfc[0:4] = b"IVFC"
    struct.pack_into("<II", ivfc, 4, 0x10000, 0x20)
    struct.pack_into("<QQI", ivfc, 0x0C, 0, 0x1000, 12)
    struct.pack_into("<QQI", ivfc, 0x24, 0, 0x1000, 12)
    struct.pack_into("<QQI", ivfc, 0x3C, 0, len(level3), 12)
    ivfc.extend(level3)
    while len(ivfc) % media:
        ivfc.append(0)
    romfs_bytes = bytes(ivfc)

    ncch_hdr = bytearray(0x200)
    ncch_hdr[0x100:0x104] = b"NCCH"
    exefs_off_mu = 1
    exefs_len_mu = len(exefs_bytes) // media
    romfs_off_mu = exefs_off_mu + exefs_len_mu
    romfs_len_mu = len(romfs_bytes) // media
    total_mu = romfs_off_mu + romfs_len_mu
    struct.pack_into("<IQ", ncch_hdr, 0x104, total_mu, title_id)
    prod_b = product_code.encode("ascii")[:16]
    ncch_hdr[0x150 : 0x150 + len(prod_b)] = prod_b
    ncch_hdr[0x188 + 7] = 0x00 if encrypted else 0x04
    struct.pack_into("<II", ncch_hdr, 0x1A0, exefs_off_mu, exefs_len_mu)
    struct.pack_into("<II", ncch_hdr, 0x1B0, romfs_off_mu, romfs_len_mu)
    return bytes(ncch_hdr) + exefs_bytes + romfs_bytes


def _create_minimal_rom_dir(rom_dir: Path, version: str = "1.0.0") -> None:
    """Create a valid minimal rebuilt rom/ folder with catalog.json and rom-index.json + .lpar."""
    (rom_dir / "packs").mkdir(parents=True, exist_ok=True)
    (rom_dir / "scene-data").mkdir(parents=True, exist_ok=True)
    scene_payload = b"LPSD_TEST_PAYLOAD"
    scene_file = rom_dir / "scene-data/scenes.pack"
    scene_file.write_bytes(scene_payload)

    shard_payload = LPAR_MAGIC + b'{"ok":true}'
    shard_file = rom_dir / "packs/runtime-000.lpar"
    shard_file.write_bytes(shard_payload)

    rom_index = {
        "schema": ROM_INDEX_SCHEMA,
        "packs": [
            {
                "path": "rom/packs/runtime-000.lpar",
                "size": len(shard_payload),
                "sha256": hashlib.sha256(shard_payload).hexdigest(),
            }
        ],
        "entries": [
            {
                "resource": "LovePlusDemo/Runtime/Test",
                "pack": "rom/packs/runtime-000.lpar",
                "offset": len(LPAR_MAGIC),
                "length": len(shard_payload) - len(LPAR_MAGIC),
                "kind": "text",
                "format": "json",
            }
        ],
    }
    (rom_dir / "rom-index.json").write_text(json.dumps(rom_index), encoding="utf-8")

    catalog = {
        "schema": "loveplus-external-content-v1",
        "runtimeVersion": 1,
        "contentVersion": version,
        "packages": [
            {
                "id": "core",
                "dependencies": [],
                "files": [
                    {
                        "id": "scene-data-pack",
                        "path": "scene-data/scenes.pack",
                        "size": len(scene_payload),
                        "sha256": hashlib.sha256(scene_payload).hexdigest(),
                    }
                ],
            }
        ],
    }
    (rom_dir / "catalog.json").write_text(json.dumps(catalog), encoding="utf-8")


class ResourceBuilderTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)

    def test_shared_resource_contract_matches_unity_runtime(self) -> None:
        contract = load_resource_contract()
        self.assertEqual(contract.resource_version, "1.0.0")
        self.assertEqual(contract.builder_version, "1.0.0")
        self.assertEqual(contract.pack_extension, ".lpk")
        self.assertEqual(contract.full_pack_filename, "LovePlus-resources-1.0.0.lpk")
        self.assertEqual(contract.extra_pack_name, "extra.lpk")

        cs_src = (ROOT / "Assets/LovePlusRuntime/Runtime/LovePlusOfflineContent.cs").read_text(encoding="utf-8")
        self.assertIn(f'DefaultRequiredResourceVersion = "{contract.resource_version}"', cs_src)
        self.assertIn('ContractResourcePath = "LovePlusDemo/Runtime/resource_contract"', cs_src)

    def test_step1_rom_validation_detects_valid_encrypted_and_wrong_game(self) -> None:
        valid_rom = self.root / "nlpp_decrypted.cci"
        valid_rom.write_bytes(_build_synthetic_ncch())
        res_ok = validate_rom_file(valid_rom)
        self.assertTrue(res_ok.ok, res_ok.error)
        self.assertEqual(res_ok.product_code, "CTR-P-BLPJ")
        self.assertIn("镜像校验通过", res_ok.summary)

        enc_rom = self.root / "nlpp_encrypted.cia"
        enc_rom.write_bytes(_build_synthetic_ncch(encrypted=True))
        res_enc = validate_rom_file(enc_rom)
        self.assertFalse(res_enc.ok)
        self.assertIn("未解密", res_enc.error)

        wrong_rom = self.root / "old_loveplus.cci"
        wrong_rom.write_bytes(_build_synthetic_ncch(product_code="CTR-P-ALPJ", romfs_entries={"dummy.bin": b"123"}))
        res_wrong = validate_rom_file(wrong_rom)
        self.assertFalse(res_wrong.ok)
        self.assertIn("不是完整的 3DS《New Love Plus+》", res_wrong.error)

    def test_step2_patch_validation_supports_zip_nested_folder_and_skip(self) -> None:
        skip_res = validate_patch_input(None)
        self.assertTrue(skip_res.ok)
        self.assertTrue(skip_res.skipped)

        # Nested directory patch (with an outer wrapper folder from user extraction)
        patch_dir = self.root / "unzipped_patch/NLPP_CHN_2.2.1"
        (patch_dir / "SystemData/TextResource").mkdir(parents=True)
        (patch_dir / "SystemData/TextResource/textresource_jpn.trb").write_bytes(b"CN_TRB")
        (patch_dir / "script/bin/script").mkdir(parents=True)
        (patch_dir / "script/bin/script/p000.sbin2").write_bytes(b"CN_SBN2")
        dir_res = validate_patch_input(self.root / "unzipped_patch")
        self.assertTrue(dir_res.ok, dir_res.error)
        self.assertEqual(dir_res.overlay_file_count, 2)
        self.assertTrue(dir_res.has_text_resource)
        self.assertEqual(dir_res.script_file_count, 1)

        # ZIP patch
        patch_zip = self.root / "patch.zip"
        with zipfile.ZipFile(patch_zip, "w") as zf:
            zf.writestr("luma/titles/00040000000F4E00/romfs/img.bin", b"CN_IMG")
            zf.writestr("luma/titles/00040000000F4E00/romfs/SystemData/TextResource/textresource_jpn.trb", b"CN_TRB")
        zip_res = validate_patch_input(patch_zip)
        self.assertTrue(zip_res.ok, zip_res.error)
        self.assertEqual(zip_res.overlay_file_count, 2)
        self.assertTrue(zip_res.has_img_bin)

        # Unrelated ZIP rejected
        unrelated_zip = self.root / "photos.zip"
        with zipfile.ZipFile(unrelated_zip, "w") as zf:
            zf.writestr("vacation/photo1.jpg", b"1234")
        bad_zip_res = validate_patch_input(unrelated_zip)
        self.assertFalse(bad_zip_res.ok)
        self.assertIn("未在该补丁中发现", bad_zip_res.error)

    def test_step4_and_step5_extra_lpk_merge_and_rom_cleanup_toggle(self) -> None:
        contract = load_resource_contract()
        rom_dir = self.root / "workspace/rom"
        _create_minimal_rom_dir(rom_dir, version=contract.resource_version)

        # Prepare a loose extra/ redraw directory (images only)
        extra_dir = self.root / "my_extra"
        (extra_dir / "HighDefinition/Backgrounds/Package_00000").mkdir(parents=True)
        (extra_dir / "UI/ProfileInput").mkdir(parents=True)
        bg_bytes = b"\xff\xd8\xff\xe0FAKE_JPG"
        ui_bytes = b"\x89PNG\r\n\x1a\nFAKE_PNG"
        (extra_dir / "HighDefinition/Backgrounds/Package_00000/bg_0001.jpg").write_bytes(bg_bytes)
        (extra_dir / "UI/ProfileInput/paper.png").write_bytes(ui_bytes)

        # Non-image file inside extra/ must be rejected cleanly
        bad_txt = extra_dir / "readme.txt"
        bad_txt.write_text("not an image", encoding="utf-8")
        bad_chk = validate_extra_input(extra_dir)
        self.assertFalse(bad_chk.ok)
        self.assertIn("仅允许包含图片文件", bad_chk.error)
        bad_txt.unlink()

        dir_chk = validate_extra_input(extra_dir)
        self.assertTrue(dir_chk.ok, dir_chk.error)
        self.assertEqual(dir_chk.image_count, 2)
        self.assertEqual(dir_chk.background_count, 1)
        self.assertEqual(dir_chk.ui_count, 1)

        # Export extra/ folder into shareable extra.lpk and validate it
        extra_lpk = self.root / "shared_extra.lpk"
        extra_manifest = create_extra_lpk(extra_dir, extra_lpk)
        self.assertEqual(extra_manifest["group"], "extra")
        lpk_chk = validate_extra_input(extra_lpk)
        self.assertTrue(lpk_chk.ok, lpk_chk.error)
        self.assertEqual(lpk_chk.mode, "lpk")
        self.assertEqual(lpk_chk.image_count, 2)

        # Step 5A: Merge rom/ + loose extra/ folder, default keep rom/ (delete_rom_after=False)
        out_a = self.root / "out_a"
        final_a = build_final_resource_lpk(rom_dir, out_a, extra_source=extra_dir, delete_rom_after=False)
        self.assertEqual(final_a.output_lpk.name, contract.full_pack_filename)
        self.assertTrue(rom_dir.is_dir(), "rom/ must be preserved by default")
        self.assertFalse(final_a.rom_deleted)
        manifest_a = verify_lpk(final_a.output_lpk, allow_extra=False, verify_hashes=True)
        paths_a = {r["path"] for r in manifest_a["files"]}
        self.assertIn("rom/rom-index.json", paths_a)
        self.assertIn("extra/HighDefinition/Backgrounds/Package_00000/bg_0001.jpg", paths_a)
        self.assertIn("extra/HighDefinition/UI/ProfileInput/paper.png", paths_a)

        # Full pack must be rejected if someone mistakenly selects it in Step 4 as extra.lpk
        mistaken_extra = validate_extra_input(final_a.output_lpk)
        self.assertFalse(mistaken_extra.ok)
        self.assertIn("完整游戏资源包", mistaken_extra.error)

        # Step 5B: Merge rom/ + shared extra.lpk with delete_rom_after=True
        out_b = self.root / "out_b"
        final_b = build_final_resource_lpk(rom_dir, out_b, extra_source=extra_lpk, delete_rom_after=True)
        self.assertTrue(final_b.rom_deleted)
        self.assertFalse(rom_dir.exists(), "rom/ must be deleted when user checks delete_rom_after")
        manifest_b = verify_lpk(final_b.output_lpk, allow_extra=False, verify_hashes=True)
        self.assertEqual(manifest_a["contentId"], manifest_b["contentId"], "dir extra and extra.lpk must produce identical final .lpk contentId")

    def test_cli_version_and_pack_extra_only(self) -> None:
        res = subprocess.run(
            [sys.executable, "-m", "tools.resource_builder", "--version"],
            cwd=str(ROOT),
            capture_output=True,
            text=True,
            check=True,
        )
        doc = json.loads(res.stdout)
        self.assertEqual(doc["builderVersion"], "1.0.0")
        self.assertEqual(doc["fullPackFilename"], "LovePlus-resources-1.0.0.lpk")

    def test_step3_checkpoint_resume_skips_completed_stages_and_invalidates_on_changed_rom(self) -> None:
        rom_a = self.root / "rom_a.cci"
        rom_b = self.root / "rom_b.cci"
        rom_a.write_bytes(_build_synthetic_ncch())
        rom_b.write_bytes(_build_synthetic_ncch(product_code="CTR-P-BLPJ", romfs_entries={
            "img.bin": b"DIFFERENT_ROM_BYTES",
            "Plus/Sound/Siren14voice.bin": b"IDX2",
            "Plus/Sound/Siren14Voice.dpb": b"0" * 16,
            "Plus/Sound/Siren14Voice.spp": b"SPP2",
            "Plus/Sound/NLPP.bcsar": b"CSAR2",
            "script/bin/script/p000.sbin2": b"SBN2",
            "SystemData/TextResource/textresource_jpn.trb": b"TRB",
        }))
        ws = self.root / "ws_resume"
        calls: list[str] = []
        fail_scenarios_once = True

        def fake_voice(rom, out_dir, decoder, **kw):
            calls.append("voice-vorbis")
            vdir = out_dir / "audio/voice/all"
            vdir.mkdir(parents=True, exist_ok=True)
            (vdir / "index.json").write_text('{"entry_count":1,"packs":[]}', encoding="utf-8")
            return {"group": "voice-vorbis", "voices": 1}

        def fake_bgm(rom, stage, **kw):
            calls.append("audio-bgm")
            rdir = stage / "audio/streaming/LovePlusAudio/random_source"
            rdir.mkdir(parents=True, exist_ok=True)
            (stage / "audio/rom_audio_rebuild_report.json").write_text("{}", encoding="utf-8")
            (rdir / "random_audio_runtime_contract_v1.json").write_text("{}", encoding="utf-8")
            return {"group": "audio-bgm"}

        def fake_scenarios(rom, stage, **kw):
            nonlocal fail_scenarios_once
            calls.append("scenarios-data")
            if fail_scenarios_once:
                fail_scenarios_once = False
                raise RuntimeError("模拟中途异常中断")
            (stage / "scenarios").mkdir(parents=True, exist_ok=True)
            (stage / "scene-data").mkdir(parents=True, exist_ok=True)
            (stage / "native").mkdir(parents=True, exist_ok=True)
            (stage / "scenarios/catalog.json").write_text("{}", encoding="utf-8")
            (stage / "scene-data/scene_data_index_v1.json").write_text("{}", encoding="utf-8")
            (stage / "native/NativeLipSync.bytes").write_bytes(b"LIPSYNC")
            return {"group": "scenarios-data"}

        fake_env = type("Env", (), {"ready": True, "siren_decoder": rom_a, "ffmpeg_binary": rom_a, "missing_reason": ""})()

        with (
            patch("tools.resource_builder.backend.configure_bundled_environment", return_value=fake_env),
            patch("tools.LovePlusPlayerResources.rebuild_voice_vorbis", side_effect=fake_voice),
            patch("tools.LovePlusRomRebuild.rebuild_audio_bgm", side_effect=fake_bgm),
            patch("tools.LovePlusRomRebuild.rebuild_scenarios_data", side_effect=fake_scenarios),
            patch("tools.LovePlusRomRebuild.DEFAULT_FFMPEG", rom_a),
            patch("tools.LovePlusRomDirectRecipe.execute_recipe") as mock_recipe,
        ):
            def fake_exec_recipe(rom, stage, **kw):
                calls.append("rom-direct-packs")
                _create_minimal_rom_dir(stage)
                return {"packs": 1, "entries": 1}

            mock_recipe.side_effect = fake_exec_recipe
            groups_subset = ("voice-vorbis", "audio-bgm", "scenarios-data")

            # Run 1: crashes during scenarios-data AFTER voice-vorbis and audio-bgm succeeded
            with self.assertRaisesRegex(RuntimeError, "模拟中途异常中断"):
                run_rom_rebuild_step(rom_a, ws, groups=groups_subset, resume=True)

            self.assertEqual(calls, ["voice-vorbis", "audio-bgm", "scenarios-data"])

            # Checkpoint must be detected and match rom_a, but NOT match rom_b
            ckpt_ok = inspect_rom_checkpoint(ws, rom_a, groups=groups_subset)
            self.assertTrue(ckpt_ok.exists)
            self.assertTrue(ckpt_ok.matches_inputs)
            self.assertEqual(ckpt_ok.completed_groups, ("voice-vorbis", "audio-bgm"))
            self.assertIn("继续上次解包", ckpt_ok.summary)

            ckpt_mismatch = inspect_rom_checkpoint(ws, rom_b, groups=groups_subset)
            self.assertTrue(ckpt_mismatch.exists)
            self.assertFalse(ckpt_mismatch.matches_inputs)

            # Run 2: resume with rom_a -> voice-vorbis and audio-bgm MUST NOT run again!
            calls.clear()
            res = run_rom_rebuild_step(rom_a, ws, groups=groups_subset, resume=True)
            self.assertEqual(calls, ["scenarios-data", "rom-direct-packs"])
            self.assertTrue(res.rom_dir.is_dir())
            self.assertFalse(inspect_rom_checkpoint(ws, rom_a, groups=groups_subset).exists)

            clear_rom_checkpoint(ws)

    def test_voice_vorbis_mid_shard_interrupt_and_resume_is_byte_identical(self) -> None:
        from tools.LovePlusPlayerResources import rebuild_voice_vorbis, resolve_siren_decoder

        real_rom = ROOT / "game/3ds_loveplus+.cci"
        dec = resolve_siren_decoder()
        if not (real_rom.is_file() and dec.is_file()):
            self.skipTest("Local ROM or Siren14 decoder not present")

        # 1) Uninterrupted baseline of 6 voices across multiple small shards (shard_bytes=8192)
        base_out = self.root / "voice_baseline"
        rebuild_voice_vorbis(real_rom, base_out, dec, limit=6, workers=2, shard_bytes=8192)

        # 2) Interrupted run: cancel immediately after first batch (at < 6 voices), then resume!
        ckpt_dir = self.root / "voice_ckpt"
        resumed_out = self.root / "voice_resumed"
        cancel_flag = False

        def on_prog(done: int, total: int) -> None:
            nonlocal cancel_flag
            if done >= 2:
                cancel_flag = True

        with self.assertRaises(InterruptedError):
            rebuild_voice_vorbis(
                real_rom,
                resumed_out,
                dec,
                limit=6,
                workers=1,
                shard_bytes=8192,
                on_progress=on_prog,
                is_cancelled=lambda: cancel_flag,
                checkpoint_dir=ckpt_dir,
            )

        self.assertTrue((ckpt_dir / "voice_checkpoint.json").is_file())
        self.assertFalse(resumed_out.exists())

        # Resume from saved voice_checkpoint.json -> must finish remaining voices cleanly
        rebuild_voice_vorbis(
            real_rom,
            resumed_out,
            dec,
            limit=6,
            workers=2,
            shard_bytes=8192,
            checkpoint_dir=ckpt_dir,
        )
        self.assertFalse((ckpt_dir / "voice_checkpoint.json").exists())

        base_idx = json.loads((base_out / "audio/voice/all/index.json").read_text(encoding="utf-8"))
        res_idx = json.loads((resumed_out / "audio/voice/all/index.json").read_text(encoding="utf-8"))
        self.assertEqual(base_idx["entry_count"], 6)
        self.assertEqual(res_idx["entry_count"], 6)
        self.assertEqual([e["id"] for e in base_idx["entries"]], [e["id"] for e in res_idx["entries"]])
        self.assertEqual([p["length"] for p in base_idx["packs"]], [p["length"] for p in res_idx["packs"]])
        # Verify every shard's recorded SHA-256 matches its actual on-disk bytes after mid-shard truncate+resume!
        for p_rec in res_idx["packs"]:
            shard_bytes = (resumed_out / "audio/voice/all" / p_rec["name"]).read_bytes()
            self.assertEqual(len(shard_bytes), p_rec["length"])
            self.assertEqual(hashlib.sha256(shard_bytes).hexdigest(), p_rec["sha256"])

    def test_random_audio_pcg32_and_variant_seed_determinism(self) -> None:
        from tools.LovePlusRandomAudio import PortablePcg32, stable_random_variant_seed

        # Must match the verified seeds recorded in unity-assets/bootstrap/LovePlusDemo/Runtime/unity_audio_v1.json
        self.assertEqual(stable_random_variant_seed("LP2_CTR", 853, 0), 10296167716846661394)
        self.assertEqual(stable_random_variant_seed("LP2_CTR", 853, 1), 5347035670726536397)
        self.assertEqual(stable_random_variant_seed("LP2_CTR", 856, 0), 18188516727334496026)

        rng_a = PortablePcg32(0x01000355)
        rng_b = PortablePcg32(0x01000355)
        seq_a = [rng_a.next_inclusive(0, 7) for _ in range(16)]
        seq_b = [rng_b.next_inclusive(0, 7) for _ in range(16)]
        self.assertEqual(seq_a, seq_b)
        self.assertTrue(all(0 <= v <= 7 for v in seq_a))

    def test_cross_platform_libvorbis_mono_voice_is_byte_identical(self) -> None:
        from tools.LovePlusAudioStream import ffmpeg_has_libvorbis
        from tools.LovePlusPlayerResources import _detect_vorbis_encoder, rebuild_voice_vorbis
        from tools.resource_builder.backend import configure_bundled_environment

        env = configure_bundled_environment()
        real_rom = ROOT / "game/3ds_loveplus+.cci"
        if not (env.ready and env.siren_decoder and env.ffmpeg_binary and real_rom.is_file()):
            self.skipTest("Bundled FFmpeg or local ROM not present")

        # Bundled FFmpeg must carry statically linked libvorbis (not stereo-only native vorbis)
        self.assertTrue(ffmpeg_has_libvorbis(str(env.ffmpeg_binary)))
        kind, _bin = _detect_vorbis_encoder(prefer_ffmpeg=True)
        self.assertEqual(kind, "ffmpeg-libvorbis")

        out_a = self.root / "voice_xp_a"
        out_b = self.root / "voice_xp_b"
        rebuild_voice_vorbis(real_rom, out_a, env.siren_decoder, limit=4, workers=2, prefer_ffmpeg=True)
        rebuild_voice_vorbis(real_rom, out_b, env.siren_decoder, limit=4, workers=2, prefer_ffmpeg=True)

        idx_a = json.loads((out_a / "audio/voice/all/index.json").read_text(encoding="utf-8"))
        self.assertEqual(idx_a["entry_count"], 4)
        self.assertTrue(all(e["channels"] == 1 for e in idx_a["entries"]))
        self.assertEqual(
            (out_a / "audio/voice/all/voice-000.lpar").read_bytes(),
            (out_b / "audio/voice/all/voice-000.lpar").read_bytes(),
        )

    def test_standalone_extra_lpk_pack_and_unpack_roundtrip(self) -> None:
        from tools.resource_builder.backend import (
            BuilderError,
            create_extra_lpk,
            pack_resource_folder_to_lpk,
            unpack_extra_lpk,
        )

        extra_src = self.root / "extra_src"
        (extra_src / "HighDefinition/Backgrounds").mkdir(parents=True)
        (extra_src / "UI/Common").mkdir(parents=True)
        bg_bytes = b"\xff\xd8\xff\xe0TEST_BG_JPEG"
        ui_bytes = b"\x89PNG\r\n\x1a\nTEST_UI_PNG"
        (extra_src / "HighDefinition/Backgrounds/bg01.jpg").write_bytes(bg_bytes)
        (extra_src / "UI/Common/icon.png").write_bytes(ui_bytes)

        extra_lpk = self.root / "extra.lpk"
        create_extra_lpk(extra_src, extra_lpk)
        self.assertTrue(extra_lpk.is_file())

        unpacked_dir = self.root / "extra_unpacked"
        res = unpack_extra_lpk(extra_lpk, unpacked_dir)
        self.assertEqual(res.group, "extra")
        self.assertEqual(res.file_count, 2)
        self.assertEqual((unpacked_dir / "HighDefinition/Backgrounds/bg01.jpg").read_bytes(), bg_bytes)
        self.assertEqual((unpacked_dir / "HighDefinition/UI/Common/icon.png").read_bytes(), ui_bytes)

        # Unpacked folder must round-trip cleanly back into extra.lpk
        repacked_lpk = self.root / "extra_repacked.lpk"
        create_extra_lpk(unpacked_dir, repacked_lpk)
        self.assertTrue(repacked_lpk.is_file())

        # Full resource .lpk must be rejected by unpack_extra_lpk with a clear message
        full_src = self.root / "full_src"
        _create_minimal_rom_dir(full_src / "rom")
        full_lpk = self.root / "LovePlus-resources-1.0.0.lpk"
        pack_resource_folder_to_lpk(full_src, full_lpk)
        with self.assertRaisesRegex(BuilderError, "完整游戏资源包"):
            unpack_extra_lpk(full_lpk, self.root / "wrong_out")

    def test_standalone_full_lpk_unpack_edit_repack_and_structural_error_checks(self) -> None:
        from tools.LovePlusPlayerPack import verify_lpk
        from tools.resource_builder.backend import (
            BuilderError,
            create_extra_lpk,
            pack_resource_folder_to_lpk,
            unpack_full_resource_lpk,
            validate_full_lpk,
            validate_resource_folder_for_pack,
        )

        # Build a realistic minimal resource/ tree with rom/ + extra/
        src_res = self.root / "resource_orig"
        _create_minimal_rom_dir(src_res / "rom")
        (src_res / "extra/HighDefinition/UI").mkdir(parents=True)
        (src_res / "extra/HighDefinition/UI/btn.png").write_bytes(b"\x89PNG\r\n\x1a\nORIG_BTN")

        # 1) Pack resource/ -> LovePlus-resources-1.0.0.lpk
        lpk_1 = self.root / "LovePlus-resources-1.0.0.lpk"
        chk_ok = validate_resource_folder_for_pack(src_res)
        self.assertTrue(chk_ok.ok, chk_ok.error)
        pack_res1 = pack_resource_folder_to_lpk(src_res, lpk_1)
        self.assertEqual(pack_res1.extra_file_count, 1)
        self.assertTrue(validate_full_lpk(lpk_1).ok)
        verify_lpk(lpk_1, allow_extra=False, verify_hashes=True)

        # 2) Unpack .lpk back into a clean folder
        restored = self.root / "resource_restored"
        unp = unpack_full_resource_lpk(lpk_1, restored)
        self.assertEqual(unp.group, "all")
        self.assertTrue((restored / "rom/rom-index.json").is_file())
        self.assertTrue((restored / "extra/HighDefinition/UI/btn.png").is_file())

        # 3) Modify file content inside rom/ WITHOUT updating old catalog.json SHA-256 -> MUST still pass (no MD5 check!)
        (restored / "rom/scene-data/scenes.pack").write_bytes(b"LPSD_USER_MODIFIED_PAYLOAD_LONGER")
        chk_mod = validate_resource_folder_for_pack(restored)
        self.assertTrue(chk_mod.ok, chk_mod.error)
        lpk_2 = self.root / "LovePlus-resources-repacked.lpk"
        pack_resource_folder_to_lpk(restored, lpk_2)
        verify_lpk(lpk_2, allow_extra=False, verify_hashes=True)

        # 4) Missing file listed in catalog.json -> MUST fail with missing-file error
        (restored / "rom/scene-data/scenes.pack").unlink()
        chk_missing = validate_resource_folder_for_pack(restored)
        self.assertFalse(chk_missing.ok)
        self.assertIn("缺失", chk_missing.error)
        with self.assertRaises(BuilderError):
            pack_resource_folder_to_lpk(restored, self.root / "should_fail.lpk")
        (restored / "rom/scene-data/scenes.pack").write_bytes(b"LPSD_RESTORED")

        # 5) Corrupted PNG header inside extra/ -> MUST fail with format error
        (restored / "extra/HighDefinition/UI/btn.png").write_bytes(b"NOT_A_VALID_PNG_HEADER")
        chk_bad_png = validate_resource_folder_for_pack(restored)
        self.assertFalse(chk_bad_png.ok)
        self.assertIn("PNG 文件头损坏", chk_bad_png.error)
        (restored / "extra/HighDefinition/UI/btn.png").write_bytes(b"\x89PNG\r\n\x1a\nFIXED")

        # 6) Corrupted OGG header inside rom/ -> MUST fail with format error
        ogg_file = restored / "rom/audio/portable/streams/test.ogg"
        ogg_file.parent.mkdir(parents=True, exist_ok=True)
        ogg_file.write_bytes(b"BAD_AUDIO_BYTES")
        chk_bad_ogg = validate_resource_folder_for_pack(restored)
        self.assertFalse(chk_bad_ogg.ok)
        self.assertIn("OggS", chk_bad_ogg.error)
        ogg_file.unlink()

        # 7) Standalone extra.lpk must be rejected by validate_full_lpk / unpack_full_resource_lpk
        only_extra_lpk = self.root / "only_extra.lpk"
        create_extra_lpk(restored / "extra", only_extra_lpk)
        self.assertFalse(validate_full_lpk(only_extra_lpk).ok)
        with self.assertRaisesRegex(BuilderError, "高清扩展包"):
            unpack_full_resource_lpk(only_extra_lpk, self.root / "wrong_full_out")

    def test_rom_catalog_builder_and_runtime_subcatalog_validation(self) -> None:
        from tools.LovePlusExternalContent import CATALOG_SCHEMA, package_records
        from tools.LovePlusRomDirectPack import LPAR_MAGIC, SCHEMA as ROM_INDEX_SCHEMA
        from tools.LovePlusRomRebuild import _build_rom_catalog_from_stage
        from tools.resource_builder.backend import validate_resource_folder_for_pack

        stage = self.root / "rom_stage"
        files_to_create = {
            "scene-data/scene_data_index_v1.json": b'{"schema":"loveplus-scene-data-index-v1","entries":[]}',
            "scene-data/loveplus_scene_data_v1.pack": b"LPSD_PACK",
            "scenarios/catalog.json": json.dumps(
                {"schema": "loveplus-scenario-player-catalog-v1", "catalogVersion": "script-bank-all-v1", "entries": []}
            ).encode("utf-8"),
            "scenarios/script/a000.scenario.json.gz": b"\x1f\x8bTEST",
            "readable/script/a000.galgame.txt.gz": b"\x1f\x8bTEST",
            "backgrounds/background_assets_v1.json": b'{"schema":"loveplus-background-assets-v1"}',
            "backgrounds/background_all_assets_v1.json": b'{"schema":"loveplus-background-all-assets-v1"}',
            "backgrounds/dynamic/Package_00212/bg_move00_a.glb": b"glTF",
            "event_sprites/event_sprite_assets_v1.json": b'{"schema":"loveplus-event-sprite-assets-v1"}',
            "models/runtime/all/catalog.json": json.dumps(
                {
                    "schema": "loveplus-model-debug-catalog-v2",
                    "store_file_id": "model-debug-store",
                    "entries": [{"id": "manaka"}, {"id": "rinko"}, {"id": "nene"}],
                }
            ).encode("utf-8"),
            "models/runtime/all/model-assets.pack": b"LOVEPLUS_MODEL_PACK_V2\n",
            "models/face_layers/m_eye_uru.png": b"\x89PNG\r\n\x1a\nTEST",
            "performance/all/catalog.json": json.dumps(
                {
                    "schema": "loveplus-animation-debug-catalog-v1",
                    "animation_pack_file_id": "animation-pack-all",
                    "profiles": [],
                    "entries": [],
                }
            ).encode("utf-8"),
            "performance/all/loveplus_animations.lpap": b"LPAP_TEST",
            "performance/all/skeletons/manaka.bone": b"BONE",
            "performance/models/manaka_opening_presentation_animated.glb": b"glTF_M",
            "performance/models/rinko_opening_presentation_animated.glb": b"glTF_R",
            "performance/models/nene_opening_presentation_animated.glb": b"glTF_N",
            "audio/voice/all/index.json": b'{"packs":[]}',
            "images/all/index.json": b'{"packs":[]}',
            "rom-index.json": json.dumps({"schema": "loveplus-rom-direct-v1", "packs": [], "entries": []}).encode("utf-8"),
        }
        for rel, data in files_to_create.items():
            p = stage / rel
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_bytes(data)

        rep = _build_rom_catalog_from_stage(stage, "1.0.0")
        self.assertGreater(rep["packageCount"], 5)
        cat = json.loads((stage / "catalog.json").read_text(encoding="utf-8"))
        self.assertEqual(cat["schema"], CATALOG_SCHEMA)
        # Must pass strict LovePlusExternalContent C#-equivalent validation
        pkgs = {p["id"]: {f["id"]: f["path"] for f in p["files"]} for p in package_records(cat)}
        self.assertEqual(pkgs["core"]["scene-data-index"], "scene-data/scene_data_index_v1.json")
        self.assertEqual(pkgs["scenario-player"]["scenario-catalog"], "scenarios/catalog.json")
        self.assertEqual(pkgs["scenario-script-bank-all"]["script-a000"], "scenarios/script/a000.scenario.json.gz")
        self.assertEqual(pkgs["scenario-readable-script-bank-all"]["script-readable-a000"], "readable/script/a000.galgame.txt.gz")
        self.assertEqual(pkgs["background-data"]["background-assets"], "backgrounds/background_assets_v1.json")
        self.assertEqual(pkgs["dynamic-backgrounds"]["dynamic-Package_00212-bg_move00_a.glb"], "backgrounds/dynamic/Package_00212/bg_move00_a.glb")
        self.assertEqual(pkgs["event-sprite-data"]["event-sprite-assets"], "event_sprites/event_sprite_assets_v1.json")
        self.assertEqual(pkgs["model-baselines"]["model-debug-catalog"], "models/runtime/all/catalog.json")
        self.assertEqual(pkgs["model-baselines"]["model-debug-store"], "models/runtime/all/model-assets.pack")
        self.assertEqual(pkgs["model-baselines"]["manaka-eye-wet"], "models/face_layers/m_eye_uru.png")
        self.assertEqual(pkgs["performance-debug"]["animation-debug-catalog-all"], "performance/all/catalog.json")
        self.assertEqual(pkgs["performance-debug"]["animation-pack-all"], "performance/all/loveplus_animations.lpap")
        self.assertEqual(pkgs["performance-debug"]["animation-skeleton-manaka"], "performance/all/skeletons/manaka.bone")
        self.assertEqual(pkgs["performance-debug"]["performance-manaka-opening"], "performance/models/manaka_opening_presentation_animated.glb")
        self.assertEqual(pkgs["performance-debug"]["performance-rinko-opening"], "performance/models/rinko_opening_presentation_animated.glb")
        self.assertEqual(pkgs["performance-debug"]["performance-nene-opening"], "performance/models/nene_opening_presentation_animated.glb")
        self.assertEqual(pkgs["voice-library-all"]["voice-index"], "audio/voice/all/index.json")
        self.assertEqual(pkgs["image-library-all"]["image-index"], "images/all/index.json")

        # Validate_resource_folder_for_pack rejects empty rom-index packs, so populate one valid LPAR shard
        shard = stage / "packs/test-000.lpar"
        shard.parent.mkdir(parents=True, exist_ok=True)
        shard_bytes = LPAR_MAGIC + b"{}"
        shard.write_bytes(shard_bytes)
        (stage / "rom-index.json").write_text(
            json.dumps(
                {
                    "schema": ROM_INDEX_SCHEMA,
                    "packs": [{"path": "rom/packs/test-000.lpar", "size": len(shard_bytes), "sha256": hashlib.sha256(shard_bytes).hexdigest()}],
                    "entries": [{"resource": "LovePlusDemo/Test", "pack": "rom/packs/test-000.lpar", "offset": len(LPAR_MAGIC), "length": 2}],
                }
            ),
            encoding="utf-8",
        )
        wrap = self.root / "wrap_valid"
        wrap.mkdir()
        (wrap / "rom").symlink_to(stage)
        res_ok = validate_resource_folder_for_pack(wrap)
        self.assertTrue(res_ok.ok, res_ok.error)

        bad_cat = dict(cat, schema="loveplus-content-catalog-v1")
        (stage / "catalog.json").write_text(json.dumps(bad_cat), encoding="utf-8")
        res_bad_schema = validate_resource_folder_for_pack(wrap)
        self.assertFalse(res_bad_schema.ok)
        self.assertIn("loveplus-external-content-v1", res_bad_schema.error)

    def test_canonical_code_sha256_and_mail_stationery_contract(self) -> None:
        from tools.LovePlusRomDerivedBuilders import (
            CANONICAL_RETAIL_CODE_SHA256,
            _build_mail_stationery_styles,
            canonical_code_sha256,
        )

        # Synthetic patched code.bin carrying intact retail data table anchors must normalize to retail CodeSha256
        buf = bytearray(0x8A4710 - 0x100000)
        struct.pack_into("<I", buf, 0x891924 - 0x100000 - 4, 77)
        self.assertEqual(canonical_code_sha256(bytes(buf)), CANONICAL_RETAIL_CODE_SHA256)
        self.assertNotEqual(canonical_code_sha256(b"unrelated_binary"), CANONICAL_RETAIL_CODE_SHA256)

        styles = _build_mail_stationery_styles()
        self.assertEqual(len(styles), 3 * 256)
        by_key = {(s["girl"], s["style"]): (s["background"], s["decoration"]) for s in styles}
        self.assertEqual(by_key[(0, 0)], ("mail_base_00", ""))
        self.assertEqual(by_key[(0, 1)], ("mail_base_01", "mail_obi_00"))
        self.assertEqual(by_key[(1, 12)], ("mail_base_12", "mail_obi_07"))
        self.assertEqual(by_key[(2, 17)], ("mail_base_07", "mail_obi_02"))

    def test_renewal_feedback_dmst_animation_slots(self) -> None:
        from tools.LovePlusRomDerivedBuilders import _build_renewal_feedback_animation_slots

        def _make_dmst(prefix: str, order: list[int]) -> bytes:
            strings_off = 16 + len(order) * 10
            entries_buf = bytearray()
            str_pool = bytearray()
            for slot_idx, act_num in enumerate(order):
                rel = len(str_pool)
                str_pool.extend(f"{prefix}_tag_act0{act_num}.bclan\x00".encode("ascii"))
                entries_buf.extend(struct.pack("<BBHHHH", 1, 2, 0, slot_idx, 0x73, rel))
            header = struct.pack("<4sIII", b"DMST", strings_off, len(order), 0)
            return header + bytes(entries_buf) + bytes(str_pool)

        dmst_order = [0, 1, 2, 3, 4, 5, 8, 6, 7, 9]

        class _FakeArc:
            def read(self, pkg: int, name: str) -> bytes:
                self.last_pkg = pkg
                if name == "MenuRenewalSkinship01.dmst":
                    return _make_dmst("skinship_mov_left", dmst_order)
                if name == "MenuRenewalSkinship02.dmst":
                    return _make_dmst("skinship_mov_right", dmst_order)
                raise KeyError(name)

        slots = _build_renewal_feedback_animation_slots(_FakeArc(), lambda _a, ph, _fn: ph, 5644)
        self.assertEqual(len(slots), 2)
        self.assertEqual(slots[0]["name"], "skinship_mov_left")
        self.assertEqual(slots[0]["acts"][6], "skinship_mov_left_tag_act08")
        self.assertEqual(slots[1]["name"], "skinship_mov_right")
        self.assertEqual(slots[1]["acts"][7], "skinship_mov_right_tag_act06")


if __name__ == "__main__":
    unittest.main()
