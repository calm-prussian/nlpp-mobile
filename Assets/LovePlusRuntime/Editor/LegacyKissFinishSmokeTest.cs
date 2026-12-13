using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LegacyKissFinishSmokeTest
    {
        private sealed class Resources : LovePlusLegacySkinshipResources.IHost
        { public void Request(uint id, Action<byte[]> done) { throw new InvalidOperationException(); } public void Release(uint id) { } }
        private sealed class Host : LovePlusLegacySkinshipSession.IKissHost
        {
            public bool Ready => true; public long Milliseconds => 0;
            public bool PollMotionCompletion() => false;
            public bool IsFirstMotionPlaying => false; public bool IsSecondMotionPlaying => false; public bool IsVoicePlaying => false;
            public int EnvironmentClass => 0; public bool HasFirstItem => false; public bool HasSecondItem => false;
            public float CameraDistanceCentimeters { get; set; } = 40;
            public void BeginInput(Func<int,bool> regions, Action<bool,bool,int,float,float> sample) { }
            public void EndInput() { } public void PlayMotion(int selector,int delay,bool queued) { }
            public void ReleaseCameraDistance() { } public void PresentKissFeedback(int kind,int attempt,int target) { } public void ReleaseLegacyStatusPresentation() { }
            public void PlayKissMotion(int selector) { }
            public void SetInteractionDrawMode(byte mode) { }
        }
        public static void RunFromCommandLine() => Debug.Log("LEGACY_KISS_FINISH_PASS " + Verify());
        public static int Verify()
        {
            var checks = 0;
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/legacy_kiss_finish_native.json"))["rows"])
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
                progression.LoverMode.SetLegacyRelationship40(0);
                var state = new ScenarioGameState(); var points = new LovePlusLegacySkinshipPoints(80,90,0,100,1,1,1);
                using (var resources = new LovePlusLegacySkinshipResources(new Resources()))
                using (var session = new LovePlusLegacySkinshipSession(progression.LoverMode,resources,points,new Host(),n=>0,()=>false,()=>0,(f,b)=>{}))
                {
                    session.BindKissOwner(state,new Host(),()=>(byte)row["kind"],k=>{},()=>-1,()=>{},()=>{},()=>throw new Exception("Native short circuit was bypassed."),()=>{});
                    Set(session, "kissPleasure", (ushort)row["score"]);
                    SetState(session.State, "RefrainCount", (ushort)row["refrain"]);
                    SetState(session.State, "ForeverCount", (ushort)row["forever"]);
                    Set(session,"kissAttempt",(int)row["target"]); Set(session,"kissTarget",(int)row["target"]);
                    typeof(LovePlusLegacySkinshipSession).GetProperty("KissCount").SetValue(session,(ushort)row["count"]);
                    typeof(LovePlusLegacySkinshipSession).GetMethod("ComputeKissFinish",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(session,null);
                    Require(session.KissPhase==(byte)row["phase"] && session.KissFinishType==(byte)row["finish"] &&
                        unchecked((byte)session.State.KissEnding) == (byte)row["ending"] && (byte)StateProperty("KissRefrain").GetValue(session.State)== (byte)row["repeat"] &&
                        session.KissAttempts==(int)row["attempt"] && session.KissTarget==(int)row["nextTarget"] && points.First==(short)row["first"] &&
                        points.Second==(short)row["second"] && points.Reserve==(short)row["reserve"],"55f22c transition differs: "+row);
                    Require(LovePlusLegacyKissPlayerState.TryRead(state,2,out var result)&&result==(uint)row["playerResult"],"Player+30+44 differs.");
                    checks++;
                }
            }
            return checks;
        }
        private static PropertyInfo StateProperty(string name) =>
            typeof(LovePlusLegacyReactionState).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic);
        private static void SetState(LovePlusLegacyReactionState state, string property, ushort value) =>
            StateProperty(property).SetValue(state, value);
        private static void Set(object o,string name,object value)=>o.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(o,value);
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
