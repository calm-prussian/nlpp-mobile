/**
 * OpenAI & OpenAI-compatible image editing provider (gpt-image-1, etc.).
 * Sends requests ONLY to OPENAI_BASE_URL/images/edits using OPENAI_API_KEY.
 */
const DEFAULT_BASE_URL = 'https://api.openai.com/v1';

export const providerId = 'openai';
export const displayName = 'OpenAI / 兼容接口 (gpt-image-1)';
export const defaultModels = ['gpt-image-1', 'gpt-image-1-mini'];

function pickOpenAiSize(width, height) {
  if (!width || !height) return 'auto';
  const ratio = width / height;
  if (ratio > 1.25) return '1536x1024';
  if (ratio < 0.8) return '1024x1536';
  return '1024x1024';
}

export async function generateImage({ env, model, prompt, inputBuffer, inputMime, width, height, requireAlpha, timeoutMs = 180000 }) {
  const apiKey = env.OPENAI_API_KEY;
  if (!apiKey) {
    throw new Error('未配置 OPENAI_API_KEY（请在 tools/redraw-studio/.env 中设置 OpenAI API Key）');
  }
  const baseUrl = (env.OPENAI_BASE_URL || DEFAULT_BASE_URL).replace(/\/+$/, '');

  const form = new FormData();
  form.append('model', model || defaultModels[0]);
  form.append('prompt', prompt);
  form.append('size', pickOpenAiSize(width, height));
  if (requireAlpha) {
    form.append('background', 'transparent');
    form.append('output_format', 'png');
  }
  const ext = inputMime === 'image/jpeg' ? 'jpg' : 'png';
  form.append('image', new Blob([inputBuffer], { type: inputMime || 'image/png' }), `source.${ext}`);

  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const res = await fetch(`${baseUrl}/images/edits`, {
      method: 'POST',
      headers: { Authorization: `Bearer ${apiKey}` },
      body: form,
      signal: controller.signal,
    });
    const text = await res.text();
    let data;
    try {
      data = text ? JSON.parse(text) : {};
    } catch {
      data = { raw: text.slice(0, 400) };
    }
    if (!res.ok) {
      const msg = data.error?.message || data.message || `HTTP ${res.status}`;
      const err = new Error(`OpenAI 请求失败: ${msg}`);
      err.retryable = res.status === 429 || res.status >= 500;
      throw err;
    }
    const item = (data.data || []).find((x) => x.b64_json || x.url);
    if (!item) {
      throw new Error(`OpenAI 响应未包含图片: ${JSON.stringify(data).slice(0, 300)}`);
    }
    if (item.b64_json) {
      return Buffer.from(item.b64_json, 'base64');
    }
    const imgRes = await fetch(item.url, { signal: controller.signal });
    if (!imgRes.ok) throw new Error(`下载 OpenAI 生成图失败: HTTP ${imgRes.status}`);
    return Buffer.from(await imgRes.arrayBuffer());
  } finally {
    clearTimeout(timer);
  }
}
