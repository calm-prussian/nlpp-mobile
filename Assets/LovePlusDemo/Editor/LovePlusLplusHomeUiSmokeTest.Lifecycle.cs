using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLplusHomeUiSmokeTest
    {
        private static bool lifecycleEnabled, lifecycleEntered;
        private static int lifecycleStep, lifecycleStage, lifecycleErrors, lifecycleFrame;
        private static object lifecyclePending;
        private static Task lifecycleReal, lifecycleWrapped, lifecycleOldWrapped;
        private static TaskCompletionSource<bool> lifecycleGate, lifecycleOldGate;
        private static LovePlusSaveDocument lifecycleBoundary;
        private static readonly List<object> lifecycleEvents = new List<object>();
        private static readonly Exception lifecycleFailure = new IOException("QA current L+ preparation failure");

        private static void ResetLifecycleProof()
        {
            lifecycleEnabled = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_LIFECYCLE") == "1";
            lifecycleEntered = false; lifecycleStep = lifecycleStage = lifecycleErrors = lifecycleFrame = 0;
            lifecyclePending = null; lifecycleReal = lifecycleWrapped = lifecycleOldWrapped = null;
            lifecycleGate = lifecycleOldGate = null; lifecycleBoundary = null; lifecycleEvents.Clear();
        }
        private static object LifecycleResult() => new { enabled = lifecycleEnabled, stage = lifecycleStage,
            expectedErrors = lifecycleErrors, events = lifecycleEvents };
        private static async Task AwaitPreparation(Task original, Task gate)
        { await original.ConfigureAwait(false); await gate.ConfigureAwait(false); }
        private static bool ObserveExpectedLifecycleFailure(string message, LogType type)
        {
            if(!lifecycleEnabled || lifecycleStage!=2 || lifecycleStep!=2 || type!=LogType.Error ||
                !message.StartsWith("LOVEPLUS_LPLUS_FAILED: ",StringComparison.Ordinal) ||
                !message.Contains(lifecycleFailure.Message))return false;
            lifecycleErrors++;return true;
        }
        private static object ReadPending(object pending,string field) => pending.GetType().GetField(field,
            BindingFlags.Public|BindingFlags.Instance).GetValue(pending);
        private static string BoundarySnapshot(LovePlusSaveDocument doc, long revision)
        {
            var restored=LovePlusSaveCodec.Restore(doc);
            return JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(restored.Progression,restored.ScenarioState,
                revision,DateTimeOffset.UnixEpoch,restored.StoryMode));
        }
        private static void CheckLifecycleRelease(LovePlusPersistentSession persistent,bool compareRollback,bool compareDisk=true)
        {
            Require(Get<LovePlusLplusHomeSession>("lplusHomeSession")==null &&
                Get<Coroutine>("lplusScriptCoroutine")==null && Get<ScenarioRuntime>("lplusScriptRuntime")==null &&
                Get<LovePlusLoverDateTextScope>("lplusScriptText")==null &&
                Get<UnityScenarioPresentationSink>("scenarioPresentation").SpecialVoiceResolver==null,
                "L+ cancelled task retained its loader/VM/text/voice owner.");
            Require(persistent.Progression.IsAtEventBoundary && !persistent.HasScheduledEventCheckpoint,
                "L+ cancellation left an active event/checkpoint.");
            var disk=new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Load(persistent.SlotName);
            if(compareDisk)Require(JsonConvert.SerializeObject(disk)==JsonConvert.SerializeObject(lifecycleBoundary),
                "Cancelled/failed preparation changed the saved Home boundary.");
            if(compareRollback)Require(Snapshot(persistent)==BoundarySnapshot(lifecycleBoundary,persistent.Revision),
                "L+ cancellation did not restore the complete entry state/RNG.");
            var before=LovePlusSaveCodec.Restore(lifecycleBoundary).ScenarioState;
            for(uint offset=0;offset<10;offset++)
            {
                var key=LovePlusLplusHomeSession.KnownStateKey+offset;
                var known=before.TryReadNativeValue(key,out var value);
                Require(persistent.ScenarioState.TryReadNativeValue(key,out var actual)==known && (!known || actual==value),
                    "Cancelled L+ owner changed or invented its persistent field: "+key);
            }
            if(!compareDisk)
            {
                var stem=Path.Combine(output,"lifecycle-home-after-failure");
                File.WriteAllText(stem+"-entry.json",JsonConvert.SerializeObject(lifecycleBoundary,Formatting.Indented));
                File.WriteAllText(stem+"-disk.json",JsonConvert.SerializeObject(disk,Formatting.Indented));
                File.WriteAllText(stem+"-current.json",Snapshot(persistent));
            }
        }
        private static bool DriveLifecycleProof(LovePlusPersistentSession persistent,LovePlusLplusHomeSession session,GameObject home)
        {
            if(!lifecycleEnabled || lifecycleStage>=4)return false;
            if(session==null)
            {
                if(lifecycleEntered)
                {
                    Require(lifecycleStage==2 && lifecycleStep==2 && lifecycleErrors==1,
                        "L+ lifecycle task disappeared before its intended boundary.");
                    CheckLifecycleRelease(persistent,false,false);
                    Require(ReferenceEquals(ReadPending(lifecyclePending,"Failure"),lifecycleFailure),
                        "Preparation failure lost its original exception.");
                    Require(lifecycleEvents.Count(e=>e.ToString().Contains("failure-rollback-boundary"))==1,
                        "Current failure skipped its full rollback boundary verification.");
                    lifecycleEvents.Add(new{stage=lifecycleStage,kind="current-load-failure",lplusFieldsPreservedAfterHome=true});
                    lifecycleStage=3;lifecycleEntered=false;lifecycleStep=0;
                }
                if(home?.activeInHierarchy!=true || EditorApplication.timeSinceStartup<nextInput)return true;
                lifecyclePending=null;lifecycleGate=null;lifecycleReal=null;lifecycleWrapped=null;
                if(lifecycleStage<3)
                    Set("lplusEditorScriptPreparation",(Func<Task,Task>)(original=>
                    {
                        Require(lifecycleGate==null,"Overlapping L+ preparation gates.");
                        lifecycleReal=original;lifecycleGate=new TaskCompletionSource<bool>();
                        return lifecycleWrapped=AwaitPreparation(original,lifecycleGate.Task);
                    }));
                else Set("lplusEditorScriptPreparation",null);
                if(!ClickVisibleChoice(Get<Button>("loverHomeLplusButton")))return true;
                lifecycleBoundary=new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Load(persistent.SlotName);
                lifecycleEntered=true;nextInput=EditorApplication.timeSinceStartup+.3;return true;
            }
            if(lifecycleStage==3)
            {
                var runtime=Get<ScenarioRuntime>("lplusScriptRuntime");
                if(runtime?.PendingTicket!=null)
                {
                    var ticket=runtime.PendingTicket;var text=Get<LovePlusLoverDateTextScope>("lplusScriptText");
                    Require(ReferenceEquals(runtime.GameState,persistent.ScenarioState),"Active L+ VM used another task state.");
                    Capture("lifecycle-active-cancel");Call("StopOriginalScenario",false);
                    Require(runtime.Status==ScenarioRuntimeStatus.Faulted && runtime.PendingTicket==null &&
                        runtime.Error is OperationCanceledException && text.IsDisposed,"Actual active L+ cancellation left its VM/text live.");
                    try{runtime.Resume(ticket);throw new InvalidOperationException("Old actual L+ VM accepted its ticket.");}
                    catch(InvalidOperationException error){Require(error.Message!="Old actual L+ VM accepted its ticket.",error.Message);}
                    CheckLifecycleRelease(persistent,true);
                    lifecycleEvents.Add(new{stage=lifecycleStage,kind="actual-active-vm-cancel",ticket= ticket.Kind.ToString(),rollbackPreserved=true});
                    lifecycleStage=4;lifecycleEntered=false;
                    phase=1;guideClicks=voiceCount=entries=settingsStep=0;lastState=-1;
                    nameProbes.Clear();scriptEntries.Clear();scriptClocks.Clear();capturedEntry.Clear();
                    Set("lplusEditorScriptPreparation",null);Call("ShowLoverHome");nextInput=EditorApplication.timeSinceStartup+.3;
                    return true;
                }
            }
            else
            {
                var pending=typeof(LovePlusDemoBootstrap).GetField("lplusPendingScript",Private).GetValue(demo);
                if(pending!=null && lifecycleGate!=null && lifecycleReal.IsCompleted)
                {
                    lifecycleReal.GetAwaiter().GetResult();
                    Require((bool)ReadPending(pending,"Loading") && Get<ScenarioRuntime>("lplusScriptRuntime")==null,
                        "Held preparation published a VM before its resource boundary.");
                    if(lifecycleStep==0)
                    {
                        lifecyclePending=pending;Capture("lifecycle-loading-"+lifecycleStage);
                        if(lifecycleOldGate!=null)
                        {
                            if(lifecycleStage==1)lifecycleOldGate.SetResult(true);
                            else lifecycleOldGate.SetException(new IOException("QA retired L+ preparation failure"));
                        }
                        lifecycleFrame=Time.frameCount;lifecycleStep=1;return true;
                    }
                    if(lifecycleStep==1 && Time.frameCount>lifecycleFrame+2)
                    {
                        Require(ReferenceEquals(pending,lifecyclePending) && !(bool)ReadPending(pending,"Finished"),
                            "Retired preparation completed or replaced the next task.");
                        if(lifecycleOldWrapped!=null)
                        {
                            Require(lifecycleOldWrapped.IsCompleted,"Retired preparation did not finish at its controlled boundary.");
                            if(lifecycleStage==2){Require(lifecycleOldWrapped.IsFaulted,"Retired failure did not reach the actual asynchronous task.");_ = lifecycleOldWrapped.Exception;}
                        }
                        if(lifecycleStage<2)
                        {
                            Call("StopOriginalScenario",false);CheckLifecycleRelease(persistent,true);
                            lifecycleEvents.Add(new{stage=lifecycleStage,kind="loading-cancel",rollbackPreserved=true,oldCompletionIgnored=true});
                            lifecycleOldGate=lifecycleGate;lifecycleOldWrapped=lifecycleWrapped;
                            lifecycleStage++;lifecycleStep=0;lifecycleEntered=false;
                            Call("ShowLoverHome");nextInput=EditorApplication.timeSinceStartup+.3;return true;
                        }
                        lifecycleStep=2;
                        Set("lplusEditorStopped",(Action)(()=>
                        {
                            Set("lplusEditorStopped",null);CheckLifecycleRelease(persistent,true);
                            File.WriteAllText(Path.Combine(output,"lifecycle-failure-rollback.json"),Snapshot(persistent));
                            lifecycleEvents.Add(new{stage=lifecycleStage,kind="failure-rollback-boundary",fullStateAndDiskPreserved=true});
                        }));
                        lifecycleGate.SetException(lifecycleFailure);return true;
                    }
                    return true;
                }
            }
            if(EditorApplication.timeSinceStartup<nextInput)return true;
            var buttons=Get<Canvas>("canvas").GetComponentsInChildren<Button>().Where(b=>b.IsActive()&&b.IsInteractable()).ToArray();
            var guide=buttons.FirstOrDefault(b=>b.name=="Lplus Guide Continue"||b.name=="Lplus Notification Continue");
            if(guide!=null){if(ClickVisibleChoice(guide))nextInput=EditorApplication.timeSinceStartup+.15;return true;}
            var vm=Get<ScenarioRuntime>("lplusScriptRuntime");
            if(vm?.PendingTicket?.Kind==ScenarioTicketKind.Dialogue){Call("OnScenarioAdvance");nextInput=EditorApplication.timeSinceStartup+.15;}
            return true;
        }
        private static bool activityBoundary;
        private static int activityBoundaryStep;
        private static double activityBoundaryDeadline;
        private static double activityBoundaryStarted, activityBoundaryAbsentSince;
        private static bool activityBoundaryDwell;
        private static bool activityBoundaryTimer;
        private static int activityBoundaryTimerStep;

        private static void ResetActivityBoundary()
        {
            activityBoundary = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_ACTIVITY_BOUNDARY") == "1";
            activityBoundaryStep = 0;
            activityBoundaryDwell = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_ACTIVITY_DWELL") == "1";
            activityBoundaryAbsentSince = 0;
            activityBoundaryTimer = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_ACTIVITY_TIMER") == "1";
            activityBoundaryTimerStep = 0;
        }
        private static object ActivityBoundaryResult() => new {enabled=activityBoundary,
            dwell=activityBoundaryDwell,timer=activityBoundaryTimer,step=activityBoundaryStep,
            isolatedPhoneSave=!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_SAVE_SOURCE"))};

        private static bool DriveActivityBoundary(LovePlusLplusHomeSession session, GameObject home)
        {
            if (!activityBoundary) return false;
            if (session == null)
            {
                if (activityBoundaryStep == 3 && home.activeInHierarchy &&
                    !Get<LovePlusScreenTransition>("lplusTransition").IsRunning)
                { phase = 4; Capture("activity-boundary-returned"); Finish(); }
                return activityBoundaryStep != 0;
            }
            if (activityBoundaryStep == 0)
            {
                if (activityBoundaryTimerStep == 1)
                {
                    var menu = Get<LovePlusLplusToolPanel>("lplusToolsPanel").Menu;
                    menu.Select(1); menu.Select(9); menu.SetClockFields(1,0,0); menu.ConfirmClock();
                    activityBoundaryTimerStep = 2;
                    return true;
                }
                if (activityBoundaryTimerStep == 2 && session.NativeState == 17) return true;
                if (activityBoundaryTimerStep == 0 && (!session.CanExit || !Get<bool>("lplusEntryRevealed") ||
                    Get<LovePlusScreenTransition>("lplusTransition").IsRunning)) return false;
                Require(fixtureClock.HasValue && session.Current.Activity == 9,
                    "Activity boundary fixture must begin at the real break activity9.");
                if (activityBoundaryTimer && activityBoundaryTimerStep == 0)
                {
                    var presenter = Get<LovePlusDialoguePresenter>("dialoguePresenter");
                    if (!presenter.AutoModeEnabled)
                        Get<Canvas>("canvas").GetComponentsInChildren<Button>(true).Single(x => x.name == "Auto Mode Button").onClick.Invoke();
                    Require(session.RequestTools(), "Real L+ timer menu could not open.");
                    activityBoundaryTimerStep = 1;
                    return true;
                }
                if (activityBoundaryTimer) Require(session.TimeTools.TimerEnabled, "Timer confirmation did not enable the actual timer.");
                Capture("activity-boundary-before");
                activityBoundaryStarted = EditorApplication.timeSinceStartup;
                if (activityBoundaryDwell)
                {
                    var start = fixtureClock.Value;
                    Func<DateTime> clock = () => start.AddSeconds(EditorApplication.timeSinceStartup - activityBoundaryStarted);
                    Set("lplusEditorClock",clock); Set("loverEditorClock",clock);
                    var presenter = Get<LovePlusDialoguePresenter>("dialoguePresenter");
                    if (!presenter.AutoModeEnabled)
                        Get<Canvas>("canvas").GetComponentsInChildren<Button>(true).Single(x => x.name == "Auto Mode Button").onClick.Invoke();
                }
                else fixtureClock = new DateTime(2026,11,20,13,2,0);
                activityBoundaryStep = 1; activityBoundaryDeadline = EditorApplication.timeSinceStartup + (activityBoundaryDwell ? 340 : activityBoundaryTimer ? 90 : 20);
                return true;
            }
            if (activityBoundaryStep == 3) return true;
            var actor = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            var screen = Get<UnityScenarioScreenSink>("screenPresentation");
            if (activityBoundaryStep == 1)
            {
                if (session.Current.Clock >= new DateTime(2026,11,20,13,2,0) && session.Current.Activity == 7 &&
                    (session.CanExit || session.CanEndConversation) &&
                    actor.HasVisiblePublishedAppearance && !actor.IsAppearanceLoading && !actor.IsMotionStartPending &&
                    !screen.IsFading && screen.OverlayAlpha < .01f)
                {
                    Capture("activity-boundary-after");
                    var footer = Get<LovePlusLplusHomePanel>("lplusHomePanel").Root.GetComponentsInChildren<Button>()
                        .Where(x => x.name is "Lplus Exit" or "Lplus Tools").ToArray();
                    Require(footer.Length == 2 && footer.All(x => x.IsInteractable()), "Activity transition did not restore its input menu.");
                    var exit = footer.Single(x => x.name == "Lplus Exit");
                    if (ClickVisibleChoice(exit) && session.IsReturningHome) activityBoundaryStep = 3;
                }
                else
                {
                    if (!actor.HasVisiblePublishedAppearance && !actor.IsAppearanceLoading)
                    { if (activityBoundaryAbsentSince == 0) activityBoundaryAbsentSince = EditorApplication.timeSinceStartup; }
                    else activityBoundaryAbsentSince = 0;
                    if (EditorApplication.timeSinceStartup <= activityBoundaryDeadline &&
                        (activityBoundaryAbsentSince == 0 || EditorApplication.timeSinceStartup - activityBoundaryAbsentSince < 20)) return true;
                    Capture("activity-boundary-stuck");
                    throw new InvalidOperationException("Activity9→7 failed: state=" + session.NativeState +
                        " step=" + typeof(LovePlusLplusHomeSession).GetField("step",Private).GetValue(session) +
                        " root=" + Get<GameObject>("characterRoot").activeSelf +
                        " visible=" + actor.HasVisiblePublishedAppearance + " loading=" + actor.IsAppearanceLoading +
                        " motionPending=" + actor.IsMotionStartPending + " fade=" + screen.IsFading + "/" + screen.OverlayAlpha +
                        " VM=" + Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime?.PendingTicket);
                }
                return true;
            }
            return true;
        }
    }
}
