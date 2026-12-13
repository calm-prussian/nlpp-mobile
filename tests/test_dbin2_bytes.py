import base64
import hashlib
import struct
import sys
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from LovePlusDbin2 import DbinFile, FormatError, xor_crypt
import LovePlusSceneData as scene_data


def fixture(body="原始💖正文", name="高岭"):
    sdl = bytearray(b"SDL2" + struct.pack("<I", 0x5E77432A) + struct.pack(">HH", 1, 2) + bytes(16))
    voices_at = len(sdl)
    sdl += struct.pack(">III", 1, 123, 83)
    record_at = len(sdl)
    sdl += struct.pack(">II", 9 << 14, 1 << 16)
    struct.pack_into(">II", sdl, 12, record_at, voices_at)
    for index, value in enumerate((name, body)):
        struct.pack_into(">I", sdl, 20 + index * 4, len(sdl))
        encoded = value.encode("utf-8")
        sdl += struct.pack(">H", len(encoded)) + encoded
        sdl += bytes(-len(sdl) % 4)
    container = b"DBN2" + struct.pack("<I", 0x735E438A) + struct.pack(">II4I", 1, 1, 0xFFFFFFFF, 1234, 32, len(sdl))
    return xor_crypt(container, end=32) + xor_crypt(sdl)


def changed_sdl(source, offset, fmt, value):
    data = bytearray(xor_crypt(source[32:]))
    struct.pack_into(fmt, data, offset, value)
    return source[:32] + xor_crypt(data)


class Dbin2BytesTests(unittest.TestCase):
    def test_nested_streams_preserve_numbers_voice_order_and_encoded_lengths(self):
        source = fixture()
        parsed = DbinFile.parse(source)
        self.assertEqual(parsed.sha256, hashlib.sha256(source).hexdigest())
        obj = parsed.objects[0]
        self.assertEqual((obj.unknown0, obj.unknown1, obj.key), (0xFFFFFFFF, 1234, 0x5E77432A))
        self.assertEqual(obj.records[0].voices, ((123, 83),))
        self.assertEqual((obj.records[0].value0, obj.records[0].value1), (9 << 14, 1 << 16))
        self.assertEqual([text.value for text in obj.texts], ["高岭", "原始💖正文"])
        self.assertEqual([len(text.encoded) for text in obj.texts], [6, 16])
        parsed.verify_xml(ET.fromstring(ET.tostring(parsed.to_xml(), encoding="utf-8")))

    def test_translation_and_numeric_changes_cannot_borrow_original_byte_identity(self):
        parsed = DbinFile.parse(fixture())
        for path, value in (("./Entries/Entry/SDL2/Dialogs/Dialog", "另一译文"),
                            ("./Entries/Entry/SDL2/Unknown/Entry/Values/Entry/Value1", "84")):
            xml = parsed.to_xml()
            xml.find(path).text = value
            with self.assertRaises(FormatError):
                parsed.verify_xml(xml)

    def test_empty_and_xml_control_bytes_stay_distinct(self):
        parsed = DbinFile.parse(fixture(body="", name=""))
        self.assertEqual(parsed.objects[0].texts[0].encoded, b"")
        parsed.verify_xml(ET.fromstring(ET.tostring(parsed.to_xml())))
        for value in ("\x00", "\uffff", "\ufffe"):
            parsed = DbinFile.parse(fixture(body=value))
            self.assertEqual(parsed.objects[0].texts[1].encoded, value.encode("utf-8"))
            with self.assertRaises(FormatError):
                parsed.to_xml()

    def test_truncated_counts_offsets_and_invalid_utf8_are_rejected(self):
        source = fixture()
        for size in (0, 4, 8, 15, 31, len(source) - 4):
            with self.subTest(size=size), self.assertRaises(FormatError):
                DbinFile.parse(source[:size])
        for at, fmt, value in ((8, ">H", 65535), (10, ">H", 65535), (12, ">I", 0),
                               (16, ">I", 0xFFFFFFFF), (20, ">I", 1), (24, ">I", 0xFFFFFFFF),
                               (28, ">I", 0xFFFFFFFF), (48, ">H", 65535), (50, "B", 255)):
            with self.subTest(offset=at), self.assertRaises(FormatError):
                DbinFile.parse(changed_sdl(source, at, fmt, value))
        table = bytearray(xor_crypt(source, end=32))
        struct.pack_into(">I", table, 24, 16)
        with self.assertRaises(FormatError):
            DbinFile.parse(xor_crypt(table, end=32))

    def test_scene_data_byte_metadata_rejects_missing_mismatched_or_invalid_evidence(self):
        valid = dict(value="高岭", native_utf8_base64=base64.b64encode("高岭".encode()).decode(),
                     native_utf8_byte_length=6)
        scene_data.validate_native_text(valid)
        scene_data.validate_native_text(dict(value="old Unicode only"))
        scene_data.validate_native_text(dict(value="", native_utf8_base64="", native_utf8_byte_length=0))
        for changes in (dict(native_utf8_byte_length=None), dict(native_utf8_byte_length=5),
                        dict(value="不同"), dict(native_utf8_base64="!invalid!"),
                        dict(native_utf8_base64="/w==", native_utf8_byte_length=1)):
            with self.subTest(changes=changes), self.assertRaises(FormatError):
                scene_data.validate_native_text(dict(valid, **changes))

    def test_all_retained_original_containers_are_readable(self):
        directory = ROOT / "extracted/partition0/romfs/script/bin"
        if not directory.is_dir():
            self.skipTest("Original DBIN2 corpus unavailable")
        paths = sorted(p for p in directory.glob("*/*.dbin2") if not p.name.startswith("._"))
        self.assertEqual(len(paths), 1645)
        objects = texts = 0
        for path in paths:
            parsed = DbinFile.read(path)
            objects += len(parsed.objects)
            texts += sum(len(obj.texts) for obj in parsed.objects)
        self.assertEqual((objects, texts), (118520, 509148))

    def test_all_chinese_payloads_match_their_separate_xml(self):
        directory = ROOT / "extracted/patch/script-cn"
        if not directory.is_dir():
            self.skipTest("Independent Chinese DBIN2/XML inputs unavailable")
        paths = sorted(directory.glob("*.dbin2"))
        self.assertEqual(len(paths), 577)
        for path in paths:
            with self.subTest(source=path.name):
                DbinFile.read(path).verify_xml(ET.parse(path.with_suffix(".xml")).getroot())


if __name__ == "__main__":
    unittest.main()
