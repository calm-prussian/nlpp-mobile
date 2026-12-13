#!/usr/bin/env python3
"""Top-level PyInstaller entrypoint for NLPPResourceBuilder."""
from __future__ import annotations

import multiprocessing
import os
import subprocess
import sys
from pathlib import Path

# PyInstaller --windowed on Windows sets sys.stdout / sys.stderr to None when no console is attached.
if sys.stdout is None:
    sys.stdout = open(os.devnull, "w", encoding="utf-8")
if sys.stderr is None:
    sys.stderr = open(os.devnull, "w", encoding="utf-8")


def _install_windows_hidden_subprocess() -> None:
    """Prevent console child processes (ffmpeg / ffmpeg-loveplus / ffprobe) from popping up windows on Windows GUI builds."""
    if os.name != "nt" or getattr(subprocess.Popen, "_lp_no_window_patched", False):
        return
    orig_init = subprocess.Popen.__init__
    create_no_window = getattr(subprocess, "CREATE_NO_WINDOW", 0x08000000)

    def _patched_init(self, args, *pos, **kw):  # type: ignore[no-untyped-def]
        exe_name = ""
        if isinstance(args, (list, tuple)) and args:
            exe_name = Path(str(args[0])).name.lower()
        elif isinstance(args, str):
            exe_name = Path(args.split()[0].strip('"')).name.lower() if args.strip() else ""
        if exe_name not in ("explorer", "explorer.exe"):
            kw["creationflags"] = int(kw.get("creationflags", 0)) | create_no_window
            if kw.get("startupinfo") is None and hasattr(subprocess, "STARTUPINFO"):
                si = subprocess.STARTUPINFO()
                si.dwFlags |= getattr(subprocess, "STARTF_USESHOWWINDOW", 1)
                si.wShowWindow = getattr(subprocess, "SW_HIDE", 0)
                kw["startupinfo"] = si
            if kw.get("stdin") is None:
                kw["stdin"] = subprocess.DEVNULL
        orig_init(self, args, *pos, **kw)

    subprocess.Popen.__init__ = _patched_init  # type: ignore[method-assign]
    setattr(subprocess.Popen, "_lp_no_window_patched", True)


_install_windows_hidden_subprocess()

if getattr(sys, "frozen", False) and hasattr(sys, "_MEIPASS"):
    ROOT = Path(getattr(sys, "_MEIPASS")).resolve()
else:
    ROOT = Path(__file__).resolve().parents[2]
for candidate in (ROOT, ROOT / "tools"):
    if str(candidate) not in sys.path:
        sys.path.insert(0, str(candidate))

from tools.resource_builder.__main__ import main

if __name__ == "__main__":
    multiprocessing.freeze_support()
    raise SystemExit(main())
