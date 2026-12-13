/**
 * Loads and indexes tools/redraw-studio/spec/redraw-spec-v1.json.
 */
import fs from 'node:fs';
import path from 'node:path';
import { STUDIO_ROOT } from './env.mjs';

export const DEFAULT_SPEC_PATH = path.join(STUDIO_ROOT, 'spec', 'redraw-spec-v1.json');

export function inputRelPathForItem(item) {
  if (!item || !item.sourcePath) return null;
  if (item.sourceKind === 'rom_file') return item.sourcePath;
  if (item.sourceKind === 'rom_lpar') return `lpar/${item.sourcePath}.png`;
  if (item.sourceKind === 'rom_image_pack') return `images/${item.sourcePath}`;
  return null;
}

export function loadSpec(specPath = DEFAULT_SPEC_PATH) {
  if (!fs.existsSync(specPath)) {
    throw new Error(`找不到重绘规格表: ${specPath}`);
  }
  const raw = JSON.parse(fs.readFileSync(specPath, 'utf8'));
  if (raw.schema !== 'loveplus-redraw-spec-v1' || !Array.isArray(raw.items)) {
    throw new Error(`规格表格式无效: ${specPath}`);
  }
  const byId = new Map();
  const byTargetPath = new Map();
  const byTargetPathLower = new Map();
  const items = raw.items.map((it) => {
    const enriched = {
      ...it,
      inputRelPath: inputRelPathForItem(it),
    };
    byId.set(enriched.id, enriched);
    byTargetPath.set(enriched.targetPath, enriched);
    byTargetPathLower.set(enriched.targetPath.toLowerCase(), enriched);
    return enriched;
  });
  return {
    ...raw,
    items,
    byId,
    byTargetPath,
    byTargetPathLower,
  };
}

export function filterSpecItems(spec, { categories = null, subcategories = null, tiers = null, ids = null, onlyWithRomSource = false } = {}) {
  const catSet = categories?.length ? new Set(categories.map((s) => s.trim().toLowerCase())) : null;
  const subSet = subcategories?.length ? new Set(subcategories.map((s) => s.trim().toLowerCase())) : null;
  const tierSet = tiers?.length ? new Set(tiers.map((t) => Number(t))) : null;
  const idSet = ids?.length ? new Set(ids.map((s) => s.trim())) : null;

  return spec.items.filter((it) => {
    if (onlyWithRomSource && !it.inputRelPath) return false;
    if (catSet && !catSet.has(it.category.toLowerCase())) return false;
    if (subSet && !subSet.has(it.subcategory.toLowerCase())) return false;
    if (tierSet && !tierSet.has(Number(it.tier))) return false;
    if (idSet && !idSet.has(it.id) && !idSet.has(it.targetName) && !idSet.has(it.targetPath)) return false;
    return true;
  });
}
