"""Index one nearby Chinese dialogue example per review selector from the retail script bank."""
from __future__ import annotations

import argparse
import gzip
import hashlib
import json
import re
import zlib
from collections import Counter, defaultdict
from pathlib import Path

from tools.LovePlusAiPerformanceReview import ROOT, atomic_json, catalogue, read

SCHEMA = 'loveplus-ai-performance-context-v1'
COMMANDS = {
    50: ('motion', 'motion'), 52: ('motion', 'nextMotion'),
    592: ('motion', 'nextMotionQueue'), 942: ('motion', 'motion2'),
    53: ('face', 'setFace'), 54: ('face', 'setNextFace'),
    596: ('face', 'setNextFaceQueue'),
}
LIMITS = {'face': 64, 'motion': 1370}
RICH_NAME = re.compile(r'▲[^▲]*▲')
HAN = re.compile(r'[\u3400-\u9fff]')
KANA = re.compile(r'[\u3040-\u30ff]')
WINDOW = 42


def digest(raw):
    return hashlib.sha256(raw).hexdigest()


def constant(argument):
    if argument and argument['value']['kind'] == 'constant':
        return argument['value']['value']
    return None


def argument_value(operation):
    args = operation.get('arguments', [])
    return constant(args[-1]) if args else None


def script_selector(operation, value):
    command = operation.get('function_id')
    if command not in COMMANDS:
        return None
    if value is None:
        return None
    kind, _ = COMMANDS[command]
    if kind == 'motion':
        # Original motion commands read the final argument as signed S16.
        value &= 0xffff
    if 0 <= value < LIMITS[kind]:
        return kind, value
    return None


def successors(block):
    term = block['terminator']
    if term['op'] in ('jump', 'fallthrough'):
        return (term['target'],)
    if term['op'] == 'jump_if':
        return tuple(dict.fromkeys((term['target'], term['fallthrough'])))
    return ()


def local_constant(expression, location, blocks, reverse, entries, trail=frozenset()):
    if expression['kind'] == 'constant':
        return expression['value']
    if expression['kind'] != 'slot_read' or expression['domain'] != 'local' or len(trail) >= 24:
        return None
    label, index = location
    operations = blocks[label]['operations']
    # The read occurred at its snapshot, which can precede later slot writes.
    snapshot = next((i for i, op in enumerate(operations[:index])
                     if op['op'] == 'slot_snapshot' and op['source_offsets'][0] == expression['source_offset']), None)
    if snapshot is None:
        return None
    return reaching_local(expression['slot'], (label, snapshot), blocks, reverse, entries, trail)


def reaching_local(slot, location, blocks, reverse, entries, trail):
    if (slot, location) in trail or len(trail) >= 24:
        return None
    trail = trail | {(slot, location)}
    label, index = location
    operations = blocks[label]['operations']
    for i in range(index - 1, -1, -1):
        op = operations[i]
        if op['op'] == 'slot_write' and op['domain'] == 'local' and op['slot'] == slot:
            return local_constant(op['value'], (label, i), blocks, reverse, entries, trail)
    if label in entries or not reverse.get(label):
        return None
    value = None
    for parent in reverse[label]:
        found = reaching_local(slot, (parent, len(blocks[parent]['operations'])),
                               blocks, reverse, entries, trail)
        if found is None or (value is not None and found != value):
            return None
        value = found
    return value


class ChineseScenes:
    def __init__(self, content):
        base = content / 'scene-data'
        index = read(base / 'scene_data_index_v1.json')
        self.pack = base / index['pack']
        self.pack_digest = index['pack_sha256']
        self.scenes = {row['name']: row for row in index['entries'] if row['bank'] == 'script'}

    def scene(self, script):
        entry = self.scenes[script]
        with self.pack.open('rb') as stream:
            stream.seek(entry['offset'])
            raw = zlib.decompress(stream.read(entry['length']))
        if digest(raw) != entry['sha256']:
            raise ValueError('SceneData digest differs: ' + script)
        scene = json.loads(raw)
        if scene['id'] != f'lp2:script:{script}' or scene['pairing_status'] != 'paired':
            raise ValueError('SceneData pairing differs: ' + script)
        return scene


def text_of(scene_object, index):
    record = scene_object['records'][index]
    texts = scene_object['texts']
    if record['kind'] == 'dialogue':
        return texts[record['speaker_text_index']]['value'], texts[record['dialogue_text_index']]['value']
    if record['kind'] == 'choice_option':
        return '选项', texts[record['option_text_index']]['value']
    return '', ''


