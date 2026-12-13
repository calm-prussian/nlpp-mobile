#!/usr/bin/env python3
"""Package NLPPResourceBuilder into a standalone macOS (.app / .dmg) or Windows (.exe .zip).

All intermediate and final build artifacts are placed strictly inside `Builds/`
(`Builds/tmp/resource-builder-pyinstaller` and `Builds/PlayerDist/resource-builder`)
in compliance with repository build directory rules.
"""
from __future__ import annotations

import argparse
import json
import os
import platform
import shutil
import stat
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.LovePlusPlayerDist import PLAYER_DATA_FILES, collect_player_modules
from tools.resource_builder.backend import _platform_os_arch, load_resource_contract


APP_NAME = "NLPPResourceBuilder"


def _check_gui_build_environment() -> None:
    try:
        import tkinter as tk
    except ImportError as exc:
        raise RuntimeError(
            "当前 Python 未包含 _tkinter 模块，无法打包桌面 GUI。\n"
            "• macOS Homebrew: brew install python-tk\n"
            "• 或使用官方 Python.org 3.11/3.12 安装包 / uv python (自带 Tcl/Tk 8.6+)"
        ) from exc

    if float(tk.TkVersion) < 8.6:
        raise RuntimeError(
            f"当前 Python 链接的是旧版系统 Tk {tk.TkVersion}（macOS 需 Tk 8.6+），"
            "请改用 Python.org 官方安装包、uv 管理的 Python 3.12 或 Homebrew python + python-tk。"
        )

    for pkg in ("customtkinter", "PyInstaller", "numpy", "PIL"):
        try:
            __import__(pkg)
        except ImportError as exc:
            raise RuntimeError(
                f"缺少打包依赖 {pkg}，请先运行：pip install -r tools/resource_builder/requirements.txt"
            ) from exc


def _prepare_bundled_binaries(staging_bin_dir: Path, os_tag: str, arch_tag: str, exe_suffix: str) -> list[str]:
    """Stage self-contained ffmpeg + ffmpeg-loveplus into staging_bin_dir."""
    staging_bin_dir.mkdir(parents=True, exist_ok=True)
    plat_tag = f"{os_tag}-{arch_tag}"
    builder_bin = ROOT / "tools/resource_builder/bin" / plat_tag
    tools_bin = ROOT / "tools/bin" / plat_tag

    siren_candidates = [
        builder_bin / f"ffmpeg-loveplus{exe_suffix}",
        builder_bin / f"ffmpeg{exe_suffix}",
        tools_bin / f"ffmpeg-loveplus{exe_suffix}",
        ROOT / f"tools/ffmpeg-loveplus-{plat_tag}{exe_suffix}",
    ]
    siren_src = next((p for p in siren_candidates if p.is_file()), None)
    if siren_src is None:
        raise RuntimeError(
            f"未找到适用于 {plat_tag} 的内置 Siren14 解码器。\n"
            f"请先运行：bash tools/resource_builder/scripts/build_bundled_ffmpeg.sh"
        )

    ffmpeg_candidates = [
        builder_bin / f"ffmpeg{exe_suffix}",
        tools_bin / f"ffmpeg{exe_suffix}",
    ]
    ffmpeg_src = next((p for p in ffmpeg_candidates if p.is_file()), None)
    if ffmpeg_src is None:
        raise RuntimeError(
            f"未找到适用于 {plat_tag} 的可独立分发 ffmpeg{exe_suffix}（包含 Vorbis 编码器）。\n"
            f"请先运行：bash tools/resource_builder/scripts/build_bundled_ffmpeg.sh"
        )

    staged = []
    pairs = [
        (f"ffmpeg-loveplus{exe_suffix}", siren_src),
        (f"ffmpeg{exe_suffix}", ffmpeg_src),
    ]
    ffprobe_src = builder_bin / f"ffprobe{exe_suffix}"
    if ffprobe_src.is_file():
        pairs.append((f"ffprobe{exe_suffix}", ffprobe_src))
    for dst_name, src_path in pairs:
        dst = staging_bin_dir / dst_name
        shutil.copy2(src_path, dst)
        if os_tag != "windows":
            dst.chmod(dst.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
        staged.append(dst.name)
    return staged


def _generate_app_icon(work_dir: Path, os_tag: str) -> Path | None:
    src_png = ROOT / "unity-assets/bootstrap/AppIcon/NewLovePlusAppIcon.png"
    if not src_png.is_file():
        return None
    from PIL import Image

    with Image.open(src_png) as im:
        rgba = im.convert("RGBA")
        if os_tag == "windows":
            ico_path = work_dir / "app_icon.ico"
            rgba.save(
                ico_path,
                format="ICO",
                sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (16, 16)],
            )
            return ico_path
        if os_tag == "macos":
            icns_path = work_dir / "app_icon.icns"
            try:
                rgba.resize((512, 512), Image.Resampling.LANCZOS).save(icns_path, format="ICNS")
                return icns_path
            except Exception:
                return None
    return None


