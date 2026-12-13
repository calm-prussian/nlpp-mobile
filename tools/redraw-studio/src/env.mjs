/**
 * Minimal zero-dependency .env loader.
 * Reads ONLY local `.env` / `.env.local` in tools/redraw-studio/ and merges into a plain object
 * (never overrides already-set process.env variables, never writes or transmits credentials).
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const STUDIO_ROOT = path.resolve(HERE, '..');

function parseEnvText(text) {
  const out = {};
  for (const rawLine of text.split(/\r?\n/)) {
    const line = rawLine.trim();
    if (!line || line.startsWith('#')) continue;
    const eq = line.indexOf('=');
    if (eq <= 0) continue;
    const key = line.slice(0, eq).trim();
    let val = line.slice(eq + 1).trim();
    if ((val.startsWith('"') && val.endsWith('"')) || (val.startsWith("'") && val.endsWith("'"))) {
      val = val.slice(1, -1);
    }
    out[key] = val;
  }
  return out;
}

export function loadStudioEnv(rootDir = STUDIO_ROOT) {
  const merged = {};
  for (const filename of ['.env', '.env.local']) {
    const filePath = path.join(rootDir, filename);
    if (fs.existsSync(filePath)) {
      Object.assign(merged, parseEnvText(fs.readFileSync(filePath, 'utf8')));
    }
  }
  // Explicit shell environment variables take highest priority
  for (const [k, v] of Object.entries(process.env)) {
    if (v !== undefined) merged[k] = v;
  }
  return merged;
}

export function getEnvStatus(env) {
  return {
    seedream: Boolean(env.ARK_API_KEY),
    dashscope: Boolean(env.ALIYUN_API_KEY),
    openai: Boolean(env.OPENAI_API_KEY),
    gemini: Boolean(env.GEMINI_API_KEY),
    defaultModel: env.REDRAW_DEFAULT_MODEL || 'dashscope:qwen-image-2.0-pro',
  };
}
