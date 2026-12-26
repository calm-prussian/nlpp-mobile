using System;

namespace LovePlus.Scenario
{
    internal static partial class LovePlusOriginal3dsSaveImporter
    {
        private const uint Section13ControlBaseKey = 0x334D1300u;
        private const uint Section20RawBaseKey = 0x33540000u;
        private const uint Section21TailBaseKey = 0x4c480200u;

        // 003d9928: Section 13 (0x43 bytes, version 1):
        // +0x04 subrecord 1 (ver 1): +0x08/+0x0c/+0x10 u32 wallpaper IDs (0..2 standard, 3..202 SD album index+3, 0xffff none).
        // +0x1c subrecord 2 (ver 1): +0x20..0x22 3 bytes + +0x23/+0x27/+0x2b/+0x2f four u32 main-menu control masks.
        private static void ImportSection13(ReadOnlySpan<byte> sec13, ScenarioGameState state)
        {
            if (sec13.Length < 0x33 || U32(sec13, 0) != 1u) return;
            if (U32(sec13, 0x04) == 1u)
            {
                state.WriteNativeValue(Section13ControlBaseKey + 1u, U32(sec13, 0x08));
                state.WriteNativeValue(Section13ControlBaseKey + 2u, U32(sec13, 0x0c));
                state.WriteNativeValue(Section13ControlBaseKey + 3u, U32(sec13, 0x10));
            }
            if (U32(sec13, 0x1c) == 1u)
            {
                uint packedBytes = (uint)(sec13[0x20] | (sec13[0x21] << 8) | (sec13[0x22] << 16));
                state.WriteNativeValue(Section13ControlBaseKey + 4u, packedBytes);
                state.WriteNativeValue(Section13ControlBaseKey + 5u, U32(sec13, 0x23));
                state.WriteNativeValue(Section13ControlBaseKey + 6u, U32(sec13, 0x27));
                state.WriteNativeValue(Section13ControlBaseKey + 7u, U32(sec13, 0x2b));
                state.WriteNativeValue(Section13ControlBaseKey + 8u, U32(sec13, 0x2f));
                state.WriteNativeValue(Section13ControlBaseKey, 1u);
            }
        }

        internal static uint ResolveSection13WallpaperSelection(LovePlusOriginal3dsArchive archive, int slot)
        {
            if (archive == null || !archive.HasSection(slot, 13)) return 0xffffu;
            var sec13 = archive.Section(slot, 13).Span;
            if (sec13.Length < 0x14 || U32(sec13, 0) != 1u || U32(sec13, 0x04) != 1u) return 0xffffu;
            // 006d14a4 / 002be74c: +0x10 is primary screen wallpaper, +0x0c is secondary screen wallpaper.
            var primary = U32(sec13, 0x10);
            if (primary <= 0xcau) return primary;
            var secondary = U32(sec13, 0x0c);
            return secondary <= 0xcau ? secondary : 0xffffu;
        }

        private static void ImportCameraEquipment(ReadOnlySpan<byte> player, ScenarioGameState state)
        {
            if (player.Length < 0x319 || U32(player, 0x2fc) != 1u) return;
            new LovePlusCameraWork(state).RestoreImportedNative(player.Slice(0x2fc, 0x3c));
        }

        // 003e6374: Player+0x30 (Section 03 +0x16c, 0xe1 bytes, version 3) kiss, contact, and script date history.
        private static void ImportPlayerKissAndContact(ReadOnlySpan<byte> player, ScenarioGameState state)
        {
            const int baseOff = 0x16c;
            if (player.Length < baseOff + 0xe1 || U32(player, baseOff) != 3u) return;
            LovePlusKissSessionCounters.RestoreImported(state,
                total: U16(player, baseOff + 0x1a),
                pending: U16(player, baseOff + 0x7a));
            LovePlusRenewalKissStatistics.RestoreImported(state,
                total: U16(player, baseOff + 0x1c),
                chains: U16(player, baseOff + 0x20),
                bonuses: U16(player, baseOff + 0x22));
            state.WriteNativeValue(0x4c510001u, 1u);
            state.WriteNativeValue(0x4c510002u, U16(player, baseOff + 0x1e));
            LovePlusKissDontCount.RestoreImported(state, U16(player, baseOff + 0x24));
            LovePlusCallingNameKissCounters.RestoreImported(state,
                areaFive: U16(player, baseOff + 0x26),
                situationFour: U16(player, baseOff + 0x28));
            var contactDays = U16(player, baseOff + 0x2c);
            var refrainDays = U16(player, baseOff + 0x2e);
            var refrainMarker = U16(player, baseOff + 0x30);
            var contactOccurred = U16(player, baseOff + 0x38);
            var contactKind = U32(player, baseOff + 0x3a);
            LovePlusLegacyKissPlayerState.RestoreImported(state,
                field34: contactDays,
                field40: contactOccurred,
                field44: contactKind,
                field36: refrainDays,
                field38: refrainMarker);
            new LovePlusLoverStatisticsState(state).RestoreImportedContactState(
                contactDays: contactDays,
                contactOccurred: contactOccurred,
                contactKind: contactKind,
                spotCounts: player.Slice(baseOff + 0x7c, 87));
            var clocks = new LovePlusLoverDateStageRules.Clock[5];
            for (var i = 0; i < 5; i++)
            {
                var p = baseOff + 0x3e + i * 12;
                var y = U32(player, p);
                if (y != 0)
                {
                    clocks[i] = new LovePlusLoverDateStageRules.Clock
                    {
                        year = y, month = player[p + 4], day = player[p + 5], weekday = player[p + 6],
                        hour = player[p + 7], minute = player[p + 8], second = player[p + 9],
                        millisecond = U16(player, p + 10)
                    };
                }
            }
            new LovePlusLoverScriptDateHistory(state).RestoreImported(clocks);
        }

