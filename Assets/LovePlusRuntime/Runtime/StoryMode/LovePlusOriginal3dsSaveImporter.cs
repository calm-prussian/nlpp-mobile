using System;
using System.Buffers.Binary;
using System.Collections.Generic;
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
        private static readonly UTF8Encoding LossyUtf8 = new UTF8Encoding(false, false);
        private static readonly string[] Birthplaces = LovePlusPlayerProfileCatalog.BirthplaceRegions
            .SelectMany(region => region.Birthplaces).ToArray();

        internal static LovePlusSaveDocument Convert(LovePlusOriginal3dsArchive archive, int slot, LovePlusJsonSaveStore store) =>
            ConvertCore(archive, slot, store, null);

        internal static LovePlusSaveDocument ConvertCore(LovePlusOriginal3dsArchive archive, int slot,
            LovePlusJsonSaveStore store, List<string> warnings)
        {
            if (!archive.IsOccupied(slot)) throw new InvalidDataException("原版存档位为空。");
            var mode = archive.RelationshipMode(slot);
            if (mode != 1 && mode != 2 && mode != 3)
                throw new InvalidDataException("请在原版的朋友模式、恋人模式或回想模式保存后，再重新导出。");

            var header = archive.Section(slot, 0).Span;
            var retrospectActive = header[0x51];
            var retrospectCount = U16(header, 0x52);
            // 004a3d34 sets header+0x51=1 and mode=3 on Retrospect entry; when switching back
            // to normal Lover Mode at FileSelect before finishing Retrospect, 004a33d8 -> 00268ddc
            // restores mode=2 while keeping header+0x51=1 so Section 18 remains resumable.
            if (mode == 1 && retrospectActive != 0)
            {
                retrospectActive = 0;
                AddWarning(warnings, "朋友档中的异常回想标记已重置");
            }
            else if (mode == 3 && retrospectActive == 0)
            {
                if (archive.HasSection(slot, 18) && HasNonZeroByte(archive.Section(slot, 18).Span))
                {
                    retrospectActive = 1;
                    AddWarning(warnings, "回想进行标记缺失，已按回想存档恢复");
                }
                else
                {
                    mode = 2;
                    AddWarning(warnings, "回想分支为空，已按恋人模式导入");
                }
            }
            var hasLover = mode == 2 || mode == 3;

            var profileBytes = archive.Section(slot, 2).Span;
            var player = archive.Section(slot, 3).Span;
            var statistics = archive.Section(slot, 6).Span;
            var relationships = archive.Section(slot, 12).Span;
            if (!archive.HasSection(slot, 2) || U32(profileBytes, 0) != 1u)
                AddWarning(warnings, "玩家资料段缺失或异常，已使用默认资料补齐");
            if (!archive.HasSection(slot, 3))
                AddWarning(warnings, "玩家状态段缺失或异常，部分能力与金币按默认值恢复");

            var rawOpening = Clock(header, 0x0c);
            if (!rawOpening.HasValue) AddWarning(warnings, "开档时间缺失，已使用备用时间恢复");
            var opening = rawOpening
                ?? (archive.HasSection(slot, 1) ? Clock(archive.Section(slot, 1).Span, 0x1a) : null)
                ?? Clock(header, 0x18)
                ?? Clock(profileBytes, 0x9a)
                ?? new DateTime(2014, 4, 1, 9, 0, 0);
            var saved = (archive.HasSection(slot, 1) ? Clock(archive.Section(slot, 1).Span, 0x1a) : null)
                ?? Clock(header, 0x18) ?? opening;
            var observed = (hasLover ? Clock(header, 0x30) : Clock(header, 0x18)) ?? saved;
            var profile = ReadProfile(profileBytes, I32(player, 0x281), I32(player, 0x285), warnings);
            var rawDays = archive.ProgressDay(slot);
            uint days;
            if (rawDays == 0 || rawDays > LovePlusProgressDayCounterState.Maximum)
            {
                days = rawDays == 0 ? 1u : LovePlusProgressDayCounterState.Maximum;
                AddWarning(warnings, "进度天数缺失或超出范围，已自动修正");
            }
            else
            {
                days = rawDays;
            }

            // Session constructors initialize the real runtime owners without publishing a save.
            var stage = LovePlusPersistentSession.CreateImportStage(store, profile, opening);
            stage.StoryMode.BeginOpening();
            if (hasLover || header[6] != 0) stage.StoryMode.CompleteOpening();
            var state = stage.ScenarioState;
            ImportScriptBanks(
                archive.HasSection(slot, 8) ? archive.Section(slot, 8).Span : ReadOnlySpan<byte>.Empty,
                archive.HasSection(slot, 9) ? archive.Section(slot, 9).Span : ReadOnlySpan<byte>.Empty,
                state, warnings);
            new LovePlusRetrospectProgress(state).RestoreNative(retrospectActive, retrospectCount);
            state.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, days);
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var axis = 0; axis < 4; axis++)
                abilities.Set(axis, ClampShort(I16(player, 0x0c + axis * 0x0e), 0, 9999));
            SetImportedPlayerEventCounter(state, I32(player, 0x2d8));
            var guide = stage.Guide;
            if (archive.HasSection(slot, 22))
            {
                TryRunOptional(warnings, "特殊物品与指南数据异常，已跳过", () =>
                {
                    var section22 = archive.Section(slot, 22).Span;
                    ImportSpecialItems(section22, state);
                    ImportSpecialItemExtras(section22, state);
                    ImportWebAndGuide(section22, state, ref guide);
                });
            }
            var items = archive.HasSection(slot, 7) ? archive.Section(slot, 7).Span : ReadOnlySpan<byte>.Empty;
            if (!items.IsEmpty)
            {
                TryRunOptional(warnings, "部分道具修正数据异常，已跳过", () =>
                {
                    var itemSpan = archive.Section(slot, 7).Span;
                    ImportAbilityModifiers(itemSpan, state);
                    if (!hasLover && itemSpan.Length >= 0x13a1 && U16(itemSpan, 0) == 5)
                    {
                        ImportCoupons(itemSpan, state);
                        ImportSharedStockAndPledges(itemSpan, null, state);
                    }
                });
            }
            TryRunOptional(warnings, "相机或互动统计数据异常，已跳过", () =>
            {
                var playerSpan = archive.Section(slot, 3).Span;
                ImportCameraEquipment(playerSpan, state);
                ImportPlayerKissAndContact(playerSpan, state);
                if (archive.HasSection(slot, 6))
                    ImportLoverStatistics(archive.Section(slot, 6).Span, state);
            });
            TryRunOptional(warnings, "部分时效标志异常，已跳过", () =>
            {
                var sec10 = archive.HasSection(slot, 10) ? archive.Section(slot, 10).Span : ReadOnlySpan<byte>.Empty;
                ImportTimeFlags(sec10, state, days, observed, mode == 1);
            });
            if (archive.HasSection(slot, 11))
                TryRunOptional(warnings, "部分 TODO 任务记录异常，已跳过",
                    () => ImportQuests(archive.Section(slot, 11).Span, state, zeroBasedFriendCalendar: mode == 1));
            if (archive.HasSection(slot, 14))
                TryRunOptional(warnings, "城镇地点历史数据异常，已跳过",
                    () => ImportTown(archive.Section(slot, 14).Span, state));
            var mailSection = archive.HasSection(slot, 15) ? archive.Section(slot, 15).Span : ReadOnlySpan<byte>.Empty;
            if (archive.HasSection(slot, 21))
            {
                TryRunOptional(warnings, "事件历史统计异常，已跳过", () =>
                {
                    var s21 = archive.Section(slot, 21).Span;
                    var s15 = archive.HasSection(slot, 15) ? archive.Section(slot, 15).Span : ReadOnlySpan<byte>.Empty;
                    ImportEventHistory(s21, state);
                    ImportEventHistoryExtended(s21, s15, state);
                });
            }
            if (archive.HasSection(slot, 1))
                TryRunOptional(warnings, "前作继承履历子段异常，已跳过",
                    () => LovePlusPredecessorSaveTransfer.ImportSection01History(archive.Section(slot, 1).Span, state));
            if (archive.HasSection(slot, 20))
                ImportSection20Raw(archive.Section(slot, 20).Span, state);
            if (archive.HasSection(slot, 13))
                TryRunOptional(warnings, "房间壁纸或主页控制记录异常，已跳过",
                    () => ImportSection13(archive.Section(slot, 13).Span, state));

            var progression = stage.Progression.CaptureSnapshot();
            // Profile writer/reader +0x92 -> original Profile RAM +0x30.
            // Keep the room number; its background uses this game's own resources.
            var roomStyle = U32(profileBytes, 0x92);
            if (roomStyle > 2)
            {
                roomStyle = 0;
                AddWarning(warnings, "房型编号超出范围，已重置为默认房型");
            }
            progression.opening_profile.room_style = (int)roomStyle;
            var calendarDate = LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(opening,
                mode == 1 ? checked((int)days - 1) : 0);
            progression.calendar = new LovePlusCalendarState(mode == 1 ? checked((int)days - 1) : 0,
                originalDate: calendarDate).CaptureSnapshot();
            if (mode == 1 && header[0x4c] < 7) progression.calendar.friend_day_kind_plus_one = header[0x4c] + 1;
            if (mode == 1 && archive.HasSection(slot, 5))
            {
                TryRunOptional(warnings, "前一日朋友日程记录异常，已跳过", () =>
                {
                    var previousSchedule = ImportPreviousScheduleGrades(archive.Section(slot, 5).Span, checked((int)days - 2));
                    if (previousSchedule != null) progression.friend_schedule_history = previousSchedule;
                });
            }
            progression.player_active = new LovePlusPlayerActiveSnapshot
            {
                current = Math.Max(0, I32(player, 0x33c)),
                base_maximum = Math.Max(0, I32(player, 0x340)),
                relationship_bonus = I32(player, 0x344),
                daily_bonus = I32(player, 0x348),
                value_20 = I32(player, 0x34c),
                value_24 = I32(player, 0x350),
                daily_flags = U32(player, 0x354)
            };
            var loginClock = archive.HasSection(slot, 6) ? Clock(statistics, 0x3d) : null;
            if (loginClock.HasValue)
                progression.login_day_counter = new LovePlusLoginDayCounterSnapshot
                { value = U32(statistics, 0x39), last_observed_date = DayText(loginClock.Value) };

            for (var girl = 0; girl < 3; girl++)
            {
                var friend = relationships.Slice(8 + girl * 0xaf, 0xaf);
                ImportFriend(friend, progression.relationships[girl], girl, warnings);
                LovePlusLoverHerNameSession.RestoreFriendName(state, girl, friend[0x2f]);
            }
            var confession = Clock(profileBytes, 0x9a);
            progression.profile_native_date = confession.HasValue ? ClockText(confession.Value) : null;
            progression.profile_girl = U32(profileBytes, 0x96);

            if (hasLover)
            {
                var profileGirl = I32(profileBytes, 0x96);
                var recordGirl = relationships[0x215 + 0x0c];
                int girl;
                if (profileGirl is >= 0 and <= 2)
                {
                    girl = profileGirl;
                    if (recordGirl != girl && recordGirl <= 2)
                        AddWarning(warnings, "资料与恋人记录的角色编号不一致，已按玩家资料恢复");
                }
                else if (recordGirl <= 2)
                {
                    girl = recordGirl;
                    progression.profile_girl = (uint)girl;
                    AddWarning(warnings, "资料中的告白对象缺失，已按恋人记录恢复");
                }
                else
                {
                    throw new InvalidDataException("原版恋人档缺少有效的告白对象。");
                }

                if (!confession.HasValue)
                {
                    confession = opening <= observed ? opening : observed;
                    progression.profile_native_date = ClockText(confession.Value);
                    AddWarning(warnings, "告白日期缺失，已使用开档日期恢复");
                }
                var loverObserved = observed;
                if (loverObserved.Date < confession.Value.Date)
                {
                    loverObserved = confession.Value;
                    AddWarning(warnings, "存档更新日期早于告白日，已对齐至告白日");
                }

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
                    archive.HasSection(slot, 16) ? archive.Section(slot, 16).Span : ReadOnlySpan<byte>.Empty,
                    state, girl, loverObserved, progression.lover_mode, warnings);
                if (!items.IsEmpty)
                    TryRunOptional(warnings, "恋人共享库存与誓约异常，已跳过",
                        () => ImportSharedStockAndPledges(archive.Section(slot, 7).Span, progression.lover_mode.inventory, state));
                TryRunOptional(warnings, "恋人外观或好感明细异常，已跳过部分外观历史",
                    () => ImportLoverRecordDetails(archive.Section(slot, 12).Span.Slice(0x215), state, progression.lover_mode));
                if (archive.HasSection(slot, 17))
                    TryRunOptional(warnings, "恋人约会/电话统计异常，已跳过",
                        () => ImportSection17(archive.Section(slot, 17).Span, state));
                if (archive.HasSection(slot, 23))
                    TryRunOptional(warnings, "小游戏记录异常，已跳过",
                        () => ImportMinigames(archive.Section(slot, 23).Span, state));
                stage.StoryMode.CompleteFriendMode();
                stage.StoryMode.EnterLoverHome();
                var calendarObserved = Clock(header, 0x18) ?? loverObserved;
                if (calendarObserved.Date < confession.Value.Date) calendarObserved = loverObserved;
                stage.StoryMode.InitializeLoverDay(loverObserved, calendarObserved, days);
                var relationshipDays = archive.HasSection(slot, 6) ? U32(statistics, 4) : 0u;
                if (relationshipDays > 0x3fffffffu)
                {
                    relationshipDays = 0x3fffffffu;
                    AddWarning(warnings, "交往天数超出范围，已截断至上限");
                }
                var clockKey = LovePlusLoverStatisticsState.ClockTotalsKnownKey;
                state.WriteNativeValue(clockKey + 1, relationshipDays);
                state.WriteNativeValue(clockKey, state.ReadNativeValue(clockKey) | 1u);
                if (header[0x68] != 0)
                {
                    var syncPrev = Clock(header, 0x30) ?? loverObserved;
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

            if (archive.IsPredecessorArchive)
            {
                var transferGirl = hasLover
                    ? (progression.lover_mode?.girl_id ?? -1)
                    : progression.opening_profile.character;
                var transferFriendship = hasLover && progression.lover_mode?.friendship.HasValue == true
                    ? (uint)Math.Max(0, progression.lover_mode.friendship.Value)
                    : 0u;
                var transferDays = hasLover && archive.HasSection(slot, 6)
                    ? (int)Math.Min(0x3fffffffu, U32(statistics, 4))
                    : (int)days;
                LovePlusPredecessorSaveTransfer.ApplyPredecessorTransferRewards(
                    state,
                    progression.lover_mode?.inventory,
                    saved,
                    transferGirl,
                    transferDays,
                    transferFriendship,
                    fromNewLovePlus3ds: true);
            }

            var mailFallbackGirl = hasLover
                ? (progression.lover_mode?.girl_id is >= 0 and < 3 ? progression.lover_mode.girl_id : 0)
                : (progression.opening_profile.character is >= 0 and < 3 ? progression.opening_profile.character : 0);
            TryRunOptional(warnings, "邮件数据异常，已跳过邮件箱", () =>
            {
                var s15 = archive.HasSection(slot, 15) ? archive.Section(slot, 15).Span : ReadOnlySpan<byte>.Empty;
                ImportMail(s15, progression.friend_mode, state, observed, mailFallbackGirl, warnings);
            });

            if (mode == 3 || (mode == 2 && (retrospectActive != 0 || retrospectCount > 0)))
            {
                if (!archive.HasSection(slot, 18))
                {
                    ResetSkippedRetrospect(state, progression, ref mode, warnings, "缺少回想私有数据文件，已跳过回想分支");
                }
                else
                {
                    try
                    {
                        progression.retrospect = new LovePlusRetrospectSnapshot
                        {
                            active = false,
                            inactive = ImportRetrospectOwner(archive.Section(slot, 18).Span, header, mailSection,
                                progression.friend_mode, store, saved, retrospectActive != 0, mailFallbackGirl, warnings)
                        };
                    }
                    catch (Exception ex) when (IsRecoverableImportError(ex))
                    {
                        ResetSkippedRetrospect(state, progression, ref mode, warnings, "回想分支数据异常，已跳过回想分支并保留恋人主档");
                    }
                }
            }
            var story = stage.StoryMode.CaptureSnapshot();
            if (mode == 1 && archive.HasSection(slot, 4))
            {
                var friendDayKind = header[0x4c] < 7 ? (int)header[0x4c] : 0;
                TryRunOptional(warnings, "当天朋友日程记录异常，已重置为排程阶段", () =>
                {
                    var currentSchedule = ImportCurrentFriendSchedule(
                        archive.Section(slot, 4).Span,
                        checked((int)days - 1),
                        friendDayKind,
                        out var nextDayPart,
                        out var importedPhase);
                    if (currentSchedule != null)
                    {
                        story.current_day_schedule = currentSchedule;
                        story.phase = checked((int)importedPhase);
                        progression.calendar.day_part = nextDayPart;
                    }
                });
            }
            if (hasLover && (archive.HasSection(slot, 4) || archive.HasSection(slot, 5)))
            {
                TryRunOptional(warnings, "恋人日程缓存异常，已跳过", () =>
                {
                    var curPlan = archive.HasSection(slot, 4) ? archive.Section(slot, 4).Span : ReadOnlySpan<byte>.Empty;
                    var prevPlan = archive.HasSection(slot, 5) ? archive.Section(slot, 5).Span : ReadOnlySpan<byte>.Empty;
                    ImportLoverSchedulePlans(curPlan, prevPlan, story, state);
                });
            }
            story.lover_travel = ReadTravel(archive, slot, progression.lover_mode?.girl_id ?? -1, state, warnings);
            if (hasLover && archive.HasSdBank(slot, LovePlusOriginal3dsArchive.SdBank.Diary))
            {
                TryRunOptional(warnings, "SD 日记数据损坏，已跳过日记", () =>
                {
                    story.lover_diary = ReadSdDiariesTolerant(
                        archive.ReadSdBank(slot, LovePlusOriginal3dsArchive.SdBank.Diary),
                        observed, out var currentDiary, warnings);
                    story.lover_current_diary = currentDiary ?? story.lover_current_diary;
                    story.lover_diary_separated = true;
                });
            }
            var savedAt = new DateTimeOffset(saved);
            var document = LovePlusSaveCodec.Capture(LovePlusProgressionState.FromSnapshot(progression), state, 1,
                savedAt, LovePlusStoryModeState.FromSnapshot(story), guide);
            document.story_session_recovery = ReadStorySessionRecovery(header, state, savedAt, progression.lover_mode?.girl_id ?? -1);
            // The disk stores all eight entries newest first, including any empty tail.
            if (archive.HasSection(slot, 3))
            {
                for (var index = 0; index < document.scenario_state.encounter_log.Length; index++)
                    document.scenario_state.encounter_log[index] = unchecked((sbyte)player[0x370 + index]);
            }
            LovePlusSaveCodec.Restore(document);
            return document;
        }

        private static void ResetSkippedRetrospect(ScenarioGameState state, LovePlusProgressionSnapshot progression,
            ref int mode, List<string> warnings, string warning)
        {
            progression.retrospect = null;
            new LovePlusRetrospectProgress(state).RestoreNative(0, 0);
            if (mode == 3 && progression.lover_mode != null)
            {
                progression.lover_mode.native_mode = 2;
                mode = 2;
            }
            AddWarning(warnings, warning);
        }

        private static void AddWarning(List<string> warnings, string message)
        {
            if (warnings == null || string.IsNullOrWhiteSpace(message)) return;
            if (!warnings.Contains(message)) warnings.Add(message);
        }

        private static bool IsRecoverableImportError(Exception exception) =>
            exception is InvalidDataException or FormatException or ArgumentException or IndexOutOfRangeException or OverflowException;

        private static void TryRunOptional(List<string> warnings, string warningMessage, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) when (IsRecoverableImportError(ex))
            {
                AddWarning(warnings, warningMessage);
            }
        }

        private static short ClampShort(short value, short min, short max) =>
            value < min ? min : (value > max ? max : value);

        private static int ClampInt(int value, int min, int max) =>
            value < min ? min : (value > max ? max : value);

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
            LovePlusJsonSaveStore store, DateTime fallbackClock, bool activeAttempt,
            int fallbackGirl = 0, List<string> warnings = null)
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
            var normalizedDays = retroDays == 0 ? 1u : Math.Min(retroDays, LovePlusProgressDayCounterState.Maximum);
            if (activeAttempt && (retroDays == 0 || retroDays > LovePlusProgressDayCounterState.Maximum))
                AddWarning(warnings, "回想进度天数超出范围，已自动修正");
            var planClock = Clock(retroPlan, 4) ?? Clock(header, 0x18) ?? fallbackClock;
            var retroProfile = ReadProfile(retroProfileBytes, I32(retroPlayer, 0x281), I32(retroPlayer, 0x285), warnings);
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
            for (var axis = 0; axis < 4; axis++)
                abilities.Set(axis, ClampShort(I16(retroPlayer, 0x0c + axis * 0x0e), 0, 9999));
            SetImportedPlayerEventCounter(retroState, I32(retroPlayer, 0x2d8));
            ImportCameraEquipment(retroPlayer, retroState);
            ImportPlayerKissAndContact(retroPlayer, retroState);
            ImportLoverStatistics(retroStats, retroState);
            var p = stage.Progression.CaptureSnapshot();
            var roomStyle = U32(retroProfileBytes, 0x92);
            if (roomStyle > 2) roomStyle = 0;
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
                current = Math.Max(0, I32(retroPlayer, 0x33c)),
                base_maximum = Math.Max(0, I32(retroPlayer, 0x340)),
                relationship_bonus = I32(retroPlayer, 0x344),
                daily_bonus = I32(retroPlayer, 0x348),
                value_20 = I32(retroPlayer, 0x34c),
                value_24 = I32(retroPlayer, 0x350),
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
            ImportRetrospectMail(mailBytes, p.friend_mode, normalMail, fallbackGirl, warnings);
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
            wallet.balance = wallet.previousBalance = ClampInt(I32(retroPlayer, 0x2b0), 0, 100000000);
            wallet.maximumBalance = ClampInt(I32(retroPlayer, 0x2b8), 0, 100000000);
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

        private static LovePlusPlayerProfile ReadProfile(ReadOnlySpan<byte> row, int familyCode, int givenCode,
            List<string> warnings = null)
        {
            var adjusted = false;
            int birthplaceIndex = I16(row, 0x90);
            string birthplace;
            if (birthplaceIndex >= 0 && birthplaceIndex < Birthplaces.Length)
            {
                birthplace = Birthplaces[birthplaceIndex];
            }
            else
            {
                birthplace = "東京都";
                adjusted = true;
            }

            var familyName = SanitizeProfileText(row.Slice(0x14, 16), LovePlusPlayerProfile.MaximumNameTextElements,
                "プレイヤー", ref adjusted);
            var givenName = SanitizeProfileText(row.Slice(4, 16), LovePlusPlayerProfile.MaximumNameTextElements,
                "プレイヤー", ref adjusted);
            var familyReading = SanitizeProfileText(row.Slice(0x44, 32), LovePlusPlayerProfile.MaximumNameTextElements,
                "ぷれいやー", ref adjusted);
            var givenReading = SanitizeProfileText(row.Slice(0x24, 32), LovePlusPlayerProfile.MaximumNameTextElements,
                "ぷれいやー", ref adjusted);
            var handleName = SanitizeProfileText(row.Slice(0x64, 28), LovePlusPlayerProfile.MaximumHandleNameTextElements,
                null, ref adjusted);

            int birthMonth = row[0x84];
            int birthDay = row[0x85];
            if (birthMonth < 1 || birthMonth > 12 || birthDay < 1 || birthDay > DateTime.DaysInMonth(2024, birthMonth))
            {
                birthMonth = 1;
                birthDay = 1;
                adjusted = true;
            }

            var rawBlood = I32(row, 0x8c) + 1;
            int bloodType;
            if (rawBlood >= (int)LovePlusBloodType.A && rawBlood <= (int)LovePlusBloodType.AB)
            {
                bloodType = rawBlood;
            }
            else
            {
                bloodType = (int)LovePlusBloodType.A;
                adjusted = true;
            }

            if (adjusted)
                AddWarning(warnings, "部分玩家资料字段超出范围或过长，已自动修正");

            return LovePlusPlayerProfile.FromSnapshot(new LovePlusPlayerProfileSnapshot
            {
                family_name = familyName,
                given_name = givenName,
                family_name_reading = familyReading,
                given_name_reading = givenReading,
                family_name_reading_code = familyCode,
                given_name_reading_code = givenCode,
                handle_name = handleName,
                birth_month = birthMonth,
                birth_day = birthDay,
                blood_type = bloodType,
                birthplace = birthplace
            });
        }

        private static string SanitizeProfileText(ReadOnlySpan<byte> rawBytes, int maxElements,
            string emptyFallback, ref bool adjusted)
        {
            var end = rawBytes.IndexOf((byte)0);
            var slice = (end < 0 ? rawBytes : rawBytes.Slice(0, end)).ToArray();
            string decoded;
            try
            {
                decoded = StrictUtf8.GetString(slice);
            }
            catch (DecoderFallbackException)
            {
                decoded = LossyUtf8.GetString(slice).Replace("\uFFFD", "");
                adjusted = true;
            }
            var sb = new StringBuilder(decoded.Length);
            foreach (var ch in decoded)
            {
                var cat = char.GetUnicodeCategory(ch);
                if (char.IsControl(ch) || cat == UnicodeCategory.LineSeparator || cat == UnicodeCategory.ParagraphSeparator)
                {
                    adjusted = true;
                    continue;
                }
                sb.Append(ch);
            }
            var trimmed = sb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                if (emptyFallback != null) adjusted = true;
                return emptyFallback;
            }
            var info = new StringInfo(trimmed);
            if (info.LengthInTextElements > maxElements)
            {
                adjusted = true;
                return info.SubstringByTextElements(0, maxElements);
            }
            return trimmed;
        }

        private static void ImportFriend(ReadOnlySpan<byte> row, LovePlusRelationshipSnapshot target, int girl,
            List<string> warnings = null)
        {
            if (row[0x0c] != girl && HasNonZeroByte(row))
                AddWarning(warnings, "朋友关系记录的角色编号异常，已按槽位顺序恢复");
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
            var natural = girl == 2 ? 2 : 3;
            var result = LovePlusNativePersonalityState.CreateFriend((uint)girl);
            result.change = row[0x0d] < 5 ? row[0x0d] : (byte)0;
            result.first = ClampShort(I16(row, 0x12), 0, 255);
            result.previous_first = ClampShort(I16(row, 0x14), 0, 255);
            result.second = ClampShort(I16(row, 0x16), 0, 255);
            result.previous_second = ClampShort(I16(row, 0x18), 0, 255);
            result.kind = row[0x1a] < 4 ? row[0x1a] : natural;
            result.pending = row[0x1b] < 4 ? row[0x1b] : natural;
            return result;
        }

        private static void ImportLover(ReadOnlySpan<byte> row, ReadOnlySpan<byte> player, ReadOnlySpan<byte> items,
            ReadOnlySpan<byte> appointments, ScenarioGameState state, int girl, DateTime observed,
            LovePlusLoverModeSnapshot target, List<string> warnings = null)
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
            target.friendship = ClampInt(I32(row, 0x97), 0, 0x183b2);
            target.last_update_date = DayText(observed);
            target.wallet.balance = target.wallet.previousBalance = ClampInt(I32(player, 0x2b0), 0, 100000000);
            target.wallet.maximumBalance = ClampInt(I32(player, 0x2b8), 0, 100000000);
            target.wallet.work_count_2c = player[0x2bc];
            if (items.Length >= 0x13a1 && U16(items, 0) == 5)
            {
                ImportInventory(items, target.inventory, state);
            }
            else if (!items.IsEmpty && HasNonZeroByte(items))
            {
                AddWarning(warnings, "道具库存版本异常，已使用空库存");
            }
            if (appointments.Length >= target.appointments.records.Length * 12)
            {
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
        }

        private static void ImportScriptBanks(ReadOnlySpan<byte> bits, ReadOnlySpan<byte> bytes,
            ScenarioGameState state, List<string> warnings = null)
        {
            if (bits.Length >= 0x1e4c && U32(bits, 0) == 10u)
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
            }
            else
            {
                AddWarning(warnings, "剧情 BIT 标志段缺失或版本异常，已跳过");
            }

            if (bytes.Length >= 0x2864 && U32(bytes, 0) == 5u)
            {
                var byteBanks = new (uint Key, int Offset, int Count)[]
                { (0x04000000, 4, 0x893), (0x01000000, 0x2804, 0x1b), (0x02000000, 0x2824, 0x1d), (0x03000000, 0x2844, 0x1a) };
                foreach (var bank in byteBanks)
                    for (var i = 0; i < bank.Count; i++)
                    {
                        uint key = bank.Key + (uint)i;
                        if (bytes[bank.Offset + i] != state.ReadU8Flag(key)) state.WriteU8Flag(key, bytes[bank.Offset + i]);
                    }
            }
            else
            {
                AddWarning(warnings, "剧情 U8 值段缺失或版本异常，已跳过");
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
                state.WriteNativeValue(LovePlusLoverCouponInventory.KnownKey + 0x10u + (uint)i, value);
            }
            for (var i = 0; i < 17; i++)
                state.WriteNativeValue(LovePlusLoverCouponInventory.KnownKey + 0x80u + (uint)i, 0x10000u | U16(bytes, 0x137f + i * 2));
            state.WriteNativeValue(LovePlusLoverCouponInventory.KnownKey, 1u);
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

        private static LovePlusLoverTravelSnapshot ReadTravel(LovePlusOriginal3dsArchive archive, int slot, int girl,
            ScenarioGameState state, List<string> warnings = null)
        {
            var result = LovePlusLoverTravelState.CreateNew().CaptureSnapshot();
            if (archive.HasCommon(3))
            {
                var common = archive.Common(3).Span;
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
                    var skippedTrips = 0;
                    for (var index = 0; index < result.records.Length; index++)
                    {
                        var row = common.Slice(0x416 + index * 0x302, 0x302);
                        if (row[0] == 0) continue;
                        try
                        {
                            result.records[index] = ReadTrip(row, index / 6);
                        }
                        catch (Exception ex) when (IsRecoverableImportError(ex))
                        {
                            skippedTrips++;
                            result.records[index] = new LovePlusLoverTravelRecordSnapshot();
                        }
                    }
                    if (skippedTrips > 0) AddWarning(warnings, $"跳过 {skippedTrips} 条异常旅行回忆");
                }
            }
            if (!archive.HasActiveTrip(slot)) return result;
            var active = archive.HasSection(slot, 24) ? archive.Section(slot, 24).Span : ReadOnlySpan<byte>.Empty;
            var startedClock = active.Length >= 0x18 ? Clock(active, 4) : null;
            var indexInGirl = state.ReadU8Flag(0x04000889);
            if (!startedClock.HasValue || girl < 0 || indexInGirl >= 6 ||
                result.records[girl * 6 + (int)indexInGirl].status != 1 ||
                result.records[girl * 6 + (int)indexInGirl].kind != state.ReadU8Flag(0x0400083b))
            {
                state.WriteU8Flag(0x0400083b, 0);
                state.WriteU8Flag(0x0400083c, 0);
                AddWarning(warnings, "进行中的旅行记录不完整，已返回日常房间");
                return result;
            }
            result.current_started = ClockText(startedClock.Value);
            result.current_token = BinaryPrimitives.ReadUInt64LittleEndian(active.Slice(0x10, 8));
            return result;
        }

        private static LovePlusLoverTravelRecordSnapshot ReadTrip(ReadOnlySpan<byte> row, int girl)
        {
            if (row[0] > 2 || row[1] < 1 || row[1] > 3 || row[4] > 50 || row[5] > 36)
                throw new InvalidDataException("原版旅行记录的状态、目的地或事件数量无效。");
            var name = row.Slice(0x2d3);
            var rawCallingKind = U32(name, 0x18);
            var calling = new LovePlusPlayerCallingNameArchive
            {
                codes = new uint[5], kind = rawCallingKind <= 4 ? rawCallingKind : 0u, custom_24 = name[0x1c],
                custom_28 = U32(name, 0x1d), custom_2c = name[0x21], custom_2d = name[0x22]
            };
            for (var i = 0; i < calling.codes.Length; i++) calling.codes[i] = U32(name, 4 + i * 4);
            var profile = ReadProfile(row.Slice(0x20d, 0xc6), unchecked((int)calling.codes[0]), unchecked((int)calling.codes[1]));
            var primary = ReadFashion(row.Slice(0x36, 0x39));
            var day1Outfit = ReadFashion(row.Slice(0x6f, 0x39));
            var day2Outfit = ReadFashion(row.Slice(0xa8, 0x39));
            if (!day1Outfit.IsValid || !day2Outfit.IsValid)
                throw new InvalidDataException("原版旅行记录缺少有效的服装快照。");
            var validEvents = new List<LovePlusLoverTravelEventSnapshot>(row[4]);
            for (var i = 0; i < row[4]; i++)
            {
                var entry = row.Slice(0xe1 + i * 6, 6);
                if (entry[0] > 1 || entry[1] >= 24 || entry[2] >= 60 || entry[3] > 36) continue;
                validEvents.Add(new LovePlusLoverTravelEventSnapshot
                { second_day = entry[0], hour = entry[1], minute = entry[2], location_offset = entry[3], script_index = U16(entry, 4) });
            }
            return new LovePlusLoverTravelRecordSnapshot
            {
                status = row[0], kind = row[1], heroine_calling_name = row[2], flags = (byte)(row[3] & 3),
                started = ClockText(RequiredClock(row, 0x2a)), original_profile_only = true, calling_names = calling,
                context = new LovePlusLoverDiaryContextSnapshot { girl = girl, record_50 = row[2], profile = profile.CaptureSnapshot(), calling_names = calling },
                primary = primary.IsValid ? primary : null,
                outfits = new[] { day1Outfit, day2Outfit },
                locations = row.Slice(6, row[5]).ToArray(), events = validEvents.ToArray()
            };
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
            // 3DS nn::fnd::DateTime::MAX_DATETIME (2189-12-31 23:59:59.999) is stored
            // as an uninitialized sentinel in unused Plan+4 clocks (e.g. section 18 retroPlan+4).
            if (year == 2189 && month == 12 && day == 31 && hour == 23 && minute == 59 && second == 59)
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
