#!/usr/bin/env python3
"""Build and verify a self-contained, zero-Unity, zero-Unicorn player distribution package.

Collects ONLY the minimal player-side Python modules (resolved via AST), 0%-copyrighted
recipe/data files, platform Siren14 decoder (when present), cross-platform Siren14 build
scripts, requirements.txt, a friendly one-click `rebuild_resources.py` CLI, and
`README-player.md`. Never modifies `resource/`, `game/`, or `unity-assets/`.
"""
from __future__ import annotations

import argparse
import ast
import hashlib
import json
import os
import platform
import shutil
import stat
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[1]
TOOLS_DIR = ROOT / "tools"

# Developer-only modules excluded from the player toolkit
EXCLUDED_DEV_MODULES = frozenset({
    "LovePlusOfflineRelease",
    "LovePlusDevPipeline",
    "LovePlusResourceSync",
    "LovePlusCapsuleResourceAudit",
    "LovePlusDatePreparationResourceAudit",
    "LovePlusTutorialPopupResourceAudit",
    "LovePlusNativePhysics",
})

ENTRY_MODULES = (
    "LovePlusPlayerResources",
    "LovePlusRomRebuild",
    "LovePlusRomDirectRecipe",
    "LovePlusRomRawTail",
    "LovePlusPlayerPack",
)

PLAYER_DATA_FILES = (
    "tools/data/capsule_gallery_native.json",
    "tools/data/dream_presentation_bindings.json",
    "tools/data/gallery-thumbnail-crops.json",
    "tools/data/rom_direct_recipe.json.gz",
    "tools/data/town_map_presentation_native.json",
)

PLAYER_SUPPORT_FILES = (
    "tools/LovePlusMidiRenderer.swift",
    "tools/ffmpeg-loveplus-siren.patch",
)

