using System;

namespace LovePlus.Scenario
{
    /// <summary>Recovered shared received-ID bank Mail+4028 and normal private
    /// flags+4108. These are independent of stored inbox records and reply bits.</summary>
    public sealed class LovePlusLoverMailNotificationState
    {
        private const uint Base = 0x4c4d0800;
        internal const uint ContactWeekKey = 0x4c4d0e03;
        internal const uint ContactWeekdayKey = 0x4c4d0e05;
        private const uint ObservedFirstContactWeekResetKey = 0x4c4d0e1a;
        //The lower private word shares the delivery host's address range.
        private const uint PrivateFlags = 0x4c4d0408;
        private const uint PrivateKnown = Base + 110;
        private readonly ScenarioGameState state;
        public LovePlusLoverMailNotificationState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }

        internal void RequireCanInitializeNewSave()
        {
            for (uint offset = 0; offset <= 104; offset++) RequireAbsent(Base + offset);
            for (uint word = 0; word < 2; word++)
            { RequireAbsent(PrivateFlags + word); RequireAbsent(PrivateKnown + word); }
            for (uint word = 0; word < 36; word++) RequireAbsent(0x4c4d0c00 + word);
        }
        private void RequireAbsent(uint key)
        {
            if (state.TryReadNativeValue(key, out _))
                throw new InvalidOperationException("Mail notification owner or residual fields already exist.");
        }
        public void InitializeNewSave()
        {
            RequireCanInitializeNewSave();
            for (uint word = 0; word < 52; word++)
            {
                state.WriteNativeValue(Base + 1 + word, 0);
                state.WriteNativeValue(Base + 53 + word, uint.MaxValue);
            }
            state.WriteNativeValue(PrivateFlags, 0);state.WriteNativeValue(PrivateFlags + 1, 0);
            //Contact bits0..5 have their existing Communications owner.
            state.WriteNativeValue(PrivateKnown, 0xffffffc0);state.WriteNativeValue(PrivateKnown + 1, 0x7fffffff);
            //2791ec clears the complete per-girl received bank. Only genuine
            //new owners initialize it; partial legacy banks stay unknown.
            for (uint word = 0; word < 18; word++)
            { state.WriteNativeValue(0x4c4d0c00+word,0); state.WriteNativeValue(0x4c4d0c12+word,uint.MaxValue); }
            state.WriteNativeValue(Base, 1);
        }
        public static bool TryResolveGlobalBit(int mailId, out int bit)
        {
            //278300/8c0708: these audited families have first mapping word -1.
            if (mailId >= 216 && mailId <= 227 || mailId >= 243 && mailId <= 246) bit = mailId - 112;
            else if (mailId >= 362 && mailId <= 373) bit = mailId - 163;
            else if (mailId == 477 || mailId == 478 || mailId == 488 || mailId == 489) bit = mailId - 166;
            else if (mailId >= 545 && mailId <= 574 || mailId == 581) bit = mailId - 166;
            else if (mailId >= 1144 && mailId <= 1183 || mailId >= 1213 && mailId <= 1231 || mailId == 1424)
                bit = mailId - 166;
            else { bit = -1; return false; }
            return true;
        }
        public void ObserveComposeReceived(int mailId, int girl)
            => ObserveReceived(mailId,girl,true);

        internal void AdvanceContactWeek()
        {
            // 286150 shifts the current/previous three-girl masks by three.
            if (state.TryReadNativeValue(ContactWeekKey, out var weeks))
                state.WriteNativeValue(ContactWeekKey, (byte)(weeks << 3));
            else if (state.ReadNativeValue(ObservedFirstContactWeekResetKey) != 0)
                state.WriteNativeValue(ContactWeekKey, 0);
            else
                // Old ports did not always persist these bytes. Two actual
                // rollovers establish both relevant masks without guessing history.
                state.WriteNativeValue(ObservedFirstContactWeekResetKey, 1);
        }

        internal void ResetReceivedForDateChange(LovePlusFriendMailNativeCatalog catalog, byte changes, bool skip)
        {
            // 285de0-285e6c filters by the Skip mode bit only when Host+50 exists.
            foreach (var row in catalog.Conditions)
            {
                if (skip && (row.EligibilityMask & (1u << 23)) == 0) continue;
                var policy = row.Raw[4];
                var clear = policy switch
                {
                    0 or 5 => false,
                    1 => (changes & 32) != 0,
                    2 => (changes & 2) != 0,
                    3 => (changes & 16) != 0,
                    4 => (changes & 1) != 0,
                    _ => true
                };
                if (clear)
                    for (var girl = 0; girl < 3; girl++) ObserveReceived(row.NativeMailId, girl, false);
            }
        }

