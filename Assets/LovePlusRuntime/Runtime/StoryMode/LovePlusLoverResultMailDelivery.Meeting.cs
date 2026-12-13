using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverResultMailDelivery
    {
        private const uint MeetingHourKnown = 0x4c4d0a00;
        public static bool IsMeetingMailWindow(DateTime now)
            => now.Hour >= 8 && now.Hour < 19 && (now.Minute <= 10 || now.Minute >= 30 && now.Minute <= 40);

        public bool TryReadMeetingHour(out byte hour)
        {
            hour = 0;
            if (state.ReadNativeValue(MeetingHourKnown) != 1 || !state.TryReadNativeValue(MeetingHourKnown + 1, out var value)) return false;
            if (value > byte.MaxValue) throw new FormatException("Invalid Mail+4125 meeting hour.");
            hour = (byte)value; return true;
        }
        //Explicit native receipt/import observation; never reconstruct old history.
        public void ObserveMeetingHour(byte hour)
        { state.WriteNativeValue(MeetingHourKnown + 1, hour); state.WriteNativeValue(MeetingHourKnown, 1); }

        private bool ReadPendingMeeting(out byte hour)
        {
            hour = 0;
            if (!new LovePlusLoverMailNotificationState(state).TryReadPrivateFlag(10, out var pending))
                throw new InvalidOperationException("Original meeting-mail pending flag is unavailable.");
            if (pending && !TryReadMeetingHour(out hour))
                throw new InvalidOperationException("Original meeting-mail expiry hour is unavailable.");
            return pending;
        }

        //27e470's27e5f0..27e6d4 block, after285b08 clock observation.
        public Attempt ExpireMeeting(DateTime now, bool changedDay, bool holiday, bool calendarBusy)
        {
            var result = new Attempt();
            var notifications = new LovePlusLoverMailNotificationState(state);
            if (!ReadPendingMeeting(out var hour)) return result;
            if (!changedDay && now.Hour <= hour) return result;
            result.SelectedId = 581;
            result.Received = ReceiveSelected(catalog.Conditions.Single(c => c.NativeMailId == 581), 0, now, holiday, calendarBusy);
            notifications.ObservePrivateFlag(10, false);
            //Original returns after the first matching sorted incoming pointer.
            var mail = progression.FriendMode.Communications.NativeOrder(LovePlusFriendMailDirection.Incoming)
                .FirstOrDefault(m => m.NativeMailId >= 545 && m.NativeMailId <= 566);
            if (mail != null) new LovePlusLoverMailDateEffects(state).ObserveDateReplyEnabled(mail, false);
            return result;
        }

        /// <summary>280dbc. Caller must first pass5d9b74 and the original
        /// phone/date priority. Attempts consume their RNG/hour even when280190 rejects.</summary>
        public Attempt AttemptMeeting(DateTime now, bool holiday, bool calendarBusy)
        {
            var notifications = new LovePlusLoverMailNotificationState(state);
            if (!notifications.TryReadPrivateFlag(14, out var blocked))
                throw new InvalidOperationException("Original meeting-mail private flag14 is unavailable.");
            var result = new Attempt();
            if (blocked || !IsMeetingMailWindow(now)) return result;
            if (progression.LoverMode?.IsActive != true)
                throw new InvalidOperationException("Meeting mail requires an active Lover.");
            var selectedHour = now.Hour + (int)state.NextRandom((uint)(19 - now.Hour));
            ObserveMeetingHour((byte)(selectedHour + 1));
            result.SelectedId = (holiday ? 548 : 537) + selectedHour;
            var row = catalog.Conditions.Single(c => c.NativeMailId == result.SelectedId);
            result.Received = ReceiveSelected(row, 0, now, holiday, calendarBusy);
            if (result.Received != null) notifications.ObservePrivateFlag(10, true);
            return result;
        }
    }
}
