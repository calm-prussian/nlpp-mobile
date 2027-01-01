"""Production condition sender vs ARM 274b78, across the entire original table."""
import importlib.util
import os
import struct
import subprocess
import tempfile
import unittest
from pathlib import Path

from tests._runtime_assemblies import runtime_assemblies
from tools.LovePlusNativePhysics import PhysicsOracle

ROOT = Path(__file__).resolve().parents[1]
MONO = Path('/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MonoBleedingEdge')
CONDITION = ROOT / 'extracted/partition0/romfs/Image/Package_00092/condition.mlp'
ASSEMBLIES = ROOT / 'Library/ScriptAssemblies'
RUNTIME_ASSEMBLIES = runtime_assemblies(ROOT)


@unittest.skipUnless(importlib.util.find_spec('unicorn') and CONDITION.exists() and
                     (ROOT / 'extracted/partition0/exefs/code.bin').exists() and
                     all(p.is_file() for p in RUNTIME_ASSEMBLIES) and (MONO / 'bin/mono').exists(),
                     'Requires original dump, Unicorn and compiled Unity assemblies')
class FriendMailSenderTests(unittest.TestCase):
    def test_every_condition_sender_against_original_arm(self):
        from unicorn import UC_HOOK_CODE
        from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_PC, UC_ARM_REG_LR
        oracle = PhysicsOracle()
        data = CONDITION.read_bytes()
        self.assertEqual(len(data), 0x728 * 20)

        def load_condition(uc, address, size, user):
            # Only replace the external resource read. The sender branch
            # and stored-girl selection execute unmodified original code.
            offset = (uc.reg_read(UC_ARM_REG_R0) - 1) * 20
            uc.mem_write(uc.reg_read(UC_ARM_REG_R1), data[offset:offset + 20])
            uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))

        oracle.uc.hook_add(UC_HOOK_CODE, load_condition, begin=0x2805c4, end=0x2805c4)
        record = 0xb00000
        expected = []
        for mail_id in range(1, len(data) // 20 + 1):
            oracle.uc.mem_write(record + 0x1c, struct.pack('<H', mail_id))
            for girl in range(3):
                oracle.uc.mem_write(record + 0x2c, bytes([girl]))
                oracle.call(0x274b78, (record,))
                expected.append(str(oracle.uc.reg_read(UC_ARM_REG_R0)))
        dll = ROOT / 'Library/PackageCache/com.unity.nuget.newtonsoft-json@3.2.1/Runtime/Newtonsoft.Json.dll'
        unity = MONO.parent / 'Managed/UnityEngine'
        source = ROOT / 'Assets/LovePlusRuntime/Runtime/StoryMode'
        with tempfile.TemporaryDirectory(prefix='friend-mail-sender-') as temp:
            executable = Path(temp) / 'sender.exe'
            subprocess.run([str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/csc.exe'),
                '-nologo', '-nowarn:0436', '-out:' + str(executable),
                *('-r:' + str(item) for item in RUNTIME_ASSEMBLIES), '-r:' + str(dll),
                '-r:' + str(unity / 'UnityEngine.CoreModule.dll'),
                '-r:' + str(MONO / 'lib/mono/4.5/Facades/netstandard.dll'),
                str(ROOT / 'tests/fixtures/FriendMailSenderHarness.cs'),
                str(source / 'LovePlusFriendMailNativeCatalog.cs'),
                str(source / 'LovePlusFriendModeNativeContract.Generated.cs')], check=True, capture_output=True)
            result = subprocess.run([str(MONO / 'bin/mono'), str(executable), str(CONDITION)],
                env=dict(os.environ, MONO_PATH=os.pathsep.join(map(str, (ASSEMBLIES, dll.parent, unity)))),
                check=True, capture_output=True, text=True)
            self.assertEqual(expected, result.stdout.splitlines())
