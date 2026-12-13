/**
 * Volcengine Ark Seedream provider (doubao-seedream-5-0-pro / flash / lite / 4-5).
 * Sends requests ONLY to ARK_BASE_URL/images/generations using ARK_API_KEY.
 */
const DEFAULT_BASE_URL = 'https://ark.cn-beijing.volces.com/api/v3';

const SUPPORTS_OUTPUT_FORMAT = new Set([
  'doubao-seedream-5-0-pro-260628',
  'doubao-seedream-5-0-260128',
  'doubao-seedream-5-0-lite-260128',
  'doubao-seedream-5-0-flash-260915',
]);

export const providerId = 'seedream';
export const displayName = '火山方舟 Seedream (豆包)';
export const defaultModels = [
  'doubao-seedream-5-0-pro-260628',
  'doubao-seedream-5-0-flash-260915',
  'doubao-seedream-5-0-lite-260128',
  'doubao-seedream-4-5-251128',
];

export async function generateImage({ env, model, prompt, inputDataUri, referenceDataUri, width, height, format, seed, timeoutMs = 180000 }) {
  const apiKey = env.ARK_API_KEY;
  if (!apiKey) {
    throw new Error('未配置 ARK_API_KEY（请在 tools/redraw-studio/.env 中设置火山方舟 API Key）');
  }
  const baseUrl = (env.ARK_BASE_URL || DEFAULT_BASE_URL).replace(/\/+$/, '');
  const images = [inputDataUri];
  if (referenceDataUri) images.push(referenceDataUri);

  const payload = {
    model: model || defaultModels[0],
    prompt,
    image: images,
    response_format: 'b64_json',
    watermark: false,
  };
  if (width && height) {
    payload.size = `${width}x${height}`;
  }
  if (SUPPORTS_OUTPUT_FORMAT.has(payload.model) && (format === 'png' || format === 'jpeg' || format === 'jpg')) {
    payload.output_format = format === 'jpg' ? 'jpeg' : format;
  }
  if (seed !== undefined && seed !== null && seed !== '') {
    payload.seed = Number(seed);
  }

  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const res = await fetch(`${baseUrl}/images/generations`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Authorization: `Bearer ${apiKey}`,
      },
      body: JSON.stringify(payload),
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
      const err = new Error(`Seedream 请求失败: ${msg}`);
      err.retryable = res.status === 429 || res.status >= 500;
      throw err;
    }
    const item = (data.data || []).find((x) => x.b64_json || x.url);
    if (!item) {
      throw new Error(`Seedream 响应未包含图片: ${JSON.stringify(data).slice(0, 300)}`);
    }
    if (item.b64_json) {
      return Buffer.from(item.b64_json, 'base64');
    }
    const imgRes = await fetch(item.url, { signal: controller.signal });
    if (!imgRes.ok) throw new Error(`下载 Seedream 生成图失败: HTTP ${imgRes.status}`);
    return Buffer.from(await imgRes.arrayBuffer());
  } finally {
    clearTimeout(timer);
  }
}
