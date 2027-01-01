"""Camera partial history must fail before native or external-file publication."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from tests._runtime_assemblies import primary_runtime_assembly, runtime_assemblies
from tests.test_lover_skinship_compatibility import ROOT, MONO, UNITY, NEWTONSOFT

RUNTIME_ASSEMBLIES = runtime_assemblies(ROOT)
ASSEMBLY = primary_runtime_assembly(ROOT)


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
