import assert from 'node:assert/strict';
import {test} from 'node:test';
import {existsSync} from 'node:fs';
import {execFileSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import {paneDisplay} from '../tools/bclyt-preview/visibility.mjs';
import {applyAnimation} from '../tools/bclyt-preview/animation.mjs';

const pane = (extra={}) => ({visible:true, alpha:255, inherit_alpha:false, ...extra});

test('A hidden parent hides visible children; inspection reveals both without mutating panes',()=>{
    const parent=pane({visible:false}), child=pane();
    assert.equal(paneDisplay(child,paneDisplay(parent)).visible,false);
    assert.equal(paneDisplay(child,paneDisplay(parent,undefined,true),true).visible,true);
    assert.equal(parent.visible,false);
    assert.equal(paneDisplay(child,paneDisplay(parent)).visible,false);
});

test('Manual subtree hiding still wins in inspection mode',()=>{
    const parent=paneDisplay(pane({visible:false}),undefined,true,true);
    assert.equal(parent.visible,false);
    assert.equal(paneDisplay(pane(),parent,true).visible,false);
    assert.equal(paneDisplay(pane(),undefined,true,true).visible,false);
});

test('Inspection retains zero alpha and authored alpha inheritance',()=>{
    const inherited=paneDisplay(pane({visible:false,alpha:128,inherit_alpha:true}),undefined,true);
    assert.ok(Math.abs(paneDisplay(pane({alpha:64}),inherited,true).alpha-128*64/255**2)<1e-12);
    const independent=paneDisplay(pane({alpha:0}),undefined,true);
    assert.equal(independent.alpha,0);
    assert.equal(paneDisplay(pane(),independent,true).alpha,1);
    assert.equal(paneDisplay(pane({alpha:0}),undefined,true).alpha,0);
});

test('Animated visibility remains authoritative when inspection is disabled',()=>{
    const original=pane({name:'Picture',colors:[],uvs:[]});
    const doc={sections:{pai1:{frame_size:1,entries:[{name:'Picture',target:0,tags:[
        {tag:'CLVI',entries:[{target:0,curve_type:1,keyframes:[{frame:0,value:0},{frame:1,value:1}]}]}
    ]}]}}};
    const hidden=applyAnimation(original,doc,0), visible=applyAnimation(original,doc,1);
    assert.equal(paneDisplay(hidden).visible,false);
    assert.equal(paneDisplay(hidden,undefined,true).visible,true);
    assert.equal(paneDisplay(visible).visible,true);
    assert.equal(hidden.visible,false);
});

const root=fileURLToPath(new URL('../',import.meta.url));
const layout='extracted/partition0/romfs/Image/Package_05199/MeetingDate/blyt/Lyt_Scd_Calendar.bclyt';
test('Original MeetingDate calendar has 35 hidden pictures, all inspectable', {skip:!existsSync(root+layout)},()=>{
    const code='import json;from pathlib import Path;from tools.LovePlusBclytPreview import parse_bclyt;print(json.dumps(parse_bclyt(Path('+JSON.stringify(layout)+').read_bytes())))';
    const doc=JSON.parse(execFileSync('python3',['-c',code],{cwd:root,encoding:'utf8'}));
    const count=showHidden=>{
        const displays=new Map();
        for(const node of doc.panes)displays.set(node.id,paneDisplay(node,displays.get(node.parent),showHidden));
        return doc.panes.filter(node=>node.type==='pic1'&&displays.get(node.id).visible&&displays.get(node.id).alpha>0).length;
    };
    assert.equal(doc.panes.length,106);
    assert.equal(count(false),0);
    assert.equal(count(true),35);
    assert.equal(count(false),0);
});
