#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateMeetingSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class SkipOutingMapSmokeTest
    {
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }

        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath,"..")));
            Debug.Log("LOVEPLUS_SKIP_OUTING_MAP_SMOKE_PASS");
        }
        public static void RunAll(string root)
        {
            var prices = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_shop_price_native.json")));
            Need(prices["rows"].Count() == 147, "Original shop price corpus differs.");
            foreach (var row in prices["rows"])
                Need(LovePlusLoverShopSession.ResolvePriceMultiplier((int)row["shop"],(int)row["period"]) == (float)row["multiplier"],
                    "Original3eb5cc shop price differs: " + row);
            var locations = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_location_choice_native.json")));
            Need(locations["rows"].Count() == 6292, "Original native321 corpus differs.");
            foreach (var row in locations["rows"])
                Need(LovePlusSkipLocationChoice.Resolve(unchecked((uint)(int)row["background"]),
                    unchecked((uint)(int)row["argument"]),DateTime.Parse((string)row["date"])) == (short)row["result"],
                    "Original native321 location differs: " + row);
            foreach (var row in locations["queries"])
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands)
                {
                    LoverScriptProcess = new LovePlusLoverScriptProcessState(),
                    RejectGenericPortableCommands = true
                };
                vm.BindScriptClock(DateTime.Parse((string)row["date"]));
                var value = LoverDateScriptSmokeTest.Execute(vm,LoverDateScriptSmokeTest.Call((int)row["native"],row["arguments"].Values<uint>().ToArray()));
                Need(value == (uint)row["result"], "Original373 weekly program differs: " + row);
            }
            var globals = new LovePlusScriptGlobalInputs();
            var venueCommands = LovePlusNativeCommands.CreateDefault(null, scriptGlobals: globals);
            var venue = new ScenarioRuntime(new ScenarioGameState(), venueCommands) { RejectGenericPortableCommands = true };
            uint Query(int id, params uint[] args) => LoverDateScriptSmokeTest.Execute(venue, LoverDateScriptSmokeTest.Call(id, args));
            Need(Query(373, 1) == 0 && Query(383) == 105 && Query(1003, 5, 9) == 2,
                "Missing Process defaults lost the distinct venue ABI.");
            venue.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            venue.BindScriptClock(new DateTime(2026, 11, 18, 12, 0, 0));
            var first = Query(373, 0); var second = Query(373, 1);
            Need(first != second && Query(373) == first && Query(373, 1, 257) == first,
                "Cinema selection must observe the full last word and absent Date.");
            var selection = 0u;
            using (globals.ObserveDateCreated(new object(), cinemaSelection: () => selection))
            {
                Need(Query(373) == second && Query(373, 0) == first && Query(1001) == 0,
                    "Zero-argument movie programme must use global Date, explicit selectors and movie categories must preserve arity.");
                selection = uint.MaxValue;
                Need(Query(373) == first, "A negative signed Date film flag must select the first programme.");
            }
            Need(Query(373) == first, "Expired Date must release the global film selection.");
            VerifyVenueDateStage();
            var location = new LovePlusSkipLocationChoice();
            var locationCommands = LovePlusNativeCommands.CreateDefault(null);
            location.Configure(locationCommands,new DateTime(2026,10,25),()=>63);
            var locationVm = new ScenarioRuntime(new ScenarioGameState(),locationCommands);
            var locationArity = LoverDateScriptSmokeTest.Execute(locationVm,LoverDateScriptSmokeTest.Call(321,3));
            Need(locationArity == 1 && location.SelectedLocation == 10603,
                "Native321 did not preserve arity or write its actual ScriptProcess owner.");
            LoverDateScriptSmokeTest.Execute(locationVm,LoverDateScriptSmokeTest.Call(321));
            Need(location.SelectedLocation == 10603, "Native321 zero arguments changed its prior owner.");
            var calendar = new LovePlusLoverCalendar(null,null,0);
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_map_native.json")));
            Need(fixture["rows"].Count() == 9216 && fixture["catalog"].Count() == 64, "Original Skip map corpus differs.");
            foreach (var row in fixture["rows"])
            {
                var input = row["input"]; var state = new ScenarioGameState();
                for (uint i=0;i<112;i++) state.WriteNativeValue(0xa5f60100+i,
                    (uint)input["history_flags"] | ((uint)input["history_experience"] << 8));
                var selected = LovePlusSkipOutingMap.IsSelectable(state,(int)row["spot"],
                    new DateTime(2026,(int)input["month"],(int)input["day"]),(int)input["slot"],calendar);
                Need(selected == ((int)row["enabled"] != 0) && selected == ((int)row["selectable"] != 0),
                    "Original mode1 selection differs: " + row);
            }
            foreach (var row in fixture["catalog"])
            {
                var action = new LovePlusScheduleAction(2,(ushort)row["variant"],(ushort)row["extra"]);
                Need(LovePlusSkipOutingMap.Spot(action) == (int)row["spot"] &&
                    LovePlusSkipActionResolver.SourceEffects(action).SequenceEqual(row["source"].Values<int>()),
                    "Original selected tuple/source differs: " + row);
            }
            var items = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_outing_item_native.json")));
            foreach (var row in items["rows"])
            {
                var state = new ScenarioGameState(); LovePlusLoverCouponInventory.InitializeNewPlayer(state);
                var owner = new LovePlusLoverCouponInventory(state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                owner.ConfigureOutingCommands(commands, () => new DateTime(2026,10,25,12,0,0), (byte)row["replay"]);
                var vm = new ScenarioRuntime(state,commands); vm.RejectGenericPortableCommands = true;
                LoverDateScriptSmokeTest.Execute(vm,LoverDateScriptSmokeTest.Call(322,unchecked((uint)(int)row["item"])));
                for (var i=0;i<102;i++) Need(LovePlusOriginalAbilityEffectResolver.GetModifierCount(state,i) == (int)row["effects"][i],
                    "Original322 modifier differs: " + row["item"] + "/" + i);
                for (var i=0;i<17;i++) Need(owner.TryReadCouponEffect(i,out var count) && count == (ushort)row["coupons"][i],
                    "Original322 coupon effect differs.");
                for (uint i=0;i<71;i++)
                {
                    var value = state.ReadNativeValue(LovePlusLoverCouponInventory.KnownKey + 0x10+i);
                    var record = row["records"][(int)i];
                    Need(((value & 0x1000000) != 0) == ((int)record["owned"] != 0) &&
                        (value & 255) == (uint)record["date"][0] && ((value >> 8) & 255) == (uint)record["date"][1] &&
                        ((value >> 16) & 255) == (uint)record["date"][2], "Original322 acquisition differs.");
                }
                var restored = new LovePlusLoverCouponInventory(ScenarioGameState.FromSnapshot(state.CaptureSnapshot()));
                for (var i=0;i<17;i++) Need(restored.TryReadCouponEffect(i,out var count) && count == (ushort)row["coupons"][i],
                    "Original322 coupon effect lost on save.");
            }
            Need(!new LovePlusLoverCouponInventory(new ScenarioGameState()).TryReadCouponEffect(0,out _),
                "Missing legacy coupon counter was invented.");
            var flags = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_outing_condition_native.json")));
            foreach (var row in flags["locations"])
                Need(LovePlusOriginalLocationPredicate.Matches((uint)row["argument"], (short)row["value"], (short)row["operand"]) ==
                    ((uint)row["result"] != 0), "Original location predicate differs: " + row);
            foreach (var row in flags["rows"])
            {
                var state = new ScenarioGameState();
                for (var i=0;i<4;i++) state.WriteBitFlag(0x04000012u+(uint)i, ((uint)row["mask"] >> i) & 1);
                var input = new LovePlusLoverDreamProgressionInput(new LovePlusProgressionState(),new DateTime(2026,10,25),
                    bitFlagsAvailable:true,scenarioState:state);
                Need(new LovePlusLoverDreamConditionContext(state,input).Evaluate(199,(uint)row["argument"],0,(short)row["operand"]) ==
                    ((uint)row["result"] != 0), "Original outing selector199 differs: " + row);
            }
        }
        private static void VerifyVenueDateStage()
        {
            var state = new ScenarioGameState();
            state.NativeWeather.date = new LovePlusNativeDateWeatherState();
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var captured = new DateTime(2026, 9, 19, 12, 0, 0);
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 3, captured, 12, 0);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var image = new LovePlusLoverDateScriptState().CaptureSnapshot();
            image.cinema_selection_447 = 0;
            var date = LovePlusLoverDateScriptState.Restore(image);
            date.SetPart(10);
            uint Run(int id, params uint[] args) =>
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(id, args));

            using (LovePlusLoverDateStageCommands.Configure(commands, vm, date, new LovePlusLoverDateEvaluationState(), entry,
                progression.LoverMode, new LovePlusLoverCalendar(null, null, 0),
                progression.FriendMode.MailCallbacks, progression.Relationship))
            {
                Need(Run(373) == 6 && Run(373, 0) == 7 && Run(1001, 1) == 0,
                    "Formal Date bound the wrong captured movie or selection flag.");
                Need(Run(374) == 3 && Run(375) == 7 && Run(1002, 99) == 3 && Run(1003, 99) == 1 && Run(383) == 105,
                    "Formal Date programme/category queries differ from the September ARM sample.");
                vm.BindScriptClock(new DateTime(2026, 11, 18, 12, 0, 0));
                Need(Run(374) == 12 && Run(375) == 3 && Run(1002) == 5 && Run(1003) == 3 && Run(383) == 107,
                    "Venue queries must use the captured Process calendar instead of the Date execution date.");
                vm.BindScriptClock(new DateTime(2026, 11, 18, 22, 0, 0));
                Need(Run(383) == 105, "Seaside Park incorrectly retained its daytime background.");
            }
        }

    }
}
#endif
