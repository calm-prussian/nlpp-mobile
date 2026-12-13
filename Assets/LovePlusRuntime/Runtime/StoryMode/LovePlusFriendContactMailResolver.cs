using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>
    /// code.bin 4cdcd0/253118 qualification, 27fe90(2) first receipt,
    /// 27e744 follow-up and 6cd860 compose gate. All operands are extracted
    /// from the hash-locked binary, not official-guide milestones.
    /// </summary>
    public static class LovePlusFriendContactMailResolver
    {
        public static int QualificationKind(ScenarioGameState state, int girl)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (girl < 0 || girl >= LovePlusProgressionState.GirlCount)
                throw new ArgumentOutOfRangeException(nameof(girl));
            if (state.ReadBitFlag(LovePlusFriendModeNativeContract.ContactRefusalFlags[girl]) != 0) return 0;
            if (HasStage(LovePlusFriendModeNativeContract.ContactLaterStages[girl])) return 2;
            return HasStage(LovePlusFriendModeNativeContract.ContactEarlyStages[girl]) ? 1 : 0;

            bool HasStage(int stage) => LovePlusFriendModeNativeContract.AffectionStageFlags[girl][stage]
                .Any(flag => state.ReadBitFlag(flag) != 0);
        }

        public static IReadOnlyList<int> MailGirlSelectors(LovePlusProgressionState progression) =>
            Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                .Where(progression.FriendMode.Communications.IsMailContactEnabled).ToArray();

        public static void CompleteAction(LovePlusProgressionState progression, ScenarioGameState state,
            int ownerSlot, LovePlusFriendMailNativeCatalog catalog = null)
        {
            if (!progression.FriendMode.IsActive) return;
            for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
            {
                var flag = LovePlusFriendModeNativeContract.ContactQualificationFlags[girl];
                if (state.ReadBitFlag(flag) != 0 || QualificationKind(state, girl) == 0) continue;
                // Native qualification is consumed even when delivery fails.
                state.WriteBitFlag(flag, 1);
                progression.FriendMode.Communications.QualifyMailContact(girl);
                Deliver(progression, girl, LovePlusFriendModeNativeContract.ContactInitialMail,
                    ownerSlot < 4 ? ownerSlot + 2 : 6, catalog);
            }
        }

        public static void ObserveMailOwner(LovePlusProgressionState progression, int band,
            LovePlusFriendMailNativeCatalog catalog = null)
        {
            if (!progression.FriendMode.IsActive || band != LovePlusFriendModeNativeContract.ContactFollowupBand)
                return;
            var mail = progression.FriendMode.Communications;
            for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
            {
                var first = LovePlusFriendModeNativeContract.ContactInitialMail;
                if (mail.IsMailContactEnabled(girl) || !mail.HasReceivedContactMail(girl, first)) continue;
                var saved = mail.Mail.Where(value => value.Direction == LovePlusFriendMailDirection.Incoming &&
                        value.GirlSelector == girl && value.NativeMailId == first)
                    .OrderBy(value => value.NativeSlotIndex).FirstOrDefault();
                if (saved != null && !saved.IsRead) continue;
                Deliver(progression, girl, LovePlusFriendModeNativeContract.ContactFollowupMail, band, catalog);
            }
        }

        private static void Deliver(LovePlusProgressionState progression, int girl, int id, int band,
            LovePlusFriendMailNativeCatalog catalog)
        {
            catalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            var row = catalog.Condition(id);
            if (!catalog.IsDeterministicallyEligible(row, progression, girl, 0,
                    requireNoReplyParent: false, nativeTimeBand: band)) return;
            if (progression.FriendMode.Communications.TryReceiveNative(girl, id,
                    progression.Calendar.Day, progression.Calendar.DayPart) == null) return;
            LovePlusFriendMailCallbackState.ApplyIncomingEffects(progression, girl, row.RelationshipDelta);
        }
    }
}
