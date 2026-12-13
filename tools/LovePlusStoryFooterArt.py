"""Approved HUD image staging and original-coordinate TYPE/FEELING vector review.

python -m tools.LovePlusStoryFooterArt stage
python -m tools.LovePlusStoryFooterArt review
python -m tools.LovePlusStoryFooterArt check
The two frame redraws stay in build/ until approved. PNG imagegen payloads are
copied byte-for-byte. Existing nine avatar textures move with their .meta.
"""
from pathlib import Path
from uuid import uuid5,NAMESPACE_URL
import argparse,hashlib,json,re,shutil
import numpy as np
import cv2
from PIL import Image,ImageDraw,ImageFont

ROOT=Path(__file__).resolve().parents[1]
DEST=ROOT/'unity-assets/bootstrap/LovePlusDemo/UI/StoryFooterRedraw'
OUT=ROOT/'build/story-footer-hd-20261120'
SOURCE=ROOT/'unity-assets/content/LovePlusDemo/UI/ScenarioHud/ClockInfo'
ART=ROOT/'build/story-status-art-20261120-v2/redraw'
HINTS=ROOT/'build/story-footer-extra-icons-20261120/art'
FONT=Path('/System/Library/Fonts/Supplemental/Arial Bold.ttf')
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def content_rect(p):
 a=np.array(Image.open(p).convert('RGBA'))[:,:,3]
 count,labels,stats,centers=cv2.connectedComponentsWithStats((a>=128).astype('uint8'),8)
 if count<2:raise ValueError('Empty icon '+str(p))
 x,y,w,h,_=stats[1+np.argmax(stats[1:,4])];pad=2
 x0=max(0,int(x)-pad);y0=max(0,int(y)-pad);x1=min(a.shape[1],int(x+w)+pad);y1=min(a.shape[0],int(y+h)+pad)
 return dict(x=x0,y=a.shape[0]-y1,width=x1-x0,height=y1-y0)
