"""Draw the 32 audited shop UI layers on exact 8x retail canvases.

Geometric paths/text are newly drawn. Five ornamental fills use separately
retained imagegen sources, uniformly cropped, never stretched. Original PNGs
and the native shop/style/classification catalog remain unchanged.
"""
from pathlib import Path
import argparse
import hashlib
import io
import json
import math
import uuid

import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageOps

ROOT = Path(__file__).resolve().parents[1]
PREFIX = 'LovePlusDemo/UI/ShopRedraw/'
OUTPUT = ROOT / 'unity-assets/bootstrap' / PREFIX
REVIEW = ROOT / 'resource/ui-redraw-previews/Shop/20261116'
NATIVE = ROOT / 'unity-assets/bootstrap/LovePlusDemo/UI/Shop'
MANIFEST = ROOT / 'docs/learning/shop-art-generation-20261116.json'
FONT = ROOT / 'unity-assets/bootstrap/LovePlusDemo/Fonts/NotoSansCJKjp-Regular.otf'
SCALE, WORK = 8, 16
LABELS = ['配饰', '衣服', '餐具', 'Cosplay道具', 'CD', 'DVD', '相机', '书', '食品', '小东西']
GENERATED = {2, 10, 11, 15, 16}


class Art:
    def __init__(self, size):
        self.size = size
        self.image = Image.new('RGBA', tuple(v * WORK for v in size))
        self.draw = ImageDraw.Draw(self.image)

    @staticmethod
    def xy(values): return tuple(round(v * WORK) for v in values)
    def rect(self, box, fill=None, radius=0, outline=None, width=1):
        self.draw.rounded_rectangle(self.xy(box), radius * WORK, fill, outline, max(1, round(width * WORK)))
    def line(self, points, fill, width=1):
        self.draw.line([self.xy(p) for p in points], fill, max(1, round(width * WORK)), joint='curve')
    def ellipse(self, box, fill=None, outline=None, width=1):
        self.draw.ellipse(self.xy(box), fill, outline, max(1, round(width * WORK)))
    def polygon(self, points, fill): self.draw.polygon([self.xy(p) for p in points], fill)
    def path(self, start, curves, fill=None, outline=None, width=1):
        points = [start]; current = start
        for a, b, end in curves:
            for step in range(1, 33):
                t = step / 32; u = 1 - t
                points.append(tuple(u**3*current[k] + 3*u*u*t*a[k] + 3*u*t*t*b[k] + t**3*end[k] for k in (0, 1)))
            current = end
        if fill is not None: self.polygon(points, fill)
        if outline is not None: self.line(points, outline, width)
    def gradient(self, box, colors, radius=0):
        x0, y0, x1, y1 = self.xy(box); w, h = x1-x0, y1-y0
        stops = np.linspace(0, 1, len(colors)); pos = np.linspace(0, 1, h)
        from PIL.ImageColor import getrgb
        rgb = np.array([getrgb(c) for c in colors])
        strip = np.array([np.interp(pos, stops, rgb[:, i]) for i in range(3)]).T.astype('uint8')
        image = Image.fromarray(np.repeat(strip[:, None, :], w, axis=1), 'RGB').convert('RGBA')
        mask = Image.new('L', (w, h)); ImageDraw.Draw(mask).rounded_rectangle((0, 0, w-1, h-1), radius*WORK, 255)
        self.image.paste(image, (x0, y0), mask)
    def text(self, center, text, size, fill='white', tracking=0, max_width=None):
        while True:
            font = ImageFont.truetype(str(FONT), round(size*WORK))
            width = sum(font.getlength(c) for c in text) + max(0, len(text)-1)*tracking*WORK
            if max_width is None or width <= max_width*WORK: break
            size -= .1
        bbox = font.getbbox(text)
        if bbox[3] <= bbox[1]: raise ValueError('Font produced empty label outlines: ' + text)
        x, y = center[0]*WORK-width/2, center[1]*WORK-(bbox[1]+bbox[3])/2
        # Preserve one baseline, while centering the actual visible glyphs.
        for c in text:
            self.draw.text((round(x), round(y)), c, font=font, fill=fill)
            x += font.getlength(c) + tracking*WORK
    def finish(self): return self.image.resize(tuple(v*SCALE for v in self.size), Image.Resampling.LANCZOS)


