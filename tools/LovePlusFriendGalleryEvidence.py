"""Read original MemoryGallery names and dispatch tokens, never guide rules.

The guide catalog is joined only after independent extraction. Gallery playback
identity does NOT prove eligibility or selection by the normal Friend scheduler.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import struct
import unicodedata
from pathlib import Path

from tools.LovePlusNativePhysics import PhysicsOracle
from tools.LovePlusToken64Contract import Sbn2File
from tools.LovePlusFriendConditionContract import parse
from tools.LovePlusFriendPostDreamEvidence import query_paths


ROOT = Path(__file__).resolve().parents[1]
GIRLS = (('manaka', 't'), ('rinko', 'k'), ('nene', 'a'))


class MainText:
    """Original main TRB INDX -> STRI -> CDEI/CDEB, no localized workbook."""

    def __init__(self, data: bytes):
        self.chunks = {}
        cursor = 0
        while cursor + 8 <= len(data):
            tag, length = struct.unpack_from('<4sI', data, cursor)
            end = cursor + 8 + length
            if end > len(data):
                raise ValueError('Truncated TRB chunk')
            self.chunks[tag] = data[cursor + 8:end]
            cursor = end
            if tag == b'INDX':
                break
        if not {b'INDX', b'STRI', b'STRB', b'CDEI', b'CDEB'} <= self.chunks.keys():
            raise ValueError('Missing main TRB chunks')

    def table(self, category: int) -> list[str]:
        index = self.chunks[b'INDX']
        group, = struct.unpack_from('<I', index, (category >> 8) * 4)
        if not group:
            raise ValueError('Absent text group')
        count, = struct.unpack_from('<I', index, group)
        low = category & 255
        if low >= count:
            raise ValueError('Absent text table')
        relative, = struct.unpack_from('<I', index, group + 4 + low * 4)
        table = group + relative
        length, = struct.unpack_from('<I', index, table)
        ids = struct.unpack_from('<' + 'H' * length, index, table + 4)
        return [self.decode(i) for i in ids]

    def decode(self, string_id: int) -> str:
        offset, _, flag = struct.unpack_from('<IHH', self.chunks[b'STRI'], string_id * 8)
        if flag == 2:
            return ''
        pool = self.chunks[b'STRB']
        if flag == 1:
            return pool[offset:pool.index(0, offset)].decode('utf-8')
        if flag != 0:
            raise ValueError('Unknown text encoding')
        result = []
        while pool[offset]:
            code = pool[offset]
            offset += 1
            if code & 128:
                code = ((code & 127) << 8) | pool[offset]
                offset += 1
            glyph, = struct.unpack_from('<H', self.chunks[b'CDEI'], code * 2)
            glyphs = self.chunks[b'CDEB']
            result.append(glyphs[glyph:glyphs.index(0, glyph)].decode('utf-8'))
        return ''.join(result)


def normalize_title(value: str) -> str:
    # Typography only. Never translate, remove words or use fuzzy matching.
    return ''.join(unicodedata.normalize('NFKC', value).replace('‐', '-').split())


def join_catalog(rows: list[dict], catalog: dict) -> list[dict]:
    output = []
    for case in catalog['cases']:
        if case['scope'] != 'friend_mode':
            continue
        matches = [row for row in rows if row['girl'] == case['girl'] and not row['hidden_by_original_filter'] and
                   normalize_title(row['title']) == normalize_title(case['display']['chinese_name'])]
        basis = 'exact_localized_title_typography_only'
        previous = case['original_evidence']
        if not matches and previous['status'] == 'SceneIdentityVerified':
            matches = [row for row in rows if row['girl'] == case['girl'] and
                       row['token'].lower() == previous['token'].lower()]
            basis = 'previous_independent_original_identity'
        output.append(dict(case_id=case['case_id'], family=case['family'],
                           guide_title=case['display']['japanese_name'],
                           status='GalleryIdentityVerified' if len(matches) == 1 else 'NeedsIdentityReview',
                           match_basis=basis if len(matches) == 1 else None,
                           gallery_indices=[row['gallery_index'] for row in matches],
                           tokens=[row['token'] for row in matches]))
    return output


def build_document() -> dict:
    from unicorn.arm_const import UC_ARM_REG_R0

    oracle = PhysicsOracle()  # Verifies the complete original code.bin SHA.
    sources = {}

    def source(path):
        data = path.read_bytes()
        from tools.LovePlusResourcePaths import historical_source_id
        sources[historical_source_id(str(path.relative_to(ROOT)))] = hashlib.sha256(data).hexdigest()
        return data

    source(ROOT / 'extracted/partition0/exefs/code.bin')
    original_text = MainText(source(ROOT / 'extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb'))
    text = MainText(source(ROOT / 'extracted/patch/SystemData/TextResource/textresource_jpn.trb'))
    if original_text.chunks[b'INDX'] != text.chunks[b'INDX']:
        raise ValueError('Patch changed logical text identities')
    raw = source(ROOT / 'unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes')
    conditions = parse(raw)
    results = {row['index']: row['token'].lower() for row in conditions['results']}
    by_token = {}
    for query in conditions['queries']:
        for result, branch in query_paths(conditions, raw, query['name']):
            by_token.setdefault(int(results[result], 16), []).append(
                dict(query=query['name'], result_index=result, predicates=branch))

    banks, rows = {}, []
    for girl, (name, prefix) in enumerate(GIRLS):
        category = oracle.read(0x7BE30C + girl * 2, 'H')[0]
        title_start = oracle.read(0x7BE2DC + girl * 4, 'I')[0]
        titles = text.table(category)
        pointer = oracle.read(0x8A6620 + girl * 4, 'I')[0]
        # Count from original category table, not the guide's 71 rows.
        for index, title in enumerate(titles[title_start:]):
            token = oracle.read(pointer + index * 8, 'Q')[0]
            oracle.call(0x43F07C, (0xB00000, girl, 0, index))
            actual, = struct.unpack('<Q', oracle.uc.mem_read(0xB00100, 8))
            if actual != token:
                raise ValueError('Original Gallery setter differs from table')
            oracle.call(0x6D321C, (0, girl, index))
            hidden = bool(oracle.uc.reg_read(UC_ARM_REG_R0))
            owner = prefix + f'{(token >> 40) & 0xFFFF:03d}'
            if owner not in banks:
                path = ROOT / f'extracted/partition0/romfs/script/bin/script/{owner}.sbin2'
                source(path)
                banks[owner] = Sbn2File.read(path)
            matches = [record for record in banks[owner].records
                       if record.dispatch_token(0) == token & ~0xFFFF]
            if len(matches) != 1:
                raise ValueError(f'Non-unique SBN2 route {token:016x}')
            record = matches[0]
            if token & 0xFFFF not in {entry.selector for entry in banks[owner].objects[record.index].entry_points}:
                raise ValueError(f'Absent SBN2 selector {token:016x}')
            rows.append(dict(girl=name, gallery_index=index, title=title,
                             text_category=f'0x{category:04x}', text_index=title_start + index,
                             table_address=f'0x{pointer + index * 8:08x}',
                             token=f'0x{token:016x}', script_owner=owner, object=record.index,
                             entry_selector=token & 0xFFFF, hidden_by_original_filter=hidden,
                             exact_condition_routes=by_token.get(token, [])))
    catalog = json.loads((ROOT / 'docs/learning/friend-mode-black-box-cases-v1.json').read_text())
    joined = join_catalog(rows, catalog)
    return dict(schema='loveplus-friend-gallery-evidence-v1', runtime_input=False,
                scope='Identity and scheduler acceptance only; no presentation acceptance',
                original_sources=sources,
                original_functions=dict(menu='0x0043511c', visible_index='0x00434340',
                                        title='0x006d283c', text='0x006c0d4c',
                                        token_setter='0x0043f07c', filter='0x006d321c',
                                        dispatch_function='0x003f4180'),
                title_source='Chinese patch labels; main INDX byte-identical to original; no fuzzy translation matching',
                summary=dict(gallery_entries=len(rows), arm_token_checks=len(rows),
                             guide_cases=len(joined),
                             uniquely_matched=sum(row['status'] == 'GalleryIdentityVerified' for row in joined)),
                gallery=rows, guide_join=joined)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--output', type=Path, default=ROOT / 'docs/learning/friend-gallery-evidence-v1.json')
    args = parser.parse_args()
    document = build_document()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n')
    print(json.dumps(document['summary']))


if __name__ == '__main__':
    main()
