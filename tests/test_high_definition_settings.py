"""Picture quality migration with real Store logic and isolated preference transport."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from tests.test_scheduled_interaction_lifecycle import ASSEMBLY, RUNTIME_ASSEMBLIES
from tests.test_lover_skinship_compatibility import ROOT, MONO, UNITY, NEWTONSOFT


class HighDefinitionSettingsTests(unittest.TestCase):
    @unittest.skipUnless(all(p.is_file() for p in RUNTIME_ASSEMBLIES) and NEWTONSOFT.is_file(), 'Requires current complete runtime assembly')
    def test_legacy_migration_and_independent_picture_quality(self):
        with tempfile.TemporaryDirectory(prefix='hd-pictures-') as directory:
            output = Path(directory)
            for source in (*RUNTIME_ASSEMBLIES, NEWTONSOFT):
                shutil.copy2(source, output / source.name)
            executable = output / 'query.exe'
            modules = UNITY / 'Managed/UnityEngine'
            references = (*(output / item.name for item in RUNTIME_ASSEMBLIES), output / NEWTONSOFT.name,
                          modules / 'UnityEngine.CoreModule.dll', MONO / 'lib/mono/4.5/Facades/netstandard.dll')
            compiled = subprocess.run([str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/csc.exe'),
                '-nologo', '-out:' + str(executable), *('-r:' + str(path) for path in references),
                str(ROOT / 'tests/fixtures/HighDefinitionSettingsHarness.cs')], capture_output=True, text=True)
            self.assertEqual(compiled.returncode, 0, compiled.stdout + compiled.stderr)
            result = subprocess.run([str(MONO / 'bin/mono'), str(executable)],
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (output, modules))),
                         DYLD_LIBRARY_PATH=str(UNITY / 'Frameworks/MonoBleedingEdge/MonoEmbedRuntime/osx')),
                capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn('LOVEPLUS_HD_PICTURES_OK', result.stdout)
            print(result.stdout)


if __name__ == '__main__':
    unittest.main()
