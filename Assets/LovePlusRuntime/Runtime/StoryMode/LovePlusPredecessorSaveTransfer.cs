using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Predecessor 3DS《NEW LovePlus》(CTR-P-ALPJ) save transfer &amp; Segment 01 (+0x34..+0x89)
    /// transfer history subrecord model, faithfully reproducing code.bin 0x22b468 (task 0x06
    /// NlppTransferSavedata), 0x228f18 (transfer writer), 0x49c6a8 (Segment 01 subrecord v4),
    /// 0x15f750 / 0x1610ac (FileSelect badge &amp; task 0x32 dispatch), and 0x5c04ac..0x5c0c64
    /// (7-page transfer bonus ceremony).
    /// </summary>
    public static class LovePlusPredecessorSaveTransfer
    {
        public const uint KnownKey = 0x4c710000u;
        public const uint HistoryMaskKey = KnownKey + 1u;
        public const uint SourceKindKey = KnownKey + 2u;
        private const uint DatePackedBaseKey = KnownKey + 0x10u;       // 4 slots (YYYYMMDD)
        private const uint TimePackedBaseKey = KnownKey + 0x14u;       // 4 slots (HHMMSS)
        private const uint FriendshipSampleBaseKey = KnownKey + 0x20u; // 4 slots (u32)

        public const int HistorySlotCount = 4;
        public const int NewLovePlusToNlppSlot = 3; // 0x228f18 -> 0x49c464(auStack_60, 3)
        public const uint NewLovePlusToNlppBit = 1u << NewLovePlusToNlppSlot; // 0x08

        // Core bit flags written by 0x228f18 & 0x5c0c64:
        public const uint TransferCompletedFlag = 0x04000680u;
        public const uint TransferBonusEligibleFlag = 0x04000681u;
        public const uint TransferCeremonyDoneFlag = 0x04000638u;
        public const uint TransferLatchFlag = 0x0400003bu;
        public const uint AtamiCarryOverFlag = 0x0400068du;

        // U8 values written by 0x228f18 for Atami travel carry-over tier (0..2):
        public const uint AtamiTierPrimaryU8 = 0x04000886u;
        public const uint AtamiTierSecondaryU8 = 0x04000892u;
        public const uint GiftMigrationGuardU8 = 0x0400081fu;

        // Transfer-exclusive & high-tier camera equipment (SharedStock Category 0):
        // 16, 17: special effect filters; 30, 31, 32: Lv.20/18/16 SD cards; 62, 63: 30/40-shot transfer SD cards.
        public static readonly int[] TransferCameraEquipmentItems = { 16, 17, 30, 31, 32, 62, 63 };

        // Special date tickets & welcome discount coupons granted on transfer (Category 4):
        // 27 (0x1b referenced at 0x228f18) + dining/cafe 30-day discount coupons 48, 49, 50.
        public static readonly int[] TransferCouponItems = { 27, 48, 49, 50 };

        public sealed class TransferRewardReport
        {
            public int BoostedDateSpots { get; internal set; }
            public int GrantedCameraItems { get; internal set; }
            public int GrantedCoupons { get; internal set; }
            public int GrantedSpecialItems { get; internal set; }
            public int AtamiCarryOverTier { get; internal set; }
            public IReadOnlyList<string> CeremonyPages { get; internal set; } = Array.Empty<string>();
        }

        /// <summary>
        /// True when the save carries predecessor transfer flags (0x04000680 / 0x04000681) or
        /// a populated Segment 01 transfer history mask (+0x38 low 4 bits).
        /// </summary>
        public static bool HasTransferBadge(ScenarioGameState state)
        {
            if (state == null) return false;
            if (state.ReadBitFlag(TransferCompletedFlag) != 0 || state.ReadBitFlag(TransferBonusEligibleFlag) != 0)
                return true;
            return state.ReadNativeValue(KnownKey) == 1u &&
                   (state.ReadNativeValue(HistoryMaskKey) & 0x0fu) != 0u;
        }

        public static uint ReadHistoryMask(ScenarioGameState state) =>
            state != null && state.ReadNativeValue(KnownKey) == 1u
                ? state.ReadNativeValue(HistoryMaskKey) & 0x0fu
                : 0u;

        public static uint ReadTransferredFriendshipSample(ScenarioGameState state, int historySlot = NewLovePlusToNlppSlot)
        {
            if (state == null || historySlot < 0 || historySlot >= HistorySlotCount) return 0u;
            return state.ReadNativeValue(KnownKey) == 1u
                ? state.ReadNativeValue(FriendshipSampleBaseKey + (uint)historySlot)
                : 0u;
        }

        public static bool TryReadTransferTimestamp(ScenarioGameState state, int historySlot, out DateTime timestamp)
        {
            timestamp = default;
            if (state == null || historySlot < 0 || historySlot >= HistorySlotCount) return false;
            if (state.ReadNativeValue(KnownKey) != 1u) return false;
            if ((state.ReadNativeValue(HistoryMaskKey) & (1u << historySlot)) == 0u) return false;
            var ymd = state.ReadNativeValue(DatePackedBaseKey + (uint)historySlot);
            var hms = state.ReadNativeValue(TimePackedBaseKey + (uint)historySlot);
            var year = (int)(ymd / 10000u);
            var month = (int)((ymd / 100u) % 100u);
            var day = (int)(ymd % 100u);
            if (year < 2000 || year > 2199 || month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
                return false;
            var hour = Math.Min(23, (int)(hms / 10000u));
            var minute = Math.Min(59, (int)((hms / 100u) % 100u));
            var second = Math.Min(59, (int)(hms % 100u));
            timestamp = new DateTime(year, month, day, hour, minute, second);
            return true;
        }

        /// <summary>
        /// Imports Segment 01 +0x34..+0x89 (0x56-byte version 4 subrecord serialized by 0x49c6a8).
        /// </summary>
        public static bool ImportSection01History(ReadOnlySpan<byte> section01, ScenarioGameState state)
        {
            if (state == null || section01.Length < 0x7d)
                return false;
            var subVersion = BinaryPrimitives.ReadUInt32LittleEndian(section01.Slice(0x34, 4));
            if (subVersion == 0u || subVersion > 4u)
                return false;

            var mask = BinaryPrimitives.ReadUInt32LittleEndian(section01.Slice(0x38, 4)) & 0x0fu;
            var sourceKind = section01[0x7c];
            state.WriteNativeValue(KnownKey, 1u);
            state.WriteNativeValue(HistoryMaskKey, mask);
            state.WriteNativeValue(SourceKindKey, sourceKind);

            for (var i = 0; i < HistorySlotCount; i++)
            {
                var rtcOffset = 0x3c + i * 12;
                var sampleOffset = 0x6c + i * 4;
                var sample = BinaryPrimitives.ReadUInt32LittleEndian(section01.Slice(sampleOffset, 4));
                state.WriteNativeValue(FriendshipSampleBaseKey + (uint)i, sample);

                var year = BinaryPrimitives.ReadUInt32LittleEndian(section01.Slice(rtcOffset, 4));
                var month = section01[rtcOffset + 4];
                var day = section01[rtcOffset + 5];
                var hour = section01[rtcOffset + 7];
                var minute = section01[rtcOffset + 8];
                var second = section01[rtcOffset + 9];
                if (year >= 2000 && year <= 2199 && month >= 1 && month <= 12 && day >= 1 && day <= 31)
                {
                    state.WriteNativeValue(DatePackedBaseKey + (uint)i, year * 10000u + (uint)month * 100u + day);
                    state.WriteNativeValue(TimePackedBaseKey + (uint)i, (uint)hour * 10000u + (uint)minute * 100u + second);
                }
                else
                {
                    state.WriteNativeValue(DatePackedBaseKey + (uint)i, 0u);
                    state.WriteNativeValue(TimePackedBaseKey + (uint)i, 0u);
                }
            }

            if (mask != 0u && state.ReadBitFlag(TransferCompletedFlag) == 0u)
                state.WriteBitFlag(TransferCompletedFlag, 1u);
            return mask != 0u;
        }

        public static void RecordTransferHistoryEntry(
            ScenarioGameState state,
            DateTime transferClock,
            uint friendshipSample,
            bool fromNewLovePlus3ds = true,
            int historySlot = NewLovePlusToNlppSlot)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (historySlot < 0 || historySlot >= HistorySlotCount)
                throw new ArgumentOutOfRangeException(nameof(historySlot));

            var existingMask = state.ReadNativeValue(KnownKey) == 1u
                ? state.ReadNativeValue(HistoryMaskKey) & 0x0fu
                : 0u;
            state.WriteNativeValue(KnownKey, 1u);
            state.WriteNativeValue(HistoryMaskKey, existingMask | (1u << historySlot));
            state.WriteNativeValue(SourceKindKey, fromNewLovePlus3ds ? 1u : 0u);
            state.WriteNativeValue(
                DatePackedBaseKey + (uint)historySlot,
                (uint)transferClock.Year * 10000u + (uint)transferClock.Month * 100u + (uint)transferClock.Day);
            state.WriteNativeValue(
                TimePackedBaseKey + (uint)historySlot,
                (uint)transferClock.Hour * 10000u + (uint)transferClock.Minute * 100u + (uint)transferClock.Second);
            state.WriteNativeValue(FriendshipSampleBaseKey + (uint)historySlot, friendshipSample);
        }

        /// <summary>
        /// Applies the authentic code.bin 0x228f18 + 0x5c0c64 predecessor save transfer mutations
        /// and bonus grants onto a target ScenarioGameState &amp; optional LovePlusLoverItemInventory.
        /// </summary>
        public static TransferRewardReport ApplyPredecessorTransferRewards(
            ScenarioGameState state,
            LovePlusLoverItemInventory inventory,
            DateTime transferClock,
            int girlId = -1,
            int relationshipDays = 0,
            uint friendshipSample = 0u,
            bool fromNewLovePlus3ds = true)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            // 1. Segment 01 +0x34..+0x89 transfer history slot 3 (0x49c464 / 0x49c668 / 0x49c698).
            RecordTransferHistoryEntry(state, transferClock, friendshipSample, fromNewLovePlus3ds, NewLovePlusToNlppSlot);

            // 2. Core bit flags & transient flag cleanup (0x228f18 lines 64-92 + 0x5c0c64 ceremony ack).
            state.WriteBitFlag(TransferCompletedFlag, 1u);
            state.WriteBitFlag(TransferBonusEligibleFlag, 1u);
            state.WriteBitFlag(TransferLatchFlag, 1u);
            state.WriteBitFlag(TransferCeremonyDoneFlag, 1u);
            state.WriteBitFlag(0x04000020u, 0u);
            state.WriteBitFlag(0x04000034u, 0u);
            state.WriteBitFlag(0x04000039u, 0u);
            state.WriteU8Flag(GiftMigrationGuardU8, 1);

            // 3. Atami travel carry-over tier calculation (0x228f18 lines 103-131).
            if (HasAnyFlag(state, 0x04000032u, 0x94000c2au, 0x8b000c19u, 0x81000c1bu))
                state.WriteBitFlag(AtamiCarryOverFlag, 1u);

            var atamiTier = 0;
            if (HasAnyFlag(state,
                0x94000c1du, 0x94000c1eu, 0x94000c1fu,
                0x8b000c0cu, 0x8b000c0du, 0x8b000c0eu,
                0x81000c0eu, 0x81000c0fu, 0x81000c10u))
            {
                atamiTier = HasAnyFlag(state, 0x94000ba5u, 0x8b000b95u, 0x81000b95u) ? 2 : 1;
            }
            state.WriteU8Flag(AtamiTierPrimaryU8, (byte)atamiTier);
            state.WriteU8Flag(AtamiTierSecondaryU8, (byte)atamiTier);

            // 4. Boost all unlocked date spots in Segment 14 to at least Lv.2 (internal level 1).
            var boostedSpots = BoostUnlockedDateSpotsToLevel2(state);

            // 5. Grant special date coupons / tickets (Category 4).
            var grantedCoupons = GrantTransferCoupons(state, transferClock);

            // 6. Grant Lv.16/18/20 & high-capacity transfer camera equipment (Category 0) + auto-equip best SD card.
            var grantedCameraItems = GrantTransferCameraEquipment(state, inventory, transferClock);

            // 7. Sync special-item achievements from carried-over relationship days & friendship.
            var grantedSpecialItems = 0;
            var specialItems = new LovePlusLoverSpecialItemState(state);
            if (!specialItems.IsAvailable)
            {
                try { specialItems.InitializeNewSave(); } catch { }
            }
            if (specialItems.IsAvailable)
            {
                var synced = specialItems.SyncOfflineAchievements(
                    relationshipDays,
                    girlId,
                    inventory,
                    photoCount: -1,
                    friendship: friendshipSample > 0 ? (int?)checked((int)Math.Min(int.MaxValue, friendshipSample)) : null);
                grantedSpecialItems = synced.Length;
            }

            return new TransferRewardReport
            {
                BoostedDateSpots = boostedSpots,
                GrantedCameraItems = grantedCameraItems,
                GrantedCoupons = grantedCoupons,
                GrantedSpecialItems = grantedSpecialItems,
                AtamiCarryOverTier = atamiTier,
                CeremonyPages = BuildCeremonyPages(boostedSpots, grantedCameraItems, grantedCoupons, atamiTier),
            };
        }

        /// <summary>
        /// Upgrades all currently unlocked date spots (bit 0 == 1) whose level is below Lv.2
        /// up to Lv.2 minimum experience, matching Segment 14's transfer callback in 0x228f18.
        /// </summary>
        public static int BoostUnlockedDateSpotsToLevel2(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var levels = LovePlusFriendSpotExperienceTable.Levels;
            var lv2MinExp = Array.IndexOf(levels, 1);
            if (lv2MinExp <= 0) return 0;

            var boosted = 0;
            var totalRecords = LovePlusFriendSpotHistoryTable.InitialRecords.Length;
            for (var index = 0; index < totalRecords; index++)
            {
                if (!LovePlusFriendSpotHistory.TryReadRecord(state, index, out var record))
                    continue;
                if ((record & 1u) == 0u)
                    continue; // Locked spot remains locked.
                var currentExp = (int)((record >> 8) & 0xffu);
                if (currentExp >= lv2MinExp && levels[currentExp] >= 1)
                    continue;
                var updated = (record & 0xff00ffu) | ((uint)lv2MinExp << 8) | (1u << 5);
                LovePlusFriendSpotHistory.WriteNativeRecord(state, index, updated);
                boosted++;
            }
            return boosted;
        }

        private static int GrantTransferCoupons(ScenarioGameState state, DateTime clock)
        {
            var coupons = new LovePlusLoverCouponInventory(state);
            if (!coupons.IsKnown)
            {
                try { LovePlusLoverCouponInventory.InitializeNewPlayer(state); }
                catch { return 0; }
            }
            var granted = 0;
            foreach (var couponId in TransferCouponItems)
            {
                if (couponId < 0 || couponId >= 71) continue;
                if (!coupons.IsOwned(couponId))
                {
                    coupons.Acquire(couponId, clock);
                    granted++;
                }
            }
            return granted;
        }

        private static int GrantTransferCameraEquipment(
            ScenarioGameState state,
            LovePlusLoverItemInventory inventory,
            DateTime clock)
        {
            var effectiveInventory = inventory ?? LovePlusLoverItemInventory.CreateNew();
            var stock = new LovePlusLoverSharedStock(state, effectiveInventory);
            if (!stock.IsKnown)
            {
                try { LovePlusLoverSharedStock.InitializeNewPlayer(state); }
                catch { return 0; }
            }
            var granted = 0;
            foreach (var itemId in TransferCameraEquipmentItems)
            {
                if (!stock.TryIsOwned(0, itemId, out var owned))
                    continue;
                if (!owned)
                {
                    stock.Acquire(0, itemId, clock);
                    granted++;
                }
            }

            var cameraWork = new LovePlusCameraWork(state);
            if (!cameraWork.IsKnown)
            {
                try { LovePlusCameraWork.InitializeNewPlayer(state); } catch { }
            }
            if (cameraWork.IsKnown)
            {
                try { cameraWork.BuildLoadout(stock); } catch { }
            }
            return granted;
        }

        private static bool HasAnyFlag(ScenarioGameState state, params uint[] flags)
        {
            foreach (var f in flags)
                if (state.ReadBitFlag(f) != 0u) return true;
            return false;
        }

        public static IReadOnlyList<string> BuildCeremonyPages(
            int boostedSpots,
            int grantedCameraItems,
            int grantedCoupons,
            int atamiTier)
        {
            // Mirrors the 7-page transfer bonus sequence at 0x7cd366 (0x1900 entries 1,2,3,4,6,8,10).
            return new[]
            {
                "【1/7】前作《NEW LovePlus》玩家资料、交往纪念日与事件履历已完成引继。",
                "【2/7】日历与女主好感亲密度记录已写入第 01 段继承履历（含选档引继标记）。",
                $"【3/7】已开放的约会地点熟练度特典已生效（共 {boostedSpots} 处地点直升 Lv.2）。",
                $"【4/7】热海旅行回忆状态已继承（引继阶位 Tier {atamiTier}）。",
                $"【5/7】已发放前作引继专属特别约会券与餐饮优待券（新增 {grantedCoupons} 张）。",
                $"【6/7】已解锁前作引继限定 Lv.16/18/20 相机配件与大容量存储卡（新增 {grantedCameraItems} 件）。",
                "【7/7】全部引继特典已保存至目标槽位，随时可从标题选档进入新生活。",
            };
        }
    }
}
