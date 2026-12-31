#include "loveplus_asr.h"

#include <algorithm>
#include <cstring>
#include <mutex>
#include <string>
#include <thread>

#if defined(__ANDROID__) && defined(__aarch64__)
#include <sys/auxv.h>
#ifndef HWCAP_ASIMDHP
#define HWCAP_ASIMDHP (1UL << 10)
#endif
#ifndef HWCAP_ASIMDDP
#define HWCAP_ASIMDDP (1UL << 20)
#endif
#elif defined(__APPLE__)
#include <TargetConditionals.h>
#if defined(__aarch64__) && defined(TARGET_OS_IPHONE) && TARGET_OS_IPHONE
#include <sys/sysctl.h>
#endif
#endif

#include "ggml.h"
#include "whisper.h"

struct lp_asr_context {
    struct whisper_context * handle = nullptr;
    std::mutex mutex;
};

namespace {

/* Minimum encoder context in 20 ms frames (192 * 20 ms = 3.84 s), keeping >1.28 s
 * silence tail for Whisper's EOT head while roughly halving 1-2.5 s short-command encoder FLOPs vs 384. */
constexpr int kMinShortCommandAudioCtx = 192;

std::once_flag g_log_init_once;
std::mutex g_error_mutex;
std::string g_last_error;

void set_last_error(const char * message) {
    std::lock_guard<std::mutex> lock(g_error_mutex);
    g_last_error = message ? message : "";
}

bool cpu_supports_required_simd() {
#if defined(__ANDROID__) && defined(__aarch64__)
    const unsigned long hwcap = getauxval(AT_HWCAP);
    constexpr unsigned long kRequired = HWCAP_ASIMDHP | HWCAP_ASIMDDP;
    return (hwcap & kRequired) == kRequired;
#elif defined(__APPLE__) && defined(__aarch64__) && defined(TARGET_OS_IPHONE) && TARGET_OS_IPHONE
    int dotprod = 0;
    size_t size = sizeof(dotprod);
    if (sysctlbyname("hw.optional.arm.FEAT_DotProd", &dotprod, &size, nullptr, 0) == 0) {
        return dotprod != 0;
    }
    int v83 = 0;
    size = sizeof(v83);
    if (sysctlbyname("hw.optional.armv8_3_compnum", &v83, &size, nullptr, 0) == 0) {
        return v83 != 0;
    }
    return false;
#else
    return true;
#endif
}

void quiet_whisper_log_callback(enum ggml_log_level level, const char * text, void * /*user_data*/) {
    if (level == GGML_LOG_LEVEL_ERROR && text && text[0] != '\0') {
        std::lock_guard<std::mutex> lock(g_error_mutex);
        g_last_error = text;
        while (!g_last_error.empty() &&
               (g_last_error.back() == '\n' || g_last_error.back() == '\r')) {
            g_last_error.pop_back();
        }
    }
}

void ensure_logging_initialized() {
    std::call_once(g_log_init_once, []() {
        whisper_log_set(quiet_whisper_log_callback, nullptr);
    });
}

int choose_thread_count(int requested) {
    if (requested > 0) {
        return std::min(requested, 8);
    }
    const unsigned int hw = std::thread::hardware_concurrency();
    if (hw == 0) {
        return 2;
    }
#if defined(__ANDROID__) || (defined(__APPLE__) && defined(TARGET_OS_IPHONE) && TARGET_OS_IPHONE)
    /* On mobile big.LITTLE SoCs, 2 threads stay on performance cores without waking or stalling
     * on efficiency cores, cutting thermal output sharply while keeping <100ms short-command latency. */
    return static_cast<int>(std::min(2u, std::max(1u, hw)));
#else
    return static_cast<int>(std::min(4u, std::max(1u, hw)));
#endif
}

/* Whisper's byte-level BPE tokenizer can split CJK code points across two tokens;
 * if max_tokens or out_capacity stops mid-codepoint, drop trailing/malformed bytes
 * so callers always receive valid UTF-8. */
std::string sanitize_utf8(const std::string & input, size_t max_bytes) {
    std::string out;
    out.reserve(std::min(input.size(), max_bytes));
    size_t i = 0;
    const size_t n = input.size();
    while (i < n) {
        const unsigned char c0 = static_cast<unsigned char>(input[i]);
        size_t seq_len = 0;
        if (c0 < 0x80) {
            seq_len = 1;
        } else if ((c0 & 0xE0) == 0xC0 && c0 >= 0xC2) {
            seq_len = 2;
        } else if ((c0 & 0xF0) == 0xE0) {
            seq_len = 3;
        } else if ((c0 & 0xF8) == 0xF0 && c0 <= 0xF4) {
            seq_len = 4;
        } else {
            ++i;
            continue;
        }
        if (i + seq_len > n) {
            break; /* incomplete trailing multi-byte token */
        }
        bool valid = true;
        for (size_t k = 1; k < seq_len; ++k) {
            if ((static_cast<unsigned char>(input[i + k]) & 0xC0) != 0x80) {
                valid = false;
                break;
            }
        }
        if (!valid) {
            ++i;
            continue;
        }
        if (out.size() + seq_len > max_bytes) {
            break;
        }
        out.append(input, i, seq_len);
        i += seq_len;
    }
    return out;
}

bool is_digital_silence(const float * pcm_16k_mono, int bounded_samples) {
    double energy_sum = 0.0;
    float peak_abs = 0.0f;
    for (int i = 0; i < bounded_samples; ++i) {
        const float s = pcm_16k_mono[i];
        const float a = s >= 0.0f ? s : -s;
        if (a > peak_abs) {
            peak_abs = a;
        }
        energy_sum += static_cast<double>(s) * static_cast<double>(s);
    }
    const double rms = energy_sum / static_cast<double>(bounded_samples);
    return peak_abs < 0.004f || rms < (0.0012 * 0.0012);
}

int compute_short_audio_ctx(struct whisper_context * raw, int bounded_samples) {
    const int max_ctx = whisper_n_audio_ctx(raw);
    if (max_ctx <= 0) {
        return 0;
    }
    const int needed = (bounded_samples + 319) / 320 + 64;
    const int aligned = ((std::max(kMinShortCommandAudioCtx, needed) + 63) / 64) * 64;
    return std::min(max_ctx, aligned);
}

struct whisper_full_params build_greedy_params(
    int threads,
    int audio_ctx,
    const char * language,
    const char * initial_prompt) {
    struct whisper_full_params wparams = whisper_full_default_params(WHISPER_SAMPLING_GREEDY);
    wparams.n_threads = threads;
    wparams.translate = false;
    wparams.no_context = true;
    wparams.no_timestamps = false;
    wparams.single_segment = true;
    wparams.print_special = false;
    wparams.print_progress = false;
    wparams.print_realtime = false;
    wparams.print_timestamps = false;
    wparams.suppress_blank = true;
    wparams.suppress_nst = true;
    wparams.temperature = 0.0f;
    wparams.temperature_inc = 0.0f;
    wparams.max_tokens = 24;
    wparams.language = language;
    wparams.detect_language = false;
    wparams.audio_ctx = audio_ctx;
    if (initial_prompt && initial_prompt[0] != '\0') {
        wparams.initial_prompt = initial_prompt;
        wparams.carry_initial_prompt = false;
    }
    return wparams;
}

int collect_decode_result(
    struct whisper_context * raw,
    char * out_utf8,
    int out_capacity,
    float * out_avg_prob,
    float * out_no_speech_prob) {
    const int n_segments = whisper_full_n_segments(raw);
    std::string combined;
    double prob_sum = 0.0;
    int prob_count = 0;
    float min_no_speech = 1.0f;

    for (int i = 0; i < n_segments; ++i) {
        const char * seg = whisper_full_get_segment_text(raw, i);
        if (seg) {
            combined += seg;
        }
        const float seg_no_speech = whisper_full_get_segment_no_speech_prob(raw, i);
        if (i == 0 || seg_no_speech < min_no_speech) {
            min_no_speech = seg_no_speech;
        }
        const int n_tokens = whisper_full_n_tokens(raw, i);
        for (int t = 0; t < n_tokens; ++t) {
            const whisper_token tok = whisper_full_get_token_id(raw, i, t);
            if (tok < whisper_token_eot(raw)) {
                prob_sum += whisper_full_get_token_p(raw, i, t);
                ++prob_count;
            }
        }
    }

    if (out_avg_prob) {
        *out_avg_prob = prob_count > 0 ? static_cast<float>(prob_sum / prob_count) : 0.0f;
    }
    if (out_no_speech_prob) {
        *out_no_speech_prob = n_segments > 0 ? min_no_speech : 1.0f;
    }

    const std::string clean = sanitize_utf8(combined, static_cast<size_t>(out_capacity - 1));
    const int copy_len = static_cast<int>(clean.size());
    if (copy_len > 0) {
        std::memcpy(out_utf8, clean.data(), static_cast<size_t>(copy_len));
    }
    out_utf8[copy_len] = '\0';
    return copy_len;
}

} // namespace

