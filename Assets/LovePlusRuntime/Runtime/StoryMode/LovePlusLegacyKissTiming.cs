using System;
namespace LovePlus.Scenario
{
    //55cc78/55d494/670898. Timers belong to the D6 task, not the save.
    public sealed class LovePlusLegacyKissTiming
    {
        private static readonly int[] Counts = { 2, 3, 1, 1, 2, 2, 1, 2, 3, 1, 2, 3, 1, 2, 1, 2, 3, 4, 2, 3, 4, 2, 3, 4 };
        private static readonly int[] Delays = { 3, 3, 5, 5, 3, 5, 0, 4, 4, 6, 6, 4, 6, 0, 3, 5, 3, 5, 3, 4, 0, 8, 6, 4, 0, 0, 0, 0, 12, 8, 4, 0, 0, 0, 0, 4, 6, 6, 6, 6, 4, 0, 4, 4, 6, 6, 8, 8, 0, 4, 6, 4, 6, 8, 6, 0 };
        private static readonly byte[] Events = { 2, 2, 1, 1, 2, 1, 0, 1, 2, 2, 1, 2, 1, 0, 1, 1, 2, 2, 1, 2, 0, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1, 0, 0, 0, 0, 2, 1, 1, 2, 2, 1, 0, 2, 2, 1, 1, 2, 1, 0, 2, 2, 1, 1, 1, 2, 0 };
        private static readonly sbyte[] Bonuses = { 2, 4, 6, 8, 10, 0, 0, 0, 0, 0, 2, 2, 0, 0, 0, 2, 4, 6, 8, 10, 0, 0, 0, 0, 0, 2, 2, 0, 0, 0, 2, 4, 6, 8, 10, 0, 0, 0, 0, 0, 2, 2, 0, 0, 0, 2, 4, 6, 8, 10, 3, 3, 4, 4, 5, 2, 2, 0, 0, 0, 2, 4, 6, 8, 10, 0, 0, 0, 0, 0, 2, 2, 0, 0, 0, 2, 4, 6, 8, 10, 0, 0, 0, 0, 0, 2, 2, 0, 0, 0 };
        private static readonly byte[] Poses = { 0, 0, 0, 0, 0, 0, 0, 0, 5, 1, 0, 0, 4, 1, 4, 0, 4, 1, 0, 0, 3, 1, 3, 0, 5, 0, 0, 0, 8, 6, 7, 5, 0, 0, 0, 0, 0, 0, 0, 4, 0, 0, 0, 0, 1, 1, 1, 0, 4, 1, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 4, 1, 3, 0, 5, 1, 0, 0, 5, 1, 5, 1, 3, 0, 0, 0, 3, 0, 3, 0, 2, 1, 0, 0, 6, 1, 6, 0, 8, 1, 0, 0, 7, 1, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 1, 4, 1, 0, 0, 4, 0, 4, 1, 3, 1, 0, 0, 3, 0, 5, 0, 8, 6, 0, 0, 7, 5, 0, 0, 0, 0, 0, 0, 0, 4, 0, 1, 1, 1, 0, 0, 1, 0, 4, 1, 3, 0, 0, 0, 0, 0, 0, 0, 4, 1, 0, 0, 3, 0, 5, 1, 0, 0, 5, 1, 5, 1, 3, 0, 0, 0, 3, 0, 3, 0, 2, 1, 0, 0, 6, 1, 6, 0, 8, 1, 0, 0, 7, 1, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 1, 4, 1, 4, 0, 0, 0, 4, 1, 3, 1, 3, 0, 0, 0, 5, 0, 8, 6, 7, 5, 0, 0, 0, 0, 0, 0, 0, 4, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 4, 1, 3, 0, 0, 0, 0, 0, 0, 0, 4, 1, 3, 0, 0, 0, 5, 1, 5, 1, 5, 1, 0, 0, 3, 0, 3, 0, 3, 0, 0, 0, 2, 1, 6, 1, 6, 0, 0, 0, 8, 1, 7, 1, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        public short CountIndex, EventIndex, NeutralCount, BadCount;
        public long ObservedAt;
        public bool First = true;
        public void Reset(long now) { CountIndex = EventIndex = NeutralCount = BadCount = 0; ObservedAt = now; First = true; }
        public static int Row(byte mode, byte approach, byte refrain)
        {
            if (refrain == 1) return 6;
            if (refrain == 2) return 7;
            if (refrain != 0) return 0;
            if (approach == 0) return mode == 0 || mode == 2 || mode == 5 ? 0 : mode == 1 ? 2 : mode == 4 ? 5 : -1;
            if (approach == 1) return mode == 0 || mode == 2 || mode == 5 ? 1 : mode == 1 ? 3 : mode == 3 ? 4 : -1;
            return -1;
        }
        public bool Poll(byte kind, byte mode, byte approach, byte refrain, long now, bool force, ref byte special)
        {
            if (First) { special = 0; ObservedAt = now; First = false; return true; }
            if (kind == 3 || kind == 5) return false;
            var row = Row(mode, approach, refrain); if (row < 0) return false;
            var threshold = CountIndex >= 0 && CountIndex < 3 ? Counts[row * 3 + CountIndex] : 0;
            var neutral = row == 3 || row == 4;
            if ((neutral ? NeutralCount : BadCount) >= threshold)
            {
                if (neutral) NeutralCount = 0; else BadCount = 0;
                CountIndex = CountIndex < 2 ? unchecked((short)(CountIndex + 1)) : (short)0;
                special = 3;
            }
            else
            {
                var milliseconds = EventIndex >= 0 && EventIndex < 7 ? Delays[row * 7 + EventIndex] * 2000 : 0;
                if (!force && now <= ObservedAt + milliseconds) return false;
                special = 1;
            }
            ObservedAt = now; return true;
        }
        public void Advance(byte mode, byte approach, byte refrain, long now)
        {
            var row = Row(mode, approach, refrain); if (row < 0) return;
            for (var i = 0; i < 2; i++)
            {
                EventIndex = unchecked((short)(EventIndex + 1));
                if (EventIndex < 0 || EventIndex > 6 || Events[row * 7 + EventIndex] == 0) EventIndex = 0;
            }
            ObservedAt = now;
        }
        public static int Bonus(byte mode, byte approach, byte special, ushort count)
        {
            var row = Row(mode, approach, 0); if (row < 0 || special == 0 || special == 5) return 0;
            if (count == 0) throw new InvalidOperationException("Native bonus requires a counted attempt.");
            var column = special == 1 ? 2 : special == 3 ? 1 : 0;
            return Bonuses[row * 15 + column * 5 + Math.Min(4, count - 1)];
        }
        //571a94, state+0c written by572780 from55df3c's real good region.
        public static int Motion(int girl, uint character, byte goodRegion)
        {
            if (goodRegion > 12) throw new ArgumentOutOfRangeException(nameof(goodRegion));
            var pose = girl < 0 || girl > 2 || character > 3 ? 0 : Poses[girl * 104 + goodRegion * 8 + (int)character * 2];
            return pose == 0 ? 522 : pose == 1 || pose == 2 ? 523 : pose == 3 ? 524 : pose == 5 ? 526 : pose == 6 ? 527 : 525;
        }
    }
}
