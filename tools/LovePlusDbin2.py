"""Read the original DBN2/SDL2 containers without losing UTF-8 byte identity.

Offsets/counts/voice tuples are big endian; each container and embedded SDL2
has its own position-dependent XOR stream. Text lengths count encoded bytes,
not Python characters. Raw strings are preserved independently from XML text.
"""
from __future__ import annotations

import argparse
import base64
from dataclasses import dataclass
import hashlib
import json
from pathlib import Path
import struct
import xml.etree.ElementTree as ET

try:
    from .LovePlusScriptDisassembler import FormatError, xor_crypt
except ImportError:
    from LovePlusScriptDisassembler import FormatError, xor_crypt


def _range(data: bytes, offset: int, size: int, label: str) -> None:
    if offset < 0 or size < 0 or offset > len(data) - size:
        raise FormatError(f"{label}: invalid range {offset:#x}+{size:#x}/{len(data):#x}")


def _unpack(data: bytes, offset: int, fmt: str, label: str) -> tuple:
    _range(data, offset, struct.calcsize(fmt), label)
    return struct.unpack_from(fmt, data, offset)


@dataclass(frozen=True)
class DbinText:
    offset: int
    encoded: bytes

    @property
    def value(self) -> str:
        return self.encoded.decode("utf-8", errors="strict")


@dataclass(frozen=True)
class DbinRecord:
    value0: int
    value1: int
    voices: tuple[tuple[int, int], ...]


@dataclass(frozen=True)
class DbinObject:
    key: int
    unknown0: int
    unknown1: int
    offset: int
    size: int
    records: tuple[DbinRecord, ...]
    texts: tuple[DbinText, ...]


@dataclass(frozen=True)
class DbinFile:
    key: int
    unknown: int
    sha256: str
    objects: tuple[DbinObject, ...]

    @classmethod
    def read(cls, path: Path) -> DbinFile:
        return cls.parse(path.read_bytes())

    @classmethod
    def parse(cls, source: bytes) -> DbinFile:
        _range(source, 0, 16, "DBN2 header")
        if source[:4] != b"DBN2":
            raise FormatError("Missing DBN2 magic")
        header = xor_crypt(source, end=16)
        unknown, count = _unpack(header, 8, ">II", "DBN2 counts")
        table_end = 16 + count * 16
        _range(source, 0, table_end, "DBN2 object table")
        header = xor_crypt(source, end=table_end)
        objects = []
        spans = []
        for index in range(count):
            unknown0, unknown1, offset, size = _unpack(header, 16 + index * 16, ">4I", "DBN2 object")
            if offset < table_end:
                raise FormatError("SDL2 overlaps the DBN2 object table")
            _range(source, offset, size, "SDL2 payload")
            spans.append((offset, offset + size))
            objects.append(_parse_object(source[offset:offset + size], unknown0, unknown1, offset))
        # Identical shared blocks are legal. Partially overlapping blocks are not.
        ordered = sorted(set(spans))
        if any(left[1] > right[0] for left, right in zip(ordered, ordered[1:])):
            raise FormatError("Partially overlapping SDL2 objects")
        return cls(struct.unpack_from("<I", source, 4)[0], unknown,
                   hashlib.sha256(source).hexdigest(), tuple(objects))

    def to_xml(self) -> ET.Element:
        root = ET.Element("DBIN2", Key=str(self.key), Unknown=str(self.unknown))
        entries = ET.SubElement(root, "Entries")
        for obj in self.objects:
            entry = ET.SubElement(entries, "Entry", Unknown0=str(obj.unknown0), Unknown1=str(obj.unknown1))
            sdl = ET.SubElement(entry, "SDL2", Key=str(obj.key))
            records = ET.SubElement(sdl, "Unknown")
            for row in obj.records:
                record = ET.SubElement(records, "Entry")
                voices = ET.SubElement(record, "Values")
                for voice, timing in row.voices:
                    pair = ET.SubElement(voices, "Entry")
                    ET.SubElement(pair, "Value0").text = str(voice)
                    ET.SubElement(pair, "Value1").text = str(timing)
                ET.SubElement(record, "Value0").text = str(row.value0)
                ET.SubElement(record, "Value1").text = str(row.value1)
            dialogs = ET.SubElement(sdl, "Dialogs")
            for text in obj.texts:
                # XML1.0 cannot represent embedded NUL/control characters. Do
                # not silently drop them: JSON/raw access remains lossless.
                if any(not (c in "\t\r\n" or 0x20 <= ord(c) <= 0xD7FF or
                            0xE000 <= ord(c) <= 0xFFFD or 0x10000 <= ord(c) <= 0x10FFFF)
                       for c in text.value):
                    raise FormatError("SDL2 text contains a control character unsupported by XML1.0")
                ET.SubElement(dialogs, "Dialog").text = text.value
        return root

    def verify_xml(self, xml: ET.Element) -> None:
        """Compare structure and text, ignoring serialization/namespace noise."""
        def identity(element):
            return (element.tag, tuple(sorted(element.attrib.items())),
                    (element.text or "") if element.tag == "Dialog" else (element.text or "").strip(),
                    tuple(identity(child) for child in element))
        if identity(self.to_xml()) != identity(xml):
            raise FormatError("Raw DBIN2 and XML differ; refusing to attribute raw bytes to this translation")


