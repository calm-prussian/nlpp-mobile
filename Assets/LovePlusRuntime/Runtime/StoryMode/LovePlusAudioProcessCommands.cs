using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Output of an already resolved native23/24. The owner inputs
    /// belong to one VM, not to the AudioSource or its previous song.</summary>
    public interface IScenarioResolvedAudioSink
    {
        void SetResolvedGirlBgm(IReadOnlyList<uint> arguments, uint selector);
        void SetResolvedSpotBgm(LovePlusSpotBgmResolution resolution, bool backgroundMusicApplied);
    }

    public static class LovePlusAudioProcessCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public LovePlusAudioDocument Document;
            //Context+98 copied to Process+e4; neither replay+298 nor clock+e5.
            public Func<int?> ContextMode;
            public LovePlusLoverModeState Relationship;
            public Func<DateTime?> Clock;
            public bool TodayPresent = true;
            //Independent App+ac owner updated by362ea4 at the schedule RTC.
            public bool ScheduleTodayPresent = true;
            public Func<DateTime> ScheduleClock;
            public Func<int, LovePlusSpotScheduleContext> ScheduleContext;
            public Action Validate;
        }

        private sealed class Binding
        {
            public Inputs Inputs;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public DateTime? TodayClock;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Inputs = inputs, State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process, Stage = runtime.LoverDateStageContext });
        }

        //3f4180 rebuilds +120 from +50 for a new admitted root. Nested calls
        //and Resume keep the snapshot even if the Process clock later changes.
        internal static void BeginAdmittedRoot(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var b) || !b.Inputs.ProcessPresent ||
                !ReferenceEquals(b.State, runtime.GameState) || !ReferenceEquals(b.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(b.Stage, runtime.LoverDateStageContext) || b.Stage?.IsDisposed == true) return;
            if ((b.Process?.Replay ?? b.Stage?.Process?.Replay ?? 0) > 2) return;
            b.TodayClock = b.Inputs.TodayPresent ? b.Inputs.Clock?.Invoke() ?? runtime.ScriptInputClock : null;
        }

        private static Binding Read(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var b)) return null;
            if (!ReferenceEquals(b.State, runtime.GameState) || !ReferenceEquals(b.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(b.Stage, runtime.LoverDateStageContext) || b.Stage?.IsDisposed == true)
                throw new InvalidOperationException("Audio selection belongs to a retired ScriptProcess.");
            b.Inputs.Validate?.Invoke();
            return b;
        }

        internal static bool TryGetContextMode(ScenarioRuntime runtime, out int? mode)
        {
            var binding = Read(runtime);
            mode = binding?.Inputs.ProcessPresent == true ? binding.Inputs.ContextMode?.Invoke() : null;
            return binding != null;
        }
        private static LovePlusAudioDocument Document(Inputs input) => input.Document ??
            throw new NotSupportedException("Native audio selection has no verified audio document.");
        private static int Mode(Inputs input) => input.ContextMode?.Invoke() ??
            throw new NotSupportedException("The actual Process+e4 audio mode is unknown.");

        //7268c4 reads the retained partner in both modes2 and3, independently
        //of which bank is selected and of whether the Lover is currently active.
        private static uint Girl(LovePlusLoverModeState relationship) =>
            relationship != null && relationship.NativeMode is 2 or 3
                ? unchecked((uint)relationship.GirlId) : uint.MaxValue;

        private static int? Type(Inputs input, uint girl)
        {
            if (Mode(input) != 0 || Girl(input.Relationship) != girl) return null;
            return input.Relationship.CharacterType ??
                throw new NotSupportedException("Audio selection has no actual matching relationship record type.");
        }

        public static void PlayBackgroundMusic(NativeCommandContext c, IScenarioAudioSink audio)
        {
            if (c.Arguments.Count == 0) return;
            var b = Read(c.Runtime);
            var selector = c.RequireLastArgument();
            if (selector is 1000 or 1001 && b != null)
            {
                if (!b.Inputs.ProcessPresent) return;
                var girl = Girl(b.Inputs.Relationship);
                if (girl >= 3) return;
                if (!Document(b.Inputs).TryResolveDynamic(selector, girl, out var entry))
                    throw new NotSupportedException("The original dynamic BGM row is unavailable.");
                selector = entry.selector;
            }
            //Unbound direct component hosts keep their explicit sink contract;
            //production hosts bind the actual VM before Start.
            audio?.Play(ScenarioAudioBus.BackgroundMusic, selector, c.Arguments);
        }

        public static void SetGirlBgm(NativeCommandContext c, IScenarioAudioSink audio)
        {
            if (c.Arguments.Count == 0) return;
            var b = Read(c.Runtime);
            if (b == null) { audio?.SetGirlBgm(c.Arguments); return; }
            if (!b.Inputs.ProcessPresent || c.RequireLastArgument() >= 3) return;
            var type = Type(b.Inputs, c.RequireLastArgument());
            if (!Document(b.Inputs).TryResolveGirlBgm(c.RequireLastArgument(), type, type.HasValue, out var entry))
                throw new NotSupportedException("The original girl BGM table is unavailable.");
            if (audio is IScenarioResolvedAudioSink resolved) resolved.SetResolvedGirlBgm(c.Arguments, entry.selector);
            else audio?.Play(ScenarioAudioBus.BackgroundMusic, entry.selector, Array.Empty<uint>());
        }

        public static void SetSpotBgm(NativeCommandContext c, IScenarioAudioSink audio)
        {
            var b = Read(c.Runtime);
            if (b == null) { audio?.SetSpotBgm(); return; }
            var input = b.Inputs;
            if (!input.ProcessPresent) return;
            var clock = input.Clock?.Invoke() ?? c.Runtime.ScriptInputClock ??
                throw new NotSupportedException("Location audio has no actual Process clock.");
            var girl = Girl(input.Relationship);
            var type = girl < 3 ? Type(input, girl) : null;
            var todayClock = input.TodayPresent ? b.TodayClock ??
                throw new NotSupportedException("Location audio has no admitted-root Today clock.") : (DateTime?)null;
            var context = new LovePlusSpotBgmContext(
                LovePlusReviewedStateQueryCommands.RawBackground(c.Runtime), clock, Mode(input), todayClock,
                input.ScheduleClock ?? (() => c.Runtime.RealTimeClock()),
                input.ScheduleContext ?? (_ => throw new NotSupportedException("Location audio has no observed Map root.")),
                type.HasValue ? girl : (uint?)null, type, input.ScheduleTodayPresent);
            void ApplyBgm(uint? selector, bool stop)
            {
                if (stop) audio?.Stop(ScenarioAudioBus.BackgroundMusic, new uint[] { 200 });
                else if (selector.HasValue) audio?.Play(ScenarioAudioBus.BackgroundMusic, selector.Value, Array.Empty<uint>());
            }
            if (!Document(input).ResolveNativeSpotBgm(context, ApplyBgm, out var resolution))
                throw new NotSupportedException("The original location audio table is unavailable.");
            if (audio is IScenarioResolvedAudioSink resolved) resolved.SetResolvedSpotBgm(resolution, true);
            else ApplySpotResolution(audio, resolution, true);
        }

        public static void ApplySpotResolution(IScenarioAudioSink audio, LovePlusSpotBgmResolution r, bool backgroundMusicApplied = false)
        {
            if (!backgroundMusicApplied && r.StopBgm) audio?.Stop(ScenarioAudioBus.BackgroundMusic, new uint[] { 200 });
            else if (!backgroundMusicApplied && r.BgmSelector.HasValue) audio?.Play(ScenarioAudioBus.BackgroundMusic, r.BgmSelector.Value, Array.Empty<uint>());
            if (r.StopAmbience) audio?.Stop(ScenarioAudioBus.Environment, new uint[] { 200 });
            else if (r.AmbienceSelector.HasValue) audio?.Play(ScenarioAudioBus.Environment, r.AmbienceSelector.Value, Array.Empty<uint>());
        }
    }
}
