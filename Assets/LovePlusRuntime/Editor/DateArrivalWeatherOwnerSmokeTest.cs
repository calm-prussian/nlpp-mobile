using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class DateArrivalWeatherOwnerSmokeTest
    {
        public static string RunChecks(string root)
        {
            var checks = 0;
            void Need(bool ok, string message)
            { if (!ok) throw new InvalidOperationException(message); checks++; }
            var cases = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "tools/data/lover_date_arrival_dispatch_native.json")))["cases"];
            var nullCalendarCases = 0;
            foreach (var row in cases)
            {
                var input = row["input"];
                if ((bool)input["calendar_present"] || !(bool)input["date_present"] ||
                    !(bool)input["context_present"] || (int)input["arrival_mode"] == 0) continue;
                var clock = input["execution"].ToObject<int[]>();
                if (clock[4] > 23 || clock[5] > 59 || clock[6] > 59 ||
                    (int)input["scheduled_hour"] > 23 || (int)input["scheduled_minute"] > 59) continue;
                var map = unchecked((short)(int)input["main_map"]);
                LovePlusLoverAppointmentCatalog.FindOriginalMap(map);
                var executed = new DateTime(clock[0], clock[1], clock[2], clock[4], clock[5], clock[6], clock[7]);
                var entry = LovePlusLoverDateEntryContext.FromArchive(0, map, executed,
                    (byte)input["scheduled_hour"], (byte)input["scheduled_minute"]);
                var date = new LovePlusLoverDateScriptState((int)input["context_replay"] != 0);
                date.InitializeEntryLocationAndHunger(map, executed);
                LovePlusLoverModeState lover = null;
                var mode = (int)input["relationship_mode"];
                if ((bool)input["player_present"] && (mode == 2 || mode == 3))
                {
                    var progression = new LovePlusProgressionState();
                    var girl = (uint)input["active_girl"];
                    progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl),
                        new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                    var saved = progression.LoverMode.CaptureSnapshot();
                    saved.native_mode = mode; saved.shared.character_type = (int)input["character"];
                    saved.feeling = (int)input["feeling"];
                    lover = LovePlusLoverModeState.FromSnapshot(saved);
                }
                var commands = new NativeCommandRegistry();
                new LovePlusLoverDateArrivalContext(date, entry, lover, null).Configure(commands);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                var beforeDate = JsonConvert.SerializeObject(date.CaptureSnapshot());
                var beforeLover = lover == null ? null : JsonConvert.SerializeObject(lover.CaptureSnapshot());
                Need(Execute(runtime, 140, row["vm_push_arguments"].ToObject<uint[]>()) == (uint)row["result"],
                    "Original140 observed NULL Calendar differs: " + input);
                Need(beforeDate == JsonConvert.SerializeObject(date.CaptureSnapshot()) &&
                    beforeLover == (lover == null ? null : JsonConvert.SerializeObject(lover.CaptureSnapshot())),
                    "NULL Calendar arrival changed Date or Lover.");
                nullCalendarCases++;
            }
            Need(nullCalendarCases > 100, "Original NULL Calendar controls were silently excluded.");

            //Query129 uses its real date-only implementation and reads no
            //constructor resources/profile fields. No calendar result is mocked.
            var calendar = (LovePlusLoverCalendar)FormatterServices.GetUninitializedObject(typeof(LovePlusLoverCalendar));
            var day = new DateTime(2026, 7, 11, 12, 0, 0);
            Need(calendar.TryIsDay(day, 129, out var summer) && summer,
                "Calendar129 real summer boundary is unavailable.");
            var weatherEntry = LovePlusLoverDateEntryContext.FromArchive(0, 305, day, 12, 0);
            var weatherDate = new LovePlusLoverDateScriptState();
            weatherDate.InitializeEntryLocationAndHunger(305, day); weatherDate.SetPart(2);
            var state = new ScenarioGameState();
            state.NativeWeather.date = new LovePlusNativeDateWeatherState { selected = 2, baseline = 0 };
            var registry = new NativeCommandRegistry();
            var vm = new ScenarioRuntime(state, registry);
            new LovePlusLoverDateWeatherContext(weatherDate, state, weatherEntry, calendar).Configure(registry, vm);
            Need(Execute(vm, 142) == 0, "Independent142 borrowed a construction Calendar without an actual Process.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(Fails<NotSupportedException>(() => Execute(vm, 142)),
                "Present Process with unobserved Calendar was treated as NULL or borrowed construction state.");
            var validated = 0;
            var inputs = new LovePlusReviewedStateQueryCommands.Inputs
            { ProcessPresent = true, Calendar = null, Validate = () => validated++ };
            LovePlusReviewedStateQueryCommands.Bind(vm, inputs);
            Need(Execute(vm, 142) == 0 && validated == 1,
                "Observed Process+120 NULL did not override the non-NULL construction Calendar.");
            inputs.Calendar = calendar;
            Need(Execute(vm, 142, 19, uint.MaxValue) == 1 && validated == 2,
                "142 did not read the actual Process Calendar or incorrectly imposed arity.");
            inputs.ProcessPresent = false;
            Need(Execute(vm, 142) == 0, "Actual Process absence did not clear142 before the Date predicate.");
            inputs.ProcessPresent = true;
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay);
                Need(Execute(vm, 142) == 1, "142 acquired a ScriptProcess replay gate.");
            }
            var observation = new LovePlusLoverDateWeatherContext.ProcessCalendarObservation(false, calendar);
            var explicitRegistry = new NativeCommandRegistry();
            var explicitVm = new ScenarioRuntime(state, explicitRegistry);
            new LovePlusLoverDateWeatherContext(weatherDate, state, weatherEntry, null).Configure(explicitRegistry,
                explicitVm, () => observation);
            Need(Execute(explicitVm, 142) == 0, "Deferred Process provider was observed too early.");
            observation = new LovePlusLoverDateWeatherContext.ProcessCalendarObservation(true, null);
            Need(Execute(explicitVm, 142) == 0, "Explicit NULL Process Calendar used the construction source.");
            observation = new LovePlusLoverDateWeatherContext.ProcessCalendarObservation(true, calendar);
            Need(Execute(explicitVm, 142) == 1, "Late bound actual Process Calendar was not observed.");
            var foreignVm = new ScenarioRuntime(state, explicitRegistry);
            Need(Fails<InvalidOperationException>(() => Execute(foreignVm, 142)), "142 reused another VM's Process Calendar.");
            Need(Execute(explicitVm, 180) == 2, "142 owner binding changed180.");
            Execute(explicitVm, 181, 0);
            Need(state.NativeWeather.date.selected == 0 && state.NativeWeather.weather == 0,
                "142 owner binding changed181.");
            return "LOVEPLUS_DATE_ARRIVAL_WEATHER_OWNER_OK checks=" + checks + " nullCalendar=" + nullCalendarCases +
                " original140/actual142Process/explicitNULL/lateCalendar/replay/VM;device=0";
        }

        private static uint Execute(ScenarioRuntime runtime, uint native, params uint[] arguments)
        {
            var commands = (NativeCommandRegistry)typeof(ScenarioRuntime).GetField("commands",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(runtime);
            if (!commands.TryGetHandler(native, out var handler))
                throw new InvalidOperationException("Missing test handler " + native);
            var operation = new ScenarioOperation { op = "call_native", function_id = (int)native,
                argument_count = arguments.Length, source_offsets = new[] { 0, 1 } };
            //NativeCommandContext is intentionally internal in Runtime. Keep
            //this Editor fixture in a separate assembly without widening it.
            var constructor = typeof(NativeCommandContext).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(ScenarioRuntime), typeof(ScenarioOperation), typeof(IReadOnlyList<uint>) }, null);
            var context = (NativeCommandContext)constructor.Invoke(new object[] { runtime, operation, arguments });
            return handler(context).ReturnValue;
        }
        private static bool Fails<T>(Action action) where T : Exception
        { try { action(); } catch (T) { return true; } return false; }
    }
}
