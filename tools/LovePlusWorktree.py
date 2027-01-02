#!/usr/bin/env python3
"""Create and pre-warm isolated Git worktrees with fast APFS CoW Library seeding.

Avoids multi-minute cold Unity AssetDatabase, ShaderCache, and Bee/IL2CPP rebuilds
when spinning out a new worktree for a feature/fix branch.

Examples:
  python3 -m tools.LovePlusWorktree create ../nlpp-wt-myfix -b fix/my-topic origin/develop
  python3 -m tools.LovePlusWorktree prepare
  python3 -m tools.LovePlusWorktree seed-library --target ../nlpp-wt-myfix
  python3 -m tools.LovePlusWorktree remove ../nlpp-wt-myfix
"""
from __future__ import annotations

import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[1]

SHARED_SYMLINK_DIRS = (
    "resource",
    "unity-assets",
    "extracted",
)

PLUGIN_BIN_DIRS = (
    "Assets/Plugins/Android/arm64-v8a",
    "Assets/Plugins/macOS",
    "Assets/Plugins/iOS",
    "Assets/Plugins/x86_64",
)

ASSET_IMPORT_LINKS = (
    ("Assets/Resources/LovePlusDemo", "unity-assets/bootstrap/LovePlusDemo"),
    ("Assets/LovePlusDemo/Art", "unity-assets/bootstrap/AppIcon"),
)

STREAMING_OPTIONAL_DIRS = (
    "Assets/StreamingAssets/asr",
)


def discover_primary_worktree(repo: Path) -> Path:
    """Resolve the primary Git worktree (holding Library/, extracted/, resource/) via git worktree list."""
    try:
        out = subprocess.check_output(
            ["git", "-C", str(repo), "worktree", "list", "--porcelain"],
            text=True,
            stderr=subprocess.DEVNULL,
        )
        for line in out.splitlines():
            if line.startswith("worktree "):
                primary = Path(line[len("worktree ") :].strip()).resolve()
                if primary != repo.resolve() and ((primary / "Library").is_dir() or (primary / "extracted").exists()):
                    return primary
                if (primary / "Library").is_dir():
                    return primary
    except Exception:
        pass
    return repo.resolve()


def is_unity_locked(repo: Path) -> bool:
    lock = repo / "Temp/UnityLockfile"
    if not lock.exists():
        return False
    if sys.platform == "darwin":
        result = subprocess.run(["lsof", str(lock)], capture_output=True)
        return result.returncode == 0
    return True


def cow_copy(src: Path, dst: Path) -> None:
    if dst.exists() or dst.is_symlink():
        raise FileExistsError(f"Destination already exists: {dst}")
    dst.parent.mkdir(parents=True, exist_ok=True)
    if sys.platform == "darwin":
        flag = "-cR" if src.is_dir() else "-c"
        subprocess.run(["/bin/cp", flag, str(src), str(dst)], check=True)
    elif src.is_dir():
        shutil.copytree(src, dst, symlinks=True)
    else:
        shutil.copy2(src, dst)


def link_shared_inputs(source: Path, target: Path) -> list[str]:
    linked: list[str] = []
    for rel in SHARED_SYMLINK_DIRS:
        src = source / rel
        dst = target / rel
        if not src.exists():
            continue
        if dst.is_symlink():
            continue
        if dst.exists():
            # Git may materialize tracked whitelist files under unity-assets/ or resource/.
            # Keep a backup only if untracked; otherwise replace with symlink only when requested.
            # Prefer copying untracked local files instead of clobbering git-tracked files.
            copy_missing_tree(src, dst)
            linked.append(f"{rel} (merged CoW)")
        else:
            dst.symlink_to(src.resolve(), target_is_directory=True)
            linked.append(f"{rel} (symlink)")

    for imported, canonical in ASSET_IMPORT_LINKS:
        dst = target / imported
        src = target / canonical
        if not src.exists():
            continue
        if dst.is_symlink() or dst.exists():
            continue
        dst.parent.mkdir(parents=True, exist_ok=True)
        dst.symlink_to(os.path.relpath(src, dst.parent), target_is_directory=True)
        linked.append(f"{imported} -> {canonical}")

    for rel in PLUGIN_BIN_DIRS + STREAMING_OPTIONAL_DIRS:
        src_dir = source / rel
        if not src_dir.is_dir():
            continue
        dst_dir = target / rel
        dst_dir.mkdir(parents=True, exist_ok=True)
        for item in src_dir.iterdir():
            if item.name.endswith(".meta") or item.name.startswith("."):
                continue
            dst_item = dst_dir / item.name
            if not dst_item.exists() and item.is_file():
                cow_copy(item, dst_item)
                linked.append(str(Path(rel) / item.name))
    return linked


