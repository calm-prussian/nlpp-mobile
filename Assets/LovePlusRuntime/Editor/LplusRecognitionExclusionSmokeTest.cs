using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusRecognitionExclusionSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        private sealed class Wait : LovePlusLplusHomeSession.IDialog
        { public bool Complete => true; public int Result => 0; }
        private sealed class Host : LovePlusLplusHomeSession.IHost, LovePlusLplusHomeSession.IRecognitionExcludedHost
        {
            public readonly List<byte> Logs = new();
            public int Plays, Preparations, Fades;
            public LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context c) => new Wait();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context c) { Preparations++; return new Wait(); }
            public LovePlusLplusHomeSession.IWait Fade(bool show) { Fades++; return new Wait(); }
            public LovePlusLplusHomeSession.IDialog ShowGuide(int id,int buttons) => new Wait();
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context c) => new Wait();
            public ulong SelectObjectScript(LovePlusLplusHomeSession.Context c) => 0;
            public LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context c,LovePlusLplusHomeSession.Playback p) { Plays++; return new Wait(); }
            public void Release(LovePlusLplusHomeSession.Context c) { }
            public void LogRecognitionSkipped(byte value) => Logs.Add(value);
        }
        public static void RunFromCommandLine()
        {
            checks=0;
            var original=JObject.Parse(File.ReadAllText("tools/data/lplus_recognition_exclusion_native.json"));
            Need((string)original["code_sha256"]=="6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c","Original identity changed.");
            foreach(var row in original["cleanup"]["rows"].Where(row=>!(bool)row["taskPresent"]))
                CheckExit((int)row["girl"],(byte)row["heatBefore"],(byte)row["heatAfter"],(int)row["heatCount"],16);
            for(var girl=0;girl<3;girl++)CheckExit(girl,0,0,0,18);
            Debug.Log("LOVEPLUS_LPLUS_RECOGNITION_EXCLUSION_PASS checks="+checks+" state16-original-terminal/state18-mode0-return/no-old-playback/no-SDK-feedback/no-RNG/history-preserved; forced-state-fixtures natural-entry=0 device=0");
        }
        private static void CheckExit(int girl,byte beforeHeat,byte afterHeat,int expectedCount,byte excluded)
        {
            var game=new ScenarioGameState(); LovePlusLplusHomeSession.InitializeNewSave(game);
            var shared=game.LplusShared;shared.ObserveBits(0x30,0x100000,0x100000);
            var host=new Host();var now=new DateTime(2026,11,16,19,20,0);var draws=0;var queries=0;var feedback=0;
            using var session=new LovePlusLplusHomeSession(girl,game,host,()=>now,
                at=>new LovePlusLplusTimetable(girl,at,0,_=>0),_=>Array.Empty<ushort>(),_=>0,_=>{},()=> (0u,(short)0));
            var words=new LovePlusLplusKeywordSession(LovePlusLplusKeywordCatalog.ForGirl(girl),new LovePlusLplusKeywordSession.Inputs
            {
                Clock=()=>now,ReadMode=()=>session.Current.Mode,ReadChannel=()=>0,ReadSharedFlags=()=>shared.Flags,
                NextRandom=bound=>{draws++;return 0;},Query=(group,clock)=>{queries++;return Array.Empty<ushort>();},
                ApplyFeedback=(type,value)=>feedback++
            });
            session.BindConversation(shared,words,new LovePlusLplusTimeTools(shared,()=>now,()=> (byte)now.DayOfWeek));
            if(excluded==16)
            {
                words.RequestKind(5);words.BeginPlayback();words.SetKeywordMode(6);words.SetKeywordMode(4);
                var heat=(byte[])typeof(LovePlusLplusKeywordSession).GetField("heat",Private).GetValue(words);
                Need(heat.Length==expectedCount,"Original heat domain differs.");Array.Fill(heat,beforeHeat);
            }
            var history=words.History.ToArray();var previous=words.PreviousId;
            var snapshot=JsonConvert.SerializeObject(game.CaptureSnapshot());
            //Counterfactual exclusion guard only. No production entry point or
            //claim that the retail recognition task was naturally entered.
            typeof(LovePlusLplusHomeSession).GetMethod("Go",Private).Invoke(session,new object[]{excluded});
            session.Tick(0);
            Need(host.Logs.SequenceEqual(new[]{excluded})&&host.Plays==0,"Excluded recognition replayed stale content or failed to log once.");
            Need(draws==0&&queries==0&&feedback==0,"Excluded recognition fabricated qualification, feedback or RNG.");
            Need(snapshot==JsonConvert.SerializeObject(game.CaptureSnapshot()),"Exclusion mutated persistent state.");
            Need(history.SequenceEqual(words.History)&&previous==words.PreviousId,"Recognition cleanup altered history.");
            if(excluded==16)
            {
                Need(session.NativeState==13&&words.CurrentId==-1&&!words.IsPlaying&&words.KeywordMode==0&&words.PreviousKeywordMode==0,"State16 did not take its known terminal edge.");
                for(short i=0;i<expectedCount;i++)Need(words.Heat(i)==afterHeat,"Original saturating heat cleanup differs.");
                Need(!words.HasNormalCandidates&&words.ForcedCandidateCount==0&&words.AnswerCount==0&&words.TimedAnswerCount==0,"Recognition candidates survived cleanup.");
            }
            else
            {
                Need(session.NativeState==3&&host.Fades==0,"State18 skipped its original fade boundary.");
                session.Tick(0);session.Tick(0);
                Need(session.NativeState==6&&host.Fades==1&&host.Plays==0,"State18 did not return through fade to normal appearance.");
            }
        }
        private static void Need(bool value,string reason) { checks++;if(!value)throw new InvalidOperationException(reason); }
    }
}
