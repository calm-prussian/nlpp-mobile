using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusBackgroundDocument
    {
        public const string Schema = "loveplus-unity-backgrounds-v1";
        private const uint ExtendedSelectorSourceBase = 467u;
        private const uint ExtendedSelectorScriptBase = 5000u;
        private const uint ExtendedSelectorCount = 171u;

        public string schema;
        public int selection_row_count;
        public int resource_row_count;
        public uint default_context_mask;
        public uint room_background_selector;
        public uint room_background_base_id;
        public uint room_background_style_stride;
        public int room_background_style_count;
        public int image_rotation_degrees_clockwise;
        public LovePlusBackgroundSelectionData[] selection_rows =
            Array.Empty<LovePlusBackgroundSelectionData>();
        public LovePlusBackgroundResourceData[] resource_rows =
            Array.Empty<LovePlusBackgroundResourceData>();
        public LovePlusBackgroundImageOverrideData[] image_resource_overrides =
            Array.Empty<LovePlusBackgroundImageOverrideData>();

        [JsonIgnore] private Dictionary<uint, LovePlusBackgroundResourceData> resourcesById;
        [JsonIgnore] private Dictionary<uint, int> timeBandByBackgroundId;
        [JsonIgnore] private Dictionary<ulong, LovePlusBackgroundResourceData> imageOverridesByKey;

        public static LovePlusBackgroundDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("LovePlus background JSON is empty.", nameof(json));
            }

            LovePlusBackgroundDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusBackgroundDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus background JSON is malformed.", exception);
            }

            if (document == null || document.schema != Schema)
            {
                throw new FormatException(
                    $"Unsupported LovePlus background schema: {document?.schema ?? "<missing>"}.");
            }
            document.ValidateAndIndex();
            return document;
        }

        public bool TryResolve(
            uint requestedSelector,
            uint optionMask,
            out LovePlusBackgroundResolution resolution)
        {
            return TryResolve(
                requestedSelector, optionMask, default_context_mask, out resolution);
        }

        public bool TryResolveImageVariant(
            uint backgroundId,
            uint variantKey,
            out LovePlusBackgroundResourceData resource)
        {
            EnsureIndexed();
            if (variantKey != 0u &&
                imageOverridesByKey.TryGetValue(ImageOverrideKey(backgroundId, variantKey), out resource))
            {
                return true;
            }
            return resourcesById.TryGetValue(backgroundId, out resource);
        }

        // 0x00362100 BGParam (0x50001) byte +3 time band lookup with original 10247->10248 and 10250->10249 aliases.
        public bool TryReadOriginalTimeBand(uint backgroundId, out int timeBand)
        {
            EnsureIndexed();
            if (backgroundId == 10247u) backgroundId = 10248u;
            else if (backgroundId == 10250u) backgroundId = 10249u;
            return timeBandByBackgroundId.TryGetValue(backgroundId, out timeBand);
        }

        public bool TryResolve(
            uint requestedSelector,
            uint optionMask,
            uint runtimeContextMask,
            out LovePlusBackgroundResolution resolution)
        {
            return TryResolve(
                requestedSelector, optionMask, runtimeContextMask, null, out resolution);
        }

        public bool TryResolve(
            uint requestedSelector,
            uint optionMask,
            uint runtimeContextMask,
            LovePlusBackgroundRuntimeState runtimeState,
            out LovePlusBackgroundResolution resolution)
        {
            return TryResolve(
                requestedSelector, optionMask, 0u, runtimeContextMask, runtimeState,
                out resolution);
        }

        public bool TryResolve(
            uint requestedSelector,
            uint optionMask0,
            uint optionMask1,
            uint runtimeContextMask,
            LovePlusBackgroundRuntimeState runtimeState,
            out LovePlusBackgroundResolution resolution)
        {
            EnsureIndexed();
            var optionMask = optionMask0 | optionMask1;
            var contextMask = ApplyOriginalOptionMasks(runtimeContextMask, optionMask);
            if (TryResolveScriptSpecial(
                    requestedSelector, contextMask, runtimeState,
                    out var recognizedSpecial, out var specialBackgroundId))
            {
                resolution = new LovePlusBackgroundResolution(
                    requestedSelector, optionMask, contextMask, requestedSelector, -1,
                    "script_special", ResourceForGeneratedId(specialBackgroundId));
                return true;
            }
            if (recognizedSpecial)
            {
                resolution = null;
                return false;
            }

            // Generated background IDs are already final on the original direct
            // path. They must not be converted back to BGParam and rebound using
            // the current season/time context.
            if (resourcesById.TryGetValue(requestedSelector, out var exactResource))
            {
                resolution = new LovePlusBackgroundResolution(
                    requestedSelector, optionMask, contextMask, requestedSelector, -1,
                    "generated_id", exactResource);
                return true;
            }
            if (IsGeneratedSpecialBackgroundId(requestedSelector))
            {
                resolution = new LovePlusBackgroundResolution(
                    requestedSelector, optionMask, contextMask, requestedSelector, -1,
                    "generated_special_id", ResourceForGeneratedId(requestedSelector));
                return true;
            }

            // ARM background_owner 0x003eac48..0x003eac80 forwards an
            // ordinary script selector unchanged to the resolver at
            // 0x00363660. It is already BGParam's logical selector, not an
            // index into selection_rows.
            var logicalSelector = requestedSelector;

            LovePlusBackgroundSelectionData variantFallback = null;
            LovePlusBackgroundSelectionData timeFallback = null;
            LovePlusBackgroundSelectionData lastMatching = null;
            LovePlusBackgroundSelectionData selected = null;
            var contextPriority = "unresolved";
            var variantMask = contextMask & 0x0Fu;
            var timeMask = contextMask & 0x70u;
            foreach (var row in selection_rows)
            {
                if (ScriptLogicalSelector(row.logical_selector) != logicalSelector)
                {
                    continue;
                }
                lastMatching = row;
                var allowed = row.context_mask;
                if ((contextMask & ~allowed) == 0)
                {
                    selected = row;
                    contextPriority = "exact_context";
                    break;
                }
                if ((timeMask & ~allowed) == 0)
                {
                    timeFallback = row;
                }
                if ((variantMask & ~allowed) == 0)
                {
                    variantFallback = row;
                }
            }
            if (selected == null && variantFallback != null)
            {
                selected = variantFallback;
                contextPriority = "variant_fallback";
            }
            if (selected == null && timeFallback != null)
            {
                selected = timeFallback;
                contextPriority = "time_fallback";
            }
            if (selected == null && lastMatching != null)
            {
                selected = lastMatching;
                contextPriority = "last_same_selector";
            }
            if (selected == null || !resourcesById.TryGetValue(selected.background_id, out var resource))
            {
                resolution = null;
                return false;
            }

            resolution = new LovePlusBackgroundResolution(
                requestedSelector, optionMask, contextMask, logicalSelector,
                selected.selection_row, contextPriority, resource);
            return true;
        }

        private static uint ScriptLogicalSelector(uint storedSelector)
        {
            // BGParam stores the last 171 logical values as 467..637. The
            // original resolver 0x003626e8 exposes those rows to scripts as
            // 5000..5170 by adding 0x11b5 before comparing the selector.
            return storedSelector >= ExtendedSelectorSourceBase &&
                   storedSelector < ExtendedSelectorSourceBase + ExtendedSelectorCount
                ? storedSelector - ExtendedSelectorSourceBase +
                  ExtendedSelectorScriptBase
                : storedSelector;
        }

        private bool TryResolveScriptSpecial(
            uint selector,
            uint contextMask,
            LovePlusBackgroundRuntimeState state,
            out bool recognized,
            out uint backgroundId)
        {
            recognized = true;

            // ARM 0x00363670..0x00363680.
            if (selector >= 467u && selector <= 482u)
            {
                backgroundId = selector + 10611u;
                return true;
            }
            // ARM 0x0036368c..0x0036369c and 0x00363994..0x003639a0.
            if (selector >= 8000u && selector <= 8005u)
            {
                backgroundId = selector + 17000u;
                return true;
            }
            if (selector == 9000u)
            {
                backgroundId = 30000u;
                return true;
            }

            switch (selector)
            {
                case 37u: return TryStateOffset(state, 0, 10110u, out backgroundId);
                case 38u: return TryStateOffset(state, 0, 10113u, out backgroundId);
                case 41u: return TryStateOffset(state, 1, 10125u, out backgroundId);
                case 42u: return TryStateOffset(state, 1, 10128u, out backgroundId);
                case 44u: return TryStateOffset(state, 2, 10137u, out backgroundId);
                case 45u: return TryStateOffset(state, 2, 10140u, out backgroundId);
                case 116u:
                    backgroundId = ResolveSelector116(contextMask);
                    return true;
                case 142u:
                    if ((contextMask & 0x200u) != 0)
                    {
                        backgroundId = 10724u;
                        return true;
                    }
                    recognized = false;
                    backgroundId = 0u;
                    return false;
                case 168u:
                    return TryRoomStyleMap(
                        state, 10724u, 10098u, 10097u, out backgroundId);
                case 169u:
                    return TryRoomStyleMap(
                        state, 10099u, 10101u, 10100u, out backgroundId);
                case 219u:
                    return TryRoomStyleMap(
                        state, 10102u, 10104u, 10103u, out backgroundId);
                case 221u: return TryStateOffset(state, 0, 10119u, out backgroundId);
                case 222u: return TryStateOffset(state, 1, 10131u, out backgroundId);
                case 223u: return TryStateOffset(state, 2, 10143u, out backgroundId);
                case 483u: return TryStateOffset(state, 0, 11094u, out backgroundId);
                case 484u: return TryStateOffset(state, 1, 11097u, out backgroundId);
                case 485u: return TryStateOffset(state, 2, 11100u, out backgroundId);
                case 486u:
                    backgroundId = 11103u;
                    return true;
                case 487u:
                    backgroundId = 11105u;
                    return true;
                case 488u:
                    backgroundId = 11104u;
                    return true;
                case 489u:
                    return TryRoomBackground(contextMask, state, out backgroundId);
                case 490u:
                    backgroundId = ResolveSelector490(contextMask);
                    return true;
                default:
                    recognized = false;
                    backgroundId = 0u;
                    return false;
            }
        }

        private bool TryRoomBackground(
            uint contextMask,
            LovePlusBackgroundRuntimeState state,
            out uint backgroundId)
        {
            if (state == null || state.RoomStyle < 0 ||
                state.RoomStyle >= room_background_style_count)
            {
                backgroundId = 0u;
                return false;
            }
            backgroundId = checked(
                room_background_base_id +
                (uint)state.RoomStyle * room_background_style_stride +
                ContextVariantIndex(contextMask) * 4u +
                ContextTimeSlotIndex(contextMask));
            return true;
        }

        private static bool TryRoomStyleMap(
            LovePlusBackgroundRuntimeState state,
            uint style0,
            uint style1,
            uint style2,
            out uint backgroundId)
        {
            if (state == null || state.RoomStyle < 0 || state.RoomStyle > 2)
            {
                backgroundId = 0u;
                return false;
            }
            backgroundId = state.RoomStyle == 0
                ? style0
                : state.RoomStyle == 1 ? style1 : style2;
            return true;
        }

        private static bool TryStateOffset(
            LovePlusBackgroundRuntimeState state,
            int stateIndex,
            uint baseId,
            out uint backgroundId)
        {
            var value = state?.Value(stateIndex) ?? -1;
            if (value < 0)
            {
                backgroundId = 0u;
                return false;
            }
            backgroundId = checked(baseId + (uint)value);
            return true;
        }

        private static uint ResolveSelector116(uint contextMask)
        {
            if ((contextMask & 0x40u) != 0)
            {
                return 10462u;
            }
            var timeOffset = (contextMask & 0x20u) != 0 ? 1u : 0u;
            return ((contextMask & 0x400u) != 0 ? 10463u : 10460u) + timeOffset;
        }

        private static uint ResolveSelector490(uint contextMask)
        {
            var band = (contextMask & 0x100u) != 0
                ? 0u
                : (contextMask & 0x10u) != 0 ? 1u : 2u;
            return 11064u + band * 4u + ContextVariantIndex(contextMask);
        }

        private static uint ContextVariantIndex(uint contextMask)
        {
            if ((contextMask & 0x02u) != 0) return 1u;
            if ((contextMask & 0x04u) != 0) return 2u;
            if ((contextMask & 0x08u) != 0) return 3u;
            return 0u;
        }

        private static uint ContextTimeSlotIndex(uint contextMask)
        {
            if ((contextMask & 0x200u) != 0) return 3u;
            if ((contextMask & 0x40u) != 0) return 2u;
            if ((contextMask & 0x20u) != 0) return 1u;
            return 0u;
        }

        private LovePlusBackgroundResourceData ResourceForGeneratedId(uint backgroundId)
        {
            if (resourcesById.TryGetValue(backgroundId, out var resource))
            {
                return resource;
            }
            return new LovePlusBackgroundResourceData
            {
                background_id = backgroundId,
                image_resource_id = 0u,
                asset = null,
                unity_resource_path = null,
                status = "dynamic_special",
            };
        }

        private static bool IsGeneratedSpecialBackgroundId(uint backgroundId)
        {
            return (backgroundId >= 11078u && backgroundId <= 11105u) ||
                   (backgroundId >= 25000u && backgroundId <= 25005u) ||
                   backgroundId == 30000u;
        }

        private static uint ApplyOriginalOptionMasks(uint runtimeContextMask, uint optionMask)
        {
            // ARM 0x003626e8 derives a complete BGParam context from the
            // explicit script option mask plus the current runtime date/time.
            // Low nibble is the seasonal/variant axis. Bits 0x10/0x20/0x40 are
            // the time-slot axis. Either axis may be omitted by the script; in
            // that case the original fills it from runtime state before calling
            // the common selector resolver at 0x00363660.
            var variantMask = optionMask & 0x0Fu;
            if (variantMask == 0u)
            {
                variantMask = runtimeContextMask & 0x0Fu;
            }
            if (variantMask == 0u)
            {
                variantMask = 0x11u & 0x0Fu;
            }

            var timeSlotMask = optionMask & 0x70u;
            if (timeSlotMask == 0u)
            {
                timeSlotMask = runtimeContextMask & 0x70u;
            }
            if (timeSlotMask == 0u)
            {
                timeSlotMask = 0x11u & 0x70u;
            }

            return variantMask | timeSlotMask |
                   (runtimeContextMask & ~0x7Fu) |
                   (optionMask & ~0x7Fu);
        }

        private void EnsureIndexed()
        {
            if (resourcesById == null)
            {
                ValidateAndIndex();
            }
        }

        private void ValidateAndIndex()
        {
            if (selection_row_count != 1212 || resource_row_count != 1273 ||
                default_context_mask != 0x11u || image_rotation_degrees_clockwise != 90 ||
                room_background_selector != 489u || room_background_base_id != 11016u ||
                room_background_style_stride != 16u || room_background_style_count != 3 ||
                selection_rows == null || selection_rows.Length != selection_row_count ||
                resource_rows == null || resource_rows.Length != resource_row_count ||
                image_resource_overrides == null || image_resource_overrides.Length != 315)
            {
                throw new FormatException(
                    "LovePlus background data does not match the verified 1212-selection/1273-resource layout.");
            }

            resourcesById = new Dictionary<uint, LovePlusBackgroundResourceData>(resource_rows.Length);
            foreach (var resource in resource_rows)
            {
                if (resource == null || string.IsNullOrWhiteSpace(resource.status) ||
                    !resourcesById.TryAdd(resource.background_id, resource))
                {
                    throw new FormatException("LovePlus background data contains an invalid resource row.");
                }
            }

            timeBandByBackgroundId = new Dictionary<uint, int>(selection_rows.Length);
            for (var index = 0; index < selection_rows.Length; index++)
            {
                var row = selection_rows[index];
                if (row == null || row.selection_row != index ||
                    !resourcesById.ContainsKey(row.background_id))
                {
                    throw new FormatException("LovePlus background data contains an invalid selection row.");
                }
                if (row.raw_fields_after_mask != null && row.raw_fields_after_mask.Length > 0)
                    timeBandByBackgroundId[row.background_id] = row.raw_fields_after_mask[0];
            }

            imageOverridesByKey =
                new Dictionary<ulong, LovePlusBackgroundResourceData>(image_resource_overrides.Length);
            foreach (var imageOverride in image_resource_overrides)
            {
                if (imageOverride == null || imageOverride.variant_key == 0u ||
                    string.IsNullOrWhiteSpace(imageOverride.status) ||
                    !imageOverridesByKey.TryAdd(
                        ImageOverrideKey(
                            imageOverride.background_id, imageOverride.variant_key),
                        imageOverride.ToResource()))
                {
                    throw new FormatException(
                        "LovePlus background data contains an invalid image-resource override.");
                }
            }
        }

        private static ulong ImageOverrideKey(uint backgroundId, uint variantKey) =>
            ((ulong)backgroundId << 32) | variantKey;
    }

    public sealed class LovePlusBackgroundRuntimeState
    {
        public LovePlusBackgroundRuntimeState(
            int roomStyle = -1,
            int state0 = -1,
            int state1 = -1,
            int state2 = -1)
        {
            RoomStyle = ValidateRoomStyle(roomStyle);
            State0 = ValidateStateByte(state0, nameof(state0));
            State1 = ValidateStateByte(state1, nameof(state1));
            State2 = ValidateStateByte(state2, nameof(state2));
        }

        public int RoomStyle { get; }
        public int State0 { get; }
        public int State1 { get; }
        public int State2 { get; }

        internal int Value(int index)
        {
            switch (index)
            {
                case 0: return State0;
                case 1: return State1;
                case 2: return State2;
                default: throw new ArgumentOutOfRangeException(nameof(index));
            }
        }

        private static int ValidateRoomStyle(int value)
        {
            if (value < -1 || value > 2)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value), "LovePlus room style must be -1 (unset), 0, 1, or 2.");
            }
            return value;
        }

        private static int ValidateStateByte(int value, string parameterName)
        {
            if (value < -1 || value > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    "LovePlus background state bytes must be -1 (unset) or 0..255.");
            }
            return value;
        }
    }

    [Serializable]
    public sealed class LovePlusBackgroundSelectionData
    {
        public int selection_row;
        public uint background_id;
        public uint logical_selector;
        public uint context_mask;
        public uint context_variant_mask;
        public uint context_time_slot_mask;
        public int[] raw_fields_after_mask = Array.Empty<int>();
    }

    [Serializable]
    public sealed class LovePlusBackgroundResourceData
    {
        public uint background_id;
        public uint image_resource_id;
        public string asset;
        public string unity_resource_path;
        public string status;
    }

    [Serializable]
    public sealed class LovePlusBackgroundImageOverrideData
    {
        public uint background_id;
        public uint variant_key;
        public uint image_resource_id;
        public string asset;
        public string unity_resource_path;
        public string status;

        internal LovePlusBackgroundResourceData ToResource() =>
            new LovePlusBackgroundResourceData
            {
                background_id = background_id,
                image_resource_id = image_resource_id,
                asset = asset,
                unity_resource_path = unity_resource_path,
                status = status,
            };
    }

    public sealed class LovePlusBackgroundResolution
    {
        internal LovePlusBackgroundResolution(
            uint requestedSelector,
            uint optionMask,
            uint contextMask,
            uint logicalSelector,
            int selectionRow,
            string contextPriority,
            LovePlusBackgroundResourceData resource)
        {
            RequestedSelector = requestedSelector;
            OptionMask = optionMask;
            ContextMask = contextMask;
            LogicalSelector = logicalSelector;
            SelectionRow = selectionRow;
            ContextPriority = contextPriority;
            Resource = resource;
        }

        public uint RequestedSelector { get; }
        public uint OptionMask { get; }
        public uint ContextMask { get; }
        public uint LogicalSelector { get; }
        public int SelectionRow { get; }
        public string ContextPriority { get; }
        public LovePlusBackgroundResourceData Resource { get; }

        public LovePlusBackgroundResolution WithResource(
            LovePlusBackgroundResourceData resource)
        {
            if (resource == null)
            {
                throw new ArgumentNullException(nameof(resource));
            }
            return new LovePlusBackgroundResolution(
                RequestedSelector,
                OptionMask,
                ContextMask,
                LogicalSelector,
                SelectionRow,
                ContextPriority,
                resource);
        }
    }

    public interface IScenarioBackgroundSink
    {
        void SetBackground(uint selector, uint optionMask0, uint optionMask1);
    }

    public interface IScenarioBackgroundImageVariantSink
    {
        void ConfigureImageVariantKey(uint variantKey);
    }

    public interface IScenarioBackgroundIdentitySource
    {
        int CurrentScriptBackground { get; }
    }

    // BGParam (0x50001) byte +3 time band of the resolved script background (0x00362100 / 0x00364178 / 0x003640d4).
    public interface IScenarioBackgroundTimeBandSource
    {
        int? CurrentBackgroundTimeBand { get; }
    }

    //ScriptProcess+25c, separate from +25e's resolved static background.
    public interface IScenarioBackgroundSituationSource
    {
        int CurrentSituationBackground { get; }
    }

    public interface IScenarioBackgroundFadeSink
    {
        void FadeBackground(bool fadeOut, uint mode, uint durationMilliseconds);
    }

    public interface IScenarioProcessBackgroundFadeSink
    {
        void FadeBackground(bool fadeOut, uint mode, uint durationMilliseconds, uint targetState);
    }

    public interface IScenarioBackgroundMotionSink
    {
        void SetBackgroundMovement(bool enabled);
        void SetBackgroundVibration(uint preset);
    }

    public interface IScenarioBackgroundSpeedSink
    {
        void SetBackgroundSpeed(int speed);
    }

    public interface IScenarioMovingBackgroundOffsetSink
    {
        void ResetMovingBackgroundOffset();
    }

    public interface IScenarioBackgroundVisibilitySink
    {
        void SetBackgroundVisible(bool visible);
    }
}
