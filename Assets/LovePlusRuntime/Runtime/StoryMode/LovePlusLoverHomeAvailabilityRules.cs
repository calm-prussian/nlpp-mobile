using System;

namespace LovePlus.Scenario
{
    //6cb4c4 menu bits and28ec90 primary result, with separate Home owners.
    public static class LovePlusLoverHomeAvailabilityRules
    {
        public static uint SkipMask(int slot, bool flag91 = false, bool flag93 = false)
        {
            if ((uint)slot > 4) throw new ArgumentOutOfRangeException(nameof(slot));
            return 0x761bff0eu | (slot < 4 ? 1u : 0x20u) |
                (flag91 ? 0x200000u : 0) | (flag93 ? 0x400000u : 0);
        }

        public static uint Mask(int clockUnit, bool sleeping, bool youth, bool special,
            bool appointmentDeparting, bool restricted)
        {
            uint mask = restricted ? 1u : 15u;
            if (youth) mask |= 0x40;
            if (clockUnit == 0 || clockUnit == 6)
            {
                if (!sleeping) mask |= 0x20;
            }
            else if (appointmentDeparting) mask |= 0x10;
            else if (!restricted && special) mask |= 0x80;
            //6cb4c4 always provides bit19 on the RT Home branch.
            return mask | 0x80000;
        }

        public static bool StudyToday(LovePlusLoverAppointmentState appointments, DateTime now)
        {
            //6cb000 differs from4da6e4: the entire appointment day, no hour gate.
            var record = appointments?.Record(3);
            return record?.IsActive == true && record.Date.Value.Date == now.Date;
        }

        public static int Primary(uint mask, bool studyToday)
        {
            if ((mask & 0x10) != 0) return 4;
            if (studyToday) return (mask & 0x80000) != 0 ? 0x13 : -1;
            if ((mask & 1) != 0) return 0;
            return (mask & 0x20) != 0 ? 5 : -1;
        }

        //4e8768 translates the confirmed28ec90 pane byte before4d95cc.
        //Other panes open nested menus and do not have a direct task result.
        public static bool TryGetDirectMenuSelection(int pane, out int selection)
        {
            if (pane >= 0 && pane <= 7) { selection = pane; return true; }
            switch (pane)
            {
                case 0x10: selection = 0x1e; return true;
                case 0x11: selection = 0x1f; return true;
                case 0x12: selection = 0x11; return true;
                case 0x13: selection = 0x20; return true;
                default: selection = -1; return false;
            }
        }
    }
}
