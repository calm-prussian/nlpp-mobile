import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { extractFromRom } from '../src/extract.mjs';
import { runBatchGenerate } from '../src/generate.mjs';
import { inspectImageBuffer } from '../src/image-info.mjs';
import { createStudioServer } from '../src/server.mjs';
import { loadSpec } from '../src/spec.mjs';
import { loadState, saveState } from '../src/state.mjs';
import { validateOutputDirectory } from '../src/validate.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const STUDIO_ROOT = path.resolve(HERE, '..');
const REPO_ROOT = path.resolve(STUDIO_ROOT, '..', '..');

/** Build a valid minimal PNG header buffer (IHDR + IEND) with arbitrary width, height, and colorType. */
function makeMinimalPng(width, height, colorType = 6) {
  const sig = Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
  const ihdrData = Buffer.alloc(13);
  ihdrData.writeUInt32BE(width, 0);
  ihdrData.writeUInt32BE(height, 4);
  ihdrData[8] = 8; // bit depth
  ihdrData[9] = colorType; // 6 = RGBA, 2 = RGB
  const ihdrLen = Buffer.alloc(4);
  ihdrLen.writeUInt32BE(13, 0);
  const ihdr = Buffer.concat([ihdrLen, Buffer.from('IHDR'), ihdrData, Buffer.alloc(4)]);
  const iend = Buffer.concat([Buffer.alloc(4), Buffer.from('IEND'), Buffer.alloc(4)]);
  return Buffer.concat([sig, ihdr, iend]);
}

/** Build a valid minimal JPEG SOF0 header buffer with arbitrary width and height. */
function makeMinimalJpeg(width, height) {
  const sof = Buffer.alloc(19);
  sof[0] = 0xff;
  sof[1] = 0xd8; // SOI
  sof[2] = 0xff;
  sof[3] = 0xc0; // SOF0
  sof.writeUInt16BE(11, 4); // length
  sof[6] = 8; // precision
  sof.writeUInt16BE(height, 7);
  sof.writeUInt16BE(width, 9);
  sof[11] = 3; // components
  sof[17] = 0xff;
  sof[18] = 0xd9; // EOI
  return sof;
}

test('spec/redraw-spec-v1.json loads cleanly with complete categories and zero personal paths', () => {
  const spec = loadSpec();
  assert.equal(spec.schema, 'loveplus-redraw-spec-v1');
  assert.ok(spec.items.length >= 2600);
  assert.ok(spec.categoryCounts.backgrounds >= 1300);
  assert.ok(spec.categoryCounts.event_sprites >= 490);
  assert.ok(spec.categoryCounts.ui >= 800);
  for (const it of spec.items) {
    assert.ok(!it.sourcePath.startsWith('/Users/'), `Leaked personal path: ${it.sourcePath}`);
    assert.ok(!it.targetPath.startsWith('/'), `Absolute targetPath: ${it.targetPath}`);
  }
});

test('image-info parses PNG (RGBA / RGB) and JPEG dimensions & alpha accurately', () => {
  const rgbaPng = inspectImageBuffer(makeMinimalPng(1024, 2048, 6));
  assert.deepEqual(rgbaPng, { format: 'png', width: 1024, height: 2048, hasAlpha: true });

  const rgbPng = inspectImageBuffer(makeMinimalPng(512, 512, 2));
  assert.deepEqual(rgbPng, { format: 'png', width: 512, height: 512, hasAlpha: false });

  const jpg = inspectImageBuffer(makeMinimalJpeg(941, 1672));
  assert.deepEqual(jpg, { format: 'jpg', width: 941, height: 1672, hasAlpha: false });
});

