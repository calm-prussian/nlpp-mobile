using System;
namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverTravelFlags
    {
        public static void ResetForDeparture(ScenarioGameState state, int girl, int kind)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (girl < 0 || girl > 2 || kind < 1 || kind > 3) throw new ArgumentOutOfRangeException();
            foreach (var flag in ByteFlags) state.WriteU8Flag(flag, 0);
            foreach (var flag in GirlTripFlags[girl * 3 + kind - 1]) state.WriteBitFlag(flag, 0);
            if (kind == 1 && state.ReadU8Flag(0x04000886) == 0)
                foreach (var flag in FirstAtamiFlags) state.WriteBitFlag(flag, 0);
        }
    }
}
