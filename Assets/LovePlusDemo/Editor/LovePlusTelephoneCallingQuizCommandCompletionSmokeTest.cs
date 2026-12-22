using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTelephoneCallingQuizCommandCompletionSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;

        public static void RunCallingCoordinateFromCommandLine()
        {
            checks = 0;
            for (var girl = 0; girl < 3; girl++) VerifyCallingDateCoordinateContexts(girl);
            Debug.Log("LOVEPLUS_CALLING_DATE_COORDINATE_OK girls=3 checks=" + checks +
                " contexts=2,0,1,23,17 transaction-isolated");
        }

        public static void RunHostsFromCommandLine() => Debug.Log(RunHostChecks(
            Path.GetFullPath(Path.Combine(Application.dataPath, ".."))));

        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Debug.Log(TelephoneQueryCommandSmokeTest.RunChecks());
            Debug.Log(TelephoneMailPulseCommandSmokeTest.RunChecks());
            SkipMailTelephoneOwnerSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_CALLING_DATE_COMMANDS_OK checks=" + CallingDateCommandCompletionSmokeTest.RunChecks(root));
            Debug.Log(QuizCommandCompletionSmokeTest.RunChecks());
            Debug.Log(RunHostChecks(root));
            RunRegressionsFromCommandLine();
            LoverQuizSmokeTest.RunAnswerWaitFromCommandLine();
            LoverQuizSmokeTest.RunInitializeFromCommandLine();
            Debug.Log("LOVEPLUS_TELEPHONE_CALLING_QUIZ_COMMAND_COMPLETION_OK commands=18; actual owners/transactions/text/FIFO/ABI/telephone-calling-replay regressions; device=0; full-study-UI is separate");
        }

        public static void RunRegressionsFromCommandLine()
        {
            LoverTelephoneSmokeTest.RunFromCommandLine();
            LoverInvitationSmokeTest.RunFromCommandLine();
            LoverCallingDateSmokeTest.RunFromCommandLine();
            LoverCallingDatePublicationSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.RunFromCommandLine();
        }

        public static string RunHostChecks(string root)
        {
            checks = 0;
            VerifyStartHistory(root);
            VerifyFriendSubjectOwner();
            for (var girl = 0; girl < 3; girl++)
            {
                VerifyTelephoneParameterPublication(girl, true);
                VerifyTelephoneParameterPublication(girl, false);
                VerifyCallingDateCoordinateContexts(girl);
            }
            return "LOVEPLUS_TELEPHONE_CALLING_QUIZ_HOSTS_OK checks=" + checks +
                " original144 FIFO/NewSave/legacy-unknown/actual Bootstrap Friend text/phone89-87-110-119/publication/cancel/calling43-contexts";
        }

        private static void VerifyCallingDateCoordinateContexts(int girl)
        {
            var holder = new GameObject("CallingDate coordinate contexts"); holder.SetActive(false);
            var folder = Path.Combine(Path.GetTempPath(), "calling-coordinate-" + Guid.NewGuid().ToString("N"));
            try
            {
                var fashionAsset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_fashion_v1")
                    ?? throw new InvalidOperationException("Missing staged unity_fashion_v1.");
                var fashion = holder.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(LovePlusFashionDocument.FromJson(fashionAsset.text));

                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                Set(host, "scenarioDriver", driver);
                Set(host, "fashionPresentation", fashion);
                Set(host, "scenarioPresentation", holder.AddComponent<UnityScenarioPresentationSink>());
                Set(host, "dialogueTextResolver", new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()));

                var now = new DateTime(2026, 12, 22, 11, 35, 0);
                var live = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder), localNowProvider: () => now);
                live.StartNewGame();
                live.StoryMode.BeginOpening(); live.StoryMode.CompleteOpening();
                live.Progression.FriendMode.Complete(girl);
                live.Progression.LoverMode.CompleteConfession(girl, live.Progression.Relationship((uint)girl), live.Progression.Calendar.OriginalDate);
                live.StoryMode.CompleteFriendMode();
                var story = new LovePlusStoryModeSession(live.Progression, live.ScenarioState, live.StoryMode, LovePlusStoryModeDemoContent.Create())
                    { CurrentNativeTime = () => now };
                story.InitializeLoverHome(observedTime: now, enterHome: false);
                live.Progression.LoverMode.Appointments.BeginDraft(2, initiatedByGirl: true);
                live.Progression.LoverMode.Appointments.SelectDate(now.Date.AddDays(-1)); // Midnight immediate meeting sentinel
                live.Progression.LoverMode.Appointments.SelectSpot(12);
                live.Progression.LoverMode.Appointments.CommitDraft(false);

                Set(host, "persistentSession", live);
                Set(host, "storyModeSession", story);

                var baseline = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, live.Revision, storyMode: live.StoryMode);
                var liveAppearanceBefore = JsonConvert.SerializeObject(live.Progression.LoverMode.Appearance);
                var transaction = LovePlusSaveCodec.Restore(baseline);
                using var session = new LovePlusLoverCallingDateSession(transaction.ScenarioState, transaction.Progression, now);
                session.ConfigureConditions(transaction.StoryMode.Profile, transaction.StoryMode.LoverCurrentDay);
                using var freeTime = new LovePlusLoverFreeTimeSession((_, __) => { }, _ => { });

                var registry = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                driver.Initialize(session.State, registry);
                var runtime = driver.Runtime;
                var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                mode.SetValue(host, Enum.Parse(mode.FieldType, "CallingDate"));
                Set(host, "callingDateSession", session);
                Set(host, "callingDateFreeTime", freeTime);
                Set(host, "activeScenarioState", session.State);
                Invoke(host, "ConfigureCallingDateRuntime", registry);

                // Spot 12 in a940 invokes native 43 with context 2 (private casual outfit), while t940/k940 use 0/1.
                foreach (var kind in new uint[] { 2, 0, 1, 23, 17 })
                {
                    Need(Execute(runtime, Call(43, kind, (uint)girl)) == 2,
                        "Calling-date native 43 did not complete 2-argument call for context " + kind);
                    var state = fashion.CaptureState((uint)girl);
                    Need(state.HasCloth && state.CoordinateContext == kind,
                        $"Calling-date native 43 did not publish clothing for girl={girl} context={kind}.");
                }
                Need(JsonConvert.SerializeObject(live.Progression.LoverMode.Appearance) == liveAppearanceBefore,
                    "Calling-date native 43 mutated live Lover appearance before return publication.");
                Invoke(host, "StopCallingDateSession");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static void VerifyStartHistory(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/quiz_start_history_native.json")));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Quiz history source identity differs.");
            ScenarioGameState state = null;
            LovePlusLoverQuizHistory history = null;
            foreach (var row in proof["rows"])
            {
                if ((int)row["turn"] == 0)
                {
                    state = new ScenarioGameState(); history = new LovePlusLoverQuizHistory(state);
                    history.InitializeNewSave();
                }
                var raw = row["clock"].Values<uint>().ToArray();
                if ((int)row["replay"] == 0 && (bool)row["history_present"])
                    history.Append(new LovePlusLoverDateStageRules.Clock
                    {
                        year = raw[0], month = (byte)raw[1], day = (byte)raw[2], weekday = (byte)raw[3],
                        hour = (byte)raw[4], minute = (byte)raw[5], second = (byte)raw[6], millisecond = (ushort)raw[7]
                    });
                for (var index = 0; index < LovePlusLoverQuizHistory.Capacity; index++)
                {
                    Need(history.TryRead(index, out var value), "New native Quiz FIFO lost a known clock.");
                    Need(new uint[] { value.year, value.month, value.day, value.weekday, value.hour, value.minute,
                        value.second, value.millisecond }.SequenceEqual(row["records"][index].Values<uint>()),
                        "Original study-start FIFO differs; same-day writes must not deduplicate.");
                }
                var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                    JsonConvert.SerializeObject(state.CaptureSnapshot())));
                Need(new LovePlusLoverQuizHistory(restored).KnownMask == history.KnownMask,
                    "Quiz FIFO observations did not persist in native-value storage.");
            }
            var old = new LovePlusLoverQuizHistory(new ScenarioGameState());
            Need(old.KnownMask == 0, "An old missing Quiz history became an empty native queue.");
            old.Append(new DateTime(2026, 11, 18, 12, 15, 30));
            Need(old.KnownMask == 1 && old.TryRead(0, out _) && !old.TryRead(1, out _),
                "Writing a current Quiz clock fabricated unknown old entries.");
            var temporary = Path.Combine(Path.GetTempPath(), "quiz-history-new-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                var fresh = new LovePlusPersistentSession(new LovePlusJsonSaveStore(temporary));
                Need(new LovePlusLoverQuizHistory(fresh.ScenarioState).IsFullyKnown,
                    "Actual new-game initialization omitted native study-start history.");
            }
            finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
        }

        private static void VerifyFriendSubjectOwner()
        {
            var holder = new GameObject("Friend exam command owner"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                Set(host, "scenarioPresentation", holder.AddComponent<UnityScenarioPresentationSink>());
                var state = new ScenarioGameState();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                var registry = LovePlusNativeCommands.CreateDefault(null);
                driver.Initialize(state, registry);
                var runtime = driver.Runtime;
                runtime.BindScriptClock(new DateTime(2026, 11, 18, 10, 0, 0));
                //Formal Friend p971 has a real Process without a Lover adapter.
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs { Replay = 0 });
                Set(host, "scenarioDriver", driver); Set(host, "activeScenarioState", state);
                Invoke(host, "ConfigureReviewedQuizOwners", runtime, null, null, (Action)(() =>
                {
                    if (!ReferenceEquals(driver.Runtime, runtime)) throw new InvalidOperationException("Friend exam VM retired.");
                }));
                var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
                var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                using (var text = new LovePlusLoverDateTextScope(resolver, catalog))
                {
                    Set(host, "sceneScriptText", text); Set(host, "sceneScriptTextState", state);
                    var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                    mode.SetValue(host, Enum.Parse(mode.FieldType, "Story"));
                    Invoke(host, "ConfigureSceneScriptTextCommands", registry, false);
                    var expected = new[] { 0, 0, 2, 4, 1, 3, 3 };
                    for (uint weekday = 1; weekday <= 6; weekday++)
                    {
                        Need(Execute(runtime, Call(788, weekday)) == 1 &&
                            LovePlusQuizCommands.Session(runtime).Category == expected[weekday],
                            "The actual Friend subject handler lost weekday/category/arity.");
                        var subject = catalog.Resolve(0x209, expected[weekday]);
                        Need(resolver.Resolve(catalog.Resolve(0x200, 33), false).Text == subject,
                            "788 did not publish through the actual Bootstrap dialogue text owner.");
                    }
                    var quiz = LovePlusQuizCommands.Session(runtime);
                    Execute(runtime, Call(783, 0));
                    Need(new LovePlusLoverQuizHistory(state).KnownMask == 1,
                        "The actual Friend Quiz initialize omitted category9 start history.");
                    Invoke(host, "RetireSceneScriptTextCommands");
                    Reject(() => Execute(runtime, Call(788, 1)));
                    Need(quiz.Category == 3, "Retired subject input changed the old Quiz child.");
                }
                Set(host, "scenarioDriver", null); Set(host, "activeScenarioState", null);
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void VerifyTelephoneParameterPublication(int girl, bool publish)
        {
            var holder = new GameObject("Telephone parameter publication"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var live = new ScenarioGameState();
                LovePlusSharedMapState.InitializeNewPlayer(live);
                new LovePlusLoverStatisticsState(live).InitializeNewSave();
                new LovePlusLoverDateParentReturn(live).InitializeNewSave();
                new LovePlusPlayerAbilityState(live).InitializeOriginalDefaults();
                var progression = new LovePlusProgressionState();
                var lover = progression.LoverMode;
                lover.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                lover.ApplyClockFeeling(200);
                var phone = new LovePlusLoverInvitationTransaction(live, progression, new DateTime(2012, 4, 9, 12, 0, 0),
                    (date, query) => false, date => false, outgoingMeeting: true);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(phone.State, registry);
                phone.Configure(registry, runtime, new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate,
                    mode: 1, lover: lover, nativeDateContextPresent: false), _ => ScenarioCommandResult.Completed());
                var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                mode.SetValue(host, Enum.Parse(mode.FieldType, "LoverTelephone"));
                Set(host, "loverInvitationTransaction", phone);
                var work = (LovePlusLoverModeState)Invoke(host, "ConfigureRelationshipParameterOwners", registry,
                    runtime, progression, null, runtime.SpotVisitContext.Lover, (byte)0, 0, (Action)(() => { }));
                Need(!ReferenceEquals(work, lover), "The telephone parameter adapter borrowed the live Lover.");
                Execute(runtime, Call(89, unchecked((uint)-150), (uint)girl));
                Need(Execute(runtime, Call(110)) == 1 && lover.Feeling == 200,
                    "110 did not observe89's private change, or telephone published early.");
                Execute(runtime, Call(89, 80, (uint)girl));
                Execute(runtime, Call(87, 4, (uint)girl));
                Need(Execute(runtime, Call(110)) == (uint)LovePlusLoverTelephoneRules.FeelingTier(work.CharacterType.Value, work.Feeling.Value),
                    "110 did not observe the current87/89 parameter owner.");
                var before = work.Feeling.Value;
                var category = LovePlusLoverTelephoneRules.FeelingCategory(work.CharacterType.Value, before);
                var delta = category > 1 ? category == 4 ? 32 : 16 : 0;
                var expected = Math.Min(255, before + delta);
                Execute(runtime, Call(119, 1));
                Need(work.Feeling == expected && lover.Feeling == 200,
                    "119 used the old Lover or published its meeting delta early.");
                if (publish)
                {
                    Invoke(host, "ValidateRelationshipParameterCommit", runtime, phone);
                    phone.Commit(runtime);
                    Invoke(host, "CommitRelationshipParameters", runtime, phone);
                    Need(lover.Feeling == expected && phone.IsCommitted,
                        "Telephone publication lost a script delta or applied the119 journal twice.");
                }
                else
                {
                    Invoke(host, "RetireRelationshipParameterWork");
                    LovePlusTelephoneQueryCommands.Retire(runtime);
                    Need(lover.Feeling == 200 && !lover.Appointments.Record(2).IsActive,
                        "Cancelled telephone published private parameters or its appointment.");
                }
                Reject(() => Execute(runtime, Call(110)));
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void Set(object host, string name, object value) => host.GetType().GetField(name, Private).SetValue(host, value);
        private static object Invoke(object host, string name, params object[] args) =>
            host.GetType().GetMethod(name, Private).Invoke(host, args);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action)
        {
            try { action(); } catch (InvalidOperationException) { checks++; return; }
            throw new InvalidOperationException("A retired command was accepted.");
        }
    }
}
