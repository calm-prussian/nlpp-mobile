using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    [Flags]
    public enum LovePlusPasswordReceiptKind { None = 0, Gift = 1, Money = 2 }

    public sealed partial class LovePlusPersistentSession
    {
        //Original0089a414/415 are transient Home notifications, separate
        //from both the persistent receipt flags and inventory's0699 marker.
        public LovePlusPasswordReceiptKind PendingPasswordRewardNotifications { get; private set; }

        public LovePlusPasswordReceiptKind ConsumePasswordRewardNotification()
        {
            var next = (PendingPasswordRewardNotifications & LovePlusPasswordReceiptKind.Gift) != 0
                ? LovePlusPasswordReceiptKind.Gift : PendingPasswordRewardNotifications & LovePlusPasswordReceiptKind.Money;
            PendingPasswordRewardNotifications &= ~next;
            return next;
        }

        /// <summary>48dc70: common claims are delivered once to each eligible
        /// normal Lover slot. The slot's original Bit flags are its receipt.</summary>
        public int ApplyPasswordRewards()
        {
            var lover = Progression?.LoverMode;
            if (lover == null || !lover.IsActive || Progression.IsRetrospectActive ||
                !Progression.IsAtEventBoundary || scheduledEventCheckpoint != null) return 0;
            var claims = store.LoadPasswordClaims();
            var legacyClaimed = (claims[24 >> 3] & (1 << (24 & 7))) != 0;
            if (legacyClaimed)
            {
                // Original 004b82e0: Lover Home load syncs savedata5+0x29 (owner+0x14) into Player+3c
                // custom_28..2d and raises BIT 0x04000636 (clearing 0x04000639) whenever claim 24 is set.
                var legacyVoiceCode = store.LoadLegacyPasswordVoiceCode();
                LovePlusLoverPlayerNameSession.ApplyLegacyLinkageClaim(ScenarioState, legacyVoiceCode, clear0639: true);
            }
            var pending = new List<int>();
            for (var index = 0; index < 53; index++)
                if ((claims[index >> 3] & (1 << (index & 7))) != 0 &&
                    PasswordAppliesToGirl(index, lover.GirlId) && ScenarioState.ReadBitFlag(PasswordReceiptFlag(index)) == 0)
                    pending.Add(index);
            if (pending.Count == 0) return 0;
            //Prepare independent owners before writing any slot receipt.
            //Unavailable legacy gift fields cannot consume a gift claim or
            //prevent a separate known wallet from receiving its money claim.
            var inventory = lover.Inventory?.Copy();
            var wallet = lover.Wallet?.Copy();
            try { inventory?.Validate(); }
            catch (NotSupportedException) { inventory = null; }
            wallet?.Validate();
            var date = localNowProvider();
            var notifyInventory = false;
            var completed = new List<int>();
            var notifications = LovePlusPasswordReceiptKind.None;
            foreach (var index in pending)
            {
                if (LovePlusPasswordData.Rewards[index] == -1)
                {
                    if (wallet == null) continue;
                    wallet.Add(100);
                    notifications |= LovePlusPasswordReceiptKind.Money;
                }
                else
                {
                    var item = PasswordRewardItem(index, lover.GirlId);
                    if (item >= 0 && item <= 512)
                    {
                        if (inventory == null || !inventory.TryReadSecondaryOwned(item, out var given)) continue;
                        notifyInventory |= !given;
                        inventory.RecordPurchase(item, date.Year, date.Month, date.Day);
                        notifications |= LovePlusPasswordReceiptKind.Gift;
                    }
                }
                completed.Add(index);
            }
            if (completed.Count == 0) return 0;
            lover.CommitPasswordRewards(inventory, wallet);
            if (notifyInventory) ScenarioState.WriteBitFlag(0x04000699, 1);
            foreach (var index in completed) ScenarioState.WriteBitFlag(PasswordReceiptFlag(index), 1);
            PendingPasswordRewardNotifications |= notifications;
            return completed.Count;
        }

        internal static uint PasswordReceiptFlag(int index) =>
            (uint)(index + (index < 33 ? 0x04000614 : index < 52 ? 0x04000659 : 0x0400066c));

        internal static bool PasswordAppliesToGirl(int index, int girl)
        {
            if (girl < 0 || girl > 2) return false;
            if (index < 12) return index % 3 == girl;
            return index < 20 || index > 22 || index - 20 == girl;
        }

        internal static int PasswordRewardItem(int index, int girl)
        {
            var item = LovePlusPasswordData.Rewards[index];
            if (item == -100) return girl == 0 ? 350 : girl == 1 ? 352 : 353;
            if (item == -200) return 465 + girl;
            if (item == -300) return LovePlusPasswordData.GirlRewards[index - 41, girl];
            return item;
        }
    }
}
