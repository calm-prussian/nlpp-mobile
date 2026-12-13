using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverOrderedScriptTextSmokeTest
    {
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes(
                "unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            var proof = JObject.Parse(File.ReadAllText("tools/data/script_text_replacement_native.json"));
            // These four original ARM rows have valid UTF8 and the initial
            // 43..0 order. Rebuilt nodes, raw capacities and invalid bytes are
            // outside this observed Unicode display adapter.
            foreach (var row in proof["ordering"]["rows"].Take(4))
            foreach (var rich in new[] { false, true })
            {
                var resolver = Resolver();
                using var bank = new LovePlusScriptTextBank();
                using var scope = new LovePlusLoverDateTextScope(resolver, text, bank);
                scope.SetNativeSlot(5, Decode(row["slot5_hex"]));
                scope.SetNativeSlot(24, Decode(row["slot24_hex"]));
                var result = resolver.Resolve(Decode(row["source_hex"]), rich);
                Need(result.IsFullyResolved && result.Text == Decode(row["output_hex"]),
                    "Original ordered display expansion differs: " + row["kind"]);
            }

            var outerResolver = Resolver();
            using (var bank = new LovePlusScriptTextBank())
            using (var scope = new LovePlusLoverDateTextScope(outerResolver, text, bank))
            {
                for (var slot = 0; slot < 44; slot++) scope.SetNativeSlot(slot, "value" + slot);
                var source = string.Join("|", Enumerable.Range(0, 44).Select(slot => text.Resolve(0x200, slot)));
                Need(outerResolver.Resolve(source, false).Text == string.Join("|", Enumerable.Range(0, 44).Select(slot => "value" + slot)),
                    "The actual44-slot table lost a literal, slot or ordering binding.");
                scope.SetNativeSlot(24, text.Resolve(0x200, 5));
                scope.SetNativeSlot(5, "<name>&");
                Need(outerResolver.Resolve(text.Resolve(0x200, 24)).Text == "&lt;name&gt;&amp;",
                    "Cascaded rich text was not escaped exactly once.");
                scope.SetNativeSlotUnavailable(5);
                Need(!outerResolver.Resolve(text.Resolve(0x200, 24)).IsFullyResolved,
                    "An inserted unknown marker was mistaken for a resolved value.");
                scope.SetNativeSlot(5, "");
                Need(outerResolver.Resolve(text.Resolve(0x200, 24), false).Text == text.Resolve(0x200, 5) &&
                    outerResolver.Resolve(text.Resolve(0x200, 24), false).IsFullyResolved,
                    "An inserted known empty marker was deleted or classified as unknown.");
                scope.SetNativeSlot(5, "real");
                using (var overlay = outerResolver.CreateDynamicScope())
                {
                    overlay.Set(text.Resolve(0x200, 5), "overlay");
                    Need(outerResolver.Resolve(text.Resolve(0x200, 24), false).Text == "overlay", "Newest actual scope lost precedence.");
                }
                Need(outerResolver.Resolve(text.Resolve(0x200, 24), false).Text == "real", "Retired overlay still masked the bank.");
                var rebound = Resolver(); scope.Rebind(rebound);
                Need(rebound.Resolve(text.Resolve(0x200, 24), false).Text == "real" &&
                    !outerResolver.Resolve(text.Resolve(0x200, 24), false).IsFullyResolved, "Rebind lost order or leaked old bindings.");
                var longValue = string.Concat(Enumerable.Repeat("中文🙂<&>", 512));
                scope.SetNativeSlot(5, longValue);
                Need(rebound.Resolve(text.Resolve(0x200, 24), false).Text == longValue,
                    "Unicode display was truncated to a guessed original byte capacity.");
                scope.SetNativeSlot(5, text.Resolve(0x200, 24));
                scope.SetNativeSlot(24, "passed");
                Need(rebound.Resolve(text.Resolve(0x200, 5), false).Text == text.Resolve(0x200, 24),
                    "A node inserted after its turn was expanded again.");
                bank.Dispose();
                Need(!rebound.Resolve(text.Resolve(0x200, 24), false).IsFullyResolved, "Retired bank retained its slot order or values.");
            }

            // Profile-only and generic scopes keep their existing non-native
            // single-pass contract; they have no demonstrated44-node owner.
            var generic = Resolver();
            using (var scope = generic.CreateDynamicScope())
            {
                scope.Set("▲generated▲", "▲名前▲");
                Need(generic.Resolve("▲generated▲", false).Text == "▲名前▲", "Generic bindings invented a native node list.");
            }
            LoverEmptyScriptTextSmokeTest.RunFromCommandLine();
            LoverSharedScriptTextSmokeTest.RunFromCommandLine();
            LoverScriptTextInitializationSmokeTest.RunFromCommandLine();
            NativeNameVoiceSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_ORDERED_SCRIPT_TEXT_OK checks=" + checks + " original-order/cascade/self/cycle/44-slots/unknown/empty/rich/overlap/rebind/retire/full-Unicode");
        }

        private static string Decode(JToken value)
        {
            var hex = (string)value;
            var bytes = Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        private static LovePlusDialogueTextResolver Resolver() => new LovePlusDialogueTextResolver(
            new LovePlusDialogueProfile("family", "given", "called", "proposal", "I", "partner", "m", "n", "r"));
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
