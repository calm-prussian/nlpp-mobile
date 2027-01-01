"""Regression tests for idle Lover Home minute-tick RTC interrupt polling (Issue #51).

1. Always-run C# source-wiring tests verify that sitting idle on Lover Home
   dispatches ContinueLoverHome across minute boundaries (0x4da218 -> 0x4cfb24
   timer 7 -> 0x4daf48 -> 0x4b8630 case 7 refine_condition_rtc_event_interrupt,
   plus 0x4b3558 due actions and 0x4da218 appointments) instead of gating
   solely on !wasAvailable, and retries once blocking modals close.
2. When Unity Roslyn/Mono + compiled reference DLLs + local ROM/bootstrap data
   are available (via LOVEPLUS_TEST_REFERENCE_ROOT or the active checkout),
   compiles the full LovePlus.Demo assembly from source with Unity's C# 9 Roslyn
   compiler and runs LoverHomeRtcSmokeTest.VerifyNewYearEveScheduleAndCountdown
   across all three heroines without launching Unity batchmode.
"""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
import zlib


ROOT = Path(__file__).resolve().parents[1]
REFERENCE_ROOT = Path(os.environ.get("LOVEPLUS_TEST_REFERENCE_ROOT", ROOT))
UNITY = Path(
    os.environ.get(
        "LOVEPLUS_TEST_UNITY_CONTENTS",
        "/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents",
    )
)
MONO = UNITY / "MonoBleedingEdge"
DOTNET = UNITY / "NetCoreRuntime/dotnet"
ROSLYN_CSC = UNITY / "DotNetSdkRoslyn/csc.dll"
SCRIPT_ASSEMBLIES = REFERENCE_ROOT / "Library/ScriptAssemblies"
PACKAGE_CACHE = REFERENCE_ROOT / "Library/PackageCache"
NEWTONSOFT = (
    PACKAGE_CACHE / "com.unity.nuget.newtonsoft-json@3.2.1/Runtime/Newtonsoft.Json.dll"
)
TITLE_NATIVE = REFERENCE_ROOT / "unity-assets/bootstrap/LovePlusDemo/TitleNative.json"
CALENDAR_NATIVE = REFERENCE_ROOT / "unity-assets/bootstrap/LovePlusDemo/LoverCalendarNative.json"
ROM_INDEX = REFERENCE_ROOT / "resource/rom/rom-index.json"


def extract_method_body(source: str, signature: str) -> str:
    start = source.index(signature)
    arrow = source.find("=>", start)
    brace = source.find("{", start)
    if arrow != -1 and (brace == -1 or arrow < brace):
        end = source.index(";", arrow)
        return source[arrow + 2 : end]
    depth = 1
    for index in range(brace + 1, len(source)):
        depth += (source[index] == "{") - (source[index] == "}")
        if depth == 0:
            return source[brace + 1 : index]
    raise AssertionError(f"Method body is unterminated: {signature}")


def extract_rom_resource(index_path: Path, logical_resource: str) -> bytes:
    idx = json.loads(index_path.read_text(encoding="utf-8"))
    resource_root = index_path.parent.parent
    for entry in idx.get("entries", ()):
        if entry.get("resource") == logical_resource:
            pack_path = resource_root / entry["pack"]
            with pack_path.open("rb") as handle:
                handle.seek(entry["offset"])
                chunk = handle.read(entry["length"])
            compression = entry.get("compression", "none")
            if compression in ("none", "", None):
                return chunk
            if compression == "deflate":
                return zlib.decompress(chunk, -15)
            return zlib.decompress(chunk)
    raise KeyError(f"Missing ROM resource entry: {logical_resource}")


class LoverHomeIdleRtcPollWiringTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.home_ui = (
            ROOT / "Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.LoverHomeUi.cs"
        ).read_text(encoding="utf-8")
        cls.home = (
            ROOT / "Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.LoverHome.cs"
        ).read_text(encoding="utf-8")
        cls.interrupt = (
            ROOT / "Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.LoverHomeInterrupt.cs"
        ).read_text(encoding="utf-8")

    def test_idle_minute_tick_dispatches_events_when_already_available(self):
        body = extract_method_body(self.home_ui, "private void UpdateLoverHomeClock()")
        self.assertNotIn(
            "if (!wasAvailable && loverHomeNativeActionsAvailable) ContinueLoverHome",
            body,
            "UpdateLoverHomeClock must not suppress idle minute-tick RTC interrupts when Home was already available",
        )
        self.assertIn("if (minute != loverHomeClockMinute)", body)
        self.assertIn("if (minute == loverHomeIdlePollMinute || !IsLoverHomeIdleForClockPoll()) return;", body)
        self.assertIn("loverHomeIdlePollMinute = minute;", body)
        self.assertIn("if (loverHomeNativeActionsAvailable && !loverHomeAutoDispatchSuppressed)", body)
        self.assertIn("ContinueLoverHome(null, includeWakeupSoon: !wasAvailable);", body)

    def test_idle_poll_predicate_blocks_modals_overlays_and_ringing_phone(self):
        predicate = extract_method_body(self.home_ui, "private bool IsLoverHomeIdleForClockPoll()")
        for guard in (
            "storyModeSession?.StoryMode.Phase == LovePlusStoryModePhase.LoverHome",
            "!persistentSession.HasScheduledEventCheckpoint",
            "!LovePlusFriendTimeFlags.IsClockFrozen(persistentSession.ScenarioState)",
            "!scenarioSessionActive",
            "!IsScenarioRuntimeActive()",
            "!roomMenuTransition.IsPlaying",
            "roomSleepTransition?.IsRunning != true",
            "!LoverScheduleTransitionActive",
            "loverSaveDialog?.IsVisible != true",
            "endingSaveDialog?.IsVisible != true",
            "settingsOverlay?.IsVisible != true",
            "!IsHomeGuideVisible",
            "questRewardOverlay?.activeInHierarchy != true",
            "loverPasswordNoticeRoot?.activeInHierarchy != true",
            "storyFailureOverlay?.activeInHierarchy != true",
            "loverAllowanceNotice?.IsVisible != true",
            "friendProgressPanel?.IsVisible != true",
            "debugClockDialog?.IsVisible != true",
            "!IsLoverIncomingTelephoneRinging",
            "lplusHomeSession == null",
        ):
            with self.subTest(guard=guard):
                self.assertIn(guard, predicate)

    def test_show_lover_home_seeds_minute_watermarks_and_state0c_skips_wakeup_soon(self):
        show_body = extract_method_body(self.home, "private void ShowLoverHomeCore(bool suppressAutoDispatch)")
        self.assertIn("loverHomeAutoDispatchSuppressed = suppressAutoDispatch;", show_body)
        self.assertIn(
            "loverHomeClockMinute = loverHomeIdlePollMinute = homeClock.Ticks / TimeSpan.TicksPerMinute;",
            show_body,
        )
        continue_body = extract_method_body(
            self.home, "private void ContinueLoverHome(string clockFailure, bool includeWakeupSoon = true)"
        )
        self.assertIn("!TryDispatchLoverHomeInterrupt(includeWakeupSoon)", continue_body)
        interrupt_body = extract_method_body(
            self.interrupt, "private bool TryDispatchLoverHomeInterrupt(bool includeWakeupSoon = true)"
        )
        self.assertIn("(includeWakeupSoon && !loverWakeupSoonEvaluated)", interrupt_body)


REQUIRED_RUNTIME_FILES = (
    MONO / "bin/mono",
    DOTNET,
    ROSLYN_CSC,
    SCRIPT_ASSEMBLIES / "LovePlus.Runtime.dll",
    SCRIPT_ASSEMBLIES / "LovePlus.Demo.dll",
    SCRIPT_ASSEMBLIES / "LovePlus.GeneratedData.dll",
    SCRIPT_ASSEMBLIES / "UnityEngine.UI.dll",
    NEWTONSOFT,
    TITLE_NATIVE,
    CALENDAR_NATIVE,
    ROM_INDEX,
)


