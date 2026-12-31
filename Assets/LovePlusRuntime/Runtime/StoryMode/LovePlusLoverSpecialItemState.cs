using System;

namespace LovePlus.Scenario
{
    /// <summary>4966bc/496480 persistent acquired/new banks, count and notification.
    /// Other special-content banks are separate; missing legacy state stays unknown.</summary>
    public sealed class LovePlusLoverSpecialItemState
    {
        public const uint AvailabilityKey = 0x4c490000;
        public const uint AcquiredKey = AvailabilityKey + 1;
        public const uint NewKey = AvailabilityKey + 9;
        public const uint CountKey = AvailabilityKey + 17;
        public const uint NotificationKey = AvailabilityKey + 18;
        public const uint EnabledAvailabilityKey = AvailabilityKey + 19;
        public const uint EnabledKey = AvailabilityKey + 20;
        public const uint FeatureUnlockKey = AvailabilityKey + 40;
        public const uint FashionUnlockKey = AvailabilityKey + 60;
        private readonly ScenarioGameState state;
        public LovePlusLoverSpecialItemState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public bool IsAvailable => state.ReadNativeValue(AvailabilityKey) == 1;
        public uint Count => ReadRequired(CountKey);
        public bool Notification => ReadRequired(NotificationKey) != 0;

        private uint ReadRequired(uint key)
        {
            if (!IsAvailable || !state.TryReadNativeValue(key, out var value))
                throw new NotSupportedException("Original special-item field is unavailable.");
            return value;
        }

        public void InitializeNewSave()
        {
            for (uint key = AvailabilityKey; key < EnabledKey + 8; key++)
                if (state.TryReadNativeValue(key, out _))
                    throw new InvalidOperationException("Special-item owner or partial records already exist.");
            for (uint i = 1; i <= 18; i++) state.WriteNativeValue(AvailabilityKey + i, 0);
            state.WriteNativeValue(AvailabilityKey, 1);
            InitializePortableEnabledBank();
        }

        //Third bank (+4c) is independent of acquired(+c) and new(+2c).
        //Earlier portable versions had no enable operation or this bank.
        public void InitializePortableEnabledBank()
        {
            if (state.ReadNativeValue(EnabledAvailabilityKey) == 1) return;
            for (uint key = EnabledAvailabilityKey; key < EnabledKey + 8; key++)
                if (state.TryReadNativeValue(key, out _))
                    throw new InvalidOperationException("Portable enabled-item bank contains partial records.");
            for (uint word = 0; word < 8; word++) state.WriteNativeValue(EnabledKey + word, 0);
            state.WriteNativeValue(EnabledAvailabilityKey, 1);
        }

        public bool TryEnabled(uint item, out bool enabled)
        {
            enabled = false;
            if (item == 0 || item > 191) return true;
            if (state.ReadNativeValue(EnabledAvailabilityKey) != 1) return false;
            var index = item - 1;
            if (!state.TryReadNativeValue(EnabledKey + index / 32, out var word)) return false;
            enabled = (word & (1u << (int)(index % 32))) != 0;
            return true;
        }

        //496590; eligibility is owned by the caller677d24, not acquisition.
        public void Enable(uint item)
        {
            if (item == 0 || item > 191) return;
            if (!TryEnabled(item, out _)) throw new NotSupportedException("Original enabled-item bank is unavailable.");
            var index = item - 1; var key = EnabledKey + index / 32;
            state.WriteNativeValue(key, state.ReadNativeValue(key) | (1u << (int)(index % 32)));
        }

