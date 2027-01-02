#!/usr/bin/env python3
"""Fast indexed query CLI for local 3DS reverse-engineering exports and C# mappings.

Eliminates multi-turn ad-hoc disassemblers, 40+ MB raw CSV scans, and LLM context
bloat when verifying original 3DS mechanics against Unity C# implementations.

All data is read strictly at runtime from local gitignored directories
(`extracted/`, `resource/rom/`) and cached in disposable `Builds/tmp/original-index.sqlite`.
Zero copyrighted material or machine-specific paths are stored in the repository.

Examples:
  python3 -m tools.LovePlusOriginalQuery status
  python3 -m tools.LovePlusOriginalQuery func 0x4da218 --max-lines 80
  python3 -m tools.LovePlusOriginalQuery csharp LoverPhotography
  python3 -m tools.LovePlusOriginalQuery csharp 0x40bcd4
  python3 -m tools.LovePlusOriginalQuery xref 0x40628c --limit 30
  python3 -m tools.LovePlusOriginalQuery string refine_condition
  python3 -m tools.LovePlusOriginalQuery token 0x140076057f000000
  python3 -m tools.LovePlusOriginalQuery condition --selector 99
  python3 -m tools.LovePlusOriginalQuery condition --root rtc_event_interrupt
  python3 -m tools.LovePlusOriginalQuery condition --audit-selectors
  python3 -m tools.LovePlusOriginalQuery script t118 --obj 149 --max-lines 80
"""
from __future__ import annotations

import argparse
import csv
import json
import mmap
import os
from pathlib import Path
import re
import sqlite3
import struct
import subprocess
import sys
import time
import zlib

ROOT = Path(__file__).resolve().parents[1]
INDEX_SCHEMA_VERSION = 1

HEX_ADDR_RE = re.compile(r"\b(?:0x([0-9a-fA-F]{5,8})|FUN_00([0-9a-fA-F]{6}))\b")
CS_CASE_SELECTOR_RE = re.compile(r"\bcase\s+(\d{1,3})\s*:")
REFINE_UTF16_RE = re.compile(rb"(?:r\x00e\x00f\x00i\x00n\x00e\x00_\x00(?:[a-z0-9_]\x00)+)")


def discover_asset_root(repo: Path = ROOT) -> Path:
    """Locate local gitignored extracted/ & resource/ even from inside a child git worktree."""
    override = os.environ.get("LOVEPLUS_ORIGINAL_DATA_ROOT")
    if override:
        return Path(override).resolve()
    if (repo / "extracted").exists() or (repo / "resource/rom").exists():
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
                if (candidate / "extracted").exists() or (candidate / "resource/rom").exists():
                    return candidate
    except Exception:
        pass
    return repo


def default_db_path(repo: Path = ROOT) -> Path:
    override = os.environ.get("LOVEPLUS_ORIGINAL_INDEX_DB")
    if override:
        return Path(override).resolve()
    asset_root = discover_asset_root(repo)
    return asset_root / "Builds/tmp/original-index.sqlite"


def parse_addr(text: str) -> int | None:
    cleaned = text.strip()
    if cleaned.upper().startswith("FUN_"):
        cleaned = cleaned[4:]
    elif cleaned.lower().startswith("0x"):
        cleaned = cleaned[2:]
    if re.fullmatch(r"[0-9a-fA-F]{5,8}", cleaned):
        val = int(cleaned, 16)
        if 0x100000 <= val <= 0x9FFFFF:
            return val
    return None


def fmt_addr(addr: int) -> str:
    return f"0x{addr:08x}"


def ensure_index(repo: Path = ROOT, db_path: Path | None = None, force: bool = False) -> tuple[sqlite3.Connection, Path]:
    asset_root = discover_asset_root(repo)
    target_db = db_path or default_db_path(repo)
    target_db.parent.mkdir(parents=True, exist_ok=True)
    need_build = force or not target_db.is_file()
    conn = sqlite3.connect(str(target_db))
    conn.row_factory = sqlite3.Row
    if not need_build:
        try:
            row = conn.execute("SELECT value FROM meta WHERE key = 'schema_version'").fetchone()
            if not row or int(row["value"]) != INDEX_SCHEMA_VERSION:
                need_build = True
        except sqlite3.Error:
            need_build = True
    if need_build:
        conn.close()
        if target_db.exists():
            target_db.unlink()
        conn = sqlite3.connect(str(target_db))
        conn.row_factory = sqlite3.Row
        _build_sqlite_index(conn, repo=repo, asset_root=asset_root)
    return conn, asset_root


