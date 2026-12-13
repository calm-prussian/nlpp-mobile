using System;

namespace LovePlus.Scenario
{
    /// <summary>Only Date+10/+18/+26: four root/submap visit slots. The
    /// persistent thirty-entry statistics belong to LoverStatisticsState.</summary>
    public sealed partial class LovePlusLoverDateLocationVisits
    {
        [Serializable]
        public sealed class Snapshot
        {
            public short[] roots = { -1, -1, -1, -1 };
            public short[] submaps = { -1, -1, -1, -1 };
            public byte count;
        }

        private Snapshot state = new Snapshot();

        public Snapshot CaptureSnapshot() => new Snapshot
        {
            roots = (short[])state.roots.Clone(), submaps = (short[])state.submaps.Clone(), count = state.count
        };

        public void RestoreSnapshot(Snapshot snapshot)
        {
            if (snapshot == null || snapshot.roots == null || snapshot.roots.Length != 4 ||
                snapshot.submaps == null || snapshot.submaps.Length != 4)
                throw new FormatException("Invalid original Date visit slots.");
            state = new Snapshot
            {
                roots = (short[])snapshot.roots.Clone(), submaps = (short[])snapshot.submaps.Clone(), count = snapshot.count
            };
        }

        //35ee08 preserves inputs outside this submap domain, even negative
        // values other than -1. It is not a general valid-map check.
        public static int RootMap(int selectedMap)
        {
            if (unchecked((uint)(selectedMap - 10000)) >= 0x838u) return selectedMap;
            for (var i = 0; i < RootRanges.GetLength(0); i++)
                if (selectedMap >= RootRanges[i, 0] && selectedMap <= RootRanges[i, 1]) return RootRanges[i, 2];
            return -1;
        }

        //3ad9c0: repeated maps occupy separate slots, with no replay gate.
        public bool Append(short selectedMap)
        {
            if (selectedMap == -1) return false;
            var root = RootMap(selectedMap);
            if (root == -1 || state.count >= 4) return false;
            state.roots[state.count] = unchecked((short)root);
            state.submaps[state.count] = selectedMap;
            state.count++;
            return true;
        }

    }
}
