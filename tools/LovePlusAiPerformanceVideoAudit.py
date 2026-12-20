"""Decode real review MP4 samples; playback time alone is not animation evidence."""
from __future__ import annotations

import argparse
import io
import os
import shutil
import subprocess
from pathlib import Path

from PIL import Image, ImageChops, ImageStat
from tools.LovePlusAiPerformanceReview import ROOT, MIN_CAPTURE_VERSION, catalogue, read, atomic_json


def frame(ffmpeg, path, seconds):
    result = subprocess.run([ffmpeg, '-v', 'error', '-ss', str(seconds), '-i', str(path),
                             '-frames:v', '1', '-f', 'image2pipe', '-vcodec', 'png', '-'],
                            check=True, capture_output=True)
    return Image.open(io.BytesIO(result.stdout)).convert('RGB')


def differences(images):
    values = []
    for image in images[1:]:
        difference = ImageChops.difference(images[0], image)
        mean = sum(ImageStat.Stat(difference).mean) / 3
        mask = difference.convert('L').point(lambda value: 255 if value > 20 else 0)
        fraction = ImageStat.Stat(mask).mean[0] / 255
        values.append(dict(meanRgbDifference=round(mean, 4), changedFraction=round(fraction, 4)))
    return values


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=ROOT/'Builds/tmp/ai-performance-review')
    parser.add_argument('--ffmpeg', default=os.environ.get('LOVEPLUS_REVIEW_FFMPEG') or shutil.which('ffmpeg'))
    parser.add_argument('--girls', default='0,1,2')
    parser.add_argument('--entries', default='face:1,face:10,motion:594,motion:766')
    args = parser.parse_args()
    if not args.ffmpeg:
        parser.error('ffmpeg is required')
    catalog = catalogue()
    entries = {entry['id']: entry for entry in catalog['entries']}
    results = []
    for identity in args.entries.split(','):
        entry = entries[identity]
        for girl in map(int, args.girls.split(',')):
            binding = next(value for value in entry['bindings'] if value['girl'] == girl and value['variant'] == 0)
            metadata = read(args.output/'media'/(binding['media']+'.json'), {})
            row = dict(id=identity, girl=girl, media=binding['media'])
            if (metadata.get('captureVersion', 0) < MIN_CAPTURE_VERSION or
                    metadata.get('skinning') != 'cpu-baked-all-owners' or
                    metadata.get('sourceId') != catalog['sourceId']):
                row.update(passed=False, reason='Missing current all-owner CPU-skinned capture')
            else:
                times = [0, 1.5, 3.75] if entry['kind'] == 'face' else [0, metadata['duration']*.4, metadata['duration']*.8]
                images = [frame(args.ffmpeg, args.output/'media'/metadata['video'], time) for time in times]
                changes = differences(images)
                # Only these selected fixtures are required to change. Static poses
                # elsewhere in the original catalog are not automatically failures.
                threshold = .15 if entry['kind'] == 'face' else .5
                passed = max(value['meanRgbDifference'] for value in changes) > threshold
                row.update(passed=passed, sampleTimes=times, differences=changes)
                board = Image.new('RGB', (images[0].width*3, images[0].height))
                for column, image in enumerate(images):
                    board.paste(image, (column*image.width, 0))
                proof = args.output/'video-proof'/f'{identity.replace(":", "-")}-girl-{girl}.png'
                proof.parent.mkdir(parents=True, exist_ok=True)
                board.save(proof)
            results.append(row)
    report = dict(sourceId=catalog['sourceId'], passed=all(row['passed'] for row in results), entries=results)
    atomic_json(args.output/'video-audit.json', report)
    print(f'Decoded visual-change fixtures: {sum(row["passed"] for row in results)}/{len(results)} passed')
    raise SystemExit(0 if report['passed'] else 1)


if __name__ == '__main__':
    main()