def _build_sqlite_index(conn: sqlite3.Connection, repo: Path, asset_root: Path) -> dict[str, int]:
    t0 = time.perf_counter()
    conn.executescript(
        """
        PRAGMA journal_mode = WAL;
        PRAGMA synchronous = NORMAL;
        CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
        CREATE TABLE functions (
            addr INTEGER PRIMARY KEY,
            end_addr INTEGER,
            size_bytes INTEGER,
            name TEXT NOT NULL,
            signature TEXT,
            c_relpath TEXT,
            warnings INTEGER DEFAULT 0
        );
        CREATE INDEX idx_functions_name ON functions(name);
        CREATE TABLE callgraph (
            caller_addr INTEGER NOT NULL,
            callee_addr INTEGER NOT NULL
        );
        CREATE INDEX idx_cg_caller ON callgraph(caller_addr);
        CREATE INDEX idx_cg_callee ON callgraph(callee_addr);
        CREATE TABLE xrefs (
            from_addr INTEGER NOT NULL,
            to_addr INTEGER NOT NULL,
            kind TEXT,
            from_func TEXT,
            to_sym TEXT
        );
        CREATE INDEX idx_xrefs_to ON xrefs(to_addr);
        CREATE INDEX idx_xrefs_from ON xrefs(from_addr);
        CREATE TABLE strings (
            addr INTEGER PRIMARY KEY,
            value TEXT NOT NULL,
            ref_count INTEGER DEFAULT 0
        );
        CREATE TABLE symbols (
            addr INTEGER NOT NULL,
            name TEXT NOT NULL,
            kind TEXT
        );
        CREATE INDEX idx_symbols_addr ON symbols(addr);
        CREATE INDEX idx_symbols_name ON symbols(name);
        CREATE TABLE csharp_refs (
            addr INTEGER NOT NULL,
            relpath TEXT NOT NULL,
            line INTEGER NOT NULL,
            snippet TEXT NOT NULL
        );
        CREATE INDEX idx_cs_addr ON csharp_refs(addr);
        CREATE INDEX idx_cs_path ON csharp_refs(relpath);
        CREATE TABLE sbin_routes (
            route_u64 TEXT NOT NULL,
            script_name TEXT NOT NULL,
            bank TEXT NOT NULL,
            object_index INTEGER NOT NULL
        );
        CREATE INDEX idx_routes_u64 ON sbin_routes(route_u64);
        CREATE INDEX idx_routes_script ON sbin_routes(script_name, object_index);
        """
    )

    counts: dict[str, int] = {}
    rea_dir = asset_root / "extracted/rea-code-bin/full"
    exp_dir = asset_root / "extracted/code-bin/exports"

    func_map: dict[int, list] = {}
    rea_csv = rea_dir / "functions.csv"
    if rea_csv.is_file():
        with rea_csv.open("r", encoding="utf-8", errors="replace", newline="") as f:
            for row in csv.DictReader(f):
                addr = parse_addr(row.get("address", ""))
                if addr is None:
                    continue
                func_map[addr] = [
                    addr,
                    None,
                    None,
                    row.get("name") or f"FUN_{addr:08x}",
                    None,
                    row.get("file") or "",
                    int(row.get("warning_count") or 0),
                ]

    exp_funcs = exp_dir / "functions.csv"
    if exp_funcs.is_file():
        with exp_funcs.open("r", encoding="utf-8", errors="replace", newline="") as f:
            for row in csv.DictReader(f):
                addr = parse_addr(row.get("entry", ""))
                if addr is None:
                    continue
                end_addr = parse_addr(row.get("end", ""))
                size_b = int(row["body_bytes"]) if (row.get("body_bytes") or "").isdigit() else None
                sig = row.get("signature") or None
                name = row.get("name") or f"FUN_{addr:08x}"
                if addr in func_map:
                    entry = func_map[addr]
                    entry[1] = end_addr
                    entry[2] = size_b
                    if entry[3].startswith("FUN_") and not name.startswith("FUN_"):
                        entry[3] = name
                    entry[4] = sig
                else:
                    func_map[addr] = [addr, end_addr, size_b, name, sig, "", 0]

    with conn:
        conn.executemany(
            "INSERT INTO functions VALUES (?, ?, ?, ?, ?, ?, ?)",
            func_map.values(),
        )
    counts["functions"] = len(func_map)

    cg_csv = exp_dir / "callgraph.csv"
    if cg_csv.is_file():
        batch = []
        total_cg = 0
        with cg_csv.open("r", encoding="utf-8", errors="replace", newline="") as f, conn:
            for row in csv.DictReader(f):
                ca = parse_addr(row.get("caller_entry", ""))
                ce = parse_addr(row.get("callee_entry", ""))
                if ca is not None and ce is not None:
                    batch.append((ca, ce))
                    if len(batch) >= 10000:
                        conn.executemany("INSERT INTO callgraph VALUES (?, ?)", batch)
                        total_cg += len(batch)
                        batch.clear()
            if batch:
                conn.executemany("INSERT INTO callgraph VALUES (?, ?)", batch)
                total_cg += len(batch)
        counts["callgraph"] = total_cg

    xrefs_csv = exp_dir / "xrefs.csv"
    if xrefs_csv.is_file():
        batch = []
        total_xr = 0
        with xrefs_csv.open("r", encoding="utf-8", errors="replace", newline="") as f, conn:
            for row in csv.DictReader(f):
                fa = parse_addr(row.get("from", ""))
                ta = parse_addr(row.get("to", ""))
                if fa is not None and ta is not None:
                    batch.append(
                        (
                            fa,
                            ta,
                            row.get("type") or "",
                            row.get("from_function") or "",
                            row.get("to_symbol") or "",
                        )
                    )
                    if len(batch) >= 20000:
                        conn.executemany("INSERT INTO xrefs VALUES (?, ?, ?, ?, ?)", batch)
                        total_xr += len(batch)
                        batch.clear()
            if batch:
                conn.executemany("INSERT INTO xrefs VALUES (?, ?, ?, ?, ?)", batch)
                total_xr += len(batch)
        counts["xrefs"] = total_xr

    strings_csv = exp_dir / "strings.csv"
    if strings_csv.is_file():
        rows = []
        with strings_csv.open("r", encoding="utf-8", errors="replace", newline="") as f:
            for row in csv.DictReader(f):
                addr = parse_addr(row.get("address", ""))
                if addr is not None:
                    rc = int(row["reference_count"]) if (row.get("reference_count") or "").isdigit() else 0
                    rows.append((addr, row.get("value") or "", rc))
        with conn:
            conn.executemany("INSERT OR REPLACE INTO strings VALUES (?, ?, ?)", rows)
        counts["strings"] = len(rows)

    symbols_csv = exp_dir / "symbols.csv"
    if symbols_csv.is_file():
        batch = []
        total_sym = 0
        with symbols_csv.open("r", encoding="utf-8", errors="replace", newline="") as f, conn:
            for row in csv.DictReader(f):
                name = row.get("name") or ""
                if not name or name.startswith(("LAB_", "DAT_", "UNK_", "switchD_")):
                    continue
                addr = parse_addr(row.get("address", ""))
                if addr is not None:
                    batch.append((addr, name, row.get("type") or ""))
                    if len(batch) >= 10000:
                        conn.executemany("INSERT INTO symbols VALUES (?, ?, ?)", batch)
                        total_sym += len(batch)
                        batch.clear()
            if batch:
                conn.executemany("INSERT INTO symbols VALUES (?, ?, ?)", batch)
                total_sym += len(batch)
        counts["symbols"] = total_sym

    # Index bidirectional C# <-> code.bin references from current repo Assets/
    cs_rows = []
    assets_dir = repo / "Assets"
    if assets_dir.is_dir():
        for cs_path in sorted(assets_dir.rglob("*.cs")):
            if cs_path.name.endswith(".Generated.cs"):
                continue
            rel = str(cs_path.relative_to(repo))
            try:
                lines = cs_path.read_text(encoding="utf-8", errors="replace").splitlines()
            except OSError:
                continue
            for idx, line in enumerate(lines, start=1):
                seen_line_addrs: set[int] = set()
                for m in HEX_ADDR_RE.finditer(line):
                    hex_part = m.group(1) or m.group(2)
                    val = int(hex_part, 16)
                    if 0x100000 <= val <= 0x8FFFFF and val not in seen_line_addrs:
                        seen_line_addrs.add(val)
                        cs_rows.append((val, rel, idx, line.strip()[:160]))
    with conn:
        conn.executemany("INSERT INTO csharp_refs VALUES (?, ?, ?, ?)", cs_rows)
    counts["csharp_refs"] = len(cs_rows)

    # Index 577 .sbin2 route headers (fast 16-byte record header scan without full SOB2 disassembly)
    sbin_rows = _scan_sbin_route_headers(asset_root)
    with conn:
        conn.executemany("INSERT INTO sbin_routes VALUES (?, ?, ?, ?)", sbin_rows)
    counts["sbin_routes"] = len(sbin_rows)

    elapsed = time.perf_counter() - t0
    with conn:
        conn.executemany(
            "INSERT INTO meta VALUES (?, ?)",
            [
                ("schema_version", str(INDEX_SCHEMA_VERSION)),
                ("build_seconds", f"{elapsed:.2f}"),
                ("counts_json", json.dumps(counts)),
            ],
        )
    return counts


