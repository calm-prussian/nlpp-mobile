using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateArchiveSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var proof=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_date_archive_native.json")));
            var cases=0;
            foreach(var row in proof["rows"])
            {
                var archive=LovePlusLoverDateArchive.CreateNew();
                var start=archive.BeginRecord();Require(start==0,"Fresh original archive allocation");
                var date=Convert.FromBase64String((string)row["date"]);
                archive.WriteDate(date,Convert.FromBase64String((string)row["context"]));
                Require(BitConverter.ToUInt16(date,0x328)==(ushort)row["clamped"],"Native Date count clamp");
                var actual=archive.CaptureSnapshot();
                VerifyCursor(actual.event_cursor,row["event_cursor"]);VerifyCursor(actual.word_cursor,row["word_cursor"]);
                var index=0;
                foreach(var expected in row["events"])
                {
                    var e=actual.events[index++];
                    Require(e.used==(byte)expected["used"] && e.token.ToString("x16")== (string)expected["token"] &&
                        e.background==(ushort)expected["background"] && e.descriptor==(ushort)expected["descriptor"] &&
                        e.word==(ushort)expected["word"] && e.ordinal==(ushort)expected["ordinal"] &&
                        e.next==(ushort)expected["next"] && e.weather==(uint)expected["weather"] &&
                        e.lighting==(uint)expected["lighting"],"Native typed event differs at "+index);
                }
                index=0;
                foreach(var expected in row["words"])
                {
                    var w=actual.words[index++];
                    Require(new[]{w.sequence,w.value,w.next}.SequenceEqual(expected.Values<ushort>()),"Native ushort node differs");
                }
                index=0;
                foreach(var expected in row["descriptors"])
                {
                    var d=actual.descriptors[index++];
                    Require(d.references==(uint)expected["refs"] && d.semantic.SequenceEqual(Convert.FromBase64String((string)expected["semantic"])),
                        "Native descriptor semantic dedup differs");
                }
                var restored=LovePlusLoverDateArchive.FromSnapshot(JsonConvert.DeserializeObject<LovePlusLoverDateArchive.Snapshot>(
                    JsonConvert.SerializeObject(actual)));
                Require(restored.ReadWords(start).Count==61 && restored.ReadWords(start)[0]==0xf002 &&
                    restored.ReadEvents(start).Count==(int)row["clamped"]+1,"Typed archive roundtrip/readback");
                cases++;
            }
            foreach(var row in proof["appearance"])
            {
                var game=new ScenarioGameState();
                foreach(var flag in row["flags"].Values<uint>())game.WriteBitFlag(flag,1);
                var selected=LovePlusLoverDateArchiveAppearance.Resolve((uint)row["girl"],game);
                Require(selected.Event==(byte)row["selector"] && selected.Type==(uint)row["type"],
                    "Original appearance priority/blocker/type differs");
            }
            VerifyPlayerRoom(root);
            VerifyQualifications(proof);
            VerifyPersistence();
            VerifyPoolExhaustion();
            Debug.Log("LoverDateArchiveSmokeTest passed: "+cases+" full ARM writer cases, typed pool exhaustion/reload.");
        }

        private static void VerifyPlayerRoom(string root)
        {
            var proof=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_player_room_native.json")));
            var state=new ScenarioGameState();var owner=new LovePlusLoverStatisticsState(state);
            Require(!owner.TryReadPlayerRoomCounter(out _,out _),"Legacy player-room history became0");
            var unavailable=false;try{owner.ReadPlayerRoomCounter();}catch(NotSupportedException){unavailable=true;}
            Require(unavailable,"Legacy player-room getter accepted missing history");
            owner.InitializeNewSave();Require(owner.ReadPlayerRoomCounter()==0,"Fresh original player-room counter not0");
            foreach(var row in proof["increment"])
            {
                owner.ObservePlayerRoomCounter((ushort)row["before"],0);owner.IncrementPlayerRoomCounter();
                Require(owner.TryReadPlayerRoomCounter(out var current,out var previous) &&
                    current==(ushort)row["after"][0] && previous==(ushort)row["after"][1],"Original player-room increment differs");
            }
            foreach(var replay in new[]{false,true})
            {
                owner.ObservePlayerRoomCounter(7,0);ushort recorded=19;
                var commands=new NativeCommandRegistry();
                owner.ConfigurePlayerRoomCommands(commands,replay,()=>recorded,value=>recorded=value);
                var runtime=new ScenarioRuntime(state,commands);
                LoverDateScriptSmokeTest.Execute(runtime,LoverDateScriptSmokeTest.Call(822));
                var result=LoverDateScriptSmokeTest.Execute(runtime,LoverDateScriptSmokeTest.Call(823));
                Require(owner.ReadPlayerRoomCounter()==(replay?7:8) && result==(replay?19u:8u) &&
                    recorded==(replay?19:8),"Original822/823 live/replay/archive-slot4 binding differs");
            }
            var restored=ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            Require(new LovePlusLoverStatisticsState(restored).ReadPlayerRoomCounter()==7,"Room counter save roundtrip differs");
        }

        private static void VerifyQualifications(JObject proof)
        {
            foreach(var row in proof["qualifications"])
            {
                var game=new ScenarioGameState();var history=new LovePlusLoverDateArchiveHistory(game);
                Require(!history.TryQualifications(new DateTime(2012,8,15),out _),"Legacy history invented");
                history.InitializeNewSave();new LovePlusLoverSpecialItemState(game).InitializeNewSave();
                if((int)row["enabled"]!=0)new LovePlusLoverSpecialItemState(game).Acquire(22);
                history.ObserveNativeContact26((ushort)row["contact26"]);
                var now=new DateTime(2012,8,15);var clock=LovePlusLoverDateStageRules.Clock.FromDateTime(now.AddDays(-(int)row["age"]));
                foreach(var category in new[]{1,2,3,8})
                    for(var i=0;i<(int)row["count"];i++)history.Append(category,clock,false);
                for(uint i=0;i<(int)row["flags"];i++)game.WriteU8Flag(0x040007f9+i,2);
                var mask=(ushort)row["mask"];var date=new LovePlusLoverDateScriptState();
                for(var i=15;i>=0;i--)
                {date.SetFlag(17,(mask&(1<<i))!=0);date.SetFlag(18,(mask&(1<<i))!=0);history.RecordDateReturn(date);}
                for(var i=0;i<(int)row["sent"];i++)history.RecordMailSent();
                history.AdvanceMailDays((uint)row["sent_age"]);
                Require(history.TryQualifications(now,out var actual) && actual.SequenceEqual(row["result"].Values<byte>()),
                    "Original3af418 eligibility differs: "+row);
            }
        }

        private static void VerifyPersistence()
        {
            var state=new ScenarioGameState();
            Require(!LovePlusLoverDateArchiveStore.TryRead(state,out _),"Legacy archive owner invented");
            LovePlusLoverDateArchiveStore.InitializeNewSave(state);
            Require(LovePlusLoverDateArchiveStore.TryRead(state,out var archive),"Fresh archive unavailable");
            var first=archive.BeginRecord();archive.WriteDate(new byte[0x50a],new byte[0x70]);
            LovePlusLoverDateArchiveStore.Store(state,archive);
            var restored=new ScenarioGameState();restored.RestoreSnapshot(state.CaptureSnapshot());
            Require(LovePlusLoverDateArchiveStore.TryRead(restored,out var reloaded) &&
                reloaded.ReadWords(first).SequenceEqual(archive.ReadWords(first)),"Saved typed archive differs");
            var history=new LovePlusLoverDateArchiveHistory(state);history.InitializeNewSave();
            new LovePlusLoverSpecialItemState(state).InitializeNewSave();
            Require(history.TryQualifications(new DateTime(2012,8,15),out var empty) && empty.All(v=>v==0),
                "Native new-save empty eligibility failed");
            var clock=LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012,8,15));
            Require(history.Append(3,clock,true) && !history.Append(3,clock,true) && history.CountRecent(3,new DateTime(2012,8,15),30)==1,
                "Original any-position day dedup differs");
        }

        private static void VerifyPoolExhaustion()
        {
            var archive=LovePlusLoverDateArchive.CreateNew();
            for(var i=0;i<192;i++)Require(archive.BeginRecord()==i,"Event pool cursor differs");
            Require(archive.BeginRecord()==ushort.MaxValue,"Full event pool fabricated an event");
            var blocked=LovePlusLoverDateArchive.CreateNew();blocked.BeginRecord();
            //Fill through the real writer: a naturally exhausted pool has a
            //bounded search cursor, unlike the ctor's never-used FFFF.
            for(var i=0;i<1024;i++)blocked.AppendWord((ushort)i);
            blocked.BeginRecord();
            blocked.WriteDate(new byte[0x50a],new byte[0x70]);
            Require(blocked.ReadWords(0).Count==1024 && blocked.ReadWords(1).Count==0,"Full ushort pool invented a header or lost old words");
            var state=LovePlusLoverDateArchive.CreateNew().CaptureSnapshot();
            foreach(var descriptor in state.descriptors)descriptor.references=1;
            blocked=LovePlusLoverDateArchive.FromSnapshot(state);blocked.BeginRecord();
            blocked.WriteDate(new byte[0x50a],new byte[0x70]);
            Require(blocked.CaptureSnapshot().events[0].descriptor==ushort.MaxValue,"Full descriptor pool invented a Fashion record");
        }
        private static void VerifyCursor(LovePlusLoverDateArchive.Cursor c,JToken expected)=>Require(
            new[]{(int)c.previous,c.current,c.search,c.enabled,c.ordinal}.SequenceEqual(expected.Values<int>()),"Native pool cursor differs");
        private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
}