        // AbilityView (4a2670 -> 677d24 -> 496590): scans all 191 special items,
        // enables any acquired item not yet in the enabled bank, applies native
        // unlock side-effects (0x04000698 flag / ringtone refresh / unlock banks),
        // and clears NEW/notification.
        public int[] EnablePendingNewItems(int girlId = -1)
        {
            if (!IsAvailable) return Array.Empty<int>();
            var hasPending = state.TryReadNativeValue(NotificationKey, out var notif) && notif != 0;
            if (!hasPending)
            {
                for (uint item = 1; item <= 191; item++)
                {
                    if (!TryOwns(item, out var owned) || !owned) continue;
                    if ((TryIsNew(item, out var isNew) && isNew) || !TryEnabled(item, out var enabled) || !enabled)
                    {
                        hasPending = true;
                        break;
                    }
                }
            }
            if (!hasPending) return Array.Empty<int>();
            InitializePortableEnabledBank();
            var newlyEnabled = new System.Collections.Generic.List<int>();
            for (uint item = 1; item <= 191; item++)
            {
                if (!TryOwns(item, out var owned) || !owned) continue;
                var wasEnabled = TryEnabled(item, out var enabled) && enabled;
                var wasNew = TryIsNew(item, out var isNew) && isNew;
                if (!wasEnabled)
                {
                    Enable(item);
                    ApplyNativeEnableSideEffects(item);
                    newlyEnabled.Add((int)item);
                }
                if (wasNew)
                {
                    var index = item - 1;
                    var newKey = NewKey + index / 32;
                    state.WriteNativeValue(newKey, state.ReadNativeValue(newKey) & ~(1u << (int)(index % 32)));
                }
            }
            if (newlyEnabled.Count > 0 && girlId is >= 0 and <= 2)
                new LovePlusMailRingtoneState(state).RefreshUnlocks(girlId);
            if (state.TryReadNativeValue(NotificationKey, out var currentNotif) && currentNotif != 0)
                state.WriteNativeValue(NotificationKey, 0);
            return newlyEnabled.ToArray();
        }

        private void ApplyNativeEnableSideEffects(uint item)
        {
            // 677d24 r3==3 items (156..163) set bit flag 0x04000698.
            if (item >= 156 && item <= 163)
                state.WriteBitFlag(0x04000698, 1);
            var index = item - 1;
            var wordKey = FeatureUnlockKey + index / 32;
            state.WriteNativeValue(wordKey, state.ReadNativeValue(wordKey) | (1u << (int)(index % 32)));
        }

        private static readonly (int Threshold, uint Item)[] FriendshipThresholds =
        {
            (1, 144), (100, 145), (250, 146), (750, 147), (1200, 148),
            (2500, 149), (3500, 150), (5000, 151), (7500, 152), (10000, 153),
            (13000, 154), (14500, 155), (16250, 156), (18250, 157), (20500, 158),
            (23000, 159), (25750, 160), (28750, 161), (32000, 162), (35500, 163),
            (39250, 164), (43250, 165), (47500, 166)
        };

