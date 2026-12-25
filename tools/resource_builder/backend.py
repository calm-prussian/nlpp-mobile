#!/usr/bin/env python3
"""Headless core engine for the 5-step New Love Plus+ Resource Builder.

Keeps all validation, progress reporting, cancellation, and .lpk assembly
decoupled from the GUI so every step can be unit-tested headlessly in CI.
"""
from __future__ import annotations

import hashlib
import json
import os
import platform
import shutil
import sys
import tempfile
import zipfile
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Callable

# Ensure repository root / PyInstaller bundle root is importable as `tools.*`
def bundle_root() -> Path:
    if getattr(sys, "frozen", False) and hasattr(sys, "_MEIPASS"):
        return Path(getattr(sys, "_MEIPASS")).resolve()
    return Path(__file__).resolve().parents[2]


_ROOT = bundle_root()
for _cand in (_ROOT, _ROOT / "tools"):
    if str(_cand) not in sys.path:
        sys.path.insert(0, str(_cand))

from tools.LovePlusPlayerPack import (
    ALLOWED_EXTRA_IMAGE_EXTS,
    PACK_EXTENSION,
    SCHEMA as PACK_SCHEMA,
    content_identity,
    normalize_extra_image_relpath,
    pack_extra_directory,
    pack_patch_files,
    safe_path,
    validate_manifest,
    verify_lpk,
    write_archive,
    write_overlay_zip,
)
from tools.LovePlusPlayerResources import resolve_siren_decoder
from tools.LovePlusRomDirectPack import SCHEMA as ROM_INDEX_SCHEMA
from tools.LovePlusRomImage import RomImage, RomImageError, _strip_romfs_prefix
from tools.LovePlusRomRebuild import ALL_GROUPS, rebuild_rom_all

EXPECTED_NLPP_TITLE_ID = "00040000000F4E00"
EXPECTED_PRODUCT_PREFIX = "CTR-P-BLPJ"


class BuilderError(ValueError):
    """User-facing validation or build error with localized Chinese explanation."""


@dataclass(frozen=True)
class ResourceContract:
    resource_version: str = "1.1.0"
    minimum_resource_version: str = "1.0.0"
    pack_extension: str = ".lpk"
    full_pack_template: str = "LovePlus-resources-{version}.lpk"
    extra_pack_name: str = "extra.lpk"
    patch_pack_template: str = "LovePlus-patch-{fromVersion}-to-{version}.lpk"

    @property
    def builder_version(self) -> str:
        """Builder version is locked 1:1 to the resource contract version it produces."""
        return self.resource_version

    @property
    def full_pack_filename(self) -> str:
        return self.full_pack_template.format(version=self.resource_version)

    @property
    def default_upgrade_patch_filename(self) -> str:
        return self.patch_pack_template.format(
            fromVersion=self.minimum_resource_version,
            version=self.resource_version,
        )


@dataclass(frozen=True)
class EnvironmentStatus:
    ready: bool
    platform_tag: str
    siren_decoder: Path | None
    ffmpeg_binary: Path | None
    missing_reason: str = ""


@dataclass(frozen=True)
class RomValidationResult:
    ok: bool
    rom_path: Path
    container: str = ""
    product_code: str = ""
    title_id: str = ""
    romfs_file_count: int = 0
    file_size_bytes: int = 0
    summary: str = ""
    error: str = ""


@dataclass(frozen=True)
class PatchValidationResult:
    ok: bool
    skipped: bool = False
    patch_path: Path | None = None
    kind: str = ""
    overlay_file_count: int = 0
    has_img_bin: bool = False
    has_text_resource: bool = False
    script_file_count: int = 0
    summary: str = ""
    error: str = ""


@dataclass(frozen=True)
class RomCheckpointStatus:
    exists: bool = False
    matches_inputs: bool = True
    progress_fraction: float = 0.0
    completed_groups: tuple[str, ...] = ()
    voice_done: int = 0
    voice_total: int = 0
    bgm_files_done: int = 0
    summary: str = ""


@dataclass(frozen=True)
class RomRebuildStepResult:
    rom_dir: Path
    file_count: int
    total_bytes: int
    rom_index_entries: int
    reports: dict[str, Any] = field(default_factory=dict)


@dataclass(frozen=True)
class ExtraValidationResult:
    ok: bool
    mode: str = "none"  # "none" | "lpk" | "dir"
    source_path: Path | None = None
    image_count: int = 0
    total_bytes: int = 0
    background_count: int = 0
    event_cg_count: int = 0
    ui_count: int = 0
    pack_version: str = ""
    summary: str = ""
    error: str = ""


@dataclass(frozen=True)
class FinalPackResult:
    output_lpk: Path
    resource_version: str
    content_id: str
    file_count: int
    rom_file_count: int
    extra_file_count: int
    archive_bytes: int
    uncompressed_bytes: int
    rom_deleted: bool


@dataclass(frozen=True)
class UnpackLpkResult:
    source_lpk: Path
    output_dir: Path
    group: str  # "extra" | "all"
    resource_version: str
    file_count: int
    total_bytes: int


@dataclass(frozen=True)
class FullLpkValidationResult:
    ok: bool
    source_path: Path
    resource_version: str = ""
    file_count: int = 0
    rom_file_count: int = 0
    extra_file_count: int = 0
    total_bytes: int = 0
    archive_bytes: int = 0
    has_raw_tail: bool = False
    summary: str = ""
    error: str = ""


@dataclass(frozen=True)
class ResourceFolderValidationResult:
    ok: bool
    root_dir: Path
    rom_dir: Path | None = None
    extra_dir: Path | None = None
    rom_file_count: int = 0
    extra_file_count: int = 0
    total_bytes: int = 0
    summary: str = ""
    error: str = ""


@dataclass(frozen=True)
class DeltaPackResult:
    output_lpk: Path
    patch_kind: str
    base_version: str
    target_version: str
    content_id: str
    file_count: int
    rom_file_count: int
    extra_file_count: int
    archive_bytes: int
    uncompressed_bytes: int


@dataclass(frozen=True)
class CustomPatchFolderValidationResult:
    ok: bool
    root_dir: Path
    rom_file_count: int = 0
    extra_file_count: int = 0
    total_bytes: int = 0
    summary: str = ""
    error: str = ""


@dataclass(frozen=True)
class LocalizationZipResult:
    output_zip: Path
    mode: str  # "delta" | "full"
    file_count: int
    rom_file_count: int
    replaced_pack_count: int
    archive_bytes: int
    uncompressed_bytes: int


@dataclass(frozen=True)
class LpkUpgradeResult:
    base_lpk: Path
    output_lpk: Path
    base_version: str
    output_version: str
    content_id: str
    total_file_count: int
    added_file_count: int
    overwritten_file_count: int
    archive_bytes: int
    uncompressed_bytes: int


def format_bytes(num_bytes: int) -> str:
    if num_bytes < 1024:
        return f"{num_bytes} B"
    if num_bytes < 1024 * 1024:
        return f"{num_bytes / 1024:.1f} KiB"
    if num_bytes < 1024 * 1024 * 1024:
        return f"{num_bytes / (1024 * 1024):.1f} MiB"
    return f"{num_bytes / (1024 * 1024 * 1024):.2f} GiB"


def _platform_os_arch() -> tuple[str, str, str]:
    sys_name = platform.system().lower()
    os_tag = {"darwin": "macos", "windows": "windows", "linux": "linux"}.get(sys_name, sys_name)
    mach = platform.machine().lower()
    arch_tag = {"arm64": "arm64", "aarch64": "arm64", "x86_64": "x64", "amd64": "x64"}.get(mach, mach)
    exe_suffix = ".exe" if os_tag == "windows" else ""
    return os_tag, arch_tag, exe_suffix


def load_resource_contract(explicit_path: Path | None = None) -> ResourceContract:
    """Load the canonical resource version contract shared between Builder and Unity App."""
    root = bundle_root()
    candidates = []
    if explicit_path is not None:
        candidates.append(Path(explicit_path))
    candidates.extend([
        root / "resource_contract.json",
        root / "unity-assets/bootstrap/LovePlusDemo/Runtime/resource_contract.json",
        Path(__file__).resolve().parent / "resource_contract.json",
    ])
    for cand in candidates:
        if cand.is_file():
            doc = json.loads(cand.read_text(encoding="utf-8"))
            res_ver = str(doc.get("resourceVersion") or "1.1.0").strip()
            min_ver = str(doc.get("minimumResourceVersion") or "1.0.0").strip()
            return ResourceContract(
                resource_version=res_ver,
                minimum_resource_version=min_ver,
                pack_extension=str(doc.get("packExtension") or PACK_EXTENSION).strip(),
                full_pack_template=str(doc.get("fullPackNameTemplate") or "LovePlus-resources-{version}.lpk").strip(),
                extra_pack_name=str(doc.get("extraPackDefaultName") or "extra.lpk").strip(),
                patch_pack_template=str(
                    doc.get("patchPackNameTemplate") or "LovePlus-patch-{fromVersion}-to-{version}.lpk"
                ).strip(),
            )
    return ResourceContract()


def configure_bundled_environment() -> EnvironmentStatus:
    """Prepend bundled FFmpeg / Siren14 binary folders to PATH and verify tool readiness."""
    root = bundle_root()
    here = Path(__file__).resolve().parent
    os_tag, arch_tag, exe_suffix = _platform_os_arch()
    plat_tag = f"{os_tag}-{arch_tag}"

    bin_dirs = [
        root / "bin" / plat_tag,
        root / "bin",
        here / "bin" / plat_tag,
        here / "bin",
        root / "tools" / "bin" / plat_tag,
    ]
    path_entries = os.environ.get("PATH", "").split(os.pathsep) if os.environ.get("PATH") else []
    for bdir in reversed(bin_dirs):
        if bdir.is_dir():
            bstr = str(bdir)
            if bstr not in path_entries:
                path_entries.insert(0, bstr)
    os.environ["PATH"] = os.pathsep.join(path_entries)

    # Resolve Siren14 decoder (accepts either dedicated ffmpeg-loveplus or unified bundled ffmpeg)
    decoder_candidates = [
        *(bdir / f"ffmpeg-loveplus{exe_suffix}" for bdir in bin_dirs),
        *(bdir / f"ffmpeg{exe_suffix}" for bdir in bin_dirs),
        resolve_siren_decoder(),
    ]
    siren_bin = next((p for p in decoder_candidates if p.is_file()), None)

    ffmpeg_which = shutil.which("ffmpeg")
    ffmpeg_bin = Path(ffmpeg_which).resolve() if ffmpeg_which else None

    if siren_bin is None and ffmpeg_bin is not None:
        # Check if system/PATH ffmpeg itself includes our Siren14 decoder patch
        siren_bin = ffmpeg_bin

    missing = []
    if siren_bin is None or not siren_bin.is_file():
        missing.append(f"缺少 Siren14 语音解码器 (ffmpeg-loveplus{exe_suffix})")
    if ffmpeg_bin is None or not ffmpeg_bin.is_file():
        missing.append(f"缺少音频转码器 (ffmpeg{exe_suffix})")

    return EnvironmentStatus(
        ready=not missing,
        platform_tag=plat_tag,
        siren_decoder=siren_bin,
        ffmpeg_binary=ffmpeg_bin,
        missing_reason="；".join(missing),
    )


def validate_rom_file(rom_path: Path) -> RomValidationResult:
    """Step 1: Verify that the user-selected 3DS image is a valid, decrypted New Love Plus+ ROM."""
    path = Path(rom_path).expanduser()
    if not path.exists() or not path.is_file():
        return RomValidationResult(ok=False, rom_path=path, error="未找到所选镜像文件，请重新选择。")
    size = path.stat().st_size
    if size == 0:
        return RomValidationResult(ok=False, rom_path=path, error="镜像文件为空 (0 B)。")

    try:
        with RomImage(path) as img:
            info = img.summary()
            exefs_entries = set(info.get("exefsEntries", []))
            has_code = ".code" in exefs_entries
            has_bcsar = img.has_romfs_file("Plus/Sound/NLPP.bcsar") or img.has_romfs_file("Plus/Sound/LP2_CTR.bcsar")
    except RomImageError as exc:
        msg = str(exc)
        if "Encrypted 3DS ROM" in msg:
            return RomValidationResult(
                ok=False,
                rom_path=path,
                file_size_bytes=size,
                error="检测到该 3DS 镜像处于【未解密】状态。请先使用 GodMode9、Citra 或 3DS 解密工具导出已解密的 .cci / .cia 镜像后再试。",
            )
        return RomValidationResult(
            ok=False,
            rom_path=path,
            file_size_bytes=size,
            error=f"无法解析 3DS 镜像格式（请选择合法的 .cci / .3ds / .cia 文件）：{msg}",
        )
    except Exception as exc:
        return RomValidationResult(
            ok=False,
            rom_path=path,
            file_size_bytes=size,
            error=f"读取镜像时出错：{exc}",
        )

    title_id = info.get("titleId", "")
    product_code = info.get("productCode", "")
    missing_parts = []
    if not info.get("hasImageArchive"):
        missing_parts.append("img.bin 图包")
    if not info.get("hasVoiceBank"):
        missing_parts.append("Siren14 语音库")
    if not has_bcsar:
        missing_parts.append("NLPP/LP2_CTR 音频库")
    if not info.get("hasScripts"):
        missing_parts.append("script 剧本目录")
    if not info.get("hasTextResource"):
        missing_parts.append("TextResource 文本表")
    if not has_code:
        missing_parts.append("ExeFS .code 程序段")

    if missing_parts:
        hint = ""
        if "ALPJ" in product_code:
            hint = "（检测到前作《New Love Plus》，本工具仅支持续作《New Love Plus+》CTR-P-BLPJ）"
        return RomValidationResult(
            ok=False,
            rom_path=path,
            container=info.get("container", ""),
            product_code=product_code,
            title_id=title_id,
            romfs_file_count=int(info.get("romfsFileCount", 0)),
            file_size_bytes=size,
            error=(
                f"该镜像不是完整的 3DS《New Love Plus+》镜像{hint}："
                f"识别到产品编号 {product_code or '未知'} (TitleID: {title_id or '未知'})，"
                f"缺少 {', '.join(missing_parts)}。"
            ),
        )

    container_upper = info.get("container", "cci").upper()
    summary = (
        f"镜像校验通过：{container_upper} 格式 | 产品编号 {product_code} | "
        f"TitleID {title_id} | 大小 {format_bytes(size)} | RomFS 共 {info['romfsFileCount']:,} 个文件（已解密）"
    )
    return RomValidationResult(
        ok=True,
        rom_path=path,
        container=info.get("container", ""),
        product_code=product_code,
        title_id=title_id,
        romfs_file_count=int(info.get("romfsFileCount", 0)),
        file_size_bytes=size,
        summary=summary,
    )


def validate_patch_input(patch_path: Path | None, rom_path: Path | None = None) -> PatchValidationResult:
    """Step 2: Validate an optional Chinese LayeredFS patch (.zip or extracted folder)."""
    if patch_path is None:
        return PatchValidationResult(
            ok=True,
            skipped=True,
            summary="未选择外置汉化补丁（将直接使用第一步镜像内置的文本与图片；若镜像本身为预汉化版可直接跳过本步）。",
        )

    path = Path(patch_path).expanduser()
    if not path.exists():
        return PatchValidationResult(ok=False, patch_path=path, error="未找到所选汉化补丁路径，请重新选择。")

    overlay_paths: list[str] = []
    kind = ""
    try:
        if path.is_dir():
            kind = "folder"
            for f in sorted(path.rglob("*")):
                if not f.is_file():
                    continue
                norm = _strip_romfs_prefix(f.relative_to(path).as_posix())
                if norm is not None:
                    overlay_paths.append(norm)
        elif path.is_file() and path.suffix.lower() == ".zip":
            kind = "zip"
            with zipfile.ZipFile(path, "r") as zf:
                bad_member = zf.testzip()
                if bad_member is not None:
                    return PatchValidationResult(
                        ok=False,
                        patch_path=path,
                        kind=kind,
                        error=f"补丁 ZIP 压缩包已损坏（CRC 校验失败文件：{bad_member}），请重新下载该补丁。",
                    )
                for zinfo in zf.infolist():
                    if zinfo.is_dir():
                        continue
                    norm = _strip_romfs_prefix(zinfo.filename)
                    if norm is not None:
                        overlay_paths.append(norm)
        elif path.is_file() and path.suffix.lower() in (".cci", ".3ds", ".cia", ".cxi"):
            kind = "rom"
            with RomImage(path) as pimg:
                overlay_paths = pimg.list_romfs_files()
        else:
            return PatchValidationResult(
                ok=False,
                patch_path=path,
                error="不支持的补丁格式：请选择汉化补丁 .zip 压缩包，或解压后的补丁文件夹。",
            )
    except zipfile.BadZipFile:
        return PatchValidationResult(
            ok=False,
            patch_path=path,
            kind="zip",
            error="所选文件不是有效的 ZIP 压缩包，或文件已损坏。",
        )
    except Exception as exc:
        return PatchValidationResult(
            ok=False,
            patch_path=path,
            kind=kind,
            error=f"读取汉化补丁失败：{exc}",
        )

    unique_paths = sorted(set(overlay_paths))
    if not unique_paths:
        return PatchValidationResult(
            ok=False,
            patch_path=path,
            kind=kind,
            error="未在该补丁中发现任何合法的《New Love Plus+》RomFS 覆盖文件（如 SystemData/、script/、img.bin 等），请检查是否选错了压缩包或目录。",
        )

    # Also verify RomImage can attach the patch cleanly when rom_path is already selected
    if rom_path is not None and Path(rom_path).is_file():
        try:
            with RomImage(Path(rom_path), path) as merged:
                _ = merged.summary()
        except Exception as exc:
            return PatchValidationResult(
                ok=False,
                patch_path=path,
                kind=kind,
                error=f"补丁无法挂载到当前镜像：{exc}",
            )

    has_img = "img.bin" in unique_paths
    has_text = any("TextResource" in p or p.endswith(".trb") for p in unique_paths)
    script_cnt = sum(1 for p in unique_paths if p.startswith("script/") and p.endswith((".sbin2", ".dbin2")))

    parts = []
    if has_text:
        parts.append("汉化文本字库")
    if has_img:
        parts.append("汉化 UI 图包 (img.bin)")
    if script_cnt:
        parts.append(f"剧本文件 {script_cnt:,} 个")
    detail = f"（包含 {'、'.join(parts)}）" if parts else ""
    kind_label = {"zip": "ZIP 压缩包", "folder": "解压目录", "rom": "补丁镜像"}.get(kind, kind)

    return PatchValidationResult(
        ok=True,
        skipped=False,
        patch_path=path,
        kind=kind,
        overlay_file_count=len(unique_paths),
        has_img_bin=has_img,
        has_text_resource=has_text,
        script_file_count=script_cnt,
        summary=f"汉化补丁校验通过：{kind_label} | 共识别 {len(unique_paths):,} 个有效覆盖文件{detail}",
    )


