#include "loveplus/animation_c_api.h"
#include "loveplus/animation_runtime.hpp"

#include <algorithm>
#include <cmath>
#include <new>
#include <unordered_map>
#include <vector>

struct LovePlusNativeMotHandle {
    loveplus::animation::SkeletalClip clip;
    std::unordered_map<std::uint32_t, std::int32_t> trackIndexByBoneId;
};

struct LovePlusNativeManmHandle {
    loveplus::animation::MaterialClip clip;
    std::vector<const loveplus::animation::MaterialTrack*> flatTracks;
};

extern "C" {

uint32_t loveplus_anim_abi_version(void) {
    return LOVEPLUS_ANIM_ABI_VERSION;
}

LovePlusNativeMotHandle* loveplus_anim_mot_parse(
    const uint8_t* data,
    size_t size,
    uint32_t* out_duration_frames,
    uint32_t* out_track_count
) {
    if (data == nullptr || size == 0) {
        return nullptr;
    }
    try {
        auto parsed = loveplus::animation::parseMot(data, size);
        auto* handle = new (std::nothrow) LovePlusNativeMotHandle();
        if (handle == nullptr) {
            return nullptr;
        }
        handle->clip = std::move(parsed);
        handle->trackIndexByBoneId.reserve(handle->clip.tracks.size());
        for (std::size_t i = 0; i < handle->clip.tracks.size(); ++i) {
            handle->trackIndexByBoneId.emplace(
                handle->clip.tracks[i].globalBoneId,
                static_cast<std::int32_t>(i)
            );
        }
        if (out_duration_frames != nullptr) {
            *out_duration_frames = handle->clip.durationFrames;
        }
        if (out_track_count != nullptr) {
            *out_track_count = static_cast<uint32_t>(handle->clip.tracks.size());
        }
        return handle;
    } catch (...) {
        return nullptr;
    }
}

void loveplus_anim_mot_destroy(LovePlusNativeMotHandle* handle) {
    delete handle;
}

int32_t loveplus_anim_mot_find_track(
    const LovePlusNativeMotHandle* handle,
    uint32_t global_bone_id
) {
    if (handle == nullptr) {
        return -1;
    }
    const auto it = handle->trackIndexByBoneId.find(global_bone_id);
    return it == handle->trackIndexByBoneId.end() ? -1 : it->second;
}

int32_t loveplus_anim_mot_sample_unity_batch(
    const LovePlusNativeMotHandle* handle,
    float frame,
    const LovePlusAnimBoundTrack* bindings,
    uint32_t binding_count,
    LovePlusAnimUnityPose* out_poses
) {
    if (handle == nullptr) {
        return -1;
    }
    if (binding_count == 0) {
        return 0;
    }
    if (bindings == nullptr || out_poses == nullptr || !std::isfinite(frame)) {
        return -1;
    }
    try {
        const float maxFrame = static_cast<float>(handle->clip.durationFrames);
        const float clampedFrame = std::clamp(frame, 0.0F, maxFrame);
        const auto trackCount = handle->clip.tracks.size();

        for (uint32_t i = 0; i < binding_count; ++i) {
            const auto& binding = bindings[i];
            float tx = binding.base_tx;
            float ty = binding.base_ty;
            float tz = binding.base_tz;
            float rx = binding.base_rx;
            float ry = binding.base_ry;
            float rz = binding.base_rz;
            float sx = binding.base_sx;
            float sy = binding.base_sy;
            float sz = binding.base_sz;

            if (binding.track_index >= 0 &&
                static_cast<std::size_t>(binding.track_index) < trackCount) {
                const auto evaluated = loveplus::animation::evaluateTrack(
                    handle->clip.tracks[static_cast<std::size_t>(binding.track_index)],
                    clampedFrame
                );
                if (evaluated.present[0]) tx = evaluated.values[0];
                if (evaluated.present[1]) ty = evaluated.values[1];
                if (evaluated.present[2]) tz = evaluated.values[2];
                if (evaluated.present[3]) rx = evaluated.values[3];
                if (evaluated.present[4]) ry = evaluated.values[4];
                if (evaluated.present[5]) rz = evaluated.values[5];
                if (evaluated.present[6]) sx = evaluated.values[6];
                if (evaluated.present[7]) sy = evaluated.values[7];
                if (evaluated.present[8]) sz = evaluated.values[8];
            }

            const auto gltfQ = loveplus::animation::gltfQuaternion({rx, ry, rz});
            float qx = gltfQ[0];
            float qy = gltfQ[1];
            float qz = gltfQ[2];
            float qw = gltfQ[3];
            const float normSq = qx * qx + qy * qy + qz * qz + qw * qw;
            if (normSq > 1e-20F) {
                const float invNorm = 1.0F / std::sqrt(normSq);
                qx *= invNorm;
                qy *= invNorm;
                qz *= invNorm;
                qw *= invNorm;
            } else {
                qx = 0.0F;
                qy = 0.0F;
                qz = 0.0F;
                qw = 1.0F;
            }

            auto& pose = out_poses[i];
            pose.px = -tx * 0.01F;
            pose.py = ty * 0.01F;
            pose.pz = tz * 0.01F;
            pose.qx = qx;
            pose.qy = -qy;
            pose.qz = -qz;
            pose.qw = qw;
            pose.sx = sx;
            pose.sy = sy;
            pose.sz = sz;
        }
        return 0;
    } catch (...) {
        return -1;
    }
}

LovePlusNativeManmHandle* loveplus_anim_manm_parse(
    const uint8_t* data,
    size_t size,
    uint32_t* out_duration_frames,
    uint32_t* out_flat_track_count
) {
    if (data == nullptr || size == 0) {
        return nullptr;
    }
    try {
        auto parsed = loveplus::animation::parseManm(data, size);
        auto* handle = new (std::nothrow) LovePlusNativeManmHandle();
        if (handle == nullptr) {
            return nullptr;
        }
        handle->clip = std::move(parsed);
        for (const auto& target : handle->clip.targets) {
            for (const auto& track : target.tracks) {
                handle->flatTracks.push_back(&track);
            }
        }
        if (out_duration_frames != nullptr) {
            *out_duration_frames = handle->clip.durationFrames;
        }
        if (out_flat_track_count != nullptr) {
            *out_flat_track_count = static_cast<uint32_t>(handle->flatTracks.size());
        }
        return handle;
    } catch (...) {
        return nullptr;
    }
}

void loveplus_anim_manm_destroy(LovePlusNativeManmHandle* handle) {
    delete handle;
}

int32_t loveplus_anim_manm_evaluate_flat(
    const LovePlusNativeManmHandle* handle,
    float frame,
    float* out_values,
    uint32_t value_count
) {
    if (handle == nullptr) {
        return -1;
    }
    if (value_count == 0) {
        return 0;
    }
    if (out_values == nullptr || !std::isfinite(frame) ||
        value_count > handle->flatTracks.size()) {
        return -1;
    }
    try {
        const float maxFrame = static_cast<float>(handle->clip.durationFrames);
        const float clampedFrame = std::clamp(frame, 0.0F, maxFrame);
        for (uint32_t i = 0; i < value_count; ++i) {
            out_values[i] = loveplus::animation::evaluateMaterialTrack(
                *handle->flatTracks[i],
                clampedFrame
            );
        }
        return 0;
    } catch (...) {
        return -1;
    }
}

}  // extern "C"
