"""Missing RTC owner bytes remain unknown; no operating-system stress is run."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from tests.test_lover_skinship_compatibility import ROOT, MONO, UNITY, NEWTONSOFT

ASSEMBLY = Path(os.environ.get('LOVEPLUS_TEST_RUNTIME_ASSEMBLY', ROOT/'Library/ScriptAssemblies/Assembly-CSharp.dll'))

@unittest.skipUnless(all(p.is_file() for p in (ASSEMBLY, NEWTONSOFT, MONO/'bin/mono')), 'Requires full current Runtime and Unity Mono DLLs')
class LoverClockRecoveryPartialRecordsTests(unittest.TestCase):
    def test_partial_records_atomicity_and_complete_original_rules(self):
        with tempfile.TemporaryDirectory(prefix='lover-clock-records-') as folder:
            out=Path(folder)
            for p in (ASSEMBLY,NEWTONSOFT):shutil.copy2(p,out/p.name)
            modules=UNITY/'Managed/UnityEngine';exe=out/'clock.exe'
            refs=(out/ASSEMBLY.name,out/NEWTONSOFT.name,modules/'UnityEngine.CoreModule.dll',MONO/'lib/mono/4.5/Facades/netstandard.dll')
            sources=('tests/fixtures/LoverClockRecoveryPartialHarness.cs','Assets/LovePlusRuntime/Editor/LoverClockRollbackSmokeTest.cs')
            result=subprocess.run([str(MONO/'bin/mono'),str(MONO/'lib/mono/4.5/csc.exe'),'-nologo','-out:'+str(exe),*('-r:'+str(p) for p in refs),*(str(ROOT/p) for p in sources)],capture_output=True,text=True)
            self.assertEqual(result.returncode,0,result.stdout+result.stderr)
            result=subprocess.run([str(MONO/'bin/mono'),str(exe),str(ROOT)],cwd=ROOT,env=dict(os.environ,MONO_PATH=os.pathsep.join(map(str,(out,modules)))),capture_output=True,text=True)
            self.assertEqual(result.returncode,0,result.stdout+result.stderr)
            self.assertIn('LOVEPLUS_CLOCK_PARTIAL_OK',result.stdout);print(result.stdout.strip())