        private static void ImportLoverStatistics(ReadOnlySpan<byte> statistics, ScenarioGameState state)
        {
            if (statistics.Length < 0x4d || U32(statistics, 0) != 2u) return;
            new LovePlusLoverStatisticsState(state).RestoreImportedSection06(
                clockTotal: U32(statistics, 0x04),
                consecutiveDays: U32(statistics, 0x10),
                maxAbsentDays: U16(statistics, 0x14),
                maxConsecutiveDays: U16(statistics, 0x36),
                cooldown: statistics[0x38],
                loginCount: U32(statistics, 0x39),
                loginClock: Clock(statistics, 0x3d),
                clock7c: U32(statistics, 0x1a),
                clock90: U32(statistics, 0x1e),
                clockA4: U32(statistics, 0x22),
                clockB8: U32(statistics, 0x26),
                clockCc: U32(statistics, 0x2a),
                clockE0: U32(statistics, 0x2e),
                clockF4: U32(statistics, 0x32));
        }

        // 0049c2a0: Section 23 minigame records (version 1; kind 0 @ +0x04, kind 1 @ +0x84, kind 2 @ +0xe8).
        private static void ImportMinigames(ReadOnlySpan<byte> sec23, ScenarioGameState state)
        {
            if (sec23.Length < 0x14c || U32(sec23, 0) != 1u) return;
            new LovePlusLoverStatisticsState(state).RestoreImportedMiniGameCounts(
                kind0: U32(sec23, 0x004),
                kind1: U32(sec23, 0x084),
                kind2: U32(sec23, 0x0e8));
            new LovePlusLoverMiniGameRecords(state).RestoreImportedSection23(sec23);
        }

        private static void ImportSharedStockAndPledges(ReadOnlySpan<byte> items,
            LovePlusLoverItemInventory inventory, ScenarioGameState state)
        {
            if (items.Length < 0x13ab || U16(items, 0) != 5u) return;
            const int owned = 2, fresh = 0xa6, dates = 0x107;
            var stock = new LovePlusLoverSharedStock(state, inventory);
            // Category 0: 64 camera equipment items (indices 0..63).
            for (var i = 0; i < 64; i++)
                stock.RestoreImportedRecord(0, i, PackItemRecord(items, owned, fresh, dates, i, i, i));
            // Category 1: 36 media items (indices 64..99).
            for (var i = 0; i < 36; i++)
                stock.RestoreImportedRecord(1, i, PackItemRecord(items, owned, fresh, dates, 64 + i, 64 + i, 64 + i));
            // Category 2: 30 event tickets (indices 100..129, secondary dates 130..159).
            for (var i = 0; i < 30; i++)
            {
                stock.RestoreImportedRecord(2, i, PackItemRecord(items, owned, fresh, dates, 100 + i, 100 + i, 100 + i));
                var secondary = items.Slice(dates + (130 + i) * 3, 3);
                var raw = (uint)(secondary[0] | (secondary[1] << 8) | (secondary[2] << 16));
                stock.RestoreImportedEventSecondaryDate(i, raw);
            }
            // Category 5: 20 pledges (owned bits 261..280, last pledge i16 at +0x13a9).
            uint pledgeMask = 0;
            for (var i = 0; i < 20; i++)
                if (Bit(items, owned, 261 + i)) pledgeMask |= 1u << i;
            var lastPledge = I16(items, 0x13a9);
            new LovePlusLoverPledgeState(state).RestoreImported(pledgeMask, lastPledge);

            // Selected indices (+0x13a1: four i16 selection slots for gift/inventory categories).
            if (inventory != null)
            {
                inventory.selected2 = SanitizeSelection(I16(items, 0x13a1));
                inventory.selected3 = SanitizeSelection(I16(items, 0x13a3));
                inventory.selected5 = SanitizeSelection(I16(items, 0x13a5));
                inventory.selected7 = SanitizeSelection(I16(items, 0x13a7));
            }
        }

        private static uint PackItemRecord(ReadOnlySpan<byte> items, int ownedOffset, int freshOffset, int datesOffset,
            int ownedBit, int freshBit, int dateIndex)
        {
            var d = items.Slice(datesOffset + dateIndex * 3, 3);
            var value = (uint)(d[0] | (d[1] << 8) | (d[2] << 16));
            if (Bit(items, ownedOffset, ownedBit)) value |= 0x01000000u;
            if (Bit(items, freshOffset, freshBit)) value |= 0x02000000u;
            return value;
        }

