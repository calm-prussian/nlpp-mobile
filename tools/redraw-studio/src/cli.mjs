#!/usr/bin/env node
/**
 * Unified CLI for LovePlus Redraw Studio.
 *
 * Commands:
 *   extract   --rom <rom_dir> [--workspace ./workspace] [--category backgrounds,event_sprites,ui] [--tier 1]
 *   generate  [--workspace ./workspace] [--model dashscope:qwen-image-2.0-pro] [--only-rejected] [--limit N] [--dry-run]
 *   validate  [--workspace ./workspace | --output <extra_dir>] [--strict-exact]
 *   studio    [--workspace ./workspace] [--port 4318] [--no-open]
 */
import { spawn } from 'node:child_process';
import path from 'node:path';
import { loadStudioEnv, STUDIO_ROOT } from './env.mjs';
import { extractFromRom } from './extract.mjs';
import { runBatchGenerate } from './generate.mjs';
import { createStudioServer } from './server.mjs';
import { validateOutputDirectory } from './validate.mjs';

function parseArgs(argv) {
  const args = { _: [] };
  for (let i = 0; i < argv.length; i += 1) {
    const tok = argv[i];
    if (!tok.startsWith('--')) {
      args._.push(tok);
      continue;
    }
    const key = tok.slice(2);
    const next = argv[i + 1];
    if (next === undefined || next.startsWith('--')) {
      args[key] = true;
    } else {
      args[key] = next;
      i += 1;
    }
  }
  return args;
}

function splitList(val) {
  if (!val || typeof val !== 'string') return null;
  const list = val.split(',').map((s) => s.trim()).filter(Boolean);
  return list.length ? list : null;
}

function openBrowser(url) {
  try {
    if (process.platform === 'darwin') {
      spawn('open', [url], { stdio: 'ignore', detached: true }).unref();
    } else if (process.platform === 'win32') {
      spawn('cmd', ['/c', 'start', '', url], { stdio: 'ignore', detached: true }).unref();
    } else {
      spawn('xdg-open', [url], { stdio: 'ignore', detached: true }).unref();
    }
  } catch {
    // Non-fatal if browser open fails
  }
}

function printHelp() {
  console.log(`LovePlus Redraw Studio — 开源透明的高清重绘、对比审阅与规格校验工具

用法:
  node src/cli.mjs <command> [options]

命令:
  extract   从 rom/ 目录提取可重绘原图到 workspace/input/（自动支持散图 + .lpar + image-*.lpar）
            --rom <dir>           必填：已生成的 rom/ 目录路径
            --workspace <dir>     工作目录（默认 ./workspace）
            --category <list>     筛选分类：backgrounds,event_sprites,ui（逗号分隔）
            --subcategory <list>  筛选子分类（如 ShopRedraw,FoodHeaderArt,Schedule）
            --tier <list>         筛选分级：1（零风险整图替换）或 2（UI 图集对齐）
            --overwrite           覆盖 input/ 中已存在的原图

  generate  按 workspace/input/ 中保留的原图批量调用 AI 重绘到 workspace/output/
            --workspace <dir>     工作目录（默认 ./workspace）
            --model <p:m>         模型（如 dashscope:qwen-image-2.0-pro | seedream:... | openai:gpt-image-1 | gemini:...）
            --category <list>     仅生成指定分类
            --only-rejected       仅重绘在网页端标记为「需重绘 (rejected)」的图片
            --overwrite           覆盖已生成图片（默认断点续跑跳过已有图）
            --limit <N>           本次最多处理 N 张
            --concurrency <N>     并发数（默认 2）
            --dry-run             仅预览待处理队列，不发起任何 API 请求

  validate  严格按 spec/redraw-spec-v1.json 校验输出目录（文件名、路径、格式、分辨率、宽高比、透明通道）
            --workspace <dir>     校验 <workspace>/output/
            --output <dir>        直接校验指定 extra/ 目录
            --strict-exact        启用严格像素匹配（要求与推荐 WxH 完全一致）

  studio    启动本地审阅与重绘网页（仅监听 127.0.0.1，API Key 不离开本机）
            --workspace <dir>     工作目录（默认 ./workspace）
            --port <N>            端口号（默认 4318）
            --no-open             不自动打开浏览器
`);
}

async function main() {
  const args = parseArgs(process.argv.slice(2));
  const cmd = args._[0];
  if (!cmd || cmd === 'help' || args.help) {
    printHelp();
    return;
  }

  const env = loadStudioEnv();
  const defaultWs = env.REDRAW_WORKSPACE
    ? path.resolve(STUDIO_ROOT, env.REDRAW_WORKSPACE)
    : path.join(STUDIO_ROOT, 'workspace');
  const workspaceDir = typeof args.workspace === 'string' ? path.resolve(args.workspace) : defaultWs;

  if (cmd === 'extract') {
    if (typeof args.rom !== 'string') {
      console.error('错误: extract 需要指定 --rom <rom目录路径>');
      process.exit(2);
    }
    const rep = extractFromRom({
      romDir: args.rom,
      workspaceDir,
      categories: splitList(args.category),
      subcategories: splitList(args.subcategory),
      tiers: splitList(args.tier),
      ids: splitList(args.ids),
      overwrite: Boolean(args.overwrite),
      onProgress: (p) => {
        process.stdout.write(`\r提取进度: ${p.done}/${p.total} (新提取 ${p.extracted}, 跳过 ${p.skippedExisting}, 缺失 ${p.missingInRom})`);
      },
    });
    console.log('\n' + JSON.stringify(rep, null, 2));
    return;
  }

  if (cmd === 'generate') {
    const rep = await runBatchGenerate({
      workspaceDir,
      modelSpec: typeof args.model === 'string' ? args.model : null,
      categories: splitList(args.category),
      subcategories: splitList(args.subcategory),
      ids: splitList(args.ids),
      onlyRejected: Boolean(args['only-rejected']),
      overwrite: Boolean(args.overwrite),
      limit: Number(args.limit) || 0,
      concurrency: Number(args.concurrency) || 2,
      retries: args.retries !== undefined ? Number(args.retries) : 2,
      dryRun: Boolean(args['dry-run']),
      onProgress: (p) => {
        console.log(`[${p.completed}/${p.total}] 成功 ${p.succeeded} / 失败 ${p.failed} — ${p.currentId}`);
      },
    });
    console.log(JSON.stringify(rep, null, 2));
    if (!rep.dryRun && rep.failed > 0) process.exitCode = 1;
    return;
  }

  if (cmd === 'validate') {
    const rep = validateOutputDirectory({
      outputDir: typeof args.output === 'string' ? args.output : null,
      workspaceDir,
      strictExact: Boolean(args['strict-exact']),
      requireAllInputs: Boolean(args['require-all-inputs']),
    });
    console.log(JSON.stringify(rep, null, 2));
    if (!rep.ok) process.exitCode = 1;
    return;
  }

  if (cmd === 'studio') {
    const port = Number(args.port) || 4318;
    const app = createStudioServer({ workspaceDir, port });
    const info = await app.start();
    console.log(`LovePlus Redraw Studio 已启动: ${info.url}`);
    console.log(`工作目录: ${workspaceDir}`);
    console.log('仅绑定本机 127.0.0.1；按 Ctrl+C 停止服务。');
    if (!args['no-open']) openBrowser(info.url);
    return;
  }

  console.error(`未知命令: ${cmd}`);
  printHelp();
  process.exit(2);
}

main().catch((err) => {
  console.error(`错误: ${err?.message || err}`);
  process.exit(1);
});
