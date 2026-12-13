using System;
using System.Text;

namespace LovePlus.Scenario
{
    /// <summary>Retail StaffRollNLPP's 30 strips, SRB schedule and terminal hold.</summary>
    public sealed partial class LovePlusTravelStaffRollPlayback
    {
        public const int StripCount = 30;
        public const int LineHeight = 20;
        public const int ScrollHalfExtent = 200;
        private const int RecordSize = 8;
        private const int TerminalFlag = 8;

        private sealed class Schedule
        {
            public readonly ushort Section;
            public readonly ushort[] Rows;
            public readonly ushort[] Text;
            public readonly byte[] GirlOneOrder, GirlTwoOrder;

            public Schedule(ushort section, ushort[] rows, ushort[] text, byte[] girlOneOrder, byte[] girlTwoOrder)
            {
                Section = section;
                Rows = rows;
                Text = text;
                GirlOneOrder = girlOneOrder;
                GirlTwoOrder = girlTwoOrder;
            }
        }

        private readonly Schedule schedule;
        private readonly byte[] order;
        private readonly int[] rows = new int[StripCount];
        private readonly int[] positions = new int[StripCount];
        private int nextRow, nextStrip, spacing;
        private float holdSeconds;

        public LovePlusTravelStaffRollPlayback(uint girl, byte mode)
        {
            schedule = Schedules[mode is 2 or 3 ? mode - 1 : 0];
            order = girl == 1 ? schedule.GirlOneOrder : girl == 2 ? schedule.GirlTwoOrder : null;
            Array.Fill(rows, -1);
        }

        public bool IsHolding { get; private set; }
        public bool IsComplete { get; private set; }
        public int StripRow(int strip) => rows[strip];
        public int StripPosition(int strip) => positions[strip];
        public int RowHeight(int row)
        {
            var offset = row * RecordSize;
            return (schedule.Rows[offset] + schedule.Rows[offset + 1]) * LineHeight;
        }

        public int ColumnOffset(int row, int column) => column == 0 ? 0 : -schedule.Rows[row * RecordSize] * LineHeight;

        public string ColumnText(int row, int column, Func<ushort, int, string> resolve)
        {
            var offset = row * RecordSize;
            var count = schedule.Rows[offset + column];
            var start = schedule.Rows[offset + 4 + column];
            var remaining = 1199; // The original 0x4b0-byte buffer reserves a terminator.
            var text = new StringBuilder();
            for (var i = 0; i < count; i++)
            {
                var line = resolve(schedule.Section, schedule.Text[start + i]);
                var bytes = Encoding.UTF8.GetByteCount(line) + 1;
                if (bytes > remaining) break;
                remaining -= bytes;
                if (i != 0) text.Append('\n');
                text.Append(line);
            }
            return text.ToString();
        }

        public void Tick(ulong elapsedNanoseconds)
        {
            if (IsComplete) return;
            // 3b6ec8 truncates the elapsed tick to microseconds before multiplying.
            var seconds = (float)(elapsedNanoseconds / 1000) * .000001f;
            if (IsHolding)
            {
                holdSeconds += seconds;
                if (holdSeconds >= 3f) IsComplete = true;
                return;
            }

            var step = seconds > 1f / 24f ? 3 : 2;
            if (nextRow < schedule.Rows.Length / RecordSize)
            {
                if (spacing > step) spacing -= step;
                else
                {
                    var row = order == null ? nextRow : order[nextRow];
                    rows[nextStrip] = row;
                    positions[nextStrip] = -ScrollHalfExtent;
                    spacing = schedule.Rows[row * RecordSize + 7];
                    nextRow++;
                    nextStrip = (nextStrip + 1) % StripCount;
                }
            }

            var normal = false;
            var terminal = false;
            for (var strip = 0; strip < StripCount; strip++)
            {
                var row = rows[strip];
                if (row < 0) continue;
                var offset = row * RecordSize;
                var height = (schedule.Rows[offset] + schedule.Rows[offset + 1]) * LineHeight;
                var position = positions[strip] + step;
                if ((schedule.Rows[offset + 3] & TerminalFlag) != 0)
                {
                    position = Math.Min(position, height / 2);
                    terminal = true;
                }
                else normal = true;
                positions[strip] = position;
                // The retail busy count includes a strip on its retirement tick.
                if (position - height > ScrollHalfExtent) rows[strip] = -1;
            }
            IsHolding = terminal && !normal;
        }
    }
}