REBUILD_WRAPPER_PY = '''#!/usr/bin/env python3
"""One-click New Love Plus+ player resource rebuilder (zero Unity, zero Unicorn).

Usage examples:
  # Mode A: Japanese Rev.00 CCI + Chinese LayeredFS patch -> LovePlus-resources-1.0.0.lpk
  python3 rebuild_resources.py \\
    --rom /path/to/3ds_loveplus+.cci \\
    --patch /path/to/NLPP_CHN_2.2.1_Release_LayeredFS.zip \\
    --extra /path/to/extra-pack \\
    --output ./LovePlus-resources-1.0.0.lpk

  # Mode B: Pre-patched Chinese CCI or decrypted CIA -> LovePlus-resources-1.0.0.lpk
  python3 rebuild_resources.py \\
    --rom /path/to/NLPP_CHN_2.2.1_Release.cci \\
    --extra /path/to/extra-pack \\
    --output ./LovePlus-resources-1.0.0.lpk

  # Check local environment & dependencies only:
  python3 rebuild_resources.py --doctor
"""
from __future__ import annotations

import argparse
import importlib
import json
import platform
import shutil
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

from tools.LovePlusPlayerPack import pack as pack_lpcontent
from tools.LovePlusPlayerResources import assemble_resources, resolve_siren_decoder
from tools.LovePlusRomRebuild import ALL_GROUPS, rebuild_rom_all


def run_doctor(decoder: Path | None = None) -> dict:
    py_ok = sys.version_info >= (3, 9)
    pkgs = {}
    for mod in ("numpy", "PIL"):
        try:
            importlib.import_module(mod)
            pkgs[mod] = True
        except ImportError:
            pkgs[mod] = False
    dec_path = resolve_siren_decoder(decoder)
    bins = {
        "siren14_ffmpeg": str(dec_path) if dec_path.is_file() else None,
        "ffmpeg": shutil.which("ffmpeg"),
        "oggenc_optional": shutil.which("oggenc"),
        "vgmstream_cli_optional": shutil.which("vgmstream-cli"),
        "fluidsynth_optional": shutil.which("fluidsynth"),
        "swiftc_optional": shutil.which("swiftc"),
    }
    ready = bool(py_ok and all(pkgs.values()) and bins["siren14_ffmpeg"] and bins["ffmpeg"])
    return {
        "platform": f"{platform.system()}-{platform.machine()}",
        "python": platform.python_version(),
        "pythonOk": py_ok,
        "pythonPackages": pkgs,
        "binaries": bins,
        "ready": ready,
        "notes": [
            "vgmstream-cli is optional (built-in pure-Python BCSTM decoder fallback).",
            "oggenc is optional (falls back to ffmpeg libvorbis when absent).",
            "swiftc/fluidsynth are optional (built-in pure-Python+NumPy SF2/MIDI fallback).",
        ],
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--doctor", action="store_true", help="Check local Python & tool dependencies and exit")
    parser.add_argument("--rom", type=Path, help="Path to decrypted 3DS .cci or .cia ROM")
    parser.add_argument("--patch", type=Path, help="Optional LayeredFS Chinese patch (.zip, directory, or ROM)")
    parser.add_argument("--extra", type=Path, help="Path to author-supplied extra/ resource pack (fonts/yarn)")
    parser.add_argument("--hd", type=Path, help="Optional HD redraw resource pack")
    parser.add_argument("--decoder", type=Path, help="Explicit path to LovePlus Siren14-patched ffmpeg binary")
    parser.add_argument("--groups", help=f"Comma-separated subset of ROM groups (default: all: {','.join(ALL_GROUPS)})")
    parser.add_argument("--limit", type=int, help="Optional per-group item limit for quick smoke tests")
    parser.add_argument("--workers", type=int, default=4, help="Parallel worker threads (default: 4)")
    parser.add_argument("--platform", choices=["android", "ios"], default="android")
    parser.add_argument("--version", default="1.0.0")
    parser.add_argument("--output", type=Path, help="Output .lpk file (or output directory if --dir-only)")
    parser.add_argument("--dir-only", action="store_true", help="Write assembled resource/ directory without zipping .lpk")
    args = parser.parse_args(argv)

    doc = run_doctor(args.decoder)
    if args.doctor:
        print(json.dumps(doc, ensure_ascii=False, indent=2))
        return 0 if doc["ready"] else 1

    if not args.rom or not args.output:
        parser.error("--rom and --output are required unless --doctor is specified")
    if not doc["ready"]:
        print(json.dumps(doc, ensure_ascii=False, indent=2), file=sys.stderr)
        print("Environment check failed. Install missing requirements and retry.", file=sys.stderr)
        return 1

    groups = tuple(g.strip() for g in args.groups.split(",") if g.strip()) if args.groups else ALL_GROUPS
    dec_path = resolve_siren_decoder(args.decoder)

    with tempfile.TemporaryDirectory(prefix="loveplus-player-") as tmp_root:
        tmp = Path(tmp_root)
        rom_stage = tmp / "rom"
        rep_rom = rebuild_rom_all(
            args.rom,
            rom_stage,
            patch=args.patch,
            decoder=dec_path,
            groups=groups,
            limit=args.limit,
            workers=args.workers,
            version=args.version,
        )
        if args.dir_only:
            out_dir = args.output
            rep_asm = assemble_resources(
                rom_stage,
                out_dir,
                version=args.version,
                platform=args.platform,
                extra_dir=args.extra,
                hd_dir=args.hd,
                copy_mode="copy",
            )
            print(json.dumps({"rom": rep_rom, "assembled": rep_asm}, ensure_ascii=False, indent=2))
            return 0

        assembled_stage = tmp / "resource"
        rep_asm = assemble_resources(
            rom_stage,
            assembled_stage,
            version=args.version,
            platform=args.platform,
            extra_dir=args.extra,
            hd_dir=args.hd,
            copy_mode="copy",
        )
        pack_lpcontent(assembled_stage, assembled_stage / "manifest.json", args.output)
        print(json.dumps({
            "output": str(args.output),
            "bytes": args.output.stat().st_size,
            "contentId": rep_asm["contentId"],
            "fileCount": rep_asm["fileCount"],
        }, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
'''

