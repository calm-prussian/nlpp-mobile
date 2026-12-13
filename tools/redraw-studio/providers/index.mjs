/**
 * Unified provider registry. All outbound API requests happen exclusively inside
 * the 4 small modules imported below — nothing else in Redraw Studio calls external URLs.
 */
import * as seedream from './seedream.mjs';
import * as dashscope from './dashscope.mjs';
import * as openai from './openai.mjs';
import * as gemini from './gemini.mjs';

export const PROVIDERS = {
  seedream,
  dashscope,
  qwen: dashscope,
  wan: dashscope,
  openai,
  gemini,
};

export function listProviderCatalog() {
  return [dashscope, seedream, openai, gemini].map((p) => ({
    id: p.providerId,
    displayName: p.displayName,
    defaultModels: p.defaultModels,
  }));
}

export function parseModelSpec(modelSpec) {
  const raw = String(modelSpec || '').trim();
  const idx = raw.indexOf(':');
  if (idx <= 0) {
    throw new Error(`模型格式应为 <provider>:<modelId>，例如 dashscope:qwen-image-2.0-pro，当前为: ${raw}`);
  }
  const providerKey = raw.slice(0, idx).toLowerCase();
  const model = raw.slice(idx + 1).trim();
  const provider = PROVIDERS[providerKey];
  if (!provider) {
    throw new Error(`未知生图平台 "${providerKey}"，支持: dashscope(qwen/wan), seedream, openai, gemini`);
  }
  return { providerKey: provider.providerId, provider, model };
}
