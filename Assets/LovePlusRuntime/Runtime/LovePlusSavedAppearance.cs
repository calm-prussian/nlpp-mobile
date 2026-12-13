using System;

namespace LovePlus.Scenario
{
    /// <summary>Persistent girl record fields, separate from the Fashion display owner.</summary>
    [Serializable]
    public sealed class LovePlusSavedAppearance
    {
        // Original girl record +0x98 subrecord: +0x26b, +0x26c, +0x20c.
        public sbyte suntan_mode;
        public byte suntan_progress;
        public uint appearance_flags;
        // Girl record +0x2aa / +0x2a8 (subrecord +0x212 / +0x210).
        // Null identifies an older portable save with no recovered hair record;
        // its fallback is the girl's verified code.bin default, not display state.
        public sbyte? hair_field02;
        public sbyte? hair_field04;

        public LovePlusSavedAppearance Copy() => new LovePlusSavedAppearance
        {
            suntan_mode = suntan_mode,
            suntan_progress = suntan_progress,
            appearance_flags = appearance_flags,
            hair_field02 = hair_field02,
            hair_field04 = hair_field04
        };

        public static LovePlusSavedAppearance ForFashionRelationship(LovePlusLoverModeState lover, uint girl) =>
            lover != null && (lover.NativeMode == 2 || lover.NativeMode == 3) &&
            lover.HasNativeRecord && lover.GirlId == girl ? lover.Appearance?.ToSavedAppearance() : null;

        public static uint? ResolveHairArgument(uint? argument, sbyte? saved)
        {
            // 0x3f7518..0x3f7538 uses signed bytes for both saved and explicit
            // values. A missing record is resolved using 0x423e8c by the sink.
            if (argument.HasValue) return unchecked((uint)(sbyte)argument.Value);
            return saved.HasValue ? unchecked((uint)saved.Value) : (uint?)null;
        }

        public byte SuntanGate
        {
            get
            {
                // 0x72cca8: preserve the native unsigned-byte underflow.
                var value = Math.Min(suntan_progress * 0xab >> 10, 3);
                if ((appearance_flags & 1) != 0) value--;
                return unchecked((byte)value);
            }
        }

        public static void Resolve(uint inputMode, uint? inputStrength, LovePlusSavedAppearance saved,
            out sbyte mode, out byte strength)
        {
            // 0x3f7598..0x3f7624; the owner setter 0x4223b0 caps only strength.
            mode = unchecked((sbyte)inputMode);
            if (mode == -1 && saved != null)
                mode = saved.SuntanGate == 0 ? (sbyte)0 : saved.suntan_mode;
            strength = mode > 0 ? Math.Min(unchecked((byte)(inputStrength ?? 1)), (byte)3) : (byte)0;
        }
    }
}
