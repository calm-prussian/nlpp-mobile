using System;

namespace LovePlus.Scenario
{
    /// <summary>Inputs of 26a514 supplied by 4d0a9c at an actual clock boundary.</summary>
    public sealed class LovePlusLoverFeelingTickInput
    {
        public LovePlusLoverFeelingTickInput(uint statA4, uint statE0, uint statF4,
            int daysSinceDate, bool dateOwnerPresent, ushort? playerDays34, int? playerType44,
            Func<uint, byte, bool> timeFlagEnabled)
        {
            if (playerDays34.HasValue != playerType44.HasValue)
                throw new ArgumentException("Both fields of the optional player activity owner are required.");
            StatA4 = statA4; StatE0 = statE0; StatF4 = statF4;
            DaysSinceDate = daysSinceDate; DateOwnerPresent = dateOwnerPresent;
            PlayerDays34 = playerDays34; PlayerType44 = playerType44;
            TimeFlagEnabled = timeFlagEnabled ?? throw new ArgumentNullException(nameof(timeFlagEnabled));
        }
        public uint StatA4 { get; }
        public uint StatE0 { get; }
        public uint StatF4 { get; }
        //Historical public name retained;4d0a9c supplies days since Mail+18,
        //not days since a completed date.
        public int DaysSinceDate { get; }
        public int DaysSinceLoverMail => DaysSinceDate;
        public bool DateOwnerPresent { get; }
        public ushort? PlayerDays34 { get; }
        public int? PlayerType44 { get; }
        public Func<uint, byte, bool> TimeFlagEnabled { get; }
    }

    public static class LovePlusLoverFeelingTick
    {
        // 726b58 returns levels1..23; 26a514 clamps its table index to10.
        public static int FriendshipLevel(uint friendship)
        {
            var level = 1;
            foreach (var threshold in LovePlusLoverFeelingTickTable.Thresholds)
            {
                if (friendship < (uint)threshold) break;
                level++;
            }
            return level;
        }

        public static int Evaluate(int feeling, uint friendship, int girl, int clockUnit,
            LovePlusLoverFeelingTickInput input)
        {
            if (feeling < 0 || feeling > 255) throw new ArgumentOutOfRangeException(nameof(feeling));
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (clockUnit <= 0 || clockUnit > 6) return feeling;
            var hour = (byte)LovePlusLoverFeelingTickTable.Hours[clockUnit];
            if (input.TimeFlagEnabled((uint)LovePlusLoverFeelingTickTable.GirlFlags[girl], hour)) return feeling;
            var level = Math.Min(10, FriendshipLevel(friendship));
            var target = LovePlusLoverFeelingTickTable.Targets[level];
            var absent = input.StatA4 > 14 && input.DaysSinceLoverMail > 14;
            if (!absent && feeling == target) return feeling;
            var table = absent ? LovePlusLoverFeelingTickTable.Absent : feeling > target
                ? LovePlusLoverFeelingTickTable.Above : LovePlusLoverFeelingTickTable.Below;
            var delta = table[level * 7 + clockUnit];
            delta = Modify(delta, hour, input);
            var result = Math.Max(0, Math.Min(255, (int)unchecked((short)(feeling + delta))));
            if (!absent)
            {
                if (feeling > target && result < target) result = target;
                else if (feeling < target && result > target) result = target;
            }
            return result;
        }

        private static int Modify(int delta, byte hour, LovePlusLoverFeelingTickInput input)
        {
            if (delta < 0)
            {
                if (input.TimeFlagEnabled(0x0400000au, hour)) delta = Scale(delta, 1.5f);
                if (input.TimeFlagEnabled(0x0400000bu, hour)) delta = Scale(delta, 2.0f);
                if (input.StatE0 < 7) delta = Scale(delta, 1.2f);
                if (input.StatF4 < 7) delta = Scale(delta, 1.2f);
                if (input.PlayerDays34.HasValue && input.PlayerDays34.Value < 7)
                {
                    if (input.PlayerType44 == 1) delta = Scale(delta, .75f);
                    else if (input.PlayerType44 == 2) delta = Scale(delta, .5f);
                    else if (input.PlayerType44 == 3) delta = Scale(delta, .25f);
                }
                if (input.DateOwnerPresent) delta = Scale(delta, .5f);
            }
            else if (delta > 0 && input.TimeFlagEnabled(0x04000005u, hour)) delta = Scale(delta, 1.2f);
            return delta;
        }
        private static int Scale(int value, float multiplier) => unchecked((short)(int)(value * multiplier));
    }
}
