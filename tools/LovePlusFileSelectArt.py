"""FileSelect SVG redraws and original BCLYT/BCLAN presentation inputs.

Retail converted PNGs are the only drawing references. Existing external
originals keep their import path; only missing originals are staged internally.
Generated PNG/SVG payloads are handed off separately from source control.
"""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path
import shutil
import sys

import cairosvg
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from PIL import Image, ImageDraw, ImageFont

from tools.LovePlusTitleGridArt import checksum, meta
from tools import LovePlusTitleMenuNativeArt as art

ROOT = Path(__file__).resolve().parents[1]
SOURCE = Path('resource/textures/converted/partition0/romfs/Image/Package_05142/FileSelect/timg')
OUTPUT = Path('unity-assets/bootstrap/LovePlusDemo/UI/FileSelectRedraw')
NATIVE = Path('unity-assets/bootstrap/LovePlusDemo/UI/FileSelectNative')
FONT = Path('unity-assets/bootstrap/LovePlusDemo/Fonts/NotoSansCJKjp-Regular.otf')
SCALE = 8
REVIEW = Path('build/file-select-refinement-20261117')
MODE_FONT_SIZE = 15
MODE_OUTLINE = 6.8
SLOT_LABELS = range(4, 7)


def star(cx, cy, outer, inner, fill):
    points = [(cx + (outer if i % 2 == 0 else inner) * math.sin(i * math.pi / 5),
               cy - (outer if i % 2 == 0 else inner) * math.cos(i * math.pi / 5)) for i in range(10)]
    return '<polygon points="' + ' '.join(f'{x:.5f},{y:.5f}' for x,y in points) + f'" fill="{fill}"/>'


def medal(tier):
    # Original 32px transparent canvas: ribbon x10..22/y5..16, star y14..25.
    ribbon, outer, inner = [('#77bde0','#ffd739','#ffeb79'),
                            ('#83d3d6','#3184e7','#73b8ff'),
                            ('#e9798f','#db60dd','#f89eea')][tier]
    b = art.rect(10.5,5,11,7.8,ribbon)
    b += art.path('M10.5 12.8 L16 17 L21.5 12.8 Z',ribbon)
    b += art.rect(12,5,1.5,8.6,'#f5ffff') + art.rect(14.3,5,3.4,9.8,['#ec7f97','#ffdc56','#80c7ed'][tier])
    b += art.rect(18.5,5,1.5,8.6,'#f5ffff')
    # Ten triangular faces meet at a raised center, as on the native metal
    # star. A second inset star made the earlier drawing look flat.
    palettes=[['#fff7b0','#ffe36b','#edb82b','#d49a19','#ffd94c',
               '#f4bb27','#ffdc55','#fff29a','#fff8bf','#ffe677'],
              ['#bbdeff','#79b6ff','#387dcf','#2057aa','#5b9be7',
               '#2c68b6','#64a6ee','#9acdff','#c0e3ff','#77b1f1'],
              ['#ffe0ff','#f5a8f7','#ca59cd','#a83daa','#df7fe5',
               '#bc4cbd','#eb93ed','#ffcbff','#ffe7ff','#f4aff5']]
    points=[(16+(6.1 if i%2==0 else 2.8)*math.sin(i*math.pi/5),
             19.1-(6.1 if i%2==0 else 2.8)*math.cos(i*math.pi/5)) for i in range(10)]
    b+='<g transform="translate(.18 .3)" opacity=".2">'+star(16,19.1,6.1,2.8,'#52504b')+'</g>'
    for i,(x,y) in enumerate(points):
        nx,ny=points[(i+1)%10]
        b+=art.path(f'M16 18.65 L{x:.5f} {y:.5f} L{nx:.5f} {ny:.5f} Z',palettes[tier][i])
    b+=art.path('M16 13 L16 18.65 L10.2 17.2','none',inner,.18)
    return art.svg((32,32),b)