def build_standalone(
    *,
    output_dir: Path | None = None,
    make_dmg: bool = True,
) -> dict:
    _check_gui_build_environment()
    contract = load_resource_contract()
    os_tag, arch_tag, exe_suffix = _platform_os_arch()
    plat_tag = f"{os_tag}-{arch_tag}"

    dist_root = (output_dir or (ROOT / "Builds/PlayerDist/resource-builder")).resolve()
    work_root = (ROOT / "Builds/tmp/resource-builder-pyinstaller" / plat_tag).resolve()
    if work_root.exists():
        shutil.rmtree(work_root)
    work_root.mkdir(parents=True, exist_ok=True)
    dist_root.mkdir(parents=True, exist_ok=True)

    staged_bin = work_root / "staged_bin" / plat_tag
    bundled_bins = _prepare_bundled_binaries(staged_bin, os_tag, arch_tag, exe_suffix)
    icon_file = _generate_app_icon(work_root, os_tag)

    sep = ";" if os_tag == "windows" else ":"
    add_data: list[tuple[Path, str]] = [
        (ROOT / "unity-assets/bootstrap/LovePlusDemo/Runtime/resource_contract.json", "."),
        (ROOT / "licenses/THIRD_PARTY_LICENSES.txt", "licenses"),
    ]
    icon_png = ROOT / "unity-assets/bootstrap/AppIcon/NewLovePlusAppIcon.png"
    if icon_png.is_file():
        add_data.append((icon_png, "AppIcon"))
    for rel_data in PLAYER_DATA_FILES:
        src_d = ROOT / rel_data
        if src_d.is_file():
            add_data.append((src_d, str(Path(rel_data).parent.as_posix())))
    for bfile in sorted(staged_bin.iterdir()):
        if bfile.is_file():
            add_data.append((bfile, f"bin/{plat_tag}"))

    player_modules = collect_player_modules(ROOT / "tools")
    pyi_dist = work_root / "dist"
    pyi_work = work_root / "work"
    pyi_spec = work_root / "spec"
    for d in (pyi_dist, pyi_work, pyi_spec):
        d.mkdir(parents=True, exist_ok=True)

    cmd = [
        sys.executable,
        "-m",
        "PyInstaller",
        "--noconfirm",
        "--clean",
        "--onedir",
        "--windowed",
        "--name",
        APP_NAME,
        "--distpath",
        str(pyi_dist),
        "--workpath",
        str(pyi_work),
        "--specpath",
        str(pyi_spec),
        "--paths",
        str(ROOT),
        "--collect-all",
        "customtkinter",
    ]
    if os_tag == "macos":
        cmd.extend(["--osx-bundle-identifier", "dev.yseternal.nlpp.resourcebuilder"])
    if icon_file is not None:
        cmd.extend(["--icon", str(icon_file)])
    for mod in player_modules:
        cmd.extend(["--hidden-import", f"tools.{mod}"])
    for src_p, dest_dir in add_data:
        cmd.extend(["--add-data", f"{src_p}{sep}{dest_dir}"])
    cmd.append(str(ROOT / "tools/resource_builder/launch_entry.py"))

    subprocess.run(cmd, check=True, cwd=str(ROOT))

    artifact_paths: list[str] = []
    version = contract.builder_version

    if os_tag == "macos":
        app_bundle = pyi_dist / f"{APP_NAME}.app"
        if not app_bundle.is_dir():
            raise RuntimeError(f"PyInstaller did not produce expected macOS .app: {app_bundle}")
        # Stamp version into Info.plist and apply ad-hoc signature for Apple Silicon Gatekeeper local execution
        plist_path = app_bundle / "Contents/Info.plist"
        if plist_path.is_file():
            import plistlib

            with plist_path.open("rb") as fh:
                plist = plistlib.load(fh)
            plist["CFBundleShortVersionString"] = version
            plist["CFBundleVersion"] = version
            plist["CFBundleDisplayName"] = f"NLPP Resource Builder v{version}"
            plist["NSHighResolutionCapable"] = True
            with plist_path.open("wb") as fh:
                plistlib.dump(plist, fh)
        subprocess.run(["codesign", "--force", "--deep", "--sign", "-", str(app_bundle)], check=False)

        final_app = dist_root / f"{APP_NAME}.app"
        if final_app.exists():
            shutil.rmtree(final_app)
        shutil.copytree(app_bundle, final_app, symlinks=True)

        zip_out = dist_root / f"{APP_NAME}-{version}-{plat_tag}.zip"
        zip_out.unlink(missing_ok=True)
        subprocess.run(
            ["ditto", "-c", "-k", "--sequesterRsrc", "--keepParent", str(final_app), str(zip_out)],
            check=True,
        )
        artifact_paths.append(str(zip_out))

        if make_dmg and shutil.which("hdiutil"):
            dmg_out = dist_root / f"{APP_NAME}-{version}-{plat_tag}.dmg"
            dmg_out.unlink(missing_ok=True)
            dmg_stage = work_root / "dmg_root"
            dmg_stage.mkdir(parents=True, exist_ok=True)
            shutil.copytree(final_app, dmg_stage / f"{APP_NAME}.app", symlinks=True)
            (dmg_stage / "Applications").symlink_to("/Applications")
            subprocess.run(
                [
                    "hdiutil",
                    "create",
                    "-volname",
                    f"{APP_NAME}-{version}",
                    "-srcfolder",
                    str(dmg_stage),
                    "-ov",
                    "-format",
                    "UDZO",
                    str(dmg_out),
                ],
                check=True,
            )
            artifact_paths.append(str(dmg_out))
    else:
        bundle_folder = pyi_dist / APP_NAME
        if not bundle_folder.is_dir():
            raise RuntimeError(f"PyInstaller did not produce expected bundle folder: {bundle_folder}")
        zip_out = dist_root / f"{APP_NAME}-{version}-{plat_tag}.zip"
        zip_out.unlink(missing_ok=True)
        with zipfile.ZipFile(zip_out, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
            for p in sorted(bundle_folder.rglob("*")):
                if p.is_file():
                    arc_rel = f"{APP_NAME}-{version}/{p.relative_to(bundle_folder).as_posix()}"
                    zf.write(p, arc_rel)
        artifact_paths.append(str(zip_out))

    # Clean intermediate PyInstaller scratch directory under Builds/tmp
    shutil.rmtree(work_root, ignore_errors=True)

    return {
        "appName": APP_NAME,
        "builderVersion": version,
        "resourceVersion": contract.resource_version,
        "platform": plat_tag,
        "bundledBinaries": bundled_bins,
        "playerModuleCount": len(player_modules),
        "artifacts": artifact_paths,
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output-dir", type=Path, help="Output directory (defaults to Builds/PlayerDist/resource-builder)")
    parser.add_argument("--no-dmg", action="store_true", help="Skip macOS .dmg image creation (produce .app + .zip only)")
    args = parser.parse_args(argv)
    try:
        report = build_standalone(output_dir=args.output_dir, make_dmg=not args.no_dmg)
    except Exception as exc:
        print(f"打包失败：{exc}", file=sys.stderr)
        return 1
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
