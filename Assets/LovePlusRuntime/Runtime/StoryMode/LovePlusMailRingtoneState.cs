using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario
{
    // Mail+40f8 unlocked, +4100 seen, +4126 category choices. 2791ec,
    // 277970/677bfc/72e82c, 6ce854/6d17c0 and 287004/287cec.
    public sealed class LovePlusMailRingtoneState
    {
        private const uint Base = 0x4c4d0b00;
        private const uint UnlockKnown = Base + 11, SeenKnown = Base + 13;
        private readonly ScenarioGameState state;
        [Serializable] public sealed class Reward { public int special, girl, tone; }
        [Serializable] public sealed class Contract
        {
            public string codeSha256;
            public int[] categories;
            public int[] globalBits;
            public int[] perGirlIds;
            public uint[] voiceBases;
            public Reward[] rewards;
        }
        private static Contract contract;
        public static Contract Catalog
        {
            get
            {
                if (contract != null) return contract;
                var source = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/UI/Mail/ringtones");
                if (source == null) throw new InvalidOperationException("Original ringtone catalog is missing.");
                var value = JsonUtility.FromJson<Contract>(source.text);
                if (value?.categories?.Length != 5 || value.voiceBases?.Length != 9 || value.rewards?.Length != 96)
                    throw new FormatException("Invalid ringtone catalog.");
                return contract = value;
            }
        }
        public LovePlusMailRingtoneState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public bool IsAvailable => state.ReadNativeValue(Base) == 1 || state.ReadNativeValue(Base) == 2;
        // Portable versions before1.2 had no ringtone setting. Migrate just this
        // absent feature using the actual constructor, preserving all mail/history.
        public bool EnsureInitialized()
        {
            var version = state.ReadNativeValue(Base);
            if (version == 2) return false;
            if (version == 1)
            {
                //Legacy complete words are known; missing words stay unknown.
                //Version2 requires explicit masks, so losing a future mask
                //cannot be mistaken for a pre-mask legacy save.
                for (uint word = 0; word < 2; word++)
                {
                    if (!state.TryReadNativeValue(UnlockKnown + word, out _))
                        state.WriteNativeValue(UnlockKnown + word, state.TryReadNativeValue(Base + 1 + word, out _) ? uint.MaxValue : 0);
                    if (!state.TryReadNativeValue(SeenKnown + word, out _))
                        state.WriteNativeValue(SeenKnown + word, state.TryReadNativeValue(Base + 3 + word, out _) ? uint.MaxValue : 0);
                }
                state.WriteNativeValue(Base, 2);
                return true;
            }
            for (uint offset = 0; offset < 15; offset++)
                if (state.TryReadNativeValue(Base + offset, out _)) return false;
            state.WriteNativeValue(Base + 1, 1); state.WriteNativeValue(Base + 2, 0);
            state.WriteNativeValue(Base + 3, 1); state.WriteNativeValue(Base + 4, 0);
            for (uint i = 0; i < 6; i++) state.WriteNativeValue(Base + 5 + i, 0);
            for (uint i = 0; i < 2; i++)
            { state.WriteNativeValue(UnlockKnown + i, uint.MaxValue); state.WriteNativeValue(SeenKnown + i, uint.MaxValue); }
            state.WriteNativeValue(Base, 2);
            return true;
        }
        public bool RefreshUnlocks(int girl)
        {
            if ((uint)girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            var changed = EnsureInitialized();
            if (!IsAvailable) return changed;
            var special = new LovePlusLoverSpecialItemState(state);
            foreach (var reward in Catalog.rewards)
            {
                if (reward.girl != girl && reward.girl != 3 ||
                    !special.TryEnabled((uint)reward.special, out var enabled) || !enabled) continue;
                changed |= ObserveBit(Base + 1, UnlockKnown, reward.tone);
            }
            return changed;
        }
        public bool TryIsUnlocked(int tone, out bool unlocked) => TryReadBit(Base + 1, UnlockKnown, tone, out unlocked);
        public bool IsUnlocked(int tone) => TryIsUnlocked(tone, out var unlocked) && unlocked;
        public bool TryIsNew(int tone, out bool isNew)
        {
            isNew = false;
            if (!TryIsUnlocked(tone, out var unlocked)) return false;
            if (!unlocked) return true;
            if (!TryReadBit(Base + 3, SeenKnown, tone, out var seen)) return false;
            isNew = !seen;
            return true;
        }
        public bool IsNew(int tone) => TryIsNew(tone, out var isNew) && isNew;
        public bool HasUnknownUnlocks
        {
            get { for (var tone = 0; tone < 33; tone++) if (!TryIsUnlocked(tone, out _)) return true; return false; }
        }
        private bool TryReadBit(uint values, uint knownBase, int tone, out bool enabled)
        {
            enabled = false;
            if (!IsAvailable || (uint)tone >= 33) return false;
            var word = (uint)(tone >> 5); var mask = 1u << (tone & 31);
            if (!state.TryReadNativeValue(values + word, out var value)) return false;
            // Pre-mask versions saved complete words. An explicit mask tracks
            // only bits established after a missing word was observed again.
            var known = state.ReadNativeValue(knownBase + word, state.ReadNativeValue(Base) == 1 ? uint.MaxValue : 0);
            if ((known & mask) == 0) return false;
            enabled = (value & mask) != 0;
            return true;
        }
        private bool ObserveBit(uint values, uint knownBase, int tone)
        {
            if (TryReadBit(values, knownBase, tone, out var enabled) && enabled) return false;
            var word = (uint)(tone >> 5); var mask = 1u << (tone & 31);
            var present = state.TryReadNativeValue(values + word, out var value);
            var known = present ? state.ReadNativeValue(knownBase + word, state.ReadNativeValue(Base) == 1 ? uint.MaxValue : 0) : 0;
            state.WriteNativeValue(values + word, value | mask);
            state.WriteNativeValue(knownBase + word, known | mask);
            return true;
        }
        public IReadOnlyList<int> Available()
        {
            var rows = new List<int>();
            for (var tone = 0; tone < 33; tone++) if (IsUnlocked(tone)) rows.Add(tone);
            return rows;
        }
        public int SelectedNativeCategory(int category)
        {
            if ((uint)category >= 6) throw new ArgumentOutOfRangeException(nameof(category));
            EnsureInitialized();
            if (!TryReadSelectedNativeCategory(category, out var tone))
                throw new NotSupportedException("The saved ringtone preference is unavailable.");
            return tone;
        }
        public bool TryReadSelectedNativeCategory(int category, out int tone)
        {
            if ((uint)category >= 6) throw new ArgumentOutOfRangeException(nameof(category));
            tone = -1;
            if (!IsAvailable || !state.TryReadNativeValue(Base + 5 + (uint)category, out var value) || value > 32) return false;
            tone = (int)value;
            return true;
        }
        public bool TryReadSelected(int category, out int tone)
        {
            if ((uint)category >= 5) throw new ArgumentOutOfRangeException(nameof(category));
            return TryReadSelectedNativeCategory(Catalog.categories[category], out tone);
        }
        public int Selected(int category)
        {
            if ((uint)category >= 5) throw new ArgumentOutOfRangeException(nameof(category));
            return SelectedNativeCategory(Catalog.categories[category]);
        }
        public void Select(int category, int tone)
        {
            if ((uint)category >= 5) throw new ArgumentOutOfRangeException(nameof(category));
            if (!TryIsUnlocked(tone, out var unlocked)) throw new NotSupportedException("The saved ringtone unlock record is unavailable.");
            if (!unlocked) throw new InvalidOperationException("This ringtone is not unlocked.");
            var nativeCategory = Catalog.categories[category];
            EnsureInitialized();
            state.WriteNativeValue(Base + 5 + (uint)nativeCategory, (uint)tone);
            MarkSeen(tone);
        }
        public void MarkSeen(int tone)
        {
            if ((uint)tone >= 33) return;
            if (!TryIsUnlocked(tone, out var unlocked)) throw new NotSupportedException("The saved ringtone unlock record is unavailable.");
            if (unlocked) { EnsureInitialized(); ObserveBit(Base + 3, SeenKnown, tone); }
        }
        public static uint Voice(int girl, int tone)
        {
            if ((uint)girl >= 3 || tone < 1 || tone > 32) return 0;
            var bank = tone <= 12 ? 0 : tone <= 22 ? 1 : 2;
            return Catalog.voiceBases[bank * 3 + girl] + (uint)(tone - (bank == 0 ? 1 : bank == 1 ? 13 : 23));
        }
        public static int NotificationCategory(int sender, int lover)
        {
            if (sender >= 0 && sender < 3) return sender == lover ? 1 : 2;
            if (sender == 4 || sender == 5) return 5;
            if (sender >= 6 && sender <= 27) return 4;
            if (sender == 32) return 3;
            if (sender >= 28 && sender <= 35 && sender != 32) return 2;
            return 0;
        }
        public const uint DefaultSound = 0x0100032a;
    }
}
