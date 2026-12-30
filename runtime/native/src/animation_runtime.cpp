#include "loveplus/animation_runtime.hpp"

#include <algorithm>
#include <cmath>
#include <cstring>
#include <limits>
#include <map>
#include <set>
#include <sstream>
#include <utility>

namespace loveplus::animation {
namespace {

constexpr std::array<std::uint16_t, 9> kChannelMasks{
    0x100, 0x080, 0x040, 0x020, 0x010, 0x008, 0x004, 0x002, 0x001,
};
constexpr float kPi = 3.14159265358979323846F;

class Reader {
public:
    Reader(const std::uint8_t* data, std::size_t size) : data_(data), size_(size) {
        if (data == nullptr && size != 0) {
            throw FormatError("null data with non-zero size");
        }
    }

    void require(std::size_t offset, std::size_t count, const char* label) const {
        if (offset > size_ || count > size_ - offset) {
            std::ostringstream message;
            message << label << " at 0x" << std::hex << offset << " needs " << std::dec
                    << count << " bytes; payload has " << size_;
            throw FormatError(message.str());
        }
    }

    std::uint16_t u16(std::size_t offset, const char* label) const {
        require(offset, 2, label);
        return static_cast<std::uint16_t>(data_[offset]) |
               static_cast<std::uint16_t>(data_[offset + 1] << 8U);
    }

    std::uint32_t u32(std::size_t offset, const char* label) const {
        require(offset, 4, label);
        return static_cast<std::uint32_t>(data_[offset]) |
               (static_cast<std::uint32_t>(data_[offset + 1]) << 8U) |
               (static_cast<std::uint32_t>(data_[offset + 2]) << 16U) |
               (static_cast<std::uint32_t>(data_[offset + 3]) << 24U);
    }

    std::int32_t i32(std::size_t offset, const char* label) const {
        const auto value = u32(offset, label);
        std::int32_t result = 0;
        std::memcpy(&result, &value, sizeof(result));
        return result;
    }

    float f32(std::size_t offset, const char* label) const {
        const auto bits = u32(offset, label);
        float result = 0.0F;
        std::memcpy(&result, &bits, sizeof(result));
        if (!std::isfinite(result)) {
            std::ostringstream message;
            message << label << " at 0x" << std::hex << offset << " is non-finite";
            throw FormatError(message.str());
        }
        return result;
    }

    std::uint8_t byte(std::size_t offset, const char* label) const {
        require(offset, 1, label);
        return data_[offset];
    }

