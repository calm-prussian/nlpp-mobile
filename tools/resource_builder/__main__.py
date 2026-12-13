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
    build_final_resource_lpk,
    configure_bundled_environment,
    create_extra_lpk,
    load_resource_contract,
    run_rom_rebuild_step,
    validate_extra_input,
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

    args = parser.parse_args(argv)

    if args.version:
        print(json.dumps({
            "builderVersion": contract.builder_version,
            "resourceVersion": contract.resource_version,
            "fullPackFilename": contract.full_pack_filename,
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
