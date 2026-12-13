using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LovePlus.Scenario
{
    /// <summary>Projects the decoded retail New Love Plus+ banks into the normal Unity save codec.</summary>
    internal static partial class LovePlusOriginal3dsSaveImporter
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly string[] Birthplaces = LovePlusPlayerProfileCatalog.BirthplaceRegions
            .SelectMany(region => region.Birthplaces).ToArray();

        internal static LovePlusSaveDocument Convert(LovePlusOriginal3dsArchive archive, int slot, LovePlusJsonSaveStore store)
        {
            if (archive.ExtensionStatus == LovePlusOriginal3dsArchive.SdStatus.MismatchedIdentifier)
                throw new InvalidDataException("SD 扩展数据与主存档不配对，请重新导出同一批次的 Save 和 ExtData。");
            if (!archive.IsOccupied(slot)) throw new InvalidDataException("原版存档位为空。");
            var mode = archive.RelationshipMode(slot);
            if (mode != 1 && mode != 2 && mode != 3)
                throw new InvalidDataException("请在原版的朋友模式、恋人模式或回想模式保存后，再重新导出。");
            var hasLover = mode == 2 || mode == 3;

            var header = archive.Section(slot, 0).Span;
            var retrospectActive = header[0x51];
            var retrospectCount = U16(header, 0x52);
            if ((mode != 3 && retrospectActive != 0) || (mode == 3 && retrospectActive == 0))
                throw new InvalidDataException("原版存档的回想进行标记与关系模式不一致。");
            var profileBytes = archive.Section(slot, 2).Span;
            var player = archive.Section(slot, 3).Span;
            var statistics = archive.Section(slot, 6).Span;
            var relationships = archive.Section(slot, 12).Span;
            var opening = RequiredClock(header, 0x0c);
            var saved = Clock(archive.Section(slot, 1).Span, 0x1a) ?? Clock(header, 0x18) ?? opening;
            var observed = (hasLover ? Clock(header, 0x30) : Clock(header, 0x18)) ?? saved;
            var profile = ReadProfile(profileBytes, I32(player, 0x281), I32(player, 0x285));
            var days = archive.ProgressDay(slot);
            if (days == 0 || days > LovePlusProgressDayCounterState.Maximum)
                throw new InvalidDataException("原版存档的进度天数无效。");

            // Session constructors initialize the real runtime owners without publishing a save.
            var stage = LovePlusPersistentSession.CreateImportStage(store, profile, opening);
            stage.StoryMode.BeginOpening();
            if (hasLover || header[6] != 0) stage.StoryMode.CompleteOpening();
            var state = stage.ScenarioState;
            ImportScriptBanks(archive.Section(slot, 8).Span, archive.Section(slot, 9).Span, state);
            new LovePlusRetrospectProgress(state).RestoreNative(retrospectActive, retrospectCount);
            state.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, days);
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var axis = 0; axis < 4; axis++) abilities.Set(axis, I16(player, 0x0c + axis * 0x0e));
            SetImportedPlayerEventCounter(state, I32(player, 0x2d8));
            var guide = stage.Guide;
            var section22 = archive.Section(slot, 22).Span;
            ImportSpecialItems(section22, state);
            ImportSpecialItemExtras(section22, state);
            ImportWebAndGuide(section22, state, ref guide);
            var items = archive.Section(slot, 7).Span;
            ImportAbilityModifiers(items, state);
            ImportCameraEquipment(player, state);
            ImportPlayerKissAndContact(player, state);
            ImportLoverStatistics(statistics, state);
            if (!hasLover && items.Length >= 0x13a1 && U16(items, 0) == 5)
            {
                ImportCoupons(items, state);
                ImportSharedStockAndPledges(items, null, state);
            }
            ImportTimeFlags(archive.Section(slot, 10).Span, state, days, observed, mode == 1);
            ImportQuests(archive.Section(slot, 11).Span, state, zeroBasedFriendCalendar: mode == 1);
            ImportTown(archive.Section(slot, 14).Span, state);
            var mailSection = archive.Section(slot, 15).Span;
            var section21 = archive.Section(slot, 21).Span;
            ImportEventHistory(section21, state);
            ImportEventHistoryExtended(section21, mailSection, state);
            ImportSection20Raw(archive.Section(slot, 20).Span, state);

            var progression = stage.Progression.CaptureSnapshot();
            // Profile writer/reader +0x92 -> original Profile RAM +0x30.
            // Keep the room number; its background uses this game's own resources.
            var roomStyle = U32(profileBytes, 0x92);
            if (roomStyle > 2) throw new InvalidDataException("原版房型编号无效。");
            progression.opening_profile.room_style = (int)roomStyle;
            var calendarDate = LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(opening,
                mode == 1 ? checked((int)days - 1) : 0);
            progression.calendar = new LovePlusCalendarState(mode == 1 ? checked((int)days - 1) : 0,
                originalDate: calendarDate).CaptureSnapshot();
            if (mode == 1 && header[0x4c] < 7) progression.calendar.friend_day_kind_plus_one = header[0x4c] + 1;
            if (mode == 1)
            {
                var previousSchedule = ImportPreviousScheduleGrades(archive.Section(slot, 5).Span, checked((int)days - 2));
                if (previousSchedule != null) progression.friend_schedule_history = previousSchedule;
            }
            progression.player_active = new LovePlusPlayerActiveSnapshot
            {
                current = I32(player, 0x33c), base_maximum = I32(player, 0x340), relationship_bonus = I32(player, 0x344),
                daily_bonus = I32(player, 0x348), value_20 = I32(player, 0x34c), value_24 = I32(player, 0x350),
                daily_flags = U32(player, 0x354)
            };
            var loginClock = Clock(statistics, 0x3d);
            if (loginClock.HasValue)
                progression.login_day_counter = new LovePlusLoginDayCounterSnapshot
                { value = U32(statistics, 0x39), last_observed_date = DayText(loginClock.Value) };

            for (var girl = 0; girl < 3; girl++)
            {
                var friend = relationships.Slice(8 + girl * 0xaf, 0xaf);
                ImportFriend(friend, progression.relationships[girl], girl);
                LovePlusLoverHerNameSession.RestoreFriendName(state, girl, friend[0x2f]);
            }
            var confession = Clock(profileBytes, 0x9a);
            progression.profile_native_date = confession.HasValue ? ClockText(confession.Value) : null;
            progression.profile_girl = U32(profileBytes, 0x96);

            if (hasLover)
            {
                var girl = I32(profileBytes, 0x96);
                if (girl < 0 || girl > 2 || !confession.HasValue || relationships[0x215 + 0x0c] != girl)
                    throw new InvalidDataException("原版恋人档缺少有效的告白对象或日期。");
                var loverRecord = relationships.Slice(0x215);
                stage.Progression.FriendMode.Complete(girl);
                stage.Progression.LoverMode.CompleteConfession(girl, stage.Progression.Relationship((uint)girl),
                    LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(confession.Value));
                if (mode == 3)
                    stage.Progression.LoverMode.SuspendForFriendReplay();
                progression.friend_mode = stage.Progression.FriendMode.CaptureSnapshot();
                progression.profile_confession_date = ClockText(confession.Value);
                progression.lover_mode = stage.Progression.LoverMode.CaptureSnapshot();
                ImportLover(loverRecord, player, items,
                    archive.Section(slot, 16).Span, state, girl, observed, progression.lover_mode);
                ImportSharedStockAndPledges(items, progression.lover_mode.inventory, state);
                ImportLoverRecordDetails(loverRecord, state, progression.lover_mode);
                ImportSection17(archive.Section(slot, 17).Span, state);
                ImportMinigames(archive.Section(slot, 23).Span, state);
                stage.StoryMode.CompleteFriendMode();
                stage.StoryMode.EnterLoverHome();
                var calendarObserved = Clock(header, 0x18) ?? observed;
                stage.StoryMode.InitializeLoverDay(observed, calendarObserved, days);
                var relationshipDays = U32(statistics, 4);
                if (relationshipDays > 0x3fffffffu) throw new InvalidDataException("原版交往天数无效。");
                var clockKey = LovePlusLoverStatisticsState.ClockTotalsKnownKey;
                state.WriteNativeValue(clockKey + 1, relationshipDays);
                state.WriteNativeValue(clockKey, state.ReadNativeValue(clockKey) | 1u);
                if (header[0x68] != 0)
                {
                    var syncPrev = Clock(header, 0x30) ?? observed;
                    var syncHw = Clock(header, 0x18) ?? saved;
                    if (syncPrev.Year >= 2000 && syncPrev.Year <= 2189 && syncHw.Year >= 2000 && syncHw.Year <= 2189 &&
                        syncPrev.Date > new DateTime(2000, 1, 1) && syncHw.Date > new DateTime(2000, 1, 1))
                        new LovePlusLoverClockSynchronizationState(state).Begin(syncPrev, syncHw);
                }
            }
            else
            {
                var nativeGirl = I32(header, 0x08);
                if (nativeGirl is >= 0 and < 3)
                    progression.opening_profile.character = nativeGirl;
                else
                {
                    var resolvedGirl = LovePlusFriendModeNativeRules.ResolveSavedFriendGirl(
                        LovePlusProgressionState.FromSnapshot(progression), state);
                    if (resolvedGirl >= 0) progression.opening_profile.character = resolvedGirl;
                }
            }
            ImportPlayerDetails(player, state, progression.opening_profile, progression.friend_mode);

            ImportMail(mailSection, progression.friend_mode, state, observed);
            if (mode == 3 || (mode == 2 && retrospectCount > 0))
            {
                progression.retrospect = new LovePlusRetrospectSnapshot
                {
                    active = false,
                    inactive = ImportRetrospectOwner(archive.Section(slot, 18).Span, header, mailSection,
                        progression.friend_mode, store, saved, retrospectActive != 0)
                };
            }
            var story = stage.StoryMode.CaptureSnapshot();
            if (mode == 1)
            {
                var currentSchedule = ImportCurrentFriendSchedule(
                    archive.Section(slot, 4).Span,
                    checked((int)days - 1),
                    header[0x4c] < 7 ? header[0x4c] : 0,
                    out var nextDayPart,
                    out var importedPhase);
                if (currentSchedule != null)
                {
                    story.current_day_schedule = currentSchedule;
                    story.phase = checked((int)importedPhase);
                    progression.calendar.day_part = nextDayPart;
                }
            }
            if (hasLover)
            {
                ImportLoverSchedulePlans(archive.Section(slot, 4).Span, archive.Section(slot, 5).Span, story, state);
            }
            story.lover_travel = ReadTravel(archive, slot, progression.lover_mode?.girl_id ?? -1, state);
            if (hasLover && archive.HasSdBank(slot, LovePlusOriginal3dsArchive.SdBank.Diary))
            {
                story.lover_diary = ReadSdDiariesCore(archive.ReadSdBank(slot, LovePlusOriginal3dsArchive.SdBank.Diary),
                    observed, out var currentDiary, allowStaleCurrentDay: mode == 3);
                story.lover_current_diary = currentDiary ?? story.lover_current_diary;
                story.lover_diary_separated = true;
            }
            var savedAt = new DateTimeOffset(saved);
            var document = LovePlusSaveCodec.Capture(LovePlusProgressionState.FromSnapshot(progression), state, 1,
                savedAt, LovePlusStoryModeState.FromSnapshot(story), guide);
            document.story_session_recovery = ReadStorySessionRecovery(header, state, savedAt, progression.lover_mode?.girl_id ?? -1);
            // The disk stores all eight entries newest first, including any empty tail.
            for (var index = 0; index < document.scenario_state.encounter_log.Length; index++)
                document.scenario_state.encounter_log[index] = unchecked((sbyte)player[0x370 + index]);
            LovePlusSaveCodec.Restore(document);
            return document;
        }

        private static void SetImportedPlayerEventCounter(ScenarioGameState state, int rawPoints)
        {
            var clamped = (uint)Math.Max(0, Math.Min(100000000, rawPoints));
            state.WriteNativeValue(LovePlusPlayerEventCounterState.ValueKey, clamped);
            state.WriteNativeValue(LovePlusPlayerEventCounterState.PreviousKey, clamped);
            state.WriteNativeValue(LovePlusPlayerEventCounterState.KnownKey, 1);
        }

        //00487824 / 00487aac section 18 composite:
        //Player (+0x004, 0x3c0), Statistics (+0x3c4, 0x14d), Profile (+0x511, 0xc6),
        //current Action (+0x5d7, 0x1fc) and previous Action (+0x7d3, 0x1fc).
        private static LovePlusRetrospectOwnerSnapshot ImportRetrospectOwner(ReadOnlySpan<byte> section18,
            ReadOnlySpan<byte> header, ReadOnlySpan<byte> mailBytes, LovePlusFriendModeSnapshot normalMail,
            LovePlusJsonSaveStore store, DateTime fallbackClock, bool activeAttempt)
        {
            if (section18.Length != 0xa00 || U32(section18, 0) != 0)
                throw new InvalidDataException("原版回想私有状态版本无效。");
            var retroPlayer = section18.Slice(0x004, 0x3c0);
            var retroStats = section18.Slice(0x3c4, 0x14d);
            var retroProfileBytes = section18.Slice(0x511, 0x0c6);
            var retroPlan = section18.Slice(0x5d7, 0x1fc);
            if (U32(retroPlayer, 0) != 3 || U32(retroStats, 0) != 2 || U32(retroProfileBytes, 0) != 1 || U32(retroPlan, 0) != 1)
                throw new InvalidDataException("原版回想子记录版本无效。");
            var retroDays = U32(retroStats, 8);
            if (activeAttempt && (retroDays == 0 || retroDays > LovePlusProgressDayCounterState.Maximum))
                throw new InvalidDataException("原版回想进度天数无效。");
            var normalizedDays = retroDays == 0 ? 1u : Math.Min(retroDays, LovePlusProgressDayCounterState.Maximum);
            var planClock = Clock(retroPlan, 4) ?? Clock(header, 0x18) ?? fallbackClock;
            var retroProfile = ReadProfile(retroProfileBytes, I32(retroPlayer, 0x281), I32(retroPlayer, 0x285));
            var stage = LovePlusPersistentSession.CreateImportStage(store, retroProfile, planClock);
            stage.StoryMode.BeginOpening();
            stage.StoryMode.CompleteOpening();
            if (!activeAttempt)
            {
                stage.Progression.FriendMode.Complete(-1);
                stage.StoryMode.CompleteFriendMode();
            }
            var retroState = stage.ScenarioState;
            retroState.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, normalizedDays);
            var abilities = new LovePlusPlayerAbilityState(retroState);
            for (var axis = 0; axis < 4; axis++) abilities.Set(axis, I16(retroPlayer, 0x0c + axis * 0x0e));
            SetImportedPlayerEventCounter(retroState, I32(retroPlayer, 0x2d8));
            ImportCameraEquipment(retroPlayer, retroState);
            ImportPlayerKissAndContact(retroPlayer, retroState);
            ImportLoverStatistics(retroStats, retroState);
            var p = stage.Progression.CaptureSnapshot();
            var roomStyle = U32(retroProfileBytes, 0x92);
            if (roomStyle > 2) throw new InvalidDataException("原版回想房型编号无效。");
            p.opening_profile.room_style = (int)roomStyle;
            var dayInt = checked((int)normalizedDays);
            var calendarDate = LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(
                planClock.AddDays(-dayInt), dayInt);
            p.calendar = new LovePlusCalendarState(dayInt, 0, 4, calendarDate).CaptureSnapshot();
            if (activeAttempt && header[0x4c] < 7)
                p.calendar.friend_day_kind_plus_one = header[0x4c] + 1;
            var retroPrevSchedule = ImportPreviousScheduleGrades(section18.Slice(0x7d3, 0x1fc), dayInt - 1);
            if (retroPrevSchedule != null) p.friend_schedule_history = retroPrevSchedule;
            p.player_active = new LovePlusPlayerActiveSnapshot
            {
                current = I32(retroPlayer, 0x33c), base_maximum = I32(retroPlayer, 0x340),
                relationship_bonus = I32(retroPlayer, 0x344), daily_bonus = I32(retroPlayer, 0x348),
                value_20 = I32(retroPlayer, 0x34c), value_24 = I32(retroPlayer, 0x350),
                daily_flags = U32(retroPlayer, 0x354)
            };
            var loginClock = Clock(retroStats, 0x3d);
            if (loginClock.HasValue)
                p.login_day_counter = new LovePlusLoginDayCounterSnapshot
                { value = U32(retroStats, 0x39), last_observed_date = DayText(loginClock.Value) };
            var retroConfession = Clock(retroProfileBytes, 0x9a);
            p.profile_native_date = retroConfession.HasValue ? ClockText(retroConfession.Value) : null;
            p.profile_confession_date = p.profile_native_date;
            p.profile_girl = U32(retroProfileBytes, 0x96);
            ImportPlayerDetails(retroPlayer, retroState, p.opening_profile, p.friend_mode);
            ImportRetrospectMail(mailBytes, p.friend_mode, normalMail);
            var retroStory = stage.StoryMode.CaptureSnapshot();
            if (activeAttempt)
            {
                var retroCurrentSchedule = ImportCurrentFriendSchedule(
                    retroPlan,
                    dayInt,
                    header[0x4c] < 7 ? header[0x4c] : 0,
                    out var retroDayPart,
                    out var retroPhase);
                if (retroCurrentSchedule != null)
                {
                    retroStory.current_day_schedule = retroCurrentSchedule;
                    retroStory.phase = checked((int)retroPhase);
                    p.calendar.day_part = retroDayPart;
                }
            }
            var wallet = LovePlusLoverWallet.CreateNew();
            wallet.balance = wallet.previousBalance = I32(retroPlayer, 0x2b0);
            wallet.maximumBalance = I32(retroPlayer, 0x2b8);
            wallet.work_count_2c = retroPlayer[0x2bc];
            wallet.Validate();
            var encounter = new int[8];
            for (var index = 0; index < encounter.Length; index++)
                encounter[index] = unchecked((sbyte)retroPlayer[0x370 + index]);
            var owner = LovePlusRetrospectState.Capture(LovePlusProgressionState.FromSnapshot(p), retroState,
                LovePlusStoryModeState.FromSnapshot(retroStory));
            owner.wallet = wallet;
            owner.encounter_log = encounter;
            return owner;
        }

        private static LovePlusStorySessionRecovery ReadStorySessionRecovery(ReadOnlySpan<byte> header,
            ScenarioGameState state, DateTimeOffset savedAt, int girl)
        {
            byte history = 0;
            var nativeGirl = I32(header, 0x08);
            var friendFlag = nativeGirl switch { 0 => 0x9400085fu, 1 => 0x8b000851u, 2 => 0x81000851u, _ => 0u };
            if (friendFlag != 0 && state.ReadBitFlag(friendFlag) != 0)
                history |= LovePlusStorySessionRecovery.FriendReminder;
            uint first = girl switch { 0 => 0x9400178e, 1 => 0x8b00177d, 2 => 0x8100177f, _ => 0u };
            if (first != 0)
            {
                bool Played(uint group) => state.ReadBitFlag(group) != 0 ||
                    state.ReadBitFlag(group + 1) != 0 || state.ReadBitFlag(group + 2) != 0;
                if (Played(first)) history |= LovePlusStorySessionRecovery.RelationshipReminder;
                if (Played(first + 3)) history |= LovePlusStorySessionRecovery.RelationshipRepeat;
                if (Played(first + 6)) history |= LovePlusStorySessionRecovery.RelationshipApology;
                if (Played(first + 0x21)) history |= LovePlusStorySessionRecovery.RelationshipRepeatApology;
            }
            return new LovePlusStorySessionRecovery(header[0x05] != 0, U32(header, 0x4d), history, savedAt,
                nativeGirl is >= 0 and < 3 ? nativeGirl : -1);
        }

        private static LovePlusPlayerProfile ReadProfile(ReadOnlySpan<byte> row, int familyCode, int givenCode)
        {
            int birthplace = I16(row, 0x90);
            if (birthplace < 0 || birthplace >= Birthplaces.Length) throw new InvalidDataException("原版出身地编号无效。");
            return new LovePlusPlayerProfile(Utf8(row.Slice(0x14, 16)), Utf8(row.Slice(4, 16)),
                Utf8(row.Slice(0x44, 32)), Utf8(row.Slice(0x24, 32)), Utf8(row.Slice(0x64, 28)),
                row[0x84], row[0x85], (LovePlusBloodType)(I32(row, 0x8c) + 1), Birthplaces[birthplace],
                familyCode, givenCode);
        }

        private static void ImportFriend(ReadOnlySpan<byte> row, LovePlusRelationshipSnapshot target, int girl)
        {
            if (row[0x0c] != girl) throw new InvalidDataException("原版朋友关系记录的角色编号不符。");
            target.native_personality = ReadPersonality(row, girl);
            target.character_type = target.native_personality.kind;
            target.native_relationship_40 = (byte)(row[0x2a] & 1);
            target.feeling = row[0x2e];
            target.character_type_points = Array.ConvertAll(row.Slice(0x97, 4).ToArray(), value => (int)value);
            target.tokimeki = target.native_candidate_score = row[0x9b];
            target.encounter_count = row[0x9c];
            target.character_type_change_state = row[0x9d];
        }

        private static LovePlusNativePersonalityState ReadPersonality(ReadOnlySpan<byte> row, int girl)
        {
            var result = LovePlusNativePersonalityState.CreateFriend((uint)girl);
            result.change = row[0x0d];
            result.first = I16(row, 0x12);
            result.previous_first = I16(row, 0x14);
            result.second = I16(row, 0x16);
            result.previous_second = I16(row, 0x18);
            result.kind = row[0x1a];
            result.pending = row[0x1b];
            return result;
        }

        private static void ImportLover(ReadOnlySpan<byte> row, ReadOnlySpan<byte> player, ReadOnlySpan<byte> items,
            ReadOnlySpan<byte> appointments, ScenarioGameState state, int girl, DateTime observed, LovePlusLoverModeSnapshot target)
        {
            var personality = ReadPersonality(row, girl);
            target.shared = new LovePlusLoverTransitionSource
            {
                character_type = personality.kind, native_personality = personality, axis_1c = personality.first,
                axis_28 = personality.second, pending_type = personality.pending, change_byte = personality.change,
                byte_40 = (byte)(row[0x2a] & 1),
                byte_50 = row[0x2f]
            };
            target.feeling = row[0x2e];
            target.friendship = I32(row, 0x97);
            target.last_update_date = DayText(observed);
            target.wallet.balance = target.wallet.previousBalance = I32(player, 0x2b0);
            target.wallet.maximumBalance = I32(player, 0x2b8);
            target.wallet.work_count_2c = player[0x2bc];
            ImportInventory(items, target.inventory, state);
            for (var index = 0; index < target.appointments.records.Length; index++)
            {
                var record = appointments.Slice(index * 12, 12);
                var appointment = target.appointments.records[index];
                appointment.status = record[10];
                appointment.flags = record[11];
                appointment.spot = unchecked((short)I32(record, 6));
                var year = U16(record, 0);
                var apptClock = year <= 1900 ? (DateTime?)null : ReadCompactSixByteClock(record, 0);
                appointment.date = apptClock.HasValue ? ClockText(apptClock.Value) : null;
                appointment.native_empty_date_known = year == 1900;
            }
        }

        private static void ImportScriptBanks(ReadOnlySpan<byte> bits, ReadOnlySpan<byte> bytes, ScenarioGameState state)
        {
            var bitBanks = new (uint Key, int Offset, int Count)[]
            {
                (0x04000000, 0x004, 0x6a1), (0x01000000, 0x0ec, 0x4f),
                (0x02000000, 0x10c, 0x4e), (0x03000000, 0x12c, 0x4e),
                (0x90000000, 0x14c, 0xd1c), (0x94000000, 0x34c, 0x3ccc),
                (0x8b000000, 0xc4c, 0x3d2f), (0x81000000, 0x154c, 0x3cb8)
            };
            foreach (var bank in bitBanks)
                for (var i = 0; i < bank.Count; i++)
                {
                    uint key = bank.Key + (uint)i;
                    uint value = Bit(bits, bank.Offset, i) ? 1u : 0u;
                    if (value != state.ReadBitFlag(key)) state.WriteBitFlag(key, value);
                }

            var byteBanks = new (uint Key, int Offset, int Count)[]
            { (0x04000000, 4, 0x893), (0x01000000, 0x2804, 0x1b), (0x02000000, 0x2824, 0x1d), (0x03000000, 0x2844, 0x1a) };
            foreach (var bank in byteBanks)
                for (var i = 0; i < bank.Count; i++)
                {
                    uint key = bank.Key + (uint)i;
                    if (bytes[bank.Offset + i] != state.ReadU8Flag(key)) state.WriteU8Flag(key, bytes[bank.Offset + i]);
                }
        }

        private static void ImportSpecialItems(ReadOnlySpan<byte> bytes, ScenarioGameState state)
        {
            uint count = 0;
            for (uint word = 0; word < 8; word++)
            {
                var offset = (int)word * 4;
                state.WriteNativeValue(LovePlusLoverSpecialItemState.AcquiredKey + word, U32(bytes, 8 + offset));
                state.WriteNativeValue(LovePlusLoverSpecialItemState.NewKey + word, U32(bytes, 0x28 + offset));
                state.WriteNativeValue(LovePlusLoverSpecialItemState.EnabledKey + word, U32(bytes, 0x48 + offset));
            }
            for (var i = 0; i < 191; i++) if (Bit(bytes, 8, i)) count++;
            state.WriteNativeValue(LovePlusLoverSpecialItemState.CountKey, count);
        }

        private static void ImportInventory(ReadOnlySpan<byte> bytes, LovePlusLoverItemInventory target, ScenarioGameState state)
        {
            const int owned = 2, fresh = 0xa6, dates = 0x107;
            for (var i = 0; i < target.owned.Length; i++)
            {
                target.owned[i] = Bit(bytes, owned, 281 + i);
                target.secondaryOwned[i] = Bit(bytes, owned, 281 + 513 + i);
                target.newGiftItems[i] = Bit(bytes, fresh, 261 + i);
                target.status[i] = bytes[0x1076 + 60 + i];
                bytes.Slice(dates + (291 + i) * 3, 3).CopyTo(target.purchaseRecord.AsSpan(i * 3));
                bytes.Slice(dates + (291 + 513 + i) * 3, 3).CopyTo(target.givenRecord.AsSpan(i * 3));
            }
            for (var i = 0; i < target.mediaOwned.Length; i++) target.mediaOwned[i] = Bit(bytes, owned, 64 + i);
            for (var i = 0; i < target.specialAccessoryOwned.Length; i++)
            {
                target.specialAccessoryOwned[i] = Bit(bytes, owned, 130 + i);
                target.newReceivedItems[i] = Bit(bytes, fresh, 130 + i);
            }
            ImportCoupons(bytes, state);
        }

        private static void ImportCoupons(ReadOnlySpan<byte> bytes, ScenarioGameState state)
        {
            const int owned = 2, fresh = 0xa6, dates = 0x107;
            for (var i = 0; i < 71; i++)
            {
                var record = bytes.Slice(dates + (220 + i) * 3, 3);
                var value = (uint)(record[0] | record[1] << 8 | record[2] << 16);
                if (Bit(bytes, owned, 190 + i)) value |= 0x01000000;
                if (Bit(bytes, fresh, 190 + i)) value |= 0x02000000;
                if (value != 0) state.WriteNativeValue(LovePlusLoverCouponInventory.KnownKey + 0x10u + (uint)i, value);
            }
            for (var i = 0; i < 17; i++)
                state.WriteNativeValue(LovePlusLoverCouponInventory.KnownKey + 0x80u + (uint)i, 0x10000u | U16(bytes, 0x137f + i * 2));
        }

        private static void ImportPlayerDetails(ReadOnlySpan<byte> player, ScenarioGameState state,
            LovePlusOpeningProfileSnapshot openingProfile, LovePlusFriendModeSnapshot friendMode)
        {
            for (var axis = 0; axis < 4; axis++)
            {
                var offset = 0x08 + axis * 0x0e;
                if (offset + 0x0e > player.Length || U32(player, offset) != 1u) continue;
                var previous = I16(player, offset + 6);
                state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbilityPrevious((uint)axis), unchecked((uint)previous));
                LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(state, axis, 0, player[offset + 8] != 0);
                LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(state, axis, 1, player[offset + 9] != 0);
            }
            if (friendMode != null && player.Length >= 0x270 && U32(player, 0x261) == 1u)
            {
                var first = Math.Max(0, Math.Min(255, (int)I16(player, 0x265)));
                var prevFirst = (int)I16(player, 0x267);
                var second = Math.Max(0, Math.Min(255, (int)I16(player, 0x269)));
                var prevSecond = (int)I16(player, 0x26b);
                var kind = player[0x26d] < 4 ? (int)player[0x26d]
                    : (second > 127 ? (first > 127 ? 0 : 2) : (first > 127 ? 1 : 3));
                var change = player[0x26e] < 5 ? player[0x26e] : (byte)0;
                friendMode.mail_callback_value_10 = first;
                friendMode.mail_callback_previous_10 = prevFirst;
                friendMode.mail_callback_value_1c = second;
                friendMode.mail_callback_previous_1c = prevSecond;
                friendMode.player_personality_kind = kind;
                friendMode.player_personality_change = change;
            }
            if (player.Length >= 0x27d + 0x2f && U32(player, 0x27d) == 1u)
            {
                LovePlusLoverPlayerNameSession.RestoreNativeNameCode(state, player.Slice(0x27d, 0x2f));
                if (openingProfile != null && player[0x299] <= 1)
                    openingProfile.first_person_style = player[0x299];
            }
        }

        private static LovePlusFriendScheduleHistorySnapshot ImportPreviousScheduleGrades(
            ReadOnlySpan<byte> prevPlan, int expectedPreviousDay)
        {
            if (expectedPreviousDay < 0 || prevPlan.Length < 0x1dc || U32(prevPlan, 0) != 1u ||
                !HasNonZeroByte(prevPlan.Slice(4, 0x1d8))) return null;
            var grades = new int[4];
            var anyResolved = false;
            for (var i = 0; i < 4; i++)
            {
                var actionOffset = 0x10 + i * 0x37;
                var hasRecord = U32(prevPlan, actionOffset) == 1u || prevPlan[actionOffset + 4] != 0;
                // 002008d0: slot grade is at action+0x09 (RAM +0x12), not plan+0x1d8+i (external_lock).
                var grade = hasRecord ? (int)prevPlan[actionOffset + 9] : LovePlusScheduleSlot.UnresolvedGrade;
                if (grade > LovePlusScheduleSlot.UnresolvedGrade) return null;
                grades[i] = grade;
                if (grade < LovePlusScheduleSlot.UnresolvedGrade) anyResolved = true;
            }
            if (!anyResolved && !Clock(prevPlan, 4).HasValue) return null;
            return new LovePlusFriendScheduleHistorySnapshot
            {
                previous_day = expectedPreviousDay,
                previous_grades = grades
            };
        }

        private static void ImportAbilityModifiers(ReadOnlySpan<byte> items, ScenarioGameState state)
        {
            if (items.Length < 0x12b3 + LovePlusOriginalAbilityEffectResolver.ModifierCount * 2 || U16(items, 0) != 5)
                return;
            for (var i = 0; i < LovePlusOriginalAbilityEffectResolver.ModifierCount; i++)
            {
                var count = Math.Max(0, (int)I16(items, 0x12b3 + i * 2));
                LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, i, count);
            }
        }

        private static void ImportTimeFlags(ReadOnlySpan<byte> timeBytes, ScenarioGameState state,
            uint days, DateTime observed, bool friendMode)
        {
            LovePlusFriendTimeFlags.SetClock(state, checked((int)days),
                friendMode ? LovePlusFriendTimeFlags.HourForOwnerSlot(0) : observed.Hour,
                friendMode ? (byte)1 : (byte)0);
            if (timeBytes.Length < 0x304 || U32(timeBytes, 0) != 2u) return;
            var banks = new (uint Prefix, int Offset, int Count)[]
            {
                (0x04000000u, 0x004, 20),
                (0x01000000u, 0x10c, 9),
                (0x02000000u, 0x1b4, 9),
                (0x03000000u, 0x25c, 9)
            };
            foreach (var bank in banks)
            {
                for (var i = 0; i < bank.Count; i++)
                {
                    var offset = bank.Offset + i * 12;
                    if (offset + 12 > timeBytes.Length) break;
                    var flags = timeBytes[offset + 9];
                    var hour = timeBytes[offset + 8];
                    if ((flags & 1) == 0 || hour > 23) continue;
                    var deadline = U32(timeBytes, offset + 4);
                    var mode = (byte)((flags >> 1) & 1);
                    LovePlusFriendTimeFlags.SetDeadline(state, bank.Prefix + (uint)i, deadline, hour, mode);
                }
            }
        }

        private static LovePlusDayScheduleSnapshot ImportCurrentFriendSchedule(
            ReadOnlySpan<byte> currentPlan,
            int gameDay,
            int dayKind,
            out int dayPart,
            out LovePlusStoryModePhase phase)
        {
            dayPart = 0;
            phase = LovePlusStoryModePhase.Planning;
            if (gameDay < 0 || currentPlan.Length < 0x1dc || U32(currentPlan, 0) != 1u) return null;

            const int slotCount = LovePlusCalendarState.OriginalDayPartCount;
            var slots = new LovePlusScheduleSlotSnapshot[slotCount];
            var firstIncomplete = slotCount;
            var sawIncomplete = false;
            var hasAnyPlanned = false;

            for (var i = 0; i < slotCount; i++)
            {
                var actionOffset = 0x10 + i * 0x37;
                var eventOffset = 0xec + i * 0x3b;
                var category = currentPlan[actionOffset + 4];
                var variant = U16(currentPlan, actionOffset + 5);
                var extra = U16(currentPlan, actionOffset + 7);
                var eventType = currentPlan[eventOffset + 4];
                var eventSubtype = currentPlan[eventOffset + 5];
                var token = U64(currentPlan, eventOffset + 0x12);
                var eventCompleted = currentPlan[eventOffset + 0x1a] != 0;
                // 002008d0: slot grade is at action+0x09 (RAM +0x12), not plan+0x1d8+i (external_lock).
                var grade = currentPlan[actionOffset + 9];

                if (grade > LovePlusScheduleSlot.UnresolvedGrade) return null;
                if (category == 0 && token == 0) return null;
                hasAnyPlanned = true;

                var hasEvent = token != 0;
                var hasGrade = grade < LovePlusScheduleSlot.UnresolvedGrade;
                var completed = hasEvent ? (eventCompleted || hasGrade) : hasGrade;
                if (completed && sawIncomplete) return null;
                if (!completed && !sawIncomplete)
                {
                    sawIncomplete = true;
                    firstIncomplete = i;
                }

                var source = hasEvent
                    ? (hasGrade ? LovePlusScheduleCandidateSource.ResolvedActionEvent : LovePlusScheduleCandidateSource.ForcedSpecial)
                    : LovePlusScheduleCandidateSource.Normal;
                var candidate = new LovePlusScheduleCandidateSnapshot
                {
                    source = checked((int)source),
                    action = new LovePlusScheduleActionSnapshot
                    {
                        category = category,
                        variant = variant,
                        extra = extra
                    },
                    event_state = new LovePlusEventStateSnapshot
                    {
                        type = hasEvent ? eventType : 0,
                        subtype = hasEvent ? eventSubtype : 0,
                        token = token
                    }
                };
                slots[i] = new LovePlusScheduleSlotSnapshot
                {
                    slot = i,
                    state = checked((int)(completed ? LovePlusScheduleSlotState.Completed : LovePlusScheduleSlotState.Committed)),
                    committed_index = 0,
                    grade = completed ? grade : LovePlusScheduleSlot.UnresolvedGrade,
                    candidates = new[] { candidate },
                    committed_candidate = candidate
                };
            }

            if (!hasAnyPlanned) return null;
            var snapshot = new LovePlusDayScheduleSnapshot
            {
                game_day = gameDay,
                day_kind = dayKind,
                generation_revision = 0,
                confirmed = true,
                slots = slots
            };
            // Validate strictly via the runtime model before publishing.
            LovePlusDaySchedule.FromSnapshot(snapshot);
            dayPart = firstIncomplete < slotCount ? firstIncomplete : slotCount - 1;
            phase = firstIncomplete < slotCount
                ? LovePlusStoryModePhase.ReadyToExecute
                : LovePlusStoryModePhase.DayComplete;
            return snapshot;
        }

        private static void ImportQuests(ReadOnlySpan<byte> todoBytes, ScenarioGameState state,
            bool zeroBasedFriendCalendar = false)
        {
            if (todoBytes.Length < 0x1648 || U16(todoBytes, 2) != 1 || U16(todoBytes, 4) != 179) return;
            const uint nativeDayCycle = 20000u;
            for (var questId = 1; questId < LovePlusFriendQuestNativeTable.RecordCount; questId++)
            {
                var offset = 8 + (questId - 1) * 0x20;
                if (offset + 0x19 > todoBytes.Length || todoBytes[offset] != 1) continue;
                var active = (todoBytes[offset + 1] & 1) != 0;
                var finished = (todoBytes[offset + 0x0c] & 1) != 0;
                var cancelled = (todoBytes[offset + 0x12] & 1) != 0;
                var bits = (active ? LovePlusFriendQuestNativeTable.ActiveMask : 0u) |
                           (finished ? LovePlusFriendQuestNativeTable.FinishedMask : 0u) |
                           (cancelled ? LovePlusFriendQuestNativeTable.CancelledMask : 0u);
                var actionCount = (ushort)todoBytes[offset + 0x18];
                var deadlineDate = ReadQuestFiveByteDate(todoBytes, offset + 0x07, out var deadlineExtraDay);
                var completionDate = ReadQuestFiveByteDate(todoBytes, offset + 0x0d, out var completionExtraDay);
                var cancellationDate = ReadQuestFiveByteDate(todoBytes, offset + 0x13, out var cancellationExtraDay);
                if (bits == 0 && actionCount == 0 && !deadlineDate.HasValue && !completionDate.HasValue && !cancellationDate.HasValue)
                    continue;
                // 004cdf24 -> 003c3cec compares Section 11's 1-based ProgressDay deadline
                // against 1-based ProgressDay. Ordinary Friend Mode (mode == 1) stores a
                // 0-based Calendar.Day in Unity, so shift deadlineDay by -1 mod 20000.
                // Completion/cancellation progress days remain 1-based ProgressDay values.
                uint? importedDeadlineDay = null;
                if (deadlineDate.HasValue || active)
                {
                    uint rawDeadline = deadlineExtraDay;
                    importedDeadlineDay = zeroBasedFriendCalendar
                        ? (rawDeadline + nativeDayCycle - 1u) % nativeDayCycle
                        : rawDeadline;
                }
                LovePlusFriendQuestState.ImportNativeRecord(
                    state,
                    questId,
                    bits,
                    actionCount,
                    importedDeadlineDay,
                    deadlineDate,
                    completionDate,
                    finished && completionDate.HasValue ? (uint?)completionExtraDay : null,
                    cancellationDate,
                    cancelled && cancellationDate.HasValue ? (uint?)cancellationExtraDay : null);
            }
        }

        private static DateTime? ReadQuestFiveByteDate(ReadOnlySpan<byte> bytes, int offset, out ushort extraDay)
        {
            var yearOff = bytes[offset];
            var month = bytes[offset + 1];
            var day = bytes[offset + 2];
            extraDay = U16(bytes, offset + 3);
            if (yearOff == 0 || month == 0 || month > 12 || day == 0) return null;
            var year = 1900 + yearOff;
            if (day > DateTime.DaysInMonth(year, month)) return null;
            return new DateTime(year, month, day);
        }

        private static void ImportTown(ReadOnlySpan<byte> townBytes, ScenarioGameState state)
        {
            if (townBytes.Length < 0xd1e || !HasNonZeroByte(townBytes)) return;
            for (uint group = 0; group < LovePlusFriendSpotCountTable.OwnerCount; group++)
            {
                var start = (int)group * LovePlusFriendSpotCountTable.NativeSaveStride;
                LovePlusFriendSpotCounts.RestoreNativePayload(state, group,
                    townBytes.Slice(start, LovePlusFriendSpotCountTable.NativeSaveStride).ToArray());
            }
            const int historyOffset = LovePlusFriendSpotCountTable.OwnerCount * LovePlusFriendSpotCountTable.NativeSaveStride;
            for (var index = 0; index < LovePlusFriendSpotHistoryTable.InitialRecords.Length; index++)
            {
                var p = historyOffset + index * 3;
                var record = (uint)(townBytes[p] | (townBytes[p + 1] << 8) | (townBytes[p + 2] << 16));
                LovePlusFriendSpotHistory.WriteNativeRecord(state, index, record);
            }
            LovePlusFriendSpotCounts.WriteDateCooldown(state, townBytes[0xd1d]);
        }

        private static void ImportEventHistory(ReadOnlySpan<byte> sec21, ScenarioGameState state)
        {
            if (sec21.Length < 0x8c || U32(sec21, 0) != 5u) return;
            var epoch = new DateTime(2000, 1, 1);
            var globalHistory = new LovePlusLoverGlobalEventHistory(state);
            for (uint kind = 0; kind < 8; kind++)
            {
                var days = I32(sec21, 0x00c + (int)kind * 4);
                if (days >= 0 && days <= 365000)
                    globalHistory.Record(kind, epoch.AddDays(days));
            }
            var girlHistory = new LovePlusLoverEventDateHistory(state);
            for (uint girl = 0; girl < 3; girl++)
            {
                for (uint kind = 0; kind < 8; kind++)
                {
                    var days = I32(sec21, 0x02c + (int)(girl * 8 + kind) * 4);
                    if (days >= 0 && days <= 365000)
                        girlHistory.Record(girl, kind, epoch.AddDays(days));
                }
            }
        }

        private static void ImportWebAndGuide(ReadOnlySpan<byte> sec22, ScenarioGameState state, ref LovePlusGuideState guide)
        {
            if (sec22.Length >= 0x12d && U32(sec22, 0x118) == 1u)
            {
                var newFlags = sec22[0x11c];
                var packedDates = new uint[4];
                for (var page = 0; page < 4; page++)
                {
                    var p = 0x11d + page * 4;
                    packedDates[page] = (uint)U16(sec22, p) | ((uint)sec22[p + 2] << 16) | ((uint)sec22[p + 3] << 24);
                }
                new LovePlusLocalWebReadState(state).RestoreNative(newFlags, packedDates);
            }
            if (sec22.Length >= 0x141 + LovePlusGuideState.BankBytes && U32(sec22, 0x13d) == 1u)
            {
                guide = LovePlusGuideState.Restore(new LovePlusGuideSnapshot
                {
                    version = 1,
                    banks = sec22.Slice(0x141, LovePlusGuideState.BankBytes).ToArray()
                });
            }
        }

        private static bool HasNonZeroByte(ReadOnlySpan<byte> bytes)
        {
            for (var i = 0; i < bytes.Length; i++)
                if (bytes[i] != 0) return true;
            return false;
        }

        private static LovePlusLoverTravelSnapshot ReadTravel(LovePlusOriginal3dsArchive archive, int slot, int girl, ScenarioGameState state)
        {
            var common = archive.Common(3).Span;
            var result = LovePlusLoverTravelState.CreateNew().CaptureSnapshot();
            //429b18 passes savedata3+184 to 42bd30. The first three
            //16-byte bit banks contain the 85 qualifying flags for each girl.
            if (U32(common, 0x184) == 1)
                for (var girlIndex = 0; girlIndex < 3; girlIndex++)
                {
                    var bits = common.Slice(0x188 + girlIndex * 0x10, 11);
                    for (var index = 0; index < 10; index++) result.original_gallery_unlocked |= bits[index] != 0;
                    result.original_gallery_unlocked |= (bits[10] & 0x1f) != 0;
                }
            if (U32(common, 0x412) == 3)
            {
                for (var index = 0; index < result.records.Length; index++)
                {
                    var row = common.Slice(0x416 + index * 0x302, 0x302);
                    if (row[0] != 0) result.records[index] = ReadTrip(row, index / 6);
                }
            }
            if (!archive.HasActiveTrip(slot)) return result;
            var active = archive.Section(slot, 24).Span;
            var indexInGirl = state.ReadU8Flag(0x04000889);
            if (girl < 0 || indexInGirl >= 6 || result.records[girl * 6 + (int)indexInGirl].status != 1 ||
                result.records[girl * 6 + (int)indexInGirl].kind != state.ReadU8Flag(0x0400083b))
                throw new InvalidDataException("进行中的旅行与原版旅行记录不匹配。请在旅行结束后保存并重新导出。");
            result.current_started = ClockText(RequiredClock(active, 4));
            result.current_token = BinaryPrimitives.ReadUInt64LittleEndian(active.Slice(0x10, 8));
            return result;
        }

        private static LovePlusLoverTravelRecordSnapshot ReadTrip(ReadOnlySpan<byte> row, int girl)
        {
            if (row[4] > 50 || row[5] > 36) throw new InvalidDataException("原版旅行记录的事件或输入数量无效。");
            var name = row.Slice(0x2d3);
            var calling = new LovePlusPlayerCallingNameArchive
            {
                codes = new uint[5], kind = U32(name, 0x18), custom_24 = name[0x1c],
                custom_28 = U32(name, 0x1d), custom_2c = name[0x21], custom_2d = name[0x22]
            };
            for (var i = 0; i < calling.codes.Length; i++) calling.codes[i] = U32(name, 4 + i * 4);
            var profile = ReadProfile(row.Slice(0x20d, 0xc6), unchecked((int)calling.codes[0]), unchecked((int)calling.codes[1]));
            var primary = ReadFashion(row.Slice(0x36, 0x39));
            var result = new LovePlusLoverTravelRecordSnapshot
            {
                status = row[0], kind = row[1], heroine_calling_name = row[2], flags = row[3],
                started = ClockText(RequiredClock(row, 0x2a)), original_profile_only = true, calling_names = calling,
                context = new LovePlusLoverDiaryContextSnapshot { girl = girl, record_50 = row[2], profile = profile.CaptureSnapshot(), calling_names = calling },
                primary = primary.IsValid ? primary : null,
                outfits = new[] { ReadFashion(row.Slice(0x6f, 0x39)), ReadFashion(row.Slice(0xa8, 0x39)) },
                locations = row.Slice(6, row[5]).ToArray(), events = new LovePlusLoverTravelEventSnapshot[row[4]]
            };
            for (var i = 0; i < result.events.Length; i++)
            {
                var entry = row.Slice(0xe1 + i * 6, 6);
                result.events[i] = new LovePlusLoverTravelEventSnapshot
                { second_day = entry[0], hour = entry[1], minute = entry[2], location_offset = entry[3], script_index = U16(entry, 4) };
            }
            return result;
        }

        private static LovePlusCoordinateAppearance ReadFashion(ReadOnlySpan<byte> row)
        {
            var result = new LovePlusCoordinateAppearance
            {
                Hair = I16(row, 32), HairVariant = U16(row, 34), Color = new uint[] { row[36], row[37], row[38] },
                SuntanMode = row[39], SuntanStrength = row[40], ColorKind = row[41]
            };
            for (var i = 0; i < 4; i++) { result.Cloth[i] = I16(row, i * 3); result.Variants[i] = row[i * 3 + 2]; }
            for (var i = 0; i < 3; i++) result.GeneratedItems[i] = I16(row, 12 + i * 2);
            for (var i = 0; i < 7; i++) result.Items[i] = I16(row, 18 + i * 2);
            return result;
        }

        private static DateTime RequiredClock(ReadOnlySpan<byte> bytes, int offset) =>
            Clock(bytes, offset) ?? throw new InvalidDataException("原版存档缺少有效的日期。");
        private static DateTime? Clock(ReadOnlySpan<byte> bytes, int offset)
        {
            var row = bytes.Slice(offset, 12);
            var year = I32(row, 0);
            int month = row[4], day = row[5], hour = row[7], minute = row[8], second = row[9], ms = U16(row, 10);
            if (year < 1900 || year > 9999 || month < 1 || month > 12 || day < 1 ||
                day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59 || second > 59 || ms > 999)
                return null;
            return new DateTime(year, month, day, hour, minute, second, ms);
        }

        private static string ClockText(DateTime date) => date.ToString("O", CultureInfo.InvariantCulture);
        private static string DayText(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        private static string Utf8(ReadOnlySpan<byte> row)
        {
            var end = row.IndexOf((byte)0);
            return StrictUtf8.GetString((end < 0 ? row : row.Slice(0, end)).ToArray());
        }
        private static bool Bit(ReadOnlySpan<byte> bytes, int offset, int bit) =>
            (bytes[offset + (bit >> 3)] & (1 << (bit & 7))) != 0;
        private static short I16(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(offset, 2));
        private static ushort U16(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(offset, 2));
        private static int I32(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(offset, 4));
        private static uint U32(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset, 4));
        private static long I64(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadInt64LittleEndian(bytes.Slice(offset, 8));
        private static ulong U64(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt64LittleEndian(bytes.Slice(offset, 8));
    }
}
