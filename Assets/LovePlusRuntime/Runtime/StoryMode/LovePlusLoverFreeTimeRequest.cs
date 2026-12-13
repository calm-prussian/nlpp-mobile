using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>3fe814 mode4 startup descriptor. These are menu permissions,
    /// not successful actions or results. Other original modes need their own owners.</summary>
    public sealed partial class LovePlusLoverFreeTimeRequest
    {
        private static readonly byte[] MenuFlags = { 17, 17, 17, 17, 17, 17, 0, 1, 2, 3, 17, 17, 10, 11, 12, 13, 14, 15, 17, 9 };
        private static readonly byte[] MenuEndTypes = { 0, 0, 0, 0, 0, 0, 1, 1, 5, 5, 0, 0, 22, 23, 24, 25, 26, 27, 0, 18 };
        private readonly byte[] flags;
        public uint Girl { get; }
        public byte Mode { get; }
        public short Hunger { get; }
        //3b5990 always starts normal feedback13. flag4 gates
        //the additional special interaction only for mode4/8.
        public bool AllowsBackgroundInteraction => Mode == 3 || Mode == 4 || Mode == 7 || Mode == 8 || Mode == 11;
        public bool AllowsSpecialInteraction => Mode == 3 || (Mode == 4 || Mode == 8) && flags[4] != 0;

        private LovePlusLoverFreeTimeRequest(uint girl, short hunger, byte[] flags, byte mode = 4)
        { Girl = girl; Hunger = hunger; this.flags = flags; Mode = mode; }

        //3fe890 only dispatches additional permissions for modes below9.
        //Task74's mode11 therefore has no menu flags; 3ac964 still reads the
        //global Date hunger getter, which returns0 when that owner is absent.
        public static LovePlusLoverFreeTimeRequest ForCallingDate(uint girl, short globalDateHunger)
            => new LovePlusLoverFreeTimeRequest(girl, globalDateHunger, new byte[17], 11);

        //3fe814 mode7 reads category1 through the ScriptProcess and Date
        //inventory owners. Null is an absent owner; a legacy missing bank is
        //unknown and must not be silently presented as an empty collection.
        public static LovePlusLoverFreeTimeRequest ForPlayerRoom(uint girl,
            LovePlusLoverDateScriptState date, LovePlusLoverItemInventory inventory)
        {
            var flags = new byte[17];
            if (date != null)
            {
                flags[5] = unchecked((byte)(date.GetFlag(2) ^ 1));
                if (inventory != null)
                {
                    if (inventory.mediaOwned == null || inventory.mediaOwned.Length != 36)
                        throw new NotSupportedException("Original category1 CD/DVD ownership is unavailable in this save.");
                    var cd = false; var dvd = false;
                    for (var index = 0; index < 36; index++)
                        if (inventory.mediaOwned[index]) { if (index < 30) cd = true; else dvd = true; }
                    if (dvd) flags[6] = unchecked((byte)(date.GetFlag(3) ^ 1));
                    if (cd) flags[7] = unchecked((byte)(date.GetFlag(4) ^ 1));
                }
            }
            return new LovePlusLoverFreeTimeRequest(girl, date?.CaptureSnapshot().hunger ?? 0, flags, 7);
        }

        //3fe8fc: only DateType3 exposes the six selected action-plan topics.
        //The accessory topic additionally requires the actual visible descriptor.
        public static LovePlusLoverFreeTimeRequest ForSpecialDate(uint girl,
            LovePlusLoverDateScriptState date, int dateType, bool hasAccessoryTopics)
        {
            var flags = new byte[17];
            if (date != null && dateType == 3)
                for (var i = 0; i < 6; i++)
                    if (i != 2 || hasAccessoryTopics) flags[10+i] = unchecked((byte)date.GetActionPlan((uint)(12+i)));
            return new LovePlusLoverFreeTimeRequest(girl, date?.CaptureSnapshot().hunger ?? 0, flags, 3);
        }

        //3ab0bc classifies the three generated accessories, not clothing's
        //implicit props or every owned inventory item.
        public static bool HasAccessoryTopics(LovePlusCoordinateAppearance visible)
        {
            if (visible == null) throw new InvalidOperationException("Special date needs its visible Fashion descriptor.");
            foreach (var selector in visible.GeneratedItems)
            {
                if (LovePlusLoverAccessoryConversation.Category(selector) < 6) return true;
            }
            return false;
        }

        public IReadOnlyList<int> VisibleMenuIds => Mode == 7 ? Array.AsReadOnly(new[] { 5, 6, 7 }) : Mode == 8 ? Array.AsReadOnly(new[] { 9 }) : EnabledMenuIds;

        public static LovePlusLoverFreeTimeRequest ForDate(uint girl, LovePlusLoverDateScriptState date, int dateType)
        {
            var flags = new byte[17];
            var snapshot = date?.CaptureSnapshot();
            if (snapshot != null && dateType != 3)
            {
                var rest = unchecked((byte)snapshot.invite_to_eat_rest);
                if (rest == 1) flags[0] = 1;
                else if (rest >= 2) flags[1] = 1;
                var extra = snapshot.extra_spots_remaining - snapshot.waypoint;
                if (extra == 1) flags[2] = 1;
                else if (extra >= 2) flags[3] = 1;
                flags[4] = unchecked((byte)(date.GetFlag(20) ^ 1));
            }
            return new LovePlusLoverFreeTimeRequest(girl, snapshot?.hunger ?? 0, flags);
        }

        public bool IsMenuEnabled(int menuId) => Mode == 8 ? menuId == 9 && flags[9] != 0 : Mode == 7
            ? menuId >= 5 && menuId <= 7 && flags[menuId] != 0
            : menuId >= 0 && menuId < MenuFlags.Length && MenuFlags[menuId] != 17 && flags[MenuFlags[menuId]] != 0;

        public bool TryResolveMenuResult(int selected, out byte endType)
        {
            if (Mode == 8 && selected != -1) { endType = selected == 9 ? (byte)18 : (byte)0; return true; }
            if (Mode != 7) return TryResolveMenuResult(selected, false, false, out endType);
            endType = selected == 5 ? (byte)11 : selected == 6 ? (byte)13 : selected == 7 ? (byte)15 : (byte)0;
            return selected != -1;
        }

        public IReadOnlyList<int> EnabledMenuIds
        {
            get
            {
                var result = new List<int>();
                for (var i = 0; i < MenuFlags.Length; i++) if (IsMenuEnabled(i)) result.Add(i);
                return result.AsReadOnly();
            }
        }

        //3b55f4: a selected menu takes precedence over special action and
        //background feedback. Invalid selections other than -1 remain waiting.
        public static bool TryResolveMenuResult(int selected, bool specialAction, bool backgroundFeedback, out byte endType)
        {
            endType = 0;
            if (selected >= 0 && selected < MenuEndTypes.Length)
            { endType = MenuEndTypes[selected]; return true; }
            if (selected != -1) return false;
            if (specialAction) { endType = 4; return true; }
            return backgroundFeedback;
        }

        public byte[] CaptureNativeDescriptor()
        {
            var bytes = new byte[0x27];
            for (var i = 0; i < 4; i++) bytes[i] = (byte)(Girl >> (8 * i));
            bytes[4] = Mode;
            Array.Copy(flags, 0, bytes, 5, flags.Length);
            bytes[0x18] = bytes[0x1c] = bytes[0x20] = 28;
            bytes[0x24] = (byte)Hunger; bytes[0x25] = (byte)(Hunger >> 8);
            bytes[0x26] = 1;
            return bytes;
        }
    }
}
