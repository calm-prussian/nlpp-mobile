#!/usr/bin/env python3
"""5-step cross-platform desktop GUI Wizard for NLPP Resource Builder.

Built with CustomTkinter (MIT License) for crisp HiDPI rendering on macOS and Windows.
"""
from __future__ import annotations

import os
import platform
import queue
import subprocess
import sys
import threading
import time
import tkinter as tk
import webbrowser
from pathlib import Path
from tkinter import filedialog, messagebox
from typing import Any, Callable

from .backend import (
    BuilderError,
    CustomPatchFolderValidationResult,
    DeltaPackResult,
    ExtraValidationResult,
    FinalPackResult,
    FullLpkValidationResult,
    LocalizationZipResult,
    LpkUpgradeResult,
    PatchValidationResult,
    ResourceContract,
    ResourceFolderValidationResult,
    RomCheckpointStatus,
    RomRebuildStepResult,
    RomValidationResult,
    UnpackLpkResult,
    build_diff_patch_lpk,
    build_final_resource_lpk,
    build_rom_upgrade_patch_lpk,
    bump_patch_version,
    bundle_root,
    clear_rom_checkpoint,
    configure_bundled_environment,
    create_extra_lpk,
    extract_localization_overlay_zip,
    format_bytes,
    inspect_rom_checkpoint,
    load_resource_contract,
    pack_custom_patch_lpk,
    pack_resource_folder_to_lpk,
    run_rom_rebuild_step,
    unpack_extra_lpk,
    unpack_full_resource_lpk,
    upgrade_existing_lpk,
    validate_custom_patch_folder,
    validate_extra_input,
    validate_full_lpk,
    validate_override_source,
    validate_patch_input,
    validate_resource_folder_for_pack,
    validate_rom_file,
    verify_rebuilt_rom_dir,
)


# Soft New Love Plus+ inspired palette
COLOR_BG = "#F4F7FB"
COLOR_SIDEBAR = "#FFFFFF"
COLOR_CARD = "#FFFFFF"
COLOR_BORDER = "#DCE5F0"
COLOR_PRIMARY = "#E86B8B"
COLOR_PRIMARY_HOVER = "#D65677"
COLOR_ACCENT_BLUE = "#4B9CD3"
COLOR_ACCENT_BLUE_HOVER = "#3A89BF"
COLOR_TEXT = "#1E293B"
COLOR_MUTED = "#64748B"
COLOR_OK_BG = "#ECFDF5"
COLOR_OK_BORDER = "#6EE7B7"
COLOR_OK_TEXT = "#065F46"
COLOR_ERR_BG = "#FEF2F2"
COLOR_ERR_BORDER = "#FCA5A5"
COLOR_ERR_TEXT = "#991B1B"
COLOR_INFO_BG = "#EFF6FF"
COLOR_INFO_BORDER = "#93C5FD"
COLOR_INFO_TEXT = "#1E40AF"
COLOR_WARN_BG = "#FFFBEB"
COLOR_WARN_BORDER = "#FCD34D"
COLOR_WARN_TEXT = "#92400E"

GITHUB_REPO_URL = "https://github.com/dongxuan/nlpp-mobile"
GITHUB_ISSUES_URL = "https://github.com/dongxuan/nlpp-mobile/issues"


def open_external_url(url: str) -> None:
    try:
        if webbrowser.open(url, new=2):
            return
    except Exception:
        pass
    sys_name = platform.system().lower()
    try:
        if sys_name == "darwin":
            subprocess.Popen(["open", url])
        elif sys_name == "windows":
            os.startfile(url)  # type: ignore[attr-defined]
        else:
            subprocess.Popen(["xdg-open", url])
    except Exception:
        pass


def _ui_font_family() -> str:
    sys_name = platform.system().lower()
    if sys_name == "darwin":
        return "PingFang SC"
    if sys_name == "windows":
        return "Microsoft YaHei UI"
    return "Noto Sans CJK SC"


def reveal_in_file_manager(target: Path) -> None:
    path = Path(target).resolve()
    folder = path if path.is_dir() else path.parent
    sys_name = platform.system().lower()
    try:
        if sys_name == "darwin":
            if path.is_file():
                subprocess.Popen(["open", "-R", str(path)])
            else:
                subprocess.Popen(["open", str(folder)])
        elif sys_name == "windows":
            if path.is_file():
                subprocess.Popen(["explorer", f"/select,{path}"])
            else:
                os.startfile(str(folder))  # type: ignore[attr-defined]
        else:
            subprocess.Popen(["xdg-open", str(folder)])
    except Exception:
        pass


def _default_workspace_dir() -> Path:
    home = Path.home()
    for candidate in (home / "Desktop", home / "Documents", home):
        if candidate.is_dir():
            preferred = candidate / "NLPPResources"
            legacy = candidate / "LovePlusResources"
            if preferred.exists() or not legacy.exists():
                return preferred
            return legacy
    return Path.cwd() / "NLPPResources"