def _scan_sbin_route_headers(asset_root: Path) -> list[tuple[str, str, str, int]]:
    """Read SBN2 container headers + record tables (no SOB2 body decode) in <0.1s."""
    script_roots = [
        asset_root / "extracted/partition0/romfs/script/bin",
        asset_root / "extracted/patch/script",
    ]
    seen_script_obj: set[tuple[str, int]] = set()
    rows: list[tuple[str, str, str, int]] = []
    for sroot in script_roots:
        if not sroot.is_dir():
            continue
        for path in sorted(sroot.rglob("*.sbin2")):
            if path.name.startswith("._"):
                continue
            try:
                raw = path.read_bytes()
            except OSError:
                continue
            if len(raw) < 16 or raw[:4] != b"SBN2":
                continue
            # SBN2 container header is 16 bytes; bytes 8..16 encrypted with container key (bytes 4..8)
            from tools.LovePlusScriptDisassembler import xor_crypt

            hdr = xor_crypt(raw[:16], 8, 16)
            count = struct.unpack_from(">I", hdr, 12)[0]
            end = 16 + count * 16
            if end > len(raw):
                continue
            script_stem = path.stem.lower()
            bank = path.parent.name
            for idx in range(count):
                if (script_stem, idx) in seen_script_obj:
                    continue
                rec_off = 16 + idx * 16
                # First 8 bytes of each SBN2 record are plaintext route identity (high, low)
                hi, lo = struct.unpack_from(">II", raw, rec_off)
                route_base = ((hi << 32) | (lo & 0xFFFF0000))
                rows.append((f"{route_base:016x}", script_stem, bank, idx))
                seen_script_obj.add((script_stem, idx))
    return rows


def resolve_token_map(conn: sqlite3.Connection) -> dict[str, tuple[str, int]]:
    rows = conn.execute("SELECT route_u64, script_name, object_index FROM sbin_routes").fetchall()
    return {r["route_u64"]: (r["script_name"], r["object_index"]) for r in rows}


def format_token64(token_u64: int, route_map: dict[str, tuple[str, int]]) -> str:
    base_key = f"{(token_u64 & 0xFFFFFFFFFFFF0000):016x}"
    entry_sel = token_u64 & 0xFFFF
    hit = route_map.get(base_key)
    if hit:
        return f"0x{token_u64:016x} ({hit[0]}.sbin2 obj[{hit[1]}] entry={entry_sel})"
    return f"0x{token_u64:016x}"