def mode_icon(state):
    # Trace the two circular arrows around the original clock. Preserve the
    # asymmetry of their arrowheads and the 64px canvas, including its shadow.
    top='M12 18 A25 25 0 0 1 56 26 L61 26 L51 38 L41 26 L47 26 A17 17 0 0 0 18 22 Z'
    bottom='M53 44 A25 25 0 0 1 8 34 L2 34 L12 22 L22 34 L16 34 A17 17 0 0 0 47 40 Z'
    colors=[('#ffca54','#85cbd0'),('#279cac','#279cac'),('#83cbd2','#ffd05e'),('#a8afb4','#a8afb4')][state]
    shadow='<g transform="translate(1.2 1.6)" opacity=".32">'+art.path(top,'#626d73', '#626d73',4)+art.path(bottom,'#626d73','#626d73',4)+'</g>'
    b=shadow+art.ellipse(32,32,26,26,'#f9ffff')+art.path(top,colors[0],'#ffffff',2.6)+art.path(bottom,colors[1],'#ffffff',2.6)
    b+=art.ellipse(32,32,11.2,11.2,'#f9ffff','#a8babd',1.4)
    b+=art.path('M32 22 L32 32 L27 38','none','#a1bec3',1.9)
    b+=art.path('M21 21 L24 24 M40 40 L43 43 M43 21 L40 24 M24 40 L21 43','none','#a8babd',1.4)
    b+=art.ellipse(32,32,1.4,1.4,'#9db9c0')
    if state==3:
        b+=art.ellipse(31,29.8,25,25,'none','#79bce9',3.5)+art.path('M13 12 L49 48','none','#79bce9',3.5)
    return art.svg((64,64),b)


def arrow(name):
    if name=='c':
        b='<defs><radialGradient id="g"><stop stop-color="#8beaff"/><stop offset="1" stop-color="#429fef"/></radialGradient></defs>'
        b+=art.path('M7 17 L22 28 Q24 30 22 32 L7 43 Q4 45 4 41 L4 20 Q4 16 7 17 Z','url(#g)')
    else:
        b=art.path('M5 15 L25 29 Q28 32 25 35 L5 49 Q1 51 1 46 L1 19 Q1 13 5 15 Z','#757e82')
        b+=art.path('M5 14 L24 27 Q28 30 24 33 L5 47 Q1 49 1 44 L1 18 Q1 12 5 14 Z', '#579ce8' if name=='a' else '#2665c8','#f8ffff',2)
    return art.svg((32,64),b)


def outlined(value, size, center, font, angle=0):
    body=art.text_paths(value,size,center,font,tracking=0,color='#98a3b5')
    # text_paths uses font-unit coordinates inside an SVG scale transform.
    width=MODE_OUTLINE/(size/font['head'].unitsPerEm)
    outline=body.replace('fill="#98a3b5"', f'fill="#98a3b5" stroke="white" stroke-width="{width}" stroke-linejoin="round"')
    return f'<g transform="rotate({angle} {center[0]} {center[1]})">{outline}{body}</g>'


def mode_text(value,font):
    # Glyph positions/angles follow the four independently curved native glyphs.
    body=''.join(outlined(ch,MODE_FONT_SIZE,(x,y),font,angle) for ch,x,y,angle in zip(value,[17,48,79,110],[29,40,40,29],[32,12,-12,-32]))
    return art.svg((128,64),body)


def slot_label(number, font):
    # One circular baseline keeps caps, lowercase and punctuation on the
    # same track. Vertical glyph bounds must not move individual letters.
    center_x, center_y, radius = 128.9, 82.7, 62.0
    scale = 18.4 / font['head'].unitsPerEm
    glyph_set = font.getGlyphSet()
    cmap = font.getBestCmap()
    glyphs = [('D', -46.8), ('A', -33.0), ('T', -21.4), ('A', -8.4),
              ('N', 23.0), ('o', 33.0), ('.', 40.0), (str(number), 49.0)]
    body = ''
    for letter, angle in glyphs:
        glyph = glyph_set[cmap[ord(letter)]]
        outline = SVGPathPen(glyph_set)
        bounds = BoundsPen(glyph_set)
        glyph.draw(outline)
        glyph.draw(bounds)
        left, _, right, _ = bounds.bounds
        x = center_x + radius * math.sin(math.radians(angle))
        y = center_y - radius * math.cos(math.radians(angle))
        # Match the retail DATA ink coverage at the same logical scale.
        ink = art.path(outline.getCommands(), 'white', 'white', .78 / scale)
        body += (f'<g transform="translate({x:.6f} {y:.6f}) rotate({angle}) '
                 f'scale({scale:.8f} {-scale:.8f}) translate({-(left + right) / 2:.6f} 0)">{ink}</g>')
    asterisk = art.path('M132.8 15.5 H140.2', 'none', 'white', 1.65)
    for angle in (0, 45, 90, 135):
        body += f'<g transform="rotate({angle} 136.5 15.5)">{asterisk}</g>'
    return art.svg((256, 64), body)