    std::size_t size() const { return size_; }

private:
    const std::uint8_t* data_;
    std::size_t size_;
};

std::size_t channelCount(std::uint16_t mask) {
    std::size_t count = 0;
    for (const auto channelMask : kChannelMasks) {
        if ((mask & channelMask) != 0) {
            ++count;
        }
    }
    return count;
}

struct ChannelIndices {
    std::array<std::uint8_t, 9> data{};
    std::size_t count = 0;
};

ChannelIndices channelIndices(std::uint16_t mask) {
    ChannelIndices result;
    for (std::size_t index = 0; index < kChannelMasks.size(); ++index) {
        if ((mask & kChannelMasks[index]) != 0) {
            result.data[result.count++] = static_cast<std::uint8_t>(index);
        }
    }
    return result;
}

float evaluateKeyPair(
    const KeyValue& start,
    const KeyValue& end,
    float startFrame,
    float endFrame,
    float frame
) {
    const float duration = endFrame - startFrame;
    if (duration <= 0.0F) {
        return end.value;
    }
    const float u = (frame - startFrame) / duration;
    if (start.storage == Storage::Linear) {
        return start.value + (end.value - start.value) * u;
    }
    const float u2 = u * u;
    const float u3 = u2 * u;
    const float h00 = 2.0F * u3 - 3.0F * u2 + 1.0F;
    const float h10 = u3 - 2.0F * u2 + u;
    const float h01 = -2.0F * u3 + 3.0F * u2;
    const float h11 = u3 - u2;
    return h00 * start.value + h10 * duration * start.outgoingTangent +
           h01 * end.value + h11 * duration * end.incomingTangent;
}

float& transformChannel(Transform& transform, std::size_t channel) {
    switch (channel) {
        case 0: return transform.translation.x;
        case 1: return transform.translation.y;
        case 2: return transform.translation.z;
        case 3: return transform.rotationEuler.x;
        case 4: return transform.rotationEuler.y;
        case 5: return transform.rotationEuler.z;
        case 6: return transform.scale.x;
        case 7: return transform.scale.y;
        case 8: return transform.scale.z;
        default: throw FormatError("animation channel index is outside 0..8");
    }
}

float shortestAngleDelta(float source, float target) {
    float value = std::fmod(target - source + kPi, 2.0F * kPi);
    if (value < 0.0F) {
        value += 2.0F * kPi;
    }
    return value - kPi;
}

float blendValues(
    float base,
    const std::vector<std::pair<float, float>>& contributions,
    bool angle
) {
    float total = 0.0F;
    for (const auto& contribution : contributions) {
        total += contribution.first;
    }
    if (total <= 0.0F) {
        return base;
    }
    const float normalization = std::max(1.0F, total);
    if (angle) {
        float delta = 0.0F;
        for (const auto& contribution : contributions) {
            delta += shortestAngleDelta(base, contribution.second) *
                     contribution.first / normalization;
        }
        return base + delta;
    }
    float result = base * std::max(0.0F, 1.0F - total);
    for (const auto& contribution : contributions) {
        result += contribution.second * contribution.first / normalization;
    }
    return result;
}

void validateWeight(float weight) {
    if (!std::isfinite(weight) || weight < 0.0F || weight > 1.0F) {
        throw FormatError("animation sample weight must be within 0..1");
    }
}

struct MaterialTargetHeader {
    std::uint32_t targetId;
    std::uint32_t trackCount;
    std::uint32_t trackOffset;
};

}  // namespace

Skeleton parseBone(const std::uint8_t* data, std::size_t size) {
    const Reader reader(data, size);
    reader.require(0, 20, "BONE header");
    if (reader.byte(0, "BONE magic") != 'B' || reader.byte(1, "BONE magic") != 'O' ||
        reader.byte(2, "BONE magic") != 'N' || reader.byte(3, "BONE magic") != 'E') {
        throw FormatError("not a BONE payload");
    }
    const auto count = reader.u32(4, "BONE count");
    const auto idOffset = reader.u32(8, "BONE ID offset");
    const auto parentOffset = reader.u32(12, "BONE parent offset");
    const auto transformOffset = reader.u32(16, "BONE transform offset");
    if (idOffset != 0x14U || parentOffset != idOffset + count * 4ULL ||
        transformOffset != parentOffset + count * 4ULL) {
        throw FormatError("BONE table offsets are invalid");
    }
    const std::uint64_t expectedSize = transformOffset + count * 36ULL;
    if (expectedSize != size) {
        throw FormatError("BONE payload size does not match its tables");
    }

    Skeleton skeleton;
    skeleton.bones.reserve(count);
    std::size_t rootCount = 0;
    for (std::uint32_t slot = 0; slot < count; ++slot) {
        Bone bone;
        bone.globalId = reader.u32(idOffset + slot * 4ULL, "BONE global ID");
        bone.parentSlot = reader.i32(parentOffset + slot * 4ULL, "BONE parent slot");
        if (bone.parentSlot == -1) {
            ++rootCount;
        } else if (bone.parentSlot < 0 || static_cast<std::uint32_t>(bone.parentSlot) >= count) {
            throw FormatError("BONE parent slot is outside the skeleton");
        }
        const std::size_t offset = transformOffset + slot * 36ULL;
        bone.bindTransform.translation = {
            reader.f32(offset, "BONE translation X"),
            reader.f32(offset + 4, "BONE translation Y"),
            reader.f32(offset + 8, "BONE translation Z"),
        };
        bone.bindTransform.rotationEuler = {
            reader.f32(offset + 12, "BONE rotation X"),
            reader.f32(offset + 16, "BONE rotation Y"),
            reader.f32(offset + 20, "BONE rotation Z"),
        };
        bone.bindTransform.scale = {
            reader.f32(offset + 24, "BONE scale X"),
            reader.f32(offset + 28, "BONE scale Y"),
            reader.f32(offset + 32, "BONE scale Z"),
        };
        if (!skeleton.slotByGlobalId.emplace(bone.globalId, slot).second) {
            throw FormatError("BONE contains duplicate global IDs");
        }
        skeleton.bones.push_back(bone);
    }
    if (count != 0 && rootCount == 0) {
        throw FormatError("BONE has no root bone");
    }
    return skeleton;
}

SkeletalClip parseMot(const std::uint8_t* data, std::size_t size) {
    const Reader reader(data, size);
    reader.require(0, 28, "MOT header");
    if (reader.byte(0, "MOT magic") != 'M' || reader.byte(1, "MOT magic") != 'O' ||
        reader.byte(2, "MOT magic") != 'T' || reader.byte(3, "MOT magic") != ' ') {
        throw FormatError("not a MOT payload");
    }
    const auto trackCount = reader.u32(8, "MOT track count");
    const auto boneMapOffset = reader.u32(12, "MOT bone map offset");
    const auto durationFrames = reader.u32(16, "MOT duration");
    const auto curveOffset = reader.u32(20, "MOT Hermite offset");
    const auto linearOffset = reader.u32(24, "MOT linear offset");
    if (boneMapOffset + trackCount * 4ULL != size) {
        throw FormatError("MOT bone map does not end at payload EOF");
    }
    reader.require(28, trackCount * 4ULL, "MOT track offset table");

    std::vector<std::uint32_t> offsets;
    offsets.reserve(trackCount);
    for (std::uint32_t index = 0; index < trackCount; ++index) {
        offsets.push_back(reader.u32(28 + index * 4ULL, "MOT track offset"));
    }
    if (!offsets.empty() && offsets.front() != 28 + trackCount * 4ULL) {
        throw FormatError("MOT first track offset is invalid");
    }

    std::size_t trackSectionEnd = boneMapOffset;
    if (curveOffset != 0) {
        trackSectionEnd = std::min(trackSectionEnd, static_cast<std::size_t>(curveOffset));
    }
    if (linearOffset != 0) {
        trackSectionEnd = std::min(trackSectionEnd, static_cast<std::size_t>(linearOffset));
    }

    std::vector<KeyValue> curveValues;
    if (curveOffset != 0) {
        const std::size_t curveEnd = linearOffset != 0 ? linearOffset : boneMapOffset;
        if (curveEnd < curveOffset || (curveEnd - curveOffset) % 12 != 0) {
            throw FormatError("MOT Hermite table extent is invalid");
        }
        for (std::size_t offset = curveOffset; offset < curveEnd; offset += 12) {
            curveValues.push_back(
                {Storage::Hermite,
                 reader.f32(offset, "MOT Hermite value"),
                 reader.f32(offset + 4, "MOT incoming tangent"),
                 reader.f32(offset + 8, "MOT outgoing tangent")}
            );
        }
    }

    std::vector<KeyValue> linearValues;
    if (linearOffset != 0) {
        if (boneMapOffset < linearOffset || (boneMapOffset - linearOffset) % 4 != 0) {
            throw FormatError("MOT linear table extent is invalid");
        }
        linearValues.reserve((boneMapOffset - linearOffset) / 4);
        for (std::size_t offset = linearOffset; offset < boneMapOffset; offset += 4) {
            linearValues.push_back(
                {Storage::Linear, reader.f32(offset, "MOT linear value"), 0.0F, 0.0F}
            );
        }
    }

    SkeletalClip clip;
    clip.durationFrames = durationFrames;
    clip.tracks.reserve(trackCount);
    std::set<std::uint32_t> trackBoneIds;
    for (std::uint32_t trackIndex = 0; trackIndex < trackCount; ++trackIndex) {
        const std::size_t offset = offsets[trackIndex];
        const std::size_t expectedEnd =
            trackIndex + 1 < trackCount ? offsets[trackIndex + 1] : trackSectionEnd;
        if (offset > expectedEnd) {
            throw FormatError("MOT track offsets are not sorted");
        }
        const auto keyCount = reader.u16(offset, "MOT key count");
        const auto channelMask = reader.u16(offset + 2, "MOT channel mask");
        if ((channelMask & ~0x1FFU) != 0) {
            throw FormatError("MOT track uses unknown channel bits");
        }
        Track track;
        track.globalBoneId = reader.u32(boneMapOffset + trackIndex * 4ULL, "MOT bone ID");
        track.channelMask = channelMask;
        if (!trackBoneIds.insert(track.globalBoneId).second) {
            throw FormatError("MOT has duplicate global bone tracks");
        }
        track.frames.reserve(keyCount);
        for (std::uint16_t key = 0; key < keyCount; ++key) {
            const auto frame = reader.u16(offset + 4 + key * 2ULL, "MOT key frame");
            if (!track.frames.empty() && frame < track.frames.back()) {
                throw FormatError("MOT track frames are not sorted");
            }
            track.frames.push_back(frame);
        }
        const std::size_t unaligned = offset + 4 + keyCount * 2ULL;
        const std::size_t tokenOffset = (unaligned + 3ULL) & ~std::size_t{3};
        if (tokenOffset != unaligned &&
            (reader.byte(unaligned, "MOT alignment") != 0xA0U ||
             reader.byte(unaligned + 1, "MOT alignment") != 0xA0U)) {
            throw FormatError("MOT track alignment marker is invalid");
        }
        const std::size_t channels = channelCount(channelMask);
        const std::size_t tokenCount = keyCount * channels;
        const std::size_t blockEnd = tokenOffset + tokenCount * 4ULL;
        if (blockEnd != expectedEnd) {
            throw FormatError("MOT track extent does not match the next section");
        }
        track.values.reserve(tokenCount);
        for (std::size_t tokenIndex = 0; tokenIndex < tokenCount; ++tokenIndex) {
            const auto token = reader.u32(tokenOffset + tokenIndex * 4ULL, "MOT value token");
            if ((token & 0x80000000U) != 0) {
                const auto tableIndex = token & 0x7FFFFFFFU;
                if (tableIndex >= linearValues.size()) {
                    throw FormatError("MOT token references outside the linear table");
                }
                track.values.push_back(linearValues[tableIndex]);
            } else {
                if (token >= curveValues.size()) {
                    throw FormatError("MOT token references outside the Hermite table");
                }
                track.values.push_back(curveValues[token]);
            }
        }
        for (std::size_t channel = 0; channel < channels && keyCount != 0; ++channel) {
            const auto storage = track.values[channel].storage;
            for (std::size_t key = 1; key < keyCount; ++key) {
                if (track.values[key * channels + channel].storage != storage) {
                    throw FormatError("MOT channel mixes interpolation storage");
                }
            }
        }
        clip.tracks.push_back(std::move(track));
    }
    return clip;
}

MaterialClip parseManm(const std::uint8_t* data, std::size_t size) {
    const Reader reader(data, size);
    reader.require(0, 20, "MANM header");
    if (reader.byte(0, "MANM magic") != 'M' || reader.byte(1, "MANM magic") != 'A' ||
        reader.byte(2, "MANM magic") != 'N' || reader.byte(3, "MANM magic") != 'M') {
        throw FormatError("not a MANM payload");
    }
    MaterialClip clip;
    clip.durationFrames = reader.u32(4, "MANM duration");
    const auto targetCount = reader.u32(12, "MANM target count");
    const auto keyTableOffset = reader.u32(16, "MANM key table offset");
    const std::size_t targetTableEnd = 20 + targetCount * 12ULL;
    if (targetTableEnd > keyTableOffset || keyTableOffset > size ||
        (size - keyTableOffset) % 16 != 0) {
        throw FormatError("MANM table extents are invalid");
    }

    std::vector<MaterialKey> keys;
    keys.reserve((size - keyTableOffset) / 16);
    for (std::size_t offset = keyTableOffset; offset < size; offset += 16) {
        MaterialKey key{
            reader.f32(offset, "MANM key frame"),
            reader.f32(offset + 4, "MANM key value"),
            reader.f32(offset + 8, "MANM incoming tangent"),
            reader.f32(offset + 12, "MANM outgoing tangent"),
        };
        if (key.frame < 0.0F || key.frame > static_cast<float>(clip.durationFrames)) {
            throw FormatError("MANM key frame is outside the clip duration");
        }
        keys.push_back(key);
    }

    std::vector<MaterialTargetHeader> headers;
    headers.reserve(targetCount);
    for (std::uint32_t index = 0; index < targetCount; ++index) {
        const std::size_t offset = 20 + index * 12ULL;
        MaterialTargetHeader header{
            reader.u32(offset, "MANM target ID"),
            reader.u32(offset + 4, "MANM target track count"),
            reader.u32(offset + 8, "MANM target track offset"),
        };
        if (header.trackOffset < targetTableEnd || header.trackOffset >= keyTableOffset ||
            (!headers.empty() && header.trackOffset < headers.back().trackOffset)) {
            throw FormatError("MANM target track offset is invalid");
        }
        headers.push_back(header);
    }

    std::vector<std::uint32_t> keyReferences(keys.size(), 0);
    clip.targets.reserve(targetCount);
    for (std::size_t targetIndex = 0; targetIndex < headers.size(); ++targetIndex) {
        const auto& header = headers[targetIndex];
        const std::size_t expectedEnd =
            targetIndex + 1 < headers.size() ? headers[targetIndex + 1].trackOffset
                                             : keyTableOffset;
        std::size_t position = header.trackOffset;
        MaterialTarget target;
        target.targetId = header.targetId;
        target.tracks.reserve(header.trackCount);
        for (std::uint32_t trackIndex = 0; trackIndex < header.trackCount; ++trackIndex) {
            const auto channelToken = reader.u32(position, "MANM channel token");
            const auto keyCount = reader.u32(position + 4, "MANM track key count");
            if ((channelToken & 0xF0000000U) != 0xF0000000U) {
                throw FormatError("MANM channel token is invalid");
            }
            MaterialTrack track;
            track.parameterId = channelToken & 0x0FFFFFFFU;
            track.keys.reserve(keyCount);
            for (std::uint32_t keyIndex = 0; keyIndex < keyCount; ++keyIndex) {
                const auto tableIndex = reader.u32(
                    position + 8 + keyIndex * 4ULL, "MANM key table index"
                );
                if (tableIndex >= keys.size()) {
                    throw FormatError("MANM track references outside its key table");
                }
                if (!track.keys.empty() && keys[tableIndex].frame < track.keys.back().frame) {
                    throw FormatError("MANM track keys are not sorted");
                }
                ++keyReferences[tableIndex];
                track.keys.push_back(keys[tableIndex]);
            }
            position += 8 + keyCount * 4ULL;
            target.tracks.push_back(std::move(track));
        }
        if (position != expectedEnd) {
            throw FormatError("MANM target track extent is invalid");
        }
        clip.targets.push_back(std::move(target));
    }
    if (std::any_of(
            keyReferences.begin(), keyReferences.end(), [](std::uint32_t count) { return count != 1; }
        )) {
        throw FormatError("MANM key table is not referenced exactly once");
    }
    return clip;
}

EvaluatedTrack evaluateTrack(const Track& track, float frame) {
    if (!std::isfinite(frame)) {
        throw FormatError("MOT evaluation frame must be finite");
    }
    EvaluatedTrack result;
    if (track.frames.empty()) {
        return result;
    }
    const auto indices = channelIndices(track.channelMask);
    const std::size_t channels = indices.count;
    if (track.values.size() != track.frames.size() * channels) {
        throw FormatError("MOT track key storage is inconsistent");
    }

    std::size_t left = 0;
    std::size_t right = 0;
    if (track.frames.size() == 1 || frame <= track.frames.front()) {
        left = right = 0;
    } else if (frame >= track.frames.back()) {
        left = right = track.frames.size() - 1;
    } else {
        right = static_cast<std::size_t>(
            std::upper_bound(track.frames.begin(), track.frames.end(), frame) - track.frames.begin()
        );
        left = right - 1;
    }

    for (std::size_t channel = 0; channel < channels; ++channel) {
        const auto channelIndex = indices.data[channel];
        result.present[channelIndex] = true;
        const auto& start = track.values[left * channels + channel];
        if (left == right) {
            result.values[channelIndex] = start.value;
        } else {
            result.values[channelIndex] = evaluateKeyPair(
                start,
                track.values[right * channels + channel],
                static_cast<float>(track.frames[left]),
                static_cast<float>(track.frames[right]),
                frame
            );
        }
    }
    return result;
}

float evaluateMaterialTrack(const MaterialTrack& track, float frame) {
    if (!std::isfinite(frame) || track.keys.empty()) {
        throw FormatError("MANM evaluation requires a finite frame and at least one key");
    }
    if (track.keys.size() == 1 || frame <= track.keys.front().frame) {
        return track.keys.front().value;
    }
    if (frame >= track.keys.back().frame) {
        return track.keys.back().value;
    }
    const auto rightIterator = std::upper_bound(
        track.keys.begin(),
        track.keys.end(),
        frame,
        [](float value, const MaterialKey& key) { return value < key.frame; }
    );
    const auto right = static_cast<std::size_t>(rightIterator - track.keys.begin());
    const auto left = right - 1;
    const auto& start = track.keys[left];
    const auto& end = track.keys[right];
    const float duration = end.frame - start.frame;
    const float u = (frame - start.frame) / duration;
    const float u2 = u * u;
    const float u3 = u2 * u;
    const float h00 = 2.0F * u3 - 3.0F * u2 + 1.0F;
    const float h10 = u3 - 2.0F * u2 + u;
    const float h01 = -2.0F * u3 + 3.0F * u2;
    const float h11 = u3 - u2;
    return h00 * start.value + h10 * duration * start.outgoingTangent +
           h01 * end.value + h11 * duration * end.incomingTangent;
}

float effectiveFrame(float requestedFrame, std::uint32_t durationFrames, bool loop) {
    if (!std::isfinite(requestedFrame)) {
        throw FormatError("animation frame must be finite");
    }
    if (durationFrames == 0) {
        return 0.0F;
    }
    const float duration = static_cast<float>(durationFrames);
    if (loop) {
        float result = std::fmod(requestedFrame, duration);
        if (result < 0.0F) {
            result += duration;
        }
        return result;
    }
    return std::clamp(requestedFrame, 0.0F, duration);
}

Pose makeBindPose(const Skeleton& skeleton) {
    Pose pose;
    pose.reserve(skeleton.bones.size());
    for (const auto& bone : skeleton.bones) {
        pose.push_back(bone.bindTransform);
    }
    return pose;
}

void applySkeletalLayer(
    Pose& pose,
    const Skeleton& skeleton,
    const std::vector<SkeletalClipSample>& samples
) {
    if (pose.size() != skeleton.bones.size()) {
        throw FormatError("pose and skeleton bone counts do not match");
    }
    using Contributions = std::array<std::vector<std::pair<float, float>>, 9>;
    std::vector<Contributions> contributions(pose.size());
    for (const auto& sample : samples) {
        if (sample.clip == nullptr) {
            throw FormatError("skeletal layer contains a null clip");
        }
        validateWeight(sample.weight);
        if (sample.weight == 0.0F) {
            continue;
        }
        const float frame = effectiveFrame(
            sample.requestedFrame, sample.clip->durationFrames, sample.loop
        );
        for (const auto& track : sample.clip->tracks) {
            std::uint32_t resolvedId = track.globalBoneId;
            if (sample.aliases != nullptr) {
                const auto alias = sample.aliases->find(resolvedId);
                if (alias != sample.aliases->end()) {
                    resolvedId = alias->second;
                }
            }
            const auto slot = skeleton.slotByGlobalId.find(resolvedId);
            if (slot == skeleton.slotByGlobalId.end()) {
                throw FormatError("MOT track global bone ID is absent from the skeleton");
            }
            const auto evaluated = evaluateTrack(track, frame);
            for (std::size_t channel = 0; channel < evaluated.present.size(); ++channel) {
                if (evaluated.present[channel]) {
                    contributions[slot->second][channel].emplace_back(
                        sample.weight, evaluated.values[channel]
                    );
                }
            }
        }
    }
    for (std::size_t slot = 0; slot < pose.size(); ++slot) {
        for (std::size_t channel = 0; channel < 9; ++channel) {
            if (contributions[slot][channel].empty()) {
                continue;
            }
            auto& destination = transformChannel(pose[slot], channel);
            destination = blendValues(
                destination, contributions[slot][channel], channel >= 3 && channel <= 5
            );
        }
    }
}

std::vector<MaterialParameter> evaluateMaterialLayer(
    const std::vector<MaterialClipSample>& samples
) {
    using Key = std::pair<std::uint32_t, std::uint32_t>;
    std::map<Key, std::vector<std::pair<float, float>>> contributions;
    for (const auto& sample : samples) {
        if (sample.clip == nullptr) {
            throw FormatError("material layer contains a null clip");
        }
        validateWeight(sample.weight);
        if (sample.weight == 0.0F) {
            continue;
        }
        const float frame = effectiveFrame(
            sample.requestedFrame, sample.clip->durationFrames, sample.loop
        );
        for (const auto& target : sample.clip->targets) {
            for (const auto& track : target.tracks) {
                contributions[{target.targetId, track.parameterId}].emplace_back(
                    sample.weight, evaluateMaterialTrack(track, frame)
                );
            }
        }
    }
    std::vector<MaterialParameter> result;
    result.reserve(contributions.size());
    for (const auto& item : contributions) {
        result.push_back(
            {item.first.first, item.first.second, blendValues(0.0F, item.second, false)}
        );
    }
    return result;
}

std::array<float, 4> gltfQuaternion(const Vec3& eulerRadians) {
    const float sx = std::sin(eulerRadians.x * 0.5F);
    const float cx = std::cos(eulerRadians.x * 0.5F);
    const float sy = std::sin(eulerRadians.y * 0.5F);
    const float cy = std::cos(eulerRadians.y * 0.5F);
    const float sz = std::sin(eulerRadians.z * 0.5F);
    const float cz = std::cos(eulerRadians.z * 0.5F);
    return {
        cz * cy * sx - sz * sy * cx,
        cz * sy * cx + sz * cy * sx,
        sz * cy * cx - cz * sy * sx,
        cz * cy * cx + sz * sy * sx,
    };
}

}  // namespace loveplus::animation
