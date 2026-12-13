#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <stdexcept>
#include <string>
#include <unordered_map>
#include <vector>

namespace loveplus::animation {

class FormatError final : public std::runtime_error {
public:
    using std::runtime_error::runtime_error;
};

struct Vec3 {
    float x = 0.0F;
    float y = 0.0F;
    float z = 0.0F;
};

struct Transform {
    Vec3 translation;
    Vec3 rotationEuler;
    Vec3 scale{1.0F, 1.0F, 1.0F};
};

struct Bone {
    std::uint32_t globalId = 0;
    std::int32_t parentSlot = -1;
    Transform bindTransform;
};

struct Skeleton {
    std::vector<Bone> bones;
    std::unordered_map<std::uint32_t, std::size_t> slotByGlobalId;
};

enum class Storage : std::uint8_t {
    Hermite,
    Linear,
};

struct KeyValue {
    Storage storage = Storage::Hermite;
    float value = 0.0F;
    float incomingTangent = 0.0F;
    float outgoingTangent = 0.0F;
};

struct Track {
    std::uint32_t globalBoneId = 0;
    std::uint16_t channelMask = 0;
    std::vector<std::uint16_t> frames;
    // Key-major values; channel order is translation XYZ, rotation XYZ, scale XYZ.
    std::vector<KeyValue> values;
};

struct SkeletalClip {
    std::uint32_t durationFrames = 0;
    std::vector<Track> tracks;
};

struct MaterialKey {
    float frame = 0.0F;
    float value = 0.0F;
    float incomingTangent = 0.0F;
    float outgoingTangent = 0.0F;
};

struct MaterialTrack {
    std::uint32_t parameterId = 0;
    std::vector<MaterialKey> keys;
};

struct MaterialTarget {
    std::uint32_t targetId = 0;
    std::vector<MaterialTrack> tracks;
};

struct MaterialClip {
    std::uint32_t durationFrames = 0;
    std::vector<MaterialTarget> targets;
};

struct EvaluatedTrack {
    std::array<float, 9> values{};
    std::array<bool, 9> present{};
};

using BoneAliases = std::unordered_map<std::uint32_t, std::uint32_t>;
using Pose = std::vector<Transform>;

struct SkeletalClipSample {
    const SkeletalClip* clip = nullptr;
    float requestedFrame = 0.0F;
    float weight = 1.0F;
    bool loop = true;
    const BoneAliases* aliases = nullptr;
};

struct MaterialClipSample {
    const MaterialClip* clip = nullptr;
    float requestedFrame = 0.0F;
    float weight = 1.0F;
    bool loop = true;
};

struct MaterialParameter {
    std::uint32_t targetId = 0;
    std::uint32_t parameterId = 0;
    float value = 0.0F;
};

Skeleton parseBone(const std::uint8_t* data, std::size_t size);
SkeletalClip parseMot(const std::uint8_t* data, std::size_t size);
MaterialClip parseManm(const std::uint8_t* data, std::size_t size);

EvaluatedTrack evaluateTrack(const Track& track, float frame);
float evaluateMaterialTrack(const MaterialTrack& track, float frame);
float effectiveFrame(float requestedFrame, std::uint32_t durationFrames, bool loop);

Pose makeBindPose(const Skeleton& skeleton);
void applySkeletalLayer(
    Pose& pose,
    const Skeleton& skeleton,
    const std::vector<SkeletalClipSample>& samples
);
std::vector<MaterialParameter> evaluateMaterialLayer(
    const std::vector<MaterialClipSample>& samples
);

std::array<float, 4> gltfQuaternion(const Vec3& eulerRadians);

}  // namespace loveplus::animation