        private static int SanitizeSelection(short raw) => raw < -1 || raw >= 513 ? -1 : raw;

        private static void ImportLoverRecordDetails(ReadOnlySpan<byte> row, ScenarioGameState state,
            LovePlusLoverModeSnapshot target)
        {
            if (row.Length < 0x38a || U32(row, 0) != 1u || target == null) return;

            // 0x030..0x096: CounterBlock (00269ce0 / 00269b0c: u32 ver 4 [or 3 without elapsed],
            // u16 +0c, u16 skinshipTotal +0e, u16 +10, 87B counters [<=250], u16 elapsed [<=65530]).
            var counterVer = U32(row, 0x30);
            if (counterVer == 4u || counterVer == 3u)
            {
                LovePlusLoverActivityStatistics.RestoreImportedSkinshipTotal(state, U16(row, 0x36));
                var counters = row.Slice(0x3a, LovePlusLoverModeState.CounterCount).ToArray();
                for (var i = 0; i < counters.Length; i++)
                    if (counters[i] > 250) counters[i] = 250;
                target.counters = counters;
                target.elapsed_counter = counterVer == 4u ? Math.Min(65530, (int)U16(row, 0x91)) : 0;
            }

            // 0x09b..0x0a4: FashionRelationship (0026c558: unsigned u8 value_70 [0..255],
            // unsigned u8 growth_value_7c [0..32], 20 packed flag bits).
            if (HasNonZeroByte(row.Slice(0x9b, 10)))
            {
                var fashion = target.fashion_relationship ?? LovePlusLoverFashionRelationship.CreateNew();
                fashion.value_70 = row[0x9b];
                fashion.previous_72 = fashion.value_70;
                fashion.growth_value_7c = row[0x9c];
                fashion.growth_previous_7e = fashion.growth_value_7c;
                fashion.flags_84 ??= new sbyte[20];
                for (var i = 0; i < 20; i++) fashion.flags_84[i] = Bit(row, 0x9d, i) ? (sbyte)1 : (sbyte)0;
                target.fashion_relationship = fashion;
            }

            // 0x0a5..0x35c (0x2b8 bytes): Appearance (FUN_00425bd0 exact layout).
            var appBytes = row.Slice(0x0a5, 0x2b8);
            if (HasNonZeroByte(appBytes))
                target.appearance = ReadLoverAppearance(appBytes);

            // 0x385..0x389: DailyRelationship (steady_42c, high_438, last_level_440).
            if (HasNonZeroByte(row.Slice(0x385, 5)))
            {
                var daily = target.daily_relationship ?? LovePlusLoverRelationshipDaily.CreateNew();
                daily.steady_42c = (short)Math.Max(0, Math.Min(255, (int)I16(row, 0x385)));
                daily.high_438 = (short)Math.Max(0, Math.Min(255, (int)I16(row, 0x387)));
                daily.last_level_440 = Math.Max(0, Math.Min(4, (int)unchecked((sbyte)row[0x389])));
                target.daily_relationship = daily;
            }
        }