def folder_meta(p):
 f=p.with_suffix('.meta')
 if not f.exists():f.write_text('fileFormatVersion: 2\nguid: '+uuid5(NAMESPACE_URL,'loveplus:'+str(p.relative_to(ROOT))).hex+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
def stage():
 DEST.mkdir(parents=True,exist_ok=True);folder_meta(DEST)
 template=(ROOT/'unity-assets/bootstrap/LovePlusDemo/UI/ModeBadges/main_left_real.png.meta').read_text()
 inputs=[(f'main_left_icon_type{i:02}',ART/f'main_left_icon_type{i:02}.png',False) for i in range(5)]
 inputs += [('main_left_icon_spot',ART/'main_left_icon_spot.png',False)]
 inputs += [(n,HINTS/(n+'.png'),False) for n in ['main_left_icon_handshake','main_left_icon_skinship_00']]
 old=ROOT/'unity-assets/content/LovePlusDemo/HighDefinition/UI/ScenarioHud/ClockInfo'
 for heroine in ['manaka','rinko','nene']:
  for i in range(3):
   name=f'main_left_icon_{heroine}_feel{i:02}'
   inputs.append((name,old/(name+'.png') if (old/(name+'.png')).exists() else DEST/(name+'.png'),True))
 # Check the full input list before staging or moving any imported resource.
 for name,p,move in inputs:
  with Image.open(p) as im:
   if im.mode!='RGBA' or min(im.size)<64:raise ValueError('Expected approved HD RGBA icon: '+str(p))
 rows=[]
 for name,p,move in inputs:
  target=DEST/(name+'.png');digest=sha(p)
  if p!=target:
   if move:
    shutil.move(p,target)
    if p.with_suffix('.png.meta').exists():shutil.move(p.with_suffix('.png.meta'),target.with_suffix('.png.meta'))
   else:shutil.copyfile(p,target)
  assert sha(target)==digest
  meta=target.with_suffix('.png.meta')
  text=meta.read_text() if meta.exists() else re.sub(r'^guid: .+$','guid: '+uuid5(NAMESPACE_URL,'loveplus:StoryFooterRedraw:'+name).hex,template,flags=re.M)
  text=re.sub(r'(maxTextureSize: )\d+',r'\g<1>4096',text)
  text=re.sub(r'(textureCompression: )\d+',r'\g<1>0',text)
  # Migrated avatars carried an explicit Android ASTC override. Compression=0
  # alone does not clear an explicit format; freeze RGBA32 on every platform.
  text=re.sub(r'(?m)^(    textureFormat: )-?\d+',r'\g<1>4',text)
  text='\n'.join(line.rstrip() for line in text.splitlines())+'\n'
  meta.write_text(text)
  with Image.open(target) as im:size=list(im.size)
  rows.append(dict(name=name,resource='LovePlusDemo/UI/StoryFooterRedraw/'+name,
   **content_rect(target),size=size,sha256=digest))
 catalog=DEST/'catalog.json';catalog.write_text(json.dumps(dict(schema='loveplus-story-footer-redraw-v1',assets=rows),ensure_ascii=False,indent=2)+'\n')
 m=catalog.with_suffix('.json.meta')
 if not m.exists():m.write_text('fileFormatVersion: 2\nguid: '+uuid5(NAMESPACE_URL,'loveplus:StoryFooterRedraw:catalog').hex+'\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
 # The moved avatars keep exactly one import path/GUID. Update the shared
 # original-to-HD identity mapping for consumers outside this footer too.
 p=ROOT/'unity-assets/content/LovePlusDemo/HighDefinition/UI/catalog.json';d=json.loads(p.read_text())
 moved={r['name'] for r in rows if any('_'+g+'_feel' in r['name'] for g in ['manaka','rinko','nene'])}
 for e in d['entries']:
  if e['resource'].split('/')[-1] in moved:e['highDefinition']='LovePlusDemo/UI/StoryFooterRedraw/'+e['resource'].split('/')[-1]
 p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
 print('Staged',len(rows),'approved HD images; moved 9 avatar imports with their GUIDs.')
def check():
 d=json.loads((DEST/'catalog.json').read_text());assert len(d['assets'])==17
 for r in d['assets']:
  p=DEST/(r['name']+'.png');assert sha(p)==r['sha256'];assert content_rect(p)=={k:r[k] for k in ['x','y','width','height']}
  meta=p.with_suffix('.png.meta');assert meta.exists()
  assert set(re.findall(r'(?m)^    textureFormat: (-?\d+)$',meta.read_text()))=={'4'},r['name']
 print('STORY_FOOTER_HD_OK 17 SHA/RGBA/content-rectangle/meta identities')
def review():
 OUT.mkdir(exist_ok=True);frames=OUT/'frames';frames.mkdir(exist_ok=True)
 rows=[];S=32;final=16
 for name,w,cx,left,label,size in [('main_left_icon_type',74,54,.25,'TYPE',10.5),('main_left_icon_feeling',98,78,1.25,'FEELING',11.3)]:
  im=Image.new('RGBA',(w*S,38*S));d=ImageDraw.Draw(im)
  def box(b):return tuple(round(v*S) for v in b)
  def union(color,inset):
   d.rounded_rectangle(box((left+inset,11.25+inset,cx,29.75-inset)),round(.8*S),fill=color)
   r=18.5-inset;d.ellipse(box((cx-r,19.5-r,cx+r,19.5+r)),fill=color)
  union('#9f9f9f',0);union('white',2)
  font=ImageFont.truetype(str(FONT),round(size*S));b=font.getbbox(label)
  d.text((round(8*S)-b[0],round(20.5*S)-(b[1]+b[3])/2),label,font=font,fill='#888888')
  im.resize((w*final,38*final),Image.Resampling.LANCZOS).save(frames/(name+'.png'))
  svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="{w*final}" height="{38*final}" viewBox="0 0 {w} 38">'
  for color,i in [('#9f9f9f',0),('#ffffff',2)]:
   r=18.5-i;svg+=f'<rect x="{left+i}" y="{11.25+i}" width="{cx-left-i}" height="{18.5-2*i}" rx=".8" fill="{color}"/><circle cx="{cx}" cy="19.5" r="{r}" fill="{color}"/>'
  svg+=f'<text x="8" y="20.5" dominant-baseline="central" font-family="Arial" font-weight="bold" font-size="{size}" fill="#888888">{label}</text></svg>'
  (frames/(name+'.svg')).write_text(svg)
  rows.append(dict(name=name,originalSize=[w,38],scale=final,circleCenter=[cx,19.5],circleRadius=18.5,outlineWidth=2,labelFont='Arial Bold',fontSHA=sha(FONT),fontSize=size))
 (OUT/'frame-geometry.json').write_text(json.dumps(rows,indent=2))
 # Common full native coordinates, never separately fit the source/new alpha.
 sheet=Image.new('RGBA',(1500,700),'#eef2f4');draw=ImageDraw.Draw(sheet);font=ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial Unicode.ttf',25)
 for row,r in enumerate(rows):
  y=15+row*345;draw.text((20,y),r['name']+' · 左原图 / 右重绘',font=font,fill='#304853')
  for col,p in enumerate([SOURCE/(r['name']+'.png'),frames/(r['name']+'.png')]):
   image=Image.open(p).convert('RGBA');w,h=r['originalSize'];s=min(680/w,260/h)
   tile=Image.new('RGBA',(720,275),'#dce5e8');image=image.resize((round(w*s),round(h*s)),Image.Resampling.NEAREST if col==0 else Image.Resampling.LANCZOS)
   tile.alpha_composite(image,((720-image.width)//2,(275-image.height)//2));sheet.alpha_composite(tile,(15+col*750,y+40))
 sheet.convert('RGB').save(OUT/'01-frame-original-redraw.png')
 print('Generated two 16x frame PNG/SVG reviews; production frames unchanged.')
if __name__=='__main__':
 parser=argparse.ArgumentParser();parser.add_argument('mode',choices=['stage','check','review']);args=parser.parse_args();globals()[args.mode]()