test('extractFromRom extracts rom_file, rom_lpar, and rom_image_pack cleanly', () => {
  const realRom = path.join(REPO_ROOT, 'resource/rom');
  if (!fs.existsSync(path.join(realRom, 'rom-index.json'))) {
    return; // Skip only when local ROM is absent (e.g. CI without ROM)
  }
  const spec = loadSpec();
  const oneBg = spec.items.find((it) => it.sourceKind === 'rom_file' && it.category === 'backgrounds');
  const oneLpar = spec.items.find((it) => it.sourceKind === 'rom_lpar');
  const oneImgPack = spec.items.find((it) => it.sourceKind === 'rom_image_pack');
  assert.ok(oneBg && oneLpar && oneImgPack);

  const tmpWs = fs.mkdtempSync(path.join(os.tmpdir(), 'lp-redraw-extract-'));
  try {
    const rep = extractFromRom({
      romDir: realRom,
      workspaceDir: tmpWs,
      ids: [oneBg.id, oneLpar.id, oneImgPack.id],
    });
    assert.equal(rep.extracted, 3);
    assert.equal(rep.missingInRom, 0);
    for (const it of [oneBg, oneLpar, oneImgPack]) {
      const f = path.join(tmpWs, 'input', it.inputRelPath);
      assert.ok(fs.existsSync(f) && fs.statSync(f).size > 0, `Missing extracted file: ${f}`);
    }
  } finally {
    fs.rmSync(tmpWs, { recursive: true, force: true });
  }
});

test('validateOutputDirectory catches wrong names, disguised formats, bad ratios, and missing alpha', () => {
  const spec = loadSpec();
  const bgItem = spec.items.find((it) => it.category === 'backgrounds');
  const shopItem = spec.items.find((it) => it.subcategory === 'ShopRedraw' && it.requireAlpha);
  assert.ok(bgItem && shopItem);

  const tmpOut = fs.mkdtempSync(path.join(os.tmpdir(), 'lp-redraw-val-'));
  try {
    // 1) Valid BG JPG + valid ShopRedraw RGBA PNG -> must PASS
    const bgPath = path.join(tmpOut, bgItem.targetPath);
    const shopPath = path.join(tmpOut, shopItem.targetPath);
    fs.mkdirSync(path.dirname(bgPath), { recursive: true });
    fs.mkdirSync(path.dirname(shopPath), { recursive: true });
    fs.writeFileSync(bgPath, makeMinimalJpeg(bgItem.targetWidth, bgItem.targetHeight));
    fs.writeFileSync(shopPath, makeMinimalPng(shopItem.targetWidth, shopItem.targetHeight, 6));

    const okRep = validateOutputDirectory({ outputDir: tmpOut });
    assert.equal(okRep.ok, true, JSON.stringify(okRep.errors));
    assert.equal(okRep.validCount, 2);

    // 2) Unknown / typo filename -> must FAIL
    const typoPath = path.join(tmpOut, 'HighDefinition/Backgrounds/wrong_name_999.jpg');
    fs.writeFileSync(typoPath, makeMinimalJpeg(941, 1672));
    const typoRep = validateOutputDirectory({ outputDir: tmpOut });
    assert.equal(typoRep.ok, false);
    assert.ok(typoRep.errors.some((e) => e.type === 'unexpected_path'));
    fs.unlinkSync(typoPath);

    // 3) PNG bytes disguised inside .jpg -> must FAIL
    fs.writeFileSync(bgPath, makeMinimalPng(bgItem.targetWidth, bgItem.targetHeight, 2));
    const fmtRep = validateOutputDirectory({ outputDir: tmpOut });
    assert.equal(fmtRep.ok, false);
    assert.ok(fmtRep.errors.some((e) => e.message.includes('实际图片格式为 PNG')));
    fs.writeFileSync(bgPath, makeMinimalJpeg(bgItem.targetWidth, bgItem.targetHeight));

    // 4) Missing Alpha channel + below 512px on ShopRedraw -> must FAIL both rules
    fs.writeFileSync(shopPath, makeMinimalPng(256, 256, 2));
    const shopRep = validateOutputDirectory({ outputDir: tmpOut });
    assert.equal(shopRep.ok, false);
    assert.ok(shopRep.errors.some((e) => e.message.includes('Alpha') && e.message.includes('低于最低要求')));
  } finally {
    fs.rmSync(tmpOut, { recursive: true, force: true });
  }
});

