// Pure BCLAN sampling, shared by the browser and dependency-free Node tests.
// Tracks replace authored values; they are not offsets added to the rest pose.
export function evaluateChannel(channel, frame) {
    const keys = channel.keyframes || [];
    if (!keys.length) return undefined;
    if (frame < keys[0].frame) return keys[0].value;
    let left = keys[0];
    for (let i = 1; i < keys.length; i++) {
        const right = keys[i];
        if (right.frame <= frame) { left = right; continue; }
        if (channel.curve_type !== 2) return left.value;
        const duration = right.frame - left.frame;
        if (duration <= 0) return right.value;
        const t = (frame - left.frame) / duration, t2 = t * t, t3 = t2 * t;
        return (2*t3 - 3*t2 + 1)*left.value + (t3 - 2*t2 + t)*duration*(left.slope || 0) +
            (-2*t3 + 3*t2)*right.value + (t3 - t2)*duration*(right.slope || 0);
    }
    return left.value;
}

export function animationFrame(document, frame) {
    const pai = document.sections.pai1, duration = pai.frame_size;
    if (duration <= 0) return 0;
    if (frame <= duration) return Math.max(0, frame);
    return pai.loop ? frame % duration : duration;
}

const fields = {TranslateX:'x', TranslateY:'y', TranslateZ:'z', RotateX:'rotation_x',
    RotateY:'rotation_y', RotateZ:'rotation_z', ScaleX:'scale_x', ScaleY:'scale_y',
    SizeX:'width', SizeY:'height'};
const byte = value => Math.max(0, Math.min(255, value));

export function applyAnimation(base, document, frame) {
    const pane = {...base, posed:true, colors:base.colors.map(c=>[...c]), uvs:base.uvs.map(p=>[...p])};
    if (base.materialData) pane.materialData = {...base.materialData,
        black:[...base.materialData.black], white:[...base.materialData.white]};
    const pai = document.sections.pai1, time = animationFrame(document, frame);
    let s = 0, t = 0;
    for (const entry of pai.entries || []) {
        if (!(entry.target === 0 && entry.name === pane.name) &&
            !(entry.target === 1 && entry.name === pane.materialData?.name)) continue;
        for (const tag of entry.tags || []) for (const channel of tag.entries || []) {
            const value = evaluateChannel(channel, time);
            if (value === undefined) continue;
            if (tag.tag === 'CLPA' && fields[channel.target_name]) pane[fields[channel.target_name]] = value;
            else if (tag.tag === 'CLVI' && channel.target === 0) pane.visible = value >= .5;
            else if (tag.tag === 'CLVC') {
                if (channel.target === 16) pane.alpha = byte(value);
                else if (channel.target >= 0 && channel.target < 16)
                    pane.colors[Math.floor(channel.target / 4)][channel.target % 4] = byte(value);
            } else if (tag.tag === 'CLTP' && channel.target === 0) {
                const texture = pai.textures[Math.trunc(value)];
                if (texture) pane.animation_texture = texture.replace(/\.[^.]+$/, '.png');
            } else if (tag.tag === 'CLMC' && pane.materialData && channel.target < 8) {
                pane.materialData[channel.target < 4 ? 'black' : 'white'][channel.target % 4] = byte(value);
            } else if (tag.tag === 'CLTS' && channel.index === 0) {
                if (channel.target === 0) s = value;
                if (channel.target === 1) t = value;
            }
        }
    }
    if (s || t) pane.uvs = pane.uvs.map(p=>[p[0]+s, p[1]+t]);
    return pane;
}

export function animationWarnings(document) {
    const warnings = new Set();
    for (const entry of document.sections.pai1.entries || []) {
        for (const tag of entry.tags || []) for (const channel of tag.entries || []) {
            const supported = entry.target !== 2 && (
                tag.tag === 'CLPA' || tag.tag === 'CLVI' || tag.tag === 'CLVC' ||
                (tag.tag === 'CLTP' && channel.target === 0) ||
                (tag.tag === 'CLMC' && channel.target < 8) ||
                (tag.tag === 'CLTS' && channel.index === 0 && channel.target <= 1));
            if (!supported) warnings.add(`${entry.name} / ${tag.tag} / ${channel.target_name}：尚未模拟`);
            if (tag.tag === 'CLPA' && ['RotateX','RotateY','TranslateZ'].includes(channel.target_name))
                warnings.add(`${entry.name}：三维变换只保留数值，画布使用二维投影`);
        }
    }
    return [...warnings];
}

export function hasTimeVariation(document) {
    const pai = document.sections.pai1, duration = Math.max(0,pai.frame_size);
    if (!duration) return false;
    return (pai.entries || []).some(entry=>(entry.tags || []).some(tag=>(tag.entries || []).some(channel=>{
        const keys=channel.keyframes || [];
        if (!keys.length) return false;
        const start=evaluateChannel(channel,0);
        const differs=value=>Math.abs(value-start)>1e-8*Math.max(1,Math.abs(start));
        // Only the clip's actual interval is playable. Exported CTR acts may
        // retain keys from other states at frames 5/49/54 in a two-frame clip.
        const cuts=[...new Set([0,duration,...keys.map(k=>k.frame).filter(f=>f>0&&f<duration)])].sort((a,b)=>a-b);
        for(let i=1;i<cuts.length;i++) {
            const left=cuts[i-1],right=cuts[i];
            // Four samples distinguish a constant cubic from a Hermite curve
            // with equal endpoints but changing tangents, without frame rounding.
            for(const t of [0,1/3,2/3,1])if(differs(evaluateChannel(channel,left+(right-left)*t)))return true;
        }
        return false;
    })));
}

export function describeAnimation(document) {
    const pai = document.sections.pai1, tags = pai.entries.flatMap(e=>e.tags);
    const changes = hasTimeVariation(document);
    const kind = tags.length && tags.every(t=>t.tag==='CLTP') ?
        (changes ? '换图动画' : '静态换图状态（选择即生效）') :
        changes ? '关键帧动画' : '静态状态（选择即生效，播放不会连续变化）';
    return `${kind} · ${pai.frame_size} 帧 · ${pai.loop ? '文件设置为循环' : '文件设置为单次'}`;
}
