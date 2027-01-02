"""Regression tests for Mail/SMS subsystem P1 & P2 audit fixes.

Covers:
1. [Mail-P1-1] Lover Home midnight missed-appointment rollover (deliverMail: true +
   follow-up DeliverLoverResultMail before ContinueLoverHome), modal/save-dialog guards
   on UpdateLoverResultMail(), and live polling inside loverNativeMailRoot (task 0x42).
2. [Mail-P1-2] White Day Eve 0x5c5 ('明天你记得吗？') Tomorrow(13) on March 13,
   [Mail-P2-1] UnlockedSlot null-schedule handling per FUN_00287e6c, and
   [Mail-P2-2] ClearDateReplyState on RTM kind == 15 submission per FUN_0027fe90.
3. [Mail-P1-3] Photo Mail slot-reuse attachment disambiguation (Problem A) and
   deleted-album-photo non-recapture / attachment pruning (Problem B).
4. [Mail-P1-4] 3DS Section 15 Retrospect mailbox isolation (0x3e36..0x3e85 & 0xa5f40003),
   staged Photo Mail slot restoration (0x2f2f), and town questionnaire state (0x3f04..0x3f05).
"""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
import zlib
from tools import LovePlusFastCheck as fc


ROOT = Path(__file__).resolve().parents[1]


def _resolve_reference_root() -> Path:
    env_root = os.environ.get("LOVEPLUS_TEST_REFERENCE_ROOT")
    if env_root:
        return Path(env_root)
    if (ROOT / "Library/ScriptAssemblies").is_dir():
        return ROOT
    try:
        out = subprocess.check_output(
            ["git", "worktree", "list", "--porcelain"],
            cwd=str(ROOT),
            text=True,
            stderr=subprocess.DEVNULL,
        )
        for line in out.splitlines():
            if line.startswith("worktree "):
                candidate = Path(line.split(" ", 1)[1].strip())
                if (candidate / "Library/ScriptAssemblies").is_dir():
                    return candidate
    except Exception:
        pass
    return ROOT


REFERENCE_ROOT = _resolve_reference_root()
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
RING_BOOTSTRAP = REFERENCE_ROOT / "unity-assets/bootstrap/LovePlusDemo/UI/Mail/ringtones.json"
ROM_INDEX = REFERENCE_ROOT / "resource/rom/rom-index.json"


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


class MailAuditSourceWiringTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.home_ui = (
            ROOT / "Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.LoverHomeUi.cs"
        ).read_text(encoding="utf-8")
        cls.lover_mail = (
            ROOT / "Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.LoverMail.cs"
        ).read_text(encoding="utf-8")
        cls.calendar_mail = (
            ROOT
            / "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusSkipMailEventSources.Calendar.cs"
        ).read_text(encoding="utf-8")
        cls.ordinary_delivery = (
            ROOT
            / "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusLoverResultMailDelivery.Ordinary.cs"
        ).read_text(encoding="utf-8")
        cls.comms = (
            ROOT
            / "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusFriendModeCommunications.cs"
        ).read_text(encoding="utf-8")
        cls.importer_mail = (
            ROOT
            / "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusOriginal3dsSaveImporter.Mail.cs"
        ).read_text(encoding="utf-8")

    def test_p1_1_midnight_rollover_and_mail_ui_live_poll_guards(self):
        clock_body = extract_method_body(self.home_ui, "private void UpdateLoverHomeClock()")
        self.assertNotIn("deliverMail: !wasAvailable", clock_body)
        self.assertIn("RefreshLoverHomeClockDeliveries(now, deliverMail: true);", clock_body)
        self.assertIn("DeliverLoverResultMail(now);", clock_body)
        self.assertIn("RefreshLoverHomeNewMarkers();", clock_body)

        guard_body = extract_method_body(self.lover_mail, "private bool IsLoverResultMailPollAllowed()")
        for required_guard in (
            "!loverHomeNativeActionsAvailable",
            "persistentSession.HasScheduledEventCheckpoint",
            "LovePlusFriendTimeFlags.IsClockFrozen(persistentSession.ScenarioState)",
            "loverSaveDialog?.IsVisible == true",
            "endingSaveDialog?.IsVisible == true",
            "settingsOverlay?.IsVisible == true",
            "IsHomeGuideVisible",
            "loverAllowanceNotice?.IsVisible == true",
            "debugClockDialog?.IsVisible == true",
            "loverNativeMailRoot != null && loverNativeMailRoot.activeInHierarchy",
            "return isHomeVisible || isNativeMailVisible;",
        ):
            with self.subTest(guard=required_guard):
                self.assertIn(required_guard, guard_body)

    def test_p1_2_and_p2_calendar_and_ordinary_delivery_rules(self):
        self.assertIn(
            "0x5c5 => Tomorrow(13) && Story(SchoolTripFlags),",
            self.calendar_mail,
        )
        self.assertNotIn("0x5c5 => Today(13)", self.calendar_mail)
        self.assertIn(
            "bool UnlockedSlot(int slot) => realtimeSchedule == null || realtimeSchedule.Record(slot).ExternalLocked == 0;",
            self.calendar_mail,
        )
        self.assertIn(
            "if (kind == 15)\n                        new LovePlusLoverMailDateEffects(state).ClearDateReplyState(progression.FriendMode.Communications.Mail);",
            self.ordinary_delivery,
        )

    def test_p1_3_photo_mail_attachment_disambiguation_and_no_phantom_recapture(self):
        self.assertIn("public string NativeAttachmentPhotoId", self.comms)
        self.assertIn("public bool NativeAttachmentCaptured", self.comms)
        self.assertIn("public bool NativeAttachmentPendingCapture", self.comms)
        self.assertIn("mail.StageNativeAttachmentCapture();", self.ordinary_delivery)
        self.assertIn("mail.ObserveCapturedAttachment(savedRecord.id);", self.lover_mail)
        self.assertIn("mail.ClearMissingCapturedAttachment();", self.lover_mail)
        self.assertIn("SyncDeletedPhotoMailAttachments", self.lover_mail)
        self.assertNotIn("pendingPhotoMailCaptureSlots", self.lover_mail)

    def test_p1_4_retrospect_mail_isolation_and_staged_photo_mail_import(self):
        retro_body = extract_method_body(
            self.importer_mail, "private static void ImportRetrospectMail("
        )
        self.assertNotIn("sharedNormalMail.contact_mail_flags", retro_body)
        self.assertNotIn("sharedNormalMail.contact_mail_receipt_history", retro_body)
        self.assertIn("U32(bytes, 0x3e7e)", retro_body)
        self.assertIn("0x3e36 + (girl * 6 + 5) * 4", retro_body)
        self.assertIn("RetrospectSentInOwnerSlotKey", retro_body)

        import_body = extract_method_body(
            self.importer_mail, "private static void ImportMail("
        )
        self.assertIn("bytes[0x2f2f]", import_body)
        self.assertIn("LovePlusPhotoMailRules.StageExplicit", import_body)
        self.assertIn("0x4c4d0e1bu", import_body)
        self.assertIn("0x4c4d0e1cu", import_body)


REQUIRED_HARNESS_FILES = (
    MONO / "bin/mono",
    DOTNET,
    ROSLYN_CSC,
    SCRIPT_ASSEMBLIES / "LovePlus.GeneratedData.dll",
    SCRIPT_ASSEMBLIES / "UnityEngine.UI.dll",
    NEWTONSOFT,
    TITLE_NATIVE,
    CALENDAR_NATIVE,
    ROM_INDEX,
)