def load_rom_condition_blobs(asset_root: Path) -> tuple[bytes | None, bytes | None]:
    cond_bytes: bytes | None = None
    refine_bytes: bytes | None = None
    rom_index = asset_root / "resource/rom/rom-index.json"
    if rom_index.is_file():
        idx = json.loads(rom_index.read_text(encoding="utf-8"))
        res_root = rom_index.parent.parent
        wanted = {
            "LovePlusDemo/Runtime/FriendMode/condition_database": "cond",
            "LovePlusDemo/Runtime/LoverMode/sleep_refine": "refine",
        }
        for entry in idx.get("entries", ()):
            tag = wanted.get(entry.get("resource"))
            if not tag:
                continue
            pack_path = res_root / entry["pack"]
            if not pack_path.is_file():
                continue
            with pack_path.open("rb") as handle:
                handle.seek(entry["offset"])
                chunk = handle.read(entry["length"])
            comp = entry.get("compression", "none")
            if comp == "deflate":
                data = zlib.decompress(chunk, -15)
            elif comp not in ("none", "", None):
                data = zlib.decompress(chunk)
            else:
                data = chunk
            if tag == "cond":
                cond_bytes = data
            else:
                refine_bytes = data

    if cond_bytes is None:
        fallback = asset_root / "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"
        if fallback.is_file():
            cond_bytes = fallback.read_bytes()
    if refine_bytes is None:
        fallback_ref = asset_root / "unity-assets/content/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes"
        if fallback_ref.is_file():
            refine_bytes = fallback_ref.read_bytes()
        elif (asset_root / "extracted/partition0/romfs/img.bin").is_file():
            try:
                from tools.LovePlusLoverSleepContract import read_refine

                refine_bytes = read_refine(asset_root)
            except Exception:
                pass
    return refine_bytes, cond_bytes


def recover_refine_root_names(asset_root: Path) -> dict[str, str]:
    from tools.LovePlusFriendConditionContract import name_hash

    known = [
        "refine_condition_wakeup_soon",
        "refine_condition_rtc_event_interrupt",
        "refine_condition_fixed_icon",
        "refine_condition_schedule_main",
        "refine_condition_sleep_lovermode",
        "refine_condition_youthful",
        "refine_condition_add_command_quest",
        "refine_condition_add_command_study_session",
        "refine_condition_add_command_school_event",
        "refine_condition_add_command_reading_month",
        "refine_condition_face_to_face_talk",
        "refine_condition_school_talk",
    ]
    code_bin = asset_root / "extracted/partition0/exefs/code.bin"
    if code_bin.is_file():
        raw = code_bin.read_bytes()
        for m in REFINE_UTF16_RE.finditer(raw):
            try:
                known.append(m.group(0).decode("utf-16le"))
            except UnicodeDecodeError:
                pass
    return {f"{name_hash(name):08x}": name for name in set(known)}


def parse_chunk_sections(raw: bytes) -> dict[str, bytes]:
    sections: dict[str, bytes] = {}
    offset = 0
    while offset + 8 <= len(raw):
        tag = raw[offset : offset + 4]
        size = struct.unpack_from("<I", raw, offset + 4)[0]
        offset += 8
        if tag == b"\0\0\0\0":
            break
        sections[tag.decode("ascii")] = raw[offset : offset + size]
        offset += size
    return sections


def cmd_status(args: argparse.Namespace) -> int:
    t0 = time.perf_counter()
    conn, asset_root = ensure_index(ROOT, force=args.rebuild)
    meta = {r["key"]: r["value"] for r in conn.execute("SELECT key, value FROM meta").fetchall()}
    elapsed = (time.perf_counter() - t0) * 1000.0
    print(f"LOVEPLUS_ORIGINAL_INDEX_OK: query_open_ms={elapsed:.1f} build_s={meta.get('build_seconds', '?')}")
    print(f"  has_rea_decompiled_c: {(asset_root / 'extracted/rea-code-bin/full/functions').is_dir()}")
    print(f"  has_ghidra_exports:   {(asset_root / 'extracted/code-bin/exports').is_dir()}")
    print(f"  has_rom_index:        {(asset_root / 'resource/rom/rom-index.json').is_file()}")
    print(f"  counts:               {meta.get('counts_json', '{}')}")
    return 0


