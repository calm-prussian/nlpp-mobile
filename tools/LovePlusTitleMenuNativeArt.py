"""Second Title menu review: draw from retail PNG geometry, never legacy HD art.

Creates new SVG paths and 8x PNGs in a review folder only. Six regular-weight
labels share one font/size/colour and centre their visible ink at the base's
centre. The retail PNGs and production layout are inputs only; previous HD
artwork is never read. See requirements-title-menu-art.txt; CairoSVG also needs
system libcairo.
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import math
from pathlib import Path

import cairosvg
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
SOURCE = Path('unity-assets/content/LovePlusDemo/UI/Title')
RETAIL = Path('extracted/partition0/romfs/Image/Package_05251/Title/timg')
PACK = Path('unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json')
FONT = Path('unity-assets/bootstrap/LovePlusDemo/Fonts/NotoSansCJKjp-Regular.otf')
SCALE = 8
LABELS = ['游戏设置', '故事模式', '图集', '数据管理', '通信', '自由模式']
INK, GRAY, MINT = '#333333', '#777777', '#8acccc'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def svg(size, body):
    w,h=size
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">' + body + '</svg>\n'


def path(d, fill='none', stroke=None, width=1):
    return f'<path d="{d}" fill="{fill}"' + (f' stroke="{stroke}" stroke-width="{width}" stroke-linejoin="round" stroke-linecap="round"' if stroke else '') + '/>'


def ellipse(cx,cy,rx,ry,fill,stroke=None,width=1):
    return f'<ellipse cx="{cx}" cy="{cy}" rx="{rx}" ry="{ry}" fill="{fill}"' + (f' stroke="{stroke}" stroke-width="{width}"' if stroke else '') + '/>'


def rect(x,y,w,h,fill,rx=0,stroke=None,width=1,ry=None):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{rx}"' + (f' ry="{ry}"' if ry is not None else '') + f' fill="{fill}"' + (f' stroke="{stroke}" stroke-width="{width}"' if stroke else '') + '/>'


def text_paths(value, size, center, font, tracking=.4, color=INK):
    glyphs=font.getGlyphSet(); cmap=font.getBestCmap(); upem=font['head'].unitsPerEm
    scale=size/upem; cursor=0; pieces=[]; bounds=[]
    for letter in value:
        name=cmap.get(ord(letter))
        if name is None:raise ValueError('Missing actual glyph: '+letter)
        glyph=glyphs[name];pen=SVGPathPen(glyphs);glyph.draw(pen)
        bp=BoundsPen(glyphs);glyph.draw(bp)
        if bp.bounds:
            x0,y0,x1,y1=bp.bounds;bounds.append((cursor+x0,y0,cursor+x1,y1))
        pieces.append(f'<g transform="translate({cursor:.6f},0)">{path(pen.getCommands(),color)}</g>')
        cursor+=font['hmtx'][name][0]+tracking/scale
    if not bounds:raise ValueError('No nonempty text outlines')
    x0=min(b[0] for b in bounds);x1=max(b[2] for b in bounds)
    y0=min(b[1] for b in bounds);y1=max(b[3] for b in bounds)
    tx=center[0]-(x0+x1)*scale/2;ty=center[1]+(y0+y1)*scale/2
    return f'<g transform="translate({tx:.6f},{ty:.6f}) scale({scale:.8f},-{scale:.8f})">'+''.join(pieces)+'</g>'


def gear(cx,cy,r,teeth,fill):
    # Retail gears have a broad grey outer wall, a pale face and a solid hub.
    points=[]
    for i in range(teeth*4):
        angle=math.tau*i/(teeth*4)-math.pi/2
        radius=r*(1 if i%4 in (1,2) else .84)
        points.append((cx+math.cos(angle)*radius,cy+math.sin(angle)*radius))
    d='M'+' L'.join(f'{x:.3f} {y:.3f}' for x,y in points)+' Z'
    return path(d,fill,GRAY,1.15)


def icon(index,font):
    parts=['<defs><linearGradient id="metal" x2="0" y2="1"><stop stop-color="#eeeeee"/><stop offset="1" stop-color="#cccccc"/></linearGradient>'
           '<linearGradient id="cyan" x2="0" y2="1"><stop stop-color="#99dddd"/><stop offset="1" stop-color="#88cccc"/></linearGradient></defs>',
           ellipse(16,15.5,14.8,14.4,'white')]
    if index==1:
        parts += [gear(11.6,11.7,6.6,8,'url(#metal)'),
                  ellipse(11.6,11.7,1.8,1.8,GRAY),
                  path('M20.7 5.1 C18.6 6.1 18.1 9.6 20.6 11.1 L20.6 23.1 C18.2 25.8 21.7 28.8 24.3 26.4 C25.6 25.1 25 23.9 23.8 22.8 L23.8 11.2 C26.3 9.8 26.3 6.4 24.2 5.2 L24.2 8.2 L21.2 8.2 L21.2 5.1 Z','url(#metal)',GRAY,1.2),
                  path('M22.2 12 L22.2 22.3',stroke='#ffffff',width=.55),
                  ellipse(22.3,24.9,1.05,1.05,'#aaaaaa',GRAY,.55),
                  gear(13.6,22,4.1,7,'url(#cyan)'),ellipse(13.6,22,1.2,1.2,'#bce6e6',GRAY,.7)]
    elif index==2:
        # The native heart is a framed lattice, not a random mosaic of squares.
        rows=['0110110','1111111','1111111','0111110','0011100','0001000']
        for y,row in enumerate(rows):
            for x,on in enumerate(row):
                if on=='1':
                    px,py=5.3+x*3.05,6.8+y*3.2
                    fill=('#88bbbb' if y<2 else '#d5eeee' if y==2 else '#e9efef')
                    parts += [rect(px,py,3.05,3.2,fill,stroke='#777e7e',width=.8),
                              path(f'M{px+.55} {py+2.6} L{px+.55} {py+.55} L{px+2.5} {py+.55}',stroke='#d5e4e4',width=.35)]
    elif index==3:
        parts += [rect(11.7,14.8,15.3,12.2,'#dddddd'),rect(12.5,15.3,13.6,10.6,'white'),
                  '<g transform="rotate(-14 16 16)">',
                  rect(6.2,8.7,19.4,15.5,'#777f7f'),rect(7.2,9.7,17.4,13.5,'url(#cyan)'),
                  path('M6.4 9 L25.3 9',stroke='#e7eeee',width=.55),
                  ellipse(15.4,14.7,3.15,3.3,'#efffff'),
                  rect(13.7,14.3,.8,1.1,'#96cccc'),rect(16.5,14.3,.8,1.1,'#96cccc'),
                  path('M14.5 17.2 L14.5 18.9 C10.9 19.6 10.8 20.7 10.7 22.3 L21.4 22.3 C21 19.7 19.8 19.4 16.5 18.9 L16.5 17.2 Z','#efffff'),'</g>']
    elif index==4:
        parts += [rect(8.5,6.2,16.4,20.8,'#999999',.7),rect(9.4,7.2,14.5,18.5,'#bbbbbb',.35),
                  rect(10.4,8.5,12.2,16.1,'white'),
                  path('M8.4 6.4 L24.6 6.4 Q26 6.4 25.2 10.2 L23.9 10.2 L23.9 7.8 L8.4 7.8 Z','#bbbbbb',GRAY,.85),
                  path('M8.6 7.1 L8.6 25.7 L23.2 25.7',stroke=GRAY,width=1.1),
                  text_paths('SAVE',3.5,(16.5,14.3),font,tracking=.05,color='#b8e0e0'),
                  path('M13.3 18.3 L19.3 18.3 L16.3 22.6 Z','#88bfc4'),
                  path('M13.7 18.6 L18.6 18.6',stroke='#c6eeee',width=.4)]
    elif index==5:
        parts += [ellipse(12,12,8.5,7.8,GRAY),path('M7.5 17.2 L7 22.3 L12.8 18.9 Z',GRAY),
                  ''.join(ellipse(x,11.9,1.05,1.2,'white') for x in (7.8,12,16.2)),
                  ellipse(21,20.5,8.3,7.7,'#88cccc'),path('M24 25.7 L27.2 29.1 L26.8 23.6 Z','#88cccc'),
                  ''.join(ellipse(x,20.3,1.05,1.15,'#f3ffff') for x in (16.7,21,25.3))]
    elif index==6:
        parts += [path('M5.1 20.5 C.7 28.4 27.1 21.4 29 13.1 C29.7 10.8 26.7 11.1 23.2 12.2',stroke='#777777',width=1.15),
                  path('M16 10 C11.5 3.9 5.2 6.4 6.1 13.5 C6.7 19.3 13.1 24.1 17 27.4 C21 23.5 26.2 17.6 26.3 12.4 C26.1 6.3 20.1 5.7 16 10 Z',MINT),
                  path('M5.1 20.1 C-.2 27.7 18.4 24.7 27.3 17.1',stroke='white',width=2.5),
                  path('M5.1 20.1 C-.2 27.7 18.4 24.7 27.3 17.1',stroke='#888888',width=1.15),
                  path('M20 21.5 L22 20.7 L23.5 22 L21.3 23.2 Z','#777777'),
                  path('M20 21.5 L21.5 21',stroke='#bbbbbb',width=.5)]
    return svg((32,32),''.join(parts))


def common(name,source):
    # Independent radii fitted to the actual retail alpha, not half the height.
    if name=='Com_btn_base':return svg((156,34),rect(0,0,156,34,'white',12.5,ry=15.5))
    if name=='Com_btn_Shadow':
        # Native middle-column alpha is 34/255 at y34, 17/255 at y35.
        return svg((160,38),'<g opacity=".06666667">'+rect(2,2,156,34,'black',12.5,ry=15.5)+'</g>'+
                   '<g opacity=".07142857">'+rect(1,1,156,34,'black',12.5,ry=15.5)+'</g>'+rect(0,0,156,34,'white',12.5,ry=15.5))
    if name=='Com_btn_Light':
        # Preserve this intentionally soft native alpha field. It is not an
        # invented thin, hard circle; SVG retains the native field as cells.
        from tools.LovePlusTitleOrnamentArt import svg as cell_svg
        return cell_svg(source)
    # Native decorative squares are intentionally pale; keep their original
    # discrete colour/alpha cells rather than reinterpret their shapes.
    from tools.LovePlusTitleOrnamentArt import svg as cell_svg
    return cell_svg(source)


def verified_source(root,name):
    production=Image.open(root/SOURCE/(name+'.png')).convert('RGBA')
    retail=Image.open(root/RETAIL/(name+'.png')).convert('RGBA')
    # Use the actual extracted retail image as the visual reference. Production
    # import normalization may also change RGB at very faint alpha edges.
    if production.size!=retail.size:raise ValueError('Retail canvas changed: '+name)
    return retail


def compose(root,folder,index,native):
    base=Image.new('RGBA',(160*SCALE,38*SCALE))
    for name,x,y in [('Com_btn_Shadow',2,-2),('Com_btn_base',0,0),('C_Com_Btn_Efe',0,0),
                     (f'Title_btn02_t{index:02}',22 if native else 0,0),
                     (f'Title_btn02_{index:02}',-51,0),('Com_btn_Light',-51,0)]:
        raw=verified_source(root,name)
        im=raw.resize((raw.width*SCALE,raw.height*SCALE),Image.Resampling.BILINEAR) if native else Image.open(folder/'png'/(name+'.png')).convert('RGBA')
        base.alpha_composite(im,(round((80+x-raw.width/2)*SCALE),round((19-y-raw.height/2)*SCALE)))
    return base


def comparisons(root,folder,rows):
    font=ImageFont.truetype(str(root/FONT),22)
    canvas=Image.new('RGB',(1240,1220),'#dce7eb');d=ImageDraw.Draw(canvas)
    d.text((20,18),'3DS原图及原文字位置',font=font,fill='#263a43')
    d.text((640,18),'第二稿 · 文字以底板中心排版',font=font,fill='#263a43')
    for order,index in enumerate((2,1,3,5,6,4)):
        for column in (0,1):
            im=compose(root,folder,index,column==0).resize((600,143),Image.Resampling.LANCZOS)
            canvas.paste(im,(column*620+10,70+order*185),im)
        d.text((22,218+order*185),f'{LABELS[index-1]} · {index:02}',font=font,fill='#263a43')
    canvas.save(folder/'menu-comparison.png')
    board=Image.new('RGB',(1240,len(rows)*160+65),'#e3e9ec');d=ImageDraw.Draw(board)
    d.text((20,16),'3DS原图',font=font,fill='#263a43');d.text((640,16),'第二稿',font=font,fill='#263a43')
    for i,row in enumerate(rows):
        raw=verified_source(root,row['name']);draft=Image.open(folder/row['drawing']).convert('RGBA')
        for column,im in enumerate((raw,draft)):
            ratio=min(3.2,580/raw.width,105/raw.height);size=tuple(round(v*ratio) for v in raw.size)
            im=im.resize(size,Image.Resampling.BILINEAR if column==0 else Image.Resampling.LANCZOS)
            board.paste(im,(column*620+(620-im.width)//2,100+i*160),im)
        d.text((16,72+i*160),row['name'],font=font,fill='#263a43')
    board.save(folder/'assets-comparison.png')
    icons=Image.new('RGB',(1240,1000),'#e3e9ec');d=ImageDraw.Draw(icons)
    for i in range(1,7):
        x=(i-1)%2*620;y=(i-1)//2*330
        d.text((x+12,y+12),f'Title_btn02_{i:02} · 原图 / 第二稿',font=font,fill='#263a43')
        for col,im in enumerate((verified_source(root,f'Title_btn02_{i:02}'),Image.open(folder/'png'/f'Title_btn02_{i:02}.png').convert('RGBA'))):
            im=im.resize((224,224),Image.Resampling.BILINEAR if col==0 else Image.Resampling.LANCZOS)
            icons.paste(im,(x+30+col*290,y+65),im)
    icons.save(folder/'icons-comparison.png')
    corners=Image.new('RGB',(1240,400),'#e3e9ec');d=ImageDraw.Draw(corners)
    for i,name in enumerate(('Com_btn_Shadow','Com_btn_base')):
        for column,im in enumerate((verified_source(root,name),Image.open(folder/'png'/(name+'.png')).convert('RGBA'))):
            size=(560,round(560*im.height/im.width))
            im=im.resize(size,Image.Resampling.BILINEAR if column==0 else Image.Resampling.LANCZOS)
            corners.paste(im,(column*620+30,i*190+55),im)
            d.text((column*620+15,i*190+12),name+(' · 3DS原图' if column==0 else ' · 第二稿'),font=font,fill='#263a43')
    corners.save(folder/'corners-comparison.png')


def audit(root,folder,rows):
    native=verified_source(root,'Com_btn_base')
    drawing=Image.open(folder/'png/Com_btn_base.png').convert('RGBA').resize(native.size,Image.Resampling.LANCZOS)
    def edges(im):
        return [(next(x for x in range(im.width) if im.getpixel((x,y))[3]>=128),
                 next(x for x in range(im.width-1,-1,-1) if im.getpixel((x,y))[3]>=128)) for y in range(im.height)]
    original_edges,new_edges=edges(native),edges(drawing)
    error=max(abs(x-y) for aa,bb in zip(original_edges,new_edges) for x,y in zip(aa,bb))
    if error>1:raise ValueError('The redrawn base curve departed from the retail edges')
    shadow=Image.open(folder/'png/Com_btn_Shadow.png').convert('RGBA')
    shadow_alpha=[shadow.getpixel((80*SCALE+SCALE//2,y*SCALE+SCALE//2))[3] for y in (34,35,36,37)]
    if shadow_alpha!=[34,17,0,0]:raise ValueError('Shadow no longer follows native alpha')
    labels=[r for r in rows if 'text' in r]
    if len(labels)!=6 or len({(r['fontSize'],r['tracking'],r['color']) for r in labels})!=1:
        raise ValueError('The six item labels must share one style')
    report=dict(passed=True,assets=len(rows),uniformLabels=6,
        maximumLabelCenterErrorLogical=max(abs(e) for r in labels for e in r['centerErrorLogical']),
        maximumBaseEdgeErrorNativePixels=error,retailEdges=original_edges,drawingEdges=new_edges,shadowAlpha=shadow_alpha)
    (folder/'review-qa.json').write_text(json.dumps(report,indent=2)+'\n')
    return report


def build(root,folder):
    folder.mkdir(parents=True,exist_ok=True)
    for sub in ('png','svg'):(folder/sub).mkdir(exist_ok=True)
    font=TTFont(root/FONT);pack=json.loads((root/PACK).read_text())
    names=set(pack['menu']['button']['layout']['textures']+pack['menu']['heading']['layout']['textures'])
    for binding in pack['menu']['buttons']:names.update((binding['icon'],binding['text']))
    rows=[]
    for filename in sorted(names):
        name=Path(filename).stem;raw=verified_source(root,name)
        if name.startswith('Title_btn02_t'):
            label=LABELS[int(name[-2:])-1];document=svg(raw.size,text_paths(label,17,(50,10),font))
        elif name=='Title_menu_word':document=svg(raw.size,text_paths('Main Menu',13,(50,10),font,tracking=.65))
        elif name.startswith('Title_btn02_'):document=icon(int(name[-2:]),font)
        else:document=common(name,raw)
        vector=folder/'svg'/(name+'.svg')
        output=folder/'png'/filename
        if name=='Com_btn_Light':
            raw.resize((raw.width*SCALE,raw.height*SCALE),Image.Resampling.BILINEAR).save(output)
            encoded=base64.b64encode(output.read_bytes()).decode()
            document=svg(raw.size,f'<image xmlns:xlink="http://www.w3.org/1999/xlink" width="32" height="32" xlink:href="data:image/png;base64,{encoded}"/>')
        else:
            cairosvg.svg2png(bytestring=document.encode(),write_to=str(output),output_width=raw.width*SCALE,output_height=raw.height*SCALE)
        vector.write_text(document)
        result=Image.open(output).convert('RGBA')
        if result.size!=(raw.width*SCALE,raw.height*SCALE) or not result.getbbox():raise ValueError('Invalid drawing: '+name)
        row=dict(name=name,source=(SOURCE/filename).as_posix(),sourceSha256=sha(root/SOURCE/filename),
                 retail=(RETAIL/filename).as_posix(),retailSha256=sha(root/RETAIL/filename),drawing='png/'+filename,
                 drawingSha256=sha(output),size=list(result.size),svg='svg/'+name+'.svg',svgSha256=sha(vector),
                 method='continuous-native-alpha' if name=='Com_btn_Light' else 'native-referenced-paths')
        if name.startswith('Title_btn02_t'):
            box=result.getchannel('A').point(lambda v:255 if v>=128 else 0).getbbox()
            error=[(box[0]+box[2])/2/SCALE-50,(box[1]+box[3])/2/SCALE-10]
            if max(map(abs,error))>.13:raise ValueError('Off-centre glyph ink: '+name+str(error))
            row.update(text=label,fontSize=17,tracking=.4,color=INK,centerErrorLogical=error,panePosition=[0,0])
        rows.append(row)
    manifest=dict(schema='loveplus-title-menu-native-review-v2',status='draft-only-not-registered',scale=SCALE,
        reference='Only extracted Package_05251/Title/timg is used as the visual reference; production PNG canvas sizes are checked; no HD input',
        font=FONT.as_posix(),fontSha256=sha(root/FONT),packSha256=sha(root/PACK),assets=rows,
        layout=dict(textPane='Pic_btn_text',relativeTo='Pic_btn_base',position=[0,0],centerVisibleInk=True))
    (folder/'catalog.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
    comparisons(root,folder,rows)
    audit(root,folder,rows)
    (folder/'index.html').write_text('<!doctype html><meta charset="utf-8"><title>Title菜单第二稿</title>'
        '<style>body{font:18px system-ui;margin:28px;background:#e3e9ec;color:#263a43}img{max-width:100%;height:auto}</style>'
        '<h1>Title菜单第二稿：仅参考3DS原图</h1><p>底板弧度、六图标重绘；图集恢复原名。六项使用同一17号常规字体、0.4字距和原图#333，字形中心对齐底板。左为原图及原排版，右为新稿；新排版按本次要求居中。仅素材评审，尚未注册生产资源。</p>'
        '<img src="menu-comparison.png"><h2>图标放大</h2><img src="icons-comparison.png"><h2>全部17层</h2><img src="assets-comparison.png">')
    (folder/'README.md').write_text('# Title菜单第二稿\n\n仅原图参考；17张8× PNG，其中16层为路径／字体轮廓，圆环保留原连续透明度场（SVG中嵌入此字段PNG）。图集／六项统一17号、#333常规字重，以Com_btn_base中心排版。原生产图及上一稿均保留，尚未接入。\n\n'+
        '\n'.join(f'- [{r["name"]}]({r["drawing"]})'+('：'+r['text'] if 'text' in r else '') for r in rows)+'\n')
    return dict(output=str(folder),assets=len(rows),labels=[r for r in rows if 'text' in r])


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output',type=Path,default=ROOT/'build/title-menu-native-review-20261117/review-v2')
    args=parser.parse_args()
    print(json.dumps(build(ROOT,args.output),ensure_ascii=False,indent=2))
