using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverHomeRecipeBankSmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifyBanks();
            LoverRecipeConsumerSmokeTest.RunFromCommandLine();
        }

        public static void RunFoodRecipeChecksFromCommandLine()
        {
            VerifyBanks();
            LoverRecipeConsumerSmokeTest.RunFoodRecipeChecksFromCommandLine();
            Debug.Log("LOVEPLUS_HOME_RECIPE_FOCUSED_PASS bank-girls=3 consumers-girls=3 travel=9");
        }

        private static void VerifyBanks()
        {
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json"));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json"));
            var folder = Path.Combine(Path.GetTempPath(), "lover-home-recipe-" + Guid.NewGuid().ToString("N"));
            try
            {
                for (var girl = 0; girl < 3; girl++)
                {
                    using (var bank = new LovePlusLoverRecipeMenuBank())
                    {
                        var menu = ScheduledFoodSmokeTest.VerifySharedRecipes(girl, bank);
                        LoverDateFoodProcessSmokeTest.Verify(folder, girl, bank, menu);
                        LoverEventReplaySmokeTest.VerifySharedRecipeBank(girl, bank, menu);
                        ScheduledFoodSmokeTest.VerifySharedRecipes(girl, bank, menu);
                    }
                    VerifyIsolation(girl);
                }
                Debug.Log("LOVEPLUS_HOME_RECIPE_BANK_OK girls=3 actual Scheduled->Date->Replay->Scheduled; bank/RNG/slots/lease/fault/unknown/retirement");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        private static void VerifyIsolation(int girl)
        {
            using (var bank = new LovePlusLoverRecipeMenuBank())
            {
                var state = new ScenarioGameState();
                for (uint i = 1; i <= 106; i++) state.WriteBitFlag(0x0400004e + i, i <= 7 ? 1u : 0u);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands);
                var labels = new Dictionary<int, string>();
                var first = Manager(girl, bank);
                first.Configure(commands, vm);
                first.BindRecipeMenuTextSlots((slot, text) => labels[slot] = text);
                first.BeginInitialize();
                var before = Fingerprint(state);
                RejectUnknown(() => first.ReadRecipeMenu(0));
                RejectUnknown(() => { _ = first.MenuSelector; });
                Reject(() => Manager(girl, bank));
                Require(before == Fingerprint(state), "Failed borrow/unknown read changed player state.");
                Execute(vm, Call(566, 17)); Execute(vm, Call(567));
                var menu = first.RecipeMenu.ToArray();
                NativeCommandContext oldContext = null;
                commands.Register(65001, c => { oldContext = c; return ScenarioCommandResult.Completed(); });
                Execute(vm, Call(65001));
                Require(commands.TryGetHandler(567, out var oldHandler), "Missing producer567.");
                first.Dispose();
                using (var second = Manager(girl, bank))
                {
                    var nextCommands = LovePlusNativeCommands.CreateDefault(null);
                    var next = new ScenarioRuntime(state, nextCommands);
                    second.Configure(nextCommands, next); second.BeginInitialize();
                    before = Fingerprint(state);
                    Require(Execute(next, Call(568, 0)) == menu[0] && second.MenuSelector == 17 && before == Fingerprint(state),
                        "Borrowing another process lost bank/selector or reran567.");
                    Reject(() => oldHandler(oldContext));
                    bank.Invalidate();
                    RejectUnknown(() => second.ReadRecipeMenu(0));
                    RejectUnknown(() => { _ = second.MenuSelector; });
                    Require(Execute(next, Call(568, 7, 0)) == 2 && !bank.HasGeneratedMenu && before == Fingerprint(state),
                        "Unknown transition manufactured a known empty bank or changed arity/RNG.");
                    var expected = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                    var expectedMenu = LovePlusLoverFoodManagerState.CollectRecipeMenu(expected);
                    var failure = new InvalidOperationException("shared recipe text failure");
                    second.BindRecipeMenuTextSlots((_, __) => throw failure);
                    Require(next.Start(Object(567)) == ScenarioRuntimeStatus.Faulted && ReferenceEquals(next.Error, failure) &&
                        bank.HasGeneratedMenu && second.RecipeMenu.SequenceEqual(expectedMenu) &&
                        Fingerprint(state) == Fingerprint(expected), "Output failure lost published global bank/RNG.");
                    menu = expectedMenu;
                }
                using (var third = Manager(girl, bank))
                {
                    var lastCommands = LovePlusNativeCommands.CreateDefault(null);
                    var last = new ScenarioRuntime(state, lastCommands);
                    third.Configure(lastCommands, last); third.BeginInitialize();
                    before = Fingerprint(state);
                    Require(Execute(last, Call(568, 0)) == menu[0] && before == Fingerprint(state),
                        "Next owner rolled back bank after an actual567 text failure.");
                    bank.Dispose();
                    Require(last.Start(Object(567)) == ScenarioRuntimeStatus.Faulted && before == Fingerprint(state) &&
                        !third.HasFoodOwner, "Retired Home allowed old manager writes.");
                    Reject(() => Manager(girl, bank));
                }
            }
        }

        private static LovePlusLoverFoodManagerState Manager(int girl, LovePlusLoverRecipeMenuBank bank)
            => new LovePlusLoverFoodManagerState(null, (uint)girl, m => m.CompleteInitialLoad(m.PendingTicket),
                _ => { }, () => { }, recipeMenuBank: bank);

        private static ScenarioObjectIr Object(int native)
        {
            var result = new ScenarioExpression { kind = "operation_result", source_offset = 0 };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { Call(native) },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static void Reject(Action action)
        { try { action(); } catch (InvalidOperationException) { return; } throw new InvalidOperationException("A stale/shared borrow was accepted."); }
        private static void RejectUnknown(Action action)
        { try { action(); } catch (NotSupportedException) { return; } throw new InvalidOperationException("Unknown bank/selector was fabricated."); }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