def usable_dialogue(scene_object):
    result = {}
    for record in scene_object['records']:
        index = record['index']
        if record['kind'] != 'dialogue':
            continue
        _, text = text_of(scene_object, index)
        probe = RICH_NAME.sub('', text)
        # Japanese furigana can occur inside original name tokens in the Chinese patch.
        if HAN.search(probe) and not KANA.search(probe):
            result[index] = len(HAN.findall(probe))
    return result


def voice_map(scene_object):
    values = {}
    for record in scene_object['records']:
        if record['kind'] != 'dialogue':
            continue
        for cue in record.get('values', []):
            if cue.get('voice_id') is not None:
                values.setdefault(cue['voice_id'], record['index'])
    return values


def dialogue_at(operation, voice):
    if operation['op'] == 'dispatch_id':
        return operation['dispatch_id'], 'dispatch'
    if operation.get('function_id') == 8:
        return voice.get(argument_value(operation)), 'voice'
    return None, None


def nearby(blocks, edges, entries, location, delta, records, voice):
    """Walk a single unambiguous path. Stop at another object call or a choice."""
    label, operation_index = location
    results, seen_records, visited = [], set(), {label}
    for distance in range(1, WINDOW + 1):
        operations = blocks[label]['operations']
        operation_index += delta
        while not 0 <= operation_index < len(operations):
            options = edges.get(label, ())
            if (len(options) != 1 or options[0] in visited
                    or (delta < 0 and label in entries)):
                return results
            label = options[0]
            visited.add(label)
            operations = blocks[label]['operations']
            operation_index = 0 if delta > 0 else len(operations) - 1
        operation = operations[operation_index]
        if operation['op'] in ('dispatch_token64', 'dispatch_id_group'):
            return results
        record, via = dialogue_at(operation, voice)
        if record in records and record not in seen_records:
            seen_records.add(record)
            results.append(dict(record=record, offset=operation['source_offsets'][0],
                                side='before' if delta < 0 else 'after', distance=distance,
                                via=via))
            if len(results) == 2:
                break
    return results


def example_score(before, after, records, command):
    front = after[0] if after else None
    back = before[0] if before else None
    nearest = min((row['distance'] for row in (front, back) if row), default=WINDOW)
    nearby_chars = max((records[row['record']] for row in (front, back) if row), default=0)
    return (int(nearest <= 12), min(nearby_chars, 24), bool(front and back), -nearest,
            command in (50, 53, 942), bool(front))


def keep(pool, key, rank, example):
    previous = pool.get(key)
    if previous is None or rank > previous[0]:
        pool[key] = (rank, example)


def dialogue_window(blocks, reverse, forward, entries, location, records, voice):
    before = nearby(blocks, reverse, entries, location, -1, records, voice)
    after = nearby(blocks, forward, entries, location, 1, records, voice)
    # A voice cue and its later dispatch can identify the same DBIN page.
    after_ids = {row['record'] for row in after}
    return [row for row in before if row['record'] not in after_ids], after


def object_excerpt(blocks, reached, records, voice):
    result = []
    for label in blocks:
        if label not in reached:
            continue
        for op in blocks[label]['operations']:
            record, via = dialogue_at(op, voice)
            if record in records:
                result.append(dict(record=record, offset=op['source_offsets'][0],
                                   side='reference', via=via))
    return result