def render_slot_labels(root, font, vectors):
    # These are new artwork identities. The original strip supplies geometry,
    # while the generated texture is the actual sprite in both quality modes.
    source = root / SOURCE / 'D_Select_big_data_t01.png'
    size = Image.open(source).size
    if size != (256, 64):
        raise ValueError('Unexpected FileSelect slot-label canvas size')
    source_hash = checksum(source)
    vectors.mkdir(parents=True, exist_ok=True)
    rows = []
    for number in SLOT_LABELS:
        name = f'D_Select_big_data_t{number:02}'
        svg = slot_label(number, font)
        (vectors / (name + '.svg')).write_text(svg)
        target = root / OUTPUT / (name + '.png')
        width, height = (dimension * SCALE for dimension in size)
        target.write_bytes(cairosvg.svg2png(bytestring=svg.encode(), output_width=width, output_height=height))
        meta(Path(str(target) + '.meta'), texture=True)
        rows.append(dict(resource='LovePlusDemo/UI/FileSelectRedraw/' + name, drawing=name,
                         source=source.relative_to(root).as_posix(), source_sha256=source_hash,
                         png_sha256=checksum(target), width=width, height=height))
    return rows


def build_slot_labels(root=ROOT, review_output=REVIEW):
    path = root / OUTPUT / 'catalog.json'
    catalog = json.loads(path.read_text())
    catalog['slot_labels'] = render_slot_labels(root, TTFont(root / FONT), root / review_output / 'svg')
    path.write_text(json.dumps(catalog, indent=2) + '\n')
    return len(catalog['slot_labels'])


def documents(font):
    docs={f'D_Select_icon{i+2:02}':medal(i) for i in range(3)}
    docs.update({f'D_Select_b_btn_r01_{c}':mode_icon(i) for i,c in enumerate('abcd')})
    # Original quarter-circle center (0,128), radius 116.5, 2px stroke.
    docs['D_Select_mode_Plate']=art.svg((128,128),art.path('M0 11.5 A116.5 116.5 0 0 1 116.5 128','none','white',3))
    docs.update({f'D_Select_mode_Txt0{i+1}':mode_text(s,font) for i,s in enumerate(['实时模式','回想模式'])})
    docs.update({f'D_Select_arrow_{c}':arrow(c) for c in 'abc'})
    for suffix,color in [('abc','#434b4e'),('d','#97a0a3')]:
        value='模式切换' if suffix=='abc' else '旅行中'
        ink=art.text_paths(value,10,(32,8),font,tracking=.1,color=color)
        outline=ink.replace(f'fill="{color}"',f'fill="{color}" stroke="white" stroke-width="180" stroke-linejoin="round"')
        docs['D_Select_b_btn_r02'+suffix]=art.svg((64,16),outline+ink)
    return docs


def build(root=ROOT, review_output=REVIEW):
    font_path=root/FONT
    font=TTFont(font_path)
    out=root/OUTPUT; native=root/NATIVE
    vectors=root/review_output/'svg';vectors.mkdir(parents=True,exist_ok=True)
    out.mkdir(parents=True,exist_ok=True);native.mkdir(parents=True,exist_ok=True)
    meta(Path(str(out)+'.meta'),folder=True);meta(Path(str(native)+'.meta'),folder=True)
    rows=[]
    for name,svg in documents(font).items():
        source=root/SOURCE/(name+'.png'); size=Image.open(source).size
        (vectors/(name+'.svg')).write_text(svg)
        target=out/(name+'.png')
        target.write_bytes(cairosvg.svg2png(bytestring=svg.encode(),output_width=size[0]*SCALE,output_height=size[1]*SCALE))
        meta(Path(str(target)+'.meta'),texture=True)
        existing=root/'unity-assets/content/LovePlusDemo/UI/FileSelect'/(name+'.png')
        if not existing.exists():
            shutil.copyfile(source,native/(name+'.png'));meta(Path(str(native/(name+'.png'))+'.meta'),texture=True)
        rows.append(dict(resource='LovePlusDemo/UI/'+('FileSelect/' if existing.exists() else 'FileSelectNative/')+name,
                         drawing=name,source=source.relative_to(root).as_posix(),source_sha256=checksum(source),
                         png_sha256=checksum(target),width=size[0]*SCALE,height=size[1]*SCALE))
    catalog=dict(schema='loveplus-file-select-redraw-v1',scale=SCALE,font_sha256=checksum(font_path),
                 mode_text=dict(font_size=MODE_FONT_SIZE,outline=MODE_OUTLINE,units='original canvas pixels'),sources=rows)
    catalog['slot_labels'] = render_slot_labels(root, font, vectors)
    (out/'catalog.json').write_text(json.dumps(catalog,indent=2)+'\n');meta(Path(str(out/'catalog.json')+'.meta'))
    # Reuse the Title converter's raw BCLYT material/origin/alpha corrections.
    sys.path.insert(0,str(root/'tools'))
    from LovePlusTitleCharacterBuild import parse_title_layout
    from LovePlusBclytPreview import parse_animation
    base=Path('partition0/romfs/Image/Package_05142/FileSelect')
    parts=[]
    for name in ['Pts_Dsel_arrow','Pts_Dsel_Mode']:
        layout=parse_title_layout(root/'resource/ui/layouts'/base/'blyt'/(name+'.tclyt'))
        acts={};animation_sources=[]
        for path in sorted((root/'extracted'/base/'anim').glob(name+'_Tag_Act*.bclan')):
            key=path.stem.split('_Tag_Act')[1];acts[key]=parse_animation(path.read_bytes())
            animation_sources.append(dict(path=path.relative_to(root).as_posix(),sha256=checksum(path)))
        if not acts:raise ValueError('Missing original FileSelect BCLANs: '+name)
        parts.append(dict(name=name,layout=layout,acts=acts,animation_sources=animation_sources))
    (native/'presentation.json').write_text(json.dumps(dict(parts=parts),indent=2)+'\n')
    meta(Path(str(native/'presentation.json')+'.meta'))
    report(root,catalog,review_output)
    return catalog


