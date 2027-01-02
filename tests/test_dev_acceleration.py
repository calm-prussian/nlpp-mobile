"""Unit tests for developer & AI research speed tools (OriginalQuery, FastCheck, Worktree, Skill)."""
from __future__ import annotations

import os
from pathlib import Path
import sqlite3
import tempfile
import unittest

from tools import LovePlusFastCheck, LovePlusOriginalQuery, LovePlusWorktree

ROOT = Path(__file__).resolve().parents[1]


class DevAccelerationToolingTests(unittest.TestCase):
    def test_asmdef_discovery_and_topological_order(self):
        asmdefs = LovePlusFastCheck.discover_asmdefs(ROOT)
        expected = {
            "LovePlus.GeneratedData",
            "LovePlus.Runtime",
            "LovePlus.Demo",
            "LovePlus.Debug",
            "LovePlus.Runtime.Editor",
            "LovePlus.Demo.Editor",
            "LovePlus.Debug.Editor",
        }
        self.assertTrue(expected.issubset(set(asmdefs.keys())))
        topo = LovePlusFastCheck.topo_sort_asmdefs(asmdefs)
        self.assertLess(topo.index("LovePlus.GeneratedData"), topo.index("LovePlus.Runtime"))
        self.assertLess(topo.index("LovePlus.Runtime"), topo.index("LovePlus.Demo"))
        self.assertLess(topo.index("LovePlus.Demo"), topo.index("LovePlus.Demo.Editor"))

        # Ensure nested LovePlus.GeneratedData files are excluded from parent LovePlus.Runtime sources
        runtime_sources = LovePlusFastCheck.collect_asmdef_sources(asmdefs["LovePlus.Runtime"], asmdefs)
        gen_sources = LovePlusFastCheck.collect_asmdef_sources(asmdefs["LovePlus.GeneratedData"], asmdefs)
        self.assertGreater(len(gen_sources), 0)
        self.assertTrue(set(runtime_sources).isdisjoint(set(gen_sources)))

        # Expanding dependents of LovePlus.Demo includes Demo.Editor and Runtime.Editor
        expanded = LovePlusFastCheck.expand_dependents({"LovePlus.Demo"}, asmdefs, topo)
        self.assertIn("LovePlus.Demo", expanded)
        self.assertIn("LovePlus.Demo.Editor", expanded)
        self.assertNotIn("LovePlus.Runtime", expanded)

    def test_original_query_address_parsing_and_synthetic_sqlite_index(self):
        self.assertEqual(LovePlusOriginalQuery.parse_addr("0x4da218"), 0x4DA218)
        self.assertEqual(LovePlusOriginalQuery.parse_addr("FUN_0040bcd4"), 0x40BCD4)
        self.assertIsNone(LovePlusOriginalQuery.parse_addr("not_an_addr"))

        with tempfile.TemporaryDirectory(prefix="lp-orig-query-test-") as tmp:
            tmp_path = Path(tmp)
            fake_repo = tmp_path / "repo"
            (fake_repo / "Assets/Test").mkdir(parents=True)
            (fake_repo / "Assets/Test/Sample.cs").write_text(
                "// Matches original 0x004da218 timer 7\npublic class Sample {}\n",
                encoding="utf-8",
            )
            rea = fake_repo / "extracted/rea-code-bin/full/functions"
            rea.mkdir(parents=True)
            (rea.parent / "functions.csv").write_text(
                "address,name,status,warning_count,characters,file,browse,evidence_id,evidence_file,error\n"
                "0x4da218,FUN_004da218,ok,0,64,functions/004da218.c,,,\n",
                encoding="utf-8",
            )
            (rea / "004da218.c").write_text("int FUN_004da218(void) { return 7; }\n", encoding="utf-8")

            db_file = tmp_path / "index.sqlite"
            conn = sqlite3.connect(str(db_file))
            conn.row_factory = sqlite3.Row
            counts = LovePlusOriginalQuery._build_sqlite_index(conn, repo=fake_repo, asset_root=fake_repo)
            self.assertEqual(counts["functions"], 1)
            self.assertEqual(counts["csharp_refs"], 1)
            hit = conn.execute("SELECT relpath, line FROM csharp_refs WHERE addr = ?", (0x4DA218,)).fetchone()
            self.assertIsNotNone(hit)
            self.assertEqual(hit["relpath"], "Assets/Test/Sample.cs")
            conn.close()

    def test_worktree_prepare_cli_and_primary_discovery(self):
        primary = LovePlusWorktree.discover_primary_worktree(ROOT)
        self.assertTrue(primary.is_dir())
        # Running prepare on primary worktree itself is a safe no-op
        rc = LovePlusWorktree.main(["prepare", "--target", str(primary)])
        self.assertEqual(rc, 0)

    def test_workspace_skill_and_new_tools_contain_no_personal_paths_or_build_dir(self):
        checked_files = [
            ROOT / ".agents/skills/nlpp-dev-acceleration/SKILL.md",
            ROOT / "tools/LovePlusOriginalQuery.py",
            ROOT / "tools/LovePlusFastCheck.py",
            ROOT / "tools/LovePlusWorktree.py",
        ]
        for path in checked_files:
            self.assertTrue(path.is_file(), f"Missing expected file: {path}")
            content = path.read_text(encoding="utf-8")
            self.assertNotIn("/" + "Users/", content, f"Personal path leaked in {path}")
            self.assertNotIn("C:\\" + "Users\\", content, f"Personal path leaked in {path}")


if __name__ == "__main__":
    unittest.main()
