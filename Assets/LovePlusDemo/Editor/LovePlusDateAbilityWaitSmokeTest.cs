using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDateAbilityWaitSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            CheckFrozenPreparationContracts();
            var holder = new GameObject("Ability wait host"); holder.SetActive(false);
            var ui = new GameObject("Ability wait canvas", typeof(RectTransform), typeof(Canvas));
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
                    CheckSelection(host, sink, driver, dynamicBackground, barrier, prefix, chooseFirst, false);
                foreach (var ready in new[] { false, true })
                    CheckSelection(host, sink, driver, dynamicBackground, barrier, 64, ready, true);
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); UnityEngine.Object.DestroyImmediate(ui); }
            Debug.Log("LOVEPLUS_DATE_ABILITY_WAIT_OK: 8 actual host/UI cases, checks=" + checks +
                "; frozen capacity/live publication, pure preview/RNG, empty-selection Information OK, partial/full bank, input after old ticket retirement, later135 publication, root END and stale callbacks; no rendered-frame claim.");
        }

        public static void RunPreviewContractsFromCommandLine()
        {
            checks = 0;
            CheckFrozenPreparationContracts();
            Debug.Log("LOVEPLUS_DATE_ABILITY_PREVIEW_CONTRACTS_OK: checks=" + checks +
                "; actual Preparation captures135 capacity, previews without Player/Date/RNG writes and publishes against the later live owner; no UI/graphics claim.");
        }

        private static void CheckFrozenPreparationContracts()
        {
            var proof = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(
                Application.dataPath, "..", "tools/data/date-selection-wait-native.json")))["publication"];
            Need(proof.Count() == 4, "Original ability publication cases are missing.");
            foreach (var row in proof)
            {
                var game = new ScenarioGameState();
                game.ReseedRandom(0x135340acu);
                var abilities = new LovePlusPlayerAbilityState(game);
                var initial = row["ui_raw"].ToObject<int[]>();
                var available = row["ui_available"].ToObject<int[]>();
                var selected = row["chosen"].ToObject<int[]>();
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, initial[axis]);
                var owner = CreateOrdinaryPreparation(game);
                Need(owner.AbilitySelectionAvailableGrades == null && owner.BeginAbilitySelection() &&
                    owner.AbilitySelectionAvailableGrades.SequenceEqual(available),
                    "135 did not capture its original capacity at task creation.");
                var frozen = owner.AbilitySelectionAvailableGrades;
                var current = row["raw_at_publication"].ToObject<int[]>();
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, current[axis]);
                Need(owner.AvailableGrades().SequenceEqual(row["current_available"].ToObject<int[]>()) &&
                    !owner.BeginAbilitySelection() && ReferenceEquals(frozen, owner.AbilitySelectionAvailableGrades) &&
                    frozen.SequenceEqual(available), "A repeated135 or changed live Player replaced the task capacity.");
                string Snapshot() => JsonConvert.SerializeObject(new
                { state = game.CaptureSnapshot(), date = owner.ScriptState.CaptureSnapshot(), owner.Power, owner.AbilitySelected });
                var before = Snapshot();
                var rng = game.CaptureRandomState();
                var preview = owner.CaptureAbilityPreview(selected);
                Need(preview.Location != null && preview.Location.Map == 1 &&
                    preview.AvailableGrades.SequenceEqual(available) && preview.SelectedGrades.SequenceEqual(selected),
                    "The actual Preparation preview used live grades instead of the135 snapshot.");
                for (var repeat = 0; repeat < 3; repeat++) owner.CaptureAbilityPreview(selected);
                Need(Snapshot() == before && game.CaptureRandomState().SequenceEqual(rng),
                    "Ability preview changed Player, Date state, published Power or RNG.");
                Need(owner.SubmitAbilitySelection(selected) && owner.AbilitySelectionReady && !owner.AbilitySelected &&
                    Snapshot() == before && game.CaptureRandomState().SequenceEqual(rng),
                    "Legal frozen input was refused after live ability changed, or confirmation published early.");
                selected[0] = selected[0] == 0 ? 1 : 0;
                Need(preview.SelectedGrades.SequenceEqual(row["chosen"].ToObject<int[]>()),
                    "Preview retained the caller's mutable selected array.");
                Need(owner.PollAbilitySelection() && owner.AbilitySelected &&
                    owner.SelectedGrades.SequenceEqual(row["published_grades"].ToObject<int[]>()) &&
                    abilities.Snapshot().SequenceEqual(row["selected_raw"].ToObject<int[]>()) &&
                    owner.AbilitySelectionAvailableGrades == null && !owner.AbilitySelectionActive && !owner.AbilitySelectionReady,
                    "Actual135 poll revalidated frozen input or did not retire its capacity snapshot.");
                owner.ApplyRemainingAbility();
                Need(abilities.Snapshot().SequenceEqual(row["later_remaining_raw"].ToObject<int[]>()),
                    "Remaining grades did not use the later live owner from original3af2fc.");
                owner.RestoreOriginalAbility();
                Need(abilities.Snapshot().SequenceEqual(row["saved_raw"].ToObject<int[]>()),
                    "Original raw restore used the UI creation values instead of publication values.");
            }

            foreach (var confirmed in new[] { false, true })
            {
                var game = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(game);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
                var owner = CreateOrdinaryPreparation(game);
                Need(owner.BeginAbilitySelection(), "Retirement fixture did not start135.");
                var oldCapacity = owner.AbilitySelectionAvailableGrades;
                if (confirmed) Need(owner.SubmitAbilitySelection(new[] { 6, 5, 4, 3 }), "Retirement fixture could not stage input.");
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, (axis + 1) * 42);
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                owner.RetireAbilitySelection();
                var rejectedPreview = false;
                try { owner.CaptureAbilityPreview(new[] { 0, 0, 0, 0 }); }
                catch (InvalidOperationException) { rejectedPreview = true; }
                Need(rejectedPreview && owner.AbilitySelectionAvailableGrades == null &&
                    !owner.AbilitySelectionActive && !owner.AbilitySelectionReady &&
                    !owner.SubmitAbilitySelection(new[] { 6, 5, 4, 3 }) && owner.PollAbilitySelection() &&
                    !owner.AbilitySelected && JsonConvert.SerializeObject(game.CaptureSnapshot()) == before,
                    "Retiring135 retained its capacity, preview or unpolled input.");
                Need(owner.BeginAbilitySelection() && owner.AbilitySelectionAvailableGrades.SequenceEqual(new[] { 1, 2, 3, 4 }) &&
                    !ReferenceEquals(oldCapacity, owner.AbilitySelectionAvailableGrades) && oldCapacity.SequenceEqual(new[] { 6, 6, 6, 6 }),
                    "A new135 reused stale capacity or mutated the old immutable snapshot.");
                var rejectedNewCapacity = false;
                try { owner.CaptureAbilityPreview(new[] { 6, 5, 4, 3 }); }
                catch (ArgumentOutOfRangeException) { rejectedNewCapacity = true; }
                Need(rejectedNewCapacity && JsonConvert.SerializeObject(game.CaptureSnapshot()) == before,
                    "A new135 still admitted grades from its retired task.");
                owner.RetireAbilitySelection();
            }
        }

        private static LovePlusLoverDatePreparation CreateOrdinaryPreparation(ScenarioGameState game)
        {
            var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);
            var confession = new DateTime(2012, 4, 9);
            var clock = new DateTime(2012, 4, 15, 12, 0, 0);
            var calendar = new LovePlusLoverCalendar(profile, confession, 0);
            return LovePlusLoverDatePreparation.CreateOrdinary(game, LovePlusLoverItemInventory.CreateNew(),
                profile, confession, clock, clock, 1, calendar);
        }

        private static void CheckSelection(LovePlusDemoBootstrap host, UnityScenarioPresentationSink sink,
            ScenarioRuntimeDriver driver, LovePlusDynamicBackgroundPresentationController background,
            ScenarioAllPresentationBarrier barrier, int prefix, bool chooseFirst, bool endWithoutPoll)
        {
            Call(host, "RetireLoverAbilitySelection");
            var game = new ScenarioGameState();
            var abilities = new LovePlusPlayerAbilityState(game);
            for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
            var preparation = new LovePlusLoverDatePreparation(game, LovePlusLoverItemInventory.CreateNew(), 0,
                new int[4], _ => false, false);
            var commands = LovePlusNativeCommands.CreateDefault(sink,
                createAllWaitTicket: () => (ScenarioAsyncTicket)Call(host, "CreateScenarioAllWaitTicket"));
            var checkpoint = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "ability test checkpoint");
            commands.Register(2000, _ => ScenarioCommandResult.Suspended(checkpoint));
            driver.Initialize(game, commands);
            preparation.Configure(commands, driver.Runtime, new DateTime(2026, 11, 3),
                _ => throw new InvalidOperationException("Ability menu bypassed the actual registration decision."),
                registeredAbilitySelector: () => (ScenarioCommandResult)Call(host, "OpenLoverAbilitySelection",
                    preparation, (Func<bool>)(() => true)));
            var operations = Enumerable.Range(0, prefix).Select(_ => LoverDateScriptSmokeTest.Call(55, 0))
                .Append(LoverDateScriptSmokeTest.Call(135, 7, 11, 13)).ToList();
            if (prefix == 64 && !endWithoutPoll)
            {
                operations.Add(LoverDateScriptSmokeTest.Call(1));
                operations.Add(LoverDateScriptSmokeTest.Call(2000));
                operations.Add(LoverDateScriptSmokeTest.Call(135, 7, 11, 13));
            }
            var program = NativeAsyncRegistrationSmokeTest.Program(operations.ToArray());
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native",
                source_offset = operations.Last().source_offsets[0] };
            program.blocks[0].state_out.accumulator = result;
            program.blocks[0].terminator.value = result;
            Set(background, "loading", true);
            Need(driver.StartScenario(program) == ScenarioRuntimeStatus.Suspended, "Ability host did not suspend: " + driver.Runtime.Error);
            var runtime = driver.Runtime;
            var wait = runtime.PendingTicket;
            Need(runtime.RegisteredAsyncCommands.Count == (prefix == 64 ? 64 : prefix + 1) &&
                runtime.RegisteredAsyncCommands.Last() == (prefix == 64 ? 55u : 135u) &&
                barrier.OwnsScopedWait(runtime, wait), "The ability menu changed the retained bank or selected an independent wait.");
            var panel = Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection");
            Need(panel != null && preparation.AbilitySelectionActive, "The real ability panel/child did not open.");
            var baseline = JsonConvert.SerializeObject(game.CaptureSnapshot());
            CheckEmptySelectionNotice(host, panel, preparation, game, baseline);
            var unconfirmed = Button(panel, "Ability Confirm").onClick;
            Action stale = unconfirmed.Invoke;
            if (chooseFirst) stale = Choose(panel);
            Need(!preparation.AbilitySelected && JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                "UI confirmation published before an actual135 poll.");
            Need(!barrier.IsComplete(wait), "Busy background did not participate in the shared wait.");
            if (prefix == 64)
                Need(!preparation.AbilitySelected && JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                    "An unregistered ability menu was polled.");
            else if (chooseFirst)
                Need(preparation.AbilitySelected, "A retained ready135 did not publish while the background was still busy.");
            Set(background, "loading", false);
            if (prefix != 64 && !chooseFirst)
            {
                Need(!barrier.IsComplete(wait), "Ready background skipped unconfirmed ability input.");
                stale = Choose(panel);
            }
            Need(barrier.IsComplete(wait), "Retained commands did not finish.");
            if (prefix == 64 && !endWithoutPoll)
            {
                Need(driver.ResumePending(999) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(runtime.PendingTicket, checkpoint),
                    "Full-bank wait did not continue through the next empty all-wait.");
                Need(preparation.AbilitySelectionActive && !preparation.AbilitySelected &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                    "Empty all-wait consumed the unregistered child.");
                if (!chooseFirst) stale = Choose(panel);
                Need(preparation.AbilitySelectionReady && !preparation.AbilitySelected &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                    "Input after retirement of the old ticket was lost or published early.");
                Need(driver.ResumePending() == ScenarioRuntimeStatus.Completed, "Later135 did not reuse and consume its ready child: " + runtime.Error);
            }
            else Need(driver.ResumePending(999) == ScenarioRuntimeStatus.Completed, "Ability continuation failed: " + runtime.Error);
            Need(runtime.ReturnValue == 3 && runtime.RegisteredAsyncCommands.Count == 0 &&
                !preparation.AbilitySelectionActive && !preparation.AbilitySelectionReady &&
                Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection") == null,
                "Root END lost arity, retained registration or left its input alive: prefix=" + prefix +
                " first=" + chooseFirst + " discard=" + endWithoutPoll + " return=" + runtime.ReturnValue +
                " count=" + runtime.RegisteredAsyncCommands.Count + " active=" + preparation.AbilitySelectionActive +
                " ready=" + preparation.AbilitySelectionReady + " panel=" + (Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection") != null));
            if (endWithoutPoll)
                Need(!preparation.AbilitySelected && JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                    "Root END published an unpolled result.");
            else Need(preparation.AbilitySelected && preparation.SelectedGrades.SequenceEqual(new[] { 1, 0, 0, 0 }),
                "Actual135 did not apply the original selected grades.");
            var after = JsonConvert.SerializeObject(game.CaptureSnapshot());
            stale(); stale();
            Need(JsonConvert.SerializeObject(game.CaptureSnapshot()) == after, "Retired ability callbacks changed the transaction.");
        }

        private static Action Choose(LovePlusLoverDateSelectionPanel panel)
        {
            Button(panel, "Ability Heart 0 1").onClick.Invoke();
            var confirm = Button(panel, "Ability Confirm").onClick;
            confirm.Invoke();
            return confirm.Invoke;
        }

        private static void CheckEmptySelectionNotice(LovePlusDemoBootstrap host,
            LovePlusLoverDateSelectionPanel panel, LovePlusLoverDatePreparation preparation,
            ScenarioGameState game, string baseline)
        {
            var rng = game.CaptureRandomState();
            for (var attempt = 0; attempt < 2; attempt++)
            {
                Need(!panel.Root.GetComponentsInChildren<LovePlusInformationDialog>(true)
                    .Any(dialog => dialog.gameObject.activeInHierarchy), "Ability Information was already open.");
                Button(panel, "Ability Confirm").onClick.Invoke();
                var notice = panel.Root.GetComponentsInChildren<LovePlusInformationDialog>(true)
                    .Single(dialog => dialog.gameObject.activeInHierarchy);
                Need(preparation.AbilitySelectionActive && !preparation.AbilitySelectionReady && !preparation.AbilitySelected &&
                    ReferenceEquals(Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection"), panel) &&
                    panel.Root.activeInHierarchy && JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline &&
                    game.CaptureRandomState().SequenceEqual(rng),
                    "Empty selection closed/submitted135 or changed the transaction instead of showing Information.");
                var dismiss = notice.GetComponentsInChildren<Button>().Single(button => button.name == "Information Confirm").onClick;
                dismiss.Invoke();
                Need((notice == null || !notice.gameObject.activeInHierarchy) &&
                    preparation.AbilitySelectionActive && !preparation.AbilitySelectionReady && !preparation.AbilitySelected &&
                    ReferenceEquals(Get<LovePlusLoverDateSelectionPanel>(host, "loverDateSelection"), panel) &&
                    panel.Root.activeInHierarchy && Button(panel, "Ability Confirm").interactable &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline && game.CaptureRandomState().SequenceEqual(rng),
                    "Information OK confirmed135 instead of only returning to ability allocation.");
            }
        }
        private static Button Button(LovePlusLoverDateSelectionPanel panel, string name) =>
            panel.Root.GetComponentsInChildren<Button>().Single(button => button.name == name);
        private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Private).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static object Call(object target, string name, params object[] arguments) => target.GetType().GetMethod(name, Private).Invoke(target, arguments);
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
