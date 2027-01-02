"""Camera partial history must fail before native or external-file publication."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from tests._runtime_assemblies import primary_runtime_assembly, runtime_assemblies
from tests.test_lover_skinship_compatibility import ROOT, MONO, UNITY, NEWTONSOFT
from tools.LovePlusFastCheck import discover_reference_root

RUNTIME_ASSEMBLIES = runtime_assemblies(ROOT)
ASSEMBLY = primary_runtime_assembly(ROOT)
DISCOVERED_NEWTONSOFT = (
    NEWTONSOFT if NEWTONSOFT.is_file()
    else discover_reference_root(ROOT) / 'Library/PackageCache/com.unity.nuget.newtonsoft-json@3.2.1/Runtime/Newtonsoft.Json.dll'
)


@unittest.skipUnless(all(path.is_file() for path in (*RUNTIME_ASSEMBLIES, NEWTONSOFT, MONO / 'bin/mono')),
                     'Requires freshly compiled full Runtime and Unity Mono dependencies')
class CameraPartialRecordsTests(unittest.TestCase):
    def test_missing_dependencies_and_actual_photo_publication(self):
        with tempfile.TemporaryDirectory(prefix='camera-partial-runtime-') as directory:
            output = Path(directory)
            for source in (*RUNTIME_ASSEMBLIES, NEWTONSOFT):
                shutil.copy2(source, output / source.name)
            modules = UNITY / 'Managed/UnityEngine'
            executable = output / 'camera.exe'
            refs = (*(output / item.name for item in RUNTIME_ASSEMBLIES), output / NEWTONSOFT.name, modules / 'UnityEngine.CoreModule.dll',
                    MONO / 'lib/mono/4.5/Facades/netstandard.dll')
            result = subprocess.run([str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/csc.exe'), '-nologo',
                '-out:' + str(executable), *('-r:' + str(path) for path in refs),
                str(ROOT / 'tests/fixtures/CameraPartialRecordsHarness.cs')], capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            result = subprocess.run([str(MONO / 'bin/mono'), str(executable)], cwd=ROOT,
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (output, modules)))), capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn('CAMERA_PARTIAL_RECORDS_OK', result.stdout)
            print(result.stdout.strip())


@unittest.skipUnless(all(path.is_file() for path in (DISCOVERED_NEWTONSOFT, MONO / 'bin/mono', MONO / 'lib/mono/4.5/csc.exe')),
                     'Requires Unity Mono compiler and Newtonsoft.Json')
class PhotoAuditP1SourceRuntimeTests(unittest.TestCase):
    def test_3ds_readonly_cow_tombstone_photomail_and_word14_amplitude(self):
        harness_source = """
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LovePlus.Scenario;
using Newtonsoft.Json;

public static class PhotoAuditP1Harness
{
    private static void Need(bool ok, string msg) { if (!ok) throw new Exception(msg); }

