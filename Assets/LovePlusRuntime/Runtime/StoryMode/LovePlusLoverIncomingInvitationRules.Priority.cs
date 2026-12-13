using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverIncomingInvitationRules
    {
        /// <summary>RTM5d95a8..5d96c0 invitation tail. 3 is an immediate
        /// meeting-mail action, never a telephone kind. Qualification order matters.</summary>
        public static byte SelectInvitationRoute(DateTime now, bool mailOwnerPresent,
            Func<bool> meetingQualification, Func<bool> dateQualification)
        {
            if (meetingQualification == null || dateQualification == null) throw new ArgumentNullException();
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            if (band < 2 || band >= 6) return 0;
            var mailWindow = mailOwnerPresent && LovePlusLoverResultMailDelivery.IsMeetingMailWindow(now);
            var meeting = meetingQualification(); //Original5d9b74 precedes date even inside mail window.
            if (now.Hour < 20 && now.Hour * 60 + now.Minute > 490)
            {
                if (dateQualification()) return 2;
                if (meeting && !mailWindow) return 1;
            }
            return meeting && mailWindow ? (byte)3 : (byte)0;
        }
    }
}
