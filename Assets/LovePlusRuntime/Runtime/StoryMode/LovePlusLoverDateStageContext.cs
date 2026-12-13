using System;

namespace LovePlus.Scenario
{
    /// <summary>Per-stage inputs with shared DatePlay and ScriptProcess owners.
    /// Bind each stage VM after loading/restoring its date transaction.</summary>
    public sealed class LovePlusLoverDateStageContext : IDisposable
    {
        private readonly LovePlusLoverDateScriptState date;
        private readonly byte month, scheduledHour;
        private readonly int dateType;
        private bool disposed;
        private ScenarioRuntime commandRuntime;
        public bool IsDisposed => disposed;
        internal bool IsCommandExecutionRetired { get; private set; }
        internal LovePlusLoverDateScriptState DateOwner => date;
        public LovePlusLoverDateStageRules.Clock Clock { get; }
        public LovePlusLoverFashionCheckContext FashionCheck { get; private set; }
        public LovePlusLoverDateRainyMapSelection RainyMap { get; private set; }
        public LovePlusLoverScriptProcessState Process { get; private set; }
        public bool IsReturnStage => date.Stage == 39;

        public void BindProcess(NativeCommandRegistry commands, LovePlusLoverScriptProcessState process)
        {
            if (Process != null) throw new InvalidOperationException("Stage process is already bound.");
            Process = process ?? throw new ArgumentNullException(nameof(process));
            Process.SetUmbrellaMode(PrepareUmbrella(date.Stage, Process.UmbrellaMode));
            Process.Configure(commands);
        }

        public LovePlusLoverDateStageContext(LovePlusLoverDateScriptState date, LovePlusLoverDateEntryContext entry)
        {
            this.date = date ?? throw new ArgumentNullException(nameof(date));
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            dateType = entry.DateType;
            month = (byte)entry.ExecutedAt.Month;
            scheduledHour = (byte)entry.ScheduledAt.Hour;
            var captured = LovePlusLoverDateStageRules.Clock.FromDateTime(entry.ExecutedAt);
            if (entry.SkipWeekday.HasValue) captured.weekday = entry.SkipWeekday.Value;
            Clock = LovePlusLoverDateStageRules.ScriptClock(captured, scheduledHour);
        }

        public uint Warmth => LovePlusLoverDateStageRules.Warmth(date.CurrentBackground, month, scheduledHour);
        //141 ->3ac40c: the appointment hour in Date context+42, not the
        //stage-adjusted ScriptProcess clock. Flag0 reverses the lunch threshold.
        public bool IsHungry
        {
            get
            {
                var band = LovePlusLoverTelephoneRules.TimeBandForHour(scheduledHour);
                var highThreshold = band == 3 ? date.GetFlag(0) == 0 :
                    (band == 2 || band == 4 || band == 5) && date.GetFlag(0) != 0;
                return date.Hunger > (highThreshold ? 3 : 1);
            }
        }

        public void ConfigureHunger(NativeCommandRegistry commands)
        {
            commands.Register(141, c => ScenarioCommandResult.Completed(
                c.Arguments.Count != 0 && IsHungry ? 1u : 0u), replace: true);
            ConfigureDateTypeQuery(commands, dateType);
        }
        //589 ->3ad904: no argument/replay gate. Null means absent Date or context.
        public static void ConfigureDateTypeQuery(NativeCommandRegistry commands, int? nativeDateType)
            => commands.Register(589, c => ScenarioCommandResult.Completed(nativeDateType == 3 ? 1u : 0u), replace: true);
        public void SetResolvedBackground(int background) => date.SetResolvedBackground(background);

        // DatePlay3b1b48..3b1c60 runs before starting the stage script. The
        // temporary modes2/3 become0/1 on the return journey, including replay.
        public static uint PrepareUmbrella(uint stage, uint mode)
        {
            return stage == 25 && (mode == 2 || mode == 3) ? mode - 2 : mode;
        }

