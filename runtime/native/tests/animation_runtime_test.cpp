#include "loveplus/animation_runtime.hpp"

#include <cmath>
#include <cstdint>
#include <fstream>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

namespace {

using loveplus::animation::BoneAliases;
using loveplus::animation::FormatError;
using loveplus::animation::MaterialClipSample;
using loveplus::animation::SkeletalClipSample;

std::vector<std::uint8_t> readFile(const std::string& path) {
    std::ifstream input(path, std::ios::binary | std::ios::ate);
    if (!input) {
        throw std::runtime_error("cannot open " + path);
    }
    const auto end = input.tellg();
    if (end < 0) {
        throw std::runtime_error("cannot size " + path);
    }
    std::vector<std::uint8_t> data(static_cast<std::size_t>(end));
    input.seekg(0);
    input.read(reinterpret_cast<char*>(data.data()), static_cast<std::streamsize>(data.size()));
    if (!input) {
        throw std::runtime_error("cannot read " + path);
    }
    return data;
}

void require(bool condition, const char* message) {
    if (!condition) {
        throw std::runtime_error(message);
    }
}

void requireNear(float actual, float expected, float tolerance, const char* message) {
    if (std::fabs(actual - expected) > tolerance) {
        throw std::runtime_error(
            std::string(message) + ": actual=" + std::to_string(actual) +
            " expected=" + std::to_string(expected)
        );
    }
}

std::string workspacePath(const std::string& relative) {
    return std::string(LOVEPLUS_WORKSPACE) + "/" + relative;
}

loveplus::animation::SkeletalClip readMot(const std::string& relative) {
    const auto bytes = readFile(workspacePath(relative));
    return loveplus::animation::parseMot(bytes.data(), bytes.size());
}

}  // namespace

