using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public interface IScenarioEventSpriteSink
    {
        uint EventSpriteMaskIndex { get; }
        int EventSpriteVariant { get; }
        void StartEventSprite(uint selector, uint girl, bool displayEnabled);
        void EndEventSprite();
    }

    public interface IScenarioNativeEventSpriteSink : IScenarioExplicitEventSpriteSink
    {
        void StartNativeEventSprite(object process, uint selector, uint girl, uint maskIndex, int variant, bool display);
        void EndNativeEventSprite(object process);
        void ObserveNativeEventSprite(uint selector, uint girl, uint maskIndex, int variant);
        bool IsNativeEventSpriteBusy(object process, uint command);
    }

    public static class LovePlusEventSpriteCommands
    {
        private sealed class Inputs
        {
            public Func<uint, LovePlusCoordinateAppearance> ReadAppearance;
            public Action Validate;
            public bool IsDebugProcess;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Inputs> bindings = new();

        public static void Bind(ScenarioRuntime runtime, Func<uint, LovePlusCoordinateAppearance> readAppearance,
            Action validate = null, bool isDebugProcess = false)
        {
            bindings.Remove(runtime);
            bindings.Add(runtime, new Inputs { ReadAppearance = readAppearance, Validate = validate, IsDebugProcess = isDebugProcess });
        }

        private static object Process(ScenarioRuntime runtime, Inputs input) =>
            input?.IsDebugProcess == true ? runtime : LovePlusScriptProcessCommands.GetProcess(runtime);

        public static bool IsBusy(ScenarioRuntime runtime, IScenarioNativeEventSpriteSink sprite, uint command)
        {
            if (sprite == null) return false;
            bindings.TryGetValue(runtime, out var input);
            return Process(runtime, input) is object process && sprite.IsNativeEventSpriteBusy(process, command);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context,
            IScenarioEventSpriteSink sprite, IScenarioBackgroundSink background)
        {
            var count = context.Arguments.Count;
            var result = ScenarioCommandResult.Completed((uint)count);
            var start = context.Operation.function_id == 69;
            if (start && count < 2) return result;

            var runtime = context.Runtime;
            bindings.TryGetValue(runtime, out var input);
            var process = Process(runtime, input);
            if (process == null) return result;
            input?.Validate?.Invoke();

            var nativeSprite = sprite as IScenarioNativeEventSpriteSink;
            var visibility = background as IScenarioBackgroundVisibilitySink;
            if (!start)
            {
                // 3ec160 changes the CG phase before 3f1c0c restores BG visibility.
                if (nativeSprite != null) nativeSprite.EndNativeEventSprite(process);
                else sprite?.EndEventSprite();
                visibility?.SetBackgroundVisible(true);
                return result;
            }

            // 3f84e0 consumes the final pushes. 7295e4 uses the Process
            // clock, and 3eaad4/417fd0 reads effective Fashion when present.
            var girl = context.RequireLastArgument();
            var selector = context.RequireArgument(count - 2);
            var display = count < 3 || context.RequireArgument(count - 3) != 0;
            var month = (int?)runtime.LoverDateStageContext?.Clock.month ?? runtime.ScriptInputClock?.Month;
            var maskIndex = month.HasValue ? LovePlusEventSpriteDocument.MaskIndexForMonth(month.Value) :
                input?.IsDebugProcess == true ? sprite?.EventSpriteMaskIndex ?? 4u : 4u;
            var variant = input?.ReadAppearance?.Invoke(girl) is LovePlusCoordinateAppearance appearance
                ? LovePlusLoverDatePreferences.HairLength(girl, unchecked((short)appearance.Hair)) : 1;

            if (nativeSprite != null) nativeSprite.StartNativeEventSprite(process, selector, girl, maskIndex, variant, display);
            else if (sprite is IScenarioExplicitEventSpriteSink explicitSprite)
                explicitSprite.StartEventSprite(selector, girl, maskIndex, variant, display);
            else sprite?.StartEventSprite(selector, girl, display);
            visibility?.SetBackgroundVisible(false);
            if (input?.IsDebugProcess != true)
                nativeSprite?.ObserveNativeEventSprite(selector, girl, maskIndex, variant);
            return result;
        }
    }

    [Serializable]
    public sealed class LovePlusEventSpriteDocument
    {
        public const string Schema = "loveplus-unity-event-sprites-v1";
        public const int ExpectedStorageWidth = 512;
        public const int ExpectedStorageHeight = 512;
        public const int ExpectedContentWidth = 384;
        public const int ExpectedContentHeight = 512;

        public string schema;
        public int row_count;
        public int unique_resource_count;
        public int unique_static_png_count;
        public int default_mask_index;
        public int default_variant;
        public int storage_width;
        public int storage_height;
        public int content_width;
        public int content_height;
        public int[] variant_fallback_by_girl = Array.Empty<int>();
        public LovePlusEventSpriteRow[] rows = Array.Empty<LovePlusEventSpriteRow>();

        private Dictionary<uint, List<LovePlusEventSpriteRow>> rowsBySelector;

        public static LovePlusEventSpriteDocument FromJson(string json)
        {
            LovePlusEventSpriteDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusEventSpriteDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus event sprite JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema ||
                document.row_count != 302 ||
                document.unique_resource_count != 264 ||
                document.unique_static_png_count != 264 ||
                document.storage_width != ExpectedStorageWidth ||
                document.storage_height != ExpectedStorageHeight ||
                document.content_width != ExpectedContentWidth ||
                document.content_height != ExpectedContentHeight ||
                document.rows == null || document.rows.Length != document.row_count ||
                document.variant_fallback_by_girl == null ||
                document.variant_fallback_by_girl.Length != 3)
            {
                throw new FormatException("LovePlus event sprite data does not match the verified layout.");
            }

            var indices = new HashSet<int>();
            foreach (var row in document.rows)
            {
                if (row == null ||
                    row.table_row < 0 || row.table_row >= document.row_count ||
                    !indices.Add(row.table_row) ||
                    row.mask < 0 || row.mask > 0xFF ||
                    string.IsNullOrWhiteSpace(row.asset) ||
                    string.IsNullOrWhiteSpace(row.content_path) ||
                    !row.content_path.StartsWith(
                        "event_sprites/source_png/Package_",
                        StringComparison.Ordinal))
                {
                    throw new FormatException("LovePlus event sprite rows contain an invalid entry.");
                }
            }
            if (indices.Count != document.row_count ||
                indices.Min() != 0 ||
                indices.Max() != document.row_count - 1)
            {
                throw new FormatException("LovePlus event sprite rows are not contiguous.");
            }

            document.rowsBySelector = document.rows
                .GroupBy(row => row.selector)
                .ToDictionary(group => group.Key, group => group.ToList());
            return document;
        }

        public bool TryResolve(
            uint selector,
            uint girl,
            out LovePlusEventSpriteResolution resolution) =>
            TryResolve(
                selector,
                girl,
                checked((uint)Math.Max(0, default_mask_index)),
                default_variant,
                out resolution);

        public bool TryResolve(
            uint selector,
            uint girl,
            uint maskIndex,
            int variant,
            out LovePlusEventSpriteResolution resolution)
        {
            EnsureIndex();
            resolution = null;
            List<LovePlusEventSpriteRow> candidates;
            if (!rowsBySelector.TryGetValue(selector, out candidates))
            {
                return false;
            }

            if (IsSpecialSelector(selector))
            {
                var special = candidates[0];
                resolution = new LovePlusEventSpriteResolution(
                    special,
                    selector,
                    girl,
                    maskIndex,
                    variant,
                    true);
                return true;
            }

            var normalizedMask = maskIndex >= 4 ? 0u : maskIndex;
            var normalizedGirl = girl >= 3 ? 0u : girl;
            var normalizedVariant = variant;
            if (unchecked((uint)normalizedVariant) >= 3u)
            {
                normalizedVariant = variant_fallback_by_girl[checked((int)normalizedGirl)];
            }
            var maskBit = 1 << checked((int)normalizedMask);
            foreach (var row in rows)
            {
                if (row.selector == selector &&
                    row.girl == normalizedGirl &&
                    (row.variant == -1 || row.variant == normalizedVariant) &&
                    (row.mask & maskBit) != 0)
                {
                    resolution = new LovePlusEventSpriteResolution(
                        row,
                        selector,
                        normalizedGirl,
                        normalizedMask,
                        normalizedVariant,
                        false);
                    return true;
                }
            }
            return false;
        }

        public static uint MaskIndexForMonth(int month)
        {
            if (month >= 3 && month <= 5)
            {
                return 0u;
            }
            if (month >= 6 && month <= 8)
            {
                return 1u;
            }
            if (month >= 9 && month <= 11)
            {
                return 2u;
            }
            if (month == 12 || month == 1 || month == 2)
            {
                return 3u;
            }
            // The original calendar helper returns 4 for an invalid month.
            // TryResolve then applies the native lookup's mask >= 4 fallback.
            return 4u;
        }

        private void EnsureIndex()
        {
            if (rowsBySelector == null)
            {
                rowsBySelector = rows
                    .GroupBy(row => row.selector)
                    .ToDictionary(group => group.Key, group => group.ToList());
            }
        }

        private static bool IsSpecialSelector(uint selector) =>
            selector >= 0x815u && selector <= 0x817u ||
            selector >= 0x1800u && selector <= 0x1801u;
    }

    [Serializable]
    public sealed class LovePlusEventSpriteRow
    {
        public int table_row;
        public uint selector;
        public int mask;
        public uint girl;
        public int variant;
        public uint ordinal;
        public uint resource_id;
        public string asset;
        public string content_path;
        public int physical_package;
        public int package_order_index_one_based;
        public string status;
    }

    public sealed class LovePlusEventSpriteResolution
    {
        internal LovePlusEventSpriteResolution(
            LovePlusEventSpriteRow row,
            uint selector,
            uint girl,
            uint maskIndex,
            int variant,
            bool specialSelector)
        {
            Row = row ?? throw new ArgumentNullException(nameof(row));
            RequestedSelector = selector;
            Girl = girl;
            MaskIndex = maskIndex;
            Variant = variant;
            SpecialSelector = specialSelector;
        }

        public LovePlusEventSpriteRow Row { get; }
        public uint RequestedSelector { get; }
        public uint Girl { get; }
        public uint MaskIndex { get; }
        public int Variant { get; }
        public bool SpecialSelector { get; }
        public int TableRow => Row.table_row;
        public uint ResourceId => Row.resource_id;
        public string Asset => Row.asset;
        public string ContentPath => Row.content_path;
    }
}