def detail(index, bounds):
    art = Art((256, 256))
    if index in GENERATED:
        generated = Image.open(REVIEW / f'panel-{index:02}-imagegen.png').convert('RGBA')
        # Uniform cover with top alignment keeps the title ornament in place.
        x0,y0,x1,y1 = (round(v*SCALE) for v in bounds)
        fill = ImageOps.fit(generated, (x1-x0, y1-y0), Image.Resampling.LANCZOS, centering=(.5, 0))
        result = Image.new('RGBA', (256*SCALE, 256*SCALE)); result.alpha_composite(fill, (x0,y0))
        return result
    palette = {1:['#2a768d','#3d7b8b'],3:['#369211','#1f790b'],4:['#333333','#292929'],
               5:['#ae0209','#920107'],6:['#336779','#28556a'],7:['#c4c5c5','#969899'],
               8:['#10284b','#142e52'],9:['#1a123b','#160f30'],12:['#f2d2af','#ecc9b2'],
               13:['#0055aa','#c1e8ef','#f5dd8b'],14:['#001dee','#79c7fa'],39:['#ffffff','#ffffff']}
    art.gradient((8,10,232,134), palette[index])
    if index == 1:
        art.rect((10,11,230,15), '#ffffff'); art.text((132,13), 'BOOK & CD DVD GAME', 3.1, '#1c6578', max_width=104)
        for y in (16,18,34,36,38,40): art.line([(10,y),(230,y)], '#f7df8d' if y%4==0 else '#f7ffff', .7)
        art.rect((10,20,230,33), '#fffbed'); art.line([(10,20),(230,20)], '#c5b978', .5)
        art.text((209,39), 'TOWANOYA', 2.6, '#fff7cf', max_width=37)
    elif index == 3:
        art.rect((11,18,229,39), '#ffdf27', 4, '#103d12', 1.1)
        art.text((120,12), 'FRESH FOOD', 4.1, '#fffbd5', tracking=.1)
        art.rect((75,12,80,15), '#fffbd5'); art.rect((160,12,165,15), '#fffbd5')
    elif index == 4:
        for x, flip in [(15,1),(205,-1)]:
            art.line([(x,17),(x+24,30),(x+10,48),(x-14,35),(x,17)], '#686868', 3.7)
            art.line([(x+3,13),(x+28,27)], '#565656', 1.2)
    elif index == 5:
        # A native-sized tartan repeat, freshly drawn at 8x, not enlarged pixels.
        for x in range(9,233,20):
            art.rect((x,10,x+6,134), '#63030a'); art.rect((x+8,10,x+9,134), '#d13a2e')
            art.line([(x+12,10),(x+12,134)], '#26020a', .55)
        for y in range(12,135,20):
            art.rect((8,y,232,y+5), '#73040a'); art.rect((8,y+7,232,y+8), '#d33a2d')
            art.line([(8,y+10),(232,y+10)], '#2b020a', .65)
    elif index == 6:
        for y in range(11,135,1): art.line([(8,y),(232,y)], '#598391', .22)
        for x in range(-120,240,5): art.line([(x,134),(x+124,10)], '#244e60', .28)
        art.rect((11,13,229,39), None, .7, '#cdbd89', .7)
        art.rect((13,15,227,37), None, .5, '#e4dac4', .32)
        for x in range(14,227,4): art.line([(x,14),(x+1.3,14)], '#173848', .3)
    elif index == 7:
        art.gradient((10,12,230,41), ['#dedede','#999999','#707171','#d9dada'])
        for y in np.arange(14,40,.75): art.line([(11,y),(229,y)], '#b9baba', .16)
        for x in (11,229):
            for y in (13,39):
                art.ellipse((x-2,y-2,x+2,y+2), '#dddddd', '#666868', .4)
                art.line([(x-1.1,y+.5),(x+1.1,y-.5)], '#727474', .4)
    elif index == 8:
        for y in np.arange(10,135,1.8): art.line([(8,y),(232,y)], '#385b79', .55)
        for x,y in [(25,25),(213,35)]:
            art.ellipse((x-7,y-2,x+4,y+5), '#0081ab'); art.rect((x+1,y-12,x+4,y+1), '#0081ab')
            art.polygon([(x+1,y-13),(x+13,y-17),(x+13,y-9),(x+1,y-5)], '#0081ab')
        art.line([(9,40),(231,40)], '#e4d737', .8); art.line([(9,42),(231,42)], '#71b196', .6)
    elif index == 9:
        art.rect((10,15,230,36), '#05159d');art.line([(10,12),(230,12)], '#fff5c1', .8)
        art.line([(10,38),(230,38)], '#ffb45a', 1.2);art.line([(10,41),(230,41)], '#fff0d9', .6)
        for x,flip in [(10,1),(230,-1)]:
            art.polygon([(x,23),(x+9*flip,23),(x+2*flip,31),(x+9*flip,28),(x,35)], '#ffdd8a')
    elif index == 12:
        art.path((8,20), [((50,2),(119,43),(161,23)),((192,11),(218,10),(232,18))], fill='#edbf9f')
        art.path((8,27), [((55,5),(96,43),(164,29)),((205,20),(220,20),(232,21))], fill='#f5d5b5')
        art.path((8,35), [((81,16),(124,58),(232,29))], fill='#efc7a9')
        art.line([(8,41),(232,41)], '#fff3d6', .6)
    elif index == 13:
        for x,y,rx,ry in [(20,16,2.7,1.4),(29,28,2,1),(42,13,1.7,1),(220,17,2,1),(215,26,2.5,1.4)]:
            art.ellipse((x-rx,y-ry,x+rx,y+ry), '#d1f3fc');art.ellipse((x-rx+.3,y-ry+.2,x,y), '#ffffff')
        for x in (9,231):
            for y in range(45,135,10): art.rect((x-1,y,x+1,y+4), '#eab538')
        art.line([(8,41),(232,41)], '#ffffff', 1)
    elif index == 14:
        art.rect((12,15,228,37), '#ffffff', 4, '#0003ac', 1.3)
        art.rect((11,43,229,132), None, 5, '#ffffcc', .8)
        for x in (12,228):art.ellipse((x-1,40,x+1,42), '#e5fcff')
    elif index == 39:
        art.rect((9,11,231,133), '#ffffff', 2.5, '#71a5b7', .7)
        art.line([(14,39),(226,39)], '#718c99', .7)
    result = art.finish()
    mask = Image.new('L', result.size)
    ImageDraw.Draw(mask).rounded_rectangle((bounds[0]*SCALE,bounds[1]*SCALE,bounds[2]*SCALE-1,bounds[3]*SCALE-1),1.4*SCALE,fill=255)
    from PIL import ImageChops
    result.putalpha(ImageChops.multiply(result.getchannel('A'),mask))
    return result


