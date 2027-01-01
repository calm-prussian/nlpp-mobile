"""Compile current statistics/host sources; run save compatibility without starting Unity.

LOVEPLUS_TEST_REFERENCE_ROOT may point at a prepared checkout for read-only
dependency DLLs. Each run copies those DLLs to its own temporary directory.
The tested statistics and host always come from this checkout's source.
"""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest


from tests._runtime_assemblies import primary_runtime_assembly, runtime_assemblies

ROOT = Path(__file__).resolve().parents[1]
REFERENCE_ROOT = Path(os.environ.get("LOVEPLUS_TEST_REFERENCE_ROOT", ROOT))
UNITY = Path(os.environ.get("LOVEPLUS_TEST_UNITY_CONTENTS",
    "/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents"))
MONO = UNITY / "MonoBleedingEdge"
RUNTIME_ASSEMBLIES = runtime_assemblies(REFERENCE_ROOT)
ASSEMBLY = primary_runtime_assembly(REFERENCE_ROOT)
NEWTONSOFT = REFERENCE_ROOT / "Library/PackageCache/com.unity.nuget.newtonsoft-json@3.2.1/Runtime/Newtonsoft.Json.dll"


@unittest.skipUnless(all(p.is_file() for p in RUNTIME_ASSEMBLIES) and NEWTONSOFT.is_file() and (MONO / "bin/mono").is_file(),
                     "Requires Unity Mono and prepared dependency DLLs; see LOVEPLUS_TEST_REFERENCE_ROOT")
class LoverSkinshipCompatibilityTests(unittest.TestCase):
    def test_old_save_entry_and_round_trip(self):
        self.run_smoke("touch", "LOVEPLUS_SKINSHIP_COMPATIBILITY_OK")

    @unittest.skipUnless(
        (ROOT / "tools/data/renewal_effects_native.json").is_file()
        and (ROOT / "tools/data/kiss_session_counters_native.json").is_file(),
        "Requires local tools/data/renewal_effects_native.json and kiss_session_counters_native.json proof fixtures",
    )
    def test_partial_kiss_statistics_and_original_boundaries(self):
        self.run_smoke("kiss", "LOVEPLUS_KISS_SAVE_COMPATIBILITY_OK")

    def run_smoke(self, mode, expected):
        with tempfile.TemporaryDirectory(prefix="lover-skinship-compatibility-") as directory:
            output = Path(directory)
            for source in (*RUNTIME_ASSEMBLIES, NEWTONSOFT):
                shutil.copy2(source, output / source.name)
            executable = output / "Assembly-CSharp-Editor.exe"
            unity_modules = UNITY / "Managed/UnityEngine"
            sources = [
                ROOT / "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusLoverActivityStatistics.cs",
                ROOT / "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusSharedMapState.cs",
                ROOT / "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusLoverSkinshipHost.cs",
                ROOT / "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusLoverSkinshipHost.NativeFeedback.cs",
                ROOT / "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusRenewalOrdinaryContext.cs",
                ROOT / "Assets/LovePlusRuntime/Editor/LoverSkinshipCompatibilitySmokeTest.cs",
                ROOT / "Assets/LovePlusRuntime/Editor/LoverKissSaveCompatibilitySmokeTest.cs",
                ROOT / "tests/fixtures/LoverSkinshipCompatibilityHarness.cs",
            ]
            sources.extend(ROOT / "Assets/LovePlusRuntime/Runtime/StoryMode" / (name + ".cs") for name in (
                "LovePlusRenewalKissStatistics", "LovePlusRenewalRomanticStatistics",
                "LovePlusKissSessionCounters", "LovePlusKissDontCount",
                "LovePlusLegacyKissPlayerState", "LovePlusCallingNameKissCounters",
            ))
            command = [
                str(MONO / "bin/mono"), str(MONO / "lib/mono/4.5/csc.exe"),
                "-nologo", "-langversion:9.0", "-nowarn:0436", "-out:" + str(executable),
                *("-r:" + str(output / item.name) for item in RUNTIME_ASSEMBLIES),
                "-r:" + str(output / NEWTONSOFT.name),
                "-r:" + str(unity_modules / "UnityEngine.CoreModule.dll"),
                "-r:" + str(MONO / "lib/mono/4.5/Facades/netstandard.dll"),
            ] + [str(path) for path in sources]
            compiled = subprocess.run(command, capture_output=True, text=True)
            self.assertEqual(compiled.returncode, 0, compiled.stdout + compiled.stderr)
            result = subprocess.run([str(MONO / "bin/mono"), str(executable), mode], cwd=ROOT,
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (output, unity_modules)))),
                capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertEqual(result.stdout.strip(), expected)


if __name__ == "__main__":
    unittest.main()
