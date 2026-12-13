using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Mail date cleanup278610 and special-location count+4124.
    /// The observed reply bit is0x4; it is distinct from reply-window bit0x10.
    /// Mail record identity prevents a recycled physical slot inheriting state.</summary>
    public sealed class LovePlusLoverMailDateEffects
    {
        private const uint CountKnownKey = 0x4c4d0080;
        private const uint CountKey = CountKnownKey + 1;
        private const uint ReplySlotKey = 0x4c4d0100;
        private readonly ScenarioGameState state;

        public LovePlusLoverMailDateEffects(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }

        public void InitializeNewSave()
        {
            if (state.TryReadNativeValue(CountKnownKey, out _) || state.TryReadNativeValue(CountKey, out _))
                throw new InvalidOperationException("Mail special-visit count or residual fields already exist.");
            state.WriteNativeValue(CountKey, 0);
            state.WriteNativeValue(CountKnownKey, 1);
        }

        public bool TryReadSpecialVisitCount(out byte count)
        {
            count = 0;
            if (state.ReadNativeValue(CountKnownKey) != 1 || !state.TryReadNativeValue(CountKey, out var value)) return false;
            if (value > byte.MaxValue) throw new FormatException("Invalid original mail special-visit count.");
            count = (byte)value;
            return true;
        }

        //For original-save import or observed runtime state; not a legacy default.
        public void ObserveSpecialVisitCount(byte count)
        {
            state.WriteNativeValue(CountKey, count);
            state.WriteNativeValue(CountKnownKey, 1);
        }

        public bool RecordDateVisits(LovePlusLoverDateLocationVisits.Snapshot visits)
        {
            if (visits?.roots == null || visits.roots.Length != 4)
                throw new ArgumentException("All four original root visit slots are required.", nameof(visits));
            if (!TryReadSpecialVisitCount(out var count)) return false;
            var next = (int)count;
            foreach (var map in visits.roots)
                if (map >= 101 && map <= 103) next = Math.Min(255, next + 1);
            state.WriteNativeValue(CountKey, (uint)next);
            return true;
        }

        public static bool ClearsDateReplyState(int nativeMailId) =>
            nativeMailId >= 237 && nativeMailId <= 260 ||
            nativeMailId >= 1144 && nativeMailId <= 1183 ||
            nativeMailId >= 1211 && nativeMailId <= 1243;

        public void ClearDateReplyState(IEnumerable<LovePlusFriendMail> records)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            foreach (var mail in records)
            {
                if (mail == null) throw new ArgumentException("Null mail record.", nameof(records));
                if (mail.Direction != LovePlusFriendMailDirection.Incoming || !ClearsDateReplyState(mail.NativeMailId)) continue;
                var key = ReplySlotKey + (uint)mail.NativeSlotIndex * 4;
                state.WriteNativeValue(key + 1, mail.NativeSequence);
                state.WriteNativeValue(key + 2, (uint)mail.NativeMailId);
                state.WriteNativeValue(key + 3, (uint)mail.GirlSelector);
                state.WriteNativeValue(key, 1); //Observed enabled bit is zero.
            }
        }

        public void ObserveDateReplyEnabled(LovePlusFriendMail mail, bool enabled)
        {
            if (mail == null || mail.Direction != LovePlusFriendMailDirection.Incoming)
                throw new ArgumentException("An actual incoming record is required.", nameof(mail));
            var key = ReplySlotKey + (uint)mail.NativeSlotIndex * 4;
            state.WriteNativeValue(key + 1, mail.NativeSequence);
            state.WriteNativeValue(key + 2, (uint)mail.NativeMailId);
            state.WriteNativeValue(key + 3, (uint)mail.GirlSelector);
            state.WriteNativeValue(key, enabled ? 2u : 1u);
        }

        public bool TryReadDateReplyEnabled(LovePlusFriendMail mail, out bool enabled)
        {
            if (mail == null) throw new ArgumentNullException(nameof(mail));
            enabled = false;
            if (mail.Direction != LovePlusFriendMailDirection.Incoming) return false;
            var key = ReplySlotKey + (uint)mail.NativeSlotIndex * 4;
            var known = state.ReadNativeValue(key);
            if ((known != 1 && known != 2) || !state.TryReadNativeValue(key + 1, out var sequence) ||
                !state.TryReadNativeValue(key + 2, out var id) || !state.TryReadNativeValue(key + 3, out var girl) ||
                sequence != mail.NativeSequence || id != (uint)mail.NativeMailId || girl != (uint)mail.GirlSelector) return false;
            enabled = known == 2;
            return true;
        }
    }
}
