"""Stage the approved Romantic Round 13.5 Title menu without changing its pixels."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import shutil

from PIL import Image

from tools.LovePlusTitleGridArt import checksum, meta

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = Path('unity-assets/bootstrap/LovePlusDemo/UI/TitleMenuRedraw')
APPROVED_FONT_SHA = '948a0b04dc9c965ff6d54aac2616ca9621bffc5af5693e8caeb47b57a2e14974'
REVIEW = Path('build/title-menu-native-review-20261117/review-fonts-v4/romantic-round')


def check(root):
    folder = root / OUTPUT
    catalog = json.loads((folder/'catalog.json').read_text())
    if (catalog['schema'] != 'loveplus-title-menu-redraw-v1' or len(catalog['sources']) != 17 or
            catalog['font']['size'] != 13.5 or catalog['font']['sha256'] != APPROVED_FONT_SHA or
            catalog['textPosition'] != [21.5,0]):
        raise ValueError('Title menu approval/coverage does not match')
    for row in catalog['sources']:
        original, drawing = root/row['source'], folder/(row['drawing']+'.png')
        if checksum(original) != row['sourceSha256'] or checksum(drawing) != row['sha256']:
            raise ValueError('Title menu input/output changed: '+row['resource'])
        with Image.open(drawing) as image:
            if image.mode != 'RGBA' or image.size != (row['width']*8,row['height']*8) or not image.getbbox():
                raise ValueError('Title menu drawing is empty or has the wrong canvas')
        if not drawing.with_suffix('.png.meta').is_file():
            raise ValueError('Missing unique Unity import metadata: '+str(drawing))
    return dict(passed=True,assets=17,font='浪漫雅圆',fontSize=13.5,textPosition=catalog['textPosition'])


def build(root, review):
    approved = json.loads((review/'catalog.json').read_text())
    if (approved['labelFont']['sha256'] != APPROVED_FONT_SHA or approved['labelFont']['size'] != 13.5 or
            approved['layout']['position'] != [21.5,0] or len(approved['assets']) != 17):
        raise ValueError('Expected the approved Romantic Round 13.5 review')
    folder = root/OUTPUT
    folder.mkdir(parents=True,exist_ok=True)
    meta(folder.with_suffix('.meta'),folder=True)
    sources = []
    for row in approved['assets']:
        source, original = review/row['drawing'],root/row['source']
        if checksum(source) != row['drawingSha256'] or checksum(original) != row['sourceSha256']:
            raise ValueError('Approved image or native source changed: '+row['name'])
        target = folder/(row['name']+'.png')
        shutil.copyfile(source,target)
        meta(target.with_suffix('.png.meta'),texture=True)
        with Image.open(original) as image:
            width,height = image.size
        sources.append(dict(resource='LovePlusDemo/UI/Title/'+row['name'],drawing=row['name'],
            source=row['source'],sourceSha256=row['sourceSha256'],sha256=checksum(target),
            width=width,height=height,reviewSvgSha256=row['svgSha256']))
    catalog = dict(schema='loveplus-title-menu-redraw-v1',scale=8,font=approved['labelFont'],
        reviewCatalogSha256=checksum(review/'catalog.json'),textPosition=[21.5,0],
        sources=sources,note='Approved Romantic Round 13.5; native sprites, material colours and BCLAN remain authoritative.')
    (folder/'catalog.json').write_text(json.dumps(catalog,ensure_ascii=False,indent=2)+'\n')
    meta(folder/'catalog.json.meta')
    return check(root)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--review',type=Path,default=ROOT/REVIEW)
    parser.add_argument('--check',action='store_true')
    args = parser.parse_args()
    print(json.dumps(check(ROOT) if args.check else build(ROOT,args.review),ensure_ascii=False,indent=2))
