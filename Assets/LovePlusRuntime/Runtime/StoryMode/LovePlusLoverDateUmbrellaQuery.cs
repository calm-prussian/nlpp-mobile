using System;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverDateUmbrellaQuery
    {
        private static uint ReadWeather(ScenarioRuntime runtime) => runtime.ScriptWeather ??
            throw new InvalidOperationException("Query requires the actual ScriptProcess weather.");

        //226 returns1 except when3ef050 says the girl may use the umbrella.
        //The +110 interaction pointer does not change the final result.
        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverDateScriptState date, Func<uint, LovePlusCoordinateAppearance> visibleAppearance,
            Func<bool> lplusActive, Func<uint> readUmbrellaMode = null, Func<int?> observedBackground = null,
            bool bindWeatherQuery = true)
        {
            if (commands == null || runtime == null || date == null || lplusActive == null)
                throw new ArgumentNullException();
            ConfigureScene(commands, runtime, () => (byte?)((date.UmbrellaFlags & 2) != 0 ? 1 : 0),
                observedBackground ?? (() => date.CurrentBackground >= 0 ? (int?)date.CurrentBackground : null),
                visibleAppearance, lplusActive, readUmbrellaMode, bindWeatherQuery);
        }

        public static void ConfigureScheduled(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverScriptProcessState process, Func<int?> background,
            Func<uint, LovePlusCoordinateAppearance> visibleAppearance)
        {
            if (commands == null || runtime == null || process == null || background == null)
                throw new ArgumentNullException();
            ConfigureScene(commands, runtime, () => null, background, visibleAppearance, () => false,
                () => process.UmbrellaMode);
        }

        internal static ScenarioCommandResult ExecuteDefault(NativeCommandContext command)
        {
            if (command.Arguments.Count == 0) return ScenarioCommandResult.Completed(1);
            var runtime = command.Runtime;
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (process == null || !runtime.ScriptWeather.HasValue) return ScenarioCommandResult.Completed(1);
            var date = runtime.LoverDateStageContext?.DateOwner;
            return Query(command, runtime.ScriptWeather.Value, process.UmbrellaMode,
                date == null ? null : (byte?)((date.UmbrellaFlags & 2) != 0 ? 1 : 0), false,
                () => runtime.ScriptBackground, null);
        }

        private static ScenarioCommandResult Query(NativeCommandContext command, uint weather, uint mode,
            byte? pending, bool suppressed, Func<int?> background, Func<uint, LovePlusCoordinateAppearance> visibleAppearance)
        {
            if (suppressed || weather == 0 || weather == 1 || mode != 1 || pending == 0)
                return ScenarioCommandResult.Completed(1);
            var girl = command.RequireLastArgument();
            var visible = girl < 3 ? visibleAppearance?.Invoke(girl) : null;
            var mask = LovePlusFashionDisplayCommands.ReadSpecialItemMask(command.Runtime, girl);
            return ScenarioCommandResult.Completed(LovePlusScriptUmbrella.IsAllowed(weather, mode, pending,
                suppressed, background(), visible?.Cloth[0], mask) ? 0u : 1u);
        }

        private static void ConfigureScene(NativeCommandRegistry commands, ScenarioRuntime runtime,
            Func<byte?> datePending, Func<int?> background, Func<uint, LovePlusCoordinateAppearance> visibleAppearance,
            Func<bool> lplusActive, Func<uint> readUmbrellaMode, bool bindWeatherQuery = true)
        {
            //1018 reads the per-process+5c capture, not mutable global weather.
            if (bindWeatherQuery)
                commands.Register(1018, c => ScenarioCommandResult.Completed(ReadWeather(runtime) <= 1 ? 1u : 0u), replace: true);
            commands.Register(226, c =>
            {
                if (c.Arguments.Count == 0) return ScenarioCommandResult.Completed(1);
                var mode = readUmbrellaMode != null ? readUmbrellaMode() :
                    LovePlusScriptProcessCommands.GetProcess(runtime)?.UmbrellaMode;
                return !mode.HasValue ? ScenarioCommandResult.Completed(1) :
                    Query(c, ReadWeather(runtime), mode.Value, datePending(), lplusActive(), background, visibleAppearance);
            }, replace: true);
        }
    }
}
