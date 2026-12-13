/**
 * Google Gemini native image generation provider (gemini-2.5-flash-image, etc.).
 * Sends requests ONLY to GEMINI_BASE_URL/models/{model}:generateContent using GEMINI_API_KEY.
 */
const DEFAULT_BASE_URL = 'https://generativelanguage.googleapis.com/v1beta';

export const providerId = 'gemini';
export const displayName = 'Google Gemini (Native Image)';
export const defaultModels = ['gemini-2.5-flash-image', 'gemini-3-pro-image-preview'];

export async function generateImage({ env, model, prompt, inputBuffer, inputMime, referenceBuffer, referenceMime, timeoutMs = 180000 }) {
  const apiKey = env.GEMINI_API_KEY;
  if (!apiKey) {
    throw new Error('未配置 GEMINI_API_KEY（请在 tools/redraw-studio/.env 中设置 Google Gemini API Key）');
  }
  const baseUrl = (env.GEMINI_BASE_URL || DEFAULT_BASE_URL).replace(/\/+$/, '');
  const modelId = model || defaultModels[0];

  const parts = [
    {
      inlineData: {
        mimeType: inputMime || 'image/png',
        data: inputBuffer.toString('base64'),
      },
    },
  ];
  if (referenceBuffer) {
    parts.push({
      inlineData: {
        mimeType: referenceMime || 'image/png',
        data: referenceBuffer.toString('base64'),
      },
    });
  }
  parts.push({ text: prompt });

  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const res = await fetch(`${baseUrl}/models/${encodeURIComponent(modelId)}:generateContent`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'x-goog-api-key': apiKey,
      },
      body: JSON.stringify({
        contents: [{ role: 'user', parts }],
        generationConfig: { responseModalities: ['IMAGE'] },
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
    if (!res.ok) {
      const msg = data.error?.message || `HTTP ${res.status}`;
      const err = new Error(`Gemini 请求失败: ${msg}`);
      err.retryable = res.status === 429 || res.status >= 500;
      throw err;
    }
    const candidates = data.candidates || [];
    const imgPart = candidates
      .flatMap((c) => c.content?.parts || [])
      .find((p) => p.inlineData?.data);
    if (!imgPart?.inlineData?.data) {
      throw new Error(`Gemini 响应未包含图片: ${JSON.stringify(data).slice(0, 300)}`);
    }
    return Buffer.from(imgPart.inlineData.data, 'base64');
  } finally {
    clearTimeout(timer);
  }
}
