"""Typed archive persistence must not manufacture missing packed history."""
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
                     'Requires freshly compiled runtime and Unity Mono dependencies')
class LoverDateArchivePartialRecordsTests(unittest.TestCase):
    def test_missing_words_orphan_initialization_and_formal_save_restore(self):
        with tempfile.TemporaryDirectory(prefix='lover-date-archive-partial-') as directory:
            output = Path(directory)
            for source in (*RUNTIME_ASSEMBLIES, NEWTONSOFT):
                shutil.copy2(source, output / source.name)
            modules = UNITY / 'Managed/UnityEngine'
            executable = output / 'archive.exe'
            references = (*(output / item.name for item in RUNTIME_ASSEMBLIES), output / NEWTONSOFT.name,
                          modules / 'UnityEngine.CoreModule.dll', MONO / 'lib/mono/4.5/Facades/netstandard.dll')
            sources = ('tests/fixtures/LoverDateArchivePartialHarness.cs',
                       'Assets/LovePlusRuntime/Editor/LoverDateArchivePartialRecordsSmokeTest.cs')
            result = subprocess.run([str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/csc.exe'),
                '-nologo', '-out:' + str(executable), *('-r:' + str(path) for path in references),
                *(str(ROOT / path) for path in sources)], capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            result = subprocess.run([str(MONO / 'bin/mono'), str(executable)], cwd=ROOT,
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (output, modules)))),
                capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn('LOVEPLUS_DATE_ARCHIVE_PARTIAL_OK missing=3207 orphan=6414 formal=15', result.stdout)
            print(result.stdout.strip())
