"""Legacy D5/D6 lifetime and original script checks against the fresh full runtime."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from tests.test_scheduled_interaction_lifecycle import ASSEMBLY, RESOURCES, RUNTIME_ASSEMBLIES
from tests.test_lover_skinship_compatibility import ROOT, MONO, UNITY, NEWTONSOFT

CONTENT = Path(os.environ.get('LOVEPLUS_TEST_ORIGINAL_CONTENT', ROOT / 'build/LovePlusContentFull/v1'))
REQUIRED = (*RUNTIME_ASSEMBLIES, NEWTONSOFT, MONO / 'bin/mono', RESOURCES / 'TitleNative.json', RESOURCES / 'NativeMotionTiming.json', RESOURCES / 'LoverCalendarNative.json',
            CONTENT / 'catalog.json', ROOT / 'extracted/partition0/romfs/Image/Package_04072/kmr_tkn.ssb')


@unittest.skipUnless(all(p.is_file() for p in REQUIRED),
                     'Requires fresh runtime, Unity Mono, original legacy SSB and prepared script content')
class LegacyInteractionLifecycleTests(unittest.TestCase):
    def test_lifetime_and_original_routes(self):
        # ScanFast below is safe only after checking the packages consumed by these
        # headless scripts; images/audio are never rendered or decoded here.
        catalog = json.loads((CONTENT / 'catalog.json').read_text())
        packages = {'core', 'scenario-player', 'scenario-script-bank-all', 'scenario-script-opening'}
        for package in catalog['packages']:
            if package['id'] not in packages:
                continue
            for file in package['files']:
                source = CONTENT / file['path']
                self.assertEqual(source.stat().st_size, file['size'], file['path'])
                self.assertEqual(hashlib.sha256(source.read_bytes()).hexdigest(), file['sha256'], file['path'])
        with tempfile.TemporaryDirectory(prefix='legacy-lifecycle-') as directory:
            output = Path(directory)
            for source in (*RUNTIME_ASSEMBLIES, NEWTONSOFT, RESOURCES / 'TitleNative.json', RESOURCES / 'NativeMotionTiming.json', RESOURCES / 'LoverCalendarNative.json'):
                shutil.copy2(source, output / source.name)
            executable = output / 'legacy.exe'
            modules = UNITY / 'Managed/UnityEngine'
            references = (*(output / item.name for item in RUNTIME_ASSEMBLIES), output / NEWTONSOFT.name,
                          modules / 'UnityEngine.CoreModule.dll', MONO / 'lib/mono/4.5/Facades/netstandard.dll')
            compiled = subprocess.run([str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/csc.exe'),
                '-nologo', '-nowarn:0436', '-out:' + str(executable), *('-r:' + str(p) for p in references),
                str(ROOT / 'tests/fixtures/LegacyInteractionLifecycleHarness.cs'),
                str(ROOT / 'tests/fixtures/LegacyRefrainStateHarness.cs'),
                str(ROOT / 'tests/fixtures/ScheduledLegacyHarness.cs'),
                str(ROOT / 'Assets/LovePlusRuntime/Editor/LegacySkinshipSessionSmokeTest.cs')],
                capture_output=True, text=True)
            self.assertEqual(compiled.returncode, 0, compiled.stdout + compiled.stderr)
            result = subprocess.run([str(MONO / 'bin/mono'), str(executable), str(output), str(CONTENT)], cwd=ROOT,
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (output, modules))),
                         DYLD_LIBRARY_PATH=str(UNITY / 'Frameworks/MonoBleedingEdge/MonoEmbedRuntime/osx')),
                capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn('LOVEPLUS_LEGACY_LIFECYCLE_OK', result.stdout)
            self.assertEqual(result.stdout.count('SCHEDULED_LEGACY_SCRIPT '), 24, result.stdout)
            self.assertEqual(result.stdout.count('partial-outcome=1'), 3, result.stdout)
            for line in result.stdout.splitlines():
                if '913/43 ' in line:
                    print(line)


if __name__ == '__main__':
    unittest.main()
