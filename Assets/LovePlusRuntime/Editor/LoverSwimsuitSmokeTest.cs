#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverSwimsuitSmokeTest
    {
        public static void RunFromCommandLine()
        { RunAll(Path.GetFullPath(Path.Combine(Application.dataPath,"..")));Debug.Log("LOVEPLUS_SWIMSUIT_SMOKE_PASS"); }
        public static void RunAll(string root)
        {
            var d=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_swimsuit_native.json")));
            var count=0;
            foreach(var row in d["cases"])
            {
                var girl=(int)row["girl"];var owner=LovePlusLoverAppearanceState.CreateNew();
                owner.flags_20c=(uint)row["flags"];owner.swimsuit_palette_269=(byte)row["palette"];
                owner.gift_clothing_310=(short)row["first"][0];owner.gift_clothing_variant_312=(byte)row["first"][1];
                owner.gift_clothing_secondary_314=(short)row["second"][0];owner.gift_clothing_secondary_variant_316=(byte)row["second"][1];
                owner.special_clothing_322=(short)row["special"][0];owner.special_clothing_variant_324=(byte)row["special"][1];
                owner.clothing_unlock_2bc=row["unlock"].ToObject<uint[]>();
                var inventory=row["inventory"].ToObject<int[]>();var draws=(JArray)row["draws"];var at=0;
                var cache=new LovePlusLoverSwimsuit.Cache{Selector=(short)row["cached"][0],Variant=(byte)row["cached"][1]};
                var result=LovePlusLoverSwimsuit.Resolve(girl,(int)row["personality"],(int)row["kind"],(int)row["flag"]!=0,
                    owner,cache,id=>Array.IndexOf(inventory,id)>=0,bound=>{
                        Need(at<draws.Count&&bound==(uint)draws[at][0],"RNG bound differs "+count+"/"+at);
                        return (uint)draws[at++][1];},(byte)row["mode"],(byte)row["flag886"],(int)row["flag69e"]!=0);
                Need(result==(int)row["result"][0]&&cache.Selector==(short)row["result"][0]&&cache.Variant==(byte)row["result"][1]&&
                    cache.ExposureOverride==(byte)row["exposure"]&&owner.flags_20c==(uint)row["after_flags"]&&at==draws.Count,"Original41fb88 differs row "+count+": "+row);
                count++;
            }
            Need(count==720,"Incomplete original swimsuit fixture.");
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            d=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_swim_coordinate_native.json")));
            foreach(var row in d["cases"])
            {
                var owner=row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                var relation=row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var inventory=row["inventory"].ToObject<int[]>();
                var temporary=ReadDescriptor(row["initial"]["temporary"]);
                var casual=ReadDescriptor(row["initial"]["casual"]);
                if(temporary!=null)temporary.ColorKind=(byte)row["initial"]["suntan"][2];
                var cache=new LovePlusLoverSwimsuit.Cache();
                var flags=new ScenarioGameState();flags.WriteU8Flag(0x0400083b,(uint)row["mode"]);
                flags.WriteU8Flag(0x0400083c,(uint)row["flag83c"]);flags.WriteU8Flag(0x04000886,(uint)row["flag886"]);
                flags.WriteBitFlag(0x0400069e,(uint)row["flag69e"]);
                var previousFlags=(uint)row["initial_flags"];var previousCheck=(int)row["initial_check"];
                foreach(var expected in new[]{row,row["repeat"]})
                {
                    var draws=(JArray)expected["draws"];var index=0;var label="Swim full "+count;
                    var prepared=LovePlusLoverSwimsuit.Prepare((uint)row["girl"],new DateTime(2026,(int)row["month"],15),
                        (int)row["background"],(int)row["personality"],(int)row["feeling"],(int)row["charm"],owner,relation,
                        inventory.Contains,_=>false,bound=>{
                            Need(index<draws.Count&&bound==(uint)draws[index][0],label+" RNG "+index+" bound="+bound+" expected="+draws.ElementAtOrDefault(index));
                            return (uint)draws[index++][1];},cache,flags,temporary,casual,previousFlags,previousCheck);
                    Need(index==draws.Count,label+" skipped RNG");
                    LoverDateCoordinateComparison.Check(prepared.Coordinate.Appearance,expected["expected"],label);
                    if(expected["change_flags"]!=null)Need(prepared.Coordinate.ChangeFlags==(uint)expected["change_flags"]&&prepared.Coordinate.AccessoryToCheck==(int)expected["accessory_to_check"],label+" Fashion check changed");
                    if(temporary!=null)LoverDateCoordinateComparison.Check(prepared.Coordinate.Temporary,expected["expected"]["temporary"],label+" temporary");
                    LoverDateCoordinateComparison.Check(prepared.Casual,expected["expected"]["casual"],label+" casual");
                    var after=JObject.FromObject(prepared.Owner);
                    foreach(var field in ((JObject)expected["after"]).Properties())
                        Need(JToken.DeepEquals(after[field.Name],field.Value),label+" owner "+field.Name+" actual="+after[field.Name]+" expected="+field.Value);
                    previousFlags=prepared.Coordinate.ChangeFlags;previousCheck=prepared.Coordinate.AccessoryToCheck;
                    owner=prepared.Owner;relation=prepared.Relationship;temporary=prepared.Coordinate.Temporary;casual=prepared.Casual;count++;
                }
            }
            Need(count==828,"Incomplete full swimsuit coordinate fixture.");
            d=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_beach_history_native.json")));
            LovePlusLoverBeachHistory history=null;
            foreach(var row in d["rows"])
            {
                if((int)row["index"]==0){history=new LovePlusLoverBeachHistory(new ScenarioGameState());history.InitializeNewSave();}
                var values=row["clock"].ToObject<uint[]>();
                var clock=new LovePlusLoverDateStageRules.Clock{year=values[0],month=(byte)values[1],day=(byte)values[2],
                    weekday=(byte)values[3],hour=(byte)values[4],minute=(byte)values[5],second=(byte)values[6],millisecond=(ushort)values[7]};
                if((int)row["replay"]==0&&(int)row["context"]!=0&&(int)row["history"]!=0)history.Append(clock);
                for(var i=0;i<15;i++)
                {
                    Need(history.TryRead(i,out var actual),"New History must retain ctor values.");
                    var packed=new uint[]{actual.year,actual.month,actual.day,actual.weekday,actual.hour,actual.minute,actual.second,actual.millisecond};
                    Need(JToken.DeepEquals(JArray.FromObject(packed),row["records"][i]),"Original beach FIFO differs.");
                }
            }
            var legacy=new LovePlusLoverBeachHistory(new ScenarioGameState());
            Need(!legacy.TryRead(0,out _),"Legacy beach history invented.");
            legacy.Append(LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026,10,25)));
            Need(legacy.KnownMask==1&&legacy.TryRead(0,out _)&&!legacy.TryRead(1,out _),"Actual beach write must retain unknown older history.");
            for(var girl=0;girl<3;girl++)for(uint weather=0;weather<4;weather++)
            {
                var progression=new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl,progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
                var game=new ScenarioGameState();new LovePlusLoverBeachHistory(game).InitializeNewSave();
                for(var axis=0;axis<4;axis++)new LovePlusPlayerAbilityState(game).Set(axis,255);
                var appointments=progression.LoverMode.Appointments;
                var when=new DateTime(2012,7,15,12,17,31,123);
                appointments.BeginDraft(0);appointments.SelectDate(when.Date.AddHours(12));appointments.SelectSpot(305);appointments.CommitDraft(false);
                var entry=LovePlusLoverDateEntryContext.FromMainDateTask(appointments,when);
                var outfit=LovePlusLoverDateOutfit.PrepareOrdinary(game,progression.LoverMode,entry);
                var originalTemporary=JObject.FromObject(outfit.Prepared.Coordinate.Temporary);
                var date=new LovePlusLoverDateScriptState();date.SetPart(11);
                game.NativeWeather.date=new LovePlusNativeDateWeatherState{baseline=weather,selected=weather};
                var visits=new LovePlusLoverDateLocationVisits();
                var arrival=LovePlusLoverBeachArrival.Prepare(game,date,entry,outfit);
                LovePlusLoverDateLocationVisitHost.BeforeStageScript(11,305,entry,null,visits,arrival);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(game, commands);
                using var stage = new LovePlusLoverDateStageContext(date, entry);
                stage.Bind(runtime);
                stage.BindProcess(commands, new LovePlusLoverScriptProcessState());
                var clock = stage.Clock;
                runtime.BindScriptClock(new DateTime((int)clock.year, clock.month, clock.day,
                    clock.hour, clock.minute, clock.second, clock.millisecond), clock.weekday);
                LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 116, -1);
                var locked = true;
                stage.BindFashion(commands, runtime, outfit, new LovePlusLoverFashionHistory(game), fashionLocked: _ => locked);
                uint Coordinate(params uint[] args) => LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(43, args));
                Need(Coordinate(4, (uint)girl) == 2 && outfit.Prepared.Context != 4,
                    "Date43 ignored the current Fashion lock.");
                locked = false;
                Need(Coordinate(888, 0x104, (uint)girl) == 3 && outfit.Prepared.Context == 4,
                    "Date43 did not route the low context byte to the actual date wardrobe.");
                Need(JToken.DeepEquals(originalTemporary,JObject.FromObject(outfit.Prepared.Coordinate.Temporary)),"Swim replaced the retained date wardrobe.");
                Need(Coordinate(3, (uint)girl) == 2 && outfit.Prepared.Context == 3, "Date43 did not restore ordinary clothes.");
                var completion=outfit.CompleteOrdinary(true);
                Need(completion.ExposureCommitted==(weather==0),"Beach weather/exposure gates lost during normal outfit restoration.");
                var save=LovePlusSaveCodec.Capture(progression,game,1,DateTimeOffset.UnixEpoch);
                var restored=LovePlusSaveCodec.Restore(save);
                var written=new LovePlusLoverBeachHistory(restored.ScenarioState);
                Need(written.TryRead(0, out var scriptClock) && written.TryRead(1, out var lockedClock) &&
                    scriptClock.hour == clock.hour && scriptClock.minute == clock.minute && scriptClock.millisecond == clock.millisecond &&
                    lockedClock.hour == clock.hour && lockedClock.millisecond == clock.millisecond &&
                    written.TryRead(2, out var visitClock) && visitClock.minute == 17 && visitClock.second == 31 && visitClock.millisecond == 123,
                    "Native43 and arrival need independent Process and Date context clocks, including when Fashion is locked.");
                Need(visits.CaptureSnapshot().count==1,"Beach lost per-date visit.");
                Need(JToken.DeepEquals(JObject.FromObject(progression.LoverMode.Appearance),JObject.FromObject(restored.Progression.LoverMode.Appearance)),"Beach appearance failed save.");
            }
        }
        private static LovePlusCoordinateAppearance ReadDescriptor(JToken token)
        {
            if(token==null||token.Type==JTokenType.Null)return null;
            var d=new LovePlusCoordinateAppearance();
            for(var i=0;i<4;i++){d.Cloth[i]=(int)token["cloth"][i][0];d.Variants[i]=(uint)token["cloth"][i][1];}
            d.Items=token["items"].ToObject<int[]>();d.GeneratedItems=token["generated_items"].ToObject<int[]>();
            d.Hair=(int)token["hair"];d.Color=token["color"].ToObject<uint[]>();return d;
        }
        private static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
#endif
