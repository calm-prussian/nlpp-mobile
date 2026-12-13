using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    public static class LovePlusNativeMotionCatalog
    {
        private sealed class Phase
        {
            public uint resource;
            public string animation, name;
            public int duration, physical_package;
        }
        private sealed class Motion
        {
            public int logical_package, property_raw;
            public bool auto_idle;
            public Phase[] phases;
        }
        private sealed class Selector { public int index, option; }
        public sealed class Defaults
        {
            public uint standby_selector;
            public int idle_wait_span, idle_wait_minimum;
            public uint[] random_seed;
        }
        private sealed class Document
        {
            public string schema;
            public int selector_count, groups;
            public Motion[] motions;
            public Selector[] selectors;
            public Defaults defaults;
            public int[] clothing_variants;
        }
        private static Document data;
        private static LovePlusMotionTargetData[] targets;
        private static LovePlusMotionTargetData[] fallbackTargets;
        public static async System.Threading.Tasks.Task PrepareAsync()
        {
            if (data != null) return;
            var parsed = await LovePlus.Content.LovePlusCatalogPreparation.ReadResourceAsync(
                "LovePlusDemo/NativeMotions", Parse);
            if (data == null) Publish(parsed);
        }

        private static Document Parse(string json)
        {
            var parsed = json == null ? null : JsonConvert.DeserializeObject<Document>(json);
            if (parsed?.schema != "loveplus-native-motions-v1" || parsed.selector_count != 1370 ||
                parsed.groups != 9 || parsed.selectors.Length != 12330)
                throw new InvalidDataException("Original motion resource binding is missing.");
            return parsed;
        }

        private static void Publish(Document parsed)
        {
            targets = new LovePlusMotionTargetData[parsed.selectors.Length];
            fallbackTargets = new LovePlusMotionTargetData[parsed.groups];
            data = parsed;
        }
        public static Defaults NativeDefaults
        {
            get { if (data == null) Target(0, 0, 0); return data.defaults; }
        }

        public static int VariantForClothing(LovePlusCommittedFashionState state)
        {
            if (data == null) Target(0, 0, 0);
            if (state == null) return 0;
            // Descriptor +0x18 is the coat slot; +0x0c is the primary body.
            // Their slot types are also used by the verified Fashion owner.
            if (state.ClothResolutions.Any(value => value.Record.type == 3 && value.Selector > 0)) return 0;
            var body = state.ClothResolutions.FirstOrDefault(value => value.Record.family != "leg" &&
                (value.Record.type == 0 || value.Record.type == 1 || value.Record.type == 4));
            return body == null || body.Selector > ushort.MaxValue ? 0 : data.clothing_variants[body.Selector];
        }

        // 0x1fe188..0x1fe294: signed Script2Motion second word, used only
        // when the script's explicit face pair is (-1,-1).
        public static uint? StartFace(LovePlusMotionTargetData target, uint? explicitFace)
        {
            if (explicitFace.HasValue) return explicitFace;
            var option = unchecked((short)target.option_raw_u16);
            return option == -1 ? (uint?)null : unchecked((uint)option);
        }

        // 7252d4 compares resolved Script2Motion indices, including aliases.
        public static bool IsCurrentResource(LovePlusMotionTargetData bound, short selector) =>
            bound != null && bound.native_motion_list_index >= 0 &&
            Target(unchecked((uint)selector), bound.character_axis, bound.model_variant_axis)?.native_motion_list_index ==
                bound.native_motion_list_index;

        // 0x001fd6ec: when Script2Motion (0x0066e814) returns null for an unmapped selector,
        // native playback falls back to MotionList[2] (default standby motion).
        public static LovePlusMotionTargetData FallbackMotionList2(int presentationAxis, int variant)
        {
            if (data == null)
            {
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMotions");
                Publish(Parse(asset == null ? null : asset.text));
            }
            if (data.motions == null || data.motions.Length <= 2 ||
                presentationAxis < 0 || presentationAxis >= LovePlusCharacterAxes.CharacterCount ||
                variant < 0 || variant > 2)
                return null;
            var storyGirl = LovePlusCharacterAxes.StoryGirlFromPresentationAxis(presentationAxis);
            var group = variant * LovePlusCharacterAxes.CharacterCount + storyGirl;
            if (fallbackTargets[group] != null) return fallbackTargets[group];
            var motion = data.motions[2];
            return fallbackTargets[group] = new LovePlusMotionTargetData
            {
                runtime_group = group, character_axis = presentationAxis, model_variant_axis = variant,
                package_id = motion.phases[0].physical_package,
                native_logical_package = motion.logical_package, native_motion_list_index = 2,
                native_auto_idle = motion.auto_idle,
                option_raw_u16 = -1, property_raw_u16 = motion.property_raw,
                property_mode = motion.phases.Length, initial_phase_group = 1,
                phase_groups = motion.phases.Select((phase, ordinal) => new LovePlusMotionPhaseGroupData
                {
                    phase_group = ordinal + 1, raw_resource_group_id = ordinal + 1,
                    primary_pack_descriptor_index_one_based = ordinal + 1,
                    name_suffix = (ordinal + 1).ToString(), primary = phase.name,
                    native_resource = phase.resource, native_duration = phase.duration,
                    auxiliaries = Array.Empty<string>(),
                    parallel_auxiliary_descriptor_indices_one_based = Array.Empty<int>()
                }).ToArray(),
                portable_distinct_phase_sequence = Enumerable.Range(1, motion.phases.Length).ToArray(),
                portable_terminal_behavior = motion.property_raw == 4 ? "wrap_to_phase_1" : "hold_last_phase",
                grouping_status = "native_pack_descriptor_groups",
                unclassified_clips = Array.Empty<string>(), clips = motion.phases.Select(phase => phase.name).ToArray()
            };
        }

        public static LovePlusMotionTargetData Target(uint selector, int presentationAxis, int variant)
        {
            if (data == null)
            {
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMotions");
                Publish(Parse(asset == null ? null : asset.text));
            }
            if (selector >= data.selector_count ||
                presentationAxis < 0 || presentationAxis >= LovePlusCharacterAxes.CharacterCount ||
                variant < 0 || variant > 2)
                return null;
            // on -> 230e24 -> 1fc33c stores the raw story girl. 1fd6ec
            // passes it to Script2Motion alongside the clothing variant.
            var storyGirl = LovePlusCharacterAxes.StoryGirlFromPresentationAxis(presentationAxis);
            var group = variant * LovePlusCharacterAxes.CharacterCount + storyGirl;
            var index = (int)selector + data.selector_count * group;
            if (targets[index] != null) return targets[index];
            var binding = data.selectors[index];
            var motion = data.motions[binding.index];
            return targets[index] = new LovePlusMotionTargetData
            {
                runtime_group = group, character_axis = presentationAxis, model_variant_axis = variant,
                package_id = motion.phases[0].physical_package,
                native_logical_package = motion.logical_package, native_motion_list_index = binding.index,
                native_auto_idle = motion.auto_idle,
                option_raw_u16 = binding.option, property_raw_u16 = motion.property_raw,
                property_mode = motion.phases.Length, initial_phase_group = 1,
                phase_groups = motion.phases.Select((phase, ordinal) => new LovePlusMotionPhaseGroupData
                {
                    phase_group = ordinal + 1, raw_resource_group_id = ordinal + 1,
                    primary_pack_descriptor_index_one_based = ordinal + 1,
                    name_suffix = (ordinal + 1).ToString(), primary = phase.name,
                    native_resource = phase.resource, native_duration = phase.duration,
                    // 0x222eb0 owns skirt companions; they are not phase clocks.
                    auxiliaries = Array.Empty<string>(),
                    parallel_auxiliary_descriptor_indices_one_based = Array.Empty<int>()
                }).ToArray(),
                portable_distinct_phase_sequence = Enumerable.Range(1, motion.phases.Length).ToArray(),
                portable_terminal_behavior = motion.property_raw == 4 ? "wrap_to_phase_1" : "hold_last_phase",
                grouping_status = "native_pack_descriptor_groups",
                unclassified_clips = Array.Empty<string>(), clips = motion.phases.Select(phase => phase.name).ToArray()
            };
        }
    }
}