def find_examples(content, scenes, bank):
    direct, mentions = {}, {}
    object_refs = {}
    counts, dynamic = Counter(), Counter()
    for source in bank:
        script = source['id'].removeprefix('script-')
        path = content / source['path']
        raw = path.read_bytes()
        if len(raw) != source['size'] or digest(raw) != source['sha256']:
            raise ValueError('Script bank digest differs: ' + script)
        objects = json.loads(gzip.decompress(raw))['objects']
        scene = scenes.scene(script)
        if len(objects) != len(scene['objects']):
            raise ValueError('SBIN2 and DBIN2 object counts differ: ' + script)
        for obj, scene_obj in zip(objects, scene['objects']):
            if obj['index'] != scene_obj['index']:
                raise ValueError('SBIN2 and DBIN2 object index differs: ' + script)
            blocks = {block['label']: block for block in obj['blocks']}
            entries = {entry['target'] for entry in obj['entry_points']}
            forward = {label: successors(block) for label, block in blocks.items()}
            reverse = defaultdict(list)
            for label, targets in forward.items():
                for target in targets:
                    reverse[target].append(label)
            reached = set()
            pending = list(entries)
            while pending:
                label = pending.pop()
                if label not in reached:
                    reached.add(label)
                    pending.extend(forward[label])
            reverse = defaultdict(list, {label: [parent for parent in parents if parent in reached]
                                         for label, parents in reverse.items()})
            records, voice = usable_dialogue(scene_obj), voice_map(scene_obj)
            excerpt = None
            for label, block in blocks.items():
                if label not in reached:
                    continue
                for index, operation in enumerate(block['operations']):
                    location = (label, index)
                    command = operation.get('function_id')
                    if command not in COMMANDS:
                        continue
                    counts[command] += 1
                    value = argument_value(operation)
                    args = operation['arguments']
                    had_variable = value is None and bool(args)
                    if had_variable:
                        value = local_constant(args[-1]['value'], location, blocks, reverse, entries)
                    resolved = had_variable and value is not None
                    key = script_selector(operation, value)
                    if key is None:
                        if args and value is None:
                            dynamic[command] += 1
                        continue
                    example = dict(script=script, object=obj['index'], offset=operation['source_offsets'][0],
                                   command=command, name=COMMANDS[command][1], selector=key[1],
                                   match='resolved' if resolved else 'direct')
                    mentions.setdefault(key, example)
                    before, after = dialogue_window(blocks, reverse, forward, entries, location, records, voice) if records else ([], [])
                    if before or after:
                        rank = (not resolved, *example_score(before, after, records, command))
                        keep(direct, key, rank, dict(example, lines=[*reversed(before), *after]))
                    elif records and key not in direct:
                        if excerpt is None:
                            excerpt = object_excerpt(blocks, reached, records, voice)
                        if excerpt:
                            line = min(excerpt, key=lambda row: abs(row['offset'] - example['offset']))
                            distance = abs(line['offset'] - example['offset'])
                            rank = (min(records[line['record']], 12), -distance)
                            keep(object_refs, key, rank, dict(example, match='object_reference', lines=[line]))
    return direct, object_refs, mentions, counts, dynamic


def body_aliases(entries):
    result = defaultdict(list)
    for entry in entries:
        if entry['kind'] == 'motion':
            signature = tuple(b['motion'] for b in entry['bindings'] if b['variant'] == 0)
            result[signature].append(entry['selector'])
    return {selector: group for group in result.values() for selector in group}


def build(content, performance):
    manifest = read(content / 'catalog.json')
    bank = next(group['files'] for group in manifest['packages'] if group['id'] == 'scenario-script-bank-all')
    scenes = ChineseScenes(content)
    if digest(scenes.pack.read_bytes()) != scenes.pack_digest:
        raise ValueError('Chinese SceneData pack digest differs')
    direct, object_refs, mentions, counts, dynamic = find_examples(content, scenes, bank)
    aliases = body_aliases(performance['entries'])
    rows = {}
    for entry in performance['entries']:
        kind, selector = entry['kind'], entry['selector']
        key = kind, selector
        if key in direct:
            rows[entry['id']] = direct[key][1]
            continue
        candidates = [direct[kind, other] for other in aliases.get(selector, []) if (kind, other) in direct]
        if candidates:
            example = max(candidates, key=lambda candidate: candidate[0])[1]
            rows[entry['id']] = dict(example, match='body_alias')
        elif key in object_refs:
            rows[entry['id']] = object_refs[key][1]
        elif key in mentions:
            rows[entry['id']] = dict(mentions[key], match='no_dialogue')
        else:
            rows[entry['id']] = dict(match='not_located')
    summary = {kind: dict(Counter(rows[e['id']]['match'] for e in performance['entries'] if e['kind'] == kind))
               for kind in LIMITS}
    return dict(schema=SCHEMA, sourceId=performance['sourceId'], packSha256=scenes.pack_digest,
                scriptCount=len(bank), commandCounts=counts, unresolvedArgumentCounts=dynamic,
                summary=summary, entries=rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=ROOT)
    parser.add_argument('--output', type=Path, default=ROOT/'Builds/tmp/ai-performance-review')
    args = parser.parse_args()
    document = build(args.root/'resource/rom', catalogue(args.root))
    atomic_json(args.output/'script-context.json', document)
    print(json.dumps(dict(scripts=document['scriptCount'], summary=document['summary'],
                          dynamic=document['unresolvedArgumentCounts']), ensure_ascii=False))


if __name__ == '__main__':
    main()
