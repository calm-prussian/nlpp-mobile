"""Production C# UI sort vs unmodified ARM 26f744 (no function hooks)."""
import importlib.util
import random
import struct
import subprocess
import tempfile
import unittest
from pathlib import Path

from tools.LovePlusNativePhysics import PhysicsOracle

ROOT = Path(__file__).resolve().parents[1]
MONO = Path('/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MonoBleedingEdge')


@unittest.skipUnless(importlib.util.find_spec('unicorn') and (MONO / 'bin/mono').exists() and
                     (ROOT / 'extracted/partition0/exefs/code.bin').exists(),
                     'Requires original code.bin, Unicorn and Unity Mono')
class FriendMailListOrderTests(unittest.TestCase):
    def test_all_three_modes_preserve_original_unstable_ties(self):
        oracle = PhysicsOracle()
        factor = oracle.read(0x26fa3c, 'f')[0]
        rng = random.Random(0x26f744)
        cases = [[]]
        for count in (1, 2, 3, 5, 9, 10, 11, 12, 30, 99, 100, 120):
            for variant in range(4):
                # 6d518c writes 274b78's actual sender (including NPCs) at
                # row+8. It is not the record's related-girl byte at row+5.
                cases.append([(rng.randrange(3 if variant < 2 else 36), bool(rng.randrange(2)))
                              for _ in range(count)])
        expected = []
        for rows in cases:
            owner = 0xb00000
            oracle.uc.mem_write(owner, bytes(0x9000))
            oracle.uc.mem_write(owner + 0x9c, struct.pack('<h', len(rows)))
            for index, (girl, protected) in enumerate(rows):
                oracle.uc.mem_write(owner + index * 0x68 + 0xa5, bytes([index % 3]))
                oracle.uc.mem_write(owner + index * 0x68 + 0xa8, struct.pack('<i', girl))
                oracle.uc.mem_write(owner + index * 0x68 + 0xb9, bytes([protected]))
            oracle.call(0x26f744, (owner,), instruction_limit=1000000)
            expected.append(';'.join(','.join(map(str, struct.unpack('<' + 'h' * len(rows),
                oracle.uc.mem_read(owner + 0x6db2 + mode * 0x100, len(rows) * 2)))) for mode in range(3)))
        with tempfile.TemporaryDirectory(prefix='friend-mail-sort-') as temp:
            executable = Path(temp) / 'sort.exe'
            subprocess.run([str(MONO / 'bin/mono'), str(MONO / 'lib/mono/4.5/mcs.exe'),
                '-out:' + str(executable),
                str(ROOT / 'Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusFriendMailListOrder.cs'),
                str(ROOT / 'tests/fixtures/FriendMailListOrderHarness.cs')], check=True, capture_output=True)
            actual = subprocess.run([str(MONO / 'bin/mono'), str(executable), str(factor)],
                input='\n'.join(','.join(f'{girl}:{int(protected)}' for girl, protected in rows)
                                for rows in cases) + '\n', text=True, capture_output=True, check=True)
            self.assertEqual(expected, actual.stdout.splitlines())