def report(root,catalog,review_output=REVIEW):
    folder=root/review_output;folder.mkdir(parents=True,exist_ok=True)
    label=ImageFont.truetype('/System/Library/Fonts/Helvetica.ttc',20)
    rows=catalog['sources'];sheet=Image.new('RGBA',(1040,len(rows)*170+65),'#dbe5e9');d=ImageDraw.Draw(sheet)
    d.text((20,15),'3DS original  /  native linear upscale  /  8x SVG redraw',font=label,fill='#33464b')
    for i,row in enumerate(rows):
        y=65+i*170;name=row['drawing'];d.text((15,y),name,font=label,fill='#33464b')
        original=Image.open(root/row['source']).convert('RGBA');redraw=Image.open(root/OUTPUT/(name+'.png')).convert('RGBA')
        factor=min(2.5,120/original.height)
        size=(round(original.width*factor),round(original.height*factor))
        for x,im,filter in [(100,original,Image.Resampling.NEAREST),(420,original,Image.Resampling.BILINEAR),(750,redraw,Image.Resampling.LANCZOS)]:
            pic=im.resize(size,filter);sheet.alpha_composite(pic,(x+(280-pic.width)//2,y+35))
    sheet.convert('RGB').save(folder/'art-comparison.png')
    for name,start,count in [('medals',0,3),('mode-icons',3,4),('mode-circle',7,3)]:
        partial=Image.new('RGBA',(1040,count*170+65),'#dbe5e9')
        partial.alpha_composite(sheet.crop((0,0,1040,65)),(0,0))
        partial.alpha_composite(sheet.crop((0,65+start*170,1040,65+(start+count)*170)),(0,65))
        partial.convert('RGB').save(folder/(name+'-comparison.png'))


def check(root=ROOT):
    data=json.loads((root/OUTPUT/'catalog.json').read_text())
    assert [row['drawing'] for row in data['slot_labels']] == [f'D_Select_big_data_t{n:02}' for n in SLOT_LABELS]
    rows = data['sources'] + data['slot_labels']
    for row in rows:
        assert checksum(root/row['source'])==row['source_sha256']
        path=root/OUTPUT/(row['drawing']+'.png');assert checksum(path)==row['png_sha256']
        assert Image.open(path).size==(row['width'],row['height'])
        assert Path(str(path)+'.meta').exists()
    return len(rows)


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--check', action='store_true')
    mode.add_argument('--slot-labels-only', action='store_true')
    parser.add_argument('--review-output',type=Path,default=REVIEW);args=parser.parse_args()
    if args.check:
        count = check()
    elif args.slot_labels_only:
        count = build_slot_labels(review_output=args.review_output)
    else:
        catalog = build(review_output=args.review_output)
        count = len(catalog['sources']) + len(catalog['slot_labels'])
    print('FileSelect artwork:', count)