def diamonds(art, box, radius):
    art.gradient(box, ['#f1f1f1','#ffffff','#f1f1f1'], radius)
    layer = Image.new('RGBA', art.image.size); draw = ImageDraw.Draw(layer)
    for y in range(math.floor(box[1]),math.ceil(box[3])+4,4):
        for x in range(math.floor(box[0]),math.ceil(box[2])+4,4):
            shade = round(236+9*max(0,1-abs(y-(box[1]+box[3])/2)/((box[3]-box[1])/2)))
            draw.polygon([art.xy(p) for p in [(x,y-2),(x+2,y),(x,y+2),(x-2,y)]],(shade,shade,shade,150))
    mask = Image.new('L', art.image.size);ImageDraw.Draw(mask).rounded_rectangle(art.xy(box),radius*WORK,255)
    art.image.alpha_composite(Image.composite(layer,Image.new('RGBA',art.image.size),mask))


def shared(name, size):
    art = Art(size)
    if name == 'Shop_Pnl4_base':
        art.gradient((4,6,78,93), ['#d1d1d1','#ffffff','#fafafa','#cccccc'], 7)
    elif name == 'Shop_Pnl4_line':
        art.rect((2.2,4.2,77.8,91.8), '#cecece', 8)
        art.rect((3.5,5.5,76.5,90.5), None, 7, '#f7f7f7', .8)
        # Header remains transparent so the store-tinted base can show through.
        art.rect((5,7,75,89), '#00000000', 5.8)
        diamonds(art,(8,22,72,86),4)
        art.rect((8,22,72,86), None, 4, '#707070', .75)
        art.rect((8.8,22.8,71.2,85.2), None, 3.4, '#ffffff', .35)
    elif name == 'Shop_Cursor01':
        # Retail cursor includes a34/255 translucent black-to-white wash,
        # separately from the cyan outline. Preserve that selected-state layer.
        shade=Image.new('RGBA',art.image.size);draw=ImageDraw.Draw(shade)
        stops=[8,20,35,50,65,80];values=[0,0,59,135,217,255]
        for y in range(6*WORK,90*WORK):
            gray=round(float(np.interp(y/WORK,stops,values)))
            draw.line((4*WORK,y,76*WORK,y),fill=(gray,gray,gray,34))
        mask=Image.new('L',art.image.size);ImageDraw.Draw(mask).rounded_rectangle(art.xy((4,6,76,90)),6*WORK,255)
        art.image.alpha_composite(Image.composite(shade,Image.new('RGBA',art.image.size),mask))
        art.rect((2.2,4.2,77.8,91.8), None, 8, '#75ffff', 2.1)
        art.rect((3.5,5.5,76.5,90.5), None, 7, '#bdffff', .45)
    elif name == 'ShopPanel02_line':
        art.rect((7.3,8.3,232.7,135.7), None, 3.1, '#8c9290', 1)
        art.rect((8,9,232,135), None, 2.5, '#fffdf6', .9)
        diamonds(art,(12,44,228,130),5)
        art.rect((12,44,228,130),None,5,'#7d817f',.8)
        art.rect((12.8,44.8,227.2,129.2),None,4.4,'#ffffff',.55)
    elif name == 'ShopPanel_Dot':
        for x in range(4,171,3):art.ellipse((x,8,x+1.3,9), '#383838')
    else: raise ValueError(name)
    return art.finish()


