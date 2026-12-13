/**
 * Extracts redrawable original images from a user's rebuilt `rom/` directory into `workspace/input/`.
 *
 * Supports all 3 ROM storage kinds transparently using pure Node.js (zero external deps):
 *   - rom_file       : direct file copy from rom/<sourcePath>
 *   - rom_lpar       : byte-range read from rom/rom-index.json + rom/packs/*.lpar
 *   - rom_image_pack : byte-range read from rom/images/all/index.json + image-*.lpar
 */
import fs from 'node:fs';
import path from 'node:path';
import { filterSpecItems, loadSpec } from './spec.mjs';
import { loadState, resolveWorkspacePaths, saveState } from './state.mjs';

function readSlice(filePath, offset, length) {
  const fd = fs.openSync(filePath, 'r');
  try {
    const buf = Buffer.allocUnsafe(length);
    const bytesRead = fs.readSync(fd, buf, 0, length, offset);
    return bytesRead === length ? buf : buf.subarray(0, bytesRead);
  } finally {
    fs.closeSync(fd);
  }
}

export function extractFromRom({
  romDir,
  workspaceDir,
  specPath,
  categories = null,
  subcategories = null,
  tiers = null,
  ids = null,
  overwrite = false,
  onProgress = null,
}) {
  const romRoot = path.resolve(romDir);
  if (!fs.existsSync(romRoot) || !fs.statSync(romRoot).isDirectory()) {
    throw new Error(`找不到有效的 rom/ 目录: ${romRoot}`);
  }
  const romIndexFile = path.join(romRoot, 'rom-index.json');
  if (!fs.existsSync(romIndexFile)) {
    throw new Error(`rom 目录缺少 rom-index.json: ${romRoot}（请先用 NLPPResourceBuilder 第 3 步生成 rom/）`);
  }

  const spec = loadSpec(specPath);
  const targets = filterSpecItems(spec, { categories, subcategories, tiers, ids, onlyWithRomSource: true });
  const { inputDir } = resolveWorkspacePaths(workspaceDir);
  fs.mkdirSync(inputDir, { recursive: true });

  const romIndex = JSON.parse(fs.readFileSync(romIndexFile, 'utf8'));
  const lparMap = new Map((romIndex.entries || []).map((e) => [e.resource, e]));

  const imgIdxFile = path.join(romRoot, 'images/all/index.json');
  const imgPackMap = fs.existsSync(imgIdxFile)
    ? new Map((JSON.parse(fs.readFileSync(imgIdxFile, 'utf8')).entries || []).map((e) => [e.path, e]))
    : new Map();

  let extracted = 0;
  let skippedExisting = 0;
  let missingInRom = 0;
  const missingSamples = [];

  for (let i = 0; i < targets.length; i += 1) {
    const item = targets[i];
    const dest = path.join(inputDir, item.inputRelPath);
    if (!overwrite && fs.existsSync(dest) && fs.statSync(dest).size > 0) {
      skippedExisting += 1;
      continue;
    }

    let payload = null;
    if (item.sourceKind === 'rom_file') {
      const src = path.join(romRoot, item.sourcePath);
      if (fs.existsSync(src)) {
        fs.mkdirSync(path.dirname(dest), { recursive: true });
        fs.copyFileSync(src, dest);
        extracted += 1;
        continue;
      }
    } else if (item.sourceKind === 'rom_lpar') {
      const rec = lparMap.get(item.sourcePath);
      if (rec) {
        const relPack = String(rec.pack || '').replace(/^rom\//, '');
        const packFile = path.join(romRoot, relPack);
        if (fs.existsSync(packFile)) {
          payload = readSlice(packFile, Number(rec.offset), Number(rec.length));
        }
      }
    } else if (item.sourceKind === 'rom_image_pack') {
      const rec = imgPackMap.get(item.sourcePath);
      if (rec) {
        const packFile = path.join(romRoot, 'images/all', String(rec.pack || ''));
        if (fs.existsSync(packFile)) {
          payload = readSlice(packFile, Number(rec.offset), Number(rec.length));
        }
      }
    }

    if (payload && payload.length > 0) {
      fs.mkdirSync(path.dirname(dest), { recursive: true });
      fs.writeFileSync(dest, payload);
      extracted += 1;
    } else {
      missingInRom += 1;
      if (missingSamples.length < 15) missingSamples.push(`${item.id} (${item.sourceKind}: ${item.sourcePath})`);
    }

    if (onProgress && ((i + 1) % 100 === 0 || i + 1 === targets.length)) {
      onProgress({ done: i + 1, total: targets.length, extracted, skippedExisting, missingInRom });
    }
  }

  const state = loadState(workspaceDir, spec);
  state.romDir = romRoot;
  saveState(workspaceDir, state);

  return {
    workspaceDir: path.resolve(workspaceDir),
    inputDir,
    romDir: romRoot,
    matchedSpecItems: targets.length,
    extracted,
    skippedExisting,
    missingInRom,
    missingSamples,
  };
}
