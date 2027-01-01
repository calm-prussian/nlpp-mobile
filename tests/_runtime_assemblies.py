"""Shared helper for resolving compiled Unity ScriptAssemblies DLLs in Mono CLI tests."""
from __future__ import annotations

import os
from pathlib import Path

SPLIT_RUNTIME_NAMES = (
    "LovePlus.GeneratedData.dll",
    "LovePlus.Runtime.dll",
    "LovePlus.Demo.dll",
    "LovePlus.Debug.dll",
)

SPLIT_EDITOR_NAMES = (
    "LovePlus.Runtime.Editor.dll",
    "LovePlus.Demo.Editor.dll",
    "LovePlus.Debug.Editor.dll",
)


def runtime_assemblies(root: Path, env_var: str = "LOVEPLUS_TEST_RUNTIME_ASSEMBLY") -> tuple[Path, ...]:
    override = os.environ.get(env_var)
    if override:
        explicit = Path(override)
        sibling_dir = explicit.parent
        split = tuple(sibling_dir / name for name in SPLIT_RUNTIME_NAMES if (sibling_dir / name).is_file())
        if split and explicit.name in SPLIT_RUNTIME_NAMES:
            return split
        return (explicit,)
    assemblies_dir = root / "Library/ScriptAssemblies"
    split = tuple(assemblies_dir / name for name in SPLIT_RUNTIME_NAMES if (assemblies_dir / name).is_file())
    if len(split) >= 2:
        return split
    return (assemblies_dir / "Assembly-CSharp.dll",)


def editor_assemblies(root: Path, env_var: str = "LOVEPLUS_TEST_EDITOR_ASSEMBLY") -> tuple[Path, ...]:
    override = os.environ.get(env_var)
    if override:
        explicit = Path(override)
        sibling_dir = explicit.parent
        split = tuple(sibling_dir / name for name in SPLIT_EDITOR_NAMES if (sibling_dir / name).is_file())
        if split and explicit.name in SPLIT_EDITOR_NAMES:
            return split
        return (explicit,)
    assemblies_dir = root / "Library/ScriptAssemblies"
    split = tuple(assemblies_dir / name for name in SPLIT_EDITOR_NAMES if (assemblies_dir / name).is_file())
    if split:
        return split
    return (assemblies_dir / "Assembly-CSharp-Editor.dll",)


def primary_runtime_assembly(root: Path, env_var: str = "LOVEPLUS_TEST_RUNTIME_ASSEMBLY") -> Path:
    items = runtime_assemblies(root, env_var=env_var)
    for item in items:
        if item.name == "LovePlus.Runtime.dll":
            return item
    return items[0]
