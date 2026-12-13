"""Source-wiring regression beside the executable Unity policy smoke."""
import unittest
from pathlib import Path

try:
    import unicorn
except ImportError:
    unicorn = None

ROOT = Path(__file__).resolve().parents[1]


def method(source, signature):
    start = source.index(signature)
    opening = source.index('{', start)
    depth = 1
    for index in range(opening + 1, len(source)):
        depth += (source[index] == '{') - (source[index] == '}')
        if depth == 0:
            return source[opening + 1:index]
    raise AssertionError('Method body is unterminated')


class ReleaseDebugPolicyTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.bootstrap = (ROOT / 'Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.cs').read_text()
        cls.builder = (ROOT / 'Assets/LovePlusDemo/Editor/LovePlusDemoBuilder.cs').read_text()

    def test_title_gallery_opens_playable_gallery_and_communication_guards_debug(self):
        body = method(self.bootstrap, 'private void DispatchTitleSelection(')
        gallery = body.split('case 2:')[1].split('case 3:')[0]
        self.assertIn('ShowEventGallery();', gallery)
        self.assertNotIn('ShowInstructionDebug', gallery)
        communication = body.split('case 4:')[1].split('case 5:')[0]
        self.assertIn('ShouldOpenTitleInstructionDebug(dispatch.Selection, Application.isEditor, Debug.isDebugBuild)', communication)
        self.assertIn('else\n                        ShowTitleUnavailableProcess("通信", dispatch.ProcessId);', communication)

    def test_direct_debug_entry_checks_build_before_mutating_session(self):
        body = method(self.bootstrap, 'private void ShowInstructionDebug()').strip()
        self.assertTrue(body.startswith('if (!ShouldAllowDeveloperTools(Application.isEditor, Debug.isDebugBuild))\n                return;'))
        self.assertLess(body.index('return;'), body.index('StopOriginalScenario();'))

    def test_new_validation_build_is_not_a_development_player(self):
        body = method(self.builder, 'public static void BuildAndroidNonDevelopmentValidationFromCommandLine()')
        self.assertIn('LovePlusDemo-nondevelopment-validation.apk", BuildOptions.None', body)
        self.assertNotIn('BuildOptions.Development', body)
        self.assertNotIn('BuildOptions.AllowDebugging', body)
        self.assertNotIn('BuildAll()', body)
        # Preserve existing tester workflows and their instruction console.
        presentation = method(self.builder, 'public static void BuildAndroidPresentationTestFromCommandLine()')
        self.assertIn('BuildOptions.Development', presentation)


@unittest.skipUnless(unicorn and (ROOT / 'extracted/partition0/exefs/code.bin').exists(),
                     'Requires original code.bin and optional Unicorn')
class OriginalTitleDispatchTests(unittest.TestCase):
    def test_original_gallery_dispatch_is_not_an_instruction_console(self):
        from tools.LovePlusNativePhysics import PhysicsOracle
        from unicorn.arm_const import UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2, UC_ARM_REG_LR, UC_ARM_REG_PC
        import struct

        oracle = PhysicsOracle()  # SHA-locked original ARM, no guide-derived routing.
        owner, menu, message = 0xB00000, 0xB01000, 0xB02000
        oracle.uc.mem_write(owner + 0x88, struct.pack('<I', menu))
        oracle.uc.mem_write(message + 4, struct.pack('<I', 0x17))
        observed = []

        def observe_request(uc, address, size, data):
            observed.append((uc.reg_read(UC_ARM_REG_R0), uc.reg_read(UC_ARM_REG_R1), uc.reg_read(UC_ARM_REG_R2)))
            uc.reg_write(UC_ARM_REG_R0, 0)
            uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))

        oracle.uc.hook_add(unicorn.UC_HOOK_CODE, observe_request, begin=0x3C8578, end=0x3C8578)
        for selection, expected_process in enumerate((0x1E, 0x30, 0x16, 0x29, 9)):
            oracle.uc.mem_write(menu + 0x6C, struct.pack('<II', 5, selection))
            observed.clear()
            oracle.call(0x3C8840, (owner, message))
            self.assertEqual(observed, [(owner, expected_process, 0)])
        for state in (0, 4, 6):
            oracle.uc.mem_write(menu + 0x6C, struct.pack('<II', state, 2))
            observed.clear()
            oracle.call(0x3C8840, (owner, message))
            self.assertEqual(observed, [])


if __name__ == '__main__':
    unittest.main()
