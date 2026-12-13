"""Extract native special-gallery pages, CG identities and slideshow settings."""
from __future__ import annotations

import argparse
import hashlib
import json
import struct
import xml.etree.ElementTree as ET
from pathlib import Path

from tools.LovePlusEventGalleryCatalog import CODE_HASH, ROOT, read_words
from tools.LovePlusFriendGalleryEvidence import MainText

SCHEMA = 'loveplus-special-gallery-catalog-v1'
DEFAULT_OUTPUT = ROOT / 'unity-assets/content/LovePlusDemo/Runtime/SpecialGallery/catalog.json'
GIRLS = ('Manaka', 'Rinko', 'Nene')
BLIND_CLASSES = ('Frend01', 'Travel01', 'Drama01', 'Prize01', 'SP_Prize01', 'Pub01', 'Pub_Plus01', 'Drama01')


def parse_spgdat(data: bytes) -> tuple[tuple[int, ...], list[dict]]:
    """Preserve category page padding; omit the runtime-only downloaded-CG records."""
    if len(data) < 40:
        raise ValueError('Truncated special gallery header')
    total, *counts = struct.unpack_from('<10I', data)
    if total != sum(counts) + 1 or any(n > 192 for n in counts):
        raise ValueError('Invalid special gallery counts')
    offset, page_base, entries = 40, 0, []
    for category, count in enumerate(counts[:8]):
        for local_index in range(count):
            if offset + 12 > len(data):
                raise ValueError('Truncated special gallery record')
            index, actual_category, length = struct.unpack_from('<iii', data, offset)
            offset += 12
            if actual_category != category or not 0 <= index < 192 or not 0 < length <= 20 or offset + length + 8 > len(data):
                raise ValueError('Invalid special gallery record')
            texture = data[offset:offset + length].rstrip(b'\0').decode('ascii')
            source_group, source_index = struct.unpack_from('<ii', data, offset + length)
            offset += length + 8
            entries.append(dict(index=index, category=category, textureName=texture,
                                page=page_base + local_index // 9, slot=local_index % 9,
                                hidden=category == 2 and texture.startswith('book'),
                                sourceGroup=source_group, sourceIndex=source_index))
        page_base += (count + 8) // 9
    for dlc_index in range(counts[8]):
        if offset + 12 > len(data):
            raise ValueError('Truncated download gallery record')
        index, category, ordinal = struct.unpack_from('<iii', data, offset)
        if category != 8 or ordinal != dlc_index or index != len(entries) + dlc_index:
            raise ValueError('Invalid download gallery record')
        offset += 12
    if data[offset:] != b'\xff\xff\xff\xff':
        raise ValueError('Unexpected special gallery terminator')
    return tuple(counts), entries


def extract_metadata(code: bytes, text: MainText) -> dict:
    if hashlib.sha256(code).hexdigest() != CODE_HASH:
        raise ValueError('Unverified code.bin; table addresses are version-specific')
    titles, speed_titles = text.table(0x9814), text.table(0x9802)
    if len(titles) != 139 or len(speed_titles) != 3:
        raise ValueError('Unexpected native slideshow text tables')
    mappings = []
    for ordinal in range(302):
        resource, selector, season, _, girl, personality, index = struct.unpack_from(
            '<IHBBib3xi', code, 0x791074 - 0x100000 + ordinal * 20)
        mappings.append(dict(selector=selector, seasonMask=season, heroine=girl,
                             personality=personality, index=index, sourceResourceId=resource))
    return dict(schema=SCHEMA, sourceCodeSha256=CODE_HASH,
                defaultPersonalities=list(code[0x791070 - 0x100000:0x791073 - 0x100000]),
                cgMappings=mappings,
                bgmTracks=[dict(index=i, title=title, soundId=sound_id)
                           for i, (title, sound_id) in enumerate(zip(titles, read_words(code, 0x7be3e4, 139)))],
                speeds=[dict(index=i, title=title, frames=frames, seconds=seconds)
                        for i, (title, frames, seconds) in enumerate(zip(speed_titles, (450, 300, 150), (15., 10., 5.)))])


def build_catalog(root: Path = ROOT) -> dict:
    code = (root / 'extracted/partition0/exefs/code.bin').read_bytes()
    text_path = root / 'extracted/patch/SystemData/TextResource/textresource_jpn.trb'
    if not text_path.exists():
        text_path = root / 'extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb'
    text_bytes = text_path.read_bytes()
    result = extract_metadata(code, MainText(text_bytes))
    result['sourceTextSha256'] = hashlib.sha256(text_bytes).hexdigest()
    result['entries'], result['categoryCounts'] = [], []
    for girl, name in enumerate(GIRLS):
        data = (root / f'extracted/partition0/romfs/Image/Package_04132/{name}.spgdat').read_bytes()
        counts, entries = parse_spgdat(data)
        result['categoryCounts'].append(dict(heroine=girl, counts=list(counts), sourceSha256=hashlib.sha256(data).hexdigest()))
        for entry in entries:
            texture = entry['textureName']
            metadata_path = root / f'extracted/partition0/romfs/Image/Package_00006/{texture}.texi.xml'
            dimensions = {n.attrib['Name']: n.findtext('Value') for n in ET.parse(metadata_path).findall('./Parameters/Parameter')}
            # The nine blind fragments are numbered down columns in native layouts.
            slot = entry['slot']
            blind_slot = slot if entry['category'] == 4 else (slot % 3) * 3 + slot // 3
            thumbnail_group = 'Common' if (root / f'extracted/partition0/romfs/Image/Package_05150/Gallery_Special_Thumbnail_Common/timg/Tm_{texture}.bclim').exists() else name
            entry.update(id=f"special:{girl}:{entry['index']}", heroine=girl,
                         resourcePath=f'LovePlusDemo/UI/Gallery/Special/{thumbnail_group}/Tm_{texture}',
                         imageResourcePath=f'LovePlusDemo/UI/Gallery/Special/Images/{texture}',
                         blindResourcePath=f'LovePlusDemo/UI/Gallery/Special/{name}/Tm_Blind_{BLIND_CLASSES[entry["category"]]}_{blind_slot + 1:02d}',
                         sourceWidth=int(dimensions['w']), sourceHeight=int(dimensions['h']),
                         displayWidth=int(dimensions['ow']), displayHeight=int(dimensions['oh']))
            result['entries'].append(entry)
    return result


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=DEFAULT_OUTPUT)
    args = parser.parse_args()
    result = build_catalog()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n')
    print(f"Extracted {len(result['entries'])} native CG records and {len(result['bgmTracks'])} BGM choices")


if __name__ == '__main__':
    main()
