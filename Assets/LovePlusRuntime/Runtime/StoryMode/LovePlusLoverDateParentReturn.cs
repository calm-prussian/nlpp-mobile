using System;

namespace LovePlus.Scenario
{
    /// <summary>Persistent telephone record5d5ebc and DatePlay parent cleanup.
    /// The transient manager input must come from its actual current owner.
    /// Missing old-save fields remain unknown until written by an original path.</summary>
    public sealed class LovePlusLoverDateParentReturn
    {
        private const uint Key = 0x4c500000;
        private readonly ScenarioGameState game;

        [Serializable]
        public sealed class TelephoneManager
        {
            public byte state_44, condition_45, outgoing_46, incoming_47;
            internal byte skip_79;
            //Already captured by original5d894c. Milliseconds since2000-01-01.
            public ulong clock;
            public TelephoneManager Copy() => (TelephoneManager)MemberwiseClone();
        }

        public LovePlusLoverDateParentReturn(ScenarioGameState game)
        { this.game = game ?? throw new ArgumentNullException(nameof(game)); }

        //5d5ebc initializes both flag words and the pending-call clock/priority.
        //Only a new game or verified import may establish this known baseline.
        public void InitializeNewSave()
        {
            for (uint offset = 0; offset < 10; offset++)
                if (game.TryReadNativeValue(Key + offset, out _))
                    throw new InvalidOperationException("Telephone flags or partial records already exist.");
            LovePlusLoverIncomingTelephoneState.RequireCanInitialize(game);
            ObserveFlags(0, 0);
            ObserveRecentCall(0, 0);
            ObserveTimeBand(7);
            new LovePlusLoverIncomingTelephoneState(game).InitializeNewSave();
        }

        public void ObserveFlags(uint first, uint second)
        {
            game.WriteNativeValue(Key, first); game.WriteNativeValue(Key + 1, second);
            game.WriteNativeValue(Key + 2, uint.MaxValue); game.WriteNativeValue(Key + 3, uint.MaxValue);
        }

        public void ObserveRecentCall(byte priority, ulong clock)
        {
            game.WriteNativeValue(Key + 4, priority);
            game.WriteNativeValue(Key + 5, (uint)clock);
            game.WriteNativeValue(Key + 6, (uint)(clock >> 32));
            game.WriteNativeValue(Key + 7, 1);
        }

        public bool TryReadRecentCall(out byte priority, out ulong clock)
        {
            priority = 0; clock = 0;
            if (!TryReadRecentPriority(out var value) || !game.TryReadNativeValue(Key + 5, out var low) ||
                !game.TryReadNativeValue(Key + 6, out var high)) return false;
            priority = value;
            clock = low | (ulong)high << 32;
            return true;
        }
        internal bool TryReadRecentPriority(out byte priority)
        {
            priority = 0;
            if (game.ReadNativeValue(Key + 7) != 1 || !game.TryReadNativeValue(Key + 4, out var value)) return false;
            if (value > 255) throw new LovePlusLoverIncomingTelephoneState.InvalidRecordException("Invalid original telephone priority.");
            priority = (byte)value; return true;
        }

        public void ObserveTimeBand(uint band)
        { game.WriteNativeValue(Key + 8, band); game.WriteNativeValue(Key + 9, 1); }

        public bool TryReadTimeBand(out uint band)
        {
            band = 0;
            if (game.ReadNativeValue(Key + 9) != 1 || !game.TryReadNativeValue(Key + 8, out var value)) return false;
            band = value; return true;
        }

        public bool TryReadFlag(int index, out bool value)
        {
            value = false;
            if (index < 0 || index >= 64) return false;
            var bank = (uint)(index / 32); var bit = 1u << (index % 32);
            if (!game.TryReadNativeValue(Key + bank, out var flags) || (game.ReadNativeValue(Key + 2 + bank) & bit) == 0) return false;
            value = (flags & bit) != 0; return true;
        }

        //5d89f8→5d5ad4 ignores invalid signed indices; any nonzero value sets.
        public void SetFlag(int index, uint value)
        {
            if (index < 0 || index >= 64) return;
            var bank = (uint)(index / 32); var bit = 1u << (index % 32);
            var present = game.TryReadNativeValue(Key + bank, out var flags);
            var known = present ? game.ReadNativeValue(Key + 2 + bank) : 0;
            game.WriteNativeValue(Key + bank, value != 0 ? flags | bit : flags & ~bit);
            game.WriteNativeValue(Key + 2 + bank, known | bit);
        }

        //5d8fa0→5d8fc8. Preflight unknown priority before writing bit41, so
        //a missing legacy owner cannot leave a partially published result.
        //Audio restoration after clearing the call belongs to the audio host.
        public TelephoneManager CloseTelephone(TelephoneManager manager)
            => CloseIncoming(manager, true);

        //5d6920/5d7104 close any previous incoming call without setting41.
        public TelephoneManager CloseIncoming(TelephoneManager manager, bool dateFinished = false)
        {
            if (manager == null) throw new ArgumentNullException(nameof(manager));
            var result = manager.Copy();
            var active = result.state_44 == 2 || result.state_44 == 3;
            var candidate = Priority(result.incoming_47, result.condition_45);
            byte previous = 0;
            if (active && candidate != 0 && !TryReadRecentPriority(out previous))
                throw new LovePlusLoverIncomingTelephoneState.UnavailableRecordException("Current original telephone priority is unavailable.");
            if (dateFinished) SetFlag(41, 1);
            if (!active) return result;
            if (candidate > previous)
            {
                ObserveRecentCall(candidate, result.clock);
                //Only4 and24..28 can reach this branch beyond incoming1/2.
                if (result.incoming_47 == 4) SetFlag(0, 1);
                else if (result.incoming_47 >= 24 && result.incoming_47 <= 28) SetFlag(18, 1);
            }
            result.state_44 = result.condition_45 = result.incoming_47 = 0;
            return result;
        }

        //3b0a48..3b0af8. Bit25 is written twice in the original; the last
        //grade>=4 write supersedes grade>=3. This is not a typo for bit26.
        public TelephoneManager CompleteDate(TelephoneManager manager, LovePlusLoverDateScriptState date, uint grade)
        {
            if (date == null) throw new ArgumentNullException(nameof(date));
            var snapshot = date.CaptureSnapshot();
            return CompleteDate(manager, snapshot.flags[5], snapshot.flags[25], snapshot.flags[27], grade);
        }

        public TelephoneManager CompleteDate(TelephoneManager manager, int flag5, int flag25, int flag27, uint grade)
        {
            var result = CloseTelephone(manager);
            SetFlag(30, unchecked((uint)flag5));
            SetFlag(28, unchecked((uint)flag25));
            SetFlag(29, unchecked((uint)flag27));
            SetFlag(25, grade >= 3 ? 1u : 0u);
            SetFlag(25, grade >= 4 ? 1u : 0u);
            return result;
        }

        //28895c clears the mail-task's pause byte. It does not change any
        //mail's read/reply flags or the persistent special-location count.
        public static byte ResumeMailTask(byte pause) => 0;

        private static byte Priority(byte incoming, byte condition)
        {
            if (incoming == 1) return 4;
            if (incoming == 2) return 5;
            if (incoming == 4) return condition >= 1 && condition <= 3 ? condition : (byte)0;
            return incoming >= 24 && incoming <= 28 ? (byte)6 : (byte)0;
        }
    }
}
