using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScheduledFoodSmokeTest
    {
        public static void RunFromCommandLine()
        {
            for (var girl = 0; girl < 3; girl++)
            {
                VerifyLifecycle(girl);
                VerifyCancellation(girl);
                VerifyHungerOwner(girl);
                VerifyChoiceDateOwner(girl);
            }
            ScheduledSkinshipSessionSmokeTest.RunFromCommandLine();
            FoodInputDispatchSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_SCHEDULED_FOOD_OK girls=3 task/KVS/resource/text/late-inventory/guard/rebind/dispose/no-cache/no-Date");
        }

        private static void VerifyLifecycle(int girl)
        {
            using (var f = new Fixture(girl))
            {
                Require(Call(f.Vm, 918, 4) == (girl == 0 ? 2u : 0u) && Call(f.Vm, 920, 19) == 0,
                    "Scheduled cooking queries did not use the actual relationship and final ItemMaster.");
                for (var item = 418; item <= 429; item++) f.Inventory.status[item] = 6;
                Require(Call(f.Vm, 920, 19) == 1, "920 ignored the late FoodDraw inventory.");
                for (var item = 418; item <= 429; item++) f.Inventory.status[item] = 0;
                var before = JsonConvert.SerializeObject(f.State.CaptureSnapshot());
                Require(Call(f.Vm, 590) == 0 && Call(f.Vm, 591, 0xfffffffbu) == 1 && Call(f.Vm, 591) == 0 &&
                    before == JsonConvert.SerializeObject(f.State.CaptureSnapshot()), "Absent-Date food changed hunger or arity.");
                var phase = f.Phase;
                Require(f.Vm.Start(Script(533)) == ScenarioRuntimeStatus.Suspended, "Scheduled533 did not create the original task wait.");
                var ready = f.Vm.PendingTicket;
                Require(ReferenceEquals(ready, f.Session.FoodInput.PendingTicket) && f.Session.FoodInput.HasOwner,
                    "Scheduled input is not the VM's same task.");
                Reject(() => f.Session.Bind(f.Commands, new ScenarioRuntime(f.State, f.Commands)));
                Require(f.Session.FoodInput.Advance(false, false) && phase.Value == 0 &&
                    f.Vm.Resume(ready, f.Session.FoodInput.ResumeValue) == ScenarioRuntimeStatus.Completed,
                    "Shared phase15 did not publish actual Ready on the next frame.");
                Require(Call(f.Vm, 557) == 1 && Call(f.Vm, 563, LovePlusFoodInputSession.HandTool) == 1,
                    "Specific and generic queries did not share the real input KVS.");
                Require(before == JsonConvert.SerializeObject(f.State.CaptureSnapshot()), "533/557 wrote a portable cache or consumed global RNG.");
                Require(f.Vm.Start(Script(562, LovePlusFoodInputSession.FaceResult)) == ScenarioRuntimeStatus.Suspended,
                    "562 ignored a genuinely pending input key.");
                var kvs = f.Vm.PendingTicket;
                f.Session.FoodInput.Notify(LovePlusFoodInputSession.FaceResult, 0);
                Require(f.Session.AdvanceFoodKvs() && f.Vm.Resume(kvs, f.Session.FoodKvsResumeValue) == ScenarioRuntimeStatus.Completed &&
                    Call(f.Vm, 563, 0x9b758429) == LovePlusFoodInputSession.FaceResult,
                    "Input KVS0 did not clear dirty/wait or lost the selected hash.");
                Call(f.Vm, 535);
                Require(Call(f.Vm, 557, 17, 19) == 2 && !f.Session.FoodInput.HasOwner, "535 failed to remove the task/argc behavior.");
                Require(f.Vm.Start(Script(564, (uint)girl)) == ScenarioRuntimeStatus.Suspended, "564 skipped its real resource consumer.");
                var load = f.Vm.PendingTicket;
                Require(f.RequestedLoad == f.Session.FoodManager && f.Session.FoodManager.CompleteInitialLoad(load) &&
                    f.Vm.Resume(load, f.Session.FoodManager.ResumeValue) == ScenarioRuntimeStatus.Completed,
                    "Initial food load resumed a different manager/ticket.");
                Require(f.Vm.Start(Script(569, 222)) == ScenarioRuntimeStatus.Suspended && f.RequestedShow == f.Session.FoodManager,
                    "Birthday foodset did not request actual model presentation.");
                var show = f.Vm.PendingTicket;
                Require(f.Session.FoodManager.CompleteFoodsetPresentation(show) &&
                    f.Vm.Resume(show, f.Session.FoodManager.ResumeValue) == ScenarioRuntimeStatus.Completed,
                    "Foodset completed without its actual ticket.");
                Require(Call(f.Vm, 571, 0) == 1 && Call(f.Vm, 562, 0x08abcef8) == 1 && Call(f.Vm, 563, 0x08abcef8) != 0,
                    "571 metadata/KVS route was replaced by a FoodMenu or fabricated choice.");
                var foreign = new ScenarioRuntime(f.State, f.Commands) { LoverScriptProcess = f.Session.Process, LoverSkinshipHost = f.Session.Host };
                Require(foreign.Start(Script(533)) == ScenarioRuntimeStatus.Faulted, "Food adapter accepted a foreign VM sharing scene fields.");
                Call(f.Vm, 565);
                f.Session.Dispose();
                foreach (var id in new[] { 533, 563, 567, 753, 881, 1083 }.Concat(LovePlusFoodProgressionCommands.Ids.Select(id => (int)id)))
                    Require(new ScenarioRuntime(f.State, f.Commands).Start(Script(id, 1)) == ScenarioRuntimeStatus.Faulted,
                        "A retired input/record/element/parent handler retained write access: " + id);
                Require(f.Vm.LoverScriptProcess == null && f.Vm.LoverDateStageContext == null,
                    "Scheduled food retained a process or created DatePlay.");
            }
        }

        private static void VerifyCancellation(int girl)
        {
            using (var f = new Fixture(girl))
            {
                Require(f.Vm.Start(Script(533)) == ScenarioRuntimeStatus.Suspended, "Cancel fixture did not suspend.");
                var oldInput = f.Session.FoodInput; var oldTicket = f.Vm.PendingTicket; var phase = f.Phase.Value;
                f.Session.Dispose();
                Require(f.Vm.Status == ScenarioRuntimeStatus.Faulted && f.Vm.Error is OperationCanceledException &&
                    f.Vm.PendingTicket == null && !oldInput.Advance(false, false) && f.Phase.Value == phase,
                    "Disposal left its VM/input ticket live or reset/advanced the app phase.");
                Reject(() => f.Vm.Resume(oldTicket, 0));
            }
        }

        private static void VerifyHungerOwner(int girl)
        {
            foreach (var unknown in new[] { false, true })
            using (var f = new Fixture(girl))
            {
                if (unknown) f.Globals.InvalidateDateOwner();
                else f.Globals.ObserveDateCreated(new object()); //Explicit unrelated owner; no Date data supplied.
                var before = JsonConvert.SerializeObject(f.State.CaptureSnapshot());
                Require(f.Vm.Start(Script(591, 19)) == ScenarioRuntimeStatus.Faulted && f.Vm.Error is NotSupportedException &&
                    before == JsonConvert.SerializeObject(f.State.CaptureSnapshot()), "Unknown/present Date was treated as known absent.");
            }
        }

        private static void VerifyChoiceDateOwner(int girl)
        {
            var golden = JObject.Parse(File.ReadAllText("tools/data/lover_food_choice_native.json"));
            foreach (var row in golden["dispatch"].Where(row => (int)row["hunger"] == -1 &&
                (int)row["replay"] == 0 && (int)row["arity"] == 1))
            using (var f = new Fixture(girl, clock: new DateTime(2026, 10, 15)))
            {
                f.State.ReseedRandom(123456789);
                Require(Call(f.Vm, (int)row["native"], (uint)row["menu"]) == (uint)row["result"] &&
                    f.State.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()),
                    "Known absent-Date menu did not preserve the original unpartitioned choice/RNG.");
            }
            foreach (var native in new[] { 603, 604 })
            foreach (var kind in new[] { "unknown", "other-Date", "no-provider" })
            using (var f = new Fixture(girl, bindGlobals: kind != "no-provider"))
            {
                if (kind == "unknown") f.Globals.InvalidateDateOwner();
                if (kind == "other-Date") f.Globals.ObserveDateCreated(new object());
                var before = JsonConvert.SerializeObject(f.State.CaptureSnapshot());
                Require(Call(f.Vm, native) == 1 && before == JsonConvert.SerializeObject(f.State.CaptureSnapshot()),
                    "Food menu read globals before its original arity gate.");
                Require(f.Vm.Start(Script(native, 5)) == ScenarioRuntimeStatus.Faulted && f.Vm.Error is NotSupportedException &&
                    before == JsonConvert.SerializeObject(f.State.CaptureSnapshot()),
                    "Food menu treated an unknown/unbound/other Date as absent or consumed RNG before rejection.");
            }
        }

        internal static uint[] VerifySharedRecipes(int girl, LovePlusLoverRecipeMenuBank bank, uint[] previous = null)
        {
            using (var f = new Fixture(girl, bank))
            {
                f.Session.FoodManager.BeginInitialize();
                Require(f.Session.FoodManager.CompleteInitialLoad(f.Session.FoodManager.PendingTicket), "Shared scheduled food was not initialized.");
                var before = JsonConvert.SerializeObject(f.State.CaptureSnapshot());
                if (previous != null)
                    Require(Call(f.Vm, 568, 0) == previous[0] && f.Session.FoodManager.RecipeMenu.SequenceEqual(previous) &&
                        f.Session.FoodManager.MenuSelector == 17 && before == JsonConvert.SerializeObject(f.State.CaptureSnapshot()),
                        "Next actual scheduled owner failed to borrow the retained Home menu before567.");
                Call(f.Vm, 566, 17);
                var expected = ScenarioGameState.FromSnapshot(f.State.CaptureSnapshot());
                var menu = LovePlusLoverFoodManagerState.CollectRecipeMenu(expected);
                Require(Call(f.Vm, 567) == menu.Length && f.Session.FoodManager.RecipeMenu.SequenceEqual(menu) &&
                    JsonConvert.SerializeObject(expected.CaptureSnapshot()) == JsonConvert.SerializeObject(f.State.CaptureSnapshot()),
                    "Actual scheduled567 did not publish the shared bank with its own process RNG.");
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                for (var i = 0; i < menu.Length; i++)
                    Require(f.Slots[24 + i] == text.Resolve(0x6300, (int)menu[i]), "Scheduled text did not use this borrower's slots.");
                return menu;
            }
        }

        private sealed class Fixture : IDisposable
        {
            public readonly ScenarioGameState State = new ScenarioGameState();
            public readonly NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
            public readonly LovePlusFoodInputReadinessPhase Phase = new LovePlusFoodInputReadinessPhase(15);
            public readonly LovePlusScriptGlobalInputs Globals = new LovePlusScriptGlobalInputs();
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusLoverScheduledSkinshipSession Session;
            public readonly LovePlusLoverItemInventory Inventory;
            public LovePlusLoverFoodManagerState RequestedLoad, RequestedShow;
            public readonly Dictionary<int, string> Slots = new Dictionary<int, string>();
            public Fixture(int girl, LovePlusLoverRecipeMenuBank recipeMenuBank = null, DateTime? clock = null, bool bindGlobals = true)
            {
                var time = clock ?? new DateTime(2026, 11, 1, 18, 30, 0);
                var p = new LovePlusProgressionState();
                p.LoverMode.CompleteConfession(girl, p.Relationship((uint)girl), p.Calendar.OriginalDate);
                var profile = new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14);
                var calendar = new LovePlusLoverCalendar(profile, p.ProfileConfessionDate, girl);
                Session = new LovePlusLoverScheduledSkinshipSession(State, p, p.PlayerActive, time, calendar, () => 483, () => 4, _ => true);
                Vm = new ScenarioRuntime(State, Commands) { RejectGenericPortableCommands = true };
                Session.Bind(Commands, Vm);
                //Use a distinct actual Item transaction object, matching final
                //host binding after Outing/Quiz rather than the early clone.
                Inventory = p.LoverMode.Inventory.Copy();
                Session.ConfigureFood(Commands, LovePlusLoverDayState.CreateFreshClock(time), Inventory,
                    () => 0, Phase, m => RequestedLoad = m, m => RequestedShow = m, (slot, text) => Slots[slot] = text,
                    recipeMenuBank: recipeMenuBank, globalInputs: bindGlobals ? Globals : null);
            }
            public void Dispose() => Session.Dispose();
        }
        private static ScenarioObjectIr Script(int id, params uint[] args)
        {
            var result = new ScenarioExpression { kind = "operation_result", source_offset = 0 };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } }, blocks = new[] {
                new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation {
                    op = "call_native", function_id = id, argument_count = args.Length, source_offsets = new[] { 0 },
                    arguments = args.Select((v,i) => new ScenarioArgument { push_index = i, value = new ScenarioExpression { kind = "constant", value = v } }).ToArray() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static uint Call(ScenarioRuntime vm, int id, params uint[] args)
        { Require(vm.Start(Script(id, args)) == ScenarioRuntimeStatus.Completed, "Native" + id + " failed: " + vm.Error); return vm.ReturnValue; }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action)
        { try { action(); } catch (InvalidOperationException) { return; } throw new InvalidOperationException("Retired/pending owner was accepted."); }
    }
}
