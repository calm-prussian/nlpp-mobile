"""Extract event-gallery playback routes and history unlock IDs from code.bin.

The catalog contains original data, not inferred scheduling rules. Command 76
history writes are the unlock producer; playback-token equality is insufficient.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import struct
from pathlib import Path

from tools.LovePlusFriendGalleryEvidence import MainText
from tools.LovePlusToken64Contract import Sbn2File

ROOT = Path(__file__).resolve().parents[1]
CODE_HASH = '6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c'
SCHEMA = 'loveplus-event-gallery-catalog-v1'
DEFAULT_OUTPUT = ROOT / 'unity-assets/content/LovePlusDemo/Runtime/EventGallery/catalog.json'


def read_words(code: bytes, address: int, count: int, kind: str = 'I') -> tuple:
    offset = address - 0x100000
    size = struct.calcsize('<' + kind) * count
    if offset < 0 or offset + size > len(code):
        raise ValueError('Gallery table outside code.bin')
    return struct.unpack_from('<' + str(count) + kind, code, offset)


def extract_catalog(code: bytes, text: MainText, script_root: Path) -> dict:
    if hashlib.sha256(code).hexdigest() != CODE_HASH:
        raise ValueError('Unverified code.bin; table addresses are version-specific')
    entries, banks = [], {}
    personality_by_token = {}
    for group in range(256):
        tokens = read_words(code, 0x7d3098 + group * 24, 3, 'Q')
        if tokens[0] == 0:
            break
        for column, token in enumerate(tokens):
            personality_by_token[token] = column
    else:
        raise ValueError('Unterminated gallery personality table')
    rinko_neutral_appearance = set(read_words(code, 0x7d3468, 11, 'Q'))
    pointers = read_words(code, 0x8a6620, 6)
    categories = read_words(code, 0x7be30c, 6, 'H')
    starts = read_words(code, 0x7be2dc, 6)
    for mode, category in enumerate(('memory', 'minidrama')):
        for heroine, prefix in enumerate(('t', 'k', 'a')):
            slot = mode * 3 + heroine
            if mode == 0:
                count, unlock_pointer = read_words(code, 0x7ac264 + heroine * 8, 2)
                if count != 81:
                    raise ValueError('Unexpected memory gallery count')
            else:
                count, unlock_pointer = 20, 0x7ac27c + heroine * 0x50
            titles = text.table(categories[slot])
            if len(titles) != starts[slot] + count:
                raise ValueError('Gallery title and token counts differ')
            tokens = read_words(code, pointers[slot], count, 'Q')
            history = read_words(code, unlock_pointer, count)
            for index, (token, history_id) in enumerate(zip(tokens, history)):
                owner = prefix + f'{(token >> 40) & 0xffff:03d}'
                if owner not in banks:
                    banks[owner] = Sbn2File.read(script_root / (owner + '.sbin2'))
                bank = banks[owner]
                matches = [record for record in bank.records
                           if record.dispatch_token(0) == token & ~0xffff]
                if len(matches) != 1:
                    raise ValueError(f'Nonunique playback route {token:016x}')
                obj = matches[0].index
                if token & 0xffff not in {entry.selector for entry in bank.objects[obj].entry_points}:
                    raise ValueError(f'Missing playback selector {token:016x}')
                entries.append(dict(
                    id=f'{category}:{heroine}:{index}', category=category,
                    heroine=heroine, index=index, title=titles[starts[slot] + index],
                    token=f'{token:016x}', scriptOwner=owner, objectIndex=obj,
                    entrySelector=token & 0xffff, unlockHistoryId=f'{history_id:08x}',
                    hidden=mode == 0 and index == (9, 8, 9)[heroine],
                    replayFriendMode=mode == 0 or index == 0,
                    replayPersonality=(read_words(code, 0x7b9448 + heroine * 12 +
                                                 (personality_by_token[token] + 1) * 4, 1)[0]
                                       if token in personality_by_token else -1),
                    replayRinkoAppearanceFlag=(0 if token in rinko_neutral_appearance else 2)
                        if mode == 0 and heroine == 1 else -1))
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
    print(f"Extracted {len(document['entries'])} original gallery entries to {args.output}")


if __name__ == '__main__':
    main()
