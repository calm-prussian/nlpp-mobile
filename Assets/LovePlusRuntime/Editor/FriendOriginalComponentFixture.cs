using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Explicit prerequisites for isolated post-introduction component tests.
    // Never call from a natural new-game replay or from the game runtime.
    internal static class FriendOriginalComponentFixture
    {
        private static readonly JToken IntroductionRows = JObject.Parse(File.ReadAllText(
            Path.Combine(Application.dataPath, "..", "docs", "learning",
                "friend-mode-native-contract-v1.json")))["tables"]["affection_stage_flags"]["values"];

        internal static void Introduce(ScenarioGameState state, int girl)
        {
            // 253388 reads this first row of the original 892734 descriptor.
            state.WriteBitFlag((uint)IntroductionRows[girl][0][0], 1);
        }
    }
}
