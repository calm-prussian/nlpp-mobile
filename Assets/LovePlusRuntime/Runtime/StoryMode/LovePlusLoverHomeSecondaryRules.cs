using System;
using System.Linq;

namespace LovePlus.Scenario
{
    // Home4d9b18 ->6cb4c4 ->28ec90. Codes are the original menu result bytes.
    public static class LovePlusLoverHomeSecondaryRules
    {
        public static int Choice(int clockUnit, bool sleeping, bool youth, bool skip,
            bool appointmentDeparting = false, bool restricted = false)
        {
            uint mask = restricted ? 1u : 15u;
            if (youth) mask |= 0x40;
            if (clockUnit == 0 || clockUnit == 6)
            {
                if (!sleeping) mask |= 0x20;
            }
            else if (appointmentDeparting) mask |= 0x10;
            else if (!restricted && skip) mask |= 0x80;
            return (mask & 0x21) == 0x21 ? 5 : (mask & 0x80) != 0 ? 7 :
                (mask & 0x40) != 0 ? 6 : -1;
        }

        //4daa54: this menu window opens 20 minutes early. The in-scene
        //arrival check (3abf18) has a separate five-minute threshold.
        public static bool AppointmentDeparting(LovePlusLoverAppointmentState appointments,
            DateTime now, Func<LovePlusLoverAppointmentRecord, bool, int> patienceMinutes)
            => CheckAppointmentWindow(appointments, now, patienceMinutes).departing;

        public static bool SettleExpiredAppointment(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusLoverDayState day, DateTime now,
            Func<LovePlusLoverAppointmentRecord, bool, int> patienceMinutes)
        {
            var lover = progression?.LoverMode;
            var appointments = lover?.Appointments;
            var (_, expiredSlot, notifySchedule) = CheckAppointmentWindow(appointments, now, patienceMinutes);
            if (expiredSlot < 0) return false;
            if (!lover.IsActive || !lover.Feeling.HasValue)
                throw new InvalidOperationException("Missed appointment requires its Lover feeling owner.");
            var mail = LovePlusLoverDateMailRequests.FromGameState(state);
            // 4daa54 sends message25 before it marks the appointment missed.
            if (notifySchedule && day?.Date == now.Date && day.Plan != null &&
                LovePlusLoverDateDispatch.TryGetDateAction(appointments, out var slot, out var category))
                day.Plan.SettleMissedDateAction(slot, category, state);
            lover.ApplyDateFeelingDelta(-128); // 4daa54 -> 26aaf8, once before status4.
            appointments.MarkMissed(expiredSlot);
            if (mail != null)
            {
                // 27fe90 selects the request using the slot2 state after status4.
                var callingActive = appointments.Record(2).IsActive;
                if (!callingActive)
                    new LovePlusLoverMailDateEffects(state).ClearDateReplyState(
                        progression.FriendMode.Communications.NativeOrder(LovePlusFriendMailDirection.Incoming));
                mail.SubmitMissedAppointment(callingActive, (byte)lover.GirlId);
                mail.StoreInGameState(state);
            }
            return true;
        }

        private static (bool departing, int expiredSlot, bool notifySchedule) CheckAppointmentWindow(LovePlusLoverAppointmentState appointments,
            DateTime now, Func<LovePlusLoverAppointmentRecord, bool, int> patienceMinutes)
        {
            if (appointments == null) return (false, -1, false);
            var evening = appointments.Record(1);
            var ordinary = appointments.Record(0);
            var selectedSlot = -1;
            var scheduled = default(DateTime);
            var lowerMinutes = -20;
            var upperMinutes = 0;
            var cachedPatience = 0;
            if (evening.IsActive)
            {
                selectedSlot = 1;
                scheduled = evening.Date.Value.Date.AddHours(18);
                lowerMinutes = 0;
                upperMinutes = 180;
            }
            else if (ordinary.IsActive)
            {
                selectedSlot = 0;
                scheduled = ordinary.Date.Value;
                cachedPatience = upperMinutes = patienceMinutes(ordinary, false);
            }
            var calling = appointments.Record(2);
            if (calling.IsActive && (selectedSlot < 0 || calling.Date.Value < scheduled))
            {
                selectedSlot = 2;
                scheduled = calling.Date.Value;
                if (scheduled.Hour < 8) return (false, -1, false);
                //The original Home owner shares its populated patience cache.
                upperMinutes = cachedPatience != 0 ? cachedPatience : patienceMinutes(calling, true);
            }
            if (selectedSlot < 0) return (false, -1, false);
            var elapsed = now - scheduled;
            if (elapsed >= TimeSpan.FromMinutes(upperMinutes))
                return (false, selectedSlot, scheduled.Date == now.Date && !calling.IsActive);
            return (elapsed >= TimeSpan.FromMinutes(lowerMinutes), -1, false);
        }

