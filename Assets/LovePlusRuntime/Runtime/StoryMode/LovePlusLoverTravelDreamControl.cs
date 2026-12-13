using System;

namespace LovePlus.Scenario
{
    /// <summary>Original5a1a8c command mutations. The renderer owns loading,
    /// frame progression and disposal; this class never completes input.</summary>
    public static partial class LovePlusLoverTravelDreamControl
    {
        private sealed class SceneData
        {
            public readonly int BaseOffset, SlideTarget;
            public readonly int[] Expressions;
            public SceneData(int offset, int slide, int[] expressions)
            { BaseOffset = offset; SlideTarget = slide; Expressions = expressions; }
        }
        public sealed class Frame
        {
            public byte Scene, State;
            public int Step;
            public bool Ending, GameRequested, Sliding, Warmed, Shifted, Flag6, Flag7;
            public int Background, BackgroundCount, CheekCount, MouthCount, EyebrowCount, EyeCount;
            public bool GroupedEyes;
            public int Position, SlideFrom, SlideTarget, BaseOffset;
            public float SlideElapsed, SlideDuration;
            public uint Feedback;
        }
        public static int BaseOffset(int scene) => Scene(scene).BaseOffset;
        private static SceneData Scene(int scene)
        {
            if (scene < 1 || scene >= Scenes.Length) throw new ArgumentOutOfRangeException(nameof(scene));
            return Scenes[scene];
        }
        //The callback carries actual5c face-manager method, value and slot.
        //Warm-up5a273c is a real effect update, never a successful game input.
        public static uint Apply(Frame frame, uint native, uint value, int arity,
            uint accumulator, Action<uint, int, int> render, Action warmup)
        {
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            switch (native)
            {
                case 1124:
                    if (!frame.Ending)
                    { frame.Ending = true; frame.Flag6 = frame.Flag7 = false; frame.Feedback = 0; }
                    break;
                case 1125:
                    if (frame.State != 2 || frame.Step != 0) break;
                    var scene = frame.Scene;
                    if (scene == 7 || (IsBlowBubbleScene(scene) && frame.Warmed && !frame.Sliding))
                        frame.GameRequested = true;
                    break;
                case 1126: return frame.GameRequested ? 1u : 0u;
                case 1127:
                    if (arity != 1) break;
                    var data = Scene(frame.Scene).Expressions;
                    var expression = unchecked((int)value);
                    if (expression >= data.Length / 4) break;
                    //Negative indexing is an invalid native memory read, not an expression0 fallback.
                    if (expression < 0) throw new ArgumentOutOfRangeException(nameof(value));
                    var offset = expression * 4;
                    var eyebrow = data[offset];
                    if (eyebrow >= 0 && eyebrow < frame.EyebrowCount) render(0x5c7370, eyebrow, frame.Background);
                    var eye = data[offset + 1];
                    if (eye < frame.EyeCount)
                    {
                        render(0x5c6ba8, frame.GroupedEyes ? eye : eye * 3, frame.Background);
                        frame.GroupedEyes = true;
                    }
                    var mouth = data[offset + 2];
                    if (mouth < frame.MouthCount) render(0x5c70a8, mouth, frame.Background);
                    if (frame.CheekCount > 0) render(0x5c71f8, unchecked((sbyte)data[offset + 3]), frame.Background);
                    break;
                case 1128:
                    if (arity != 1 || unchecked((int)value) >= frame.BackgroundCount) break;
                    //5a30ac may also select negative slots; preserve the original signed gate.
                    var background = unchecked((int)value);
                    if (background >= 0) render(0x5c6b60, background, 0);
                    if (frame.BackgroundCount > 0) frame.Background = background;
                    render(0x5c6f24, 1, 0);
                    render(0x5c72b4, IsPhotoreal(frame.Scene) ? 3 : 4, 4);
                    render(0x5c74a4, frame.Background, 1);
                    render(0x5c79d4, 1, 0);
                    break;
                case 1129:
                    if (arity != 1) break;
                    var target = frame.Shifted ? 0 : Scene(frame.Scene).SlideTarget;
                    var milliseconds = unchecked((int)value);
                    if (milliseconds != 0)
                    {
                        frame.SlideElapsed = 0;
                        frame.SlideTarget = target;
                        frame.Sliding = true;
                        frame.SlideFrom = frame.Position;
                        frame.SlideDuration = milliseconds * .001f;
                    }
                    else { frame.Position = target; frame.Sliding = false; }
                    frame.Shifted = !frame.Shifted;
                    if (!frame.Warmed)
                    {
                        frame.Warmed = true;
                        for (var i = 0; i < 100; i++) warmup();
                    }
                    break;
                case 1133:
                    if (arity == 1) render(0x5c74a4, frame.Background, value == 1 ? 1 : 0);
                    break;
                default: throw new NotSupportedException("Unknown TripDream control " + native);
            }
            return accumulator;
        }
        public static bool IsBlowBubbleScene(int scene) => scene is 2 or 5 or 9 or 12 or 15 or 18;
        public static bool IsPhotoreal(int scene) => scene == 3 || scene == 6 || scene == 10 || scene == 13 || scene == 16 || scene == 19;
    }
}