def _parse_object(source: bytes, unknown0: int, unknown1: int, file_offset: int) -> DbinObject:
    _range(source, 0, 12, "SDL2 header")
    if source[:4] != b"SDL2":
        raise FormatError("Missing SDL2 magic")
    data = xor_crypt(source)
    record_count, text_count = _unpack(data, 8, ">HH", "SDL2 counts")
    table_end = 12 + record_count * 8 + text_count * 4
    _range(data, 0, table_end, "SDL2 tables")
    records = []
    for index in range(record_count):
        record_at, voices_at = _unpack(data, 12 + index * 8, ">II", "SDL2 record offsets")
        if record_at < table_end or voices_at < table_end:
            raise FormatError("SDL2 record overlaps its table")
        value0, value1 = _unpack(data, record_at, ">II", "SDL2 record values")
        voice_count, = _unpack(data, voices_at, ">I", "SDL2 voice count")
        _range(data, voices_at + 4, voice_count * 8, "SDL2 voices")
        voices = tuple(_unpack(data, voices_at + 4 + pair * 8, ">II", "SDL2 voice")
                       for pair in range(voice_count))
        records.append(DbinRecord(value0, value1, voices))
    texts = []
    for index in range(text_count):
        offset, = _unpack(data, 12 + record_count * 8 + index * 4, ">I", "SDL2 text offset")
        if offset < table_end:
            raise FormatError("SDL2 text overlaps its table")
        length, = _unpack(data, offset, ">H", "SDL2 UTF-8 byte length")
        _range(data, offset + 2, length, "SDL2 UTF-8 bytes")
        encoded = data[offset + 2:offset + 2 + length]
        try:
            encoded.decode("utf-8", errors="strict")
        except UnicodeDecodeError as error:
            raise FormatError("SDL2 text is not valid UTF-8") from error
        texts.append(DbinText(offset, encoded))
    return DbinObject(struct.unpack_from("<I", source, 4)[0], unknown0, unknown1,
                      file_offset, len(source), tuple(records), tuple(texts))


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("--xml", type=Path, help="Write decoded XML to a new file")
    parser.add_argument("--verify-xml", type=Path)
    parser.add_argument("--json", type=Path, help="Write byte identities/offsets to a new JSON file")
    args = parser.parse_args()
    parsed = DbinFile.read(args.source)
    if args.verify_xml:
        parsed.verify_xml(ET.parse(args.verify_xml).getroot())
    if args.xml:
        root = parsed.to_xml()
        ET.indent(root, space="  ")
        with args.xml.open("xb") as target:
            ET.ElementTree(root).write(target, encoding="utf-8", xml_declaration=True)
    if args.json:
        with args.json.open("x", encoding="utf-8") as target:
            json.dump(dict(schema="loveplus-dbin2-bytes-v1", source_sha256=parsed.sha256,
                objects=[dict(index=index, offset=obj.offset, size=obj.size,
                    texts=[dict(index=i, offset=text.offset, byte_length=len(text.encoded),
                        utf8_base64=base64.b64encode(text.encoded).decode("ascii"))
                        for i, text in enumerate(obj.texts)]) for index, obj in enumerate(parsed.objects)]), target)
    print(f"DBIN2 verified: objects={len(parsed.objects)} sha256={parsed.sha256}")


if __name__ == "__main__":
    main()
