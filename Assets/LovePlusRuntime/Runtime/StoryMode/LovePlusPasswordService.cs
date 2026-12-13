using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public enum LovePlusPasswordStatus { Success, Duplicate, Invalid, LegacyRequiresUi }
    public enum LovePlusPasswordRewardKind { Gift, Money }

    public sealed class LovePlusPasswordResult
    {
        public LovePlusPasswordStatus Status { get; }
        public int ClaimIndex { get; }
        public int Girl { get; }
        public LovePlusPasswordRewardKind RewardKind { get; }
        internal LovePlusPasswordResult(LovePlusPasswordStatus status, int index = -1)
        {
            Status = status;
            ClaimIndex = index;
            Girl = index >= 0 && index < 12 ? index % 3 : index >= 20 && index <= 22 ? index - 20 : -1;
            RewardKind = index >= 0 && LovePlusPasswordData.Rewards[index] == -1
                ? LovePlusPasswordRewardKind.Money : LovePlusPasswordRewardKind.Gift;
        }
    }

    /// <summary>Title password submission. Claims belong to the common save;
    /// actual item receipts are applied when the corresponding Lover Home loads.</summary>
    public sealed class LovePlusPasswordService
    {
        private readonly LovePlusJsonSaveStore store;
        private static readonly HashSet<string> Special = new HashSet<string>(LovePlusPasswordData.SpecialPasswords, StringComparer.Ordinal);
        private static readonly HashSet<string> Legacy = new HashSet<string>(LovePlusPasswordData.LegacyPasswords, StringComparer.Ordinal);

        public LovePlusPasswordService(LovePlusJsonSaveStore store)
        { this.store = store ?? throw new ArgumentNullException(nameof(store)); }

        public LovePlusPasswordResult Redeem(string input)
        {
            var text = Normalize(input);
            if (text == null) return new LovePlusPasswordResult(LovePlusPasswordStatus.Invalid);
            if (text.Length == 10 && text.StartsWith("LV", StringComparison.Ordinal) && Legacy.Contains(text.Substring(3)))
                return new LovePlusPasswordResult(LovePlusPasswordStatus.LegacyRequiresUi);
            var index = Special.Contains(text) ? 27 : Array.IndexOf(LovePlusPasswordData.Passwords, text);
            if (index < 0) return new LovePlusPasswordResult(LovePlusPasswordStatus.Invalid);
            return new LovePlusPasswordResult(store.TryClaimPassword(index)
                ? LovePlusPasswordStatus.Success : LovePlusPasswordStatus.Duplicate, index);
        }

        public static string Normalize(string input)
        {
            if (string.IsNullOrEmpty(input) || input.Length > 10) return null;
            var characters = input.ToCharArray();
            for (var i = 0; i < characters.Length; i++)
            {
                var value = characters[i];
                if (value >= '\uff10' && value <= '\uff19' || value >= '\uff21' && value <= '\uff3a' ||
                    value >= '\uff41' && value <= '\uff5a') value = (char)(value - 0xfee0);
                var legacySeparator = input.Length == 10 && input.StartsWith("LV", StringComparison.Ordinal) && i == 2 && value >= 32 && value <= 126;
                if (!legacySeparator && !(value >= '0' && value <= '9' || value >= 'A' && value <= 'Z' || value >= 'a' && value <= 'z'))
                    return null;
                characters[i] = value;
            }
            return new string(characters);
        }
    }
}
