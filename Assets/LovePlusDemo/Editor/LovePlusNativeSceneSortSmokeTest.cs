using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeSceneSortSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/native-draw-order/unity-scene-sort.json"));
            if ((string)fixture["code_sha256"] != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c")
                throw new InvalidDataException("Scene sort expectations must come from the verified original revision.");
            var count = 0;
            foreach (var row in fixture["cases"])
            {
                var priorities = row["priorities"].ToObject<float[]>();
                var expected = row["order"].ToObject<int[]>();
                var actual = LovePlusNativeSceneSort.Order(priorities);
                if (!actual.SequenceEqual(expected))
                    throw new InvalidOperationException($"Native scene sort differs from ARM fixture {count} (size {priorities.Length}).");
                count++;
            }
            foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                try { LovePlusNativeSceneSort.Order(new[] { invalid }); }
                catch (ArgumentException) { continue; }
                throw new InvalidOperationException("Non-finite native priority was silently accepted.");
            }
            Debug.Log($"LOVEPLUS_NATIVE_SCENE_SORT_SMOKE_OK: original_cases={count}");
            var compositeCount = 0;
            foreach (var row in fixture["composites"])
            {
                var actual = LovePlusNativeLighting.ResolveCompositeDrawOrder(row["models"].ToObject<string[]>());
                var expected = (JArray)row["draws"];
                if (actual.Count != expected.Count)
                    throw new InvalidOperationException("Composite draw count differs from original ARM.");
                for (var index = 0; index < actual.Count; index++)
                    if (actual[index].Model != (string)expected[index]["model"] ||
                        actual[index].Mesh != (int)expected[index]["mesh"] ||
                        actual[index].MaterialSlot != (int)expected[index]["material"])
                        throw new InvalidOperationException($"Composite order differs from ARM: {actual[index].Model}, draw {index}.");
                compositeCount++;
            }
            Debug.Log($"LOVEPLUS_NATIVE_COMPOSITE_ORDER_SMOKE_OK: original_cases={compositeCount}");
        }
    }
}
