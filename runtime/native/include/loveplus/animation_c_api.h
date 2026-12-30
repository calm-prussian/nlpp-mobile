#pragma once

#include <stddef.h>
#include <stdint.h>

#if defined(_WIN32)
#  if defined(LOVEPLUS_ANIM_BUILD_SHARED)
#    define LOVEPLUS_ANIM_API __declspec(dllexport)
#  else
#    define LOVEPLUS_ANIM_API
#  endif
#elif defined(__GNUC__) || defined(__clang__)
#  define LOVEPLUS_ANIM_API __attribute__((visibility("default")))
#else
#  define LOVEPLUS_ANIM_API
#endif

#ifdef __cplusplus
extern "C" {
#endif

#define LOVEPLUS_ANIM_ABI_VERSION 1U

typedef struct LovePlusNativeMotHandle LovePlusNativeMotHandle;
typedef struct LovePlusNativeManmHandle LovePlusNativeManmHandle;

typedef struct LovePlusAnimBoundTrack {
    int32_t track_index;
    float base_tx;
    float base_ty;
    float base_tz;
    float base_rx;
    float base_ry;
    float base_rz;
    float base_sx;
    float base_sy;
    float base_sz;
} LovePlusAnimBoundTrack;

typedef struct LovePlusAnimUnityPose {
    float px;
    float py;
    float pz;
    float qx;
    float qy;
    float qz;
    float qw;
    float sx;
    float sy;
    float sz;
} LovePlusAnimUnityPose;

LOVEPLUS_ANIM_API uint32_t loveplus_anim_abi_version(void);

LOVEPLUS_ANIM_API LovePlusNativeMotHandle* loveplus_anim_mot_parse(
    const uint8_t* data,
    size_t size,
    uint32_t* out_duration_frames,
    uint32_t* out_track_count
);

LOVEPLUS_ANIM_API void loveplus_anim_mot_destroy(LovePlusNativeMotHandle* handle);

LOVEPLUS_ANIM_API int32_t loveplus_anim_mot_find_track(
    const LovePlusNativeMotHandle* handle,
    uint32_t global_bone_id
);

LOVEPLUS_ANIM_API int32_t loveplus_anim_mot_sample_unity_batch(
    const LovePlusNativeMotHandle* handle,
    float frame,
    const LovePlusAnimBoundTrack* bindings,
    uint32_t binding_count,
    LovePlusAnimUnityPose* out_poses
);

LOVEPLUS_ANIM_API LovePlusNativeManmHandle* loveplus_anim_manm_parse(
    const uint8_t* data,
    size_t size,
    uint32_t* out_duration_frames,
    uint32_t* out_flat_track_count
);

LOVEPLUS_ANIM_API void loveplus_anim_manm_destroy(LovePlusNativeManmHandle* handle);

LOVEPLUS_ANIM_API int32_t loveplus_anim_manm_evaluate_flat(
    const LovePlusNativeManmHandle* handle,
    float frame,
    float* out_values,
    uint32_t value_count
);

#ifdef __cplusplus
}  // extern "C"
#endif
