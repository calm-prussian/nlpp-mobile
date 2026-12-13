using System;
namespace LovePlus.Scenario
{
    /// <summary>Player Conversation+2e/+30, separate from kiss chain+28/+2a.</summary>
    public static class LovePlusCallingNameKissCounters
    {
        private const uint Known=0xa5f6710d, AreaFive=Known+1, SituationFour=Known+2;
        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var values = state.SnapshotNativeValues();
            if (values.ContainsKey(Known) || values.ContainsKey(AreaFive) || values.ContainsKey(SituationFour))
                throw new InvalidOperationException("Calling-name kiss counters already exist.");
            state.WriteNativeValue(Known,1);state.WriteNativeValue(AreaFive,0);state.WriteNativeValue(SituationFour,0);
        }
        public static bool TryRead(ScenarioGameState state,out ushort areaFive,out ushort situationFour)
        {
            areaFive = situationFour = 0;
            var areaKnown = TryReadCounter(state, AreaFive, out var a);
            var situationKnown = TryReadCounter(state, SituationFour, out var b);
            if (!areaKnown || !situationKnown) return false;
            areaFive = a; situationFour = b; return true;
        }

        private static bool TryReadCounter(ScenarioGameState state, uint key, out ushort value)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            value = 0;
            if (state.ReadNativeValue(Known) != 1 || !state.SnapshotNativeValues().ContainsKey(key)) return false;
            var raw = state.ReadNativeValue(key);
            if (raw > 65530) throw new FormatException("Invalid original calling-name kiss counters.");
            value = (ushort)raw;
            return true;
        }
        public static ushort Increment(ushort value) => (ushort)Math.Min(65530,(int)unchecked((ushort)(value+1)));

        public static void Record(ScenarioGameState state,int background,byte interactionType)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            //3f1700/5585d0 run the original ordered area/type branches.
            var key = LovePlusSpotAreaRules.Area(unchecked((uint)background)) == 5
                ? AreaFive : interactionType == 4 ? SituationFour : 0u;
            if (key != 0 && TryReadCounter(state, key, out var value))
                state.WriteNativeValue(key, Increment(value));
        }

        internal static void RestoreImported(ScenarioGameState state, ushort areaFive, ushort situationFour)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.WriteNativeValue(Known, 1);
            state.WriteNativeValue(AreaFive, Math.Min(65530u, (uint)areaFive));
            state.WriteNativeValue(SituationFour, Math.Min(65530u, (uint)situationFour));
        }
    }
}
