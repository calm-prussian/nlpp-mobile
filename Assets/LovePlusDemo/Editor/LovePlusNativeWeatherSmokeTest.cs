using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeWeatherSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
            var result = Execute(registry, runtime, 180);
            // ARM 0x3ac724: no global date owner returns 1, independently of
            // the script owner's weather (getWeather, ID 616).
            if (result.ReturnValue != 1)
                throw new InvalidOperationException($"Native absent-date weather: expected 1, actual {result.ReturnValue}");
            var type = typeof(ScenarioGameState).Assembly.GetType("LovePlus.Scenario.LovePlusNativeDateWeatherState");
            if (type == null) throw new InvalidOperationException("Native date/weather owner is missing");
            var data = JObject.Parse(File.ReadAllText("build/native-weather/fixtures.json"));
            var count = 0;
            foreach (var row in data["dates"])
            {
                if (row["state"].Type == JTokenType.Null) continue;
                var state = row["state"].ToObject(type);
                var changed = (bool)type.GetMethod("Change").Invoke(state, new object[] { (uint)row["selector"] });
                var weather = (uint)type.GetProperty("Weather").GetValue(state);
                if (changed != (bool)row["expected"]["changed"] || weather != (uint)row["expected"]["weather"] ||
                    (uint)type.GetField("selected").GetValue(state) != (uint)row["expected"]["selected"])
                    throw new InvalidOperationException("Native date weather transition differs: " + row);
                count++;
            }
            Debug.Log($"LOVEPLUS_NATIVE_DATE_WEATHER_OK: {count + 1}");
            var histories = 0;
            foreach (var row in data["histories"])
            {
                var input = (JObject)row["initial"].DeepClone();
                if (input["history"]?.Type == JTokenType.Object && input["history"]["records"].Type != JTokenType.Null)
                    input["history"]["records"] = Convert.ToBase64String(Hex((string)input["history"]["records"]));
                var state = input.ToObject<LovePlusNativeWeatherState>();
                foreach (var step in row["steps"])
                {
                    state.ChangeWeather((uint)step["selector"]);
                    var expected = step["expected"];
                    if (state.weather != (uint)expected["weather"] || state.wind != (uint)expected["wind"])
                        throw new InvalidOperationException("Native history weather/wind differs: " + step);
                    if (expected["history"] != null)
                    {
                        var h = expected["history"];
                        var actualBytes = state.history.records == null ? null :
                            BitConverter.ToString(state.history.records).Replace("-", "").ToLowerInvariant();
                        if (state.history.previous != (ushort)h["previous"] || state.history.current != (ushort)h["current"] ||
                            state.history.next != (ushort)h["next"] || state.history.sequence != (ushort)h["sequence"] ||
                            actualBytes != (string)h["records"])
                            throw new InvalidOperationException("Native history record/cursor mutation differs: " + step["selector"]);
                    }
                    histories++;
                }
            }
            Debug.Log($"LOVEPLUS_NATIVE_WEATHER_HISTORY_OK: {histories}");
            VerifyOwnersAndSnapshot(data);
        }

        private static byte[] Hex(string value)
        {
            var result = new byte[value.Length / 2];
            for (var i = 0; i < result.Length; i++) result[i] = Convert.ToByte(value.Substring(i * 2, 2), 16);
            return result;
        }

        private static void VerifyOwnersAndSnapshot(JObject data)
        {
            var host = new GameObject("Native weather VM and scene owners");
            try
            {
                var sink = host.AddComponent<LovePlusBackgroundPresentationController>();
                var registry = LovePlusNativeCommands.CreateDefault(null, background: sink);
                var game = new ScenarioGameState();
                var runtime = new ScenarioRuntime(game, registry);
                if (Execute(registry, runtime, 1113, 2).ReturnValue != 1 ||
                    Execute(registry, runtime, 587).ReturnValue != 0 || sink.WindStrength != 0)
                    throw new InvalidOperationException("Missing Process mutated wind or lost argc.");
                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(1);
                Execute(registry, runtime, 181, 3);
                if (Execute(registry, runtime, 180).ReturnValue != 1 || Execute(registry, runtime, 616).ReturnValue != 1)
                    throw new InvalidOperationException("Absent date owner leaked requested weather into the script");
                game.NativeWeather.date = new LovePlusNativeDateWeatherState { baseline=2, selected=0 };
                var appointments = new LovePlusLoverAppointmentState();
                appointments.BeginDraft(0);
                appointments.SelectDate(new DateTime(2026, 7, 25, 12, 0, 0));
                appointments.SelectSpot(205);
                appointments.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, new DateTime(2026, 7, 25, 12, 0, 0));
                new LovePlusLoverDateWeatherContext(new LovePlusLoverDateScriptState(), game, entry, null)
                    .Configure(registry, runtime);
                Execute(registry, runtime, 181, 4);
                if (Execute(registry, runtime, 180).ReturnValue != 1) throw new InvalidOperationException("Automatic weather table not used by VM");
                JToken fixture = null;
                foreach (var row in data["histories"])
                    if ((bool)row["initial"]["replay"] && (bool)row["initial"]["enabled"] &&
                        (int)row["initial"]["history"]["mode"] == 0 && (int)row["initial"]["history"]["current"] == 190)
                    { fixture = row; break; }
                var h = fixture["initial"]["history"];
                game.NativeWeather.history = new LovePlusNativeWeatherHistory
                {
                    records=Hex((string)h["records"]), current=190, previous=65535,
                    next=191, sequence=65534, mode=0
                };
                game.NativeWeather.enabled = true;
                game.NativeWeather.replay = true;
                Execute(registry, runtime, 181, 2);
                if (Execute(registry, runtime, 180).ReturnValue != 2 || Execute(registry, runtime, 616).ReturnValue != 3 ||
                    Execute(registry, runtime, 587).ReturnValue != 2 || sink.WindStrength != 0)
                    throw new InvalidOperationException("Date, script, history and scene wind owners were conflated");
                if (Execute(registry, runtime, 1113, 2, 1).ReturnValue != 2 || sink.WindStrength != 1 ||
                    Execute(registry, runtime, 587).ReturnValue != 1 || game.NativeWeather.wind != 2)
                    throw new InvalidOperationException("Explicit wind did not reach the Process and scene independently.");
                if (Execute(registry, runtime, 1113, 17).ReturnValue != 1 || Execute(registry, runtime, 587).ReturnValue != 1)
                    throw new InvalidOperationException("Invalid wind overwrote a valid scene value.");
                var next = new ScenarioRuntime(game, registry) { LoverScriptProcess = new LovePlusLoverScriptProcessState(0) };
                if (Execute(registry, next, 587).ReturnValue != 2)
                    throw new InvalidOperationException("One Process leaked a temporary wind override into another.");
                var snapshot = JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(game.CaptureSnapshot()));
                var restored = ScenarioGameState.FromSnapshot(snapshot);
                if (restored.NativeWeather.weather != 3 || restored.NativeWeather.DateWeather != 2 ||
                    restored.NativeWeather.history.current != 191 || restored.NativeWeather.wind != 2)
                    throw new InvalidOperationException("Native weather owner snapshot was lost");
                restored.NativeWeather.history.records[0] = 99;
                if (game.NativeWeather.history.records[0] == 99 || snapshot.native_weather.history.records[0] == 99)
                    throw new InvalidOperationException("Weather snapshots alias live history");
                var legacy = new ScenarioGameState().CaptureSnapshot();
                legacy.native_weather = null;
                legacy.native_values = new[]
                {
                    new ScenarioStateValue { id=unchecked(0xA5000000u + 180u * 65537u), value=3 },
                    new ScenarioStateValue { id=unchecked(0xA5000000u + 1113u * 65537u), value=2 }
                };
                var migrated = ScenarioGameState.FromSnapshot(legacy);
                if (migrated.NativeWeather.weather != 3 || migrated.NativeWeather.wind != 2 || migrated.NativeWeather.date != null)
                    throw new InvalidOperationException("Legacy script weather migration invented/lost a date owner");
                var database = LovePlusBackgroundDocument.FromJson(File.ReadAllText(
                    "Assets/LovePlusContent/LovePlusDemo/Runtime/unity_backgrounds_v1.json"));
                sink.Initialize(host.AddComponent<Camera>(), database);
                game.NativeWeather.history = null;
                //These seven vectors exercise a standalone background with no
                //captured Process weather. Leave the prior replay VM behind.
                runtime = new ScenarioRuntime(game, registry);
                foreach (var row in data["background"])
                {
                    game.NativeWeather.weather = (uint)row["weather"];
                    Execute(registry, runtime, 55, 0);
                    if (LovePlus.Models.LovePlusNativeLighting.ScenePreset != (int)row["preset"] ||
                        sink.NativeLightingEnvironment != (int)row["environment"])
                        throw new InvalidOperationException("Weather applied before original background lighting selection: " + row);
                }
                Debug.Log("LOVEPLUS_NATIVE_WEATHER_COMMAND_OK: independent owners, original history advance, snapshot round trip");
                Debug.Log("LOVEPLUS_NATIVE_WEATHER_BACKGROUND_OK: 7 transitions, prior weather, invalid-input retention");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        internal static ScenarioCommandResult Execute(NativeCommandRegistry registry, ScenarioRuntime runtime,
            uint function, params uint[] arguments) => registry.Execute(
                (NativeCommandContext)Activator.CreateInstance(typeof(NativeCommandContext),
                    BindingFlags.Instance | BindingFlags.NonPublic, null,
                    new object[] { runtime, new ScenarioOperation { op="call_native", function_id=function,
                        argument_count=arguments.Length }, arguments }, null));
    }
}
