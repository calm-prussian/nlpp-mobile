/**
 * Persistent workspace state (`workspace/state.json`) tracking per-asset review status,
 * custom prompts, category prompt overrides, and revision history.
 */
import fs from 'node:fs';
import path from 'node:path';

export const STATE_SCHEMA = 'loveplus-redraw-state-v1';

export function resolveWorkspacePaths(workspaceDir) {
  const root = path.resolve(workspaceDir);
  return {
    root,
    inputDir: path.join(root, 'input'),
    outputDir: path.join(root, 'output'),
    historyDir: path.join(root, 'history'),
    stateFile: path.join(root, 'state.json'),
  };
}

export function loadState(workspaceDir, spec) {
  const { stateFile } = resolveWorkspacePaths(workspaceDir);
  const base = {
    schema: STATE_SCHEMA,
    romDir: '',
    defaultModel: 'dashscope:qwen-image-2.0-pro',
    categoryPrompts: { ...(spec?.defaultPrompts || {}) },
    items: {},
  };
  if (!fs.existsSync(stateFile)) return base;
  try {
    const parsed = JSON.parse(fs.readFileSync(stateFile, 'utf8'));
    return {
      ...base,
      ...parsed,
      categoryPrompts: {
        ...base.categoryPrompts,
        ...(parsed.categoryPrompts || {}),
      },
      items: parsed.items && typeof parsed.items === 'object' ? parsed.items : {},
    };
  } catch {
    return base;
  }
}

export function saveState(workspaceDir, state) {
  const { root, stateFile } = resolveWorkspacePaths(workspaceDir);
  fs.mkdirSync(root, { recursive: true });
  const tmp = `${stateFile}.tmp`;
  fs.writeFileSync(tmp, `${JSON.stringify(state, null, 2)}\n`, 'utf8');
  fs.renameSync(tmp, stateFile);
}

export function getEffectivePrompt(item, state, spec) {
  const rec = state?.items?.[item.id];
  if (rec && typeof rec.customPrompt === 'string' && rec.customPrompt.trim()) {
    return rec.customPrompt.trim();
  }
  const catOverride = state?.categoryPrompts?.[item.category];
  if (typeof catOverride === 'string' && catOverride.trim()) {
    return catOverride.trim();
  }
  return spec?.defaultPrompts?.[item.category] || '';
}

export function archiveExistingOutput(workspaceDir, item) {
  const { outputDir, historyDir } = resolveWorkspacePaths(workspaceDir);
  const currentPath = path.join(outputDir, item.targetPath);
  if (!fs.existsSync(currentPath)) return null;
  const stamp = new Date().toISOString().replace(/[:.]/g, '-').slice(0, 19);
  const ext = path.extname(item.targetName);
  const stem = path.basename(item.targetName, ext);
  const destDir = path.join(historyDir, item.id);
  fs.mkdirSync(destDir, { recursive: true });
  const destPath = path.join(destDir, `${stamp}_${stem}${ext}`);
  fs.copyFileSync(currentPath, destPath);
  return path.relative(historyDir, destPath).split(path.sep).join('/');
}

export function listAssetHistory(workspaceDir, item) {
  const { historyDir } = resolveWorkspacePaths(workspaceDir);
  const dir = path.join(historyDir, item.id);
  if (!fs.existsSync(dir)) return [];
  return fs
    .readdirSync(dir)
    .filter((fn) => !fn.startsWith('.'))
    .sort()
    .reverse()
    .map((fn) => ({
      filename: fn,
      relPath: `${item.id}/${fn}`,
    }));
}
