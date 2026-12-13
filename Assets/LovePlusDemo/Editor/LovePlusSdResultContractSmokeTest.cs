using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusSdResultContractSmokeTest
    {
        [MenuItem("LovePlus/Verify Native SD Result Contract")]
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var native = Path.Combine(root, "resource/models/story-results/native");
            var document = LovePlusSdResultDocument.FromJson(
                File.ReadAllText(Path.Combine(native, "sd_result_contract.json")));
            foreach (var model in document.models)
            {
                using var stream = File.OpenRead(Path.Combine(native, model.model));
                using var reader = new BinaryReader(stream);
                Require(reader.ReadUInt32() == 0x46546c67, "GLB magic");
                reader.ReadUInt32();
                reader.ReadUInt32();
                var jsonLength = reader.ReadInt32();
                Require(reader.ReadUInt32() == 0x4e4f534a, "GLB JSON chunk");
                var glb = JObject.Parse(System.Text.Encoding.UTF8.GetString(reader.ReadBytes(jsonLength)));
                var animations = glb["animations"].Select(value => (string)value["name"]).ToArray();
                var selections = document.results.Where(row => row.heroine == model.heroine).ToArray();
                Require(selections.Select(row => row.motion).Distinct().Count() == 5,
                    "each heroine has five distinct native result actions");
                Require(animations.Length == 5, "no arbitrary title/idle clip fallback");
                foreach (var row in selections)
                {
                    Require(animations.Contains(row.motion), $"packaged native clip {row.motion}");
                    Require(row.state == 9 - row.grade, "Estimate grade switch");
                    Require(File.Exists(Path.Combine(native, row.evaluationTexture)), "evaluation texture");
                    foreach (var face in row.faces)
                    {
                        foreach (var texture in new[] { face.baseTexture, face.openTexture, face.closedTexture })
                        {
                            Require(File.Exists(Path.Combine(native, texture)), "original facial key texture");
                        }
                    }
                }
            }
            Require(Math.Abs(document.framesPerSecond - 30) < 0.001f, "native SD clock");
            Require(document.finishMilliseconds == 5000 && document.meterStartMilliseconds == 1500,
                "original Estimate thresholds");
            Debug.Log("LOVEPLUS_SD_RESULT_CONTRACT_OK: 15 native selections, facial resources and packaged clips");
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidDataException("Native SD result regression: " + message);
        }
    }
}
