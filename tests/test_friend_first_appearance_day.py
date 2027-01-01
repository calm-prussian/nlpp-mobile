"""Run the real C# directory/codec regression against compiled Unity runtime.

Compile the project first (or run FriendFirstAppearanceDaySmokeTest in Unity).
No game saves or production resources are written by this test.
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
STAT = ROOT / 'unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes'
JSON_DLL = ROOT / 'Library/PackageCache/com.unity.nuget.newtonsoft-json@3.2.1/Runtime/Newtonsoft.Json.dll'


@unittest.skipUnless((MONO / 'bin/mono').exists() and
                     all(p.is_file() for p in RUNTIME_ASSEMBLIES) and
                     JSON_DLL.exists() and STAT.exists(),
                     'Requires compiled Unity runtime, Mono, Newtonsoft and original STAT')
class FriendFirstAppearanceDayTests(unittest.TestCase):
    def test_original_day_gates_directory_selection_and_save_roundtrip(self):
        unity = MONO.parent / 'Managed/UnityEngine'
        with tempfile.TemporaryDirectory(prefix='friend-first-appearance-') as folder:
            executable = Path(folder) / 'regression.exe'
            compiled = subprocess.run([
                str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/csc.exe'),
                '-nologo', '-nowarn:0436', '-out:' + str(executable),
                *('-r:' + str(item) for item in RUNTIME_ASSEMBLIES),
                '-r:' + str(JSON_DLL), '-r:' + str(unity / 'UnityEngine.CoreModule.dll'),
                '-r:' + str(MONO / 'lib/mono/4.5/Facades/netstandard.dll'),
                str(ROOT / 'tests/fixtures/FriendFirstAppearanceDayHarness.cs'),
                str(ROOT / 'Assets/LovePlusRuntime/Editor/FriendFirstAppearanceDaySmokeTest.cs'),
            ], capture_output=True, text=True)
            self.assertEqual(compiled.returncode, 0, compiled.stdout + compiled.stderr)
            result = subprocess.run([str(MONO / 'bin/mono'), str(executable), str(STAT)],
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str,
                    (ASSEMBLIES, JSON_DLL.parent, unity)))),
                capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertEqual(result.stdout.strip(), 'LOVEPLUS_FRIEND_FIRST_APPEARANCE_DAY_OK')


if __name__ == '__main__':
    unittest.main()
