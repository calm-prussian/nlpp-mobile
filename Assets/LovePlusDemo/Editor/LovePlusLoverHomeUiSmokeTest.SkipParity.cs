using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static int skipParityStep, skipParitySlot, skipParityMapSlot;
        private static LovePlusPersistentSession skipParityAnchor;
        private static string skipParityLive, skipParityAppointments;
        private static Button[] skipParityOldSchedule;
        private static bool skipParitySlept;
        private static uint skipParityElapsed;
        private static byte[] skipModeEntryDisk, skipModeReturnDisk;
        private static string skipParitySavePath;
        private static bool skipContinuousProof;
        private static int skipContinuousConfirmations;
        private static int skipContinuousHudChecks;
        private static int skipContinuousScriptHudChecks;
        private static readonly HashSet<ScenarioRuntime> skipContinuousCapturedScripts = new HashSet<ScenarioRuntime>();
        private static bool skipContinuousSleepRequested;
        private static bool skipContinuousSleepCovered;
        private static double skipContinuousSleepDeadline;
        private static readonly Dictionary<Text, string> skipContinuousHudBaselines = new Dictionary<Text, string>();
        private static readonly HashSet<Image> skipPlanWhiteCovers = new HashSet<Image>();
        private static readonly HashSet<Image> skipPlanBlackCovers = new HashSet<Image>();
        private static readonly HashSet<int> skipPlanVisibleResults = new HashSet<int>();
        private static byte[] skipPlanSavedBytes;
        private static long skipPlanSavedRevision;
        private static readonly HashSet<ScenarioRuntime> skipPointerAdvancedScripts = new HashSet<ScenarioRuntime>();
        private static bool retireSkipCoverBeforeWaiter, retiredSkipCoverBeforeWaiter;
        private static double skipOpeningInputDeadline;
        private static readonly List<(int Slot, uint Selector, float Frame)> skipResultAudio =
            new List<(int, uint, float)>();
        private static readonly List<int> skipResultGradeRequests = new List<int>();
        public static void RunSkipParityFromCommandLine()
        {
            RunSkipFromCommandLine();
        }

        public static void RunSkipContinuousFromCommandLine()
        {
            RunSkipFromCommandLine();
            skipContinuousProof = true;
            skipPlanWhiteCovers.Clear();
            skipPlanBlackCovers.Clear();
            skipPlanVisibleResults.Clear();
            skipPointerAdvancedScripts.Clear();
            retireSkipCoverBeforeWaiter = Environment.GetEnvironmentVariable("LOVEPLUS_SKIP_TEST_RETIRE_COVER") == "1";
            retiredSkipCoverBeforeWaiter = false;
            skipOpeningInputDeadline = 0;
            skipResultAudio.Clear();
            skipResultGradeRequests.Clear();
        }

        private static void TickSkipParity(LovePlusPersistentSession persistent)
        {
            var canvas = Get<Canvas>("canvas");
            var transition = canvas.GetComponent<LovePlusScreenTransition>();
            if (skipContinuousProof && retireSkipCoverBeforeWaiter && !retiredSkipCoverBeforeWaiter &&
                skipParityStep == 3 && skipContinuousConfirmations == 1 &&
                transition?.Phase == LovePlusScreenTransition.TransitionPhase.Revealing &&
                Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
            {
                // Exercise the frame ordering where the native Image has
                // already been destroyed when the host resumes its waiter.
                var surface = transition.Surface.gameObject;
                transition.Cancel();
                UnityEngine.Object.DestroyImmediate(surface);
                retiredSkipCoverBeforeWaiter = true;
                return;
            }
            if (skipContinuousProof && skipParityStep == 3 && !skipContinuousSleepRequested &&
                skipContinuousConfirmations > 0 && ObserveSkipPlanTransition(transition))
                return;
            if (transition?.IsRunning == true)
            {
                if (skipContinuousSleepRequested && transition.IsSleepTransition &&
                    canvas.transform.Find("Sleep Screen Transition").GetComponent<Image>().color == Color.black)
                    skipContinuousSleepCovered = true;
                return;
            }
            if(EditorApplication.timeSinceStartup<nextInput)return;
            nextInput=EditorApplication.timeSinceStartup+.15;
            var session=Get<LovePlusSkipSession>("skipSession");
            var home=Get<GameObject>("loverHomeRoot");
            if(skipParityStep==6)
            {
                if(session!=null)return;
                if (!VerifySkipRoomReturn()) return;
                Require(ReferenceEquals(persistent,skipParityAnchor)&&home.activeInHierarchy,"RTM owner did not restore.");
                Require(Get<Text>("loverHomeActive").gameObject.activeInHierarchy,"RTM AP did not restore.");
                if (skipContinuousProof)
                {
                    Require(skipContinuousScriptHudChecks > 0 && skipContinuousHudBaselines.Count >= 2,
                        "Skip HUD coverage incomplete: checks=" + skipContinuousHudChecks +
                        ", scriptChecks=" + skipContinuousScriptHudChecks + ", baselines=" + skipContinuousHudBaselines.Count);
                    foreach (var pair in skipContinuousHudBaselines)
                        Require(HudTextStyle(pair.Key) == pair.Value,
                            "Leaving Skip changed an existing RTM/Friend date widget style.");
                    Require(!Get<bool>("skipMailUnavailable"), "A running Skip VM disabled the mail host.");
                }
                Require(JsonConvert.SerializeObject(persistent.Progression.LoverMode.Appointments.CaptureSnapshot())==skipParityAppointments,"Skip modified RTM appointments.");
                Require(File.ReadAllBytes(skipParitySavePath + ".json").SequenceEqual(skipModeReturnDisk),
                    "Switching back to RTM wrote the slot while storage was blocked.");
                Directory.Delete(skipParitySavePath + ".tmp");
                var loaded = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output, "saves")), persistent.SlotName);
                Require(loaded.TryLoad() && loaded.StoryMode.LoverCurrentDay.ElapsedDays == skipParityElapsed &&
                    persistent.StoryMode.LoverCurrentDay.ElapsedDays == skipParityElapsed + 1,
                    "Cold read must retain the prior save while RTM sees the unsaved Skip day.");
                Call("SaveFromUi");
                Require(loaded.TryLoad() && loaded.StoryMode.LoverCurrentDay.ElapsedDays == skipParityElapsed + 1,
                    "Manual Save after switching to RTM did not preserve the Skip day.");
                Debug.Log("LOVEPLUS_SKIP_MODE_SWITCH_MANUAL_SAVE_OK");
                if(skipHandoffBank!=null)
                {
                    VerifySkipTextHandoff();
                    Require(skipTextHandoffs>=2 && lastSkipText.IsDisposed,"Skip text scope survived its VM.");
                }
                Capture("skip-parity-return");
                Require(skipNameBindings > 0, "Original Skip name owner was not tested.");
                Require(!testSkipOuting || skipOutingSelections > 0, "No outing was selected through the common map.");
                Require(!testSkipShop || skipShopPurchases > 0, "No real Skip purchase completed.");
                Require(!testSkipElectronics || skipElectronicsSelections > 0, "No real electronics menu completed.");
                File.WriteAllText(Path.Combine(output,"skip-parity-result.json"),JsonConvert.SerializeObject(new{passed=true,slots=4,manualSave=true,calendarDisabled=true,map=true,skipNameBindings,skipOutingSelections,skipShopPurchases,skipElectronicsSelections,retiredSkipInputChecks,sleep=skipParitySlept,returnWritesOnlyAfterManualSave=true,skipContinuousProof,skipContinuousConfirmations,skipContinuousHudChecks,hudStylesRestored=skipContinuousProof},Formatting.Indented));
                Finish();return;
            }
            Require(session!=null,"Skip room failed or aborted.");
            if(skipParityStep==0)
            {
                Require(home.activeInHierarchy&&Get<GameObject>("loverRoomPageHeader").activeInHierarchy==false,"Skip did not retain the room or leaked options header.");
                Require(!Get<Text>("loverHomeActive").gameObject.activeInHierarchy,"Skip shows AP.");
                Require(!home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>().Single(x=>x.name=="Room Icon btn04").Interactable,"Skip calendar enabled.");
                skipParityAnchor=Get<LovePlusPersistentSession>("skipReturnSession");
                Require(!ReferenceEquals(skipParityAnchor,persistent)&&ReferenceEquals(session.State,persistent.ScenarioState),"Skip room borrowed RTM state.");
                skipParityLive=JsonConvert.SerializeObject(skipParityAnchor.ScenarioState.CaptureSnapshot());
                skipParityAppointments=JsonConvert.SerializeObject(skipParityAnchor.Progression.LoverMode.Appointments.CaptureSnapshot());
                skipParityElapsed=persistent.StoryMode.LoverCurrentDay.ElapsedDays;
                Require(File.ReadAllBytes(Path.Combine(output, "saves", persistent.SlotName + ".json")).SequenceEqual(skipModeEntryDisk),
                    "Entering Skip modified the last manual save.");
                if (skipContinuousProof)
                {
                    VerifySkipDateHud();
                    skipPlanSavedBytes = File.ReadAllBytes(Path.Combine(output, "saves", persistent.SlotName + ".json"));
                    skipPlanSavedRevision = persistent.Revision;
                }
                if (!VerifySkipRoom()) return;
                skipParityMapSlot=Enumerable.Range(0,4).FirstOrDefault(i=>LovePlusSkipPlanState.Categories(session.Plan.Weekday,i).Contains((byte)2));
                Capture("skip-parity-room", testSkipRoom ? VerifySkipRoomGeometry : (Action)null);
                if (testSkipRoom)
                {
                    if (!LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Bar main_btn00")) return;
                    nextInput += 1;
                }
                else Call("ShowSkipSchedule");
                if (skipContinuousProof)
                {
                    var resultRoot = Get<GameObject>("normalResultRoot");
                    var presenter = Get<LovePlusNormalActionResultPresenter>("normalResultPresenter");
                    Get<UnityScenarioAudioSink>("audioPresentation").PlaybackStarted += (bus, entry) =>
                    {
                        if (bus == ScenarioAudioBus.SoundEffect && resultRoot.activeInHierarchy)
                            skipResultAudio.Add((session.Plan.CurrentSlot - 1, entry.selector, presenter.CurrentNativeFrame));
                    };
                }
                skipParityStep=1;return;
            }
            var schedule=Get<GameObject>("loverScheduleRoot");
            if(skipParityStep==1)
            {
                Require(schedule.activeInHierarchy&&schedule.name=="Skip Schedule","Native schedule UI missing.");
                Require(!schedule.GetComponentsInChildren<Text>().Any(x=>x.name=="Action cost"||x.name=="Active"),"Skip schedule shows AP.");
                Capture("skip-parity-schedule");
                skipParityOldSchedule=schedule.GetComponentsInChildren<Button>();
                foreach(var spot in LovePlusSkipOutingMap.Catalogue)
                    session.State.WriteNativeValue(0xa5f60100u+(uint)LovePlusFriendSpotHistoryTable.SpotIndices[spot.Spot],1u|(10u<<8));
                if(testSkipOuting) Get<LovePlusSkipPlanState>("skipScheduleDraft").Select(skipParityMapSlot,2);
                Call("RenderSkipOutingMap",skipParityMapSlot,0);skipParityStep=2;nextInput+=2;return;
            }
            if(skipParityStep==2)
            {
                if(schedule?.activeInHierarchy==true)
                { skipOutingSelections++;skipParityStep=3;return; }
                var map=Get<GameObject>("loverTownMapRoot");
                Require(map?.activeInHierarchy==true,"Skip did not use shared map.");
                var before=JsonConvert.SerializeObject(Get<LovePlusSkipPlanState>("skipScheduleDraft").Capture());
                foreach(var old in skipParityOldSchedule) old.onClick.Invoke();
                Require(JsonConvert.SerializeObject(Get<LovePlusSkipPlanState>("skipScheduleDraft").Capture())==before && map.activeInHierarchy,"Retired schedule changed a map or plan.");
                retiredSkipInputChecks+=skipParityOldSchedule.Length;
                Capture("skip-parity-map",()=>VerifyTownMapRender(map));
                if(testSkipOuting)
                {
                    var spot=testSkipShop ? 9 : testSkipElectronics ? 105 : 1;
                    var control=map.GetComponentsInChildren<Button>().FirstOrDefault(x=>x.name=="Information Confirm")
                        ?? map.GetComponentsInChildren<Button>().FirstOrDefault(x=>x.name=="Lover Outing Choice "+spot)
                        ?? LovePlusMyroomUiInput.AppointmentMapControl(map,spot/100,spot);
                    if(control!=null) TryClick(control);
                    return;
                }
                Call("ReturnFromLoverOutingMap");skipParityStep=3;return;
            }
            if(skipParityStep==3)
            {
                if (skipContinuousSleepRequested)
                {
                    if (session.Plan.Ordinal == 1)
                    {
                        Require(EditorApplication.timeSinceStartup < skipContinuousSleepDeadline,
                            "The visible Sleep button did not dispatch its animated callback.");
                        return;
                    }
                    Require(skipContinuousSleepCovered, "Skip sleep advanced without rendering the black screen.");
                    CompleteSkipParitySleep(session);
                    return;
                }
                if(home.activeInHierarchy)
                {
                    if (skipContinuousProof && skipContinuousConfirmations > 0)
                        Require(session.Plan.IsDayComplete,
                            "Skip stopped after slot " + session.Plan.CurrentSlot +
                            "; a single confirmed plan must continue all remaining actions without reopening the schedule.");
                    Require(session.Plan.CurrentSlot>=skipParitySlot,"Skip lost a completed slot.");
                    if(session.Plan.CurrentSlot!=skipParitySlot)
                    {
                        skipParitySlot=session.Plan.CurrentSlot;skipSlots=skipParitySlot;Capture("skip-parity-slot-"+skipParitySlot);
                        if(skipParitySlot==1)
                        {
                            Require(JsonConvert.SerializeObject(skipParityAnchor.ScenarioState.CaptureSnapshot())==skipParityLive,"Skip leaked before save.");
                            persistent.Save();
                            Require(new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Load(persistent.SlotName).scenario_state!=null,"Skip manual save failed.");
                        }
                    }
                    if(session.Plan.IsDayComplete && !skipParitySlept)
                    {
                        if (skipContinuousProof)
                        {
                            Require(skipContinuousConfirmations == 1 && Enumerable.Range(0, 4).All(session.Plan.Processed),
                                "The continuous plan required another confirmation or left an action unprocessed.");
                            VerifySkipResultAudio(session);
                            Require(skipPointerAdvancedScripts.Count > 0 &&
                                (!retireSkipCoverBeforeWaiter || retiredSkipCoverBeforeWaiter),
                                "Skip did not advance real dialogue by pointer after retiring the cover.");
                            Require(skipPlanVisibleResults.Count > 0 &&
                                skipPlanBlackCovers.Count == skipPlanVisibleResults.Count &&
                                skipPlanWhiteCovers.Count == skipPlanVisibleResults.Count + 1,
                                "Skip must confirm in white, reveal each Estimate from black and exit each in white.");
                            Debug.Log($"LOVEPLUS_SKIP_ESTIMATE_TRANSITIONS_OK white={skipPlanWhiteCovers.Count} black={skipPlanBlackCovers.Count} results={skipPlanVisibleResults.Count}");
                            Call("OnApplicationPause", true);
                            Call("OnApplicationPause", false);
                            var disk = Path.Combine(output, "saves", persistent.SlotName + ".json");
                            Require(persistent.Revision == skipPlanSavedRevision &&
                                File.ReadAllBytes(disk).SequenceEqual(skipPlanSavedBytes),
                                "Skip plan, mail, or pause wrote the slot before manual save.");
                            Call("SaveFromUi");
                            Require(persistent.Revision == skipPlanSavedRevision + 1 &&
                                !File.ReadAllBytes(disk).SequenceEqual(skipPlanSavedBytes),
                                "Skip manual Save did not write the gameplay changes.");
                            Debug.Log("LOVEPLUS_SKIP_PLAN_MANUAL_SAVE_OK");
                        }
                        Call("OpenSkipTelephone");
                        Require(Get<GameObject>("loverTelephoneRoot")?.activeInHierarchy==true,"Terminal Skip telephone was disabled.");
                        Capture("skip-parity-night-phone");Call("StopLoverTelephoneUi");Call("RenderSkipDay",(object)null);
                        if (skipContinuousProof)
                        {
                            if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Bar main_btn00"))
                            {
                                skipContinuousSleepRequested = true;
                                skipContinuousSleepCovered = false;
                                skipContinuousSleepDeadline = EditorApplication.timeSinceStartup + 5;
                            }
                            return;
                        }
                        else Call("StartSkipAction");
                        CompleteSkipParitySleep(session);
                        return;
                    }
                    Call("ShowSkipSchedule");return;
                }
                if(schedule?.activeInHierarchy==true)
                {
                    if (TryClick(Get<Button>("loverPlanConfirm"))) skipContinuousConfirmations++;
                    return;
                }
                if (Get<GameObject>("normalResultRoot").activeInHierarchy) return;
                var runtime=Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                if(runtime != null && !ReferenceEquals(runtime,skipObservedRuntime) && Get<LovePlusLoverPlayerNameSession>("skipVoiceNames")!=null)
                {
                    if (skipContinuousProof) VerifySkipDateHud();
                    Require(ReferenceEquals(runtime.GameState,session.State) && !ReferenceEquals(runtime.GameState,skipParityAnchor.ScenarioState),"Skip VM borrowed RTM state.");
                    if (!Get<bool>("skipMailLimitNotice"))
                    {
                        var skipInteraction = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
                        Require(skipInteraction != null &&
                            ReferenceEquals(runtime.LoverScriptProcess, skipInteraction.Process) &&
                            ReferenceEquals(session.ScriptProcess, skipInteraction.Process) &&
                            ReferenceEquals(runtime.LoverSkinshipHost, skipInteraction.Host) &&
                            Get<LovePlusLoverOrdinaryEventSession>("scheduledEventQueries") != null &&
                            Get<LovePlusPlayerActiveSession>("playerActiveSession") == null &&
                            Get<LovePlusLoverEventArchiveCapture>("scheduledEventArchive") == null,
                            "Skip scheduled scene lost original SkinshipControlOwner/OrdinaryEventSession wiring or leaked RTM Active/Archive owners.");
                    }
                    LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.VerifyBoundSceneNameOwner(Get<UnityScenarioPresentationSink>("scenarioPresentation"),session.State,session.Progression.LoverMode,session.Story.Profile);
                    if(skipHandoffBank!=null)
                    {
                        VerifySkipTextHandoff();
                        Require(lastSkipText==null||lastSkipText.IsDisposed,"An older Skip VM retained its text scope.");
                        lastSkipText=Get<LovePlusLoverDateTextScope>("skipText");
                        var resolver=Get<LovePlusDialogueTextResolver>("dialogueTextResolver");
                        var catalog=LovePlusFriendMailTextCatalog.LoadFromResources();
                        Require(lastSkipText?.UsesSharedNativeBank==true &&
                            resolver.Resolve(catalog.Resolve(0x200,5),false).Text==SkipCandidate &&
                            resolver.Resolve(catalog.Resolve(0x200,43),false).Text==SkipTail,"Skip lost retained native text.");
                        skipTextHandoffs++;
                    }
                    skipObservedRuntime=runtime;skipNameBindings++;
                }
                if(DriveSkipParityOuting(session,runtime))return;
                if (skipContinuousProof && runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue &&
                    Get<GameObject>("dialogueRoot")?.activeInHierarchy == true)
                {
                    var before = skipContinuousHudChecks;
                    VerifySkipDateHud();
                    skipContinuousScriptHudChecks += skipContinuousHudChecks - before;
                    if (skipContinuousCapturedScripts.Add(runtime)) Capture("skip-continuous-script-" + session.Plan.CurrentSlot);
                    var presenter = Get<LovePlusDialoguePresenter>("dialoguePresenter");
                    var advance = Get<Button>("dialogueAdvanceButton");
                    if (skipOpeningInputDeadline == 0) skipOpeningInputDeadline = EditorApplication.timeSinceStartup + 2;
                    Require(!presenter.IsScenarioPaused || EditorApplication.timeSinceStartup < skipOpeningInputDeadline,
                        "Skip revealed the classroom but left dialogue typing and input paused.");
                    if (presenter.IsScenarioPaused) return;
                    skipOpeningInputDeadline = 0;
                    if (presenter.IsScenarioWindowVisible && advance.IsInteractable())
                    {
                        var ticket = runtime.PendingTicket;
                        if (TryClick(advance) && !ReferenceEquals(runtime.PendingTicket, ticket))
                            skipPointerAdvancedScripts.Add(runtime);
                        return;
                    }
                }
                nextInput=0;TickActivities(persistent,home);return;
            }
            if(skipParityStep==5)
            {
                var settingsRoot = Get<GameObject>("loverInventoryRoot");
                if (settingsRoot == null || LovePlusMenuSlide.IsPlaying(settingsRoot.transform)) return;
                var dialog = settingsRoot.GetComponent<LovePlusMyroomSaveDialog>();
                Require(dialog != null && dialog.IsVisible, "Skip return did not show its confirmation.");
                skipParitySavePath=Path.Combine(output,"saves",persistent.SlotName);
                skipModeReturnDisk = File.ReadAllBytes(skipParitySavePath + ".json");
                Directory.CreateDirectory(skipParitySavePath + ".tmp");
                if(TryClick(Get<Canvas>("canvas").GetComponentsInChildren<Button>().Single(x=>x.name=="Myroom Save Yes Button")))skipParityStep=6;
                return;
            }
        }

        private static bool ObserveSkipPlanTransition(LovePlusScreenTransition transition)
        {
            var result = Get<LovePlusNormalActionResultPresenter>("normalResultPresenter");
            var showingResult = Get<GameObject>("normalResultRoot").activeInHierarchy;
            if (transition?.Opacity == 1f)
            {
                if (transition.CurrentColor == LovePlusScreenTransition.TransitionColor.White)
                {
                    if (skipPlanWhiteCovers.Add(transition.Surface) && skipPlanWhiteCovers.Count == 1)
                        Capture("skip-schedule-white");
                }
                else if (showingResult && skipPlanBlackCovers.Add(transition.Surface))
                {
                    Require(result.CurrentNativeFrame == 0, "Skip Estimate animated under the black cover.");
                    if (skipPlanBlackCovers.Count == 1) Capture("skip-estimate-black");
                }
            }
            if (showingResult && transition?.IsRunning != true && result.IsReadyToReveal &&
                skipPlanVisibleResults.Add(Get<LovePlusSkipSession>("skipSession").Plan.CurrentSlot) &&
                skipPlanVisibleResults.Count == 1)
                Capture("skip-estimate-visible");
            return showingResult;
        }

        private static void RecordSkipResultGradeRequest(string message)
        {
            if (host == null || !message.StartsWith("LOVEPLUS_ORIGINAL_AUDIO_ROUTE: requestedBus=SoundEffect,", StringComparison.Ordinal) ||
                Get<GameObject>("normalResultRoot")?.activeInHierarchy != true) return;
            var session = Get<LovePlusSkipSession>("skipSession");
            if (session == null || session.Plan.CurrentSlot == 0) return;
            var slot = session.Plan.CurrentSlot - 1;
            var grade = session.Plan.Grade(slot);
            if (grade >= 0 && grade < 5 &&
                message.Contains($"selector=0x{0x01000366u - grade:x8},"))
                skipResultGradeRequests.Add(slot);
        }

        private static void VerifySkipResultAudio(LovePlusSkipSession session)
        {
            for (var slot = 0; slot < 4; slot++)
            {
                var category = session.Plan.Action(slot).Category;
                var grade = session.Plan.Grade(slot);
                var cues = skipResultAudio.Where(cue => cue.Slot == slot).ToArray();
                if (category < 2 || category > 19 || grade == 5)
                {
                    Require(cues.Length == 0, $"Skip slot {slot} unexpectedly opened a result.");
                    continue;
                }
                var motion = cues.Where(cue => cue.Selector == 0x010003c3u).ToArray();
                var evaluation = cues.Where(cue => cue.Selector ==
                    LovePlusNormalActionResultPresenter.EvaluationAudioForGrade(grade)).ToArray();
                // Mail and the SD motion share the two-voice archive player.
                // The motion cue can replace the grade cue before decoding completes.
                Require(motion.Length == 1 && evaluation.Length == 1 && evaluation[0].Frame > motion[0].Frame &&
                    skipResultGradeRequests.Count(requestSlot => requestSlot == slot) == 1,
                    $"Skip slot {slot}, grade {grade} did not play its result in order.");
                Debug.Log($"LOVEPLUS_SKIP_RESULT_AUDIO_OK slot={slot} grade={grade} " +
                    $"motionFrame={motion[0].Frame:F2} evaluationFrame={evaluation[0].Frame:F2} " +
                    $"selectors={string.Join(",", cues.Select(cue => cue.Selector.ToString("x8")))}");
            }
        }

        private static void CompleteSkipParitySleep(LovePlusSkipSession session)
        {
            skipParitySlept = true;
            Require(session.Plan.Ordinal == 2 && session.Plan.CurrentSlot == 0, "Sleep did not advance the simulated day.");
            if (skipContinuousProof) VerifySkipDateHud();
            Capture("skip-parity-next-day");
            Call("ShowLoverSettingsMenu", true); VerifySkipRoomSettings(true); Capture("skip-parity-settings");
            Call("ConfirmLoverModeSwitch"); skipParityStep = 5;
        }

        private static IEnumerable<object> SkipHudWidgets() => Get<IEnumerable>("scenarioHudInstances").Cast<object>()
            .Concat(new[] { Get<object>("loverHomeHud") }).Where(hud => hud != null).Distinct();

        private static string HudTextStyle(Text text)
        {
            var rect = text.rectTransform;
            return JsonConvert.SerializeObject(new
            {
                text.alignment, text.fontSize, text.horizontalOverflow,
                geometry = new[] { rect.anchorMin.x, rect.anchorMin.y, rect.anchorMax.x, rect.anchorMax.y,
                    rect.pivot.x, rect.pivot.y, rect.anchoredPosition.x, rect.anchoredPosition.y,
                    rect.sizeDelta.x, rect.sizeDelta.y }
            });
        }

        private static void CaptureSkipHudBaselines()
        {
            foreach (var hud in SkipHudWidgets())
            {
                var text = (Text)hud.GetType().GetField("RealDateText").GetValue(hud);
                skipContinuousHudBaselines[text] = HudTextStyle(text);
            }
        }

        private static void VerifySkipDateHud()
        {
            foreach (var hud in SkipHudWidgets())
            {
                var type = hud.GetType();
                var text = (Text)type.GetField("RealDateText").GetValue(hud);
                if (!text.gameObject.activeInHierarchy) continue;
                var badge = (LovePlusHudBadgeGraphic)type.GetField("ModeBadge").GetValue(hud);
                var badgeRect = (RectTransform)badge.transform;
                var right = text.rectTransform.anchoredPosition.x + text.rectTransform.rect.xMax;
                var left = badgeRect.anchoredPosition.x + badgeRect.rect.xMin;
                Require(text.alignment == TextAnchor.MiddleRight && text.fontSize == 11 &&
                    Mathf.Abs(left - right - 4) < .01f,
                    "Skip ordinal is not right-aligned immediately left of its mode icon.");
                skipContinuousHudChecks++;
            }
        }

        private static bool DriveSkipParityOuting(LovePlusSkipSession session, ScenarioRuntime runtime)
        {
            if (testSkipElectronics && LovePlusElectronicsOutingMenu.IsChoice(runtime?.PendingTicket))
            {
                var ticket = runtime.PendingTicket;
                var menu = Get<GameObject>("loverDateMenu");
                Require(menu?.activeInHierarchy == true && menu.name == "Electronics Outing",
                    "Electronics choice has no current panel.");
                var buttons = menu.GetComponentsInChildren<Button>();
                var labels = LovePlusFriendMailTextCatalog.LoadFromResources();
                var choices = buttons.Where(button => button.name.StartsWith("Electronics Choice ")).ToArray();
                var next = buttons.FirstOrDefault(button => button.transform.parent.name == "下一页");
                var first = next == null ? 6 : 1;
                var count = next == null ? 2 : 5;
                Require(choices.Length == count, "Original electronics pagination changed.");
                for (var i = 0; i < count; i++)
                {
                    var choice = first + i;
                    var option = choices.Single(button => button.name == "Electronics Choice " + choice);
                    var label = labels.Resolve(LovePlusElectronicsOutingMenu.TextGroup, choice - 1);
                    Require(!string.IsNullOrWhiteSpace(label) && option.transform.parent.GetComponentsInChildren<Text>()
                        .Any(value => value.text == label), "Electronics choice did not present its original TRB text.");
                }
                if (next != null)
                {
                    Capture("skip-electronics-page-1");
                    if (!TryClick(next)) return true;
                    var current = Get<GameObject>("loverDateMenu");
                    foreach (var option in choices) option.onClick.Invoke();
                    Require(ReferenceEquals(current, Get<GameObject>("loverDateMenu")) &&
                        ReferenceEquals(ticket, runtime.PendingTicket), "Retired electronics page consumed a selection.");
                }
                else
                {
                    Capture("skip-electronics-page-2");
                    if (!TryClick(choices.Single(button => button.name == "Electronics Choice 7"))) return true;
                    Require(!ReferenceEquals(ticket, runtime.PendingTicket), "Electronics pointer did not resume the actual ticket.");
                    skipElectronicsSelections++;
                }
                return true;
            }
            var shopPanel = Get<GameObject>("skipShopRoot");
            if (shopPanel != null && shopPanel.activeInHierarchy)
            {
                Require(session.Shop?.IsPending == true, "Skip shop UI lost its original pending ticket.");
                ExerciseShopPagination(shopPanel, "Skip Shop", session.State);
                shopPanel = Get<GameObject>("skipShopRoot");
                RememberShopInputs(shopPanel);
                Capture("skip-shop");
                var buttons = shopPanel.GetComponentsInChildren<Button>();
                var affordable = buttons.FirstOrDefault(button => button.name.StartsWith("Skip Shop Product ") &&
                    session.Shop.Price(int.Parse(button.name.Substring("Skip Shop Product ".Length))) <= session.Progression.LoverMode.Wallet.balance);
                if (affordable != null)
                {
                    var price = session.Shop.Price(int.Parse(affordable.name.Substring("Skip Shop Product ".Length)));
                    var before = session.Progression.LoverMode.Wallet.balance;
                    if (!TryPurchaseShopProduct(affordable, "Skip Shop")) return true;
                    VerifyRetiredShopInputs("skipShopRoot", session.State);
                    Require(session.Progression.LoverMode.Wallet.balance == before - price, "Actual shop UI failed to deduct its original price.");
                    skipShopPurchases++;
                }
                else TryClick(buttons.Single(button => button.name == "Skip Shop Cancel"));
                return true;
            }
            return false;
        }
    }
}
