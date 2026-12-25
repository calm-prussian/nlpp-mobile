#!/usr/bin/env python3
"""Entry point for `python3 -m tools.resource_builder` and PyInstaller binary.

Defaults to launching the 5-step desktop GUI wizard when invoked with no arguments
(e.g. double-clicking the macOS .app or Windows .exe), while also supporting a
complete headless CLI mode for scripting and CI verification.
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from .backend import (
    BuilderError,
    build_diff_patch_lpk,
    build_final_resource_lpk,
    build_rom_upgrade_patch_lpk,
    bump_patch_version,
    configure_bundled_environment,
    create_extra_lpk,
    extract_localization_overlay_zip,
    load_resource_contract,
    pack_custom_patch_lpk,
    run_rom_rebuild_step,
    upgrade_existing_lpk,
    validate_extra_input,
    validate_full_lpk,
    validate_patch_input,
    validate_rom_file,
)


def _run_cli(argv: list[str]) -> int:
    contract = load_resource_contract()
    parser = argparse.ArgumentParser(
        prog="NLPPResourceBuilder",
        description=f"NLPP Resource Builder v{contract.builder_version}（产出资源版本 {contract.resource_version}）",
    )
    parser.add_argument("--gui", action="store_true", help="启动图形向导界面（无参数时的默认行为）")
    parser.add_argument("--version", action="store_true", help="输出构建器与目标资源契约版本并退出")
    parser.add_argument("--doctor", action="store_true", help="检查内置解码器与运行环境并退出")
    parser.add_argument("--rom", type=Path, help="已解密的 3DS《New Love Plus+》镜像 (.cci / .3ds / .cia)")
    parser.add_argument("--patch", type=Path, help="可选：汉化补丁 (.zip 或解压文件夹)")
    parser.add_argument("--extra", type=Path, help="可选：高清资源扩展包 (extra.lpk) 或本地 extra/ 图片文件夹")
    parser.add_argument("--output-dir", type=Path, help="输出工作目录（生成 rom/ 与最终 LovePlus-resources-{version}.lpk）")
    parser.add_argument("--delete-rom", action="store_true", help="打包完成后删除中间 rom/ 文件夹")
    parser.add_argument("--no-resume", action="store_true", help="忽略已有解包断点，强制从 0%% 重新解包")
    parser.add_argument("--workers", type=int, default=4, help="并行转码线程数（默认 4）")
    parser.add_argument("--limit", type=int, help="仅开发测试：每组提取数量上限")
    parser.add_argument("--pack-extra-only", type=Path, metavar="EXTRA_DIR", help="仅将指定的本地 extra/ 图片目录打包为 extra.lpk")
    parser.add_argument("--extra-output", type=Path, help="配合 --pack-extra-only 指定输出的 extra.lpk 路径")
    parser.add_argument(
        "--build-upgrade-patch",
        action="store_true",
        help="从 --rom (+ 可选 --patch / --extra / --include-localization) 免重转语音极速提取 v1.0->v1.1 增量升级补丁包",
    )
    parser.add_argument(
        "--include-localization",
        action="store_true",
        help="配合 --build-upgrade-patch：同时编译并打包汉化台词与界面文本，一次性完成 v1.0->v1.1 补齐与汉化升级",
    )
    parser.add_argument(
        "--diff-patch",
        nargs=2,
        type=Path,
        metavar=("OLD_LPK_OR_DIR", "NEW_LPK_OR_DIR"),
        help="对比旧版与新版 .lpk（或资源目录），提取所有新增与修改的文件生成差值补丁包 (.lpk)",
    )
    parser.add_argument(
        "--pack-patch-dir",
        type=Path,
        metavar="PATCH_DIR",
        help="将包含 rom/ 和/或 extra/ 新增或覆盖文件的目录打包为游戏内可导入的 .zip 或 .lpk",
    )
    parser.add_argument(
        "--extract-chinese-zip",
        action="store_true",
        help="将 --rom + --patch（及可选 --old-patch）编译转换为手机端可直接覆盖导入的汉化 .zip（rom/ 路径结构）",
    )
    parser.add_argument(
        "--old-patch",
        type=Path,
        help="可选：配合 --extract-chinese-zip 指定旧版汉化补丁（如 2.2.1.zip），仅导出与新汉化之间的差异文件",
    )
    parser.add_argument(
        "--upgrade-lpk",
        type=Path,
        metavar="BASE_LPK",
        help="以已有完整 .lpk 为基础，叠加可选 --upgrade-v11-rom / --patch（需 --rom）和/或 --override（文件夹或 .zip），流式合成新版完整 .lpk",
    )
    parser.add_argument(
        "--upgrade-v11-rom",
        action="store_true",
        help="配合 --upgrade-lpk 与 --rom：从 3DS 镜像补齐 v1.1 全量兜底与小游戏缺失资源，将旧 1.0 .lpk 直接升级为 1.1.0 .lpk",
    )
    parser.add_argument(
        "--override",
        type=Path,
        metavar="DIR_OR_ZIP",
        help="配合 --upgrade-lpk：包含 rom/ 和/或 extra/ 新增或覆盖文件的文件夹或 .zip",
    )
    parser.add_argument("--lpk-output", type=Path, help="配合 --upgrade-lpk 指定输出的新完整 .lpk 路径")
    parser.add_argument("--patch-output", type=Path, help="指定生成的增量/覆盖包（.zip 或 .lpk）输出路径")
    parser.add_argument("--target-version", type=str, help="可选：自定义新资源包或补丁包的目标版本号（如 1.0.1 / 1.1.1）")

    args = parser.parse_args(argv)

    if args.version:
        print(json.dumps({
            "builderVersion": contract.builder_version,
            "resourceVersion": contract.resource_version,
            "minimumResourceVersion": contract.minimum_resource_version,
            "fullPackFilename": contract.full_pack_filename,
            "upgradePatchFilename": contract.default_upgrade_patch_filename,
            "extraPackFilename": contract.extra_pack_name,
        }, ensure_ascii=False, indent=2))
        return 0

    if args.doctor:
        env = configure_bundled_environment()
        print(json.dumps({
            "ready": env.ready,
            "platform": env.platform_tag,
            "builderVersion": contract.builder_version,
            "resourceVersion": contract.resource_version,
            "sirenDecoder": str(env.siren_decoder) if env.siren_decoder else None,
            "ffmpeg": str(env.ffmpeg_binary) if env.ffmpeg_binary else None,
            "missingReason": env.missing_reason,
        }, ensure_ascii=False, indent=2))
        return 0 if env.ready else 1

    if args.pack_extra_only is not None:
        out_p = args.extra_output or (Path.cwd() / contract.extra_pack_name)
        manifest = create_extra_lpk(args.pack_extra_only, out_p)
        print(json.dumps({
            "output": str(out_p.resolve()),
            "resourceVersion": contract.resource_version,
            "imageCount": len(manifest["files"]),
            "totalBytes": manifest["totalBytes"],
            "contentId": manifest["contentId"],
        }, ensure_ascii=False, indent=2))
        return 0

    if args.extract_chinese_zip:
        if args.rom is None or args.patch is None:
            parser.error("--extract-chinese-zip 需要同时提供 --rom（原版 3DS 镜像）与 --patch（目标汉化补丁）")
        out_p = args.patch_output or (Path.cwd() / "LovePlus-chinese-overlay.zip")
        res_lz = extract_localization_overlay_zip(
            args.rom,
            args.patch,
            out_p,
            old_patch_path=args.old_patch,
            workers=args.workers,
            limit=args.limit,
        )
        print(json.dumps({
            "output": str(res_lz.output_zip),
            "mode": res_lz.mode,
            "fileCount": res_lz.file_count,
            "romFileCount": res_lz.rom_file_count,
            "replacedPackCount": res_lz.replaced_pack_count,
            "archiveBytes": res_lz.archive_bytes,
            "uncompressedBytes": res_lz.uncompressed_bytes,
        }, ensure_ascii=False, indent=2))
        return 0

    if args.upgrade_lpk is not None:
        base_chk = validate_full_lpk(args.upgrade_lpk)
        if not base_chk.ok:
            raise BuilderError(base_chk.error)
        if args.target_version:
            eff_ver = args.target_version.strip()
        elif args.upgrade_v11_rom and (not base_chk.has_raw_tail or base_chk.resource_version.startswith("1.0")):
            eff_ver = contract.resource_version
        else:
            eff_ver = bump_patch_version(base_chk.resource_version)
        out_lpk = args.lpk_output or (
            Path.cwd() / contract.full_pack_template.format(version=eff_ver)
        )
        res_up = upgrade_existing_lpk(
            args.upgrade_lpk,
            out_lpk,
            new_version=eff_ver,
            rom_path=args.rom,
            new_patch_path=args.patch,
            override_source=args.override,
            upgrade_v11_rom=args.upgrade_v11_rom,
            workers=args.workers,
            limit=args.limit,
        )
        print(json.dumps({
            "output": str(res_up.output_lpk),
            "baseVersion": res_up.base_version,
            "outputVersion": res_up.output_version,
            "contentId": res_up.content_id,
            "totalFileCount": res_up.total_file_count,
            "addedFileCount": res_up.added_file_count,
            "overwrittenFileCount": res_up.overwritten_file_count,
            "archiveBytes": res_up.archive_bytes,
        }, ensure_ascii=False, indent=2))
        return 0

    if args.diff_patch is not None:
        old_src, new_src = args.diff_patch
        out_p = args.patch_output or (Path.cwd() / contract.default_upgrade_patch_filename)
        res_d = build_diff_patch_lpk(old_src, new_src, out_p, target_version=args.target_version)
        print(json.dumps({
            "output": str(res_d.output_lpk),
            "patchKind": res_d.patch_kind,
            "baseVersion": res_d.base_version,
            "targetVersion": res_d.target_version,
            "fileCount": res_d.file_count,
            "romFileCount": res_d.rom_file_count,
            "extraFileCount": res_d.extra_file_count,
            "archiveBytes": res_d.archive_bytes,
            "contentId": res_d.content_id,
        }, ensure_ascii=False, indent=2))
        return 0

    if args.pack_patch_dir is not None:
        out_p = args.patch_output or (Path.cwd() / f"LovePlus-patch-custom-{contract.resource_version}.lpk")
        res_c = pack_custom_patch_lpk(args.pack_patch_dir, out_p, target_version=args.target_version)
        print(json.dumps({
            "output": str(res_c.output_lpk),
            "patchKind": res_c.patch_kind,
            "targetVersion": res_c.target_version,
            "fileCount": res_c.file_count,
            "romFileCount": res_c.rom_file_count,
            "extraFileCount": res_c.extra_file_count,
            "archiveBytes": res_c.archive_bytes,
            "contentId": res_c.content_id,
        }, ensure_ascii=False, indent=2))
        return 0

    if args.build_upgrade_patch:
        if args.rom is None:
            parser.error("--build-upgrade-patch 需要提供 --rom（及可选 --patch / --extra / --patch-output / --output-dir）")
        out_target = args.patch_output or args.output_dir or Path.cwd()
        res_u = build_rom_upgrade_patch_lpk(
            args.rom,
            out_target,
            patch_path=args.patch,
            extra_source=args.extra,
            include_localization=args.include_localization,
            workers=args.workers,
            limit=args.limit,
        )
        print(json.dumps({
            "output": str(res_u.output_lpk),
            "patchKind": res_u.patch_kind,
            "baseVersion": res_u.base_version,
            "targetVersion": res_u.target_version,
            "fileCount": res_u.file_count,
            "romFileCount": res_u.rom_file_count,
            "extraFileCount": res_u.extra_file_count,
            "archiveBytes": res_u.archive_bytes,
            "contentId": res_u.content_id,
        }, ensure_ascii=False, indent=2))
        return 0

    if args.gui or (args.rom is None and args.output_dir is None):
        from .gui import launch_gui
        return launch_gui()

    if args.rom is None or args.output_dir is None:
        parser.error("命令行构建模式需同时提供 --rom 与 --output-dir（或直接无参数启动 GUI）")

    r_chk = validate_rom_file(args.rom)
    if not r_chk.ok:
        raise BuilderError(r_chk.error)
    print(f"[1/5] {r_chk.summary}", flush=True)

    p_chk = validate_patch_input(args.patch, args.rom)
    if not p_chk.ok:
        raise BuilderError(p_chk.error)
    print(f"[2/5] {p_chk.summary}", flush=True)

    e_chk = validate_extra_input(args.extra)
    if not e_chk.ok:
        raise BuilderError(e_chk.error)

    print("[3/5] 正在解包、重建并校验 rom/ …", flush=True)
    rom_res = run_rom_rebuild_step(
        args.rom,
        args.output_dir,
        patch_path=args.patch,
        workers=args.workers,
        limit=args.limit,
        resume=not args.no_resume,
    )
    print(f"[4/5] {e_chk.summary}", flush=True)
    print(f"[5/5] 正在合并生成 {contract.full_pack_filename} …", flush=True)
    final_res = build_final_resource_lpk(
        rom_res.rom_dir,
        args.output_dir,
        extra_source=args.extra,
        delete_rom_after=args.delete_rom,
    )
    print(json.dumps({
        "output": str(final_res.output_lpk),
        "resourceVersion": final_res.resource_version,
        "contentId": final_res.content_id,
        "fileCount": final_res.file_count,
        "romFileCount": final_res.rom_file_count,
        "extraFileCount": final_res.extra_file_count,
        "archiveBytes": final_res.archive_bytes,
        "romDeleted": final_res.rom_deleted,
    }, ensure_ascii=False, indent=2))
    return 0


def main(argv: list[str] | None = None) -> int:
    raw_args = list(sys.argv[1:] if argv is None else argv)
    # macOS Finder passes -psn_0_xxxxx when launching a double-clicked .app bundle
    clean_args = [a for a in raw_args if not a.startswith("-psn_")]
    try:
        return _run_cli(clean_args)
    except (BuilderError, OSError, ValueError) as exc:
        print(f"错误：{exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