def label(index):
    art = Art((72,16)); text = LABELS[index-1]
    art.text((36,8),text,9.5 if index==4 else 11,'#ffffff',tracking=2 if index in [1,2,3,5,6,7,9] else 0,max_width=68)
    return art.finish()


def metadata(name, text=False, folder=False):
    guid=uuid.uuid5(uuid.NAMESPACE_URL,'loveplus:'+PREFIX+name).hex
    head=f'fileFormatVersion: 2\nguid: {guid}\n'
    if folder:return head+'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n'
    if text:return head+'TextScriptImporter:\n  externalObjects: {}\n'
    return head+'''TextureImporter:
  serializedVersion: 12
  mipmaps:
    enableMipMap: 0
  isReadable: 0
  textureSettings:
    filterMode: 1
    wrapU: 1
    wrapV: 1
  textureType: 0
  textureShape: 1
  alphaIsTransparency: 1
  nPOTScale: 0
  maxTextureSize: 4096
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 4096
    textureCompression: 0
    overridden: 0
'''


def build(check=False):
    native=json.loads((NATIVE/'catalog.json').read_text())
    manifest=json.loads(MANIFEST.read_text())
    if hashlib.sha256(FONT.read_bytes()).hexdigest()!=manifest['font']['sha256']:
        raise ValueError('Shop redraw font differs from the reviewed outline font')
    for source in manifest['imagegen']:
        data=(ROOT/source['path']).read_bytes()
        if hashlib.sha256(data).hexdigest()!=source['sha256']:raise ValueError('Changed imagegen source')
    rows=[]
    if not check:OUTPUT.mkdir(parents=True,exist_ok=True)
    for row in native['images']:
        path=NATIVE/(row['name']+'.png')
        if hashlib.sha256(path.read_bytes()).hexdigest()!=row['sha256']:raise ValueError('Changed original shop PNG')
        name=row['name']
        if name.startswith('ShopPanel02_') and name[-2:].isdigit():result=detail(int(name[-2:]),row['alphaBounds'])
        elif name.startswith('Shop_Pnl4_category'):result=label(int(name[-2:]))
        else:result=shared(name,(row['width'],row['height']))
        assert result.size==(row['width']*SCALE,row['height']*SCALE)
        if not name.startswith('Shop_Pnl4_category'):
            from PIL import ImageChops
            bounds=row['alphaBounds'];mask=Image.new('L',result.size)
            draw=ImageDraw.Draw(mask);box=(bounds[0]*SCALE,bounds[1]*SCALE,bounds[2]*SCALE-1,bounds[3]*SCALE-1)
            if name.startswith('ShopPanel02_') and name[-2:].isdigit():draw.rounded_rectangle(box,3*SCALE,fill=255)
            else:draw.rectangle(box,fill=255)
            result.putalpha(ImageChops.multiply(result.getchannel('A'),mask))
        if name.startswith('Shop_Pnl4_category'):
            bounds=result.getchannel('A').getbbox()
            if bounds is None or bounds[0] <= 0 or bounds[1] <= 0 or bounds[2] >= result.width or bounds[3] >= result.height:
                raise ValueError('Empty or clipped shop category text: '+name)
        stream=io.BytesIO();result.save(stream,format='PNG');data=stream.getvalue();target=OUTPUT/(name+'.png')
        if check:
            if target.read_bytes()!=data:raise ValueError('Shop redraw drift: '+name)
            if not target.with_suffix('.png.meta').is_file():raise ValueError('Missing redraw meta')
        else:
            target.write_bytes(data)
            if not target.with_suffix('.png.meta').exists():target.with_suffix('.png.meta').write_text(metadata(name))
        rows.append(dict(name=name,resource=PREFIX+name,width=result.width,height=result.height,
                         originalWidth=row['width'],originalHeight=row['height'],originalSha256=row['sha256'],
                         sha256=hashlib.sha256(data).hexdigest(),label=LABELS[int(name[-2:])-1] if name.startswith('Shop_Pnl4_category') else None))
    catalog=dict(schema='loveplus-shop-redraw-v1',scale=SCALE,images=rows,
                 fit='Full original canvas at8x; originalUV/bounds; imagegen fill uses uniform cover, top-aligned.')
    encoded=json.dumps(catalog,ensure_ascii=False,separators=(',',':'))+'\n'
    if check:
        if (OUTPUT/'catalog.json').read_text()!=encoded:raise ValueError('Shop redraw catalog drift')
    else:
        (OUTPUT/'catalog.json').write_text(encoded)
        for p,opts in [(OUTPUT,dict(folder=True)),(OUTPUT/'catalog.json',dict(text=True))]:
            meta=p.with_suffix(p.suffix+'.meta')
            if not meta.exists():meta.write_text(metadata(p.name,**opts))
    return catalog


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--check',action='store_true')
    result=build(parser.parse_args().check);print(f"Shop redraw: {len(result['images'])} PNGs at {SCALE}x; {OUTPUT}")
