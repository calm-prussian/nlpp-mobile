using System;
using System.Linq;
namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusPlayerCallingNameArchive
    {
        public uint[] codes;
        public uint? kind;
        public byte[] daily;
        //Partial source fields remain visible without claiming a complete
        //owner, or manufacturing missing codes/timer bytes as known zeros.
        public uint?[] partial_codes;
        public byte?[] partial_daily;
        // These fields have not been produced by earlier portable versions.
        // Unknown is preserved; archive replay must not substitute zeros.
        public byte? custom_24, custom_2c, custom_2d;
        public uint? custom_28;
    }
    public sealed partial class LovePlusLoverPlayerNameSession
    {
        private const uint CustomKnown = 0x4c510196;
        public static bool TryReadFirstPerson(ScenarioGameState state, out byte value)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var actual = ReadByte(state, CustomKnown + 1);
            value = actual.HasValue && actual.Value <= 1 ? actual.Value : (byte)0;
            return actual.HasValue;
        }
        public static void WriteFirstPerson(ScenarioGameState state, byte value)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (value <= 1) state.WriteNativeValue(CustomKnown + 1, value);
        }

        // Original 003db1e0 / 004b82e0 -> 003e54a0: updates Player+3c custom_28 (+0x28),
        // custom_2c (+0x2c = 1), custom_2d (+0x2d = (code >> 31) + 1), and BIT 0x04000636.
        public static bool ApplyLegacyLinkageClaim(ScenarioGameState state, int legacyVoiceCode, bool clear0639)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var hasCustom = state.ReadNativeValue(CustomKnown) == 1;
            var current28 = state.TryReadNativeValue(CustomKnown + 2, out var raw28) ? unchecked((int)raw28) : -1;
            var current2c = ReadByte(state, CustomKnown + 3) ?? 0;
            var current2d = ReadByte(state, CustomKnown + 4) ?? 0;

            var changed = false;
            if (current2c == 0 || (legacyVoiceCode >= 0 && current28 != legacyVoiceCode))
            {
                if (state.ReadBitFlag(0x04000636) == 0) { state.WriteBitFlag(0x04000636, 1); changed = true; }
                if (clear0639 && state.ReadBitFlag(0x04000639) != 0) { state.WriteBitFlag(0x04000639, 0); changed = true; }
            }

            var applied28 = legacyVoiceCode >= 0 ? legacyVoiceCode : current28;
            var applied28U = unchecked((uint)applied28);
            var applied2d = (uint)((applied28 >> 31) + 1);
            if (!hasCustom)
            {
                state.WriteNativeValue(CustomKnown + 1, ReadByte(state, CustomKnown + 1) ?? 0u);
                state.WriteNativeValue(CustomKnown, 1);
                changed = true;
            }
            if (!state.TryReadNativeValue(CustomKnown + 2, out var prev28) || prev28 != applied28U)
            {
                state.WriteNativeValue(CustomKnown + 2, applied28U);
                changed = true;
            }
            if (current2c != 1)
            {
                state.WriteNativeValue(CustomKnown + 3, 1u);
                changed = true;
            }
            if (current2d != applied2d)
            {
                state.WriteNativeValue(CustomKnown + 4, applied2d);
                changed = true;
            }
            return changed;
        }

        public static bool TryReadLegacyVoiceOverride(ScenarioGameState state, out int custom28, out byte custom2c)
        {
            custom28 = -1;
            custom2c = 0;
            if (state == null || state.ReadNativeValue(CustomKnown) != 1) return false;
            custom28 = state.TryReadNativeValue(CustomKnown + 2, out var raw28) ? unchecked((int)raw28) : -1;
            custom2c = ReadByte(state, CustomKnown + 3) ?? 0;
            return custom2c != 0 || custom28 >= 0;
        }

        internal static void RestoreNativeNameCode(ScenarioGameState state, ReadOnlySpan<byte> nameCode)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (nameCode.Length < 0x24 || System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(nameCode) != 1u)
                return;
            for (uint i = 0; i < 5; i++)
                state.WriteNativeValue(Codes + i,
                    System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(nameCode.Slice(4 + (int)i * 4, 4)));
            var kind = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(nameCode.Slice(0x18, 4));
            state.WriteNativeValue(KindKey, kind <= 4u ? kind : 0u);
            state.WriteNativeValue(Known, 1);
            state.WriteNativeValue(CustomKnown + 1, nameCode[0x1c] <= 1 ? nameCode[0x1c] : 0u);
            state.WriteNativeValue(CustomKnown + 2,
                System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(nameCode.Slice(0x1d, 4)));
            state.WriteNativeValue(CustomKnown + 3, nameCode[0x21]);
            state.WriteNativeValue(CustomKnown + 4, nameCode[0x22]);
            state.WriteNativeValue(CustomKnown, 1);
            var packedDaily = nameCode[0x23];
            state.WriteNativeValue(DailyValuesKey + 0, (uint)Math.Min(20, packedDaily & 127));
            state.WriteNativeValue(DailyValuesKey + 1, 0u);
            state.WriteNativeValue(DailyValuesKey + 2, 0u);
            state.WriteNativeValue(DailyValuesKey + 3, 20u);
            state.WriteNativeValue(DailyValuesKey + 4, (uint)(packedDaily >> 7));
            state.WriteNativeValue(DailyKnownKey, 1);
        }
        private static void InitializeCustomConstructor(ScenarioGameState state)
        {
            state.WriteNativeValue(CustomKnown + 1, 0);
            state.WriteNativeValue(CustomKnown + 2, uint.MaxValue);
            state.WriteNativeValue(CustomKnown + 3, 0);
            state.WriteNativeValue(CustomKnown + 4, 0);
            state.WriteNativeValue(CustomKnown, 1);
        }
        //3e54e8 copies bounded current into the destination's existing range,
        //preserving that destination's previous current and bounds.
        public static LovePlusPlayerCallingNameArchive CopyArchive(LovePlusPlayerCallingNameArchive source,
            LovePlusPlayerCallingNameArchive previous)
        {
            if (source == null) return null;
            var result = Newtonsoft.Json.JsonConvert.DeserializeObject<LovePlusPlayerCallingNameArchive>(
                Newtonsoft.Json.JsonConvert.SerializeObject(source));
            if (source.daily == null || previous != null && previous.daily == null) { result.daily = null; return result; }
            var destination = previous?.daily ?? new byte[] { 0, 0, 0, 20, 0 }; //3e5720 archive constructor
            if (destination.Length != 5 || source.daily.Length != 5) throw new FormatException("Invalid calling-name bounded owner.");
            result.daily = (byte[])destination.Clone();
            result.daily[1] = destination[0];
            result.daily[0] = source.daily[0] < destination[3]
                ? (byte)Math.Max(source.daily[0], destination[2]) : destination[3];
            result.daily[4] = source.daily[4];
            return result;
        }
        public static LovePlusPlayerCallingNameArchive CaptureArchive(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var actualCodes = Enumerable.Range(0, 5).Select(i =>
                state.TryReadNativeValue(Codes + (uint)i, out var value) ? (uint?)value : null).ToArray();
            var actualDaily = Enumerable.Range(0, 5).Select(i => ReadByte(
                state, DailyValuesKey + (uint)i)).ToArray();
            var actualKind = state.TryReadNativeValue(KindKey, out var kindValue) ? (uint?)kindValue : null;
            if (actualKind > 4) throw new FormatException("Invalid original calling-name kind.");
            var custom24 = ReadByte(state, CustomKnown + 1);
            var custom28 = state.TryReadNativeValue(CustomKnown + 2, out var customValue) ? (uint?)customValue : null;
            var custom2c = ReadByte(state, CustomKnown + 3);
            var custom2d = ReadByte(state, CustomKnown + 4);
            if (state.ReadNativeValue(Known) != 1 && state.ReadNativeValue(DailyKnownKey) != 1 &&
                state.ReadNativeValue(CustomKnown) != 1 && actualCodes.All(value => !value.HasValue) &&
                actualDaily.All(value => !value.HasValue) && !actualKind.HasValue &&
                !custom24.HasValue && !custom28.HasValue && !custom2c.HasValue && !custom2d.HasValue) return null;
            TryReadDailyNameOwner(state, out var daily);
            var completeCodes = state.ReadNativeValue(Known) == 1 && actualCodes.All(value => value.HasValue);
            return new LovePlusPlayerCallingNameArchive
            {
                codes = completeCodes ? actualCodes.Select(value => value.Value).ToArray() : null,
                partial_codes = !completeCodes && actualCodes.Any(value => value.HasValue) ? actualCodes : null,
                kind = actualKind, daily = daily,
                partial_daily = daily == null && actualDaily.Any(value => value.HasValue) ? actualDaily : null,
                custom_24 = custom24, custom_28 = custom28, custom_2c = custom2c, custom_2d = custom2d
            };
        }

        private static byte? ReadByte(ScenarioGameState state, uint key)
        {
            if (!state.TryReadNativeValue(key, out var value)) return null;
            if (value > 255) throw new FormatException("Invalid original calling-name byte.");
            return (byte)value;
        }
    }
}
