/**
 * Local-only (127.0.0.1) HTTP server powering the LovePlus Redraw & Review Studio web UI.
 * Zero third-party dependencies — built strictly on Node.js `node:http`.
 * API keys are NEVER sent to the browser; only boolean readiness flags are exposed.
 */
import fs from 'node:fs';
import http from 'node:http';
import path from 'node:path';
import { URL } from 'node:url';
import { listProviderCatalog } from '../providers/index.mjs';
import { getEnvStatus, loadStudioEnv, STUDIO_ROOT } from './env.mjs';
import { generateSingleAsset, runBatchGenerate } from './generate.mjs';
import { inspectImageFile } from './image-info.mjs';
import { loadSpec } from './spec.mjs';
import {
  archiveExistingOutput,
  getEffectivePrompt,
  listAssetHistory,
  loadState,
  resolveWorkspacePaths,
  saveState,
} from './state.mjs';
import { validateOutputDirectory, validateSingleAsset } from './validate.mjs';

const WEB_DIR = path.join(STUDIO_ROOT, 'web');

const MIME_MAP = {
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.js': 'application/javascript; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.csv': 'text/csv; charset=utf-8',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.webp': 'image/webp',
  '.svg': 'image/svg+xml',
};

function sendJson(res, status, data) {
  const body = JSON.stringify(data);
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Cache-Control': 'no-store',
  });
  res.end(body);
}

function sendFile(res, filePath) {
  if (!fs.existsSync(filePath) || !fs.statSync(filePath).isFile()) {
    res.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' });
    res.end('Not Found');
    return;
  }
  const ext = path.extname(filePath).toLowerCase();
  res.writeHead(200, {
    'Content-Type': MIME_MAP[ext] || 'application/octet-stream',
    'Cache-Control': 'no-cache',
  });
  fs.createReadStream(filePath).pipe(res);
}

async function readJsonBody(req) {
  const chunks = [];
  let total = 0;
  for await (const chunk of req) {
    total += chunk.length;
    if (total > 2 * 1024 * 1024) throw new Error('Request body too large');
    chunks.push(chunk);
  }
  const raw = Buffer.concat(chunks).toString('utf8').trim();
  return raw ? JSON.parse(raw) : {};
}

function safeSubpath(baseDir, relPath) {
  const clean = String(relPath || '').replace(/^\/+/, '');
  const resolved = path.resolve(baseDir, clean);
  if (!resolved.startsWith(path.resolve(baseDir) + path.sep)) {
    return null;
  }
  return resolved;
}