BUILD_FFMPEG_SH = '''#!/usr/bin/env bash
# Build the minimal LovePlus+ Siren14-patched FFmpeg decoder for macOS or Linux.
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
PATCH="${SCRIPT_DIR}/../tools/ffmpeg-loveplus-siren.patch"
OS="$(uname -s | tr '[:upper:]' '[:lower:]')"
ARCH="$(uname -m)"
[ "$OS" = "darwin" ] && OS="macos"
[ "$ARCH" = "aarch64" ] && ARCH="arm64"
[ "$ARCH" = "x86_64" ] && ARCH="x64"
OUT="${SCRIPT_DIR}/../tools/bin/${OS}-${ARCH}/ffmpeg-loveplus"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
git clone --depth 1 --branch n7.1 https://git.ffmpeg.org/ffmpeg.git "$WORK/ffmpeg"
git -C "$WORK/ffmpeg" apply "$PATCH"
cd "$WORK/ffmpeg"
./configure --disable-everything --disable-doc --disable-network --disable-autodetect \\
  --enable-ffmpeg --enable-swresample --enable-protocol=file --enable-demuxer=g722,wav,ogg \\
  --enable-decoder=siren,msnsiren,pcm_s16le,vorbis --enable-muxer=s16le,wav,ogg,null \\
  --enable-encoder=pcm_s16le,vorbis --enable-filter=aformat,aresample,atrim,asetpts,anull
make -j"$(nproc 2>/dev/null || sysctl -n hw.ncpu)"
mkdir -p "$(dirname "$OUT")"
cp "$WORK/ffmpeg/ffmpeg" "$OUT"
chmod +x "$OUT"
echo "Built: $OUT"
'''

BUILD_FFMPEG_PS1 = '''# Build the minimal LovePlus+ Siren14-patched FFmpeg decoder for Windows (run inside MSYS2 MinGW64 shell).
$ErrorActionPreference = "Stop"
Write-Host "Run the following inside MSYS2 MINGW64 bash (after installing mingw-w64-x86_64-gcc, make, yasm, git):"
Write-Host "  bash scripts/build_siren14_ffmpeg.sh"
Write-Host "Then copy the built ffmpeg.exe to tools/bin/windows-x64/ffmpeg-loveplus.exe"
'''

PLAYER_README_MD = '''# New Love Plus+ 离线资源重建工具包（玩家版）

本工具包用于从玩家自备的 3DS《New Love Plus+》已解密镜像，在本地离线重建游戏资源并打包为 `.lpcontent`（无需安装 Unity、`ctrtool`、`Ohana3DS` 或 `Unicorn`）。

## 1. 环境准备

1. **Python 3.9+**，安装 2 个依赖：
   ```sh
   pip install -r requirements.txt
   ```
2. **系统 `ffmpeg`**（确保在 `PATH` 中）：
   - macOS：`brew install ffmpeg`（可选追加 `vorbis-tools` 获得确定性序列号 `oggenc`）
   - Windows：`winget install Gyan.FFmpeg`
   - Linux：`sudo apt install ffmpeg`
3. **LovePlus Siren14 定制解码器**：
   - macOS Apple Silicon：已随包附带（`tools/bin/macos-arm64/ffmpeg-loveplus`）
   - Windows / Linux / Intel Mac：按 `scripts/build_siren14_ffmpeg.sh` 或 `scripts/build_siren14_ffmpeg.ps1` 编译并放到 `tools/bin/<os>-<arch>/ffmpeg-loveplus[.exe]`（或通过 `--decoder` 指定路径）。
4. 可选提速工具（均已内置纯 Python 跨平台回退，**不安装也能运行**）：
   - `vgmstream-cli`（未安装时自动使用内置纯 Python 3DS BCSTM 解码器）
   - `oggenc`（未安装时自动回退到 `ffmpeg libvorbis`）
   - `fluidsynth` / macOS `swiftc`（未安装时自动使用内置纯 Python+NumPy SF2/MIDI 合成器）

先检查本机环境：
```sh
python3 rebuild_resources.py --doctor
```

## 2. 一键重建并打包 `.lpcontent`

### 模式 A：日版原版 `.cci` + 汉化 LayeredFS 补丁包
```sh
python3 rebuild_resources.py \\
  --rom /path/to/3ds_loveplus+.cci \\
  --patch /path/to/NLPP_CHN_2.2.1_Release_LayeredFS.zip \\
  --extra /path/to/extra-green-base \\
  --output ./LovePlus-resources.lpcontent
```

### 模式 B：预汉化 `.cci` 或已解密汉化 `.cia`
```sh
python3 rebuild_resources.py \\
  --rom /path/to/NLPP_CHN_2.2.1_Release.cci \\
  --extra /path/to/extra-green-base \\
  --output ./LovePlus-resources.lpcontent
```

> 如需叠加独立可选高清包，追加 `--hd /path/to/optional-hd-pack`；所有中间缓存均自动创建于系统临时目录并在完成后销毁。
'''


