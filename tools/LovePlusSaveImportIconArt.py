"""Draw a monochrome 3DS-to-save icon using the shared DataDelete card paths."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import shutil

import cairosvg
from PIL import Image

from tools.LovePlusDataManagementArt import GRAY, box, path, save_card
from tools.LovePlusTitleGridArt import checksum, meta

ROOT = Path(__file__).resolve().parents[1]
REVIEW = Path('build/original-3ds-import-review-20261121/art/import-icon')
DESTINATION = Path('unity-assets/bootstrap/LovePlusDemo/UI/DataManagementRedraw')
NAME = 'DD_Data_iconImport3ds'


def drawing():
    body = box(1.8, 6.8, 30.2, 16.2, radius=1.5)
    body += box(1.8, 25.2, 30.2, 16.2, radius=1.5)
    body += box(7.0, 9.8, 19.8, 10.2, width=.95, radius=.5)
    body += box(12.4, 28.5, 10.8, 9.7, width=.95, radius=.5)
    body += path('M5.0 33.3 H9.0 M7.0 31.3 V35.3', width=1.15)
    for x, y in ((27.7, 30.7), (29.5, 33.1), (25.9, 33.1), (27.7, 35.5)):
        body += f'<circle cx="{x}" cy="{y}" r=".65" fill="{GRAY}"/>'
    body += path('M5.1 24.1 H28.7', width=1.1)
    body += path('M36.2 24 H46.7 M43.0 20.3 L46.7 24 L43.0 27.7', width=1.9)
    # Reuse the exact card outline, inset and down arrow from Game Data Delete.
    body += '<g transform="translate(50 -3)">' + save_card(False) + '</g>'
    return '<svg xmlns="http://www.w3.org/2000/svg" width="80" height="48" viewBox="0 0 80 48">' + body + '</svg>\n'


def build(stage=False):
    folder = ROOT / REVIEW
    folder.mkdir(parents=True, exist_ok=True)
    svg = folder / (NAME + '.svg')
    image = folder / (NAME + '.png')
    svg.write_text(drawing())
    image.write_bytes(cairosvg.svg2png(bytestring=drawing().encode(), output_width=640, output_height=384))
    with Image.open(image) as png:
        assert png.mode == 'RGBA' and png.size == (640, 384) and png.getbbox()
        assert all(r == g == b for r, g, b, a in png.getdata() if a)
    catalog = dict(schema='loveplus-save-import-icon-v1', drawing=NAME, scale=8,
        width=80, height=48, sha256=checksum(image), svgSha256=checksum(svg),
        sharedCardSource='tools/LovePlusDataManagementArt.py',
        sharedCardSourceSha256=checksum(ROOT/'tools/LovePlusDataManagementArt.py'),
        note='Monochrome candidate for user review. GameDelete save_card(False) paths reused without raster edits.')
    (folder/'import-catalog.json').write_text(json.dumps(catalog, ensure_ascii=False, indent=2)+'\n')
    if stage:
        output = ROOT / DESTINATION
        for name in (image.name, 'import-catalog.json'):
            shutil.copyfile(folder/name, output/name)
            meta((output/name).with_suffix((output/name).suffix+'.meta'), texture=name.endswith('.png'))
    return dict(passed=True, candidate=str(image), staged=stage, sha256=catalog['sha256'])


if __name__ == '__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--stage',action='store_true')
    print(json.dumps(build(parser.parse_args().stage),ensure_ascii=False,indent=2))
