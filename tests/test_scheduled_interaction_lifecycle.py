"""Run real scheduled command/lifetime wiring without launching Unity.

Requires a freshly compiled complete production DLL, not source overlays beside
an old runtime. Set LOVEPLUS_TEST_RUNTIME_ASSEMBLY and
LOVEPLUS_TEST_SCHEDULED_RESOURCES when using an isolated worktree.
"""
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
RESOURCES = Path(os.environ.get("LOVEPLUS_TEST_SCHEDULED_RESOURCES",
    ROOT / "unity-assets/content/LovePlusDemo"))
REQUIRED = (*RUNTIME_ASSEMBLIES, NEWTONSOFT, MONO / "bin/mono",
            RESOURCES / "TitleNative.json", RESOURCES / "LoverCalendarNative.json")


@unittest.skipUnless(all(path.is_file() for path in REQUIRED),
                     "Requires fresh full runtime DLL, Unity Mono and original calendar/title contracts")
class ScheduledInteractionLifecycleTests(unittest.TestCase):
    def test_actual_scheduled_commands_and_teardown(self):
        with tempfile.TemporaryDirectory(prefix="scheduled-lifecycle-") as directory:
            output = Path(directory)
            for source in REQUIRED:
                if source == MONO / "bin/mono":
                    continue
                shutil.copy2(source, output / source.name)
            executable = output / "lifecycle.exe"
            modules = UNITY / "Managed/UnityEngine"
            references = (*(output / item.name for item in RUNTIME_ASSEMBLIES), output / NEWTONSOFT.name,
                          modules / "UnityEngine.CoreModule.dll",
                          MONO / "lib/mono/4.5/Facades/netstandard.dll")
            compiled = subprocess.run([
                str(MONO / "bin/mono"), str(MONO / "lib/mono/4.5/csc.exe"), "-nologo",
                "-out:" + str(executable), *("-r:" + str(path) for path in references),
                str(ROOT / "tests/fixtures/ScheduledInteractionLifecycleHarness.cs"),
            ], capture_output=True, text=True)
            self.assertEqual(compiled.returncode, 0, compiled.stdout + compiled.stderr)
            result = subprocess.run([str(MONO / "bin/mono"), str(executable), str(output), str(ROOT)],
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (output, modules)))),
                capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("LOVEPLUS_SCHEDULED_LIFECYCLE_OK: 3 girls x 4 event kinds", result.stdout)


if __name__ == "__main__":
    unittest.main()
