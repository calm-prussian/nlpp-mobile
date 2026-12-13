import {applyAnimation, animationWarnings, describeAnimation, hasTimeVariation} from './animation.mjs';
import {paneDisplay} from './visibility.mjs';

const $ = id => document.getElementById(id);
const state = { pack: null, layout: null, root: [], nodes: [], selected: null, hidden: new Set(),
    bindings: new Map(), replacements: new Map(), images: new Map(), rasters: new Map(), zoom: 2,
    generation: 0, issues: [], drawables: [], instances: new Map(), acts: new Map(),
    poses: new Map(), frame: 0, playing: false, lastTick: 0, raf:0, objectURLs: [],
    catalog:null, catalogGeneration:0, busy:false, initializedActs:new Set() };
const normalize = s => s.replace(/_/g, '').toLowerCase();
const fmt = n => Number(n.toFixed(3)).toString();
const escape = s => String(s).replace(/[&<>"']/g, x => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[x]));
const textureName = name => name.replace(/\.[^.]+$/, '.png');
let treeTimer, resourceTimer;

function setBusy(busy, message) {
    state.busy = busy;
    $('loadPath').disabled = busy;
    $('chooseDirectory').disabled = busy;
    $('resourceGroup').disabled = busy || !filteredGroups().length;
    $('layout').disabled = busy || !state.pack?.layouts.length;
    updateNavigation();
    if (message) $('openFeedback').textContent = message;
}

function filteredGroups() {
    const words=$('resourceSearch').value.trim().toLowerCase().replace(/\\/g,'/').split(/\s+/).filter(Boolean);
    return (state.catalog?.groups || []).filter(group=>{
        const text=(group.id+' '+group.layout_names.join(' ')).toLowerCase();
        return words.every(word=>text.includes(word));
    });
}

function renderResourceGroups() {
    const catalog=state.catalog;
    if (!catalog) return;
    const groups=filteredGroups(), current=catalog.groups.find(group=>group.path===state.pack?.layout_dir);
    const fragment=document.createDocumentFragment();
    fragment.append(new Option(groups.length ? `选择资源组（${groups.length}项）` : '没有匹配的资源组',''));
    const counts=new Map(), sections=new Map();
    for(const group of catalog.groups)counts.set(group.package,(counts.get(group.package)||0)+1);
    for(const group of groups) {
        if(!sections.has(group.package)) {
            const section=document.createElement('optgroup');
            section.label=group.package+' · '+counts.get(group.package)+' 组资源';
            sections.set(group.package,section);fragment.append(section);
        }
        const option=new Option(`${group.label} · ${group.layout_count} 布局 / ${group.png_count} PNG / ${group.animation_count} 动画`,group.id);
        option.title=group.path;
        sections.get(group.package).append(option);
    }
    $('resourceGroup').replaceChildren(fragment);
    $('resourceGroup').value=groups.some(group=>group.id===current?.id) ? current.id : '';
    $('resourceGroup').disabled=state.busy || !groups.length;
    $('catalogSummary').textContent=`${catalog.package_count} 个包 · ${catalog.group_count} 组资源 · ${catalog.layout_count.toLocaleString()} 个布局 · ${catalog.multi_group_packages} 个包包含多组${$('resourceSearch').value.trim() ? ' · 匹配 '+groups.length+' 组' : ''}`;
    if(!catalog.groups.length)$('catalogSummary').textContent='没有找到 .bclyt，请确认已恢复 extracted/partition0/romfs/Image 下的游戏资源。';
    if(catalog.warnings.length)$('catalogSummary').textContent+=' · '+catalog.warnings.length+' 个路径已跳过';
    updateNavigation();
}

function updateNavigation() {
    const layouts=state.pack?.layouts || [], layoutIndex=layouts.findIndex(item=>item.name===$('layout').value);
    $('prevLayout').disabled=state.busy || layoutIndex<=0;
    $('nextLayout').disabled=state.busy || layoutIndex<0 || layoutIndex>=layouts.length-1;
    const groups=filteredGroups(), groupIndex=groups.findIndex(group=>group.path===state.pack?.layout_dir);
    $('prevGroup').disabled=state.busy || !groups.length || groupIndex===0;
    $('nextGroup').disabled=state.busy || !groups.length || groupIndex===groups.length-1;
}

function stepLayout(direction) {
    if(state.busy)return;
    const layouts=state.pack?.layouts || [], index=layouts.findIndex(item=>item.name===$('layout').value);
    const target=index+direction;
    if(index<0 || target<0 || target>=layouts.length)return;
    $('layout').value=layouts[target].name;loadLayout();
}

function stepResourceGroup(direction) {
    if(state.busy)return;
    const groups=filteredGroups(), index=groups.findIndex(group=>group.path===state.pack?.layout_dir);
    const target=index<0 ? (direction>0 ? 0 : groups.length-1) : index+direction;
    if(target<0 || target>=groups.length)return;
    openResourceGroup(groups[target].id);
}

async function scanResources(refresh=false) {
    const generation=++state.catalogGeneration;
    $('rescan').disabled=true;
    $('catalogSummary').textContent='正在递归扫描 Image/Package_* 下的全部子目录…';
    try {
        const catalog=await requestJSON('/api/catalog'+(refresh?'?refresh=1':''));
        if(generation!==state.catalogGeneration)return null;
        state.catalog=catalog;renderResourceGroups();
        if(refresh) {
            const current=catalog.groups.find(group=>group.path===state.pack?.layout_dir);
            if(current) {
                const name=state.layout?.name+'.bclyt';
                await openPackage(current.layout_names.includes(name) ? current.path+'/'+name : current.load_path);
            }
        }
        return catalog;
    } catch(error) {
        if(generation===state.catalogGeneration)$('catalogSummary').textContent='资源扫描失败：'+error.message;
        return null;
    } finally {if(generation===state.catalogGeneration)$('rescan').disabled=false;}
}

function openResourceGroup(id) {
    const group=state.catalog?.groups.find(group=>group.id===id);
    if(!group)return;
    const query=$('resourceSearch').value.trim().toLowerCase();
    const exact=group.layout_names.find(name=>name.toLowerCase()===query||name.replace(/\.bclyt$/i,'').toLowerCase()===query);
    openPackage(exact ? group.path+'/'+exact : group.load_path);
}

async function requestJSON(url, options = {}) {
    const controller = new AbortController(), timer = setTimeout(()=>controller.abort(), 20000);
    try {
        const response = await fetch(url, {...options, signal:controller.signal});
        const result = await response.json();
        if (!response.ok) throw new Error(result.error || '资源读取失败');
        return result;
    } catch (error) {
        if (error.name === 'AbortError') throw new Error('读取超时，请重试或选择更小的资源目录。');
        if (error instanceof TypeError) throw new Error('无法连接本地预览服务，请在终端重新运行 python3 -m tools.LovePlusBclytPreview。');
        throw error;
    } finally { clearTimeout(timer); }
}

async function readImages(textures) {
    const images = new Map();
    await Promise.all(textures.map(async texture => {
        const image = new Image();
        await new Promise(resolve => {
            const timer = setTimeout(resolve, 8000);
            image.onload = image.onerror = ()=>{clearTimeout(timer);resolve();};
            image.src = texture.url;
        });
        if (image.complete && image.naturalWidth) images.set(texture.name, {image, ...texture});
    }));
    return images;
}

function installPackage(pack, images) {
    state.objectURLs.forEach(url=>URL.revokeObjectURL(url));
    state.objectURLs = pack.objectURLs || [];
    state.pack = pack; state.images = images; state.acts.clear(); state.initializedActs.clear(); pause(); state.frame = 0;
    state.bindings.clear(); state.replacements.clear(); state.hidden.clear(); state.rasters.clear();
    $('path').value = pack.local ? '' : pack.folder;
    $('path').placeholder = pack.local ? '输入服务器上的资源路径，或继续使用“打开目录…”' : '资源目录或 .bclyt 文件路径';
    $('textureSource').disabled = !!pack.local;
    if (pack.local) $('textureSource').value = 'local';
    $('layout').replaceChildren(...pack.layouts.map(layout =>
        new Option(layout.name + '.bclyt' + (layout.error ? ' · 读取失败' : ''), layout.name)));
    const requested = state.layout?.name || new URLSearchParams(location.search).get('layout');
    const initial = pack.layouts.find(x => x.name === pack.selected) || pack.layouts.find(x => x.name === requested) ||
        pack.layouts.find(x => x.name.startsWith('Lyt_') && !x.error) || pack.layouts[0];
    $('layout').value = initial.name;
    $('error').hidden = true;
    loadLayout();
    renderResourceGroups();
    const animationCount = (pack.animations || []).length;
    const group=state.catalog?.groups.find(group=>group.path===pack.layout_dir);
    $('openFeedback').textContent = `已载入 ${group?.label || pack.folder} · ${pack.layouts.length} 个布局 · ${images.size} 张 PNG · ${animationCount} 个动画`;
}

function openError(error) {
    $('error').hidden = false; $('error').textContent = error.message;
    $('openFeedback').textContent = '打开失败；保留当前预览。';
    $('status').textContent = state.layout ? '打开失败，保留当前预览' : '资源读取失败';
    renderResourceGroups();
}

async function openPackage(path) {
    const generation = ++state.generation;
    $('status').textContent = '正在读取布局和现有 PNG…';
    setBusy(true, '正在载入路径…');
    try {
        const query = '?source=' + $('textureSource').value + (path ? '&path=' + encodeURIComponent(path) : '');
        const pack = await requestJSON('/api/package' + query);
        const images = await readImages(pack.textures);
        if (generation !== state.generation) return;
        installPackage(pack, images);
    } catch (error) {
        if (generation !== state.generation) return;
        openError(error);
    } finally {
        if (generation === state.generation) setBusy(false);
    }
}

async function openDirectory(files) {
    if (!files.length) return;
    const generation = ++state.generation, urls = [];
    setBusy(true, '正在读取所选目录…');
    try {
        const selected = [...files], layouts = selected.filter(f=>/\.bclyt$/i.test(f.name));
        if (!layouts.length) throw new Error('所选目录没有 .bclyt；请选择含有 blyt、timg 和 anim 的资源目录。');
        const roots = new Set(layouts.map(f=>{
            const path = f.webkitRelativePath || f.name;
            return path.includes('/blyt/') ? path.split('/blyt/')[0] : path.split('/').slice(0,-1).join('/');
        }));
        if (roots.size > 1) throw new Error('所选目录包含多个资源包，请选择一个具体资源目录（例如 Telephone）。');
        const pack = {folder:[...roots][0], layouts:[], animations:[], textures:[], local:true, objectURLs:urls};
        const binaries = selected.filter(f=>/\.(bclyt|bclan)$/i.test(f.name));
        await Promise.all(binaries.map(async file=>{
            const kind = file.name.split('.').pop().toLowerCase();
            const item = {name:file.name.replace(/\.[^.]+$/,''), path:file.webkitRelativePath};
            if (file.size > 16*1024*1024) item.error = '文件超过16MB';
            else try {item.document = await requestJSON('/api/parse?kind='+kind, {method:'POST', headers:{'Content-Type':'application/octet-stream'}, body:file});}
            catch(error) {item.error = error.message;}
            pack[kind === 'bclyt' ? 'layouts' : 'animations'].push(item);
        }));
        pack.layouts.sort((a,b)=>a.name.localeCompare(b.name));
        pack.animations.sort((a,b)=>a.name.localeCompare(b.name));
        if (!pack.layouts.some(x=>!x.error)) throw new Error(pack.layouts[0]?.error || '没有可读取的布局');
        const seen = new Set();
        for (const file of selected.filter(f=>/\.png$/i.test(f.name))) {
            if (seen.has(file.name)) continue;
            seen.add(file.name);
            const url = URL.createObjectURL(file); urls.push(url);
            pack.textures.push({name:file.name, path:file.webkitRelativePath, url});
        }
        const images = await readImages(pack.textures);
        if (generation !== state.generation) {urls.forEach(url=>URL.revokeObjectURL(url));return;}
        installPackage(pack, images);
    } catch(error) {
        urls.forEach(url=>URL.revokeObjectURL(url));
        if (generation === state.generation) openError(error);
    } finally {if (generation === state.generation) setBusy(false);}
}

function inferAttachment(name) {
    if (!name.startsWith('Pos_')) return null;
    const rest = name.slice(4);
    const candidates = ['Pts_' + rest, 'Pts_' + rest.replace(/_\d+$/, '')];
    for (const candidate of candidates) {
        const matches = state.pack.layouts.filter(x => !x.error && normalize(x.name) === normalize(candidate));
        if (matches.length === 1) return matches[0];
    }
    return null;
}

function loadLayout() {
    pause(); state.frame = 0; state.poses.clear(); state.instances.clear();
    const layout = state.pack.layouts.find(x => x.name === $('layout').value);
    state.layout = layout; state.selected = null; state.hidden.clear(); state.issues = [];
    updateNavigation();
    state.nodes = []; state.root = []; state.rasters.clear();
    $('contentNotice').hidden = true; $('pictureLayouts').replaceChildren();
    if (layout.error) {
        $('error').hidden = false; $('error').textContent = layout.error;
        $('fileMeta').textContent = layout.name + ' · 无法读取';
        $('export').disabled = true; $('tree').replaceChildren();
        $('inspector').textContent = '该文件无法解析，请查看错误提示。';
        state.acts.clear(); state.initializedActs.clear(); animationControls(); render(); diagnostics(); return;
    }
    $('error').hidden = true;
    const create = (source, prefix, ancestors, depth = 0) => {
        const doc = source.document, local = new Map(), roots = [];
        for (const issue of doc.warnings) state.issues.push(source.name + ' / ' + issue);
        for (const pane of doc.panes) {
            const node = { ...pane, key: prefix + '/' + pane.id, instance:prefix, source, children: [], depth,
                materialData: pane.material === null ? null : doc.materials[pane.material] };
            const parent = local.get(pane.parent);
            node.depth = parent ? parent.depth + 1 : depth;
            node.parentNode = parent || null;
            if (parent) parent.children.push(node); else roots.push(node);
            local.set(pane.id, node); state.nodes.push(node);
        }
        // Insert inferred parts under their anchor, preserving authored draw order.
        for (const node of local.values()) {
            const custom = state.bindings.get(node.key);
            const match = custom !== undefined ? state.pack.layouts.find(x => x.name === custom && !x.error) :
                ($('assemble').checked ? inferAttachment(node.name) : null);
            if (!match) continue;
            if (ancestors.includes(match.name) || depth > 32) {
                state.issues.push(node.name + '：跳过循环子布局 ' + match.name); continue;
            }
            node.attachment = match.name; node.inferred = custom === undefined;
            const children = create(match, node.key + '@' + match.name, [...ancestors, match.name], node.depth + 1);
            for (const child of children) child.parentNode = node;
            node.children.push(...children);
        }
        return roots;
    };
    state.root = create(layout, layout.name, [layout.name]);
    for (const node of state.nodes) {
        if (!state.instances.has(node.instance)) state.instances.set(node.instance,
            {key:node.instance, name:node.source.name, anchor:node.parentNode?.name || '主布局'});
    }
    for (const key of state.acts.keys()) if (!state.instances.has(key)) state.acts.delete(key);
    for (const key of state.initializedActs) if (!state.instances.has(key)) state.initializedActs.delete(key);
    const {width, height} = layout.document.canvas;
    const attachments = state.nodes.filter(n => n.attachment);
    $('fileMeta').textContent = `${fmt(width)} × ${fmt(height)} · ${layout.document.panes.length} 个原始元素\n${state.images.size} 张现有 PNG · ${attachments.length} 个挂载部件`;
    $('fileMeta').style.whiteSpace = 'pre-line';
    $('empty').hidden = true; $('export').disabled = false;
    if (state.nodes.length && state.nodes.every(node => ['pan1','bnd1'].includes(node.type))) {
        $('contentNotice').hidden = false;
        $('contentMessage').textContent = `当前 ${state.nodes.length} 个元素仅用于定位或分组，没有图片；显示隐藏元素不会补出图片。可开启元素边框检查锚点，或选中锚点手动挂载。`;
        const pictures = state.pack.layouts.filter(item => !item.error && item.document.panes.some(pane => pane.type === 'pic1'));
        if (pictures.length) {
            const label = document.createElement('span'); label.textContent = '同组含图片布局（独立查看，不推断装配关系）：';
            $('pictureLayouts').append(label);
            for (const item of pictures) {
                const button = document.createElement('button'); button.textContent = item.name + '.bclyt';
                button.onclick = () => { $('layout').value = item.name; loadLayout(); };
                $('pictureLayouts').append(button);
            }
        }
    }
    $('inspector').innerHTML = '<p class="muted">点击画布或左侧元素，查看原始属性与贴图来源。</p>';
    animationControls(); tree(); render(); diagnostics();
}

function currentTexture(node) {
    const value = pose(node);
    return state.replacements.get(node.key) || value.animation_texture || textureName(value.materialData?.maps[0]?.texture || '');
}

function pose(node) {
    if (node.posed) return node;
    if (state.poses.has(node.key)) return state.poses.get(node.key);
    const act = state.acts.get(node.instance);
    const result = act ? applyAnimation(node, act.document, state.frame) : {...node, posed:true};
    state.poses.set(node.key, result);
    return result;
}

function availableActs(instance) {
    return (state.pack?.animations || []).filter(act=>!act.error && act.name.startsWith(instance.name+'_Tag_'));
}

function pause() {
    if (state.raf) cancelAnimationFrame(state.raf);
    state.raf = 0;
    state.playing = false; state.lastTick = 0;
    $('play').textContent = '播放';
}

function duration() {
    return Math.max(0, ...[...state.acts.values()].map(act=>act.document.sections.pai1.frame_size));
}

function animationControls(targetKey = $('animationTarget').value) {
    const instances = [...state.instances.values()].filter(instance=>availableActs(instance).length);
    $('animationTarget').replaceChildren(...instances.map(instance=>new Option(
        `${instance.name} · ${instance.anchor}`, instance.key)));
    if (instances.some(x=>x.key === targetKey)) $('animationTarget').value = targetKey;
    $('animationTarget').disabled = !instances.length;
    const instance = state.instances.get($('animationTarget').value), acts = instance ? availableActs(instance) : [];
    if(instance && acts.length && !state.initializedActs.has(instance.key)) {
        state.initializedActs.add(instance.key);
        state.acts.set(instance.key,acts[0]);
        pause();state.frame=0;state.poses.clear();
    }
    $('animationAct').replaceChildren(new Option('无动作（原布局）',''), ...acts.map(act=>{
        const pai=act.document.sections.pai1;
        const kind=hasTimeVariation(act.document) ? (pai.loop ? '循环动画' : '单次动画') : '静态状态';
        return new Option(`${act.name}.bclan · ${kind} · ${pai.frame_size} 帧`,act.name);
    }));
    const current = instance && state.acts.get(instance.key);
    $('animationAct').value = current?.name || '';
    $('animationAct').disabled = !acts.length;
    refreshTimeline();
}

function refreshTimeline() {
    const max = duration(), active = state.acts.size;
    $('frame').max = Math.max(1,max); $('frame').value = state.frame;
    $('frameLabel').textContent = `${fmt(state.frame)} / ${fmt(max)} 帧`;
    for (const id of ['play','stepBack','stepNext','frame','clearActs']) $(id).disabled = !active;
    const moving=[...state.acts.values()].some(act=>hasTimeVariation(act.document));
    $('play').textContent = state.playing ? '暂停' : '播放';
    $('play').title = !active ? '请先在“动作 .bclan”中选中一项，展开下拉框不会应用动作。' :
        !moving ? '静态状态已应用；播放只推进时间轴，切换动作可比较状态。' : '播放当前已应用的动态动作';
    const act = state.acts.get($('animationTarget').value);
    $('animationInfo').textContent = act ? `${describeAnimation(act.document)} · 同时应用 ${active} 个动作${hasTimeVariation(act.document) ? ' · 1× = 60 帧/秒' : ' · 播放仅推进时间轴；切换动作可对比状态。'}` :
        state.instances.size && !$('animationTarget').disabled ? `选择动作后显示效果；不同部件可同时使用不同动作。已应用 ${active} 个动作。` : '当前布局没有名称匹配的 BCLAN；未加载动画时显示原布局。';
}

function seek(frame) {
    pause(); state.frame = Math.max(0,Math.min(duration(),frame));
    state.poses.clear(); refreshTimeline(); render(); tree();
}

function tick(now) {
    state.raf = 0;
    if (!state.playing) return;
    const elapsed = state.lastTick ? Math.min(.1,(now-state.lastTick)/1000) : 0;
    state.lastTick = now;
    state.frame += elapsed*60*Number($('speed').value);
    const max = duration();
    if (state.frame > max) {
        if ($('loop').checked && max > 0) state.frame %= max;
        else {state.frame = max;pause();}
    }
    state.poses.clear(); refreshTimeline(); render();
    if (state.playing) state.raf = requestAnimationFrame(tick);
}

function tree() {
    const filter = $('filter').value.trim().toLowerCase();
    const fragment = document.createDocumentFragment();
    const visit = (node, parentDisplay) => {
        const display = paneDisplay(pose(node), parentDisplay, $('showHidden').checked, state.hidden.has(node.key));
        const match = node.name.toLowerCase().includes(filter) || node.source.name.toLowerCase().includes(filter);
        if (match) {
            const row = document.createElement('div'); row.className = 'tree-row';
            row.classList.toggle('selected', state.selected === node.key);
            row.classList.toggle('invisible', !display.visible || !display.alpha);
            if (!display.visible) row.title = '本元素或父级隐藏；可用“显示原始隐藏元素”检查，手动隐藏需点击圆点恢复。';
            row.setAttribute('role', 'treeitem'); row.setAttribute('aria-selected', String(state.selected === node.key));
            row.tabIndex = 0; row.dataset.key = node.key;
            row.style.paddingLeft = 6 + Math.min(node.depth, 12) * 10 + 'px';
            const eye = document.createElement('button'); eye.className = 'eye';
            eye.textContent = state.hidden.has(node.key) ? '○' : '●';
            eye.title = state.hidden.has(node.key) ? '恢复预览显示' : '在预览中隐藏';
            eye.setAttribute('aria-label', eye.title + ' ' + node.name);
            eye.onclick = event => {event.stopPropagation(); state.hidden.has(node.key) ? state.hidden.delete(node.key) : state.hidden.add(node.key); tree(); render(); diagnostics();};
            const name = document.createElement('span'); name.className = 'name'; name.textContent = node.name;
            const kind = document.createElement('span'); kind.className = 'kind'; kind.textContent = node.type;
            if (node.attachment) {name.classList.add('inferred'); row.title = `${node.inferred ? '按名称推断' : '手动挂载'}：${node.attachment}`;}
            row.append(eye, name, kind); row.onclick = () => select(node.key);
            row.onkeydown = event => {if (event.key === 'Enter' || event.key === ' ') {event.preventDefault(); select(node.key);}};
            fragment.append(row);
        }
        node.children.forEach(child => visit(child, display));
    };
    state.root.forEach(node => visit(node)); $('tree').replaceChildren(fragment);
}

function select(key) {
    state.selected = key;
    const node = state.nodes.find(n=>n.key===key), instance = node && state.instances.get(node.instance);
    if (instance && availableActs(instance).length) animationControls(instance.key);
    tree(); inspect(); render();
}

function inspect() {
    const node = state.nodes.find(n => n.key === state.selected); if (!node) return;
    const mat = node.materialData, texture = state.images.get(currentTexture(node));
    const values = [ ['布局', node.source.name], ['类型', node.type], ['父元素', node.parentNode?.name || '—'],
        ['位置 X / Y', `${fmt(node.x)} / ${fmt(node.y)}`], ['尺寸 W / H', `${fmt(node.width)} / ${fmt(node.height)}`],
        ['缩放 X / Y', `${fmt(node.scale_x)} / ${fmt(node.scale_y)}`], ['旋转 Z', fmt(node.rotation_z) + '°'],
        ['原点', `${['左','中','右'][node.origin_x]} / ${['上','中','下'][node.origin_y]}`],
        ['原始显隐', node.visible ? '显示' : '隐藏'], ['透明度', `${node.alpha} / 255`], ['继承 Alpha', node.inherit_alpha ? '向子元素传递' : '不传递'],
        ['材质', mat?.name || '—'], ['UV', node.type === 'pic1' ? node.uvs.map(p => p.map(fmt).join(',')).join(' · ') : '—'] ];
    let html = `<h2>${escape(node.name)}</h2><p class="subtitle">${escape(node.source.name)}.bclyt · 下列为原始属性</p><div id="livePose" class="notice"></div><dl>${values.map(([k,v])=>`<dt>${k}</dt><dd>${escape(v)}</dd>`).join('')}</dl>`;
    if (node.attachment) html += `<p class="notice">${node.inferred ? '名称匹配推断的子布局' : '手动挂载的子布局'}：${escape(node.attachment)}</p>`;
    if (node.type === 'pan1' || node.attachment) {
        html += '<label class="section-title" for="binding">挂载子布局（仅本次预览）</label><select id="binding"><option value="">不挂载</option>' + state.pack.layouts.filter(x => !x.error && x.name !== node.source.name).map(x => `<option ${node.attachment === x.name ? 'selected' : ''} value="${escape(x.name)}">${escape(x.name)}</option>`).join('') + '</select>';
    }
    if (mat?.maps.length) {
        html += `<div class="section-title">贴图 · ${escape(currentTexture(node))}</div>`;
        if (texture) html += `<img alt="${escape(texture.name)}" src="${escape(texture.url)}"><p class="path">${texture.image.naturalWidth} × ${texture.image.naturalHeight}<br>${escape(texture.path)}</p>`;
        else html += '<p class="notice">未找到已解码 PNG，不执行图片转换。</p>';
        html += '<label class="section-title" for="replacement">替换贴图（仅本次预览）</label><select id="replacement"><option value="">原始绑定</option>' + state.pack.textures.map(t => `<option value="${escape(t.name)}" ${state.replacements.get(node.key) === t.name ? 'selected' : ''}>${escape(t.name)}</option>`).join('') + '</select>';
    }
    $('inspector').innerHTML = html;
    if ($('binding')) $('binding').onchange = event => {const key = node.key; state.bindings.set(key, event.target.value); loadLayout(); select(key);};
    if ($('replacement')) $('replacement').onchange = event => {if (event.target.value) state.replacements.set(node.key, event.target.value); else state.replacements.delete(node.key); state.rasters.clear(); inspect(); render(); diagnostics();};
}

function triangle(ctx, image, src, dst, repeat) {
    const [p0,p1,p2] = src, [q0,q1,q2] = dst;
    const u1=p1[0]-p0[0],v1=p1[1]-p0[1],u2=p2[0]-p0[0],v2=p2[1]-p0[1];
    const det=u1*v2-u2*v1; if (Math.abs(det)<1e-9) return;
    const x1=q1[0]-q0[0],y1=q1[1]-q0[1],x2=q2[0]-q0[0],y2=q2[1]-q0[1];
    const a=(x1*v2-x2*v1)/det,b=(y1*v2-y2*v1)/det,c=(x2*u1-x1*u2)/det,d=(y2*u1-y1*u2)/det;
    ctx.save(); ctx.beginPath(); ctx.moveTo(...q0);ctx.lineTo(...q1);ctx.lineTo(...q2);ctx.closePath();ctx.clip();
    ctx.transform(a,b,c,d,q0[0]-a*p0[0]-c*p0[1],q0[1]-b*p0[0]-d*p0[1]);
    if (repeat) {ctx.fillStyle=ctx.createPattern(image,'repeat'); const xs=src.map(p=>p[0]),ys=src.map(p=>p[1]);ctx.fillRect(Math.min(...xs)-1,Math.min(...ys)-1,Math.max(...xs)-Math.min(...xs)+2,Math.max(...ys)-Math.min(...ys)+2);}
    else ctx.drawImage(image,0,0);
    ctx.restore();
}

function raster(node, image) {
    const key = JSON.stringify([node.source.name,node.id,currentTexture(node),node.uvs,node.colors,
        node.materialData.black,node.materialData.white,node.width,node.height]);
    if (state.rasters.has(key)) return state.rasters.get(key);
    const w=Math.max(1,Math.min(2048,Math.ceil(Math.abs(node.width)))),h=Math.max(1,Math.min(2048,Math.ceil(Math.abs(node.height))));
    const off=document.createElement('canvas');off.width=w;off.height=h;const ctx=off.getContext('2d',{willReadFrequently:true});ctx.imageSmoothingEnabled=false;
    const uv=node.uvs, full=JSON.stringify(uv)==='[[0,0],[1,0],[0,1],[1,1]]';
    if(full) ctx.drawImage(image,0,0,w,h);
    else {const src=uv.map(p=>[p[0]*image.naturalWidth,p[1]*image.naturalHeight]),dst=[[0,0],[w,0],[0,h],[w,h]],repeat=node.materialData.maps[0].wrap_s===1 || node.materialData.maps[0].wrap_t===1;
        triangle(ctx,image,[src[0],src[1],src[2]],[dst[0],dst[1],dst[2]],repeat);
        triangle(ctx,image,[src[2],src[1],src[3]],[dst[2],dst[1],dst[3]],repeat);}
    const mat=node.materialData, black=mat.black,white=mat.white;
    if (black.some(x=>x!==0) || white.some(x=>x!==255) || node.colors.some(c=>c.some(x=>x!==255))) {
        const pixels=ctx.getImageData(0,0,w,h),p=pixels.data;
        for(let y=0;y<h;y++)for(let x=0;x<w;x++)for(let c=0;c<4;c++){
            const tx=w>1?x/(w-1):0,ty=h>1?y/(h-1):0;
            const top=node.colors[0][c]*(1-tx)+node.colors[1][c]*tx,bottom=node.colors[2][c]*(1-tx)+node.colors[3][c]*tx;
            const tint=(top*(1-ty)+bottom*ty)/255,index=(y*w+x)*4+c;
            p[index]=Math.max(0,Math.min(255,(black[c]+p[index]/255*(white[c]-black[c]))*tint));
        }
        ctx.putImageData(pixels,0,0);
    }
    if (state.rasters.size >= 128) state.rasters.delete(state.rasters.keys().next().value);
    state.rasters.set(key,off);return off;
}

function render(overlays=true) {
    const canvas=$('canvas'),doc=state.layout?.document;
    const width=doc?.canvas.width || 320,height=doc?.canvas.height || 240;
    const factor=Math.min(devicePixelRatio || 1,2)*state.zoom;
    canvas.width=Math.ceil(width*factor); canvas.height=Math.ceil(height*factor);
    canvas.style.width=width*state.zoom+'px';canvas.style.height=height*state.zoom+'px';
    const ctx=canvas.getContext('2d');ctx.imageSmoothingEnabled=false;state.drawables=[];
    const background=$('background').value;
    if(background!=='checker'){ctx.fillStyle=background;ctx.fillRect(0,0,canvas.width,canvas.height);}
    $('stage').style.background=background==='checker'?'repeating-conic-gradient(#e0e5e8 0% 25%,#f8fafb 0% 50%) 0 / 16px 16px':background;
    ctx.setTransform(factor,0,0,factor,width*factor/2,height*factor/2);
    let pictureCount=0,hiddenPictures=0;
    const visit=(authored,parentDisplay)=>{
        const node=pose(authored);
        ctx.save();ctx.translate(node.x,-node.y);ctx.rotate(-node.rotation_z*Math.PI/180);ctx.scale(node.scale_x,node.scale_y);
        const display=paneDisplay(node,parentDisplay,$('showHidden').checked,state.hidden.has(node.key));
        const {visible,alpha}=display;
        if(node.type==='pic1'){pictureCount++;if(!visible)hiddenPictures++;}
        const left=-node.width*node.origin_x/2,top=-node.height*node.origin_y/2;
        const image=state.images.get(currentTexture(node));
        if(visible && alpha>0 && node.type==='pic1' && image && node.width>0 && node.height>0){ctx.globalAlpha=alpha;ctx.drawImage(raster(node,image.image),left,top,node.width,node.height);}
        const painted=visible&&alpha>0&&(node.type==='pic1'||['txt1','wnd1','prt1'].includes(node.type));
        if(visible)state.drawables.push({node,matrix:ctx.getTransform(),left,top,painted});
        if(overlays&&visible&&(state.selected===node.key||$('bounds').checked||(node.type==='pic1'&&!image))){
            ctx.globalAlpha=1;ctx.lineWidth=1/(factor*Math.max(Math.abs(node.scale_x),.01));ctx.strokeStyle=state.selected===node.key?'#008d78':node.type==='pic1'&&!image?'#c55243':'#74949c';
            ctx.setLineDash(state.selected===node.key?[]:[3/factor,3/factor]);ctx.strokeRect(left,top,node.width,node.height);
        }
        for(const child of node.children)visit(child,display);
        ctx.restore();
    };
    state.root.forEach(n=>visit(n));
    const allHidden=pictureCount>0&&hiddenPictures===pictureCount;
    $('visibilityNotice').hidden=!doc||(!$('showHidden').checked&&!allHidden);
    $('visibilityMessage').textContent=$('showHidden').checked ?
        '检查模式：已忽略布局和动画的显隐，保留透明度与手动隐藏；此画面不代表原游戏的实际显示状态。' :
        `当前 ${pictureCount} 个图片元素全部被自身或父级隐藏，并非没有元素。可显示原始隐藏元素检查；手动隐藏的元素需点击树中圆点恢复。`;
    $('revealHidden').hidden=$('showHidden').checked||!allHidden;
    const selected = state.nodes.find(n=>n.key===state.selected);
    if ($('livePose')) {
        const current = selected && pose(selected);
        $('livePose').textContent = current && state.acts.has(selected.instance) ?
            `当前帧 ${fmt(state.frame)}：X ${fmt(current.x)} / Y ${fmt(current.y)} / Alpha ${fmt(current.alpha)} / ${currentTexture(current)}` : '未应用动作，显示原布局状态。';
    }
    $('status').textContent=doc?`${state.layout.name}.bclyt · ${fmt(width)} × ${fmt(height)} · ${Math.round(state.zoom*100)}%`:'选择一个可读取的布局';
}

function diagnostics(){
    const issues=new Set(state.issues),missing=new Set();
    for(const node of state.nodes){if(node.type==='pic1'&&node.materialData?.maps.length&&!state.images.has(currentTexture(node)))missing.add(currentTexture(node));
        if(node.materialData?.maps.some(m=>m.wrap_s===2||m.wrap_t===2))issues.add('镜像纹理环绕尚未模拟');}
    for(const name of missing)issues.add('缺少 PNG：'+name);
    for (const act of state.pack?.animations || []) if (act.error) issues.add(act.name+'：'+act.error);
    for (const act of state.acts.values()) {
        for (const issue of animationWarnings(act.document)) issues.add(act.name+' / '+issue);
        for (const entry of act.document.sections.pai1.entries || []) for (const tag of entry.tags || []) {
            if (tag.tag === 'CLTP') for (const channel of tag.entries || []) for (const key of channel.keyframes || []) {
                const texture = act.document.sections.pai1.textures[Math.trunc(key.value)];
                if (texture && !state.images.has(textureName(texture))) issues.add('动画缺少 PNG：'+textureName(texture));
            }
        }
    }
    const inferred=state.nodes.filter(n=>n.inferred).length;
    if(inferred)issues.add(`${inferred} 个子布局按 Pos_ / Pts_ 名称推断挂载，不是从游戏代码读取的装配关系。`);
    if(state.layout?.document&&!state.nodes.some(n=>n.type==='pic1'))issues.add('此文件只有定位或分组元素；可开启按名称挂载，或选中锚点手动指定子布局。');
    issues.add('图片仅从现有 timg/*.png 及对应 converted 目录读取，不自动解码 BCLIM。');
    if (state.pack?.local) issues.add('目录选择模式使用所选目录中的 PNG；路径模式可选择项目 converted 优先。');
    issues.add('材质按第一层贴图、UV、顶点色与黑白色近似呈现；完整 TEV、纹理矩阵和字体尚未模拟。');
    $('warnings').replaceChildren(...[...issues].map(message=>{const li=document.createElement('li');li.textContent=message;return li;}));
    $('diagnosticTitle').textContent=`资源与显示说明 · ${missing.size} 张缺失 PNG${inferred?' · 含推断挂载':''}`;
}

function setZoom(zoom){state.zoom=Math.max(.25,Math.min(8,zoom));const select=$('zoom');let option=[...select.options].find(o=>Number(o.value)===state.zoom);if(!option){option=new Option(Math.round(state.zoom*100)+'%',state.zoom);select.add(option);}select.value=String(state.zoom);render();}
$('openForm').onsubmit=event=>{event.preventDefault();openPackage($('path').value);};
$('resourceGroup').onchange=event=>openResourceGroup(event.target.value);
$('prevGroup').onclick=()=>stepResourceGroup(-1);$('nextGroup').onclick=()=>stepResourceGroup(1);
$('prevLayout').onclick=()=>stepLayout(-1);$('nextLayout').onclick=()=>stepLayout(1);
$('resourceSearch').oninput=()=>{clearTimeout(resourceTimer);resourceTimer=setTimeout(renderResourceGroups,100);};
$('resourceSearch').onkeydown=event=>{if(event.key==='Enter'){event.preventDefault();clearTimeout(resourceTimer);renderResourceGroups();const matches=filteredGroups();if(matches.length===1)openResourceGroup(matches[0].id);else $('resourceGroup').focus();}};
$('rescan').onclick=()=>scanResources(true);
$('chooseDirectory').onclick=()=>{$('openFeedback').textContent='请选择含有 blyt / timg / anim 的资源目录…';$('directoryInput').value='';$('directoryInput').click();};
$('directoryInput').onchange=event=>openDirectory(event.target.files);
$('directoryInput').oncancel=()=>{$('openFeedback').textContent='已取消目录选择；保留当前预览。';};
$('textureSource').onchange=()=>openPackage($('path').value);
$('layout').onchange=()=>loadLayout(); $('assemble').onchange=()=>loadLayout();
$('filter').oninput=()=>{clearTimeout(treeTimer);treeTimer=setTimeout(tree,80);};
$('bounds').onchange=()=>render(); $('background').onchange=()=>render();
$('showHidden').onchange=()=>{tree();render();};
$('revealHidden').onclick=()=>{$('showHidden').checked=true;tree();render();};
$('zoom').onchange=()=>setZoom(Number($('zoom').value));
$('minus').onclick=()=>setZoom(state.zoom/1.25);$('plus').onclick=()=>setZoom(state.zoom*1.25);
$('fit').onclick=()=>{if(!state.layout?.document)return;const {width,height}=state.layout.document.canvas;const view=$('viewport');setZoom(Math.min((view.clientWidth-72)/width,(view.clientHeight-72)/height));};
$('reset').onclick=()=>{state.bindings.clear();state.replacements.clear();state.hidden.clear();state.acts.clear();state.initializedActs.clear();$('filter').value='';$('showHidden').checked=false;loadLayout();};
$('animationTarget').onchange=()=>{animationControls();render();tree();diagnostics();if(state.selected)inspect();};
$('animationAct').onchange=event=>{
    const instance=$('animationTarget').value,act=(state.pack.animations || []).find(a=>a.name===event.target.value&&!a.error);
    state.initializedActs.add(instance);
    if(act)state.acts.set(instance,act);else state.acts.delete(instance);
    seek(0); if(state.selected)inspect(); diagnostics(); render();
};
$('clearActs').onclick=()=>{state.acts.clear();seek(0);animationControls();if(state.selected)inspect();diagnostics();render();};
$('frame').oninput=event=>seek(Number(event.target.value));
$('stepBack').onclick=()=>seek(state.frame-1);$('stepNext').onclick=()=>seek(state.frame+1);
$('play').onclick=()=>{
    if(!state.acts.size)return;
    if(state.playing){pause();return;}
    if(state.frame>=duration())state.frame=0;
    state.playing=true;state.lastTick=0;$('play').textContent='暂停';state.raf=requestAnimationFrame(tick);
};
document.addEventListener('visibilitychange',()=>{if(document.hidden)pause();});
document.addEventListener('keydown',event=>{
    if(event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || event.isComposing)return;
    if(event.target instanceof Element && event.target.closest('input,textarea,select,[contenteditable]:not([contenteditable="false"]),[role="textbox"]'))return;
    const actions={ArrowUp:()=>stepLayout(-1),ArrowDown:()=>stepLayout(1),ArrowLeft:()=>stepResourceGroup(-1),ArrowRight:()=>stepResourceGroup(1)};
    if(actions[event.key]){event.preventDefault();actions[event.key]();}
});
$('canvas').onclick=event=>{
    const canvas=$('canvas'),rect=canvas.getBoundingClientRect(),point=new DOMPoint((event.clientX-rect.left)*canvas.width/rect.width,(event.clientY-rect.top)*canvas.height/rect.height);
    const hits=state.drawables.filter(item=>{try{const p=point.matrixTransform(item.matrix.inverse());return p.x>=item.left&&p.x<=item.left+item.node.width&&p.y>=item.top&&p.y<=item.top+item.node.height;}catch{return false;}});
    const hit=[...hits].reverse().find(x=>x.painted)||hits.at(-1);if(hit)select(hit.node.key);
};
$('canvas').onmousemove=event=>{if(!state.layout?.document)return;const rect=$('canvas').getBoundingClientRect(),doc=state.layout.document;const x=(event.clientX-rect.left)/rect.width*doc.canvas.width-doc.canvas.width/2,y=doc.canvas.height/2-(event.clientY-rect.top)/rect.height*doc.canvas.height;$('coordinates').textContent=`X ${fmt(x)} · Y ${fmt(y)}`;};
$('canvas').onmouseleave=()=>{$('coordinates').textContent='';};
$('export').onclick=()=>{render(false);const link=document.createElement('a');link.download=state.layout.name+'.png';link.href=$('canvas').toDataURL('image/png');link.click();render();};
async function start() {
    const catalog=await scanResources();
    const requested=new URLSearchParams(location.search).get('path');
    if(requested){$('manualOpen').open=true;await openPackage(requested);return;}
    if(catalog && !catalog.initial_exists && catalog.groups.length)await openPackage(catalog.groups[0].load_path);
    else await openPackage();
}
start();
