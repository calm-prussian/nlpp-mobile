const $ = id => document.getElementById(id);
const states = {pending:'待审核',approved:'已通过',revise:'需调整',excluded:'不适用于 AI'};
let data, kind='face', girl=0, current='face:1', page=0, filtered=[], videos=[], refreshTimer, mediaGeneration=0;
const pageSize=60;
const autoplayPreference='loveplus-review-autoplay';
$('autoplay').checked=localStorage.getItem(autoplayPreference)!=='off';
const decision=(entry,actor=girl)=>data.review.entries[`${entry.id}/girl:${actor}`]||{state:'pending',label:'',note:''};
const draft=entry=>entry.drafts[girl];
const selected=()=>data.entries.find(entry=>entry.id===current);
function toast(message){$('toast').textContent=message;$('toast').style.display='block';clearTimeout(refreshTimer);refreshTimer=setTimeout(()=>$('toast').style.display='none',3500);}
async function json(url,options){const response=await fetch(url,options);const result=await response.json();if(!response.ok)throw new Error(result.error||'请求失败');return result;}
function matches(entry){
 if(entry.kind!==kind)return false;
 const review=decision(entry), proposed=draft(entry),state=$('state').value,confidence=$('confidence').value;
 if(state!=='all'&&review.state!==state)return false;
 if(confidence==='uncertain'&&!proposed.uncertainty)return false;
 if(confidence==='video'&&!/视频辅助/.test(proposed.confidence))return false;
 if(confidence==='visual'&&!/视觉|已知|画面对照|关键帧复核/.test(proposed.confidence))return false;
 if(confidence==='analysis'&&!/分析/.test(proposed.confidence))return false;
 if(confidence==='waiting'&&!/采集|等待/.test(proposed.confidence))return false;
 const query=$('search').value.trim().toLowerCase();
 if(!query)return true;
 const binding=entry.bindings.find(value=>value.girl===girl&&value.variant===0);
 const motion=entry.kind==='motion'?data.motions[binding.motion]:null;
 return [entry.id,entry.selector,'0x'+entry.selector.toString(16),review.label,proposed.label,proposed.aiExpression?.description,proposed.aiExpression?.useWhen,...(proposed.tags||[]),...(motion?.phases||[]).map(value=>value.name)].join(' ').toLowerCase().includes(query);
}
function counts(){const approved=Object.values(data.review.entries).filter(value=>value.state==='approved').length;$('reviewCount').textContent=approved;$('reviewBar').style.width=100*approved/(data.entries.length*3)+'%';}
function renderList(){
 filtered=data.entries.filter(matches);page=Math.max(0,Math.min(page,Math.ceil(filtered.length/pageSize)-1));
 $('listCount').textContent=`${filtered.length} 条${$('search').value?'匹配结果':''}`;$('page').textContent=`${page+1} / ${Math.max(1,Math.ceil(filtered.length/pageSize))}`;
 $('prevPage').disabled=page===0;$('nextPage').disabled=(page+1)*pageSize>=filtered.length;
 $('list').replaceChildren();
 for(const entry of filtered.slice(page*pageSize,(page+1)*pageSize)){
  const review=decision(entry),proposed=draft(entry),button=document.createElement('button');button.className='entry'+(entry.id===current?' selected':'');button.dataset.id=entry.id;
  const number=document.createElement('span');number.className='entry-number';number.textContent=String(entry.selector).padStart(entry.kind==='face'?2:4,'0');
  const copy=document.createElement('span');copy.className='entry-copy';const name=document.createElement('span');name.className='entry-name';name.textContent=review.label||proposed.label;
  const sub=document.createElement('span');sub.className='entry-sub';sub.textContent=states[review.state]+' · '+proposed.confidence+(proposed.uncertainty?' · 待确认':'');copy.append(name,sub);
  const state=document.createElement('span');state.className='state-dot '+review.state;button.append(number,copy,state);button.addEventListener('click',()=>choose(entry.id));$('list').append(button);
 }
 if(!filtered.length){const empty=document.createElement('p');empty.className='empty-media';empty.textContent='没有符合条件的条目';$('list').append(empty);}
 counts();
}
async function choose(id){current=id;renderList();renderDetail();await renderMedia();}
function renderDetail(){
 const entry=selected(),proposed=draft(entry),review=decision(entry);if(!entry)return;
 renderContext(entry.id);
 renderFaceGuide(entry, proposed.aiExpression);
 $('entryId').textContent=(entry.kind==='face'?'EXPRESSION':'MOTION')+' / '+String(entry.selector).padStart(4,'0')+' · 0x'+entry.selector.toString(16);
 $('entryTitle').textContent=review.label||proposed.label;$('draftLabel').textContent=proposed.label;$('confidenceBadge').textContent=proposed.confidence+(proposed.uncertainty?' · 待确认':'');$('basis').textContent=[proposed.basis,proposed.uncertainty].filter(Boolean).join(' ');$('confidenceBadge').classList.toggle('uncertain',Boolean(proposed.uncertainty));
 $('tags').replaceChildren();for(const value of proposed.tags||[]){const tag=document.createElement('span');tag.textContent=value;$('tags').append(tag);}
 $('label').value=review.label||proposed.label;$('note').value=review.note||'';$('decisionState').textContent=data.girls[girl]+' · 审核状态：'+states[review.state];$('reviewGirl').textContent='初步标注 · '+data.girls[girl];
 $('scope').textContent=data.previewScope+' 初步标注全部属于建议，不等于已人工通过。';
 const bindings=entry.bindings.filter(value=>value.girl===girl);
 $('metadata').textContent=JSON.stringify(entry.kind==='face'?{selector:entry.selector,...entry.original,bindings}:{selector:entry.selector,bindings,motion:data.motions[bindings[0].motion]},null,2);
 $('girls').replaceChildren();for(let i=0;i<3;i++){const button=document.createElement('button');button.textContent=data.girls[i];button.className=i===girl?'active':'';button.addEventListener('click',()=>{girl=i;renderList();renderDetail();renderMedia();});$('girls').append(button);}
}
function renderFaceGuide(entry, guide) {
 const panel = $('faceGuide');
 panel.hidden = !guide;
 if (!guide) return;
 $('faceDescription').textContent = guide.description;
 $('faceUse').textContent = guide.useWhen;
 $('faceBoundary').textContent = guide.selectionBoundary;
 $('faceReading').textContent = guide.sceneReading;
 $('faceReading').title = guide.sceneReadingRef ? scriptAddress(guide.sceneReadingRef) : '';
 const group = $('faceGroup');
 group.hidden = guide.canonicalSelector === entry.selector;
 group.textContent = group.hidden ? '' : `同组面部预设，共用 ${guide.canonicalSelector} 号的选用说明。`;
}
const scriptAddress = site => `${site.script}.sbin2 · 对象 ${site.object} · 0x${site.offset.toString(16)}`;
async function renderContext(id) {
 const source = $('contextSource'), lines = $('contextLines');
 source.textContent = '正在查找中文对白…';
 lines.replaceChildren();
 try {
  const context = await json('/api/context?entry=' + encodeURIComponent(id));
  if (current !== id) return;
  if (context.match === 'unavailable') {
   source.textContent = '本机尚无匹配的剧情上下文索引。';
   return;
  }
  if (context.match === 'not_located') {
   source.textContent = '在正式脚本中暂未定位到这个编号的调用。';
   return;
  }
  const address = `${scriptAddress(context)} · ${context.name}(${context.selector})`;
  const evidence = {
   direct: '直接调用',
   resolved: '脚本变量追溯',
   object_reference: '同一脚本对象的参考对白，尚未确认在调用的同一分支',
   body_alias: `身体动画别名 ${context.selector}，三女基准模型使用相同身体动画`,
   no_dialogue: '找到直接调用，调用附近暂未定位到中文对白',
  };
  source.textContent = `${evidence[context.match]}｜${address}`;
  source.title = context.dialogueSource || '';
  for (const line of context.lines || []) {
   const row = document.createElement('li');
   const phase = document.createElement('span');
   phase.className = 'context-phase';
   phase.textContent = {before:'调用前', after:'调用后', reference:'参考'}[line.side];
   const dialogue = document.createElement('div');
   const speaker = /^○+$/.test(line.speaker) ? '玩家' : line.speaker;
   dialogue.textContent = speaker ? `${speaker}：${line.text}` : line.text;
   row.title = `DBIN2 记录 ${line.record} · 0x${line.offset.toString(16)}`;
   row.append(phase, dialogue);
   lines.append(row);
  }
 } catch {
  if (current === id) source.textContent = '暂时无法读取本机中文剧情资料。';
 }
}

