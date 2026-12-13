using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private IReadOnlyList<int> LoverNativeReplyOptions(LovePlusFriendMail mail)
        {
            var lover = persistentSession.Progression.LoverMode;
            var effects = new LovePlusLoverMailDateEffects(persistentSession.ScenarioState);
            if (mail == null || mail.Direction != LovePlusFriendMailDirection.Incoming || mail.IsReplied ||
                !effects.TryReadDateReplyEnabled(mail,out var enabled) || !enabled) return Array.Empty<int>();
            loverMailNativeCatalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            var row = loverMailNativeCatalog.Condition(mail.NativeMailId);
            if (mail.NativeMailId == 0x454 && mail.GirlSelector == lover.GirlId)
                return new[] { 587, 588, 589, 590, 591, 592, 593, 594 };
            return row.ReplyOptionIds.Where(id => LovePlusLoverMailReplyTransaction.CanReplyTo(row, mail.GirlSelector, lover.GirlId, id) ||
                mail.GirlSelector == lover.GirlId && row.SenderSelector(mail.GirlSelector) == lover.GirlId && (id == 189 || id == 190))
                .Select(id => (int)id).ToArray();
        }

        private bool SendLoverNativeReply(string id, int reply, int emoji)
        {
            var owner = persistentSession;
            var skip = IsSkipHome ? skipSession : null;
            var baseline = LovePlusSaveCodec.Capture(owner.Progression,owner.ScenarioState,
                owner.Revision,storyMode:owner.StoryMode);
            var eventId = reply == 189 || reply == 190 ? "lover-meeting-mail-reply" : "lover-mail-reply";
            owner.BeginEvent(eventId);
            try
            {
                var now = LoverLocalNow;
                bool holiday,busy;
                if (skip != null) { holiday = skip.Plan.Weekday == 0; busy = false; }
                else QueryLoverMailCalendar(now,out holiday,out busy);
                if (reply == 189 || reply == 190)
                {
                    var transaction = new LovePlusLoverMeetingMailReplyTransaction(baseline,skip:skip);
                    transaction.Send(id,reply,now,holiday,busy,emoji);
                    owner.PublishCompletedMeetingMailReply(transaction,baseline);
                    if (skip != null) skip.PublishTelephoneAppointments(transaction.SkipAppointments);
                }
                else
                {
                    var transaction = new LovePlusLoverMailReplyTransaction(baseline,skip);
                    transaction.Send(id,reply,emoji,now,holiday,busy);
                    owner.PublishCompletedLoverMailReply(transaction,baseline);
                }
                if (skip != null) owner.BindSkipHome(skip);
                RecreateStoryModeSession(); RefreshDialogueTextResolver(); BindLoverMailState();
                loverNativeMailUi.BindSession(owner);
                return true;
            }
            catch
            {
                if (owner.Progression.ActiveEventId == eventId) owner.Progression.CompleteActiveEvent(false);
                throw;
            }
        }

        private bool BeginLoverNativeCompose()
        {
            if (!IsSkipHome) return true;
            if (!new LovePlusLoverMailNotificationState(skipSession.State).TryReadPrivateFlag(15,out var sent))
                throw new InvalidOperationException("存档缺少本时段的原版发信记录。");
            if (!sent) return true;
            StartSkipMailLimitNotice();
            return false;
        }
    }
}