        private static LovePlusLoverAppearanceState ReadLoverAppearance(ReadOnlySpan<byte> bytes)
        {
            var app = LovePlusLoverAppearanceState.CreateNew();
            var p = 0;
            app.casual_descriptor_0c = ReadFashion(bytes.Slice(p, 0x39)); p += 0x39;
            app.date_descriptor_48 = ReadFashion(bytes.Slice(p, 0x39)); p += 0x39;
            for (var i = 0; i < 40; i++)
            {
                app.clothing_history_84[i] = (uint)(bytes[p] | (bytes[p + 1] << 8) | (bytes[p + 2] << 16));
                p += 3;
            }
            for (var i = 0; i < 40; i++)
            {
                app.clothing_history_124[i] = (uint)(bytes[p] | (bytes[p + 1] << 8) | (bytes[p + 2] << 16));
                p += 3;
            }
            p += 42; // 3 x 7 u16 internal fashion table (+0x1c4).
            p += 4;  // +0x1f0 header word before 6-word clothing_owned_1f4.
            for (var i = 0; i < 6; i++) { app.clothing_owned_1f4[i] = U32(bytes, p); p += 4; }
            app.flags_20c = U32(bytes, p); p += 4;
            app.hair_210 = unchecked((sbyte)bytes[p++]);
            app.hair_211 = unchecked((sbyte)bytes[p++]);
            app.hair_212 = unchecked((sbyte)bytes[p++]);
            app.hair_213 = unchecked((sbyte)bytes[p++]);
            app.hair_214 = bytes[p++];
            for (var i = 0; i < 72; i++) app.hair_preferences_215[i] = unchecked((sbyte)bytes[p++]);
            app.clothing_25d = bytes[p++];
            app.clothing_25e = bytes[p++];
            app.clothing_25f = bytes[p++];
            app.clothing_260 = bytes[p++];
            app.clothing_261 = bytes[p++];
            app.clothing_262 = bytes[p++];
            app.style_263 = unchecked((sbyte)bytes[p++]);
            app.style_score_265 = bytes[p++];
            app.style_score_266 = bytes[p++];
            app.style_score_267 = bytes[p++];
            app.nightwear_palette_268 = bytes[p++];
            app.swimsuit_palette_269 = bytes[p++];
            app.leg_kind_26a = bytes[p++];
            app.suntan_26b = unchecked((sbyte)bytes[p++]);
            app.progress_26c = bytes[p++];
            app.cooldown_26d = unchecked((sbyte)bytes[p++]);
            app.preference_264 = unchecked((sbyte)bytes[p++]);
            for (var i = 0; i < 10; i++) { app.accessory_requested_26e[i] = I16(bytes, p); p += 2; }
            for (var i = 0; i < 10; i++) { app.accessory_banned_282[i] = I16(bytes, p); p += 2; }
            for (var i = 0; i < 4; i++) { app.clothing_seen_298[i] = U32(bytes, p); p += 4; }
            p += 10; // +0x2a8..0x2b1 internal 5+5 bytes.
            app.exposure_2b2 = bytes[p++];
            app.exposure_2b3 = bytes[p++];
            app.remaining_2b4 = bytes[p++];
            app.cooldown_2b5 = bytes[p++];
            app.clothing_kind_2b6 = bytes[p++];
            app.clothing_kind_2b7 = bytes[p++];
            app.cooldown_2b8 = unchecked((sbyte)bytes[p++]);
            for (var i = 0; i < 2; i++) { app.clothing_unlock_2bc[i] = U32(bytes, p); p += 4; }
            for (var i = 0; i < 8; i++) { app.accessory_special_2c4[i] = U32(bytes, p); p += 4; }
            app.cached_clothing_304 = I16(bytes, p); p += 2;
            p += 2; // +0x306 reserved halfword.
            app.nightwear_body_308 = I16(bytes, p); p += 2;
            app.nightwear_body_variant_30a = bytes[p++];
            app.nightwear_leg_30c = I16(bytes, p); p += 2;
            app.nightwear_leg_variant_30e = bytes[p++];
            app.gift_clothing_310 = I16(bytes, p); p += 2;
            app.gift_clothing_variant_312 = bytes[p++];
            app.gift_clothing_secondary_314 = I16(bytes, p); p += 2;
            app.gift_clothing_secondary_variant_316 = bytes[p++];
            app.gift_clothing_cooldown_318 = bytes[p++];
            app.gift_clothing_secondary_cooldown_319 = bytes[p++];
            app.cooldown_31a = bytes[p++];
            app.cooldown_31b = bytes[p++];
            app.hair_request_31e = bytes[p++];
            app.color_request_31f = bytes[p++];
            app.type_request_320 = bytes[p++];
            app.elapsed_31c = unchecked((sbyte)bytes[p++]);
            app.cooldown_31d = bytes[p++];
            app.special_clothing_322 = I16(bytes, p); p += 2;
            app.special_clothing_variant_324 = bytes[p++];
            app.display_accessory_seen_32c = U32(bytes, p); p += 4;
            app.display_accessory_330 = I16(bytes, p); p += 2;
            app.previous_display_accessory_332 = I16(bytes, p);
            return app;
        }

