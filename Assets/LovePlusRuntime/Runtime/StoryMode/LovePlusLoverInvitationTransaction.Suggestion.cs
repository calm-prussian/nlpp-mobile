using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverInvitationTransaction
    {
        //Native120 ->3f9c2c ->5d39b4. The true proposal producer sets all
        //three acceptance bytes after its original candidate selection.
        public void ProposeAlternative()
        {
            var scheduled = PrepareAlternativeDate();
            var category = 0;
            if ((Appointments.Draft.Flags & 2) != 0)
            {
                for (uint flag = 0x0400000e; flag <= 0x04000011; flag++)
                {
                    if (category == 0 && State.ReadBitFlag(flag) != 0) category = (int)(flag - 0x0400000d);
                    State.WriteBitFlag(flag, 0);
                }
            }
            var spot = LovePlusLoverInvitationSuggestion.Select(CreateMapPreview(), CurrentRelationship, Now, scheduled,
                PermittedBands, Appointments.Draft.Spot, category, eveningParkOpen(scheduled),
                calendar, LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(Now), nextRandom: State.NextRandom,
                skipMode: IsSkip, readRealtime: ReadRealtimeClock, draftKind: Appointments.DraftKind);
            Appointments.SelectSpot(spot);
            //5d39b4 executes5d3f5c even when selection returned-1. Its time
            //gate still observes the RTC before the final acceptance override.
            RefreshPlace();
            MeetingAccepted = DateAccepted = PlaceAccepted = true;
            Appointments.MarkAutomaticProposalAccepted();
        }

        //5d3bb4 always asks5d351c for ordinary kind0 bands. Its first RTC
        //snapshot supplies the candidate clock; each mask reads a fresh RTC.
        private DateTime PrepareAlternativeDate()
        {
            if (!Appointments.Draft.TryReadNativeDate(out var scheduled))
                throw new NotSupportedException("The proposal's native draft date is unknown.");
            if (scheduled == new DateTime(1900, 1, 1))
            {
                var initial = ReadRealtimeClock(); //5d3bb4's5d47fc, even forSkip.
                for (var offset = 0; offset < 56; offset++)
                {
                    var date = initial.AddDays(offset);
                    if (date.DayOfWeek != DayOfWeek.Sunday &&
                        !(offset == 0 && LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(date))) continue;
                    var bands = OrdinaryBandsFor(date);
                    if (bands == 0) continue;
                    Appointments.SelectDate(date); PermittedBands = bands; break;
                }
                //A failed56-day search leaves the native reset date intact.
                if (!Appointments.Draft.TryReadNativeDate(out scheduled))
                    throw new NotSupportedException("The proposal lost its native draft date.");
            }
            return scheduled;
        }
    }
}
