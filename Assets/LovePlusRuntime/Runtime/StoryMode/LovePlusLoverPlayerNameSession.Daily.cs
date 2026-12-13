using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverPlayerNameSession
    {
        public const uint DailyKnownKey = 0x4c510190u;
        public const uint DailyValuesKey = DailyKnownKey + 1;

        private static void InitializeDailyConstructor(ScenarioGameState state)
        {
            //3e5720 constructs its independent unsigned byte scalar0..20.
            for (uint i = 0; i < 5; i++) state.WriteNativeValue(DailyValuesKey + i, i == 3 ? 20u : 0u);
            state.WriteNativeValue(DailyKnownKey, 1);
        }

        public static bool TryReadDailyNameOwner(ScenarioGameState state, out byte[] values)
        {
            values = null;
            if (state.ReadNativeValue(DailyKnownKey) != 1) return false;
            values = new byte[5];
            for (uint i = 0; i < 5; i++)
            {
                if (!state.TryReadNativeValue(DailyValuesKey + i, out var value))
                { values = null; return false; }
                if (value > 255) throw new FormatException("Invalid original name cooldown byte.");
                values[i] = (byte)value;
            }
            return true;
        }

        public static bool TryResetDailyNameOwner(ScenarioGameState state) //3e53d0
        {
            if (!TryReadDailyNameOwner(state, out var values)) return false;
            state.WriteNativeValue(DailyValuesKey + 1, values[0]);
            state.WriteNativeValue(DailyValuesKey, values[3] != 0 ? values[2] : 0u);
            state.WriteNativeValue(DailyValuesKey + 4, 0);
            return true;
        }

        //26a75c; caller supplies the actual shared relationship counters.
        public static bool TryUpdateDailyNameRequests(ScenarioGameState state, int feelingLevel,
            uint friendship, short steadyDays, short highDays, Func<uint, uint> random = null)
        {
            if (!TryReadDailyNameOwner(state, out var values)) return false;
            if (feelingLevel < 2)
            {
                if (state.ReadBitFlag(0x04000003u) != 0 || state.ReadBitFlag(0x04000004u) != 0)
                {
                    state.WriteBitFlag(0x04000003u, 0); state.WriteBitFlag(0x04000004u, 0);
                }
                if (steadyDays > 13 && values[4] == 0)
                {
                    state.WriteNativeValue(DailyValuesKey + 4, 1);
                    state.WriteNativeValue(DailyValuesKey + 1, values[0]);
                    state.WriteNativeValue(DailyValuesKey, values[3] != 0 ? values[2] : 0u);
                }
                return true;
            }
            if (feelingLevel != 3 && feelingLevel != 4) return true;
            if (feelingLevel == 4 && highDays > 6)
            {
                if (state.ReadNativeValue(Known) != 1) return false;
                //729050 returns0 while the fallback-name cooldown is active.
                if (LovePlusLoverFeelingTick.FriendshipLevel(friendship) > 2 && values[4] == 0 && state.ReadNativeValue(KindKey) > 1 &&
                    (random ?? state.NextRandom)(100) > 50)
                {
                    state.WriteBitFlag(0x04000004u, 1); state.WriteBitFlag(0x04000003u, 0);
                    return true;
                }
                state.WriteBitFlag(0x04000004u, 0); state.WriteBitFlag(0x04000003u, 1);
            }
            else if (steadyDays > 13 && state.ReadBitFlag(0x04000004u) == 0)
                state.WriteBitFlag(0x04000003u, 1);
            return true;
        }

        //3e53f8. Missing legacy bytes stay unavailable; unrelated known name
        //codes and the existing Home lifecycle can continue independently.
        public static bool TryAdvanceNameDays(ScenarioGameState state, int feelingLevel, int days)
        {
            if (!TryReadDailyNameOwner(state, out var values)) return false;
            if (days <= 0 || values[4] == 0) return true;
            if (feelingLevel == 4)
            {
                values[1] = values[0]; values[0] = values[3] != 0 ? values[2] : (byte)0;
                values[4] = 0;
            }
            else
            {
                var sum = unchecked((byte)(values[0] + (byte)days));
                values[1] = values[0];
                values[0] = sum < values[3] ? (byte)Math.Max(sum, values[2]) : values[3];
                if (values[0] > 6)
                {
                    values[1] = values[0]; values[0] = values[3] != 0 ? values[2] : (byte)0;
                    values[4] = 0; state.WriteNativeValue(KindKey, 0);
                }
            }
            for (uint i = 0; i < 5; i++) state.WriteNativeValue(DailyValuesKey + i, values[i]);
            return true;
        }
    }
}
