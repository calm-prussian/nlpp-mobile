using System;

namespace LovePlus.Scenario
{
    /// <summary>1f4cfc/1f4788: one Girl task's RAM descriptor, independent of
    /// mutable Fashion and of the descriptor currently published by the actor.</summary>
    public sealed class LovePlusLplusAppearanceCache
    {
        private LovePlusCoordinateAppearance descriptor = new LovePlusCoordinateAppearance();
        private bool hasAccepted;
        public short Body => unchecked((short)descriptor.Cloth[0]);
        public LovePlusCoordinateAppearance Capture() => descriptor.Copy();
        public static bool ForceMainStatePublication(byte mode) => mode == 0 || mode == 2;

        //1f465c compares14 signed16 IDs. Variants/hair/colors do not qualify
        //a publication, but a qualified change copies the complete descriptor.
        public bool Accept(LovePlusCoordinateAppearance candidate)
        {
            if (candidate == null) throw new ArgumentNullException(nameof(candidate));
            candidate.ToNativeDescriptor(); //Validate the complete copy before mutation.
            if (hasAccepted && SameIds(descriptor, candidate)) return false;
            descriptor = candidate.Copy();
            hasAccepted = true;
            return true;
        }

        public static bool SameIds(LovePlusCoordinateAppearance left, LovePlusCoordinateAppearance right)
        {
            if (left == null || right == null) throw new ArgumentNullException();
            return Same(left.Cloth, right.Cloth, 4) &&
                Same(left.GeneratedItems, right.GeneratedItems, 3) && Same(left.Items, right.Items, 7);
        }
        private static bool Same(int[] left, int[] right, int count)
        {
            if (left?.Length != count || right?.Length != count)
                throw new InvalidOperationException("Incomplete L+ cached descriptor.");
            for (var i = 0; i < count; i++)
                if (unchecked((short)left[i]) != unchecked((short)right[i])) return false;
            return true;
        }
    }
}
