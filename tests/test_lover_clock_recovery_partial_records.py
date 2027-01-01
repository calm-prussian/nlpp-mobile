"""Missing RTC owner bytes remain unknown; no operating-system stress is run."""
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

@unittest.skipUnless(
    all(p.is_file() for p in (*RUNTIME_ASSEMBLIES, NEWTONSOFT, MONO/'bin/mono', ROOT/'tools/data/lover_clock_rollback_native.json')),
    'Requires full current Runtime, Unity Mono DLLs, and local lover_clock_rollback_native.json')
class LoverClockRecoveryPartialRecordsTests(unittest.TestCase):
    def test_partial_records_atomicity_and_complete_original_rules(self):
        with tempfile.TemporaryDirectory(prefix='lover-clock-records-') as folder:
            out=Path(folder)
            for p in (*RUNTIME_ASSEMBLIES, NEWTONSOFT):shutil.copy2(p,out/p.name)
            modules=UNITY/'Managed/UnityEngine';exe=out/'clock.exe'
            refs=(*(out/item.name for item in RUNTIME_ASSEMBLIES),out/NEWTONSOFT.name,modules/'UnityEngine.CoreModule.dll',MONO/'lib/mono/4.5/Facades/netstandard.dll')
            sources=('tests/fixtures/LoverClockRecoveryPartialHarness.cs','Assets/LovePlusRuntime/Editor/LoverClockRollbackSmokeTest.cs')
            result=subprocess.run([str(MONO/'bin/mono'),str(MONO/'lib/mono/4.5/csc.exe'),'-nologo','-out:'+str(exe),*('-r:'+str(p) for p in refs),*(str(ROOT/p) for p in sources)],capture_output=True,text=True)
            self.assertEqual(result.returncode,0,result.stdout+result.stderr)
            result=subprocess.run([str(MONO/'bin/mono'),str(exe),str(ROOT)],cwd=ROOT,env=dict(os.environ,MONO_PATH=os.pathsep.join(map(str,(out,modules)))),capture_output=True,text=True)
            self.assertEqual(result.returncode,0,result.stdout+result.stderr)
            self.assertIn('LOVEPLUS_CLOCK_PARTIAL_OK',result.stdout);print(result.stdout.strip())
