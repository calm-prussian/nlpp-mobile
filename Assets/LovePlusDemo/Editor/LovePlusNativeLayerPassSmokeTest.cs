using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeLayerPassSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/native-draw-order/layer-preflight.json"));
            VerifyHash(fixture);
            Debug.Log("LOVEPLUS_NATIVE_LAYER_PREFLIGHT_OK: cases=" + Verify(fixture["cases"]));
        }

        public static void RunCapturedFromCommandLine()
        {
            var count = 0;
            foreach (var girl in new[] { "manaka", "rinko", "nene" })
            {
                var fixture = JObject.Parse(File.ReadAllText("build/native-draw-order/" + girl + "-actual-queues.json"));
                VerifyHash(fixture);
                if (fixture["unfinished_pass_preparation"]?.Type != JTokenType.Null ||
                    fixture["pass_preparations"] == null || !fixture["pass_preparations"].Any())
                    throw new InvalidDataException("Missing complete original preflight observations");
                count += Verify(fixture["pass_preparations"]);
            }
            Debug.Log("LOVEPLUS_NATIVE_LAYER_PREFLIGHT_CAPTURED_OK: layers=" + count);
        }

        private static void VerifyHash(JToken fixture)
        {
            if ((string)fixture["code_sha256"] != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c")
                throw new InvalidDataException("Unverified original pass preflight fixtures");
        }

        private static int Verify(JToken rows)
        {
            var count = 0;
            foreach (var row in rows)
            {
                var passes = row["passes"].Select(pass => new LovePlusNativeLayerPass.Pass
                    { Flags = (uint)pass["flags"], RootHasChildren = (bool)pass["children"] }).ToArray();
                var table = row["table"].Select(index => index.Type == JTokenType.Null ? null : passes[(int)index]).ToArray();
                var special = LovePlusNativeLayerPass.PrepareBoundaries(table);
                if (special != (bool)row["expected"]["special"] ||
                    !passes.Select(pass => pass.Flags).SequenceEqual(row["expected"]["flags"].ToObject<uint[]>()))
                    throw new InvalidOperationException("Original layer preflight differs: " + count);
                count++;
            }
            return count;
        }
    }
}
