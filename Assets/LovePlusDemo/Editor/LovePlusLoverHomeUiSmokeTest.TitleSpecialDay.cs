using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testTitleSpecialDay, titleSpecialBirthday;
        private static int titleSpecialGirl, titleSpecialPhase;
        private static readonly DateTime TitleSpecialClock = new DateTime(2027, 2, 28, 18, 37, 0);
        private static ulong titleSpecialExpectedToken;
        private static uint titleSpecialExpectedSeen;
        private static long titleSpecialInitialRevision, titleSpecialCompletedRevision;
        private static bool titleSpecialRepeatMotionObserved;
        private static bool titleSpecialGreetingCaptured, titleSpecialCompleted, titleSpecialReloaded,
            titleSpecialFirstExited, titleSpecialRepeatReady, titleSpecialRepeatCompleted, titleSpecialRepeatExited;
        private static int titleSpecialVisitsBefore, titleSpecialDialogueStart, titleSpecialVoiceStart;
        private static string titleSpecialFirstFingerprint, titleSpecialCompletedDiskSha, titleSpecialRepeatPreparedFingerprint;
        private static ScenarioRuntime titleSpecialObservedRuntime;
        private static UnityScenarioPresentationSink titleSpecialObservedSink;
        private static Action<SceneDialogueLine> titleSpecialDialogueObserver;
        private static Action<uint> titleSpecialVoiceRequestObserver, titleSpecialVoiceStartedObserver;
        private static Action<NativeCommandContext, ScenarioCommandResult> titleSpecialNativeObserver;
        private static object titleSpecialFixture, titleSpecialCandidateAudit;
        private static readonly List<object> titleSpecialDialogues = new List<object>();
        private static readonly List<object> titleSpecialCommands = new List<object>();
        private static readonly List<object> titleSpecialSamples = new List<object>();
        private static readonly List<uint> titleSpecialVoiceRequests = new List<uint>();
        private static readonly List<uint> titleSpecialVoicesStarted = new List<uint>();
        private static readonly List<object> titleSpecialArtifacts = new List<object>();

        private const string TitleSpecialScope = "Three-girl representative Title birthday/annual QA at explicit2027-02-28 clock with persisted Feb29 Profile/confession input. Formal no-prepared-selection ShowTitle, actual full044/113 selection, TitleGirl VM/voice/END/save/readback, real Touch Start and same-process repeat exit. New-game/postconfession/initial clock and one fresh-process VisitCount are explicit fixtures; no injected token/result/seen, physical FileSelect card click, from-new-game acquisition, complete63-root graphics, phone, original pixel equivalence or rare-clothing unlock claim.";

        private static object TitleSpecialDayReport => new
        {
            enabled = testTitleSpecialDay, kind = titleSpecialBirthday ? "birthday" : "annual",
            girl = titleSpecialGirl, rawCharacterType = 0, clock = TitleSpecialClock,
            titleSpecialPhase, fixture = titleSpecialFixture, originalCandidates = titleSpecialCandidateAudit,
            expectedToken = titleSpecialExpectedToken.ToString("x16"), expectedSeen = titleSpecialExpectedSeen.ToString("x8"),
            titleSpecialInitialRevision, titleSpecialCompletedRevision, titleSpecialVisitsBefore,
            titleSpecialCompleted, titleSpecialReloaded, titleSpecialFirstExited,
            titleSpecialRepeatReady, titleSpecialRepeatCompleted, titleSpecialRepeatExited,
            titleSpecialGreetingCaptured, titleSpecialRepeatMotionObserved, dialogues = titleSpecialDialogues,
            commands = titleSpecialCommands, voiceRequests = titleSpecialVoiceRequests,
            voicesStarted = titleSpecialVoicesStarted, samples = titleSpecialSamples,
            artifacts = titleSpecialArtifacts, scope = TitleSpecialScope
        };

        public static void RunTitleSpecialDayFromCommandLine()
        {
            var kind = Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_QA_KIND");
            Require(kind == "birthday" || kind == "annual", "Set LOVEPLUS_TITLE_QA_KIND=birthday/annual.");
            Require(int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_QA_GIRL"), out var girl) &&
                girl >= 0 && girl < 3, "Set LOVEPLUS_TITLE_QA_GIRL=0/1/2.");
            Run(false);
            testTitleSpecialDay = true; titleSpecialBirthday = kind == "birthday"; titleSpecialGirl = girl;
            titleSpecialRepeatMotionObserved = false;
            titleSpecialPhase = 0; titleSpecialExpectedToken = 0; titleSpecialExpectedSeen = 0;
            titleSpecialInitialRevision = titleSpecialCompletedRevision = 0;
            titleSpecialGreetingCaptured = titleSpecialCompleted = titleSpecialReloaded = titleSpecialFirstExited =
                titleSpecialRepeatReady = titleSpecialRepeatCompleted = titleSpecialRepeatExited = false;
            titleSpecialFirstFingerprint = titleSpecialCompletedDiskSha = titleSpecialRepeatPreparedFingerprint = null;
            titleSpecialFixture = titleSpecialCandidateAudit = null;
            titleSpecialDialogues.Clear(); titleSpecialCommands.Clear(); titleSpecialSamples.Clear();
            titleSpecialVoiceRequests.Clear(); titleSpecialVoicesStarted.Clear(); titleSpecialArtifacts.Clear();
            StopTitleSpecialDayObservers();
        }

        private static T TitleSpecialField<T>(object value, string name) => value == null ? default :
            (T)value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(value);
        private static string TitleSpecialFingerprint(LovePlusPersistentSession value) => JsonConvert.SerializeObject(new
        {
            save = LovePlusSaveCodec.Capture(value.Progression, value.ScenarioState, 1,
                DateTimeOffset.UnixEpoch, value.StoryMode), band = value.ScenarioState.SharedBandSettings?.Capture()
        });
        private static string TitleSpecialHash(string path)
        {
            using (var file = File.OpenRead(path)) using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
        }
        private static string TitleSpecialSavePath(LovePlusPersistentSession value) =>
            Path.Combine(output, "saves", value.SlotName + ".json");
        private static void TitleSpecialWriteSave(string name, LovePlusPersistentSession value)
        {
            var path = Path.Combine(output, name + ".json");
            File.WriteAllText(path, LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(value.Progression,
                value.ScenarioState, 1, DateTimeOffset.UnixEpoch, value.StoryMode)));
            titleSpecialArtifacts.Add(new { name, path, sha256 = TitleSpecialHash(path) });
        }

        private static void InitializeTitleSpecialDay()
        {
            var title = Get<LovePlusTitlePresentationController>("titlePresentation");
            title.Hide();
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host,
                (Func<DateTime>)(() => TitleSpecialClock));
            var saves = Path.Combine(output, "saves");
            var store = new LovePlusJsonSaveStore(saves);
            var process = (ScenarioRandomStream)typeof(LovePlusDemoBootstrap)
                .GetProperty("ProcessRandom", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            //Retain the real app stream. The private query copy below consumes
            //only its own restored stream; no process RNG reset/seed injection.
            var live = new LovePlusPersistentSession(store, "save01", () => TitleSpecialClock, process);
            var anchor = titleSpecialBirthday ? new DateTime(2024, 1, 1) : new DateTime(2024, 2, 29);
            var profile = new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう",
                titleSpecialBirthday ? 2 : 1, titleSpecialBirthday ? 29 : 1);
            live.StartNewGame(profile, TitleSpecialClock);
            live.Progression.OpeningProfile.SetCharacter(titleSpecialGirl);
            live.Progression.OpeningProfile.SetRoomStyle(1);
            live.StoryMode.BeginOpening(); live.StoryMode.CompleteOpening();
            live.Progression.Relationship((uint)titleSpecialGirl).SetCharacterType(0);
            live.Progression.FriendMode.Complete(titleSpecialGirl);
            live.Progression.LoverMode.CompleteConfession(titleSpecialGirl,
                live.Progression.Relationship((uint)titleSpecialGirl),
                new LovePlusOriginalCalendarDate(anchor.Year, anchor.Month, anchor.Day, LovePlusOriginalCalendarDateSeed.Id));
            live.StoryMode.CompleteFriendMode();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(live.ScenarioState);
            LovePlusRenewalRomanticStatistics.InitializeNewRelationship(live.ScenarioState, titleSpecialGirl);
            var scheduler = new LovePlusStoryModeSession(live.Progression, live.ScenarioState,
                live.StoryMode, LovePlusStoryModeDemoContent.Create());
            scheduler.InitializeLoverHome(observedTime: TitleSpecialClock);
            var document = live.Save();
            //Declared initial Profile+38; no completion/seen/result mutation.
            document.progression.profile_confession_date = anchor.ToString("O", CultureInfo.InvariantCulture);
            store.Save(live.SlotName, document);
            Require(live.TryLoad() && live.Progression.ProfileConfessionDate == anchor &&
                live.StoryMode.Profile.BirthMonth == profile.BirthMonth && live.StoryMode.Profile.BirthDay == profile.BirthDay,
                "Formal Title source fixture did not restore its actual Feb29 Profile/ConfessionDate.");
            typeof(LovePlusDemoBootstrap).GetField("persistentSession", Private).SetValue(host, live);
            Call("RecreateStoryModeSession");
            titleSpecialInitialRevision = live.Revision;
            titleSpecialFixture = new { girl = titleSpecialGirl, raw = 0, clock = TitleSpecialClock,
                birthMonth = profile.BirthMonth, birthDay = profile.BirthDay, confession = anchor,
                scope = "Initial Profile/postconfession/date via actual new-save constructors and disk restore; no completed birthday/annual event or Title selected token injected." };
            TitleSpecialWriteSave("title-special-initial", live);
            ObserveTitleSpecialOriginalCandidates(live);
            titleSpecialVisitsBefore = title.VisitCount;
            //The startup's no-save Title consumed a visit. This one-time QA
            //fresh-process input is never reset for the repeated visit.
            typeof(LovePlusTitlePresentationController).GetField("<VisitCount>k__BackingField", Private).SetValue(title, 0);
            Call("ShowTitle"); //No prepared selection/route parameters.
            titleSpecialPhase = 1;
        }

        private static void ObserveTitleSpecialOriginalCandidates(LovePlusPersistentSession live)
        {
            var directory = Path.Combine(output, "private-title-query"); Directory.CreateDirectory(directory);
            File.Copy(TitleSpecialSavePath(live), Path.Combine(directory, "query.json"));
            var common = Path.Combine(output, "saves", "common-band-settings.json");
            Require(File.Exists(common), "Declared initial common Band file is absent.");
            File.Copy(common, Path.Combine(directory, "common-band-settings.json"));
            var clone = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "query", () => TitleSpecialClock);
            Require(clone.TryLoad() && TitleSpecialFingerprint(live) == TitleSpecialFingerprint(clone),
                "Private Title query did not retain the actual input roots.");
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var native = LovePlusTitleNativeDocument.Load();
            var descriptor = native.descriptors.Single(row => row.story_axis == titleSpecialGirl && row.mode == "lover");
            var condition = new LovePlusTitleConditionContext(clone, TitleSpecialClock);
            //All rows from both original descriptors are recorded, unfiltered.
            var rows = descriptor.queries.SelectMany(query => database.Evaluate(query, condition.Evaluate)
                .Select(row => new { query, row.Index, row.NativeIdentity, row.Priority, token = row.Token.ToString("x16") })).ToArray();
            // Native3c7930 state0 draws the wardrobe before state1 chooses a
            // greeting. Keep this independent saved-input query in that order.
            var lover = clone.Progression.LoverMode;
            LovePlusTitleLoverCoordinate.Prepare((uint)titleSpecialGirl, TitleSpecialClock,
                clone.StoryMode.Profile, clone.Progression.ProfileConfessionDate ?? lover.RelationshipStartedDate,
                lover, clone.ScenarioState, 1,
                unchecked((short)new LovePlusPlayerAbilityState(clone.ScenarioState).Get(3)),
                new LovePlusTitleSystemState());
            var selected = new LovePlusTitleGirlSelection(clone, titleSpecialGirl, TitleSpecialClock, database);
            titleSpecialExpectedToken = selected.Token;
            var selectedRow = rows.Single(row => row.token == selected.Token.ToString("x16"));
            titleSpecialExpectedSeen = selectedRow.NativeIdentity;
            titleSpecialCandidateAudit = new { descriptor.queries, selected.CandidateCount, selected.UsedFallback,
                selected = selected.Token.ToString("x16"), rows,
                originalDatabase = TitleSpecialHash(Path.Combine(Application.dataPath,
                    "../unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")) };
            File.WriteAllText(Path.Combine(output, "title-special-original-candidates.json"),
                JsonConvert.SerializeObject(titleSpecialCandidateAudit, Formatting.Indented));
            var family = new[] { 0x14UL, 0x0bUL, 0x01UL }[titleSpecialGirl] << 56 | 113UL << 40 |
                (titleSpecialBirthday ? 3UL : 9UL) << 24;
            Require(!selected.UsedFallback && (selected.Token & 0xffffffffff000000UL) == family &&
                live.ScenarioState.ReadBitFlag(titleSpecialExpectedSeen) == 0,
                "Full original044/113 graph chose a different family or the initial seen bit was already set; see candidate report.");
        }

        private static void ObserveTitleSpecialPlayback(LovePlusTitleGirlPlayback playback)
        {
            var sink = TitleSpecialField<UnityScenarioPresentationSink>(playback, "sink");
            if (sink != null && !ReferenceEquals(sink, titleSpecialObservedSink))
            {
                StopTitleSpecialDayObservers(); titleSpecialObservedSink = sink;
                titleSpecialDialogueObserver = line => titleSpecialDialogues.Add(new
                    { frame = Time.frameCount, repeat = playback.IsRepeatVisit, line.Speaker, line.Text });
                titleSpecialVoiceRequestObserver = voice => titleSpecialVoiceRequests.Add(voice);
                titleSpecialVoiceStartedObserver = voice => titleSpecialVoicesStarted.Add(voice);
                sink.DialogueRequested += titleSpecialDialogueObserver;
                sink.VoiceRequested += titleSpecialVoiceRequestObserver;
                sink.VoiceStarted += titleSpecialVoiceStartedObserver;
            }
            var runtime = TitleSpecialField<ScenarioRuntimeDriver>(playback, "driver")?.Runtime;
            if (runtime != null && !ReferenceEquals(runtime, titleSpecialObservedRuntime))
            {
                if (titleSpecialObservedRuntime != null && titleSpecialNativeObserver != null)
                    titleSpecialObservedRuntime.NativeCommandExecuted -= titleSpecialNativeObserver;
                titleSpecialObservedRuntime = runtime;
                titleSpecialNativeObserver = (context, result) => titleSpecialCommands.Add(new
                    { frame = Time.frameCount, id = context.Operation.function_id, arguments = context.Arguments, result = result.ReturnValue });
                runtime.NativeCommandExecuted += titleSpecialNativeObserver;
            }
        }

        private static void TickTitleSpecialDay(LovePlusPersistentSession live)
        {
            var title = Get<LovePlusTitlePresentationController>("titlePresentation");
            var playback = Get<LovePlusTitleGirlPlayback>("titleGirlPlayback");
            if (playback != null)
            {
                Require(playback.Failure == null, "Actual Title VM failed: " + playback.Failure);
                ObserveTitleSpecialPlayback(playback);
            }
            if (Get<bool>("titleLoading") || Get<bool>("titleLoverAppearanceLoading") || playback == null) return;
            var sink = TitleSpecialField<UnityScenarioPresentationSink>(playback, "sink");
            var driver = TitleSpecialField<ScenarioRuntimeDriver>(playback, "driver");
            if (titleSpecialPhase == 1 || titleSpecialPhase == 3)
            {
                var external = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                Require(external != null && external.IsActive && external.ActiveFashionComponentIds.Count > 0,
                    "Title appearance failed or silently used an embedded fallback instead of the actual Lover outfit owner.");
                if (external.IsAppearanceLoading) return;
                if (titleSpecialPhase == 3)
                {
                    var native = LovePlusTitleNativeDocument.Load();
                    if (external.CurrentMotionSelector == native.repeat_next_motion || external.CurrentMotionSelector == native.clothing_next_motion ||
                        external.HasQueuedMotion && (external.QueuedMotionSelector == native.repeat_next_motion || external.QueuedMotionSelector == native.clothing_next_motion))
                        titleSpecialRepeatMotionObserved = true;
                }
            }
            if (titleSpecialPhase == 1)
            {
                Require(!playback.IsRepeatVisit && playback.SelectedToken == titleSpecialExpectedToken,
                    "Formal ShowTitle selection/first-visit semantics differ from its independent original input.");
                var actor = Get<GameObject>("characterRoot");
                var composite = UnityEngine.Object.FindObjectOfType<LovePlusTitleGirlComposite>(true);
                if (!titleSpecialGreetingCaptured && driver?.Runtime != null && !playback.GreetingComplete &&
                    actor.activeInHierarchy && composite.GetComponent<RawImage>().enabled)
                {
                    CaptureTitleVersion12("title-special-actual-greeting"); titleSpecialGreetingCaptured = true;
                }
                if (!playback.GreetingComplete || title.GirlPhase != LovePlusTitleGirlPhase.Looping) return;
                Require(driver?.Runtime.Status == ScenarioRuntimeStatus.Completed &&
                    TitleSpecialField<bool>(playback, "scriptStarted") && TitleSpecialField<bool>(playback, "saved") &&
                    !sink.IsVoiceSequencePlaying && live.Revision > titleSpecialInitialRevision,
                    "Title greeting did not reach real root END/voice completion and its actual saved boundary.");
                Require(titleSpecialDialogues.Count > 0 && titleSpecialVoicesStarted.Count > 0 &&
                    live.ScenarioState.ReadBitFlag(titleSpecialExpectedSeen) == 1,
                    "Actual Title omitted original dialogue/voice or its root seen writer.");
                titleSpecialCompleted = true; titleSpecialCompletedRevision = live.Revision;
                titleSpecialFirstFingerprint = TitleSpecialFingerprint(live);
                TitleSpecialWriteSave("title-special-completed-before-reload", live);
                Require(live.TryLoad() && TitleSpecialFingerprint(live) == titleSpecialFirstFingerprint &&
                    live.ScenarioState.ReadBitFlag(titleSpecialExpectedSeen) == 1,
                    "Formal Title END save did not roundtrip complete Profile/state/relationship/RNG/Band.");
                titleSpecialReloaded = true; titleSpecialCompletedDiskSha = TitleSpecialHash(TitleSpecialSavePath(live));
                CaptureTitleVersion12("title-special-completed-and-reloaded");
                titleSpecialSamples.Add(new { phase = "first-END", title.VisitCount, playback.SelectedToken,
                    titleSpecialCompletedRevision, seen = live.ScenarioState.ReadBitFlag(titleSpecialExpectedSeen) });
                if (!TryTitleSpecialTouch()) return;
                titleSpecialPhase = 2; return;
            }
            if (titleSpecialPhase == 2)
            {
                if (title.Phase != LovePlusTitlePhase.Menu) return;
                VerifyTitleSpecialExited(playback);
                titleSpecialFirstExited = true;
                Require(live.Revision == titleSpecialCompletedRevision &&
                    TitleSpecialHash(TitleSpecialSavePath(live)) == titleSpecialCompletedDiskSha,
                    "First Title exit unexpectedly saved or rewrote the completed slot.");
                StopTitleSpecialDayObservers();
                titleSpecialDialogueStart = titleSpecialDialogues.Count;
                titleSpecialVoiceStart = titleSpecialVoiceRequests.Count;
                Call("ShowTitle");
                titleSpecialPhase = 3; return;
            }
            if (titleSpecialPhase == 3)
            {
                //scriptStarted marks completion of the entry-motion gate in
                //Advance; repeat also sets it without calling StartScript.
                Require(playback.IsRepeatVisit && title.VisitCount == 2 && driver == null,
                    "Same-process repeated Title started a new greeting script or reset the process visit counter.");
                if (!titleSpecialRepeatReady && playback.Started)
                {
                    //PrepareTitle still runs its real selection/outfit and may
                    //consume RNG. Only the later repeat playback is read-only.
                    titleSpecialRepeatPreparedFingerprint = TitleSpecialFingerprint(live);
                    titleSpecialRepeatReady = true;
                }
                if (!playback.GreetingComplete || title.GirlPhase != LovePlusTitleGirlPhase.Looping) return;
                Require(TitleSpecialField<bool>(playback, "scriptStarted") && titleSpecialRepeatReady && titleSpecialRepeatMotionObserved && titleSpecialDialogues.Count == titleSpecialDialogueStart &&
                    titleSpecialVoiceRequests.Count == titleSpecialVoiceStart && !sink.IsVoiceSequencePlaying &&
                    !TitleSpecialField<bool>(playback, "saved") && live.Revision == titleSpecialCompletedRevision &&
                    TitleSpecialFingerprint(live) == titleSpecialRepeatPreparedFingerprint &&
                    TitleSpecialHash(TitleSpecialSavePath(live)) == titleSpecialCompletedDiskSha,
                    "Repeated Title replayed a greeting/voice or changed gameplay after its actual preparation.");
                titleSpecialRepeatCompleted = true;
                CaptureTitleVersion12("title-special-repeat-no-greeting");
                titleSpecialSamples.Add(new { phase = "repeat", title.VisitCount, playback.SelectedToken,
                    noDriver = driver == null, live.Revision });
                if (!TryTitleSpecialTouch()) return;
                titleSpecialPhase = 4; return;
            }
            if (titleSpecialPhase == 4)
            {
                if (title.Phase != LovePlusTitlePhase.Menu) return;
                VerifyTitleSpecialExited(playback); titleSpecialRepeatExited = true;
                Require(live.Revision == titleSpecialCompletedRevision &&
                    TitleSpecialHash(TitleSpecialSavePath(live)) == titleSpecialCompletedDiskSha,
                    "Repeat exit changed the original completed save.");
                titleSpecialPhase = 5; Finish();
            }
        }

        private static bool TryTitleSpecialTouch()
        {
            var buttons = UnityEngine.Object.FindObjectsOfType<Button>();
            var touch = Array.Find(buttons, value => value.name == "Touch Anywhere Fullscreen" && value.IsInteractable());
            return touch != null && TryClick(touch);
        }
        private static void VerifyTitleSpecialExited(LovePlusTitleGirlPlayback playback)
        {
            var composite = UnityEngine.Object.FindObjectOfType<LovePlusTitleGirlComposite>(true);
            Require(!playback.Active && TitleSpecialField<ScenarioRuntimeDriver>(playback, "driver") == null &&
                !TitleSpecialField<UnityScenarioPresentationSink>(playback, "sink").IsVoiceSequencePlaying &&
                !Get<GameObject>("characterRoot").activeSelf && !composite.GetComponent<RawImage>().enabled,
                "Actual Touch Start left the Title portrait/VM/voice active in menu.");
        }
        private static void StopTitleSpecialDayObservers()
        {
            if (titleSpecialObservedSink != null)
            {
                titleSpecialObservedSink.DialogueRequested -= titleSpecialDialogueObserver;
                titleSpecialObservedSink.VoiceRequested -= titleSpecialVoiceRequestObserver;
                titleSpecialObservedSink.VoiceStarted -= titleSpecialVoiceStartedObserver;
            }
            if (titleSpecialObservedRuntime != null && titleSpecialNativeObserver != null)
                titleSpecialObservedRuntime.NativeCommandExecuted -= titleSpecialNativeObserver;
            titleSpecialObservedSink = null; titleSpecialObservedRuntime = null;
            titleSpecialDialogueObserver = null; titleSpecialVoiceRequestObserver = titleSpecialVoiceStartedObserver = null;
            titleSpecialNativeObserver = null;
        }
    }
}
