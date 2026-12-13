/**
 * Aliyun DashScope provider (Qwen-Image 2.0 / Wan 2.7 / Wan 2.6).
 * Sends requests ONLY to ALIYUN_BASE_URL/services/aigc/multimodal-generation/generation using ALIYUN_API_KEY.
 */
const DEFAULT_BASE_URL = 'https://dashscope.aliyuncs.com/api/v1';

export const providerId = 'dashscope';
export const displayName = '阿里云百炼 (Qwen-Image / Wan)';
export const defaultModels = [
  'qwen-image-2.0-pro',
  'qwen-image-2.0',
  'wan2.7-image-pro',
  'wan2.6-image',
];

export async function generateImage({ env, model, prompt, negativePrompt, inputDataUri, referenceDataUri, width, height, seed, timeoutMs = 180000 }) {
  const apiKey = env.ALIYUN_API_KEY;
  if (!apiKey) {
    throw new Error('未配置 ALIYUN_API_KEY（请在 tools/redraw-studio/.env 中设置阿里云百炼 API Key）');
  }
  const baseUrl = (env.ALIYUN_BASE_URL || DEFAULT_BASE_URL).replace(/\/+$/, '');
  const content = [{ image: inputDataUri }];
  if (referenceDataUri) content.push({ image: referenceDataUri });
  content.push({ text: prompt });

  const parameters = {
    n: 1,
    watermark: false,
  };
  if (width && height) {
    // DashScope uses '*' separator for explicit pixel dimensions
    parameters.size = `${width}*${height}`;
  }
  if (seed !== undefined && seed !== null && seed !== '') {
    parameters.seed = Number(seed);
  }
  if (negativePrompt) {
    parameters.negative_prompt = negativePrompt;
  }

  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const res = await fetch(`${baseUrl}/services/aigc/multimodal-generation/generation`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Authorization: `Bearer ${apiKey}`,
      },
      body: JSON.stringify({
        model: model || defaultModels[0],
        input: { messages: [{ role: 'user', content }] },
        parameters,
      }),
      signal: controller.signal,
    });
    const text = await res.text();
    let data;
    try {
      data = text ? JSON.parse(text) : {};
    } catch {
      data = { raw: text.slice(0, 400) };
    }
    if (!res.ok || (data.code && data.code !== 200)) {
      const msg = data.message || data.error?.message || `HTTP ${res.status}`;
      const err = new Error(`DashScope 请求失败: ${msg}`);
      err.retryable = res.status === 429 || res.status >= 500 || data.code === 429;
      throw err;
    }
    const choices = data.output?.choices || [];
    const imgItem = choices.flatMap((c) => c.message?.content || []).find((x) => x.image);
    if (!imgItem?.image) {
      throw new Error(`DashScope 响应未包含图片: ${JSON.stringify(data).slice(0, 300)}`);
    }
    if (String(imgItem.image).startsWith('data:')) {
      const b64 = String(imgItem.image).split(',', 2)[1] || '';
      return Buffer.from(b64, 'base64');
    }
    const imgRes = await fetch(imgItem.image, { signal: controller.signal });
    if (!imgRes.ok) throw new Error(`下载 DashScope 生成图失败: HTTP ${imgRes.status}`);
    return Buffer.from(await imgRes.arrayBuffer());
  } finally {
    clearTimeout(timer);
  }
}
