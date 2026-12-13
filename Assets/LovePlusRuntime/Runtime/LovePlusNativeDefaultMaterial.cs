using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    public static partial class LovePlusNativeMaterialState
    {
        private sealed class DefaultMaterialData
        {
            public string schema;
            public string code_sha256;
            public Dictionary<int, uint> registers;
            public ComplexProgram program;
        }

        private static DefaultMaterialData defaultMaterialData;

        // Caller owns the returned material. This supplies the two original
        // defaults together; it does not select a composite association, infer
        // a draw pass, or inherit the discarded source material's STAT/texture.
        public static Material CreateDefaultMaterial()
        {
            if (defaultMaterialData == null)
            {
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeDefaultMaterial");
                if (asset == null) throw new InvalidDataException("Missing original default-material contract.");
                var loadedData = JsonConvert.DeserializeObject<DefaultMaterialData>(asset.text);
                if (loadedData?.schema != "loveplus-native-default-material-v1" ||
                    loadedData.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                    loadedData.registers == null || loadedData.program?.textures?.Length != 0 ||
                    loadedData.program.stages?.Length != 6 || loadedData.program.constants?.Length != 6 ||
                    loadedData.program.buffer?.Length != 4 ||
                    loadedData.program.stages.Any(row => row?.Length != 19) ||
                    loadedData.program.constants.Any(row => row?.Length != 4))
                    throw new InvalidDataException("Unverified original default-material contract.");
                defaultMaterialData = loadedData;
            }
            var shader = Shader.Find("LovePlus/Character Unlit Cutout");
            if (shader == null) throw new InvalidDataException("Missing native material shader.");
            var material = new Material(shader) { name = "Native default material" };
            try
            {
                ConfigureComplexProgram(material, defaultMaterialData.program);
                ApplyRenderRegisters(material, defaultMaterialData.registers);
                material.SetInt("_NativeSamplerCount", 0);
                material.SetOverrideTag("LovePlusDefaultMaterial", "1");
                return material;
            }
            catch
            {
                if (Application.isPlaying) Object.Destroy(material);
                else Object.DestroyImmediate(material);
                throw;
            }
        }
    }
}