        private static void ImportLoverSchedulePlans(ReadOnlySpan<byte> currentPlan, ReadOnlySpan<byte> previousPlan,
            LovePlusStoryModeSnapshot story, ScenarioGameState state)
        {
            var day = story?.lover_current_day;
            if (day == null) return;
            if (currentPlan.Length >= 0x1dc && U32(currentPlan, 0) == 1u && HasNonZeroByte(currentPlan.Slice(4, 0x1d8)))
            {
                day.plan ??= LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot();
                day.grades ??= new byte[] { 5, 5, 5, 5 };
                day.categories ??= new byte[4];
                var valid = true;
                var slots = new LovePlusLoverSchedulePlanSlotSnapshot[4];
                for (var i = 0; i < 4; i++)
                {
                    var actionOffset = 0x10 + i * 0x37;
                    var eventOffset = 0xec + i * 0x3b;
                    var category = currentPlan[actionOffset + 4];
                    var actionHasRecord = U32(currentPlan, actionOffset) == 1u || category != 0;
                    // 002008d0: grade is at action+0x09 (RAM +0x12), action_lock at action+0x0a (RAM +0x13);
                    // +0x1d8+i (RAM plan+0x18+i) is the separate external_lock byte.
                    var grade = actionHasRecord ? currentPlan[actionOffset + 9] : (byte)5;
                    if (grade > 5) { valid = false; break; }
                    var actionLock = actionHasRecord ? currentPlan[actionOffset + 10] : (byte)0;
                    var externalLock = currentPlan[0x1d8 + i];
                    var variant = U16(currentPlan, actionOffset + 5);
                    var extra = U16(currentPlan, actionOffset + 7);
                    var token = U64(currentPlan, eventOffset + 0x12);
                    var processed = currentPlan[eventOffset + 0x1a];
                    var eventDate = Clock(currentPlan, eventOffset + 6);
                    slots[i] = new LovePlusLoverSchedulePlanSlotSnapshot
                    {
                        category = category,
                        variant = variant,
                        extra = extra,
                        grade = grade,
                        action_lock = actionLock,
                        external_lock = externalLock,
                        event_processed = processed != 0 ? (byte)1 : (byte)0,
                        event_state = token != 0 ? new LovePlusLoverSchedulePlanEventSnapshot
                        {
                            type = currentPlan[eventOffset + 4],
                            subtype = currentPlan[eventOffset + 5],
                            token = token,
                            date = eventDate.HasValue ? ClockText(eventDate.Value) : null
                        } : null
                    };
                }
                if (valid)
                {
                    day.plan.slots = slots;
                    for (var i = 0; i < 4; i++)
                    {
                        day.grades[i] = slots[i].grade;
                        day.categories[i] = slots[i].category;
                    }
                }
            }
            if (previousPlan.Length >= 0x1dc && U32(previousPlan, 0) == 1u && HasNonZeroByte(previousPlan.Slice(4, 0x1d8)))
            {
                var prevGrades = new byte[4];
                var prevCats = new byte[4];
                var valid = true;
                for (var i = 0; i < 4; i++)
                {
                    var actionOffset = 0x10 + i * 0x37;
                    var cat = previousPlan[actionOffset + 4];
                    var hasRecord = U32(previousPlan, actionOffset) == 1u || cat != 0;
                    var g = hasRecord ? previousPlan[actionOffset + 9] : (byte)5;
                    if (g > 5) { valid = false; break; }
                    prevGrades[i] = g;
                    prevCats[i] = cat;
                }
                if (valid)
                {
                    day.previous_grades = prevGrades;
                    day.previous_categories = prevCats;
                    new LovePlusLoverIncomingTelephoneState(state).ObservePreviousMorningProcessed(
                        previousPlan[0xec + 0x1a] != 0 ? (byte)1 : (byte)0);
                }
            }
        }

        private static void ImportSection17(ReadOnlySpan<byte> sec17, ScenarioGameState state)
        {
            if (sec17.Length < 0x2a0 || U32(sec17, 0) != 0u) return;

            // +0x004: L+ Shared (u32 ver=1, 200-byte payload at +0x008..+0x0cf).
            if (U32(sec17, 0x004) == 1u && HasNonZeroByte(sec17.Slice(0x008, LovePlusLplusSharedState.NativeLength)))
            {
                var payload = sec17.Slice(0x008, LovePlusLplusSharedState.NativeLength).ToArray();
                state.RestoreLplusShared(LovePlusLplusSharedState.FromNativePayload(payload).CaptureSnapshot());
            }

            // +0x104: Date Statistics (u32 ver=3, FUN_004998f8).
            if (U32(sec17, 0x104) == 3u)
            {
                var epoch = new DateTime(2000, 1, 1);
                var maps = new short[LovePlusLoverStatisticsState.DateLocationCapacity];
                var clocks = new LovePlusLoverDateStageRules.Clock[LovePlusLoverStatisticsState.DateLocationCapacity];
                for (var i = 0; i < maps.Length; i++)
                {
                    maps[i] = I16(sec17, 0x12d + i * 2);
                    var days = I32(sec17, 0x169 + i * 4);
                    clocks[i] = days >= 0 && days <= 365000
                        ? LovePlusLoverDateStageRules.Clock.FromDateTime(epoch.AddDays(days))
                        : default;
                }
                new LovePlusLoverStatisticsState(state).RestoreImportedDateStats(
                    totalStarts: I16(sec17, 0x108),
                    angerCount: I16(sec17, 0x10c),
                    seasonalDateCount: U16(sec17, 0x112),
                    callingDateCount: U16(sec17, 0x114),
                    latestResult: sec17[0x126],
                    evaluation: sec17[0x127],
                    firstMap: I16(sec17, 0x12b),
                    locationMaps: maps,
                    locationClocks: clocks,
                    neglectCount: I16(sec17, 0x10e),
                    returnCount40: U16(sec17, 0x110),
                    returnMarkerB9: (byte)((sec17[0x12a] & 2) != 0 ? 1 : 0),
                    playerRoomCount: U16(sec17, 0x116),
                    latestDateClock: ReadCompactSevenByteClock(sec17, 0x118),
                    callingDateFeeling: sec17[0x129],
                    meetingMailAccepted: (sec17[0x12a] & 1) != 0,
                    ordinaryStarts: I16(sec17, 0x1eb),
                    invitationStarts: I16(sec17, 0x1ed),
                    alternateStarts: I16(sec17, 0x1ef));
            }

            // +0x201: Persistent incoming telephone state (FUN_005d5c58, 0x3f bytes).
            if (HasNonZeroByte(sec17.Slice(0x201, 0x32)))
            {
                var parentReturn = new LovePlusLoverDateParentReturn(state);
                var incoming = new LovePlusLoverIncomingTelephoneState(state);
                parentReturn.ObserveFlags(U32(sec17, 0x201), U32(sec17, 0x205));
                var observedClock = ReadCompactSixByteClock(sec17, 0x209);
                if (observedClock.HasValue) incoming.ObserveClock(observedClock.Value);
                var recentClock = ReadCompactSixByteClock(sec17, 0x20f);
                parentReturn.ObserveRecentCall(sec17[0x215],
                    recentClock.HasValue ? LovePlusLoverTelephoneManagerSession.NativeClock(recentClock.Value) : 0ul);
                parentReturn.ObserveTimeBand(sec17[0x216]);
                incoming.ObserveDailyCounters(sec17[0x217], sec17[0x218], sec17.Slice(0x21c, 5).ToArray());
                incoming.ObserveInvitationMisses(sec17[0x219], sec17[0x21a]);
                incoming.ObserveLastFollowup(sec17[0x231]);
            }

            // +0x240: Conversation & Quiz (u32 ver=1, FUN_00491510).
            if (U32(sec17, 0x240) == 1u)
            {
                var quizHistory = new ushort[20];
                for (var i = 0; i < 20; i++) quizHistory[i] = U16(sec17, 0x25a + i * 2);
                new LovePlusLoverStatisticsState(state).RestoreImportedConversation(
                    quizCount: U32(sec17, 0x248),
                    quizCorrectCount: U32(sec17, 0x24c),
                    callingNameCount: U32(sec17, 0x250),
                    quizHistory: quizHistory,
                    firstGift: U16(sec17, 0x244),
                    lastQuizDate: ReadCompactFourByteDate(sec17, 0x255));
            }

            // +0x2A0: Reading Month (u32 ver=1, FUN_0049d0e4 / FUN_0049d1bc: +0x2A4 start RTC12, +0x2B0 last RTC12).
            if (sec17.Length >= 0x2bc && U32(sec17, 0x2a0) == 1u)
            {
                var startClock = Clock(sec17, 0x2a4);
                var lastClock = Clock(sec17, 0x2b0);
                if (startClock.HasValue || lastClock.HasValue)
                    LovePlusBookMonthSession.RestoreImportedSection17(state, startClock, lastClock);
            }
        }

