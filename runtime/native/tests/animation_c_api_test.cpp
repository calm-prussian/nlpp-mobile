#include "loveplus/animation_c_api.h"

#include <cmath>
#include <cstdint>
#include <cstring>
#include <iostream>
#include <stdexcept>
#include <vector>

namespace {

void pushU16(std::vector<uint8_t>& buf, uint16_t v) {
    buf.push_back(static_cast<uint8_t>(v & 0xFFU));
    buf.push_back(static_cast<uint8_t>((v >> 8U) & 0xFFU));
}

void pushU32(std::vector<uint8_t>& buf, uint32_t v) {
    buf.push_back(static_cast<uint8_t>(v & 0xFFU));
    buf.push_back(static_cast<uint8_t>((v >> 8U) & 0xFFU));
    buf.push_back(static_cast<uint8_t>((v >> 16U) & 0xFFU));
    buf.push_back(static_cast<uint8_t>((v >> 24U) & 0xFFU));
}

void pushF32(std::vector<uint8_t>& buf, float f) {
    uint32_t bits = 0;
    std::memcpy(&bits, &f, sizeof(bits));
    pushU32(buf, bits);
}

void require(bool cond, const char* msg) {
    if (!cond) {
        throw std::runtime_error(msg);
    }
}

void requireNear(float actual, float expected, float eps, const char* msg) {
    if (std::fabs(actual - expected) > eps) {
        throw std::runtime_error(msg);
    }
}

std::vector<uint8_t> makeSyntheticMot() {
    // 1 track (boneId=42), duration=20 frames, 2 keys (0, 20), channels: TX (0x100) + RY (0x010)
    // Header: 28 bytes + 1 track offset (4 bytes) = 32 (0x20)
    // Track block at 0x20: keyCount=2 (2B), mask=0x110 (2B), frames=[0,20] (4B) -> already 4-byte aligned (0x28)
    // Tokens: 2 keys * 2 channels = 4 tokens * 4B = 16B -> ends at 0x38
    // Hermite table at 0x38: 2 entries * 12B = 24B -> ends at 0x50
    // Linear table at 0x50: 2 entries * 4B = 8B -> ends at 0x58
    // Bone map at 0x58: 1 * 4B = 4B -> total 0x5C
    std::vector<uint8_t> b;
    b.insert(b.end(), {'M', 'O', 'T', ' '});
    pushU32(b, 1U);      // version
    pushU32(b, 1U);      // trackCount
    pushU32(b, 0x58U);   // boneMapOffset
    pushU32(b, 20U);     // durationFrames
    pushU32(b, 0x38U);   // curveOffset
    pushU32(b, 0x50U);   // linearOffset
    pushU32(b, 0x20U);   // track[0] offset

    // Track[0]
    pushU16(b, 2U);      // keyCount
    pushU16(b, 0x0110U); // TX + RY
    pushU16(b, 0U);      // frame 0
    pushU16(b, 20U);     // frame 20
    // key 0: TX=linear[0]=10.0, RY=hermite[0]=0.0
    pushU32(b, 0x80000000U | 0U);
    pushU32(b, 0U);
    // key 1: TX=linear[1]=30.0, RY=hermite[1]=0.5
    pushU32(b, 0x80000000U | 1U);
    pushU32(b, 1U);

    // Hermite table (2 entries)
    pushF32(b, 0.0F); pushF32(b, 0.0F); pushF32(b, 0.0F);
    pushF32(b, 0.5F); pushF32(b, 0.0F); pushF32(b, 0.0F);

    // Linear table (2 entries)
    pushF32(b, 10.0F);
    pushF32(b, 30.0F);

    // Bone map
    pushU32(b, 42U);
    return b;
}

std::vector<uint8_t> makeSyntheticManm() {
    // Header (20B) + 1 target (12B -> ends at 32) + 1 track (8B + 2*4B = 16B -> ends at 48) + 2 keys (32B -> ends at 80)
    std::vector<uint8_t> b;
    b.insert(b.end(), {'M', 'A', 'N', 'M'});
    pushU32(b, 10U);   // duration
    pushU32(b, 0U);    // reserved
    pushU32(b, 1U);    // targetCount
    pushU32(b, 48U);   // keyTableOffset

    // Target 0
    pushU32(b, 7U);    // targetId
    pushU32(b, 1U);    // trackCount
    pushU32(b, 32U);   // trackOffset

    // Track 0
    pushU32(b, 0xF0000003U); // parameterId = 3
    pushU32(b, 2U);          // keyCount = 2
    pushU32(b, 0U);          // key 0
    pushU32(b, 1U);          // key 1

    // Key 0: frame=0, value=0.2
    pushF32(b, 0.0F); pushF32(b, 0.2F); pushF32(b, 0.0F); pushF32(b, 0.0F);
    // Key 1: frame=10, value=0.8
    pushF32(b, 10.0F); pushF32(b, 0.8F); pushF32(b, 0.0F); pushF32(b, 0.0F);
    return b;
}

}  // namespace

