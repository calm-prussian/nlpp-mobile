using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LightweightQueryCommandsSmokeTest
    {
        private static readonly uint[] Ids = { 198, 199, 824, 1091, 962, 1067, 958, 1069 };
        private static int checks;

        public static void RunFromCommandLine() => Debug.Log("LIGHTWEIGHT_QUERY_COMMANDS_PASS checks=" + RunChecks());

        public static int RunChecks()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/lightweight-query-native.json"));
            Need((string)proof["schema"] == "loveplus-lightweight-query-native-v1", "Query fixture schema differs.");
            var japanese = new HashSet<int>(proof["fashion"]["japanese_bodies"].Values<int>());
            var swimwear = new HashSet<int>(proof["fashion"]["swimwear_bodies"].Values<int>());
            var hats = proof["fashion"]["hat_normalization"].ToDictionary(row => (int)row[0], row => (int)row[1]);
            Need(japanese.Count == 30 && swimwear.Count == 26 && hats.Count == 27, "Original lookup sizes differ.");
            var selected = new LovePlusCoordinateAppearance();
            for (var value = (int)short.MinValue; value <= short.MaxValue; value++)
            {
                Need(LovePlusVisibleFashionQueries.IsJapaneseClothing(value) == japanese.Contains(value), "422d9c body differs: " + value);
                Need(LovePlusVisibleFashionQueries.IsSwimwear(value) == swimwear.Contains(value), "413900 body differs: " + value);
                selected.Hair = value;
                Need(LovePlusLoverDatePreferences.IsWearingHat(selected) == hats.ContainsKey(value), "422608 hat differs: " + value);
            }

            foreach (var row in proof["fashion"]["projected"])
            {
                var projected = row["projected"].ToObject<LovePlusCoordinateAppearance>();
                var before = JsonConvert.SerializeObject(projected);
                var reads = 0;
                var input = new LovePlusLightweightQueryCommands.Inputs
                {
                    ProcessPresent = true,
                    ProjectFashion = girl => { reads++; Need(girl == 0, "Query selected another girl's Fashion."); return projected; }
                };
                Need(Execute((uint)row["id"], new uint[] { 0 }, input) == (uint)row["result"], "Original projected Fashion query differs: " + row);
                Need(reads == 1, "Fashion query ran projection more than once.");
                Need(before == JsonConvert.SerializeObject(projected), "Query changed a supplied projection.");
            }

            foreach (var row in proof["scalar"]["absent"])
            {
                var reads = 0;
                var input = new LovePlusLightweightQueryCommands.Inputs
                {
                    ProcessPresent = (bool)row["process"], PlayerPresent = false,
                    ProjectFashion = girl => { reads++; return null; }, Hour = () => 0,
                    ClockMode = () => 0, RawWeekday = () => 0
                };
                var id = (uint)row["id"];
                var args = row["args"].Values<uint>().ToArray();
                Need(Execute(id, args, input) == (uint)row["result"], "Original absent owner guard differs.");
                var fashion = id == 198 || id == 199 || id == 824 || id == 1091;
                Need(reads == (fashion && (bool)row["process"] && args.Length != 0 && args.Last() < 3 ? 1 : 0),
                    "Invalid girl/arity/Process inspected Fashion.");
            }
            foreach (var row in proof["scalar"]["hours"])
            {
                var input = new LovePlusLightweightQueryCommands.Inputs
                {
                    ProcessPresent = (bool)row["process"], Hour = () => unchecked((sbyte)(byte)row["hour"])
                };
                Need(Execute(1067, Array.Empty<uint>(), input) == (uint)row["result"], "Original signed hour differs.");
            }
            foreach (var row in proof["scalar"]["abilities"])
            {
                var axes = row["points"].Values<short>().ToArray();
                var reads = 0;
                var input = new LovePlusLightweightQueryCommands.Inputs
                {
                    ProcessPresent = true, PlayerPresent = (bool)row["player"],
                    ReadAbilityAxis = axis => { reads++; return axes[axis]; }
                };
                Need(Execute(962, row["args"].Values<uint>().ToArray(), input) == (uint)row["result"], "Original four ability grades differ.");
                Need(reads == ((bool)row["player"] ? 4 : 0), "Missing Player read ability fields.");
            }

            var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("主", "人", "しゅ", "じん", 1, 1), null, 0);
            foreach (var row in proof["calendar"]["cases"])
            {
                var clock = DateTime.Parse((string)row["date"], System.Globalization.CultureInfo.InvariantCulture);
                var input = new LovePlusLightweightQueryCommands.Inputs
                {
                    ProcessPresent = true, ClockMode = () => (byte)row["mode"],
                    TodayPresent = (bool)row["today"], Calendar = calendar,
                    RawWeekday = () => (byte)row["weekday"], Clock = () => clock
                };
                Need(Execute((uint)row["id"], row["args"].Values<uint>().ToArray(), input) == (uint)row["result"],
                    "Original captured Today calendar query differs: " + row);
            }
            foreach (var row in proof["calendar"]["raw_weekday"])
            {
                var input = new LovePlusLightweightQueryCommands.Inputs
                {
                    ProcessPresent = true, ClockMode = () => (byte)row["mode"],
                    TodayPresent = (bool)row["today"], RawWeekday = () => (byte)row["weekday"],
                    Clock = () => throw new InvalidOperationException("Fallback inspected an invalid date.")
                };
                Need(Execute(958, new uint[] { 17, 19 }, input) == (uint)row["result"], "Original raw weekday fallback differs.");
            }
            CheckUnknownAndLifetime();
            CheckExistingRegistrars(calendar);
            CheckDateStageMode(calendar);
            return checks;
        }

        private static void CheckUnknownAndLifetime()
        {
            foreach (var id in Ids)
            {
                var args = new uint[] { 0 };
                Need(Execute(id, args, new LovePlusLightweightQueryCommands.Inputs { ProcessPresent = false }) == 0,
                    "Absent Process inspected another unknown owner.");
                Need(Execute(id, args, null) == 0, "A truly absent standalone Process did not return0.");
                ExpectFault(id, args, new LovePlusLightweightQueryCommands.Inputs { ProcessPresent = null });
                ExpectFault(id, args, new LovePlusLightweightQueryCommands.Inputs { ProcessPresent = true });
            }
            var missing = new ScenarioGameState();
            Need(!LovePlusLightweightQueryCommands.ReadAbilityAxis(missing, 0).HasValue, "Missing old ability became zero.");
            for (uint axis = 0; axis < 4; axis++)
                missing.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(axis), unchecked((uint)(short)(axis == 0 ? -1 : 255)));
            Need(LovePlusLightweightQueryCommands.ReadAbilityAxis(missing, 0) == -1, "Actual ability key lost signed16.");
            Need(LovePlusLightweightQueryCommands.AbilityPointTotal(axis => LovePlusLightweightQueryCommands.ReadAbilityAxis(missing, axis)) == 18,
                "Actual ability keys were not read independently.");
            var partial = new ScenarioGameState();
            partial.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(0), 255);
            ExpectFault(962, Array.Empty<uint>(), new LovePlusLightweightQueryCommands.Inputs
            {
                ProcessPresent = true, PlayerPresent = true,
                ReadAbilityAxis = axis => LovePlusLightweightQueryCommands.ReadAbilityAxis(partial, axis)
            });
            //Mode0 does not even require an observed Today pointer or a date.
            Need(Execute(958, Array.Empty<uint>(), new LovePlusLightweightQueryCommands.Inputs
            {
                ProcessPresent = true, ClockMode = () => 0, RawWeekday = () => 6
            }) == 1, "Skip mode borrowed an unrelated Calendar or DateTime weekday.");
            Need(Execute(1069, Array.Empty<uint>(), new LovePlusLightweightQueryCommands.Inputs
            {
                ProcessPresent = true, ClockMode = () => 0
            }) == 0, "Skip exam query required Today or clock.");
            foreach (var id in new uint[] { 198, 199, 824, 1091 })
            {
                Need(Execute(id, Array.Empty<uint>(), null) == 0, "Empty fashion query required an owner.");
                Need(Execute(id, new[] { uint.MaxValue }, null) == 0, "Invalid girl wrapped into a real girl.");
            }
            Need(Execute(1067, Array.Empty<uint>(), null, runtime => runtime.ScriptClockHour = 255) == uint.MaxValue,
                "Existing explicit captured hour required an unrelated new binding.");
            ExpectFault(1067, Array.Empty<uint>(), new LovePlusLightweightQueryCommands.Inputs
            {
                ProcessPresent = true, Hour = () => 12
            }, runtime => LovePlusLightweightQueryCommands.Retire(runtime));
            ExpectFault(1067, Array.Empty<uint>(), new LovePlusLightweightQueryCommands.Inputs
            {
                ProcessPresent = true, Hour = () => 12
            }, runtime => runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState());
        }

        private static void CheckExistingRegistrars(LovePlusLoverCalendar calendar)
        {
            var commands = new NativeCommandRegistry();
            LovePlusVisibleFashionQueries.Configure(commands, _ => new LovePlusCoordinateAppearance { Hair = 431 });
            LovePlusLoverDateClockQueries.Configure(commands, null, null, () => new DateTime(2026, 1, 1), calendar);
            Need(commands.TryGetHandler(824, out var inner), "Existing fashion command missing.");
            var archived = 0;
            commands.Register(824, context => { archived++; return inner(context); }, replace: true);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var reads = 0;
            LovePlusLightweightQueryCommands.Bind(runtime, new LovePlusLightweightQueryCommands.Inputs
            {
                ProcessPresent = true, ProjectFashion = _ => { reads++; return new LovePlusCoordinateAppearance { Cloth = new[] { 79, -1, -1, -1 } }; }
            });
            Run(runtime, 824, new uint[] { 0 });
            Need(runtime.ReturnValue == 1 && archived == 1 && reads == 1, "Binding replaced the archive wrapper or bypassed the new reader.");

            commands = new NativeCommandRegistry();
            LovePlusLoverDateClockQueries.Configure(commands, null, null, () => new DateTime(2026, 1, 1), calendar);
            runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            LovePlusLightweightQueryCommands.Bind(runtime, new LovePlusLightweightQueryCommands.Inputs
            {
                ProcessPresent = true, ClockMode = () => 0
            });
            Run(runtime, 1069, Array.Empty<uint>());
            Need(runtime.ReturnValue == 0, "Existing Date exam registrar did not delegate to actual bound mode.");
        }

        private static void CheckDateStageMode(LovePlusLoverCalendar calendar)
        {
            var clock = new DateTime(2026, 1, 1, 9, 0, 0);
            foreach (var skip in new[] { false, true })
            {
                var appointments = skip ? (LovePlusLoverAppointmentState)Activator.CreateInstance(
                    typeof(LovePlusLoverAppointmentState),
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                    null, new object[] { true }, null) : new LovePlusLoverAppointmentState();
                appointments.BeginDraft(0);
                appointments.SelectDate(clock);
                appointments.SelectSpot(201);
                appointments.CommitDraft(true);
                //This is the real admitted-entry constructor with controlled
                //draft/weekday input, not proof of a natural Skip invitation.
                var entry = skip ? (LovePlusLoverDateEntryContext)typeof(LovePlusLoverDateEntryContext)
                    .GetMethod("FromSkipDateTask", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(null, new object[] { appointments, (byte)4 }) :
                    LovePlusLoverDateEntryContext.FromMainDateTask(appointments, clock);
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2025, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var date = new LovePlusLoverDateScriptState();
                date.SetSelectedSkills(new[] { 28, 28, 28 });
                var state = new ScenarioGameState();
                state.NativeWeather.date = new LovePlusNativeDateWeatherState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands);
                using (var stage = LovePlusLoverDateStageCommands.Configure(commands, runtime, date,
                    new LovePlusLoverDateEvaluationState(), entry, progression.LoverMode, calendar,
                    progression.FriendMode.MailCallbacks, progression.Relationship))
                {
                    Need(stage.Process.ContextClockMode == (skip ? 0 : 1), "Date Process lost its admitted clock mode.");
                    Run(runtime, 958, Array.Empty<uint>());
                    Need(runtime.Status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == (skip ? 0u : 1u),
                        "Unbound Date registrar ignored the actual Skip clock mode.");
                    LovePlusLightweightQueryCommands.Bind(runtime, new LovePlusLightweightQueryCommands.Inputs
                    {
                        ProcessPresent = true, ClockMode = () => stage.Process.ContextClockMode,
                        TodayPresent = true, Calendar = calendar, Clock = () => clock, RawWeekday = () => stage.Clock.weekday
                    });
                    Run(runtime, 958, Array.Empty<uint>());
                    Need(runtime.Status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == (skip ? 0u : 1u),
                        "Bound Date registrar did not retain raw e5 or actual calendar.");
                }
            }
        }

        private static NativeCommandRegistry Registry()
        {
            var commands = new NativeCommandRegistry();
            foreach (var id in Ids)
            {
                var native = id;
                commands.Register(native, context => LovePlusLightweightQueryCommands.Execute(context, native));
            }
            return commands;
        }

        private static uint Execute(uint native, uint[] args, LovePlusLightweightQueryCommands.Inputs input,
            Action<ScenarioRuntime> afterBinding = null)
        {
            var runtime = new ScenarioRuntime(new ScenarioGameState(), Registry());
            if (input != null) LovePlusLightweightQueryCommands.Bind(runtime, input);
            afterBinding?.Invoke(runtime);
            Run(runtime, native, args);
            Need(runtime.Status == ScenarioRuntimeStatus.Completed, "Query VM failed: " + runtime.Error);
            Need(runtime.RegisteredAsyncCommands.Count == 0, "Read-only query registered an async waiter.");
            return runtime.ReturnValue;
        }

        private static void ExpectFault(uint native, uint[] args, LovePlusLightweightQueryCommands.Inputs input,
            Action<ScenarioRuntime> afterBinding = null)
        {
            var runtime = new ScenarioRuntime(new ScenarioGameState(), Registry());
            LovePlusLightweightQueryCommands.Bind(runtime, input);
            afterBinding?.Invoke(runtime);
            Run(runtime, native, args);
            Need(runtime.Status == ScenarioRuntimeStatus.Faulted, "Unknown/retired Process silently returned a fabricated result.");
        }

        private static void Run(ScenarioRuntime runtime, uint native, uint[] args)
        {
            var value = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { new ScenarioOperation
                    {
                        op = "call_native", function_id = native, argument_count = args.Length, source_offsets = new[] { 0, 1 },
                        arguments = args.Select((word, index) => new ScenarioArgument
                        {
                            push_index = index, value = new ScenarioExpression { kind = "constant", value = word }
                        }).ToArray()
                    } },
                    state_out = new ScenarioBlockState { accumulator = value, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = value }
                } }
            });
        }

        private static void Need(bool value, string message)
        {
            checks++;
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
