import assert from 'node:assert/strict';
import {test} from 'node:test';
import {existsSync} from 'node:fs';
import {execFileSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import {evaluateChannel, applyAnimation, animationFrame, animationWarnings, describeAnimation, hasTimeVariation}
    from '../tools/bclyt-preview/animation.mjs';

const channel = (target_name, keys, extra={}) => ({target_name, target:0, index:0,
    curve_type:2, keyframes:keys.map(([frame,value,slope=0])=>({frame,value,slope})), ...extra});
const document = (tags, extra={}) => ({sections:{pai1:{frame_size:10, loop:false, textures:[],
    entries:[{name:'Picture',target:0,tags}], ...extra}}});
const base = () => ({name:'Picture',x:10,y:20,alpha:0,visible:true,scale_x:1,scale_y:1,
    colors:[[255,255,255,255],[255,255,255,255],[255,255,255,255],[255,255,255,255]],
    uvs:[[0,0],[1,0],[0,1],[1,1]],materialData:{name:'Pic_Material',black:[0,0,0,0],white:[255,255,255,255],maps:[]}});

test('Hermite slopes are per frame; evaluate exact and intermediate values',()=>{
    const c=channel('TranslateY',[[0,12,-4/39],[39,8,-4/39]]);
    assert.equal(evaluateChannel(c,-1),12);
    assert.equal(evaluateChannel(c,0),12);
    assert.ok(Math.abs(evaluateChannel(c,19.5)-10)<1e-9);
    assert.equal(evaluateChannel(c,100),8);
});

test('Step channels choose the last key at duplicate times',()=>{
    const c=channel('Image1',[[0,0],[5,0],[5,1],[8,2]],{curve_type:1});
    assert.equal(evaluateChannel(c,4.999),0);
    assert.equal(evaluateChannel(c,5),1);
    assert.equal(evaluateChannel(c,9),2);
});

test('CLPA replaces authored values and scrubbing does not accumulate or mutate the rest pose',()=>{
    const original=base(),doc=document([{tag:'CLPA',entries:[channel('TranslateX',[[0,1],[10,5]])]}]);
    assert.equal(applyAnimation(original,doc,0).x,1);
    assert.equal(applyAnimation(original,doc,10).x,5);
    assert.equal(applyAnimation(original,doc,0).x,1);
    assert.equal(original.x,10);
});

test('Pane alpha and per-corner color tracks remain independent',()=>{
    const original=base();
    const doc=document([{tag:'CLVC',entries:[channel('PaneAlpha',[[0,255],[10,0]],{target:16}),
        channel('LeftTopRed',[[0,80]],{target:0})]}]);
    const result=applyAnimation(original,doc,5);
    assert.equal(result.alpha,127.5);assert.equal(result.colors[0][0],80);
    assert.equal(result.colors[1][0],255);assert.equal(original.alpha,0);assert.equal(original.colors[0][0],255);
});

test('Material-name CLTP selects the referenced texture rather than guessing from Act number',()=>{
    const doc=document([], {textures:['Seven.bclim','Three.bclim'],entries:[{name:'Pic_Material',target:1,
        tags:[{tag:'CLTP',entries:[channel('Image1',[[0,0],[5,1]],{curve_type:1})]}]}]});
    assert.equal(applyAnimation(base(),doc,0).animation_texture,'Seven.png');
    assert.equal(applyAnimation(base(),doc,5).animation_texture,'Three.png');
    const other=base();other.materialData.name='Different';
    assert.equal(applyAnimation(other,doc,5).animation_texture,undefined);
});

test('Looping and non-looping clips keep independent lengths on the shared timeline',()=>{
    assert.equal(animationFrame(document([]),12),10);
    assert.equal(animationFrame(document([],{loop:true}),12),2);
    assert.equal(animationFrame(document([],{frame_size:0}),12),0);
});

test('Visibility, material colors and UV translation are sampled without altering source arrays',()=>{
    const original=base(),doc=document([
        {tag:'CLVI',entries:[channel('Visibility',[[0,0],[5,1]],{curve_type:1})]},
        {tag:'CLMC',entries:[channel('WhiteColorRed',[[0,100]],{target:4})]},
        {tag:'CLTS',entries:[channel('TranslateS',[[0,.25]],{target:0})]}]);
    const result=applyAnimation(original,doc,0);
    assert.equal(result.visible,false);assert.equal(result.materialData.white[0],100);
    assert.equal(result.uvs[0][0],.25);assert.equal(original.uvs[0][0],0);
});

test('Unsupported channels are reported and texture-only states are described explicitly',()=>{
    const unsupported=document([{tag:'CLTS',entries:[channel('Rotate',[[0,1]],{target:2})]}]);
    assert.equal(animationWarnings(unsupported).length,1);
    assert.match(describeAnimation(document([{tag:'CLTP',entries:[]}])),/换图状态/);
});

test('Clip classification ignores retained keys outside the playable interval',()=>{
    const doc=document([{tag:'CLVI',entries:[channel('Visibility',[[0,0],[5,1]],{curve_type:1})]}],{frame_size:2});
    assert.equal(hasTimeVariation(doc),false);
    assert.match(describeAnimation(doc),/静态状态/);
    assert.equal(hasTimeVariation({...doc,sections:{pai1:{...doc.sections.pai1,frame_size:6}}}),true);
});

test('Equal-endpoint Hermite curves with moving tangents are still dynamic',()=>{
    const doc=document([{tag:'CLPA',entries:[channel('TranslateY',[[0,0,1],[10,0,1]])]}]);
    assert.equal(hasTimeVariation(doc),true);
});

test('Static button states can differ immediately without either state varying over time',()=>{
    const off=document([{tag:'CLPA',entries:[channel('TranslateX',[[4,0,2]])]}],{frame_size:2});
    const on=document([{tag:'CLPA',entries:[channel('TranslateX',[[0,2,2]]),channel('TranslateY',[[0,-2,-2]])]}],{frame_size:2});
    assert.equal(hasTimeVariation(off),false);assert.equal(hasTimeVariation(on),false);
    assert.equal(applyAnimation(base(),off,0).x,0);
    assert.equal(applyAnimation(base(),on,0).x,2);
    assert.equal(applyAnimation(base(),on,2).y,-2);
});

const root=fileURLToPath(new URL('../',import.meta.url));
const folder='extracted/partition0/romfs/Image/Package_05250/Telephone/anim/';
function original(name) {
    const code='import json;from pathlib import Path;from tools.LovePlusBclytPreview import parse_animation;print(json.dumps(parse_animation(Path('+JSON.stringify(folder+name+'.bclan')+').read_bytes())))';
    return JSON.parse(execFileSync('python3',['-c',code],{cwd:root,encoding:'utf8'}));
}
test('Original Telephone arrow, lamp and Act02 samples', {skip:!existsSync(root+folder+'Pts_Arv_Num_Tag_Act02.bclan')},()=>{
    const arrow=base();arrow.name='Pic_Arrow01';arrow.y=12;arrow.alpha=255;
    const arrowDoc=original('Pts_Arv_Info02_Tag_Act00');
    for(const [frame,y,alpha] of [[0,12,255],[19.5,10,127.5],[39,8,0]]){
        const p=applyAnimation(arrow,arrowDoc,frame);
        assert.ok(Math.abs(p.y-y)<.000001);assert.ok(Math.abs(p.alpha-alpha)<.000001);
    }
    const lamp=base();lamp.name='Pic_PlayBtn_Lamp';const lampDoc=original('Pts_Sel_Btn05_Tag_Act02');
    for(const [frame,alpha] of [[0,255],[16,64],[32,255]])assert.equal(applyAnimation(lamp,lampDoc,frame).alpha,alpha);
    const number=base();number.materialData.name='Pic_Arv_Num';
    assert.equal(applyAnimation(number,original('Pts_Arv_Num_Tag_Act02'),0).animation_texture,'Arv_Count02.png');
    for(const name of ['Pts_Tel_Btn01_Tag_Act00','Pts_Tel_Btn01_Tag_Act01'])assert.equal(hasTimeVariation(original(name)),false);
});

test('Original title marks distinguish moving clips from static state clips', {
    skip:!existsSync(root+'extracted/partition0/romfs/Image/Package_05531/Title_BG/anim/Pts_C_Title_HlMark_Tag_Act00.bclan')
},()=>{
    const path='extracted/partition0/romfs/Image/Package_05531/Title_BG/anim/';
    const code='import json;from pathlib import Path;from tools.LovePlusBclytPreview import parse_animation;print(json.dumps([parse_animation(p.read_bytes()) for p in sorted(Path('+JSON.stringify(path)+').glob("Pts_C_Title_HlMark_Tag_Act*.bclan"))]))';
    const docs=JSON.parse(execFileSync('python3',['-c',code],{cwd:root,encoding:'utf8'}));
    assert.equal(docs.length,7);
    assert.deepEqual(docs.map(hasTimeVariation),[true,false,true,false,true,true,false]);
    assert.deepEqual(docs.map(doc=>doc.sections.pai1.frame_size),[720,2,720,2,21,21,2]);
    const node=base();node.name='Null_00';
    assert.equal(applyAnimation(node,docs[0],360).x,-276.5);
    assert.equal(applyAnimation(node,docs[2],360).y,-276.5);
    for(const index of [1,3,6]){
        const poses=[0,1,2].map(frame=>applyAnimation(node,docs[index],frame));
        assert.deepEqual(poses[0],poses[1]);assert.deepEqual(poses[1],poses[2]);
    }
    for(const [index,start,end] of [[4,1,0],[5,0,1]]){
        assert.equal(applyAnimation(node,docs[index],0).scale_y,start);
        assert.ok(Math.abs(applyAnimation(node,docs[index],10).scale_y-.5)<1e-6);
        assert.equal(applyAnimation(node,docs[index],20).scale_y,end);
    }
});
