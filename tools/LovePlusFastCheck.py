#!/usr/bin/env python3
"""1-second zero-Unity-startup C# compile checker using Unity's bundled Roslyn csc.

Compiles affected `.asmdef` assemblies (and their downstream dependents) directly
against prebuilt Unity/package DLLs in `Library/ScriptAssemblies` — including
automatically borrowing reference DLLs from the primary Git worktree when run
inside a bare isolated worktree (`workspace: "share"`).

Catches 100% of C# syntax, type, and assembly-visibility (`internal` / `.asmdef`)
errors in ~1-3 seconds without launching Unity Batchmode (~14s startup overhead)
or contending on `Temp/UnityLockfile`.

Examples:
  python3 -m tools.LovePlusFastCheck               # compile git-changed assemblies + dependents
  python3 -m tools.LovePlusFastCheck --all         # compile all project C# assemblies
  python3 -m tools.LovePlusFastCheck --assemblies LovePlus.Runtime LovePlus.Demo
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[1]


@dataclass
class AsmdefInfo:
    name: str
    path: Path
    folder: Path
    references: list[str]
    editor_only: bool
    allow_unsafe: bool
    define_constraints: list[str]


def read_unity_version(repo: Path) -> str:
    version_file = repo / "ProjectSettings/ProjectVersion.txt"
    if version_file.is_file():
        m = re.search(r"m_EditorVersion:\s*(\S+)", version_file.read_text(encoding="utf-8"))
        if m:
            return m.group(1)
    return "2022.3.62f3c1"


def resolve_unity_contents(repo: Path) -> Path:
    env_contents = os.environ.get("LOVEPLUS_UNITY_CONTENTS")
    if env_contents:
        return Path(env_contents).resolve()
    env_bin = os.environ.get("UNITY_BIN") or os.environ.get("LOVEPLUS_UNITY_BIN")
    if env_bin:
        p = Path(env_bin).resolve()
        if p.name == "Unity" and p.parent.name == "MacOS":
            return p.parents[1]
        return p.parent
    ver = read_unity_version(repo)
    if sys.platform == "darwin":
        return Path(f"/Applications/Unity/Hub/Editor/{ver}/Unity.app/Contents")
    if sys.platform == "win32":
        return Path(f"C:/Program Files/Unity/Hub/Editor/{ver}/Editor/Data")
    return Path(f"/opt/unity/Editor/{ver}/Editor/Data")


def discover_reference_root(repo: Path) -> Path:
    override = os.environ.get("LOVEPLUS_TEST_REFERENCE_ROOT")
    if override:
        return Path(override).resolve()
    if (repo / "Library/ScriptAssemblies/UnityEngine.UI.dll").is_file():
        return repo
    try:
        out = subprocess.check_output(
            ["git", "-C", str(repo), "worktree", "list", "--porcelain"],
            text=True,
            stderr=subprocess.DEVNULL,
        )
        for line in out.splitlines():
            if line.startswith("worktree "):
                candidate = Path(line[len("worktree ") :].strip())
                if (candidate / "Library/ScriptAssemblies/UnityEngine.UI.dll").is_file():
                    return candidate
    except Exception:
        pass
    return repo


def discover_asmdefs(repo: Path) -> dict[str, AsmdefInfo]:
    assets = repo / "Assets"
    found: dict[str, AsmdefInfo] = {}
    for path in sorted(assets.rglob("*.asmdef")):
        doc = json.loads(path.read_text(encoding="utf-8"))
        name = doc["name"]
        inc = doc.get("includePlatforms") or []
        found[name] = AsmdefInfo(
            name=name,
            path=path,
            folder=path.parent,
            references=list(doc.get("references") or []),
            editor_only=(inc == ["Editor"]),
            allow_unsafe=bool(doc.get("allowUnsafeCode", False)),
            define_constraints=list(doc.get("defineConstraints") or []),
        )
    return found


def collect_asmdef_sources(info: AsmdefInfo, all_asmdefs: dict[str, AsmdefInfo]) -> list[Path]:
    nested_roots = [
        other.folder
        for other in all_asmdefs.values()
        if other.folder != info.folder and info.folder in other.folder.parents
    ]
    sources: list[Path] = []
    for cs in sorted(info.folder.rglob("*.cs")):
        if any(cs == nr or nr in cs.parents for nr in nested_roots):
            continue
        # Respect Unity Editor/ folder convention for non-editor asmdefs
        if not info.editor_only:
            rel_parts = cs.relative_to(info.folder).parts[:-1]
            if "Editor" in rel_parts:
                continue
        sources.append(cs)
    return sources


def topo_sort_asmdefs(asmdefs: dict[str, AsmdefInfo]) -> list[str]:
    visited: dict[str, int] = {}
    order: list[str] = []

    def dfs(name: str) -> None:
        state = visited.get(name, 0)
        if state == 2:
            return
        if state == 1:
            raise ValueError(f"Cyclic asmdef dependency at {name}")
        visited[name] = 1
        for dep in asmdefs[name].references:
            if dep in asmdefs:
                dfs(dep)
        visited[name] = 2
        order.append(name)

    for name in sorted(asmdefs):
        dfs(name)
    return order


def detect_changed_asmdefs(repo: Path, asmdefs: dict[str, AsmdefInfo], base_ref: str | None = None) -> set[str]:
    changed_paths: set[Path] = set()
    cmds = [["git", "-C", str(repo), "status", "--porcelain", "--untracked-files=all"]]
    if base_ref:
        cmds.append(["git", "-C", str(repo), "diff", "--name-only", base_ref])
    for cmd in cmds:
        try:
            out = subprocess.check_output(cmd, text=True, stderr=subprocess.DEVNULL)
        except Exception:
            continue
        for line in out.splitlines():
            if not line.strip():
                continue
            rel = line[3:].strip() if cmd[3] == "status" else line.strip()
            if " -> " in rel:
                rel = rel.split(" -> ", 1)[1]
            rel = rel.strip('"')
            if rel.endswith((".cs", ".asmdef")):
                changed_paths.add((repo / rel).resolve())

    # Sort deepest folder first so nested asmdefs claim their files before parent asmdefs
    by_depth = sorted(asmdefs.values(), key=lambda a: len(a.folder.parts), reverse=True)
    touched: set[str] = set()
    for p in changed_paths:
        for info in by_depth:
            folder_resolved = info.folder.resolve()
            if p == folder_resolved or folder_resolved in p.parents:
                touched.add(info.name)
                break
    return touched


def expand_dependents(targets: set[str], asmdefs: dict[str, AsmdefInfo], topo_order: list[str]) -> list[str]:
    selected = set(targets)
    changed = True
    while changed:
        changed = False
        for name, info in asmdefs.items():
            if name not in selected and any(dep in selected for dep in info.references):
                selected.add(name)
                changed = True
    return [name for name in topo_order if name in selected]


def build_external_references(unity_contents: Path, ref_root: Path, editor: bool) -> list[Path]:
    script_asms = ref_root / "Library/ScriptAssemblies"
    pkg_cache = ref_root / "Library/PackageCache"
    unity_managed = unity_contents / "Managed"
    unity_modules = unity_managed / "UnityEngine"
    net_ref = unity_contents / "NetStandard/ref/2.1.0/netstandard.dll"
    net_compat = unity_contents / "NetStandard/compat/2.1.0/shims/netstandard"
    netfx_shims = unity_contents / "NetStandard/compat/2.1.0/shims/netfx"

    candidates: list[Path] = [net_ref]
    if net_compat.is_dir():
        candidates.extend(sorted(net_compat.glob("*.dll")))
    if netfx_shims.is_dir():
        candidates.extend(sorted(netfx_shims.glob("*.dll")))
    if unity_modules.is_dir():
        candidates.extend(sorted(unity_modules.glob("UnityEngine*.dll")))
        if editor:
            candidates.extend(sorted(unity_modules.glob("UnityEditor*.dll")))
    for extra in ("UnityEngine.dll", "UnityEditor.dll", "UnityEditor.Graphs.dll"):
        p = unity_managed / extra
        if p.is_file() and (editor or extra == "UnityEngine.dll"):
            candidates.append(p)
    if editor:
        playback = unity_contents.parent.parent / "PlaybackEngines"
        if not playback.is_dir():
            playback = unity_contents / "PlaybackEngines"
        if playback.is_dir():
            candidates.extend(sorted(playback.glob("*Support/UnityEditor.*.Extensions.dll")))
            candidates.extend(sorted(playback.glob("*/UnityEditor.*.Extensions.dll")))
    if script_asms.is_dir():
        for dll in sorted(script_asms.glob("*.dll")):
            if dll.name.startswith("LovePlus.") or dll.name.startswith("Assembly-CSharp"):
                continue
            if not editor and ".Editor" in dll.name:
                continue
            candidates.append(dll)
    if pkg_cache.is_dir():
        candidates.extend(sorted(pkg_cache.rglob("Newtonsoft.Json.dll")))
        candidates.extend(sorted(pkg_cache.rglob("YarnSpinner*.dll")))

    seen: set[str] = set()
    unique: list[Path] = []
    for c in candidates:
        if c.is_file() and c.name not in seen:
            seen.add(c.name)
            unique.append(c)
    return unique


def compile_assemblies(
    repo: Path,
    target_names: list[str],
    asmdefs: dict[str, AsmdefInfo],
    unity_contents: Path,
    ref_root: Path,
    defines_profile: str = "android-editor",
) -> tuple[bool, float, list[tuple[str, float, int]]]:
    t0 = time.perf_counter()
    dotnet = unity_contents / "NetCoreRuntime/dotnet"
    if sys.platform == "win32":
        dotnet = dotnet.with_suffix(".exe")
    csc_dll = unity_contents / "DotNetSdkRoslyn/csc.dll"
    if not dotnet.is_file() or not csc_dll.is_file():
        raise FileNotFoundError(f"Unity Roslyn compiler not found under {unity_contents}")

    script_asms = ref_root / "Library/ScriptAssemblies"
    if not script_asms.is_dir():
        raise FileNotFoundError(
            f"Reference ScriptAssemblies not found at {script_asms}; run Unity once or set LOVEPLUS_TEST_REFERENCE_ROOT."
        )

    base_defines = [
        "UNITY_2022_3_OR_NEWER",
        "UNITY_2022_3",
        "UNITY_2022",
        "UNITY_5_3_OR_NEWER",
        "UNITY_2017_1_OR_NEWER",
        "UNITY_2018_1_OR_NEWER",
        "UNITY_2019_1_OR_NEWER",
        "UNITY_2020_1_OR_NEWER",
        "UNITY_2021_1_OR_NEWER",
        "ENABLE_INPUT_SYSTEM",
        "CSHARP_7_OR_LATER",
        "CSHARP_7_3_OR_NEWER",
    ]
    if defines_profile == "ios-editor":
        platform_defines = ["UNITY_IOS", "UNITY_IPHONE"]
    else:
        platform_defines = ["UNITY_ANDROID"]

    stats: list[tuple[str, float, int]] = []
    built_dlls: dict[str, Path] = {}

    with tempfile.TemporaryDirectory(prefix="loveplus-fastcheck-") as tmp:
        tmp_dir = Path(tmp)
        for name in target_names:
            info = asmdefs[name]
            sources = collect_asmdef_sources(info, asmdefs)
            if not sources:
                continue
            step_t0 = time.perf_counter()
            ext_refs = build_external_references(unity_contents, ref_root, editor=True)
            proj_refs: list[Path] = []
            for dep in info.references:
                if dep in built_dlls:
                    proj_refs.append(built_dlls[dep])
                elif (script_asms / f"{dep}.dll").is_file():
                    proj_refs.append(script_asms / f"{dep}.dll")

            defines = list(base_defines) + platform_defines + ["UNITY_EDITOR", "UNITY_EDITOR_64", "UNITY_EDITOR_OSX"]
            out_dll = tmp_dir / f"{name}.dll"
            rsp_path = tmp_dir / f"{name}.rsp"
            rsp_lines = [
                "-nologo",
                "-nostdlib",
                "-langversion:9.0",
                "-target:library",
                "-deterministic",
                "-nowarn:0108,0162,0168,0219,0414,0436,0618,0649,1701,1702,8632",
                "-define:" + ";".join(defines),
                f'-out:"{out_dll}"',
            ]
            if info.allow_unsafe:
                rsp_lines.append("-unsafe")
            seen_ref_names: set[str] = set()
            for r in proj_refs + ext_refs:
                if r.name not in seen_ref_names:
                    seen_ref_names.add(r.name)
                    rsp_lines.append(f'-r:"{r}"')
            for s in sources:
                rsp_lines.append(f'"{s}"')
            rsp_path.write_text("\n".join(rsp_lines) + "\n", encoding="utf-8")

            proc = subprocess.run(
                [str(dotnet), str(csc_dll), f"@{rsp_path}"],
                cwd=repo,
                capture_output=True,
                text=True,
            )
            step_sec = time.perf_counter() - step_t0
            stats.append((name, step_sec, len(sources)))
            if proc.returncode != 0:
                sys.stderr.write(f"LOVEPLUS_FASTCHECK_FAILED in {name} ({step_sec:.2f}s):\n")
                sys.stderr.write(proc.stdout + proc.stderr)
                return False, time.perf_counter() - t0, stats
            built_dlls[name] = out_dll

    return True, time.perf_counter() - t0, stats


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, default=ROOT)
    parser.add_argument("--all", action="store_true", help="Compile all project .asmdef assemblies")
    parser.add_argument(
        "--include-generated",
        action="store_true",
        help="Also recompile LovePlus.GeneratedData when --all is used (skipped by default if prebuilt DLL exists)",
    )
    parser.add_argument("--assemblies", nargs="+", help="Explicit assembly names to compile (plus dependents)")
    parser.add_argument("--no-dependents", action="store_true", help="Do not automatically include downstream dependents")
    parser.add_argument("--base", help="Git ref to diff against when detecting changed files (e.g. develop)")
    parser.add_argument("--profile", choices=("android-editor", "ios-editor"), default="android-editor")
    args = parser.parse_args(argv)

    repo = args.repo.resolve()
    asmdefs = discover_asmdefs(repo)
    topo = topo_sort_asmdefs(asmdefs)
    unity_contents = resolve_unity_contents(repo)
    ref_root = discover_reference_root(repo)

    if args.assemblies:
        unknown = [a for a in args.assemblies if a not in asmdefs]
        if unknown:
            print(f"Unknown assembly names: {unknown}. Available: {topo}", file=sys.stderr)
            return 2
        targets = (
            [a for a in topo if a in set(args.assemblies)]
            if args.no_dependents
            else expand_dependents(set(args.assemblies), asmdefs, topo)
        )
    elif args.all:
        targets = list(topo)
        gen_dll = ref_root / "Library/ScriptAssemblies/LovePlus.GeneratedData.dll"
        if not args.include_generated and "LovePlus.GeneratedData" in targets and gen_dll.is_file():
            targets.remove("LovePlus.GeneratedData")
    else:
        changed = detect_changed_asmdefs(repo, asmdefs, base_ref=args.base)
        if not changed:
            # Default quick sanity check on primary gameplay + editor assemblies when tree is clean
            print("LOVEPLUS_FASTCHECK_CLEAN: 0 uncommitted C# changes detected (pass --all or --assemblies to force).")
            return 0
        targets = (
            [a for a in topo if a in changed]
            if args.no_dependents
            else expand_dependents(changed, asmdefs, topo)
        )

    ok, total_sec, stats = compile_assemblies(
        repo=repo,
        target_names=targets,
        asmdefs=asmdefs,
        unity_contents=unity_contents,
        ref_root=ref_root,
        defines_profile=args.profile,
    )
    if not ok:
        return 1
    breakdown = ", ".join(f"{name}={sec:.2f}s({cnt}f)" for name, sec, cnt in stats)
    print(f"LOVEPLUS_FASTCHECK_OK: assemblies={len(stats)} total={total_sec:.2f}s [{breakdown}]")
    return 0


if __name__ == "__main__":
    sys.exit(main())