def verify_rebuilt_rom_dir(rom_dir: Path) -> tuple[int, int, int]:
    """Verify a rebuilt rom/ folder has valid catalog.json, rom-index.json, and all referenced .lpar packs.

    Returns (total_files, total_bytes, rom_index_entry_count).
    """
    rom_dir = Path(rom_dir).resolve()
    if not rom_dir.is_dir():
        raise BuilderError(f"未找到 rom 目录：{rom_dir}")
    cat_path = rom_dir / "catalog.json"
    idx_path = rom_dir / "rom-index.json"
    if not cat_path.is_file():
        raise BuilderError("rom 目录缺少 catalog.json，请先执行第三步解包与重建。")
    if not idx_path.is_file():
        raise BuilderError("rom 目录缺少 rom-index.json，请先执行第三步解包与重建。")

    idx_doc = json.loads(idx_path.read_text(encoding="utf-8"))
    if idx_doc.get("schema") != ROM_INDEX_SCHEMA:
        raise BuilderError(f"不支持的 rom-index.json 版本：{idx_doc.get('schema')}")
    for pack_rec in idx_doc.get("packs", []):
        rel_p = safe_path(pack_rec["path"])
        local_rel = rel_p[4:] if rel_p.startswith("rom/") else rel_p
        pfile = rom_dir / local_rel
        if not pfile.is_file() or pfile.stat().st_size != int(pack_rec["size"]):
            raise BuilderError(f"rom 分片包缺失或大小不符：{rel_p}")

    total_files = 0
    total_bytes = 0
    for dirpath, dirnames, filenames in os.walk(rom_dir):
        for fn in filenames:
            if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                continue
            fp = Path(dirpath) / fn
            if fp.is_file() and not fp.is_symlink():
                total_files += 1
                total_bytes += fp.stat().st_size

    return total_files, total_bytes, len(idx_doc.get("entries", []))


CHECKPOINT_FOLDER_NAME = ".rom-build-checkpoint"
_GROUP_LABELS_ZH = {
    "voice-vorbis": "角色语音库",
    "audio-bgm": "BGM 与音效",
    "scenarios-data": "剧情与口型数据",
    "models-anim": "3D 模型与动作",
    "ui-backgrounds": "背景与 CG/UI 贴图",
    "rom-direct-packs": "运行时分片包",
    "rom-raw-tail": "全量兜底原始资源库",
}


def _quick_path_fingerprint(path: Path | None) -> str:
    if path is None:
        return "none"
    p = Path(path).expanduser().resolve()
    if not p.exists():
        return f"missing:{p}"
    h = hashlib.sha256()
    if p.is_file():
        sz = p.stat().st_size
        h.update(f"file:{sz}:".encode("utf-8"))
        sample = 512 * 1024
        with p.open("rb") as fh:
            h.update(fh.read(sample))
            if sz > sample:
                fh.seek(max(0, sz - sample))
                h.update(fh.read(sample))
        return h.hexdigest()
    if p.is_dir():
        h.update(b"dir:")
        for dirpath, _dirnames, filenames in os.walk(p):
            for fn in sorted(filenames):
                if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                    continue
                fp = Path(dirpath) / fn
                if fp.is_file() and not fp.is_symlink():
                    rel = fp.relative_to(p).as_posix()
                    h.update(f"{rel}:{fp.stat().st_size}\n".encode("utf-8"))
        return h.hexdigest()
    return "unknown"


def compute_rebuild_fingerprint(
    rom_path: Path,
    patch_path: Path | None,
    resource_version: str,
    limit: int | None = None,
    groups: tuple[str, ...] = ALL_GROUPS,
) -> str:
    payload = json.dumps(
        {
            "pipelineSchema": 2,
            "rom": _quick_path_fingerprint(rom_path),
            "patch": _quick_path_fingerprint(patch_path),
            "resourceVersion": resource_version,
            "limit": limit,
            "groups": list(groups),
        },
        sort_keys=True,
        separators=(",", ":"),
    )
    return hashlib.sha256(payload.encode("utf-8")).hexdigest()


def clear_rom_checkpoint(output_workspace: Path) -> None:
    """Remove any unfinished Step 3 checkpoint directory inside output_workspace."""
    ckpt_root = Path(output_workspace).expanduser().resolve() / CHECKPOINT_FOLDER_NAME
    if ckpt_root.exists():
        shutil.rmtree(ckpt_root, ignore_errors=True)


def inspect_rom_checkpoint(
    output_workspace: Path,
    rom_path: Path | None = None,
    patch_path: Path | None = None,
    *,
    limit: int | None = None,
    groups: tuple[str, ...] = ALL_GROUPS,
) -> RomCheckpointStatus:
    """Inspect whether an unfinished, resumable Step 3 checkpoint exists in output_workspace."""
    ws = Path(output_workspace).expanduser().resolve()
    ckpt_root = ws / CHECKPOINT_FOLDER_NAME
    meta_file = ckpt_root / "meta.json"
    engine_dir = ckpt_root / "engine"
    if not meta_file.is_file() or not engine_dir.is_dir():
        return RomCheckpointStatus(exists=False)

    try:
        meta = json.loads(meta_file.read_text(encoding="utf-8"))
    except Exception:
        return RomCheckpointStatus(exists=False)

    contract = load_resource_contract()
    matches = True
    if rom_path is not None and Path(rom_path).expanduser().exists():
        expected_fp = compute_rebuild_fingerprint(
            Path(rom_path),
            Path(patch_path) if patch_path else None,
            contract.resource_version,
            limit,
            groups,
        )
        matches = meta.get("inputFingerprint") == expected_fp

    completed_groups: list[str] = []
    rom_ckpt_file = engine_dir / "rom_checkpoint.json"
    if rom_ckpt_file.is_file():
        try:
            rc_doc = json.loads(rom_ckpt_file.read_text(encoding="utf-8"))
            completed_groups = [
                g for g in ALL_GROUPS + ("rom-direct-packs", "rom-raw-tail")
                if g in (rc_doc.get("completedGroups") or {})
            ]
        except Exception:
            completed_groups = []

    voice_done = 0
    voice_total = 0
    v_ckpt_file = engine_dir / "voice_ckpt/voice_checkpoint.json"
    if v_ckpt_file.is_file():
        try:
            vc_doc = json.loads(v_ckpt_file.read_text(encoding="utf-8"))
            voice_done = int(vc_doc.get("nextIndex", 0))
            voice_total = int(vc_doc.get("totalSelected", 0))
        except Exception:
            pass

    bgm_files_done = 0
    portable_dir = engine_dir / "rom_stage/audio/portable"
    if "audio-bgm" not in completed_groups and portable_dir.is_dir():
        bgm_files_done = sum(
            1 for f in portable_dir.rglob("*.ogg")
            if f.is_file() and not f.name.endswith(".tmp.ogg")
        )

    if not completed_groups and voice_done == 0 and bgm_files_done == 0:
        return RomCheckpointStatus(exists=False)

    # Estimate overall fraction matching rebuild_rom_all weights
    stage_fracs = {
        "voice-vorbis": 0.42,
        "audio-bgm": 0.54,
        "scenarios-data": 0.62,
        "models-anim": 0.74,
        "ui-backgrounds": 0.85,
        "rom-direct-packs": 0.95,
    }
    frac = 0.0
    for g in completed_groups:
        frac = max(frac, stage_fracs.get(g, frac))
    if "voice-vorbis" not in completed_groups and voice_total > 0:
        frac = max(frac, 0.02 + 0.40 * (voice_done / voice_total))
    elif "audio-bgm" not in completed_groups and bgm_files_done > 0:
        frac = max(frac, min(0.53, 0.43 + 0.10 * min(1.0, bgm_files_done / 1700.0)))
    frac = round(frac * 0.96, 3)

    if not matches:
        return RomCheckpointStatus(
            exists=True,
            matches_inputs=False,
            progress_fraction=0.0,
            completed_groups=tuple(completed_groups),
            voice_done=voice_done,
            voice_total=voice_total,
            bgm_files_done=bgm_files_done,
            summary="检测到旧的解包断点（但与当前所选镜像/补丁不一致），开始解包时将自动清理并从头重建。",
        )

    parts = [_GROUP_LABELS_ZH.get(g, g) for g in completed_groups]
    if "voice-vorbis" not in completed_groups and voice_done > 0:
        parts.append(f"角色语音 {voice_done:,}/{voice_total:,}")
    if "audio-bgm" not in completed_groups and bgm_files_done > 0:
        parts.append(f"已合成 BGM/音效 {bgm_files_done:,} 轨")
    detail = "、".join(parts) if parts else "部分缓存"
    return RomCheckpointStatus(
        exists=True,
        matches_inputs=True,
        progress_fraction=frac,
        completed_groups=tuple(completed_groups),
        voice_done=voice_done,
        voice_total=voice_total,
        bgm_files_done=bgm_files_done,
        summary=f"⏸ 检测到上次未完成的断点进度（{int(frac * 100)}%，已保存：{detail}）。点击「继续上次解包」即可接着执行！",
    )