extern "C" {

int lp_asr_is_available(void) {
    ensure_logging_initialized();
    if (!cpu_supports_required_simd()) {
        set_last_error("当前设备 CPU 不支持离线语音识别所需的 ARMv8.2 (dotprod+fp16) 指令集，已自动回退为触屏模式。");
        return 0;
    }
    return 1;
}

const char * lp_asr_version(void) {
    ensure_logging_initialized();
    const char * v = whisper_version();
    return v ? v : "1.9.6";
}

lp_asr_context * lp_asr_load_file(const char * model_path) {
    ensure_logging_initialized();
    if (!cpu_supports_required_simd()) {
        set_last_error("当前设备 CPU 不支持离线语音识别所需的 ARMv8.2 (dotprod+fp16) 指令集。");
        return nullptr;
    }
    if (!model_path || model_path[0] == '\0') {
        set_last_error("Empty ASR model path.");
        return nullptr;
    }

    struct whisper_context_params cparams = whisper_context_default_params();
    cparams.use_gpu = false;
    cparams.flash_attn = false;

    struct whisper_context * raw = whisper_init_from_file_with_params(model_path, cparams);
    if (!raw) {
        set_last_error("Failed to load Whisper model from file.");
        return nullptr;
    }

    auto * wrapper = new (std::nothrow) lp_asr_context();
    if (!wrapper) {
        whisper_free(raw);
        set_last_error("Out of memory allocating ASR wrapper.");
        return nullptr;
    }
    wrapper->handle = raw;
    return wrapper;
}

lp_asr_context * lp_asr_load_memory(const uint8_t * data, int length) {
    ensure_logging_initialized();
    if (!cpu_supports_required_simd()) {
        set_last_error("当前设备 CPU 不支持离线语音识别所需的 ARMv8.2 (dotprod+fp16) 指令集。");
        return nullptr;
    }
    if (!data || length <= 0) {
        set_last_error("Empty ASR model buffer.");
        return nullptr;
    }

    struct whisper_context_params cparams = whisper_context_default_params();
    cparams.use_gpu = false;
    cparams.flash_attn = false;

    /* whisper_init_from_buffer_with_params reads and copies all weights during init. */
    struct whisper_context * raw = whisper_init_from_buffer_with_params(
        const_cast<uint8_t *>(data), static_cast<size_t>(length), cparams);
    if (!raw) {
        set_last_error("Failed to load Whisper model from memory.");
        return nullptr;
    }

    auto * wrapper = new (std::nothrow) lp_asr_context();
    if (!wrapper) {
        whisper_free(raw);
        set_last_error("Out of memory allocating ASR wrapper.");
        return nullptr;
    }
    wrapper->handle = raw;
    return wrapper;
}

int lp_asr_is_multilingual(lp_asr_context * ctx) {
    if (!ctx || !ctx->handle) {
        return 0;
    }
    return whisper_is_multilingual(ctx->handle) ? 1 : 0;
}

void lp_asr_free(lp_asr_context * ctx) {
    if (!ctx) {
        return;
    }
    {
        std::lock_guard<std::mutex> lock(ctx->mutex);
        if (ctx->handle) {
            whisper_free(ctx->handle);
            ctx->handle = nullptr;
        }
    }
    delete ctx;
}

int lp_asr_transcribe(
    lp_asr_context * ctx,
    const float * pcm_16k_mono,
    int sample_count,
    const char * language,
    const char * initial_prompt,
    int n_threads,
    char * out_utf8,
    int out_capacity,
    float * out_avg_prob,
    float * out_no_speech_prob) {
    ensure_logging_initialized();
    if (out_utf8 && out_capacity > 0) {
        out_utf8[0] = '\0';
    }
    if (out_avg_prob) {
        *out_avg_prob = 0.0f;
    }
    if (out_no_speech_prob) {
        *out_no_speech_prob = 1.0f;
    }
    if (!ctx || !ctx->handle) {
        set_last_error("ASR context is null.");
        return -1;
    }
    if (!pcm_16k_mono || sample_count <= 0 || !out_utf8 || out_capacity <= 1) {
        set_last_error("Invalid PCM buffer or output buffer.");
        return -2;
    }
    const int bounded_samples = std::min(sample_count, 16000 * 15);
    if (is_digital_silence(pcm_16k_mono, bounded_samples)) {
        return 0;
    }

    std::lock_guard<std::mutex> lock(ctx->mutex);
    if (!ctx->handle) {
        set_last_error("ASR context was disposed.");
        return -1;
    }

    const bool auto_lang = !language || language[0] == '\0' || std::strcmp(language, "auto") == 0;
    const char * resolved_lang = "auto";
    if (!whisper_is_multilingual(ctx->handle)) {
        resolved_lang = "en";
    } else if (!auto_lang) {
        if (whisper_lang_id(language) < 0) {
            set_last_error("Unsupported language code.");
            return -3;
        }
        resolved_lang = language;
    }

    const int threads = choose_thread_count(n_threads);
    const int audio_ctx = auto_lang ? 0 : compute_short_audio_ctx(ctx->handle, bounded_samples);
    struct whisper_full_params wparams = build_greedy_params(threads, audio_ctx, resolved_lang, initial_prompt);

    if (whisper_full(ctx->handle, wparams, pcm_16k_mono, bounded_samples) != 0) {
        set_last_error("whisper_full inference failed.");
        return -4;
    }

    return collect_decode_result(ctx->handle, out_utf8, out_capacity, out_avg_prob, out_no_speech_prob);
}

int lp_asr_transcribe_bilingual(
    lp_asr_context * ctx,
    const float * pcm_16k_mono,
    int sample_count,
    const char * ja_initial_prompt,
    const char * zh_initial_prompt,
    int n_threads,
    char * out_ja_utf8,
    int out_ja_capacity,
    float * out_ja_avg_prob,
    float * out_ja_no_speech_prob,
    char * out_zh_utf8,
    int out_zh_capacity,
    float * out_zh_avg_prob,
    float * out_zh_no_speech_prob) {
    ensure_logging_initialized();
    if (out_ja_utf8 && out_ja_capacity > 0) out_ja_utf8[0] = '\0';
    if (out_zh_utf8 && out_zh_capacity > 0) out_zh_utf8[0] = '\0';
    if (out_ja_avg_prob) *out_ja_avg_prob = 0.0f;
    if (out_ja_no_speech_prob) *out_ja_no_speech_prob = 1.0f;
    if (out_zh_avg_prob) *out_zh_avg_prob = 0.0f;
    if (out_zh_no_speech_prob) *out_zh_no_speech_prob = 1.0f;

    if (!ctx || !ctx->handle) {
        set_last_error("ASR context is null.");
        return -1;
    }
    if (!pcm_16k_mono || sample_count <= 0 ||
        !out_ja_utf8 || out_ja_capacity <= 1 ||
        !out_zh_utf8 || out_zh_capacity <= 1) {
        set_last_error("Invalid PCM buffer or bilingual output buffers.");
        return -2;
    }

    const int bounded_samples = std::min(sample_count, 16000 * 15);
    if (is_digital_silence(pcm_16k_mono, bounded_samples)) {
        return 0;
    }

    std::lock_guard<std::mutex> lock(ctx->mutex);
    if (!ctx->handle) {
        set_last_error("ASR context was disposed.");
        return -1;
    }
    if (!whisper_is_multilingual(ctx->handle)) {
        set_last_error("Bilingual transcription requires a multilingual Whisper model.");
        return -3;
    }

    const int threads = choose_thread_count(n_threads);
    const int audio_ctx = compute_short_audio_ctx(ctx->handle, bounded_samples);

    /* Pass 1 ("ja"): computes Mel spectrogram + Transformer encoder cross-attention KV cache + JA greedy decode. */
    struct whisper_full_params ja_params = build_greedy_params(threads, audio_ctx, "ja", ja_initial_prompt);
    if (whisper_full(ctx->handle, ja_params, pcm_16k_mono, bounded_samples) != 0) {
        set_last_error("whisper_full Japanese pass failed.");
        return -4;
    }
    float ja_avg_prob = 0.0f;
    float ja_no_speech_prob = 1.0f;
    const int ja_len = collect_decode_result(
        ctx->handle, out_ja_utf8, out_ja_capacity, &ja_avg_prob, &ja_no_speech_prob);
    if (out_ja_avg_prob) *out_ja_avg_prob = ja_avg_prob;
    if (out_ja_no_speech_prob) *out_ja_no_speech_prob = ja_no_speech_prob;

    /* Acoustic no_speech probability comes from Whisper's encoder features; if Pass 1 confirms
     * ambient noise / non-speech with high confidence, skip Pass 2 decoder work entirely. */
    if (ja_no_speech_prob >= 0.88f && (ja_len == 0 || ja_avg_prob < 0.25f)) {
        if (out_zh_no_speech_prob) *out_zh_no_speech_prob = ja_no_speech_prob;
        return 0;
    }

    /* Pass 2 ("zh"): passes (nullptr, 0) to reuse the already-computed Mel & chunk-0 encoder KV cache! */
    struct whisper_full_params zh_params = build_greedy_params(threads, audio_ctx, "zh", zh_initial_prompt);
    if (whisper_full(ctx->handle, zh_params, nullptr, 0) != 0) {
        set_last_error("whisper_full Chinese pass failed.");
        return -5;
    }
    collect_decode_result(ctx->handle, out_zh_utf8, out_zh_capacity, out_zh_avg_prob, out_zh_no_speech_prob);
    return 0;
}

const char * lp_asr_last_error(void) {
    static thread_local std::string local_copy;
    {
        std::lock_guard<std::mutex> lock(g_error_mutex);
        local_copy = g_last_error;
    }
    return local_copy.c_str();
}

} // extern "C"