int main() {
    try {
        const auto manakaBoneBytes = readFile(
            workspacePath("resource/models/source_packages/Package_04077/m_body_00.bone")
        );
        const auto bodyBytes = readFile(
            workspacePath("resource/animations/source_clips/Package_02829/m_08130_00.mot")
        );
        const auto manaka = loveplus::animation::parseBone(
            manakaBoneBytes.data(), manakaBoneBytes.size()
        );
        const auto body = loveplus::animation::parseMot(bodyBytes.data(), bodyBytes.size());
        require(manaka.bones.size() == 254, "Manaka skeleton must have 254 bones");
        require(body.durationFrames == 141, "body clip duration mismatch");
        require(body.tracks.size() == 60, "body clip track count mismatch");

        const auto firstTrack = loveplus::animation::evaluateTrack(body.tracks.front(), 70.0F);
        require(firstTrack.present[0] && firstTrack.present[5], "first body track channel mask mismatch");
        requireNear(firstTrack.values[0], 0.093653291F, 1.0e-5F, "MOT translation X mismatch");
        requireNear(firstTrack.values[1], 80.9227676F, 1.0e-4F, "MOT translation Y mismatch");
        requireNear(firstTrack.values[4], 0.100109406F, 1.0e-5F, "MOT rotation Y mismatch");

        auto pose = loveplus::animation::makeBindPose(manaka);
        loveplus::animation::applySkeletalLayer(
            pose, manaka, {SkeletalClipSample{&body, 70.0F, 1.0F, true, nullptr}}
        );
        const auto rootSlot = manaka.slotByGlobalId.at(12);
        requireNear(pose[rootSlot].translation.y, 80.9227676F, 1.0e-4F, "layer output mismatch");

        const auto lower = readMot(
            "resource/animations/source_clips/Package_03558/m_lower000.mot"
        );
        const auto upper = readMot(
            "resource/animations/source_clips/Package_03579/m_upper001.mot"
        );
        const auto skirt = readMot(
            "resource/animations/source_clips/Package_02633/m_01520_30_skirt.mot"
        );
        const auto hand = readMot(
            "resource/animations/source_clips/Package_03557/m_hand001.mot"
        );
        const auto brow = readMot(
            "resource/animations/source_clips/Package_03556/m__brow__m_brow_02.mot"
        );
        const auto eye = readMot(
            "resource/animations/source_clips/Package_03556/m__eye__m_eye_03.mot"
        );
        const auto mouth = readMot(
            "resource/animations/source_clips/Package_03556/m__mouth__m_mouth_d5.mot"
        );
        loveplus::animation::applySkeletalLayer(
            pose, manaka, {SkeletalClipSample{&lower, 0.0F, 1.0F, false, nullptr}}
        );
        loveplus::animation::applySkeletalLayer(
            pose, manaka, {SkeletalClipSample{&upper, 35.0F, 0.35F, true, nullptr}}
        );
        loveplus::animation::applySkeletalLayer(
            pose, manaka, {SkeletalClipSample{&skirt, 46.5F, 1.0F, true, nullptr}}
        );
        loveplus::animation::applySkeletalLayer(
            pose, manaka, {SkeletalClipSample{&hand, 0.0F, 1.0F, false, nullptr}}
        );
        loveplus::animation::applySkeletalLayer(
            pose, manaka, {SkeletalClipSample{&brow, 0.0F, 0.65F, false, nullptr}}
        );
        loveplus::animation::applySkeletalLayer(
            pose, manaka, {SkeletalClipSample{&eye, 0.0F, 1.0F, false, nullptr}}
        );
        loveplus::animation::applySkeletalLayer(
            pose, manaka, {SkeletalClipSample{&mouth, 0.0F, 0.8F, false, nullptr}}
        );
        requireNear(pose[rootSlot].translation.y, 80.9108200F, 1.0e-4F, "lower layer mismatch");
        requireNear(
            pose[manaka.slotByGlobalId.at(34)].rotationEuler.z,
            0.119669399F,
            1.0e-5F,
            "upper layer mismatch"
        );
        requireNear(
            pose[manaka.slotByGlobalId.at(303)].translation.y,
            11.2430307F,
            1.0e-4F,
            "skirt layer mismatch"
        );
        requireNear(
            pose[manaka.slotByGlobalId.at(274)].rotationEuler.z,
            1.90667349F,
            1.0e-5F,
            "hand layer mismatch"
        );
        requireNear(
            pose[manaka.slotByGlobalId.at(206)].rotationEuler.x,
            0.349065937F,
            1.0e-5F,
            "brow layer mismatch"
        );
        requireNear(
            pose[manaka.slotByGlobalId.at(190)].rotationEuler.y,
            0.314159006F,
            1.0e-5F,
            "eye layer mismatch"
        );
        requireNear(
            pose[manaka.slotByGlobalId.at(188)].translation.y,
            2.88061924F,
            1.0e-5F,
            "mouth layer mismatch"
        );
        const auto quaternion = loveplus::animation::gltfQuaternion(pose[rootSlot].rotationEuler);
        float quaternionLength = 0.0F;
        for (const float value : quaternion) {
            quaternionLength += value * value;
        }
        requireNear(quaternionLength, 1.0F, 1.0e-5F, "glTF quaternion is not normalized");

        const auto manmBytes = readFile(
            workspacePath("resource/animations/source_clips/Package_00236/m_head_01.manm")
        );
        const auto headMaterial = loveplus::animation::parseManm(
            manmBytes.data(), manmBytes.size()
        );
        require(headMaterial.durationFrames == 60, "MANM duration mismatch");
        const auto materialParameters = loveplus::animation::evaluateMaterialLayer(
            {MaterialClipSample{&headMaterial, 30.0F, 1.0F, true}}
        );
        require(materialParameters.size() == 2, "MANM parameter count mismatch");

        const auto neneBoneBytes = readFile(
            workspacePath("resource/models/source_packages/Package_00896/n_face.bone")
        );
        const auto nene = loveplus::animation::parseBone(neneBoneBytes.data(), neneBoneBytes.size());
        BoneAliases neneAliases{{148, 918}};
        auto nenePose = loveplus::animation::makeBindPose(nene);
        loveplus::animation::applySkeletalLayer(
            nenePose,
            nene,
            {SkeletalClipSample{&body, 70.0F, 1.0F, true, &neneAliases}}
        );
        require(nene.slotByGlobalId.count(918) == 1, "Nene alias target is absent");

        const auto deferredBytes = readFile(
            workspacePath("resource/animations/source_clips/Package_03079/m_31003_40.mot")
        );
        const auto deferred = loveplus::animation::parseMot(
            deferredBytes.data(), deferredBytes.size()
        );
        bool rejectedDeferred = false;
        try {
            auto deferredPose = loveplus::animation::makeBindPose(manaka);
            loveplus::animation::applySkeletalLayer(
                deferredPose,
                manaka,
                {SkeletalClipSample{&deferred, 0.0F, 1.0F, true, nullptr}}
            );
        } catch (const FormatError&) {
            rejectedDeferred = true;
        }
        require(rejectedDeferred, "runtime-only bone clip must not bind to the base character");

        std::cout << "VALID bones=" << manaka.bones.size() << " tracks=" << body.tracks.size()
                  << " materials=" << materialParameters.size() << " nene_alias=ok"
                  << " deferred_guard=ok\n";
        return 0;
    } catch (const std::exception& exception) {
        std::cerr << "FAILED " << exception.what() << '\n';
        return 1;
    }
}
