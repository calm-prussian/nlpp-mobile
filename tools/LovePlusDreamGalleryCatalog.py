"""Extract the original dream gallery's 60 routes, titles and unlock history IDs.

Dream tiles are previews of native DreamSequence replays, not standalone CGs.
The original grid reserves three pages but only twenty entries per heroine.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path

from tools.LovePlusEventGalleryCatalog import CODE_HASH, ROOT, read_words
from tools.LovePlusFriendGalleryEvidence import MainText
from tools.LovePlusToken64Contract import Sbn2File

SCHEMA = 'loveplus-dream-gallery-catalog-v1'
DEFAULT_OUTPUT = ROOT / 'unity-assets/content/LovePlusDemo/Runtime/DreamGallery/catalog.json'
TOKEN_TABLES = (0x7d1970, 0x7d1a10, 0x7d1ab0)
HISTORY_TABLES = (0x7ac954, 0x7ac9a4, 0x7ac9f4)
GIRLS = ('Manaka', 'Rinko', 'Nene')


def extract_catalog(code: bytes, text: MainText, script_root: Path) -> dict:
    if hashlib.sha256(code).hexdigest() != CODE_HASH:
        raise ValueError('Unverified code.bin; table addresses are version-specific')
    titles = text.table(0x980f)
    if len(titles) != 61:
        raise ValueError('Unexpected native dream title table')
    title_starts = read_words(code, 0x7be3d8, 3)
    if title_starts != (1, 21, 41):
        raise ValueError('Unexpected dream title offsets')
    entries, banks = [], {}
    for heroine, (girl, prefix) in enumerate(zip(GIRLS, ('t', 'k', 'a'))):
        tokens = read_words(code, TOKEN_TABLES[heroine], 20, 'Q')
        history = read_words(code, HISTORY_TABLES[heroine], 20)
        for index, (token, history_id) in enumerate(zip(tokens, history)):
            owner = prefix + f'{(token >> 40) & 0xffff:03d}'
            if owner not in banks:
                banks[owner] = Sbn2File.read(script_root / (owner + '.sbin2'))
            bank = banks[owner]
            matches = [record for record in bank.records
                       if record.dispatch_token(0) == token & ~0xffff]
            if len(matches) != 1:
                raise ValueError(f'Nonunique dream playback route {token:016x}')
            obj = matches[0].index
            if token & 0xffff not in {entry.selector for entry in bank.objects[obj].entry_points}:
                raise ValueError(f'Missing dream playback selector {token:016x}')
            entries.append(dict(
                id=f'dream:{heroine}:{index}', heroine=heroine, index=index,
                title=titles[title_starts[heroine] + index], token=f'{token:016x}',
                scriptOwner=owner, objectIndex=obj, entrySelector=token & 0xffff,
                unlockHistoryId=f'{history_id:08x}',
                resourcePath=f'LovePlusDemo/UI/Gallery/Dream/{girl}/LP2_Tm_Dream_{index:02d}'))
    return dict(schema=SCHEMA, sourceCodeSha256=CODE_HASH, entries=entries)


def build_catalog(root: Path = ROOT) -> dict:
    code = (root / 'extracted/partition0/exefs/code.bin').read_bytes()
    text_path = root / 'extracted/patch/SystemData/TextResource/textresource_jpn.trb'
    if not text_path.exists():
        text_path = root / 'extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb'
    text_bytes = text_path.read_bytes()
    result = extract_catalog(code, MainText(text_bytes), root / 'extracted/partition0/romfs/script/bin/script')
    result['sourceTextSha256'] = hashlib.sha256(text_bytes).hexdigest()
    return result


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=DEFAULT_OUTPUT)
    args = parser.parse_args()
    document = build_catalog()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n')
    print(f"Extracted {len(document['entries'])} original dream entries to {args.output}")


if __name__ == '__main__':
    main()
