(() => {
  const $ = (id) => document.getElementById(id);

  const state = {
    bootstrap: null,
    items: [],
    filtered: [],
    selectedId: null,
    detail: null,
    viewMode: 'slider',
    sliderPos: 50,
    overlayOpacity: 55,
    showBounds: false,
    cacheBust: Date.now(),
    batchPollTimer: null,
  };

  async function api(url, opts = {}) {
    const res = await fetch(url, {
      headers: { 'Content-Type': 'application/json' },
      ...opts,
    });
    const data = await res.json();
    if (!res.ok) throw new Error(data.error || `HTTP ${res.status}`);
    return data;
  }

  function statusLabel(st) {
    return {
      approved: ['已通过', 'pill-approved'],
      rejected: ['需重绘', 'pill-rejected'],
      generated: ['待审阅', 'pill-generated'],
      pending: ['未生成', 'pill-pending'],
    }[st] || [st, 'pill-pending'];
  }

  function updateRejectedCount() {
    const cnt = state.items.filter((it) => it.status === 'rejected' && it.hasInput).length;
    $('rejected-count').textContent = String(cnt);
    $('btn-batch-rejected').disabled = cnt === 0 || Boolean(state.bootstrap?.batch?.running);
  }

  function populateModels() {
    for (const selId of ['model-select', 'batch-model']) {
      const sel = $(selId);
      if (!sel) continue;
      sel.innerHTML = '';
      const defaultModel = state.bootstrap.defaultModel;
      const seen = new Set();
      for (const p of state.bootstrap.providers) {
        const grp = document.createElement('optgroup');
        grp.label = `${p.displayName} ${state.bootstrap.envReady[p.id] ? '✓' : '(未配 Key)'}`;
        for (const m of p.defaultModels) {
          const val = `${p.id}:${m}`;
          seen.add(val);
          const opt = document.createElement('option');
          opt.value = val;
          opt.textContent = val;
          grp.appendChild(opt);
        }
        sel.appendChild(grp);
      }
      if (defaultModel && !seen.has(defaultModel)) {
        const opt = document.createElement('option');
        opt.value = defaultModel;
        opt.textContent = defaultModel;
        sel.insertBefore(opt, sel.firstChild);
      }
      sel.value = defaultModel;
    }
    updateEnvDot();
  }

  function updateEnvDot() {
    const val = $('model-select').value || '';
    const providerKey = val.split(':')[0];
    const ready = Boolean(state.bootstrap?.envReady?.[providerKey]);
    const dot = $('env-dot');
    dot.className = `env-dot ${ready ? 'ready' : 'missing'}`;
    dot.title = ready ? `${providerKey} API Key 已就绪` : `${providerKey} 未配置 API Key（请编辑 .env）`;
  }

  function populateSubcategories() {
    const cat = $('filter-category').value;
    const subSel = $('filter-sub');
    const prev = subSel.value;
    const subs = [...new Set(
      state.items
        .filter((it) => cat === 'all' || it.category === cat)
        .map((it) => it.subcategory)
    )].sort();
    subSel.innerHTML = '<option value="all">全部子目录</option>';
    for (const s of subs) {
      const opt = document.createElement('option');
      opt.value = s;
      opt.textContent = s;
      subSel.appendChild(opt);
    }
    if (subs.includes(prev)) subSel.value = prev;
  }

  function applyFilters() {
    const cat = $('filter-category').value;
    const st = $('filter-status').value;
    const sub = $('filter-sub').value;
    const q = $('filter-search').value.trim().toLowerCase();

    state.filtered = state.items.filter((it) => {
      if (cat !== 'all' && it.category !== cat) return false;
      if (sub !== 'all' && it.subcategory !== sub) return false;
      if (st === 'input_only' && !it.hasInput) return false;
      if (st === 'generated' && it.status !== 'generated') return false;
      if (st === 'approved' && it.status !== 'approved') return false;
      if (st === 'rejected' && it.status !== 'rejected') return false;
      if (st === 'pending' && (it.hasOutput || !it.hasInput)) return false;
      if (st === 'invalid' && it.lastValidationOk !== false) return false;
      if (q && !`${it.targetPath} ${it.sourcePath} ${it.targetName}`.toLowerCase().includes(q)) return false;
      return true;
    });

    const inCount = state.items.filter((it) => it.hasInput).length;
    const outCount = state.items.filter((it) => it.hasOutput).length;
    $('rail-stats').textContent = `显示 ${state.filtered.length} 项（input ${inCount} / output ${outCount} / 总规格 ${state.items.length}）`;
    renderAssetList();
    updateRejectedCount();

    if (state.filtered.length > 0 && !state.filtered.some((it) => it.id === state.selectedId)) {
      selectAsset(state.filtered[0].id);
    }
  }

  function renderAssetList() {
    const list = $('asset-list');
    list.innerHTML = '';
    // Render up to 600 items directly for smooth DOM speed; search narrows instantly
    const slice = state.filtered.slice(0, 600);
    const frag = document.createDocumentFragment();
    for (const it of slice) {
      const row = document.createElement('div');
      row.className = `asset-row${it.id === state.selectedId ? ' active' : ''}`;
      row.dataset.id = it.id;
      const [lbl, cls] = statusLabel(it.status);
      row.innerHTML = `
        <div class="asset-row-main">
          <div class="asset-name">${it.targetName}${it.hasCustomPrompt ? ' *' : ''}</div>
          <div class="asset-sub">${it.subcategory} · ${it.targetWidth}×${it.targetHeight}</div>
        </div>
        <span class="pill ${cls}">${lbl}</span>
      `;
      row.addEventListener('click', () => selectAsset(it.id));
      frag.appendChild(row);
    }
    if (state.filtered.length > 600) {
      const more = document.createElement('div');
      more.className = 'muted';
      more.style.padding = '8px';
      more.textContent = `仅展示前 600 项，共 ${state.filtered.length} 项，请用上方筛选或搜索缩小范围。`;
      frag.appendChild(more);
    }
    list.appendChild(frag);
  }

  async function selectAsset(id) {
    state.selectedId = id;
    for (const el of $('asset-list').querySelectorAll('.asset-row')) {
      el.classList.toggle('active', el.dataset.id === id);
    }
    const activeEl = $('asset-list').querySelector('.asset-row.active');
    if (activeEl) activeEl.scrollIntoView({ block: 'nearest' });

    try {
      const detail = await api(`/api/item-detail?id=${encodeURIComponent(id)}`);
      state.detail = detail;
      renderSelectedDetail();
    } catch (err) {
      $('ins-op-status').textContent = `加载详情失败：${err.message}`;
    }
  }

  function renderBoundsOverlay(imgEl, boxEl, bounds) {
    if (!state.showBounds || !bounds || !imgEl.naturalWidth || !imgEl.clientWidth) {
      boxEl.hidden = true;
      return;
    }
    const stageRect = imgEl.parentElement.getBoundingClientRect();
    const imgRect = imgEl.getBoundingClientRect();
    const left = imgRect.left - stageRect.left + bounds.x * imgRect.width;
    // Unity UV y=0 is bottom; CSS top=0 is top
    const top = imgRect.top - stageRect.top + (1 - bounds.y - bounds.height) * imgRect.height;
    boxEl.style.left = `${left}px`;
    boxEl.style.top = `${top}px`;
    boxEl.style.width = `${bounds.width * imgRect.width}px`;
    boxEl.style.height = `${bounds.height * imgRect.height}px`;
    boxEl.hidden = false;
  }

  function renderSelectedDetail() {
    const d = state.detail;
    if (!d) return;
    const it = d.item;
    const bust = state.cacheBust;

    const origImg = $('img-orig');
    const hdImg = $('img-hd');
    if (it.hasInput && it.inputRelPath) {
      origImg.src = `/media/input/${encodeURI(it.inputRelPath)}?t=${bust}`;
      origImg.hidden = false;
    } else {
      origImg.removeAttribute('src');
      origImg.hidden = true;
    }

    if (it.hasOutput) {
      hdImg.src = `/media/output/${encodeURI(it.targetPath)}?t=${bust}`;
      hdImg.hidden = false;
      $('stage-empty').hidden = true;
    } else {
      hdImg.removeAttribute('src');
      hdImg.hidden = true;
      $('stage-empty').hidden = false;
    }

    origImg.onload = () => renderBoundsOverlay(origImg, $('bounds-source'), it.bounds?.sourceBounds);
    hdImg.onload = () => renderBoundsOverlay(hdImg, $('bounds-target'), it.bounds?.targetBounds);
    setTimeout(() => {
      renderBoundsOverlay(origImg, $('bounds-source'), it.bounds?.sourceBounds);
      renderBoundsOverlay(hdImg, $('bounds-target'), it.bounds?.targetBounds);
    }, 60);

    $('ins-title').textContent = it.targetName;
    const srcDim = d.inputInfo ? `${d.inputInfo.width}×${d.inputInfo.height} (${d.inputInfo.format})` : (it.sourceWidth ? `${it.sourceWidth}×${it.sourceHeight}` : '无 3DS 原图');
    const outDim = d.outputValidation?.info
      ? `${d.outputValidation.info.width}×${d.outputValidation.info.height} (${d.outputValidation.info.format}, ${(d.outputValidation.info.bytes / 1024).toFixed(1)} KiB)`
      : '未生成';
    $('ins-meta').innerHTML = `
      <span class="meta-k">输出路径</span><span class="meta-v">${it.targetPath}</span>
      <span class="meta-k">原始来源</span><span class="meta-v">${it.sourceKind}: ${it.sourcePath || '(自定义)'}</span>
      <span class="meta-k">原图尺寸</span><span class="meta-v">${srcDim}</span>
      <span class="meta-k">目标规格</span><span class="meta-v">${it.targetWidth}×${it.targetHeight} · ${it.format.toUpperCase()}${it.requireAlpha ? ' + Alpha' : ''} (分级 T${it.tier})</span>
      <span class="meta-k">当前输出</span><span class="meta-v">${outDim}</span>
      <span class="meta-k">说明</span><span class="meta-v">${it.notes || '-'}</span>
    `;

    const vbox = $('ins-validation');
    if (!it.hasOutput) {
      vbox.className = 'validation-box val-warn';
      vbox.textContent = it.hasInput
        ? '尚未生成高清输出。可直接点击下方「立即重绘此图」，或使用命令行批量生成。'
        : 'workspace/input/ 中不存在该原图（已删减或尚未从 rom/ 提取）。';
    } else if (d.outputValidation?.ok) {
      vbox.className = 'validation-box val-ok';
      vbox.textContent = '✓ 当前输出完全符合官方重绘规格（文件名、路径、格式、分辨率、宽高比与透明通道全部通过）。';
    } else {
      vbox.className = 'validation-box val-err';
      vbox.textContent = `✕ 规格校验未通过：${(d.outputValidation?.issues || ['未知错误']).join('；')}`;
    }

    $('item-prompt').value = d.customPrompt || d.effectivePrompt;
    const badge = $('prompt-source-badge');
    if (d.customPrompt) {
      badge.textContent = '单图自定义 Prompt';
      badge.className = 'badge badge-custom';
    } else {
      badge.textContent = '默认分类 Prompt';
      badge.className = 'badge';
    }
    $('item-note').value = d.note || '';
    $('btn-regen-one').disabled = !it.hasInput;

    // History list
    $('history-count').textContent = `${d.history.length} 个归档`;
    const hlist = $('history-list');
    if (!d.history.length) {
      hlist.innerHTML = '<div class="muted">暂无历史版本（覆盖重绘时会自动留档）。</div>';
    } else {
      hlist.innerHTML = '';
      for (const h of d.history) {
        const row = document.createElement('div');
        row.className = 'history-row';
        row.innerHTML = `<span>${h.filename}</span><button type="button" class="btn btn-secondary btn-sm">恢复此版</button>`;
        row.querySelector('button').addEventListener('click', () => restoreHistory(it.id, h.relPath));
        hlist.appendChild(row);
      }
    }
  }

  function updateItemInList(updated) {
    const idx = state.items.findIndex((it) => it.id === updated.id);
    if (idx >= 0) state.items[idx] = updated;
    const fidx = state.filtered.findIndex((it) => it.id === updated.id);
    if (fidx >= 0) state.filtered[fidx] = updated;
    renderAssetList();
    updateRejectedCount();
  }

  async function markStatus(status) {
    if (!state.selectedId) return;
    try {
      const res = await api('/api/item-update', {
        method: 'POST',
        body: JSON.stringify({ id: state.selectedId, status }),
      });
      updateItemInList(res.item);
      if (state.detail) state.detail.item = res.item;
      $('ins-op-status').textContent = status === 'approved' ? '已标记为：通过' : '已标记为：需重绘（可稍后一键批量重绘）';
    } catch (err) {
      $('ins-op-status').textContent = `保存失败：${err.message}`;
    }
  }

  async function savePromptAndNote(clearCustom = false) {
    if (!state.selectedId) return;
    const customPrompt = clearCustom ? '' : $('item-prompt').value.trim();
    const note = $('item-note').value;
    try {
      const res = await api('/api/item-update', {
        method: 'POST',
        body: JSON.stringify({ id: state.selectedId, customPrompt, note }),
      });
      updateItemInList(res.item);
      await selectAsset(state.selectedId);
      $('ins-op-status').textContent = clearCustom ? '已恢复使用默认分类提示词' : '已保存单图提示词与备注';
    } catch (err) {
      $('ins-op-status').textContent = `保存失败：${err.message}`;
    }
  }

  async function regenerateCurrent() {
    if (!state.selectedId) return;
    const btn = $('btn-regen-one');
    btn.disabled = true;
    $('ins-op-status').textContent = '正在调用 AI 模型重绘当前图片，请稍候…';
    try {
      const model = $('model-select').value;
      const prompt = $('item-prompt').value.trim();
      const res = await api('/api/regenerate-one', {
        method: 'POST',
        body: JSON.stringify({ id: state.selectedId, model, prompt }),
      });
      state.cacheBust = Date.now();
      updateItemInList(res.item);
      await selectAsset(state.selectedId);
      $('ins-op-status').textContent = `✓ 重绘完成（耗时 ${(res.result.elapsedMs / 1000).toFixed(1)}s${res.result.archivedRel ? '，旧版已归档' : ''}）`;
    } catch (err) {
      $('ins-op-status').textContent = `✕ 重绘失败：${err.message}`;
    } finally {
      btn.disabled = false;
    }
  }

  async function restoreHistory(id, relPath) {
    try {
      const res = await api('/api/restore-history', {
        method: 'POST',
        body: JSON.stringify({ id, relPath }),
      });
      state.cacheBust = Date.now();
      updateItemInList(res.item);
      await selectAsset(id);
      $('ins-op-status').textContent = `✓ 已恢复历史版本 ${relPath}`;
    } catch (err) {
      $('ins-op-status').textContent = `✕ 恢复失败：${err.message}`;
    }
  }

  function updateBatchSubcategories() {
    const cat = $('batch-category').value;
    const subSel = $('batch-sub');
    const subs = [...new Set(
      state.items
        .filter((it) => cat === 'all' || it.category === cat)
        .map((it) => it.subcategory)
    )].sort();
    subSel.innerHTML = '<option value="all">全部子目录</option>';
    for (const s of subs) {
      const opt = document.createElement('option');
      opt.value = s;
      opt.textContent = s;
      subSel.appendChild(opt);
    }
  }

  function buildBatchPayloadFromModal() {
    const scope = $('batch-scope').value;
    const cat = $('batch-category').value;
    const sub = $('batch-sub').value;
    const limitNum = Math.max(0, parseInt($('batch-limit').value, 10) || 0);
    return {
      model: $('batch-model').value,
      categories: cat === 'all' ? [] : [cat],
      subcategories: sub === 'all' ? [] : [sub],
      onlyRejected: scope === 'rejected',
      overwrite: scope === 'overwrite',
      limit: limitNum,
      concurrency: Number($('batch-concurrency').value) || 2,
    };
  }

  async function previewBatchModal() {
    const box = $('batch-preview-box');
    box.className = 'validation-box val-warn';
    box.textContent = '正在统计待生成队列…';
    try {
      const payload = buildBatchPayloadFromModal();
      const rep = await api('/api/batch-preview', { method: 'POST', body: JSON.stringify(payload) });
      const providerKey = (rep.model || '').split(':')[0];
      const keyOk = Boolean(state.bootstrap?.envReady?.[providerKey]);
      if (rep.queuedCount === 0) {
        box.className = 'validation-box val-warn';
        box.textContent = '当前筛选条件下没有需要生成的图片（可能已全部生成，或 input/ 中未提取该分类原图）。';
      } else {
        const names = (rep.sample || []).slice(0, 6).map((x) => x.output).join('、');
        const keyHint = keyOk ? '' : `\n⚠ 注意：尚未在 .env 中配置 ${providerKey} 的 API Key，启动前请先配置！`;
        box.className = keyOk ? 'validation-box val-ok' : 'validation-box val-err';
        box.textContent = `本次预计生成 ${rep.queuedCount} 张（模型：${rep.model}）。示例：${names}${rep.queuedCount > 6 ? ' …' : ''}${keyHint}`;
      }
    } catch (err) {
      box.className = 'validation-box val-err';
      box.textContent = `预览失败：${err.message}`;
    }
  }

  async function startBatchFromModal() {
    const payload = buildBatchPayloadFromModal();
    const providerKey = (payload.model || '').split(':')[0];
    if (!state.bootstrap?.envReady?.[providerKey]) {
      alert(`尚未配置 ${providerKey} 的 API Key，请先编辑 tools/redraw-studio/.env 并重启服务（或填写对应环境变量）。`);
      return;
    }
    try {
      const pre = await api('/api/batch-preview', { method: 'POST', body: JSON.stringify(payload) });
      if (pre.queuedCount === 0) {
        alert('当前筛选条件下没有待生成的图片。');
        return;
      }
      if (!confirm(`确定使用 ${payload.model} 批量生成 ${pre.queuedCount} 张图片吗？`)) return;
      await api('/api/batch-start', { method: 'POST', body: JSON.stringify(payload) });
      $('modal-batch').close();
      pollBatchStatus();
    } catch (err) {
      alert(`启动批量生成失败：${err.message}`);
    }
  }

  async function startBatchRejected() {
    const model = $('model-select').value;
    try {
      await api('/api/batch-start', {
        method: 'POST',
        body: JSON.stringify({ model, onlyRejected: true, concurrency: 2 }),
      });
      pollBatchStatus();
    } catch (err) {
      alert(`启动批量重绘失败：${err.message}`);
    }
  }

  async function pollBatchStatus() {
    clearTimeout(state.batchPollTimer);
    try {
      const b = await api('/api/batch-status');
      state.bootstrap.batch = b;
      const bar = $('batch-bar');
      if (b.running) {
        bar.hidden = false;
        const pct = b.total > 0 ? Math.round((b.completed / b.total) * 100) : 0;
        $('batch-bar-text').textContent = `批量重绘进行中：${b.completed}/${b.total || '?'}（成功 ${b.succeeded} / 失败 ${b.failed}）${b.currentId ? ` — ${b.currentId}` : ''}`;
        $('batch-progress-fill').style.width = `${pct}%`;
        updateRejectedCount();
        state.batchPollTimer = setTimeout(pollBatchStatus, 1000);
      } else {
        if (!bar.hidden) {
          bar.hidden = true;
          state.cacheBust = Date.now();
          await reloadBootstrap(false);
          if (b.error) alert(`批量重绘异常：${b.error}`);
          else if (b.total > 0) alert(`批量重绘完成：成功 ${b.succeeded} 张，失败 ${b.failed} 张。`);
        }
        updateRejectedCount();
      }
    } catch {
      state.batchPollTimer = setTimeout(pollBatchStatus, 2000);
    }
  }

  async function openValidationModal() {
    const dlg = $('modal-validate');
    const body = $('validate-report-body');
    body.textContent = '正在按官方规格表扫描校验 workspace/output/ …';
    dlg.showModal();
    try {
      const rep = await api('/api/validate');
      const statusHtml = rep.ok
        ? `<div class="validation-box val-ok">✓ 校验全部通过！output/ 中 ${rep.validCount} 张图片完全符合官方规格（0 错误），可直接拖入 NLPPResourceBuilder.app 打包为 extra.lpk。</div>`
        : `<div class="validation-box val-err">✕ 发现 ${rep.errorCount} 处不合规项（已扫描 ${rep.scannedFiles} 个文件，合规 ${rep.validCount} 个）。请先修复以下问题再打包：</div>`;

      let tableHtml = '';
      if (rep.errors.length) {
        const rows = rep.errors.slice(0, 120).map((e) => `
          <tr>
            <td><code>${e.path}</code></td>
            <td>${e.actual || e.type}</td>
            <td>${e.expected || e.expectedPath || '-'}</td>
            <td>${e.message}</td>
          </tr>
        `).join('');
        tableHtml = `
          <table class="err-table">
            <thead><tr><th>文件路径</th><th>当前状态</th><th>规格要求</th><th>原因</th></tr></thead>
            <tbody>${rows}</tbody>
          </table>
          ${rep.errors.length > 120 ? `<p class="muted">仅展示前 120 条，共 ${rep.errors.length} 条错误。</p>` : ''}
        `;
      }
      const missingNote = rep.missingFromInputCount > 0
        ? `<p class="muted" style="margin-top:10px">提示：input/ 中还有 ${rep.missingFromInputCount} 张原图尚未生成到 output/（未生成的图游戏会自动回退使用原版图，不影响打包）。</p>`
        : '';
      body.innerHTML = statusHtml + tableHtml + missingNote;
    } catch (err) {
      body.innerHTML = `<div class="validation-box val-err">校验出错：${err.message}</div>`;
    }
  }

  function setSlider(pct) {
    state.sliderPos = Math.max(0, Math.min(100, Number(pct)));
    $('slider-range').value = String(state.sliderPos);
    $('layer-hd').style.clipPath = `inset(0 0 0 ${state.sliderPos}%)`;
    $('slider-line').style.left = `${state.sliderPos}%`;
  }

  function setViewMode(mode) {
    state.viewMode = mode;
    $('stage-wrap').dataset.mode = mode;
    for (const btn of $('mode-group').querySelectorAll('.seg-btn')) {
      btn.classList.toggle('active', btn.dataset.mode === mode);
    }
    $('overlay-control').hidden = mode !== 'overlay';
    if (mode === 'slider') {
      $('layer-hd').style.opacity = '1';
      setSlider(state.sliderPos);
    } else if (mode === 'overlay') {
      $('layer-hd').style.clipPath = 'none';
      $('layer-hd').style.opacity = String(state.overlayOpacity / 100);
    } else {
      $('layer-hd').style.clipPath = 'none';
      $('layer-hd').style.opacity = '1';
    }
    setTimeout(() => {
      renderBoundsOverlay($('img-orig'), $('bounds-source'), state.detail?.item?.bounds?.sourceBounds);
      renderBoundsOverlay($('img-hd'), $('bounds-target'), state.detail?.item?.bounds?.targetBounds);
    }, 30);
  }

  function stepSelection(delta) {
    if (!state.filtered.length) return;
    const cur = state.filtered.findIndex((it) => it.id === state.selectedId);
    const next = cur < 0 ? 0 : Math.max(0, Math.min(state.filtered.length - 1, cur + delta));
    selectAsset(state.filtered[next].id);
  }

  async function reloadBootstrap(firstLoad = true) {
    const data = await api('/api/bootstrap');
    state.bootstrap = data;
    state.items = data.items;
    $('workspace-pill').textContent = `工作区: ${data.workspaceDir}`;
    if (firstLoad) {
      populateModels();
      // If user hasn't extracted anything to input/ yet, default filter to "all" so spec table is still browsable
      if (!data.items.some((it) => it.hasInput)) {
        $('filter-status').value = 'all';
      }
    }
    populateSubcategories();
    applyFilters();
    if (state.selectedId) {
      await selectAsset(state.selectedId);
    }
    if (data.batch?.running) pollBatchStatus();
  }

  // Event bindings
  $('filter-category').addEventListener('change', () => { populateSubcategories(); applyFilters(); });
  $('filter-status').addEventListener('change', applyFilters);
  $('filter-sub').addEventListener('change', applyFilters);
  $('filter-search').addEventListener('input', applyFilters);
  $('model-select').addEventListener('change', () => {
    updateEnvDot();
    api('/api/settings', { method: 'POST', body: JSON.stringify({ defaultModel: $('model-select').value }) }).catch(() => {});
  });

  $('mode-group').addEventListener('click', (e) => {
    const btn = e.target.closest('.seg-btn');
    if (btn) setViewMode(btn.dataset.mode);
  });
  $('slider-range').addEventListener('input', (e) => setSlider(e.target.value));
  $('overlay-opacity').addEventListener('input', (e) => {
    state.overlayOpacity = Number(e.target.value);
    $('overlay-opacity-val').textContent = `${state.overlayOpacity}%`;
    if (state.viewMode === 'overlay') $('layer-hd').style.opacity = String(state.overlayOpacity / 100);
  });
  $('toggle-bounds').addEventListener('change', (e) => {
    state.showBounds = e.target.checked;
    renderBoundsOverlay($('img-orig'), $('bounds-source'), state.detail?.item?.bounds?.sourceBounds);
    renderBoundsOverlay($('img-hd'), $('bounds-target'), state.detail?.item?.bounds?.targetBounds);
  });

  $('btn-approve').addEventListener('click', () => markStatus('approved'));
  $('btn-reject').addEventListener('click', () => markStatus('rejected'));
  $('btn-prev').addEventListener('click', () => stepSelection(-1));
  $('btn-next').addEventListener('click', () => stepSelection(1));
  $('btn-save-prompt').addEventListener('click', () => savePromptAndNote(false));
  $('btn-reset-prompt').addEventListener('click', () => savePromptAndNote(true));
  $('btn-regen-one').addEventListener('click', regenerateCurrent);
  $('btn-validate').addEventListener('click', openValidationModal);
  $('btn-open-batch').addEventListener('click', () => {
    $('batch-model').value = $('model-select').value;
    updateBatchSubcategories();
    $('modal-batch').showModal();
    previewBatchModal();
  });
  $('batch-category').addEventListener('change', () => { updateBatchSubcategories(); previewBatchModal(); });
  $('batch-scope').addEventListener('change', previewBatchModal);
  $('batch-sub').addEventListener('change', previewBatchModal);
  $('batch-model').addEventListener('change', previewBatchModal);
  $('batch-limit').addEventListener('change', previewBatchModal);
  $('btn-batch-preview').addEventListener('click', previewBatchModal);
  $('btn-batch-run').addEventListener('click', startBatchFromModal);
  $('btn-batch-rejected').addEventListener('click', startBatchRejected);
  $('btn-batch-cancel').addEventListener('click', () => api('/api/batch-cancel', { method: 'POST' }).catch(() => {}));

  $('btn-prompts').addEventListener('click', () => {
    const cp = state.bootstrap?.categoryPrompts || {};
    $('cat-prompt-backgrounds').value = cp.backgrounds || '';
    $('cat-prompt-event_sprites').value = cp.event_sprites || '';
    $('cat-prompt-ui').value = cp.ui || '';
    $('modal-prompts').showModal();
  });
  $('btn-save-cat-prompts').addEventListener('click', async () => {
    const categoryPrompts = {
      backgrounds: $('cat-prompt-backgrounds').value.trim(),
      event_sprites: $('cat-prompt-event_sprites').value.trim(),
      ui: $('cat-prompt-ui').value.trim(),
    };
    const res = await api('/api/settings', { method: 'POST', body: JSON.stringify({ categoryPrompts }) });
    state.bootstrap.categoryPrompts = res.categoryPrompts;
    $('modal-prompts').close();
    if (state.selectedId) await selectAsset(state.selectedId);
  });

  document.querySelectorAll('[data-close-modal]').forEach((btn) => {
    btn.addEventListener('click', () => $(btn.dataset.closeModal).close());
  });

  window.addEventListener('keydown', (e) => {
    if (['INPUT', 'TEXTAREA', 'SELECT'].includes(document.activeElement?.tagName)) return;
    if (e.key === 'ArrowUp') { e.preventDefault(); stepSelection(-1); }
    else if (e.key === 'ArrowDown') { e.preventDefault(); stepSelection(1); }
    else if (e.key === 'ArrowLeft' && state.viewMode === 'slider') { e.preventDefault(); setSlider(state.sliderPos - 5); }
    else if (e.key === 'ArrowRight' && state.viewMode === 'slider') { e.preventDefault(); setSlider(state.sliderPos + 5); }
    else if (e.key === 'a' || e.key === 'A') { e.preventDefault(); markStatus('approved'); }
    else if (e.key === 'r' || e.key === 'R') { e.preventDefault(); markStatus('rejected'); }
  });

  window.addEventListener('resize', () => {
    renderBoundsOverlay($('img-orig'), $('bounds-source'), state.detail?.item?.bounds?.sourceBounds);
    renderBoundsOverlay($('img-hd'), $('bounds-target'), state.detail?.item?.bounds?.targetBounds);
  });

  reloadBootstrap(true).catch((err) => {
    $('workspace-pill').textContent = `初始化失败: ${err.message}`;
  });
})();
