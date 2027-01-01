"""Production marker rules, legacy saves and captured third-day regression.

Compile current Unity code before running. Does not write source game evidence.
"""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

from tests._runtime_assemblies import runtime_assemblies

ROOT = Path(__file__).resolve().parents[1]
MONO = Path('/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MonoBleedingEdge')
ASSEMBLIES = ROOT / 'Library/ScriptAssemblies'
RUNTIME_ASSEMBLIES = runtime_assemblies(ROOT)
JSON_DLL = ROOT / 'Library/PackageCache/com.unity.nuget.newtonsoft-json@3.2.1/Runtime/Newtonsoft.Json.dll'
STAT = ROOT / 'unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes'
CAPTURE = ROOT / 'build/qa-nene-parity-20261111/unity-day03-saved-files/save01.json'


@unittest.skipUnless((MONO / 'bin/mono').exists() and JSON_DLL.exists() and STAT.exists() and
                     all(p.is_file() for p in RUNTIME_ASSEMBLIES),
                     'Requires original STAT and compiled current Unity runtime/Mono')
class FriendSchedulePreviewMarkerTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temp = tempfile.TemporaryDirectory(prefix='friend-schedule-marker-')
        cls.executable = Path(cls.temp.name) / 'marker.exe'
        unity = MONO.parent / 'Managed/UnityEngine'
        compiled = subprocess.run([str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/csc.exe'),
            '-nologo', '-out:' + str(cls.executable), *('-r:' + str(item) for item in RUNTIME_ASSEMBLIES),
            '-r:' + str(JSON_DLL), '-r:' + str(unity / 'UnityEngine.CoreModule.dll'),
            '-r:' + str(MONO / 'lib/mono/4.5/Facades/netstandard.dll'),
            str(ROOT / 'tests/fixtures/FriendSchedulePreviewMarkerHarness.cs')], capture_output=True, text=True)
        if compiled.returncode:
            cls.temp.cleanup()
            raise AssertionError(compiled.stdout + compiled.stderr)
        cls.env = dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (ASSEMBLIES, JSON_DLL.parent, unity))))

    @classmethod
    def tearDownClass(cls):
        cls.temp.cleanup()

    def run_harness(self, *args):
        result = subprocess.run([str(MONO / 'bin/mono'), str(self.executable), str(STAT), *map(str, args)],
                                env=self.env, capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        return result.stdout

    def test_original_preview_rules_copy_and_legacy_roundtrip(self):
        self.assertIn('LOVEPLUS_FRIEND_SCHEDULE_MARKER_RULES_OK', self.run_harness())

    @unittest.skipUnless(CAPTURE.exists(), 'Requires preserved natural third-day QA save')
    def test_captured_third_day_save_retains_event_and_changes_only_preview(self):
        self.assertIn('LOVEPLUS_FRIEND_SCHEDULE_MARKER_CAPTURE_OK', self.run_harness(CAPTURE))


if __name__ == '__main__':
    unittest.main()
