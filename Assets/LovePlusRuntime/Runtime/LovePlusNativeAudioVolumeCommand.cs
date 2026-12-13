using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // Actual native16/17 stack ABI; driver frames are clamped only at output.
    public readonly struct LovePlusNativeAudioVolumeCommand
    {
        public bool Enabled { get; }
        public uint Selector { get; }
        public int Volume { get; }
        public int Milliseconds { get; }
        public float Gain => Math.Max(0f, Math.Min(1f, Volume * .007874016f));
        public short FadeFrames => LovePlusNativeSoundEffectPool.FadeFrames(unchecked((uint)Milliseconds));

        private LovePlusNativeAudioVolumeCommand(bool enabled, uint selector, int volume, int milliseconds)
        { Enabled = enabled; Selector = selector; Volume = volume; Milliseconds = milliseconds; }

        private static uint Argument(IReadOnlyList<uint> arguments, int top) => arguments != null && arguments.Count > top
            ? arguments[arguments.Count - top - 1] : 0;
        public static LovePlusNativeAudioVolumeCommand Named(IReadOnlyList<uint> arguments) => new LovePlusNativeAudioVolumeCommand(
            arguments != null && arguments.Count > 0, Argument(arguments, 0), unchecked((int)Argument(arguments, 1)), unchecked((int)Argument(arguments, 2)));
        public static LovePlusNativeAudioVolumeCommand Environment(IReadOnlyList<uint> arguments) => new LovePlusNativeAudioVolumeCommand(
            true, 0, unchecked((int)Argument(arguments, 0)), unchecked((int)Argument(arguments, 1)));
    }
}
