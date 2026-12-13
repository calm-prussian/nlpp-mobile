"""Extract the separate native mode3 Capsule directory, preserving original indices.

Native audit dependencies are required on the authoring machine. Runtime reads
only the staged JSON; this never changes the existing303-entry event catalog.
"""
import argparse
import hashlib
import json
from pathlib import Path

from tools.LovePlusEventGalleryCatalog import CODE_HASH, ROOT, read_words
from tools.LovePlusFriendGalleryEvidence import MainText
from tools.LovePlusNativePhysics import PhysicsOracle
from tools.LovePlusToken64Contract import Sbn2File

SCHEMA = 'loveplus-capsule-gallery-catalog-v1'
DEFAULT_OUTPUT = ROOT / 'unity-assets/content/LovePlusDemo/Runtime/CapsuleGallery/catalog.json'


def extract_catalog(code, text, script_root, hidden_reader):
    if hashlib.sha256(code).hexdigest() != CODE_HASH:
        raise ValueError('Unverified code.bin for Capsule gallery tables')
    pointers = read_words(code, 0x8a6620 + 9 * 4, 3)
    categories = read_words(code, 0x7be30c + 9 * 2, 3, 'H')
    starts = read_words(code, 0x7be2dc + 9 * 4, 3)
    entries, banks = [], {}
    for girl, (prefix, count, history_address) in enumerate(zip(('t', 'k', 'a'), (39, 42, 42), (0x7ac768, 0x7ac804, 0x7ac8ac))):
        titles = text.table(categories[girl])
        if len(titles) != starts[girl] + count:
            raise ValueError('Capsule title count disagrees with original directory')
        tokens = read_words(code, pointers[girl], count, 'Q')
        histories = read_words(code, history_address, count)
        for index, (token, history) in enumerate(zip(tokens, histories)):
            owner = prefix + f'{(token >> 40) & 0xffff:03d}'
            if owner not in banks:
                banks[owner] = Sbn2File.read(script_root / (owner + '.sbin2'))
            bank = banks[owner]
            matches = [record for record in bank.records if record.dispatch_token(0) == token & ~0xffff]
            if len(matches) != 1:
                raise ValueError(f'Nonunique Capsule route: {token:016x}')
            obj = matches[0].index
            if token & 0xffff not in {entry.selector for entry in bank.objects[obj].entry_points}:
                raise ValueError(f'Missing Capsule selector: {token:016x}')
            hidden = hidden_reader(girl, index)
            if hidden not in (0, 1):
                raise ValueError('Invalid original Capsule hidden predicate')
            entries.append(dict(id=f'capsule:{girl}:{index}', heroine=girl, index=index,
                                title=titles[starts[girl] + index], token=f'{token:016x}',
                                scriptOwner=owner, objectIndex=obj, entrySelector=token & 0xffff,
                                unlockHistoryId=f'{history:08x}', hidden=bool(hidden)))
    return dict(schema=SCHEMA, nativeMode=3, sourceCodeSha256=CODE_HASH, entries=entries)


def build_catalog(root=ROOT):
    code = (root / 'extracted/partition0/exefs/code.bin').read_bytes()
    if hashlib.sha256(code).hexdigest() != CODE_HASH:
        raise ValueError('Unverified original binary')
    #PhysicsOracle itself independently enforces the same original input hash.
    oracle = PhysicsOracle()
    if oracle.code != code:
        raise ValueError('Native predicate input differs from the catalog input')
    from unicorn.arm_const import UC_ARM_REG_R0
    def hidden(girl, index):
        oracle.call(0x6d321c, (3, girl, index))
        return oracle.uc.reg_read(UC_ARM_REG_R0)
    text_path = root / 'extracted/patch/SystemData/TextResource/textresource_jpn.trb'
    if not text_path.exists():
        text_path = root / 'extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb'
    text_bytes = text_path.read_bytes()
    result = extract_catalog(code, MainText(text_bytes), root / 'extracted/partition0/romfs/script/bin/script', hidden)
    result['sourceTextSha256'] = hashlib.sha256(text_bytes).hexdigest()
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=DEFAULT_OUTPUT)
    args = parser.parse_args()
    result = build_catalog()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n')
    print('CAPSULE_CATALOG_OK:', len(result['entries']), 'original routes;', sum(not row['hidden'] for row in result['entries']), 'potential visible rows')
