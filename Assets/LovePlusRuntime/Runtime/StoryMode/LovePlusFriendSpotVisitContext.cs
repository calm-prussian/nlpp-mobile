using System;

namespace LovePlus.Scenario
{
    /// <summary>Friend ScriptProcess input: 4b26f8 -> 3f46d8, not rendering state.</summary>
    public sealed class LovePlusFriendSpotVisitContext
    {
        public LovePlusFriendSpotVisitContext(LovePlusOriginalCalendarDate date, byte grade = 5,
            byte mode = 0, bool extra = false, LovePlusLoverModeState lover = null,
            bool? nativeDateContextPresent = null)
        {
            Date = date ?? throw new ArgumentNullException(nameof(date));
            Grade = grade;
            Mode = mode;
            Extra = extra;
            Lover = lover;
            NativeDateContextPresent = lover == null ? false : nativeDateContextPresent;
        }

        public LovePlusOriginalCalendarDate Date { get; }
        public byte Grade { get; }
        public byte Mode { get; }
        public bool Extra { get; }
        public LovePlusLoverModeState Lover { get; }
        // 3ac7b4 tests the independent global8bfa88 owner, not relationship mode.
        public bool? NativeDateContextPresent { get; }
        public int CurrentBackground { get; set; } = -1;
    }
}