class ResourceBuilderWizardApp:
    """Main 5-step guided wizard window."""

    STEP_TITLES = (
        "选择原版镜像",
        "选择汉化补丁（可选）",
        "解包、重建与校验",
        "选择高清资源包（可选）",
        "合并生成最终 .lpk",
    )

    def __init__(self) -> None:
        try:
            import customtkinter as ctk
        except ImportError as exc:
            raise RuntimeError(
                "未安装 customtkinter 界面库。请先执行：\n"
                "pip install -r tools/resource_builder/requirements.txt"
            ) from exc

        self.ctk = ctk
        ctk.set_appearance_mode("Light")

        self.contract: ResourceContract = load_resource_contract()
        self.env_status = configure_bundled_environment()
        self.font_family = _ui_font_family()

        self.root = ctk.CTk()
        self.root.title(
            f"NLPP Resource Builder v{self.contract.builder_version} "
            f"（目标资源版本：{self.contract.resource_version}）"
        )
        self.root.geometry("980x700")
        self.root.minsize(900, 660)
        self.root.configure(fg_color=COLOR_BG)
        self._try_apply_window_icon()

        # Wizard state
        self.current_step = 0
        self.rom_result: RomValidationResult | None = None
        self.patch_mode = tk.StringVar(value="skip")  # "skip" | "use"
        self.patch_result: PatchValidationResult = validate_patch_input(None)
        self.workspace_var = tk.StringVar(value=str(_default_workspace_dir()))
        default_workers = min(8, max(2, (os.cpu_count() or 4)))
        self.workers_var = tk.StringVar(value=str(default_workers))
        self.rom_rebuild_done = False
        self.rom_dir_path: Path | None = None
        self.rom_summary_text = ""
        self.rom_ckpt_status: RomCheckpointStatus = RomCheckpointStatus(exists=False)

        self.extra_mode = tk.StringVar(value="none")  # "none" | "lpk" | "dir"
        self.extra_result: ExtraValidationResult = validate_extra_input(None)
        self.delete_rom_var = tk.BooleanVar(value=False)
        self.final_result: FinalPackResult | None = None

        # Background worker synchronization
        self.ui_queue: queue.Queue[tuple[str, Any]] = queue.Queue()
        self.worker_thread: threading.Thread | None = None
        self.cancel_event = threading.Event()
        self.task_start_time = 0.0
        self.is_busy = False

        self._build_shell()
        self._show_step(0)
        self.root.protocol("WM_DELETE_WINDOW", self._on_close)
        self.root.after(60, self._poll_queue)

    def _font(self, size: int = 13, weight: str = "normal"):
        return self.ctk.CTkFont(family=self.font_family, size=size, weight=weight)

    def _try_apply_window_icon(self) -> None:
        icon_candidates = [
            bundle_root() / "AppIcon/NewLovePlusAppIcon.png",
            bundle_root() / "unity-assets/bootstrap/AppIcon/NewLovePlusAppIcon.png",
        ]
        for icon_path in icon_candidates:
            if icon_path.is_file():
                try:
                    photo = tk.PhotoImage(file=str(icon_path))
                    self.root.iconphoto(True, photo)
                    self._icon_ref = photo
                    break
                except Exception:
                    pass

    # ------------------------------------------------------------------
    # Layout Shell (Sidebar + Main Card + Navigation Footer)
    # ------------------------------------------------------------------
    def _build_shell(self) -> None:
        ctk = self.ctk
        self.root.grid_columnconfigure(1, weight=1)
        self.root.grid_rowconfigure(0, weight=1)

        # Left sidebar
        self.sidebar = ctk.CTkFrame(
            self.root,
            width=250,
            corner_radius=0,
            fg_color=COLOR_SIDEBAR,
            border_width=1,
            border_color=COLOR_BORDER,
        )
        self.sidebar.grid(row=0, column=0, rowspan=2, sticky="nsew")
        self.sidebar.grid_propagate(False)

        title_lbl = ctk.CTkLabel(
            self.sidebar,
            text="NLPP Resource Builder",
            font=self._font(17, "bold"),
            text_color=COLOR_TEXT,
            anchor="w",
        )
        title_lbl.pack(fill="x", padx=22, pady=(24, 4))

        ver_badge = ctk.CTkFrame(
            self.sidebar,
            fg_color="#FFF1F5",
            border_width=1,
            border_color="#FBCFE8",
            corner_radius=8,
        )
        ver_badge.pack(fill="x", padx=18, pady=(2, 16))
        ctk.CTkLabel(
            ver_badge,
            text=f"构建器版本：v{self.contract.builder_version}\n产出包：{self.contract.full_pack_filename}",
            font=self._font(12),
            text_color="#9D174D",
            justify="left",
            anchor="w",
        ).pack(fill="x", padx=10, pady=(8, 6))

        ctk.CTkFrame(ver_badge, height=1, fg_color="#FBCFE8").pack(fill="x", padx=10, pady=(0, 6))

        env_txt = (
            f"✓ 组件就绪 ({self.env_status.platform_tag})\n   内置解码器与配方已加载"
            if self.env_status.ready
            else f"✕ 环境缺少组件：\n{self.env_status.missing_reason}"
        )
        ctk.CTkLabel(
            ver_badge,
            text=env_txt,
            font=self._font(11),
            text_color=COLOR_OK_TEXT if self.env_status.ready else COLOR_ERR_TEXT,
            justify="left",
            anchor="w",
            wraplength=192,
        ).pack(fill="x", padx=10, pady=(0, 8))

        self.step_buttons: list[Any] = []
        for idx, stitle in enumerate(self.STEP_TITLES):
            btn = ctk.CTkButton(
                self.sidebar,
                text=f"{idx + 1}.  {stitle}",
                font=self._font(13, "bold" if idx == 0 else "normal"),
                anchor="w",
                height=42,
                corner_radius=8,
                fg_color="transparent",
                hover_color="#F1F5F9",
                text_color=COLOR_TEXT,
                command=lambda i=idx: self._on_sidebar_step_click(i),
            )
            btn.pack(fill="x", padx=14, pady=3)
            self.step_buttons.append(btn)

        # Standalone utility tools & feedback links pinned cleanly at bottom-left of sidebar
        tools_section = ctk.CTkFrame(self.sidebar, fg_color="transparent")
        tools_section.pack(side="bottom", fill="x", padx=16, pady=(6, 14))

        ctk.CTkFrame(tools_section, height=1, fg_color=COLOR_BORDER).pack(fill="x", pady=(0, 10))

        self.tool_upgrade_lpk_btn = ctk.CTkButton(
            tools_section,
            text="升级已有 .lpk (合成新包)",
            font=self._font(12, "bold"),
            height=33,
            corner_radius=7,
            anchor="w",
            fg_color="#FFF1F5",
            hover_color="#FFE4EC",
            border_width=1,
            border_color="#FBCFE8",
            text_color="#9D174D",
            command=self._open_upgrade_lpk_dialog,
        )
        self.tool_upgrade_lpk_btn.pack(fill="x", pady=(0, 5))

        self.tool_patch_lpk_btn = ctk.CTkButton(
            tools_section,
            text="汉化转 ZIP / 增量覆盖包",
            font=self._font(12, "bold"),
            height=33,
            corner_radius=7,
            anchor="w",
            fg_color="#EFF6FF",
            hover_color="#DBEAFE",
            border_width=1,
            border_color="#BFDBFE",
            text_color="#1D4ED8",
            command=self._open_patch_lpk_dialog,
        )
        self.tool_patch_lpk_btn.pack(fill="x", pady=(0, 5))

        self.tool_extra_lpk_btn = ctk.CTkButton(
            tools_section,
            text="extra.lpk 打包 / 解包",
            font=self._font(12),
            height=34,
            corner_radius=7,
            anchor="w",
            fg_color="#F8FAFC",
            hover_color="#EEF2F7",
            border_width=1,
            border_color=COLOR_BORDER,
            text_color=COLOR_TEXT,
            command=self._open_extra_lpk_dialog,
        )
        self.tool_extra_lpk_btn.pack(fill="x", pady=(0, 6))

        self.tool_full_lpk_btn = ctk.CTkButton(
            tools_section,
            text="资源包 (.lpk) 打包 / 解包",
            font=self._font(12),
            height=34,
            corner_radius=7,
            anchor="w",
            fg_color="#F8FAFC",
            hover_color="#EEF2F7",
            border_width=1,
            border_color=COLOR_BORDER,
            text_color=COLOR_TEXT,
            command=self._open_full_lpk_dialog,
        )
        self.tool_full_lpk_btn.pack(fill="x")

        links_row = ctk.CTkFrame(tools_section, fg_color="transparent")
        links_row.pack(fill="x", pady=(10, 0))

        self.github_repo_btn = ctk.CTkButton(
            links_row,
            text="GitHub 主页",
            font=self._font(11),
            width=78,
            height=24,
            corner_radius=5,
            fg_color="transparent",
            hover_color="#F1F5F9",
            text_color=COLOR_MUTED,
            command=lambda: open_external_url(GITHUB_REPO_URL),
        )
        self.github_repo_btn.pack(side="left")

        ctk.CTkLabel(
            links_row,
            text="·",
            font=self._font(11),
            text_color=COLOR_MUTED,
            width=10,
        ).pack(side="left")

        self.feedback_btn = ctk.CTkButton(
            links_row,
            text="意见反馈 / Issues ↗",
            font=self._font(11),
            width=124,
            height=24,
            corner_radius=5,
            fg_color="transparent",
            hover_color="#EFF6FF",
            text_color=COLOR_ACCENT_BLUE,
            command=lambda: open_external_url(GITHUB_ISSUES_URL),
        )
        self.feedback_btn.pack(side="left")

        # Main content container
        self.content_outer = ctk.CTkFrame(self.root, fg_color="transparent")
        self.content_outer.grid(row=0, column=1, sticky="nsew", padx=24, pady=(20, 10))
        self.content_outer.grid_columnconfigure(0, weight=1)
        self.content_outer.grid_rowconfigure(1, weight=1)

        self.step_header_lbl = ctk.CTkLabel(
            self.content_outer,
            text="",
            font=self._font(21, "bold"),
            text_color=COLOR_TEXT,
            anchor="w",
        )
        self.step_header_lbl.grid(row=0, column=0, sticky="ew", pady=(0, 12))

        self.card = ctk.CTkScrollableFrame(
            self.content_outer,
            fg_color=COLOR_CARD,
            corner_radius=12,
            border_width=1,
            border_color=COLOR_BORDER,
        )
        self.card.grid(row=1, column=0, sticky="nsew")
        self.card.grid_columnconfigure(0, weight=1)

        # Footer navigation bar
        self.footer = ctk.CTkFrame(self.root, fg_color="transparent", height=56)
        self.footer.grid(row=1, column=1, sticky="ew", padx=24, pady=(0, 18))

        self.prev_btn = ctk.CTkButton(
            self.footer,
            text="← 上一步",
            font=self._font(14),
            width=120,
            height=38,
            corner_radius=8,
            fg_color="#E2E8F0",
            hover_color="#CBD5E1",
            text_color=COLOR_TEXT,
            command=self._go_prev,
        )
        self.prev_btn.pack(side="left")

        self.next_btn = ctk.CTkButton(
            self.footer,
            text="下一步 →",
            font=self._font(14, "bold"),
            width=140,
            height=38,
            corner_radius=8,
            fg_color=COLOR_PRIMARY,
            hover_color=COLOR_PRIMARY_HOVER,
            text_color="#FFFFFF",
            command=self._go_next,
        )
        self.next_btn.pack(side="right")

    def _make_banner(self, parent: Any, text: str, kind: str = "info") -> Any:
        bg, border, fg = {
            "ok": (COLOR_OK_BG, COLOR_OK_BORDER, COLOR_OK_TEXT),
            "error": (COLOR_ERR_BG, COLOR_ERR_BORDER, COLOR_ERR_TEXT),
            "info": (COLOR_INFO_BG, COLOR_INFO_BORDER, COLOR_INFO_TEXT),
            "warn": (COLOR_WARN_BG, COLOR_WARN_BORDER, COLOR_WARN_TEXT),
        }[kind]
        box = self.ctk.CTkFrame(parent, fg_color=bg, border_width=1, border_color=border, corner_radius=8)
        lbl = self.ctk.CTkLabel(
            box,
            text=text,
            font=self._font(13),
            text_color=fg,
            justify="left",
            anchor="w",
            wraplength=580,
        )
        lbl.pack(fill="x", padx=14, pady=12)
        return box

    def _clear_card(self) -> None:
        for child in self.card.winfo_children():
            child.destroy()

    def _can_advance_from(self, step: int) -> bool:
        if self.is_busy:
            return False
        if step == 0:
            return bool(self.rom_result and self.rom_result.ok)
        if step == 1:
            return bool(self.patch_result and self.patch_result.ok)
        if step == 2:
            return bool(self.rom_rebuild_done and self.rom_dir_path and self.rom_dir_path.is_dir())
        if step == 3:
            return bool(self.extra_result and self.extra_result.ok)
        return False

    def _refresh_nav_state(self) -> None:
        for idx, btn in enumerate(self.step_buttons):
            done = (
                (idx == 0 and self.rom_result and self.rom_result.ok)
                or (idx == 1 and idx < self.current_step and self.patch_result.ok)
                or (idx == 2 and self.rom_rebuild_done)
                or (idx == 3 and idx < self.current_step and self.extra_result.ok)
                or (idx == 4 and self.final_result is not None)
            )
            prefix = "✓ " if (done and idx != self.current_step) else f"{idx + 1}.  "
            btn.configure(text=f"{prefix}{self.STEP_TITLES[idx]}")
            if idx == self.current_step:
                btn.configure(
                    fg_color="#FFE4EC",
                    text_color="#9D174D",
                    font=self._font(13, "bold"),
                )
            else:
                btn.configure(
                    fg_color="transparent",
                    text_color=COLOR_TEXT if idx <= self.current_step or done else COLOR_MUTED,
                    font=self._font(13, "normal"),
                )

        self.prev_btn.configure(state="normal" if (self.current_step > 0 and not self.is_busy) else "disabled")
        if hasattr(self, "tool_extra_lpk_btn"):
            tool_state = "disabled" if self.is_busy else "normal"
            self.tool_upgrade_lpk_btn.configure(state=tool_state)
            self.tool_patch_lpk_btn.configure(state=tool_state)
            self.tool_extra_lpk_btn.configure(state=tool_state)
            self.tool_full_lpk_btn.configure(state=tool_state)
        if self.current_step < 4:
            self.next_btn.pack(side="right")
            self.next_btn.configure(
                state="normal" if self._can_advance_from(self.current_step) else "disabled"
            )
        else:
            self.next_btn.pack_forget()

    def _on_sidebar_step_click(self, target_idx: int) -> None:
        if self.is_busy or target_idx == self.current_step:
            return
        if target_idx < self.current_step:
            self._show_step(target_idx)
            return
        # Allow jumping forward only if all intermediate required steps are satisfied
        for s in range(self.current_step, target_idx):
            if not self._can_advance_from(s):
                return
        self._show_step(target_idx)

    def _go_prev(self) -> None:
        if not self.is_busy and self.current_step > 0:
            self._show_step(self.current_step - 1)

    def _go_next(self) -> None:
        if not self.is_busy and self.current_step < 4 and self._can_advance_from(self.current_step):
            self._show_step(self.current_step + 1)

    def _show_step(self, idx: int) -> None:
        self.current_step = idx
        self.step_header_lbl.configure(text=f"第 {idx + 1} 步 / 共 5 步：{self.STEP_TITLES[idx]}")
        self._clear_card()
        builders = (
            self._build_step1_rom,
            self._build_step2_patch,
            self._build_step3_rebuild,
            self._build_step4_extra,
            self._build_step5_pack,
        )
        builders[idx]()
        self._refresh_nav_state()

    # ------------------------------------------------------------------
    # Step 1: Select & Validate Original 3DS ROM
    # ------------------------------------------------------------------
    def _build_step1_rom(self) -> None:
        ctk = self.ctk
        desc = (
            "请选择您自备的 3DS《New Love Plus+》（CTR-P-BLPJ）已解密游戏镜像文件。\n"
            "• 支持格式：.cci、.3ds、.cia（支持日版原版镜像，也支持已整合汉化的预打补丁镜像）\n"
            "• 全程在本地离线读取，不修改原镜像文件，也不会上传任何数据。"
        )
        ctk.CTkLabel(
            self.card,
            text=desc,
            font=self._font(13),
            text_color=COLOR_MUTED,
            justify="left",
            anchor="w",
            wraplength=580,
        ).pack(fill="x", padx=20, pady=(18, 14))

        row = ctk.CTkFrame(self.card, fg_color="transparent")
        row.pack(fill="x", padx=20, pady=6)
        self.rom_path_entry = ctk.CTkEntry(
            row,
            placeholder_text="尚未选择镜像文件 (.cci / .3ds / .cia)…",
            font=self._font(13),
            height=38,
        )
        self.rom_path_entry.pack(side="left", fill="x", expand=True, padx=(0, 10))
        if self.rom_result is not None:
            self.rom_path_entry.insert(0, str(self.rom_result.rom_path))
        self.rom_path_entry.configure(state="readonly")

        ctk.CTkButton(
            row,
            text="选择游戏镜像…",
            font=self._font(13, "bold"),
            width=140,
            height=38,
            fg_color=COLOR_ACCENT_BLUE,
            hover_color=COLOR_ACCENT_BLUE_HOVER,
            command=self._pick_rom_file,
        ).pack(side="right")

        self.step1_status_holder = ctk.CTkFrame(self.card, fg_color="transparent")
        self.step1_status_holder.pack(fill="x", padx=20, pady=(14, 12))
        self._render_step1_status()

        # Prominent copyright & self-dump legal disclaimer card
        disclaimer_card = ctk.CTkFrame(
            self.card,
            fg_color=COLOR_WARN_BG,
            corner_radius=10,
            border_width=1,
            border_color=COLOR_WARN_BORDER,
        )
        disclaimer_card.pack(fill="x", padx=20, pady=(2, 18))
        disclaimer_text = (
            "【版权与合法使用免责声明】\n"
            "1. 本工具及《New Love Plus+》移动端重实现项目均为开源、非商业技术项目，不包含也不分发任何原版游戏镜像、图像、音频、3D 模型、剧本或汉化补丁。\n"
            "2. 请确保您所选择的 3DS 镜像来自本人合法购买的正版实体卡带或官方数字版，并由您使用自有 3DS 主机自行 Dump（转储）获得；请勿使用来源不明或盗版分发的镜像。\n"
            "3. 本工具生成的 rom/ 目录、extra.lpk 及 LovePlus-resources-*.lpk 等所有产物仅限您个人在自有设备上备份与离线游玩使用，严禁上传网络、公开传播、对外分享或用于任何商业用途。\n"
            "4. 使用本工具即表示您知悉并同意自行承担相关法律合规责任。"
        )
        ctk.CTkLabel(
            disclaimer_card,
            text=disclaimer_text,
            font=self._font(12),
            text_color=COLOR_WARN_TEXT,
            justify="left",
            anchor="w",
            wraplength=545,
        ).pack(fill="x", padx=16, pady=12)

    def _pick_rom_file(self) -> None:
        chosen = filedialog.askopenfilename(
            parent=self.root,
            title="选择已解密的 3DS《New Love Plus+》镜像",
            filetypes=[
                ("3DS 游戏镜像", "*.cci *.3ds *.cia *.cxi"),
                ("所有文件", "*.*"),
            ],
        )
        if not chosen:
            return
        path = Path(chosen)
        self.rom_result = validate_rom_file(path)
        # Re-validate patch if user already picked one in Step 2
        if self.patch_mode.get() == "use" and self.patch_result.patch_path is not None:
            self.patch_result = validate_patch_input(self.patch_result.patch_path, path)
        self.rom_path_entry.configure(state="normal")
        self.rom_path_entry.delete(0, "end")
        self.rom_path_entry.insert(0, str(path))
        self.rom_path_entry.configure(state="readonly")
        self._render_step1_status()
        self._refresh_nav_state()

    def _render_step1_status(self) -> None:
        for child in self.step1_status_holder.winfo_children():
            child.destroy()
        if self.rom_result is None:
            self._make_banner(
                self.step1_status_holder,
                "提示：点击上方「选择游戏镜像…」按钮后，程序将立即核对镜像格式、解密状态与完整性。",
                "info",
            ).pack(fill="x")
        elif self.rom_result.ok:
            self._make_banner(self.step1_status_holder, f"✓ {self.rom_result.summary}", "ok").pack(fill="x")
        else:
            self._make_banner(self.step1_status_holder, f"✕ {self.rom_result.error}", "error").pack(fill="x")

    # ------------------------------------------------------------------
    # Step 2: Optional Chinese Patch (.zip or folder)
    # ------------------------------------------------------------------
    def _build_step2_patch(self) -> None:
        ctk = self.ctk
        desc = (
            "如果您在第一步选择的是【日版原版镜像】，可在此选择 LayeredFS 汉化补丁包（支持 .zip 压缩包或解压后的文件夹）。\n"
            "如果您在第一步选择的已经是【预打好汉化补丁的 .cci / .cia 镜像】，或者希望游玩日文原版，直接保持默认跳过即可。"
        )
        ctk.CTkLabel(
            self.card,
            text=desc,
            font=self._font(13),
            text_color=COLOR_MUTED,
            justify="left",
            anchor="w",
            wraplength=580,
        ).pack(fill="x", padx=20, pady=(18, 14))

        rb_skip = ctk.CTkRadioButton(
            self.card,
            text="不使用外置汉化补丁（跳过本步，直接使用镜像内置资源）",
            variable=self.patch_mode,
            value="skip",
            font=self._font(13, "bold"),
            fg_color=COLOR_PRIMARY,
            command=self._on_patch_mode_changed,
        )
        rb_skip.pack(anchor="w", padx=22, pady=(4, 8))

        rb_use = ctk.CTkRadioButton(
            self.card,
            text="使用外置汉化补丁（支持补丁 .zip 压缩包或解压后的文件夹）",
            variable=self.patch_mode,
            value="use",
            font=self._font(13, "bold"),
            fg_color=COLOR_PRIMARY,
            command=self._on_patch_mode_changed,
        )
        rb_use.pack(anchor="w", padx=22, pady=(4, 10))

        self.patch_picker_row = ctk.CTkFrame(self.card, fg_color="transparent")
        self.patch_picker_row.pack(fill="x", padx=22, pady=6)

        self.patch_entry = ctk.CTkEntry(
            self.patch_picker_row,
            placeholder_text="请选择汉化补丁 .zip 文件或解压后的文件夹…",
            font=self._font(13),
            height=38,
        )
        self.patch_entry.pack(side="left", fill="x", expand=True, padx=(0, 8))
        if self.patch_result.patch_path is not None:
            self.patch_entry.insert(0, str(self.patch_result.patch_path))
        self.patch_entry.configure(state="readonly")

        self.pick_patch_dir_btn = ctk.CTkButton(
            self.patch_picker_row,
            text="选解压文件夹…",
            font=self._font(13),
            width=124,
            height=38,
            fg_color=COLOR_ACCENT_BLUE,
            hover_color=COLOR_ACCENT_BLUE_HOVER,
            command=self._pick_patch_folder,
        )
        self.pick_patch_dir_btn.pack(side="right")

        self.pick_patch_zip_btn = ctk.CTkButton(
            self.patch_picker_row,
            text="选补丁 ZIP…",
            font=self._font(13, "bold"),
            width=116,
            height=38,
            fg_color=COLOR_ACCENT_BLUE,
            hover_color=COLOR_ACCENT_BLUE_HOVER,
            command=self._pick_patch_zip,
        )
        self.pick_patch_zip_btn.pack(side="right", padx=(0, 8))

        self.step2_status_holder = ctk.CTkFrame(self.card, fg_color="transparent")
        self.step2_status_holder.pack(fill="x", padx=22, pady=14)
        self._sync_patch_controls()

    def _on_patch_mode_changed(self) -> None:
        if self.patch_mode.get() == "skip":
            self.patch_result = validate_patch_input(None)
        else:
            if self.patch_result.patch_path is not None:
                rom_p = self.rom_result.rom_path if self.rom_result else None
                self.patch_result = validate_patch_input(self.patch_result.patch_path, rom_p)
            else:
                self.patch_result = PatchValidationResult(
                    ok=False,
                    skipped=False,
                    error="请点击上方按钮选择汉化补丁 .zip 压缩包或解压后的文件夹。",
                )
        self._sync_patch_controls()
        self._refresh_nav_state()

    def _pick_patch_zip(self) -> None:
        chosen = filedialog.askopenfilename(
            parent=self.root,
            title="选择汉化补丁 ZIP 压缩包",
            filetypes=[("补丁压缩包", "*.zip"), ("所有文件", "*.*")],
        )
        if chosen:
            self._apply_patch_path(Path(chosen))

    def _pick_patch_folder(self) -> None:
        chosen = filedialog.askdirectory(parent=self.root, title="选择解压后的汉化补丁文件夹")
        if chosen:
            self._apply_patch_path(Path(chosen))

    def _apply_patch_path(self, path: Path) -> None:
        self.patch_mode.set("use")
        rom_p = self.rom_result.rom_path if self.rom_result else None
        self.patch_result = validate_patch_input(path, rom_p)
        self.patch_entry.configure(state="normal")
        self.patch_entry.delete(0, "end")
        self.patch_entry.insert(0, str(path))
        self.patch_entry.configure(state="readonly")
        self._sync_patch_controls()
        self._refresh_nav_state()

    def _sync_patch_controls(self) -> None:
        use_patch = self.patch_mode.get() == "use"
        state = "normal" if use_patch else "disabled"
        self.pick_patch_zip_btn.configure(state=state)
        self.pick_patch_dir_btn.configure(state=state)
        for child in self.step2_status_holder.winfo_children():
            child.destroy()
        if self.patch_result.ok:
            kind = "info" if self.patch_result.skipped else "ok"
            prefix = "ℹ " if self.patch_result.skipped else "✓ "
            self._make_banner(self.step2_status_holder, prefix + self.patch_result.summary, kind).pack(fill="x")
        else:
            self._make_banner(self.step2_status_holder, "✕ " + self.patch_result.error, "error").pack(fill="x")

    # ------------------------------------------------------------------
    # Step 3: Unpack, Rebuild, and Verify rom/
    # ------------------------------------------------------------------
    def _build_step3_rebuild(self) -> None:
        ctk = self.ctk
        desc = (
            "本步将从您选择的镜像（及可选补丁）解包并转码全部语音、BGM、剧情、3D 模型以及自动摆正/裁切好的背景与 CG 图，生成完整的 rom/ 文件夹。\n"
            "• 支持断点续传：若中途暂停、关闭窗口或遇到异常，已完成进度会自动保存，再次打开点击「继续上次解包」即可接着执行。"
        )
        ctk.CTkLabel(
            self.card,
            text=desc,
            font=self._font(13),
            text_color=COLOR_MUTED,
            justify="left",
            anchor="w",
            wraplength=580,
        ).pack(fill="x", padx=20, pady=(18, 12))

        # Output workspace directory + worker count row
        cfg_frame = ctk.CTkFrame(self.card, fg_color="#F8FAFC", corner_radius=8, border_width=1, border_color=COLOR_BORDER)
        cfg_frame.pack(fill="x", padx=20, pady=6)

        ctk.CTkLabel(cfg_frame, text="输出工作目录：", font=self._font(13, "bold"), text_color=COLOR_TEXT).grid(
            row=0, column=0, padx=(14, 6), pady=12, sticky="w"
        )
        cfg_frame.grid_columnconfigure(1, weight=1)
        self.ws_entry = ctk.CTkEntry(cfg_frame, textvariable=self.workspace_var, font=self._font(12), height=34)
        self.ws_entry.grid(row=0, column=1, padx=4, pady=12, sticky="ew")
        self.pick_ws_btn = ctk.CTkButton(
            cfg_frame,
            text="浏览…",
            font=self._font(12),
            width=76,
            height=34,
            fg_color=COLOR_ACCENT_BLUE,
            hover_color=COLOR_ACCENT_BLUE_HOVER,
            command=self._pick_workspace_dir,
        )
        self.pick_ws_btn.grid(row=0, column=2, padx=(4, 14), pady=12)

        ctk.CTkLabel(cfg_frame, text="并行转码线程数：", font=self._font(13), text_color=COLOR_TEXT).grid(
            row=1, column=0, padx=(14, 6), pady=(0, 12), sticky="w"
        )
        self.workers_menu = ctk.CTkOptionMenu(
            cfg_frame,
            values=["2", "4", "6", "8", "12"],
            variable=self.workers_var,
            font=self._font(12),
            width=90,
            height=32,
            fg_color=COLOR_ACCENT_BLUE,
            button_color=COLOR_ACCENT_BLUE_HOVER,
        )
        self.workers_menu.grid(row=1, column=1, padx=4, pady=(0, 12), sticky="w")

        # Check if an already-verified rom/ or resumable checkpoint exists in workspace
        self._probe_existing_rom_in_workspace()
        has_resumable_ckpt = self.rom_ckpt_status.exists and self.rom_ckpt_status.matches_inputs

        # Progress bar & stage label
        prog_box = ctk.CTkFrame(self.card, fg_color="transparent")
        prog_box.pack(fill="x", padx=20, pady=(12, 6))

        if self.rom_rebuild_done:
            init_stage_text = self.rom_summary_text
            init_stage_color = COLOR_OK_TEXT
            init_bar_color = COLOR_PRIMARY
            init_bar_val = 1.0
            init_pct_text = "100%"
            start_btn_label = "重新解包并覆盖 rom/"
        elif has_resumable_ckpt:
            init_stage_text = self.rom_ckpt_status.summary
            init_stage_color = COLOR_INFO_TEXT
            init_bar_color = COLOR_ACCENT_BLUE
            init_bar_val = self.rom_ckpt_status.progress_fraction
            init_pct_text = f"已保存断点 ({int(init_bar_val * 100)}%)"
            start_btn_label = "继续上次解包"
        else:
            init_stage_text = self.rom_ckpt_status.summary or "准备就绪，点击「开始解包与重建」启动。"
            init_stage_color = COLOR_TEXT
            init_bar_color = "#CBD5E1"
            init_bar_val = 0.0
            init_pct_text = "未开始 (0%)"
            start_btn_label = "开始解包与重建"

        self.step3_stage_lbl = ctk.CTkLabel(
            prog_box,
            text=init_stage_text,
            font=self._font(13, "bold"),
            text_color=init_stage_color,
            justify="left",
            wraplength=580,
            anchor="w",
        )
        self.step3_stage_lbl.pack(fill="x")

        self.step3_progress = ctk.CTkProgressBar(
            prog_box,
            height=16,
            corner_radius=8,
            progress_color=init_bar_color,
        )
        self.step3_progress.pack(fill="x", pady=(8, 4))
        self.step3_progress.set(init_bar_val)

        self.step3_pct_lbl = ctk.CTkLabel(
            prog_box,
            text=init_pct_text,
            font=self._font(12),
            text_color=COLOR_MUTED,
            anchor="e",
        )
        self.step3_pct_lbl.pack(fill="x")

        # Action buttons
        btn_row = ctk.CTkFrame(self.card, fg_color="transparent")
        btn_row.pack(fill="x", padx=20, pady=8)

        self.start_rebuild_btn = ctk.CTkButton(
            btn_row,
            text=start_btn_label,
            font=self._font(14, "bold"),
            width=175,
            height=40,
            fg_color=COLOR_PRIMARY,
            hover_color=COLOR_PRIMARY_HOVER,
            command=lambda: self._start_step3_rebuild(resume=True),
        )
        self.start_rebuild_btn.pack(side="left")

        self.cancel_rebuild_btn = ctk.CTkButton(
            btn_row,
            text="暂停",
            font=self._font(13),
            width=84,
            height=40,
            fg_color="#E2E8F0",
            hover_color="#CBD5E1",
            text_color=COLOR_TEXT,
            state="disabled",
            command=self._request_cancel,
        )
        self.cancel_rebuild_btn.pack(side="left", padx=(10, 8))

        self.reset_ckpt_btn = ctk.CTkButton(
            btn_row,
            text="清除断点重来",
            font=self._font(12),
            width=116,
            height=40,
            fg_color="#E2E8F0",
            hover_color="#CBD5E1",
            text_color=COLOR_TEXT,
            state="normal" if self.rom_ckpt_status.exists else "disabled",
            command=self._confirm_reset_checkpoint,
        )
        self.reset_ckpt_btn.pack(side="left")

        self.open_rom_btn = ctk.CTkButton(
            btn_row,
            text="打开 rom 文件夹",
            font=self._font(13),
            width=140,
            height=40,
            fg_color=COLOR_ACCENT_BLUE,
            hover_color=COLOR_ACCENT_BLUE_HOVER,
            state="normal" if self.rom_rebuild_done else "disabled",
            command=lambda: self.rom_dir_path and reveal_in_file_manager(self.rom_dir_path),
        )
        self.open_rom_btn.pack(side="right")

        # Log output area
        ctk.CTkLabel(self.card, text="运行日志：", font=self._font(12, "bold"), text_color=COLOR_MUTED, anchor="w").pack(
            fill="x", padx=20, pady=(10, 4)
        )
        self.step3_log = ctk.CTkTextbox(self.card, height=150, font=self._font(12), corner_radius=8, border_width=1, border_color=COLOR_BORDER)
        self.step3_log.pack(fill="x", padx=20, pady=(0, 16))
        if self.rom_summary_text:
            self._append_textbox(self.step3_log, self.rom_summary_text)
        elif self.rom_ckpt_status.exists and self.rom_ckpt_status.summary:
            self._append_textbox(self.step3_log, self.rom_ckpt_status.summary)
        else:
            self.step3_log.configure(state="disabled")

    def _probe_existing_rom_in_workspace(self) -> None:
        ws = Path(self.workspace_var.get().strip() or _default_workspace_dir()).expanduser()
        rom_p = self.rom_result.rom_path if (self.rom_result and self.rom_result.ok) else None
        patch_p = (
            self.patch_result.patch_path
            if (self.patch_mode.get() == "use" and not self.patch_result.skipped)
            else None
        )
        self.rom_ckpt_status = inspect_rom_checkpoint(ws, rom_p, patch_p)
        cand = ws / "rom"
        if cand.is_dir() and not (self.rom_ckpt_status.exists and self.rom_ckpt_status.matches_inputs):
            try:
                f_cnt, t_bytes, idx_cnt = verify_rebuilt_rom_dir(cand)
                self.rom_rebuild_done = True
                self.rom_dir_path = cand
                self.rom_summary_text = (
                    f"✓ 检测到已就绪的 rom/ 目录：共 {f_cnt:,} 个文件（运行时索引 {idx_cnt:,} 项），"
                    f"大小 {format_bytes(t_bytes)}。可直接点击「下一步」，或重新解包。"
                )
                return
            except Exception:
                pass
        if self.rom_ckpt_status.exists:
            self.rom_rebuild_done = False
            self.rom_dir_path = None
            self.rom_summary_text = ""

    def _confirm_reset_checkpoint(self) -> None:
        if self.is_busy:
            return
        ws = Path(self.workspace_var.get().strip() or _default_workspace_dir()).expanduser()
        if not messagebox.askyesno(
            "确认清除断点",
            "确定要删除已保存的断点缓存并从 0% 重新开始吗？",
            parent=self.root,
        ):
            return
        clear_rom_checkpoint(ws)
        self._probe_existing_rom_in_workspace()
        self._show_step(2)

    def _pick_workspace_dir(self) -> None:
        chosen = filedialog.askdirectory(parent=self.root, title="选择输出工作目录（用于存放生成的 rom/ 与 .lpk）")
        if not chosen:
            return
        self.workspace_var.set(chosen)
        self.rom_rebuild_done = False
        self.rom_dir_path = None
        self.rom_summary_text = ""
        self._probe_existing_rom_in_workspace()
        self._show_step(2)

    def _append_textbox(self, box: Any, line: str) -> None:
        box.configure(state="normal")
        box.insert("end", line + "\n")
        box.see("end")
        box.configure(state="disabled")

    def _start_step3_rebuild(self, resume: bool = True) -> None:
        if self.is_busy or not (self.rom_result and self.rom_result.ok):
            return
        ws = Path(self.workspace_var.get().strip()).expanduser()
        rom_path = self.rom_result.rom_path
        patch_path = self.patch_result.patch_path if (self.patch_mode.get() == "use" and not self.patch_result.skipped) else None
        ckpt = inspect_rom_checkpoint(ws, rom_path, patch_path)
        resuming_now = bool(resume and ckpt.exists and ckpt.matches_inputs)

        if not resuming_now and (ws / "rom").is_dir():
            if not messagebox.askyesno(
                "确认覆盖",
                f"目录 {ws / 'rom'} 已存在，重新解包将在完成后覆盖该 rom 文件夹。是否继续？",
                parent=self.root,
            ):
                return

        self.is_busy = True
        self.cancel_event.clear()
        self.task_start_time = time.monotonic()
        self.start_rebuild_btn.configure(state="disabled", fg_color="#CBD5E1")
        self.pick_ws_btn.configure(state="disabled")
        self.workers_menu.configure(state="disabled")
        self.cancel_rebuild_btn.configure(state="normal")
        self.reset_ckpt_btn.configure(state="disabled")
        self.open_rom_btn.configure(state="disabled")
        init_frac = ckpt.progress_fraction if resuming_now else 0.0
        self.step3_progress.configure(progress_color=COLOR_PRIMARY)
        self.step3_progress.set(init_frac)
        self.step3_pct_lbl.configure(text=f"{int(init_frac * 100)}%  （已用时 00:00）")
        self.step3_stage_lbl.configure(
            text="正在从上次保存的断点恢复解包…" if resuming_now else "正在初始化解包环境…",
            text_color=COLOR_TEXT,
        )
        self.step3_log.configure(state="normal")
        self.step3_log.delete("1.0", "end")
        self.step3_log.configure(state="disabled")
        self._refresh_nav_state()

        workers = int(self.workers_var.get() or 4)
        action_word = "断点续传解包" if resuming_now else "开始解包"
        self._append_textbox(self.step3_log, f"{action_word}：{rom_path.name}")
        if patch_path is not None:
            self._append_textbox(self.step3_log, f"挂载汉化补丁：{patch_path.name}")
        self._append_textbox(self.step3_log, f"输出工作目录：{ws}（{workers} 线程）")

        def _worker() -> None:
            last_msg = ""
            noisy_prefixes = (
                "正在转码角色语音 (",
                "正在转码流式 BGM (",
                "正在合成序列音乐与音效 (",
            )

            def _on_prog(frac: float, msg: str) -> None:
                nonlocal last_msg
                log_line = msg if (msg != last_msg and not msg.startswith(noisy_prefixes)) else ""
                if msg != last_msg:
                    last_msg = msg
                self.ui_queue.put(("step3_progress", (frac, msg, log_line)))

            try:
                res = run_rom_rebuild_step(
                    rom_path,
                    ws,
                    patch_path=patch_path,
                    workers=workers,
                    resume=resume,
                    on_progress=_on_prog,
                    is_cancelled=self.cancel_event.is_set,
                )
                self.ui_queue.put(("step3_done", res))
            except InterruptedError:
                self.ui_queue.put(("step3_cancelled", None))
            except Exception as exc:
                self.ui_queue.put(("step3_error", str(exc)))

        self.worker_thread = threading.Thread(target=_worker, daemon=True)
        self.worker_thread.start()

    # ------------------------------------------------------------------
    # Step 4: Select Optional HD Extra Pack (extra.lpk or extra/ folder)
    # ------------------------------------------------------------------
    def _build_step4_extra(self) -> None:
        ctk = self.ctk
        desc = (
            "您可以选择叠加本地自制的高清重绘资源包（包含高清背景、事件 CG 与高清 UI 贴图）。\n"
            "• 高清资源是完全可选的：如果某张图未提供高清版，游戏会自动无缝回退显示原版图片。\n"
            "• 支持两种格式：① 已打包的 extra.lpk 文件；② 本地 extra/ 高清图片文件夹。"
        )
        ctk.CTkLabel(
            self.card,
            text=desc,
            font=self._font(13),
            text_color=COLOR_MUTED,
            justify="left",
            anchor="w",
            wraplength=580,
        ).pack(fill="x", padx=20, pady=(18, 12))

        for val, label in (
            ("none", "不使用高清资源包（仅使用原版游戏画面，资源包体积更小）"),
            ("lpk", "选择本地高清扩展包 (.lpk，如 extra.lpk)"),
            ("dir", "选择本地高清重绘文件夹（extra/，仅包含 .png / .jpg 图片）"),
        ):
            ctk.CTkRadioButton(
                self.card,
                text=label,
                variable=self.extra_mode,
                value=val,
                font=self._font(13, "bold"),
                fg_color=COLOR_PRIMARY,
                command=self._on_extra_mode_changed,
            ).pack(anchor="w", padx=22, pady=6)

        row = ctk.CTkFrame(self.card, fg_color="transparent")
        row.pack(fill="x", padx=22, pady=8)

        self.extra_entry = ctk.CTkEntry(
            row,
            placeholder_text="未选择高清资源路径…",
            font=self._font(13),
            height=38,
        )
        self.extra_entry.pack(side="left", fill="x", expand=True, padx=(0, 8))
        if self.extra_result.source_path is not None:
            self.extra_entry.insert(0, str(self.extra_result.source_path))
        self.extra_entry.configure(state="readonly")

        self.pick_extra_btn = ctk.CTkButton(
            row,
            text="选择路径…",
            font=self._font(13, "bold"),
            width=130,
            height=38,
            fg_color=COLOR_ACCENT_BLUE,
            hover_color=COLOR_ACCENT_BLUE_HOVER,
            command=self._pick_extra_source,
        )
        self.pick_extra_btn.pack(side="right")

        self.step4_status_holder = ctk.CTkFrame(self.card, fg_color="transparent")
        self.step4_status_holder.pack(fill="x", padx=22, pady=10)

        # Export local extra/ folder to extra.lpk
        tool_row = ctk.CTkFrame(self.card, fg_color="transparent")
        tool_row.pack(fill="x", padx=22, pady=(8, 16))
        self.export_extra_lpk_btn = ctk.CTkButton(
            tool_row,
            text="导出 extra.lpk",
            font=self._font(12, "bold"),
            width=150,
            height=36,
            fg_color="#64748B",
            hover_color="#475569",
            command=self._export_extra_lpk,
        )
        self.export_extra_lpk_btn.pack(side="right")

        self._sync_extra_controls()

    def _on_extra_mode_changed(self) -> None:
        mode = self.extra_mode.get()
        if mode == "none":
            self.extra_result = validate_extra_input(None)
        elif self.extra_result.source_path is not None and (
            (mode == "lpk" and self.extra_result.source_path.is_file())
            or (mode == "dir" and self.extra_result.source_path.is_dir())
        ):
            self.extra_result = validate_extra_input(self.extra_result.source_path)
        else:
            prompt = "请选择 extra.lpk 文件。" if mode == "lpk" else "请选择本地 extra 高清重绘文件夹。"
            self.extra_result = ExtraValidationResult(ok=False, mode=mode, error=prompt)
        self._sync_extra_controls()
        self._refresh_nav_state()

    def _pick_extra_source(self) -> None:
        mode = self.extra_mode.get()
        if mode == "lpk":
            chosen = filedialog.askopenfilename(
                parent=self.root,
                title="选择高清扩展包 (extra.lpk)",
                filetypes=[("LovePlus 资源包", "*.lpk *.lpcontent"), ("所有文件", "*.*")],
            )
        elif mode == "dir":
            chosen = filedialog.askdirectory(parent=self.root, title="选择本地高清重绘文件夹 (extra/)")
        else:
            return
        if not chosen:
            return
        p = Path(chosen)
        self.extra_result = validate_extra_input(p)
        self.extra_entry.configure(state="normal")
        self.extra_entry.delete(0, "end")
        self.extra_entry.insert(0, str(p))
        self.extra_entry.configure(state="readonly")
        self._sync_extra_controls()
        self._refresh_nav_state()

    def _sync_extra_controls(self) -> None:
        mode = self.extra_mode.get()
        if mode == "none":
            self.pick_extra_btn.configure(state="disabled", text="无需选择")
        elif mode == "lpk":
            self.pick_extra_btn.configure(state="normal", text="选 extra.lpk…")
        else:
            self.pick_extra_btn.configure(state="normal", text="选高清文件夹…")

        for child in self.step4_status_holder.winfo_children():
            child.destroy()
        if self.extra_result.ok:
            kind = "info" if self.extra_result.mode == "none" else "ok"
            prefix = "ℹ " if self.extra_result.mode == "none" else "✓ "
            self._make_banner(self.step4_status_holder, prefix + self.extra_result.summary, kind).pack(fill="x")
        else:
            self._make_banner(self.step4_status_holder, "✕ " + self.extra_result.error, "error").pack(fill="x")

    def _export_extra_lpk(self) -> None:
        if self.is_busy:
            return
        src_dir: Path | None = None
        if self.extra_mode.get() == "dir" and self.extra_result.ok and self.extra_result.source_path is not None:
            src_dir = self.extra_result.source_path
        else:
            picked = filedialog.askdirectory(parent=self.root, title="选择要导出的本地 extra 图片文件夹")
            if not picked:
                return
            src_dir = Path(picked)

        save_to = filedialog.asksaveasfilename(
            parent=self.root,
            title="导出 extra.lpk",
            initialfile=self.contract.extra_pack_name,
            defaultextension=".lpk",
            filetypes=[("LovePlus 高清扩展包", "*.lpk")],
        )
        if not save_to:
            return

        self.is_busy = True
        self.export_extra_lpk_btn.configure(state="disabled", text="正在打包 extra.lpk…")
        self._refresh_nav_state()

        def _worker() -> None:
            try:
                manifest = create_extra_lpk(src_dir, Path(save_to))
                self.ui_queue.put(("extra_export_done", (Path(save_to), manifest)))
            except Exception as exc:
                self.ui_queue.put(("extra_export_error", str(exc)))

        threading.Thread(target=_worker, daemon=True).start()

    # ------------------------------------------------------------------
    # Step 5: Merge & Build Final LovePlus-resources-{version}.lpk
    # ------------------------------------------------------------------
    def _build_step5_pack(self) -> None:
        ctk = self.ctk
        ws = Path(self.workspace_var.get().strip() or _default_workspace_dir()).expanduser().resolve()
        target_lpk = ws / self.contract.full_pack_filename

        summary_card = ctk.CTkFrame(
            self.card,
            fg_color="#F8FAFC",
            corner_radius=10,
            border_width=1,
            border_color=COLOR_BORDER,
        )
        summary_card.pack(fill="x", padx=20, pady=(18, 12))

        extra_desc = (
            "未启用（纯原版资源）"
            if self.extra_result.mode == "none"
            else f"{self.extra_result.source_path.name}（共 {self.extra_result.image_count:,} 张高清图）"
            if self.extra_result.source_path
            else "未启用"
        )
        summary_lines = (
            f"目标资源包文件：{target_lpk}\n"
            f"配套资源包版本：v{self.contract.resource_version}（Android / iOS 通用）\n"
            f"原版资源目录：  {self.rom_dir_path}\n"
            f"高清扩展资源：  {extra_desc}"
        )
        ctk.CTkLabel(
            summary_card,
            text=summary_lines,
            font=self._font(13),
            text_color=COLOR_TEXT,
            justify="left",
            anchor="w",
            wraplength=535,
        ).pack(fill="x", padx=16, pady=12)

        self.del_rom_chk = ctk.CTkCheckBox(
            self.card,
            text="打包完成后删除中间 rom/ 文件夹以释放空间（默认保留，方便查看原图或自行高清重绘）",
            variable=self.delete_rom_var,
            font=self._font(13),
            fg_color=COLOR_PRIMARY,
            hover_color=COLOR_PRIMARY_HOVER,
        )
        self.del_rom_chk.pack(anchor="w", padx=22, pady=(4, 12))

        # Progress bar
        prog_box = ctk.CTkFrame(self.card, fg_color="transparent")
        prog_box.pack(fill="x", padx=20, pady=4)
        self.step5_stage_lbl = ctk.CTkLabel(
            prog_box,
            text=(
                f"✓ 已生成：{self.final_result.output_lpk.name} ({format_bytes(self.final_result.archive_bytes)})"
                if self.final_result
                else f"未开始：请点击下方「生成 {self.contract.full_pack_filename}」按钮开始打包"
            ),
            font=self._font(13, "bold"),
            text_color=COLOR_OK_TEXT if self.final_result else COLOR_TEXT,
            anchor="w",
        )
        self.step5_stage_lbl.pack(fill="x")

        self.step5_progress = ctk.CTkProgressBar(
            prog_box,
            height=16,
            corner_radius=8,
            progress_color=COLOR_PRIMARY if self.final_result else "#CBD5E1",
        )
        self.step5_progress.pack(fill="x", pady=(8, 4))
        self.step5_progress.set(1.0 if self.final_result else 0.0)

        self.step5_pct_lbl = ctk.CTkLabel(
            prog_box,
            text="100%" if self.final_result else "未开始 (0%)",
            font=self._font(12),
            text_color=COLOR_MUTED,
            anchor="e",
        )
        self.step5_pct_lbl.pack(fill="x")

        # Action buttons
        btn_row = ctk.CTkFrame(self.card, fg_color="transparent")
        btn_row.pack(fill="x", padx=20, pady=8)

        self.start_pack_btn = ctk.CTkButton(
            btn_row,
            text=f"生成 {self.contract.full_pack_filename}",
            font=self._font(14, "bold"),
            width=260,
            height=42,
            fg_color=COLOR_PRIMARY,
            hover_color=COLOR_PRIMARY_HOVER,
            command=self._start_step5_pack,
        )
        self.start_pack_btn.pack(side="left")

        self.cancel_pack_btn = ctk.CTkButton(
            btn_row,
            text="取消",
            font=self._font(13),
            width=90,
            height=42,
            fg_color="#E2E8F0",
            hover_color="#CBD5E1",
            text_color=COLOR_TEXT,
            state="disabled",
            command=self._request_cancel,
        )
        self.cancel_pack_btn.pack(side="left", padx=10)

        self.open_out_btn = ctk.CTkButton(
            btn_row,
            text="打开输出文件夹",
            font=self._font(13, "bold"),
            width=145,
            height=42,
            fg_color=COLOR_ACCENT_BLUE,
            hover_color=COLOR_ACCENT_BLUE_HOVER,
            state="normal" if (self.final_result and self.final_result.output_lpk.is_file()) else "disabled",
            command=lambda: reveal_in_file_manager(
                self.final_result.output_lpk if self.final_result else ws
            ),
        )
        self.open_out_btn.pack(side="right")

        # Phone transfer guide card
        guide_card = ctk.CTkFrame(
            self.card,
            fg_color=COLOR_INFO_BG,
            corner_radius=10,
            border_width=1,
            border_color=COLOR_INFO_BORDER,
        )
        guide_card.pack(fill="x", padx=20, pady=(14, 18))
        guide_text = (
            f"【如何将 {self.contract.full_pack_filename} 传到手机并导入游戏】\n\n"
            f"● Android 手机\n"
            f"1. 用 USB 数据线连接手机（文件传输 MTP 模式）或使用 LocalSend，将 {self.contract.full_pack_filename} 复制到手机 Download 目录。\n"
            f"2. 打开手机上的 LovePlus 游戏，点击「选择资源包」，选中该 .lpk 文件，等待自动校验与安装完成即可。\n\n"
            f"● iPhone / iPad (iOS)\n"
            f"1. 通过 AirDrop（隔空投送）、Mac 访达（Finder）或 Windows iTunes，将 {self.contract.full_pack_filename} 保存到系统「文件」App 的“我的 iPhone”中。\n"
            f"2. 启动游戏，点击「选择资源包」并在系统文件选择器中选中该 .lpk 文件。\n\n"
            f"※ 温馨提示：资源包无需手动解压；若文件超过 4 GB 请勿使用 FAT32 格式 U 盘中转；游戏导入成功并进入标题画面后，即可删除手机上的 .lpk 安装文件以节省空间。"
        )
        ctk.CTkLabel(
            guide_card,
            text=guide_text,
            font=self._font(12),
            text_color=COLOR_INFO_TEXT,
            justify="left",
            anchor="w",
            wraplength=535,
        ).pack(fill="x", padx=16, pady=14)

        legal_note = (
            f"【版权合规提醒】合并生成的 {self.contract.full_pack_filename} 内含原版 3DS 游戏提取素材，"
            f"仅供您个人合法自用与自有设备导入，严禁上传网盘、公开传播、对外分享或二次分发。"
        )
        self._make_banner(self.card, legal_note, "warn").pack(fill="x", padx=20, pady=(0, 18))

    def _start_step5_pack(self) -> None:
        if self.is_busy:
            return
        if not self.rom_dir_path or not self.rom_dir_path.is_dir():
            messagebox.showerror(
                "缺少 rom 目录",
                "未找到中间 rom/ 目录（如果上次打包已勾选删除 rom/，请返回第 3 步重新解包生成）。",
                parent=self.root,
            )
            return

        ws = Path(self.workspace_var.get().strip() or _default_workspace_dir()).expanduser().resolve()
        extra_src = self.extra_result.source_path if self.extra_result.mode in ("lpk", "dir") else None
        delete_rom = bool(self.delete_rom_var.get())

        self.is_busy = True
        self.cancel_event.clear()
        self.task_start_time = time.monotonic()
        self.start_pack_btn.configure(state="disabled", fg_color="#CBD5E1")
        self.del_rom_chk.configure(state="disabled")
        self.cancel_pack_btn.configure(state="normal")
        self.open_out_btn.configure(state="disabled")
        self.step5_progress.configure(progress_color=COLOR_PRIMARY)
        self.step5_progress.set(0.0)
        self.step5_pct_lbl.configure(text="0%  （已用时 00:00）")
        self.step5_stage_lbl.configure(text="正在启动打包与校验任务…", text_color=COLOR_TEXT)
        self._refresh_nav_state()

        def _worker() -> None:
            try:
                res = build_final_resource_lpk(
                    self.rom_dir_path,  # type: ignore[arg-type]
                    ws,
                    extra_source=extra_src,
                    delete_rom_after=delete_rom,
                    on_progress=lambda frac, msg: self.ui_queue.put(("step5_progress", (frac, msg))),
                    is_cancelled=self.cancel_event.is_set,
                )
                self.ui_queue.put(("step5_done", res))
            except InterruptedError:
                self.ui_queue.put(("step5_cancelled", None))
            except Exception as exc:
                self.ui_queue.put(("step5_error", str(exc)))

        self.worker_thread = threading.Thread(target=_worker, daemon=True)
        self.worker_thread.start()

    # ------------------------------------------------------------------
    # Thread-safe Queue Polling & Lifecycle
    # ------------------------------------------------------------------
    def _request_cancel(self) -> None:
        if self.is_busy:
            self.cancel_event.set()
            if self.current_step == 2 and hasattr(self, "step3_stage_lbl"):
                self.step3_stage_lbl.configure(text="正在安全暂停并保存当前断点进度，请稍候…")
            elif self.current_step == 4 and hasattr(self, "step5_stage_lbl"):
                self.step5_stage_lbl.configure(text="正在安全取消并清理临时文件，请稍候…")

    def _format_elapsed(self) -> str:
        secs = max(0, int(time.monotonic() - self.task_start_time))
        mins, rem = divmod(secs, 60)
        return f"{mins:02d}:{rem:02d}"

    def _poll_queue(self) -> None:
        try:
            while True:
                event, payload = self.ui_queue.get_nowait()
                self._handle_worker_event(event, payload)
        except queue.Empty:
            pass
        self.root.after(60, self._poll_queue)

    def _handle_worker_event(self, event: str, payload: Any) -> None:
        if event == "step3_progress":
            frac, msg, log_line = payload
            if self.current_step == 2:
                self.step3_progress.set(frac)
                self.step3_pct_lbl.configure(text=f"{int(frac * 100)}%  （已用时 {self._format_elapsed()}）")
                self.step3_stage_lbl.configure(text=msg, text_color=COLOR_TEXT)
                if log_line:
                    self._append_textbox(self.step3_log, f"[{self._format_elapsed()}] {log_line}")

        elif event == "step3_done":
            res: RomRebuildStepResult = payload
            self.is_busy = False
            self.rom_rebuild_done = True
            self.rom_dir_path = res.rom_dir
            self.rom_ckpt_status = RomCheckpointStatus(exists=False)
            self.rom_summary_text = (
                f"✓ rom/ 解包与校验全部完成！共 {res.file_count:,} 个文件（运行时索引 {res.rom_index_entries:,} 项），"
                f"总大小 {format_bytes(res.total_bytes)}，耗时 {self._format_elapsed()}。"
            )
            if self.current_step == 2:
                self.step3_progress.set(1.0)
                self.step3_pct_lbl.configure(text=f"100%  （总耗时 {self._format_elapsed()}）")
                self.step3_stage_lbl.configure(text=self.rom_summary_text, text_color=COLOR_OK_TEXT)
                self._append_textbox(self.step3_log, self.rom_summary_text)
                self.start_rebuild_btn.configure(state="normal", fg_color=COLOR_PRIMARY, text="重新解包并覆盖 rom/")
                self.pick_ws_btn.configure(state="normal")
                self.workers_menu.configure(state="normal")
                self.cancel_rebuild_btn.configure(state="disabled")
                self.reset_ckpt_btn.configure(state="disabled")
                self.open_rom_btn.configure(state="normal")
            self._refresh_nav_state()

        elif event == "step3_cancelled":
            self.is_busy = False
            self._probe_existing_rom_in_workspace()
            has_ckpt = self.rom_ckpt_status.exists and self.rom_ckpt_status.matches_inputs
            if self.current_step == 2:
                msg_c = (
                    self.rom_ckpt_status.summary
                    if has_ckpt
                    else "已暂停解包任务。"
                )
                self.step3_stage_lbl.configure(text=msg_c, text_color=COLOR_INFO_TEXT if has_ckpt else COLOR_MUTED)
                if has_ckpt:
                    self.step3_progress.configure(progress_color=COLOR_ACCENT_BLUE)
                    self.step3_progress.set(self.rom_ckpt_status.progress_fraction)
                    self.step3_pct_lbl.configure(text=f"已保存断点 ({int(self.rom_ckpt_status.progress_fraction * 100)}%)")
                self._append_textbox(self.step3_log, "任务已暂停，已完成进度已保存至断点缓存。")
                self.start_rebuild_btn.configure(
                    state="normal",
                    fg_color=COLOR_PRIMARY,
                    text="继续上次解包" if has_ckpt else "开始解包与重建",
                )
                self.pick_ws_btn.configure(state="normal")
                self.workers_menu.configure(state="normal")
                self.cancel_rebuild_btn.configure(state="disabled")
                self.reset_ckpt_btn.configure(state="normal" if self.rom_ckpt_status.exists else "disabled")
            self._refresh_nav_state()

        elif event == "step3_error":
            self.is_busy = False
            err_msg = str(payload)
            self._probe_existing_rom_in_workspace()
            has_ckpt = self.rom_ckpt_status.exists and self.rom_ckpt_status.matches_inputs
            if self.current_step == 2:
                hint = "（已完成进度已自动保存，排查后点击「继续上次解包」可接着执行）" if has_ckpt else ""
                self.step3_stage_lbl.configure(text=f"✕ 解包中断：{err_msg}{hint}", text_color=COLOR_ERR_TEXT)
                self._append_textbox(self.step3_log, f"[错误] {err_msg} {hint}")
                self.start_rebuild_btn.configure(
                    state="normal",
                    fg_color=COLOR_PRIMARY,
                    text="继续上次解包" if has_ckpt else "开始解包与重建",
                )
                self.pick_ws_btn.configure(state="normal")
                self.workers_menu.configure(state="normal")
                self.cancel_rebuild_btn.configure(state="disabled")
                self.reset_ckpt_btn.configure(state="normal" if self.rom_ckpt_status.exists else "disabled")
            self._refresh_nav_state()
            messagebox.showerror("解包与重建中断", f"{err_msg}\n\n{('已完成部分的断点进度已自动保留，无需从头重来。' if has_ckpt else '')}".strip(), parent=self.root)

        elif event == "extra_export_done":
            out_path, manifest = payload
            self.is_busy = False
            if self.current_step == 3 and hasattr(self, "export_extra_lpk_btn"):
                self.export_extra_lpk_btn.configure(state="normal", text="导出 extra.lpk")
            self._refresh_nav_state()
            messagebox.showinfo(
                "extra.lpk 导出成功",
                f"已导出扩展包：\n{out_path}\n\n"
                f"共包含 {len(manifest['files']):,} 张高清图片，大小 {format_bytes(out_path.stat().st_size)}。",
                parent=self.root,
            )
            reveal_in_file_manager(out_path)

        elif event == "extra_export_error":
            self.is_busy = False
            if self.current_step == 3 and hasattr(self, "export_extra_lpk_btn"):
                self.export_extra_lpk_btn.configure(state="normal", text="导出 extra.lpk")
            self._refresh_nav_state()
            messagebox.showerror("导出 extra.lpk 失败", str(payload), parent=self.root)

        elif event == "step5_progress":
            frac, msg = payload
            if self.current_step == 4:
                self.step5_progress.set(frac)
                self.step5_pct_lbl.configure(text=f"{int(frac * 100)}%  （已用时 {self._format_elapsed()}）")
                self.step5_stage_lbl.configure(text=msg, text_color=COLOR_TEXT)

        elif event == "step5_done":
            res5: FinalPackResult = payload
            self.is_busy = False
            self.final_result = res5
            if res5.rom_deleted:
                self.rom_rebuild_done = False
                self.rom_dir_path = None
                self.rom_summary_text = ""
            if self.current_step == 4:
                self.step5_progress.set(1.0)
                self.step5_pct_lbl.configure(text=f"100%  （总耗时 {self._format_elapsed()}）")
                done_msg = (
                    f"✓ 资源包生成完毕：{res5.output_lpk.name} "
                    f"（{format_bytes(res5.archive_bytes)}，共 {res5.file_count:,} 个文件）"
                )
                self.step5_stage_lbl.configure(text=done_msg, text_color=COLOR_OK_TEXT)
                self.start_pack_btn.configure(state="normal", fg_color=COLOR_PRIMARY)
                self.del_rom_chk.configure(state="normal")
                self.cancel_pack_btn.configure(state="disabled")
                self.open_out_btn.configure(state="normal")
            self._refresh_nav_state()
            messagebox.showinfo(
                "资源包生成成功",
                f"已成功生成最终游戏资源包：\n{res5.output_lpk}\n\n"
                f"• 资源包版本：v{res5.resource_version}\n"
                f"• 原版文件数：{res5.rom_file_count:,}\n"
                f"• 高清图片数：{res5.extra_file_count:,}\n"
                f"• 文件总大小：{format_bytes(res5.archive_bytes)}\n\n"
                f"现在可以按界面下方的指引将该 .lpk 文件传到手机并导入游戏了！",
                parent=self.root,
            )

        elif event == "step5_cancelled":
            self.is_busy = False
            if self.current_step == 4:
                self.step5_progress.configure(progress_color="#CBD5E1")
                self.step5_progress.set(0.0)
                self.step5_pct_lbl.configure(text="已取消")
                self.step5_stage_lbl.configure(text="已取消打包任务（未生成残缺文件）。", text_color=COLOR_MUTED)
                self.start_pack_btn.configure(state="normal", fg_color=COLOR_PRIMARY)
                self.del_rom_chk.configure(state="normal")
                self.cancel_pack_btn.configure(state="disabled")
            self._refresh_nav_state()

        elif event == "step5_error":
            self.is_busy = False
            err_msg = str(payload)
            if self.current_step == 4:
                self.step5_stage_lbl.configure(text=f"✕ 打包失败：{err_msg}", text_color=COLOR_ERR_TEXT)
                self.start_pack_btn.configure(state="normal", fg_color=COLOR_PRIMARY)
                self.del_rom_chk.configure(state="normal")
                self.cancel_pack_btn.configure(state="disabled")
            self._refresh_nav_state()
            messagebox.showerror("生成资源包失败", err_msg, parent=self.root)

    def _open_upgrade_lpk_dialog(self) -> None:
        if self.is_busy:
            return
        LpkUpgradeToolDialog(self)

    def _open_patch_lpk_dialog(self) -> None:
        if self.is_busy:
            return
        PatchLpkToolDialog(self)

    def _open_extra_lpk_dialog(self) -> None:
        if self.is_busy:
            return
        ExtraLpkToolDialog(self)

    def _open_full_lpk_dialog(self) -> None:
        if self.is_busy:
            return
        FullResourceLpkToolDialog(self)

    def _on_close(self) -> None:
        if self.is_busy:
            if not messagebox.askyesno(
                "任务运行中",
                "当前正在执行解包或打包任务，强行关闭将中断进度。确定要退出吗？",
                parent=self.root,
            ):
                return
            self.cancel_event.set()
        self.root.destroy()

    def run(self) -> None:
        self.root.mainloop()


