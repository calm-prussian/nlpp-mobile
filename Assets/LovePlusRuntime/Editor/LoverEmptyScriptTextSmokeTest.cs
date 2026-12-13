using System;
using System.IO;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverEmptyScriptTextSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes(
                "unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            foreach (var slot in new[] { 0, 3, 24 })
            foreach (var rich in new[] { false, true })
            {
                var token = text.Resolve(0x200, slot);
                var resolver = Resolver();
                using (var bank = new LovePlusScriptTextBank())
                using (var scope = new LovePlusLoverDateTextScope(resolver, text, bank))
                {
                    scope.SetNativeSlot(slot, "OK");
                    var input = "[" + token + "]" + token;
                    Need(resolver.Resolve(input, rich).Text == "[OK]OK", "Control write did not replace original token.");
                    scope.SetNativeSlot(slot, "");
                    Need(bank.TryRead(slot, out var observed) && observed == "", "Known empty observation was lost.");
                    var empty = resolver.Resolve(input, rich);
                    Need(empty.Text == input && empty.IsFullyResolved, "Original length0 should skip replacement while remaining known.");
                    scope.SetNativeSlotUnavailable(slot);
                    var unknown = resolver.Resolve(input, rich);
                    Need(unknown.Text == input && !unknown.IsFullyResolved, "Unknown input became empty or profile fallback.");
                    scope.SetNativeSlot(slot, "");
                    var next = Resolver(); scope.Rebind(next);
                    Need(next.Resolve(input, rich).Text == input && next.Resolve(input, rich).IsFullyResolved,
                        "Rebinding changed known length0 semantics.");
                    scope.SetNativeSlot(slot, "after");
                    Need(next.Resolve(input, rich).Text == "[after]after", "Later real write could not replace known empty.");
                }
            }
            var overlap = Resolver();
            using (var outer = overlap.CreateDynamicScope())
            {
                outer.Set("▲名前▲", "outer");
                using (var inner = overlap.CreateDynamicScope())
                {
                    inner.Set("▲名前▲", "");
                    Need(overlap.Resolve("▲名前▲").Text == "▲名前▲", "Known empty leaked an older scope.");
                    inner.SetUnavailable("▲名前▲");
                    Need(!overlap.Resolve("▲名前▲").IsFullyResolved, "Unknown scope leaked an older name.");
                }
                Need(overlap.Resolve("▲名前▲").Text == "outer", "Disposed inner scope masked the actual outer owner.");
            }
            Debug.Log("LOVEPLUS_EMPTY_SCRIPT_TEXT_OK checks=" + checks + " original literals/delimited, known/unknown, rebind, overlap");
        }
        private static LovePlusDialogueTextResolver Resolver() => new LovePlusDialogueTextResolver(
            new LovePlusDialogueProfile("family", "given", "called", "proposal", "I", "partner", "m", "n", "r"));
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
