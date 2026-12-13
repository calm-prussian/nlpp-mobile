using System;

namespace LovePlus.Scenario
{
    /// <summary>Weather/map bindings shared by successive DatePlay stage VMs.
    /// Persist both the script snapshot and ScenarioGameState weather, then bind
    /// them again after restore. MapParam is used with no dynamic map overrides.
    /// This does not allocate the full DatePlay host or render an umbrella.</summary>
    public sealed class LovePlusLoverDateWeatherContext
    {
        /// <summary>The actual native142 ScriptProcess and its +120 Calendar.
        /// A present Process with null Calendar is an observed original NULL,
        /// distinct from an unknown Calendar source.</summary>
        public readonly struct ProcessCalendarObservation
        {
            public bool ProcessPresent { get; }
            public LovePlusLoverCalendar Calendar { get; }

            public ProcessCalendarObservation(bool processPresent, LovePlusLoverCalendar calendar)
            { ProcessPresent = processPresent; Calendar = calendar; }
        }

        private readonly LovePlusLoverDateScriptState date;
        private readonly ScenarioGameState game;
        private readonly LovePlusLoverDateEntryContext entry;
        private readonly LovePlusLoverCalendar calendar;

        public LovePlusLoverDateWeatherContext(LovePlusLoverDateScriptState date, ScenarioGameState game,
            LovePlusLoverDateEntryContext entry, LovePlusLoverCalendar calendar)
        {
            this.date = date ?? throw new ArgumentNullException(nameof(date));
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            this.entry = entry ?? throw new ArgumentNullException(nameof(entry));
            this.calendar = calendar;
            if (game.NativeWeather.date == null)
                throw new InvalidOperationException("Date weather must be initialized from its entry clock and calendar.");
            SynchronizeWeather();
        }

        // Native date weather and script state refer to the same original owner.
        // Refresh the view before each query rather than retaining a stale stage
        // copied when the previous script VM was created.
        private LovePlusNativeDateWeatherState SynchronizeWeather()
        {
            var weather = game.NativeWeather.date;
            if (weather == null) throw new InvalidOperationException("Date weather owner was removed during its transaction.");
            weather.mode = (int)date.Stage;
            weather.special = date.IsReplay;
            return weather;
        }

        public bool NeedsDestinationChange() => NeedsDestinationChange(calendar);

        public bool NeedsDestinationChange(LovePlusLoverCalendar actualCalendar)
        {
            Func<bool> seasonal = null;
            if (actualCalendar != null) seasonal = () =>
            {
                if (!actualCalendar.TryIsDay(entry.ExecutedAt, 129, out var result))
                    throw new InvalidOperationException("Original date calendar129 is unavailable.");
                return result;
            };
            return LovePlusLoverDateDestinationRules.NeedsChangeWithoutMapOverrides(SynchronizeWeather().Weather,
                date.MainMap, entry.ExecutedAt.Month, entry.ScheduledAt.Hour, seasonal);
        }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime = null,
            Func<ProcessCalendarObservation> observe142Process = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(180, c => ScenarioCommandResult.Completed(SynchronizeWeather().Weather), replace: true);
            commands.Register(181, c =>
            {
                if (runtime != null && !ReferenceEquals(c.Runtime, runtime))
                    throw new InvalidOperationException("Date weather writer belongs to another VM.");
                return ExecuteWeatherChange(c, c.Arguments.Count == 0 ? null : SynchronizeWeather());
            }, replace: true);
            commands.Register(142, c =>
            {
                if (runtime != null && !ReferenceEquals(c.Runtime, runtime))
                    throw new InvalidOperationException("Date weather query belongs to another VM.");
                var observation = observe142Process != null ? observe142Process() : ObserveProcess(c.Runtime);
                //3fa548 clears the output before the actual Process gate.
                //Never substitute this component's construction Calendar.
                return ScenarioCommandResult.Completed(observation.ProcessPresent &&
                    NeedsDestinationChange(observation.Calendar) ? 1u : 0u);
            }, replace: true);
            commands.Register(867, c =>
            {
                date.StartUmbrella(SynchronizeWeather().selected);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
        }

        //The game state's serializable weather snapshot also survives on
        //ordinary hosts. Only the Date binding supplies an actual Date owner.
        internal static ScenarioCommandResult ExecuteWeatherChange(NativeCommandContext context) =>
            ExecuteWeatherChange(context, null);

        private static ScenarioCommandResult ExecuteWeatherChange(NativeCommandContext context,
            LovePlusNativeDateWeatherState dateWeather)
        {
            var count = (uint)context.Arguments.Count;
            if (count == 0) return ScenarioCommandResult.Completed(count);
            var runtime = context.Runtime;
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            //3fa614 changes Date first. A missing Process still allows that
            //write; a missing Date supplies the original default weather1.
            dateWeather?.Change(context.RequireLastArgument());
            var effective = dateWeather?.Weather ?? 1u;
            if (process != null && effective < 4)
            {
                if (process.HasArchiveReader || (process.Replay == 1 && runtime.LoverDateStageContext != null))
                {
                    //The ordinary replay host reads its actual archive node once.
                    //DateHost replay clears Process+4c. Neither uses unrelated
                    //weather history carried in an older serialized game state.
                    context.GameState.NativeWeather.weather = effective;
                    runtime.ScriptWeather = effective;
                }
                else runtime.ScriptWeather = LovePlusScriptProcessCommands.ChangeWeather(runtime, effective);
            }
            return ScenarioCommandResult.Completed(count);
        }

        private static ProcessCalendarObservation ObserveProcess(ScenarioRuntime runtime)
        {
            if (runtime == null) return default;
            if (LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var inputs))
                return new ProcessCalendarObservation(inputs.ProcessPresent, inputs.Calendar);
            if (runtime.LoverScriptProcess != null || runtime.LoverDateStageContext?.Process != null)
                throw new NotSupportedException("Native142's actual Process Calendar has not been observed.");
            return default;
        }
    }
}
