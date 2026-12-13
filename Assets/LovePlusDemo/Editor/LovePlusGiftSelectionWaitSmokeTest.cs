using System;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusGiftSelectionWaitSmokeTest
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            var holder = new GameObject("Gift wait host"); holder.SetActive(false);
            var ui = new GameObject("Gift wait canvas", typeof(RectTransform), typeof(Canvas));
            ((RectTransform)ui.transform).sizeDelta = new Vector2(268, 430);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(() => false);
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "backgroundPresentation", background); Set(background, "dynamicPresentation", dynamicBackground);
                Set(host, "allPresentationBarrier", barrier); Set(host, "safeAreaRoot", ui.GetComponent<RectTransform>());
                Set(host, "uiFont", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                foreach (var prefix in new[] { 1, 63, 64 })
                foreach (var chooseFirst in new[] { false, true })
                foreach (var cancel in new[] { false, true })
                    CheckSelection(host, sink, driver, dynamicBackground, barrier, prefix, chooseFirst, cancel, false);
                foreach (var confirmed in new[] { false, true })
                    CheckSelection(host, sink, driver, dynamicBackground, barrier, 64, confirmed, false, true);
                foreach (var fault in new[] { false, true })
                    CheckRetirement(host, sink, driver, dynamicBackground, barrier, fault);
                foreach (var ability in new[] { false, true })
                    CheckLateRootEndPreservesNewPanel(host, sink, driver, dynamicBackground, ability);
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); UnityEngine.Object.DestroyImmediate(ui); }
            Debug.Log("LOVEPLUS_GIFT_SELECTION_WAIT_OK: 18 actual host/UI cases, checks=" + checks +
                "; partial/full bank, input after old ticket retirement, frozen choice/cancel, later968 publication, " +
                "root END, fault, parent retirement, late old-VM END and stale callbacks; no rendered-frame claim.");
        }

        private static void CheckSelection(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink,
            ScenarioRuntimeDriver driver, LovePlusDynamicBackgroundPresentationController background,
            ScenarioAllPresentationBarrier barrier, int prefix, bool chooseFirst, bool cancel, bool endWithoutPoll)
        {
            Call(host, "RetireLoverGiftSelection");
            var game = new ScenarioGameState();
            game.WriteGlobal(0, 0xabcdef01); game.WriteGlobal(1, 0xabcdef02);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            inventory.RecordPurchase(4, 2012, 4, 15); inventory.SetStatus(4, 5);
            var inventoryBefore = JsonConvert.SerializeObject(inventory);
            var commands = LovePlusNativeCommands.CreateDefault(sink,
                createAllWaitTicket: () => (ScenarioAsyncTicket)Call(host, "CreateScenarioAllWaitTicket"));
            var checkpoint = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "gift test checkpoint");
            commands.Register(2000, _ => ScenarioCommandResult.Suspended(checkpoint));
            var shows = 0;
            LovePlusLoverDateSelectionPanel panel = null;
            Action<Func<bool>, Action<int?>> show = (current, submit) =>
            {
                shows++;
                panel = ShowPanel(host, inventory, current, submit);
            };
            commands.Register(968, context =>
            {
                LovePlusLoverGiftSession.BeginGiftSelection(inventory, new DateTime(2026, 11, 3));
                return LovePlusLoverGiftSession.WaitForSelection(context,
                    () => throw new InvalidOperationException("Gift menu bypassed the actual registration decision."),
                    () => (ScenarioCommandResult)Call(host, "OpenLoverGiftSelection", game, inventory,
                        (Func<bool>)(() => true), show));
            }, replace: true);
            driver.Initialize(game, commands);
            var operations = Enumerable.Range(0, prefix).Select(_ => LoverDateScriptSmokeTest.Call(55, 0))
                .Append(LoverDateScriptSmokeTest.Call(968, 7, 11, 13)).ToList();
            if (prefix == 64 && !endWithoutPoll)
            {
                operations.Add(LoverDateScriptSmokeTest.Call(1));
                operations.Add(LoverDateScriptSmokeTest.Call(2000));
                operations.Add(LoverDateScriptSmokeTest.Call(968, 7, 11, 13));
            }
            var program = NativeAsyncRegistrationSmokeTest.Program(operations.ToArray());
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native",
                source_offset = operations.Last().source_offsets[0] };
            program.blocks[0].state_out.accumulator = result;
            program.blocks[0].terminator.value = result;
            Set(background, "loading", true);
            Need(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended, "Gift host did not suspend: " + driver.Runtime.Error);
            var runtime = driver.Runtime;
            var wait = runtime.PendingTicket;
            var selection = Get<LovePlusLoverGiftSelection>(Get<object>(host, "loverGiftSelection"), "Selection");
            Need(runtime.RegisteredAsyncCommands.Count == (prefix == 64 ? 64 : prefix + 1) &&
                runtime.RegisteredAsyncCommands.Last() == (prefix == 64 ? 55u : 968u) &&
                barrier.OwnsScopedWait(runtime, wait), "Gift menu changed the retained bank or selected an independent wait.");
            Need(panel != null && selection.Active && !selection.Ready && shows == 1, "The real gift child/panel did not open.");
            var baseline = JsonConvert.SerializeObject(game.CaptureSnapshot());
            Action stale = Button(panel, "Gift Cancel").onClick.Invoke;
            if (chooseFirst) stale = Choose(panel, cancel);
            Need(JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline, "UI confirmation published before an actual968 poll.");
            Need(!barrier.IsComplete(wait), "Busy background did not participate in the shared gift wait.");
            if (prefix == 64)
                Need(selection.Active && JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline, "Unregistered968 was polled.");
            else if (chooseFirst)
                Need(!selection.Active && game.ReadGlobal(0) == (cancel ? 513u : 4u),
                    "Retained ready968 did not publish while the background was still busy.");
            Set(background, "loading", false);
            if (prefix != 64 && !chooseFirst)
            {
                Need(!barrier.IsComplete(wait), "Ready background skipped unconfirmed gift input.");
                stale = Choose(panel, cancel);
            }
            Need(barrier.IsComplete(wait), "Gift's retained commands did not finish.");
            if (prefix == 64 && !endWithoutPoll)
            {
                Need(driver.ResumePending(999) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(runtime.PendingTicket, checkpoint),
                    "Full-bank gift wait did not pass the next empty all-wait.");
                Need(selection.Active && JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                    "Empty all-wait consumed the unregistered gift child.");
                if (!chooseFirst) stale = Choose(panel, cancel);
                Need(selection.Ready && JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                    "Gift confirmation after the old ticket retired was lost or published early.");
                Need(driver.ResumePending() == ScenarioRuntimeStatus.Completed, "Later968 did not consume its retained choice: " + runtime.Error);
            }
            else Need(driver.ResumePending(999) == ScenarioRuntimeStatus.Completed, "Gift continuation failed: " + runtime.Error);
            Need(runtime.ReturnValue == 3 && runtime.RegisteredAsyncCommands.Count == 0 &&
                !selection.Active && !selection.Ready && Get<object>(host, "loverGiftSelection") == null &&
                Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection") == null && shows == 1,
                "Root END lost arity, duplicated the panel or retained gift input.");
            if (endWithoutPoll)
                Need(JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline, "Root END published an unpolled gift choice.");
            else Need(game.ReadGlobal(0) == (cancel ? 513u : 4u) && game.ReadGlobal(1) == (cancel ? 1u : 0u),
                "Actual968 did not publish the frozen item/cancel result.");
            var after = JsonConvert.SerializeObject(game.CaptureSnapshot());
            stale(); stale();
            Need(JsonConvert.SerializeObject(game.CaptureSnapshot()) == after && JsonConvert.SerializeObject(inventory) == inventoryBefore,
                "Retired gift callbacks changed the transaction or inventory.");
        }

        private static void CheckRetirement(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink,
            ScenarioRuntimeDriver driver, LovePlusDynamicBackgroundPresentationController background,
            ScenarioAllPresentationBarrier barrier, bool fault)
        {
            Call(host, "RetireLoverGiftSelection");
            var game = new ScenarioGameState();
            game.WriteGlobal(0, 123); game.WriteGlobal(1, 456);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            inventory.RecordPurchase(4, 2012, 4, 15); inventory.SetStatus(4, 5);
            var parentCurrent = true;
            LovePlusLoverDateSelectionPanel panel = null;
            Action<Func<bool>, Action<int?>> show = (current, submit) => panel = ShowPanel(host, inventory, current, submit);
            var commands = LovePlusNativeCommands.CreateDefault(sink,
                createAllWaitTicket: () => (ScenarioAsyncTicket)Call(host, "CreateScenarioAllWaitTicket"));
            commands.Register(968, context => LovePlusLoverGiftSession.WaitForSelection(context,
                () => throw new InvalidOperationException("Gift retirement fixture bypassed registration."),
                () => (ScenarioCommandResult)Call(host, "OpenLoverGiftSelection", game, inventory,
                    (Func<bool>)(() => parentCurrent), show)), replace: true);
            driver.Initialize(game, commands);
            Set(background, "loading", true);
            Need(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(968))) == ScenarioRuntimeStatus.Suspended,
                "Gift retirement fixture did not suspend.");
            var wait = driver.Runtime.PendingTicket;
            var selection = Get<LovePlusLoverGiftSelection>(Get<object>(host, "loverGiftSelection"), "Selection");
            var baseline = JsonConvert.SerializeObject(game.CaptureSnapshot());
            Action stale = Button(panel, "Gift Cancel").onClick.Invoke;
            if (fault) driver.Runtime.ReportExternalFailure(new OperationCanceledException("Gift wait fault fixture"));
            else parentCurrent = false;
            stale();
            Need(!selection.Ready && JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                "A retired parent or faulted VM accepted a gift choice.");
            if (!fault) driver.Runtime.ReportExternalFailure(new OperationCanceledException("Gift parent retired fixture"));
            Call(host, "RetireLoverGiftSelection");
            stale();
            Need(!selection.Active && !selection.Ready && !barrier.IsComplete(wait) &&
                Get<object>(host, "loverGiftSelection") == null && Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection") == null &&
                JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline, "Retired gift input or wait remained effective.");
        }

        private static void CheckLateRootEndPreservesNewPanel(LovePlusDemoBootstrap host,
            UnityScenarioPresentationSink sink, ScenarioRuntimeDriver driver,
            LovePlusDynamicBackgroundPresentationController background, bool ability)
        {
            Call(host, "RetireLoverGiftSelection");
            Call(host, "RetireLoverAbilitySelection");
            var game = new ScenarioGameState();
            game.WriteGlobal(0, 123); game.WriteGlobal(1, 456);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            inventory.RecordPurchase(4, 2012, 4, 15); inventory.SetStatus(4, 5);
            var commands = LovePlusNativeCommands.CreateDefault(sink,
                createAllWaitTicket: () => (ScenarioAsyncTicket)Call(host, "CreateScenarioAllWaitTicket"));
            LovePlusLoverDatePreparation preparation = null;
            LovePlusLoverGiftSelection giftSelection = null;
            LovePlusLoverDateSelectionPanel oldPanel = null;
            if (ability)
            {
                var abilities = new LovePlusPlayerAbilityState(game);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
                preparation = new LovePlusLoverDatePreparation(game, inventory, 0, new int[4], _ => false, false);
            }
            else
            {
                Action<Func<bool>, Action<int?>> show = (current, submit) =>
                    oldPanel = ShowPanel(host, inventory, current, submit);
                commands.Register(968, context => LovePlusLoverGiftSession.WaitForSelection(context,
                    () => throw new InvalidOperationException("Late root END fixture bypassed gift registration."),
                    () => (ScenarioCommandResult)Call(host, "OpenLoverGiftSelection", game, inventory,
                        (Func<bool>)(() => true), show)), replace: true);
            }
            driver.Initialize(game, commands);
            if (ability)
                preparation.Configure(commands, driver.Runtime, new DateTime(2026, 11, 5),
                    _ => throw new InvalidOperationException("Late root END fixture bypassed ability registration."),
                    registeredAbilitySelector: () => (ScenarioCommandResult)Call(host, "OpenLoverAbilitySelection",
                        preparation, (Func<bool>)(() => true)));
            var native = ability ? 135 : 968;
            var operations = new[] { LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(native, 7, 11, 13) };
            var program = NativeAsyncRegistrationSmokeTest.Program(operations);
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native",
                source_offset = operations.Last().source_offsets[0] };
            program.blocks[0].state_out.accumulator = result;
            program.blocks[0].terminator.value = result;
            Set(background, "loading", true);
            Need(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended,
                "Late root END fixture did not suspend: " + driver.Runtime.Error);
            var oldRuntime = driver.Runtime;
            var oldTicket = oldRuntime.PendingTicket;
            if (ability) oldPanel = Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection");
            else giftSelection = Get<LovePlusLoverGiftSelection>(Get<object>(host, "loverGiftSelection"), "Selection");
            bool OldTaskActive() => ability ? preparation.AbilitySelectionActive : giftSelection.Active;
            bool OldTaskReady() => ability ? preparation.AbilitySelectionReady : giftSelection.Ready;
            bool Alive(LovePlusLoverDateSelectionPanel panel) => panel != null && panel.Root != null && panel.Root.activeSelf;
            Need(OldTaskActive() && !OldTaskReady() && Alive(oldPanel), "Old VM did not retain its actual child and panel.");
            var stale = Button(oldPanel, ability ? "Ability Confirm" : "Gift Cancel").onClick;
            var oldBaseline = JsonConvert.SerializeObject(game.CaptureSnapshot());
            var newGame = new ScenarioGameState();
            newGame.WriteGlobal(0, 987); newGame.WriteGlobal(1, 654);
            var newInventory = LovePlusLoverItemInventory.CreateNew();
            newInventory.RecordPurchase(4, 2012, 4, 15); newInventory.SetStatus(4, 5);
            var newSelection = new LovePlusLoverGiftSelection(newGame, newInventory);
            var newDriver = driver.gameObject.AddComponent<ScenarioRuntimeDriver>();
            LovePlusLoverDateSelectionPanel newPanel = null;
            try
            {
                var newCommands = LovePlusNativeCommands.CreateDefault(null);
                var checkpoint = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "new menu's VM checkpoint");
                newCommands.Register(2000, _ => ScenarioCommandResult.Suspended(checkpoint));
                newDriver.Initialize(newGame, newCommands);
                Set(host, "scenarioDriver", newDriver);
                Need(newDriver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(2000))) ==
                    ScenarioRuntimeStatus.Suspended, "The new VM checkpoint did not suspend.");
                // Do not call ShowPanel/StopLoverDateSelectionUi here: keeping the
                // old page alive is essential to test disposal by its own binding.
                newPanel = LovePlusLoverDateSelectionPanel.ShowGift(Get<RectTransform>(host, "safeAreaRoot"),
                    Get<Font>(host, "uiFont"), () => LovePlusLoverGiftSession.GiftCandidates(newInventory),
                    item => newSelection.Submit(item), item => "New Gift " + item, () =>
                    {
                        if (ReferenceEquals(Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection"), newPanel))
                            Set(host, "loverDateSelection", null);
                    });
                Set(host, "loverDateSelection", newPanel);
                var newBaseline = JsonConvert.SerializeObject(newGame.CaptureSnapshot());
                Need(Alive(oldPanel) && Alive(newPanel) && OldTaskActive() &&
                    ReferenceEquals(Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection"), newPanel),
                    "The isolated overlap did not keep both old/new pages alive before old END.");
                // Deliberately deliver an old continuation; this is a callback
                // isolation component, not a claim that its wait has completed.
                Need(oldRuntime.Resume(oldTicket, 999) == ScenarioRuntimeStatus.Completed && oldRuntime.ReturnValue == 3,
                    "The old VM did not deliver its late root END.");
                Need(!OldTaskActive() && !OldTaskReady() && !Alive(oldPanel) && Alive(newPanel) &&
                    ReferenceEquals(Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection"), newPanel) &&
                    ReferenceEquals(newDriver.Runtime.PendingTicket, checkpoint) &&
                    newDriver.Runtime.Status == ScenarioRuntimeStatus.Suspended &&
                    Get<object>(host, ability ? "loverDateAbilitySelection" : "loverGiftSelection") == null,
                    "Old root END retained its own child/page or closed/replaced the new VM's page.");
                Need(JsonConvert.SerializeObject(game.CaptureSnapshot()) == oldBaseline &&
                    JsonConvert.SerializeObject(newGame.CaptureSnapshot()) == newBaseline && !newSelection.Ready,
                    "Late root END published input into either VM.");
                stale.Invoke(); stale.Invoke();
                Need(Alive(newPanel) && !newSelection.Ready &&
                    ReferenceEquals(Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection"), newPanel) &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == oldBaseline &&
                    JsonConvert.SerializeObject(newGame.CaptureSnapshot()) == newBaseline,
                    "The old page's retired callbacks changed the new page or either VM.");
                Choose(newPanel, false);
                Need(newSelection.Active && newSelection.Ready && !Alive(newPanel) &&
                    Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection") == null &&
                    JsonConvert.SerializeObject(newGame.CaptureSnapshot()) == newBaseline,
                    "The new page did not remain usable after old root END, or published before its own poll.");
            }
            finally
            {
                newSelection.Retire();
                newPanel?.Dispose();
                if (ReferenceEquals(Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection"), newPanel))
                    Set(host, "loverDateSelection", null);
                Set(host, "scenarioDriver", driver);
                Call(host, "RetireLoverGiftSelection");
                Call(host, "RetireLoverAbilitySelection");
                Set(background, "loading", false);
                UnityEngine.Object.DestroyImmediate(newDriver);
            }
        }

        private static LovePlusLoverDateSelectionPanel ShowPanel(LovePlusDemoBootstrap host, LovePlusLoverItemInventory inventory,
            Func<bool> current, Action<int?> submit)
        {
            Call(host, "StopLoverDateSelectionUi");
            var panel = LovePlusLoverDateSelectionPanel.ShowGift(Get<RectTransform>(host, "safeAreaRoot"), Get<Font>(host, "uiFont"),
                () => LovePlusLoverGiftSession.GiftCandidates(inventory), item => { if (current()) submit(item); },
                item => "Gift " + item, () => Set(host, "loverDateSelection", null));
            Set(host, "loverDateSelection", panel);
            return panel;
        }

        private static Action Choose(LovePlusLoverDateSelectionPanel panel, bool cancel)
        {
            if (!cancel) Button(panel, "Gift Item 4").onClick.Invoke();
            var chosen = Button(panel, cancel ? "Gift Cancel" : "Gift Confirm").onClick;
            chosen.Invoke();
            return chosen.Invoke;
        }
        private static Button Button(LovePlusLoverDateSelectionPanel panel, string name) =>
            panel.Root.GetComponentsInChildren<Button>().Single(button => button.name == name);
        private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Fields).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Fields).SetValue(target, value);
        private static object Call(object target, string name, params object[] arguments) => target.GetType().GetMethod(name, Fields).Invoke(target, arguments);
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
