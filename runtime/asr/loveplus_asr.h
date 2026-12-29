#ifndef LOVEPLUS_ASR_H
#define LOVEPLUS_ASR_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#ifdef _WIN32
#define LP_ASR_EXPORT __declspec(dllexport)
#else
#define LP_ASR_EXPORT __attribute__((visibility("default")))
#endif

typedef struct lp_asr_context lp_asr_context;

/* Returns 1 when the native Whisper runtime is linked and available. */
LP_ASR_EXPORT int lp_asr_is_available(void);

/* Returns the underlying whisper.cpp version string (static lifetime). */
LP_ASR_EXPORT const char * lp_asr_version(void);

/* Load a GGML Whisper model from a UTF-8 file path. Returns NULL on failure. */
LP_ASR_EXPORT lp_asr_context * lp_asr_load_file(const char * model_path);

/* Load a GGML Whisper model from an in-memory buffer (copied internally). */
LP_ASR_EXPORT lp_asr_context * lp_asr_load_memory(const uint8_t * data, int length);

/* Returns 1 when the loaded model supports multilingual recognition (zh + ja). */
LP_ASR_EXPORT int lp_asr_is_multilingual(lp_asr_context * ctx);

/* Free a loaded model context. Safe to call with NULL. */
LP_ASR_EXPORT void lp_asr_free(lp_asr_context * ctx);

/* Transcribe 16 kHz mono float32 PCM [-1.0, 1.0] for language ("ja", "zh", or "auto").
 * Writes UTF-8 text to out_utf8 (up to out_capacity bytes, always NUL-terminated).
 * Writes average token probability [0..1] and no-speech probability [0..1] when non-NULL.
 * Returns >= 0 (UTF-8 byte length written) on success, or a negative error code on failure.
 */
LP_ASR_EXPORT int lp_asr_transcribe(
    lp_asr_context * ctx,
    const float * pcm_16k_mono,
    int sample_count,
    const char * language,
    const char * initial_prompt,
    int n_threads,
    char * out_utf8,
    int out_capacity,
    float * out_avg_prob,
    float * out_no_speech_prob);

/* Single-encode bilingual ("ja" + "zh") transcription on 16 kHz mono float32 PCM [-1.0, 1.0].
 * Computes the log-Mel spectrogram and Transformer encoder cross-attention KV cache once,
 * then runs greedy token decoding for Japanese and Chinese sequentially.
 * Returns 0 on success (including fast-rejected digital silence), or negative on failure.
 */
LP_ASR_EXPORT int lp_asr_transcribe_bilingual(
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
    float * out_zh_no_speech_prob);

/* Return the most recent error message recorded by the native wrapper (UTF-8). */
LP_ASR_EXPORT const char * lp_asr_last_error(void);

#ifdef __cplusplus
}
#endif

#endif /* LOVEPLUS_ASR_H */