        private static DateTime? ReadCompactFourByteDate(ReadOnlySpan<byte> bytes, int offset)
        {
            if (offset + 4 > bytes.Length) return null;
            var year = U16(bytes, offset);
            var month = bytes[offset + 2];
            var day = bytes[offset + 3];
            if (year < 2000 || year > 2999 || month < 1 || month > 12 || day < 1 ||
                day > DateTime.DaysInMonth(year, month)) return null;
            return new DateTime(year, month, day);
        }

        private static DateTime? ReadCompactSevenByteClock(ReadOnlySpan<byte> bytes, int offset)
        {
            if (offset + 7 > bytes.Length) return null;
            var year = I16(bytes, offset);
            var month = bytes[offset + 2];
            var day = bytes[offset + 3];
            var hour = bytes[offset + 4];
            var minute = bytes[offset + 5];
            var second = bytes[offset + 6];
            if (year < 2000 || year > 2999 || month < 1 || month > 12 || day < 1 ||
                day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59 || second > 59) return null;
            return new DateTime(year, month, day, hour, minute, second);
        }

        private static DateTime? ReadCompactSixByteClock(ReadOnlySpan<byte> bytes, int offset)
        {
            if (offset + 6 > bytes.Length) return null;
            var year = U16(bytes, offset);
            var month = bytes[offset + 2];
            var day = bytes[offset + 3];
            var hour = bytes[offset + 4];
            var minute = bytes[offset + 5];
            if (year < 2000 || year > 2999 || month < 1 || month > 12 || day < 1 ||
                day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59) return null;
            return new DateTime(year, month, day, hour, minute, 0);
        }

        private static void ImportSection20Raw(ReadOnlySpan<byte> sec20, ScenarioGameState state)
        {
            if (sec20.IsEmpty || !HasNonZeroByte(sec20)) return;
            state.WriteNativeValue(Section20RawBaseKey, (uint)sec20.Length);
            var words = (sec20.Length + 3) / 4;
            for (var i = 0; i < words; i++)
            {
                uint word = 0;
                for (var b = 0; b < 4 && i * 4 + b < sec20.Length; b++)
                    word |= (uint)sec20[i * 4 + b] << (b * 8);
                if (word != 0) state.WriteNativeValue(Section20RawBaseKey + 1u + (uint)i, word);
            }
        }

