using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Original context+0x58 -> +0x38 callback owner (vtable 0x0081d1e0).
    /// Keep raw slot names until its other producers/consumers are recovered;
    /// these are not per-heroine Feeling or Evaluation.
    /// </summary>
    public sealed class LovePlusFriendMailCallbackState
    {
        public int Value10 { get; private set; } = LovePlusFriendModeNativeContract.MailCallbackInitial;
        public int Value1C { get; private set; } = LovePlusFriendModeNativeContract.MailCallbackInitial;
        public int? Previous10 { get; private set; } = LovePlusFriendModeNativeContract.MailCallbackInitial;
        public int? Previous1C { get; private set; } = LovePlusFriendModeNativeContract.MailCallbackInitial;
        public int? PersonalityKind { get; private set; } = 3; //3d18xx constructor.
        public byte? PersonalityChange { get; private set; } = 0;
        //The actual996 write establishes this byte even in an older save
        //whose initial observation was unknown. Loading itself never does.
        public void ClearPersonalityChange() => PersonalityChange = 0;

        public bool TryAdvancePersonality() //3e59e4
        {
            if (!PersonalityKind.HasValue || !PersonalityChange.HasValue) return false;
            if (Math.Abs(Value10 - 127) < 12 || Math.Abs(Value1C - 127) < 12) return true;
            var next = Value1C < 128 ? (Value10 < 128 ? 3 : 1) : (Value10 < 128 ? 2 : 0);
            if (next != PersonalityKind)
            {
                PersonalityChange = LovePlusNativePersonalityState.ChangeCode(PersonalityKind.Value, next);
                PersonalityKind = next;
            }
            return true;
        }
        internal void RestorePersonality(int? kind, byte? change)
        {
            if (kind.HasValue && (kind < 0 || kind > 3))
                throw new FormatException("Invalid original player personality state.");
            PersonalityKind = kind; PersonalityChange = change;
        }

        public void Add10(int delta) { Previous10 = Value10; Value10 = Add(Value10, delta); }
        public void Add1C(int delta) { Previous1C = Value1C; Value1C = Add(Value1C, delta); }

        // Native 100/101 truncate to u8 and look up a signed delta. The VM
        // argument is NOT itself the amount to add (3f94a8/3f94ec).
        public void ApplyScriptSelector(bool activeAxis, uint argument)
        {
            var index = unchecked((byte)argument);
            var table = LovePlusFriendModeNativeContract.PlayerAxisSelectorDeltas;
            if (index >= table.Length) return;
            if (activeAxis) Add10(table[index]);
            else Add1C(table[index]);
        }

        public static int EmojiCount => LovePlusFriendModeNativeContract.MailEmoji.GetLength(0);

        // Both original send pages apply the emoji AFTER 288770's send,
        // auto-response selection and owner callbacks. Friend UI has no cost
        // owner (89a364 == 0); the table's cost column belongs to Lover Mode.
        internal void ApplyEmoji(LovePlusProgressionState progression, int girl, int index)
        {
            if (index < 0 || index >= EmojiCount) return;
            var table = LovePlusFriendModeNativeContract.MailEmoji;
            var delta = table[index, 2];
            switch (table[index, 1])
            {
                case 1: Add10(delta); break;
                case 2: Add1C(delta); break;
                case 3:
                    progression.Relationship((uint)girl).AddFeeling(
                        LovePlusFriendPendingMail.IncomingFeelingDelta(delta));
                    break;
            }
        }

        // 00280190: apply only after native storage succeeds, never on queue
        // enqueue or restore. Heroine Feeling and the shared callback differ.
        internal static void ApplyIncomingEffects(LovePlusProgressionState progression,
            int girl, int rawFeelingDelta)
        {
            progression.Relationship((uint)girl).AddFeeling(
                LovePlusFriendPendingMail.IncomingFeelingDelta(rawFeelingDelta));
            progression.FriendMode.MailCallbacks.Add10(
                LovePlusFriendModeNativeContract.MailCallbackIncomingFirstDelta);
        }

        // 003d18e8/003d1908 -> bounded scalar vtable+8. Wrap before clamping.
        private static int Add(int value, int delta) => Math.Max(
            LovePlusFriendModeNativeContract.MailCallbackMinimum,
            Math.Min(LovePlusFriendModeNativeContract.MailCallbackMaximum,
                (int)unchecked((short)(value + unchecked((short)delta)))));

        internal void Restore(int first, int second, int? previousFirst = null, int? previousSecond = null)
        {
            if (first < LovePlusFriendModeNativeContract.MailCallbackMinimum ||
                first > LovePlusFriendModeNativeContract.MailCallbackMaximum ||
                second < LovePlusFriendModeNativeContract.MailCallbackMinimum ||
                second > LovePlusFriendModeNativeContract.MailCallbackMaximum ||
                previousFirst < short.MinValue || previousFirst > short.MaxValue ||
                previousSecond < short.MinValue || previousSecond > short.MaxValue)
                throw new FormatException("Friend mail callback owner values are invalid.");
            Value10 = first;
            Value1C = second;
            // An old save preserved current values only. Missing previous data
            // remains unknown until the next actual bounded write.
            Previous10 = previousFirst;
            Previous1C = previousSecond;
        }
    }
}
