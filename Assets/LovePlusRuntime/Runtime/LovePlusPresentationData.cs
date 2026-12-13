using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusPresentationDocument
    {
        public const string Schema = "loveplus-unity-presentation-v3";

        public string schema;
        public int motion_selector_count;
        public int motion_character_axis_count;
        public string motion_character_axis_semantics;
        public int motion_model_variant_axis_count;
        public string motion_model_variant_axis_semantics;
        public int motion_runtime_group_count;
        public LovePlusMotionSelectorData[] motion_selectors =
            Array.Empty<LovePlusMotionSelectorData>();
        public LovePlusFacePresetData[] face_presets =
            Array.Empty<LovePlusFacePresetData>();
        public LovePlusPresentationRuntimePolicyData runtime_policy;

        [JsonIgnore] private Dictionary<uint, LovePlusMotionSelectorData> motionBySelector;
        [JsonIgnore] private Dictionary<uint, LovePlusFacePresetData> faceBySelector;

        public static LovePlusPresentationDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("LovePlus presentation JSON is empty.", nameof(json));
            }

            LovePlusPresentationDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusPresentationDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus presentation JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema)
            {
                throw new FormatException(
                    $"Unsupported LovePlus presentation schema: {document?.schema ?? "<missing>"}.");
            }

            document.ValidateAndIndex();
            return document;
        }

        public static LovePlusPresentationDocument FromReader(TextReader input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            LovePlusPresentationDocument document;
            try
            {
                using (var reader = new JsonTextReader(input) { CloseInput = false })
                {
                    var serializer = LovePlus.Content.LovePlusCatalogJson.CreateSerializer();
                    document = serializer.Deserialize<LovePlusPresentationDocument>(reader);
                }
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus presentation JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema)
                throw new FormatException($"Unsupported LovePlus presentation schema: {document?.schema ?? "<missing>"}.");
            document.ValidateAndIndex();
            return document;
        }

        public bool TryGetMotion(uint selector, out LovePlusMotionSelectorData value)
        {
            EnsureIndexed();
            return motionBySelector.TryGetValue(selector, out value);
        }

        public bool TryGetMotionTarget(
            uint selector,
            int characterAxis,
            int modelVariantAxis,
            out LovePlusMotionTargetData value)
        {
            value = null;
            if (characterAxis < 0 || characterAxis >= motion_character_axis_count ||
                modelVariantAxis < 0 || modelVariantAxis >= motion_model_variant_axis_count ||
                !TryGetMotion(selector, out _))
            {
                return false;
            }
            // Correct legacy v3 metadata at the read boundary. The external pack
            // itself is unchanged; native IDs are resolved by img.bin, not by
            // treating their high16 as extraction directory ordinals.
            value = LovePlusNativeMotionCatalog.Target(selector, characterAxis, modelVariantAxis);
            return true;
        }

        public bool TryGetFace(uint selector, out LovePlusFacePresetData value)
        {
            EnsureIndexed();
            return faceBySelector.TryGetValue(selector, out value);
        }

        private void EnsureIndexed()
        {
            if (motionBySelector == null || faceBySelector == null)
            {
                ValidateAndIndex();
            }
        }

        private void ValidateAndIndex()
        {
            if (motion_selector_count != 1370 || motion_character_axis_count != 3 ||
                motion_character_axis_semantics != "controller_character_index_high_confidence" ||
                motion_model_variant_axis_count != 3 ||
                motion_model_variant_axis_semantics !=
                    "model_dependent_variant_exact_enum_unknown" ||
                motion_runtime_group_count != 9)
            {
                throw new FormatException(
                    "LovePlus presentation data does not match the verified 1370 x (3 character x 3 model) layout.");
            }
            if (motion_selectors == null || motion_selectors.Length != motion_selector_count)
            {
                throw new FormatException(
                    $"LovePlus presentation data contains {motion_selectors?.Length ?? 0} motion selectors; expected {motion_selector_count}.");
            }
            if (face_presets == null || face_presets.Length != 64)
            {
                throw new FormatException(
                    $"LovePlus presentation data contains {face_presets?.Length ?? 0} face presets; expected 64.");
            }

            motionBySelector = new Dictionary<uint, LovePlusMotionSelectorData>(motion_selectors.Length);
            for (var index = 0; index < motion_selectors.Length; index++)
            {
                var row = motion_selectors[index] ??
                    throw new FormatException($"Motion selector row {index} is null.");
                if (row.selector != index || row.runtime_targets == null ||
                    row.runtime_targets.Length != motion_runtime_group_count)
                {
                    throw new FormatException(
                        $"Motion selector row {index} is not dense and nine-target.");
                }
                for (var runtimeGroup = 0; runtimeGroup < row.runtime_targets.Length; runtimeGroup++)
                {
                    var target = row.runtime_targets[runtimeGroup] ??
                        throw new FormatException(
                            $"Motion selector {index} target {runtimeGroup} is null.");
                    if (target.runtime_group != runtimeGroup ||
                        target.runtime_group !=
                            target.model_variant_axis * motion_character_axis_count +
                            target.character_axis ||
                        target.character_axis < 0 ||
                        target.character_axis >= motion_character_axis_count ||
                        target.model_variant_axis < 0 ||
                        target.model_variant_axis >= motion_model_variant_axis_count ||
                        target.property_mode < 1 || target.property_mode > 4 ||
                        target.phase_groups == null || target.clips == null ||
                        target.portable_distinct_phase_sequence == null ||
                        target.unclassified_clips == null ||
                        (target.phase_groups.Length == 0
                            ? target.initial_phase_group != 0 ||
                              target.grouping_status != "special_auxiliary_table" ||
                              target.portable_terminal_behavior !=
                                  "special_table_not_body_phase_playback"
                            : target.initial_phase_group != 1 ||
                              (target.portable_terminal_behavior != "hold_last_phase" &&
                               target.portable_terminal_behavior != "wrap_to_phase_1")))
                    {
                        throw new FormatException(
                            $"Motion selector {index} group {runtimeGroup} has an invalid runtime target.");
                    }
                    for (var phaseIndex = 0; phaseIndex < target.phase_groups.Length; phaseIndex++)
                    {
                        var phase = target.phase_groups[phaseIndex] ??
                            throw new FormatException(
                                $"Motion selector {index} group {runtimeGroup} phase {phaseIndex} is null.");
                        if (phase.phase_group != phaseIndex + 1 ||
                            phase.raw_resource_group_id != phase.phase_group ||
                            phase.primary_pack_descriptor_index_one_based !=
                                phase.raw_resource_group_id ||
                            string.IsNullOrWhiteSpace(phase.name_suffix) ||
                            string.IsNullOrWhiteSpace(phase.primary) ||
                            phase.auxiliaries == null ||
                            Array.Exists(phase.auxiliaries, string.IsNullOrWhiteSpace) ||
                            phase.parallel_auxiliary_descriptor_indices_one_based == null ||
                            phase.parallel_auxiliary_descriptor_indices_one_based.Length !=
                                phase.auxiliaries.Length ||
                            Array.Exists(
                                phase.parallel_auxiliary_descriptor_indices_one_based,
                                value => value <= 0))
                        {
                            throw new FormatException(
                                $"Motion selector {index} group {runtimeGroup} phase {phaseIndex} is invalid.");
                        }
                    }
                    for (var sequenceIndex = 0;
                         sequenceIndex < target.portable_distinct_phase_sequence.Length;
                         sequenceIndex++)
                    {
                        if (target.portable_distinct_phase_sequence[sequenceIndex] !=
                                sequenceIndex + 1 ||
                            target.portable_distinct_phase_sequence[sequenceIndex] >
                                target.phase_groups.Length)
                        {
                            throw new FormatException(
                                $"Motion selector {index} group {runtimeGroup} has an invalid portable phase sequence.");
                        }
                    }
                }
                motionBySelector.Add(row.selector, row);
            }

            faceBySelector = new Dictionary<uint, LovePlusFacePresetData>(face_presets.Length);
            for (var index = 0; index < face_presets.Length; index++)
            {
                var preset = face_presets[index] ??
                    throw new FormatException($"Face preset row {index} is null.");
                if (preset.selector != index || preset.assets_by_character == null)
                {
                    throw new FormatException($"Face preset row {index} is not dense or lacks assets.");
                }
                foreach (var character in new[] { "manaka", "nene", "rinko" })
                {
                    if (!preset.assets_by_character.TryGetValue(character, out var assets) ||
                        assets == null || string.IsNullOrWhiteSpace(assets.brow) ||
                        assets.eye_pose_pair == null || assets.eye_pose_pair.Length != 2 ||
                        assets.mouth_open_type_0_to_5 == null ||
                        assets.mouth_open_type_0_to_5.Length != 6)
                    {
                        throw new FormatException(
                            $"Face preset {index} has invalid {character} facial assets.");
                    }
                }
                faceBySelector.Add(preset.selector, preset);
            }
        }
    }

    [Serializable]
    public sealed class LovePlusMotionSelectorData
    {
        public uint selector;
        public LovePlusMotionTargetData[] runtime_targets =
            Array.Empty<LovePlusMotionTargetData>();
    }

    [Serializable]
    public sealed class LovePlusMotionTargetData
    {
        public int runtime_group;
        public int character_axis;
        public int model_variant_axis;
        public int package_id;
        public int native_logical_package;
        public int native_motion_list_index;
        public bool native_auto_idle;
        public int option_raw_u16;
        public int property_raw_u16;
        public int property_mode;
        public int initial_phase_group;
        public LovePlusMotionPhaseGroupData[] phase_groups =
            Array.Empty<LovePlusMotionPhaseGroupData>();
        public int[] portable_distinct_phase_sequence = Array.Empty<int>();
        public string portable_terminal_behavior;
        public string grouping_status;
        public string[] unclassified_clips = Array.Empty<string>();
        public string[] clips = Array.Empty<string>();
    }

    [Serializable]
    public sealed class LovePlusMotionPhaseGroupData
    {
        public int phase_group;
        public int raw_resource_group_id;
        public uint native_resource;
        public int native_duration;
        public int primary_pack_descriptor_index_one_based;
        public string name_suffix;
        public string primary;
        public string[] auxiliaries = Array.Empty<string>();
        public int[] parallel_auxiliary_descriptor_indices_one_based = Array.Empty<int>();
    }

    [Serializable]
    public sealed class LovePlusFacePresetData
    {
        public uint selector;
        public int brow_index;
        public int mouth_group;
        public int blink_profile_raw;
        public int eye_pose_pair_index;
        public long idle_behavior_raw_i64;
        public bool special_face_flag;
        public Dictionary<string, LovePlusCharacterFaceAssetsData> assets_by_character =
            new Dictionary<string, LovePlusCharacterFaceAssetsData>();
    }

    [Serializable]
    public sealed class LovePlusCharacterFaceAssetsData
    {
        public string brow;
        public string[] eye_pose_pair = Array.Empty<string>();
        public string[] mouth_open_type_0_to_5 = Array.Empty<string>();
    }

    [Serializable]
    public sealed class LovePlusPresentationRuntimePolicyData
    {
        public string motion_axes;
        public string motion_phase_groups;
        public string eye_pose_pair;
        public string face_selector_range;
    }
}
