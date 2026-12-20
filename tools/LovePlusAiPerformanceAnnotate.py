"""Draft observable motion labels from captured bone trajectories, never human approval.

Descriptions intentionally avoid assigning unobserved narrative intent/emotion.
Review captures and agent-authored face labels remain separate from human decisions.
"""
from __future__ import annotations
import argparse
import math
from pathlib import Path
from tools.LovePlusAiPerformanceReview import ROOT, read, atomic_json


def span(values): return max(values)-min(values) if values else 0

def angles(values):
    if not values:return []
    result=[values[0]]
    for value,previous in zip(values[1:],values):result.append(result[-1]+(value-previous+180)%360-180)
    return result


def turns(values, threshold=2):
    signs=[1 if b-a>threshold else -1 if b-a < -threshold else 0 for a,b in zip(values,values[1:])]
    signs=[value for value in signs if value]
    return sum(a!=b for a,b in zip(signs,signs[1:]))


def annotate(metadata):
    rows=metadata.get('measurements',[]);height=metadata.get('stature',0)
    if not rows or not height:return dict(label='原生动作 · 轨迹不足，待视觉确认',confidence='待确认',tags=[],basis='没有足够的骨骼采样，未推断动作含义')
    head=[[row['head'][axis] for row in rows] for axis in range(3)]
    root=[[row['root'][axis] for row in rows] for axis in range(3)]
    rotation=[angles([row['rotation'][axis] for row in rows]) for axis in range(3)]
    lows=[(row['head'][1]-row['root'][1])/height for row in rows]
    posture='头部低位' if sum(lows)/len(lows)<.60 else '原生姿态'
    motion=[];tags=[posture]
    ranges=[span(values) for values in rotation]
    if ranges[0]>14:motion.append('头部俯仰');tags.append('点头候选' if turns(rotation[0],1)>2 else '俯仰变化')
    if ranges[1]>20:motion.append('转头');tags.append('摇头候选' if turns(rotation[1],1)>2 else '转头')
    if ranges[2]>15:motion.append('歪头变化')
    raised=[];sways=[]
    for side,label in [('left','单侧'),('right','单侧')]:
        near=[(row[side][1]-row['head'][1])/height for row in rows]
        amplitude=max(span([row[side][axis] for row in rows]) for axis in range(3))/height
        if max(near)>-.08:raised.append(label)
        if amplitude>.16:sways.append(label)
    if len(raised)==2:motion.append('双侧手部靠近头部')
    elif raised:motion.append(raised[0]+'抬手')
    if len(sways)==2:motion.append('双臂运动')
    elif sways:motion.append(sways[0]+'手臂运动')
    displacement=math.hypot(span(head[0]),span(head[2]))/height
    if displacement>.25:motion.insert(0,'平面移动');tags.append('需要检查场景位置')
    if span(head[1])/height>.18:tags.append('上下姿态变化')
    if not motion:motion.append('小幅姿态变化' if max(ranges)>3 or max(span(axis) for axis in head)/height>.02 else '保持姿势')
    label=posture+' · '+'／'.join(motion[:3])
    phases=metadata.get('phases',1);tags.extend(motion);tags.append(f'{phases}段')
    return dict(label=label,confidence='骨骼分析初标',tags=list(dict.fromkeys(tags)),basis=(
        f'依据真实原生MOT的{len(rows)}组采样：头部旋转范围（俯仰/转头/侧倾）为'
        f'{ranges[0]:.0f}°/{ranges[1]:.0f}°/{ranges[2]:.0f}°，头部平面轨迹范围约{displacement:.2f}个身高（包含上身移动）。'
        '这是Unity控制骨骼的近似轨迹，不等同最终原生仿射皮肤位置；手部由参考姿势极值点近似，未推断左右手或站坐姿态。名称描述观测运动，点头/摇头仅为候选，剧情用途和情绪仍待视觉审核。'))


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--output',type=Path,default=ROOT/'Builds/tmp/ai-performance-review')
    parser.add_argument('--check-framing', action='store_true', help='Use Pillow to mark small or displaced actors for camera-follow recapture')
    args=parser.parse_args();count=0;reframe=0
    for path in (args.output/'media/motion').glob('*/*.json'):
        value=read(path,{})
        if value.get('status')!='ready':continue
        annotation=annotate(value)
        changed=value.get('annotation')!=annotation
        value['annotation']=annotation
        if args.check_framing and value.get('captureVersion',0)<4:
            from PIL import Image, ImageChops
            poster=args.output/'media'/value['poster']
            with Image.open(poster) as image:
                image=image.convert('RGB')
                mask=ImageChops.difference(image,Image.new('RGB',image.size,image.getpixel((0,0)))).convert('L').point(lambda pixel:255 if pixel>15 else 0)
                bounds=mask.getbbox()
                small=not bounds or max((bounds[2]-bounds[0])/image.width,(bounds[3]-bounds[1])/image.height)<.62
            rows=value.get('measurements',[]);height=value.get('stature',1)
            moving=bool(rows) and max(span([row['head'][axis] for row in rows]) for axis in range(3))>height*.65
            pending=small or (value.get('captureVersion',0)<3 and moving)
            changed=changed or value.get('needsReframe',False)!=pending
            value['needsReframe']=pending
            reframe+=int(pending)
        if changed:atomic_json(path,value);count+=1
    print(f'Updated {count} draft annotations; {reframe} previews marked for recapture; human review was not changed')

if __name__=='__main__':main()
