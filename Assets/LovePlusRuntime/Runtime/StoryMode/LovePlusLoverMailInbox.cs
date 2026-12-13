namespace LovePlus.Scenario
{
    //Shared projection of received Lover letters into the dedicated inbox.
    public static class LovePlusLoverMailInbox
    {
        //Incoming condition.mlp kinds11/12/13/14 use371..372/373/
        //369..370/220..223. These are received native result letters, using
        //the same saved per-mail effect owner as the previously supported IDs.
        public static bool IsVisible(LovePlusFriendMail mail, LovePlusLoverMailDateEffects effects) =>
            mail.Direction == LovePlusFriendMailDirection.Incoming &&
            effects.TryReadDateReplyEnabled(mail, out _) &&
            (mail.NativeMailId >= 220 && mail.NativeMailId <= 227 ||
             mail.NativeMailId >= 362 && mail.NativeMailId <= 373 ||
             mail.NativeMailId >= 243 && mail.NativeMailId <= 246 ||
             mail.NativeMailId >= 545 && mail.NativeMailId <= 570 || mail.NativeMailId == 581 ||
             mail.NativeMailId >= 1159 && mail.NativeMailId <= 1163);

    }
}
