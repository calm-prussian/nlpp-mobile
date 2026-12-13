using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusEventClothingMaskSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_event_mask_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original identity.");
            Need(proof["table"].Count() == 25 && proof["rows"].Count() == 3438, "Original category2 and all191 item mappings.");
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState(); var owner = new LovePlusLoverSpecialItemState(state); owner.InitializeNewSave();
                var item = (uint)row["item"]; var banks = (int)row["banks"]; var word = (item - 1) / 32; var bit = 1u << (int)((item - 1) % 32);
                if ((banks & 1) != 0) state.WriteNativeValue(LovePlusLoverSpecialItemState.AcquiredKey + word, bit);
                if ((banks & 2) != 0) state.WriteNativeValue(LovePlusLoverSpecialItemState.NewKey + word, bit);
                if ((banks & 4) != 0) owner.Enable(item);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Need(LovePlusLplusEventClothingMask.ReadFromPresentOwner((uint)row["girl"], owner) == (uint)row["mask"],
                    "Actual original enabled/new/acquired mask " + row);
                Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Mask read mutated saved state or RNG.");
            }
            foreach (var row in proof["mixtures"])
            {
                var state = new ScenarioGameState(); var owner = new LovePlusLoverSpecialItemState(state); owner.InitializeNewSave();
                var values = Hex((string)row["enabled"]);
                for (uint word = 0; word < 8; word++) state.WriteNativeValue(LovePlusLoverSpecialItemState.EnabledKey + word, BitConverter.ToUInt32(values, (int)word * 4));
                var queries = new List<uint>();
                var mask = LovePlusLplusEventClothingMask.Read((uint)row["girl"], true, item =>
                { queries.Add(item); if (!owner.TryEnabled(item, out var value)) throw new InvalidOperationException(); return value; });
                Need(mask == (uint)row["mask"] && queries.SequenceEqual(row["queries"].Select(item => (uint)item)),
                    "Original low-byte girl and enabled query order.");
            }
            foreach (var row in proof["absent"])
                Need(LovePlusLplusEventClothingMask.Read((uint)row["girl"], false, _ => throw new InvalidOperationException()) == 0,
                    "Observed NULL owner read the enabled bank.");
            Reject(() => LovePlusLplusEventClothingMask.Read(0, true, null), "Present owner accepted a missing reader.");
            Reject(() => LovePlusLplusEventClothingMask.ReadFromPresentOwner(0, new LovePlusLoverSpecialItemState(new ScenarioGameState())),
                "Unknown legacy enabled bank became absent or all false.");
            for (uint girl = 0; girl < 3; girl++)
            {
                var state = new ScenarioGameState(); new LovePlusLoverSpecialItemState(state).InitializeNewSave();
                var requiredWords = proof["table"].Where(row => (uint)row["girl"] == girl).Select(row => ((uint)row["item"] - 1) / 32).Distinct().ToArray();
                foreach (var word in requiredWords)
                {
                    var broken = state.CaptureSnapshot(); broken.native_values = broken.native_values.Where(value => value.id != LovePlusLoverSpecialItemState.EnabledKey + word).ToArray();
                    var missing = ScenarioGameState.FromSnapshot(broken);
                    Reject(() => LovePlusLplusEventClothingMask.ReadFromPresentOwner(girl, new LovePlusLoverSpecialItemState(missing)),
                        "Missing observed target word became false.");
                }
                var partial = state.CaptureSnapshot(); partial.native_values = partial.native_values.Where(value => value.id != LovePlusLoverSpecialItemState.EnabledKey + 7).ToArray();
                Need(LovePlusLplusEventClothingMask.ReadFromPresentOwner(girl, new LovePlusLoverSpecialItemState(ScenarioGameState.FromSnapshot(partial))) == 0,
                    "Unrelated unknown word blocked an original lazy query.");
            }
            var binding = proof["binding"];
            Need((uint)binding["holderChild"] == (uint)binding["rawHome58"] && (uint)binding["holderChild"] == (uint)binding["processA4"] &&
                (uint)binding["holderChild"] == (uint)binding["fashionA0"], "Actual constructor→Home→Process→Fashion owner binding.");
            var system = new LovePlusTitleSystemState();
            for (var girl = 0; girl < 3; girl++) Need(!system.SpecialClothesAvailable(girl) && (int)proof["systemRootB1B3"][girl] == 0,
                "Same real session constructor availability.");
            system.RestoreOriginalAvailability(new byte[] { 1, 0, 255 });
            Need(system.SpecialClothesAvailable(0) && !system.SpecialClothesAvailable(1) && system.SpecialClothesAvailable(2),
                "Actual observed nonzero availability bytes are retained.");
            return "LOVEPLUS_LPLUS_EVENT_CLOTHING_MASK_PASS checks=" + checks + " originalCases=3438 mixtures=84; AbilityView-claim-UI=deferred";
        }
        private static byte[] Hex(string value) => Enumerable.Range(0, value.Length / 2).Select(i => Convert.ToByte(value.Substring(i * 2, 2), 16)).ToArray();
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); checks++; }
        private static void Reject(Action action, string message)
        { try { action(); } catch (ArgumentException) { checks++; return; } catch (NotSupportedException) { checks++; return; } throw new InvalidOperationException(message); }
    }
}