        // Offline evaluation of native 4ad938..4addc4 / 4ae9d4 conditions whose counters
        // exist locally in Unity saves.
        public int[] SyncOfflineAchievements(int relationshipDays, int girlId = -1,
            LovePlusLoverItemInventory inventory = null, int photoCount = -1, int? friendship = null,
            int? walletBalance = null)
        {
            if (!IsAvailable) return Array.Empty<int>();
            var acquired = new System.Collections.Generic.List<int>();
            void Grant(uint item)
            {
                if (TryOwns(item, out var owned) && !owned)
                {
                    Acquire(item);
                    if (item == 145u) state.WriteBitFlag(0x04000693u, 1u); // FUN_004addc4: TwinBee+ NEW badge
                    else if (item == 147u) state.WriteBitFlag(0x04000694u, 1u); // FUN_004addc4: Kung-Fu NEW badge
                    acquired.Add((int)item);
                }
            }

            if (friendship.HasValue)
            {
                foreach (var pair in FriendshipThresholds)
                    if (friendship.Value >= pair.Threshold) Grant(pair.Item);
            }

            var miniRecords = new LovePlusLoverMiniGameRecords(state);
            if (miniRecords.IsAvailable)
            {
                foreach (var id in miniRecords.SyncSpecialItems(this))
                    acquired.Add(id);
            }

            if (LovePlusRenewalKissStatistics.TryReadTotal(state, out var kissTotal))
            {
                if (kissTotal >= 50) Grant(12);
                if (kissTotal >= 100) Grant(13);
                if (kissTotal >= 500) Grant(14);
                if (kissTotal >= 1000) Grant(15);
                if (kissTotal >= 5000) Grant(16);
                if (kissTotal >= 10000) Grant(17);
            }

            if (LovePlusFriendQuestState.ReadQuestPoints(state) >= 500) Grant(73);
            if (relationshipDays >= 1) Grant(167);
            var dayThresholds = new (int Days, uint Item)[]
            {
                (365, 74), (500, 75), (1000, 76), (2000, 77),
                (3000, 78), (5000, 79), (7500, 80), (10000, 81)
            };
            foreach (var pair in dayThresholds)
                if (relationshipDays >= pair.Days) Grant(pair.Item);

            if (photoCount >= 50) Grant(20);
            if (photoCount >= 100) Grant(21);
            if (photoCount >= 500) Grant(22);
            if (photoCount >= 1000) Grant(23);

            if (walletBalance.HasValue)
            {
                if (walletBalance.Value >= 1000) Grant(48);
                if (walletBalance.Value >= 5000) Grant(49);
                if (walletBalance.Value >= 10000) Grant(50);
            }

            if (inventory != null)
            {
                var received = 0;
                for (var i = 0; i < 60; i++) if (inventory.ReadDateAccessoryOwnership(i)) received++;
                if (received >= 10) Grant(46);
                var given = 0;
                for (var i = 0; i < 513; i++)
                    if (inventory.status[i] >= 6 && inventory.status[i] <= 12 &&
                        inventory.TryReadSecondaryOwned(i, out var wasGiven) && wasGiven) given++;
                if (given >= 50) Grant(47);
            }

            // FUN_004addc4: SpecialItem 56..58 = 20/50/80 recipes (51..55 are login-streak days).
            var foodCount = LovePlusFoodCollection.Read(state).Count;
            if (foodCount >= 20) Grant(56);
            if (foodCount >= 50) Grant(57);
            if (foodCount >= 80) Grant(58);

            var commCount = state.ReadU8Flag(0x0400081d);
            if (commCount >= 10) Grant(133);
            if (commCount >= 50) Grant(134);
            if (commCount >= 100) Grant(135);

            var atamiTrips = state.ReadU8Flag(0x04000886);
            if (atamiTrips >= 1) Grant(182);
            if (atamiTrips >= 2) Grant(183);
            var nikkoTrips = state.ReadU8Flag(0x04000887);
            if (nikkoTrips >= 1) Grant(184);
            if (nikkoTrips >= 2) Grant(185);
            var hakoneTrips = state.ReadU8Flag(0x04000888);
            if (hakoneTrips >= 1) Grant(186);
            if (hakoneTrips >= 2) Grant(187);

            if (girlId is >= 0 and <= 2)
            {
                uint youthPageFlag = girlId == 0 ? 0x94001e01u : girlId == 1 ? 0x8b001e0cu : 0x81001df5u;
                if (state.ReadBitFlag(youthPageFlag) != 0) Grant(1);
                uint firstLoveFlag = girlId == 0 ? 0x94003177u : girlId == 1 ? 0x8b0031c1u : 0x8100313du;
                if (state.ReadBitFlag(firstLoveFlag) != 0) Grant(140);
                if (CountGirlSeenEvents(state, girlId) >= 240) Grant(45);
            }

            return acquired.ToArray();
        }

        public static int CountGirlSeenEvents(ScenarioGameState state, int girlId)
        {
            if (state == null || girlId < 0 || girlId > 2) return 0;
            var ranges = girlId == 0
                ? new[] { (0x94000b4du, 0x94000b7fu), (0x94000f6au, 0x94000fceu), (0x940019d3u, 0x94001a69u) }
                : girlId == 1
                    ? new[] { (0x8b000b3du, 0x8b000b6fu), (0x8b000f59u, 0x8b000fbdu), (0x8b0019c2u, 0x8b001a58u) }
                    : new[] { (0x81000b3du, 0x81000b6fu), (0x81000f5bu, 0x81000fbfu), (0x810019c4u, 0x81001a5au) };
            var count = 0;
            foreach (var (start, end) in ranges)
                for (var key = start; key < end; key++)
                    if (state.ReadBitFlag(key) != 0) count++;
            return count;
        }

