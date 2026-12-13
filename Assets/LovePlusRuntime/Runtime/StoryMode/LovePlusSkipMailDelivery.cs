using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>280750/281cac/280190 with actual Skip slot and weekday owners.
    /// Mail timestamps retain the supplied TimeSource clock, not ActionClock.</summary>
    public sealed class LovePlusSkipMailDelivery
    {
        private readonly LovePlusSkipSession skip;
        private readonly ScenarioGameState state;
        private readonly LovePlusProgressionState progression;
        private readonly LovePlusFriendMailNativeCatalog catalog;

        public LovePlusSkipMailDelivery(LovePlusSkipSession skip, ScenarioGameState state = null,
            LovePlusProgressionState progression = null)
        {
            this.skip = skip ?? throw new ArgumentNullException(nameof(skip));
            this.state = state ?? skip.State;
            this.progression = progression ?? skip.Progression;
            catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            if (!this.progression.LoverMode.IsActive || this.state.ReadNativeValue(0x534b4950) == 0)
                throw new InvalidOperationException("Skip mail requires its actual Lover and mode owner.");
        }

        private int Character(int girl) => girl == progression.LoverMode.GirlId
            ? progression.LoverMode.CharacterType ?? throw new NotSupportedException("Mail character is unknown.")
            : progression.Relationship((uint)girl).CharacterType;

        private int Feeling(int girl) => girl == progression.LoverMode.GirlId
            ? progression.LoverMode.Feeling ?? throw new NotSupportedException("Mail Feeling is unknown.")
            : progression.Relationship((uint)girl).Feeling;

        private int Stage(int girl) => LovePlusLoverTelephoneRules.FeelingCategory(Character(girl), Feeling(girl));
        private int Band => skip.Plan.CurrentSlot < 4 ? skip.Plan.CurrentSlot + 2 : 6;

        public bool Eligible(LovePlusFriendMailConditionRecord row, int girl, DateTime now,
            uint filters = 5, byte category = 0, bool skipUnknownHistory = false)
        {
            if (row == null) throw new ArgumentNullException(nameof(row));
            if ((uint)girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if (row.NativeMailId == 1823 || (filters & 16) != 0 && row.ReplyToMailId != 0 ||
                category != 0 && row.TriggerCategory != category) return false;
            if ((filters & 8) != 0 && row.Dedupe)
            {
                //277be8 reads the bank, which kind4 exhaustion can clear while
                //the old letter remains in the inbox. Known false wins over it.
                var box = progression.FriendMode.Communications;
                if (new LovePlusLoverMailNotificationState(state).TryReadReceived(row.NativeMailId,girl,out var received))
                {
                    if (received) return false;
                }
                else
                {
                    //A retained receipt can prove true in a partial legacy bank;
                    //its absence cannot establish the missing false value.
                    if (box.HasReceivedContactMail(girl,row.NativeMailId) || box.Mail.Any(m =>
                        m.Direction == LovePlusFriendMailDirection.Incoming && m.GirlSelector == girl &&
                        m.NativeMailId == row.NativeMailId)) return false;
                    if (skipUnknownHistory) return false;
                    throw new NotSupportedException("Original received-mail history is unknown for " + row.NativeMailId);
                }
            }
            var stage = Stage(girl);
            if ((filters & 2) != 0 && row.UsesDateSeededProbability)
            {
                if (stage < 2) return false;
                var chance = stage * 5 + Math.Max(0,(Feeling(girl)-127)/16)*3;
                var seed = unchecked((uint)(now.Year+now.Month+now.Day+skip.Plan.Weekday+Band));
                if (ScenarioGameState.NativeDateSeededRandom(seed,100) >= chance) return false;
            }
            if ((filters & 4) != 0 && row.UsesClockProbability)
            {
                var friendship = progression.LoverMode.Friendship ??
                    throw new NotSupportedException("Original Lover rank is unknown.");
                var threshold = LovePlusLoverResultMailDelivery.ClockThreshold(now,skip.Plan.Weekday==0,
                    stage,friendship,skip.Plan.Weekday);
                if (state.NextRandom(100) >= threshold) return false;
            }
            if ((filters & 1) == 0) return true;
            var mask = row.EligibilityMask;
            var character = LovePlusFriendMailNativeCatalog.CharacterTypeClass(girl,Character(girl));
            return (mask & (1u<<stage)) != 0 && (mask & (1u<<(5+character))) != 0 &&
                (mask & (1u<<(9+Band-1))) != 0 && (mask & (1u<<(skip.Plan.Weekday==0?16:15))) != 0 &&
                (mask & (1u<<(17+LovePlusFriendMailNativeCatalog.Season(now.Month)))) != 0 &&
                (mask & (1u<<23)) != 0;
        }

        public LovePlusLoverResultMailDelivery.Attempt Attempt(int girl, byte kind, DateTime now,
            bool skipUnknownHistory = false)
        {
            var result=new LovePlusLoverResultMailDelivery.Attempt { SelectedId=Select(girl,kind,now,skipUnknownHistory) };
            if(result.SelectedId!=0)result.Received=Receive(result.SelectedId,girl,now,true,skipUnknownHistory:skipUnknownHistory);
            return result;
        }

        //The281cac selector before28013c final receipt, exposed separately
        //for original ARM component comparison. Normal Host uses Attempt.
        public int Select(int girl,byte kind,DateTime now,bool skipUnknownHistory = false)
        {
            if ((uint)girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            //281cac bypasses this contact check only for the current Lover or
            //an already established private compose-menu bit3..5.
            if (girl != progression.LoverMode.GirlId &&
                !progression.FriendMode.Communications.IsMailContactEnabled(girl))
            {
                if (!state.TryReadNativeValue(LovePlusLoverMailNotificationState.ContactWeekdayKey + (uint)girl, out var weekday))
                    throw new NotSupportedException("Original contact-mail weekday is unknown.");
                if (weekday > 255) throw new FormatException("Invalid original contact-mail weekday.");
                if (weekday > 6) return 0;
            }
            var candidates = new List<LovePlusFriendMailConditionRecord>();
            foreach (var row in catalog.Conditions)
                if (Eligible(row,girl,now,255,kind,skipUnknownHistory)) candidates.Add(row);
            if (candidates.Count == 0)
            {
                //281cac resets only these two question pools on exhaustion;
                //it returns without a second selection attempt this update.
                if (kind == 4 && !skipUnknownHistory)
                {
                    var flags = new LovePlusLoverMailNotificationState(state);
                    for (var id = 424; id <= 443; id++) flags.ObserveReceived(id,girl,false);
                    for (var id = 703; id <= 722; id++) flags.ObserveReceived(id,girl,false);
                }
                return 0;
            }
            var rowSelected = candidates[(int)state.NextRandom((uint)candidates.Count)];
            return rowSelected.NativeMailId;
        }

        public LovePlusFriendMail Receive(int id, int girl, DateTime now, bool checkEligibility,
            uint parentSequence = 0, bool skipUnknownHistory = false)
        {
            var row = catalog.Condition(id);
            if (checkEligibility && !Eligible(row,girl,now,15,skipUnknownHistory:skipUnknownHistory)) return null;
            var box = progression.FriendMode.Communications;
            var stage = Stage(girl);
            var freezesName = row.SenderSelector(girl) == progression.LoverMode.GirlId;
            var nameKind = 0;
            var nameCode = 0;
            //27bab0 freezes729050/729064 only for the actual Lover sender.
            //A full inbox still permits generation without reading this owner.
            if (freezesName && box.CanStore(LovePlusFriendMailDirection.Incoming) &&
                !LovePlusLoverPlayerNameSession.TryReadCurrent(state,out nameKind,out nameCode))
                throw new NotSupportedException("Original received-mail calling name is unknown.");
            LovePlusGeneratedMail.Result generated = null;
            if (LovePlusGeneratedMailReceiver.IsGenerated(id))
            {
                var bit = id>=1826?id-1814:id==1824?11:id>=1820&&id<=1822?id-1812:-1;
                var include = bit<0?0ul:128ul|(1ul<<bit);
                var exclude = bit<0?128ul:0ul;
                var holiday = skip.Plan.Weekday==0;
                var school = false;
                var after = false;
                if (Band>=2 && Band<=4)
                {
                    if (holiday) after=true;
                    else if (skip.Plan.Weekday==6) { school=Band<4; after=Band>2; }
                    else { school=true; after=Band==4; }
                }
                var context = new[]{stage,Character(girl),LovePlusFriendMailNativeCatalog.Season(now.Month),
                    Band,1,0,holiday?1:0,school?1:0,after?1:0,0};
                generated = LovePlusGeneratedMail.LoadFromResources().Generate(girl,include,exclude,
                    context,box.GeneratedMailHistory,state.NextRandom);
                if (string.IsNullOrEmpty(generated.Text)) return null;
            }
            //27bab0 generates before testing allocation, including history/RNG.
            var mail = box.TryReceiveNative(girl,id,progression.Calendar.Day,progression.Calendar.DayPart,parentSequence);
            if (mail == null) return null;
            if (freezesName) mail.ObserveNativePlayerName(nameKind,nameCode);
            mail.ObserveNativeTimestamp(now);
            mail.ObserveLoverAtReceipt(girl == progression.LoverMode.GirlId);
            if (generated != null) mail.SetGeneratedSelections(generated.Selections);
            var style = (int)row.Raw[15];
            if (style == 2)
            {
                if (stage==4) { var draw=(int)state.NextRandom(4); style=draw==3?1:draw+14; }
                else style=stage==2||stage==3?(int)state.NextRandom(3)+17:0;
            }
            mail.NativeBodyStyle=style;
            mail.NativeRealtimeReceipt=false;
            var delta = LovePlusFriendPendingMail.IncomingFeelingDelta(row.RelationshipDelta);
            if (girl==progression.LoverMode.GirlId) progression.LoverMode.ApplyDateFeelingDelta(delta);
            else progression.Relationship((uint)girl).AddFeeling(delta);
            state.RecordMailParameterWrite(girl==progression.LoverMode.GirlId ?
                ScenarioGameState.MailParameterKind.LoverFeeling : ScenarioGameState.MailParameterKind.FriendFeeling,
                (uint)girl, delta);
            progression.FriendMode.MailCallbacks.Add10(-1);
            state.RecordMailParameterWrite(ScenarioGameState.MailParameterKind.Callback10, (uint)girl, -1);
            var flags = new LovePlusLoverMailNotificationState(state);
            flags.ObserveComposeReceived(id,girl);
            flags.ObservePrivateFlag(14,true);
            flags.ObservePrivateFlag(8,true);
            flags.ObservePrivateFlag(9,false);
            if (row.SetsNativeMailState2A) flags.ObservePrivateFlag(42,true);
            //280190 establishes the non-current heroine contact qualification
            //only after actual707 storage, from the independent Skip weekday.
            if (id == 0x707) state.WriteNativeValue(LovePlusLoverMailNotificationState.ContactWeekdayKey + (uint)girl,skip.Plan.Weekday);
            new LovePlusLoverMailDateEffects(state).ObserveDateReplyEnabled(mail,
                row.ReplyOptionIds[0]!=0 || id==0x454);
            return mail;
        }
    }
}
