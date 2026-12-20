"""Freeze the local review and export its presentation choices for the AI room."""
from argparse import ArgumentParser
from pathlib import Path
import hashlib
import json

from tools.LovePlusAiPerformanceReview import ROOT, Workbench, atomic_json


def build(bench):
    data = bench.data()
    export = dict(data['review'], minimumCaptureVersion=data['minimumCaptureVersion'],
                  scope=data['previewScope'], faceSelectionRule=data.get('faceSelectionRule'), entries=[])
    runtime = dict(schema='loveplus-ai-performance-catalog-v1', reviewRevision=data['review']['revision'],
                   sourceId=data['sourceId'], faces=[], motions=[])
    for entry in data['entries']:
        reviews, rows = [], []
        for girl, draft in enumerate(entry['drafts']):
            decision = data['review']['entries'].get(f"{entry['id']}/girl:{girl}")
            reviews.append(decision)
            state = decision['state'] if decision else 'pending'
            label = (decision and decision.get('label')) or draft['label']
            row = dict(label=label, state=state, tentative=bool(draft.get('uncertainty')),
                       tags=draft.get('tags', []))
            if entry['kind'] == 'face':
                guide = draft.get('aiExpression')
                if not guide:
                    raise ValueError(f"Missing contextual expression description for {entry['id']} girl {girl}")
                row.update(canonical=guide['canonicalSelector'], use=guide['useWhen'], boundary=guide['selectionBoundary'])
            else:
                media = entry['bindings'][girl]['media']
                clip = bench.metadata(bench.output / 'media' / (media + '.json'))
                row['seconds'] = round(min(35, clip['duration']), 2)
            rows.append(row)
        export['entries'].append(dict(id=entry['id'], kind=entry['kind'], selector=entry['selector'],
                                      drafts=entry['drafts'], reviews=reviews))
        runtime['faces' if entry['kind'] == 'face' else 'motions'].append(rows)
    if len(runtime['faces']) != 64 or len(runtime['motions']) != 1370:
        raise ValueError('Unexpected number of performance selectors')
    runtime['exportSha256'] = hashlib.sha256(
        json.dumps(export, ensure_ascii=False, separators=(',', ':'), allow_nan=False).encode()).hexdigest()
    return export, runtime


def main():
    parser = ArgumentParser(description=__doc__)
    parser.add_argument('--review', type=Path, default=ROOT/'Builds/tmp/ai-performance-review')
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--runtime', type=Path, required=True)
    args = parser.parse_args()
    bench = Workbench(ROOT, args.review)
    audit = bench.audit()
    if not audit['complete']:
        raise ValueError('Review preview coverage is incomplete')
    export, runtime = build(bench)
    atomic_json(args.output, export)
    atomic_json(args.runtime, runtime)
    print('Frozen %d selectors at human revision %d' % (len(export['entries']), export['revision']))


if __name__ == '__main__':
    main()