test('runBatchGenerate respects deleted input/ files and --only-rejected filtering (dry-run)', async () => {
  const spec = loadSpec();
  const [a, b] = spec.items.filter((it) => it.category === 'backgrounds' && it.inputRelPath).slice(0, 2);
  const tmpWs = fs.mkdtempSync(path.join(os.tmpdir(), 'lp-redraw-gen-'));
  try {
    // Only put `a` in input/ (simulating user deleting everything else)
    const inA = path.join(tmpWs, 'input', a.inputRelPath);
    fs.mkdirSync(path.dirname(inA), { recursive: true });
    fs.writeFileSync(inA, makeMinimalJpeg(400, 240));

    const dry1 = await runBatchGenerate({ workspaceDir: tmpWs, dryRun: true, modelSpec: 'dashscope:qwen-image-2.0-pro' });
    assert.equal(dry1.queuedCount, 1);
    assert.equal(dry1.sample[0].id, a.id);

    // Write existing output for `a` and mark approved -> dryRun should queue 0
    const outA = path.join(tmpWs, 'output', a.targetPath);
    fs.mkdirSync(path.dirname(outA), { recursive: true });
    fs.writeFileSync(outA, makeMinimalJpeg(a.targetWidth, a.targetHeight));
    const st = loadState(tmpWs, spec);
    st.items[a.id] = { status: 'approved' };
    saveState(tmpWs, st);

    const dry2 = await runBatchGenerate({ workspaceDir: tmpWs, dryRun: true, modelSpec: 'dashscope:qwen-image-2.0-pro' });
    assert.equal(dry2.queuedCount, 0);

    // Mark `a` rejected -> --only-rejected queues `a` again!
    st.items[a.id] = { status: 'rejected', customPrompt: '增强天空云层细节' };
    saveState(tmpWs, st);
    const dry3 = await runBatchGenerate({
      workspaceDir: tmpWs,
      dryRun: true,
      onlyRejected: true,
      modelSpec: 'dashscope:qwen-image-2.0-pro',
    });
    assert.equal(dry3.queuedCount, 1);
    assert.equal(dry3.sample[0].id, a.id);
    assert.notEqual(dry3.sample[0].id, b.id);
  } finally {
    fs.rmSync(tmpWs, { recursive: true, force: true });
  }
});

test('local web studio server serves bootstrap/update/validate APIs without leaking API keys', async () => {
  const spec = loadSpec();
  const sampleItem = spec.items[0];
  const tmpWs = fs.mkdtempSync(path.join(os.tmpdir(), 'lp-redraw-srv-'));
  const prevKey = process.env.ARK_API_KEY;
  process.env.ARK_API_KEY = 'SUPER_SECRET_SHOULD_NEVER_LEAK';
  const app = createStudioServer({ workspaceDir: tmpWs, port: 0 });
  const { url } = await app.start();
  try {
    const bootRes = await fetch(`${url}/api/bootstrap`);
    assert.equal(bootRes.status, 200);
    const bootText = await bootRes.text();
    assert.ok(!bootText.includes('SUPER_SECRET_SHOULD_NEVER_LEAK'), 'API key must NEVER appear in API responses!');
    const boot = JSON.parse(bootText);
    assert.equal(boot.envReady.seedream, true);
    assert.equal(boot.totalAssets, spec.totalAssets);

    // Update status + per-image custom prompt
    const updRes = await fetch(`${url}/api/item-update`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ id: sampleItem.id, status: 'rejected', customPrompt: '更柔和的夕阳光线', note: '天空偏灰' }),
    });
    assert.equal(updRes.status, 200);
    const upd = await updRes.json();
    assert.equal(upd.item.status, 'rejected');
    assert.equal(upd.effectivePrompt, '更柔和的夕阳光线');

    // CSV download endpoint works
    const csvRes = await fetch(`${url}/spec/redraw-spec.csv`);
    assert.equal(csvRes.status, 200);
    const csvHead = (await csvRes.text()).slice(0, 120);
    assert.ok(csvHead.includes('source_path') && csvHead.includes('target_path'));

    // Validate endpoint works
    const valRes = await fetch(`${url}/api/validate`);
    assert.equal(valRes.status, 200);
    const val = await valRes.json();
    assert.equal(val.ok, true);
  } finally {
    if (prevKey === undefined) delete process.env.ARK_API_KEY;
    else process.env.ARK_API_KEY = prevKey;
    await new Promise((resolve) => app.server.close(resolve));
    fs.rmSync(tmpWs, { recursive: true, force: true });
  }
});
