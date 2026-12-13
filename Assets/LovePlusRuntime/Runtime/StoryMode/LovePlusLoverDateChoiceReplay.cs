using System;

namespace LovePlus.Scenario
{
    /// <summary>Date+3fe's sixteen ushort choices and signed-byte cursor+41e.
    /// Process+315/+310 eligibility belongs to the caller, not this stream.</summary>
    public sealed class LovePlusLoverDateChoiceReplay
    {
        [Serializable]
        public sealed class Snapshot
        {
            public ushort[] choices;
            public sbyte cursor;
        }

        private readonly ushort[] choices;
        public sbyte Cursor { get; private set; }
        public bool IsKnown => choices != null;

        private LovePlusLoverDateChoiceReplay(ushort[] choices, sbyte cursor)
        { this.choices = choices; Cursor = cursor; }

        public static LovePlusLoverDateChoiceReplay CreateNewDate() =>
            new LovePlusLoverDateChoiceReplay(new ushort[16], 0);

        public static LovePlusLoverDateChoiceReplay FromSnapshot(Snapshot snapshot)
        {
            if (snapshot?.choices == null) return new LovePlusLoverDateChoiceReplay(null, 0);
            if (snapshot.choices.Length != 16) throw new ArgumentException("Date choice stream requires16 entries.");
            return new LovePlusLoverDateChoiceReplay((ushort[])snapshot.choices.Clone(), snapshot.cursor);
        }

        public Snapshot CaptureSnapshot() => new Snapshot
        { choices = choices == null ? null : (ushort[])choices.Clone(), cursor = Cursor };

        public bool Record(ushort value, ushort eventIndex, byte? contextReplay)
        {
            if (!IsKnown) throw new InvalidOperationException("Date choice history is unknown.");
            if (contextReplay.GetValueOrDefault() != 0 || eventIndex >= 8 || Cursor < 0 || Cursor >= 16) return false;
            choices[Cursor++] = value;
            return true;
        }

        //3aebe8 requires a present replay context; live/absent/out-of-range
        //returns1 without moving the cursor. Zero stored choices remain zero.
        public ushort Read(byte? contextReplay)
        {
            if (!IsKnown) throw new InvalidOperationException("Date choice history is unknown.");
            if (!contextReplay.HasValue || contextReplay.Value == 0 || Cursor < 0 || Cursor >= 16) return 1;
            return choices[Cursor++];
        }
    }
}
