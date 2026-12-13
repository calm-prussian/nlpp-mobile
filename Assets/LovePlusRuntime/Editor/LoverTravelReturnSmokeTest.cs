using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelReturnSmokeTest
    {
        public static int Verify(string root)
        {
            var notice = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_notice_native.json")));
            foreach (var row in notice["rows"])
            {
                if (!(bool)row["present"] || (int)row["selector"] != 3) continue;
                var call = row["calls"][0];
                if ((int)call["group"] != LovePlusLoverTravelReturn.CompletionNoticeDialogGroup ||
                    (int)call["item"] != LovePlusLoverTravelReturn.CompletionNoticeItem ||
                    (int)call["layout"] != LovePlusLoverTravelReturn.CompletionNoticeLayout ||
                    (int)call["text_index"] != LovePlusLoverTravelReturn.CompletionNoticeTextIndex)
                    throw new InvalidOperationException("Travel completion dialog identity differs from original4c6164.");
            }
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_return_native.json")));
            var checks=0;
            foreach(var row in doc["rows"])
            {
                var state=new ScenarioGameState();var appearance=LovePlusLoverAppearanceState.CreateNew();
                var girl=(int)row["girl"];var index=(int)row["index"];var kind=(int)row["kind"];
                var departure=DateTime.Parse((string)row["departure"],System.Globalization.CultureInfo.InvariantCulture);
                var snapshot=LovePlusLoverTravelState.CreateNew().CaptureSnapshot();
                var outfit=new LovePlusCoordinateAppearance { Cloth=new int[]{1,2,3,4}, Hair=0 };
                snapshot.records[girl*6+index]=new LovePlusLoverTravelRecordSnapshot {status=1,kind=(byte)kind,
                    started=departure.ToString("O"),context=new LovePlusLoverDiaryContextSnapshot(),outfits=new[]{outfit,outfit.Copy()}};
                var archive=LovePlusLoverTravelState.Restore(snapshot);
                appearance.special_clothing_322=123;appearance.special_clothing_variant_324=7;
                state.WriteU8Flag(0x04000885u+(uint)kind,(uint)row["count"]);
                state.WriteNativeValue(LovePlusLoverTravelReturn.MailNormalClockKey,123);
                state.WriteNativeValue(LovePlusLoverTravelReturn.MailAlternateClockKey,456);
                state.WriteNativeValue(LovePlusLoverTravelReturn.PlayerClockValueKey,789);
                var mailState=(int)row["mail_state"];var playerPresent=(bool)row["player_present"];
                LovePlusLoverTravelReturn.Apply(state,appearance,archive,girl,index,kind,departure,mailState>0,mailState==2,(bool)row["alternate"],playerPresent);
                foreach(var write in row["writes"])
                {
                    var actual=(int)write[2]==1?state.ReadBitFlag((uint)write[0]):state.ReadU8Flag((uint)write[0]);
                    if(actual!=(uint)write[1])throw new InvalidOperationException("Travel return flag differs from original4c71f0.");
                }
                ulong Read(uint key)=>(ulong)state.ReadNativeValue(key)|((ulong)state.ReadNativeValue(key+1)<<32);
                if(Read(LovePlusLoverTravelReturn.MailNormalClockKey)!=(ulong)row["mail_normal"] ||
                    Read(LovePlusLoverTravelReturn.MailAlternateClockKey)!=(ulong)row["mail_alternate"] ||
                    Read(LovePlusLoverTravelReturn.PlayerClockValueKey)!=(ulong)row["player_date"] ||
                    archive.Record(girl,index).status!=(byte)row["status"] || appearance.special_clothing_322!=-1 || appearance.special_clothing_variant_324!=0 ||
                    state.ReadU8Flag(0x04000885u+(uint)kind)!=(uint)row["after_count"])
                    throw new InvalidOperationException("Travel return archive,clothing,count or original mail/player clock differs.");
                var known=LovePlusLoverTravelReturn.TryReadMailClock(state,(bool)row["alternate"],out var clock);
                if(known!=(mailState==2) || (known && clock!=departure.Date.AddDays(1).AddHours(21)) ||
                    LovePlusLoverTravelReturn.TryReadMailClock(state,!(bool)row["alternate"],out _) ||
                    LovePlusLoverTravelReturn.TryReadPlayerClock(state,out _)!=playerPresent)
                    throw new InvalidOperationException("Travel return guessed an absent owner or lost its actual deadline.");
                var secondRejected=false;try{LovePlusLoverTravelReturn.Apply(state,appearance,archive,girl,index,kind,departure,true,true,false,true);}catch(InvalidOperationException){secondRejected=true;}
                if(!secondRejected)throw new InvalidOperationException("Travel return could increment twice.");
                checks++;
            }
            for(uint day=0;day<5;day++)foreach(var token in new ulong[]{0,1,ulong.MaxValue})
            {if(LovePlusLoverTravelReturn.CanReturn(day,token)!=(day>=2&&token==0))throw new InvalidOperationException("Travel return skipped pending original events.");checks++;}
            return checks;
        }
        public static void RunFromCommandLine()=>Debug.Log("TRAVEL_RETURN_SMOKE_PASS checks="+Verify(Directory.GetCurrentDirectory()));
    }
}
