"""DataDelete's retail two-pose illustrations: 8x SVG redraw and native acts.

Only Package_04177/DataDelete PNG/BCLYT/BCLAN inputs are drawing references.
No production or previous HD illustration is read. The original two texture
poses and their native 50-frame CLTP clock remain independent of menu motion.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys

import cairosvg
from PIL import Image, ImageDraw, ImageFont
from tools.LovePlusTitleGridArt import checksum, meta

ROOT = Path(__file__).resolve().parents[1]
BASE = Path('partition0/romfs/Image/Package_04177/DataDelete')
SOURCE = Path('extracted') / BASE / 'timg'
OUTPUT = Path('unity-assets/bootstrap/LovePlusDemo/UI/DataManagementRedraw')
NATIVE = Path('unity-assets/bootstrap/LovePlusDemo/UI/DataManagementNative')
REVIEW = Path('build/title-data-management-20261118/icons')
SCALE = 8
GRAY = '#a5a5a5'


def path(d, fill='none', stroke=GRAY, width=1.8):
    return f'<path d="{d}" fill="{fill}" stroke="{stroke}" stroke-width="{width}" stroke-linejoin="round" stroke-linecap="round"/>'


def box(x, y, w, h, fill='white', stroke=GRAY, width=1.8, radius=0):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{radius}" fill="{fill}" stroke="{stroke}" stroke-width="{width}"/>'


def trash(opened):
    # Three straight grooves and a broad rounded foot, not a separate rectangle
    # plus diagonal line. Both poses are traced in the original 64x48 canvas.
    dx = -2 if opened else 0
    body = f'<g transform="translate({dx} 0)">'
    body += path('M38.2 16.4 H60.4 V37.8 Q60.4 42.9 55 42.9 H43.4 Q38.2 42.9 38.2 37.8 Z', 'white', width=2.1)
    for x, width in ((42.0, 2.15), (48.3, 2.75), (56.0, 1.85)):
        body += box(x, 19.3, width, 18.2, GRAY, 'none', 0)
    body += '</g>'
    if opened:
        # Detached lid tips clockwise; the handle remains part of its contour.
        body += path('M36.8 5.8 Q37.4 3.5 39.4 3.9 L42.8 5.0 L44.8 3.6 Q46 3.3 47.4 4.3 L48.7 6.6 L58.2 10.2 Q61 11.4 61.7 13.3 L61.1 14.3 Q60.8 14.8 58.7 14.2 L36.5 7.5 Z', 'white', width=1.9)
    else:
        body += path('M35.9 16.0 Q36 12.1 39.6 12.1 H43.6 L44.9 10.4 H50.3 L51.7 12.1 H58.3 Q61.7 12.4 61.7 16 Z', 'white', width=2.05)
    return body


def save_card(opened):
    dx, dy = (2, -4) if opened else (0, 0)
    b = f'<g transform="translate({dx} {dy})">'
    b += path('M4 14 H27 Q28.7 14 28.7 15.8 V19.7 Q28.7 20.6 26.8 20.6 V38 Q26.8 39.9 25.2 39.9 H4 Q2.1 39.9 2.1 37.9 V15.9 Q2.1 14 4 14 Z', 'white', width=1.9)
    b += path('M6.0 18.0 H23.5 V35.6 H8.1 Q6 35.6 6 33.4 Z', 'white', '#b4b4b4', .95)
    b += path('M13.7 32.5 H17.1 L15.4 34.4 Z', GRAY, 'none', 0)
    return b + '</g>'


def gallery_cards(opened):
    dx, dy = (2, -4) if opened else (0, 0)
    b = f'<g transform="translate({dx} {dy})">'
    # Two offset rectangular print frames; there is no invented solid backing.
    b += path('M4.3 14 H28.8 V35.9 Q28.8 37.2 27.4 37.2 H26.1 V17.8 H4.3 Z', 'white', width=1.8)
    # The photo aperture is truly transparent in the source PNG; white is
    # confined to the surrounding print border. Do not paint a mint backing.
    b += '<path d="M1.7 20.1 H23.3 Q24.1 20.1 24.1 20.9 V37.4 Q24.1 38.2 23.3 38.2 H1.7 Q.9 38.2 .9 37.4 V20.9 Q.9 20.1 1.7 20.1 Z M4.7 23.9 V34.4 H20.1 V23.9 Z" fill="white" fill-rule="evenodd" stroke="#a5a5a5" stroke-width="1.8"/>'
    b += path('M12.5 33.2 C10.4 31.6 8.5 29.4 8.6 27.6 C8.6 25.8 10.6 25.4 12.2 27.0 C13.8 25.3 16.4 25.7 16.4 27.8 C16.4 29.6 14.4 31.7 12.5 33.2 Z', 'white', width=1.1)
    return b + '</g>'


def documents():
    result = {}
    for icon, prefix in [('D', save_card), ('G', gallery_cards)]:
        for pose in (1, 2):
            body = prefix(pose == 2) + trash(pose == 2)
            result[f'DD_Data_icon{icon}_Anm0{pose}'] = '<svg xmlns="http://www.w3.org/2000/svg" width="64" height="48" viewBox="0 0 64 48">' + body + '</svg>\n'
    return result


def build(root=ROOT, review=REVIEW):
    output, native, report = root / OUTPUT, root / NATIVE, root / review
    for folder in (output, native, report / 'svg'):
        folder.mkdir(parents=True, exist_ok=True)
    meta(output.with_suffix('.meta'), folder=True)
    meta(native.with_suffix('.meta'), folder=True)
    rows = []
    for name, svg in documents().items():
        source, target = root / SOURCE / (name + '.png'), output / (name + '.png')
        with Image.open(source) as original:
            if original.size != (64, 48):
                raise ValueError('Original icon canvas changed: ' + name)
        (report / 'svg' / (name + '.svg')).write_text(svg)
        target.write_bytes(cairosvg.svg2png(bytestring=svg.encode(), output_width=512, output_height=384))
        original = native / (name + '.png')
        shutil.copyfile(source, original)
        meta(target.with_suffix('.png.meta'), texture=True)
        meta(original.with_suffix('.png.meta'), texture=True)
        rows.append(dict(drawing=name, source=source.relative_to(root).as_posix(), sourceSha256=checksum(source),
            sha256=checksum(target), width=64, height=48, svgSha256=checksum(report/'svg'/(name+'.svg'))))
    sys.path.insert(0, str(root / 'tools'))
    from LovePlusBclytPreview import parse_bclyt, parse_animation
    parts = []
    sources = []
    for number, pane in (('01', 'Pic_Data_iconD'), ('02', 'Pic_Data_iconG')):
        name = 'Pts_DD_icon' + number
        layout_path = root / 'extracted' / BASE / 'blyt' / (name + '.bclyt')
        layout = parse_bclyt(layout_path.read_bytes())
        acts = {}
        sources.append(dict(path=layout_path.relative_to(root).as_posix(), sha256=checksum(layout_path)))
        for act in ('01', '02'):
            path = root / 'extracted' / BASE / 'anim' / (name + '_Tag_Act' + act + '.bclan')
            acts[act] = parse_animation(path.read_bytes())
            sources.append(dict(path=path.relative_to(root).as_posix(), sha256=checksum(path)))
        parts.append(dict(name=name, pane=pane, layout=layout, acts=acts))
    presentation = native / 'presentation.json'
    presentation.write_text(json.dumps(dict(schema='loveplus-data-delete-icons-native-v1', parts=parts, sources=sources), indent=2)+'\n')
    meta(presentation.with_suffix('.json.meta'))
    catalog = dict(schema='loveplus-data-delete-icons-redraw-v1', scale=8, nativePackSha256=checksum(presentation), sources=rows,
        nativeClock=dict(fps=60, loopFrames=50, textureSwitchFrame=25),
        note='Four original64x48 poses; all native CLTP and pane-alpha keys preserved, including disabled acts.')
    (output/'catalog.json').write_text(json.dumps(catalog, indent=2)+'\n')
    meta(output/'catalog.json.meta')
    render_report(root, catalog, report)
    return check(root)


def render_report(root, catalog, report):
    font = ImageFont.truetype(str(root/'unity-assets/bootstrap/LovePlusDemo/Fonts/NotoSansCJKjp-Regular.otf'), 20)
    sheet = Image.new('RGBA', (1100, 1060), '#dce7e9'); draw = ImageDraw.Draw(sheet)
    draw.text((30,15), '3DS原图（最近邻）          原图线性放大                  8倍SVG重绘', font=font, fill='#33464b')
    for i, row in enumerate(catalog['sources']):
        y = 50 + i * 250
        draw.text((20,y), row['drawing'] + '  64×48', font=font, fill='#33464b')
        original = Image.open(root/row['source']).convert('RGBA')
        redraw = Image.open(root/OUTPUT/(row['drawing']+'.png')).convert('RGBA')
        for x, image, mode in ((80,original,Image.Resampling.NEAREST),(420,original,Image.Resampling.BILINEAR),(760,redraw,Image.Resampling.LANCZOS)):
            sheet.alpha_composite(image.resize((256,192),mode),(x,y+40))
    sheet.convert('RGB').save(report/'art-comparison.png')
    for pose in (1,2):
        image = Image.new('RGBA',(1100,540),'#dce7e9');d=ImageDraw.Draw(image)
        d.text((30,15),'原版 Act01：50帧循环，25帧切换姿势；左3DS原图，右重绘',font=font,fill='#33464b')
        for i,icon in enumerate(('D','G')):
            name=f'DD_Data_icon{icon}_Anm0{pose}'
            original=Image.open(root/SOURCE/(name+'.png')).convert('RGBA')
            redraw=Image.open(root/OUTPUT/(name+'.png')).convert('RGBA')
            d.text((30,70+i*230),'游戏数据删除' if icon=='D' else '画廊数据删除',font=font,fill='#33464b')
            image.alpha_composite(original.resize((320,240),Image.Resampling.NEAREST),(210,55+i*230))
            image.alpha_composite(redraw.resize((320,240),Image.Resampling.LANCZOS),(700,55+i*230))
        image.convert('RGB').save(report/f'animation-pose{pose}.png')
    listing = report/'animation.ffconcat'
    listing.write_text('ffconcat version 1.0\n'+''.join(f"file 'animation-pose{pose}.png'\nduration {25/60:.10f}\n" for _ in range(3) for pose in (1,2))+"file 'animation-pose2.png'\n")
    subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-f','concat','-safe','0','-i',str(listing),'-vf','fps=60','-t','2.5','-c:v','libx264','-pix_fmt','yuv420p','-movflags','+faststart','-y',str(report/'animation-comparison.mp4')],check=True)


def check(root=ROOT):
    data=json.loads((root/OUTPUT/'catalog.json').read_text())
    assert data['schema']=='loveplus-data-delete-icons-redraw-v1' and len(data['sources'])==4
    assert data['nativeClock']==dict(fps=60,loopFrames=50,textureSwitchFrame=25)
    assert checksum(root/NATIVE/'presentation.json')==data['nativePackSha256']
    native=json.loads((root/NATIVE/'presentation.json').read_text())
    for source in native['sources']:
        assert checksum(root/source['path'])==source['sha256']
    for row in data['sources']:
        assert checksum(root/row['source'])==row['sourceSha256']
        assert checksum(root/OUTPUT/(row['drawing']+'.png'))==row['sha256']
        assert checksum(root/NATIVE/(row['drawing']+'.png'))==row['sourceSha256']
        with Image.open(root/OUTPUT/(row['drawing']+'.png')) as image:
            assert image.mode=='RGBA' and image.size==(512,384) and image.getbbox()
    return dict(passed=True,assets=4,scale=8,frameSize=50,switchFrame=25)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check',action='store_true');parser.add_argument('--review-output',type=Path,default=REVIEW)
    args=parser.parse_args()
    print(json.dumps(check() if args.check else build(review=args.review_output),indent=2))