async function renderMedia(){
 const generation=++mediaGeneration,id=current,entry=selected();videos.forEach(video=>video.pause());videos=[];$('approve').disabled=true;updatePlayback();
 const compare=$('compare').checked;$('previews').classList.toggle('single',!compare);$('previews').replaceChildren();
 const target=compare?[0,1,2]:[girl];let ready=0,selectedReady=false;
 for(const actor of target){
  const panel=document.createElement('article');panel.className='preview-panel';const heading=document.createElement('h4');heading.textContent=data.girls[actor];const tag=document.createElement('small');tag.textContent=entry.kind==='face'?'面部近景':'身体动画';heading.append(tag);
  const media=document.createElement('div');media.className='media';const empty=document.createElement('div');empty.className='empty-media';const symbol=document.createElement('b');symbol.textContent='＋';const message=document.createElement('span');message.textContent='正在读取预览…';empty.append(symbol,message);media.append(empty);
  const previewLabel=document.createElement('p');previewLabel.className='preview-label';
  const originalDraft=entry.drafts[actor], humanReview=decision(entry,actor);
  previewLabel.textContent=(humanReview.label||originalDraft.label)+(originalDraft.uncertainty?' · 待确认':'');
  const footer=document.createElement('footer');footer.textContent='';panel.append(heading,media,previewLabel,footer);$('previews').append(panel);
  const binding=entry.bindings.find(value=>value.girl===actor&&value.variant===0);
  try{
   const metadata=await json('/media/'+binding.media+'.json');if(generation!==mediaGeneration)return;
   if(metadata.sourceId!==data.sourceId){message.textContent='资源版本已变化，等待重新采集';continue;}
   if((metadata.captureVersion||0)<data.minimumCaptureVersion){message.textContent='旧预览已停用，正在重建';footer.textContent='旧采集未正确刷新蒙皮，请勿据此审核';continue;}
   if(metadata.status!=='ready'){message.textContent=metadata.reason||'本条预览生成失败';footer.textContent='未把失败条目视为可用表现';continue;}
   ready++;if(actor===girl)selectedReady=true;
   if(metadata.video){const video=document.createElement('video');video.controls=true;video.tabIndex=0;video.muted=true;video.loop=true;video.playsInline=true;video.preload='metadata';video.src='/media/'+metadata.video+'?capture='+metadata.captureVersion;video.poster=metadata.poster?'/media/'+metadata.poster+'?capture='+metadata.captureVersion:'';video.playbackRate=Number($('speed').value);video.setAttribute('aria-label',data.girls[actor]+' '+previewLabel.textContent);
    const stage=document.createElement('span');stage.className='play-stage';let hasStarted=false;
    const updateStage=()=>{let phase=0;for(let n=0;n<(metadata.phaseStarts||[]).length;n++)if(video.currentTime>=metadata.phaseStarts[n])phase=n;
     stage.textContent=entry.kind==='face'?(entry.selector===0?'普通基准 · 保留眨眼':!hasStarted?'目标态封面 · 播放看切换':phase===1?'目标表情':'普通（对照）'):`原动作阶段 ${phase+1} / ${metadata.phases}`;};
    for(const event of ['play','seeking'])video.addEventListener(event,()=>{hasStarted=true;updateStage();});
    for(const event of ['play','pause','ended'])video.addEventListener(event,updatePlayback);
    video.addEventListener('timeupdate',updateStage);updateStage();media.replaceChildren(video,stage);videos.push(video);}
   else if(metadata.poster){const image=document.createElement('img');image.src='/media/'+metadata.poster;image.alt=data.girls[actor]+' '+draft(entry).label;media.replaceChildren(image);}
   else{message.textContent='预览记录没有媒体';}
   footer.textContent=`${metadata.duration?.toFixed(2)||'—'} 秒 · ${metadata.phases||1} 段${metadata.note?' · '+metadata.note:''}`;
  }catch(error){if(generation!==mediaGeneration)return;message.textContent='预览尚未生成';footer.textContent='采集完成后点击“刷新预览”';}
 }
 if(generation===mediaGeneration){$('mediaStatus').textContent=`${ready} / ${target.length} 个预览就绪`;$('approve').disabled=!selectedReady;updatePlayback();if($('autoplay').checked)startPreviews(false);}
}
function next(delta=1){const index=filtered.findIndex(entry=>entry.id===current),entry=filtered[index+delta];if(!entry)return;page=Math.floor((index+delta)/pageSize);choose(entry.id);$('list').querySelector('.selected')?.scrollIntoView({block:'nearest'});}
async function save(state,advance=false){
 const entry=selected();if(!entry)return;
 try{data.review=await json('/api/review',{method:'POST',headers:{'Content-Type':'application/json','X-LovePlus-Review':'1'},body:JSON.stringify({sourceId:data.sourceId,revision:data.review.revision,changes:[{id:entry.id,girl,state:state||decision(entry).state,label:$('label').value,note:$('note').value}]})});
 $('saveStatus').textContent='已保存至本机 · '+new Date().toLocaleTimeString();toast('已保存：'+states[state||decision(entry).state]);
 const old=filtered.findIndex(value=>value.id===entry.id);renderList();
 if(advance){const nextEntry=filtered.find(value=>value.id===entry.id)?filtered[filtered.findIndex(value=>value.id===entry.id)+1]:filtered[Math.min(old,filtered.length-1)];if(nextEntry){choose(nextEntry.id);return;}}
 renderDetail();
 }catch(error){toast(error.message);}
}
async function status(){try{const value=await json('/api/status');$('captureStatus').textContent=`预览采集：表情 ${value.face}/${value.expectedFace}，身体动画 ${value.motion}/${value.expectedMotion}${value.failed?'，失败 '+value.failed:''}。${value.capture.message||''}`;}catch(error){$('captureStatus').textContent='本地服务暂时不可用，已加载的预览仍可查看。';}}
$('state').addEventListener('change',()=>{page=0;renderList();});$('confidence').addEventListener('change',()=>{page=0;renderList();});$('search').addEventListener('input',()=>{page=0;renderList();});
document.querySelectorAll('[data-kind]').forEach(button=>button.addEventListener('click',()=>{kind=button.dataset.kind;page=0;document.querySelectorAll('[data-kind]').forEach(value=>value.classList.toggle('active',value===button));current=data.entries.find(entry=>entry.kind===kind&&entry.selector===(kind==='face'?1:594)).id;renderList();renderDetail();renderMedia();}));
$('prevPage').addEventListener('click',()=>{page--;renderList();});$('nextPage').addEventListener('click',()=>{page++;renderList();});$('compare').addEventListener('change',renderMedia);$('reloadMedia').addEventListener('click',async()=>{const review=data.review;data=await json('/api/catalog');data.review=review;renderList();renderDetail();await renderMedia();status();});
$('speed').addEventListener('change',()=>videos.forEach(video=>video.playbackRate=Number($('speed').value)));
function updatePlayback(){
 const playing=videos.some(video=>!video.paused);
 $('playAll').textContent=playing?'Ⅱ 暂停全部':'▶ 同步播放';
 $('playAll').disabled=!videos.length;
}
function startPreviews(manual){
 const generation=mediaGeneration;
 for(const video of videos){
  video.currentTime=0;
  video.play().catch(error=>{
   if(manual&&generation===mediaGeneration&&error.name!=='AbortError')toast('点击视频上的播放按钮开始预览');
  });
 }
 updatePlayback();
}
$('autoplay').addEventListener('change',()=>{
 const enabled=$('autoplay').checked;
 localStorage.setItem(autoplayPreference,enabled?'on':'off');
 if(enabled&&videos.length&&videos.every(video=>video.paused))startPreviews(false);
});
$('playAll').addEventListener('click',()=>{
 if(videos.some(video=>!video.paused))videos.forEach(video=>video.pause());
 else startPreviews(true);
 updatePlayback();
});
$('approve').addEventListener('click',()=>save('approved',true));$('revise').addEventListener('click',()=>save('revise'));$('exclude').addEventListener('click',()=>save('excluded'));$('save').addEventListener('click',()=>save());$('reset').addEventListener('click',()=>save('pending'));
$('export').addEventListener('click',async()=>{try{const review=await json('/api/review');const result={...review,minimumCaptureVersion:data.minimumCaptureVersion,scope:data.previewScope,faceSelectionRule:data.faceSelectionRule,entries:data.entries.map(entry=>({id:entry.id,selector:entry.selector,kind:entry.kind,drafts:entry.drafts,reviews:[0,1,2].map(actor=>review.entries[`${entry.id}/girl:${actor}`]||null)}))};const url=URL.createObjectURL(new Blob([JSON.stringify(result,null,2)],{type:'application/json'}));const anchor=document.createElement('a');anchor.href=url;anchor.download='loveplus-performance-review-'+new Date().toISOString().slice(0,10)+'.json';anchor.click();setTimeout(()=>URL.revokeObjectURL(url),1000);}catch(error){toast(error.message);}});
document.addEventListener('keydown',event=>{if(/INPUT|TEXTAREA|SELECT|VIDEO/.test(event.target.tagName)||event.ctrlKey||event.metaKey||event.altKey)return;if(event.key==='ArrowDown'||event.key==='ArrowRight'){event.preventDefault();next();}if(event.key==='ArrowUp'||event.key==='ArrowLeft'){event.preventDefault();next(-1);}if(event.code==='Space'){event.preventDefault();$('playAll').click();}if(event.key.toLowerCase()==='a')save('approved',true);if(event.key.toLowerCase()==='r')save('revise');});
try{data=await json('/api/catalog');renderList();renderDetail();await renderMedia();await status();setInterval(status,10000);}catch(error){$('entryTitle').textContent='无法读取资源目录';$('basis').textContent=error.message;}