def copy_missing_tree(src_root: Path, dst_root: Path) -> None:
    """Copy ignored/untracked files from src_root into dst_root using APFS CoW without touching tracked files."""
    for entry in src_root.iterdir():
        if entry.name == ".DS_Store":
            continue
        dst = dst_root / entry.name
        if not dst.exists() and not dst.is_symlink():
            if entry.is_symlink():
                dst.symlink_to(os.readlink(entry))
            else:
                cow_copy(entry, dst)
        elif entry.is_dir() and dst.is_dir() and not dst.is_symlink():
            copy_missing_tree(entry, dst)


def seed_library(source: Path, target: Path, force: bool = False) -> float:
    started = time.perf_counter()
    src_lib = source / "Library"
    dst_lib = target / "Library"
    if not src_lib.is_dir():
        raise FileNotFoundError(f"Source Library/ directory does not exist: {src_lib}")
    if is_unity_locked(source):
        raise RuntimeError("Source repository has an active Unity Editor (Temp/UnityLockfile); close it before seeding Library/.")
    if is_unity_locked(target):
        raise RuntimeError("Target worktree has an active Unity Editor; close it first.")
    if dst_lib.exists():
        if not force:
            raise FileExistsError(f"Target Library/ already exists (pass --force to replace): {dst_lib}")
        shutil.rmtree(dst_lib)
    dst_lib.mkdir(parents=True, exist_ok=True)
    # CoW-clone all Editor/Asset/Shader/Package caches while skipping path-bound
    # Bee build outputs (~10 GB per Android IL2CPP build) and transient lock files.
    skip_names = {"Bee", "ArtifactDB-lock", "SourceAssetDB-lock", "ilpp.pid", ".DS_Store"}
    for entry in src_lib.iterdir():
        if entry.name in skip_names:
            continue
        dst_entry = dst_lib / entry.name
        if entry.is_symlink():
            dst_entry.symlink_to(os.readlink(entry))
        else:
            cow_copy(entry, dst_entry)
    return time.perf_counter() - started


def cmd_create(args: argparse.Namespace) -> int:
    t_total = time.perf_counter()
    source = args.source.resolve()
    target = args.path.resolve()

    if not args.skip_library and is_unity_locked(source):
        raise RuntimeError("Close Unity Editor in source repository before cloning Library/ (or pass --skip-library).")

    t_git = time.perf_counter()
    git_cmd = ["git", "-C", str(source), "worktree", "add"]
    if args.detach:
        git_cmd += ["--detach", str(target), args.start_point]
    elif args.branch:
        git_cmd += ["-b", args.branch, str(target), args.start_point]
    else:
        git_cmd += [str(target), args.start_point]
    subprocess.run(git_cmd, check=True)
    git_sec = time.perf_counter() - t_git

    t_links = time.perf_counter()
    linked = link_shared_inputs(source, target)
    links_sec = time.perf_counter() - t_links

    lib_sec = 0.0
    if not args.skip_library:
        lib_sec = seed_library(source, target, force=False)

    total_sec = time.perf_counter() - t_total
    print(
        f"LOVEPLUS_WORKTREE_READY: path={target} "
        f"git={git_sec:.2f}s inputs={links_sec:.2f}s library_cow={lib_sec:.2f}s total={total_sec:.2f}s "
        f"linked_items={len(linked)}"
    )
    return 0


