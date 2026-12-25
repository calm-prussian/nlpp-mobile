using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Lover branches of 27e744, 28748c, 280e9c, 2868ec and
    /// 2861c4. The caller owns 288120 timing, receipt, request selection and the
    /// surrounding transaction. Mail timestamps remain the real TimeSource.</summary>
    public sealed partial class LovePlusSkipMailEventSources
    {
        private const uint Base = 0x4c4d0e00;
        public static bool HasPersistedOwner(ScenarioGameState state) => state.ReadNativeValue(Base)==1;
        private readonly LovePlusSkipSession skip;
        private readonly Func<int, int, bool, LovePlusFriendMail> deliver;
        private readonly Func<int, int, int> select;
        private readonly Action<int, int> submitRequest;
        private readonly ScenarioGameState stateOverride;
        private readonly LovePlusLoverAppointmentState appointmentOverride;
        private readonly LovePlusProgressionState progressionOverride;
        private readonly List<LovePlusFriendMail> received = new List<LovePlusFriendMail>();
        private ScenarioGameState State => stateOverride ?? skip.State;
        private LovePlusProgressionState Progression => progressionOverride ?? skip.Progression;
        private LovePlusLoverModeState Lover => Progression.LoverMode;
        private LovePlusLoverAppearanceState Appearance => Lover.Appearance ??
            throw new NotSupportedException("Original Lover appearance owner is unavailable.");
        private int Girl => Lover.GirlId;
        private int Band => skip == null ? LovePlusLoverTelephoneRules.TimeBandForHour(realtimeClock.Hour) :
            skip.Plan.CurrentSlot < 4 ? skip.Plan.CurrentSlot + 2 : 6;
        private int Weekday => skip.Plan.Weekday;
        private int Rank => LovePlusFriendModeNativeRules.RelationshipRank(Lover.Friendship ??
            throw new NotSupportedException("Original Lover friendship is unavailable."));
        private LovePlusLoverMailNotificationState Flags => new LovePlusLoverMailNotificationState(State);

        /// <summary>Independent native owners which are not supplied by a
        /// portable Lover/Skip record. Null means unknown; false means observed
        /// absent. A host must not fabricate these from UI or current food.</summary>
        public sealed class AuxiliaryOwners
        {
            public Func<DateTime, int, bool?> calendar;
        }

        public LovePlusSkipMailEventSources(LovePlusSkipSession skip,
            Func<int, int, bool, LovePlusFriendMail> deliver,
            Func<int, int, int> select, Action<int, int> submitRequest,
            ScenarioGameState stateOverride = null, LovePlusProgressionState progressionOverride = null,
            LovePlusLoverAppointmentState appointmentOverride = null)
        {
            this.skip = skip ?? throw new ArgumentNullException(nameof(skip));
            this.deliver = deliver ?? throw new ArgumentNullException(nameof(deliver));
            this.select = select ?? throw new ArgumentNullException(nameof(select));
            this.submitRequest = submitRequest ?? throw new ArgumentNullException(nameof(submitRequest));
            this.stateOverride = stateOverride;
            this.appointmentOverride = appointmentOverride;
            this.progressionOverride = progressionOverride;
        }

        //2791ec initializes these Mail fields, not the transient MailHost.
        //No production constructor calls this when an older save is restored.
        public static void InitializeNewSave(ScenarioGameState state)
        {
            RequireCanInitializeNewSave(state);
            state.WriteNativeValue(Base + 1, 255); //4123 signed -1
            state.WriteNativeValue(Base + 2, 0);   //417c retry countdown
            state.WriteNativeValue(Base + 3, 0);   //425b current/previous week
            //4124 already belongs to LovePlusLoverMailDateEffects.
            for (uint girl = 0; girl < 3; girl++) state.WriteNativeValue(Base + 5 + girl, 7);
            for (uint index = 0; index < 18; index++) state.WriteNativeValue(Base + 8 + index, 0);
            state.WriteNativeValue(Base, 1);
        }

        internal static void RequireCanInitializeNewSave(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            for (uint offset=0;offset<27;offset++)
                if (state.TryReadNativeValue(Base+offset,out _))
                    throw new InvalidOperationException("Mail event state or residual fields already exist.");
        }

        //Explicit original imports/observations can establish individual fields.
        //Presence is checked per field; a marker cannot attest to missing words.
        public void ObserveMailByte(int nativeOffset, byte value)
        {
            if (nativeOffset == 0x4124)
            {
                new LovePlusLoverMailDateEffects(State).ObserveSpecialVisitCount(value);
                return;
            }
            State.WriteNativeValue(Key(nativeOffset), value);
        }
        public bool TryReadMailByte(int nativeOffset, out byte value)
        {
            if (nativeOffset == 0x4124) return new LovePlusLoverMailDateEffects(State).TryReadSpecialVisitCount(out value);
            value = 0;
            if (!State.TryReadNativeValue(Key(nativeOffset), out var raw)) return false;
            if (raw > 255) throw new FormatException("Invalid original Mail byte.");
            value = (byte)raw; return true;
        }
        //280190 only writes this on an actually stored707 contact message.
        public void RecordContactReceipt(int girl, byte weekday)
        {
            if ((uint)girl >= 3 || weekday > 6) throw new ArgumentOutOfRangeException();
            ObserveMailByte(0x4258 + girl, weekday);
        }
        private static uint Key(int offset)
        {
            if (offset == 0x4123) return Base + 1;
            if (offset == 0x417c) return Base + 2;
            if (offset == 0x425b) return Base + 3;
            if (offset >= 0x4258 && offset <= 0x425a) return Base + 5 + (uint)(offset - 0x4258);
            if (offset >= 0x425c && offset < 0x426e) return Base + 8 + (uint)(offset - 0x425c);
            throw new ArgumentOutOfRangeException(nameof(offset));
        }
        private byte Byte(int offset) => TryReadMailByte(offset, out var value) ? value :
            throw new NotSupportedException("Original Mail+" + offset.ToString("x") + " is unknown.");
        private bool Private(int bit) => Flags.TryReadPrivateFlag(bit, out var value) ? value :
            throw new NotSupportedException("Original Mail private flag " + bit + " is unknown.");
        private bool Bit(uint id) => State.ReadBitFlag(id) != 0;
        private int U8(uint id) => (int)State.ReadU8Flag(id);
        private void Clear(uint id) => State.WriteBitFlag(id, 0);

        //285b08: Skip wraps decrement by one even when hardware dates differ.
        //The caller separately performs the condition-record dedupe resets,
        //request-bank cleanup and private14/15 clearing in the same transaction.
        public void AdvanceMailDay(byte changes)
        {
            if ((changes & 4) != 0)
            {
                var cooldown = unchecked((sbyte)Byte(0x4123));
                var retry = Byte(0x417c);
                if (cooldown > 0) ObserveMailByte(0x4123, (byte)(cooldown - 1));
                if (retry != 0) ObserveMailByte(0x417c, (byte)(retry - 1));
            }
            if ((changes & 0x20) != 0) ObserveMailByte(0x425b, unchecked((byte)(Byte(0x425b) << 3)));
        }

        public IReadOnlyList<LovePlusFriendMail> Poll(DateTime now, byte changes, AuxiliaryOwners auxiliary)
        {
            if (!Lover.IsActive) throw new InvalidOperationException("Skip mail requires its active Lover owner.");
            if (auxiliary == null) throw new ArgumentNullException(nameof(auxiliary));
            received.Clear();
            //28748c precedes Skip's no-change return, and can clear 400021f.
            if (ProducePersonalityNotice()) State.WriteU8Flag(0x0400021f, 0);
            if (changes == 0) return received.ToArray();
            //2848ec active Lover+Skip returns before its RTM calendar notices.
            ProduceFixedNotices();
            ProduceFlagNotices();
            if ((changes & 8) == 0) return received.ToArray();
            if (Band == 5)
                for (var girl = 0; girl < 3; girl++)
                    if (Unlocked(girl)) Once(0x707, girl);
            var appointment = (appointmentOverride ?? skip.Appointments).Draft;
            if (appointment.IsActive) ProduceAppointmentReminder(appointment, auxiliary);
            ProduceRequest();
            if (Private(0x3a)) { submitRequest(15, Girl); Flags.ObservePrivateFlag(0x3a, false); }
            if (Private(0x3b)) { submitRequest(16, Girl); Flags.ObservePrivateFlag(0x3b, false); }
            ProduceRelationshipNotices(now);
            ProducePeriodicNotices();
            ProduceWeekdayNotices();
            if (Has(0x1f0, Girl) && !Has(0x1f2, Girl)) Send(0x1f2, Girl);
            else if (appointment.IsActive && Has(500, Girl) && ClothingChanged() && Send(0x1f5, Girl)) Set(500, Girl, false);
            if (appointment.IsActive && !Has(0x206, Girl))
            {
                //Skip HomeDataWork+60 ->49d85c aggregate+10 ->499c04+10:
                //the lifetime date-start total, independent of seasonal+4c.
                if (!new LovePlusLoverStatisticsState(State).TryReadRawDateStartCurrent(0, out var dates))
                    throw new NotSupportedException("Original lifetime date-start counter is unknown.");
                if (dates != 0) Send(0x206, Girl);
            }
            if (!Private(0x1b) && Rank > 2 && Send(0x210, Girl)) Flags.ObservePrivateFlag(0x1b, true);
            if (!Private(0x1c))
            {
                if (appointment.IsActive && Private(0x3d) && Send(0x214, Girl)) Flags.ObservePrivateFlag(0x1c, true);
            }
            else if (Byte(0x4124) > 9 && Send(0x217, Girl)) ObserveMailByte(0x4124, 0);
            var fashion = Lover.FashionRelationship;
            if (fashion?.flags_84?.Length != 20) throw new NotSupportedException("Original Lover relationship flags are unavailable.");
            if (fashion.flags_84[11] != 0 && (Appearance.cooldown_26d != 0 || Send(0x21a, Girl)))
            {
                if (Appearance.cooldown_26d == 0) Set(0x21d, Girl, true);
                fashion.flags_84[11] = 0;
            }
            if (Appearance.cooldown_26d >= 1 && Appearance.cooldown_26d < 16) Once(0x21d, Girl);
            if (fashion.flags_84[18] != 0 && (Appearance.cooldown_2b8 != 0 || Send(0x632, Girl))) fashion.flags_84[18] = 0;
            if (!Has(0x2a0, Girl))
            {
                if ((Appearance.flags_20c & 0x400) != 0 && Send(0x2a0, Girl)) ObserveMailByte(0x417c, 30);
            }
            else if (Byte(0x417c) == 0 && Send(Has(0x2a5, Girl) ? 0x2a1 : 0x2a0, Girl)) ObserveMailByte(0x417c, 30);
            if (appointment.IsActive && Rank >= 5 && (appointment.Spot == 0xca || appointment.Spot == 0x131))
            {
                var allowed = appointment.Spot == 0xca;
                if (!allowed)
                {
                    if (!appointment.Date.HasValue) throw new NotSupportedException("Original appointment clock is unknown.");
                    allowed = auxiliary.calendar?.Invoke(appointment.Date.Value, 0x81) ??
                        throw new NotSupportedException("Original calendar predicate81 is unavailable.");
                }
                if (allowed) Once(0x2a8, Girl);
            }
            if ((Appearance.flags_20c & 0x200) != 0) Once(0x654, Girl);
            return received.ToArray();
        }

        internal IReadOnlyList<LovePlusFriendMail> PollFixedNotices(byte changes)
        {
            received.Clear();
            // These 287cac calls depend on the shared received bank, not the
            // event producer's cooldown/retry bytes. Leave unknown IDs alone.
            if (changes != 0) ProduceFixedNotices(knownOnly: true);
            return received.ToArray();
        }

        private void ProduceFixedNotices(bool knownOnly = false)
        {
            void DeliverOnce(int id, int girl)
            {
                if (!knownOnly) Once(id, girl);
                else if (Flags.TryReadReceived(id, girl, out var seen) && !seen) Send(id, girl);
            }

            DeliverOnce(0x531, 0);
            DeliverOnce(0x532, Girl);
            DeliverOnce(0x545, Girl);
            DeliverOnce(0x563, Girl);
        }

        private bool Unlocked(int girl) => Bit(girl == 0 ? 0x94003179u : girl == 1 ? 0x8b0031c3u : 0x8100313fu);
        private bool ClothingChanged()
        {
            var a = Appearance;
            if (!a.clothing_260.HasValue || !a.clothing_261.HasValue || !a.clothing_262.HasValue ||
                !a.clothing_25d.HasValue || !a.clothing_25e.HasValue || !a.clothing_25f.HasValue)
                throw new NotSupportedException("Original clothing comparison triples are unknown.");
            return a.clothing_260 != a.clothing_25d || a.clothing_261 != a.clothing_25e || a.clothing_262 != a.clothing_25f;
        }
        private bool Send(int id, int girl, bool check = true)
        {
            var mail = deliver(id, girl, check);
            if (mail == null) return false;
            received.Add(mail); return true;
        }
        private bool Once(int id, int girl) => KnownHistory(id, girl) == false && Send(id, girl);

        private bool? KnownHistory(int id, int girl) => skip != null ? Has(id, girl) :
            Flags.TryReadReceived(id, girl, out var received) ? received : (bool?)null;

        private bool? KnownPrivate(int bit) => skip != null ? Private(bit) :
            Flags.TryReadPrivateFlag(bit, out var enabled) ? enabled : (bool?)null;

        //277be8/277cc0 share the catalog's native global/per-girl mapping.
        //An inbox search is insufficient: deleted records retain these bits.
        public bool Has(int id, int girl)
        {
            Resolve(id, girl, out var valueKey, out var knownKey, out var mask);
            if (!State.TryReadNativeValue(valueKey, out var value) ||
                !State.TryReadNativeValue(knownKey, out var known) || (known & mask) == 0)
                throw new NotSupportedException("Original received-mail flag is unknown: " + id + "/" + girl);
            return (value & mask) != 0;
        }
        public void Set(int id, int girl, bool enabled)
        {
            Resolve(id, girl, out var valueKey, out var knownKey, out var mask);
            var present = State.TryReadNativeValue(valueKey, out var value);
            var known = present ? State.ReadNativeValue(knownKey) : 0;
            State.WriteNativeValue(valueKey, enabled ? value | mask : value & ~mask);
            State.WriteNativeValue(knownKey, known | mask);
        }
        private static void Resolve(int id, int girl, out uint valueKey, out uint knownKey, out uint mask)
        {
            var catalog = LovePlusMailRingtoneState.Catalog;
            if (id < 1 || id >= catalog.globalBits.Length || (uint)girl >= 3) throw new ArgumentOutOfRangeException();
            var bit = catalog.globalBits[id];
            if (bit < 0)
            {
                bit = Array.IndexOf(catalog.perGirlIds, id);
                if (bit < 0) throw new FormatException("Missing original per-girl mail mapping.");
                valueKey = 0x4c4d0c00u + (uint)(girl * 6 + bit / 32); knownKey = valueKey + 18;
            }
            else { valueKey = 0x4c4d0801u + (uint)(bit / 32); knownKey = valueKey + 52; }
            mask = 1u << (bit % 32);
        }

        private bool ProducePersonalityNotice()
        {
            var request = U8(0x0400021f);
            if (request == 0) return false;
            var character = Lover.CharacterType ?? throw new NotSupportedException("Original personality is unknown.");
            if ((uint)character >= 4) throw new FormatException("Invalid original personality.");
            var type = character == 0 || character == 2 ? 1 : 2; //424784
            //424744/7ab830: last maximum in the three original preference bytes.
            var preferences = new byte[] { 0,80,40, 0,0,0, 80,40,0, 40,80,0,
                40,80,0, 0,40,80, 0,0,0, 40,0,80, 80,0,40, 40,0,80, 80,40,0, 0,0,0 };
            var index = Girl * 12 + character * 3;
            var choice = preferences[index] <= preferences[index + 1] ? 1 : 0;
            if (preferences[index + choice] <= preferences[index + 2]) choice = 2;
            var target = request - 2;
            if ((uint)target < 3 && Unlocked(target))
            {
                var first = target == 0 ? 0x01000037u : target == 1 ? 0x02000036u : 0x03000036u;
                if (!Bit(first) && Send(target * 7 + 0x611, Girl))
                { State.WriteBitFlag(first, 1); State.WriteBitFlag(first + 1, 1); return true; }
                if (target == 2)
                { if (type == 2 ? Send(0x61c, Girl) : Send(0x61d, Girl) || Send(0x61e, Girl)) return true; }
                else if (Send(target * 7 + (choice == 0 ? 0x60f : choice == 1 ? 0x60e : 0x610), Girl)) return true;
            }
            if (request == 1) return Send(type == 2 ? 0x608 : 0x609, Girl) || Send(0x60a, Girl);
            if (request == 2) return Send(type == 2 ? 0x60b : 0x60c, Girl) || Send(0x60d, Girl);
            if (request == 3 || request == 4) return Send((request == 3 ? 0x612 : 0x619) + (choice == 0 ? 1 : choice == 1 ? 0 : 2), Girl);
            return false;
        }

        private void ProduceFlagNotices()
        {
            if (skip != null || State.ReadNativeValue(LovePlusDownloadedSpotEventState.KnownKey) == 1 &&
                HasDownloadedReceiptSnapshot()) ProduceDownloadedNotices();
            FlagMail(0x04000102, U8(0x04000226) + 0x54e);
            FlagMail(0x04000103, U8(0x04000227) + 0x553);
            ProduceLocalFlagNotices();
        }

        private void ProduceDownloadedNotices()
        {
            //482084/482360 ->36168c keeps the immutable0x238 source at+544.
            //The same complete source already backs downloaded-event queries.
            //New players have its actual calloc zero source; old missing words
            //cannot establish either an event or an empty event list.
            var source = ReadDownloadedSource();
            {
                var stored = 0;
                foreach (var group in new[] { 0, 1, 2, 3, 4, 6 })
                {
                    uint seen = 0;
                    for (var slot = 0; slot < 3; slot++)
                    {
                        var status = source[0x21c + group * 3 + slot];
                        var offset = 0x425c + stored * 3 + slot;
                        if (Byte(offset) == status) continue;
                        ObserveMailByte(offset, status);
                        //ARM register-shift yields zero at32+, unlike C#'s
                        //masked shift count. Preserve malformed/raw source bits.
                        var statusBit = status < 32 ? 1u << status : 0u;
                        if ((seen & statusBit) != 0) continue;
                        seen |= statusBit;
                        if (status == 1) SendDownloaded(0x454,group);
                        else if (status > 1)
                        {
                            //4884a4 is a pure fixed location-slot mapping.
                            var fixedEvent = group == 0 && slot == 1 || group == 1 && slot == 2 || group == 2 && slot == 1;
                            if (!fixedEvent) SendDownloaded(status + 0x453,group);
                        }
                    }
                    stored++;
                }
            }
        }

        private void ProduceLocalFlagNotices()
        {
            foreach (var row in new[] { new uint[]{0x04000109,0x564}, new uint[]{0x0400010a,0x565},
                new uint[]{0x0400010b,0x56d}, new uint[]{0x0400010c,0x56e} }) FlagMail(row[0], (int)row[1]);
            if (Bit(0x0400010d)) Once(0x56f, Girl);
            if (Bit(0x0400010e)) Once(0x570, Girl);
            if (FlagMail(0x04000111, 0x579)) { Clear(0x0400010f); Clear(0x04000110); }
            if (FlagMail(0x0400010f, 0x577)) Clear(0x04000110);
            FlagMail(0x04000110, 0x578);
            FlagMail(0x0400011a, 0x5db); FlagMail(0x0400011b, 0x5dc); FlagMail(0x0400011c, 0x5dd);
            FlagMail(0x04000120, 0x5e7);
            if (Bit(0x04000122) && (skip != null || Lover.Appearance != null) &&
                ((Appearance.flags_20c & 0x20) == 0 || Send(0x62b, Girl))) Clear(0x04000122);
            for (var index = 0; index < 3; index++)
            {
                var flag = 0x04000397u + (uint)index;
                if (!Bit(flag)) continue;
                var count = U8(0x04000220u + (uint)index);
                var first = new[] { 0x68b, 0x68c, 0x68d }[index];
                var second = new[] { 0x694, 0x696, 0x692 }[index];
                var fallback = new[] { 0x688, 0x689, 0x68a }[index];
                var other = new[] { 0x693, 0x695, 0x691 }[index];
                if (count >= 3 && (Send(first, Girl) || Send(second, Girl))) State.WriteU8Flag(0x04000220u + (uint)index, 0);
                else if (!Send(fallback, Girl) && !Send(other, Girl)) continue;
                Clear(flag);
            }
        }
        private byte[] ReadDownloadedSource()
        {
            if (State.ReadNativeValue(LovePlusDownloadedSpotEventState.KnownKey) != 1)
                throw new NotSupportedException("Original immutable downloaded-event source is unknown.");
            var result = new byte[LovePlusDownloadedSpotEventState.SourceSize];
            for (uint index = 0; index < result.Length / 4; index++)
            {
                if (!State.TryReadNativeValue(LovePlusDownloadedSpotEventState.KnownKey + 1 + index, out var word))
                    throw new NotSupportedException("Original immutable downloaded-event source is incomplete.");
                for (var part = 0; part < 4; part++) result[index * 4 + part] = (byte)(word >> (part * 8));
            }
            return result;
        }
        private void SendDownloaded(int id,int group)
        {
            var mail=deliver(id,Girl,true);
            if(mail==null)return;
            mail.NativeDownloadedGroup=(byte)group; received.Add(mail);
        }
        private bool FlagMail(uint flag, int id)
        {
            if (!Bit(flag) || !Send(id, Girl)) return false;
            Clear(flag); return true;
        }

        private void ProduceRequest()
        {
            var cooldown = unchecked((sbyte)Byte(0x4123));
            if (cooldown > 0 || Rank >= 11) return;
            if (cooldown < 0) { ObserveMailByte(0x4123, 30); return; }
            ObserveMailByte(0x4123, (byte)(State.NextRandom(6) + 25));
            submitRequest(Math.Min(Rank + 19, 29), Girl);
        }
        private void ProduceRelationshipNotices(DateTime now)
        {
            if (!new LovePlusLoverMailFeelingClock(State).TryRead(out var sent))
            {
                if (skip != null) throw new NotSupportedException("Original Mail+18 send clock is unknown.");
                return;
            }
            var days = sent.Year > 2000 && sent > new DateTime(1900, 1, 1) ? (now.Date - sent.Date).Days : 0;
            var id = 0x19d;
            if (days <= 30 || Rank < 3)
            {
                Set(0x19d, Girl, false);
                if (!new LovePlusLoverStatisticsState(State).TryRead(160, 0, out var counter))
                {
                    if (skip != null) throw new NotSupportedException("Original Clock+b8 is unknown.");
                    return;
                }
                id = Rank < 3 || counter < 31 ? 0 : Rank < 5 ? 0x19e :
                    counter < 61 ? 0x19f : counter < 91 ? 0x1a0 : counter < 181 ? 0x1a1 : 0x1a2;
                if (id == 0) for (var reset = 0x19e; reset <= 0x1a2; reset++) Set(reset, Girl, false);
            }
            if (id != 0) Send(id, Girl);
        }

        private void ProducePeriodicNotices()
        {
            uint days;
            if (realtimeRelationshipDaysOverride.HasValue)
                days = realtimeRelationshipDaysOverride.Value;
            else if (!new LovePlusLoverStatisticsState(State).TryReadClockTotal(0x10, out days))
            {
                if (skip != null) throw new NotSupportedException("Original Clock+10 relationship total is unknown.");
                return;
            }
            var rank = Rank; var overrideRank = U8(0x0400081e) != 0;
            if (days % 14 == 7 && Band == 5) Send(0x65f, Girl);
            var id = 0;
            switch (days % 30)
            {
                case 1: if (KnownPrivate(0x1c) == true) id = 0x214; break;
                case 5:
                    if (rank >= 4 && KnownHistory(0x1ef, Girl) is bool seen) id = seen ? 0x1f8 : 0x1ef;
                    break;
                case 8: id = 0x1da; break;
                case 10:
                    if (rank >= 7 && KnownPrivate(0x23) == false)
                    {
                        //3e5a4c/3d1a8c callback+24, not NameCodeRecord.
                        var personality = Progression.FriendMode.MailCallbacks.PersonalityKind;
                        if (!personality.HasValue)
                        {
                            if (skip != null) throw new NotSupportedException("Original Player callback personality+24 is unknown.");
                            break;
                        }
                        var choice = personality.Value;
                        var first = KnownHistory(0x3dd, Girl);
                        var later = first == true ? true : first | KnownHistory(0x3de, Girl);
                        if (!later.HasValue) break;
                        id = later.Value ? choice < 2 ? 0x3df : choice < 4 ? 0x3e0 : 0 :
                            choice == 0 || choice == 2 ? 0x3dd : choice == 1 || choice == 3 ? 0x3de : 0;
                        if (id != 0 && Send(id, Girl))
                        {
                            Set(later.Value ? 0x3dd : 0x3df, Girl, false); Set(later.Value ? 0x3de : 0x3e0, Girl, false);
                            Flags.ObservePrivateFlag(0x23, true);
                        }
                        id = 0;
                    }
                    break;
                case 12: id = 0x202; break;
                case 13: if (rank >= 6 || overrideRank) id = 0x29c; break;
                case 15: if (Band == 5 && KnownHistory(0x29b, Girl) == false) id = PeriodicStoryMail(); break;
                case 16: if (KnownHistory(0x1fd, Girl) == true || KnownHistory(0x200, Girl) == true) id = 0x667; break;
                case 17: if (KnownHistory(0x1fd, Girl) == true || KnownHistory(0x200, Girl) == true) id = 0x66f; break;
                case 20: if (KnownHistory(0x206, Girl) == true) id = 0x20d; break;
                case 25: if (KnownPrivate(0x1b) == true) id = 0x210; break;
                case 28:
                    if ((rank >= 4 || overrideRank) && (skip != null || Lover.Appearance != null) &&
                        Appearance.hair_210 == new sbyte[] { 2, 0, 1 }[Girl] && Appearance.hair_212 != 0) id = 0x3f5;
                    break;
                case 29: if (rank >= 5 || overrideRank) id = 0x2a7; break;
            }
            if (id != 0) Send(id, Girl);
            if (days % 60 == 27 && rank > 4) Send(0x1ff, Girl);
        }
        private int PeriodicStoryMail()
        {
            var seen = KnownHistory(0x291, Girl);
            if (!seen.HasValue) return 0;
            if (!seen.Value) return 0x291;
            if (skip == null)
                for (var index = 1; index < 20; index++)
                    if (!KnownHistory(index < 10 ? 0x291 + index : 0x51d + index - 10, Girl).HasValue) return 0;
            var candidates = new List<int>();
            for (var index = 1; index < 20; index++)
            {
                var id = index < 10 ? 0x291 + index : 0x51d + index - 10;
                if (Has(id, Girl)) continue;
                var flag = index < 10 ? (Girl == 0 ? 0x940008adu : Girl == 1 ? 0x8b00089fu : 0x8100089fu) + (uint)index :
                    (Girl == 0 ? 0x9400156fu : Girl == 1 ? 0x8b00155eu : 0x81001560u) + (uint)index;
                if (Bit(flag)) Set(id, Girl, true); else candidates.Add(id);
            }
            return candidates.Count == 0 ? 0x29b : candidates[(int)State.NextRandom((uint)candidates.Count)];
        }

        private void ProduceWeekdayNotices()
        {
            if ((Weekday == 2 || Weekday == 4) && Band == 5) First(0x4dc, 0x4e6);
            if (Weekday == 3 && Band == 3) First(0x4e6, 0x4f0);
            if (Weekday == 0)
            {
                if (Band == 6)
                {
                    if (Has(0x51a, Girl)) { if (!First(0x4f0, 0x518)) Once(0x51b, Girl); }
                    else Send(0x51a, Girl);
                }
                if (Band == 3) First(0x533, 0x53d);
                if (Band == 3) First(0x546, 0x54e);
            }
            //2861c4 other-girl category102 uses actual saved contact weekday.
            for (var girl = 0; girl < 3; girl++)
            {
                if (girl == Girl || Byte(0x4258 + girl) != Weekday) continue;
                var recent = Byte(0x425b); var bit = 1 << girl;
                if ((recent & bit) == 0 && (recent & 1 << (girl + 3)) == 0 && select(girl, 102) != 0)
                    ObserveMailByte(0x425b, (byte)(Byte(0x425b) | bit));
            }
            //The remaining584 branch explicitly requires Host+50==0 (RTM).
        }
        private bool First(int first, int end)
        {
            for (var id = first; id < end; id++) if (Once(id, Girl)) return true;
            return false;
        }

        private void ProduceAppointmentReminder(LovePlusLoverAppointmentRecord appointment, AuxiliaryOwners auxiliary)
        {
            //283fc0 uses weekday6 for Skip, independently of the hardware date.
            if (Weekday != 6) return;
            if (!appointment.Date.HasValue) throw new NotSupportedException("Original Skip appointment clock is unknown.");
            var date = appointment.Date.Value;
            if ((appointment.Spot == 1 || appointment.Spot == 2 || appointment.Spot == 0xcc ||
                appointment.Spot == 0x12e || appointment.Spot == 0x12f || appointment.Spot == 0x191) &&
                date.Hour > 10 && date.Hour < 17 && Once(0x49a, Girl) && !Private(0x3c)) Flags.ObservePrivateFlag(0x3c, true);
            if (skip.Story.LoverCurrentDay?.HasClockOwner != true) throw new NotSupportedException("Original Clock+24 is unknown.");
            var weatherState = new ScenarioGameState();
            LovePlusSkipWeather.Apply(weatherState, date, unchecked(skip.Story.LoverCurrentDay.ElapsedDays + 1));
            var weather = weatherState.NativeWeather.weather;
            if (weather <= 2) Once(weather == 0 ? 0x49f : weather == 1 ? 0x49e : 0x49d, Girl);
            if (Band > 4 && !Private(0x12) && select(Girl, 19) != 0) Flags.ObservePrivateFlag(0x12, true);
        }
    }
}
