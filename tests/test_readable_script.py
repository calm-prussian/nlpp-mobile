import re
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT / "tools"
TOOL = TOOLS / "LovePlusReadableScript.py"
SCRIPT_ROOT = ROOT / "extracted" / "partition0" / "romfs" / "script" / "bin"
P000 = SCRIPT_ROOT / "script" / "p000.sbin2"
A000 = P000.with_name("a000.sbin2")
FUNCTIONS = SCRIPT_ROOT / "script" / "lp2_scriptsys_funclist.bin"


sys.path.insert(0, str(TOOLS))
import LovePlusScriptDisassembler as disassembler  # noqa: E402


class ReadableScriptTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temporary_directory = tempfile.TemporaryDirectory()
        cls.output = (
            Path(cls.temporary_directory.name) / "script_p000.readable.txt"
        )
        subprocess.run(
            [
                sys.executable,
                str(TOOL),
                str(P000),
                "--output",
                str(cls.output),
            ],
            cwd=ROOT,
            check=True,
            capture_output=True,
            text=True,
        )
        cls.text = cls.output.read_text(encoding="utf-8")

    @classmethod
    def tearDownClass(cls) -> None:
        cls.temporary_directory.cleanup()

    def test_exports_pseudo_source_instead_of_json(self) -> None:
        self.assertIn('scenario "lp2:script:p000" {', self.text)
        self.assertIn("这是自动生成的阅读视图", self.text)
        self.assertNotIn('"objects": [', self.text)
        for object_index in range(15):
            self.assertRegex(
                self.text,
                r"(?m)^  object {} route\(".format(object_index),
            )

    def test_joins_object5_dialogue_choices_and_script_calls(self) -> None:
        self.assertIn(
            'dialogue record[0] speaker "○○○○○○○○": '
            '"これから住むことになる部屋は、たしかこの辺だったはず……。";',
            self.text,
        )
        self.assertIn('1: record[2] "学生らしいシンプルな部屋だ";', self.text)
        self.assertIn('2: record[3] "大人っぽいオシャレな部屋だ";', self.text)
        self.assertIn('3: record[4] "落ち着いた和風の部屋だ";', self.text)
        self.assertIn(
            'call "script/p900".object[0](selector: 1); '
            '// token 0x1003840000000001',
            self.text,
        )

    def test_annotates_audio_and_background_resources(self) -> None:
        self.assertIn(
            "resource: audio 0x010001ee = BGM_004 [bcseq_midi_soundfont]",
            self.text,
        )
        self.assertIn(
            "resource/audio/sequences/LP2_CTR/BANK_BGM_004/BGM_004.bcseq",
            self.text,
        )
        self.assertIn(
            "resource/audio/sequences/LP2_CTR/BANK_BGM_004/BGM_004.mid",
            self.text,
        )
        self.assertIn(
            "resource/audio/sequences/LP2_CTR/BANK_BGM_004/BANK_BGM_004.sf2",
            self.text,
        )
        self.assertIn(
            "resource: special background selector 467 -> generated background 11078",
            self.text,
        )
        self.assertIn("normal JPEG lookup: no image", self.text)
        self.assertIn(
            "resource: special background selector 488 -> generated background 11104",
            self.text,
        )
        self.assertNotIn("bs_3073_10_00.jpg", self.text)
        self.assertNotIn("bs_3100_99_01.jpg", self.text)

    def test_annotates_room_background_selector_as_dynamic_state(self) -> None:
        self.assertIn(
            "resource: special background selector 489 "
            "(room_style, option 0x40 -> context 0x41)",
            self.text,
        )
        self.assertIn(
            "room_style 1 -> background 11034 -> bg_0001_02.jpg",
            self.text,
        )
        self.assertNotIn(
            "background 10490 -> bs_3100_99_17.jpg",
            self.text,
        )

    def test_ordinary_selector_is_not_mistaken_for_a_bgparam_row_index(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "a000.readable.txt"
            subprocess.run(
                [
                    sys.executable,
                    str(TOOL),
                    str(A000),
                    "--output",
                    str(output),
                ],
                cwd=ROOT,
                check=True,
                capture_output=True,
                text=True,
            )
            text = output.read_text(encoding="utf-8")
        self.assertIn(
            "setBackGround(context_option_mask_0: 0x00000002, "
            "context_option_mask_1: 0x00000010, "
            "background_selector: 0x0000000b)",
            text,
        )
        self.assertIn(
            "background 10175 -> bs_0022_90_00.jpg "
            "(selection row 174, logical 11, context 0x12)",
            text,
        )
        self.assertNotIn(
            "background 10011 -> bs_0030_90_00.jpg",
            text,
        )

    def test_preserves_each_original_instruction_once_as_a_comment(self) -> None:
        registry = disassembler.FunctionRegistry.read(FUNCTIONS)
        container = disassembler.Sbn2File.read(P000, registry)
        expected = sum(len(obj.instructions) for obj in container.objects)
        assembly_lines = re.findall(
            r"(?m)^\s*// [0-9a-f]{4}: [0-9a-f ]+\s+[A-Z0-9_]+",
            self.text,
        )
        self.assertEqual(len(assembly_lines), expected)
        self.assertIn(
            "// 012a: 33 02 01 00 01 ee             LOAD_U32",
            self.text,
        )


if __name__ == "__main__":
    unittest.main()
