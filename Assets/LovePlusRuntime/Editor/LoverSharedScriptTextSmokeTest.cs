using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverSharedScriptTextSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes(
                "unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            for (var girl = 0; girl < 3; girl++) VerifyHandoff(text, girl);
            VerifyObservers(text);
            LoverDateTextSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_SHARED_SCRIPT_TEXT_OK girls=3 actual567/762, process-init/short-menu, resolver/overlap/unknown/empty/retirement/source-isolation");
        }

        private static void VerifyHandoff(LovePlusFriendMailTextCatalog text, int girl)
        {
            var state = new ScenarioGameState();
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), date);
            state.WriteNativeValue(0x4c510160, 1);
            for (uint i = 0; i < 3; i++) state.WriteNativeValue(0x4c510161 + i, 0);
            var profile = new LovePlusPlayerProfile("family", "given", "ふぁみりー", "ぎぶん", 4, 14);
            using (var bank = new LovePlusScriptTextBank())
            using (var menus = new LovePlusLoverRecipeMenuBank())
            {
                var first = Resolver();
                using (var scope = new LovePlusLoverDateTextScope(first, text, bank))
                using (var food = new LovePlusLoverFoodManagerState(null, (uint)girl,
                    m => m.CompleteInitialLoad(m.PendingTicket), _ => { }, () => { }, recipeMenuBank: menus))
                {
                    Require(!first.Resolve(text.Resolve(0x200, 5), false).IsFullyResolved && !bank.TryRead(5, out _),
                        "A fresh shared owner invented a proposal from its profile.");
                    Initialize(scope, state, progression.LoverMode, profile, text);
                    scope.SetNativeSlot(5, "actual proposal");
                    scope.SetNativeSlot(43, "observed tail");
                    for (uint i = 1; i <= 7; i++) state.WriteBitFlag(0x0400004e + i, 1);
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var vm = new ScenarioRuntime(state, commands);
                    food.Configure(commands, vm); food.BindRecipeMenuTextSlots(scope.SetNativeSlot, text); food.BeginInitialize();
                    Execute(vm, Call(567));
                    Require(food.RecipeMenu.Count == 5 && bank.TryRead(28, out _), "Actual567 did not publish five shared labels.");
                }
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var next = Resolver();
                using (var scope = new LovePlusLoverDateTextScope(next, text, bank))
                {
                    Initialize(scope, state, progression.LoverMode, profile, text);
                    Require(next.Resolve(text.Resolve(0x200, 5), false).Text == "actual proposal" &&
                        next.Resolve(text.Resolve(0x200, 43), false).Text == "observed tail", "Another process lost untouched slots.");
                    Require(bank.TryRead(28, out var high), "Another process lost its earlier recipe label.");
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    LovePlusLoverFoodTextCommands.Configure(commands, scope.SetNativeSlot, text);
                    var vm = new ScenarioRuntime(state, commands);
                    Execute(vm, Call(762, 23, 24));
                    Require(next.Resolve(text.Resolve(0x200, 24), false).Text == text.Resolve(0x6300, 23) &&
                        next.Resolve(text.Resolve(0x200, 28), false).Text == high, "Actual762 cleared a higher recipe slot.");
                    var replacement = Resolver(); scope.Rebind(replacement); scope.Rebind(replacement);
                    Require(!next.Resolve(text.Resolve(0x200, 28), false).IsFullyResolved &&
                        replacement.Resolve(text.Resolve(0x200, 28), false).Text == high, "Rebind lost the shared observation or leaked old bindings.");
                    bank.SetUnavailable(5);
                    Require(!replacement.Resolve(text.Resolve(0x200, 5), false).IsFullyResolved, "Unknown fell back to a saved display name.");
                    scope.SetNativeSlot(5, string.Empty);
                    Require(bank.TryRead(5, out var empty) && empty == string.Empty &&
                        replacement.Resolve(text.Resolve(0x200, 5), false).IsFullyResolved &&
                        replacement.Resolve(text.Resolve(0x200, 5), false).Text == text.Resolve(0x200, 5), "Known length0 became unknown or deleted its token.");
                    Require(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Text handoff changed source state or RNG.");
                    bank.Dispose();
                    Require(!replacement.Resolve(text.Resolve(0x200, 28), false).IsFullyResolved, "Retired owner left its dynamic bindings.");
                    RejectDisposed(() => scope.SetNativeSlot(24, "late result"));
                    RejectDisposed(() => new LovePlusLoverDateTextScope(replacement, text, bank));
                }
                using (var fresh = new LovePlusScriptTextBank())
                using (var scope = new LovePlusLoverDateTextScope(Resolver(), text, fresh))
                    Require(!fresh.TryRead(5, out _) && !fresh.TryRead(28, out _), "An independent owner inherited prior observations.");
            }
        }

        private static void VerifyObservers(LovePlusFriendMailTextCatalog text)
        {
            using (var bank = new LovePlusScriptTextBank())
            {
                var older = Resolver(); var newer = Resolver();
                var a = new LovePlusLoverDateTextScope(older, text, bank);
                using (var b = new LovePlusLoverDateTextScope(newer, text, bank))
                {
                    a.SetNativeSlot(24, "first"); b.SetNativeSlot(24, "second");
                    Require(older.Resolve(text.Resolve(0x200, 24), false).Text == "second", "Concurrent observer kept a stale copy.");
                    a.Dispose(); b.SetNativeSlot(24, "<third>&");
                    Require(newer.Resolve(text.Resolve(0x200, 24)).Text == "&lt;third&gt;&amp;" &&
                        !older.Resolve(text.Resolve(0x200, 24)).IsFullyResolved, "Out-of-order release cleared the live owner or leaked old resolver.");
                    RejectDisposed(() => a.SetNativeSlotUnavailable(24));
                }
                Require(bank.TryRead(24, out var retained) && retained == "<third>&", "Activity disposal destroyed its borrowed bank.");
            }
        }

        private static void Initialize(LovePlusLoverDateTextScope scope, ScenarioGameState state,
            LovePlusLoverModeState lover, LovePlusPlayerProfile profile, LovePlusFriendMailTextCatalog text)
        {
            LovePlusLoverScriptNameText.Initialize(state, lover, profile, text, scope.SetNativeSlot,
                scope.SetNativeSlotUnavailable, !scope.UsesSharedNativeBank);
            scope.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012, 4, 9, 18, 47, 0)));
        }
        private static LovePlusDialogueTextResolver Resolver() => new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
        private static void RejectDisposed(Action action)
        { try { action(); } catch (ObjectDisposedException) { return; } throw new InvalidOperationException("A retired text consumer accepted a callback."); }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