        public void BindFashion(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverDateOutfit outfit, LovePlusLoverFashionHistory history, byte scriptReplay = 0,
            Action<LovePlusLoverDateCoordinate.PreparedOutfit> presentOutfit = null,
            Func<uint, bool> fashionLocked = null)
        {
            if (commands == null || runtime == null || outfit == null) throw new ArgumentNullException();
            if (FashionCheck != null) throw new InvalidOperationException("Stage FashionCheck is already bound.");
            FashionCheck = new LovePlusLoverFashionCheckContext(girl =>
            {
                if (girl != outfit.Girl)
                    throw new NotSupportedException("This ordinary date has no prepared appearance for the requested girl.");
                return new LovePlusLoverFashionCheckAppearance(
                    () => unchecked((short)outfit.Prepared.Coordinate.AccessoryToCheck),
                    () => outfit.Prepared.Coordinate.ChangeFlags);
            }, () =>
            {
                var grades = new int[4];
                for (var axis = 0; axis < 4; axis++)
                    grades[axis] = LovePlusAbilityDisplay.GetHeartCount(
                        LovePlusLightweightQueryCommands.ReadAbilityAxis(runtime.GameState, axis) ??
                        throw new NotSupportedException("Date FashionCheck ability axis is unknown."));
                return grades;
            }, () => Clock, history, scriptReplay);
            FashionCheck.Configure(commands);
            LovePlusFashionAccessoryCommands.Bind(runtime, new LovePlusFashionAccessoryCommands.Inputs
            {
                Replay = scriptReplay,
                Fashion = girl =>
                {
                    if (girl != outfit.Girl)
                        throw new NotSupportedException("This date has no prepared Fashion record for another girl.");
                    return new LovePlusLoverFashionCheckAppearance(
                        () => unchecked((short)outfit.Prepared.Coordinate.AccessoryToCheck),
                        () => outfit.Prepared.Coordinate.ChangeFlags);
                },
                Appearance = outfit.AcquireFashionAppearance,
                AppearanceChanged = _ => outfit.SynchronizeAppearanceChanges(),
                Check = () => FashionCheck,
                Validate = () =>
                {
                    if (disposed || !ReferenceEquals(runtime.LoverDateStageContext, this))
                        throw new InvalidOperationException("Accessory commands belong to a retired Date stage.");
                }
            });
            // The ordinary DatePlay owns Fashion+40. Calling the generic scene
            // coordinate resolver here would draw another outfit. Presentation
            // must consume outfit.Prepared after this command, without rerolling.
            commands.Register(43, c =>
            {
                var completed = ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                if (!LovePlusFashionDisplayCommands.TryReadCoordinate(c, out var kind, out var girl)) return completed;
                if (disposed || !ReferenceEquals(runtime, c.Runtime) ||
                    !ReferenceEquals(runtime.LoverDateStageContext, this) ||
                    !ReferenceEquals(LovePlusScriptProcessCommands.GetProcess(runtime), Process))
                    throw new InvalidOperationException("Date coordinate belongs to a retired stage.");
                var clock = runtime.ScriptInputClock ??
                    throw new InvalidOperationException("Date coordinate requires the actual Process clock.");
                if (girl < 3 && fashionLocked?.Invoke(girl) != true)
                {
                    if (girl != outfit.Girl)
                        throw new NotSupportedException("This date only owns its active girl's outfit.");
                    var background = LovePlusNativeLocationCoordinate.NormalizeBackground(
                        LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime));
                    outfit.CoordinateScript(kind, clock, runtime.GameState, background);
                    presentOutfit?.Invoke(outfit.Prepared);
                }
                //3f7708 -> 3f17d0 runs outside 419320's Fashion lock.
                //It logs Process+50..5b, separately from the beach arrival's
                //DateContext+44 clock, and never writes for replay.
                if (kind == 4 && scriptReplay == 0 && !date.IsReplay)
                {
                    var captured = LovePlusLoverDateStageRules.Clock.FromDateTime(clock);
                    captured.weekday = runtime.ScriptInputWeekday ?? captured.weekday;
                    new LovePlusLoverBeachHistory(c.GameState).Append(captured);
                }
                return completed;
            }, replace: true);
        }

        //Native189 is optional on some script exits. Process teardown must still
        //flush a consumed check exactly once, using this stage's clock.
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            RetireCommandExecution();
            FashionCheck?.Dispose();
            RainyMap?.Dispose();
        }

        internal void TrackCommandExecution(ScenarioRuntime runtime)
        {
            if (IsCommandExecutionRetired || runtime.Status is ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted)
                throw new InvalidOperationException("A retired Date stage cannot bind commands.");
            if (ReferenceEquals(commandRuntime, runtime)) return;
            if (commandRuntime != null)
                throw new InvalidOperationException("A Date stage already belongs to another VM.");
            commandRuntime = runtime;
            runtime.ExecutionFinalizing += OnCommandExecutionFinished;
            runtime.ExecutionFaulted += OnCommandExecutionFaulted;
        }

        private void OnCommandExecutionFinished(uint _, int __) => RetireCommandExecution();
        private void OnCommandExecutionFaulted(Exception _) => RetireCommandExecution();

        private void RetireCommandExecution()
        {
            IsCommandExecutionRetired = true;
            if (commandRuntime == null) return;
            commandRuntime.ExecutionFinalizing -= OnCommandExecutionFinished;
            commandRuntime.ExecutionFaulted -= OnCommandExecutionFaulted;
            commandRuntime = null;
        }

        public void BindRainyMap(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverCalendar calendar, Action<LovePlusLoverDateRainyMapSelection> show, byte scriptReplay = 0)
        {
            if (commands == null || runtime == null || show == null) throw new ArgumentNullException();
            if (RainyMap != null) throw new InvalidOperationException("Stage map selection is already bound.");
            RainyMap = new LovePlusLoverDateRainyMapSelection(runtime.GameState, Clock,
                () => runtime.ScriptWeather, calendar, show, () =>
                {
                    var visits = date.CaptureLocationVisits().CaptureSnapshot();
                    return new[] { (int)visits.roots[0], visits.roots[1] };
                });
            RainyMap.BindRegisteredProcess(runtime);
            RainyMap.Configure(commands, scriptReplay);
        }

        public void Bind(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            runtime.LoverDateStageContext = this;
            runtime.ScriptClockHour = Clock.hour;
            var weather = runtime.GameState.NativeWeather.date;
            if (weather != null)
            {
                weather.mode = (int)date.Stage;
                weather.special = date.IsReplay;
                runtime.ScriptWeather = weather.Weather;
            }
            else runtime.ScriptWeather = null;
        }
    }
}
