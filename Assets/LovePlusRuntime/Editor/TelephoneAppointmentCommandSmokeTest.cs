using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class TelephoneAppointmentCommandSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static readonly int[] Ids = { 112, 114, 115, 116, 117, 118, 121 };
        public static void RunFromCommandLine() => Debug.Log(RunChecks());

        public static string RunChecks()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/telephone_appointment_query_native.json"));
            if ((string)proof["code_sha256"] != CodeHash || (int)proof["frames"] != 1796)
                throw new InvalidOperationException("Appointment query proof belongs to another binary or frame scope.");
            var checks = 0;
            void Need(bool value, string message)
            { if (!value) throw new InvalidOperationException(message); checks++; }
            foreach (var id in Ids)
            foreach (var argc in new[] { 0, 1, 3 })
            {
                var registry = Registry(); var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
                Need(Execute(runtime, Call(id, Arguments(argc))) == (id is 118 or 121 ? 0u : (uint)argc),
                    "Unbound Appointment query lost its original absent return.");
            }
            foreach (var row in proof["absent"])
            {
                var id = (int)row[0]; var registry = Registry();
                var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
                var input = new LovePlusTelephoneAppointmentCommands.Inputs
                {
                    ProcessPresent = (bool)row[1], AppointmentPresent = (bool)row[2], TelephonePresent = (bool)row[2],
                    MeetingResult = () => throw new InvalidOperationException("Absent query inspected its cache.")
                };
                LovePlusTelephoneAppointmentCommands.Bind(runtime, input);
                Need(Execute(runtime, Call(id, Arguments((int)row[4]))) == (uint)row[5], "Missing Process/owner changed argc or zero return.");
            }
            byte raw = 0;
            var commands = Registry();
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
            LovePlusTelephoneAppointmentCommands.Bind(vm, CacheInputs(() => raw));
            foreach (var row in proof["cache_s8"])
            {
                raw = (byte)row[1];
                Need(Execute(vm, Call((int)row[0])) == (uint)row[2], "Signed8 cache was normalized or read from another field.");
            }
            foreach (var row in proof["change_u8"])
            {
                raw = (byte)row[0];
                Need(Execute(vm, Call(121)) == (uint)row[1], "Native121 lost its unsigned8 status narrowing.");
            }
            foreach (var row in proof["variants"])
            {
                var registry = Registry(); raw = (byte)row[1];
                var runtime = new ScenarioRuntime(new ScenarioGameState(), registry)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState((byte)row[2]) };
                LovePlusTelephoneAppointmentCommands.Bind(runtime, CacheInputs(() => raw));
                Need(Execute(runtime, Call((int)row[0], Arguments((int)row[3]))) == (uint)row[4],
                    "An Appointment query incorrectly gated replay or used an argument.");
            }
            foreach (var row in proof["date_modes"])
            {
                var reads = 0;
                var value = LovePlusTelephoneAppointmentCommands.ReadDateModeSelectable((bool)row[0], (byte)row[2],
                    row[1].Type == JTokenType.Null ? null : (byte?)row[1], () => { reads++; return DateTime.Parse((string)row[3]); });
                Need(value == (uint)row[4] && reads == ((bool)row[0] && row[1].Type == JTokenType.Null ? 1 : 0),
                    "Date mode query ignored the real weekday pointer or read the clock unnecessarily.");
            }
            foreach (var row in proof["forecast_slots"])
            {
                var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot();
                var dates = new[] { new DateTime(2024, 6, 6, 12, 0, 0), new DateTime(2024, 7, 10, 12, 0, 0) };
                for (var index = 0; index < 2; index++)
                {
                    snapshot.records[index].status = (byte)row[index];
                    snapshot.records[index].date = dates[index].ToString("O");
                    snapshot.records[index].native_empty_date_known = false;
                }
                var appointments = LovePlusLoverAppointmentState.Restore(snapshot);
                var dateObserved = DateTime.MinValue;
                var result = LovePlusTelephoneAppointmentCommands.ReadWeatherForecast(appointments,
                    date => { dateObserved = date; return (bool)row[2]; });
                Need(result == (uint)row[6] && dateObserved == new DateTime(2000, 1, 1).AddMilliseconds((long)row[5]),
                    "Forecast used another slot, draft1900, or another original private RNG.");
            }
            CheckLifetimes(ref checks);
            return "LOVEPLUS_TELEPHONE_APPOINTMENT_COMMANDS_OK checks=" + checks +
                " original1796frames/argc/signed8/status/forecast/weekday/replay/actual-owner/retired";
        }

        private static void CheckLifetimes(ref int checks)
        {
            void Need(bool value, string message)
            { if (!value) throw new InvalidOperationException(message); }
            var registry = Registry(); var state = new ScenarioGameState();
            var runtime = new ScenarioRuntime(state, registry); var owner = new object();
            var validation = 0; var hostValidation = 0; var reads = 0;
            var input = CacheInputs(() => { reads++; return 1; });
            input.Owner = () => owner; input.Validate = () => validation++;
            input.WeatherForecast = () => 3; input.TimeResult = () => -1; input.DateModeSelectable = () => 1;
            LovePlusTelephoneAppointmentCommands.Bind(runtime, input);
            LovePlusTelephoneAppointmentCommands.BindHostValidation(runtime, () => hostValidation++);
            LovePlusTelephoneAppointmentCommands.Bind(runtime, input); //Same input retains the final guard.
            LovePlusTelephoneAppointmentCommands.ConfigureBoundQueries(registry, runtime);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            foreach (var id in Ids) Execute(runtime, Call(id, 17, uint.MaxValue, 0));
            Need(validation == 7 && hostValidation == 7 && reads == 4 && before == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                "Queries lost the final guard, recomputed another query, or mutated State."); checks++;
            LovePlusTelephoneAppointmentCommands.ValidateBound(runtime);
            Need(validation == 8 && hostValidation == 8 && reads == 4,
                "A completion callback did not validate the same real binding without a synthetic command."); checks++;
            Need(Execute(runtime, Call(117)) == uint.MaxValue && Execute(runtime, Call(112)) == 3,
                "Actual present Process with a null typed projection was treated as absent."); checks++;
            Need(Reject(() => LovePlusTelephoneAppointmentCommands.Bind(runtime, CacheInputs(() => 0))), "A VM accepted another input binding."); checks++;
            var foreign = new ScenarioRuntime(state, registry);
            Need(Reject(() => Execute(foreign, Call(114))), "Another VM used the scoped Appointment handler."); checks++;
            var oldOwner = owner; owner = new object();
            Need(Reject(() => Execute(runtime, Call(114))), "A replaced borrowed owner was still used."); checks++;
            owner = oldOwner;
            LovePlusTelephoneAppointmentCommands.Retire(runtime);
            foreach (var id in Ids)
            { Need(Reject(() => Execute(runtime, Call(id))), "Retired query was still active."); checks++; }
            Need(Reject(() => LovePlusTelephoneAppointmentCommands.Bind(runtime, input)), "A retired Process was rebound."); checks++;
            Need(Reject(() => LovePlusTelephoneAppointmentCommands.ConfigureBoundQueries(registry, runtime)), "Retired queries were installed again."); checks++;
            Need(Reject(() => LovePlusTelephoneAppointmentCommands.BindHostValidation(runtime, () => { })), "Retired host validation was installed again."); checks++;

            registry = Registry(); runtime = new ScenarioRuntime(state, registry)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(0) };
            LovePlusTelephoneAppointmentCommands.Bind(runtime, CacheInputs(() => 1));
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(0);
            Need(Reject(() => Execute(runtime, Call(114))), "Replacement typed Process inherited the cache."); checks++;

            registry = Registry(); runtime = new ScenarioRuntime(state, registry)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(0) };
            LovePlusTelephoneAppointmentCommands.Bind(runtime, CacheInputs(() => 1));
            LovePlusProcessKvsCommands.RetireProcess(runtime.LoverScriptProcess);
            Need(Reject(() => Execute(runtime, Call(115))), "Disposed Process KVS still served Appointment queries."); checks++;

            registry = Registry(); runtime = new ScenarioRuntime(state, registry);
            LovePlusTelephoneAppointmentCommands.Bind(runtime, CacheInputs(() => 1));
            typeof(ScenarioRuntime).GetField("<GameState>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(runtime, new ScenarioGameState());
            Need(Reject(() => Execute(runtime, Call(116))), "Replacement State inherited the cache."); checks++;

            foreach (var replacement in new[] { true, false })
            {
                registry = Registry(); runtime = new ScenarioRuntime(state, registry);
                var stage = (LovePlusLoverDateStageContext)FormatterServices.GetUninitializedObject(typeof(LovePlusLoverDateStageContext));
                runtime.LoverDateStageContext = stage;
                LovePlusTelephoneAppointmentCommands.Bind(runtime, CacheInputs(() => 1));
                if (replacement) runtime.LoverDateStageContext = (LovePlusLoverDateStageContext)FormatterServices.GetUninitializedObject(typeof(LovePlusLoverDateStageContext));
                else stage.Dispose();
                Need(Reject(() => Execute(runtime, Call(114))), "Replaced/disposed Stage inherited Appointment input."); checks++;
            }
            registry = Registry(); runtime = new ScenarioRuntime(state, registry);
            var dateStage = (LovePlusLoverDateStageContext)FormatterServices.GetUninitializedObject(typeof(LovePlusLoverDateStageContext));
            runtime.LoverDateStageContext = dateStage;
            var property = typeof(LovePlusLoverDateStageContext).GetProperty("Process");
            property.SetValue(dateStage, new LovePlusLoverScriptProcessState(0));
            LovePlusTelephoneAppointmentCommands.Bind(runtime, CacheInputs(() => 1));
            property.SetValue(dateStage, new LovePlusLoverScriptProcessState(0));
            Need(Reject(() => Execute(runtime, Call(117))), "Replacement Date Process inherited Appointment input."); checks++;
        }

        private static NativeCommandRegistry Registry()
        {
            var registry = new NativeCommandRegistry(); LovePlusTelephoneAppointmentCommands.ConfigureDefault(registry); return registry;
        }
        private static LovePlusTelephoneAppointmentCommands.Inputs CacheInputs(Func<byte> raw) =>
            new LovePlusTelephoneAppointmentCommands.Inputs
            {
                AppointmentPresent = true, TelephonePresent = true,
                MeetingResult = () => unchecked((sbyte)raw()), ScheduleResult = () => unchecked((sbyte)raw()),
                PlaceResult = () => unchecked((sbyte)raw()), DraftStatus = raw
            };
        private static uint[] Arguments(int count) => count == 0 ? Array.Empty<uint>() :
            count == 1 ? new uint[] { uint.MaxValue } : new uint[] { 17, 19, uint.MaxValue };
        private static bool Reject(Action action)
        { try { action(); } catch (InvalidOperationException) { return true; } return false; }
    }
}