def collect_player_modules(tools_dir: Path = TOOLS_DIR) -> list[str]:
    """Walk AST imports from ENTRY_MODULES excluding developer-only authoring modules."""
    visited: set[str] = set()
    result: set[str] = set()

    def walk(mod_name: str) -> None:
        if mod_name in visited or mod_name in EXCLUDED_DEV_MODULES:
            return
        p = tools_dir / f"{mod_name}.py"
        if not p.is_file():
            return
        visited.add(mod_name)
        result.add(mod_name)
        tree = ast.parse(p.read_text(encoding="utf-8"))
        for node in ast.walk(tree):
            if isinstance(node, ast.Import):
                for alias in node.names:
                    nm = alias.name
                    if nm.startswith("tools."):
                        walk(nm.split(".", 1)[1])
                    elif (tools_dir / f"{nm}.py").is_file():
                        walk(nm)
            elif isinstance(node, ast.ImportFrom) and node.module:
                m = node.module
                if m.startswith("tools."):
                    walk(m.split(".", 1)[1])
                elif m == "tools":
                    for alias in node.names:
                        walk(alias.name)
                elif (tools_dir / f"{m}.py").is_file():
                    walk(m)

    for entry in ENTRY_MODULES:
        walk(entry)

    # Assert zero unicorn imports anywhere in the collected player toolkit!
    for mod in sorted(result):
        src = (tools_dir / f"{mod}.py").read_text(encoding="utf-8")
        tree = ast.parse(src)
        for node in ast.walk(tree):
            if isinstance(node, ast.Import):
                for a in node.names:
                    if a.name == "unicorn" or a.name.startswith("unicorn."):
                        raise RuntimeError(f"Player module {mod}.py must not import unicorn")
            elif isinstance(node, ast.ImportFrom) and node.module:
                if node.module == "unicorn" or node.module.startswith("unicorn."):
                    raise RuntimeError(f"Player module {mod}.py must not import unicorn")

    return sorted(result)


