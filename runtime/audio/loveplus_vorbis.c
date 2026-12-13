#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <limits.h>
#include <vorbis/vorbisfile.h>

/* Each request owns its decoder and bounded input; no shared codec state. */
typedef struct { const unsigned char *bytes; size_t length, position; } Input;
static size_t read_input(void *out, size_t size, size_t count, void *source)
{
    Input *in = source;
    if (!size) return 0;
    size_t available = (in->length - in->position) / size;
    if (count > available) count = available;
    memcpy(out, in->bytes + in->position, count * size);
    in->position += count * size;
    return count;
}
static int seek_input(void *source, ogg_int64_t offset, int origin)
{
    Input *in = source;
    int64_t base = origin == SEEK_SET ? 0 : origin == SEEK_CUR ? (int64_t)in->position :
        origin == SEEK_END ? (int64_t)in->length : -1;
    if (base < 0 || offset < -base || offset > (int64_t)in->length - base) return -1;
    in->position = (size_t)(base + offset);
    return 0;
}
static long tell_input(void *source) { return (long)((Input *)source)->position; }

#ifdef _WIN32
#define LP_VORBIS_EXPORT __declspec(dllexport)
#else
#define LP_VORBIS_EXPORT __attribute__((visibility("default")))
#endif

/* Result frames are per channel. The caller frees the interleaved float buffer. */
LP_VORBIS_EXPORT
int lp_vorbis_decode(const unsigned char *bytes, int length, float **output,
                     int *frames, int *channels, int *rate)
{
    if (!output || !frames || !channels || !rate) return -1;
    *output = NULL; *frames = *channels = *rate = 0;
    if (!bytes || length <= 0) return -1;
    Input input = { bytes, (size_t)length, 0 };
    ov_callbacks callbacks = { read_input, seek_input, NULL, tell_input };
    OggVorbis_File file;
    if (ov_open_callbacks(&input, &file, NULL, 0, callbacks) != 0) return -2;
    int status = -3;
    float *samples = NULL;
    vorbis_info *info = ov_info(&file, -1);
    ogg_int64_t total = ov_pcm_total(&file, -1);
    /* Bound allocations for malformed files while covering full-length BGM streams. */
    if (ov_streams(&file) != 1 || !info || info->channels < 1 || info->channels > 2 ||
        info->rate < 8000 || info->rate > 192000 || total <= 0 ||
        total > (192ULL * 1024 * 1024) / (sizeof(float) * info->channels)) goto done;
    samples = malloc((size_t)total * info->channels * sizeof(float));
    if (!samples) { status = -4; goto done; }
    int position = 0, section = 0;
    for (;;) {
        float **pcm;
        long count = ov_read_float(&file, &pcm, 4096, &section);
        if (count == 0) break;
        if (count < 0 || section != 0 || count > total - position) { status = -5; goto done; }
        for (long i = 0; i < count; ++i)
            for (int c = 0; c < info->channels; ++c)
                samples[(position + i) * info->channels + c] = pcm[c][i];
        position += (int)count;
    }
    if (position != total) { status = -6; goto done; }
    *output = samples; samples = NULL;
    *frames = position; *channels = info->channels; *rate = (int)info->rate;
    status = 0;
done:
    free(samples);
    ov_clear(&file);
    return status;
}

LP_VORBIS_EXPORT
void lp_vorbis_free(void *samples) { free(samples); }