def cmd_func(args: argparse.Namespace) -> int:
    conn, asset_root = ensure_index(ROOT)
    addr = parse_addr(args.target)
    if addr is not None:
        row = conn.execute(
            "SELECT * FROM functions WHERE addr <= ? ORDER BY addr DESC LIMIT 1",
            (addr,),
        ).fetchone()
        if row and row["end_addr"] and addr > row["end_addr"] and row["addr"] != addr:
            exact = conn.execute("SELECT * FROM functions WHERE addr = ?", (addr,)).fetchone()
            row = exact or row
    else:
        row = conn.execute(
            "SELECT * FROM functions WHERE name = ? OR name LIKE ? ORDER BY addr LIMIT 1",
            (args.target, f"%{args.target}%"),
        ).fetchone()

    if not row:
        print(f"No function found matching '{args.target}'.")
        return 1

    faddr = int(row["addr"])
    end_str = fmt_addr(int(row["end_addr"])) if row["end_addr"] else "?"
    print(
        f"=== Function {row['name']} @ {fmt_addr(faddr)}..{end_str} "
        f"(bytes={row['size_bytes']}, warnings={row['warnings']}) ==="
    )
    if row["signature"]:
        print(f"Signature: {row['signature']}")

    # Show bidirectional C# references (including inside function body range)
    hi_addr = int(row["end_addr"]) if row["end_addr"] else faddr + max(int(row["size_bytes"] or 4) - 1, 0)
    cs_hits = conn.execute(
        "SELECT addr, relpath, line, snippet FROM csharp_refs WHERE addr BETWEEN ? AND ? ORDER BY relpath, line LIMIT 25",
        (faddr, hi_addr),
    ).fetchall()
    if cs_hits:
        print(f"C# References ({len(cs_hits)}):")
        for h in cs_hits:
            print(f"  [{fmt_addr(h['addr'])}] {h['relpath']}:{h['line']}: {h['snippet']}")
    else:
        print("C# References: (none citing this address range directly)")

    callers = conn.execute(
        """
        SELECT DISTINCT c.caller_addr, COALESCE(f.name, '') AS cname
        FROM callgraph c LEFT JOIN functions f ON f.addr = c.caller_addr
        WHERE c.callee_addr = ? ORDER BY c.caller_addr LIMIT 20
        """,
        (faddr,),
    ).fetchall()
    callees = conn.execute(
        """
        SELECT DISTINCT c.callee_addr, COALESCE(f.name, '') AS cname
        FROM callgraph c LEFT JOIN functions f ON f.addr = c.callee_addr
        WHERE c.caller_addr = ? ORDER BY c.callee_addr LIMIT 25
        """,
        (faddr,),
    ).fetchall()
    if callers:
        print("Callers: " + ", ".join(f"{fmt_addr(r['caller_addr'])}({r['cname']})" for r in callers))
    if callees:
        print("Callees: " + ", ".join(f"{fmt_addr(r['callee_addr'])}({r['cname']})" for r in callees))

    if args.no_code:
        return 0

    c_rel = row["c_relpath"] or f"functions/{faddr:08x}.c"
    c_path = asset_root / "extracted/rea-code-bin/full" / c_rel
    if not c_path.is_file():
        print("(Pre-decompiled C file not found locally under extracted/rea-code-bin/full/)")
        return 0

    lines = c_path.read_text(encoding="utf-8", errors="replace").splitlines()
    total = len(lines)
    if args.grep:
        pat = re.compile(args.grep, re.IGNORECASE)
        matched = [f"{i:4d}: {ln}" for i, ln in enumerate(lines, 1) if pat.search(ln)]
        print(f"--- Decompiled C ({total} lines total, {len(matched)} matching /{args.grep}/) ---")
        for ln in matched[: args.max_lines]:
            print(ln)
        if len(matched) > args.max_lines:
            print(f"... ({len(matched) - args.max_lines} more matches truncated; raise --max-lines)")
    else:
        start = max(1, args.start_line)
        end = min(total, start + args.max_lines - 1)
        print(f"--- Decompiled C (showing lines {start}..{end} of {total}) ---")
        for i in range(start, end + 1):
            print(f"{i:4d}: {lines[i - 1]}")
        if end < total:
            print(f"... ({total - end} lines remaining; pass --start-line {end + 1} or --grep <pattern>)")
    return 0


def cmd_xref(args: argparse.Namespace) -> int:
    conn, _ = ensure_index(ROOT)
    addr = parse_addr(args.addr)
    if addr is None:
        print(f"Invalid hex address: {args.addr}")
        return 1
    incoming = conn.execute(
        "SELECT from_addr, kind, from_func FROM xrefs WHERE to_addr = ? ORDER BY from_addr LIMIT ?",
        (addr, args.limit),
    ).fetchall()
    outgoing = conn.execute(
        "SELECT to_addr, kind, to_sym FROM xrefs WHERE from_addr = ? ORDER BY to_addr LIMIT ?",
        (addr, args.limit),
    ).fetchall()
    print(f"=== XREFs TO {fmt_addr(addr)} (showing up to {args.limit}, found {len(incoming)}) ===")
    for r in incoming:
        print(f"  <- {fmt_addr(r['from_addr'])} [{r['kind']}] in {r['from_func']}")
    if outgoing:
        print(f"=== XREFs FROM {fmt_addr(addr)} ({len(outgoing)}) ===")
        for r in outgoing:
            print(f"  -> {fmt_addr(r['to_addr'])} [{r['kind']}] {r['to_sym']}")
    return 0


def cmd_string(args: argparse.Namespace) -> int:
    conn, _ = ensure_index(ROOT)
    rows = conn.execute(
        "SELECT addr, value, ref_count FROM strings WHERE value LIKE ? ORDER BY ref_count DESC, addr LIMIT ?",
        (f"%{args.pattern}%", args.limit),
    ).fetchall()
    print(f"=== Strings matching '{args.pattern}' ({len(rows)} shown) ===")
    for r in rows:
        preview = r["value"].replace("\n", "\\n")[:120]
        print(f"  {fmt_addr(r['addr'])} (refs={r['ref_count']}): {preview}")
    return 0


def cmd_symbol(args: argparse.Namespace) -> int:
    conn, _ = ensure_index(ROOT)
    rows = conn.execute(
        "SELECT addr, name, kind FROM symbols WHERE name LIKE ? ORDER BY addr LIMIT ?",
        (f"%{args.pattern}%", args.limit),
    ).fetchall()
    print(f"=== Symbols matching '{args.pattern}' ({len(rows)} shown) ===")
    for r in rows:
        print(f"  {fmt_addr(r['addr'])} [{r['kind']}] {r['name']}")
    return 0