    public static void Main()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "lp-p1-mono-" + Guid.NewGuid().ToString("N"));
        try
        {
            var slotPhotos = Path.Combine(tempRoot, "photographs", "save01");
            var imported3ds = Path.Combine(tempRoot, "save01.3ds", "photographs");
            Directory.CreateDirectory(imported3ds);

            var idUnknown = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            var idNormal = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
            var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0xFF, 0xD9 };

            void Seed(string id, int girl, bool unknownDate, string takenAt)
            {
                var d = Path.Combine(imported3ds, id);
                Directory.CreateDirectory(d);
                File.WriteAllBytes(Path.Combine(d, "photo.jpg"), jpeg);
                var r = new LovePlusPhotoRecord
                {
                    id = id,
                    girl = girl,
                    date_unknown = unknownDate,
                    taken_at = takenAt,
                    width = 400,
                    height = 240,
                    source = "3ds-album",
                    image_extension = ".jpg",
                    favorite = false,
                    is_new = true,
                    original_3ds_metadata = new byte[] { 9, 8, 7 },
                };
                File.WriteAllBytes(Path.Combine(d, "photo.json"), Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(r)));
            }

            Seed(idUnknown, -1, true, null);
            Seed(idNormal, 1, false, "2026-10-20T09:30:00.0000000");

            string Snap(string root) => string.Join("|",
                Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .Select(p => p.Substring(root.Length) + "=" + Convert.ToBase64String(File.ReadAllBytes(p))));

            var before3ds = Snap(imported3ds);
            var album = LovePlusPhotoAlbum.ForSlot(slotPhotos, imported3ds);
            Need(album.Read().Count == 2 && album.Read().All(e => e.IsAvailable), "initial 3ds read");

            // CoW MarkViewed & Update must never touch <slot>.3ds and must shadow roots[1].
            album.MarkViewed(idNormal);
            album.Update(idNormal, "凛子3DS", true);
            Need(Snap(imported3ds) == before3ds, "<slot>.3ds modified by MarkViewed/Update");
            var eNormal = album.Read().Single(e => e.Record.id == idNormal);
            Need(eNormal.IsAvailable && eNormal.Record.title == "凛子3DS" && eNormal.Record.favorite && eNormal.Record.is_new == false,
                "roots[0] CoW did not shadow roots[1]");

            // SetPhotoMail on girl=-1 / date_unknown=true must not throw FormatException in ReadDirectory.
            album.SetPhotoMail(idUnknown, true);
            Need(Snap(imported3ds) == before3ds, "<slot>.3ds modified by SetPhotoMail");
            var eMail = album.Read().Single(e => e.Record.id == idUnknown);
            Need(eMail.IsAvailable && eMail.Record.source == "photo-mail" && eMail.Record.original_source == "3ds-album",
                "SetPhotoMail(true) bricked unknown-date 3ds photo: " + eMail.Error);

            album.SetPhotoMail(idUnknown, false);
            var eRestored = album.Read().Single(e => e.Record.id == idUnknown);
            Need(eRestored.IsAvailable && eRestored.Record.source == "3ds-album", "SetPhotoMail(false) did not restore 3ds-album");

            // 200 camera album cap on SetPhotoMail(false).
            album.SetPhotoMail(idUnknown, true);
            var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jF6kAAAAASUVORK5CYII=");
            string lastSavedId = null;
            for (var i = 0; i < LovePlusPhotoAlbum.MaxCameraPhotographs - 1; i++)
                lastSavedId = album.Save(png, new DateTime(2026, 10, 21, 12, 0, 0).AddSeconds(i), 1, 1, 1, "camera").id;
            Need(album.CountCameraPhotographs() == 200, "expected 200 camera count");
            var threw = false;
            try { album.SetPhotoMail(idUnknown, false); } catch (InvalidOperationException) { threw = true; }
            Need(threw && album.CountCameraPhotographs() == 200, "200-cap was not enforced on SetPhotoMail(false)");

            Need(album.Delete(lastSavedId), "delete 1 camera photo");
            album.SetPhotoMail(idUnknown, false);
            Need(album.CountCameraPhotographs() == 200, "unmark after freeing 1 slot");

            // Delete 3ds photo writes tombstone in roots[0] without touching <slot>.3ds.
            Need(album.Delete(idUnknown) && !album.Delete(idUnknown), "tombstone delete");
            Need(Snap(imported3ds) == before3ds, "<slot>.3ds modified by Delete");
            Need(File.Exists(Path.Combine(slotPhotos, ".deleted-3ds-photos.json")), "missing tombstone file");
            Need(album.Read().All(e => e.Record.id != idUnknown), "tombstoned 3ds photo still visible");

            // Word 14 ('ワ' / '哇') recognition amplitude window -> EventFifteenWithAmplitude == true.
            var input = new LovePlusPhotographyInput();
            input.ObserveRecognitionActive(true);
            var win = LovePlusPhotographyInput.ResolveRecognitionAmplitudeWindow(
                new int[10], true, LovePlusPhotographyInput.SyntheticSpeechAmplitude);
            input.Update(true, true, 14, win, 1f / 60f);
            Need(input.EventFifteenWithAmplitude && !input.SustainedAmplitude, "word 14 EventFifteenWithAmplitude failed");

            Console.WriteLine("PHOTO_AUDIT_P1_MONO_OK");
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }
}
"""
        with tempfile.TemporaryDirectory(prefix='photo-p1-source-') as directory:
            output = Path(directory)
            shutil.copy2(DISCOVERED_NEWTONSOFT, output / DISCOVERED_NEWTONSOFT.name)
            harness_path = output / 'PhotoAuditP1Harness.cs'
            harness_path.write_text(harness_source, encoding='utf-8')
            executable = output / 'photo_p1.exe'
            refs = (output / DISCOVERED_NEWTONSOFT.name, MONO / 'lib/mono/4.5/Facades/netstandard.dll')
            sources = (
                ROOT / 'Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusPhotoAlbum.cs',
                ROOT / 'Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusPhotographyInput.cs',
                harness_path,
            )
            compile_res = subprocess.run(
                [str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/csc.exe'), '-nologo', '-langversion:latest',
                 '-out:' + str(executable), *('-r:' + str(r) for r in refs), *(str(s) for s in sources)],
                capture_output=True, text=True)
            self.assertEqual(compile_res.returncode, 0, compile_res.stdout + compile_res.stderr)
            run_res = subprocess.run(
                [str(MONO / 'bin/mono'), str(executable)],
                cwd=ROOT, env=dict(os.environ, MONO_PATH=str(output)),
                capture_output=True, text=True)
            self.assertEqual(run_res.returncode, 0, run_res.stdout + run_res.stderr)
            self.assertIn('PHOTO_AUDIT_P1_MONO_OK', run_res.stdout)