        public static string DescribeReward(int specialItemId)
        {
            if (specialItemId >= 1 && specialItemId <= 11) return $"特典 #{specialItemId:000}（朋友阶段服装／装饰）";
            if (specialItemId >= 12 && specialItemId <= 19) return $"特典 #{specialItemId:000}（亲密互动服装／铃声）";
            if (specialItemId >= 20 && specialItemId <= 23) return $"特典 #{specialItemId:000}（摄影配件／服装）";
            if (specialItemId >= 24 && specialItemId <= 26) return $"特典 #{specialItemId:000}（约会地点／梦境特典）";
            if (specialItemId >= 44 && specialItemId <= 59) return $"特典 #{specialItemId:000}（收集与料理特典）";
            if (specialItemId >= 60 && specialItemId <= 67) return $"特典 #{specialItemId:000}（小游戏特典）";
            if (specialItemId == 73) return "特典 #073（ToDo 积分 500 特典）";
            if (specialItemId >= 74 && specialItemId <= 81) return $"特典 #{specialItemId:000}（交往纪念日特典）";
            if (specialItemId >= 139 && specialItemId <= 143) return $"特典 #{specialItemId:000}（回忆与朋友篇特典）";
            if (specialItemId >= 144 && specialItemId <= 166) return $"特典 #{specialItemId:000}（亲密度与系统要素）";
            if (specialItemId >= 167 && specialItemId <= 191) return $"特典 #{specialItemId:000}（日常、旅行与浪漫特典）";
            return $"成就特典 #{specialItemId:000}";
        }

        //677bcc maps the191 shipped IDs1..191 to contiguous bit indices0..190.
        public bool TryOwns(uint item, out bool owned)
        {
            owned = false;
            if (item == 0 || item > 191) return true;
            if (!IsAvailable) return false;
            var index = item - 1;
            if (!state.TryReadNativeValue(AcquiredKey + index / 32, out var word)) return false;
            owned = (word & (1u << (int)(index % 32))) != 0;
            return true;
        }

        public bool TryIsNew(uint item, out bool isNew)
        {
            isNew = false;
            if (item == 0 || item > 191) return true;
            if (!IsAvailable) return false;
            var index = item - 1;
            if (!state.TryReadNativeValue(NewKey + index / 32, out var word)) return false;
            isNew = (word & (1u << (int)(index % 32))) != 0;
            return true;
        }

        //Call before mutating a gift/receipt in another owner. Already-owned
        //items are the original no-op and need no count or new-item history.
        public void RequireCanAcquire(uint item)
        {
            if (item == 0 || item > 191) return;
            if (!TryOwns(item, out var owned)) throw new NotSupportedException("Original special-item owner is unavailable.");
            if (owned) return;
            if (!TryIsNew(item, out _)) throw new NotSupportedException("Original special-item new bank is unavailable.");
            _ = Count;
        }

        public void Acquire(uint item)
        {
            if (item == 0 || item > 191) return;
            RequireCanAcquire(item);
            TryOwns(item, out var owned);
            if (owned) return;
            var index = item - 1; var mask = 1u << (int)(index % 32);
            var acquiredKey = AcquiredKey + index / 32; var newKey = NewKey + index / 32;
            state.WriteNativeValue(acquiredKey, state.ReadNativeValue(acquiredKey) | mask);
            state.WriteNativeValue(newKey, state.ReadNativeValue(newKey) | mask);
            state.WriteNativeValue(CountKey, unchecked(Count + 1));
            state.WriteNativeValue(NotificationKey, 1);
        }

        //Preflight4bbed0 against ownership after48fa8c. Bounds preserve partial
        //legacy inventory while preventing a failed check after inventory mutation.
        public bool PlanGiftUnlock(LovePlusLoverItemInventory inventory, uint gift)
        {
            if (TryOwns(47, out var owned) && owned) return false;
            var minimum = 0; var maximum = 0;
            for (var id = 0; id < 513; id++)
            {
                if (inventory.status[id] < 6 || inventory.status[id] > 12) continue;
                if (id == gift) { minimum++; maximum++; }
                else if (inventory.TryReadSecondaryOwned(id, out var given))
                { if (given) { minimum++; maximum++; } }
                else maximum++;
            }
            if (maximum < 50) return false;
            if (minimum < 50 || !IsAvailable)
                throw new NotSupportedException("Original fifty-gift unlock requires the saved special-item and gift-history owners.");
            RequireCanAcquire(47);
            return true;
        }
    }
}