int main() {
    try {
        require(loveplus_anim_abi_version() == LOVEPLUS_ANIM_ABI_VERSION, "ABI version mismatch");

        const auto motBytes = makeSyntheticMot();
        uint32_t duration = 0;
        uint32_t trackCount = 0;
        auto* mot = loveplus_anim_mot_parse(motBytes.data(), motBytes.size(), &duration, &trackCount);
        require(mot != nullptr, "failed to parse synthetic MOT");
        require(duration == 20U && trackCount == 1U, "unexpected MOT metadata");
        require(loveplus_anim_mot_find_track(mot, 42U) == 0, "failed to locate bone 42");
        require(loveplus_anim_mot_find_track(mot, 99U) == -1, "unexpected match for absent bone");

        LovePlusAnimBoundTrack binding{};
        binding.track_index = 0;
        binding.base_tx = 0.0F;
        binding.base_ty = 5.0F;
        binding.base_tz = -2.0F;
        binding.base_sx = 1.0F;
        binding.base_sy = 1.0F;
        binding.base_sz = 1.0F;

        LovePlusAnimUnityPose pose{};
        require(loveplus_anim_mot_sample_unity_batch(mot, 10.0F, &binding, 1U, &pose) == 0,
                "batch MOT sample failed");
        // At frame 10 (midpoint of 0..20): TX = 20.0 -> Unity px = -20.0 * 0.01 = -0.20; TY = 5.0 * 0.01 = 0.05
        requireNear(pose.px, -0.20F, 1e-5F, "Unity px mismatch");
        requireNear(pose.py, 0.05F, 1e-5F, "Unity py mismatch");
        requireNear(pose.pz, -0.02F, 1e-5F, "Unity pz mismatch");
        requireNear(pose.sx, 1.0F, 1e-6F, "Unity sx mismatch");
        loveplus_anim_mot_destroy(mot);

        const auto manmBytes = makeSyntheticManm();
        uint32_t manmDuration = 0;
        uint32_t flatCount = 0;
        auto* manm = loveplus_anim_manm_parse(manmBytes.data(), manmBytes.size(), &manmDuration, &flatCount);
        require(manm != nullptr, "failed to parse synthetic MANM");
        require(manmDuration == 10U && flatCount == 1U, "unexpected MANM metadata");
        float matVal = 0.0F;
        require(loveplus_anim_manm_evaluate_flat(manm, 5.0F, &matVal, 1U) == 0, "MANM evaluate failed");
        requireNear(matVal, 0.5F, 1e-5F, "MANM midpoint Hermite mismatch");
        loveplus_anim_manm_destroy(manm);

        std::cout << "LOVEPLUS_NATIVE_ANIM_C_API_TEST_PASS\n";
        return 0;
    } catch (const std::exception& ex) {
        std::cerr << "LOVEPLUS_NATIVE_ANIM_C_API_TEST_FAIL: " << ex.what() << "\n";
        return 1;
    }
}
