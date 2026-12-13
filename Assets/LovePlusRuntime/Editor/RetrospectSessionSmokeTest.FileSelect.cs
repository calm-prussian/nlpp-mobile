#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class RetrospectSessionSmokeTest
    {
        private static LovePlusRetrospectOwnerSnapshot ModeOwner(LovePlusPersistentSession session) =>
            (LovePlusRetrospectOwnerSnapshot)typeof(LovePlusRetrospectState)
                .GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { session.Progression, session.ScenarioState, session.StoryMode });

        private static LovePlusRetrospectOwnerSnapshot ModeOwner(LovePlusLoadedSave source) =>
            (LovePlusRetrospectOwnerSnapshot)typeof(LovePlusRetrospectState)
                .GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { source.Progression, source.ScenarioState, source.StoryMode });

        private static void VerifyNormalBankQuiz(LovePlusPersistentSession session)
        {
            var live = session.Progression.LoverMode;
            var before = JsonConvert.SerializeObject(live.CaptureSnapshot());
            var quiz = new LovePlusLoverQuizTransaction(session.ScenarioState, live);
            Need(quiz.Lover.IsActive && quiz.Lover.NativeMode == 2,
                "Normal bank lost its active mode2 context in the independent Quiz transaction.");
            quiz.Lover.ApplyDateFeelingDelta(5);
            quiz.Lover.AddFriendshipDelta(7);
            Need(before == JsonConvert.SerializeObject(live.CaptureSnapshot()),
                "Normal mode2 Quiz changed live relationship before END.");
            var commands = new NativeCommandRegistry();
            commands.Register(1, _ => ScenarioCommandResult.Completed());
            var runtime = new ScenarioRuntime(quiz.State, commands);
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1));
            quiz.Commit(runtime);
            Need(live.IsActive && live.NativeMode == 2 && JsonConvert.SerializeObject(live.CaptureSnapshot()) ==
                JsonConvert.SerializeObject(quiz.Lover.CaptureSnapshot()),
                "Normal mode2 Quiz did not publish its exact matching relationship.");
            Expect<InvalidOperationException>(() => quiz.Commit(runtime));
        }

        private static void VerifyFileSelectModes()
        {
            foreach (var girl in Enumerable.Range(0, 3))
            {
                var path = Path.Combine(Path.GetTempPath(), "loveplus-file-mode-" + Guid.NewGuid().ToString("N"));
                var now = new DateTime(2026, 10, 31, 10, 0, 0);
                try
                {
                    var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), localNowProvider: () => now);
                    session.StartNewGame(); session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
                    session.Save();
                    session.SelectSavedPlayMode(true, now);
                    Need(!session.Progression.IsRetrospectActive && session.Progression.LoverMode.NativeMode == 0,
                        "FileSelect mode1 fabricated a partner for an ordinary Friend save.");
                    session.Progression.FriendMode.Complete(girl);
                    session.Progression.LoverMode.CompleteConfession(girl, session.Progression.Relationship((uint)girl),
                        session.Progression.Calendar.OriginalDate);
                    session.StoryMode.CompleteFriendMode();
                    //Select before any RTM Home poll; native1610ac does not enter Home first.
                    session.Save();
                    var original = JsonConvert.SerializeObject(ModeOwner(session));
                    session.SelectSavedPlayMode(true, now);
                    Need(session.Progression.IsRetrospectActive && session.Progression.LoverMode.NativeMode == 3,
                        "FileSelect did not construct the independent replay before first Home.");
                    var state = session.ScenarioState;
                    var progress = new LovePlusRetrospectProgress(state);
                    Need(progress.TryRead(out var active, out var entries) && active == 1 && entries == 1,
                        "Original first FileSelect entry did not count once.");
                    new LovePlusPlayerAbilityState(state).Set(0, 71);
                    session.Progression.LoverMode.Wallet.balance = 27;
                    LovePlusFriendQuestState.AddQuestPoints(state, 9);
                    session.Save();
                    var replay = JsonConvert.SerializeObject(ModeOwner(session));
                    var source = session.Save();
                    var sourceText = LovePlusSaveCodec.Serialize(source);
                    var information = LovePlusSaveCodec.RestoreFileSelectInformation(source);
                    Need(!information.Progression.IsRetrospectActive && information.Progression.LoverMode.IsActive &&
                        JsonConvert.SerializeObject(ModeOwner(information)) == original &&
                        information.StoryMode.Phase == LovePlusStoryModePhase.FriendModeCompleted &&
                        LovePlusSaveCodec.Serialize(source) == sourceText,
                        "FileSelect information did not read the normal bank without changing the source.");
                    var rng = state.CaptureRandomState();
                    session.SelectSavedPlayMode(false, now.AddDays(7));
                    // 004a33d8 -> 00268ddc restores NativeMode 3 -> 2 in Normal Lover Mode, so native 90 returns girl.
                    Need(!session.Progression.IsRetrospectActive && session.Progression.LoverMode.NativeMode == 2 &&
                        session.Progression.LoverMode.IsActive &&
                        original == JsonConvert.SerializeObject(ModeOwner(session)),
                        "Selecting RTM lost normal owners, failed 00268ddc mode2 restore, or completed the unfinished replay.");
                    var paramCommands = new NativeCommandRegistry();
                    var paramRuntime = new ScenarioRuntime(session.ScenarioState, paramCommands);
                    LovePlusRelationshipParameterCommands.Configure(paramCommands, paramRuntime, new LovePlusRelationshipParameterCommands.Inputs
                    {
                        ProcessPresent = true,
                        RelationshipPresent = true,
                        PlayerPresent = true,
                        ContextMode = 0,
                        Lover = session.Progression.LoverMode,
                        Friends = i => session.Progression.Relationship(i)
                    });
                    var native90Girl = LoverDateScriptSmokeTest.Execute(paramRuntime, LoverDateScriptSmokeTest.Call(90));
                    Need(native90Girl == (uint)girl,
                        $"Native 90 getLoverGirlId returned 0x{native90Girl:x8} in Normal Lover Mode after Retrospect switch; expected {girl}.");
                    Need(progress.TryRead(out active, out entries) && active == 1 && entries == 1 &&
                        rng.SequenceEqual(state.CaptureRandomState()), "Ordinary mode switch reset lifecycle or consumed RNG.");
                    Need(LovePlusSaveCodec.Restore(new LovePlusJsonSaveStore(path).Load(session.SlotName)).Progression.IsRetrospectActive,
                        "Selecting the normal bank overwrote the saved replay bank.");
                    session.Save();
                    Need(session.TryLoad() && !session.Progression.IsRetrospectActive,
                        "Manual Save did not persist the selected normal bank.");
                    VerifyNormalBankQuiz(session);
                    new LovePlusPlayerAbilityState(session.ScenarioState).Set(1, 88);
                    session.Progression.LoverMode.Wallet.balance = 44;
                    var updatedNormal = JsonConvert.SerializeObject(ModeOwner(session));
                    session.SelectSavedPlayMode(true, now.AddDays(30));
                    Need(session.Progression.IsRetrospectActive && session.Progression.LoverMode.NativeMode == 3 &&
                        replay == JsonConvert.SerializeObject(ModeOwner(session)) &&
                        new LovePlusPlayerAbilityState(session.ScenarioState).Get(0) == 71 &&
                        session.Progression.LoverMode.Wallet.balance == 27,
                        "FileSelect resumed by resetting the saved Player, Clock, Mail or schedule, or failed 004a3d34 mode3 restore.");
                    var retroParamCommands = new NativeCommandRegistry();
                    var retroParamRuntime = new ScenarioRuntime(session.ScenarioState, retroParamCommands);
                    LovePlusRelationshipParameterCommands.Configure(retroParamCommands, retroParamRuntime, new LovePlusRelationshipParameterCommands.Inputs
                    {
                        ProcessPresent = true,
                        RelationshipPresent = true,
                        PlayerPresent = true,
                        ContextMode = 0,
                        Lover = session.Progression.LoverMode,
                        Friends = i => session.Progression.Relationship(i)
                    });
                    Need(LoverDateScriptSmokeTest.Execute(retroParamRuntime, LoverDateScriptSmokeTest.Call(90)) == uint.MaxValue,
                        "Native 90 getLoverGirlId must return 0xFFFFFFFF while Retrospect mode3 is active.");
                    progress = new LovePlusRetrospectProgress(session.ScenarioState);
                    Need(progress.TryRead(out active, out entries) && active == 1 && entries == 1,
                        "Reloading/resuming counted a second attempt.");
                    var revision = session.Revision;
                    session.SelectSavedPlayMode(true, now);
                    Need(session.Revision == revision, "Repeated selected-mode loading wrote another transition.");
                    session.SelectSavedPlayMode(false, now);
                    Need(updatedNormal == JsonConvert.SerializeObject(ModeOwner(session)),
                        "Second RTM selection replaced its updated normal owner with an older snapshot.");
                    session.BeginEvent("file-mode-running-vm");
                    session.SelectSavedPlayMode(false, now);
                    Expect<InvalidOperationException>(() => session.SelectSavedPlayMode(true, now));
                    session.CompleteEvent();
                    var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(session.Progression,
                        session.ScenarioState, 1, DateTimeOffset.UnixEpoch, session.StoryMode));
                    Directory.Delete(path, true); File.WriteAllText(path, "blocked store directory");
                    session.SelectSavedPlayMode(true, now);
                    Need(session.Progression.IsRetrospectActive, "Switching banks tried to use blocked storage.");
                    session.SelectSavedPlayMode(false, now);
                    Need(before == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(session.Progression,
                        session.ScenarioState, 1, DateTimeOffset.UnixEpoch, session.StoryMode)),
                        "In-memory mode switch lost the normal owners.");
                    File.Delete(path); Directory.CreateDirectory(path);
                    var host = new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                        LovePlus.Demo.LovePlusStoryModeDemoContent.Create());
                    host.InitializeLoverHome(observedTime: now);
                    var secondaryToken = 0x14002a0000040001ul;
                    host.BeginLoverHomeSecondary(new LovePlusEventState(2, 0x2c, secondaryToken, girl));
                    session.Progression.LoverMode.BeginSleep(now.Date);
                    session.BeginLoverHomeSecondaryCheckpoint();
                    var expectedSleepRng = session.ScenarioState.CaptureRandomState();
                    session.Save();
                    // Verify legacy disk save with retrospect.active=false and native_mode=3 heals to mode 2 on reload (00268ddc).
                    var legacyRawPath = Path.Combine(path, session.SlotName + ".json");
                    JObject legacyJson;
                    using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(legacyRawPath))) { DateParseHandling = DateParseHandling.None })
                        legacyJson = JObject.Load(reader);
                    legacyJson["progression"]["lover_mode"]["native_mode"] = 3;
                    legacyJson["scheduled_event_checkpoint"]["progression"]["lover_mode"]["native_mode"] = 3;
                    File.WriteAllText(legacyRawPath, legacyJson.ToString(Formatting.Indented));
                    Need(session.TryLoad() && session.Progression.LoverMode.IsActive &&
                        session.Progression.LoverMode.NativeMode == 2 &&
                        session.Progression.LoverMode.CurrentSleep?.IsComplete == false &&
                        session.HasScheduledEventCheckpoint,
                        "Legacy normal mode3 save did not heal to mode2 or lost its saved sleep/checkpoint context on disk reload.");
                    // Cross-mode switch while normal mode has both unfinished sleep and a script checkpoint.
                    session.SelectSavedPlayMode(true, now);
                    Need(session.Progression.IsRetrospectActive && session.Progression.LoverMode.CurrentSleep == null &&
                        !session.HasScheduledEventCheckpoint,
                        "Switching to Retrospect retained normal sleep/checkpoint on active roots.");
                    // Give Retrospect its own scheduled-event checkpoint and switch back to normal mode.
                    session.StoryMode.BeginDayBoundaryEvent(new LovePlusEventState(2, 3, 0x14002a0000040000ul, girl));
                    session.BeginScheduledEventCheckpoint();
                    var expectedRetroRng = session.ScenarioState.CaptureRandomState();
                    session.Save();
                    Need(session.TryLoad() && session.Progression.IsRetrospectActive && session.HasScheduledEventCheckpoint,
                        "Retrospect checkpoint did not reload.");
                    session.SelectSavedPlayMode(false, now);
                    Need(!session.Progression.IsRetrospectActive && session.Progression.LoverMode.IsActive &&
                        session.Progression.LoverMode.CurrentSleep?.IsComplete == false &&
                        session.StoryMode.PendingFollowupEvent?.Token == secondaryToken &&
                        session.HasScheduledEventCheckpoint &&
                        expectedSleepRng.SequenceEqual(session.ScenarioState.CaptureRandomState()),
                        "Returning to normal mode lost unfinished sleep, pending token, or checkpoint RNG.");
                    // Acquire a shared item in normal mode (after finishing its checkpoint) and ensure Retrospect checkpoint keeps it.
                    new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                        LovePlus.Demo.LovePlusStoryModeDemoContent.Create()).CompleteScheduledEvent();
                    session.CommitScheduledEventCheckpoint();
                    session.Progression.LoverMode.Inventory.owned[0] = true;
                    session.Save();
                    Need(session.TryLoad(), "Updated normal save after sleep failed reload.");
                    session.SelectSavedPlayMode(true, now);
                    Need(session.Progression.IsRetrospectActive && session.HasScheduledEventCheckpoint &&
                        session.Progression.LoverMode.Inventory.owned[0] &&
                        expectedRetroRng.SequenceEqual(session.ScenarioState.CaptureRandomState()),
                        "Resuming Retrospect checkpoint either lost its RNG or rolled back shared inventory.");

                }
                finally
                {
                    if (Directory.Exists(path)) Directory.Delete(path, true);
                    else if (File.Exists(path)) File.Delete(path);
                }
            }
            var originalMode = JObject.Parse(File.ReadAllText("tools/data/file_select_mode_native.json"));
            Need(originalMode["rows"].Count() == 48 && originalMode["rows"].All(row =>
                (int)row["published_mode"] == (int)row["selected"] && (int)row["published_slot"] == (int)row["slot"]),
                "Original FileSelect toggle/publication contract is incomplete.");
            Debug.Log("LOVEPLUS_FILE_SELECT_MODE_OK: 3girls first-entry/switch/resume/no-reset/durable/failure; original48 selector rows");
        }
    }
}
#endif