@unittest.skipUnless(
    all(path.is_file() for path in REQUIRED_RUNTIME_FILES),
    "Requires Unity Roslyn/Mono, compiled reference assemblies, bootstrap calendar JSON, and rom-index.json",
)
class OriginalNewYearCountdownContractTests(unittest.TestCase):
    def test_new_year_eve_schedule_diary_badges_and_2355_countdown_chain(self):
        harness_source = """
using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;

public static class NewYearEveCountdownHarness
{
    public static void Main(string[] args)
    {
        var titleJson = args[0];
        var calendarJson = args[1];
        var condFile = args[2];
        var refineFile = args[3];
        var tempDir = args[4];

        LovePlusTitleNativeDocument.PrepareResourceData(File.ReadAllText(titleJson));
        var calType = typeof(LovePlusLoverCalendar);
        var suppField = calType.GetField("supplement", BindingFlags.Static | BindingFlags.NonPublic);
        var supp = JsonConvert.DeserializeObject(File.ReadAllText(calendarJson), suppField.FieldType);
        suppField.SetValue(null, supp);

        var rowMapField = calType.GetField("supplementRowMap", BindingFlags.Static | BindingFlags.NonPublic);
        var descMapField = calType.GetField("supplementDescriptorMap", BindingFlags.Static | BindingFlags.NonPublic);
        var rowsObj = Activator.CreateInstance(rowMapField.FieldType);
        var rowAdd = rowMapField.FieldType.GetMethod("set_Item");
        var rowsArray = (Array)suppField.FieldType.GetField("rows").GetValue(supp);
        if (rowsArray != null)
        {
            foreach (var row in rowsArray)
            {
                var year = (int)row.GetType().GetField("year").GetValue(row);
                var query = (int)row.GetType().GetField("query").GetValue(row);
                rowAdd.Invoke(rowsObj, new object[] { ValueTuple.Create(year, query), row });
            }
        }
        rowMapField.SetValue(null, rowsObj);

        var descObj = Activator.CreateInstance(descMapField.FieldType);
        var descAdd = descMapField.FieldType.GetMethod("set_Item");
        var descArray = (Array)suppField.FieldType.GetField("descriptors").GetValue(supp);
        if (descArray != null)
        {
            foreach (var d in descArray)
            {
                var arg = (uint)d.GetType().GetField("argument").GetValue(d);
                descAdd.Invoke(descObj, new object[] { arg, d });
            }
        }
        descMapField.SetValue(null, descObj);

        var db = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(condFile));
        var sleepResolver = new LovePlusLoverSleepEventResolver(db, File.ReadAllBytes(refineFile));

        LoverHomeRtcSmokeTest.VerifyNewYearEveScheduleAndCountdown(tempDir, sleepResolver, db);
        Console.WriteLine("LOVEPLUS_ISSUE51_NEWYEAR_COUNTDOWN_CONTRACT_OK");
    }
}
"""
        with tempfile.TemporaryDirectory(prefix="issue51-newyear-countdown-") as directory:
            out = Path(directory)
            cond_path = out / "condition_database.bytes"
            refine_path = out / "sleep_refine.bytes"
            cond_path.write_bytes(
                extract_rom_resource(
                    ROM_INDEX,
                    "LovePlusDemo/Runtime/FriendMode/condition_database",
                )
            )
            refine_path.write_bytes(
                extract_rom_resource(
                    ROM_INDEX,
                    "LovePlusDemo/Runtime/LoverMode/sleep_refine",
                )
            )
            harness_cs = out / "NewYearEveCountdownHarness.cs"
            harness_cs.write_text(harness_source, encoding="utf-8")
            for dll in (
                SCRIPT_ASSEMBLIES / "LovePlus.Runtime.dll",
                SCRIPT_ASSEMBLIES / "LovePlus.Demo.dll",
                SCRIPT_ASSEMBLIES / "LovePlus.GeneratedData.dll",
                SCRIPT_ASSEMBLIES / "UnityEngine.UI.dll",
                NEWTONSOFT,
            ):
                shutil.copy2(dll, out / dll.name)
            unity_modules = UNITY / "Managed/UnityEngine"
            exe = out / "harness.exe"
            cmd = [
                str(MONO / "bin/mono"),
                str(MONO / "lib/mono/4.5/csc.exe"),
                "-nologo",
                "-nowarn:0436",
                "-out:" + str(exe),
                "-r:" + str(out / "LovePlus.Runtime.dll"),
                "-r:" + str(out / "LovePlus.Demo.dll"),
                "-r:" + str(out / "LovePlus.GeneratedData.dll"),
                "-r:" + str(out / "UnityEngine.UI.dll"),
                "-r:" + str(out / NEWTONSOFT.name),
                "-r:" + str(unity_modules / "UnityEngine.CoreModule.dll"),
                "-r:" + str(unity_modules / "UnityEngine.JSONSerializeModule.dll"),
                "-r:" + str(MONO / "lib/mono/4.5/Facades/netstandard.dll"),
                str(ROOT / "Assets/LovePlusRuntime/Editor/LoverHomeRtcSmokeTest.cs"),
                str(ROOT / "Assets/LovePlusRuntime/Editor/RtcConditionReadersSmokeTest.cs"),
                str(ROOT / "Assets/LovePlusRuntime/Editor/LoverInterruptCheckpointSmokeTest.cs"),
                str(harness_cs),
            ]
            compiled = subprocess.run(cmd, capture_output=True, text=True)
            self.assertEqual(compiled.returncode, 0, compiled.stdout + compiled.stderr)
            run_dir = out / "saves"
            run_dir.mkdir()
            env = dict(
                os.environ,
                MONO_PATH=os.pathsep.join(
                    map(str, (out, SCRIPT_ASSEMBLIES, NEWTONSOFT.parent, unity_modules))
                ),
            )
            executed = subprocess.run(
                [
                    str(MONO / "bin/mono"),
                    str(exe),
                    str(TITLE_NATIVE),
                    str(CALENDAR_NATIVE),
                    str(cond_path),
                    str(refine_path),
                    str(run_dir),
                ],
                cwd=ROOT,
                env=env,
                capture_output=True,
                text=True,
            )
            self.assertEqual(executed.returncode, 0, executed.stdout + executed.stderr)
            self.assertIn("LOVEPLUS_ISSUE51_NEWYEAR_COUNTDOWN_CONTRACT_OK", executed.stdout)

    def test_loveplus_demo_assembly_compiles_cleanly_with_idle_poll_fix(self):
        unity_modules = UNITY / "Managed/UnityEngine"
        net_ref = UNITY / "NetStandard/ref/2.1.0/netstandard.dll"
        net_compat = UNITY / "NetStandard/compat/2.1.0/shims/netstandard"
        netfx_shims = UNITY / "NetStandard/compat/2.1.0/shims/netfx"
        with tempfile.TemporaryDirectory(prefix="issue51-demo-compile-") as directory:
            out_dll = Path(directory) / "LovePlus.Demo.dll"
            demo_sources = sorted((ROOT / "Assets/LovePlusDemo/Scripts").rglob("*.cs"))
            refs = [
                net_ref,
                SCRIPT_ASSEMBLIES / "LovePlus.GeneratedData.dll",
                SCRIPT_ASSEMBLIES / "LovePlus.Runtime.dll",
                SCRIPT_ASSEMBLIES / "glTFast.dll",
                SCRIPT_ASSEMBLIES / "Unity.InputSystem.dll",
                SCRIPT_ASSEMBLIES / "Unity.TextMeshPro.dll",
                SCRIPT_ASSEMBLIES / "UnityEngine.UI.dll",
                SCRIPT_ASSEMBLIES / "Unity.RenderPipelines.Universal.Runtime.dll",
                SCRIPT_ASSEMBLIES / "Unity.RenderPipelines.Core.Runtime.dll",
                SCRIPT_ASSEMBLIES / "YarnSpinner.Unity.dll",
                NEWTONSOFT,
                UNITY / "Managed/UnityEditor.dll",
            ]
            if net_compat.is_dir():
                refs.extend(sorted(net_compat.glob("*.dll")))
            if netfx_shims.is_dir():
                refs.extend(sorted(netfx_shims.glob("*.dll")))
            refs.extend(sorted(unity_modules.glob("UnityEngine*.dll")))
            if PACKAGE_CACHE.is_dir():
                refs.extend(sorted(PACKAGE_CACHE.rglob("YarnSpinner*.dll")))
            seen_names = set()
            unique_refs = []
            for ref in refs:
                if ref.is_file() and ref.name not in seen_names:
                    seen_names.add(ref.name)
                    unique_refs.append(ref)
            cmd = [
                str(DOTNET),
                str(ROSLYN_CSC),
                "-nologo",
                "-nostdlib",
                "-langversion:9.0",
                "-target:library",
                "-nowarn:0108,0414,0649,1701,1702,8632",
                "-define:UNITY_2022_3_OR_NEWER;UNITY_2022_3;UNITY_EDITOR",
                "-out:" + str(out_dll),
                *("-r:" + str(ref) for ref in unique_refs),
                *(str(src) for src in demo_sources),
            ]
            compiled = subprocess.run(cmd, capture_output=True, text=True)
            self.assertEqual(compiled.returncode, 0, compiled.stdout + compiled.stderr)
            self.assertTrue(out_dll.is_file())


if __name__ == "__main__":
    unittest.main()