def cmd_csharp(args: argparse.Namespace) -> int:
    conn, _ = ensure_index(ROOT)
    addr = parse_addr(args.query)
    if addr is not None:
        fn = conn.execute(
            "SELECT addr, end_addr, name FROM functions WHERE addr <= ? ORDER BY addr DESC LIMIT 1",
            (addr,),
        ).fetchone()
        lo = int(fn["addr"]) if fn and fn["end_addr"] and addr <= int(fn["end_addr"]) else addr
        hi = int(fn["end_addr"]) if fn and fn["end_addr"] and addr <= int(fn["end_addr"]) else addr
        rows = conn.execute(
            "SELECT addr, relpath, line, snippet FROM csharp_refs WHERE addr BETWEEN ? AND ? ORDER BY relpath, line LIMIT ?",
            (lo, hi, args.limit),
        ).fetchall()
        label = f"{fmt_addr(addr)} (function {fn['name']} {fmt_addr(lo)}..{fmt_addr(hi)})" if lo != hi else fmt_addr(addr)
        print(f"=== C# references for {label} ({len(rows)} hits) ===")
        for r in rows:
            print(f"  [{fmt_addr(r['addr'])}] {r['relpath']}:{r['line']}: {r['snippet']}")
        return 0

    rows = conn.execute(
        """
        SELECT c.addr, COALESCE(f.name, '') AS fname, c.relpath, c.line, c.snippet
        FROM csharp_refs c LEFT JOIN functions f ON f.addr = c.addr
        WHERE c.relpath LIKE ? OR c.snippet LIKE ?
        ORDER BY c.relpath, c.line LIMIT ?
        """,
        (f"%{args.query}%", f"%{args.query}%", args.limit),
    ).fetchall()
    print(f"=== C# <-> code.bin citations matching '{args.query}' ({len(rows)} shown) ===")
    for r in rows:
        fn_tag = f" ({r['fname']})" if r["fname"] else ""
        print(f"  {fmt_addr(r['addr'])}{fn_tag} <- {r['relpath']}:{r['line']}: {r['snippet']}")
    return 0


def cmd_token(args: argparse.Namespace) -> int:
    conn, _ = ensure_index(ROOT)
    q = args.query.strip().lower()
    if q.startswith("0x"):
        q_hex = q[2:]
    else:
        q_hex = q
    if re.fullmatch(r"[0-9a-f]{12,16}", q_hex):
        val = int(q_hex, 16)
        rmap = resolve_token_map(conn)
        print(format_token64(val, rmap))
        return 0

    script_stem = q.removesuffix(".sbin2")
    if args.obj is not None:
        rows = conn.execute(
            "SELECT * FROM sbin_routes WHERE script_name = ? AND object_index = ?",
            (script_stem, args.obj),
        ).fetchall()
    else:
        rows = conn.execute(
            "SELECT * FROM sbin_routes WHERE script_name = ? ORDER BY object_index LIMIT ?",
            (script_stem, args.limit),
        ).fetchall()
    print(f"=== Route tokens for '{script_stem}' ({len(rows)} shown) ===")
    for r in rows:
        print(f"  obj[{r['object_index']:3d}] -> 0x{r['route_u64']} (bank={r['bank']})")
    return 0


def _collect_implemented_csharp_selectors(repo: Path) -> set[int]:
    implemented: set[int] = set()
    story_dir = repo / "Assets/LovePlusRuntime/Runtime/StoryMode"
    if not story_dir.is_dir():
        return implemented
    for cs in story_dir.glob("*Condition*.cs"):
        text = cs.read_text(encoding="utf-8", errors="replace")
        for m in CS_CASE_SELECTOR_RE.finditer(text):
            val = int(m.group(1))
            if 0 <= val <= 400:
                implemented.add(val)
    return implemented


