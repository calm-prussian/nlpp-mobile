#!/usr/bin/env python3
"""Build runtime/native C++17 animation plugin (loveplus_anim) for macOS, Android ARM64 or iOS ARM64.

All intermediate build files stay under Builds/anim-native/<platform>/.
Generated plugin binaries are copied to Assets/Plugins/ (and gitignored), while
their Unity .meta files are versioned.
"""
from __future__ import annotations

import argparse
import os
from pathlib import Path
import platform as platform_mod
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_UNITY_NDK = Path("/Applications/Unity/Hub/Editor/2022.3.62f3c1/PlaybackEngines/AndroidPlayer/NDK")


def resolve_ndk(explicit: Path | None) -> Path | None:
    candidates: list[Path] = []
    if explicit is not None:
        candidates.append(explicit)
    for env_key in ("ANDROID_NDK_ROOT", "ANDROID_NDK_HOME", "NDK_ROOT"):
        env_val = os.environ.get(env_key)
        if env_val:
            candidates.append(Path(env_val))
    candidates.append(DEFAULT_UNITY_NDK)
    for cand in candidates:
        if (cand / "build/cmake/android.toolchain.cmake").is_file():
            return cand
    return None


def build_platform(
    platform_name: str,
    *,
    cmake_bin: str,
    ndk_path: Path | None,
    run_tests: bool = True,
    host_arch_only: bool = False,
) -> Path:
    build_dir = ROOT / "Builds" / "anim-native" / platform_name
    build_dir.mkdir(parents=True, exist_ok=True)
    source_dir = ROOT / "runtime" / "native"

    launcher = shutil.which("ccache") or shutil.which("sccache")
    cfg_cmd = [
        cmake_bin,
        "-S",
        str(source_dir),
        "-B",
        str(build_dir),
        "-DCMAKE_BUILD_TYPE=Release",
    ]
    if launcher:
        cfg_cmd += [
            f"-DCMAKE_C_COMPILER_LAUNCHER={launcher}",
            f"-DCMAKE_CXX_COMPILER_LAUNCHER={launcher}",
        ]

    if platform_name == "android":
        if ndk_path is None:
            raise FileNotFoundError("Android NDK toolchain not found; pass --ndk or set ANDROID_NDK_ROOT.")
        cfg_cmd += [
            f"-DCMAKE_TOOLCHAIN_FILE={ndk_path / 'build/cmake/android.toolchain.cmake'}",
            "-DANDROID_ABI=arm64-v8a",
            "-DANDROID_PLATFORM=android-26",
            "-DANDROID_STL=c++_static",
            "-DLOVEPLUS_BUILD_TESTS=OFF",
        ]
        target = ROOT / "Assets/Plugins/Android/arm64-v8a/libloveplus_anim.so"
    elif platform_name == "ios":
        cfg_cmd += [
            "-DCMAKE_SYSTEM_NAME=iOS",
            "-DCMAKE_OSX_SYSROOT=iphoneos",
            "-DCMAKE_OSX_ARCHITECTURES=arm64",
            "-DCMAKE_OSX_DEPLOYMENT_TARGET=13.0",
            "-DLOVEPLUS_BUILD_TESTS=OFF",
        ]
        target = ROOT / "Assets/Plugins/iOS/libloveplus_anim.a"
    elif platform_name == "windows":
        cfg_cmd += ["-A", "x64"]
        target = ROOT / "Assets/Plugins/x86_64/loveplus_anim.dll"
    else:
        osx_arch = platform_mod.machine() if host_arch_only else "arm64;x86_64"
        cfg_cmd += [
            f"-DCMAKE_OSX_ARCHITECTURES={osx_arch}",
            "-DCMAKE_OSX_DEPLOYMENT_TARGET=11.0",
            f"-DLOVEPLUS_BUILD_TESTS={'ON' if run_tests else 'OFF'}",
        ]
        target = ROOT / "Assets/Plugins/macOS/libloveplus_anim.dylib"

    subprocess.run(cfg_cmd, check=True)
    targets = ["loveplus_anim"]
    if platform_name == "macos" and run_tests:
        targets.append("loveplus_animation_c_api_test")

    jobs = str(max(1, os.cpu_count() or 8))
    build_cmd = [cmake_bin, "--build", str(build_dir), "--target", *targets, "-j", jobs]
    if platform_name == "windows":
        build_cmd += ["--config", "Release"]
    subprocess.run(build_cmd, check=True)

    if platform_name == "macos" and run_tests:
        ctest_bin = shutil.which("ctest")
        if ctest_bin:
            subprocess.run([ctest_bin, "--test-dir", str(build_dir), "--output-on-failure"], check=True)
        else:
            subprocess.run([str(build_dir / "loveplus_animation_c_api_test")], check=True)

    target.parent.mkdir(parents=True, exist_ok=True)
    built = build_dir / "Release" / target.name if platform_name == "windows" else build_dir / target.name
    if not built.exists():
        built = build_dir / target.name
    shutil.copy2(built, target)
    return target


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--platform",
        action="append",
        choices=("macos", "android", "ios", "windows"),
        help="Repeat to select target platforms; defaults to macos and android (when NDK is present).",
    )
    parser.add_argument("--ndk", type=Path, default=None, help="Explicit Android NDK directory.")
    parser.add_argument("--cmake", default=shutil.which("cmake") or "cmake", help="Path to cmake executable.")
    parser.add_argument("--skip-tests", action="store_true", help="Skip host C ABI self-test during macOS build.")
    parser.add_argument("--host-arch-only", action="store_true", help="For macOS local dev, build only the host architecture.")
    args = parser.parse_args(argv)

    ndk = resolve_ndk(args.ndk)
    if args.platform:
        platforms = list(dict.fromkeys(args.platform))
    else:
        platforms = ["macos"]
        if ndk is not None:
            platforms.append("android")

    built_paths: list[str] = []
    for plat in platforms:
        out = build_platform(
            plat,
            cmake_bin=args.cmake,
            ndk_path=ndk,
            run_tests=not args.skip_tests,
            host_arch_only=args.host_arch_only,
        )
        built_paths.append(f"{plat}:{out.relative_to(ROOT)}")

    print("Built native animation plugins: " + ", ".join(built_paths))
    return 0


if __name__ == "__main__":
    sys.exit(main())