def run_rom_rebuild_step(
    rom_path: Path,
    output_workspace: Path,
    *,
    patch_path: Path | None = None,
    workers: int = 4,
    limit: int | None = None,
    groups: tuple[str, ...] = ALL_GROUPS,
    resume: bool = True,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> RomRebuildStepResult:
    """Step 3: Unpack, transcode, rebuild, and verify `<output_workspace>/rom/` with automatic checkpoint/resume."""
    env = configure_bundled_environment()
    if not env.ready or env.siren_decoder is None:
        raise BuilderError(f"运行环境缺少必要组件：{env.missing_reason}")

    contract = load_resource_contract()
    workspace = Path(output_workspace).expanduser().resolve()
    workspace.mkdir(parents=True, exist_ok=True)
    target_rom_dir = workspace / "rom"

    rom_resolved = Path(rom_path).expanduser().resolve()
    patch_resolved = Path(patch_path).expanduser().resolve() if patch_path else None
    fp = compute_rebuild_fingerprint(rom_resolved, patch_resolved, contract.resource_version, limit, groups)

    ckpt_root = workspace / CHECKPOINT_FOLDER_NAME
    meta_file = ckpt_root / "meta.json"
    engine_ckpt = ckpt_root / "engine"
    staged_rom = ckpt_root / "final_rom"

    if not resume and ckpt_root.exists():
        shutil.rmtree(ckpt_root, ignore_errors=True)
    elif meta_file.is_file():
        try:
            old_meta = json.loads(meta_file.read_text(encoding="utf-8"))
            if old_meta.get("inputFingerprint") != fp:
                shutil.rmtree(ckpt_root, ignore_errors=True)
        except Exception:
            shutil.rmtree(ckpt_root, ignore_errors=True)

    ckpt_root.mkdir(parents=True, exist_ok=True)
    if staged_rom.exists():
        shutil.rmtree(staged_rom, ignore_errors=True)
    meta_file.write_text(
        json.dumps(
            {
                "schema": "loveplus-rebuild-checkpoint-meta-v1",
                "inputFingerprint": fp,
                "romName": rom_resolved.name,
                "patchName": patch_resolved.name if patch_resolved else None,
                "resourceVersion": contract.resource_version,
            },
            ensure_ascii=False,
            indent=2,
        ),
        encoding="utf-8",
    )

    rep = rebuild_rom_all(
        rom_resolved,
        staged_rom,
        patch=patch_resolved,
        decoder=env.siren_decoder,
        groups=groups,
        limit=limit,
        workers=max(1, int(workers)),
        version=contract.resource_version,
        deterministic_cross_platform=True,
        on_progress=(
            lambda frac, msg: on_progress(frac * 0.96, msg)
            if on_progress is not None
            else None
        ),
        is_cancelled=is_cancelled,
        checkpoint_dir=engine_ckpt,
    )
    if on_progress is not None:
        on_progress(0.97, "正在校验生成的 rom/ 分片包与目录完整性…")
    file_count, total_bytes, idx_entries = verify_rebuilt_rom_dir(staged_rom)

    if target_rom_dir.exists():
        shutil.rmtree(target_rom_dir)
    staged_rom.rename(target_rom_dir)
    shutil.rmtree(ckpt_root, ignore_errors=True)
    if on_progress is not None:
        on_progress(
            1.0,
            f"rom 文件夹生成并校验完成（共 {file_count:,} 个文件，{format_bytes(total_bytes)}）",
        )
    return RomRebuildStepResult(
        rom_dir=target_rom_dir,
        file_count=file_count,
        total_bytes=total_bytes,
        rom_index_entries=idx_entries,
        reports=rep.get("reports", {}),
    )


def _categorize_extra_relpaths(relpaths: list[str]) -> tuple[int, int, int]:
    bg = sum(1 for r in relpaths if "Backgrounds/" in r)
    ev = sum(1 for r in relpaths if "EventSprites/" in r)
    ui = sum(1 for r in relpaths if "/UI/" in r or r.startswith("UI/"))
    return bg, ev, ui


def validate_extra_input(extra_path: Path | None, *, verify_hashes: bool = True) -> ExtraValidationResult:
    """Step 4: Validate an optional `extra.lpk` package or a loose `extra/` redraw image folder."""
    if extra_path is None:
        return ExtraValidationResult(
            ok=True,
            mode="none",
            summary="未选择高清资源包（游戏将全程使用原版画质资源）。",
        )

    path = Path(extra_path).expanduser()
    if not path.exists():
        return ExtraValidationResult(ok=False, source_path=path, error="未找到所选高清资源路径，请重新选择。")

    if path.is_file():
        if path.suffix.lower() not in (".lpk", ".lpcontent"):
            return ExtraValidationResult(
                ok=False,
                mode="lpk",
                source_path=path,
                error="请选择 .lpk 格式的高清扩展包（如 extra.lpk），或直接选择包含高清图片的文件夹。",
            )
        try:
            manifest = verify_lpk(path, allow_extra=True, verify_hashes=verify_hashes)
        except zipfile.BadZipFile:
            return ExtraValidationResult(
                ok=False,
                mode="lpk",
                source_path=path,
                error="所选 .lpk 文件已损坏或不是有效的资源包。",
            )
        except Exception as exc:
            return ExtraValidationResult(
                ok=False,
                mode="lpk",
                source_path=path,
                error=f"高清资源包校验未通过：{exc}",
            )

        if manifest.get("group") != "extra":
            return ExtraValidationResult(
                ok=False,
                mode="lpk",
                source_path=path,
                error="所选文件是完整游戏资源包，而非独立的高清扩展包 (extra.lpk)。请选择 extra.lpk 或本地高清图片目录。",
            )

        rels = [r["path"] for r in manifest["files"]]
        bg, ev, ui = _categorize_extra_relpaths(rels)
        total_b = int(manifest.get("totalBytes", 0))
        ver = str(manifest.get("contentVersion", ""))
        return ExtraValidationResult(
            ok=True,
            mode="lpk",
            source_path=path,
            image_count=len(rels),
            total_bytes=total_b,
            background_count=bg,
            event_cg_count=ev,
            ui_count=ui,
            pack_version=ver,
            summary=(
                f"高清扩展包校验通过：共 {len(rels):,} 张高清图（背景 {bg:,} / CG {ev:,} / UI {ui:,}），"
                f"总大小 {format_bytes(total_b)}"
            ),
        )

    if path.is_dir():
        rels = []
        seen: set[str] = set()
        total_b = 0
        for dirpath, dirnames, filenames in os.walk(path):
            for d in dirnames:
                if (Path(dirpath) / d).is_symlink():
                    return ExtraValidationResult(
                        ok=False,
                        mode="dir",
                        source_path=path,
                        error=f"高清目录内不支持符号链接文件夹：{d}",
                    )
            for fn in sorted(filenames):
                if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                    continue
                fp = Path(dirpath) / fn
                if fp.is_symlink() or not fp.is_file():
                    return ExtraValidationResult(
                        ok=False,
                        mode="dir",
                        source_path=path,
                        error=f"高清目录内存在非常规文件：{fn}",
                    )
                if fp.suffix.lower() not in ALLOWED_EXTRA_IMAGE_EXTS:
                    rel_bad = fp.relative_to(path).as_posix()
                    return ExtraValidationResult(
                        ok=False,
                        mode="dir",
                        source_path=path,
                        error=f"extra 高清目录仅允许包含图片文件 (.png / .jpg)，请移除非图片文件：{rel_bad}",
                    )
                norm = normalize_extra_image_relpath(fp.relative_to(path).as_posix())
                if path.name == "HighDefinition" and not norm.startswith("HighDefinition/"):
                    norm = f"HighDefinition/{norm}"
                key = norm.casefold()
                if key in seen:
                    return ExtraValidationResult(
                        ok=False,
                        mode="dir",
                        source_path=path,
                        error=f"高清目录内存在重名冲突路径：{norm}",
                    )
                seen.add(key)
                rels.append(norm)
                total_b += fp.stat().st_size

        if not rels:
            return ExtraValidationResult(
                ok=False,
                mode="dir",
                source_path=path,
                error="所选文件夹内没有找到任何 .png 或 .jpg 图片。",
            )

        bg, ev, ui = _categorize_extra_relpaths(rels)
        return ExtraValidationResult(
            ok=True,
            mode="dir",
            source_path=path,
            image_count=len(rels),
            total_bytes=total_b,
            background_count=bg,
            event_cg_count=ev,
            ui_count=ui,
            summary=(
                f"本地高清目录校验通过：共 {len(rels):,} 张高清图（背景 {bg:,} / CG {ev:,} / UI {ui:,}），"
                f"总大小 {format_bytes(total_b)}"
            ),
        )

    return ExtraValidationResult(ok=False, source_path=path, error="无效的高清资源路径。")


def create_extra_lpk(
    extra_dir: Path,
    output_lpk: Path,
    *,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> dict:
    """Pack a user's loose `extra/` redraw folder into a standalone `extra.lpk` package."""
    contract = load_resource_contract()
    check = validate_extra_input(extra_dir)
    if not check.ok or check.mode != "dir":
        raise BuilderError(check.error or "请选择有效的本地 extra 图片目录")
    out = Path(output_lpk).expanduser().resolve()
    if out.suffix.lower() != contract.pack_extension:
        out = out.with_suffix(contract.pack_extension)

    manifest = pack_extra_directory(
        Path(extra_dir).expanduser().resolve(),
        out,
        version=contract.resource_version,
        on_progress=(
            lambda done, total, name: on_progress(
                done / max(1, total),
                f"正在打包高清图片 ({format_bytes(done)} / {format_bytes(total)})：{name}",
            )
            if on_progress is not None
            else None
        ),
        is_cancelled=is_cancelled,
    )
    return manifest


def _sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as fh:
        for chunk in iter(lambda: fh.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def build_final_resource_lpk(
    rom_dir: Path,
    output_dir: Path,
    *,
    extra_source: Path | None = None,
    delete_rom_after: bool = False,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> FinalPackResult:
    """Step 5: Merge `rom/` + optional `extra` (`extra.lpk` or folder) directly into `LovePlus-resources-{version}.lpk`.

    Streams files directly into the final ZIP64 `.lpk` without duplicating the multi-GB `rom/` tree on disk.
    """
    def _check_cancel() -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("打包已取消")

    def _report(frac: float, msg: str) -> None:
        _check_cancel()
        if on_progress is not None:
            on_progress(max(0.0, min(1.0, frac)), msg)

    contract = load_resource_contract()
    rom_root = Path(rom_dir).expanduser().resolve()
    out_root = Path(output_dir).expanduser().resolve()
    out_root.mkdir(parents=True, exist_ok=True)
    if rom_root == out_root:
        raise BuilderError("输出目录不能与 rom 目录本身相同（请选择 rom 的上级工作目录或其他目录）。")

    _report(0.01, "正在核对 rom/ 目录与索引完整性…")
    verify_rebuilt_rom_dir(rom_root)

    extra_check = validate_extra_input(extra_source, verify_hashes=False)
    if not extra_check.ok:
        raise BuilderError(extra_check.error)

    target_lpk = out_root / contract.full_pack_filename

    with tempfile.TemporaryDirectory(prefix=".lpk-extra-", dir=out_root) as tmp_extra_root:
        files_map: dict[str, Path] = {}
        known_hashes: dict[str, tuple[int, str]] = {}

        # Preload already-computed SHA-256 digests from rom/catalog.json and rom/rom-index.json
        cat_doc = json.loads((rom_root / "catalog.json").read_text(encoding="utf-8"))
        catalog_expected: dict[str, tuple[int, str]] = {}
        for pkg in cat_doc.get("packages", []):
            for frec in pkg.get("files", []):
                rel_c = f"rom/{safe_path(frec['path'])}"
                catalog_expected[rel_c] = (int(frec["size"]), str(frec["sha256"]))

        precomputed_pack_hashes: dict[str, tuple[int, str]] = dict(catalog_expected)
        rom_idx_doc = json.loads((rom_root / "rom-index.json").read_text(encoding="utf-8"))
        for prec in rom_idx_doc.get("packs", []):
            rel_p = safe_path(prec["path"])
            if not rel_p.startswith("rom/"):
                rel_p = f"rom/{rel_p}"
            if "size" in prec and "sha256" in prec:
                precomputed_pack_hashes[rel_p] = (int(prec["size"]), str(prec["sha256"]))

        for dirpath, dirnames, filenames in os.walk(rom_root):
            for d in dirnames:
                if (Path(dirpath) / d).is_symlink():
                    raise BuilderError(f"rom 目录内包含非法符号链接：{d}")
            for fn in sorted(filenames):
                if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                    continue
                fp = Path(dirpath) / fn
                if fp.is_symlink() or not fp.is_file():
                    continue
                rel = safe_path(f"rom/{fp.relative_to(rom_root).as_posix()}")
                files_map[rel] = fp
                if rel in precomputed_pack_hashes and fp.stat().st_size == precomputed_pack_hashes[rel][0]:
                    known_hashes[rel] = precomputed_pack_hashes[rel]

        rom_file_count = len(files_map)
        extra_file_count = 0

        if extra_check.mode == "dir" and extra_check.source_path is not None:
            _report(0.04, "正在扫描本地 extra 高清图片目录…")
            eroot = extra_check.source_path.resolve()
            for dirpath, _dirnames, filenames in os.walk(eroot):
                for fn in sorted(filenames):
                    if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                        continue
                    fp = Path(dirpath) / fn
                    norm = normalize_extra_image_relpath(fp.relative_to(eroot).as_posix())
                    if eroot.name == "HighDefinition" and not norm.startswith("HighDefinition/"):
                        norm = f"HighDefinition/{norm}"
                    dest_rel = safe_path(f"extra/{norm}")
                    files_map[dest_rel] = fp
                    extra_file_count += 1

        elif extra_check.mode == "lpk" and extra_check.source_path is not None:
            _report(0.04, "正在解包并校验 extra.lpk 高清扩展包…")
            extra_stage = Path(tmp_extra_root) / "extra_extracted"
            extra_stage.mkdir(parents=True, exist_ok=True)
            with zipfile.ZipFile(extra_check.source_path, "r") as zf:
                emanifest = json.loads(zf.read("manifest.json").decode("utf-8"))
                validate_manifest(emanifest, allow_extra=True)
                ebytes_total = max(1, int(emanifest.get("totalBytes", 1)))
                ebytes_done = 0
                for rec in emanifest["files"]:
                    _check_cancel()
                    norm = normalize_extra_image_relpath(rec["path"])
                    dest_rel = safe_path(f"extra/{norm}")
                    extracted_p = extra_stage / norm
                    extracted_p.parent.mkdir(parents=True, exist_ok=True)
                    digest = hashlib.sha256()
                    written = 0
                    with zf.open(rec["path"], "r") as src, extracted_p.open("wb") as dst:
                        for chunk in iter(lambda: src.read(1024 * 1024), b""):
                            _check_cancel()
                            dst.write(chunk)
                            digest.update(chunk)
                            written += len(chunk)
                            ebytes_done += len(chunk)
                    if written != rec["size"] or digest.hexdigest() != rec["sha256"]:
                        raise BuilderError(f"extra.lpk 文件校验失败：{rec['path']}")
                    files_map[dest_rel] = extracted_p
                    known_hashes[dest_rel] = (written, rec["sha256"])
                    extra_file_count += 1
                    _report(
                        0.04 + 0.12 * (ebytes_done / ebytes_total),
                        f"正在读取高清扩展包 ({extra_file_count:,}/{len(emanifest['files']):,})…",
                    )

        # Compute manifest records (reusing verified catalog / rom-index / extra.lpk digests, hashing remaining files)
        _report(0.17, "正在计算资源清单与 SHA-256 摘要…")
        sorted_rels = sorted(files_map)
        records: list[dict[str, Any]] = []
        total_bytes = 0
        to_hash_bytes = max(1, sum(files_map[r].stat().st_size for r in sorted_rels if r not in known_hashes))
        hashed_bytes = 0
        last_hash_report_mb = -1

        for rel in sorted_rels:
            _check_cancel()
            fp = files_map[rel]
            if rel in known_hashes:
                sz, sha = known_hashes[rel]
            else:
                h = hashlib.sha256()
                sz = 0
                with fp.open("rb") as fh:
                    for chunk in iter(lambda: fh.read(1024 * 1024), b""):
                        _check_cancel()
                        h.update(chunk)
                        sz += len(chunk)
                        hashed_bytes += len(chunk)
                        cur_mb_bucket = hashed_bytes // (16 * 1024 * 1024)
                        if cur_mb_bucket != last_hash_report_mb:
                            last_hash_report_mb = cur_mb_bucket
                            _report(
                                0.17 + 0.13 * min(1.0, hashed_bytes / to_hash_bytes),
                                f"正在生成清单校验值 ({format_bytes(hashed_bytes)} / {format_bytes(to_hash_bytes)})…",
                            )
                sha = h.hexdigest()
            total_bytes += sz
            records.append({"path": rel, "size": sz, "sha256": sha})

        # Verify every rom/catalog.json entry is present and matches
        record_lookup = {r["path"]: (r["size"], r["sha256"]) for r in records}
        for c_rel, expected_pair in catalog_expected.items():
            if record_lookup.get(c_rel) != expected_pair:
                raise BuilderError(f"rom 目录文件与 catalog.json 不一致：{c_rel}（请重新执行第三步解包重建）")

        manifest = {
            "schema": PACK_SCHEMA,
            "runtimeVersion": 3,
            "contentVersion": contract.resource_version,
            "group": "all",
            "requiredGroups": ["all"],
            "totalBytes": total_bytes,
            "contentId": content_identity(contract.resource_version, records),
            "files": records,
        }
        validate_manifest(manifest, allow_extra=False)

        _report(0.30, f"正在流式写入 {contract.full_pack_filename}…")
        last_ui_pct = -1

        def _on_write_progress(done_b: int, all_b: int, cur_name: str) -> None:
            nonlocal last_ui_pct
            frac_w = done_b / max(1, all_b)
            pct = int(frac_w * 200)  # Throttle UI updates to every 0.5%
            if pct != last_ui_pct:
                last_ui_pct = pct
                _report(
                    0.30 + 0.67 * frac_w,
                    f"正在写入 {contract.full_pack_filename} ({format_bytes(done_b)} / {format_bytes(all_b)})…",
                )

        write_archive(
            files_map,
            target_lpk,
            manifest,
            on_progress=_on_write_progress,
            is_cancelled=is_cancelled,
        )

        _report(0.98, f"正在核验 {contract.full_pack_filename} 包头与目录结构…")
        verify_lpk(target_lpk, allow_extra=False, verify_hashes=False)

    rom_deleted = False
    if delete_rom_after and rom_root.is_dir():
        _report(0.99, "正在按勾选设置清理中间 rom/ 文件夹…")
        shutil.rmtree(rom_root)
        rom_deleted = True

    archive_bytes = target_lpk.stat().st_size
    _report(
        1.0,
        f"打包完成：{target_lpk.name} ({format_bytes(archive_bytes)}，共 {len(records):,} 个文件)",
    )
    return FinalPackResult(
        output_lpk=target_lpk,
        resource_version=contract.resource_version,
        content_id=manifest["contentId"],
        file_count=len(records),
        rom_file_count=rom_file_count,
        extra_file_count=extra_file_count,
        archive_bytes=archive_bytes,
        uncompressed_bytes=total_bytes,
        rom_deleted=rom_deleted,
    )


# ---------------------------------------------------------------------------
# Standalone Toolbox Utilities:
#   1. extra.lpk Pack / Unpack
#   2. Full LovePlus-resources.lpk Unpack / Structural-Check-Only Pack
# ---------------------------------------------------------------------------

def _check_magic_header(path: Path, rel_hint: str = "") -> str | None:
    """Fast magic-header / format sanity check (no MD5/SHA-256). Returns error message or None."""
    ext = path.suffix.lower()
    try:
        size = path.stat().st_size
    except OSError as exc:
        return f"无法读取文件：{exc}"
    if size <= 0:
        return "文件为空 (0 B)"

    try:
        with path.open("rb") as fh:
            head = fh.read(16)
    except OSError as exc:
        return f"读取文件头失败：{exc}"

    if ext == ".png":
        if not head.startswith(b"\x89PNG\r\n\x1a\n"):
            return "PNG 文件头损坏或格式不正确"
    elif ext in (".jpg", ".jpeg"):
        if not head.startswith(b"\xff\xd8\xff"):
            return "JPEG 文件头损坏或格式不正确"
    elif ext == ".ogg":
        if not head.startswith(b"OggS"):
            return "OGG 音频文件头损坏（缺少 OggS 标识）"
    elif ext == ".lpar":
        hint_lower = rel_hint.lower()
        if "/voice/" in hint_lower or path.name.lower().startswith("voice-"):
            if not head.startswith(b"OggS"):
                return "语音分片包文件头损坏（缺少 OggS 标识）"
        elif "/images/" in hint_lower or path.name.lower().startswith("image-"):
            if not (head.startswith(b"\x89PNG\r\n\x1a\n") or head.startswith(b"\xff\xd8\xff")):
                return "图片分片包文件头损坏（非 PNG/JPEG 起始数据）"
        else:
            if not head.startswith(b"LPAR"):
                return "LPAR 分片包文件头损坏（缺少 LPAR 标识）"
    elif ext == ".lpap":
        if not head.startswith(b"LPAP"):
            return "LPAP 动画包文件头损坏（缺少 LPAP 标识）"
    elif ext == ".sf2":
        if len(head) < 12 or head[:4] != b"RIFF" or head[8:12] != b"sfbk":
            return "SF2 音色库文件头损坏（缺少 RIFF/sfbk 标识）"
    elif ext == ".json":
        try:
            json.loads(path.read_text(encoding="utf-8"))
        except Exception as exc:
            return f"JSON 格式损坏：{exc}"
    return None


def _extract_lpk_entries(
    lpk_path: Path,
    output_dir: Path,
    *,
    expected_group: str,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> UnpackLpkResult:
    def _check_cancel() -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("解包已取消")

    def _report(frac: float, msg: str) -> None:
        _check_cancel()
        if on_progress is not None:
            on_progress(max(0.0, min(1.0, frac)), msg)

    src = Path(lpk_path).expanduser().resolve()
    dst_root = Path(output_dir).expanduser().resolve()
    if not src.is_file():
        raise BuilderError(f"找不到指定的 .lpk 文件：{src}")

    _report(0.01, f"正在核对 {src.name} 包头与清单…")
    try:
        manifest = verify_lpk(src, allow_extra=True, verify_hashes=False)
    except Exception as exc:
        raise BuilderError(f"资源包格式无效或已损坏：{exc}") from exc

    group = str(manifest.get("group", ""))
    if group != expected_group:
        if expected_group == "extra":
            raise BuilderError(
                "所选文件是完整游戏资源包 (LovePlus-resources)，请使用左侧「完整资源包 (.lpk) 打包 / 解包」工具。"
            )
        raise BuilderError(
            "所选文件是高清扩展包 (extra.lpk)，请使用左侧「extra.lpk 打包 / 解包」工具。"
        )

    dst_root.mkdir(parents=True, exist_ok=True)
    records = manifest["files"]
    total_bytes = max(1, int(manifest.get("totalBytes", 0)))
    done_bytes = 0
    extracted_count = 0
    last_pct = -1

    with zipfile.ZipFile(src, "r") as zf:
        for rec in records:
            _check_cancel()
            rel = safe_path(rec["path"])
            out_file = dst_root / rel
            if not out_file.resolve().is_relative_to(dst_root):
                raise BuilderError(f"检测到非法解压路径：{rel}")
            out_file.parent.mkdir(parents=True, exist_ok=True)
            with zf.open(rel, "r") as zsrc, out_file.open("wb") as fdst:
                for chunk in iter(lambda: zsrc.read(1024 * 1024), b""):
                    _check_cancel()
                    fdst.write(chunk)
                    done_bytes += len(chunk)
                    pct = int((done_bytes / total_bytes) * 200)
                    if pct != last_pct:
                        last_pct = pct
                        _report(
                            0.02 + 0.96 * min(1.0, done_bytes / total_bytes),
                            f"正在解包 ({extracted_count + 1:,}/{len(records):,}，{format_bytes(done_bytes)} / {format_bytes(total_bytes)})…",
                        )
            extracted_count += 1

    _report(1.0, f"解包完成：共还原 {extracted_count:,} 个文件 ({format_bytes(done_bytes)})")
    return UnpackLpkResult(
        source_lpk=src,
        output_dir=dst_root,
        group=group,
        resource_version=str(manifest.get("contentVersion", "")),
        file_count=extracted_count,
        total_bytes=int(manifest.get("totalBytes", done_bytes)),
    )


def unpack_extra_lpk(
    lpk_path: Path,
    output_dir: Path,
    *,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> UnpackLpkResult:
    """Unpack a standalone `extra.lpk` archive into a local folder of HD images."""
    return _extract_lpk_entries(
        lpk_path,
        output_dir,
        expected_group="extra",
        on_progress=on_progress,
        is_cancelled=is_cancelled,
    )


def validate_full_lpk(lpk_path: Path) -> FullLpkValidationResult:
    """Validate that a selected file is a valid full `LovePlus-resources-*.lpk` package (no hash scan)."""
    path = Path(lpk_path).expanduser()
    if not path.is_file():
        return FullLpkValidationResult(ok=False, source_path=path, error="未找到所选资源包文件。")
    try:
        manifest = verify_lpk(path, allow_extra=True, verify_hashes=False)
    except Exception as exc:
        return FullLpkValidationResult(ok=False, source_path=path, error=f"资源包格式无效或损坏：{exc}")

    if manifest.get("group") != "all":
        return FullLpkValidationResult(
            ok=False,
            source_path=path,
            error="所选文件是高清扩展包 (extra.lpk)，不是完整资源包。请使用「extra.lpk 打包 / 解包」工具。",
        )

    records = manifest["files"]
    rom_count = sum(1 for r in records if str(r["path"]).startswith("rom/"))
    extra_count = sum(1 for r in records if str(r["path"]).startswith("extra/"))
    has_raw_tail = any(str(r["path"]) == "rom/raw-archive/index.json" for r in records)
    total_b = int(manifest.get("totalBytes", 0))
    archive_b = path.stat().st_size
    ver = str(manifest.get("contentVersion", ""))
    tail_badge = "已含全量兜底库" if has_raw_tail else "旧版包（未含 v1.1 全量兜底库）"
    return FullLpkValidationResult(
        ok=True,
        source_path=path,
        resource_version=ver,
        file_count=len(records),
        rom_file_count=rom_count,
        extra_file_count=extra_count,
        total_bytes=total_b,
        archive_bytes=archive_b,
        has_raw_tail=has_raw_tail,
        summary=(
            f"完整资源包校验通过：版本 v{ver}（{tail_badge}） | 共 {len(records):,} 个文件"
            f"（rom {rom_count:,} + extra {extra_count:,}）| 压缩包 {format_bytes(archive_b)} / 解包后 {format_bytes(total_b)}"
        ),
    )


def unpack_full_resource_lpk(
    lpk_path: Path,
    output_dir: Path,
    *,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> UnpackLpkResult:
    """Unpack a full `LovePlus-resources-{version}.lpk` (or legacy `.lpcontent`) back into a resource folder."""
    return _extract_lpk_entries(
        lpk_path,
        output_dir,
        expected_group="all",
        on_progress=on_progress,
        is_cancelled=is_cancelled,
    )


def validate_resource_folder_for_pack(folder_path: Path) -> ResourceFolderValidationResult:
    """Validate a local `resource/` (containing `rom/` + optional `extra/`) or direct `rom/` directory.

    Performs structural completeness & file-format sanity checks ONLY (does NOT verify
    MD5/SHA-256 digests against historical manifests), so edited/replaced assets pass as
    long as no required files are missing and every file's format/header is intact.
    """
    root = Path(folder_path).expanduser()
    if not root.exists() or not root.is_dir():
        return ResourceFolderValidationResult(ok=False, root_dir=root, error="请选择有效的本地资源文件夹。")
    root = root.resolve()

    if (root / "rom").is_dir():
        rom_dir = root / "rom"
        extra_dir: Path | None = (root / "extra") if (root / "extra").is_dir() else None
    elif (root / "rom-index.json").is_file() or (root / "catalog.json").is_file():
        rom_dir = root
        extra_dir = None
    else:
        return ResourceFolderValidationResult(
            ok=False,
            root_dir=root,
            error="目录结构无效：未找到 rom/ 子目录（也未找到 rom-index.json / catalog.json）。请选择包含 rom/ 的 resource 文件夹，或直接选择 rom/ 文件夹。",
        )

    issues: list[str] = []

    def _add_issue(msg: str) -> None:
        if len(issues) < 25:
            issues.append(msg)

    # 1) Core rom-index.json + LPAR shards + byte-range integrity (no hash check)
    rom_idx_path = rom_dir / "rom-index.json"
    if not rom_idx_path.is_file():
        _add_issue("缺少核心索引文件：rom/rom-index.json")
    else:
        try:
            rom_idx = json.loads(rom_idx_path.read_text(encoding="utf-8"))
        except Exception as exc:
            _add_issue(f"rom/rom-index.json JSON 格式损坏：{exc}")
            rom_idx = None
        if isinstance(rom_idx, dict):
            if rom_idx.get("schema") != ROM_INDEX_SCHEMA:
                _add_issue(f"rom/rom-index.json 的 schema 不匹配：{rom_idx.get('schema')!r}")
            packs = rom_idx.get("packs")
            entries = rom_idx.get("entries")
            if not isinstance(packs, list) or not packs:
                _add_issue("rom/rom-index.json 中缺少 packs 分片列表")
            if not isinstance(entries, list) or not entries:
                _add_issue("rom/rom-index.json 中缺少 entries 资源条目列表")
            pack_sizes: dict[str, int] = {}
            if isinstance(packs, list):
                for prec in packs:
                    if not isinstance(prec, dict) or not prec.get("path"):
                        _add_issue("rom/rom-index.json 包含无效分片记录")
                        continue
                    rel_p = str(prec["path"])
                    local_rel = rel_p[4:] if rel_p.startswith("rom/") else rel_p
                    pfile = rom_dir / local_rel
                    if not pfile.is_file():
                        _add_issue(f"缺少分片包文件：rom/{local_rel}")
                        continue
                    hdr_err = _check_magic_header(pfile)
                    if hdr_err:
                        _add_issue(f"分片包格式异常 rom/{local_rel}：{hdr_err}")
                        continue
                    psz = pfile.stat().st_size
                    pack_sizes[rel_p] = psz
                    pack_sizes[local_rel] = psz
                    pack_sizes[f"rom/{local_rel}"] = psz
            if isinstance(entries, list) and pack_sizes:
                oob_count = 0
                for erec in entries:
                    if not isinstance(erec, dict):
                        oob_count += 1
                        continue
                    pk = str(erec.get("pack", ""))
                    psz = pack_sizes.get(pk)
                    if psz is None:
                        continue
                    off = erec.get("offset", -1)
                    length = erec.get("length", -1)
                    if not isinstance(off, int) or not isinstance(length, int) or off < 0 or length < 0 or off + length > psz:
                        oob_count += 1
                if oob_count:
                    _add_issue(f"rom/rom-index.json 中有 {oob_count} 条资源偏移量越界（分片包可能已截断损坏）")

    # 2) Core rom/catalog.json + check every referenced file exists and is non-empty (no MD5/SHA-256 check!)
    cat_path = rom_dir / "catalog.json"
    cat_pkg_ids: set[str] = set()
    if not cat_path.is_file():
        _add_issue("缺少核心目录文件：rom/catalog.json")
    else:
        try:
            cat_doc = json.loads(cat_path.read_text(encoding="utf-8"))
        except Exception as exc:
            _add_issue(f"rom/catalog.json JSON 格式损坏：{exc}")
            cat_doc = None
        if isinstance(cat_doc, dict):
            if cat_doc.get("schema") != "loveplus-external-content-v1":
                _add_issue(f"rom/catalog.json 的 schema 不匹配：{cat_doc.get('schema')!r}（需要 'loveplus-external-content-v1'）")
            packages = cat_doc.get("packages")
            if not isinstance(packages, list) or not packages:
                _add_issue("rom/catalog.json 中缺少 packages 列表")
            else:
                missing_cat_files: list[str] = []
                empty_cat_files: list[str] = []
                bad_file_ids: list[str] = []
                for pkg in packages:
                    if not isinstance(pkg, dict):
                        continue
                    pid = str(pkg.get("id", ""))
                    if pid:
                        cat_pkg_ids.add(pid)
                    for frec in pkg.get("files", []):
                        if not isinstance(frec, dict) or not frec.get("path"):
                            continue
                        fid = str(frec.get("id", ""))
                        if not fid or any(ch in fid for ch in "/\\:"):
                            bad_file_ids.append(f"{pid}:{fid}")
                        try:
                            rel_f = safe_path(str(frec["path"]))
                        except ValueError:
                            _add_issue(f"rom/catalog.json 包含非法路径：{frec.get('path')!r}")
                            continue
                        fp = rom_dir / rel_f
                        if not fp.is_file():
                            missing_cat_files.append(f"rom/{rel_f}")
                        elif fp.stat().st_size == 0:
                            empty_cat_files.append(f"rom/{rel_f}")
                if bad_file_ids:
                    preview = "、".join(bad_file_ids[:5])
                    more = f" 等共 {len(bad_file_ids)} 个" if len(bad_file_ids) > 5 else ""
                    _add_issue(f"rom/catalog.json 包含非法 file id（含保留字符 / \\ :）：{preview}{more}")
                if missing_cat_files:
                    preview = "、".join(missing_cat_files[:5])
                    more = f" 等共 {len(missing_cat_files)} 个" if len(missing_cat_files) > 5 else ""
                    _add_issue(f"rom/catalog.json 声明的资源文件缺失：{preview}{more}")
                if empty_cat_files:
                    preview = "、".join(empty_cat_files[:5])
                    more = f" 等共 {len(empty_cat_files)} 个" if len(empty_cat_files) > 5 else ""
                    _add_issue(f"存在空文件 (0 B)：{preview}{more}")

    # 2b) Cross-check runtime sub-catalog contracts (scenarios / models / performance) when present
    scen_cat_path = rom_dir / "scenarios/catalog.json"
    if scen_cat_path.is_file():
        try:
            sdoc = json.loads(scen_cat_path.read_text(encoding="utf-8"))
            if sdoc.get("schema") != "loveplus-scenario-player-catalog-v1" or not sdoc.get("catalogVersion"):
                _add_issue("rom/scenarios/catalog.json 格式不兼容（需要 schema='loveplus-scenario-player-catalog-v1' 且含 catalogVersion）")
        except Exception as exc:
            _add_issue(f"rom/scenarios/catalog.json 格式损坏：{exc}")

    model_cat_path = rom_dir / "models/runtime/all/catalog.json"
    if model_cat_path.is_file():
        try:
            mdoc = json.loads(model_cat_path.read_text(encoding="utf-8"))
            m_ids = {str(e.get("id", "")) for e in mdoc.get("entries", []) if isinstance(e, dict)}
            if mdoc.get("store_file_id") != "model-debug-store":
                _add_issue("rom/models/runtime/all/catalog.json 缺少 store_file_id='model-debug-store'")
            if not {"manaka", "rinko", "nene"}.issubset(m_ids):
                _add_issue("rom/models/runtime/all/catalog.json 缺少女主角基准条目 (manaka/rinko/nene)")
        except Exception as exc:
            _add_issue(f"rom/models/runtime/all/catalog.json 格式损坏：{exc}")

    perf_cat_path = rom_dir / "performance/all/catalog.json"
    if perf_cat_path.is_file():
        try:
            pdoc = json.loads(perf_cat_path.read_text(encoding="utf-8"))
            if pdoc.get("animation_pack_file_id") != "animation-pack-all" or not isinstance(pdoc.get("entries"), list):
                _add_issue("rom/performance/all/catalog.json 缺少 animation_pack_file_id 或 entries 列表")
        except Exception as exc:
            _add_issue(f"rom/performance/all/catalog.json 格式损坏：{exc}")
        for heroine in ("manaka", "rinko", "nene"):
            opening_glb = rom_dir / f"performance/models/{heroine}_opening_presentation_animated.glb"
            if not opening_glb.is_file() or opening_glb.stat().st_size == 0:
                _add_issue(f"缺少角色开场基准模型：rom/performance/models/{heroine}_opening_presentation_animated.glb")

    # 3) Cross-check voice shard index & random audio runtime contract + SoundFonts when present
    voice_idx_path = rom_dir / "audio/voice/all/index.json"
    if voice_idx_path.is_file():
        try:
            vdoc = json.loads(voice_idx_path.read_text(encoding="utf-8"))
            vpacks = vdoc.get("packs", [])
            if not isinstance(vpacks, list):
                _add_issue("rom/audio/voice/all/index.json 缺少 packs 列表")
            else:
                for vp in vpacks:
                    vname = str(vp.get("name", ""))
                    vfile = voice_idx_path.parent / vname
                    if not vname or not vfile.is_file():
                        _add_issue(f"缺少语音分片文件：rom/audio/voice/all/{vname}")
                    elif vfile.stat().st_size == 0:
                        _add_issue(f"语音分片文件为空：rom/audio/voice/all/{vname}")
        except Exception as exc:
            _add_issue(f"rom/audio/voice/all/index.json 格式损坏：{exc}")
    elif "voice-library-all" in cat_pkg_ids:
        _add_issue("缺少语音索引文件：rom/audio/voice/all/index.json")

    random_contract_path = rom_dir / "audio/streaming/LovePlusAudio/random_source/random_audio_runtime_contract_v1.json"
    if random_contract_path.is_file():
        try:
            rdoc = json.loads(random_contract_path.read_text(encoding="utf-8"))
            if rdoc.get("schema") != "loveplus-random-audio-runtime-contract-v1":
                _add_issue("random_audio_runtime_contract_v1.json 的 schema 不正确")
            sf_list = rdoc.get("soundfonts", [])
            if not isinstance(sf_list, list) or not sf_list:
                _add_issue("random_audio_runtime_contract_v1.json 缺少 soundfonts 列表")
            else:
                missing_sf: list[str] = []
                bad_sf: list[str] = []
                streaming_audio_root = rom_dir / "audio/streaming/LovePlusAudio"
                for sf_rec in sf_list:
                    rpath = str(sf_rec.get("runtime_path", ""))
                    if not rpath:
                        continue
                    sfile = streaming_audio_root / rpath
                    if not sfile.is_file():
                        missing_sf.append(rpath)
                    else:
                        herr = _check_magic_header(sfile)
                        if herr:
                            bad_sf.append(f"{rpath} ({herr})")
                if missing_sf:
                    _add_issue(f"缺少随机音效 SF2 音色库：{', '.join(missing_sf[:4])}（共 {len(missing_sf)} 个）")
                if bad_sf:
                    _add_issue(f"随机音效 SF2 格式损坏：{', '.join(bad_sf[:3])}（共 {len(bad_sf)} 个）")
        except Exception as exc:
            _add_issue(f"random_audio_runtime_contract_v1.json 格式损坏：{exc}")

    # 4) Walk rom/ to check file formats (magic headers / JSON), path safety, symlinks, case collisions
    seen_casefold: set[str] = set()
    rom_file_count = 0
    extra_file_count = 0
    total_bytes = 0
    bad_format_files: list[str] = []

    for dirpath, dirnames, filenames in os.walk(rom_dir):
        for d in dirnames:
            if (Path(dirpath) / d).is_symlink():
                _add_issue(f"rom 目录内不支持符号链接目录：{d}")
        for fn in sorted(filenames):
            if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                continue
            fp = Path(dirpath) / fn
            if fp.is_symlink() or not fp.is_file():
                _add_issue(f"rom 目录内存在非常规文件或符号链接：{fn}")
                continue
            rel = f"rom/{fp.relative_to(rom_dir).as_posix()}"
            try:
                safe_path(rel)
            except ValueError as exc:
                _add_issue(f"非法资源路径：{rel} ({exc})")
                continue
            cf = rel.casefold()
            if cf in seen_casefold:
                _add_issue(f"存在大小写重名冲突路径：{rel}")
                continue
            seen_casefold.add(cf)

            hdr_err = _check_magic_header(fp, rel)
            if hdr_err:
                bad_format_files.append(f"{rel}（{hdr_err}）")
            rom_file_count += 1
            total_bytes += fp.stat().st_size

    # 5) Optional extra/ validation (images only + valid PNG/JPG magic headers + no collisions)
    if extra_dir is not None and extra_dir.is_dir():
        for dirpath, dirnames, filenames in os.walk(extra_dir):
            for d in dirnames:
                if (Path(dirpath) / d).is_symlink():
                    _add_issue(f"extra 目录内不支持符号链接目录：{d}")
            for fn in sorted(filenames):
                if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                    continue
                fp = Path(dirpath) / fn
                if fp.is_symlink() or not fp.is_file():
                    _add_issue(f"extra 目录内存在非常规文件：{fn}")
                    continue
                if fp.suffix.lower() not in ALLOWED_EXTRA_IMAGE_EXTS:
                    rel_bad = fp.relative_to(extra_dir).as_posix()
                    _add_issue(f"extra 目录仅允许包含 .png/.jpg 图片，发现非图片文件：extra/{rel_bad}")
                    continue
                norm = normalize_extra_image_relpath(fp.relative_to(extra_dir).as_posix())
                rel = f"extra/{norm}"
                cf = rel.casefold()
                if cf in seen_casefold:
                    _add_issue(f"extra 目录存在重名冲突路径：{rel}")
                    continue
                seen_casefold.add(cf)

                hdr_err = _check_magic_header(fp)
                if hdr_err:
                    bad_format_files.append(f"{rel}（{hdr_err}）")
                extra_file_count += 1
                total_bytes += fp.stat().st_size

    if bad_format_files:
        preview = "；".join(bad_format_files[:4])
        more = f" 等共 {len(bad_format_files)} 个文件" if len(bad_format_files) > 4 else ""
        _add_issue(f"检测到格式损坏或空文件：{preview}{more}")

    if rom_file_count == 0:
        _add_issue("rom 目录中未找到任何资源文件")

    if issues:
        bullet_err = "\n".join(f"• {item}" for item in issues[:12])
        if len(issues) > 12:
            bullet_err += f"\n• ……以及其余 {len(issues) - 12} 项问题"
        return ResourceFolderValidationResult(
            ok=False,
            root_dir=root,
            rom_dir=rom_dir,
            extra_dir=extra_dir,
            rom_file_count=rom_file_count,
            extra_file_count=extra_file_count,
            total_bytes=total_bytes,
            error=f"资源目录检查未通过，发现以下问题：\n{bullet_err}",
        )

    extra_note = f" + extra {extra_file_count:,} 张高清图" if extra_file_count else "（不含 extra）"
    return ResourceFolderValidationResult(
        ok=True,
        root_dir=root,
        rom_dir=rom_dir,
        extra_dir=extra_dir,
        rom_file_count=rom_file_count,
        extra_file_count=extra_file_count,
        total_bytes=total_bytes,
        summary=(
            f"目录完整性与格式检查通过（跳过旧 MD5 校验）：rom {rom_file_count:,} 个文件{extra_note}，"
            f"总大小 {format_bytes(total_bytes)}"
        ),
    )


def pack_resource_folder_to_lpk(
    folder_path: Path,
    output_lpk: Path,
    *,
    version: str | None = None,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> FinalPackResult:
    """Pack a local `resource/` (or `rom/`) directory into `LovePlus-resources-{version}.lpk`.

    Runs structural & file-format validation only (no historical MD5/SHA-256 comparison),
    computes fresh manifest records for the new `.lpk`, refreshes the packed copy of
    `rom/catalog.json` if any files were modified on disk, and writes the `.lpk` atomically.
    """
    def _check_cancel() -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("打包已取消")

    def _report(frac: float, msg: str) -> None:
        _check_cancel()
        if on_progress is not None:
            on_progress(max(0.0, min(1.0, frac)), msg)

    contract = load_resource_contract()
    _report(0.02, "正在检查资源目录完整性与文件格式…")
    chk = validate_resource_folder_for_pack(folder_path)
    if not chk.ok or chk.rom_dir is None:
        raise BuilderError(chk.error or "资源目录检查失败")

    target_lpk = Path(output_lpk).expanduser().resolve()
    if target_lpk.suffix.lower() != contract.pack_extension:
        target_lpk = target_lpk.with_suffix(contract.pack_extension)
    if target_lpk.is_relative_to(chk.root_dir):
        raise BuilderError("输出的 .lpk 文件不能保存在待打包的资源目录内部，请选择其他保存位置。")
    target_lpk.parent.mkdir(parents=True, exist_ok=True)

    rom_root = chk.rom_dir.resolve()
    extra_root = chk.extra_dir.resolve() if chk.extra_dir is not None else None

    files_map: dict[str, Path] = {}
    for dirpath, _dirnames, filenames in os.walk(rom_root):
        for fn in sorted(filenames):
            if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                continue
            fp = Path(dirpath) / fn
            if fp.is_symlink() or not fp.is_file():
                continue
            rel = safe_path(f"rom/{fp.relative_to(rom_root).as_posix()}")
            files_map[rel] = fp

    rom_file_count = len(files_map)
    extra_file_count = 0
    if extra_root is not None and extra_root.is_dir():
        for dirpath, _dirnames, filenames in os.walk(extra_root):
            for fn in sorted(filenames):
                if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                    continue
                fp = Path(dirpath) / fn
                if fp.is_symlink() or not fp.is_file():
                    continue
                norm = normalize_extra_image_relpath(fp.relative_to(extra_root).as_posix())
                rel = safe_path(f"extra/{norm}")
                files_map[rel] = fp
                extra_file_count += 1

    with tempfile.TemporaryDirectory(prefix=".lpk-pack-dir-", dir=target_lpk.parent) as tmp_stage_dir:
        _report(0.08, "正在扫描资源并生成 .lpk 清单…")
        sorted_rels = sorted(files_map)
        to_hash_bytes = max(1, sum(files_map[r].stat().st_size for r in sorted_rels))
        hashed_bytes = 0
        last_mb_bucket = -1
        record_by_rel: dict[str, tuple[int, str]] = {}

        for rel in sorted_rels:
            _check_cancel()
            if rel == "rom/catalog.json":
                continue
            fp = files_map[rel]
            h = hashlib.sha256()
            sz = 0
            with fp.open("rb") as fh:
                for chunk in iter(lambda: fh.read(1024 * 1024), b""):
                    _check_cancel()
                    h.update(chunk)
                    sz += len(chunk)
                    hashed_bytes += len(chunk)
                    cur_mb = hashed_bytes // (16 * 1024 * 1024)
                    if cur_mb != last_mb_bucket:
                        last_mb_bucket = cur_mb
                        _report(
                            0.08 + 0.22 * min(1.0, hashed_bytes / to_hash_bytes),
                            f"正在生成 .lpk 清单 ({format_bytes(hashed_bytes)} / {format_bytes(to_hash_bytes)})…",
                        )
            record_by_rel[rel] = (sz, h.hexdigest())

        eff_ver = (version or contract.resource_version).strip()
        # Refresh rom/catalog.json inside the packed archive so user-edited files stay consistent
        if "rom/catalog.json" in files_map:
            cat_doc = json.loads(files_map["rom/catalog.json"].read_text(encoding="utf-8"))
            if version:
                cat_doc["contentVersion"] = eff_ver
            for pkg in cat_doc.get("packages", []):
                for frec in pkg.get("files", []):
                    rel_c = f"rom/{safe_path(str(frec['path']))}"
                    if rel_c in record_by_rel:
                        frec["size"], frec["sha256"] = record_by_rel[rel_c]
            refreshed_cat = Path(tmp_stage_dir) / "catalog.json"
            cat_bytes = (json.dumps(cat_doc, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
            refreshed_cat.write_bytes(cat_bytes)
            files_map["rom/catalog.json"] = refreshed_cat
            record_by_rel["rom/catalog.json"] = (len(cat_bytes), hashlib.sha256(cat_bytes).hexdigest())

        records = [
            {"path": rel, "size": record_by_rel[rel][0], "sha256": record_by_rel[rel][1]}
            for rel in sorted_rels
        ]
        total_bytes = sum(r["size"] for r in records)

        manifest = {
            "schema": PACK_SCHEMA,
            "runtimeVersion": 3,
            "contentVersion": eff_ver,
            "group": "all",
            "requiredGroups": ["all"],
            "totalBytes": total_bytes,
            "contentId": content_identity(eff_ver, records),
            "files": records,
        }
        validate_manifest(manifest, allow_extra=False)

        _report(0.32, f"正在写入 {target_lpk.name}…")
        last_pct = -1

        def _on_write_progress(done_b: int, all_b: int, _cur_name: str) -> None:
            nonlocal last_pct
            frac_w = done_b / max(1, all_b)
            pct = int(frac_w * 200)
            if pct != last_pct:
                last_pct = pct
                _report(
                    0.32 + 0.65 * frac_w,
                    f"正在写入 {target_lpk.name} ({format_bytes(done_b)} / {format_bytes(all_b)})…",
                )

        write_archive(
            files_map,
            target_lpk,
            manifest,
            on_progress=_on_write_progress,
            is_cancelled=is_cancelled,
        )

        _report(0.98, f"正在核验 {target_lpk.name} 包头与目录结构…")
        verify_lpk(target_lpk, allow_extra=False, verify_hashes=False)

    archive_bytes = target_lpk.stat().st_size
    _report(1.0, f"打包完成：{target_lpk.name} ({format_bytes(archive_bytes)}，共 {len(records):,} 个文件)")
    return FinalPackResult(
        output_lpk=target_lpk,
        resource_version=eff_ver,
        content_id=manifest["contentId"],
        file_count=len(records),
        rom_file_count=rom_file_count,
        extra_file_count=extra_file_count,
        archive_bytes=archive_bytes,
        uncompressed_bytes=total_bytes,
        rom_deleted=False,
    )


# ---------------------------------------------------------------------------
# Incremental / Override Patch (.lpk, group="patch") Builders:
#   1. Fast ~10s v1.0.0 -> v1.1.0 ROM Upgrade Delta (zero voice/model retranscode)
#   2. Arbitrary Diff Patch between Old (.lpk or dir) and New (.lpk or dir)
#   3. Custom Override Folder -> Patch .lpk
# ---------------------------------------------------------------------------

_KNOWN_ROM_SUBFOLDERS = frozenset({
    "audio",
    "backgrounds",
    "event_sprites",
    "images",
    "models",
    "packs",
    "performance",
    "raw-archive",
    "readable",
    "scenarios",
    "scene-data",
    "streaming",
    "ui",
})


def _collect_patch_folder_entries(folder_path: Path) -> dict[str, Path]:
    """Resolve a user-chosen override folder into canonical `rom/...` and `extra/...` file paths."""
    root = Path(folder_path).expanduser().resolve()
    if not root.is_dir():
        raise BuilderError(f"未找到指定的补丁源文件夹：{root}")

    has_rom_sub = (root / "rom").is_dir()
    has_extra_sub = (root / "extra").is_dir()
    files_map: dict[str, Path] = {}

    def _walk_into(src_dir: Path, prefix: str, *, extra_normalize: bool = False) -> None:
        for dirpath, dirnames, filenames in os.walk(src_dir):
            for d in dirnames:
                if (Path(dirpath) / d).is_symlink():
                    raise BuilderError(f"补丁目录内不支持符号链接文件夹：{d}")
            for fn in sorted(filenames):
                if fn in (".DS_Store", "Thumbs.db", "manifest.json") or fn.startswith(("._", "receipt-")):
                    continue
                fp = Path(dirpath) / fn
                if fp.is_symlink() or not fp.is_file():
                    raise BuilderError(f"补丁目录内包含非常规文件：{fn}")
                rel_inner = fp.relative_to(src_dir).as_posix()
                if extra_normalize:
                    norm = normalize_extra_image_relpath(rel_inner)
                    if src_dir.name == "HighDefinition" and not norm.startswith("HighDefinition/"):
                        norm = f"HighDefinition/{norm}"
                    dest_rel = safe_path(f"extra/{norm}")
                else:
                    dest_rel = safe_path(f"{prefix}/{rel_inner}")
                if dest_rel.casefold() in ("rom/catalog.json", "rom/rom-rebuild-summary.json", "rom/.validation-cache.json"):
                    continue
                files_map[dest_rel] = fp

    if has_rom_sub or has_extra_sub:
        if has_rom_sub:
            _walk_into(root / "rom", "rom")
        if has_extra_sub:
            _walk_into(root / "extra", "extra", extra_normalize=True)
    elif root.name == "rom" or any((root / sub).exists() for sub in _KNOWN_ROM_SUBFOLDERS) or (root / "rom-index.json").is_file():
        _walk_into(root, "rom")
    elif root.name in ("extra", "HighDefinition") or any((root / sub).is_dir() for sub in ("HighDefinition", "Backgrounds", "EventSprites", "UI", "Fonts", "Typography", "LovePlusDemo")):
        _walk_into(root, "extra", extra_normalize=True)
    else:
        raise BuilderError(
            "无法识别该目录的资源层级：请将待补充或覆盖的文件放在 `rom/` 和/或 `extra/` 子目录下（例如 `my_patch/rom/ui/...` 或 `my_patch/extra/HighDefinition/...`）。"
        )

    return files_map


def validate_custom_patch_folder(folder_path: Path) -> CustomPatchFolderValidationResult:
    """Validate a custom override folder before packing it into an in-app importable patch `.lpk`."""
    root = Path(folder_path).expanduser()
    if not root.exists() or not root.is_dir():
        return CustomPatchFolderValidationResult(ok=False, root_dir=root, error="请选择有效的本地补丁文件夹。")
    try:
        files_map = _collect_patch_folder_entries(root)
    except (BuilderError, ValueError) as exc:
        return CustomPatchFolderValidationResult(ok=False, root_dir=root, error=str(exc))

    if not files_map:
        return CustomPatchFolderValidationResult(
            ok=False,
            root_dir=root,
            error="所选目录中未找到任何可打包的 rom/ 或 extra/ 资源文件。",
        )

    bad_files: list[str] = []
    seen_cf: set[str] = set()
    rom_cnt = 0
    extra_cnt = 0
    total_b = 0

    for rel, fp in sorted(files_map.items()):
        cf = rel.casefold()
        if cf in seen_cf:
            return CustomPatchFolderValidationResult(
                ok=False,
                root_dir=root,
                error=f"补丁目录存在大小写重名冲突路径：{rel}",
            )
        seen_cf.add(cf)
        herr = _check_magic_header(fp, rel)
        if herr:
            bad_files.append(f"{rel}（{herr}）")
        if rel.startswith("rom/"):
            rom_cnt += 1
        else:
            extra_cnt += 1
        total_b += fp.stat().st_size

    if bad_files:
        preview = "；".join(bad_files[:4])
        more = f" 等共 {len(bad_files)} 个" if len(bad_files) > 4 else ""
        return CustomPatchFolderValidationResult(
            ok=False,
            root_dir=root,
            rom_file_count=rom_cnt,
            extra_file_count=extra_cnt,
            total_bytes=total_b,
            error=f"检测到空文件或文件头损坏：{preview}{more}",
        )

    return CustomPatchFolderValidationResult(
        ok=True,
        root_dir=root.resolve(),
        rom_file_count=rom_cnt,
        extra_file_count=extra_cnt,
        total_bytes=total_b,
        summary=(
            f"自定义补丁目录检查通过：共 {len(files_map):,} 个文件"
            f"（rom {rom_cnt:,} + extra {extra_cnt:,}），总大小 {format_bytes(total_b)}"
        ),
    )


def pack_custom_patch_lpk(
    folder_path: Path,
    output_lpk: Path,
    *,
    target_version: str | None = None,
    base_version: str | None = None,
    patch_kind: str = "custom-override",
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> DeltaPackResult:
    """Pack a custom override folder (`rom/` and/or `extra/` additions & replacements) into a patch `.lpk`."""
    contract = load_resource_contract()
    chk = validate_custom_patch_folder(folder_path)
    if not chk.ok:
        raise BuilderError(chk.error)

    out_p = Path(output_lpk).expanduser().resolve()
    is_raw_zip = out_p.suffix.lower() == ".zip"
    if not is_raw_zip and out_p.suffix.lower() != contract.pack_extension:
        out_p = out_p.with_suffix(contract.pack_extension)
    if out_p.is_relative_to(chk.root_dir):
        raise BuilderError("输出的补丁文件不能保存在源目录内部，请选择其他输出路径。")

    files_map = _collect_patch_folder_entries(chk.root_dir)
    eff_ver = (target_version or contract.resource_version).strip()
    if is_raw_zip:
        uncomp_b = write_overlay_zip(
            files_map,
            out_p,
            on_progress=(
                lambda done, total, name: on_progress(
                    0.05 + 0.92 * (done / max(1, total)),
                    f"正在写入覆盖 ZIP ({format_bytes(done)} / {format_bytes(total)})：{name}",
                )
                if on_progress is not None
                else None
            ),
            is_cancelled=is_cancelled,
        )
        archive_b = out_p.stat().st_size
        if on_progress is not None:
            on_progress(1.0, f"覆盖 ZIP 生成完成：{out_p.name} ({format_bytes(archive_b)})")
        return DeltaPackResult(
            output_lpk=out_p,
            patch_kind=patch_kind,
            base_version=base_version or "",
            target_version=target_version or "",
            content_id="",
            file_count=len(files_map),
            rom_file_count=sum(1 for r in files_map if r.startswith("rom/")),
            extra_file_count=sum(1 for r in files_map if r.startswith("extra/")),
            archive_bytes=archive_b,
            uncompressed_bytes=uncomp_b,
        )

    manifest = pack_patch_files(
        files_map,
        out_p,
        version=eff_ver,
        base_version=base_version,
        target_version=target_version,
        patch_kind=patch_kind,
        on_progress=(
            lambda done, total, name: on_progress(
                0.05 + 0.92 * (done / max(1, total)),
                f"正在写入补丁包 ({format_bytes(done)} / {format_bytes(total)})：{name}",
            )
            if on_progress is not None
            else None
        ),
        is_cancelled=is_cancelled,
    )
    verify_lpk(out_p, allow_extra=True, allow_patch=True, verify_hashes=False)
    archive_b = out_p.stat().st_size
    if on_progress is not None:
        on_progress(1.0, f"补丁包生成完成：{out_p.name} ({format_bytes(archive_b)})")
    return DeltaPackResult(
        output_lpk=out_p,
        patch_kind=patch_kind,
        base_version=base_version or "",
        target_version=target_version or "",
        content_id=manifest["contentId"],
        file_count=len(manifest["files"]),
        rom_file_count=sum(1 for r in manifest["files"] if str(r["path"]).startswith("rom/")),
        extra_file_count=sum(1 for r in manifest["files"] if str(r["path"]).startswith("extra/")),
        archive_bytes=archive_b,
        uncompressed_bytes=int(manifest["totalBytes"]),
    )


def _stage_v11_rom_supplement_tree(
    rom_resolved: Path,
    patch_resolved: Path | None,
    stage_rom: Path,
    *,
    limit: int | None = None,
    report_fn: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> None:
    """Stage 100% of newly added v1.0.0 -> v1.1.0 ROM assets (minigames, wallpapers, streams, UI overlay, raw-archive)."""
    from tools.LovePlusRomRawTail import (
        build_localized_image_patch_overlay,
        build_rom_raw_tail,
        export_all_minigame_layouts,
        export_unreferenced_bcstm_streams,
        verify_rom_raw_tail,
    )
    from tools.LovePlusRomRebuild import rotate_background_upright

    def _sub_report(frac: float, msg: str) -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("构建已取消")
        if report_fn is not None:
            report_fn(max(0.0, min(1.0, frac)), msg)

    stage_rom.mkdir(parents=True, exist_ok=True)
    _sub_report(0.04, "正在提取小游戏关卡/布局数据与补充壁纸…")
    export_all_minigame_layouts(rom_resolved, stage_rom, patch=patch_resolved, limit=limit)

    with RomImage(rom_resolved, patch_resolved) as img:
        base_arc = img.open_img_bin(prefer_patch=False)
        for pkg_id in range(3, base_arc.package_count):
            jpgs = sorted(fn for fn in base_arc.files(pkg_id) if fn.lower().endswith(".jpg"))
            if not jpgs:
                continue
            if limit is not None:
                jpgs = jpgs[:limit]
            wp_dir = stage_rom / "backgrounds/extra_source_jpeg" / f"Package_{pkg_id:05d}"
            wp_dir.mkdir(parents=True, exist_ok=True)
            for fn in jpgs:
                (wp_dir / fn).write_bytes(rotate_background_upright(base_arc.read(pkg_id, fn)))

    if shutil.which("ffmpeg") is not None:
        _sub_report(0.14, "正在转码补充音频流 (BCSTM -> Vorbis)…")
        export_unreferenced_bcstm_streams(
            rom_resolved,
            stage_rom,
            patch=patch_resolved,
            limit=limit,
            deterministic_cross_platform=True,
        )

    if patch_resolved is not None:
        _sub_report(0.22, "正在提取外置汉化补丁 UI 贴图覆盖层…")
        build_localized_image_patch_overlay(
            rom_resolved,
            stage_rom,
            patch=patch_resolved,
            limit=limit,
        )

    _sub_report(0.32, "正在归档全量原始兜底资源库 (rom/raw-archive)…")
    build_rom_raw_tail(
        rom_resolved,
        stage_rom,
        patch=patch_resolved,
        limit=limit,
        on_progress=(
            lambda sub_f, sub_msg: _sub_report(0.32 + 0.65 * sub_f, sub_msg)
            if report_fn is not None
            else None
        ),
        is_cancelled=is_cancelled,
    )
    verify_rom_raw_tail(stage_rom)
    _sub_report(1.0, "v1.1 全量兜底与小游戏补充资源提取完成")


def build_rom_upgrade_patch_lpk(
    rom_path: Path,
    output_lpk_or_dir: Path,
    *,
    patch_path: Path | None = None,
    extra_source: Path | None = None,
    include_localization: bool = False,
    workers: int = 4,
    limit: int | None = None,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> DeltaPackResult:
    """Fast zero-voice-retranscode `v1.0.0 -> v1.1.0` upgrade patch `.lpk`/`.zip` directly from 3DS ROM (+ optional patch).

    Extracts all newly added / fixed assets between v1.0.0 and v1.1.0 (~10s), and when
    `include_localization=True`, ALSO compiles the Chinese dialogue/script/UI text pack (~55s)
    so players can upgrade `v1.0 -> v1.1` and upgrade to a newer Chinese patch in a single pack.
    """
    def _check_cancel() -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("构建已取消")

    def _report(frac: float, msg: str) -> None:
        _check_cancel()
        if on_progress is not None:
            on_progress(max(0.0, min(1.0, frac)), msg)

    configure_bundled_environment()
    contract = load_resource_contract()
    r_chk = validate_rom_file(rom_path)
    if not r_chk.ok:
        raise BuilderError(r_chk.error)
    p_chk = validate_patch_input(patch_path, rom_path)
    if not p_chk.ok:
        raise BuilderError(p_chk.error)
    e_chk = validate_extra_input(extra_source, verify_hashes=False)
    if not e_chk.ok:
        raise BuilderError(e_chk.error)

    out_arg = Path(output_lpk_or_dir).expanduser().resolve()
    if out_arg.suffix.lower() in (contract.pack_extension, ".zip"):
        target_lpk = out_arg
        target_lpk.parent.mkdir(parents=True, exist_ok=True)
    else:
        out_arg.mkdir(parents=True, exist_ok=True)
        target_lpk = out_arg / contract.default_upgrade_patch_filename
    is_raw_zip = target_lpk.suffix.lower() == ".zip"

    rom_resolved = Path(rom_path).expanduser().resolve()
    patch_resolved = Path(patch_path).expanduser().resolve() if (patch_path and not p_chk.skipped) else None

    with tempfile.TemporaryDirectory(prefix=".lp-v11-delta-", dir=target_lpk.parent) as tmp_dir:
        stage_root = Path(tmp_dir)
        stage_rom = stage_root / "rom"
        stage_rom.mkdir(parents=True, exist_ok=True)

        if include_localization:
            _stage_v11_rom_supplement_tree(
                rom_resolved,
                patch_resolved,
                stage_rom,
                limit=limit,
                report_fn=lambda f, m: _report(0.02 + 0.24 * f, m),
                is_cancelled=is_cancelled,
            )
            _stage_localization_rom_tree(
                rom_resolved,
                patch_resolved,
                stage_rom,
                workers=workers,
                limit=limit,
                report_fn=lambda f, m: _report(0.27 + 0.44 * f, m),
                is_cancelled=is_cancelled,
            )
        else:
            _stage_v11_rom_supplement_tree(
                rom_resolved,
                patch_resolved,
                stage_rom,
                limit=limit,
                report_fn=lambda f, m: _report(0.02 + 0.68 * f, m),
                is_cancelled=is_cancelled,
            )

        if e_chk.mode == "dir" and e_chk.source_path is not None:
            _report(0.72, "正在收集附加 extra 高清图片…")
            eroot = e_chk.source_path.resolve()
            stage_extra = stage_root / "extra"
            for dirpath, _dirnames, filenames in os.walk(eroot):
                for fn in sorted(filenames):
                    if fn in (".DS_Store", "Thumbs.db") or fn.startswith("._"):
                        continue
                    fp = Path(dirpath) / fn
                    norm = normalize_extra_image_relpath(fp.relative_to(eroot).as_posix())
                    if eroot.name == "HighDefinition" and not norm.startswith("HighDefinition/"):
                        norm = f"HighDefinition/{norm}"
                    dst_e = stage_extra / norm
                    dst_e.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(fp, dst_e)
        elif e_chk.mode == "lpk" and e_chk.source_path is not None:
            _report(0.72, "正在解包附加 extra.lpk 高清扩展包…")
            unpack_extra_lpk(e_chk.source_path, stage_root / "extra", is_cancelled=is_cancelled)

        files_map = _collect_patch_folder_entries(stage_root)
        _report(0.76, f"正在写入增量升级包 {target_lpk.name}…")
        if is_raw_zip:
            uncomp_b = write_overlay_zip(
                files_map,
                target_lpk,
                on_progress=(
                    lambda done, total, _name: _report(
                        0.76 + 0.22 * (done / max(1, total)),
                        f"正在打包 {target_lpk.name} ({format_bytes(done)} / {format_bytes(total)})…",
                    )
                    if on_progress is not None
                    else None
                ),
                is_cancelled=is_cancelled,
            )
            archive_b = target_lpk.stat().st_size
            rom_cnt = sum(1 for r in files_map if r.startswith("rom/"))
            extra_cnt = sum(1 for r in files_map if r.startswith("extra/"))
            _report(1.0, f"增量升级 ZIP 生成完成：{target_lpk.name} ({format_bytes(archive_b)}，共 {len(files_map):,} 个文件)")
            return DeltaPackResult(
                output_lpk=target_lpk,
                patch_kind="rom-upgrade",
                base_version=contract.minimum_resource_version,
                target_version=contract.resource_version,
                content_id="",
                file_count=len(files_map),
                rom_file_count=rom_cnt,
                extra_file_count=extra_cnt,
                archive_bytes=archive_b,
                uncompressed_bytes=uncomp_b,
            )

        manifest = pack_patch_files(
            files_map,
            target_lpk,
            version=contract.resource_version,
            base_version=contract.minimum_resource_version,
            target_version=contract.resource_version,
            patch_kind="rom-upgrade",
            on_progress=(
                lambda done, total, _name: _report(
                    0.76 + 0.22 * (done / max(1, total)),
                    f"正在打包 {target_lpk.name} ({format_bytes(done)} / {format_bytes(total)})…",
                )
                if on_progress is not None
                else None
            ),
            is_cancelled=is_cancelled,
        )
        verify_lpk(target_lpk, allow_extra=True, allow_patch=True, verify_hashes=False)

    archive_b = target_lpk.stat().st_size
    rom_cnt = sum(1 for r in manifest["files"] if str(r["path"]).startswith("rom/"))
    extra_cnt = sum(1 for r in manifest["files"] if str(r["path"]).startswith("extra/"))
    _report(
        1.0,
        f"增量升级包生成完成：{target_lpk.name} ({format_bytes(archive_b)}，共 {len(manifest['files']):,} 个文件)",
    )
    return DeltaPackResult(
        output_lpk=target_lpk,
        patch_kind="rom-upgrade",
        base_version=contract.minimum_resource_version,
        target_version=contract.resource_version,
        content_id=manifest["contentId"],
        file_count=len(manifest["files"]),
        rom_file_count=rom_cnt,
        extra_file_count=extra_cnt,
        archive_bytes=archive_b,
        uncompressed_bytes=int(manifest["totalBytes"]),
    )


def _read_source_digest_index(source: Path, *, is_cancelled: Callable[[], bool] | None = None) -> tuple[str, dict[str, tuple[int, str]]]:
    """Read `(version, {rel_path: (size, sha256)})` from either a `.lpk` archive (O(1) via manifest.json) or a local folder."""
    p = Path(source).expanduser().resolve()
    if p.is_file():
        manifest = verify_lpk(p, allow_extra=True, allow_patch=True, verify_hashes=False)
        ver = str(manifest.get("contentVersion") or "")
        grp = str(manifest.get("group") or "all")
        digests: dict[str, tuple[int, str]] = {}
        for rec in manifest.get("files", []):
            rel = safe_path(str(rec["path"]))
            if grp == "extra" and not rel.startswith("extra/"):
                rel = f"extra/{normalize_extra_image_relpath(rel)}"
            if rel.casefold() in ("rom/catalog.json", "rom/rom-rebuild-summary.json", "rom/.validation-cache.json"):
                continue
            digests[rel] = (int(rec["size"]), str(rec["sha256"]))
        return ver, digests

    if p.is_dir():
        files_map = _collect_patch_folder_entries(p)
        ver = ""
        cat_p = (p / "rom/catalog.json") if (p / "rom/catalog.json").is_file() else (p / "catalog.json")
        if cat_p.is_file():
            try:
                ver = str(json.loads(cat_p.read_text(encoding="utf-8")).get("contentVersion") or "")
            except Exception:
                ver = ""
        digests = {}
        for rel, fp in sorted(files_map.items()):
            if is_cancelled is not None and is_cancelled():
                raise InterruptedError("对比已取消")
            digests[rel] = (fp.stat().st_size, _sha256_file(fp))
        return ver, digests

    raise BuilderError(f"未找到有效的资源包或目录：{source}")


def build_diff_patch_lpk(
    old_source: Path,
    new_source: Path,
    output_lpk: Path,
    *,
    target_version: str | None = None,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> DeltaPackResult:
    """Compare an old `.lpk`/folder against a new `.lpk`/folder by SHA-256 and pack ONLY added or modified files."""
    def _check_cancel() -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("对比已取消")

    def _report(frac: float, msg: str) -> None:
        _check_cancel()
        if on_progress is not None:
            on_progress(max(0.0, min(1.0, frac)), msg)

    contract = load_resource_contract()
    old_p = Path(old_source).expanduser().resolve()
    new_p = Path(new_source).expanduser().resolve()
    out_p = Path(output_lpk).expanduser().resolve()
    is_raw_zip = out_p.suffix.lower() == ".zip"
    if not is_raw_zip and out_p.suffix.lower() != contract.pack_extension:
        out_p = out_p.with_suffix(contract.pack_extension)
    if new_p.is_dir() and out_p.is_relative_to(new_p):
        raise BuilderError("输出的补丁 .lpk 不能保存在新资源目录内部。")
    out_p.parent.mkdir(parents=True, exist_ok=True)

    _report(0.04, "正在读取旧版资源清单与校验摘要…")
    old_ver, old_digests = _read_source_digest_index(old_p, is_cancelled=is_cancelled)
    _report(0.20, "正在读取新版资源清单并计算差异条目…")
    new_ver, new_digests = _read_source_digest_index(new_p, is_cancelled=is_cancelled)

    changed_rels = sorted(
        rel for rel, pair in new_digests.items()
        if old_digests.get(rel) != pair
    )
    if not changed_rels:
        raise BuilderError("新旧两份资源内容完全一致（0 个新增或修改的文件），无需生成差值补丁包。")

    eff_target = (target_version or new_ver or contract.resource_version).strip()
    eff_base = old_ver.strip() or None

    with tempfile.TemporaryDirectory(prefix=".lp-diff-patch-", dir=out_p.parent) as tmp_dir:
        stage_dir = Path(tmp_dir)
        files_map: dict[str, Path] = {}
        known_hashes = {rel: new_digests[rel] for rel in changed_rels}

        if new_p.is_dir():
            new_files = _collect_patch_folder_entries(new_p)
            for rel in changed_rels:
                files_map[rel] = new_files[rel]
        else:
            _report(0.32, f"正在从新版资源包提取 {len(changed_rels):,} 个差异文件…")
            with zipfile.ZipFile(new_p, "r") as zf:
                n_manifest = json.loads(zf.read("manifest.json").decode("utf-8"))
                n_grp = str(n_manifest.get("group") or "all")
                raw_path_by_norm: dict[str, str] = {}
                for rec in n_manifest.get("files", []):
                    rp = safe_path(str(rec["path"]))
                    norm = f"extra/{normalize_extra_image_relpath(rp)}" if (n_grp == "extra" and not rp.startswith("extra/")) else rp
                    raw_path_by_norm[norm] = rp
                for idx_c, rel in enumerate(changed_rels, 1):
                    _check_cancel()
                    arc_member = raw_path_by_norm[rel]
                    dst_f = stage_dir / rel
                    dst_f.parent.mkdir(parents=True, exist_ok=True)
                    with zf.open(arc_member, "r") as zsrc, dst_f.open("wb") as fdst:
                        for chunk in iter(lambda: zsrc.read(1024 * 1024), b""):
                            _check_cancel()
                            fdst.write(chunk)
                    files_map[rel] = dst_f
                    if idx_c % 32 == 0 or idx_c == len(changed_rels):
                        _report(
                            0.32 + 0.30 * (idx_c / len(changed_rels)),
                            f"正在提取差异文件 ({idx_c:,} / {len(changed_rels):,})…",
                        )

        _report(0.64, f"正在打包差值补丁 {out_p.name}…")
        if is_raw_zip:
            uncomp_b = write_overlay_zip(
                files_map,
                out_p,
                on_progress=(
                    lambda done, total, _name: _report(
                        0.64 + 0.34 * (done / max(1, total)),
                        f"正在写入 {out_p.name} ({format_bytes(done)} / {format_bytes(total)})…",
                    )
                    if on_progress is not None
                    else None
                ),
                is_cancelled=is_cancelled,
            )
            archive_b = out_p.stat().st_size
            rom_cnt = sum(1 for r in files_map if r.startswith("rom/"))
            extra_cnt = sum(1 for r in files_map if r.startswith("extra/"))
            _report(1.0, f"差值覆盖 ZIP 生成完成：{out_p.name} ({format_bytes(archive_b)}，共 {len(changed_rels):,} 个差异文件)")
            return DeltaPackResult(
                output_lpk=out_p,
                patch_kind="diff-upgrade",
                base_version=eff_base or "",
                target_version=eff_target,
                content_id="",
                file_count=len(files_map),
                rom_file_count=rom_cnt,
                extra_file_count=extra_cnt,
                archive_bytes=archive_b,
                uncompressed_bytes=uncomp_b,
            )

        manifest = pack_patch_files(
            files_map,
            out_p,
            version=eff_target,
            base_version=eff_base,
            target_version=eff_target if (target_version or new_ver) else None,
            patch_kind="diff-upgrade",
            known_hashes=known_hashes,
            on_progress=(
                lambda done, total, _name: _report(
                    0.64 + 0.34 * (done / max(1, total)),
                    f"正在写入 {out_p.name} ({format_bytes(done)} / {format_bytes(total)})…",
                )
                if on_progress is not None
                else None
            ),
            is_cancelled=is_cancelled,
        )
        verify_lpk(out_p, allow_extra=True, allow_patch=True, verify_hashes=False)

    archive_b = out_p.stat().st_size
    rom_cnt = sum(1 for r in manifest["files"] if str(r["path"]).startswith("rom/"))
    extra_cnt = sum(1 for r in manifest["files"] if str(r["path"]).startswith("extra/"))
    _report(1.0, f"差值补丁包生成完成：{out_p.name} ({format_bytes(archive_b)}，共 {len(changed_rels):,} 个差异文件)")
    return DeltaPackResult(
        output_lpk=out_p,
        patch_kind="diff-upgrade",
        base_version=eff_base or "",
        target_version=eff_target,
        content_id=manifest["contentId"],
        file_count=len(manifest["files"]),
        rom_file_count=rom_cnt,
        extra_file_count=extra_cnt,
        archive_bytes=archive_b,
        uncompressed_bytes=int(manifest["totalBytes"]),
    )


# ---------------------------------------------------------------------------
# Standard Overlay ZIP (rom/ + extra/), Localization Patch -> ZIP, & LPK Upgrade
# ---------------------------------------------------------------------------

def bump_patch_version(version_str: str) -> str:
    """Increment the 3rd SemVer component (`1.0.0` -> `1.0.1`, `1.1.0` -> `1.1.1`)."""
    parts = (version_str or "1.1.0").strip().split(".")
    if len(parts) == 3 and all(p.isdigit() for p in parts):
        return f"{int(parts[0])}.{int(parts[1])}.{int(parts[2]) + 1}"
    if len(parts) == 2 and all(p.isdigit() for p in parts):
        return f"{int(parts[0])}.{int(parts[1])}.1"
    return "1.1.1"


def _is_zip_os_junk(member_name: str) -> bool:
    norm = member_name.replace("\\", "/").strip("/")
    if not norm:
        return True
    parts = norm.split("/")
    if parts[0] == "__MACOSX":
        return True
    last = parts[-1]
    if last in (".DS_Store", "Thumbs.db") or last.startswith("._"):
        return True
    return False


def normalize_overlay_zip_entries(zf: zipfile.ZipFile) -> dict[str, zipfile.ZipInfo]:
    """Inspect a `.zip` or patch/extra `.lpk` and map canonical `rom/...` / `extra/...` paths to ZipInfo entries."""
    infos = [i for i in zf.infolist() if not i.is_dir() and not _is_zip_os_junk(i.filename)]
    if not infos:
        raise BuilderError("所选压缩包为空，未找到任何资源文件。")

    names_set = {i.filename.replace("\\", "/").strip("/") for i in infos}
    lower_basenames = {Path(n).name.lower() for n in names_set}

    # Friendly detection of mistaken archive types
    if "backup-manifest.json" in lower_basenames or ("savedata0" in lower_basenames and "savedata80" in lower_basenames):
        raise BuilderError("所选 ZIP 是游戏存档备份包，并非 rom/extra 资源覆盖包。")

    if "manifest.json" in names_set:
        try:
            manifest = json.loads(zf.read("manifest.json").decode("utf-8"))
        except Exception as exc:
            raise BuilderError(f"压缩包内的 manifest.json 无法解析：{exc}")
        grp = str(manifest.get("group") or "")
        if grp in ("all", "core", "audio"):
            raise BuilderError("所选文件是数 GB 的完整游戏资源包，并非增量/覆盖小资源包。")
        if grp == "extra":
            mapped_extra: dict[str, zipfile.ZipInfo] = {}
            for info in infos:
                clean = info.filename.replace("\\", "/").strip("/")
                if clean == "manifest.json" or clean.startswith("receipt-"):
                    continue
                norm_e = safe_path(f"extra/{normalize_extra_image_relpath(clean)}")
                mapped_extra[norm_e] = info
            if not mapped_extra:
                raise BuilderError("extra.lpk 内未找到有效的图片文件。")
            return mapped_extra

    has_raw_3ds_patch = any(
        "luma/titles/" in n.lower()
        or n.lower().endswith((".dbin2", ".trb", ".cci", ".3ds", ".cia"))
        or Path(n).name.lower() == "img.bin"
        for n in names_set
    )
    if has_raw_3ds_patch and not any(n.startswith(("rom/", "extra/")) or "/rom/" in n or "/extra/" in n for n in names_set):
        raise BuilderError(
            "所选 ZIP 是 3DS 原始 LayeredFS 汉化补丁，无法直接作为手机端 rom/extra 覆盖包使用；"
            "请先通过构建器的「提取汉化补丁为覆盖 ZIP」将其编译转换。"
        )

    # Filter out manifest / receipt files
    content_items: list[tuple[str, zipfile.ZipInfo]] = []
    for info in infos:
        rel = info.filename.replace("\\", "/").strip("/")
        if rel == "manifest.json" or rel.startswith("receipt-"):
            continue
        if ((info.external_attr >> 16) & 0xF000) == 0xA000:
            raise BuilderError(f"压缩包内不允许包含符号链接：{rel}")
        content_items.append((rel, info))

    if not content_items:
        raise BuilderError("压缩包内未找到任何有效的 rom/ 或 extra/ 资源文件。")

    # Auto-strip a single outer wrapper folder (e.g. `my_mod/rom/...`) when all entries share it
    known_top = (
        {"rom", "extra", "HighDefinition", "Backgrounds", "EventSprites", "UI", "Fonts", "Typography", "LovePlusDemo"}
        | set(_KNOWN_ROM_SUBFOLDERS)
    )
    first_segs = {rel.split("/", 1)[0] for rel, _ in content_items}
    outer_wrapper = ""
    if len(first_segs) == 1:
        only_top = next(iter(first_segs))
        if only_top not in known_top and all("/" in rel for rel, _ in content_items):
            outer_wrapper = only_top

    mapped: dict[str, zipfile.ZipInfo] = {}
    seen_cf: set[str] = set()
    for rel, info in content_items:
        inner = rel[len(outer_wrapper) + 1 :] if outer_wrapper else rel
        top = inner.split("/", 1)[0]
        if inner.startswith("rom/"):
            dest_rel = safe_path(inner)
        elif inner.startswith("extra/"):
            sub_e = inner[len("extra/") :]
            dest_rel = safe_path(f"extra/{normalize_extra_image_relpath(sub_e)}")
        elif top == "HighDefinition":
            dest_rel = safe_path(f"extra/{normalize_extra_image_relpath(inner)}")
        elif top in ("Backgrounds", "EventSprites", "UI", "Fonts", "Typography", "LovePlusDemo"):
            dest_rel = safe_path(f"extra/{normalize_extra_image_relpath(inner)}")
        elif top in _KNOWN_ROM_SUBFOLDERS or inner in ("rom-index.json", "rom-index.patch.json"):
            dest_rel = safe_path(f"rom/{inner}")
        elif outer_wrapper in ("rom",):
            dest_rel = safe_path(f"rom/{inner}")
        elif outer_wrapper in ("extra", "HighDefinition"):
            norm_e = normalize_extra_image_relpath(inner)
            if outer_wrapper == "HighDefinition" and not norm_e.startswith("HighDefinition/"):
                norm_e = f"HighDefinition/{norm_e}"
            dest_rel = safe_path(f"extra/{norm_e}")
        else:
            raise BuilderError(
                f"无法识别压缩包内的路径层级：{rel}（请确保文件位于 rom/ 或 extra/ 目录下）。"
            )

        cf = dest_rel.casefold()
        if cf in ("rom/catalog.json", "rom/rom-rebuild-summary.json", "rom/.validation-cache.json"):
            continue
        if cf in seen_cf:
            raise BuilderError(f"压缩包内存在大小写重名冲突路径：{dest_rel}")
        seen_cf.add(cf)
        mapped[dest_rel] = info

    if not mapped:
        raise BuilderError("压缩包内未找到任何可导入的 rom/ 或 extra/ 资源文件。")
    return mapped


def validate_override_source(source_path: Path | None) -> CustomPatchFolderValidationResult:
    """Validate an override folder OR `.zip` / `.lpk` structured as `rom/` and/or `extra/`."""
    if source_path is None:
        return CustomPatchFolderValidationResult(ok=False, root_dir=Path("."), error="未选择覆盖资源目录或 ZIP 文件。")
    p = Path(source_path).expanduser()
    if not p.exists():
        return CustomPatchFolderValidationResult(ok=False, root_dir=p, error=f"未找到所选路径：{p}")
    if p.is_dir():
        return validate_custom_patch_folder(p)
    if not p.is_file() or p.suffix.lower() not in (".zip", ".lpk", ".lpcontent"):
        return CustomPatchFolderValidationResult(
            ok=False,
            root_dir=p,
            error="请选择包含 rom/ 或 extra/ 结构的文件夹，或对应的 .zip / .lpk 文件。",
        )
    try:
        with zipfile.ZipFile(p, "r") as zf:
            mapped = normalize_overlay_zip_entries(zf)
            rom_cnt = 0
            extra_cnt = 0
            total_b = 0
            for dest_rel, info in sorted(mapped.items()):
                if info.file_size <= 0:
                    return CustomPatchFolderValidationResult(
                        ok=False, root_dir=p, error=f"压缩包内包含 0 字节空文件：{dest_rel}"
                    )
                if dest_rel.startswith("rom/"):
                    rom_cnt += 1
                else:
                    extra_cnt += 1
                total_b += int(info.file_size)
                # Spot-check PNG/JPG/OGG magic headers without extracting whole archive
                ext = Path(dest_rel).suffix.lower()
                if ext in (".png", ".jpg", ".jpeg", ".ogg", ".lpar", ".glb"):
                    with zf.open(info, "r") as fh:
                        head = fh.read(16)
                    if ext == ".png" and not head.startswith(b"\x89PNG\r\n\x1a\n"):
                        return CustomPatchFolderValidationResult(
                            ok=False, root_dir=p, error=f"PNG 文件头损坏：{dest_rel}"
                        )
                    if ext in (".jpg", ".jpeg") and not head.startswith(b"\xff\xd8\xff"):
                        return CustomPatchFolderValidationResult(
                            ok=False, root_dir=p, error=f"JPEG 文件头损坏：{dest_rel}"
                        )
                    if ext == ".ogg" and not head.startswith(b"OggS"):
                        return CustomPatchFolderValidationResult(
                            ok=False, root_dir=p, error=f"Ogg 音频头损坏：{dest_rel}"
                        )
        return CustomPatchFolderValidationResult(
            ok=True,
            root_dir=p.resolve(),
            rom_file_count=rom_cnt,
            extra_file_count=extra_cnt,
            total_bytes=total_b,
            summary=(
                f"覆盖包检查通过（{p.name}）：共 {len(mapped):,} 个文件"
                f"（rom {rom_cnt:,} + extra {extra_cnt:,}），解压大小 {format_bytes(total_b)}"
            ),
        )
    except zipfile.BadZipFile:
        return CustomPatchFolderValidationResult(ok=False, root_dir=p, error="所选 ZIP/LPK 压缩包已损坏或格式无效。")
    except (BuilderError, ValueError) as exc:
        return CustomPatchFolderValidationResult(ok=False, root_dir=p, error=str(exc))


def _extract_override_source_into_dir(
    source_path: Path,
    dest_dir: Path,
    *,
    is_cancelled: Callable[[], bool] | None = None,
) -> dict[str, Path]:
    """Materialize a validated override folder or `.zip`/`.lpk` into `dest_dir` and return `{canonical_rel: file_path}`."""
    p = Path(source_path).expanduser().resolve()
    if p.is_dir():
        return _collect_patch_folder_entries(p)
    out_map: dict[str, Path] = {}
    with zipfile.ZipFile(p, "r") as zf:
        mapped = normalize_overlay_zip_entries(zf)
        for dest_rel, info in sorted(mapped.items()):
            if is_cancelled is not None and is_cancelled():
                raise InterruptedError("操作已取消")
            target_f = dest_dir / dest_rel
            target_f.parent.mkdir(parents=True, exist_ok=True)
            with zf.open(info, "r") as src, target_f.open("wb") as dst:
                for chunk in iter(lambda: src.read(1024 * 1024), b""):
                    if is_cancelled is not None and is_cancelled():
                        raise InterruptedError("操作已取消")
                    dst.write(chunk)
            herr = _check_magic_header(target_f, dest_rel)
            if herr:
                raise BuilderError(f"覆盖文件头损坏：{dest_rel}（{herr}）")
            out_map[dest_rel] = target_f
    return out_map


def _stage_localization_rom_tree(
    rom_resolved: Path,
    patch_resolved: Path | None,
    stage_rom: Path,
    *,
    workers: int = 4,
    limit: int | None = None,
    report_fn: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> None:
    """Build ONLY Chinese-patch-affected `rom/` outputs (scenarios, localized direct-packs + loose UI, image patch-overlay)."""
    from tools.LovePlusRomDirectRecipe import DEFAULT_RECIPE_PATH, execute_recipe
    from tools.LovePlusRomRawTail import build_localized_image_patch_overlay
    from tools.LovePlusRomRebuild import rebuild_scenarios_data

    def _sub_report(frac: float, msg: str) -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("操作已取消")
        if report_fn is not None:
            report_fn(max(0.0, min(1.0, frac)), msg)

    label_src = patch_resolved.name if patch_resolved is not None else rom_resolved.name
    stage_rom.mkdir(parents=True, exist_ok=True)
    _sub_report(0.05, f"正在编译汉化台词与剧本数据（{label_src}）…")
    rebuild_scenarios_data(rom_resolved, stage_rom, patch=patch_resolved, limit=limit)
    if is_cancelled is not None and is_cancelled():
        raise InterruptedError("操作已取消")

    if DEFAULT_RECIPE_PATH.is_file():
        _sub_report(0.62, f"正在提取汉化系统文本、邮件词库与直读 UI 分片（{label_src}）…")
        extra_items: list[tuple[str, str, str, str, bytes]] = []
        cap = stage_rom / "native/CapsuleGallery_catalog.json"
        if cap.is_file():
            extra_items.append(("runtime", "LovePlusDemo/Runtime/CapsuleGallery/catalog", "text", "json", cap.read_bytes()))
        execute_recipe(
            rom_resolved,
            stage_rom,
            patch=patch_resolved,
            recipe_path=DEFAULT_RECIPE_PATH,
            limit=limit,
            workers=max(1, int(workers)),
            extra_items=extra_items,
            skip_groups={"audio", "native-tables"},
            skip_unchanged_loose_glbs=True,
            emit_patch_index=True,
        )

    shutil.rmtree(stage_rom / "native", ignore_errors=True)
    shutil.rmtree(stage_rom / "streaming", ignore_errors=True)

    if patch_resolved is not None:
        _sub_report(0.90, f"正在生成汉化 UI 贴图覆盖层（{label_src}）…")
        build_localized_image_patch_overlay(
            rom_resolved,
            stage_rom,
            patch=patch_resolved,
            limit=limit,
        )
    _sub_report(1.0, "汉化资源层提取完成")


def extract_localization_overlay_zip(
    rom_path: Path,
    new_patch_path: Path,
    output_zip: Path,
    *,
    old_patch_path: Path | None = None,
    workers: int = 4,
    limit: int | None = None,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> LocalizationZipResult:
    """Convert a 3DS Chinese LayeredFS patch (+ optional old Chinese patch for delta) directly into a mobile-importable `rom/` `.zip`."""
    from tools.LovePlusRomDirectRecipe import ROM_INDEX_PATCH_SCHEMA

    def _check_cancel() -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("构建已取消")

    def _report(frac: float, msg: str) -> None:
        _check_cancel()
        if on_progress is not None:
            on_progress(max(0.0, min(1.0, frac)), msg)

    r_chk = validate_rom_file(rom_path)
    if not r_chk.ok:
        raise BuilderError(r_chk.error)
    np_chk = validate_patch_input(new_patch_path, rom_path)
    if not np_chk.ok or np_chk.skipped:
        raise BuilderError(np_chk.error or "请选择有效的目标汉化补丁（.zip 或文件夹）。")

    op_resolved: Path | None = None
    if old_patch_path is not None:
        op_chk = validate_patch_input(old_patch_path, rom_path)
        if not op_chk.ok or op_chk.skipped:
            raise BuilderError(op_chk.error or "旧版汉化补丁无效，请检查或留空以导出完整汉化覆盖包。")
        op_resolved = Path(old_patch_path).expanduser().resolve()

    rom_resolved = Path(rom_path).expanduser().resolve()
    np_resolved = Path(new_patch_path).expanduser().resolve()
    out_p = Path(output_zip).expanduser().resolve()
    if out_p.suffix.lower() != ".zip":
        out_p = out_p.with_suffix(".zip")
    out_p.parent.mkdir(parents=True, exist_ok=True)

    with tempfile.TemporaryDirectory(prefix=".lp-l10n-zip-", dir=out_p.parent) as tmp_dir:
        tmp_root = Path(tmp_dir)
        new_rom = tmp_root / "new/rom"
        if op_resolved is not None:
            old_rom = tmp_root / "old/rom"
            _stage_localization_rom_tree(
                rom_resolved,
                op_resolved,
                old_rom,
                workers=workers,
                limit=limit,
                report_fn=lambda f, m: _report(0.02 + 0.38 * f, f"[旧补丁基线] {m}"),
                is_cancelled=is_cancelled,
            )
            _stage_localization_rom_tree(
                rom_resolved,
                np_resolved,
                new_rom,
                workers=workers,
                limit=limit,
                report_fn=lambda f, m: _report(0.41 + 0.39 * f, f"[新补丁提取] {m}"),
                is_cancelled=is_cancelled,
            )

            # Filter down to ONLY files that actually changed between old_patch and new_patch!
            _report(0.81, "正在对比新旧汉化版本差异并裁剪未变更分片…")
            old_digests: dict[str, tuple[int, str]] = {}
            for fp in old_rom.rglob("*"):
                if fp.is_file():
                    rel = fp.relative_to(old_rom).as_posix()
                    if rel != "rom-index.patch.json":
                        old_digests[rel] = (fp.stat().st_size, _sha256_file(fp))

            new_files_all: dict[str, Path] = {}
            new_digests: dict[str, tuple[int, str]] = {}
            for fp in sorted(new_rom.rglob("*")):
                if fp.is_file():
                    rel = fp.relative_to(new_rom).as_posix()
                    if rel != "rom-index.patch.json":
                        new_files_all[rel] = fp
                        new_digests[rel] = (fp.stat().st_size, _sha256_file(fp))

            changed_rom_rels = {
                rel for rel, pair in new_digests.items() if old_digests.get(rel) != pair
            }

            # Narrow rom-index.patch.json to ONLY groups whose .lpar shards differed
            replaced_pack_cnt = 0
            old_pidx_p = old_rom / "rom-index.patch.json"
            new_pidx_p = new_rom / "rom-index.patch.json"
            files_for_zip: dict[str, Path] = {}

            if new_pidx_p.is_file():
                new_pidx = json.loads(new_pidx_p.read_text(encoding="utf-8"))
                old_pidx = json.loads(old_pidx_p.read_text(encoding="utf-8")) if old_pidx_p.is_file() else {}
                old_packs_by_grp: dict[str, list[tuple[str, int, str]]] = {}
                for pr in old_pidx.get("packs") or []:
                    gname = Path(pr["path"]).stem.rsplit("-", 1)[0]
                    old_packs_by_grp.setdefault(gname, []).append((pr["path"], int(pr["size"]), str(pr["sha256"])))
                new_packs_by_grp: dict[str, list[tuple[str, int, str]]] = {}
                for pr in new_pidx.get("packs") or []:
                    gname = Path(pr["path"]).stem.rsplit("-", 1)[0]
                    new_packs_by_grp.setdefault(gname, []).append((pr["path"], int(pr["size"]), str(pr["sha256"])))

                changed_groups = {
                    gname
                    for gname, nlist in new_packs_by_grp.items()
                    if sorted(old_packs_by_grp.get(gname, [])) != sorted(nlist)
                }
                if changed_groups:
                    kept_packs = [
                        pr for pr in (new_pidx.get("packs") or [])
                        if Path(pr["path"]).stem.rsplit("-", 1)[0] in changed_groups
                    ]
                    kept_pack_paths = {str(pr["path"]) for pr in kept_packs}
                    kept_entries = [
                        er for er in (new_pidx.get("entries") or [])
                        if str(er.get("pack") or "") in kept_pack_paths
                    ]
                    filtered_pidx = {
                        "schema": ROM_INDEX_PATCH_SCHEMA,
                        "replacedGroups": sorted(changed_groups),
                        "replacedPacks": sorted(kept_pack_paths),
                        "packs": kept_packs,
                        "entries": kept_entries,
                    }
                    filtered_pidx_p = tmp_root / "filtered-rom-index.patch.json"
                    filtered_pidx_p.write_text(
                        json.dumps(filtered_pidx, ensure_ascii=False, separators=(",", ":")) + "\n",
                        encoding="utf-8",
                    )
                    files_for_zip["rom/rom-index.patch.json"] = filtered_pidx_p
                    replaced_pack_cnt = len(kept_packs)
                    for kp in kept_pack_paths:
                        local_rel = kp[4:] if kp.startswith("rom/") else kp
                        changed_rom_rels.add(local_rel)

            for rel in sorted(changed_rom_rels):
                if rel.startswith("packs/") and "rom/rom-index.patch.json" not in files_for_zip:
                    continue
                if rel.startswith("packs/"):
                    pdoc = json.loads(files_for_zip["rom/rom-index.patch.json"].read_text(encoding="utf-8"))
                    if f"rom/{rel}" not in set(pdoc.get("replacedPacks") or []):
                        continue
                files_for_zip[f"rom/{rel}"] = new_files_all[rel]

            if not files_for_zip:
                raise BuilderError("新旧两份汉化补丁转换后的游戏资源完全一致（0 项变更），无需导出升级 ZIP。")
            mode_str = "delta"
        else:
            _stage_localization_rom_tree(
                rom_resolved,
                np_resolved,
                new_rom,
                workers=workers,
                limit=limit,
                report_fn=lambda f, m: _report(0.03 + 0.77 * f, m),
                is_cancelled=is_cancelled,
            )
            files_for_zip = {
                f"rom/{fp.relative_to(new_rom).as_posix()}": fp
                for fp in sorted(new_rom.rglob("*"))
                if fp.is_file()
            }
            replaced_pack_cnt = sum(
                1 for k in files_for_zip if k.startswith("rom/packs/") and k.endswith(".lpar")
            )
            mode_str = "full"

        _report(0.84, f"正在打包标准覆盖包 {out_p.name}…")
        uncomp_b = write_overlay_zip(
            files_for_zip,
            out_p,
            on_progress=(
                lambda done, total, _name: _report(
                    0.84 + 0.15 * (done / max(1, total)),
                    f"正在写入 {out_p.name} ({format_bytes(done)} / {format_bytes(total)})…",
                )
                if on_progress is not None
                else None
            ),
            is_cancelled=is_cancelled,
        )

    arc_b = out_p.stat().st_size
    _report(1.0, f"汉化覆盖 ZIP 导出完成：{out_p.name} ({format_bytes(arc_b)}，共 {len(files_for_zip):,} 个文件)")
    return LocalizationZipResult(
        output_zip=out_p,
        mode=mode_str,
        file_count=len(files_for_zip),
        rom_file_count=len(files_for_zip),
        replaced_pack_count=replaced_pack_cnt,
        archive_bytes=arc_b,
        uncompressed_bytes=uncomp_b,
    )


def _merge_rom_files_into_python_catalog(
    cat_doc: dict[str, Any],
    record_by_rel: dict[str, tuple[int, str]],
    overlay_rels: set[str],
    obsolete_rels: set[str],
    eff_version: str,
) -> dict[str, Any]:
    """Update an existing `rom/catalog.json` dict in-memory with added/overwritten/deleted `rom/...` entries."""
    from datetime import datetime, timezone
    from tools.LovePlusRomRebuild import _CANONICAL_PACKAGE_DEPS, _canonical_catalog_entry

    cat_doc = json.loads(json.dumps(cat_doc))
    cat_doc["contentVersion"] = eff_version
    cat_doc["generatedAtUtc"] = datetime.now(timezone.utc).isoformat()
    obsolete_rom_local = {r[4:] for r in obsolete_rels if r.startswith("rom/")}

    pkg_by_id: dict[str, dict[str, Any]] = {}
    existing_by_local: dict[str, dict[str, Any]] = {}
    used_ids: dict[str, set[str]] = {}

    kept_packages: list[dict[str, Any]] = []
    for pkg in cat_doc.get("packages") or []:
        pid = str(pkg.get("id") or "")
        if not pid:
            continue
        files_kept: list[dict[str, Any]] = []
        ids_set: set[str] = set()
        for frec in pkg.get("files") or []:
            lpath = str(frec.get("path") or "")
            if lpath in obsolete_rom_local:
                continue
            full_rel = f"rom/{lpath}"
            if full_rel in record_by_rel:
                frec["size"], frec["sha256"] = record_by_rel[full_rel]
            files_kept.append(frec)
            if frec.get("id"):
                ids_set.add(str(frec["id"]))
            if lpath:
                existing_by_local[lpath] = frec
        pkg["files"] = files_kept
        pkg_by_id[pid] = pkg
        used_ids[pid] = ids_set
        kept_packages.append(pkg)

    new_pkg_added = False
    for full_rel in sorted(overlay_rels):
        if not full_rel.startswith("rom/") or full_rel in obsolete_rels or full_rel not in record_by_rel:
            continue
        rom_local = full_rel[4:]
        if rom_local in (
            "catalog.json",
            "rom-index.json",
            "rom-index.patch.json",
            "rom-rebuild-summary.json",
            ".validation-cache.json",
        ) or rom_local.startswith(("packs/", "streaming/", "audio/streaming/", "native/")):
            continue
        sz, sha = record_by_rel[full_rel]
        if rom_local in existing_by_local:
            existing_by_local[rom_local]["size"] = sz
            existing_by_local[rom_local]["sha256"] = sha
            continue

        pid, raw_fid = _canonical_catalog_entry(rom_local)
        if pid not in pkg_by_id:
            new_pkg = {"id": pid, "dependencies": [], "files": []}
            pkg_by_id[pid] = new_pkg
            used_ids[pid] = set()
            kept_packages.append(new_pkg)
            new_pkg_added = True

        seen = used_ids[pid]
        fid = raw_fid.replace("/", "-").replace("\\", "-").replace(":", "-")
        if fid in seen:
            base_fid = rom_local.replace("/", "-").replace("\\", "-").replace(":", "-")
            fid = base_fid
            suf = 2
            while fid in seen:
                fid = f"{base_fid}-{suf}"
                suf += 1
        seen.add(fid)
        created = {"id": fid, "path": rom_local, "size": sz, "sha256": sha}
        pkg_by_id[pid]["files"].append(created)
        existing_by_local[rom_local] = created

    non_empty_pkgs = [p for p in kept_packages if p.get("files")]
    present_ids = {str(p["id"]) for p in non_empty_pkgs}
    if new_pkg_added:
        for p in non_empty_pkgs:
            pid = str(p["id"])
            deps = list(p.get("dependencies") or [])
            for req_dep in _CANONICAL_PACKAGE_DEPS.get(pid, ()):
                if req_dep in present_ids and req_dep not in deps:
                    deps.append(req_dep)
            p["dependencies"] = deps
        non_empty_pkgs.sort(key=lambda x: str(x["id"]))
    cat_doc["packages"] = non_empty_pkgs
    return cat_doc


def upgrade_existing_lpk(
    base_lpk: Path,
    output_lpk: Path,
    *,
    new_version: str | None = None,
    rom_path: Path | None = None,
    new_patch_path: Path | None = None,
    override_source: Path | None = None,
    upgrade_v11_rom: bool = False,
    workers: int = 4,
    limit: int | None = None,
    on_progress: Callable[[float, str], None] | None = None,
    is_cancelled: Callable[[], bool] | None = None,
) -> LpkUpgradeResult:
    """Stream-upgrade an existing full `.lpk` (including `1.0.0.lpk -> 1.1.0.lpk` ROM supplement, new Chinese patch, and/or `rom`/`extra` folder or `.zip`)."""
    import re
    from tools.LovePlusRomDirectRecipe import merge_rom_index_patch

    def _check_cancel() -> None:
        if is_cancelled is not None and is_cancelled():
            raise InterruptedError("升级打包已取消")

    def _report(frac: float, msg: str) -> None:
        _check_cancel()
        if on_progress is not None:
            on_progress(max(0.0, min(1.0, frac)), msg)

    configure_bundled_environment()
    contract = load_resource_contract()
    base_chk = validate_full_lpk(base_lpk)
    if not base_chk.ok:
        raise BuilderError(base_chk.error)

    has_new_patch = new_patch_path is not None
    has_override = override_source is not None
    if not upgrade_v11_rom and not has_new_patch and not has_override and not new_version:
        raise BuilderError("请至少选择一项升级内容：补齐 v1.1 缺失资源、新的汉化补丁，或待新增/覆盖的 rom/extra 文件夹 / ZIP。")

    rom_resolved: Path | None = None
    patch_resolved: Path | None = None
    if upgrade_v11_rom or has_new_patch:
        if rom_path is None:
            raise BuilderError("补齐 v1.1 缺失资源或更换汉化补丁时，请同时选择原版已解密 3DS 镜像 (.cci / .3ds / .cia)。")
        r_chk = validate_rom_file(rom_path)
        if not r_chk.ok:
            raise BuilderError(r_chk.error)
        rom_resolved = Path(rom_path).expanduser().resolve()
    if has_new_patch:
        p_chk = validate_patch_input(new_patch_path, rom_path)
        if not p_chk.ok or p_chk.skipped:
            raise BuilderError(p_chk.error or "所选新汉化补丁无效。")
        patch_resolved = Path(new_patch_path).expanduser().resolve()

    if has_override:
        ov_chk = validate_override_source(override_source)
        if not ov_chk.ok:
            raise BuilderError(ov_chk.error)

    base_p = Path(base_lpk).expanduser().resolve()
    out_p = Path(output_lpk).expanduser().resolve()
    if out_p.suffix.lower() != contract.pack_extension:
        out_p = out_p.with_suffix(contract.pack_extension)
    if out_p == base_p:
        raise BuilderError("输出的新 .lpk 路径不能与原基础 .lpk 相同，请指定新的文件名（例如 1.1.0.lpk / 1.1.1.lpk）。")
    out_p.parent.mkdir(parents=True, exist_ok=True)

    if new_version:
        eff_version = new_version.strip()
    elif upgrade_v11_rom and (not base_chk.has_raw_tail or base_chk.resource_version.startswith("1.0")):
        eff_version = contract.resource_version
    else:
        eff_version = bump_patch_version(base_chk.resource_version)
    if not re.fullmatch(r"\d+\.\d+(\.\d+)?", eff_version):
        raise BuilderError(f"目标版本号格式无效：{eff_version}（请使用如 1.1.0 或 1.1.1 的三位数字版本号）。")

    with tempfile.TemporaryDirectory(prefix=".lp-upgrade-lpk-", dir=out_p.parent) as tmp_dir:
        tmp_root = Path(tmp_dir)
        overlay_files: dict[str, Path] = {}

        if upgrade_v11_rom and rom_resolved is not None:
            v11_rom = tmp_root / "v11_supp/rom"
            _stage_v11_rom_supplement_tree(
                rom_resolved,
                patch_resolved,
                v11_rom,
                limit=limit,
                report_fn=lambda f, m: _report(0.02 + 0.16 * f, m),
                is_cancelled=is_cancelled,
            )
            for fp in sorted(v11_rom.rglob("*")):
                if fp.is_file():
                    overlay_files[f"rom/{fp.relative_to(v11_rom).as_posix()}"] = fp

        if has_new_patch and rom_resolved is not None and patch_resolved is not None:
            l10n_rom = tmp_root / "l10n/rom"
            _stage_localization_rom_tree(
                rom_resolved,
                patch_resolved,
                l10n_rom,
                workers=workers,
                limit=limit,
                report_fn=lambda f, m: _report(0.18 + 0.22 * f, m),
                is_cancelled=is_cancelled,
            )
            for fp in sorted(l10n_rom.rglob("*")):
                if fp.is_file():
                    overlay_files[f"rom/{fp.relative_to(l10n_rom).as_posix()}"] = fp

        if has_override and override_source is not None:
            _report(0.40, "正在读取并核验自定义新增/覆盖资源…")
            user_map = _extract_override_source_into_dir(
                override_source,
                tmp_root / "user_override",
                is_cancelled=is_cancelled,
            )
            overlay_files.update(user_map)

        _report(0.46, "正在合并资源索引与校验摘要（免重算未改动分片）…")
        with zipfile.ZipFile(base_p, "r") as base_zf:
            base_manifest = json.loads(base_zf.read("manifest.json").decode("utf-8"))
            validate_manifest(base_manifest, allow_extra=False)
            base_records: dict[str, tuple[int, str]] = {
                str(r["path"]): (int(r["size"]), str(r["sha256"]))
                for r in base_manifest["files"]
            }

            obsolete_paths: set[str] = set()
            if "rom/rom-index.patch.json" in overlay_files:
                if "rom/rom-index.json" not in base_records:
                    raise BuilderError("原基础 .lpk 中缺少 rom/rom-index.json，无法合并分片索引。")
                base_ridx = json.loads(base_zf.read("rom/rom-index.json").decode("utf-8"))
                patch_ridx = json.loads(overlay_files.pop("rom/rom-index.patch.json").read_text(encoding="utf-8"))
                merged_ridx, obsolete_packs = merge_rom_index_patch(base_ridx, patch_ridx)
                obsolete_paths.update(obsolete_packs)
                merged_ridx_p = tmp_root / "merged-rom-index.json"
                merged_ridx_p.write_text(
                    json.dumps(merged_ridx, ensure_ascii=False, separators=(",", ":")) + "\n",
                    encoding="utf-8",
                )
                overlay_files["rom/rom-index.json"] = merged_ridx_p
            elif "rom/rom-index.json" in overlay_files and "rom/rom-index.json" in base_records:
                base_ridx = json.loads(base_zf.read("rom/rom-index.json").decode("utf-8"))
                inc_ridx = json.loads(overlay_files["rom/rom-index.json"].read_text(encoding="utf-8"))
                merged_ridx, obsolete_packs = merge_rom_index_patch(base_ridx, inc_ridx)
                obsolete_paths.update(obsolete_packs)
                merged_ridx_p = tmp_root / "merged-rom-index.json"
                merged_ridx_p.write_text(
                    json.dumps(merged_ridx, ensure_ascii=False, separators=(",", ":")) + "\n",
                    encoding="utf-8",
                )
                overlay_files["rom/rom-index.json"] = merged_ridx_p

            # Count user-meaningful added vs overwritten files (excluding auto-refreshed catalog.json)
            added_cnt = sum(
                1 for k in overlay_files
                if k != "rom/catalog.json" and k not in base_records
            )
            overwritten_cnt = sum(
                1 for k in overlay_files
                if k != "rom/catalog.json" and k in base_records
            )

            # Hash ONLY overlay files; keep verified digests for all untouched base_lpk entries
            merged_records: dict[str, tuple[int, str]] = {
                k: v for k, v in base_records.items() if k not in obsolete_paths
            }
            for rel, fp in sorted(overlay_files.items()):
                _check_cancel()
                merged_records[rel] = (fp.stat().st_size, _sha256_file(fp))

            if "rom/catalog.json" in base_records:
                base_cat = json.loads(base_zf.read("rom/catalog.json").decode("utf-8"))
                updated_cat = _merge_rom_files_into_python_catalog(
                    base_cat,
                    merged_records,
                    set(overlay_files.keys()),
                    obsolete_paths,
                    eff_version,
                )
                cat_p = tmp_root / "merged-catalog.json"
                cat_bytes = (json.dumps(updated_cat, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
                cat_p.write_bytes(cat_bytes)
                overlay_files["rom/catalog.json"] = cat_p
                merged_records["rom/catalog.json"] = (len(cat_bytes), hashlib.sha256(cat_bytes).hexdigest())

            sorted_rels = sorted(merged_records.keys())
            final_file_records = [
                {"path": rel, "size": merged_records[rel][0], "sha256": merged_records[rel][1]}
                for rel in sorted_rels
            ]
            total_bytes = sum(r["size"] for r in final_file_records)
            new_manifest = {
                "schema": PACK_SCHEMA,
                "runtimeVersion": 3,
                "contentVersion": eff_version,
                "group": "all",
                "requiredGroups": ["all"],
                "totalBytes": total_bytes,
                "contentId": content_identity(eff_version, final_file_records),
                "files": final_file_records,
            }
            validate_manifest(new_manifest, allow_extra=False)

            _report(0.52, f"正在流式合成新版资源包 {out_p.name}…")
            with tempfile.NamedTemporaryFile(dir=out_p.parent, suffix=".partial", delete=False) as tmp_fh:
                temp_archive = Path(tmp_fh.name)
            try:
                written_bytes = 0
                last_pct = -1
                with zipfile.ZipFile(temp_archive, "w", allowZip64=True, compresslevel=6) as out_zf:
                    hdr = zipfile.ZipInfo("manifest.json", date_time=(2026, 1, 1, 0, 0, 0))
                    out_zf.writestr(hdr, json.dumps(new_manifest, separators=(",", ":")))
                    for rec in final_file_records:
                        _check_cancel()
                        rel = rec["path"]
                        zinfo = zipfile.ZipInfo(rel, date_time=(2026, 1, 1, 0, 0, 0))
                        ext = Path(rel).suffix.lower()
                        zinfo.compress_type = (
                            zipfile.ZIP_STORED
                            if rel.startswith(("audio/", "rom/audio/"))
                            or ext in (".bundle", ".png", ".jpg", ".jpeg", ".ogg", ".lpar")
                            else zipfile.ZIP_DEFLATED
                        )
                        if rel in overlay_files:
                            digest = hashlib.sha256()
                            sz = 0
                            with overlay_files[rel].open("rb") as src, out_zf.open(zinfo, "w", force_zip64=True) as dst:
                                for chunk in iter(lambda: src.read(1024 * 1024), b""):
                                    _check_cancel()
                                    dst.write(chunk)
                                    digest.update(chunk)
                                    sz += len(chunk)
                                    written_bytes += len(chunk)
                            if sz != rec["size"] or digest.hexdigest() != rec["sha256"]:
                                raise BuilderError(f"写入新覆盖文件校验失败：{rel}")
                        else:
                            sz = 0
                            with base_zf.open(rel, "r") as src, out_zf.open(zinfo, "w", force_zip64=True) as dst:
                                for chunk in iter(lambda: src.read(1024 * 1024), b""):
                                    _check_cancel()
                                    dst.write(chunk)
                                    sz += len(chunk)
                                    written_bytes += len(chunk)
                            if sz != rec["size"]:
                                raise BuilderError(f"复制原资源条目长度不匹配：{rel}")

                        pct = int((written_bytes / max(1, total_bytes)) * 200)
                        if pct != last_pct:
                            last_pct = pct
                            _report(
                                0.52 + 0.45 * (written_bytes / max(1, total_bytes)),
                                f"正在写入 {out_p.name} ({format_bytes(written_bytes)} / {format_bytes(total_bytes)})…",
                            )
                temp_archive.replace(out_p)
            finally:
                temp_archive.unlink(missing_ok=True)

        _report(0.98, f"正在核验 {out_p.name} 清单完整性…")
        verify_lpk(out_p, allow_extra=False, verify_hashes=False)

    arc_b = out_p.stat().st_size
    _report(
        1.0,
        f"升级资源包生成完成：{out_p.name} (v{eff_version}，{format_bytes(arc_b)}，新增 {added_cnt} / 覆盖 {overwritten_cnt})",
    )
    return LpkUpgradeResult(
        base_lpk=base_p,
        output_lpk=out_p,
        base_version=base_chk.resource_version,
        output_version=eff_version,
        content_id=new_manifest["contentId"],
        total_file_count=len(final_file_records),
        added_file_count=added_cnt,
        overwritten_file_count=overwritten_cnt,
        archive_bytes=arc_b,
        uncompressed_bytes=total_bytes,
    )