def cmd_condition(args: argparse.Namespace) -> int:
    conn, asset_root = ensure_index(ROOT)
    refine_raw, cond_raw = load_rom_condition_blobs(asset_root)
    if refine_raw is None or cond_raw is None:
        print("Local sleep_refine / condition_database not found under resource/rom/ or extracted/.")
        return 1

    ref_sec = parse_chunk_sections(refine_raw)
    cond_sec = parse_chunk_sections(cond_raw)
    ref_nodes = list(struct.iter_unpack("<5H", ref_sec["NODE"]))
    ref_conds = list(struct.iter_unpack("<hhII", ref_sec["COND"]))
    ref_rbins = list(struct.iter_unpack("<3H", ref_sec["RBIN"]))
    ref_u16 = struct.unpack(f"<{len(ref_sec['U16B']) // 2}H", ref_sec["U16B"])
    ref_u32 = struct.unpack(f"<{len(ref_sec['U32B']) // 4}I", ref_sec["U32B"])
    ref_npos = list(struct.iter_unpack("<II", ref_sec["NPOS"]))

    db_nodes = list(struct.iter_unpack("<5H", cond_sec["NODE"]))
    db_conds = list(struct.iter_unpack("<hhII", cond_sec["COND"]))
    db_sinfs = list(struct.iter_unpack("<QIhBB", cond_sec["SINF"]))
    db_u16 = struct.unpack(f"<{len(cond_sec['U16B']) // 2}H", cond_sec["U16B"])
    db_npos = dict(struct.iter_unpack("<II", cond_sec["NPOS"]))

    root_names = recover_refine_root_names(asset_root)
    route_map = resolve_token_map(conn)

    def walk_stat_query(qhash: int) -> list[tuple[list[tuple[int, int, int, int]], tuple[int, int, int, int, int]]]:
        if qhash not in db_npos:
            return []
        base = db_npos[qhash] // 10
        out = []

        def visit(rel: int, chain: list[tuple[int, int, int, int]], seen: set[int]) -> None:
            if rel in seen:
                return
            pred_idx, cnt, at, child, _ = db_nodes[base + rel]
            nchain = chain + [db_conds[pred_idx]]
            for r_idx in db_u16[at : at + cnt]:
                out.append((nchain, db_sinfs[r_idx]))
            while child:
                visit(child, nchain, seen | {rel})
                child = db_nodes[base + child][4]

        rel = 0
        seen_sib: set[int] = set()
        while rel not in seen_sib:
            seen_sib.add(rel)
            visit(rel, [], set())
            rel = db_nodes[base + rel][4]
            if not rel:
                break
        return out

    def walk_refine_root(root_off: int) -> list[tuple[list[tuple[int, int, int, int]], int, int, list[int]]]:
        base = root_off // 10
        out = []

        def visit(rel: int, chain: list[tuple[int, int, int, int]], seen: set[int]) -> None:
            abs_idx = base + rel
            if abs_idx in seen:
                return
            pred_idx, cnt, at, child, _ = ref_nodes[abs_idx]
            nchain = chain + [ref_conds[pred_idx]]
            for rbin_idx in ref_u16[at : at + cnt]:
                subtype, length, start = ref_rbins[rbin_idx]
                qhashes = list(ref_u32[start : start + length])
                out.append((nchain, rbin_idx, subtype, qhashes))
            while child:
                visit(child, nchain, seen | {abs_idx})
                child = ref_nodes[base + child][4]

        rel = 0
        seen_sib: set[int] = set()
        while rel not in seen_sib:
            seen_sib.add(rel)
            visit(rel, [], set())
            rel = ref_nodes[base + rel][4]
            if not rel:
                break
        return out

    if args.audit_selectors:
        implemented = _collect_implemented_csharp_selectors(ROOT)
        all_db_sels = sorted({c[0] for c in db_conds} | {c[0] for c in ref_conds})
        missing = [s for s in all_db_sels if s not in implemented]
        print(
            f"=== Condition Selector Audit: ROM distinct={len(all_db_sels)}, "
            f"C# case-matched={len(implemented & set(all_db_sels))}, missing_in_case_scan={missing} ==="
        )
        for sel in missing:
            # Show which refine roots reference this selector
            hitting_roots = []
            for h_u32, r_off in ref_npos:
                rname = root_names.get(f"{h_u32:08x}", f"0x{h_u32:08x}")
                for rchain, _, subtype, qhashes in walk_refine_root(r_off):
                    if any(c[0] == sel for c in rchain):
                        hitting_roots.append(f"{rname}(refine,sub={subtype})")
                        break
                    found_q = False
                    for qh in qhashes:
                        for qchain, _ in walk_stat_query(qh):
                            if any(c[0] == sel for c in qchain):
                                hitting_roots.append(f"{rname}(stat=0x{qh:08x},sub={subtype})")
                                found_q = True
                                break
                        if found_q:
                            break
            print(f"  selector {sel:3d}: reachable_in_sleep_refine={hitting_roots or 'NO (standalone/CEC query only)'}")
        return 0

    if not args.root and args.selector is None and not args.token:
        print(f"=== sleep_refine Roots ({len(ref_npos)}) ===")
        for h_u32, r_off in ref_npos:
            h_hex = f"{h_u32:08x}"
            paths = walk_refine_root(r_off)
            subtypes = sorted({p[2] for p in paths})
            print(f"  0x{h_hex}  {root_names.get(h_hex, '<unnamed>'):42s} paths={len(paths):3d} subtypes={subtypes}")
        return 0

    shown = 0
    for h_u32, r_off in ref_npos:
        h_hex = f"{h_u32:08x}"
        rname = root_names.get(h_hex, f"0x{h_hex}")
        if args.root and args.root.lower() not in rname.lower() and args.root.lower() not in h_hex:
            continue
        for rchain, rbin_idx, subtype, qhashes in walk_refine_root(r_off):
            rchain_str = " & ".join(f"sel{c[0]}(op={c[1]},arg={c[2]},aux={c[3]})" for c in rchain)
            for qh in qhashes:
                for qchain, sinf in walk_stat_query(qh):
                    token_u64, ident, prio, ev, flag = sinf
                    tok_str = format_token64(token_u64, route_map)
                    if args.selector is not None:
                        if not (any(c[0] == args.selector for c in rchain) or any(c[0] == args.selector for c in qchain)):
                            continue
                    if args.token and args.token.lower() not in tok_str.lower():
                        continue
                    qchain_str = " & ".join(f"sel{c[0]}({c[1]},{c[2]},{c[3]})" for c in qchain)
                    print(
                        f"[{rname} RBIN#{rbin_idx} sub={subtype} q=0x{qh:08x}] prio={prio} id=0x{ident:x} -> {tok_str}\n"
                        f"  refine: {rchain_str}\n"
                        f"  query : {qchain_str}"
                    )
                    shown += 1
                    if shown >= args.limit:
                        print(f"... (reached --limit {args.limit})")
                        return 0
    if shown == 0:
        print("No matching condition paths found.")
    return 0


