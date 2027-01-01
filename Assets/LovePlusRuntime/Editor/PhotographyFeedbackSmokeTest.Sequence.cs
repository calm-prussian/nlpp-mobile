using System;using System.Collections.Generic;using System.IO;using System.Linq;using Newtonsoft.Json.Linq;using UnityEngine; namespace LovePlus.Scenario.Editor { public static partial class PhotographyFeedbackSmokeTest {
private static void VerifySequence(string root){int n=0;foreach(var r in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_feedback_sequence_native.json")))["rows"]){var s=new LovePlusPhotographyFeedback((int)r["girl"],0,2,8,180);foreach(var f in r["frames"]){if((int)f["event"]>0)s.Recognize((int)f["event"]-1);var o=s.Step(new LovePlusPhotographyFeedback.Input{Seconds=1f/60,HeadMatrix=new float[]{1,0,0,0,0,1,0,150,0,0,1,0,0,0,0,1},HipPosition=new float[]{0,150,0},CameraPosition=new float[]{0,150,200},CameraTarget=new float[]{0,150,0},Model=new LovePlusPhotographyActionWait.ModelStatus(true,true,true)});var c=s.Clock;var timers=new[]{c.Elapsed,c.Remaining,c.SpeechCooldown,c.ActionTimer,c.FaceTimer,c.HeadAim,c.ChestAim,c.HipAim,c.NotFacing,c.StableObservation,c.UnraisedChest,c.CameraModeTime,c.ActionDelay,c.SecondaryDelay,c.BaselineDelay};if(s.Action.NextAction!=(int)f["action"]||s.Action.CurrentAction!=(int)f["current"]||s.Action.Counter!=(uint)f["counter"]||s.Emotion.Value!=(int)f["emotion"]||s.Action.HeadState!=(int)f["head"]||s.Action.EyeState!=(int)f["eyes"]||!s.Decision.Flags.SequenceEqual(f["flags"].Values<byte>())||!timers.SequenceEqual(f["timers"].Values<float>())||!s.Voices.CaptureVoices().SequenceEqual(f["voices"].Values<int>()))throw new Exception("girl="+r["girl"]+"\n"+f+"\nactual action="+s.Action.NextAction+" current="+s.Action.CurrentAction+" counter="+s.Action.Counter+" emotion="+s.Emotion.Value+" head="+s.Action.HeadState+" eyes="+s.Action.EyeState+" timers="+string.Join(",",timers)+" flags="+string.Join(",",s.Decision.Flags)+" voices="+string.Join(",",s.Voices.CaptureVoices()));n++;}}Debug.Log("SEQUENCE "+n+" PASS");}
private static void VerifyFinish(string root){int n=0;foreach(var r in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_feedback_finish_native.json")))["rows"]){var s=new LovePlusPhotographyIdle.State{Counter=(uint)r["counter"],NextAction=(int)r["action"]+((int)r["pose"]==6?0:1000)};var e=r["initial"];var o=LovePlusPhotographyFinish.Advance(s,(int)r["girl"],(int)r["personality"],(int)r["reaction"],(int)r["pose"],(bool)r["camera_below_hip"],false);var calls=new JArray(o.Commands.Select(c=>new JArray("0x"+c.NativeAddress.ToString("x"),new JArray(c.Arguments))));var expected=new JArray(e["calls"].Where(c=>(string)c[0]!="0x6db3d8"));if(s.Counter!=(uint)e["counter"]||s.CurrentAction!=(int)e["current"]||s.NextAction!=(int)e["next"]||s.SpeechCooldown!=(float)e["timer20"]||s.ActionTimer!=(float)e["timer24"]||o.Voice!=(int)e["voice"]||(o.Ended??false)!=((int)e["ended"]!=0)||!new[]{s.HeadState,s.EyeState,s.BodyState,s.BodyTurn}.SequenceEqual(e["head_states"].Values<int>())||!JToken.DeepEquals(calls,expected))throw new Exception("row "+n+"\n"+r+"\nactual="+s.Counter+" next="+s.NextAction+" timer="+s.ActionTimer+" voice="+o.Voice+" heads="+string.Join(",",new[]{s.HeadState,s.EyeState,s.BodyState,s.BodyTurn})+" calls="+calls);n++;}Debug.Log("FINISH "+n+" PASS");}
private static void VerifyAim(string root){foreach(var r in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_feedback_aim_native.json")))["rows"]){var center=r["center"].Values<float>().ToArray();var m=new float[]{1,0,0,center[0],0,1,0,center[1]-10,0,0,1,center[2],0,0,0,1};bool actual=LovePlusPhotographyAim.Observe(r["origin"].Values<float>().ToArray(),r["target"].Values<float>().ToArray(),new[]{m,m,m})[0];if(actual!=((int)r["hits"][0]!=0))throw new Exception("Native1ce458 ray differs: "+r);} Debug.Log("AIM35 PASS");}
private static void VerifyLifecycle(){foreach(int reason in new[]{0,1,2}){var s=new LovePlusPhotographyFeedback(0,0,2,8,reason==0?0u:180u);var life=new LovePlusPhotographyLifecycle();if(reason==2)life.RequestFinish();bool requested=false;for(int frame=0;frame<1200&&!life.IsCompleted;frame++){s.Step(new LovePlusPhotographyFeedback.Input{Seconds=1f/60,HeadMatrix=new float[]{1,0,0,0,0,1,0,150,0,0,1,0,0,0,0,1},HipPosition=new float[]{0,150,0},CameraPosition=new float[]{0,150,200},CameraTarget=new float[]{0,150,0},Model=new LovePlusPhotographyActionWait.ModelStatus(true,true,true)});life.Advance(1f/60,s,reason==1?0:5,false,requested);requested=life.CloseRequested;}if(!life.IsCompleted||!requested||s.ActionNumber!=(reason==0?409:reason==1?419:429))throw new Exception("Photography lifecycle did not drain: "+reason+" phase="+life.Phase+" action="+s.ActionNumber);}Debug.Log("LIFECYCLE timeout/film/end PASS");}
private static void VerifyCloseRangeAndPose67SpecialBody()
{
    var expected502Voices = new[] { new[] { 10006, 25000, 25043 }, new[] { 38238, 53222, 53120 }, new[] { 66819, 81318, 81321 } };
    var expected503Voice = new[] { 25042, 53199, 61647 };
    for (var girl = 0; girl < 3; girl++)
    {
        foreach (var pose in new[] { 6, 7 })
        {
            var fb = new LovePlusPhotographyFeedback(girl, 0, 2, pose, 180, specialBody: (girl % 3) + 1, bodyStrength: 3);
            fb.Action.NextAction = 500;
            var sawFadeOut502 = false; var sawFadeIn502 = false; var sawVoice502 = false;
            var sawVoice503 = false; var sawFadeOut504 = false; var sawFadeIn504 = false;
            for (var frame = 0; frame < 900; frame++)
            {
                var step = fb.Step(new LovePlusPhotographyFeedback.Input
                {
                    Seconds = 1f / 60f,
                    HeadMatrix = new float[] { 1, 0, 0, 0, 0, 1, 0, 150, 0, 0, 1, 0, 0, 0, 0, 1 },
                    HipPosition = new float[] { 0, 150, 0 },
                    CameraPosition = new float[] { 0, 150, 75 },
                    CameraTarget = new float[] { 0, 150, 0 },
                    Model = new LovePlusPhotographyActionWait.ModelStatus(true, true, true, motion1169Ready: true, motion1170Ready: true),
                });
                if (step.WhiteFadeOut == true && step.WhiteFadeMilliseconds == 500 && !sawFadeIn502) sawFadeOut502 = true;
                if (step.WhiteFadeOut == false && step.WhiteFadeMilliseconds == 1083) sawFadeIn502 = true;
                if (step.Voice >= 0 && expected502Voices[girl].Contains(step.Voice)) sawVoice502 = true;
                if (step.Voice == expected503Voice[girl]) sawVoice503 = true;
                if (sawVoice503 && step.WhiteFadeOut == true && step.WhiteFadeMilliseconds == 500) sawFadeOut504 = true;
                if (sawFadeOut504 && step.WhiteFadeOut == false && step.WhiteFadeMilliseconds == 500) sawFadeIn504 = true;
                if (sawFadeIn504 && !fb.Suspended && fb.Action.NextAction == 0) break;
            }
            if (!sawFadeOut502 || !sawFadeIn502 || !sawVoice502 || !sawVoice503 || !sawFadeOut504 || !sawFadeIn504 || fb.Suspended)
                throw new Exception($"Close-range 500..504 chain failed for girl={girl} pose={pose}");
        }
    }
    Debug.Log("CLOSE RANGE 500..504 + POSE 6/7 SPECIAL BODY PASS");
}
private static void VerifyBlowAndStartleActions()
{
    // Issue #49 regression: Task88 live microphone actions 380->381->382 (1.5s sustained
    // blow amplitude) and 330->331 (word #15 'ワ'/'哇' + amplitude), across all 3 heroines,
    // all 4 reactions (difficulty 4->0, 3->1, 2->2, 0->3), normal/New-Year poses (0, 8) and
    // close-up poses (6, 7), plus front vs behind-body (Flag 0x4e) and Rinko motion 71.
    var difficultiesForReaction = new[] { 4, 3, 2, 0 };
    var sawRinkoMotion71 = false;
    var neneNormalReact1Voices = new HashSet<int>();
    var neneCloseReact1Voices = new HashSet<int>();
    for (var girl = 0; girl < 3; girl++)
    {
        foreach (var pose in new[] { 0, 6, 7, 8 })
        {
            var closePose = pose == 6 || pose == 7;
            for (var reaction = 0; reaction < 4; reaction++)
            {
                var difficulty = difficultiesForReaction[reaction];

                // 1. 330 -> 331 -> Idle (word #15 'ワ' / zeroBasedId 14 + EventFifteenWithAmplitude)
                var startle = new LovePlusPhotographyFeedback(girl, 0, difficulty, pose, 180);
                startle.Decision.Flags[0] = 2; // Steady-state camera-aware session (prevents initial action-10 greeting override).
                if (startle.Emotion.Reaction() != reaction)
                    throw new Exception($"Expected reaction {reaction}, got {startle.Emotion.Reaction()}");
                var seqBefore = startle.RecognitionSequence;
                startle.Recognize(14);
                var saw330 = false; var saw331 = false; var returnedFrom331 = false;
                for (var frame = 0; frame < 300; frame++)
                {
                    var step = startle.Step(new LovePlusPhotographyFeedback.Input
                    {
                        Seconds = 1f / 60f,
                        HeadMatrix = new float[] { 1, 0, 0, 0, 0, 1, 0, 150, 0, 0, 1, 0, 0, 0, 0, 1 },
                        HipPosition = new float[] { 0, 150, 0 },
                        CameraPosition = new float[] { 0, 150, 200 },
                        CameraTarget = new float[] { 0, 150, 0 },
                        LoadedDateRecordCount = pose < 6 ? (byte?)0 : null,
                        EventFifteenWithAmplitude = frame == 0,
                        Model = new LovePlusPhotographyActionWait.ModelStatus(true, true, true),
                    });
                    if (startle.Action.CurrentAction == 330 && step.Face == 6)
                    {
                        if (step.BeforeMotions.Count == 0 || step.BeforeMotions[0].Selector != (closePose ? 1335 : 36))
                            throw new Exception($"330 motion mismatch for girl={girl} pose={pose}");
                        saw330 = true;
                    }
                    if (startle.ActionNumber == 331) saw331 = true;
                    if (saw331 && (startle.ActionNumber == 20 || startle.ActionNumber == 40 || startle.ActionNumber == 110 || startle.ActionNumber == 120))
                    {
                        returnedFrom331 = true;
                        break;
                    }
                }
                if (!saw330 || !saw331 || !returnedFrom331 ||
                    startle.RecognitionSequence != seqBefore + 1 ||
                    startle.LastRecognitionAction != 330 || startle.LastRecognitionVoice < 0)
                    throw new Exception($"330->331 startle chain failed for girl={girl} pose={pose} reaction={reaction}");

                // 2. 380 -> 381 -> 382 -> Idle (SustainedAmplitude, both front cameraZ=200 and behind-body cameraZ=-200)
                foreach (var behindBody in new[] { false, true })
                {
                    for (var pass = 0; pass < (behindBody ? 1 : 5); pass++)
                    {
                        var wind = new LovePlusPhotographyFeedback(girl, 0, difficulty, pose, 180);
                        wind.Decision.Flags[0] = 2;
                        wind.Action.Counter = (uint)(3 + pass);
                        var recSeqBefore = wind.RecognitionSequence;
                        var saw380 = false; var saw381Recovery = false; var saw382 = false; var returnedFromWind = false;
                        for (var frame = 0; frame < 300; frame++)
                        {
                            var step = wind.Step(new LovePlusPhotographyFeedback.Input
                            {
                                Seconds = 1f / 60f,
                                HeadMatrix = new float[] { 1, 0, 0, 0, 0, 1, 0, 150, 0, 0, 1, 0, 0, 0, 0, 1 },
                                HipPosition = new float[] { 0, 150, 0 },
                                CameraPosition = new float[] { 0, 150, behindBody ? -200f : 200f },
                                CameraTarget = new float[] { 0, 150, 0 },
                                LoadedDateRecordCount = pose < 6 ? (byte?)0 : null,
                                SustainedAmplitude = frame == 0,
                                Model = new LovePlusPhotographyActionWait.ModelStatus(true, true, true),
                            });
                            if (wind.Action.CurrentAction == 380 && step.Face == (reaction == 0 ? 33 : 30))
                            {
                                var m = step.BeforeMotions.Count > 0 ? step.BeforeMotions[0].Selector : -1;
                                if (closePose ? m != 1174 : (m != 1163 && m != 1164))
                                    throw new Exception($"380 motion mismatch for girl={girl} pose={pose}: {m}");
                                saw380 = true;
                            }
                            if (saw380 && wind.ActionNumber == 382 && step.Face == (reaction == 0 ? 25 : (reaction == 3 ? 12 : 21)))
                            {
                                if (step.BeforeMotions.Count == 0 || step.BeforeMotions[0].Selector != (closePose ? 1173 : 15))
                                    throw new Exception($"381 recovery motion mismatch for girl={girl} pose={pose}");
                                saw381Recovery = true;
                                if (girl == 1 && reaction == 0 && step.AfterMotions.Any(m => m.Selector == 71))
                                    sawRinkoMotion71 = true;
                                if (girl == 2 && reaction == 1 && step.Voice >= 0)
                                {
                                    if (closePose) neneCloseReact1Voices.Add(step.Voice);
                                    else neneNormalReact1Voices.Add(step.Voice);
                                }
                            }
                            if (wind.ActionNumber == 382) saw382 = true;
                            if (saw380 && (wind.ActionNumber == 20 || wind.ActionNumber == 40 || wind.ActionNumber == 110 || wind.ActionNumber == 120))
                            {
                                returnedFromWind = true;
                                break;
                            }
                        }
                        if (!saw380 || !returnedFromWind || wind.RecognitionSequence != recSeqBefore)
                            throw new Exception($"380 wind chain failed for girl={girl} pose={pose} reaction={reaction} behind={behindBody}");
                        if (behindBody && (saw381Recovery || saw382))
                            throw new Exception($"381 behind-body failed to shortcut to Idle for girl={girl} pose={pose}");
                        if (!behindBody && (!saw381Recovery || !saw382))
                            throw new Exception($"381->382 front recovery did not run for girl={girl} pose={pose} reaction={reaction}");
                    }
                }
            }
        }
    }
    if (!sawRinkoMotion71)
        throw new Exception("Rinko 381 reaction 0 voices 37062/37063 never emitted post-motion 71.");
    for (var frame = 0; frame < 5; frame++)
    {
        var st = new LovePlusPhotographyIdle.State { Counter = (uint)frame, NextAction = 1381 };
        var outNormal = LovePlusPhotographyActionWait.Advance(st, 2, 1, 8, 0, true, false, false,
            new LovePlusPhotographyActionWait.ModelStatus(true, true, true), bodyFacing: false);
        neneNormalReact1Voices.Add(outNormal.Voice);
        var stClose = new LovePlusPhotographyIdle.State { Counter = (uint)frame, NextAction = 381 };
        var outClose = LovePlusPhotographyActionWait.Advance(stClose, 2, 1, 6, 0, true, false, false,
            new LovePlusPhotographyActionWait.ModelStatus(true, true, true), bodyFacing: false);
        neneCloseReact1Voices.Add(outClose.Voice);
    }
    if (neneNormalReact1Voices.Contains(81359) || !neneCloseReact1Voices.Contains(81359))
        throw new Exception("Nene 381 reaction 1 close vs normal pose candidate table mismatch.");
    Debug.Log("BLOW 380..382 + STARTLE 330..331 PASS");
}
}}