export function createStudioServer({ workspaceDir, specPath, port = 4318, host = '127.0.0.1' }) {
  const spec = loadSpec(specPath);
  const paths = resolveWorkspacePaths(workspaceDir);
  fs.mkdirSync(paths.inputDir, { recursive: true });
  fs.mkdirSync(paths.outputDir, { recursive: true });

  // Active batch job status (single background batch at a time)
  let activeBatch = {
    running: false,
    startedAt: null,
    finishedAt: null,
    completed: 0,
    total: 0,
    succeeded: 0,
    failed: 0,
    currentId: '',
    failures: [],
    error: '',
    abortController: null,
  };

  function buildItemSummary(item, state) {
    const rec = state.items[item.id] || {};
    const hasInput = Boolean(item.inputRelPath && fs.existsSync(path.join(paths.inputDir, item.inputRelPath)));
    const outFile = path.join(paths.outputDir, item.targetPath);
    const hasOutput = fs.existsSync(outFile) && fs.statSync(outFile).size > 0;
    const status = rec.status || (hasOutput ? 'generated' : 'pending');
    return {
      id: item.id,
      category: item.category,
      subcategory: item.subcategory,
      tier: item.tier,
      sourceKind: item.sourceKind,
      sourceName: item.sourceName,
      sourcePath: item.sourcePath,
      sourceWidth: item.sourceWidth,
      sourceHeight: item.sourceHeight,
      inputRelPath: item.inputRelPath,
      targetName: item.targetName,
      targetPath: item.targetPath,
      targetWidth: item.targetWidth,
      targetHeight: item.targetHeight,
      minLongEdge: item.minLongEdge,
      maxLongEdge: item.maxLongEdge,
      format: item.format,
      requireAlpha: item.requireAlpha,
      notes: item.notes,
      bounds: item.bounds || null,
      hasInput,
      hasOutput,
      status,
      hasCustomPrompt: Boolean(rec.customPrompt && rec.customPrompt.trim()),
      note: rec.note || '',
      lastModel: rec.lastModel || '',
      lastError: rec.lastError || '',
      lastValidationOk: rec.lastValidationOk ?? null,
    };
  }

  const server = http.createServer(async (req, res) => {
    try {
      const urlObj = new URL(req.url || '/', `http://${host}:${port}`);
      const pathname = decodeURIComponent(urlObj.pathname);

      // --- API routes ---
      if (pathname === '/api/bootstrap' && req.method === 'GET') {
        const env = loadStudioEnv();
        const state = loadState(workspaceDir, spec);
        const items = spec.items.map((it) => buildItemSummary(it, state));
        const subcategories = [...new Set(spec.items.map((it) => it.subcategory))].sort();
        return sendJson(res, 200, {
          workspaceDir: paths.root,
          inputDir: paths.inputDir,
          outputDir: paths.outputDir,
          romDir: state.romDir || '',
          specVersion: spec.resourceVersion,
          totalAssets: spec.totalAssets,
          categoryCounts: spec.categoryCounts,
          subcategories,
          defaultPrompts: spec.defaultPrompts,
          categoryPrompts: state.categoryPrompts,
          defaultModel: state.defaultModel || env.REDRAW_DEFAULT_MODEL || 'dashscope:qwen-image-2.0-pro',
          providers: listProviderCatalog(),
          envReady: getEnvStatus(env),
          batch: {
            running: activeBatch.running,
            completed: activeBatch.completed,
            total: activeBatch.total,
            succeeded: activeBatch.succeeded,
            failed: activeBatch.failed,
            currentId: activeBatch.currentId,
          },
          items,
        });
      }

      if (pathname === '/api/item-detail' && req.method === 'GET') {
        const id = urlObj.searchParams.get('id') || '';
        const item = spec.byId.get(id);
        if (!item) return sendJson(res, 404, { error: `未知资源 ID: ${id}` });
        const state = loadState(workspaceDir, spec);
        const rec = state.items[item.id] || {};
        const outFile = path.join(paths.outputDir, item.targetPath);
        const inFile = item.inputRelPath ? path.join(paths.inputDir, item.inputRelPath) : null;
        const outputValidation = fs.existsSync(outFile) ? validateSingleAsset(outFile, item) : null;
        const inputInfo = inFile && fs.existsSync(inFile) ? inspectImageFile(inFile) : null;
        return sendJson(res, 200, {
          item: buildItemSummary(item, state),
          effectivePrompt: getEffectivePrompt(item, state, spec),
          customPrompt: rec.customPrompt || '',
          note: rec.note || '',
          inputInfo,
          outputValidation,
          history: listAssetHistory(workspaceDir, item),
        });
      }

      if (pathname === '/api/item-update' && req.method === 'POST') {
        const body = await readJsonBody(req);
        const item = spec.byId.get(String(body.id || ''));
        if (!item) return sendJson(res, 404, { error: '未知资源 ID' });
        const state = loadState(workspaceDir, spec);
        const prev = state.items[item.id] || {};
        const next = { ...prev };
        if (typeof body.status === 'string' && ['pending', 'generated', 'approved', 'rejected'].includes(body.status)) {
          next.status = body.status;
        }
        if (typeof body.customPrompt === 'string') {
          next.customPrompt = body.customPrompt.trim();
        }
        if (typeof body.note === 'string') {
          next.note = body.note;
        }
        state.items[item.id] = next;
        saveState(workspaceDir, state);
        return sendJson(res, 200, {
          ok: true,
          item: buildItemSummary(item, state),
          effectivePrompt: getEffectivePrompt(item, state, spec),
        });
      }

      if (pathname === '/api/settings' && req.method === 'POST') {
        const body = await readJsonBody(req);
        const state = loadState(workspaceDir, spec);
        if (typeof body.defaultModel === 'string' && body.defaultModel.trim()) {
          state.defaultModel = body.defaultModel.trim();
        }
        if (body.categoryPrompts && typeof body.categoryPrompts === 'object') {
          for (const k of ['backgrounds', 'event_sprites', 'ui']) {
            if (typeof body.categoryPrompts[k] === 'string') {
              state.categoryPrompts[k] = body.categoryPrompts[k].trim();
            }
          }
        }
        saveState(workspaceDir, state);
        return sendJson(res, 200, { ok: true, defaultModel: state.defaultModel, categoryPrompts: state.categoryPrompts });
      }

      if (pathname === '/api/regenerate-one' && req.method === 'POST') {
        const body = await readJsonBody(req);
        const item = spec.byId.get(String(body.id || ''));
        if (!item) return sendJson(res, 404, { error: '未知资源 ID' });
        const env = loadStudioEnv();
        const state = loadState(workspaceDir, spec);
        const result = await generateSingleAsset({
          workspaceDir,
          item,
          spec,
          state,
          env,
          modelSpec: body.model || state.defaultModel || env.REDRAW_DEFAULT_MODEL,
          promptOverride: typeof body.prompt === 'string' ? body.prompt : null,
          seed: body.seed ?? null,
        });
        return sendJson(res, 200, {
          ok: true,
          result,
          item: buildItemSummary(item, state),
          history: listAssetHistory(workspaceDir, item),
        });
      }

      if (pathname === '/api/restore-history' && req.method === 'POST') {
        const body = await readJsonBody(req);
        const item = spec.byId.get(String(body.id || ''));
        if (!item) return sendJson(res, 404, { error: '未知资源 ID' });
        const histFile = safeSubpath(paths.historyDir, body.relPath);
        if (!histFile || !fs.existsSync(histFile)) {
          return sendJson(res, 404, { error: '历史版本文件不存在' });
        }
        archiveExistingOutput(workspaceDir, item);
        const outFile = path.join(paths.outputDir, item.targetPath);
        fs.mkdirSync(path.dirname(outFile), { recursive: true });
        fs.copyFileSync(histFile, outFile);
        const state = loadState(workspaceDir, spec);
        const validation = validateSingleAsset(outFile, item);
        state.items[item.id] = {
          ...(state.items[item.id] || {}),
          status: 'generated',
          lastValidationOk: validation.ok,
          lastValidationIssues: validation.issues,
        };
        saveState(workspaceDir, state);
        return sendJson(res, 200, {
          ok: true,
          item: buildItemSummary(item, state),
          outputValidation: validation,
          history: listAssetHistory(workspaceDir, item),
        });
      }

      if (pathname === '/api/batch-preview' && req.method === 'POST') {
        const body = await readJsonBody(req);
        const summary = await runBatchGenerate({
          workspaceDir,
          specPath,
          modelSpec: body.model || null,
          categories: Array.isArray(body.categories) && body.categories.length ? body.categories : null,
          subcategories: Array.isArray(body.subcategories) && body.subcategories.length ? body.subcategories : null,
          onlyRejected: Boolean(body.onlyRejected),
          overwrite: Boolean(body.overwrite),
          limit: Number(body.limit) || 0,
          dryRun: true,
        });
        return sendJson(res, 200, { ok: true, ...summary });
      }

      if (pathname === '/api/batch-start' && req.method === 'POST') {
        if (activeBatch.running) {
          return sendJson(res, 409, { error: '当前已有批量重绘任务正在运行' });
        }
        const body = await readJsonBody(req);
        const controller = new AbortController();
        activeBatch = {
          running: true,
          startedAt: new Date().toISOString(),
          finishedAt: null,
          completed: 0,
          total: 0,
          succeeded: 0,
          failed: 0,
          currentId: '',
          failures: [],
          error: '',
          abortController: controller,
        };

        runBatchGenerate({
          workspaceDir,
          specPath,
          modelSpec: body.model || null,
          categories: Array.isArray(body.categories) && body.categories.length ? body.categories : null,
          subcategories: Array.isArray(body.subcategories) && body.subcategories.length ? body.subcategories : null,
          onlyRejected: Boolean(body.onlyRejected),
          overwrite: Boolean(body.overwrite),
          limit: Number(body.limit) || 0,
          concurrency: Math.max(1, Math.min(6, Number(body.concurrency) || 2)),
          signal: controller.signal,
          onProgress: (p) => {
            activeBatch.completed = p.completed;
            activeBatch.total = p.total;
            activeBatch.succeeded = p.succeeded;
            activeBatch.failed = p.failed;
            activeBatch.currentId = p.currentId;
          },
        })
          .then((summary) => {
            activeBatch.running = false;
            activeBatch.finishedAt = new Date().toISOString();
            activeBatch.total = summary.queuedCount;
            activeBatch.succeeded = summary.succeeded;
            activeBatch.failed = summary.failed;
            activeBatch.failures = summary.failures || [];
          })
          .catch((err) => {
            activeBatch.running = false;
            activeBatch.finishedAt = new Date().toISOString();
            activeBatch.error = err?.message || String(err);
          });

        return sendJson(res, 200, { ok: true, message: '已启动批量重绘任务' });
      }

      if (pathname === '/api/batch-status' && req.method === 'GET') {
        const { abortController: _unused, ...pub } = activeBatch;
        return sendJson(res, 200, pub);
      }

      if (pathname === '/api/batch-cancel' && req.method === 'POST') {
        if (activeBatch.running && activeBatch.abortController) {
          activeBatch.abortController.abort();
        }
        return sendJson(res, 200, { ok: true });
      }

      if (pathname === '/api/validate' && req.method === 'GET') {
        const strictExact = urlObj.searchParams.get('strict') === '1';
        const report = validateOutputDirectory({
          outputDir: paths.outputDir,
          workspaceDir: paths.root,
          specPath,
          strictExact,
        });
        return sendJson(res, 200, report);
      }

      // --- Media file routes (strictly sandboxed inside workspace/{input,output,history}) ---
      if (pathname.startsWith('/media/input/')) {
        const fp = safeSubpath(paths.inputDir, pathname.slice('/media/input/'.length));
        if (!fp) return sendJson(res, 403, { error: 'Forbidden' });
        return sendFile(res, fp);
      }
      if (pathname.startsWith('/media/output/')) {
        const fp = safeSubpath(paths.outputDir, pathname.slice('/media/output/'.length));
        if (!fp) return sendJson(res, 403, { error: 'Forbidden' });
        return sendFile(res, fp);
      }
      if (pathname.startsWith('/media/history/')) {
        const fp = safeSubpath(paths.historyDir, pathname.slice('/media/history/'.length));
        if (!fp) return sendJson(res, 403, { error: 'Forbidden' });
        return sendFile(res, fp);
      }
      if (pathname === '/spec/redraw-spec.csv') {
        return sendFile(res, path.join(STUDIO_ROOT, 'spec', 'redraw-spec.csv'));
      }

      // --- Static web UI files ---
      const staticRel = pathname === '/' ? 'index.html' : pathname.replace(/^\/+/, '');
      const staticFile = safeSubpath(WEB_DIR, staticRel);
      if (!staticFile) return sendJson(res, 403, { error: 'Forbidden' });
      return sendFile(res, staticFile);
    } catch (err) {
      return sendJson(res, 500, { error: err?.message || String(err) });
    }
  });

  return {
    server,
    start() {
      return new Promise((resolve, reject) => {
        server.once('error', reject);
        server.listen(port, host, () => {
          const addr = server.address();
          const actualPort = typeof addr === 'object' && addr ? addr.port : port;
          resolve({ host, port: actualPort, url: `http://${host}:${actualPort}` });
        });
      });
    },
  };
}