        private static void ImportEventHistoryExtended(ReadOnlySpan<byte> sec21, ReadOnlySpan<byte> mailSection, ScenarioGameState state)
        {
            if (sec21.Length < 0x536 || U32(sec21, 0) != 5u) return;
            // +0x08c: 11 x u16 rolling outcome histories (index 0 also feeds LovePlusLoverKissOutcomeHistory).
            for (uint i = 0; i < 11; i++)
            {
                var word = U16(sec21, 0x08c + (int)i * 2);
                state.WriteNativeValue(LovePlusQuestOutcomeHistory.ValueKey + i, word);
                state.WriteNativeValue(LovePlusQuestOutcomeHistory.KnownKey + i, ushort.MaxValue);
            }
            state.WriteNativeValue(LovePlusLoverKissOutcomeHistory.ValueKey, U16(sec21, 0x08c));
            state.WriteNativeValue(LovePlusLoverKissOutcomeHistory.KnownCountKey, 16);

            // +0x0a2: 19 categories x 15 day-offset records (0x3c bytes per category).
            var epoch = new DateTime(2000, 1, 1);
            new LovePlusLoverFashionHistory(state).RestoreImported(ReadSection21CategoryClocks(sec21, 4, epoch));
            new LovePlusLoverGiftHistory(state).RestoreImported(ReadSection21CategoryClocks(sec21, 5, epoch));
            new LovePlusLoverQuizHistory(state).RestoreImported(ReadSection21CategoryClocks(sec21, 9, epoch));
            new LovePlusLoverBeachHistory(state).RestoreImported(ReadSection21CategoryClocks(sec21, 15, epoch));

            // 00487124 categories 1/2/3/8 + 00487214 bits 9/10 + Section 15 Mail+0x416d (+0x2f07, 15 sent-mail age bytes).
            var archiveClocks = new[]
            {
                ReadSection21CategoryClocks(sec21, 1, epoch),
                ReadSection21CategoryClocks(sec21, 2, epoch),
                ReadSection21CategoryClocks(sec21, 3, epoch),
                ReadSection21CategoryClocks(sec21, 8, epoch)
            };
            var mailSentAges = mailSection.Length >= 0x2f16 ? mailSection.Slice(0x2f07, 15) : ReadOnlySpan<byte>.Empty;
            new LovePlusLoverDateArchiveHistory(state).RestoreImported(
                archiveClocks,
                U16(sec21, 0x08c + 9 * 2),
                U16(sec21, 0x08c + 10 * 2),
                mailSentAges);

            // +0x516: 8 x u32 EventTotalDays (4873ec +0xffc, initialized to 0xffffffff).
            var totalDays = new uint[8];
            for (var i = 0; i < 8; i++) totalDays[i] = U32(sec21, 0x516 + i * 4);
            new LovePlusLoverEventTotalDays(state).RestoreImported(totalDays);
        }

