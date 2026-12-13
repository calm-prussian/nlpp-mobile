using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverInvitationTransaction
    {
        private readonly LovePlusLoverCalendar travelCalendar;
        public bool IsTravelChange => OutgoingType == 7;

        //3f0aa4 does this before creating the actual Calendar selector child.
        public void PrepareTravelDateSelector(int selector)
        {
            if (!IsTravelChange || selector is not (3 or 6))
                throw new InvalidOperationException("Travel Calendar preparation requires native122 selector3/6.");
            Appointments.ResetDraft(); //3f0aa4 resets before Calendar3/6.
            Appointments.BeginDraft(selector);
            var relationship = CurrentRelationship;
            feelingTier = LovePlusLoverTelephoneRules.FeelingTier(relationship.CharacterType.Value,
                relationship.Feeling.Value);
            MeetingAccepted = LovePlusLoverAppointmentRules.CheckMeeting(3, false,
                LovePlusLoverTelephoneRules.FeelingCategory(relationship.CharacterType.Value, relationship.Feeling.Value),
                upper => (int)State.NextRandom((uint)upper));
            DateAccepted = PlaceAccepted = false; PermittedBands = 0;
        }

        private byte TravelBandsFor(DateTime day, DateTime now)
        {
            if (Appointments.DraftKind != 3)
                throw new InvalidOperationException("The original travel Calendar has not prepared slot3.");
            return travelCalendar.TravelPermittedBands(now, day);
        }
    }

    public sealed partial class LovePlusLoverCalendar
    {
        //40fdb4 uses first-match order over the seven original descriptors.
        public int TravelInvitationMonth(DateTime now)
        {
            foreach (var row in LovePlusLoverTelephoneMenuOwners.TravelInvitationRows)
            {
                if (!TryIsDay(now, row[1], out var match))
                    throw new InvalidOperationException("Original travel invitation calendar is unavailable.");
                if (match) return row[0];
            }
            return 0;
        }

        //5d351c(kind3): strictly future, same target month, actual pair-start list.
        public byte TravelPermittedBands(DateTime now, DateTime candidate) =>
            candidate.Date > now.Date && candidate.Month == TravelInvitationMonth(now) &&
            TravelStartDays(candidate.Year, candidate.Month).Contains(candidate.Day) ? (byte)0x7f : (byte)0;
    }
}
