"""Statistics and dependent clocks preserve unknown records in legacy saves."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from tests.test_lover_skinship_compatibility import ROOT, MONO, UNITY, NEWTONSOFT

ASSEMBLY = Path(os.environ.get('LOVEPLUS_TEST_RUNTIME_ASSEMBLY', ROOT / 'Library/ScriptAssemblies/Assembly-CSharp.dll'))


@unittest.skipUnless(all(path.is_file() for path in (ASSEMBLY, NEWTONSOFT, MONO / 'bin/mono')),
                     'Requires freshly compiled full runtime and Unity Mono dependency DLLs')
class LoverStatisticsPartialRecordsTests(unittest.TestCase):
    def test_partial_statistics_and_clock_owners(self):
        self.run_harness('partial')

    def test_complete_original_clock_and_return_rules(self):
        self.run_harness('native')

    def run_harness(self, mode):
        with tempfile.TemporaryDirectory(prefix='lover-statistics-') as directory:
            output = Path(directory)
            for source in (ASSEMBLY, NEWTONSOFT):
                shutil.copy2(source, output / source.name)
            modules = UNITY / 'Managed/UnityEngine'
            executable = output / 'statistics.exe'
            references = (output / ASSEMBLY.name, output / NEWTONSOFT.name,
                          modules / 'UnityEngine.CoreModule.dll', MONO / 'lib/mono/4.5/Facades/netstandard.dll')
            sources = ('tests/fixtures/LoverStatisticsPartialHarness.cs',
                       'Assets/LovePlusRuntime/Editor/LoverAttendanceSmokeTest.cs',
                       'Assets/LovePlusRuntime/Editor/LoverLoginClockSmokeTest.cs',
                       'Assets/LovePlusRuntime/Editor/LoverTravelReturnSmokeTest.cs')
            result = subprocess.run([str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/csc.exe'), '-nologo',
                '-out:' + str(executable), *('-r:' + str(path) for path in references),
                *(str(ROOT / source) for source in sources)], capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            result = subprocess.run([str(MONO / 'bin/mono'), str(executable), mode, str(ROOT)], cwd=ROOT,
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (output, modules)))), capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn('LOVEPLUS_STATISTICS_PARTIAL_OK mode=' + mode, result.stdout)
            print(result.stdout.strip())