        //4da6e4 only compares the hour after the date-only comparison.
        public static bool StudyStarted(LovePlusLoverAppointmentState appointments, DateTime now)
        {
            var study = appointments?.Record(3);
            return study?.IsActive == true && study.Date.Value.Date == now.Date && now.Hour >= study.Date.Value.Hour;
        }

        public static LovePlusEventState Youth(DateTime now, int girl,
            LovePlusLoverSleepEventResolver resolver, Func<LovePlusFriendConditionPredicate, bool> evaluate,
            Func<int, int> randomIndex, Func<uint, uint> readResultFlag = null)
        {
            //3cedbc(0x5a,2012) returns the static2000-01-01 epoch (75b50c).
            if (now < new DateTime(2000,1,1)) return null;
            var selected = LovePlusLoverSleepEventResolver.Pick(
                resolver.CollectRefine("refine_condition_youthful", evaluate, readResultFlag), null, randomIndex);
            return selected == null ? null : new LovePlusEventState(2,0x2c,selected.Result.Token,girl,
                nativeClock: LovePlusCapsuleHistory.EncodeClock(now));
        }

        public static LovePlusEventState Skip(ScenarioGameState state, LovePlusLoverAppointmentState appointments,
            DateTime now, int girl, LovePlusLoverCalendar calendar, int previousSubtype = 0)
        {
            //3b395c/3b3e88: task6b's special seasonal event; not the independent
            //task52 Skip-day simulator. Keep the exact original eligibility flags.
            if (!new uint[]{0x94003a17,0x8b003a76,0x81003a03}.Any(f=>state.ReadBitFlag(f)!=0) ||
                new uint[]{0x04000642,0x0400063d,0x04000610}.Any(f=>state.ReadBitFlag(f)!=0)) return null;
            if (appointments != null)
            {
                var date = appointments.MainDate;
                if (date?.Date.HasValue == true && (now.Date-date.Date.Value.Date).Days == 0) return null;
                var calling = appointments.Record(2);
                if (calling.IsActive && (now.Date-calling.Date.Value.Date).Days == 0) return null;
                var study = appointments.Record(3);
                if (study.IsActive && ((now.Date-study.Date.Value.Date).Days == 0 || (now.Date-study.Date.Value.Date).Days == 1)) return null;
                if (previousSubtype >= 0x26 && previousSubtype <= 0x28) return null;
            }
            var slot = LovePlusLoverScheduleDirectory.SlotAt(now);
            //54b930 returns4 outside the four action units; Home passes param2=0.
            if (slot < 0 || slot > 3 || (now.Month != 3 && now.Month != 8 && now.Month != 12) ||
                (now.DayOfWeek != DayOfWeek.Saturday && !calendar.IsSchoolHoliday(now))) return null;
            var queries = new[]{47,32,10,13,14}; //7a3c3c ordered date/mask pairs.
            var masks = new[]{7,15,7,7,3};
            for (var i=0;i<queries.Length;i++)
            {
                if (!calendar.TryIsDay(now,queries[i],out var matches))
                    throw new NotSupportedException("Original Home skip calendar is unavailable.");
                if (!matches) continue;
                if (queries[i]==13 && !new uint[]{0x01000012,0x02000012,0x03000012,0x940039f5,0x8b003a54,0x810039e1}.Any(f=>state.ReadBitFlag(f)!=0)) return null;
                if (masks[i]==15 || (masks[i]&(1<<slot))!=0) return null;
                break;
            }
            return new LovePlusEventState(8,0x2f,state.ReadBitFlag(0x94001be1)!=0 ?
                0x0b006c03b6000000ul : 0x14006c03b6000000ul,girl);
        }
    }
}
