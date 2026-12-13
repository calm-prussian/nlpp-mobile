using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>The transient fields shared by one admitted ScriptProcess.</summary>
    public static class LovePlusScriptProcessCommands
    {
        private sealed class Binding
        {
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState TypedProcess;
            public LovePlusLoverDateStageContext Stage;
            public LovePlusLoverScriptProcessState ImplicitProcess;
            public byte? ContextMode;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        private static LovePlusLoverScriptProcessState TypedProcess(ScenarioRuntime runtime) =>
            runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;

        private static Binding Capture(ScenarioRuntime runtime) => new Binding
        {
            State = runtime.GameState, TypedProcess = TypedProcess(runtime), Stage = runtime.LoverDateStageContext
        };

        private static void Validate(ScenarioRuntime runtime, Binding binding)
        {
            if (!ReferenceEquals(binding.State, runtime.GameState) ||
                !ReferenceEquals(binding.TypedProcess, TypedProcess(runtime)) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("The script state belongs to a retired Process.");
        }

        public static LovePlusLoverScriptProcessState GetProcess(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            var typed = TypedProcess(runtime);
            if (typed != null)
            {
                if (typed.Kvs.IsDisposed || runtime.LoverDateStageContext?.IsDisposed == true)
                    throw new InvalidOperationException("The script state Process has retired.");
                return typed;
            }
            if (!LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var input) || !input.ProcessPresent)
                return null;
            var binding = bindings.GetValue(runtime, Capture);
            Validate(runtime, binding);
            return binding.ImplicitProcess ??= new LovePlusLoverScriptProcessState(input.Replay);
        }

        //The admitted host supplies its original Context+98. App-bound audio
        //inputs take precedence when the common production adapter is present.
        internal static void BindContextMode(ScenarioRuntime runtime, byte contextMode)
        {
            var binding = bindings.GetValue(runtime, Capture);
            Validate(runtime, binding);
            binding.ContextMode = contextMode;
        }

        internal static void BeginAdmittedRoot(ScenarioRuntime runtime)
        {
            var process = GetProcess(runtime);
            if (process == null) return;
            process.LipSyncMode = 0; //3f4180 resets Process+28c on admitted root.
            if (!process.SceneWind.HasValue) process.SetSceneWind(runtime.GameState.NativeWeather.wind);
            process.ResetInteractionForRoot(); //3f4180 clears +313 and +314 on root launch.
            process.RestoreBackgroundFadeAtRoot();
            int? mode;
            if (!LovePlusAudioProcessCommands.TryGetContextMode(runtime, out mode))
            {
                if (!bindings.TryGetValue(runtime, out var binding)) return;
                Validate(runtime, binding);
                mode = binding.ContextMode;
            }
            if (!mode.HasValue) return;
            process.SetCameraInterrupt(process.Replay == 0 && mode == 0);
            process.RefreshSituation();
        }

        internal static uint ChangeWeather(ScenarioRuntime runtime, uint selector)
        {
            var process = GetProcess(runtime);
            var weather = runtime.GameState.NativeWeather;
            var replayWind = weather.ChangeWeather(selector, process?.SceneWind ?? weather.wind);
            if (replayWind) process?.SetSceneWind(weather.wind);
            return replayWind ? weather.weather : selector;
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context)
        {
            var process = GetProcess(context.Runtime);
            var count = (uint)context.Arguments.Count;
            switch (context.Operation.function_id)
            {
                case 214:
                    if (count != 0) process?.SetSituation(context.RequireLastArgument());
                    return ScenarioCommandResult.Completed(count);
                case 215:
                    return ScenarioCommandResult.Completed(process?.Situation ?? 0);
                case 522:
                    if (count != 0 && process?.Replay == 0)
                        process.SetCameraInterrupt(context.RequireLastArgument() != 0);
                    return ScenarioCommandResult.Completed(count);
                case 523:
                    return ScenarioCommandResult.Completed(process?.SetInterrupt(context.Arguments, context.Runtime) ?? 1);
                case 524:
                    return ScenarioCommandResult.Completed(unchecked((uint)(process?.Interrupt ?? 0)));
                default:
                    throw new ArgumentOutOfRangeException(nameof(context));
            }
        }

        internal static ScenarioCommandResult ExecuteModeQuery(NativeCommandContext context)
        {
            var runtime = context.Runtime;
            var process = TypedProcess(runtime);
            if (process?.Kvs.IsDisposed == true || runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("The mode query's Process has retired.");

            LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var observed);
            var present = process != null || observed?.ProcessPresent == true;
            if (context.Operation.function_id == 3)
            {
                var replay = process?.Replay ?? (present ? observed.Replay : (byte)0);
                return ScenarioCommandResult.Completed(replay is 1 or 2 ? 1u : 0u);
            }

            var clockMode = process?.ContextClockMode ?? observed?.CalendarMode;
            return ScenarioCommandResult.Completed(!present || clockMode == 0 ? 1u : 0u);
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            foreach (var native in new uint[] { 214, 215, 522, 523, 524 })
                commands.Register(native, Execute, replace: true);
        }

        internal static void ValidateCommandOwner(NativeCommandContext context, LovePlusLoverScriptProcessState process)
        {
            if (process.Kvs.IsDisposed) throw new InvalidOperationException("The script command Process has retired.");
            var actual = GetProcess(context.Runtime);
            if (actual != null && !ReferenceEquals(actual, process))
                throw new InvalidOperationException("The script command has a different Process.");
        }
    }
}
