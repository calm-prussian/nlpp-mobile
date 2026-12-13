using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusReplaySelectSkipHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var folder = Path.Combine(Path.GetTempPath(), "loveplus-answer-skip-" + Guid.NewGuid().ToString("N"));
            var root = new GameObject("1082 actual reviewed host"); root.SetActive(false);
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>(); var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var fashion = root.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(LovePlusFashionDocument.FromJson(File.ReadAllText("build/LovePlusContentFull/v1/performance/unity_fashion_v1.json")));
                var audio = root.AddComponent<UnityScenarioAudioSink>();
                audio.Initialize(LovePlus.Scenario.Editor.NativeAudioVolumeSmokeTest.Document(), null);
                var random = new ScenarioRandomStream(73);
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder),
                    localNowProvider: () => new DateTime(2026, 11, 13, 9, 0, 0), processRandom: random);
                session.StartNewGame(LovePlusPlayerProfile.CreateDefault(), deleteExistingSave: false);
                Set(host, "persistentSession", session); Set(host, "scenarioDriver", driver); Set(host, "fashionPresentation", fashion);
                Set(host, "audioPresentation", audio);
                foreach (var replay in new byte?[] { null, 0, 1, 2 })
                {
                    Mode(host, "ScheduledEvent"); Set(host, "activeScenarioState", session.ScenarioState);
                    var commands = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                    driver.Initialize(session.ScenarioState, commands); var vm = driver.Runtime;
                    vm.RejectGenericPortableCommands = true;
                    vm.BindScriptInputs(new DateTime(2026, 11, 13, 9, 0, 0), session.StoryMode.Profile);
                    if (replay.HasValue) vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay.Value);
                    Invoke(host, "ConfigureReviewedStateQueryOwners", commands);
                    var before = JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
                    Need(Execute(vm, Call(1082)) == 0 && Execute(vm, Call(1082, 0)) == 0 &&
                        Execute(vm, Call(1082, 0x80000000)) == 0, "Reviewed host lost original nonpositive/zero-arity result.");
                    if (replay == 1) Reject(() => Execute(vm, Call(1082, 3)), "Unknown archive was silently treated as absent.");
                    else Need(Execute(vm, Call(1082, int.MaxValue)) == 0, "Non-replay host inspected archive or tried to consume words.");
                    Need(before == JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()), "1082 changed live saved fields or RNG.");
                    driver.Initialize(session.ScenarioState, commands);
                    Reject(() => Execute(vm, Call(1082)), "1082 checked arity before rejecting a retired VM.");
                }
                session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0), session.Progression.Calendar.OriginalDate);
                session.Progression.OpeningProfile.SetRoomStyle(0);
                var archive = LovePlusLoverDateArchive.CreateNew(); var index = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(0x1403840000100000UL, 0, 0);
                writer.RecordChoice(1); writer.RecordChoice(2); writer.RecordChoice(3); writer.RecordQuery(1079, 3);
                var entry = LovePlusLoverArchiveSummaryState.CreateCaptured(LovePlusLoverArchiveSummaryState.EncodeClock(new DateTime(2026, 11, 13)),
                    LovePlusLoverArchiveSummaryState.EncodeClock(new DateTime(2026, 11, 13)), 10, index, 0x02000000,
                    LovePlusLoverDiaryContextSnapshot.Capture(session.StoryMode.Profile, session.Progression, session.ScenarioState));
                using var context = LovePlusLoverDiaryReplayContext.Apply(entry, session.ScenarioState, session.Progression, session.StoryMode.Profile);
                using var reader = new LovePlusLoverDateArchiveReader(archive);
                Need(reader.Select(index, 0), "Explicit archive was not selectable.");
                var home = (LovePlusHomeStudioPresentationOwner)Invoke(host, "EnsureHomeScenePresentation");
                using var owner = new LovePlusLoverEventReplaySession(context, reader, 2, fashionManagerOwner: home.FashionManagerOwner, processRandom: random);
                var registry = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                driver.Initialize(context.State, registry); var replayVm = driver.Runtime;
                owner.Bind(registry, replayVm, fashion.ApplyArchivedDateAppearance, _ => { });
                Mode(host, "LoverArchiveReplay"); Set(host, "loverArchiveEvent", owner); Set(host, "activeScenarioState", context.State);
                Invoke(host, "ConfigureReviewedStateQueryOwners", registry);
                var skip = Call(1082, 3); skip.source_offsets = new[] { 10 };
                var query = Call(1079); query.source_offsets = new[] { 20 };
                var result = new ScenarioExpression { kind = "operation_result", source_offset = 20 };
                var zero = new ScenarioExpression { kind = "constant", value = 0 };
                var status = replayVm.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { skip, query },
                        state_out = new ScenarioBlockState { accumulator = result, condition_flag = zero },
                        terminator = new ScenarioTerminator { op = "return", value = result } } } });
                Need(status == ScenarioRuntimeStatus.Completed && replayVm.ReturnValue == 3 && !reader.HasReadableWord,
                    "Reviewed binding replaced the actual ordinary reader before1082/1079 alignment.");
                owner.Complete(replayVm); owner.Dispose();
                Set(host, "loverArchiveEvent", null);
                Reject(() => Execute(replayVm, Call(1082, 3)), "Disposed ordinary reader accepted an old callback.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            Debug.Log("LOVEPLUS_REPLAY_SELECT_SKIP_HOST_PASS checks=" + checks +
                " actual reviewed Friend/typed gates/unknown archive/retired VM/ordinary reader preservation and1079 alignment; UI=0 natural_scene=0 device=0");
        }
        private static void Mode(object host, string name) => Set(host, "activePlayMode", Enum.Parse(typeof(LovePlusDemoBootstrap).GetNestedType("DemoPlayMode", BindingFlags.NonPublic), name));
        private static void Set(object host, string name, object value) => host.GetType().GetField(name, Private).SetValue(host, value);
        private static object Invoke(object host, string name, params object[] args) => host.GetType().GetMethod(name, Private).Invoke(host, args);
        private static void Reject(Action action, string message) { var rejected = false; try { action(); } catch (InvalidOperationException) { rejected = true; } Need(rejected, message); }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
