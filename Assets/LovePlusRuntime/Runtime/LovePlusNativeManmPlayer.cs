using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    // Material-owner state for 0x69f3c0 / 0x69fa90, independent of the head's
    // face gate and of any particular scene's time source. This is a sampling
    // core: a scene owner must still bind and publish its material targets.
    public sealed class LovePlusNativeManmPlayer
    {
        public sealed class Target
        {
            internal Vector4[] initial, values;
            internal readonly Vector2[] translations = new Vector2[3];
            internal readonly Vector2[] scales = new Vector2[3];
            internal readonly float[] rotations = new float[3];
            internal readonly bool[] changed = new bool[3];
            public Vector4[] Colors { get; internal set; }
            public Vector4[] UvRows { get; internal set; }
            public bool[] UvWritten { get; } = new bool[3];
        }

        private readonly LovePlusManmClip clip;
        private readonly Dictionary<int, Target> targets = new Dictionary<int, Target>();
        public IReadOnlyDictionary<int, Target> Targets => targets;
        public float Frame { get; private set; }

        public LovePlusNativeManmPlayer(byte[] bytes, IReadOnlyDictionary<int, Vector4[]> initialColors)
            : this(LovePlusManmClip.Parse(bytes), initialColors) { }

        public LovePlusNativeManmPlayer(LovePlusNativeNonHeadData.Clip data, IReadOnlyDictionary<int, Vector4[]> initialColors)
            : this(data.Create(), initialColors) { }

        private LovePlusNativeManmPlayer(LovePlusManmClip source, IReadOnlyDictionary<int, Vector4[]> initialColors)
        {
            clip = source;
            foreach (var symbol in clip.Tracks.Select(track => track.TargetId).Distinct())
            {
                if (!initialColors.TryGetValue(symbol, out var colors) || colors.Length != 11)
                    throw new InvalidDataException("MANM target lacks original MATC: " + symbol);
                targets.Add(symbol, new Target { initial=(Vector4[])colors.Clone(), values=(Vector4[])colors.Clone(),
                    Colors=(Vector4[])colors.Clone(), UvRows=IdentityUv() });
            }
            if (clip.Tracks.Any(track => track.ParameterId < 1 || track.ParameterId > 59))
                throw new InvalidDataException("MANM parameter is outside native 0xf0000001..0xf000003b range.");
        }

        private static Vector4[] IdentityUv() => new[] {
            new Vector4(1,0,0,0), new Vector4(0,1,0,0),
            new Vector4(1,0,0,0), new Vector4(0,1,0,0),
            new Vector4(1,0,0,0), new Vector4(0,1,0,0) };

        public void StepFrames(float delta)
        {
            if (float.IsNaN(delta) || float.IsInfinity(delta) || delta < 0)
                throw new ArgumentOutOfRangeException(nameof(delta));
            foreach (var pair in targets)
            {
                var target = pair.Value;
                var translations = target.translations;
                var scales = target.scales;
                var rotations = target.rotations;
                var changed = target.changed;
                Array.Clear(translations, 0, translations.Length);
                for (var unit = 0; unit < 3; unit++)
                {
                    scales[unit] = Vector2.one;
                    rotations[unit] = 0f;
                }
                Array.Clear(changed, 0, changed.Length);
                foreach (var track in clip.Tracks)
                {
                    if (track.TargetId != pair.Key || !TryEvaluate(track, Frame, out var scalar)) continue;
                    if (track.ParameterId <= 44)
                    {
                        target.values[(track.ParameterId - 1) / 4][(track.ParameterId - 1) % 4] = scalar;
                    }
                    else if (track.ParameterId <= 50)
                    {
                        var parameter = track.ParameterId - 45;
                        translations[parameter / 2][parameter % 2] = scalar;
                        changed[parameter / 2] = true;
                    }
                    else if (track.ParameterId <= 56)
                    {
                        var parameter = track.ParameterId - 51;
                        scales[parameter / 2][parameter % 2] = scalar;
                        changed[parameter / 2] = true;
                    }
                    else
                    {
                        var unit = track.ParameterId - 57;
                        rotations[unit] = scalar;
                        changed[unit] = true;
                    }
                }
                for (var color = 0; color < 11; color++)
                    for (var channel = 0; channel < 4; channel++)
                        target.Colors[color][channel] = NativeColorByte(target.values[color][channel])/255f;
                for (var unit = 0; unit < 3; unit++)
                {
                    if (!changed[unit]) continue;
                    // Native 0x69fa90 -> 0x69d090 (rotation via 256-row lookup),
                    // 0x69d074 (scales diagonal m00/m11 only), 0x69d0dc (sets m02=-tx, m12=-ty).
                    var cos = LovePlus.Scenario.LovePlusLoverBiorhythm.CosRadians(rotations[unit]);
                    var sin = LovePlus.Scenario.LovePlusLoverBiorhythm.SinRadians(rotations[unit]);
                    target.UvRows[unit*2] = new Vector4(cos * scales[unit].x, -sin, -translations[unit].x, 0f);
                    target.UvRows[unit*2+1] = new Vector4(sin, cos * scales[unit].y, -translations[unit].y, 0f);
                    target.UvWritten[unit] = true;
                }
            }
            Frame += delta;
            if (Frame > clip.DurationFrames)
            {
                Frame = 0;
                // Reset the sampler's cache after publishing. The renderer
                // retains its last publication until the next active write.
                foreach (var target in targets.Values)
                    Array.Copy(target.initial, target.values, target.initial.Length);
            }
        }

        public static byte NativeColorByte(float scalar)
        {
            // 0x6a0f64: multiply, VCVT.U32 (unsigned saturation), then keep
            // only the low byte. It does NOT clamp a scalar to 0..1.
            var scaled = scalar*255f;
            if (!(scaled > 0)) return 0;
            if (scaled >= 4294967296f) return 255;
            return (byte)((uint)scaled & 255);
        }

        private static bool TryEvaluate(LovePlusManmClip.Track track, float frame, out float value)
        {
            value = 0;
            for (var index = 0; index + 1 < track.Keys.Length; index++)
            {
                var a = track.Keys[index]; var b = track.Keys[index+1];
                if (frame < a.Frame || frame > b.Frame) continue;
                var duration = b.Frame-a.Frame;
                var t = (frame-a.Frame)/duration;
                var t2=t*t; var t3=t2*t;
                value=(2*t3-3*t2+1)*a.Scalar+(t3-2*t2+t)*duration*a.Outgoing+
                    (-2*t3+3*t2)*b.Scalar+(t3-t2)*duration*b.Incoming;
                return true;
            }
            return false;
        }
    }
}
