using System;
namespace LovePlus.Scenario
{
    public interface IScenarioBackgroundOffsetSink
    {
        void SetBackgroundOffset(byte mode, uint durationMilliseconds);
    }

    /// <summary>5b177c/14b8f8: independent background crop offset, not camera movement.</summary>
    public sealed class LovePlusBackgroundOffsetState
    {
        public byte Mode { get; private set; }
        public uint Elapsed { get; private set; }
        public uint Duration { get; private set; }
        public float Value { get; private set; }
        public float Start { get; private set; }
        public LovePlusBackgroundOffsetState(byte mode = 0, uint elapsed = 0, uint duration = 0, float value = 0, float start = 0)
        { Mode = mode; Elapsed = elapsed; Duration = duration; Value = value; Start = start; }
        public void Set(byte mode, uint duration)
        {
            if (mode >= 4 || Mode == mode) return;
            Mode = mode; Elapsed = 0; Duration = duration; Start = Value;
        }
        public void ResetForVibration() => Set(0, 0);
        public void Advance(ulong nanoseconds)
        {
            if (Mode == 0 || Mode >= 4)
            { Mode = 0; Value = Start = 0; Elapsed = Duration = 0; return; }
            var target = Mode == 2 ? -1f : Mode == 3 ? 1f : 0f;
            Elapsed = unchecked(Elapsed + (uint)(nanoseconds / 1000000));
            if (Duration == 0 || Elapsed >= Duration)
            { Elapsed = Duration; Value = target; if (Mode == 1) Mode = 0; return; }
            var fraction = (float)Elapsed / Duration;
            var difference = (float)((double)target - Start);
            var product = (float)((double)difference * fraction);
            Value = Math.Max(-1f, Math.Min(1f, (float)((double)Start + product)));
        }
        public static ScenarioCommandResult Execute(NativeCommandContext context, IScenarioBackgroundOffsetSink sink)
        {
            if (context.Arguments.Count != 0 && sink != null)
            {
                sink.SetBackgroundOffset(unchecked((byte)context.RequireLastArgument()),
                    context.Arguments.Count > 1 ? context.RequireArgument(context.Arguments.Count - 2) : 500u);
            }
            return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
        }
    }
}