def cmd_script(args: argparse.Namespace) -> int:
    _, asset_root = ensure_index(ROOT)
    stem = args.name.strip().lower().removesuffix(".sbin2")
    candidates: list[Path] = []
    if not args.raw_jp:
        patch_p = asset_root / "extracted/patch/script" / f"{stem}.sbin2"
        if patch_p.is_file():
            candidates.append(patch_p)
    romfs_dir = asset_root / "extracted/partition0/romfs/script/bin"
    if romfs_dir.is_dir():
        candidates.extend(sorted(romfs_dir.rglob(f"{stem}.sbin2")))
    if not candidates:
        print(f"Script '{stem}.sbin2' not found under extracted/.")
        return 1

    target = candidates[0]
    from tools.LovePlusScriptDisassembler import Sbn2File, load_registry, render_sob2_text

    reg = load_registry(romfs_dir if romfs_dir.is_dir() else target.parent, None)
    container = Sbn2File.read(target, reg)
    if args.obj is None:
        print(f"=== {target.name} ({len(container.objects)} SOB2 objects, source={target.parent.name}) ===")
        for rec, sob in zip(container.records, container.objects):
            route_u64 = (rec.dispatch_route_high << 32) | (rec.dispatch_route_low & 0xFFFF0000)
            natives = [
                int(ins.operands["function_id"])
                for ins in sob.instructions
                if ins.opcode == 0x87
            ]
            uniq_nat = list(dict.fromkeys(natives))[:10]
            print(
                f"  obj[{sob.object_index:3d}] route=0x{route_u64:016x} "
                f"entries={len(sob.entry_points)} insns={len(sob.instructions):4d} native_fids={uniq_nat}"
            )
            if sob.object_index + 1 >= args.max_lines:
                print(f"  ... ({len(container.objects) - args.max_lines} more objects; pass --obj <N> or raise --max-lines)")
                break
        return 0

    if args.obj < 0 or args.obj >= len(container.objects):
        print(f"Object index {args.obj} out of range (0..{len(container.objects) - 1}).")
        return 1
    lines = render_sob2_text(container.objects[args.obj])
    start = max(1, args.start_line)
    end = min(len(lines), start + args.max_lines - 1)
    print(f"=== {target.name} obj[{args.obj}] (lines {start}..{end} of {len(lines)}, source={target.parent.name}) ===")
    for i in range(start, end + 1):
        print(lines[i - 1])
    if end < len(lines):
        print(f"... ({len(lines) - end} more lines; pass --start-line {end + 1} or raise --max-lines)")
    return 0


def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(description=__doc__)
    sub = p.add_subparsers(dest="command", required=True)

    s_st = sub.add_parser("status", help="Build/verify SQLite index in Builds/tmp/ and show counts")
    s_st.add_argument("--rebuild", action="store_true", help="Force rebuild of SQLite index")
    s_st.set_defaults(handler=cmd_status)

    s_fn = sub.add_parser("func", help="Inspect pre-decompiled code.bin function, callgraph, and C# refs")
    s_fn.add_argument("target", help="Hex address (0x4da218 / FUN_004da218) or function name substring")
    s_fn.add_argument("--start-line", type=int, default=1)
    s_fn.add_argument("--max-lines", type=int, default=90)
    s_fn.add_argument("--grep", help="Filter decompiled C lines by regex")
    s_fn.add_argument("--no-code", action="store_true", help="Show metadata, callgraph, and C# refs only")
    s_fn.set_defaults(handler=cmd_func)

    s_xr = sub.add_parser("xref", help="Query incoming/outgoing code & data xrefs in <5ms")
    s_xr.add_argument("addr", help="Hex address (e.g. 0x40628c)")
    s_xr.add_argument("--limit", type=int, default=40)
    s_xr.set_defaults(handler=cmd_xref)

    s_str = sub.add_parser("string", help="Search code.bin strings table")
    s_str.add_argument("pattern", help="Substring to match")
    s_str.add_argument("--limit", type=int, default=40)
    s_str.set_defaults(handler=cmd_string)

    s_sym = sub.add_parser("symbol", help="Search code.bin named symbols")
    s_sym.add_argument("pattern", help="Symbol substring")
    s_sym.add_argument("--limit", type=int, default=40)
    s_sym.set_defaults(handler=cmd_symbol)

    s_cs = sub.add_parser("csharp", help="Bidirectional C# <-> code.bin address citation search")
    s_cs.add_argument("query", help="Hex address (0x40bcd4) OR C# filename/code keyword (LoverPhotography)")
    s_cs.add_argument("--limit", type=int, default=50)
    s_cs.set_defaults(handler=cmd_csharp)

    s_tok = sub.add_parser("token", help="Decode 64-bit SBN2 route token <-> script name & object index")
    s_tok.add_argument("query", help="64-bit hex token (0x140076057f000000) or script name (t118)")
    s_tok.add_argument("--obj", type=int, help="Optional object index when querying by script name")
    s_tok.add_argument("--limit", type=int, default=50)
    s_tok.set_defaults(handler=cmd_token)

    s_cond = sub.add_parser("condition", help="Query sleep_refine & condition_database paths and selector parity")
    s_cond.add_argument("--root", help="Filter by sleep_refine root name or hex hash (e.g. rtc_event_interrupt)")
    s_cond.add_argument("--selector", type=int, help="Filter paths referencing a specific selector ID (e.g. 99)")
    s_cond.add_argument("--token", help="Filter paths whose target token/script matches substring (e.g. t118)")
    s_cond.add_argument("--audit-selectors", action="store_true", help="Audit all 242 ROM selectors against C#")
    s_cond.add_argument("--limit", type=int, default=30)
    s_cond.set_defaults(handler=cmd_condition)

    s_sc = sub.add_parser("script", help="Inspect .sbin2 object summary or bounded SOB2 disassembly")
    s_sc.add_argument("name", help="Script name (e.g. t118 or p971)")
    s_sc.add_argument("--obj", type=int, help="Disassemble specific SOB2 object index")
    s_sc.add_argument("--start-line", type=int, default=1)
    s_sc.add_argument("--max-lines", type=int, default=100)
    s_sc.add_argument("--raw-jp", action="store_true", help="Prefer unpatched romfs script over patch/script")
    s_sc.set_defaults(handler=cmd_script)
    return p


def main(argv: list[str] | None = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)
    return args.handler(args)


if __name__ == "__main__":
    sys.exit(main())
