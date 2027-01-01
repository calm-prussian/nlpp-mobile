"""Exercise current full runtime history owners without starting Unity."""
import os
import json
import hashlib
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

from tests._runtime_assemblies import editor_assemblies, primary_runtime_assembly, runtime_assemblies
from tests.test_lover_skinship_compatibility import ROOT, MONO, UNITY, NEWTONSOFT

RUNTIME_ASSEMBLIES = runtime_assemblies(ROOT)
EDITOR_ASSEMBLIES = editor_assemblies(ROOT)
ASSEMBLY = primary_runtime_assembly(ROOT)
EDITOR_ASSEMBLY = EDITOR_ASSEMBLIES[0]


@unittest.skipUnless(all(path.is_file() for path in (*RUNTIME_ASSEMBLIES, *EDITOR_ASSEMBLIES, NEWTONSOFT, MONO / "bin/mono")),
                     "Requires matching freshly compiled runtime/Editor and Unity Mono dependency DLLs")
class LoverHistoryCompatibilityTests(unittest.TestCase):
    def test_partial_records_and_new_receipts(self):
        self.run_harness("partial")

    def test_partial_archive_and_send_history(self):
        self.run_harness("archive-partial")

    def test_partial_mail_records_and_transaction_guards(self):
        self.run_harness("mail-partial")

    @unittest.skipUnless(
        bool(os.environ.get("LOVEPLUS_TEST_SCHEDULED_RESOURCES"))
        and (Path(os.environ["LOVEPLUS_TEST_SCHEDULED_RESOURCES"]) / "TitleNative.json").is_file(),
        "Requires LOVEPLUS_TEST_SCHEDULED_RESOURCES with prepared TitleNative.json fixture",
    )
    def test_partial_incoming_telephone_records(self):
        self.run_harness("incoming-partial")

    @unittest.skipUnless((ROOT / "tools/data/lover_incoming_native.json").is_file(),
                         "Requires local tools/data/lover_incoming_native.json proof fixture")
    def test_incoming_telephone_records_match_original(self):
        self.run_harness("incoming-native")

    @unittest.skipUnless((ROOT / "tools/data/lover_food_menu_task_native.json").is_file(),
                         "Requires local tools/data/lover_food_menu_task_native.json proof fixture")
    def test_partial_shared_stock_and_coupons(self):
        self.run_harness("stock-partial")

    @unittest.skipUnless((ROOT / "tools/data/lover_food_menu_task_native.json").is_file(),
                         "Requires local tools/data/lover_food_menu_task_native.json proof fixture")
    def test_shared_stock_and_coupons_match_original(self):
        self.run_harness("stock-native")

    def test_partial_web_read_records_preserve_unknown_flags(self):
        self.run_harness("web-partial")

    @unittest.skipUnless((ROOT / "tools/data/local_web_native.json").is_file(),
                         "Requires local tools/data/local_web_native.json proof fixture")
    def test_web_read_records_match_original(self):
        self.run_harness("web-native")

    def test_partial_ringtones_preserve_preferences(self):
        self.run_harness("ringtone-partial")

    @unittest.skipUnless((ROOT / "tools/data/ringtone_native.json").is_file(),
                         "Requires local tools/data/ringtone_native.json proof fixture")
    def test_ringtone_values_match_original(self):
        self.run_harness("ringtone-native")

    @unittest.skipUnless((ROOT / "tools/data/lover_mail_notification_native.json").is_file(),
                         "Requires local tools/data/lover_mail_notification_native.json proof fixture")
    def test_mail_receipts_and_replies_match_original(self):
        self.run_harness("mail-native")

    @unittest.skipUnless((ROOT / "tools/data/lover_date_archive_native.json").is_file(),
                         "Requires local tools/data/lover_date_archive_native.json proof fixture")
    def test_archive_qualifications_and_kiss_outcomes_match_original(self):
        self.run_harness("archive-native")

    @unittest.skipUnless((ROOT / "tools/data/lover_fashion_lifecycle_native.json").is_file(),
                         "Requires local tools/data/lover_fashion_lifecycle_native.json proof fixture")
    def test_complete_records_match_original_proofs(self):
        self.run_harness("native")

    @unittest.skipUnless((ROOT / "tools/data/lover_date_results_native.json").is_file(),
                         "Requires local tools/data/lover_date_results_native.json proof fixture")
    def test_partial_date_counters_and_original_boundaries(self):
        self.run_harness("counters")

    def test_partial_received_gifts_do_not_invent_history(self):
        self.run_harness("received-partial")

    @unittest.skipUnless((ROOT / "tools/data/lover_received_gift_native.json").is_file(),
                         "Requires local tools/data/lover_received_gift_native.json proof fixture")
    def test_received_gifts_match_original_commands_and_effects(self):
        self.run_harness("received-native")

    def test_partial_special_items_and_unlock_atomicity(self):
        self.run_harness("special-partial")

    @unittest.skipUnless((ROOT / "tools/data/lover_special_item_native.json").is_file(),
                         "Requires local tools/data/lover_special_item_native.json proof fixture")
    def test_special_item_acquisition_and_thresholds_match_original(self):
        self.run_harness("special-native")

    @unittest.skipUnless((ROOT / "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes").is_file(),
                         "Requires prepared original condition database for real Retrospect transitions")
    def test_retrospect_player_swap_keeps_history_contracts(self):
        self.run_harness("retrospect")

    def run_harness(self, mode):
        with tempfile.TemporaryDirectory(prefix="lover-history-") as directory:
            output = Path(directory)
            if mode == "received-native":
                from tools.LovePlusLoverQuizCatalog import build_catalog
                (output / "quiz.json").write_text(json.dumps(build_catalog()))
            if mode.startswith(("mail-", "ringtone-")):
                from tools.LovePlusMailWebUiBuild import ringtone_contract
                (output / "ringtones.json").write_text(json.dumps(ringtone_contract()))
            if mode.startswith("mail-"):
                for name, expected in (("condition", "8b193ea13ff762132cef9e99b89420b9fbd8281bb32899230cf16a23360332de"),
                    ("sendinfo", "6ffa1c9533cbcc54b0a80bbfba4bd72bd0e9540da9c75624e6d3a15749eef40d")):
                    source = ROOT / "extracted/partition0/romfs/Image/Package_00092" / (name + ".mlp")
                    self.assertEqual(hashlib.sha256(source.read_bytes()).hexdigest(), expected)
                    shutil.copy2(source, output / source.name)
            for source in (*RUNTIME_ASSEMBLIES, *EDITOR_ASSEMBLIES, NEWTONSOFT):
                shutil.copy2(source, output / source.name)
            modules = UNITY / "Managed/UnityEngine"
            references = (*(output / item.name for item in RUNTIME_ASSEMBLIES),
                          *(output / item.name for item in EDITOR_ASSEMBLIES),
                          output / NEWTONSOFT.name,
                          modules / "UnityEngine.CoreModule.dll", modules / "UnityEditor.CoreModule.dll",
                          MONO / "lib/mono/4.5/Facades/netstandard.dll")
            executable = output / "history.exe"
            compiled = subprocess.run([str(MONO / "bin/mono"), str(MONO / "lib/mono/4.5/csc.exe"),
                "-nologo", "-define:UNITY_EDITOR", "-out:" + str(executable), *("-r:" + str(path) for path in references),
                str(ROOT / "tests/fixtures/LoverHistoryCompatibilityHarness.cs"),
                str(ROOT / "tests/fixtures/LoverArchiveCompatibilityHarness.cs"),
                str(ROOT / "tests/fixtures/LoverMailCompatibilityHarness.cs"),
                str(ROOT / "tests/fixtures/LoverRingtoneCompatibilityHarness.cs"),
                str(ROOT / "tests/fixtures/LoverWebReadCompatibilityHarness.cs"),
                str(ROOT / "tests/fixtures/LoverStockCompatibilityHarness.cs"),
                str(ROOT / "tests/fixtures/LoverTelephoneCompatibilityHarness.cs"),
                str(ROOT / "tests/fixtures/LoverCounterCompatibilityHarness.cs"),
                str(ROOT / "tests/fixtures/LoverReceivedGiftCompatibilityHarness.cs"),
                str(ROOT / "tests/fixtures/LoverSpecialItemCompatibilityHarness.cs")], capture_output=True, text=True)
            self.assertEqual(compiled.returncode, 0, compiled.stdout + compiled.stderr)
            result = subprocess.run([str(MONO / "bin/mono"), str(executable), str(ROOT), mode],
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (output, modules)))),
                capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("LOVEPLUS_HISTORY_" + mode.upper() + "_OK", result.stdout)
            print(result.stdout.strip())


if __name__ == "__main__":
    unittest.main()
