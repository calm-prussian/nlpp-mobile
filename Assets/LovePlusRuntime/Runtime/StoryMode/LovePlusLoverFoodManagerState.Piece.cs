using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        //267f8c constructor fields. These belong to the manager, so release of
        //one temporary model does not reconstruct length or type.
        public bool TemporaryHandsVisible => TemporaryFood != null && TemporaryFood.ModelIds.Count > 0;
        public bool PieceVisible { get; private set; }
        public byte PieceType { get; private set; }
        public float PieceLength { get; private set; } = 30f;
        public float PieceLengthTarget { get; private set; }
        public float PieceLengthDuration { get; private set; }
        public float PieceLengthElapsed { get; private set; }
        public event Action TemporaryChanged;
        public static IReadOnlyList<uint> PieceChainTokens { get; } = Array.AsReadOnly(new uint[] { 343, 999, 6609, 6610, 6611 });

        public void SetPieceVisible(bool value)
        {
            CheckAlive(); PieceVisible = value; TemporaryChanged?.Invoke();
        }
        public void SetPieceType(uint value)
        {
            CheckAlive(); PieceType = unchecked((byte)value); TemporaryChanged?.Invoke();
        }
        public void ChangePieceLength(int target, int duration)
        {
            // Original ready25e738 and draw744480 do not advance nonzero durations.
            // Verified across65 frames; do not invent a tween absent an original writer.
            CheckAlive(); PieceLengthElapsed = 0f;
            PieceLengthTarget = target; PieceLengthDuration = duration;
            if (duration == 0) PieceLength = target;
            TemporaryChanged?.Invoke();
        }
        //267514 rewrites nodes 1..N-1 to identity with a negative Y step,
        //then accumulates each previous world matrix. Node zero is untouched.
        public static float[] PieceChainWorldY(float length, int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            var result = new float[count];
            if (count < 2) return result;
            var step = -(length / (count - 1));
            for (var i = 1; i < count; i++) result[i] = step + result[i - 1];
            return result;
        }
        //7405bc/69c524 write only the resulting translation, not the composed
        //rotation or scale. Input parent is the original row-major 4x4 matrix.
        public static float[] PieceWorldPosition(IReadOnlyList<float> parent, IReadOnlyList<float> position)
        {
            if (parent == null || parent.Count != 16 || position == null || position.Count != 3)
                throw new ArgumentException("Piece needs its original parent matrix and local position.");
            var result = new float[3];
            for (var i = 0; i < 3; i++)
                result[i] = parent[i * 4] * position[0] + parent[i * 4 + 1] * position[1] +
                    parent[i * 4 + 2] * position[2] + parent[i * 4 + 3];
            return result;
        }
        private void ConfigureTemporaryPiece(NativeCommandRegistry commands)
        {
            foreach (var native in new uint[] { 624, 826, 827, 828 })
                commands.Register(native, context =>
                {
                    var count = context.Arguments.Count;
                    if (count == (native == 827 ? 2 : 1))
                    {
                        var first = context.RequireLastArgument();
                        if (native == 624) SetPieceVisible(first != 0);
                        //826's original message45 is an explicit no-op.
                        else if (native == 827) ChangePieceLength(unchecked((int)first),
                            unchecked((int)context.RequireArgument(count - 2)));
                        else if (native == 828) SetPieceType(first);
                    }
                    return ScenarioCommandResult.Completed((uint)count);
                }, replace: true);
        }
    }
}
