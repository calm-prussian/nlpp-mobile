using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static partial class PhotographyFeedbackSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_PHOTOGRAPHY_FEEDBACK_PASS");
        }
        public static void RunAll(string root)
        {
            var skippedFixtures = 0;
            void RunFixture(string relativePath, Action<string> check)
            {
                if (File.Exists(Path.Combine(root, relativePath))) check(root);
                else skippedFixtures++;
            }
            RunFixture("tools/data/photography_gaze_clock_native.json", VerifyGaze);
            RunFixture("tools/data/photography_frame_clock_native.json", VerifyFrameClock);
            RunFixture("tools/data/photography_baseline_native.json", VerifyBaseline);
            RunFixture("tools/data/photography_voice_queue_native.json", VerifyVoiceQueue);
            RunFixture("tools/data/photography_voice_bank_native.json", VerifyVoiceBank);
            RunFixture("tools/data/photography_speech_plans_native.json", VerifySpeechPlans);
            RunFixture("tools/data/photography_decision_native.json", VerifyDecision);
            RunFixture("tools/data/photography_feedback_sequence_native.json", VerifySequence);
            RunFixture("tools/data/photography_feedback_3d_native.json", Verify3DSequence);
            RunFixture("tools/data/photography_body_native.json", VerifyBody);
            VerifyBodySettings(root, ref skippedFixtures);
            RunFixture("tools/data/photography_feedback_finish_native.json", VerifyFinish);
            RunFixture("tools/data/photography_feedback_aim_native.json", VerifyAim);
            if (skippedFixtures > 0)
                Debug.Log($"PHOTOGRAPHY FEEDBACK NATIVE FIXTURES SKIPPED: {skippedFixtures} omitted proof JSON file(s)");
            VerifyLifecycle();
            VerifyCloseRangeAndPose67SpecialBody();
            VerifyBlowAndStartleActions();
        }
        private static void VerifyGaze(string root)
        {
            int n=0;foreach(var r in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_gaze_clock_native.json")))["rows"]){int h=(int)r["head"],e=(int)r["eyes"];float ht=(float)r["timer"],et=ht;uint c=(uint)r["counter"];LovePlusPhotographyGazeClock.Advance(ref h,ref ht,ref e,ref et,ref c,(float)r["delta"]);var a=r["after"];if(h!=(int)a["head"]||e!=(int)a["eyes"]||ht!=(float)a["head_timer"]||et!=(float)a["eye_timer"]||c!=(uint)a["counter"])throw new Exception(r+"\nactual "+h+" "+ht+" "+e+" "+et+" "+c);n++;}Debug.Log("GAZE "+n+" PASS");
        }
        private static void VerifyFrameClock(string root)
        {
            int n=0;foreach(var r in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_frame_clock_native.json")))["rows"]){var b=r["before"];var a=b["clocks"].Values<float>().ToArray();var s=new LovePlusPhotographyFrameClock{Elapsed=a[0],Remaining=a[1],SpeechCooldown=a[2],ActionTimer=a[3],FaceTimer=a[4],HeadAim=a[5],ChestAim=a[6],HipAim=a[7],NotFacing=a[8],StableObservation=a[9],UnraisedChest=a[10],CameraModeTime=a[11],ActionDelay=a[12],SecondaryDelay=a[13],BaselineDelay=a[14],SavedFace=(int)b["face"][0],SavedFaceSecondary=(int)b["face"][1],Counter=(uint)b["counter"]};s.Advance((float)r["delta"],(int)b["suspended"]!=0,(int)b["facing"]!=0,(int)b["aim"]!=0,(int)b["hits"][0]!=0,(int)b["hits"][1]!=0,(int)b["hits"][2]!=0,(byte)r["mode"]);var v=new[]{s.Elapsed,s.Remaining,s.SpeechCooldown,s.ActionTimer,s.FaceTimer,s.HeadAim,s.ChestAim,s.HipAim,s.NotFacing,s.StableObservation,s.UnraisedChest,s.CameraModeTime,s.ActionDelay,s.SecondaryDelay,s.BaselineDelay};var e=r["after"];if(!v.SequenceEqual(e["clocks"].Values<float>())||s.Counter!=(uint)e["counter"]||s.SavedFace!=(int)e["face"][0]||s.SavedFaceSecondary!=(int)e["face"][1])throw new Exception(r+"\nactual "+string.Join(",",v));n++;}Debug.Log("CLOCK "+n+" PASS");
        }
        private static void VerifyBaseline(string root)
        {
            int n=0;foreach(var r in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_baseline_native.json")))["rows"]){short previous=(short)r["last"];float delay=(float)r["delay"];uint counter=(uint)r["counter"];var motion=LovePlusPhotographyBaseline.Select((int)r["pose"],(byte)r["awareness"],(int)r["reaction"],(int)r["clear"]!=0,ref previous,ref delay,ref counter);var a=r["after"];if(previous!=(short)a[0]||delay!=(float)a[1]||counter!=(uint)a[2]||motion.HasValue!=r["motions"].HasValues||(motion.HasValue&&motion.Value!=(int)r["motions"][0][0]))throw new Exception(r.ToString());n++;}Debug.Log("BASELINE "+n+" PASS");
        }
        private static void VerifyVoiceQueue(string root)
        {
            int n=0;foreach(var r in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_voice_queue_native.json")))["rows"]){var b=r["before"];var q=new LovePlusPhotographyVoiceQueue(b["voices"].Values<int>().ToArray(),b["times"].Values<float>().ToArray());var voice=q.TakeReady((float)b["elapsed"],(bool)r["busy"]);var e=r["after"];if(!q.CaptureVoices().SequenceEqual(e["voices"].Values<int>())||!q.CaptureTimes().SequenceEqual(e["times"].Values<float>())||voice.HasValue!=r["played"].HasValues||(voice.HasValue&&voice!=(int)r["played"][0]))throw new Exception(r.ToString());n++;}Debug.Log("VOICE QUEUE "+n+" PASS");
        }
        private static void VerifyVoiceBank(string root)
        {
            int n=0;foreach(var r in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_voice_bank_native.json")))["rows"]){var b=new LovePlusPhotographyVoiceBank();b.RestoreUseState((int)r["previous"],r["statuses"].Values<byte>().ToArray());foreach(var e in r["entries"])b.Add(new LovePlusPhotographyVoiceBank.Candidate((int)e[0],(int)e[1],(int)e[2],(byte)e[3]));uint c=(uint)r["counter"];var s=b.Select(ref c);var a=r["after"];if(s.Voice!=(int)r["result"]||b.PreviousVoice!=(int)a["previous"]||c!=(uint)a["counter"]||!b.CaptureUseStatuses().SequenceEqual(a["statuses"].Values<byte>())||s.Face!=(int)a["faces"][0][0]||s.FaceSecondary!=(int)a["faces"][0][1])throw new Exception(r.ToString());n++;}Debug.Log("VOICE BANK "+n+" PASS");
        }
        private static void VerifySpeechPlans(string root)
        {
            int n=0;foreach(var r in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_speech_plans_native.json")))["checks"]){uint c=(uint)r[7];var p=LovePlusPhotographySpeechPlan.Resolve((int)r[0],(int)r[1],(int)r[2],(int)r[3],(int)r[4],(int)r[6]!=0,c);var before=new List<int[]>();if(p.RequestsBaseline){short last=0;float delay=0;var motion=LovePlusPhotographyBaseline.Select((int)r[3],(byte)r[5],(int)r[2],true,ref last,ref delay,ref c);before.Add(new[]{motion.Value,1000,0});}before.AddRange(p.BeforeVoiceMotions.Select(m=>new[]{m.Selector,m.BlendMilliseconds,m.DelayMilliseconds}));int previous=-1;var f=p.Select(ref c,ref previous);var after=f.AfterFaceMotions.Select(m=>new[]{m.Selector,m.BlendMilliseconds,m.DelayMilliseconds}).ToArray();if(f.Voice!=(int)r[8]||c!=(uint)r[9]||!JToken.DeepEquals(JArray.FromObject(before),r[10])||!JToken.DeepEquals(JArray.FromObject(after),r[11]))throw new Exception(r+"\nactual "+f.Voice+" "+c);n++;}Debug.Log("SPEECH PLANS "+n+" PASS");
        }
        private static void VerifyDecision(string root)
        {
            var d=JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_decision_native.json")));var offsets=d["offsets"].Values<int>().ToArray();int n=0;foreach(var r in d["rows"]){var b=r["before"];var e=r["after"];var s=new LovePlusPhotographyDecision{Girl=(int)r["girl"],Pose=(int)r["pose"],CurrentAction=(int)b["current"],NextAction=(int)b["next"],Suspended=(int)b["suspended"]!=0,AudioBusy=(bool)r["busy"],RecognizerPresent=(bool)r["present"],CameraAutoDetect=(int)r["auto"]!=0,RecognizedEvent=(byte)r["event"],SustainedAmplitude=(bool)r["sustained"],EventFifteenWithAmplitude=(bool)r["eventamp"],ShutterChance=(int)b["shutter"]!=0,DetectionChance=(int)b["detection"]!=0,ReactionFlag=(int)b["reaction"]!=0,Cooldown=(float)b["cooldown"],CameraY=(float)r["camera_y"]};Array.Copy(b["flags"].Values<byte>().ToArray(),s.Flags,s.Flags.Length);for(int i=0;i<offsets.Length;i++)s.Timers[offsets[i]]=(float)b["timers"][i];s.Advance((float)r["seconds"]);if(s.NextAction!=(int)e["next"]||s.Suspended!=((int)e["suspended"]!=0)||!s.Flags.SequenceEqual(e["flags"].Values<byte>())||!offsets.Select(x=>s.Timers[x]).SequenceEqual(e["timers"].Values<float>())||s.GlobalAware!=((int)e["globalflags"][0]!=0)||s.GlobalRecognition!=((int)e["globalflags"][1]!=0)||!s.EmotionChanges.SequenceEqual(r["deltas"].Values<int>()))throw new Exception("row "+n+"\n"+r+"\nactual next="+s.NextAction+" suspended="+s.Suspended+" flags="+string.Join(",",s.Flags)+" timers="+string.Join(",",offsets.Select(x=>s.Timers[x]))+" globals="+s.GlobalAware+","+s.GlobalRecognition+" deltas="+string.Join(",",s.EmotionChanges));n++;}Debug.Log("DECISION "+n+" PASS");
        }
    }
}
