using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverQuizSmokeTest
    {
        public static void RunSharedContextRegressionFromCommandLine()
        {
            LoverTelephoneSmokeTest.RunFromCommandLine();
            LoverInvitationSmokeTest.RunFromCommandLine();
            LoverCallingDateSmokeTest.RunFromCommandLine();
            SkipSessionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_QUIZ_SHARED_CALLERS_OK");
        }
        public static void RunAcceptanceFromCommandLine()
        {
            Run(true);
            LoverRelationshipQuizSmokeTest.RunFromCommandLine();
            LoverCosplayTimerSmokeTest.RunFromCommandLine();
            FoodInputDispatchSmokeTest.RunFromCommandLine();
            FoodInteractionSmokeTest.RunFromCommandLine();
            FoodCommandCompletionSmokeTest.RunFromCommandLine();
            LoverStatisticsSmokeTest.RunClocksFromCommandLine();
            Debug.Log("LOVEPLUS_QUIZ_ACCEPTANCE_COMPONENTS_OK");
        }
        public static void RunFromCommandLine() => Run(true);
        public static void RunStrictFromCommandLine() => Run(true);
        public static void RunStudyParentsFromCommandLine() => Run(true, true);
        public static void RunStudyDeliveryFromCommandLine()
        {
            ScenarioRuntimeSmokeTest.RunExternalFailureFromCommandLine();
            LoverCasualClothingSmokeTest.RunFromCommandLine();
            RenewalVoiceConditionsSmokeTest.RunFromCommandLine();
            LoverOutingSmokeTest.RunFromCommandLine();
            LoverTravelReturnSmokeTest.RunFromCommandLine();
            Run(true, true);
            RunSharedContextRegressionFromCommandLine();
            LoverRelationshipQuizSmokeTest.RunFromCommandLine();
            LoverCosplayTimerSmokeTest.RunFromCommandLine();
            FoodInputDispatchSmokeTest.RunFromCommandLine();
            FoodInteractionSmokeTest.RunFromCommandLine();
            FoodCommandCompletionSmokeTest.RunFromCommandLine();
            LoverStatisticsSmokeTest.RunClocksFromCommandLine();
            Debug.Log("LOVEPLUS_STUDY_DELIVERY_COMPONENTS_OK");
        }
        public static void RunInitializeFromCommandLine() => VerifyInitializeDispatch(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
        public static void RunAnswerWaitFromCommandLine()
        {
            var cases = 0;
            foreach (var fadeFirst in new[] { false, true })
            foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { 7 }, new uint[] { 17, 19, 23 } })
            foreach (var answerKind in new[] { 0, 1, 2 })
            {
                var state = new ScenarioGameState();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                new LovePlusPlayerAbilityState(state).Set(1, 0);
                var screen = new AnswerScreen();
                var commands = LovePlusNativeCommands.CreateDefault(new Presentation(), screen: screen,
                    createAllWaitTicket: () => throw new InvalidOperationException("Quiz answer must resume its original slice directly."));
                var runtime = new ScenarioRuntime(state, commands)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState(0) };
                //The native answer-ABI probe explicitly has no SaveRecord diary.
                LovePlusQuizCommands.Bind(runtime, new LovePlusQuizCommands.Inputs { StartHistory = () => null });
                runtime.BindScriptClock(new DateTime(2026, 10, 30, 9, 0, 0));
                var quiz = LovePlusLoverQuizRuntime.Session(runtime);
                uint observedAnswer = 0, checkedAnswer = uint.MaxValue, showArity = uint.MaxValue;
                commands.Register(65534, context =>
                {
                    Require(runtime.RegisteredAsyncCommands.Count == 0, "Quiz answer retained an old registered slice.");
                    observedAnswer = context.RequireLastArgument();
                    return ScenarioCommandResult.Completed();
                });
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 784) showArity = result.ReturnValue;
                    if (context.Operation.function_id == 785) checkedAnswer = result.ReturnValue;
                };
                var answer = new ScenarioExpression { kind = "slot_read", domain = "argument", slot = 0, source_offset = 40 };
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 30 };
                var zero = new ScenarioExpression { kind = "constant", value = 0 };
                var operations = new List<ScenarioOperation>
                {
                    Call(783, 10, zero), Call(787, 20, zero)
                };
                if (fadeFirst) operations.Add(Call(6, 25, new ScenarioExpression { kind = "constant", value = 2000 }));
                operations.Add(Call(784, 30, arguments.Select(value => new ScenarioExpression { kind = "constant", value = value }).ToArray()));
                operations.Add(new ScenarioOperation { op = "slot_snapshot", domain = "argument", slot = 0, source_offsets = new[] { 40 } });
                operations.Add(Call(65534, 45, answer)); operations.Add(Call(785, 50, answer));
                var script = new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations.ToArray(),
                        state_out = new ScenarioBlockState { accumulator = result, condition_flag = zero },
                        terminator = new ScenarioTerminator { op = "return", value = result } } }
                };
                Require(runtime.Start(script) == ScenarioRuntimeStatus.Suspended && runtime.PendingTicket.Kind == ScenarioTicketKind.Choice,
                    "Actual784 did not wait for its own question: " + runtime.Error);
                var ticket = runtime.PendingTicket;
                Require(showArity == arguments.Length && quiz.Answered == 0 && quiz.Correct == 0 &&
                    runtime.RegisteredAsyncCommands.Contains(784u) && (!fadeFirst || screen.Busy),
                    "Quiz producer changed arity, answered early or lost its registration.");
                var selection = answerKind == 0 ? (uint)quiz.CorrectChoiceIndex + 1 : answerKind == 1 ?
                    (uint)((quiz.CorrectChoiceIndex + 1) % 3) + 1 : 4u;
                Require(runtime.Resume(ticket, selection) == ScenarioRuntimeStatus.Completed &&
                    runtime.ReturnValue == arguments.Length && observedAnswer == selection && checkedAnswer == (uint)answerKind &&
                    quiz.Answered == 1 && quiz.Correct == (answerKind == 0 ? 1u : 0u) &&
                    (!fadeFirst || screen.Busy),
                    "Quiz answer changed784's accumulator, waited for the background or lost the actual785 result: " + runtime.Error);
                try { runtime.Resume(ticket, selection); throw new Exception("Old Quiz choice completed twice."); }
                catch (InvalidOperationException) { }
                Require(quiz.Answered == 1, "An old Quiz callback counted the answer twice.");
                cases++;
            }
            Debug.Log("LOVEPLUS_QUIZ_ANSWER_WAIT_OK cases=" + cases + " actual784/785, argument0/arity separation, previous fade and slice retirement");
        }

        private sealed class AnswerScreen : IScenarioScreenSink
        {
            public bool Busy { get; private set; }
            public void Fade(bool fadeOut, uint mode, uint durationMilliseconds) => Busy = true;
            public void PushSubMenu(uint menuType) { }
            public uint? PopSubMenu() => null;
        }

        private static void Run(bool strict, bool studyParents = false)
        {
            RunAnswerWaitFromCommandLine();
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            VerifyInitializeDispatch(root);
            VerifyRelationshipDispatch(root);
            VerifySharedBindingScope();
            VerifyScheduledBindingScope(root);
            VerifyTransactionOwners();
            VerifyProcessWait(root);
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_quiz_native.json")));
            foreach (var row in proof["backgrounds"])
                Require(LovePlusLoverQuizContext.BackgroundVariant((int)row["girl"], (int)row["character_type"]) ==
                    (int)row["variant"], "Original274e60 background variant differs.");
            ScenarioGameState game = null;
            LovePlusLoverQuizSession quiz = null;
            var presentation = new Presentation();
            foreach (var row in proof["selections"])
            {
                if ((int)row["turn"] == 0)
                {
                    game = new ScenarioGameState();
                    var snapshot = game.CaptureSnapshot();
                    snapshot.random_state_words = new uint[4];
                    snapshot.random_state_words[0] = (uint)row["seed"];
                    for (var i = 1; i < 4; i++) snapshot.random_state_words[i] =
                        unchecked(snapshot.random_state_words[i - 1] * 1812433253u + 1);
                    game.RestoreSnapshot(snapshot);
                    new LovePlusLoverStatisticsState(game).InitializeNewSave();
                    new LovePlusPlayerAbilityState(game).Set(1, (int)row["ability"]);
                    quiz = new LovePlusLoverQuizSession(); quiz.Initialize(0); quiz.SetCategory(9);
                }
                var ticket = quiz.Show(game, presentation);
                Require(ticket.Payload == (uint)row["count"] && quiz.CorrectChoiceIndex == (int)row["positions"][0], "ARM choice layout differs.");
                Require(presentation.Line.RecordId == "quiz:" + row["category"] + ":" + row["index"], "ARM selected question differs.");
                Require(game.CaptureSnapshot().random_state_words.SequenceEqual(row["random_state"].Values<uint>()), "ARM PRNG consumption differs.");
                Require(quiz.CheckAnswer((uint)quiz.CorrectChoiceIndex + 1) == 0, "Correct answer rejected.");
            }
            RunGalleryQuiz(presentation);
            VerifySubjectMenus(root);
            var scan = ScanOriginalContent(root);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var routes = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "Assets/LovePlusContent/LovePlusDemo/Runtime/LoverQuiz/catalog.json")))["routes"];
            var backgroundDocument = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root,
                "resource/animations/runtime/unity_backgrounds_v1.json")));
            var scenesWithResultFlag = 0;
            foreach (var route in routes)
            foreach (var parent in studyParents ? new[] { 0, 2, 3 } : new[] { 7 })
            foreach (var feeling in new[] { 128, 192 })
            foreach (var correct in new[] { false, true })
            {
                var token = (Convert.ToUInt64((string)route["token"], 16) & 0xffffffff00fffffful) | ((ulong)parent << 24);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                var live = new ScenarioGameState();
                LovePlusSharedMapState.InitializeNewPlayer(live);
                LovePlusCameraWork.InitializeNewPlayer(live);
                LovePlusLoverSharedStock.InitializeNewPlayer(live);
                new LovePlusLoverStatisticsState(live).InitializeNewSave();
                new LovePlusPlayerAbilityState(live).InitializeOriginalDefaults();
                var girl = (int)route["girl"];
                var variant = (int)((token >> 16) & 255);
                var type = Enumerable.Range(0, 4).First(value =>
                    LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, value) &&
                    LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)girl, value) == variant);
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                progression.Relationship((uint)girl).SetCharacterType(type);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                // Explicit original owner input for branch coverage; not a natural-play fixture.
                progression.LoverMode.ApplyClockFeeling(feeling);
                //Explicit player input for this component fixture. The actual
                //BGParam resolver consumes it, rather than guessing a raw ID.
                progression.OpeningProfile.SetRoomStyle(0);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(live);
                var transaction = new LovePlusLoverQuizTransaction(live, progression.LoverMode);
                var scriptClock = new DateTime(2012, 4, 9);
                var background = new ResolvedQuizBackground(backgroundDocument, progression, transaction.Lover, scriptClock);
                var commands = LovePlusNativeCommands.CreateDefault(presentation, background: background,
                    sceneDataCatalog: loaded.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Quiz fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(transaction.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, presentation), loaded.Scripts) { RejectGenericPortableCommands = strict };
                LovePlusLoverQuizContext.ConfigureStandalone(commands, runtime, transaction.Lover,
                    new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate,
                        lover: transaction.Lover, nativeDateContextPresent: false));
                ulong inputClock = 0;
                using var activity = new LovePlusLoverQuizActivity(commands, runtime, transaction.Lover,
                    LovePlusLoverDayState.CreateFreshClock(scriptClock),
                    value => value.CompleteInitialLoad(value.PendingTicket),
                    value => value.CompleteFoodsetPresentation(value.PendingTicket), () => inputClock,
                    setTextSlot: (slot, text) => { });
                ConfigurePhotographyFixture(commands, activity);
                activity.FoodManager.TemporaryRequested += () =>
                    activity.FoodManager.CompleteTemporaryPresentation(activity.FoodManager.PendingTicket);
                var trace = new Queue<string>();
                runtime.NativeCommandStarted += context =>
                {
                    trace.Enqueue(runtime.CurrentScenarioObject.route.dispatch_route_high.ToString("x8") + ":" +
                        runtime.CurrentScenarioObject.route.dispatch_route_low.ToString("x8") + "@" + runtime.CurrentBlockLabel + " " +
                        context.Operation.function_id + "(" + string.Join(",", context.Arguments) + ")");
                    while (trace.Count > 30) trace.Dequeue();
                };
                var status = runtime.Start(loaded.ScenarioObject, 0);
                var answers = 0;
                for (var i = 0; status == ScenarioRuntimeStatus.Suspended && i < 10000; i++)
                {
                    var ticket = runtime.PendingTicket;
                    inputClock += 100000000;
                    if (!ReferenceEquals(ticket, activity.Costume.PendingTicket)) activity.Costume.Advance();
                    uint choice = 1;
                    if (ticket.Label == "quizShow")
                    {
                        answers++;
                        var index = LovePlusLoverQuizRuntime.Session(runtime).CorrectChoiceIndex;
                        choice = correct ? (uint)index + 1 : (uint)((index + 1) % (int)ticket.Payload) + 1;
                    }
                    if (ReferenceEquals(ticket, activity.Costume.PendingTicket))
                    {
                        for (var frame = 0; frame < 300 && ReferenceEquals(ticket, activity.Costume.PendingTicket); frame++)
                        { inputClock += 100000000; activity.Costume.Advance(); }
                        Require(activity.Costume.PendingTicket == null, "Costume timer did not reach its actual reaction.");
                        choice = activity.Costume.ResumeValue;
                    }
                    if (ReferenceEquals(ticket, activity.FoodInput.PendingTicket))
                    {
                        for (var frame = 0; frame < 300 && ReferenceEquals(ticket, activity.FoodInput.PendingTicket); frame++)
                        { inputClock += 100000000; activity.FoodInput.AdvanceTouch(false, false, 0, 0); }
                        Require(activity.FoodInput.PendingTicket == null, "Quiz food input did not reach its actual deadline.");
                        choice = activity.FoodInput.ResumeValue;
                    }
                    status = runtime.Resume(ticket, choice);
                }
                Require(status == ScenarioRuntimeStatus.Completed, "Original quiz failed " + token.ToString("x16") + ": " + runtime.Error + "\n" + string.Join("\n", trace));
                Require(answers >= 3, "Original quiz did not reach three questions.");
                Require(new LovePlusLoverStatisticsState(live).TryRead(203, 0, out var before) && before == 0, "Uncommitted quiz changed live state.");
                transaction.Commit(runtime);
                var stats = new LovePlusLoverStatisticsState(live);
                Require(stats.TryRead(203, 0, out var count) && count == 1, "Original quiz count not committed.");
                var resultFlag = live.ReadBitFlag(0x04000000) != 0;
                if (resultFlag) scenesWithResultFlag++;
                Require(stats.TryRead(204, 0, out var success) && success == (resultFlag ? 1u : 0u), "Original quiz success flag not committed: token=" + route["token"] + " policy=" + correct + " answers=" + answers + " count=" + success + " flag=" + live.ReadBitFlag(0x04000000) + " result=" + runtime.ReturnValue + " quizCorrect=" + LovePlusLoverQuizRuntime.Session(runtime).Correct + " attempts=" + LovePlusLoverQuizRuntime.Session(runtime).Attempts);
            }
            var routeCount = studyParents ? 108 : 36;
            Require(scenesWithResultFlag > 0 && scenesWithResultFlag < routeCount,
                "Quiz fixture did not exercise both original scene-result flag branches.");
            Debug.Log("LOVEPLUS_LOVER_QUIZ_OK: 216 ARM selections, " + routeCount + " original scripts, result flags=" + scenesWithResultFlag);
        }

        private static void VerifyProcessWait(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/quiz_kvs_native.json")));
            foreach (var row in proof["rows"])
            {
                var game = new ScenarioGameState(); var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                var process = new LovePlusLoverScriptProcessState(0);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(game, commands) { LoverScriptProcess = process };
                using var activity = new LovePlusLoverQuizActivity(commands, vm, progression.LoverMode,
                    LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 10, 30)),
                    value => value.CompleteInitialLoad(value.PendingTicket), _ => { }, () => 0);
                //The ARM oracle supplies an existing Process+18c table. Its
                //metadata word is42, selector is0/dirty1, and empty key0 is
                //clean. Food/Input constructors have independent registration
                //rules and do not establish those explicit memory inputs.
                var kvs = process.Kvs;
                foreach (var key in kvs.Keys.ToArray()) kvs.Remove(key);
                if ((bool)row["present"])
                {
                    kvs.Register(LovePlusFoodDrawCommands.EatableFieldHash);
                    kvs.Publish(LovePlusFoodDrawCommands.EatableFieldHash, 42);
                    if ((int)row["dirty"] != 0) kvs.Register(LovePlusFoodDrawCommands.EatableFieldHash);
                }
                kvs.Register(LovePlusProcessKvs.WaitSelectorHash);
                kvs.Publish(0, 0);
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot());
                uint result = 0;
                try { result = LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(562, row["arguments"].Values<uint>().ToArray())); }
                catch (InvalidOperationException) { Require(vm.Status == ScenarioRuntimeStatus.Suspended && vm.Error == null, "KVS wait faulted."); }
                Require((vm.Status == ScenarioRuntimeStatus.Completed) == ((int)row["complete"] != 0), "Original562 dirty-bit completion differs.");
                Require(kvs.Read(LovePlusProcessKvs.WaitSelectorHash) == (uint)row["selector"] &&
                    kvs.TryReadPending(LovePlusProcessKvs.WaitSelectorHash, out var selectorDirty) &&
                    selectorDirty == ((int)row["selector_dirty"] != 0) &&
                    kvs.Read(LovePlusFoodDrawCommands.EatableFieldHash) == (uint)row["value"],
                    "Original562 selector publication or explicit metadata input differs.");
                if (vm.Status == ScenarioRuntimeStatus.Suspended)
                {
                    var ticket = vm.PendingTicket;
                    Require(!activity.AdvanceKvs(), "Dirty metadata completed before its actual publication.");
                    //Complete the same Process's registered word through the
                    //actual6d5fb8 adapter. A second VM cannot impersonate this
                    //activity's571 sender; formal routes test that producer.
                    kvs.Publish(LovePlusFoodDrawCommands.EatableFieldHash, 0);
                    Require(activity.AdvanceKvs() && vm.Resume(ticket, activity.KvsResumeValue) == ScenarioRuntimeStatus.Completed,
                        "Actual zero-valued metadata did not resume its dirty-bit wait.");
                    result = vm.ReturnValue;
                }
                Require(result == (uint)row["result"] && before == Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot()),
                    "KVS wait wrote a persistent compatibility key or changed its arity.");
            }
            foreach (var row in proof["input_operations"])
            {
                var key = (uint)row["key"];
                using var input = new LovePlusFoodInputSession(() => 0, existingProcessKeys: (bool)row["present"]
                    ? new Dictionary<uint, uint> { [key] = 42 } : null);
                input.Execute(533, Array.Empty<uint>());
                var constructorPublishes = key == LovePlusFoodInputSession.Ready || key == LovePlusFoodInputSession.HandTool;
                Require(input.TryReadProcessPending(key, out var pending) && pending == !constructorPublishes,
                    "Food input did not preserve the original KVS registration/publication order.");
                Require(input.Read(key) == (constructorPublishes ? key == LovePlusFoodInputSession.HandTool ? 1u : 0u
                    : (uint)row["registered_value"]), "Food input registration replaced its existing value.");
                input.Notify(key, 0);
                Require(input.TryReadProcessPending(key, out pending) && !pending && input.Read(key) == 0,
                    "Food input treated an actual zero publication as still pending.");
                input.Execute(535, Array.Empty<uint>());
                Require(!input.TryReadProcessPending(key, out _), "Disposed input KVS key remained registered.");
            }
            {
                var game = new ScenarioGameState(); var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(game, commands);
                using var activity = new LovePlusLoverQuizActivity(commands, vm, progression.LoverMode,
                    LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 10, 30)), _ => { }, _ => { }, () => 0);
                activity.FoodInput.Execute(533, Array.Empty<uint>());
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(562, LovePlusFoodInputSession.Ready)) == 1,
                    "Published input Ready=0 blocked a dirty-bit wait.");
                try { LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(562, LovePlusFoodInputSession.HerResult)); }
                catch (InvalidOperationException) { Require(vm.Status == ScenarioRuntimeStatus.Suspended && vm.Error == null, "Input KVS wait faulted."); }
                var ticket = vm.PendingTicket;
                Require(ticket != null && !activity.AdvanceKvs(), "Input KVS completed before its notification.");
                activity.FoodInput.Notify(LovePlusFoodInputSession.HerResult, 0);
                Require(activity.AdvanceKvs() && vm.Resume(ticket, activity.KvsResumeValue) == ScenarioRuntimeStatus.Completed,
                    "Input KVS zero-valued notification did not resume the actual562 ticket.");
            }
            Debug.Log("LOVEPLUS_QUIZ_KVS_OK original=" + proof["rows"].Count() + " input_operations=" + proof["input_operations"].Count());
        }

        private static void VerifyTransactionOwners()
        {
            var game = new ScenarioGameState(); new LovePlusLoverStatisticsState(game).InitializeNewSave();
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var live = progression.LoverMode;
            ScenarioRuntime Completed(LovePlusLoverQuizTransaction value)
            {
                var commands = new NativeCommandRegistry(); commands.Register(1, _ => ScenarioCommandResult.Completed());
                var vm = new ScenarioRuntime(value.State, commands); LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1)); return vm;
            }
            var before = Newtonsoft.Json.JsonConvert.SerializeObject(live.CaptureSnapshot());
            var transaction = new LovePlusLoverQuizTransaction(game, live);
            transaction.Lover.ApplyDateFeelingDelta(5); transaction.Lover.AddFriendshipDelta(7);
            transaction.Lover.Appearance.EnsureInitializedForFashion(0, (uint)transaction.Lover.CharacterType.Value);
            Require(Newtonsoft.Json.JsonConvert.SerializeObject(live.CaptureSnapshot()) == before, "Quiz clone changed live owners before END.");
            var vm = Completed(transaction); transaction.Commit(vm);
            Require(Newtonsoft.Json.JsonConvert.SerializeObject(live.CaptureSnapshot()) ==
                Newtonsoft.Json.JsonConvert.SerializeObject(transaction.Lover.CaptureSnapshot()), "Quiz did not publish its exact allowed relationship result.");
            var saved = live.Appearance.hair_210; transaction.Lover.Appearance.hair_210 = 51;
            Require(live.Appearance.hair_210 == saved, "Committed Quiz appearance aliases its completed transaction.");
            var after = Newtonsoft.Json.JsonConvert.SerializeObject(live.CaptureSnapshot()); var rejected = false;
            try { transaction.Commit(vm); } catch (InvalidOperationException) { rejected = true; }
            Require(rejected && Newtonsoft.Json.JsonConvert.SerializeObject(live.CaptureSnapshot()) == after, "Quiz END committed twice.");
            var invalid = new LovePlusLoverQuizTransaction(game, live); invalid.Lover.AddInteractionCounter(0, 1);
            invalid.State.WriteNativeValue(0x12345678, 3); rejected = false; vm = Completed(invalid);
            var stateBefore = Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot());
            try { invalid.Commit(vm); } catch (InvalidOperationException) { rejected = true; }
            Require(rejected && Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot()) == stateBefore &&
                Newtonsoft.Json.JsonConvert.SerializeObject(live.CaptureSnapshot()) == after, "Unrelated Quiz owner leaked through a rejected END.");
            Debug.Log("LOVEPLUS_QUIZ_TRANSACTION_OWNERS_OK");
        }

        private static void VerifyRelationshipDispatch(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/quiz_relationship_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                var p = new LovePlusProgressionState(); var girl = (int)row["girl"];
                p.LoverMode.CompleteConfession(girl, p.Relationship((uint)girl), p.Calendar.OriginalDate);
                var saved = p.LoverMode.CaptureSnapshot(); saved.shared.character_type = (int)row["character"];
                saved.feeling = 128; saved.feeling_previous = 77; saved.friendship = 99245; saved.friendship_previous = 17;
                var lover = LovePlusLoverModeState.FromSnapshot(saved);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = new LovePlusLoverScriptProcessState((byte)row["replay"]) };
                LovePlusLoverQuizContext.ConfigureStandalone(commands, vm, lover,
                    new LovePlusFriendSpotVisitContext(p.Calendar.OriginalDate, lover: lover, nativeDateContextPresent: false));
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) ==
                    (uint)row["result"] && lover.Feeling == (int)row["feeling"][0] && lover.PreviousFeeling == (int)row["feeling"][1] &&
                    lover.Friendship == (int)row["friendship"][0] && lover.PreviousFriendship == (int)row["friendship"][1],
                    "Original absent-Date quiz relationship dispatch differs: " + row);
            }
            Debug.Log("LOVEPLUS_QUIZ_RELATIONSHIP_OK original=" + proof["rows"].Count());
        }

        private static void VerifySharedBindingScope()
        {
            foreach (var datePresent in new bool?[] { null, false, true })
            {
                var game = new ScenarioGameState(); var p = new LovePlusProgressionState();
                p.LoverMode.CompleteConfession(0, p.Relationship(0), p.Calendar.OriginalDate);
                var registry = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(game, registry);
                var preserved = new Dictionary<uint, object>();
                foreach (var id in new uint[] {83,84,85,86,87,89,141})
                {
                    registry.Register(id, c => ScenarioCommandResult.Completed(id), replace: true);
                    registry.TryGetHandler(id, out var handler); preserved.Add(id, handler);
                }
                var visit = new LovePlusFriendSpotVisitContext(p.Calendar.OriginalDate,
                    lover: p.LoverMode, nativeDateContextPresent: datePresent);
                LovePlusLoverQuizContext.Configure(registry, vm, p.LoverMode, visit);
                foreach (var pair in preserved)
                    Require(registry.TryGetHandler(pair.Key, out var handler) && ReferenceEquals(handler, pair.Value),
                        "Shared quiz getters replaced another telephone/invitation/Skip writer.");
                if (datePresent == false) continue;
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot());
                var rejected = false;
                try { LovePlusLoverQuizContext.ConfigureStandalone(registry, vm, p.LoverMode, visit); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected && before == Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot()),
                    "Standalone Quiz accepted an unknown/present Date or changed state before rejection.");
            }
            Debug.Log("LOVEPLUS_QUIZ_SHARED_BINDING_SCOPE_OK contexts=3");
        }

        private static void VerifyScheduledBindingScope(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/quiz_relationship_native.json")));
            var count = 0;
            foreach (var row in proof["rows"].Where(value => (int)value["replay"] == 0 &&
                LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)value["girl"], (int)value["character"])))
            {
                var state = new ScenarioGameState(); var p = new LovePlusProgressionState();
                var girl = (int)row["girl"];
                p.Relationship((uint)girl).SetCharacterType((int)row["character"]);
                p.LoverMode.CompleteConfession(girl, p.Relationship((uint)girl), p.Calendar.OriginalDate);
                var document = LovePlusSaveCodec.Capture(p, state, 1, DateTimeOffset.UnixEpoch);
                var saved = document.progression.lover_mode;
                saved.feeling = 128; saved.feeling_previous = 77; saved.friendship = 99245; saved.friendship_previous = 17;
                var restored = LovePlusSaveCodec.Restore(document); p = restored.Progression; state = restored.ScenarioState;
                var clock = new DateTime(2026, 10, 30, 9, 0, 0);
                using var owner = new LovePlusLoverScheduledSkinshipSession(state, p, p.PlayerActive, clock,
                    new LovePlusLoverCalendar(new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14), clock.Date, girl),
                    () => 56, () => 0, _ => true);
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands);
                owner.Bind(commands, vm);
                commands.TryGetHandler(263, out var kissQuery); commands.TryGetHandler(279, out var eventKind);
                LovePlusLoverQuizContext.ConfigureScheduled(commands, vm, p.LoverMode,
                    new LovePlusFriendSpotVisitContext(p.Calendar.OriginalDate, lover: p.LoverMode, nativeDateContextPresent: false));
                Require(commands.TryGetHandler(263, out var sameQuery) && ReferenceEquals(kissQuery, sameQuery) &&
                    commands.TryGetHandler(279, out var sameKind) && ReferenceEquals(eventKind, sameKind) &&
                    ReferenceEquals(vm.LoverScriptProcess, owner.Process) && ReferenceEquals(vm.LoverSkinshipHost, owner.Host),
                    "Study quiz replaced its actual scheduled KissProcess bindings.");
                owner.GuardSceneCommands(commands, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 141, 355);
                var lover = p.LoverMode;
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) ==
                    (uint)row["result"] && lover.Feeling == (int)row["feeling"][0] && lover.PreviousFeeling == (int)row["feeling"][1] &&
                    lover.Friendship == (int)row["friendship"][0] && lover.PreviousFriendship == (int)row["friendship"][1],
                    "Original scheduled non-Date relationship dispatch differs: " + row);
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(263, (uint)girl)) == 1,
                    "Study activity hid its actual interaction owner.");
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(279, 23));
                Require(owner.Control.KissEventKind == 23, "Study activity replaced native279 with absent-owner no-op.");
                owner.Dispose();
                var rejected = false;
                try { LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(87, 1, (uint)girl)); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected && vm.Error is ObjectDisposedException, "Disposed study relationship callback remained executable.");
                count++;
            }
            Require(count > 0, "Scheduled study binding checked no original cases.");
            var noRoom = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_study_entry_native.json")));
            foreach (var row in noRoom["kiss_presence"].Where(value => (bool)value["process"]))
            {
                var state = new ScenarioGameState(); var p = new LovePlusProgressionState();
                p.LoverMode.CompleteConfession(0, p.Relationship(0), p.Calendar.OriginalDate);
                var control = (bool)row["interaction"] ? new LovePlusLoverSkinshipControlOwner(p.LoverMode, null, _ => { }) : null;
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"], control);
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
                process.Configure(commands);
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(263, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "263 read a generic cached permission instead of its actual interaction owner/arity.");
            }
            foreach (var row in noRoom["absent_girlsroom"])
            {
                var state = new ScenarioGameState(); var p = new LovePlusProgressionState();
                p.LoverMode.CompleteConfession(0, p.Relationship(0), p.Calendar.OriginalDate);
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands)
                    { LoverScriptProcess = (bool)row["process"] ? new LovePlusLoverScriptProcessState() : null };
                using var activity = new LovePlusLoverQuizActivity(commands, vm, p.LoverMode,
                    LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 10, 30)), _ => { }, _ => { }, () => 0);
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot());
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) ==
                    (uint)row["result"] && before == Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Absent GirlsRoom guessed costume ownership or wrote a kissed record.");
            }
            Debug.Log("LOVEPLUS_QUIZ_SCHEDULED_BINDING_SCOPE_OK original=" + count);
        }

        //Logical host boundary only: no image is captured or claimed rendered.
        internal static void ConfigurePhotographyFixture(NativeCommandRegistry commands, LovePlusLoverQuizActivity activity)
        {
            activity.Photography.Configure(commands, _ => { }, owner => owner.MarkPresentationReady(),
                owner => { owner.Finish(); return ScenarioCommandResult.Completed(owner.ResumeValue); }, () => { },
                owner => { owner.MarkPresentationReady(); return ScenarioCommandResult.Completed(owner.ResumeValue); }, () => { });
        }

        private static void VerifyInitializeDispatch(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/quiz_initialize_native.json")));
            var clock = new DateTime(2026, 10, 30, 9, 37, 22, 345);
            foreach (var row in proof["rows"].Where(value => (bool)value["process"]))
            {
                var state = new ScenarioGameState(); var statistics = new LovePlusLoverStatisticsState(state); statistics.InitializeNewSave();
                state.WriteNativeValue(LovePlusLoverStatisticsState.QuizCountKey, 7);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                Require(registry.GetImplementationStatus(783) == NativeCommandImplementationStatus.Verified, "783 still uses a generic portable handler.");
                var vm = new ScenarioRuntime(state, registry) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = new LovePlusLoverScriptProcessState((byte)row["replay"]) };
                //Match the original initialization probe's NULL Process+98.
                LovePlusQuizCommands.Bind(vm, new LovePlusQuizCommands.Inputs { StartHistory = () => null });
                vm.BindScriptClock(clock);
                var session = LovePlusLoverQuizRuntime.Session(vm); session.Initialize(55); session.Retry(); session.Retry();
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(session);
                var keys = state.SnapshotNativeValues().Keys.OrderBy(value => value).ToArray();
                var arguments = row["arguments"].Values<uint>().ToArray();
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(783, arguments)) == (uint)row["result"], "Original783 arity changed.");
                if (arguments.Length == 0) Require(before == Newtonsoft.Json.JsonConvert.SerializeObject(session), "Empty783 reset the quiz.");
                else Require(session.Girl == (uint)row["girl"] && session.Attempts == (uint)row["attempts"] &&
                    session.Answered == (uint)row["answered"] && session.Correct == (uint)row["correct"], "Original783 QuizProcess initialization differs.");
                Require(statistics.TryRead(203, 0, out var count) && count == (uint)row["count"] &&
                    statistics.TryReadQuizPreviousCount(out var previous) && previous == (uint)row["previous_count"], "Original783 current/previous count differs.");
                Require(statistics.TryReadLastQuizClock(out var saved), "Original quiz clock is unavailable.");
                var words = new uint[] { saved.year, (uint)(saved.month | saved.day << 8 | saved.weekday << 16 | saved.hour << 24),
                    (uint)(saved.minute | saved.second << 8 | saved.millisecond << 16) };
                Require(words.SequenceEqual(row["clock"].Values<uint>()) &&
                    keys.SequenceEqual(state.SnapshotNativeValues().Keys.OrderBy(value => value)), "783 changed its original clock or wrote generic cache keys.");
            }
            {
                var state = new ScenarioGameState(); new LovePlusLoverStatisticsState(state).InitializeNewSave();
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot());
                var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
                    { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState(0) };
                try { LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(783, 0)); } catch (InvalidOperationException) { }
                Require(vm.Status == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException &&
                    before == Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()), "Unbound clock partially initialized the quiz.");
            }
            Debug.Log("LOVEPLUS_QUIZ_INITIALIZE_OK original=9 missing_clock=1");
        }

        internal static LovePlusContentScanResult ScanOriginalContent(string root)
        {
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            return LovePlusExternalContentScanner.Scan(string.IsNullOrWhiteSpace(configured) ?
                Path.Combine(root, "build/LovePlusContent/v1") : Path.GetFullPath(configured));
        }

        private static void VerifySubjectMenus(string root)
        {
            var scan = ScanOriginalContent(root);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            foreach (var token in new[] { 0x1400810015000000ul, 0x0b00810015000000ul, 0x0100810015000000ul })
            {
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                var binding = loaded.Presentations.RequirePresentationBinding(loaded.ScenarioObject);
                var menu = Enumerable.Range(1, 6).Select(binding.RequireChoiceRecord).ToArray();
                Require(LovePlusLoverQuizMenu.IsRelationshipSubjectMenu(menu), "Relationship menu was not recognized.");
                menu = Enumerable.Range(0, 6).Select(binding.RequireChoiceRecord).ToArray();
                Require(!LovePlusLoverQuizMenu.IsRelationshipSubjectMenu(menu), "Static random/subject menu was disabled.");
            }
        }

        private static void RunGalleryQuiz(Presentation presentation)
        {
            var state = new ScenarioGameState();
            var statistics = new LovePlusLoverStatisticsState(state);
            statistics.InitializeNewSave();
            state.WriteBitFlag(0x04000000, 1);
            var commands = LovePlusNativeCommands.CreateDefault(presentation);
            LovePlusEventGalleryReplayContext.ConfigureCommands(commands, new LovePlusEventGalleryEntry { heroine = 2 });
            var runtime = new ScenarioRuntime(state, commands)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(2) };
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            var answer = new ScenarioExpression { kind = "slot_read", domain = "argument", slot = 0, source_offset = 35 };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 40 };
            var script = new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[]
                    {
                        Call(783, 10, new ScenarioExpression { kind = "constant", value = 2 }),
                        Call(787, 20, new ScenarioExpression { kind = "constant", value = 9 }),
                        Call(784, 30),
                        new ScenarioOperation { op = "slot_snapshot", domain = "argument", slot = 0, source_offsets = new[] { 35 } },
                        Call(785, 40, answer)
                    },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
            Require(runtime.Start(script) == ScenarioRuntimeStatus.Suspended, "Gallery quiz did not display its actual question.");
            var session = LovePlusLoverQuizRuntime.Session(runtime);
            Require(session.Girl == 2 && session.Attempts == 1 && !string.IsNullOrEmpty(presentation.Line.Text),
                "Gallery783 did not initialize its original quiz process.");
            Require(runtime.Resume(runtime.PendingTicket, (uint)session.CorrectChoiceIndex + 1) == ScenarioRuntimeStatus.Completed &&
                runtime.ReturnValue == 0 && session.Answered == 1, "Gallery quiz could not receive a correct click: " + runtime.Error);
            Require(statistics.TryRead(203, 0, out var count) && count == 0 &&
                statistics.TryRead(204, 0, out var success) && success == 0, "Gallery quiz wrote live activity statistics.");
        }

        private static ScenarioOperation Call(uint id, int offset, params ScenarioExpression[] values) => new ScenarioOperation
        {
            op = "call_native", function_id = id, argument_count = values.Length,
            source_offsets = new[] { offset, offset + 1 },
            arguments = values.Select((value, index) => new ScenarioArgument { push_index = index, value = value }).ToArray()
        };

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }

        private sealed class ResolvedQuizBackground : IScenarioBackgroundSink, IScenarioBackgroundIdentitySource,
            IScenarioOriginalBackgroundIdentitySource, IScenarioBackgroundSituationSource
        {
            private readonly LovePlusBackgroundDocument document;
            private readonly LovePlusBackgroundRuntimeState state;
            private readonly uint context;
            public int CurrentRawBackground { get; private set; } = -1;
            public int CurrentBackgroundOverride { get; private set; } = -1;
            public int CurrentSituationBackground => CurrentRawBackground;
            public int CurrentScriptBackground { get; private set; } = -1;

            public ResolvedQuizBackground(LovePlusBackgroundDocument document, LovePlusProgressionState progression,
                LovePlusLoverModeState lover, DateTime clock)
            {
                this.document = document;
                var variants = Enumerable.Range(0, 3).Select(girl => LovePlusLoverQuizContext.BackgroundVariant(girl,
                    girl == lover.GirlId ? lover.CharacterType.Value : progression.Relationship((uint)girl).CharacterType)).ToArray();
                state = new LovePlusBackgroundRuntimeState(progression.OpeningProfile.RoomStyle, variants[0], variants[1], variants[2]);
                var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(clock.Month);
                var time = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(season, clock.Hour);
                context = (1u << season) | (0x10u << time);
            }

            public void SetBackground(uint selector, uint option0, uint option1)
            {
                if (selector == uint.MaxValue || selector == ushort.MaxValue)
                { CurrentRawBackground = -1; CurrentBackgroundOverride = -1; CurrentScriptBackground = -1; return; }
                if (!document.TryResolve(selector, option0, option1, context, state, out var resolved))
                    throw new InvalidOperationException("Quiz fixture has no original background resolution for " + selector);
                CurrentRawBackground = unchecked((short)resolved.Resource.background_id);
                CurrentBackgroundOverride = LovePlusReviewedStateQueryCommands.RawBackgroundOverride(
                    resolved.RequestedSelector, resolved.Resource.background_id);
                CurrentScriptBackground = LovePlusFriendSpotVisitCommands.CurrentBackground(
                    resolved.RequestedSelector, resolved.Resource.background_id);
            }
        }

        private sealed class Presentation : IScenarioPresentationSink, IScenarioMotionQueuePresentationSink, IScenarioFacePresentationSink
        {
            private readonly LovePlusMotionPlaybackQueue motions = new LovePlusMotionPlaybackQueue();
            private readonly LovePlusNativeFaceCommandState faces = new LovePlusNativeFaceCommandState();
            public void EnqueueMotionCommand(uint selector, IReadOnlyList<uint> arguments) => motions.Request(selector, arguments, true, true);
            public void SetFaceCommand(LovePlusFaceCommand command) => faces.Request(command, true, false);
            public SceneDialogueLine Line;
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) => motions.Request(value, null, queued);
            public void SetFace(uint value, bool queued) => SetFaceCommand(new LovePlusFaceCommand(value, queued));
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { Line = line; }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