class _BaseLpkToolDialog:
    """Reusable modal dialog scaffold for standalone .lpk pack/unpack utilities."""

    DIALOG_TITLE = "工具"
    HEADER_TITLE = "工具"
    HEADER_DESC = ""
    PACK_LABEL = "打包 → .lpk"
    UNPACK_LABEL = "解包 → 文件夹"

    def __init__(self, app: ResourceBuilderWizardApp) -> None:
        self.app = app
        self.ctk = app.ctk
        self.contract = app.contract

        self.win = self.ctk.CTkToplevel(app.root)
        self.win.title(self.DIALOG_TITLE)
        self.win.geometry("740x640")
        self.win.minsize(680, 580)
        self.win.configure(fg_color=COLOR_BG)
        self.win.transient(app.root)

        self.mode_var = tk.StringVar(value="pack")
        self.input_var = tk.StringVar(value="")
        self.output_var = tk.StringVar(value="")

        self.ui_queue: queue.Queue[tuple[str, Any]] = queue.Queue()
        self.cancel_event = threading.Event()
        self.worker_thread: threading.Thread | None = None
        self.is_busy = False
        self.task_start_time = 0.0
        self.last_output_path: Path | None = None
        self.validation_ok = False
        self._closed = False

        self._build_ui()
        self._center_on_parent()
        self.win.protocol("WM_DELETE_WINDOW", self._on_close)
        try:
            self.win.grab_set()
            self.win.focus_force()
        except Exception:
            pass
        self._apply_mode_labels()
        self.win.after(60, self._poll_queue)

    def _font(self, size: int = 13, weight: str = "normal"):
        return self.app._font(size, weight)

    def _center_on_parent(self) -> None:
        try:
            self.app.root.update_idletasks()
            self.win.update_idletasks()
            pw = self.app.root.winfo_width()
            ph = self.app.root.winfo_height()
            px = self.app.root.winfo_x()
            py = self.app.root.winfo_y()
            w, h = 740, 640
            x = max(20, px + (pw - w) // 2)
            y = max(20, py + (ph - h) // 2)
            self.win.geometry(f"{w}x{h}+{x}+{y}")
        except Exception:
            pass

    def _build_ui(self) -> None:
        ctk = self.ctk
        outer = ctk.CTkFrame(self.win, fg_color="transparent")
        outer.pack(fill="both", expand=True, padx=22, pady=18)

        ctk.CTkLabel(
            outer,
            text=self.HEADER_TITLE,
            font=self._font(18, "bold"),
            text_color=COLOR_TEXT,
            anchor="w",
        ).pack(fill="x")

        if self.HEADER_DESC:
            ctk.CTkLabel(
                outer,
                text=self.HEADER_DESC,
                font=self._font(12),
                text_color=COLOR_MUTED,
                anchor="w",
                justify="left",
                wraplength=680,
            ).pack(fill="x", pady=(4, 12))

        self.mode_seg = ctk.CTkSegmentedButton(
            outer,
            values=[self.PACK_LABEL, self.UNPACK_LABEL],
            font=self._font(13, "bold"),
            selected_color=COLOR_PRIMARY,
            selected_hover_color=COLOR_PRIMARY_HOVER,
            unselected_color="#E2E8F0",
            unselected_hover_color="#CBD5E1",
            text_color=COLOR_TEXT,
            command=self._on_mode_switch,
        )
        self.mode_seg.set(self.PACK_LABEL)
        self.mode_seg.pack(fill="x", pady=(0, 12))

        card = ctk.CTkFrame(
            outer,
            fg_color=COLOR_CARD,
            corner_radius=10,
            border_width=1,
            border_color=COLOR_BORDER,
        )
        card.pack(fill="both", expand=True)

        body = ctk.CTkFrame(card, fg_color="transparent")
        body.pack(fill="both", expand=True, padx=18, pady=16)

        # Input row
        self.input_title_lbl = ctk.CTkLabel(
            body,
            text="源路径：",
            font=self._font(13, "bold"),
            text_color=COLOR_TEXT,
            anchor="w",
        )
        self.input_title_lbl.pack(fill="x")

        in_row = ctk.CTkFrame(body, fg_color="transparent")
        in_row.pack(fill="x", pady=(4, 10))
        in_row.grid_columnconfigure(0, weight=1)

        self.input_entry = ctk.CTkEntry(
            in_row,
            textvariable=self.input_var,
            font=self._font(12),
            height=34,
            state="readonly",
        )
        self.input_entry.grid(row=0, column=0, sticky="ew", padx=(0, 8))

        self.input_btn = ctk.CTkButton(
            in_row,
            text="浏览…",
            font=self._font(12, "bold"),
            width=128,
            height=34,
            fg_color=COLOR_ACCENT_BLUE,
            hover_color=COLOR_ACCENT_BLUE_HOVER,
            command=self._on_pick_input,
        )
        self.input_btn.grid(row=0, column=1)

        # Output row
        self.output_title_lbl = ctk.CTkLabel(
            body,
            text="目标路径：",
            font=self._font(13, "bold"),
            text_color=COLOR_TEXT,
            anchor="w",
        )
        self.output_title_lbl.pack(fill="x")

        out_row = ctk.CTkFrame(body, fg_color="transparent")
        out_row.pack(fill="x", pady=(4, 10))
        out_row.grid_columnconfigure(0, weight=1)

        self.output_entry = ctk.CTkEntry(
            out_row,
            textvariable=self.output_var,
            font=self._font(12),
            height=34,
            state="readonly",
        )
        self.output_entry.grid(row=0, column=0, sticky="ew", padx=(0, 8))

        self.output_btn = ctk.CTkButton(
            out_row,
            text="选择位置…",
            font=self._font(12),
            width=128,
            height=34,
            fg_color="#E2E8F0",
            hover_color="#CBD5E1",
            text_color=COLOR_TEXT,
            command=self._on_pick_output,
        )
        self.output_btn.grid(row=0, column=1)

        # Pin bottom footer (action buttons + progress bar) FIRST so they are never clipped
        bottom_area = ctk.CTkFrame(body, fg_color="transparent")
        bottom_area.pack(side="bottom", fill="x", pady=(10, 0))

        self.stage_lbl = ctk.CTkLabel(
            bottom_area,
            text="请先选择源路径与目标路径",
            font=self._font(12),
            text_color=COLOR_MUTED,
            anchor="w",
        )
        self.stage_lbl.pack(fill="x")

        self.progress = ctk.CTkProgressBar(
            bottom_area,
            height=12,
            corner_radius=6,
            fg_color="#CBD5E1",
            progress_color="#CBD5E1",
        )
        self.progress.set(0.0)
        self.progress.pack(fill="x", pady=(6, 4))

        self.pct_lbl = ctk.CTkLabel(
            bottom_area,
            text="未开始 (0%)",
            font=self._font(11),
            text_color=COLOR_MUTED,
            anchor="e",
        )
        self.pct_lbl.pack(fill="x")

        btn_row = ctk.CTkFrame(bottom_area, fg_color="transparent")
        btn_row.pack(fill="x", pady=(10, 0))

        self.run_btn = ctk.CTkButton(
            btn_row,
            text="开始执行",
            font=self._font(13, "bold"),
            height=38,
            width=175,
            corner_radius=8,
            fg_color=COLOR_PRIMARY,
            hover_color=COLOR_PRIMARY_HOVER,
            state="disabled",
            command=self._on_start,
        )
        self.run_btn.pack(side="left")

        self.cancel_btn = ctk.CTkButton(
            btn_row,
            text="取消",
            font=self._font(13),
            height=38,
            width=84,
            corner_radius=8,
            fg_color="#E2E8F0",
            hover_color="#CBD5E1",
            text_color=COLOR_TEXT,
            state="disabled",
            command=self._on_cancel,
        )
        self.cancel_btn.pack(side="left", padx=(10, 0))

        self.open_btn = ctk.CTkButton(
            btn_row,
            text="打开输出位置",
            font=self._font(12),
            height=38,
            width=126,
            corner_radius=8,
            fg_color=COLOR_ACCENT_BLUE,
            hover_color=COLOR_ACCENT_BLUE_HOVER,
            state="disabled",
            command=self._on_open_output,
        )
        self.open_btn.pack(side="right")

        # Validation / diagnostic box fills only the remaining middle area
        self.status_box = ctk.CTkTextbox(
            body,
            height=110,
            font=self._font(12),
            fg_color=COLOR_INFO_BG,
            border_width=1,
            border_color=COLOR_INFO_BORDER,
            text_color=COLOR_INFO_TEXT,
            corner_radius=8,
            wrap="word",
        )
        self.status_box.pack(fill="both", expand=True, pady=(2, 4))
        self.status_box.configure(state="disabled")

    def _set_status_box(self, text: str, kind: str = "info") -> None:
        bg, border, fg = {
            "ok": (COLOR_OK_BG, COLOR_OK_BORDER, COLOR_OK_TEXT),
            "error": (COLOR_ERR_BG, COLOR_ERR_BORDER, COLOR_ERR_TEXT),
            "info": (COLOR_INFO_BG, COLOR_INFO_BORDER, COLOR_INFO_TEXT),
        }[kind]
        self.status_box.configure(state="normal", fg_color=bg, border_color=border, text_color=fg)
        self.status_box.delete("1.0", "end")
        self.status_box.insert("1.0", text)
        self.status_box.configure(state="disabled")

    def _on_mode_switch(self, label: str) -> None:
        if self.is_busy:
            self.mode_seg.set(self.PACK_LABEL if self.mode_var.get() == "pack" else self.UNPACK_LABEL)
            return
        self.mode_var.set("pack" if label == self.PACK_LABEL else "unpack")
        self.input_var.set("")
        self.output_var.set("")
        self.validation_ok = False
        self.last_output_path = None
        self.progress.configure(progress_color="#CBD5E1")
        self.progress.set(0.0)
        self.pct_lbl.configure(text="未开始 (0%)")
        self.open_btn.configure(state="disabled")
        self._apply_mode_labels()
        self._refresh_run_button()

    def _refresh_run_button(self) -> None:
        can_run = (not self.is_busy) and self.validation_ok and bool(self.input_var.get().strip()) and bool(self.output_var.get().strip())
        self.run_btn.configure(state="normal" if can_run else "disabled")

    def _apply_mode_labels(self) -> None:
        raise NotImplementedError

    def _on_pick_input(self) -> None:
        raise NotImplementedError

    def _on_pick_output(self) -> None:
        raise NotImplementedError

    def _run_task(self, mode: str, src: Path, dst: Path) -> tuple[Path, str]:
        raise NotImplementedError

    def _on_start(self) -> None:
        if self.is_busy or not self.validation_ok:
            return
        src = Path(self.input_var.get().strip())
        dst = Path(self.output_var.get().strip())
        mode = self.mode_var.get()

        self.is_busy = True
        self.cancel_event.clear()
        self.task_start_time = time.monotonic()
        self.mode_seg.configure(state="disabled")
        self.input_btn.configure(state="disabled")
        self.output_btn.configure(state="disabled")
        self.run_btn.configure(state="disabled")
        self.cancel_btn.configure(state="normal")
        self.open_btn.configure(state="disabled")
        self.progress.configure(progress_color=COLOR_PRIMARY)
        self.progress.set(0.01)
        self.pct_lbl.configure(text="0%  （已用时 00:00）")
        self.stage_lbl.configure(text="正在初始化任务…", text_color=COLOR_TEXT)

        def worker() -> None:
            try:
                out_p, done_summary = self._run_task(mode, src, dst)
                self.ui_queue.put(("done", (out_p, done_summary)))
            except InterruptedError:
                self.ui_queue.put(("cancelled", None))
            except Exception as exc:
                self.ui_queue.put(("error", str(exc)))

        self.worker_thread = threading.Thread(target=worker, daemon=True)
        self.worker_thread.start()

    def _on_cancel(self) -> None:
        if self.is_busy:
            self.cancel_event.set()
            self.cancel_btn.configure(state="disabled")
            self.stage_lbl.configure(text="正在取消，请稍候…", text_color=COLOR_MUTED)

    def _on_open_output(self) -> None:
        if self.last_output_path is not None:
            reveal_in_file_manager(self.last_output_path)

    def _format_elapsed(self) -> str:
        secs = max(0, int(time.monotonic() - self.task_start_time))
        mins, rem = divmod(secs, 60)
        return f"{mins:02d}:{rem:02d}"

    def _poll_queue(self) -> None:
        if self._closed:
            return
        try:
            while True:
                event, payload = self.ui_queue.get_nowait()
                self._handle_event(event, payload)
        except queue.Empty:
            pass
        if not self._closed:
            self.win.after(60, self._poll_queue)

    def _restore_idle_controls(self) -> None:
        self.is_busy = False
        self.mode_seg.configure(state="normal")
        self.input_btn.configure(state="normal")
        self.output_btn.configure(state="normal")
        self.cancel_btn.configure(state="disabled")
        self._refresh_run_button()

    def _handle_event(self, event: str, payload: Any) -> None:
        if event == "progress":
            frac, msg = payload
            self.progress.set(frac)
            self.pct_lbl.configure(text=f"{int(frac * 100)}%  （已用时 {self._format_elapsed()}）")
            self.stage_lbl.configure(text=msg, text_color=COLOR_TEXT)
        elif event == "done":
            out_p, summary = payload
            self._restore_idle_controls()
            self.last_output_path = out_p
            self.progress.set(1.0)
            self.pct_lbl.configure(text=f"100%  （总耗时 {self._format_elapsed()}）")
            self.stage_lbl.configure(text="✓ 操作已完成", text_color=COLOR_OK_TEXT)
            self.open_btn.configure(state="normal")
            self._set_status_box(summary, "ok")
            messagebox.showinfo(self.HEADER_TITLE, summary, parent=self.win)
        elif event == "cancelled":
            self._restore_idle_controls()
            self.progress.configure(progress_color="#CBD5E1")
            self.progress.set(0.0)
            self.pct_lbl.configure(text="已取消")
            self.stage_lbl.configure(text="已取消当前操作。", text_color=COLOR_MUTED)
        elif event == "error":
            err_msg = str(payload)
            self._restore_idle_controls()
            self.stage_lbl.configure(text="✕ 操作失败", text_color=COLOR_ERR_TEXT)
            self._set_status_box(err_msg, "error")
            messagebox.showerror(f"{self.HEADER_TITLE} - 失败", err_msg, parent=self.win)

    def _on_close(self) -> None:
        if self.is_busy:
            if not messagebox.askyesno(
                "任务运行中",
                "当前打包/解包任务正在进行中，确定要取消并关闭此窗口吗？",
                parent=self.win,
            ):
                return
            self.cancel_event.set()
        self._closed = True
        try:
            self.win.grab_release()
        except Exception:
            pass
        self.win.destroy()


class ExtraLpkToolDialog(_BaseLpkToolDialog):
    """Modal utility dialog for packing a local extra/ folder into extra.lpk and unpacking extra.lpk."""

    DIALOG_TITLE = "extra.lpk 打包 / 解包"
    HEADER_TITLE = "extra.lpk 高清扩展包工具"
    HEADER_DESC = "直接将本地 extra 高清重绘图片文件夹打包为 extra.lpk 以便归档与合并，或将已有的 extra.lpk 解包还原为文件夹。"
    PACK_LABEL = "打包 extra 文件夹 → extra.lpk"
    UNPACK_LABEL = "解包 extra.lpk → 文件夹"

    def _apply_mode_labels(self) -> None:
        if self.mode_var.get() == "pack":
            self.input_title_lbl.configure(text="待打包的本地 extra 高清图片文件夹：")
            self.input_btn.configure(text="选择文件夹…")
            self.output_title_lbl.configure(text="输出 extra.lpk 文件路径：")
            self.output_btn.configure(text="另存为…")
            self.run_btn.configure(text="开始打包 extra.lpk")
            self.stage_lbl.configure(text="请选择仅包含 .png / .jpg 图片的 extra 文件夹", text_color=COLOR_MUTED)
            self._set_status_box(
                "提示：extra 文件夹仅允许包含 .png / .jpg 图片（例如 HighDefinition/Backgrounds、EventSprites、UI）。\n"
                "※ 版权声明：打包生成的 extra.lpk 仅供个人本地备份与自用，请勿包含原版游戏提取素材，严禁公开传播或分发。",
                "info",
            )
        else:
            self.input_title_lbl.configure(text="待解包的 extra.lpk 文件：")
            self.input_btn.configure(text="选择 .lpk…")
            self.output_title_lbl.configure(text="解包输出文件夹：")
            self.output_btn.configure(text="选择目录…")
            self.run_btn.configure(text="开始解包到文件夹")
            self.stage_lbl.configure(text="请选择需要解包的 extra.lpk 文件", text_color=COLOR_MUTED)
            self._set_status_box("提示：解包后将按原目录结构还原所有高清图片，方便查看或二次重绘。", "info")

    def _on_pick_input(self) -> None:
        if self.mode_var.get() == "pack":
            picked = filedialog.askdirectory(title="选择本地 extra 高清图片文件夹", parent=self.win)
            if not picked:
                return
            src = Path(picked)
            self.input_var.set(str(src))
            res = validate_extra_input(src)
            if res.ok and res.mode == "dir":
                self.validation_ok = True
                self._set_status_box(f"✓ {res.summary}", "ok")
                self.stage_lbl.configure(text="校验通过，点击下方按钮即可打包", text_color=COLOR_OK_TEXT)
                if not self.output_var.get().strip():
                    self.output_var.set(str(src.parent / self.contract.extra_pack_name))
            else:
                self.validation_ok = False
                self._set_status_box(f"✕ {res.error}", "error")
                self.stage_lbl.configure(text="目录校验未通过，请修正后重试", text_color=COLOR_ERR_TEXT)
        else:
            picked = filedialog.askopenfilename(
                title="选择 extra.lpk 高清扩展包",
                filetypes=[("LovePlus 扩展包", "*.lpk *.lpcontent"), ("所有文件", "*.*")],
                parent=self.win,
            )
            if not picked:
                return
            src = Path(picked)
            self.input_var.set(str(src))
            res = validate_extra_input(src, verify_hashes=False)
            if res.ok and res.mode == "lpk":
                self.validation_ok = True
                self._set_status_box(f"✓ {res.summary}", "ok")
                self.stage_lbl.configure(text="校验通过，点击下方按钮即可解包还原", text_color=COLOR_OK_TEXT)
                if not self.output_var.get().strip():
                    self.output_var.set(str(src.parent / f"{src.stem}_unpacked"))
            else:
                self.validation_ok = False
                self._set_status_box(f"✕ {res.error}", "error")
                self.stage_lbl.configure(text="扩展包校验未通过", text_color=COLOR_ERR_TEXT)
        self._refresh_run_button()

    def _on_pick_output(self) -> None:
        if self.mode_var.get() == "pack":
            initial_dir = str(Path(self.input_var.get()).parent) if self.input_var.get().strip() else str(Path.home())
            picked = filedialog.asksaveasfilename(
                title="保存 extra.lpk 文件",
                initialdir=initial_dir,
                initialfile=self.contract.extra_pack_name,
                defaultextension=".lpk",
                filetypes=[("LovePlus 高清扩展包", "*.lpk")],
                parent=self.win,
            )
            if picked:
                self.output_var.set(picked)
        else:
            picked = filedialog.askdirectory(title="选择解包输出文件夹", parent=self.win)
            if picked:
                self.output_var.set(picked)
        self._refresh_run_button()

    def _run_task(self, mode: str, src: Path, dst: Path) -> tuple[Path, str]:
        if mode == "pack":
            manifest = create_extra_lpk(
                src,
                dst,
                on_progress=lambda frac, msg: self.ui_queue.put(("progress", (frac, msg))),
                is_cancelled=self.cancel_event.is_set,
            )
            final_p = dst if dst.suffix.lower() == ".lpk" else dst.with_suffix(".lpk")
            return (
                final_p,
                f"✓ extra.lpk 打包完成！\n输出文件：{final_p}\n共包含 {len(manifest['files']):,} 张高清图片，压缩包大小 {format_bytes(final_p.stat().st_size)}。",
            )
        res = unpack_extra_lpk(
            src,
            dst,
            on_progress=lambda frac, msg: self.ui_queue.put(("progress", (frac, msg))),
            is_cancelled=self.cancel_event.is_set,
        )
        return (
            res.output_dir,
            f"✓ extra.lpk 解包完成！\n输出目录：{res.output_dir}\n共还原 {res.file_count:,} 张高清图片（总大小 {format_bytes(res.total_bytes)}）。",
        )


class FullResourceLpkToolDialog(_BaseLpkToolDialog):
    """Modal utility dialog for unpacking LovePlus-resources.lpk and repacking resource/ folders with structural checks."""

    DIALOG_TITLE = "LovePlus-resources.lpk 打包 / 解包"
    HEADER_TITLE = "完整资源包 (.lpk) 打包 / 解包工具"
    HEADER_DESC = (
        "支持将 LovePlus-resources-*.lpk 解包还原为 resource 文件夹，或直接将已有 resource 文件夹打包为 .lpk。\n"
        "打包时仅核对文件是否丢失及文件头/JSON 格式是否正常（不做旧 MD5 校验，无需从原版 ROM 重建转换），发现异常直接报错。\n"
        "※ 版权声明：完整资源包内含本人自备正版 3DS 镜像提取的原版素材，仅限个人备份与离线游玩自用，严禁公开传播或分发。"
    )
    PACK_LABEL = "打包资源目录 → .lpk"
    UNPACK_LABEL = "解包 .lpk → 资源目录"

    def _apply_mode_labels(self) -> None:
        if self.mode_var.get() == "pack":
            self.input_title_lbl.configure(text="待打包的资源目录（包含 rom/ 及可选 extra/，或直接选择 rom/）：")
            self.input_btn.configure(text="选择目录…")
            self.output_title_lbl.configure(text=f"输出 .lpk 文件路径（默认 {self.contract.full_pack_filename}）：")
            self.output_btn.configure(text="另存为…")
            self.run_btn.configure(text="检查并打包 .lpk")
            self.stage_lbl.configure(text="请选择待打包的 resource 目录", text_color=COLOR_MUTED)
            self._set_status_box(
                "提示：打包前会自动检查 rom/ 索引完整性、缺失文件、LPAR/LPAP/OGG/SF2/JSON/图片文件头格式，以及 extra/ 规范；不做旧 MD5 校验。",
                "info",
            )
        else:
            self.input_title_lbl.configure(text="待解包的完整资源包 (.lpk / .lpcontent)：")
            self.input_btn.configure(text="选择 .lpk…")
            self.output_title_lbl.configure(text="解包还原目标目录：")
            self.output_btn.configure(text="选择目录…")
            self.run_btn.configure(text="开始解包还原")
            self.stage_lbl.configure(text="请选择需要还原为文件夹的完整 .lpk 资源包", text_color=COLOR_MUTED)
            self._set_status_box(
                "提示：解包后将在目标目录还原完整的 rom/（及可选 extra/）文件夹，可直接查看、替换素材并重新打包回 .lpk。",
                "info",
            )

    def _on_pick_input(self) -> None:
        if self.mode_var.get() == "pack":
            picked = filedialog.askdirectory(title="选择要打包的 resource（或 rom）文件夹", parent=self.win)
            if not picked:
                return
            src = Path(picked)
            self.input_var.set(str(src))
            self.stage_lbl.configure(text="正在检查目录文件完整性与格式…", text_color=COLOR_MUTED)
            self.win.update_idletasks()
            res = validate_resource_folder_for_pack(src)
            if res.ok:
                self.validation_ok = True
                self._set_status_box(f"✓ {res.summary}", "ok")
                self.stage_lbl.configure(text="结构与格式检查通过，点击下方按钮即可打包", text_color=COLOR_OK_TEXT)
                if not self.output_var.get().strip():
                    self.output_var.set(str(src.parent / self.contract.full_pack_filename))
            else:
                self.validation_ok = False
                self._set_status_box(f"✕ {res.error}", "error")
                self.stage_lbl.configure(text="目录检查未通过，请根据上方提示修复缺失或损坏的文件", text_color=COLOR_ERR_TEXT)
        else:
            picked = filedialog.askopenfilename(
                title="选择完整资源包 (.lpk / .lpcontent)",
                filetypes=[("LovePlus 资源包", "*.lpk *.lpcontent"), ("所有文件", "*.*")],
                parent=self.win,
            )
            if not picked:
                return
            src = Path(picked)
            self.input_var.set(str(src))
            res = validate_full_lpk(src)
            if res.ok:
                self.validation_ok = True
                self._set_status_box(f"✓ {res.summary}", "ok")
                self.stage_lbl.configure(text="校验通过，点击下方按钮即可解包还原", text_color=COLOR_OK_TEXT)
                if not self.output_var.get().strip():
                    self.output_var.set(str(src.parent / f"{src.stem}_unpacked"))
            else:
                self.validation_ok = False
                self._set_status_box(f"✕ {res.error}", "error")
                self.stage_lbl.configure(text="资源包校验未通过", text_color=COLOR_ERR_TEXT)
        self._refresh_run_button()

    def _on_pick_output(self) -> None:
        if self.mode_var.get() == "pack":
            initial_dir = str(Path(self.input_var.get()).parent) if self.input_var.get().strip() else str(Path.home())
            picked = filedialog.asksaveasfilename(
                title=f"保存 {self.contract.full_pack_filename}",
                initialdir=initial_dir,
                initialfile=self.contract.full_pack_filename,
                defaultextension=".lpk",
                filetypes=[("LovePlus 完整资源包", "*.lpk")],
                parent=self.win,
            )
            if picked:
                self.output_var.set(picked)
        else:
            picked = filedialog.askdirectory(title="选择解包还原目录", parent=self.win)
            if picked:
                self.output_var.set(picked)
        self._refresh_run_button()

    def _run_task(self, mode: str, src: Path, dst: Path) -> tuple[Path, str]:
        if mode == "pack":
            res = pack_resource_folder_to_lpk(
                src,
                dst,
                on_progress=lambda frac, msg: self.ui_queue.put(("progress", (frac, msg))),
                is_cancelled=self.cancel_event.is_set,
            )
            return (
                res.output_lpk,
                f"✓ 完整资源包打包完成！\n"
                f"输出文件：{res.output_lpk}\n"
                f"• 资源包版本：v{res.resource_version}\n"
                f"• 文件数量：{res.file_count:,}（rom {res.rom_file_count:,} + extra {res.extra_file_count:,}）\n"
                f"• 压缩包大小：{format_bytes(res.archive_bytes)}",
            )
        res = unpack_full_resource_lpk(
            src,
            dst,
            on_progress=lambda frac, msg: self.ui_queue.put(("progress", (frac, msg))),
            is_cancelled=self.cancel_event.is_set,
        )
        return (
            res.output_dir,
            f"✓ 完整资源包解包还原完成！\n"
            f"输出目录：{res.output_dir}\n"
            f"• 资源包版本：v{res.resource_version}\n"
            f"• 共还原 {res.file_count:,} 个文件（总大小 {format_bytes(res.total_bytes)}）",
        )


class LpkUpgradeToolDialog:
    """Modal utility dialog: upgrade an existing `.lpk` with a new Chinese patch and/or `rom`/`extra` folder/ZIP."""

    def __init__(self, app: ResourceBuilderWizardApp) -> None:
        self.app = app
        self.ctk = app.ctk
        self.contract = app.contract

        self.win = self.ctk.CTkToplevel(app.root)
        self.win.title("升级已有 .lpk（叠加新汉化 / 新增覆盖资源 → 合成新完整包）")
        self.win.geometry("780x740")
        self.win.minsize(720, 720)
        self.win.configure(fg_color=COLOR_BG)
        self.win.transient(app.root)

        init_rom = str(app.rom_result.rom_path) if (app.rom_result and app.rom_result.ok) else ""
        self.base_lpk_var = tk.StringVar(value="")
        self.base_has_raw_tail = True
        self.base_resource_ver = ""
        self.upgrade_v11_var = tk.BooleanVar(value=False)
        self.override_var = tk.StringVar(value="")
        self.new_patch_var = tk.StringVar(value="")
        self.rom_var = tk.StringVar(value=init_rom)
        self.version_var = tk.StringVar(value=bump_patch_version(self.contract.resource_version))
        default_out = str(
            _default_workspace_dir()
            / self.contract.full_pack_template.format(version=self.version_var.get())
        )
        self.output_var = tk.StringVar(value=default_out)

        self.ui_queue: queue.Queue[tuple[str, Any]] = queue.Queue()
        self.cancel_event = threading.Event()
        self.worker_thread: threading.Thread | None = None
        self.is_busy = False
        self.task_start_time = 0.0
        self.last_output_path: Path | None = None
        self._closed = False

        self._build_ui()
        self._center_on_parent()
        self.win.protocol("WM_DELETE_WINDOW", self._on_close)
        try:
            self.win.grab_set()
            self.win.focus_force()
        except Exception:
            pass
        self._refresh_run_button()
        self.win.after(60, self._poll_queue)

    def _font(self, size: int = 13, weight: str = "normal"):
        return self.app._font(size, weight)

    def _center_on_parent(self) -> None:
        try:
            self.app.root.update_idletasks()
            self.win.update_idletasks()
            pw, ph = self.app.root.winfo_width(), self.app.root.winfo_height()
            px, py = self.app.root.winfo_x(), self.app.root.winfo_y()
            w, h = 780, 775
            self.win.geometry(f"{w}x{h}+{max(20, px + (pw - w) // 2)}+{max(20, py + (ph - h) // 2)}")
        except Exception:
            pass

    def _build_ui(self) -> None:
        ctk = self.ctk
        outer = ctk.CTkFrame(self.win, fg_color="transparent")
        outer.pack(fill="both", expand=True, padx=22, pady=16)

        ctk.CTkLabel(
            outer,
            text="升级已有 .lpk 资源包（免重转语音，流式合成新版完整 .lpk）",
            font=self._font(18, "bold"),
            text_color=COLOR_TEXT,
            anchor="w",
        ).pack(fill="x")

        ctk.CTkLabel(
            outer,
            text=(
                "以您已有的完整 .lpk 为基础，叠加新的汉化补丁（可选）和/或 rom/extra 资源文件夹或 .zip（可选），"
                "无需将 4 GB 旧包解压落盘，也无需重新转码 9.2 万条语音，直接流式合成新版完整 .lpk。"
            ),
            font=self._font(12),
            text_color=COLOR_MUTED,
            anchor="w",
            justify="left",
            wraplength=720,
        ).pack(fill="x", pady=(4, 10))

        card = ctk.CTkFrame(
            outer, fg_color=COLOR_CARD, corner_radius=10, border_width=1, border_color=COLOR_BORDER,
        )
        card.pack(fill="both", expand=True)
        body = ctk.CTkFrame(card, fg_color="transparent")
        body.pack(fill="both", expand=True, padx=18, pady=14)

        # 1. Base .lpk
        ctk.CTkLabel(body, text="1. 已有基础完整资源包 (.lpk，必填)：", font=self._font(13, "bold"), text_color=COLOR_TEXT, anchor="w").pack(fill="x")
        r1 = ctk.CTkFrame(body, fg_color="transparent")
        r1.pack(fill="x", pady=(3, 5))
        r1.grid_columnconfigure(0, weight=1)
        ctk.CTkEntry(r1, textvariable=self.base_lpk_var, font=self._font(12), height=32, state="readonly").grid(row=0, column=0, sticky="ew", padx=(0, 8))
        self.base_btn = ctk.CTkButton(
            r1, text="选择旧 .lpk…", font=self._font(12, "bold"), width=132, height=32,
            fg_color=COLOR_ACCENT_BLUE, hover_color=COLOR_ACCENT_BLUE_HOVER, command=self._pick_base_lpk,
        )
        self.base_btn.grid(row=0, column=1)

        self.v11_chk = ctk.CTkCheckBox(
            body,
            text=f"从 3DS 镜像补齐 v{self.contract.resource_version} 全量兜底与小游戏缺失资源（将 1.0 .lpk 直接升为 1.1.0 .lpk，约 +10 秒）",
            variable=self.upgrade_v11_var,
            font=self._font(12, "bold"),
            text_color=COLOR_TEXT,
            fg_color=COLOR_PRIMARY,
            hover_color=COLOR_PRIMARY_HOVER,
            checkbox_width=18,
            checkbox_height=18,
            command=self._on_toggle_v11_upgrade,
        )
        self.v11_chk.pack(fill="x", pady=(0, 8))

        # 2. Optional rom/extra folder or .zip
        ctk.CTkLabel(
            body,
            text="2. 新增 / 覆盖资源（可选，rom/extra 目录结构的文件夹或 .zip）：",
            font=self._font(13, "bold"),
            text_color=COLOR_TEXT,
            anchor="w",
        ).pack(fill="x")
        r2 = ctk.CTkFrame(body, fg_color="transparent")
        r2.pack(fill="x", pady=(3, 8))
        r2.grid_columnconfigure(0, weight=1)
        ctk.CTkEntry(r2, textvariable=self.override_var, font=self._font(12), height=32, state="readonly").grid(row=0, column=0, sticky="ew", padx=(0, 6))
        self.ov_clear_btn = ctk.CTkButton(
            r2, text="清除", font=self._font(11), width=48, height=32,
            fg_color="#E2E8F0", hover_color="#CBD5E1", text_color=COLOR_TEXT, command=lambda: self._clear_var(self.override_var),
        )
        self.ov_clear_btn.grid(row=0, column=1, padx=(0, 5))
        self.ov_dir_btn = ctk.CTkButton(
            r2, text="选文件夹…", font=self._font(12), width=86, height=32,
            fg_color=COLOR_ACCENT_BLUE, hover_color=COLOR_ACCENT_BLUE_HOVER, command=self._pick_override_dir,
        )
        self.ov_dir_btn.grid(row=0, column=2, padx=(0, 5))
        self.ov_zip_btn = ctk.CTkButton(
            r2, text="选 .zip…", font=self._font(12), width=82, height=32,
            fg_color=COLOR_ACCENT_BLUE, hover_color=COLOR_ACCENT_BLUE_HOVER, command=self._pick_override_zip,
        )
        self.ov_zip_btn.grid(row=0, column=3)

        # 3. Optional new Chinese patch + original ROM
        ctk.CTkLabel(
            body,
            text="3. 新的汉化补丁（可选，如从 2.2.1 升至 2.2.2；若不换汉化请留空）：",
            font=self._font(13, "bold"),
            text_color=COLOR_TEXT,
            anchor="w",
        ).pack(fill="x")
        r3 = ctk.CTkFrame(body, fg_color="transparent")
        r3.pack(fill="x", pady=(3, 8))
        r3.grid_columnconfigure(0, weight=1)
        ctk.CTkEntry(r3, textvariable=self.new_patch_var, font=self._font(12), height=32, state="readonly").grid(row=0, column=0, sticky="ew", padx=(0, 6))
        self.patch_clear_btn = ctk.CTkButton(
            r3, text="清除", font=self._font(11), width=48, height=32,
            fg_color="#E2E8F0", hover_color="#CBD5E1", text_color=COLOR_TEXT, command=lambda: self._clear_var(self.new_patch_var),
        )
        self.patch_clear_btn.grid(row=0, column=1, padx=(0, 6))
        self.patch_btn = ctk.CTkButton(
            r3, text="选新汉化 ZIP…", font=self._font(12), width=132, height=32,
            fg_color=COLOR_ACCENT_BLUE, hover_color=COLOR_ACCENT_BLUE_HOVER, command=self._pick_new_patch,
        )
        self.patch_btn.grid(row=0, column=2)

        ctk.CTkLabel(
            body,
            text="4. 原版已解密 3DS 镜像（勾选「补齐 v1.1 缺失资源」或选择「新汉化补丁」时必填）：",
            font=self._font(12, "bold"),
            text_color=COLOR_MUTED,
            anchor="w",
        ).pack(fill="x")
        r4 = ctk.CTkFrame(body, fg_color="transparent")
        r4.pack(fill="x", pady=(3, 8))
        r4.grid_columnconfigure(0, weight=1)
        ctk.CTkEntry(r4, textvariable=self.rom_var, font=self._font(12), height=32, state="readonly").grid(row=0, column=0, sticky="ew", padx=(0, 6))
        self.rom_btn = ctk.CTkButton(
            r4, text="选择镜像…", font=self._font(12), width=132, height=32,
            fg_color="#64748B", hover_color="#475569", command=self._pick_rom,
        )
        self.rom_btn.grid(row=0, column=1)

        # 5. Version + Output .lpk
        r5 = ctk.CTkFrame(body, fg_color="transparent")
        r5.pack(fill="x", pady=(2, 8))
        r5.grid_columnconfigure(3, weight=1)
        ctk.CTkLabel(r5, text="新包版本号：", font=self._font(12, "bold"), text_color=COLOR_TEXT).grid(row=0, column=0, padx=(0, 6))
        self.ver_entry = ctk.CTkEntry(r5, textvariable=self.version_var, font=self._font(12), width=84, height=32)
        self.ver_entry.grid(row=0, column=1, padx=(0, 14))
        self.ver_entry.bind("<KeyRelease>", lambda _e: self._on_version_edited())
        ctk.CTkLabel(r5, text="输出新 .lpk：", font=self._font(12, "bold"), text_color=COLOR_TEXT).grid(row=0, column=2, padx=(0, 6))
        ctk.CTkEntry(r5, textvariable=self.output_var, font=self._font(12), height=32, state="readonly").grid(row=0, column=3, sticky="ew", padx=(0, 8))
        self.out_btn = ctk.CTkButton(
            r5, text="另存为…", font=self._font(12), width=96, height=32,
            fg_color="#E2E8F0", hover_color="#CBD5E1", text_color=COLOR_TEXT, command=self._pick_output,
        )
        self.out_btn.grid(row=0, column=4)

        bottom_area = ctk.CTkFrame(body, fg_color="transparent")
        bottom_area.pack(side="bottom", fill="x", pady=(8, 0))
        self.stage_lbl = ctk.CTkLabel(bottom_area, text="请选择基础 .lpk 及至少一项更新内容", font=self._font(12), text_color=COLOR_MUTED, anchor="w")
        self.stage_lbl.pack(fill="x")
        self.progress = ctk.CTkProgressBar(bottom_area, height=12, corner_radius=6, fg_color="#CBD5E1", progress_color="#CBD5E1")
        self.progress.set(0.0)
        self.progress.pack(fill="x", pady=(5, 3))
        self.pct_lbl = ctk.CTkLabel(bottom_area, text="未开始 (0%)", font=self._font(11), text_color=COLOR_MUTED, anchor="e")
        self.pct_lbl.pack(fill="x")

        btn_row = ctk.CTkFrame(bottom_area, fg_color="transparent")
        btn_row.pack(fill="x", pady=(8, 0))
        self.run_btn = ctk.CTkButton(
            btn_row, text="开始合成新版 .lpk", font=self._font(13, "bold"), height=38, width=200,
            corner_radius=8, fg_color=COLOR_PRIMARY, hover_color=COLOR_PRIMARY_HOVER, command=self._on_start,
        )
        self.run_btn.pack(side="left")
        self.cancel_btn = ctk.CTkButton(
            btn_row, text="取消", font=self._font(13), height=38, width=84,
            corner_radius=8, fg_color="#E2E8F0", hover_color="#CBD5E1", text_color=COLOR_TEXT, state="disabled", command=self._on_cancel,
        )
        self.cancel_btn.pack(side="left", padx=(10, 0))
        self.open_btn = ctk.CTkButton(
            btn_row, text="打开输出位置", font=self._font(12), height=38, width=126,
            corner_radius=8, fg_color=COLOR_ACCENT_BLUE, hover_color=COLOR_ACCENT_BLUE_HOVER, state="disabled", command=self._on_open_output,
        )
        self.open_btn.pack(side="right")

        self.status_box = ctk.CTkTextbox(
            body, height=84, font=self._font(12), fg_color=COLOR_INFO_BG,
            border_width=1, border_color=COLOR_INFO_BORDER, text_color=COLOR_INFO_TEXT, corner_radius=8, wrap="word",
        )
        self.status_box.pack(fill="both", expand=True, pady=(2, 2))
        self._set_status_box(
            "说明：\n"
            "• 选入旧版 1.0.0.lpk 后会自动勾选「补齐 v1.1 缺失资源」，选好第 4 项 3DS 镜像即可约 15 秒直升 1.1.0.lpk（免重转语音）；\n"
            "• 同时支持叠加第 3 项「新的汉化补丁」（约 +1 分钟）和/或第 2 项「rom/extra 文件夹或 .zip」，一步合成最终 .lpk！",
            "info",
        )

    def _set_status_box(self, text: str, kind: str = "info") -> None:
        bg, border, fg = {
            "ok": (COLOR_OK_BG, COLOR_OK_BORDER, COLOR_OK_TEXT),
            "error": (COLOR_ERR_BG, COLOR_ERR_BORDER, COLOR_ERR_TEXT),
            "info": (COLOR_INFO_BG, COLOR_INFO_BORDER, COLOR_INFO_TEXT),
        }[kind]
        self.status_box.configure(state="normal", fg_color=bg, border_color=border, text_color=fg)
        self.status_box.delete("1.0", "end")
        self.status_box.insert("1.0", text)
        self.status_box.configure(state="disabled")

    def _clear_var(self, var: tk.StringVar) -> None:
        if not self.is_busy:
            var.set("")
            self._refresh_run_button()

    def _on_version_edited(self) -> None:
        ver = self.version_var.get().strip()
        if ver and self.output_var.get().strip():
            cur_out = Path(self.output_var.get().strip())
            self.output_var.set(str(cur_out.parent / self.contract.full_pack_template.format(version=ver)))
        self._refresh_run_button()

    def _on_toggle_v11_upgrade(self) -> None:
        if self.base_lpk_var.get().strip() and self.base_resource_ver:
            if self.upgrade_v11_var.get() and (not self.base_has_raw_tail or self.base_resource_ver.startswith("1.0")):
                next_ver = self.contract.resource_version
            else:
                next_ver = bump_patch_version(self.base_resource_ver)
            self.version_var.set(next_ver)
            self._on_version_edited()
        else:
            self._refresh_run_button()

    def _pick_base_lpk(self) -> None:
        picked = filedialog.askopenfilename(
            title="选择已有的完整 .lpk 资源包",
            filetypes=[("LovePlus 完整资源包", "*.lpk *.lpcontent"), ("所有文件", "*.*")],
            parent=self.win,
        )
        if not picked:
            return
        p = Path(picked)
        self.base_lpk_var.set(str(p))
        chk = validate_full_lpk(p)
        if chk.ok:
            self.base_has_raw_tail = chk.has_raw_tail
            self.base_resource_ver = chk.resource_version
            needs_v11 = not chk.has_raw_tail or chk.resource_version.startswith("1.0")
            self.upgrade_v11_var.set(needs_v11)
            next_ver = self.contract.resource_version if needs_v11 else bump_patch_version(chk.resource_version)
            self.version_var.set(next_ver)
            self.output_var.set(str(p.parent / self.contract.full_pack_template.format(version=next_ver)))
            if needs_v11:
                self._set_status_box(
                    f"✓ {chk.summary}\n"
                    f"已自动勾选「从 3DS 镜像补齐 v{self.contract.resource_version} 全量兜底与小游戏缺失资源」，"
                    f"目标版本设为 v{next_ver}；请在下方第 4 项选择 3DS 镜像（也可同时选新汉化或覆盖资源）即可合成完整 v{next_ver} 包！",
                    "ok",
                )
            else:
                self._set_status_box(f"✓ {chk.summary}\n已自动设定新包版本号为 v{next_ver}", "ok")
        else:
            self._set_status_box(f"✕ {chk.error}", "error")
        self._refresh_run_button()

    def _pick_override_dir(self) -> None:
        picked = filedialog.askdirectory(title="选择包含 rom/ 或 extra/ 结构的文件夹", parent=self.win)
        if picked:
            self.override_var.set(picked)
            chk = validate_override_source(Path(picked))
            self._set_status_box(f"✓ {chk.summary}" if chk.ok else f"✕ {chk.error}", "ok" if chk.ok else "error")
        self._refresh_run_button()

    def _pick_override_zip(self) -> None:
        picked = filedialog.askopenfilename(
            title="选择包含 rom/ 或 extra/ 结构的覆盖 .zip（或 extra.lpk）",
            filetypes=[("ZIP / LPK 覆盖包", "*.zip *.lpk"), ("所有文件", "*.*")],
            parent=self.win,
        )
        if picked:
            self.override_var.set(picked)
            chk = validate_override_source(Path(picked))
            self._set_status_box(f"✓ {chk.summary}" if chk.ok else f"✕ {chk.error}", "ok" if chk.ok else "error")
        self._refresh_run_button()

    def _pick_new_patch(self) -> None:
        picked = filedialog.askopenfilename(
            title="选择新的汉化补丁 (.zip)",
            filetypes=[("汉化补丁 ZIP", "*.zip"), ("所有文件", "*.*")],
            parent=self.win,
        )
        if picked:
            self.new_patch_var.set(picked)
            rom_p = Path(self.rom_var.get().strip()) if self.rom_var.get().strip() else None
            chk = validate_patch_input(Path(picked), rom_p)
            self._set_status_box(f"✓ {chk.summary}" if chk.ok else f"✕ {chk.error}", "ok" if chk.ok else "error")
        self._refresh_run_button()

    def _pick_rom(self) -> None:
        picked = filedialog.askopenfilename(
            title="选择原版已解密 3DS 镜像 (.cci / .3ds / .cia)",
            filetypes=[("3DS 游戏镜像", "*.cci *.3ds *.cia *.cxi"), ("所有文件", "*.*")],
            parent=self.win,
        )
        if picked:
            self.rom_var.set(picked)
            chk = validate_rom_file(Path(picked))
            self._set_status_box(f"✓ {chk.summary}" if chk.ok else f"✕ {chk.error}", "ok" if chk.ok else "error")
        self._refresh_run_button()

    def _pick_output(self) -> None:
        cur = self.output_var.get().strip()
        init_dir = str(Path(cur).parent) if cur else str(_default_workspace_dir())
        ver = self.version_var.get().strip() or "1.1.1"
        init_name = Path(cur).name if cur else self.contract.full_pack_template.format(version=ver)
        picked = filedialog.asksaveasfilename(
            title="保存升级后的完整资源包 (.lpk)",
            initialdir=init_dir,
            initialfile=init_name,
            defaultextension=".lpk",
            filetypes=[("LovePlus 完整资源包", "*.lpk")],
            parent=self.win,
        )
        if picked:
            self.output_var.set(picked)
        self._refresh_run_button()

    def _refresh_run_button(self) -> None:
        has_base = bool(self.base_lpk_var.get().strip())
        want_v11 = bool(self.upgrade_v11_var.get())
        has_ov = bool(self.override_var.get().strip())
        has_patch = bool(self.new_patch_var.get().strip())
        has_rom = bool(self.rom_var.get().strip())
        has_out = bool(self.output_var.get().strip()) and bool(self.version_var.get().strip())
        need_rom = want_v11 or has_patch
        ok = (not self.is_busy) and has_base and has_out and (want_v11 or has_ov or has_patch) and (has_rom if need_rom else True)
        self.run_btn.configure(state="normal" if ok else "disabled")

    def _on_start(self) -> None:
        if self.is_busy:
            return
        base_p = Path(self.base_lpk_var.get().strip())
        out_p = Path(self.output_var.get().strip())
        ver_s = self.version_var.get().strip()
        want_v11 = bool(self.upgrade_v11_var.get())
        ov_p = Path(self.override_var.get().strip()) if self.override_var.get().strip() else None
        np_p = Path(self.new_patch_var.get().strip()) if self.new_patch_var.get().strip() else None
        rom_p = Path(self.rom_var.get().strip()) if self.rom_var.get().strip() else None

        self.is_busy = True
        self.cancel_event.clear()
        self.task_start_time = time.monotonic()
        for b in (self.base_btn, self.ov_clear_btn, self.ov_dir_btn, self.ov_zip_btn, self.patch_clear_btn, self.patch_btn, self.rom_btn, self.out_btn, self.run_btn):
            b.configure(state="disabled")
        self.v11_chk.configure(state="disabled")
        self.ver_entry.configure(state="disabled")
        self.cancel_btn.configure(state="normal")
        self.open_btn.configure(state="disabled")
        self.progress.configure(progress_color=COLOR_PRIMARY)
        self.progress.set(0.01)
        self.pct_lbl.configure(text="0%  （已用时 00:00）")
        self.stage_lbl.configure(text="正在启动 .lpk 升级合成…", text_color=COLOR_TEXT)

        def worker() -> None:
            try:
                res = upgrade_existing_lpk(
                    base_p,
                    out_p,
                    new_version=ver_s,
                    rom_path=rom_p,
                    new_patch_path=np_p,
                    override_source=ov_p,
                    upgrade_v11_rom=want_v11,
                    on_progress=lambda f, m: self.ui_queue.put(("progress", (f, m))),
                    is_cancelled=self.cancel_event.is_set,
                )
                summary = (
                    f"✓ 新版完整资源包合成完成！\n"
                    f"输出文件：{res.output_lpk}\n"
                    f"• 版本变更：v{res.base_version} → v{res.output_version}\n"
                    f"• 变更统计：新增 {res.added_file_count:,} 项 / 覆盖 {res.overwritten_file_count:,} 项（共 {res.total_file_count:,} 项）\n"
                    f"• 文件大小：{format_bytes(res.archive_bytes)}\n"
                    f"• 手机导入：可在首次安装页，或「标题页 → 数据管理 → 资源更新 / 覆盖导入 → 重导完整包」导入。"
                )
                self.ui_queue.put(("done", (res.output_lpk, summary)))
            except InterruptedError:
                self.ui_queue.put(("cancelled", None))
            except Exception as exc:
                self.ui_queue.put(("error", str(exc)))

        self.worker_thread = threading.Thread(target=worker, daemon=True)
        self.worker_thread.start()

    def _on_cancel(self) -> None:
        if self.is_busy:
            self.cancel_event.set()
            self.cancel_btn.configure(state="disabled")
            self.stage_lbl.configure(text="正在取消，请稍候…", text_color=COLOR_MUTED)

    def _on_open_output(self) -> None:
        if self.last_output_path is not None:
            reveal_in_file_manager(self.last_output_path)

    def _format_elapsed(self) -> str:
        secs = max(0, int(time.monotonic() - self.task_start_time))
        mins, rem = divmod(secs, 60)
        return f"{mins:02d}:{rem:02d}"

    def _restore_idle(self) -> None:
        self.is_busy = False
        for b in (self.base_btn, self.ov_clear_btn, self.ov_dir_btn, self.ov_zip_btn, self.patch_clear_btn, self.patch_btn, self.rom_btn, self.out_btn):
            b.configure(state="normal")
        self.v11_chk.configure(state="normal")
        self.ver_entry.configure(state="normal")
        self.cancel_btn.configure(state="disabled")
        self._refresh_run_button()

    def _poll_queue(self) -> None:
        if self._closed:
            return
        try:
            while True:
                event, payload = self.ui_queue.get_nowait()
                if event == "progress":
                    frac, msg = payload
                    self.progress.set(frac)
                    self.pct_lbl.configure(text=f"{int(frac * 100)}%  （已用时 {self._format_elapsed()}）")
                    self.stage_lbl.configure(text=msg, text_color=COLOR_TEXT)
                elif event == "done":
                    out_p, summary = payload
                    self._restore_idle()
                    self.last_output_path = out_p
                    self.progress.set(1.0)
                    self.pct_lbl.configure(text=f"100%  （总耗时 {self._format_elapsed()}）")
                    self.stage_lbl.configure(text="✓ 升级合成完成", text_color=COLOR_OK_TEXT)
                    self.open_btn.configure(state="normal")
                    self._set_status_box(summary, "ok")
                    messagebox.showinfo("升级资源包合成完成", summary, parent=self.win)
                elif event == "cancelled":
                    self._restore_idle()
                    self.progress.configure(progress_color="#CBD5E1")
                    self.progress.set(0.0)
                    self.pct_lbl.configure(text="已取消")
                    self.stage_lbl.configure(text="已取消合成任务。", text_color=COLOR_MUTED)
                elif event == "error":
                    err_msg = str(payload)
                    self._restore_idle()
                    self.stage_lbl.configure(text="✕ 合成失败", text_color=COLOR_ERR_TEXT)
                    self._set_status_box(err_msg, "error")
                    messagebox.showerror("合成资源包失败", err_msg, parent=self.win)
        except queue.Empty:
            pass
        if not self._closed:
            self.win.after(60, self._poll_queue)

    def _on_close(self) -> None:
        if self.is_busy:
            if not messagebox.askyesno("任务运行中", "正在合成新版 .lpk，确定要取消并关闭此窗口吗？", parent=self.win):
                return
            self.cancel_event.set()
        self._closed = True
        try:
            self.win.grab_release()
        except Exception:
            pass
        self.win.destroy()


class PatchLpkToolDialog:
    """Modal utility dialog for Chinese patch -> ZIP conversion, v1.0->v1.1 ROM upgrade, diff, or custom override ZIP/LPK."""

    MODE_L10N = "汉化补丁 → 覆盖 .zip"
    MODE_ROM = "v1.0→v1.1 极速升级包"
    MODE_DIFF = "新旧资源差值包"
    MODE_CUSTOM = "自定义目录 → 覆盖 .zip"

    def __init__(self, app: ResourceBuilderWizardApp) -> None:
        self.app = app
        self.ctk = app.ctk
        self.contract = app.contract

        self.win = self.ctk.CTkToplevel(app.root)
        self.win.title("汉化补丁转 ZIP / 增量覆盖包工具")
        self.win.geometry("780x755")
        self.win.minsize(720, 690)
        self.win.configure(fg_color=COLOR_BG)
        self.win.transient(app.root)

        self.mode_var = tk.StringVar(value="l10n")  # "l10n" | "rom" | "diff" | "custom"
        init_rom = str(app.rom_result.rom_path) if (app.rom_result and app.rom_result.ok) else ""
        init_patch = (
            str(app.patch_result.patch_path)
            if (app.patch_result and app.patch_result.ok and not app.patch_result.skipped and app.patch_result.patch_path)
            else ""
        )
        self.src1_var = tk.StringVar(value=init_rom)
        self.src2_var = tk.StringVar(value=init_patch)
        self.src3_var = tk.StringVar(value="")
        self.rom_include_l10n_var = tk.BooleanVar(value=bool(init_patch))
        default_out = str(_default_workspace_dir() / "LovePlus-chinese-overlay.zip")
        self.output_var = tk.StringVar(value=default_out)

        self.ui_queue: queue.Queue[tuple[str, Any]] = queue.Queue()
        self.cancel_event = threading.Event()
        self.worker_thread: threading.Thread | None = None
        self.is_busy = False
        self.task_start_time = 0.0
        self.last_output_path: Path | None = None
        self._closed = False

        self._build_ui()
        self._center_on_parent()
        self.win.protocol("WM_DELETE_WINDOW", self._on_close)
        try:
            self.win.grab_set()
            self.win.focus_force()
        except Exception:
            pass
        self._apply_mode_labels()
        self.win.after(60, self._poll_queue)

    def _font(self, size: int = 13, weight: str = "normal"):
        return self.app._font(size, weight)

    def _center_on_parent(self) -> None:
        try:
            self.app.root.update_idletasks()
            self.win.update_idletasks()
            pw, ph = self.app.root.winfo_width(), self.app.root.winfo_height()
            px, py = self.app.root.winfo_x(), self.app.root.winfo_y()
            w, h = 780, 755
            self.win.geometry(f"{w}x{h}+{max(20, px + (pw - w) // 2)}+{max(20, py + (ph - h) // 2)}")
        except Exception:
            pass

    def _build_ui(self) -> None:
        ctk = self.ctk
        outer = ctk.CTkFrame(self.win, fg_color="transparent")
        outer.pack(fill="both", expand=True, padx=22, pady=16)

        ctk.CTkLabel(
            outer,
            text="汉化补丁转 ZIP / 增量覆盖包工具",
            font=self._font(18, "bold"),
            text_color=COLOR_TEXT,
            anchor="w",
        ).pack(fill="x")

        ctk.CTkLabel(
            outer,
            text=(
                "导出的标准 .zip（按 rom/ 与 extra/ 路径结构）或 .lpk 补丁包，均可直接在手机游戏"
                "「标题页 → 数据管理 → 资源更新 / 覆盖导入」中导入并覆盖现有同名资源，全程保留存档。"
            ),
            font=self._font(12),
            text_color=COLOR_MUTED,
            anchor="w",
            justify="left",
            wraplength=720,
        ).pack(fill="x", pady=(4, 10))

        self.mode_seg = ctk.CTkSegmentedButton(
            outer,
            values=[self.MODE_L10N, self.MODE_ROM, self.MODE_DIFF, self.MODE_CUSTOM],
            font=self._font(12, "bold"),
            selected_color=COLOR_PRIMARY,
            selected_hover_color=COLOR_PRIMARY_HOVER,
            unselected_color="#E2E8F0",
            unselected_hover_color="#CBD5E1",
            text_color=COLOR_TEXT,
            command=self._on_mode_switch,
        )
        self.mode_seg.set(self.MODE_L10N)
        self.mode_seg.pack(fill="x", pady=(0, 10))

        card = ctk.CTkFrame(
            outer,
            fg_color=COLOR_CARD,
            corner_radius=10,
            border_width=1,
            border_color=COLOR_BORDER,
        )
        card.pack(fill="both", expand=True)

        body = ctk.CTkFrame(card, fg_color="transparent")
        body.pack(fill="both", expand=True, padx=18, pady=14)

        self.src1_lbl = ctk.CTkLabel(body, text="", font=self._font(13, "bold"), text_color=COLOR_TEXT, anchor="w")
        self.src1_lbl.pack(fill="x")
        r1 = ctk.CTkFrame(body, fg_color="transparent")
        r1.pack(fill="x", pady=(3, 8))
        r1.grid_columnconfigure(0, weight=1)
        self.src1_entry = ctk.CTkEntry(r1, textvariable=self.src1_var, font=self._font(12), height=33, state="readonly")
        self.src1_entry.grid(row=0, column=0, sticky="ew", padx=(0, 8))
        self.src1_btn = ctk.CTkButton(
            r1, text="浏览…", font=self._font(12, "bold"), width=132, height=33,
            fg_color=COLOR_ACCENT_BLUE, hover_color=COLOR_ACCENT_BLUE_HOVER, command=self._on_pick_src1,
        )
        self.src1_btn.grid(row=0, column=1)

        self.src2_frame = ctk.CTkFrame(body, fg_color="transparent")
        self.src2_frame.pack(fill="x")
        self.src2_lbl = ctk.CTkLabel(self.src2_frame, text="", font=self._font(13, "bold"), text_color=COLOR_TEXT, anchor="w")
        self.src2_lbl.pack(fill="x")
        r2 = ctk.CTkFrame(self.src2_frame, fg_color="transparent")
        r2.pack(fill="x", pady=(3, 8))
        r2.grid_columnconfigure(0, weight=1)
        self.src2_entry = ctk.CTkEntry(r2, textvariable=self.src2_var, font=self._font(12), height=33, state="readonly")
        self.src2_entry.grid(row=0, column=0, sticky="ew", padx=(0, 8))
        self.src2_clear_btn = ctk.CTkButton(
            r2, text="清除", font=self._font(12), width=56, height=33,
            fg_color="#E2E8F0", hover_color="#CBD5E1", text_color=COLOR_TEXT, command=self._on_clear_src2,
        )
        self.src2_clear_btn.grid(row=0, column=1, padx=(0, 6))
        self.src2_btn = ctk.CTkButton(
            r2, text="浏览…", font=self._font(12), width=132, height=33,
            fg_color=COLOR_ACCENT_BLUE, hover_color=COLOR_ACCENT_BLUE_HOVER, command=self._on_pick_src2,
        )
        self.src2_btn.grid(row=0, column=2)

        self.src3_frame = ctk.CTkFrame(body, fg_color="transparent")
        self.src3_frame.pack(fill="x")
        self.src3_lbl = ctk.CTkLabel(
            self.src3_frame,
            text="3. 旧版汉化补丁（可选，如 2.2.1.zip；填写则仅导出版本差值，留空则导出完整汉化覆盖包）：",
            font=self._font(12, "bold"),
            text_color=COLOR_MUTED,
            anchor="w",
        )
        self.src3_lbl.pack(fill="x")
        r3 = ctk.CTkFrame(self.src3_frame, fg_color="transparent")
        r3.pack(fill="x", pady=(3, 8))
        r3.grid_columnconfigure(0, weight=1)
        self.src3_entry = ctk.CTkEntry(r3, textvariable=self.src3_var, font=self._font(12), height=33, state="readonly")
        self.src3_entry.grid(row=0, column=0, sticky="ew", padx=(0, 8))
        self.src3_clear_btn = ctk.CTkButton(
            r3, text="清除", font=self._font(12), width=56, height=33,
            fg_color="#E2E8F0", hover_color="#CBD5E1", text_color=COLOR_TEXT, command=self._on_clear_src3,
        )
        self.src3_clear_btn.grid(row=0, column=1, padx=(0, 6))
        self.src3_btn = ctk.CTkButton(
            r3, text="选旧汉化 ZIP…", font=self._font(12), width=132, height=33,
            fg_color="#64748B", hover_color="#475569", command=self._on_pick_src3,
        )
        self.src3_btn.grid(row=0, column=2)

        self.rom_l10n_frame = ctk.CTkFrame(body, fg_color="transparent")
        self.rom_l10n_chk = ctk.CTkCheckBox(
            self.rom_l10n_frame,
            text="同时重编并覆盖汉化台词与界面文本（换了新版汉化补丁时勾选，约 +55 秒；汉化未变可不勾，仅 10 秒）",
            variable=self.rom_include_l10n_var,
            font=self._font(12, "bold"),
            text_color=COLOR_TEXT,
            fg_color=COLOR_PRIMARY,
            hover_color=COLOR_PRIMARY_HOVER,
            checkbox_width=18,
            checkbox_height=18,
        )
        self.rom_l10n_chk.pack(fill="x", pady=(0, 8))

        self.out_lbl = ctk.CTkLabel(body, text="输出文件路径（.zip 或 .lpk）：", font=self._font(13, "bold"), text_color=COLOR_TEXT, anchor="w")
        self.out_lbl.pack(fill="x")
        ro = ctk.CTkFrame(body, fg_color="transparent")
        ro.pack(fill="x", pady=(3, 8))
        ro.grid_columnconfigure(0, weight=1)
        self.out_entry = ctk.CTkEntry(ro, textvariable=self.output_var, font=self._font(12), height=33, state="readonly")
        self.out_entry.grid(row=0, column=0, sticky="ew", padx=(0, 8))
        self.out_btn = ctk.CTkButton(
            ro, text="另存为…", font=self._font(12), width=132, height=33,
            fg_color="#E2E8F0", hover_color="#CBD5E1", text_color=COLOR_TEXT, command=self._on_pick_output,
        )
        self.out_btn.grid(row=0, column=1)

        bottom_area = ctk.CTkFrame(body, fg_color="transparent")
        bottom_area.pack(side="bottom", fill="x", pady=(8, 0))
        self.stage_lbl = ctk.CTkLabel(bottom_area, text="请配置输入与输出路径", font=self._font(12), text_color=COLOR_MUTED, anchor="w")
        self.stage_lbl.pack(fill="x")
        self.progress = ctk.CTkProgressBar(bottom_area, height=12, corner_radius=6, fg_color="#CBD5E1", progress_color="#CBD5E1")
        self.progress.set(0.0)
        self.progress.pack(fill="x", pady=(5, 3))
        self.pct_lbl = ctk.CTkLabel(bottom_area, text="未开始 (0%)", font=self._font(11), text_color=COLOR_MUTED, anchor="e")
        self.pct_lbl.pack(fill="x")

        btn_row = ctk.CTkFrame(bottom_area, fg_color="transparent")
        btn_row.pack(fill="x", pady=(8, 0))
        self.run_btn = ctk.CTkButton(
            btn_row, text="开始导出", font=self._font(13, "bold"), height=38, width=205,
            corner_radius=8, fg_color=COLOR_PRIMARY, hover_color=COLOR_PRIMARY_HOVER, command=self._on_start,
        )
        self.run_btn.pack(side="left")
        self.cancel_btn = ctk.CTkButton(
            btn_row, text="取消", font=self._font(13), height=38, width=84,
            corner_radius=8, fg_color="#E2E8F0", hover_color="#CBD5E1", text_color=COLOR_TEXT, state="disabled", command=self._on_cancel,
        )
        self.cancel_btn.pack(side="left", padx=(10, 0))
        self.open_btn = ctk.CTkButton(
            btn_row, text="打开输出位置", font=self._font(12), height=38, width=126,
            corner_radius=8, fg_color=COLOR_ACCENT_BLUE, hover_color=COLOR_ACCENT_BLUE_HOVER, state="disabled", command=self._on_open_output,
        )
        self.open_btn.pack(side="right")

        self.status_box = ctk.CTkTextbox(
            body, height=92, font=self._font(12), fg_color=COLOR_INFO_BG,
            border_width=1, border_color=COLOR_INFO_BORDER, text_color=COLOR_INFO_TEXT, corner_radius=8, wrap="word",
        )
        self.status_box.pack(fill="both", expand=True, pady=(2, 2))
        self.status_box.configure(state="disabled")

    def _set_status_box(self, text: str, kind: str = "info") -> None:
        bg, border, fg = {
            "ok": (COLOR_OK_BG, COLOR_OK_BORDER, COLOR_OK_TEXT),
            "error": (COLOR_ERR_BG, COLOR_ERR_BORDER, COLOR_ERR_TEXT),
            "info": (COLOR_INFO_BG, COLOR_INFO_BORDER, COLOR_INFO_TEXT),
        }[kind]
        self.status_box.configure(state="normal", fg_color=bg, border_color=border, text_color=fg)
        self.status_box.delete("1.0", "end")
        self.status_box.insert("1.0", text)
        self.status_box.configure(state="disabled")

    def _on_mode_switch(self, label: str) -> None:
        mode_to_lbl = {
            "l10n": self.MODE_L10N,
            "rom": self.MODE_ROM,
            "diff": self.MODE_DIFF,
            "custom": self.MODE_CUSTOM,
        }
        if self.is_busy:
            self.mode_seg.set(mode_to_lbl[self.mode_var.get()])
            return
        new_mode = {v: k for k, v in mode_to_lbl.items()}[label]
        self.mode_var.set(new_mode)
        self.src1_var.set("")
        self.src2_var.set("")
        self.src3_var.set("")
        if new_mode in ("l10n", "rom"):
            if self.app.rom_result and self.app.rom_result.ok:
                self.src1_var.set(str(self.app.rom_result.rom_path))
            if self.app.patch_result and self.app.patch_result.ok and not self.app.patch_result.skipped and self.app.patch_result.patch_path:
                self.src2_var.set(str(self.app.patch_result.patch_path))
        self.rom_include_l10n_var.set(bool(self.src2_var.get().strip()) if new_mode == "rom" else False)
        if new_mode == "l10n":
            self.output_var.set(str(_default_workspace_dir() / "LovePlus-chinese-overlay.zip"))
        elif new_mode == "rom":
            self.output_var.set(str(_default_workspace_dir() / self.contract.default_upgrade_patch_filename))
        elif new_mode == "diff":
            self.output_var.set(str(_default_workspace_dir() / "LovePlus-diff-overlay.zip"))
        else:
            self.output_var.set(str(_default_workspace_dir() / "LovePlus-custom-overlay.zip"))
        self.progress.configure(progress_color="#CBD5E1")
        self.progress.set(0.0)
        self.pct_lbl.configure(text="未开始 (0%)")
        self.open_btn.configure(state="disabled")
        self._apply_mode_labels()

    def _apply_mode_labels(self) -> None:
        mode = self.mode_var.get()
        self.src3_frame.pack_forget()
        self.rom_l10n_frame.pack_forget()
        if mode == "l10n":
            self.src2_frame.pack(fill="x", before=self.out_lbl)
            self.src3_frame.pack(fill="x", before=self.out_lbl)
            self.src2_clear_btn.grid_remove()
            self.src1_lbl.configure(text="1. 原版已解密 3DS《New Love Plus+》镜像 (.cci / .3ds / .cia，必填)：")
            self.src1_btn.configure(text="选择镜像…")
            self.src2_lbl.configure(text="2. 目标新版汉化补丁（必填，如 NLPP_CHN_2.2.2.zip）：")
            self.src2_btn.configure(text="选新汉化 ZIP…")
            self.out_lbl.configure(text="输出手机端汉化覆盖包 (.zip)：")
            self.run_btn.configure(text="提取汉化为覆盖 .zip")
            self._set_status_box(
                "提示：跳过 9.2 万条语音与 3D 模型（约 1 分钟），将 3DS 汉化补丁直接编译转换为标准 rom/ 路径结构的 .zip。\n"
                "• 若同时填写第 3 项「旧版汉化补丁」，则只把两版汉化之间有变化的文件打进 .zip（体积最小）；\n"
                "• 导出的 .zip 传到手机「标题页 → 数据管理 → 资源更新 / 覆盖导入」即可直接覆盖生效！",
                "info",
            )
        elif mode == "rom":
            self.src2_frame.pack(fill="x", before=self.out_lbl)
            self.rom_l10n_frame.pack(fill="x", before=self.out_lbl)
            self.src2_clear_btn.grid()
            self.src1_lbl.configure(text="1. 已解密的 3DS《New Love Plus+》镜像 (.cci / .3ds / .cia)：")
            self.src1_btn.configure(text="选择镜像…")
            self.src2_lbl.configure(text="2. 外置汉化补丁（可选，选入新汉化可一并升级汉化）：")
            self.src2_btn.configure(text="选择补丁 ZIP…")
            self.out_lbl.configure(text="输出增量升级包（支持 .lpk 或 .zip）：")
            self.run_btn.configure(text=f"极速生成 v{self.contract.minimum_resource_version}→v{self.contract.resource_version} 升级包")
            self._set_status_box(
                "提示：一次性补齐 v1.0 缺失的全部小游戏与 100% 原始兜底资源 (raw-archive)，导入后日后再也不用制作增量包！\n"
                "• 若选择了新的汉化补丁，会自动勾选上方复选框，把新汉化台词与界面文本也一并打进升级包（约 1 分钟）；\n"
                "• 若汉化未变动，取消勾选复选框后仅需约 10 秒（约 58 MiB）即可生成纯缺失资源补充包。",
                "info",
            )
        elif mode == "diff":
            self.src2_frame.pack(fill="x", before=self.out_lbl)
            self.src2_clear_btn.grid_remove()
            self.src1_lbl.configure(text="1. 旧版资源基准（选择旧版 .lpk 文件或旧 resource 目录）：")
            self.src1_btn.configure(text="选择旧版 .lpk…")
            self.src2_lbl.configure(text="2. 新版资源目标（选择新版 .lpk 文件或新 resource 目录）：")
            self.src2_btn.configure(text="选择新版 .lpk…")
            self.out_lbl.configure(text="输出差值覆盖包（支持 .zip 或 .lpk）：")
            self.run_btn.configure(text="对比并导出差值包")
            self._set_status_box(
                "提示：秒级对比两个 .lpk 压缩包的 SHA-256 清单，自动把新增与修改过的文件导出为 .zip 或 .lpk 覆盖包。",
                "info",
            )
        else:
            self.src2_frame.pack_forget()
            self.src1_lbl.configure(text="待打包的自定义覆盖文件夹（内含 rom/ 和/或 extra/ 新增或修改的文件）：")
            self.src1_btn.configure(text="选择文件夹…")
            self.out_lbl.configure(text="输出覆盖包（支持 .zip 或 .lpk）：")
            self.run_btn.configure(text="打包自定义覆盖包")
            self._set_status_box(
                "提示：将任意新增或修改的文件按 rom/... 或 extra/... 结构放好，导出为标准 .zip（或 .lpk）即可在手机端直接导入覆盖。",
                "info",
            )
        self._refresh_run_button()

    def _refresh_run_button(self) -> None:
        mode = self.mode_var.get()
        has_s1 = bool(self.src1_var.get().strip())
        has_s2 = bool(self.src2_var.get().strip())
        has_out = bool(self.output_var.get().strip())
        need_s2 = mode in ("l10n", "diff")
        ok = (not self.is_busy) and has_s1 and has_out and (has_s2 if need_s2 else True)
        self.run_btn.configure(state="normal" if ok else "disabled")

    def _on_pick_src1(self) -> None:
        mode = self.mode_var.get()
        if mode in ("l10n", "rom"):
            picked = filedialog.askopenfilename(
                title="选择已解密的 3DS 镜像 (.cci / .3ds / .cia)",
                filetypes=[("3DS 游戏镜像", "*.cci *.3ds *.cia *.cxi"), ("所有文件", "*.*")],
                parent=self.win,
            )
            if picked:
                self.src1_var.set(picked)
                chk = validate_rom_file(Path(picked))
                self._set_status_box(f"✓ {chk.summary}" if chk.ok else f"✕ {chk.error}", "ok" if chk.ok else "error")
        elif mode == "diff":
            picked = filedialog.askopenfilename(
                title="选择旧版基准 .lpk 资源包",
                filetypes=[("LovePlus 资源包", "*.lpk *.lpcontent"), ("所有文件", "*.*")],
                parent=self.win,
            )
            if picked:
                self.src1_var.set(picked)
        else:
            picked = filedialog.askdirectory(title="选择包含 rom/ 或 extra/ 的自定义补丁文件夹", parent=self.win)
            if picked:
                self.src1_var.set(picked)
                chk = validate_custom_patch_folder(Path(picked))
                self._set_status_box(f"✓ {chk.summary}" if chk.ok else f"✕ {chk.error}", "ok" if chk.ok else "error")
        self._refresh_run_button()

    def _on_clear_src2(self) -> None:
        if not self.is_busy:
            self.src2_var.set("")
            if self.mode_var.get() == "rom":
                self.rom_include_l10n_var.set(False)
            self._refresh_run_button()

    def _on_clear_src3(self) -> None:
        if not self.is_busy:
            self.src3_var.set("")
            self._refresh_run_button()

    def _on_pick_src2(self) -> None:
        mode = self.mode_var.get()
        if mode in ("l10n", "rom"):
            picked = filedialog.askopenfilename(
                title="选择汉化补丁 (.zip)",
                filetypes=[("汉化补丁 ZIP", "*.zip"), ("所有文件", "*.*")],
                parent=self.win,
            )
            if picked:
                self.src2_var.set(picked)
                if mode == "rom":
                    self.rom_include_l10n_var.set(True)
                rom_p = Path(self.src1_var.get()) if self.src1_var.get().strip() else None
                chk = validate_patch_input(Path(picked), rom_p)
                self._set_status_box(f"✓ {chk.summary}" if chk.ok else f"✕ {chk.error}", "ok" if chk.ok else "error")
        elif mode == "diff":
            picked = filedialog.askopenfilename(
                title="选择新版目标 .lpk 资源包",
                filetypes=[("LovePlus 资源包", "*.lpk *.lpcontent"), ("所有文件", "*.*")],
                parent=self.win,
            )
            if picked:
                self.src2_var.set(picked)
        self._refresh_run_button()

    def _on_pick_src3(self) -> None:
        picked = filedialog.askopenfilename(
            title="选择旧版汉化补丁 (.zip，可选)",
            filetypes=[("汉化补丁 ZIP", "*.zip"), ("所有文件", "*.*")],
            parent=self.win,
        )
        if picked:
            self.src3_var.set(picked)
            rom_p = Path(self.src1_var.get()) if self.src1_var.get().strip() else None
            chk = validate_patch_input(Path(picked), rom_p)
            self._set_status_box(f"✓ 旧版基线：{chk.summary}" if chk.ok else f"✕ {chk.error}", "ok" if chk.ok else "error")
        self._refresh_run_button()

    def _on_pick_output(self) -> None:
        mode = self.mode_var.get()
        cur = self.output_var.get().strip()
        init_dir = str(Path(cur).parent) if cur else str(_default_workspace_dir())
        init_name = Path(cur).name if cur else "LovePlus-overlay.zip"
        if mode == "l10n":
            ftypes = [("标准覆盖压缩包 (.zip)", "*.zip")]
            def_ext = ".zip"
        else:
            ftypes = [("覆盖压缩包 (.zip / .lpk)", "*.zip *.lpk"), ("标准 ZIP", "*.zip"), ("LPK 补丁包", "*.lpk")]
            def_ext = Path(init_name).suffix or ".zip"
        picked = filedialog.asksaveasfilename(
            title="保存覆盖包",
            initialdir=init_dir,
            initialfile=init_name,
            defaultextension=def_ext,
            filetypes=ftypes,
            parent=self.win,
        )
        if picked:
            self.output_var.set(picked)
        self._refresh_run_button()

    def _on_start(self) -> None:
        if self.is_busy:
            return
        mode = self.mode_var.get()
        s1 = Path(self.src1_var.get().strip())
        s2_raw = self.src2_var.get().strip()
        s2 = Path(s2_raw) if s2_raw else None
        s3_raw = self.src3_var.get().strip()
        s3 = Path(s3_raw) if s3_raw else None
        out_p = Path(self.output_var.get().strip())

        self.is_busy = True
        self.cancel_event.clear()
        self.task_start_time = time.monotonic()
        self.mode_seg.configure(state="disabled")
        for b in (self.src1_btn, self.src2_btn, self.src2_clear_btn, self.src3_btn, self.src3_clear_btn, self.out_btn, self.run_btn):
            b.configure(state="disabled")
        self.rom_l10n_chk.configure(state="disabled")
        self.cancel_btn.configure(state="normal")
        self.open_btn.configure(state="disabled")
        self.progress.configure(progress_color=COLOR_PRIMARY)
        self.progress.set(0.01)
        self.pct_lbl.configure(text="0%  （已用时 00:00）")
        self.stage_lbl.configure(text="正在初始化导出任务…", text_color=COLOR_TEXT)

        def worker() -> None:
            try:
                on_prog = lambda f, m: self.ui_queue.put(("progress", (f, m)))
                if mode == "l10n":
                    assert s2 is not None
                    lz = extract_localization_overlay_zip(
                        s1,
                        s2,
                        out_p,
                        old_patch_path=s3,
                        on_progress=on_prog,
                        is_cancelled=self.cancel_event.is_set,
                    )
                    mode_desc = "新旧汉化版本差值 ZIP" if lz.mode == "delta" else "完整汉化层覆盖 ZIP"
                    summary = (
                        f"✓ 汉化覆盖 ZIP 导出完成（{mode_desc}）！\n"
                        f"输出文件：{lz.output_zip}\n"
                        f"• 文件数量：{lz.file_count:,} 个（更新 {lz.replaced_pack_count} 个 .lpar 分片）\n"
                        f"• 压缩包大小：{format_bytes(lz.archive_bytes)}（解压后 {format_bytes(lz.uncompressed_bytes)}）\n"
                        f"• 导入方法：传至手机后在「标题页 → 数据管理 → 资源更新 / 覆盖导入」选择该 .zip 即可。"
                    )
                    self.ui_queue.put(("done", (lz.output_zip, summary)))
                    return

                if mode == "rom":
                    res = build_rom_upgrade_patch_lpk(
                        s1,
                        out_p,
                        patch_path=s2,
                        include_localization=bool(self.rom_include_l10n_var.get()),
                        on_progress=on_prog,
                        is_cancelled=self.cancel_event.is_set,
                    )
                elif mode == "diff":
                    assert s2 is not None
                    res = build_diff_patch_lpk(
                        s1, s2, out_p, on_progress=on_prog, is_cancelled=self.cancel_event.is_set,
                    )
                else:
                    res = pack_custom_patch_lpk(
                        s1, out_p, on_progress=on_prog, is_cancelled=self.cancel_event.is_set,
                    )
                summary = (
                    f"✓ 增量/覆盖包导出完成！\n"
                    f"输出文件：{res.output_lpk}\n"
                    f"• 文件数量：{res.file_count:,} 个（rom {res.rom_file_count:,} + extra {res.extra_file_count:,}）\n"
                    f"• 压缩包大小：{format_bytes(res.archive_bytes)}（解包后 {format_bytes(res.uncompressed_bytes)}）\n"
                    f"• 导入方法：传至手机后在「标题页 → 数据管理 → 资源更新 / 覆盖导入」选择该文件即可。"
                )
                self.ui_queue.put(("done", (res.output_lpk, summary)))
            except InterruptedError:
                self.ui_queue.put(("cancelled", None))
            except Exception as exc:
                self.ui_queue.put(("error", str(exc)))

        self.worker_thread = threading.Thread(target=worker, daemon=True)
        self.worker_thread.start()

    def _on_cancel(self) -> None:
        if self.is_busy:
            self.cancel_event.set()
            self.cancel_btn.configure(state="disabled")
            self.stage_lbl.configure(text="正在取消，请稍候…", text_color=COLOR_MUTED)

    def _on_open_output(self) -> None:
        if self.last_output_path is not None:
            reveal_in_file_manager(self.last_output_path)

    def _format_elapsed(self) -> str:
        secs = max(0, int(time.monotonic() - self.task_start_time))
        mins, rem = divmod(secs, 60)
        return f"{mins:02d}:{rem:02d}"

    def _restore_idle_controls(self) -> None:
        self.is_busy = False
        self.mode_seg.configure(state="normal")
        for b in (self.src1_btn, self.src2_btn, self.src2_clear_btn, self.src3_btn, self.src3_clear_btn, self.out_btn):
            b.configure(state="normal")
        self.rom_l10n_chk.configure(state="normal")
        self.cancel_btn.configure(state="disabled")
        self._refresh_run_button()

    def _poll_queue(self) -> None:
        if self._closed:
            return
        try:
            while True:
                event, payload = self.ui_queue.get_nowait()
                if event == "progress":
                    frac, msg = payload
                    self.progress.set(frac)
                    self.pct_lbl.configure(text=f"{int(frac * 100)}%  （已用时 {self._format_elapsed()}）")
                    self.stage_lbl.configure(text=msg, text_color=COLOR_TEXT)
                elif event == "done":
                    out_p, summary = payload
                    self._restore_idle_controls()
                    self.last_output_path = out_p
                    self.progress.set(1.0)
                    self.pct_lbl.configure(text=f"100%  （总耗时 {self._format_elapsed()}）")
                    self.stage_lbl.configure(text="✓ 补丁包生成完成", text_color=COLOR_OK_TEXT)
                    self.open_btn.configure(state="normal")
                    self._set_status_box(summary, "ok")
                    messagebox.showinfo("补丁包生成完成", summary, parent=self.win)
                elif event == "cancelled":
                    self._restore_idle_controls()
                    self.progress.configure(progress_color="#CBD5E1")
                    self.progress.set(0.0)
                    self.pct_lbl.configure(text="已取消")
                    self.stage_lbl.configure(text="已取消补丁包生成。", text_color=COLOR_MUTED)
                elif event == "error":
                    err_msg = str(payload)
                    self._restore_idle_controls()
                    self.stage_lbl.configure(text="✕ 生成失败", text_color=COLOR_ERR_TEXT)
                    self._set_status_box(err_msg, "error")
                    messagebox.showerror("生成补丁包失败", err_msg, parent=self.win)
        except queue.Empty:
            pass
        if not self._closed:
            self.win.after(60, self._poll_queue)

    def _on_close(self) -> None:
        if self.is_busy:
            if not messagebox.askyesno("任务运行中", "正在生成补丁包，确定要取消并关闭此窗口吗？", parent=self.win):
                return
            self.cancel_event.set()
        self._closed = True
        try:
            self.win.grab_release()
        except Exception:
            pass
        self.win.destroy()


def launch_gui() -> int:
    try:
        app = ResourceBuilderWizardApp()
    except RuntimeError as exc:
        print(str(exc), file=sys.stderr)
        return 1
    app.run()
    return 0


if __name__ == "__main__":
    raise SystemExit(launch_gui())