@unittest.skipUnless(
    all(path.is_file() for path in REQUIRED_HARNESS_FILES),
    "Requires local Unity Roslyn/Mono, reference DLLs, and mail/calendar data assets",
)
class MailAuditCompiledRuntimeTests(unittest.TestCase):
    def test_compiled_mail_p1_and_p2_runtime_contracts(self):
        harness_code = r"""
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEngine;

public static class MailAuditRuntimeHarness
{
    // Valid 1x1 RGBA PNG header + IHDR + IDAT + IEND (68 bytes, >= 24 byte check in LovePlusPhotoAlbum).
    private static readonly byte[] MinimalPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==");

    public static void Main(string[] args)
    {
        var titleJsonPath = args[0];
        var calendarJsonPath = args[1];
        var conditionPath = args[2];
        var sendInfoPath = args[3];
        var ringtoneJsonPath = args[4];
        var tempDir = args[5];

        Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(tempDir, "saves"));
        LovePlusTitleNativeDocument.PrepareResourceData(File.ReadAllText(titleJsonPath));
        PrimeCalendarSupplement(File.ReadAllText(calendarJsonPath));
        PrimeRingtoneCatalog(File.ReadAllText(ringtoneJsonPath));
        var catalog = LovePlusFriendMailNativeCatalog.Parse(
            File.ReadAllBytes(conditionPath),
            File.ReadAllBytes(sendInfoPath));

        // Run all LovePlusRuntime P1/P2 assertions in LoverResultMailSmokeTest.VerifyMailAuditP1Fixes!
        LoverResultMailSmokeTest.VerifyMailAuditP1Fixes(catalog);

        // Run LovePlusDemoBootstrap Photo Mail Problem A (slot reuse) & Problem B (album deletion) tests!
        VerifyBootstrapPhotoMailSlotReuseAndDeletion(tempDir);

        Console.WriteLine("MAIL_AUDIT_RUNTIME_HARNESS_OK");
    }

    private static void PrimeCalendarSupplement(string json)
    {
        var calType = typeof(LovePlusLoverCalendar);
        var suppField = calType.GetField("supplement", BindingFlags.Static | BindingFlags.NonPublic);
        var supp = JsonConvert.DeserializeObject(json, suppField.FieldType);
        suppField.SetValue(null, supp);

        var rowMapField = calType.GetField("supplementRowMap", BindingFlags.Static | BindingFlags.NonPublic);
        var descMapField = calType.GetField("supplementDescriptorMap", BindingFlags.Static | BindingFlags.NonPublic);
        var rowsObj = Activator.CreateInstance(rowMapField.FieldType);
        var rowSet = rowMapField.FieldType.GetMethod("set_Item");
        var rowsArray = (Array)suppField.FieldType.GetField("rows").GetValue(supp);
        if (rowsArray != null)
        {
            foreach (var row in rowsArray)
            {
                var year = (int)row.GetType().GetField("year").GetValue(row);
                var query = (int)row.GetType().GetField("query").GetValue(row);
                rowSet.Invoke(rowsObj, new object[] { ValueTuple.Create(year, query), row });
            }
        }
        rowMapField.SetValue(null, rowsObj);

        var descObj = Activator.CreateInstance(descMapField.FieldType);
        var descSet = descMapField.FieldType.GetMethod("set_Item");
        var descArray = (Array)suppField.FieldType.GetField("descriptors").GetValue(supp);
        if (descArray != null)
        {
            foreach (var d in descArray)
            {
                var arg = (uint)d.GetType().GetField("argument").GetValue(d);
                descSet.Invoke(descObj, new object[] { arg, d });
            }
        }
        descMapField.SetValue(null, descObj);
    }

    private static void PrimeRingtoneCatalog(string json)
    {
        var rtType = typeof(LovePlusMailRingtoneState);
        var catField = rtType.GetField("contract", BindingFlags.Static | BindingFlags.NonPublic);
        var parsed = JsonConvert.DeserializeObject(json, catField.FieldType);
        catField.SetValue(null, parsed);
    }

    private static void VerifyBootstrapPhotoMailSlotReuseAndDeletion(string tempDir)
    {
        var albumDir = Path.Combine(tempDir, "photos");
        Directory.CreateDirectory(albumDir);
        var album = new LovePlusPhotoAlbum(albumDir);
        var state = new ScenarioGameState();
        var box = new LovePlusFriendModeCommunications();
        var pending = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);

        var binderType = typeof(LovePlusDemoBootstrap).Assembly.GetType(
            "LovePlus.Demo.LovePlusPhotoMailAttachmentBinder", throwOnError: true);
        var flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var readEntries = binderType.GetMethod("ReadPhotoMailEntries", flags);
        var resolveMethod = binderType.GetMethod("ResolveAttachment", flags);
        var syncMethod = binderType.GetMethod("SyncDeletedAttachments", flags);

        LovePlusPhotoAlbumEntry Resolve(LovePlusFriendMail mail)
        {
            var entries = (System.Collections.Generic.IReadOnlyList<LovePlusPhotoAlbumEntry>)
                readEntries.Invoke(null, new object[] { album });
            return (LovePlusPhotoAlbumEntry)resolveMethod.Invoke(
                null, new object[] { mail, state, box.Mail, entries, pending });
        }

        bool SyncDeleted()
        {
            var entries = (System.Collections.Generic.IReadOnlyList<LovePlusPhotoAlbumEntry>)
                readEntries.Invoke(null, new object[] { album });
            return (bool)syncMethod.Invoke(null, new object[] { box.Mail, entries, pending });
        }

        // Problem A1 (staged new mail reusing slot 0): Photo Mail #1 in slot 0 saves rec1, then mail1 is deleted.
        var clock1 = new DateTime(2026, 8, 23, 10, 15, 0);
        var mail1 = box.ReceiveNative(0, 0x58B, 1, 0);
        Require(mail1.NativeSlotIndex == 0, "Expected mail1 in physical slot 0.");
        mail1.ObserveNativeTimestamp(clock1);
        mail1.StageNativeAttachmentCapture();
        var rec1 = album.SaveGeneratedPhotoMail(MinimalPng, clock1, 0, 200, 200, mail1.NativeSlotIndex, "照片邮件 08/23 10:15");
        mail1.ObserveCapturedAttachment(rec1.id);
        var resolved1 = Resolve(mail1);
        Require(resolved1 != null && resolved1.Record.id == rec1.id, "mail1 failed to resolve its own captured photo.");

        // Delete mail1 in Mail UI (rec1 stays in PhotoAlbum with mail_slot_index == 0!).
        Require(box.Delete(mail1.Id), "Failed to delete mail1.");
        Require(album.Read().Any(e => e.Record.id == rec1.id && e.Record.mail_slot_index == 0),
            "rec1 should remain in PhotoAlbum after deleting mail1.");

        // New Photo Mail #2 arrives and reuses physical slot 0 (even same heroine & same timestamp!).
        var mail2 = box.ReceiveNative(0, 0x58E, 2, 0);
        Require(mail2.NativeSlotIndex == 0, "Expected mail2 to reuse physical slot 0.");
        mail2.ObserveNativeTimestamp(clock1);
        mail2.StageNativeAttachmentCapture();
        Require(Resolve(mail2) == null,
            "Problem A regression: newly arrived mail2 in reused slot 0 collided with deleted mail1's photo!");

        // Also verify legacy fallback (without StageNativeAttachmentCapture) rejects rec1 when timestamp or girl differs!
        var legacyUnbound = box.ReceiveNative(0, 0x58C, 2, 0);
        legacyUnbound.ObserveNativeTimestamp(new DateTime(2026, 9, 1, 12, 0, 0));
        legacyUnbound.ObserveNativeAttachment(true);
        Require(Resolve(legacyUnbound) == null,
            "Legacy fallback collided across mismatched receipt timestamps!");
        box.Delete(legacyUnbound.Id);

        // Capture/save rec2 into reused slot 0 and verify mail2 resolves rec2 (NOT rec1!).
        var clock2 = new DateTime(2026, 9, 14, 15, 20, 0);
        var rec2 = album.SaveGeneratedPhotoMail(MinimalPng, clock2, 0, 200, 200, mail2.NativeSlotIndex, "照片邮件 09/14 15:20");
        mail2.ObserveCapturedAttachment(rec2.id);
        var resolved2 = Resolve(mail2);
        Require(resolved2 != null && resolved2.Record.id == rec2.id,
            "Problem A regression: mail2 in reused slot 0 resolved rec1 instead of its own rec2!");

        // Problem B: User deletes rec2 in PhotoAlbum without deleting mail2.
        album.Delete(rec2.id);
        var pruned = SyncDeleted();
        Require(pruned && !mail2.NativeHasAttachment && mail2.NativeAttachmentCaptured && mail2.NativeAttachmentPhotoId == null,
            "Problem B regression: deleting photo in album did not prune mail2 attachment state or lost captured marker!");
        Require(Resolve(mail2) == null, "Deleted photo still resolved on mail2.");
    }

    private static void Require(bool ok, string msg)
    {
        if (!ok) throw new InvalidOperationException(msg);
    }
}
"""
        with tempfile.TemporaryDirectory(prefix="loveplus-mail-audit-test-") as tmp_str:
            tmp = Path(tmp_str)
            managed = UNITY / "Managed"
            engine_dir = managed / "UnityEngine"
            asmdefs = fc.discover_asmdefs(ROOT)
            ext_refs = fc.build_external_references(UNITY, REFERENCE_ROOT, editor=True)
            defines = (
                "UNITY_2022_3_OR_NEWER;UNITY_2022_3;UNITY_2022;UNITY_5_3_OR_NEWER;"
                "UNITY_2017_1_OR_NEWER;UNITY_2018_1_OR_NEWER;UNITY_2019_1_OR_NEWER;"
                "UNITY_2020_1_OR_NEWER;UNITY_2021_1_OR_NEWER;ENABLE_INPUT_SYSTEM;"
                "CSHARP_7_OR_LATER;CSHARP_7_3_OR_NEWER;UNITY_ANDROID;UNITY_EDITOR;UNITY_EDITOR_64;UNITY_EDITOR_OSX"
            )

            def compile_target(name: str, target_kind: str, sources, extra_refs, unsafe: bool = True):
                ext = "exe" if target_kind == "exe" else "dll"
                out_file = tmp / f"{name}.{ext}"
                rsp = tmp / f"{name}.rsp"
                lines = [
                    f"-target:{target_kind}",
                    "-langversion:9.0",
                    "-Deterministic",
                    "-nowarn:0169,0414,0649,1701,1702",
                    f"-define:{defines}",
                    f"-out:{out_file}",
                ]
                if unsafe:
                    lines.append("-unsafe")
                for r in [*ext_refs, *extra_refs]:
                    lines.append(f"-r:{r}")
                for s in sources:
                    lines.append(str(s))
                rsp.write_text("\n".join(lines), encoding="utf-8")
                proc = subprocess.run(
                    [str(DOTNET), str(ROSLYN_CSC), "-nologo", "-nostdlib", "-noconfig", f"@{rsp}"],
                    capture_output=True,
                    text=True,
                )
                if proc.returncode != 0:
                    self.fail(f"Failed compiling {name}:\n{proc.stdout}\n{proc.stderr}")
                return out_file

            gen_dll = SCRIPT_ASSEMBLIES / "LovePlus.GeneratedData.dll"
            runtime_sources = fc.collect_asmdef_sources(asmdefs["LovePlus.Runtime"], asmdefs)
            runtime_dll = compile_target("LovePlus.Runtime", "library", runtime_sources, [gen_dll])

            demo_sources = fc.collect_asmdef_sources(asmdefs["LovePlus.Demo"], asmdefs)
            demo_dll = compile_target("LovePlus.Demo", "library", demo_sources, [gen_dll, runtime_dll])

            harness_cs = tmp / "MailAuditRuntimeHarness.cs"
            harness_cs.write_text(harness_code, encoding="utf-8")
            smoke_cs = ROOT / "Assets/LovePlusRuntime/Editor/LoverResultMailSmokeTest.cs"
            exe_path = compile_target(
                "MailAuditRuntimeHarness",
                "exe",
                [smoke_cs, harness_cs],
                [gen_dll, runtime_dll, demo_dll],
            )

            mono_path = ":".join(
                [
                    str(tmp),
                    str(SCRIPT_ASSEMBLIES),
                    str(NEWTONSOFT.parent),
                    str(UNITY / "NetStandard/compat/2.1.0/shims/netstandard"),
                    str(UNITY / "NetStandard/compat/2.1.0/shims/netfx"),
                    str(engine_dir),
                    str(managed),
                    str(MONO / "lib/mono/4.7.1-api"),
                    str(MONO / "lib/mono/4.7.1-api/Facades"),
                ]
            )
            cond_file = tmp / "condition.bytes"
            send_file = tmp / "sendinfo.bytes"
            ring_file = tmp / "ringtones.json"
            cond_file.write_bytes(extract_rom_resource(ROM_INDEX, "LovePlusDemo/Runtime/Mail/condition"))
            send_file.write_bytes(extract_rom_resource(ROM_INDEX, "LovePlusDemo/Runtime/Mail/sendinfo"))
            if RING_BOOTSTRAP.is_file():
                ring_file.write_bytes(RING_BOOTSTRAP.read_bytes())
            else:
                ring_file.write_bytes(extract_rom_resource(ROM_INDEX, "LovePlusDemo/UI/Mail/ringtones"))

            env = dict(os.environ, MONO_PATH=mono_path)
            run_proc = subprocess.run(
                [
                    str(MONO / "bin/mono"),
                    str(exe_path),
                    str(TITLE_NATIVE),
                    str(CALENDAR_NATIVE),
                    str(cond_file),
                    str(send_file),
                    str(ring_file),
                    str(tmp / "work"),
                ],
                capture_output=True,
                text=True,
                env=env,
            )
            if run_proc.returncode != 0:
                self.fail(
                    f"MailAuditRuntimeHarness failed (rc={run_proc.returncode}):\n"
                    f"STDOUT:\n{run_proc.stdout}\nSTDERR:\n{run_proc.stderr}"
                )
            self.assertIn("MAIL_AUDIT_RUNTIME_HARNESS_OK", run_proc.stdout)


if __name__ == "__main__":
    unittest.main()