        // 00429b18: savedata3 cross-slot common gallery owners:
        // +0x100 (00433564, ver 1): 6x16B Capsule unlock/NEW banks + +0x164 global Band.
        // +0x3a5d (0043b8c8, header!=0): 3x42 CapsuleHistory entries (0x39 appearance + i64 clock + u8 used).
        private static void PublishImportedCommonData(LovePlusOriginal3dsArchive archive, LovePlusJsonSaveStore store)
        {
            if (archive == null || store == null) return;
            var common = archive.Common(3).Span;
            if (common.Length < 0x5e00 || U32(common, 0) != 1u) return;

            bool[] capsuleUnlocked = null;
            bool[] capsuleNew = null;
            byte? band = null;
            if (U32(common, 0x100) == 1u)
            {
                capsuleUnlocked = new bool[LovePlusCapsuleGalleryProgress.BankBits];
                capsuleNew = new bool[LovePlusCapsuleGalleryProgress.BankBits];
                for (var girl = 0; girl < 3; girl++)
                {
                    var unlockedBase = 0x104 + girl * 0x20;
                    var newBase = unlockedBase + 0x10;
                    for (var bit = 0; bit < 128; bit++)
                    {
                        capsuleUnlocked[girl * 128 + bit] = Bit(common, unlockedBase, bit);
                        capsuleNew[girl * 128 + bit] = Bit(common, newBase, bit);
                    }
                }
                band = common[0x164];
            }

            LovePlusCapsuleHistory capsuleHistory = null;
            const int historyHeader = 0x3a5d;
            const int entryStride = 0x39 + 9;
            if (historyHeader + 4 + 3 * 42 * entryStride <= common.Length && U32(common, historyHeader) != 0u)
            {
                var history = LovePlusCapsuleHistory.CreateNativeConstructed();
                history.Reset();
                var anyUsed = false;
                for (var girl = 0; girl < LovePlusCapsuleHistory.GirlCount; girl++)
                {
                    for (var index = 0; index < LovePlusCapsuleHistory.EntriesPerGirl; index++)
                    {
                        var offset = historyHeader + 4 + (girl * LovePlusCapsuleHistory.EntriesPerGirl + index) * entryStride;
                        var used = common[offset + 0x39 + 8];
                        if (used == 0) continue;
                        var appearance = ReadFashion(common.Slice(offset, 0x39));
                        var rawClock = I64(common, offset + 0x39);
                        if (appearance.IsValid) history.TryWriteAppearance(girl, index, appearance);
                        if (LovePlusCapsuleHistory.IsValidClock(rawClock)) history.TryWriteClock(girl, index, rawClock);
                        anyUsed = true;
                    }
                }
                if (anyUsed)
                {
                    var snap = history.Capture();
                    snap.loaded_mark = 1;
                    capsuleHistory = LovePlusCapsuleHistory.Restore(snap);
                }
            }

            bool[,] specialUnlocked = null;
            bool[,] specialNew = null;
            const int specialHeader = 0x35e;
            if (specialHeader + 4 + 6 * 0x18 <= common.Length)
            {
                var specialVer = U32(common, specialHeader);
                if (specialVer == 2u || specialVer == 1u)
                {
                    specialUnlocked = new bool[3, 192];
                    specialNew = new bool[3, 192];
                    for (var girl = 0; girl < 3; girl++)
                    {
                        var unlockedOff = specialHeader + 4 + girl * 0x30;
                        var newOff = unlockedOff + 0x18;
                        var uBytes = common.Slice(unlockedOff, 0x18).ToArray();
                        var nBytes = common.Slice(newOff, 0x18).ToArray();
                        if (specialVer == 1u)
                        {
                            // 00439a88 param_2==8 upgrade shifts trailing 30 bits per heroine.
                            uint srcStart = girl == 0 ? 0xa2u : girl == 1 ? 0xa0u : 0x9cu;
                            uint dstStart = girl == 0 ? 0xc2u : girl == 1 ? 0xbfu : 0xbau;
                            ShiftLegacySpecialGalleryBits(uBytes, srcStart, dstStart);
                            ShiftLegacySpecialGalleryBits(nBytes, srcStart, dstStart);
                        }
                        for (var bit = 0; bit < 192; bit++)
                        {
                            specialUnlocked[girl, bit] = ((uBytes[bit >> 3] >> (bit & 7)) & 1) != 0;
                            specialNew[girl, bit] = ((nBytes[bit >> 3] >> (bit & 7)) & 1) != 0;
                        }
                    }
                }
            }

            byte[] passwordClaims = null;
            var legacyPasswordVoiceCode = -1;
            if (archive.HasCommon(5))
            {
                var common5 = archive.Common(5).Span;
                // 00357c64: savedata5 version 0; subrecord 2 at +0x1d (0035763c version 1: 8B claims + i32 legacy voice).
                if (common5.Length >= 0x2d && U32(common5, 0) == 0u && U32(common5, 0x1d) == 1u)
                {
                    passwordClaims = common5.Slice(0x21, 7).ToArray();
                    passwordClaims[6] &= 0x1f;
                    legacyPasswordVoiceCode = I32(common5, 0x29);
                }
            }

            store.MergeImportedCommonData(capsuleUnlocked, capsuleNew, capsuleHistory, band,
                specialUnlocked, specialNew, passwordClaims, legacyPasswordVoiceCode);
        }

        private static void ShiftLegacySpecialGalleryBits(byte[] bank, uint srcStart, uint dstStart)
        {
            for (uint k = 0; k < 0x1eu; k++)
            {
                var src = srcStart - k;
                var dst = dstStart - k;
                if (dst >= 0xc0u) continue;
                var set = src < 0xc0u && ((bank[src >> 3] >> (int)(src & 7)) & 1) != 0;
                if (set) bank[dst >> 3] |= (byte)(1 << (int)(dst & 7));
                else bank[dst >> 3] &= (byte)~(1 << (int)(dst & 7));
            }
        }

        private static LovePlusLoverDateStageRules.Clock[] ReadSection21CategoryClocks(
            ReadOnlySpan<byte> sec21, int category, DateTime epoch)
        {
            var result = new LovePlusLoverDateStageRules.Clock[15];
            var baseOffset = 0x0a2 + category * 0x3c;
            for (var j = 0; j < 15; j++)
            {
                var days = I32(sec21, baseOffset + j * 4);
                result[j] = days >= 0 && days <= 365000
                    ? LovePlusLoverDateStageRules.Clock.FromDateTime(epoch.AddDays(days))
                    : default;
            }
            return result;
        }

        private static void ImportSpecialItemExtras(ReadOnlySpan<byte> sec22, ScenarioGameState state)
        {
            if (sec22.Length < 0xf8) return;
            var anyNew = false;
            for (var word = 0; word < 8; word++)
                if (U32(sec22, 0x28 + word * 4) != 0) { anyNew = true; break; }
            state.WriteNativeValue(LovePlusLoverSpecialItemState.NotificationKey, anyNew ? 1u : 0u);
            // +0x068: 0x40 bytes (16 u32) feature unlock bank; +0x0a8: 0x50 bytes (20 u32) fashion unlock bank.
            for (uint word = 0; word < 16; word++)
            {
                var v = U32(sec22, 0x68 + (int)word * 4);
                if (v != 0) state.WriteNativeValue(LovePlusLoverSpecialItemState.FeatureUnlockKey + word, v);
            }
            for (uint word = 0; word < 20; word++)
            {
                var v = U32(sec22, 0xa8 + (int)word * 4);
                if (v != 0) state.WriteNativeValue(LovePlusLoverSpecialItemState.FashionUnlockKey + word, v);
            }
        }
    }
}
