using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLplusTimeToolsUiSmokeTest
    {
        private static bool appearanceOnly;
        private static bool cameraLifecycleVerified;
        private static bool appearanceSelectionHooked;
        private static int appearanceStage;
        private const string AppearanceProofScope = "Controlled completed relationship/RTC/battery and one explicitly selected keyword1469 fixture at already-reached state13/step0. Actual Home/guide, catalog-selected formal script and real END/feedback8, formal Bootstrap Lover13 producer, actual renderer load/cache/committed descriptor, normal idle exit/save/reload. No injected state, completion, growth, enabled reward, arbitrary touch-topic UI or Dpad input. Does not prove natural keyword/recognition/reward qualification. No Android/device proof.";

        private static void TickAppearanceProof(LovePlusLplusHomeSession session,LovePlusPersistentSession persistent)
        {
            if(appearanceStage==0)
            {
                if (!appearanceSelectionHooked)
                {
                    //EditorApplication.update can miss the one-frame step0.
                    //Observe it immediately before the actual game tick using
                    //the existing clock seam, returning the unchanged clock.
                    var actualClock = session.ConversationMonotonicClock;
                    session.ConversationMonotonicClock = () =>
                    {
                        var now = actualClock();
                        var step = (int)typeof(LovePlusLplusHomeSession).GetField("step", Private).GetValue(session);
                        if (appearanceStage == 13 && session.NativeState == 13 && step == 0 &&
                            !session.Conversation.IsPlaying && session.Conversation.CurrentId == -1)
                        {
                            typeof(LovePlusLplusKeywordSession).GetProperty("CurrentId").SetValue(session.Conversation, (short)1469);
                            events.Add(new { kind = "controlled-keyword1469-selection", frame = Time.frameCount,
                                scope = "selection fixture at actual state13/step0; unchanged live monotonic clock" });
                            appearanceStage = 1;
                        }
                        return now;
                    };
                    appearanceSelectionHooked = true;
                }
                //The ordinary idle task need not have any keyword. Enter its
                //real menu/request path first; no state transition is forced.
                if(ClickName("Lplus Tools"))appearanceStage=10;else DriveDialogue();return;
            }
            if(appearanceStage==10) {if(ClickName("Lplus Tool Item 1"))appearanceStage=11;return;}
            if(appearanceStage==11) {if(ClickName("Lplus Tool Item 9"))appearanceStage=12;return;}
            if(appearanceStage==12) {if(ClickName("Lplus Tool Clock Apply"))appearanceStage=13;return;}
            if(appearanceStage==13)
            {
                DriveDialogue();return;
            }
            if(appearanceStage==1)
            {
                var proof=scripts.FirstOrDefault(p=>p.Keyword==1469);
                var screen = Get<UnityScenarioScreenSink>("screenPresentation");
                if(proof?.Ended!=true||session.ContextChangeRequested||
                    Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").IsAppearanceLoading ||
                    Get<LovePlusStartupSequenceController>("startupSequence").IsLoading || screen.IsFading || screen.OverlayAlpha > .01f)
                { DriveDialogue();return; }
                Need(proof.CompletedEventObserved&&proof.Feedback.Contains("8:0"),"Actual109 script END did not produce original feedback8.");
                var host=typeof(LovePlusLplusHomeSession).GetField("host",Private).GetValue(session);
                var cache=(LovePlusLplusAppearanceCache)host.GetType().GetField("appearanceCache",Private).GetValue(host);
                var cached=cache.Capture();var fashion=Get<LovePlusFashionPresentationController>("fashionPresentation");
                var committed=fashion.CaptureCommittedCoordinateAppearance((uint)girl);
                Need(cached.Cloth[0]>=0&&committed!=null&&cached.ToNativeDescriptor().SequenceEqual(committed.ToNativeDescriptor()),
                    "Loaded model descriptor did not come from the exact private Girl cache.");
                Need(Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").HasVisiblePublishedAppearance,
                    "Alternate coordinate never published a visible loaded actor.");
                events.Add(new {kind="actual-alternate-coordinate-ready",frame=Time.frameCount,body=cached.Cloth[0],
                    variant=cached.Variants[0],cached=Hex(cached.ToNativeDescriptor()),fashion=Hex(fashion.CaptureCoordinateAppearance((uint)girl).ToNativeDescriptor())});
                Capture("alternate-outfit-ready");appearanceStage=2;return;
            }
            if(appearanceStage==2)
            {
                if(!session.CanExit||!ClickName("Lplus Exit")) { DriveDialogue();return; }
                events.Add(new {kind="actual-idle-exit-click",frame=Time.frameCount,clock});appearanceStage=3;return;
            }
            //Completion/save can retire the task before the next phase2
            //dispatch; this branch is reached through the shared outer hook.
        }
        private static void VerifyAppearanceReload(LovePlusPersistentSession persistent)
        {
            Need(persistent.Progression.IsAtEventBoundary&&!persistent.HasScheduledEventCheckpoint,"L+ appearance exit did not commit.");
            var disk=new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Load(persistent.SlotName);
            var restored=LovePlusSaveCodec.Restore(disk);resultPayload=restored.ScenarioState.LplusShared.ToNativePayload();
            Need(resultPayload.SequenceEqual(persistent.ScenarioState.LplusShared.ToNativePayload()),"Appearance exit shared owner not saved.");
            var before=Snapshot(persistent);Need(persistent.TryLoad()&&Snapshot(persistent)==before,"Appearance exit save/reload changed state/RNG.");
            Need(scripts.Any(p=>p.Keyword==1469&&p.Ended)&&guideClicks==6,"Controlled appearance script/guide coverage missing.");
            events.Add(new {kind="actual-appearance-exit-save-reload",frame=Time.frameCount,clock});
            Capture("alternate-returned-saved-reloaded");Finish();
        }
    }
}
