using System;

namespace LovePlus.Scenario
{
    /// <summary>3e5b30: player owner+30/+24, independent of heroine history.</summary>
    public static class LovePlusRenewalKissStatistics
    {
        private const uint Available = 0xa5f67100;
        private const uint Total = 0xa5f67101;
        private const uint KnownAdditionalAttempts = 0xa5f67102;
        private const uint ChainsAvailable = 0xa5f67103;
        private const uint ChainsTotal = 0xa5f67104;
        private const uint BonusTotal = 0xa5f67105;
        private const uint KnownAdditionalChains = 0xa5f67106;
        private const uint KnownAdditionalBonuses = 0xa5f67107;

        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            // Check the complete player owner before writing any child record.
            // Explicit zero and partial/delta-only records are existing history.
            var values = state.SnapshotNativeValues();
            for (var key = Available; key <= LovePlusKissDontCount.AdditionalKey; key++)
                if (values.ContainsKey(key)) throw new InvalidOperationException("Kiss statistics are already initialized.");
            for (uint offset = 0; offset < LovePlusLegacyKissPlayerState.KeyCount; offset++)
                if (values.ContainsKey(LovePlusLegacyKissPlayerState.FirstKey + offset))
                    throw new InvalidOperationException("Legacy kiss player fields already exist.");
            state.WriteNativeValue(Available, 1);
            state.WriteNativeValue(Total, 0);
            state.WriteNativeValue(KnownAdditionalAttempts, 0);
            state.WriteNativeValue(ChainsAvailable, 1);
            state.WriteNativeValue(ChainsTotal, 0);
            state.WriteNativeValue(BonusTotal, 0);
            LovePlusKissSessionCounters.InitializeNewPlayer(state);
            LovePlusLegacyKissPlayerState.InitializeNewPlayer(state);
            LovePlusCallingNameKissCounters.InitializeNewPlayer(state);
            LovePlusKissDontCount.InitializeNewPlayer(state);
        }

        public static bool TryReadTotal(ScenarioGameState state, out ushort total)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            total = 0;
            if (state.ReadNativeValue(Available) != 1 || !state.SnapshotNativeValues().ContainsKey(Total)) return false;
            var value = state.ReadNativeValue(Total);
            if (value > 65530) throw new FormatException("Invalid native kiss total.");
            total = (ushort)value;
            return true;
        }

        public static uint ReadKnownAdditionalAttempts(ScenarioGameState state) => state.ReadNativeValue(KnownAdditionalAttempts);

        //3e5ad4/3e5a78 count completed sessions with a chain or bonus,
        //not each round. Migrated owners retain known deltas separately.
        public static void RecordChainResult(ScenarioGameState state, int chainCount, int highestMode)
        {
            if (chainCount < 0 || highestMode < 0 || highestMode > 2) throw new ArgumentOutOfRangeException();
            if (state == null) throw new ArgumentNullException(nameof(state));
            uint chainKey = 0, bonusKey = 0;
            // Resolve both writes before committing; retry after a malformed
            // field or delta overflow must not count the other field twice.
            var chainValue = chainCount > 0 ? NextChainValue(state, ChainsTotal, KnownAdditionalChains, out chainKey) : 0;
            var bonusValue = highestMode == 2 ? NextChainValue(state, BonusTotal, KnownAdditionalBonuses, out bonusKey) : 0;
            if (chainCount > 0) state.WriteNativeValue(chainKey, chainValue);
            if (highestMode == 2) state.WriteNativeValue(bonusKey, bonusValue);
        }
        public static bool TryReadChainTotals(ScenarioGameState state, out ushort chains, out ushort bonuses)
        {
            chains = bonuses = 0;
            if (state == null) throw new ArgumentNullException(nameof(state));
            var values = state.SnapshotNativeValues();
            if (state.ReadNativeValue(ChainsAvailable) != 1 ||
                !values.ContainsKey(ChainsTotal) || !values.ContainsKey(BonusTotal)) return false;
            var a = state.ReadNativeValue(ChainsTotal); var b = state.ReadNativeValue(BonusTotal);
            if (a > ushort.MaxValue || b > ushort.MaxValue) throw new FormatException("Invalid native kiss-chain total.");
            chains = (ushort)a; bonuses = (ushort)b; return true;
        }
        private static uint NextChainValue(ScenarioGameState state, uint total, uint knownDelta, out uint targetKey)
        {
            if (state.ReadNativeValue(ChainsAvailable) == 1 && state.SnapshotNativeValues().ContainsKey(total))
            {
                var before = state.ReadNativeValue(total);
                if (before > ushort.MaxValue) throw new FormatException("Invalid native kiss-chain total.");
                targetKey = total;
                return (uint)Math.Min(65530, (int)unchecked((ushort)(before + 1)));
            }
            targetKey = knownDelta;
            return checked(state.ReadNativeValue(knownDelta) + 1);
        }

        public static void RecordAttempts(ScenarioGameState state, int attempts)
        {
            if (attempts < 0) throw new ArgumentOutOfRangeException(nameof(attempts));
            if (TryReadTotal(state, out var before))
            {
                // ARM converts the sum to ushort before clamping at0xfffa.
                var sum = unchecked((ushort)(before + (short)attempts));
                state.WriteNativeValue(Total, (uint)Math.Min(65530, (int)sum));
            }
            else
            {
                // This is explicitly a known delta, never a fabricated total
                // for a migrated save whose original player owner is missing.
                state.WriteNativeValue(KnownAdditionalAttempts,
                    checked(state.ReadNativeValue(KnownAdditionalAttempts) + (uint)attempts));
            }
        }

        internal static void RestoreImported(ScenarioGameState state, ushort total, ushort chains, ushort bonuses)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.WriteNativeValue(Available, 1);
            state.WriteNativeValue(Total, Math.Min(65530u, (uint)total));
            state.WriteNativeValue(KnownAdditionalAttempts, 0);
            state.WriteNativeValue(ChainsAvailable, 1);
            state.WriteNativeValue(ChainsTotal, Math.Min(65530u, (uint)chains));
            state.WriteNativeValue(BonusTotal, Math.Min(65530u, (uint)bonuses));
        }
    }
}
