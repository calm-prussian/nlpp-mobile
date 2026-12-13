using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LegacyKissVoiceSelectionSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LEGACY_KISS_VOICE_SELECTION_PASS checks=" + Verify());
        public static int Verify()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/legacy_kiss_voice_native.json"));
            var banks = data["banks"].Select(bank => bank.Select(row => new LovePlusRenewalSsbResource.Row(
                (ushort)row[0], (byte)row[1], (byte)row[2], (byte)row[3], (byte)row[4], (byte)row[5], (uint)row[6])).ToArray()).ToArray();
            var checks = 0;
            foreach (var row in data["rows"])
            {
                var bank = banks[(int)row[0]]; var personality = (uint)row[4]; var count = (ushort)row[5]; var relationship = (int)row[6] != 0;
                var weights = LovePlusLegacyKissVoiceSelection.Weights(bank, (uint)row[1], (uint)row[2], (uint)row[3], personality,
                    relationship, count, LovePlusGirlFeelingRules.Level((int)personality, relationship ? 255 : 100));
                var expected = new int[bank.Length];
                foreach (var pair in row[7]) expected[(int)pair[0]] = (int)pair[1];
                if (!weights.SequenceEqual(expected)) throw new InvalidOperationException("Original554178 weights differ: " + row);
                var selected = LovePlusLegacyKissVoiceSelection.Select(weights, bound => (uint)Math.Min(count, bound - 1));
                var id = selected < 0 ? uint.MaxValue : bank[selected].Id;
                var token = selected < 0 ? uint.MaxValue : bank[selected].Token;
                if ((selected >= 0 ? 1u : 0u) != (uint)row[8] || (uint)row[9][0] != 1 || id != (uint)row[9][1] || token != (uint)row[9][2])
                    throw new InvalidOperationException("Original554178 weighted selection differs: " + row);
                checks++;
            }
            return checks;
        }
    }
}
