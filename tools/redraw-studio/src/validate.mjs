/**
 * Strict specification validator for `workspace/output/` (or any candidate `extra/` directory).
 *
 * Enforces every rule in `redraw-spec-v1.json`:
 *   - Exact target path & filename (rejects typos, wrong folders, or unknown files)
 *   - Exact image binary format matching extension & spec (jpg vs png; catches PNG-disguised-as-JPG)
 *   - Resolution bounds (minLongEdge / maxLongEdge, or exact WxH in strictExact mode)
 *   - Aspect ratio tolerance (especially Unity C# 1.5% limit on ShopRedraw & FoodHeaderArt)
 *   - Alpha channel presence when requireAlpha is true
 */
import fs from 'node:fs';
import path from 'node:path';
import { inspectImageFile } from './image-info.mjs';
import { loadSpec } from './spec.mjs';
import { resolveWorkspacePaths } from './state.mjs';

const IGNORED_FILES = new Set(['.DS_Store', 'Thumbs.db']);

function walkFiles(rootDir, baseDir = rootDir, out = []) {
  if (!fs.existsSync(rootDir)) return out;
  for (const entry of fs.readdirSync(rootDir, { withFileTypes: true })) {
    if (IGNORED_FILES.has(entry.name) || entry.name.startsWith('._')) continue;
    const full = path.join(rootDir, entry.name);
    if (entry.isDirectory()) {
      walkFiles(full, baseDir, out);
    } else if (entry.isFile()) {
      const rel = path.relative(baseDir, full).split(path.sep).join('/');
      out.push({ full, rel });
    }
  }
  return out;
}

export function validateSingleAsset(filePath, item, { strictExact = false } = {}) {
  const issues = [];
  if (!fs.existsSync(filePath)) {
    return { ok: false, exists: false, issues: ['输出文件不存在'] };
  }
  const info = inspectImageFile(filePath);
  if (!info) {
    return { ok: false, exists: true, issues: ['无法解析图片文件头（文件可能已损坏或为空）'] };
  }

  const expectedFmt = item.format === 'jpeg' ? 'jpg' : item.format;
  if (info.format !== expectedFmt) {
    issues.push(`实际图片格式为 ${info.format.toUpperCase()}，但规格要求为 ${expectedFmt.toUpperCase()}（不能仅修改后缀名）`);
  }

  const longEdge = Math.max(info.width, info.height);
  if (strictExact) {
    if (info.width !== item.targetWidth || info.height !== item.targetHeight) {
      issues.push(`分辨率为 ${info.width}x${info.height}，严格模式要求 ${item.targetWidth}x${item.targetHeight}`);
    }
  } else {
    if (longEdge < item.minLongEdge) {
      issues.push(`长边 ${longEdge}px 低于最低要求 ${item.minLongEdge}px（推荐 ${item.targetWidth}x${item.targetHeight}）`);
    }
    if (longEdge > item.maxLongEdge) {
      issues.push(`长边 ${longEdge}px 超过显存安全上限 ${item.maxLongEdge}px（推荐 ${item.targetWidth}x${item.targetHeight}）`);
    }
    const targetRatio = item.targetWidth / item.targetHeight;
    const actualRatio = info.width / info.height;
    const ratioDiff = Math.abs(actualRatio - targetRatio);
    const relDiff = Math.abs(actualRatio / targetRatio - 1);
    const tol = Number(item.aspectTolerance || 0.02);
    if (ratioDiff > tol && relDiff > tol) {
      issues.push(
        `宽高比偏移过大：当前 ${info.width}x${info.height} (${actualRatio.toFixed(3)})，` +
          `规格期望 ${item.targetWidth}x${item.targetHeight} (${targetRatio.toFixed(3)})，误差上限 ${(tol * 100).toFixed(1)}%`
      );
    }
  }

  if (item.requireAlpha && !info.hasAlpha) {
    issues.push('规格要求包含透明通道 (Alpha)，但当前图片无透明通道');
  }

  return {
    ok: issues.length === 0,
    exists: true,
    info,
    issues,
  };
}

export function validateOutputDirectory({ outputDir, workspaceDir = null, specPath, strictExact = false, requireAllInputs = false }) {
  const spec = loadSpec(specPath);
  const resolvedOut = path.resolve(outputDir || resolveWorkspacePaths(workspaceDir).outputDir);
  const files = walkFiles(resolvedOut);

  const errors = [];
  const validItems = [];
  const seenTargets = new Set();

  for (const { full, rel } of files) {
    const normalizedRel = rel.startsWith('extra/') ? rel.slice(6) : rel;
    let specItem = spec.byTargetPath.get(normalizedRel);
    if (!specItem) {
      const ciMatch = spec.byTargetPathLower.get(normalizedRel.toLowerCase());
      if (ciMatch) {
        errors.push({
          type: 'case_mismatch',
          path: rel,
          expectedPath: ciMatch.targetPath,
          message: `路径大小写不匹配：当前 "${normalizedRel}"，规格要求 "${ciMatch.targetPath}"`,
        });
      } else {
        errors.push({
          type: 'unexpected_path',
          path: rel,
          message: `文件名或路径不在官方可重绘规格表内："${normalizedRel}"（游戏不会加载此文件）`,
        });
      }
      continue;
    }

    seenTargets.add(specItem.id);
    const check = validateSingleAsset(full, specItem, { strictExact });
    if (!check.ok) {
      errors.push({
        type: 'spec_violation',
        id: specItem.id,
        path: rel,
        actual: check.info ? `${check.info.width}x${check.info.height} ${check.info.format}` : 'invalid',
        expected: `${specItem.targetWidth}x${specItem.targetHeight} ${specItem.format}`,
        message: check.issues.join('；'),
      });
    } else {
      validItems.push({
        id: specItem.id,
        path: normalizedRel,
        width: check.info.width,
        height: check.info.height,
        format: check.info.format,
        bytes: check.info.bytes,
      });
    }
  }

  // Optionally check if any image present in workspace/input/ has not yet been generated
  const missingFromInput = [];
  if (workspaceDir) {
    const { inputDir } = resolveWorkspacePaths(workspaceDir);
    if (fs.existsSync(inputDir)) {
      for (const item of spec.items) {
        if (!item.inputRelPath) continue;
        if (fs.existsSync(path.join(inputDir, item.inputRelPath)) && !seenTargets.has(item.id)) {
          missingFromInput.push({ id: item.id, targetPath: item.targetPath, inputRelPath: item.inputRelPath });
        }
      }
    }
  }
  if (requireAllInputs && missingFromInput.length > 0) {
    errors.push({
      type: 'missing_outputs',
      path: '(input vs output)',
      message: `input/ 中还有 ${missingFromInput.length} 张待重绘图片尚未生成到 output/`,
    });
  }

  return {
    ok: errors.length === 0,
    outputDir: resolvedOut,
    scannedFiles: files.length,
    validCount: validItems.length,
    errorCount: errors.length,
    totalSpecCount: spec.totalAssets,
    missingFromInputCount: missingFromInput.length,
    missingFromInputSample: missingFromInput.slice(0, 20),
    errors,
  };
}
