using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    public static partial class LovePlusNativeLighting
    {
        private sealed class Program
        {
            public Dictionary<int, uint>[] presets;
            public Dictionary<int, uint[]> luts;
        }
        private sealed class Data
        {
            public string schema;
            public Program[] programs;
            public Dictionary<string, int[]> models;
            public float[][][] directions;
            public Dictionary<string, DrawModel> draw_models;
        }
        private static Data data;
        private static readonly Dictionary<int, Texture2D> tables = new Dictionary<int, Texture2D>();
        private static readonly List<WeakReference<Material>> materials = new List<WeakReference<Material>>();
        private static readonly ConditionalWeakTable<Camera, Transform> cameraCoordinateRoots =
            new ConditionalWeakTable<Camera, Transform>();
        private static readonly ConditionalWeakTable<Camera, object> ignoredCameras =
            new ConditionalWeakTable<Camera, object>();
        private static readonly object IgnoredCameraMarker = new object();
        public static int ScenePreset { get; private set; }
        private static Matrix4x4 cameraView = Matrix4x4.identity;
        private static readonly Vector4[] cameraDirections = new Vector4[2];
        private static readonly Vector4[] scratchDirections = new Vector4[2];
        private static bool hasUploadedCameraDirections;

        static LovePlusNativeLighting()
        {
            Camera.onPreCull += camera =>
            {
                if (camera == null || ignoredCameras.TryGetValue(camera, out _))
                    return;
                var view = camera.worldToCameraMatrix;
                // Lighting directions start in the same game space as the camera presets.
                // Carry them through the presentation rotation without its framing scale.
                if (cameraCoordinateRoots.TryGetValue(camera, out var coordinateRoot) && coordinateRoot != null)
                    view *= Matrix4x4.Rotate(coordinateRoot.rotation);
                UpdateCameraViewFromPreCull(view);
            };
        }

        public static void IgnoreCamera(Camera camera)
        {
            if (camera == null) return;
            ignoredCameras.Remove(camera);
            ignoredCameras.Add(camera, IgnoredCameraMarker);
        }

        public static void BindCameraCoordinateRoot(Camera camera, Transform coordinateRoot)
        {
            cameraCoordinateRoots.Remove(camera);
            cameraCoordinateRoots.Add(camera, coordinateRoot);
            hasUploadedCameraDirections = false;
        }

        private static void UpdateCameraViewFromPreCull(Matrix4x4 view)
        {
            cameraView = view;
            WriteViewDirections(view, scratchDirections);
            if (hasUploadedCameraDirections &&
                scratchDirections[0] == cameraDirections[0] &&
                scratchDirections[1] == cameraDirections[1])
            {
                return;
            }
            cameraDirections[0] = scratchDirections[0];
            cameraDirections[1] = scratchDirections[1];
            hasUploadedCameraDirections = true;
            PublishCameraDirections();
        }

        public static void SetCameraView(Matrix4x4 view)
        {
            cameraView = view;
            WriteViewDirections(view, cameraDirections);
            hasUploadedCameraDirections = true;
            PublishCameraDirections();
        }

        private static void PublishCameraDirections()
        {
            for (var index = materials.Count - 1; index >= 0; index--)
            {
                if (!materials[index].TryGetTarget(out var material) || material == null)
                { materials.RemoveAt(index); continue; }
                material.SetVectorArray("_NativeLightDirection", cameraDirections);
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] public float value;
            [FieldOffset(0)] public uint bits;
        }

        public static ushort NativeHalfBits(float value)
        {
            // Exact bit operations at 0x1138cc; unlike FloatToHalf this
            // truncates the mantissa and flushes small exponents to zero.
            var raw = new FloatBits { value=value }.bits;
            var exponent = (raw & 0x7fffffff) == 0 ? 0 : (int)((raw & 0x7fffffff)>>23)-0x70;
            var sign = (raw>>31)<<15;
            return (ushort)(exponent < 0 ? sign : (((raw & 0xe07fffff)>>13) | (uint)(exponent<<10) | sign));
        }

        public static Vector4[] ViewDirections(Matrix4x4 view)
        {
            var result = new Vector4[2];
            WriteViewDirections(view, result);
            return result;
        }

        private static void WriteViewDirections(Matrix4x4 view, Vector4[] result)
        {
            for (var index=0; index<2; index++)
            {
                var original = Database.directions[0][index];
                // 0x6ad928 negates the original target; the importer reflects X.
                // Rotate the ORIGINAL floats, then quantize (0x1138cc).
                var transformed = view.MultiplyVector(new Vector3(original[0],-original[1],-original[2]));
                result[index] = new Vector4(Half(NativeHalfBits(transformed.x)),
                    Half(NativeHalfBits(transformed.y)),Half(NativeHalfBits(transformed.z)),0);
            }
        }

        private static Data Database
        {
            get
            {
                if (data != null) return data;
                var source = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeLighting");
                if (source == null) throw new InvalidDataException("Native lighting data is missing.");
                return data = Parse(source.text);
            }
        }

        public static async System.Threading.Tasks.Task PrepareAsync()
        {
            if (data != null) return;
            var parsed = await LovePlus.Content.LovePlusCatalogPreparation.ReadResourceAsync(
                "LovePlusDemo/NativeLighting", Parse);
            if (data == null) data = parsed;
        }

        private static Data Parse(string json)
        {
            var parsed = JsonConvert.DeserializeObject<Data>(json);
            if (parsed?.schema != "loveplus-native-lighting-v1") throw new InvalidDataException("Invalid lighting schema.");
            return parsed;
        }

        public static void SetScenePreset(int preset)
        {
            // 0x2369cc does not change a valid environment for an invalid index.
            if (preset < 0 || preset >= 8 || preset == ScenePreset) return;
            ScenePreset = preset;
            for (var index = materials.Count - 1; index >= 0; index--)
            {
                if (!materials[index].TryGetTarget(out var material) || material == null)
                { materials.RemoveAt(index); continue; }
                var program = int.Parse(material.GetTag("LovePlusLightingProgram", false), CultureInfo.InvariantCulture);
                ConfigureProgram(material, program, preset, ReadInheritance(material));
            }
        }

        public static void Configure(Material material, string modelId, int slot)
        {
            if (!Database.models.TryGetValue(modelId, out var slots) || slot < 0 || slot >= slots.Length)
                throw new InvalidDataException($"No native lighting program: {modelId}/{slot}");
            ConfigureProgram(material, slots[slot], ScenePreset);
            if (material.GetTag("LovePlusLightingProgram", false, "").Length == 0)
                materials.Add(new WeakReference<Material>(material));
            material.SetOverrideTag("LovePlusLightingProgram", slots[slot].ToString(CultureInfo.InvariantCulture));
            material.SetOverrideTag("LovePlusLightingInheritance", "");
        }

        public static bool HasIndependentLookupTables(string modelId, int slot)
        {
            if (!Database.models.TryGetValue(modelId, out var slots) || slot < 0 || slot >= slots.Length)
                throw new InvalidDataException($"No native lighting program: {modelId}/{slot}");
            var program = Database.programs[slots[slot]];
            // All live corpus LUTs are D0/FR. The configuration itself decides
            // whether a missing table matters; never special-case a model ID.
            for (var sampler = 0; sampler < 7; sampler++)
                if (SamplerEnabled(program.presets[0], sampler) && !program.luts.ContainsKey(sampler))
                    return false;
            return true;
        }

        private static Vector4 Color(uint raw) => new Vector4(raw >> 20 & 1023, raw >> 10 & 1023, raw & 1023, 1) / 255f;
        private static float Half(uint raw) => Mathf.HalfToFloat((ushort)raw);

        public static void ConfigureProgram(Material material, int programIndex, int preset)
            => ConfigureProgram(material, programIndex, preset, null);

        private static void ConfigureProgram(Material material, int programIndex, int preset,
            Dictionary<int, int> inheritance)
        {
            var program = Database.programs[programIndex];
            var registers = program.presets[preset];
            uint Read(int address) => registers.TryGetValue(address, out var value) ? value : 0;
            var config = Read(0x1c3);
            var mode = (config >> 4) & 15;
            if ((config & 0x7fcd0001) != 0 || (Read(0x1c4) & 0xff00ffff) != 0xff00ffff)
                throw new InvalidDataException("Native light requires unimplemented shadow/bump/attenuation state.");
            var parameters = new Vector4[7];
            var anyLutEnabled = false;
            for (var sampler = 0; sampler < 7; sampler++)
            {
                var enabled = SamplerEnabled(registers, sampler);
                if (enabled) anyLutEnabled = true;
                if (enabled && !program.luts.ContainsKey(sampler) &&
                    (inheritance == null || !inheritance.ContainsKey(sampler)))
                    throw new InvalidDataException($"Native material inherits unspecified prior-draw LUT {sampler}; program {programIndex} cannot be rendered in isolation.");
                var scale = (Read(0x1d2) >> (4 * sampler)) & 7;
                if (enabled && (scale == 4 || scale == 5)) throw new InvalidDataException("Invalid lighting LUT scale.");
                var input = (Read(0x1d1) >> (4 * sampler)) & 7;
                if (enabled && input > 3) throw new InvalidDataException("Native lighting needs tangent/spot input.");
                parameters[sampler] = new Vector4(enabled ? 1 : 0, input,
                    (Read(0x1d0) & (2u << (4 * sampler))) == 0 ? 1 : 0,
                    scale < 4 ? 1 << (int)scale : scale == 6 ? .25f : .5f);
            }
            var inheritedKey = InheritanceKey(programIndex, inheritance);
            var hasTexture = inheritedKey == null ? tables.TryGetValue(programIndex, out var texture) :
                inheritedTables.TryGetValue(inheritedKey, out texture);
            if (!hasTexture)
            {
                texture = new Texture2D(256, 7, TextureFormat.RGBAFloat, false, true)
                    { name = "Original PICA LUT " + programIndex, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color[256 * 7];
                var effectiveTables = new Dictionary<int, uint[]>(program.luts);
                if (inheritance != null)
                    foreach (var pair in inheritance)
                        if (!effectiveTables.ContainsKey(pair.Key))
                            effectiveTables.Add(pair.Key, Database.programs[pair.Value].luts[pair.Key]);
                foreach (var table in effectiveTables)
                for (var i = 0; i < table.Value.Length; i++)
                {
                    var entry = table.Value[i];
                    var difference = (entry >> 12 & 2047) / 2047f * ((entry & 0x800000) == 0 ? 1 : -1);
                    pixels[table.Key * 256 + i] = new Color((entry & 4095) / 4095f, difference, 0, 0);
                }
                texture.SetPixels(pixels); texture.Apply(false, true);
                if (inheritedKey == null) tables.Add(programIndex, texture);
                else inheritedTables.Add(inheritedKey, texture);
            }
            var diffuse = new Vector4[2];
            var ambient = new Vector4[2];
            var specular0 = new Vector4[2];
            var specular1 = new Vector4[2];
            var directions = ViewDirections(cameraView);
            for (var light = 0; light < 2; light++)
            {
                var address = 0x140 + light * 0x10;
                if (Read(address + 9) != 1) throw new InvalidDataException("Unexpected directional light config.");
                specular0[light] = Color(Read(address));
                specular1[light] = Color(Read(address + 1));
                diffuse[light] = Color(Read(address + 2));
                ambient[light] = Color(Read(address + 3));
            }
            material.SetFloat("_NativeLighting", 1);
            material.SetTexture("_NativeLightingLut", texture);
            material.SetVectorArray("_NativeLightingLutParameters", parameters);
            material.SetVectorArray("_NativeLightDiffuse", diffuse);
            material.SetVectorArray("_NativeLightAmbient", ambient);
            material.SetVectorArray("_NativeLightSpecular0", specular0);
            material.SetVectorArray("_NativeLightSpecular1", specular1);
            material.SetVectorArray("_NativeLightDirection", directions);
            material.SetVector("_NativeLightingAmbient", Color(Read(0x1c0)));
            material.SetVector("_NativeLightingFlags", new Vector4((config >> 2) & 1, (config >> 3) & 1, (config >> 27) & 1, 0));
            if (anyLutEnabled)
                material.DisableKeyword("_NATIVE_LIGHTING_NO_LUT");
            else
                material.EnableKeyword("_NATIVE_LIGHTING_NO_LUT");
        }
    }
}
