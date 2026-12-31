using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    public static class LovePlusSpotMoodCommands
    {
        private sealed class Binding
        {
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public Func<DateTime?> Clock;
            public Func<bool?> DatePresent;
            public Func<LovePlusLoverDateScriptState> Date;
            public LovePlusLoverCalendar Calendar;
            public Func<int> ReadCurrentSpotRoot;
            public Action Validate;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Binding>();

        private static LovePlusLoverScriptProcessState ProcessFor(ScenarioRuntime runtime) =>
            runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;

        private static Binding Capture(ScenarioRuntime runtime, Func<DateTime?> clock) => new Binding
        {
            State = runtime.GameState, Process = ProcessFor(runtime),
            Stage = runtime.LoverDateStageContext, Clock = clock
        };

        internal static void BindHost(ScenarioRuntime runtime, DateTime clock, LovePlusLoverCalendar calendar,
            ScenarioGameState map, LovePlusLoverDateScriptState date = null, Action validate = null)
        {
            var source = new LovePlusDownloadedSpotEventState(map);
            var binding = Capture(runtime, () => clock);
            binding.Calendar = calendar;
            binding.DatePresent = () => date != null;
            binding.Date = () => date;
            binding.ReadCurrentSpotRoot = () => source.TryReadCurrentSpotRoot(out var root) ? root :
                throw new NotSupportedException("The global Map's current Spot root is unavailable.");
            binding.Validate = validate;
            bindings.Remove(runtime);
            bindings.Add(runtime, binding);
        }

        public static void BindApp(ScenarioRuntime runtime, LovePlusLoverCalendar calendar,
            Func<int> readCurrentSpotRoot, Func<bool?> datePresent, Func<LovePlusLoverDateScriptState> date,
            Action validate = null)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding))
            {
                binding = Capture(runtime, () => runtime.ScriptInputClock);
                bindings.Add(runtime, binding);
            }
            ValidateIdentity(runtime, binding);
            binding.Calendar = calendar;
            binding.DatePresent = datePresent;
            binding.Date = date;
            binding.ReadCurrentSpotRoot = readCurrentSpotRoot;
            binding.Validate += validate;
        }

        private static void ValidateIdentity(ScenarioRuntime runtime, Binding binding)
        {
            if (!ReferenceEquals(binding.Process, ProcessFor(runtime)) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true ||
                !ReferenceEquals(binding.State, runtime.GameState))
                throw new InvalidOperationException("The SpotMood Process has retired or changed.");
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context) =>
            ScenarioCommandResult.Completed(Resolve(context.Runtime) ? 1u : 0u);

        internal static bool TryResolve(ScenarioRuntime runtime, out bool mood)
        {
            mood = false;
            if (runtime == null) return false;
            if (!bindings.TryGetValue(runtime, out var binding))
                return false;
            if (!ReferenceEquals(binding.Process, ProcessFor(runtime)) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) ||
                binding.Stage?.IsDisposed == true ||
                !ReferenceEquals(binding.State, runtime.GameState))
                return false;
            if (binding.Validate != null)
            {
                try { binding.Validate(); }
                catch (InvalidOperationException) { return false; }
                catch (NotSupportedException) { return false; }
            }
            if (binding.Process == null) return true;
            var datePresent = binding.DatePresent?.Invoke();
            if (!datePresent.HasValue) return false;
            if (datePresent.Value)
            {
                var date = binding.Date?.Invoke();
                if (date == null) return false;
                if (date.Stage is >= 10 and <= 18)
                {
                    if (date.CheckDateEffect(19)) { mood = false; return true; }
                    if (date.CheckDateEffect(20)) { mood = true; return true; }
                }
            }
            var clock = binding.Clock?.Invoke();
            if (!clock.HasValue || binding.Calendar == null || binding.ReadCurrentSpotRoot == null)
                return false;
            var dt = clock.Value;
            var timestamp = new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, 0, 0);
            var background = LovePlusReviewedStateQueryCommands.BackgroundOverride(runtime);
            try
            {
                mood = LovePlusRenewalEnvironment.ResolveProcessSpotMood(background, timestamp,
                    query => binding.Calendar.TryIsDay(timestamp, query, out var value) ? value :
                        throw new NotSupportedException("The App GlobalToday SpotMood query is unavailable: " + query),
                    binding.ReadCurrentSpotRoot);
                return true;
            }
            catch (NotSupportedException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        internal static bool Resolve(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var binding))
            {
                if (ProcessFor(runtime) == null) return false;
                throw new NotSupportedException("Native859 requires the actual SpotMood Process inputs.");
            }
            ValidateIdentity(runtime, binding);
            binding.Validate?.Invoke();
            if (binding.Process == null) return false;

            var datePresent = binding.DatePresent?.Invoke() ??
                throw new NotSupportedException("The original DatePlay singleton has not been observed.");
            if (datePresent)
            {
                var date = binding.Date?.Invoke() ??
                    throw new NotSupportedException("The current DatePlay skill source is unavailable.");
                if (date.Stage is >= 10 and <= 18)
                {
                    if (date.CheckDateEffect(19)) return false;
                    if (date.CheckDateEffect(20)) return true;
                }
            }
            var clock = binding.Clock?.Invoke() ??
                throw new NotSupportedException("The captured SpotMood Process clock is unavailable.");
            //729190 reads only +25e and passes a clock with zeroed minute/second.
            var timestamp = new DateTime(clock.Year, clock.Month, clock.Day, clock.Hour, 0, 0);
            var background = LovePlusReviewedStateQueryCommands.BackgroundOverride(runtime);
            var result = LovePlusRenewalEnvironment.ResolveProcessSpotMood(background, timestamp,
                query => binding.Calendar != null && binding.Calendar.TryIsDay(timestamp, query, out var value) ? value :
                    throw new NotSupportedException("The App GlobalToday SpotMood query is unavailable: " + query),
                binding.ReadCurrentSpotRoot);
            return result;
        }
    }
}
