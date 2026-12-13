using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Binds the accelerated Friend Mode calendar to the original four daily
    /// clock positions used by HomeMenu and location audio resolution.
    /// </summary>
    public static class LovePlusFriendModeAudioContext
    {
        public static DateTime CalendarForSlot(
            LovePlusOriginalCalendarDate calendar,
            LovePlusFriendModeHomeSlot slot)
        {
            if (calendar == null)
            {
                throw new ArgumentNullException(nameof(calendar));
            }
            return new DateTime(
                calendar.Year,
                calendar.Month,
                calendar.Day,
                LovePlusFriendModeHomeRoomResolver.VirtualHourForSlot(slot),
                0,
                0,
                DateTimeKind.Unspecified);
        }

        public static LovePlusSpotBgmContext CreateCurrentSpotContext(
            LovePlusAudioDocument audio,
            int rawBackgroundId,
            LovePlusOriginalCalendarDate calendar,
            LovePlusFriendModeHomeSlot slot,
            int contextMode,
            uint? relationshipGirlSelector = null,
            int? originalRelationshipState = null)
        {
            if (audio == null)
            {
                throw new ArgumentNullException(nameof(audio));
            }
            if (!audio.TryCreateCurrentSpotScheduleContext(
                    rawBackgroundId, out var scheduleContext))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rawBackgroundId),
                    rawBackgroundId,
                    "The current resolved background has no original sdBgmSpot row.");
            }
            return new LovePlusSpotBgmContext(
                rawBackgroundId,
                CalendarForSlot(calendar, slot),
                contextMode,
                scheduleContext,
                relationshipGirlSelector,
                originalRelationshipState);
        }
    }
}