def build_player_dist(
    output: Path,
    *,
    include_macos_arm64_decoder: bool = True,
    extra_bin_dir: Path | None = None,
    as_zip: bool = False,
) -> dict[str, Any]:
    """Build a standalone player distribution folder or .zip archive."""
    modules = collect_player_modules(TOOLS_DIR)
    output = output.resolve()
    if output.exists():
        raise ValueError(f"Choose a new output path: {output}")
    output.parent.mkdir(parents=True, exist_ok=True)

    with tempfile.TemporaryDirectory(prefix="lp-dist-", dir=output.parent) as tmp_root:
        stage = Path(tmp_root) / "loveplus-player-toolkit"
        (stage / "tools/data").mkdir(parents=True, exist_ok=True)
        (stage / "scripts").mkdir(parents=True, exist_ok=True)

        # 1) Minimal tools/__init__.py + collected player Python modules
        (stage / "tools/__init__.py").write_text("", encoding="utf-8")
        for mod in modules:
            shutil.copy2(TOOLS_DIR / f"{mod}.py", stage / "tools" / f"{mod}.py")

        # 2) Zero-copyright data files (capsule proof + rom-direct recipe)
        copied_data: list[str] = []
        for rel in PLAYER_DATA_FILES:
            src = ROOT / rel
            if src.is_file():
                dst = stage / rel
                dst.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(src, dst)
                copied_data.append(rel)

        # 3) Support files (Swift renderer source + Siren14 FFmpeg patch)
        for rel in PLAYER_SUPPORT_FILES:
            src = ROOT / rel
            if src.is_file():
                shutil.copy2(src, stage / rel)

        # 4) Platform Siren14 binaries
        bundled_bins: list[str] = []
        if include_macos_arm64_decoder:
            mac_dec = TOOLS_DIR / "ffmpeg-loveplus-macos-arm64"
            if mac_dec.is_file():
                dst = stage / "tools/bin/macos-arm64/ffmpeg-loveplus"
                dst.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(mac_dec, dst)
                dst.chmod(dst.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
                bundled_bins.append("tools/bin/macos-arm64/ffmpeg-loveplus")
        if extra_bin_dir is not None and extra_bin_dir.is_dir():
            for f in sorted(extra_bin_dir.rglob("*")):
                if f.is_file():
                    rel_b = f.relative_to(extra_bin_dir).as_posix()
                    dst = stage / "tools/bin" / rel_b
                    dst.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(f, dst)
                    bundled_bins.append(f"tools/bin/{rel_b}")

        # 5) Top-level player entrypoint, requirements.txt, build scripts, README
        wrapper = stage / "rebuild_resources.py"
        wrapper.write_text(REBUILD_WRAPPER_PY, encoding="utf-8")
        wrapper.chmod(wrapper.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)

        (stage / "requirements.txt").write_text("numpy>=1.21\nPillow>=9.0\n", encoding="utf-8")

        sh_script = stage / "scripts/build_siren14_ffmpeg.sh"
        sh_script.write_text(BUILD_FFMPEG_SH, encoding="utf-8")
        sh_script.chmod(sh_script.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
        (stage / "scripts/build_siren14_ffmpeg.ps1").write_text(BUILD_FFMPEG_PS1, encoding="utf-8")
        root_guide = ROOT / "docs/guide/player-guide.md"
        readme_text = root_guide.read_text(encoding="utf-8") if root_guide.is_file() else PLAYER_README_MD
        (stage / "README-player.md").write_text(readme_text, encoding="utf-8")

        file_count = sum(1 for p in stage.rglob("*") if p.is_file())
        total_bytes = sum(p.stat().st_size for p in stage.rglob("*") if p.is_file())

        if as_zip or output.suffix.lower() == ".zip":
            with zipfile.ZipFile(output, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
                for p in sorted(stage.rglob("*")):
                    if p.is_file():
                        zf.write(p, f"loveplus-player-toolkit/{p.relative_to(stage).as_posix()}")
            final_size = output.stat().st_size
        else:
            stage.rename(output)
            final_size = total_bytes

    return {
        "output": str(output),
        "asZip": as_zip or output.suffix.lower() == ".zip",
        "moduleCount": len(modules),
        "modules": modules,
        "dataFiles": copied_data,
        "bundledBinaries": bundled_bins,
        "fileCount": file_count,
        "totalBytes": total_bytes,
        "outputBytes": final_size,
    }


def verify_isolated_dist(
    dist_dir: Path,
    *,
    rom: Path | None = None,
    patch: Path | None = None,
    limit: int = 2,
) -> dict[str, Any]:
    """Run the player toolkit in a completely isolated subprocess outside the git repo with unicorn blocked."""
    dist_dir = dist_dir.resolve()
    env = {
        "PATH": os.environ.get("PATH", ""),
        "HOME": os.environ.get("HOME", ""),
        "TMPDIR": os.environ.get("TMPDIR", "/tmp"),
        "PYTHONDONTWRITEBYTECODE": "1",
    }
    # 1) Verify --doctor with unicorn explicitly blocked
    doctor_code = (
        "import sys; sys.modules['unicorn'] = None; "
        "import rebuild_resources; raise SystemExit(rebuild_resources.main(['--doctor']))"
    )
    res = subprocess.run(
        [sys.executable, "-c", doctor_code],
        cwd=str(dist_dir),
        env=env,
        capture_output=True,
        text=True,
    )
    if res.returncode != 0:
        raise RuntimeError(f"Isolated --doctor failed: {res.stderr or res.stdout}")
    doctor_info = json.loads(res.stdout)

    e2e_info: dict[str, Any] | None = None
    if rom is not None and rom.is_file():
        with tempfile.TemporaryDirectory(prefix="lp-isolated-e2e-") as td:
            td_p = Path(td)
            extra = td_p / "extra"
            (extra / "custom").mkdir(parents=True)
            (extra / "custom/marker.txt").write_text("player extra\n", encoding="utf-8")
            out_arc = td_p / "player-test.lpk"
            argv = [
                "--rom", str(rom.resolve()),
                "--extra", str(extra),
                "--limit", str(limit),
                "--workers", "2",
                "--output", str(out_arc),
            ]
            if patch is not None and patch.is_file():
                argv += ["--patch", str(patch.resolve())]
            run_code = (
                "import sys; sys.modules['unicorn'] = None; "
                f"import rebuild_resources; raise SystemExit(rebuild_resources.main({argv!r}))"
            )
            r2 = subprocess.run(
                [sys.executable, "-c", run_code],
                cwd=str(dist_dir),
                env=env,
                capture_output=True,
                text=True,
            )
            if r2.returncode != 0:
                raise RuntimeError(f"Isolated rebuild_resources.py failed: {r2.stderr or r2.stdout}")
            # Parse the last JSON object printed on stdout
            out_txt = r2.stdout.strip()
            e2e_info = json.loads(out_txt[out_txt.rfind("{") :])
            if not out_arc.is_file() or out_arc.stat().st_size == 0:
                raise RuntimeError("Isolated rebuild produced empty or missing .lpk")

    return {"doctor": doctor_info, "e2e": e2e_info}


def export_extra_pack(
    source_resource: Path,
    output: Path,
    *,
    profile: str = "green-base",
    as_zip: bool = False,
) -> dict[str, Any]:
    """Export a clean, ready-to-distribute loose extra/ pack without HD or Typography AssetBundles.

    Profiles:
      - green-base : Loose SIL OFL 1.1 fonts under Typography/ + optional yarn bundle (0% original 3DS IP)
      - hd-only    : Loose HD images under HighDefinition/{Backgrounds,EventSprites,UI}/ (zero bundles)
      - full       : Both green-base and optional loose HD files
    """
    if profile not in ("green-base", "hd-only", "full"):
        raise ValueError(f"Unsupported extra export profile: {profile}")
    extra_src = (source_resource / "extra") if (source_resource / "extra").is_dir() else source_resource
    idx_path = extra_src / "unity-index.json"
    output = output.resolve()
    if output.exists():
        raise ValueError(f"Choose a new output path: {output}")
    output.parent.mkdir(parents=True, exist_ok=True)

    # Never bundle Typography or HighDefinition assets; only preserve non-loose bundles such as yarn-*.bundle.
    kept_bundles: list[dict[str, Any]] = []
    kept_assets: list[dict[str, Any]] = []
    idx_doc = json.loads(idx_path.read_text(encoding="utf-8")) if idx_path.is_file() else None
    if idx_doc is not None and profile in ("green-base", "full"):
        kept_paths: set[str] = set()
        for b in idx_doc.get("bundles", []):
            bp = b["path"]
            norm = bp[6:] if bp.startswith("extra/") else bp
            if norm.startswith(("unity/highdefinition-", "unity/typography-")):
                continue
            nb = dict(b)
            nb["path"] = norm
            kept_bundles.append(nb)
            kept_paths.add(bp)
            kept_paths.add(norm)
        for a in idx_doc.get("assets", []):
            bp = a["bundle"]
            if bp in kept_paths:
                na = dict(a)
                na["bundle"] = bp[6:] if bp.startswith("extra/") else bp
                kept_assets.append(na)

    with tempfile.TemporaryDirectory(prefix="lp-extra-exp-", dir=output.parent) as tmp_root:
        stage = Path(tmp_root) / f"loveplus-extra-{profile}"
        stage.mkdir(parents=True, exist_ok=True)
        total_bytes = 0
        for b in kept_bundles:
            rel = b["path"]
            src_f = extra_src / rel
            if not src_f.is_file():
                raise ValueError(f"Missing bundle referenced by unity-index.json: {src_f}")
            dst_f = stage / rel
            dst_f.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(src_f, dst_f)
            total_bytes += dst_f.stat().st_size

        if kept_bundles and idx_doc is not None:
            out_idx = {
                "schema": idx_doc["schema"],
                "target": idx_doc["target"],
                "unityVersion": idx_doc["unityVersion"],
                "bundles": sorted(kept_bundles, key=lambda r: r["path"]),
                "assets": sorted(kept_assets, key=lambda r: r["resource"]),
            }
            idx_out = stage / "unity-index.json"
            idx_out.write_text(json.dumps(out_idx, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
            total_bytes += idx_out.stat().st_size

        # Export loose open-source fonts (Typography/*.ttf|.otf) instead of typography-*.bundle.
        if profile in ("green-base", "full"):
            font_roots = [
                extra_src / "Typography",
                ROOT / "unity-assets/content/LovePlusDemo/Typography",
            ]
            font_root = next((p for p in font_roots if p.is_dir()), None)
            if font_root is not None:
                for ff in sorted(font_root.rglob("*")):
                    if not ff.is_file() or ff.suffix.lower() not in (".ttf", ".otf", ".ttc"):
                        continue
                    dst_f = stage / "Typography" / ff.relative_to(font_root)
                    dst_f.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(ff, dst_f)
                    total_bytes += dst_f.stat().st_size

        # Export loose HD assets (HighDefinition/{Backgrounds,EventSprites,UI}/*) instead of highdefinition-*.bundle.
        if profile in ("hd-only", "full"):
            hd_roots = [
                extra_src / "HighDefinition",
                ROOT / "unity-assets/content/LovePlusDemo/HighDefinition",
            ]
            hd_root = next((p for p in hd_roots if p.is_dir()), None)
            if hd_root is not None:
                for hf in sorted(hd_root.rglob("*")):
                    if not hf.is_file() or hf.name.startswith(".") or hf.suffix.lower() == ".meta":
                        continue
                    if hf.suffix.lower() not in (".png", ".jpg", ".jpeg", ".json", ".txt"):
                        continue
                    dst_f = stage / "HighDefinition" / hf.relative_to(hd_root)
                    dst_f.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(hf, dst_f)
                    total_bytes += dst_f.stat().st_size

        # Export non-ROM supplement entries (pure-ASCII metadata JSONs, author redraws, community Mail files)
        # into rom-supplement.lpar + rom-supplement-index.json for green-base / full profiles.
        supplement_count = 0
        rom_idx_path = source_resource / "rom/rom-index.json"
        recipe_path = ROOT / "tools/data/rom_direct_recipe.json.gz"
        if profile in ("green-base", "full") and rom_idx_path.is_file() and recipe_path.is_file():
            import gzip

            rec_doc = json.loads(gzip.decompress(recipe_path.read_bytes()))
            recipe_rids = {e["resource"] for e in rec_doc.get("entries", [])}
            rom_idx = json.loads(rom_idx_path.read_text(encoding="utf-8"))
            supp_entries_src = [e for e in rom_idx.get("entries", []) if e["resource"] not in recipe_rids]
            if supp_entries_src:
                # Guardrail: never allow copyrighted 3D models or audio into extra supplement
                forbidden = [e["resource"] for e in supp_entries_src if e.get("format") in ("glb", "wav", "ogg")]
                if forbidden:
                    raise ValueError(f"Refusing to pack ROM media into extra supplement: {forbidden[:5]}")
                lpar_magic = b"LPAR0001"
                supp_lpar_path = stage / "rom-supplement.lpar"
                hasher = hashlib.sha256(lpar_magic)
                supp_out_entries: list[dict[str, Any]] = []
                pack_fhs: dict[str, Any] = {}
                try:
                    with supp_lpar_path.open("wb") as out_fh:
                        out_fh.write(lpar_magic)
                        cursor = len(lpar_magic)
                        for e in sorted(supp_entries_src, key=lambda r: r["resource"]):
                            p_rel = e["pack"]
                            if p_rel not in pack_fhs:
                                pack_fhs[p_rel] = (source_resource / p_rel).open("rb")
                            pfh = pack_fhs[p_rel]
                            pfh.seek(int(e["offset"]))
                            chunk = pfh.read(int(e["length"]))
                            out_fh.write(chunk)
                            hasher.update(chunk)
                            ne = dict(e)
                            ne["pack"] = "rom/packs/extra-supplement-000.lpar"
                            ne["offset"] = cursor
                            supp_out_entries.append(ne)
                            cursor += len(chunk)
                finally:
                    for fh in pack_fhs.values():
                        fh.close()
                supp_idx = {
                    "schema": "loveplus-rom-supplement-v1",
                    "pack": {
                        "path": "rom/packs/extra-supplement-000.lpar",
                        "size": supp_lpar_path.stat().st_size,
                        "sha256": hasher.hexdigest(),
                    },
                    "entries": supp_out_entries,
                }
                supp_idx_path = stage / "rom-supplement-index.json"
                supp_idx_path.write_text(
                    json.dumps(supp_idx, ensure_ascii=False, separators=(",", ":")) + "\n",
                    encoding="utf-8",
                )
                total_bytes += supp_lpar_path.stat().st_size + supp_idx_path.stat().st_size
                supplement_count = len(supp_out_entries)

        # Also bundle the 4 pure-ASCII runtime contract JSONs (0 pixels/audio/prose) into rom-loose-supplement.zip
        loose_contract_paths = (
            "ui/home-sd/native/home_sd_contract.json",
            "ui/story-result/native/sd_result_contract.json",
            "performance/unity_fashion_v1.json",
            "audio/streaming/LovePlusAudio/random_source/random_audio_runtime_contract_v1.json",
        )
        loose_supplement_count = 0
        if profile in ("green-base", "full") and (source_resource / "rom").is_dir():
            present_contracts = [rel for rel in loose_contract_paths if (source_resource / "rom" / rel).is_file()]
            if present_contracts:
                loose_zip_path = stage / "rom-loose-supplement.zip"
                with zipfile.ZipFile(loose_zip_path, "w", compression=zipfile.ZIP_DEFLATED) as zf:
                    for rel in present_contracts:
                        raw_txt = (source_resource / "rom" / rel).read_text(encoding="utf-8")
                        if any(ord(ch) > 127 for ch in raw_txt):
                            raise ValueError(f"Refusing non-ASCII payload in rom-loose-supplement: {rel}")
                        zf.writestr(rel, raw_txt.encode("utf-8"))
                total_bytes += loose_zip_path.stat().st_size
                loose_supplement_count = len(present_contracts)

        if as_zip or output.suffix.lower() == ".zip":
            with zipfile.ZipFile(output, "w", allowZip64=True) as zf:
                for p in sorted(stage.rglob("*")):
                    if p.is_file():
                        # Bundles & zips are already compressed; store directly to avoid wasted CPU
                        ctype = zipfile.ZIP_STORED if p.suffix in (".bundle", ".lpar", ".zip") else zipfile.ZIP_DEFLATED
                        zf.write(p, p.relative_to(stage).as_posix(), compress_type=ctype)
            final_bytes = output.stat().st_size
        else:
            stage.rename(output)
            final_bytes = total_bytes

    return {
        "output": str(output),
        "profile": profile,
        "asZip": as_zip or output.suffix.lower() == ".zip",
        "bundleCount": len(kept_bundles),
        "assetCount": len(kept_assets),
        "supplementCount": supplement_count,
        "looseSupplementCount": loose_supplement_count,
        "totalBytes": total_bytes,
        "outputBytes": final_bytes,
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_build = sub.add_parser("build", help="Build a standalone player toolkit directory or .zip")
    p_build.add_argument("--output", type=Path, required=True)
    p_build.add_argument("--zip", action="store_true")
    p_build.add_argument("--no-macos-decoder", action="store_true")
    p_build.add_argument("--extra-bin-dir", type=Path)

    p_verify = sub.add_parser("verify", help="Verify an isolated player toolkit outside the repo")
    p_verify.add_argument("--dist", type=Path, required=True)
    p_verify.add_argument("--rom", type=Path)
    p_verify.add_argument("--patch", type=Path)
    p_verify.add_argument("--limit", type=int, default=2)

    p_extra = sub.add_parser("export-extra", help="Export author extra/ pack (green-base, hd-only, or full) for players")
    p_extra.add_argument("--source", type=Path, default=ROOT / "resource")
    p_extra.add_argument("--profile", choices=["green-base", "hd-only", "full"], default="green-base")
    p_extra.add_argument("--output", type=Path, required=True)
    p_extra.add_argument("--zip", action="store_true")

    args = parser.parse_args(argv)
    if args.cmd == "build":
        rep = build_player_dist(
            args.output,
            include_macos_arm64_decoder=not args.no_macos_decoder,
            extra_bin_dir=args.extra_bin_dir,
            as_zip=args.zip,
        )
    elif args.cmd == "export-extra":
        rep = export_extra_pack(args.source, args.output, profile=args.profile, as_zip=args.zip)
    else:
        rep = verify_isolated_dist(args.dist, rom=args.rom, patch=args.patch, limit=args.limit)
    print(json.dumps(rep, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
