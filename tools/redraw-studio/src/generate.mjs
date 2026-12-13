/**
 * Batch & single-asset HD redraw runner with resume, concurrency, retries,
 * automatic history archiving, optional sharp post-processing, and strict spec validation.
 */
import fs from 'node:fs';
import path from 'node:path';
import { parseModelSpec } from '../providers/index.mjs';
import { loadStudioEnv } from './env.mjs';
import { inspectImageBuffer } from './image-info.mjs';
import { filterSpecItems, loadSpec } from './spec.mjs';
import { archiveExistingOutput, getEffectivePrompt, loadState, resolveWorkspacePaths, saveState } from './state.mjs';
import { validateSingleAsset } from './validate.mjs';

let _sharpModulePromise = null;
async function tryLoadSharp() {
  if (_sharpModulePromise === null) {
    _sharpModulePromise = import('sharp')
      .then((m) => m.default || m)
      .catch(() => null);
  }
  return _sharpModulePromise;
}

function sleep(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

function bufferToDataUri(buf, mime) {
  return `data:${mime};base64,${buf.toString('base64')}`;
}

function mimeForExt(filePath) {
  const ext = path.extname(filePath).toLowerCase();
  if (ext === '.jpg' || ext === '.jpeg') return 'image/jpeg';
  if (ext === '.webp') return 'image/webp';
  return 'image/png';
}

async function postProcessToSpec(rawBuffer, item) {
  const sharp = await tryLoadSharp();
  if (!sharp) {
    // Zero-dependency mode: write raw provider bytes directly (validateSingleAsset will check compliance)
    return { buffer: rawBuffer, postProcessed: false };
  }

  const info = inspectImageBuffer(rawBuffer);
  const expectedFmt = item.format === 'jpeg' ? 'jpg' : item.format;
  const needsResize =
    !info ||
    Math.max(info.width, info.height) > item.maxLongEdge ||
    Math.max(info.width, info.height) < item.minLongEdge ||
    Math.abs(info.width / info.height - item.targetWidth / item.targetHeight) > Number(item.aspectTolerance || 0.02);

  let pipeline = sharp(rawBuffer, { failOn: 'none' });
  if (needsResize) {
    const fitMode = item.category === 'ui' ? 'contain' : 'cover';
    pipeline = pipeline.resize(item.targetWidth, item.targetHeight, {
      fit: fitMode,
      background: item.requireAlpha ? { r: 0, g: 0, b: 0, alpha: 0 } : { r: 255, g: 255, b: 255, alpha: 1 },
      kernel: item.subcategory === 'TitleGridRedraw' ? 'nearest' : 'lanczos3',
    });
  }
  if (expectedFmt === 'jpg') {
    pipeline = pipeline.flatten({ background: '#ffffff' }).jpeg({ quality: 90, mozjpeg: false });
  } else {
    pipeline = pipeline.png({ compressionLevel: 9, palette: false });
  }
  const outBuf = await pipeline.toBuffer();
  return { buffer: outBuf, postProcessed: true };
}

export async function generateSingleAsset({
  workspaceDir,
  item,
  spec,
  state,
  env,
  modelSpec,
  promptOverride = null,
  negativePrompt = '',
  referencePath = null,
  seed = null,
  retries = 2,
  timeoutMs = 180000,
}) {
  const { inputDir, outputDir } = resolveWorkspacePaths(workspaceDir);
  if (!item.inputRelPath) {
    throw new Error(`资源 ${item.id} 属于无 3DS 原图的自定义素材，暂不支持以原图重绘`);
  }
  const inputFile = path.join(inputDir, item.inputRelPath);
  if (!fs.existsSync(inputFile)) {
    throw new Error(`缺少输入原图: ${inputFile}（请先执行 extract 或确认未删除该原图）`);
  }

  const { providerKey, provider, model } = parseModelSpec(modelSpec || state.defaultModel || env.REDRAW_DEFAULT_MODEL);
  const prompt = (promptOverride && promptOverride.trim()) || getEffectivePrompt(item, state, spec);
  if (!prompt) {
    throw new Error(`缺少提示词: ${item.id}`);
  }

  const inputBuffer = fs.readFileSync(inputFile);
  const inputMime = mimeForExt(inputFile);
  const inputDataUri = bufferToDataUri(inputBuffer, inputMime);

  let referenceBuffer = null;
  let referenceMime = null;
  let referenceDataUri = null;
  if (referencePath && fs.existsSync(referencePath)) {
    referenceBuffer = fs.readFileSync(referencePath);
    referenceMime = mimeForExt(referencePath);
    referenceDataUri = bufferToDataUri(referenceBuffer, referenceMime);
  }

  const startedAt = Date.now();
  let lastError = null;
  let rawBytes = null;

  for (let attempt = 1; attempt <= retries + 1; attempt += 1) {
    try {
      rawBytes = await provider.generateImage({
        env,
        model,
        prompt,
        negativePrompt,
        inputBuffer,
        inputMime,
        inputDataUri,
        referenceBuffer,
        referenceMime,
        referenceDataUri,
        width: item.targetWidth,
        height: item.targetHeight,
        format: item.format,
        requireAlpha: item.requireAlpha,
        seed,
        timeoutMs,
      });
      break;
    } catch (err) {
      lastError = err;
      const retryable = err?.retryable !== false && err?.name !== 'AbortError';
      if (attempt > retries || !retryable) break;
      await sleep(Math.min(30000, 3000 * 2 ** (attempt - 1)));
    }
  }

  if (!rawBytes) {
    throw lastError || new Error('生图返回为空');
  }

  const { buffer: finalBytes, postProcessed } = await postProcessToSpec(rawBytes, item);

  // Archive previous output version before replacing
  const archivedRel = archiveExistingOutput(workspaceDir, item);
  const outFile = path.join(outputDir, item.targetPath);
  fs.mkdirSync(path.dirname(outFile), { recursive: true });
  const tmpFile = `${outFile}.tmp`;
  fs.writeFileSync(tmpFile, finalBytes);
  fs.renameSync(tmpFile, outFile);

  const validation = validateSingleAsset(outFile, item);
  const prevRec = state.items[item.id] || {};
  state.items[item.id] = {
    ...prevRec,
    status: 'generated',
    lastModel: `${providerKey}:${model}`,
    lastGeneratedAt: new Date().toISOString(),
    lastElapsedMs: Date.now() - startedAt,
    lastValidationOk: validation.ok,
    lastValidationIssues: validation.issues,
    postProcessed,
    ...(promptOverride && promptOverride.trim() ? { customPrompt: promptOverride.trim() } : {}),
  };
  saveState(workspaceDir, state);

  return {
    id: item.id,
    targetPath: item.targetPath,
    outFile,
    archivedRel,
    elapsedMs: Date.now() - startedAt,
    postProcessed,
    validation,
  };
}

export async function runBatchGenerate({
  workspaceDir,
  specPath,
  modelSpec = null,
  categories = null,
  subcategories = null,
  ids = null,
  onlyRejected = false,
  overwrite = false,
  limit = 0,
  concurrency = 2,
  retries = 2,
  dryRun = false,
  onProgress = null,
  signal = null,
}) {
  const env = loadStudioEnv();
  const spec = loadSpec(specPath);
  const state = loadState(workspaceDir, spec);
  const { inputDir, outputDir } = resolveWorkspacePaths(workspaceDir);

  const chosenModel = modelSpec || state.defaultModel || env.REDRAW_DEFAULT_MODEL || 'dashscope:qwen-image-2.0-pro';
  // Validate model spec syntax upfront even on dry-run
  parseModelSpec(chosenModel);

  const candidates = filterSpecItems(spec, { categories, subcategories, ids, onlyWithRomSource: true });
  const queue = [];
  for (const item of candidates) {
    const inputFile = path.join(inputDir, item.inputRelPath);
    if (!fs.existsSync(inputFile)) continue; // Respects user's deletions in workspace/input/

    const outFile = path.join(outputDir, item.targetPath);
    const rec = state.items[item.id];
    const isRejected = rec?.status === 'rejected';
    const existsOut = fs.existsSync(outFile) && fs.statSync(outFile).size > 0;

    if (onlyRejected) {
      if (!isRejected) continue;
    } else if (!overwrite && existsOut && !isRejected) {
      continue; // Resume: skip already generated unless marked rejected or --overwrite
    }
    queue.push(item);
    if (limit > 0 && queue.length >= limit) break;
  }

  if (dryRun) {
    return {
      dryRun: true,
      model: chosenModel,
      queuedCount: queue.length,
      sample: queue.slice(0, 15).map((it) => ({
        id: it.id,
        input: it.inputRelPath,
        output: it.targetPath,
        targetSize: `${it.targetWidth}x${it.targetHeight}`,
        format: it.format,
      })),
    };
  }

  const results = [];
  const failures = [];
  let cursor = 0;
  let completed = 0;
  const workers = Math.max(1, Math.min(Number(concurrency) || 1, queue.length || 1));

  async function workerLoop() {
    while (true) {
      if (signal?.aborted) break;
      const idx = cursor;
      cursor += 1;
      if (idx >= queue.length) break;
      const item = queue[idx];
      try {
        const res = await generateSingleAsset({
          workspaceDir,
          item,
          spec,
          state,
          env,
          modelSpec: chosenModel,
          retries,
        });
        results.push(res);
      } catch (err) {
        const msg = err?.message || String(err);
        failures.push({ id: item.id, targetPath: item.targetPath, error: msg });
        state.items[item.id] = {
          ...(state.items[item.id] || {}),
          lastError: msg,
          lastErrorAt: new Date().toISOString(),
        };
        saveState(workspaceDir, state);
      } finally {
        completed += 1;
        if (onProgress) {
          onProgress({
            completed,
            total: queue.length,
            succeeded: results.length,
            failed: failures.length,
            currentId: item.id,
          });
        }
      }
    }
  }

  await Promise.all(Array.from({ length: workers }, () => workerLoop()));

  return {
    dryRun: false,
    model: chosenModel,
    queuedCount: queue.length,
    succeeded: results.length,
    failed: failures.length,
    cancelled: Boolean(signal?.aborted),
    failures,
  };
}