        public void ObserveReceived(int mailId, int girl, bool received)
        {
            var map=LovePlusMailRingtoneState.Catalog.globalBits;
            if(mailId<1||mailId>=map.Length||(uint)girl>=3)throw new ArgumentOutOfRangeException(nameof(mailId));
            if(map[mailId]<0)
            {
                var local=Array.IndexOf(LovePlusMailRingtoneState.Catalog.perGirlIds,mailId);
                if(local<0)throw new FormatException("Unknown per-girl received mail identity.");
                var key=0x4c4d0c00u+(uint)(girl*6+local/32);var localMask=1u<<(local%32);
                ObserveBit(key,key+18,localMask,received);
                return;
            }
            var bit=map[mailId];var word=(uint)(bit/32);var mask=1u<<(bit%32);
            ObserveBit(Base+1+word,Base+53+word,mask,received);
        }
        public bool TryReadReceived(int mailId, out bool received)
        {
            received = false;
            if (!TryResolveGlobalBit(mailId, out var bit)) return false;
            var word = (uint)(bit / 32);var mask = 1u << (bit % 32);
            if (!state.TryReadNativeValue(Base + 1 + word, out var value) ||
                (state.ReadNativeValue(Base + 53 + word) & mask) == 0) return false;
            received = (value & mask) != 0;
            return true;
        }

        public bool TryReadReceived(int mailId, int girl, out bool received)
        {
            received=false;
            var map=LovePlusMailRingtoneState.Catalog.globalBits;
            if (mailId<1 || mailId>=map.Length || (uint)girl>=3) throw new ArgumentOutOfRangeException();
            uint key,known,mask;
            if (map[mailId]<0)
            {
                var local=Array.IndexOf(LovePlusMailRingtoneState.Catalog.perGirlIds,mailId);
                if (local<0) throw new FormatException("Unknown per-girl mail identity.");
                key=0x4c4d0c00u+(uint)(girl*6+local/32);known=key+18;mask=1u<<(local%32);
            }
            else
            {
                var word=(uint)(map[mailId]/32);key=Base+1+word;known=Base+53+word;mask=1u<<(map[mailId]%32);
            }
            if (!state.TryReadNativeValue(key,out var value) || (state.ReadNativeValue(known)&mask)==0) return false;
            received=(value&mask)!=0;
            return true;
        }
        public void ObserveReceived(int mailId, bool received)
        {
            if (!TryResolveGlobalBit(mailId, out var bit)) throw new NotSupportedException("Unaudited notification ID " + mailId);
            var word = (uint)(bit / 32);var mask = 1u << (bit % 32);
            ObserveBit(Base + 1 + word, Base + 53 + word, mask, received);
        }
        public bool TryReadPrivateFlag(int bit, out bool enabled)
        {
            ValidatePrivateFlag(bit);var word = (uint)(bit / 32);var mask = 1u << (bit % 32);
            enabled = false;
            if (!state.TryReadNativeValue(PrivateFlags + word, out var value) ||
                (state.ReadNativeValue(PrivateKnown + word) & mask) == 0) return false;
            enabled = (value & mask) != 0;
            return true;
        }
        public void ObservePrivateFlag(int bit, bool enabled)
        {
            ValidatePrivateFlag(bit);var word = (uint)(bit / 32);var mask = 1u << (bit % 32);
            ObserveBit(PrivateFlags + word, PrivateKnown + word, mask, enabled);
        }
        private void ObserveBit(uint valueKey, uint knownKey, uint mask, bool enabled)
        {
            // A mask cannot attest to a missing value word. Only this actual
            // observation becomes known; preserve any existing raw sibling bits.
            var present = state.TryReadNativeValue(valueKey, out var value);
            var known = present ? state.ReadNativeValue(knownKey) : 0;
            state.WriteNativeValue(valueKey, enabled ? value | mask : value & ~mask);
            state.WriteNativeValue(knownKey, known | mask);
        }
        private static void ValidatePrivateFlag(int bit)
        {
            if (bit < 6 || bit >= 63) throw new ArgumentOutOfRangeException(nameof(bit));
        }
        //281aa0 after RTM outgoing2 commits its appointment. All these IDs use
        //the shared bank, so an invalid girl still clears them in the original.
        public void ClearAfterSuccessfulInvitation()
        {
            for (var id = 1144; id <= 1180; id++) ObserveReceived(id, false);
            for (var id = 1213; id <= 1231; id++) ObserveReceived(id, false);
            //The native1178 test is now always false: the first loop cleared it.
            //Consequently bit60 is preserved, including when it was unknown.
            for (var id = 1181; id <= 1183; id++) ObserveReceived(id, false);
            ObserveReceived(1424, false);
            ObservePrivateFlag(18, false);ObservePrivateFlag(61, false);ObservePrivateFlag(17, false);
        }
    }
}
