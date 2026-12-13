using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusCameraPresetDocument
    {
        public const string Schema = "loveplus-unity-camera-presets-v1";

        public string schema;
        public int selector_count;
        public int entry_count;
        public float original_units_per_unity_unit;
        public string fallback;
        public LovePlusCameraPresetData[] entries = Array.Empty<LovePlusCameraPresetData>();

        [JsonIgnore] private Dictionary<ulong, LovePlusCameraPresetData> byKey;

        public static LovePlusCameraPresetDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("LovePlus camera preset JSON is empty.", nameof(json));
            }
            LovePlusCameraPresetDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusCameraPresetDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus camera preset JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema)
            {
                throw new FormatException(
                    $"Unsupported LovePlus camera preset schema: {document?.schema ?? "<missing>"}.");
            }
            document.ValidateAndIndex();
            return document;
        }

        public bool TryGet(uint selector, int characterAxis, out LovePlusCameraPresetData preset)
        {
            if (byKey == null)
            {
                ValidateAndIndex();
            }
            if (characterAxis < 0 || characterAxis > 2)
            {
                preset = null;
                return false;
            }
            if (byKey.TryGetValue(Key(selector, characterAxis), out preset))
            {
                return true;
            }
            return byKey.TryGetValue(Key(0, characterAxis), out preset);
        }

        private void ValidateAndIndex()
        {
            if (selector_count != 452 || entry_count != 1014 ||
                original_units_per_unity_unit != 100f ||
                fallback != "selector_0_same_character_axis" ||
                entries == null || entries.Length != entry_count)
            {
                throw new FormatException("LovePlus camera data does not match the verified 452-selector/1014-entry layout.");
            }
            byKey = new Dictionary<ulong, LovePlusCameraPresetData>(entries.Length);
            foreach (var preset in entries)
            {
                if (preset == null || preset.selector >= selector_count ||
                    preset.character_axis < 0 || preset.character_axis > 2 ||
                    string.IsNullOrWhiteSpace(preset.asset) ||
                    preset.position_original_cm == null || preset.position_original_cm.Length != 3 ||
                    preset.look_at_original_cm == null || preset.look_at_original_cm.Length != 3 ||
                    preset.field_of_view_degrees <= 0f || preset.field_of_view_degrees >= 180f ||
                    byKey.ContainsKey(Key(preset.selector, preset.character_axis)))
                {
                    throw new FormatException("LovePlus camera data contains an invalid or repeated preset.");
                }
                byKey.Add(Key(preset.selector, preset.character_axis), preset);
            }
            for (var axis = 0; axis < 3; axis++)
            {
                if (!byKey.ContainsKey(Key(0, axis)))
                {
                    throw new FormatException($"LovePlus camera data lacks selector-zero fallback for character axis {axis}.");
                }
            }
        }

        private static ulong Key(uint selector, int characterAxis) =>
            ((ulong)selector << 32) | (uint)characterAxis;
    }

    [Serializable]
    public sealed class LovePlusCameraPresetData
    {
        public uint selector;
        public int character_axis;
        public string asset;
        public float[] position_original_cm = Array.Empty<float>();
        public float[] look_at_original_cm = Array.Empty<float>();
        public float field_of_view_degrees;
        public float orientation_angle_a_degrees;
        public float orientation_angle_b_degrees;
    }

    public interface IScenarioCameraSink
    {
        void SetCamera(uint selector);
        void MoveCamera(uint selector, uint durationMilliseconds);
        void PanCamera(uint delayMilliseconds);
        void ShakeCamera();
    }

    /// <summary>Live Camera+7c selector, including changes outside script26/27.</summary>
    public interface IScenarioCameraSelectorSource
    {
        uint CurrentSelector { get; }
    }
}