def cmd_prepare(args: argparse.Namespace) -> int:
    """Bootstrap an already-created Git worktree (such as a subagent/swarm 'share' worktree)."""
    t_total = time.perf_counter()
    target = args.target.resolve()
    source = args.source.resolve() if args.source else discover_primary_worktree(target)
    if source == target:
        print(f"LOVEPLUS_WORKTREE_PREPARE_NOOP: target is already primary worktree ({target})")
        return 0

    t_links = time.perf_counter()
    linked = link_shared_inputs(source, target)
    links_sec = time.perf_counter() - t_links

    lib_sec = 0.0
    if not args.skip_library and (source / "Library").is_dir():
        if not (target / "Library").is_dir() or args.force_library:
            if is_unity_locked(source):
                print("WARNING: source Unity lock active; linked shared inputs only (skipped Library/ CoW seed).")
            else:
                lib_sec = seed_library(source, target, force=args.force_library)

    total_sec = time.perf_counter() - t_total
    print(
        f"LOVEPLUS_WORKTREE_PREPARED: target={target} source={source} "
        f"inputs={links_sec:.2f}s library_cow={lib_sec:.2f}s total={total_sec:.2f}s linked_items={len(linked)}"
    )
    return 0


def cmd_seed_library(args: argparse.Namespace) -> int:
    sec = seed_library(args.source.resolve(), args.target.resolve(), force=args.force)
    print(f"LOVEPLUS_WORKTREE_LIBRARY_SEEDED: target={args.target.resolve()} elapsed={sec:.2f}s")
    return 0


def cmd_remove(args: argparse.Namespace) -> int:
    source = args.source.resolve()
    target = args.path.resolve()
    if is_unity_locked(target):
        raise RuntimeError("Target worktree has an active Unity Editor; close it before removal.")
    cmd = ["git", "-C", str(source), "worktree", "remove"]
    if args.force:
        cmd.append("--force")
    cmd.append(str(target))
    subprocess.run(cmd, check=True)
    print(f"LOVEPLUS_WORKTREE_REMOVED: {target}")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=None, help="Seed repository checkout (auto-detects primary worktree)")
    sub = parser.add_subparsers(dest="command", required=True)

    p_create = sub.add_parser("create", help="Create a new Git worktree with APFS CoW Library/ and plugin binaries")
    p_create.add_argument("path", type=Path, help="Destination path for the new worktree (outside the main repo)")
    p_create.add_argument("-b", "--branch", help="New branch name to create")
    p_create.add_argument("--detach", action="store_true", help="Create a detached HEAD worktree")
    p_create.add_argument("start_point", nargs="?", default="origin/develop", help="Base ref/commit (default: origin/develop)")
    p_create.add_argument("--skip-library", action="store_true", help="Skip cloning Library/")

    p_prep = sub.add_parser("prepare", help="Bootstrap an existing bare worktree with shared symlinks, plugins, and APFS CoW Library/")
    p_prep.add_argument("--target", type=Path, default=Path("."), help="Existing worktree directory (defaults to current directory)")
    p_prep.add_argument("--skip-library", action="store_true", help="Only link shared inputs & plugins (0.1s, for LovePlusFastCheck)")
    p_prep.add_argument("--force-library", action="store_true", help="Replace existing Library/ in target worktree")

    p_seed = sub.add_parser("seed-library", help="Clone warm Library/ into an existing worktree via APFS CoW")
    p_seed.add_argument("--target", type=Path, required=True, help="Existing target worktree")
    p_seed.add_argument("--force", action="store_true", help="Replace existing Library/ in target worktree")

    p_remove = sub.add_parser("remove", help="Remove a Git worktree cleanly")
    p_remove.add_argument("path", type=Path, help="Worktree path to remove")
    p_remove.add_argument("--force", action="store_true", help="Force removal even if untracked/local files exist")

    args = parser.parse_args(argv)
    if args.source is None and args.command != "prepare":
        args.source = discover_primary_worktree(ROOT)
    if args.command == "create":
        return cmd_create(args)
    if args.command == "prepare":
        return cmd_prepare(args)
    if args.command == "seed-library":
        return cmd_seed_library(args)
    if args.command == "remove":
        return cmd_remove(args)
    raise ValueError(args.command)


if __name__ == "__main__":
    sys.exit(main())
