using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusSpotBgmData
    {
        public const string ExactHostBindingStatus =
            "exact_arm_resolver_requires_explicit_original_host_binding";

        public string status;
        public int[] normal_background_spot_ids = Array.Empty<int>();
        public LovePlusSpotBgmAliasData[] aliases = Array.Empty<LovePlusSpotBgmAliasData>();
        public LovePlusSpotBgmPairData[] pair_rows = Array.Empty<LovePlusSpotBgmPairData>();
        public int[][] mode_override_spot_ranges = Array.Empty<int[]>();
        public uint[] mode_override_selectors = Array.Empty<uint>();
        public int[] generic_time_band_hour_starts = Array.Empty<int>();
        public int[] seasonal_time_band_thresholds = Array.Empty<int>();
        public LovePlusSpotBgmTodayData today_predicates;
        public LovePlusSpotScheduleData spot_schedule;
        public LovePlusSpotBgmWeekData[] week_cycle_rows =
            Array.Empty<LovePlusSpotBgmWeekData>();
        public LovePlusSpotBgmOpcodeData[] bgm_dynamic_opcodes =
            Array.Empty<LovePlusSpotBgmOpcodeData>();
        public LovePlusSpotBgmOpcodeData[] ambience_dynamic_opcodes =
            Array.Empty<LovePlusSpotBgmOpcodeData>();
        public Dictionary<string, string> input_boundary = new Dictionary<string, string>();

        private Dictionary<int, LovePlusSpotBgmPairData> pairsBySpot;

        internal void ValidateAndIndex(Func<uint, bool> selectorExists)
        {
            if (status != ExactHostBindingStatus || normal_background_spot_ids == null ||
                normal_background_spot_ids.Length != 1212 || aliases == null ||
                aliases.Length != 11 || pair_rows == null || pair_rows.Length != 668 ||
                mode_override_spot_ranges == null || mode_override_spot_ranges.Length != 4 ||
                mode_override_selectors == null || mode_override_selectors.Length != 3 ||
                generic_time_band_hour_starts == null ||
                generic_time_band_hour_starts.Length != 7 ||
                seasonal_time_band_thresholds == null ||
                seasonal_time_band_thresholds.Length != 12 ||
                today_predicates == null || spot_schedule == null ||
                week_cycle_rows == null || week_cycle_rows.Length != 52 ||
                bgm_dynamic_opcodes == null || bgm_dynamic_opcodes.Length != 13 ||
                ambience_dynamic_opcodes == null || ambience_dynamic_opcodes.Length != 29 ||
                input_boundary == null || input_boundary.Count != 8)
            {
                throw new FormatException(
                    "LovePlus sdBgmSpot data does not match the verified ARM resolver layout.");
            }
            for (var index = 0; index < generic_time_band_hour_starts.Length; index++)
            {
                var expected = new[] { 0, 5, 8, 12, 15, 18, 21 }[index];
                if (generic_time_band_hour_starts[index] != expected)
                {
                    throw new FormatException("LovePlus sdBgmSpot generic time bands differ.");
                }
            }
            for (var index = 0; index < aliases.Length; index++)
            {
                var alias = aliases[index];
                if (alias == null || alias.raw_first > alias.raw_last ||
                    (alias.resolver_step != 0 && alias.resolver_step != 1))
                {
                    throw new FormatException("LovePlus sdBgmSpot alias row is malformed.");
                }
            }
            foreach (var range in mode_override_spot_ranges)
            {
                if (range == null || range.Length != 2 || range[0] > range[1])
                {
                    throw new FormatException("LovePlus sdBgmSpot mode range is malformed.");
                }
            }

            pairsBySpot = new Dictionary<int, LovePlusSpotBgmPairData>(pair_rows.Length);
            foreach (var pair in pair_rows)
            {
                if (pair == null || !pairsBySpot.TryAdd(pair.resolver_spot_id, pair))
                {
                    throw new FormatException("LovePlus sdBgmSpot pair row is malformed.");
                }
                ValidateSource(pair.bgm_source, true, selectorExists);
                ValidateSource(pair.ambience_source, false, selectorExists);
            }
            for (var index = 0; index < week_cycle_rows.Length; index++)
            {
                var row = week_cycle_rows[index];
                if (row == null || row.week_cycle_index != index + 1 ||
                    row.bgm_opcode_2_selector_index < -1 ||
                    row.bgm_opcode_2_selector_index >= 12 ||
                    row.bgm_opcode_3_selector_index < 0 ||
                    row.bgm_opcode_3_selector_index >= 14)
                {
                    throw new FormatException("LovePlus sdBgmSpot week-cycle row is malformed.");
                }
            }
            ValidateOpcodes(bgm_dynamic_opcodes, 13, selectorExists);
            ValidateOpcodes(ambience_dynamic_opcodes, 29, selectorExists);
            ValidateOpcodeShapes();
            today_predicates.Validate();
            spot_schedule.ValidateAndIndex();
            if (mode_override_selectors[0] != uint.MaxValue)
            {
                throw new FormatException("LovePlus sdBgmSpot mode zero must use the pair table.");
            }
            ValidateDirectSelector(mode_override_selectors[1], selectorExists);
            ValidateDirectSelector(mode_override_selectors[2], selectorExists);
        }

        internal bool TryNormalizeAndFind(
            int rawSpotId,
            out int resolverSpotId,
            out LovePlusSpotBgmPairData pair)
        {
            EnsureIndexed();
            if (rawSpotId >= 10001 && rawSpotId <= 11015)
            {
                resolverSpotId = normal_background_spot_ids[rawSpotId - 10001];
            }
            else if (rawSpotId >= 20000 && rawSpotId <= 20196)
            {
                resolverSpotId = normal_background_spot_ids[1015 + rawSpotId - 20000];
            }
            else
            {
                resolverSpotId = rawSpotId;
                foreach (var alias in aliases)
                {
                    if (rawSpotId < alias.raw_first || rawSpotId > alias.raw_last)
                    {
                        continue;
                    }
                    resolverSpotId = alias.resolver_first +
                        (rawSpotId - alias.raw_first) * alias.resolver_step;
                    break;
                }
            }
            return pairsBySpot.TryGetValue(resolverSpotId, out pair);
        }

        internal int RootForSpot(int resolverSpotId)
        {
            EnsureIndexed();
            return spot_schedule.RootForSpot(resolverSpotId);
        }

        internal LovePlusSpotScheduleContext ScheduleContextForCurrentSpot(
            int resolverSpotId)
        {
            EnsureIndexed();
            return spot_schedule.ScheduleContextForCurrentSpot(resolverSpotId);
        }

        internal LovePlusSpotBgmOpcodeData BgmOpcode(int opcode) =>
            bgm_dynamic_opcodes[opcode];

        internal LovePlusSpotBgmOpcodeData AmbienceOpcode(int opcode) =>
            ambience_dynamic_opcodes[opcode];

        internal bool UsesModeOverride(int resolverSpotId)
        {
            foreach (var range in mode_override_spot_ranges)
            {
                if (resolverSpotId >= range[0] && resolverSpotId <= range[1])
                {
                    return true;
                }
            }
            return false;
        }

        private void EnsureIndexed()
        {
            if (pairsBySpot == null)
            {
                throw new InvalidOperationException(
                    "LovePlus sdBgmSpot data has not been validated and indexed.");
            }
        }

        private static void ValidateOpcodes(
            LovePlusSpotBgmOpcodeData[] rows,
            int count,
            Func<uint, bool> selectorExists)
        {
            for (var index = 0; index < count; index++)
            {
                var row = rows[index];
                if (row == null || row.opcode != index || string.IsNullOrWhiteSpace(row.action) ||
                    row.selectors == null || row.alternate_selectors == null)
                {
                    throw new FormatException("LovePlus sdBgmSpot opcode row is malformed.");
                }
                foreach (var selector in row.selectors)
                {
                    ValidateDirectOrStop(selector, selectorExists);
                }
                foreach (var selector in row.alternate_selectors)
                {
                    ValidateDirectOrStop(selector, selectorExists);
                }
            }
        }

        private void ValidateOpcodeShapes()
        {
            RequireOpcode(bgm_dynamic_opcodes[0], "stop_bgm", 0, 0, -1);
            RequireOpcode(bgm_dynamic_opcodes[1], "stop_bgm", 0, 0, -1);
            RequireOpcode(bgm_dynamic_opcodes[2], "select_by_week_cycle_field", 12, 0, -1);
            RequireOpcode(bgm_dynamic_opcodes[3], "select_by_week_cycle_field", 14, 0, -1);
            RequireOpcode(bgm_dynamic_opcodes[4], "select_by_opaque_query", 2, 0, -1);
            RequireOpcode(bgm_dynamic_opcodes[5], "select_by_month_quarter", 4, 0, -1);
            for (var opcode = 6; opcode <= 8; opcode++)
            {
                RequireOpcode(
                    bgm_dynamic_opcodes[opcode],
                    "select_sdBgmGirl_without_starting_playback",
                    0,
                    0,
                    opcode - 6);
            }
            RequireOpcode(bgm_dynamic_opcodes[9], "select_by_month_quarter", 4, 0, -1);
            for (var opcode = 10; opcode <= 12; opcode++)
            {
                RequireOpcode(
                    bgm_dynamic_opcodes[opcode],
                    "select_by_generic_time_band_group",
                    2,
                    0,
                    -1);
            }

            RequireOpcode(ambience_dynamic_opcodes[0], "stop_ambience", 0, 0, -1);
            var seasonalOpcodes = new[]
            {
                1, 2, 3, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 17, 23, 24, 26, 27
            };
            foreach (var opcode in seasonalOpcodes)
            {
                RequireOpcode(
                    ambience_dynamic_opcodes[opcode],
                    "select_by_seasonal_time_band",
                    3,
                    0,
                    -1);
            }
            RequireOpcode(
                ambience_dynamic_opcodes[4], "select_by_spot_schedule_state", 2, 0, -1);
            RequireOpcode(
                ambience_dynamic_opcodes[5],
                "select_by_seasonal_time_with_summer_day_override",
                4,
                0,
                -1);
            RequireOpcode(
                ambience_dynamic_opcodes[16],
                "select_by_seasonal_time_with_schedule_override",
                4,
                0,
                -1);
            RequireOpcode(
                ambience_dynamic_opcodes[18],
                "select_by_opaque_query_then_seasonal_time_band",
                3,
                3,
                -1);
            foreach (var opcode in new[] { 19, 20, 21, 22, 25 })
            {
                RequireOpcode(
                    ambience_dynamic_opcodes[opcode],
                    "select_by_month_when_seasonal_band_zero_otherwise_by_seasonal_band",
                    4,
                    3,
                    -1);
            }
            RequireOpcode(
                ambience_dynamic_opcodes[28],
                "select_by_generic_time_band_group",
                2,
                0,
                -1);
        }

        private static void RequireOpcode(
            LovePlusSpotBgmOpcodeData row,
            string action,
            int selectorCount,
            int alternateCount,
            int girlSelector)
        {
            if (row.action != action || row.selectors.Length != selectorCount ||
                row.alternate_selectors.Length != alternateCount ||
                row.girl_selector != girlSelector)
            {
                throw new FormatException(
                    $"LovePlus sdBgmSpot opcode {row.opcode} shape differs from ARM data.");
            }
        }

        private static void ValidateSource(
            uint source,
            bool bgm,
            Func<uint, bool> selectorExists)
        {
            var dynamicBase = bgm ? 0xFFFFF000u : 0x0FFFF100u;
            var dynamicLast = dynamicBase + (bgm ? 12u : 28u);
            if (source >= dynamicBase && source <= dynamicLast)
            {
                return;
            }
            ValidateDirectOrStop(source, selectorExists);
        }

        private static void ValidateDirectOrStop(uint selector, Func<uint, bool> selectorExists)
        {
            if (selector != uint.MaxValue)
            {
                ValidateDirectSelector(selector, selectorExists);
            }
        }

        private static void ValidateDirectSelector(uint selector, Func<uint, bool> selectorExists)
        {
            if (!selectorExists(selector))
            {
                throw new FormatException(
                    $"LovePlus sdBgmSpot selector 0x{selector:x8} is outside SDNM data.");
            }
        }
    }

    [Serializable]
    public sealed class LovePlusSpotBgmAliasData
    {
        public int raw_first;
        public int raw_last;
        public int resolver_first;
        public int resolver_step;
    }

    [Serializable]
    public sealed class LovePlusSpotBgmPairData
    {
        public int resolver_spot_id;
        public uint bgm_source;
        public uint ambience_source;
    }

    [Serializable]
    public sealed class LovePlusSpotBgmWeekData
    {
        public int week_cycle_index;
        public int bgm_opcode_2_selector_index;
        public int bgm_opcode_3_selector_index;
        public int raw_field_2_s8;
        public int raw_field_3_s8;
    }

    [Serializable]
    public sealed class LovePlusSpotScheduleData
    {
        private const string ExpectedMoodSha256 =
            "631b28311fb14fd5ce8d0fc80989c35f73abcbfc4c36d6cb0b9b7b4ad9d1ec15";
        private const string ExpectedParamSha256 =
            "6a4fcd9f28aa03e8d08b5b2c2761cca23236b9c2a632e3ce0a9e9822d2d9495f";

        public int[] consumer_resolver_spot_ids = Array.Empty<int>();
        public LovePlusSpotScheduleSourceData spot_mood;
        public LovePlusSpotScheduleSourceData spot_param;
        public LovePlusSpotScheduleRootData[] consumer_roots =
            Array.Empty<LovePlusSpotScheduleRootData>();
        public LovePlusSpotScheduleRowData[] consumer_rows =
            Array.Empty<LovePlusSpotScheduleRowData>();
        public LovePlusSpotScheduleContextModeData context_mode;
        public LovePlusSpotScheduleTransformData state_transform;

        private Dictionary<int, LovePlusSpotScheduleRootData> rootsBySpot;

        internal void ValidateAndIndex()
        {
            var expectedSpots = new[] { 16, 100, 301, 302, 303, 304, 305, 306, 307 };
            if (consumer_resolver_spot_ids == null ||
                consumer_resolver_spot_ids.Length != expectedSpots.Length ||
                spot_mood == null || spot_mood.bytes != 13871 ||
                spot_mood.sha256 != ExpectedMoodSha256 || spot_mood.row_bytes != 11 ||
                spot_mood.row_count != 1261 || spot_param == null ||
                spot_param.bytes != 1914 || spot_param.sha256 != ExpectedParamSha256 ||
                spot_param.row_bytes != 3 || spot_param.row_count != 638 ||
                consumer_roots == null || consumer_roots.Length != expectedSpots.Length ||
                consumer_rows == null || consumer_rows.Length != 24 ||
                context_mode == null || context_mode.values == null ||
                context_mode.values.Count != 3 ||
                !context_mode.values.TryGetValue("0", out var modeZero) ||
                modeZero != "FriendMode" ||
                !context_mode.values.TryGetValue("1", out var modeOne) ||
                modeOne != "RealTimeMode" ||
                !context_mode.values.TryGetValue("2", out var modeTwo) ||
                modeTwo != "RetrospectMode" ||
                context_mode.skip_mode_field != "owner+0xe5 (independent boolean)" ||
                state_transform == null || state_transform.same_current_root != 0 ||
                state_transform.no_matching_mood_row != 2)
            {
                throw new FormatException("LovePlus spot schedule identity differs.");
            }
            for (var index = 0; index < expectedSpots.Length; index++)
            {
                if (consumer_resolver_spot_ids[index] != expectedSpots[index])
                {
                    throw new FormatException("LovePlus spot schedule consumer IDs differ.");
                }
            }

            rootsBySpot = new Dictionary<int, LovePlusSpotScheduleRootData>(expectedSpots.Length);
            foreach (var root in consumer_roots)
            {
                if (root == null || Array.IndexOf(expectedSpots, root.resolver_spot_id) < 0 ||
                    !rootsBySpot.TryAdd(root.resolver_spot_id, root))
                {
                    throw new FormatException("LovePlus SpotParam consumer root differs.");
                }
            }

            var lastRowIndex = -1;
            foreach (var row in consumer_rows)
            {
                if (row == null || row.raw == null || row.raw.Length != 11 ||
                    row.row_index <= lastRowIndex ||
                    !rootsBySpot.ContainsKey(row.resolver_spot_id) ||
                    row.raw_state < 0 || row.raw_state > 4 ||
                    row.raw[0] + (row.raw[1] << 8) != row.resolver_spot_id ||
                    row.raw[2] + (row.raw[3] << 8) != row.month_or_quarter_mask_u16 ||
                    row.raw[4] != row.today_or_weekday_mask_u8 ||
                    row.raw[5] != row.cycle_or_holiday_mask_u8 ||
                    row.raw[6] != row.time_and_week_a_mask_u8 ||
                    row.raw[7] != row.week_a_and_week_b_mask_u8 ||
                    row.raw[8] != row.week_b_mask_u8 || row.raw[9] != row.raw_state ||
                    row.raw[10] != row.source_flag ||
                    (row.today_or_weekday_mask_u8 & ~0x2F) != 0 ||
                    row.cycle_or_holiday_mask_u8 != 0 ||
                    (row.time_and_week_a_mask_u8 & 0x01) != 0 ||
                    (row.week_a_and_week_b_mask_u8 & 0xF8) != 0 ||
                    row.week_b_mask_u8 != 0)
                {
                    throw new FormatException("LovePlus SpotMood consumer row differs.");
                }
                lastRowIndex = row.row_index;
            }
        }

        internal bool TryResolveState(
            int resolverSpotId,
            DateTime calendar,
            int genericTimeBand,
            LovePlusAudioWeekCycleTable.Row week,
            LovePlusSpotBgmTodayData today,
            LovePlusSpotScheduleContext context,
            bool todayPresent,
            out int state)
        {
            EnsureIndexed();
            if (context == null || today == null ||
                !rootsBySpot.TryGetValue(resolverSpotId, out var root))
            {
                state = 0;
                return false;
            }
            if (root.root_spot_id == context.CurrentSpotRoot)
            {
                state = 0;
                return true;
            }

            var rawState = -1;
            foreach (var row in consumer_rows)
            {
                if (row.resolver_spot_id == resolverSpotId &&
                    Matches(row, calendar, genericTimeBand, week, today, todayPresent))
                {
                    rawState = row.raw_state;
                }
            }
            if (rawState < 0)
            {
                state = 2;
                return true;
            }
            if (context.SpotRootCategory < 3)
            {
                state = rawState == 0 ? 0 : rawState - 1;
            }
            else if (context.SpotRootCategory == 3)
            {
                state = rawState;
            }
            else
            {
                state = rawState < 4 ? rawState + 1 : rawState;
            }
            return true;
        }

        internal int RootForSpot(int resolverSpotId)
        {
            EnsureIndexed();
            return rootsBySpot.TryGetValue(resolverSpotId, out var root) ? root.root_spot_id : resolverSpotId;
        }

        internal LovePlusSpotScheduleContext ScheduleContextForCurrentSpot(
            int resolverSpotId)
        {
            EnsureIndexed();
            // 0x00362928 returns the root containing the current resolved spot.
            // When that spot is one of the nine schedule consumers, SpotParam's
            // recovered root is authoritative. Other pairs never consume this
            // value, so retaining their own resolved ID avoids inventing a map.
            var currentRoot = rootsBySpot.TryGetValue(resolverSpotId, out var root)
                ? root.root_spot_id
                : resolverSpotId;
            return new LovePlusSpotScheduleContext(currentRoot, 3);
        }

        private static bool Matches(
            LovePlusSpotScheduleRowData row,
            DateTime calendar,
            int genericTimeBand,
            LovePlusAudioWeekCycleTable.Row week,
            LovePlusSpotBgmTodayData today, bool todayPresent)
        {
            var timeBit = genericTimeBand == 0 || genericTimeBand >= 5
                ? 0x10
                : genericTimeBand <= 2
                    ? 0x02
                    : genericTimeBand == 3 ? 0x04 : 0x08;
            if ((row.time_and_week_a_mask_u8 & timeBit) == 0)
            {
                return false;
            }

            //362ea4 tests each set bit as a restriction, not an OR bank.
            //35f830/35f888 map only valid A0..11/B0..13; invalid=-1.
            var weekA = week.BgmA;
            weekA = weekA >= 0 && weekA < 12 ? weekA % 6 : -1;
            var weekB = week.BgmB;
            weekB = weekB >= 0 && weekB < 14 ? weekB % 7 : -1;
            var flagsA = (row.time_and_week_a_mask_u8 >> 5 & 7) |
                (row.week_a_and_week_b_mask_u8 & 7) << 3;
            var flagsB = (row.week_a_and_week_b_mask_u8 >> 3 & 31) |
                (row.week_b_mask_u8 & 3) << 5;
            for (var index = 0; index < 6; index++)
                if ((flagsA & 1 << index) != 0 && weekA != index) return false;
            for (var index = 0; index < 7; index++)
                if ((flagsB & 1 << index) != 0 && weekB != index) return false;

            var monthBit = 1 << (calendar.Month - 1);
            var quarterBit = 1 << (12 + MonthQuarter(calendar.Month));
            var hasDateSelector = row.month_or_quarter_mask_u16 != 0 ||
                row.today_or_weekday_mask_u8 != 0;
            //362ea4 requires a positive month/quarter/Today/cycle match.
            //An empty date mask is not a wildcard (363328..363540).
            if (!hasDateSelector)
            {
                return false;
            }
            if ((row.month_or_quarter_mask_u16 & (monthBit | quarterBit)) != 0)
            {
                return true;
            }
            var queries = row.today_or_weekday_mask_u8;
            return todayPresent && (((queries & 0x01) != 0 && today.Matches(115, calendar)) ||
                ((queries & 0x02) != 0 && today.Matches(121, calendar)) ||
                ((queries & 0x04) != 0 && today.Matches(127, calendar)) ||
                ((queries & 0x08) != 0 && today.Matches(117, calendar)) ||
                ((queries & 0x20) != 0 && today.Matches(128, calendar)));
        }

        private static int MonthQuarter(int month)
        {
            if (month >= 3 && month <= 5)
            {
                return 0;
            }
            if (month >= 6 && month <= 8)
            {
                return 1;
            }
            return month >= 9 && month <= 11 ? 2 : 3;
        }

        private void EnsureIndexed()
        {
            if (rootsBySpot == null)
            {
                throw new InvalidOperationException("LovePlus spot schedule was not validated.");
            }
        }
    }

    [Serializable]
    public sealed class LovePlusSpotScheduleSourceData
    {
        public string source;
        public int bytes;
        public string sha256;
        public int row_bytes;
        public int row_count;
    }

    [Serializable]
    public sealed class LovePlusSpotScheduleRootData
    {
        public int resolver_spot_id;
        public int root_spot_id;
        public int source_flag;
    }

    [Serializable]
    public sealed class LovePlusSpotScheduleRowData
    {
        public int row_index;
        public int resolver_spot_id;
        public int[] raw = Array.Empty<int>();
        public int month_or_quarter_mask_u16;
        public int today_or_weekday_mask_u8;
        public int cycle_or_holiday_mask_u8;
        public int time_and_week_a_mask_u8;
        public int week_a_and_week_b_mask_u8;
        public int week_b_mask_u8;
        public int raw_state;
        public int source_flag;
    }

    [Serializable]
    public sealed class LovePlusSpotScheduleContextModeData
    {
        public string field;
        public Dictionary<string, string> values = new Dictionary<string, string>();
        public string skip_mode_field;
        public string evidence;
    }

    [Serializable]
    public sealed class LovePlusSpotScheduleTransformData
    {
        public int same_current_root;
        public int no_matching_mood_row;
        public string category_lt_3;
        public string category_eq_3;
        public string category_gt_3;
    }

    [Serializable]
    public sealed class LovePlusSpotBgmOpcodeData
    {
        public int opcode;
        public string action;
        public int girl_selector = -1;
        public uint[] selectors = Array.Empty<uint>();
        public uint[] alternate_selectors = Array.Empty<uint>();
    }

    [Serializable]
    public sealed class LovePlusSpotBgmTodayData
    {
        private const string ExpectedTableSha256 =
            "811c6433e0b62e7d192e0bc2d01cbecba7ad02ac79d384aef8fae0a492a3f91b";

        public int table_entry_count;
        public string table_sha256;
        public LovePlusSpotBgmTodayRuleData query_32;
        public LovePlusSpotBgmTodayRuleData query_47;
        public LovePlusSpotBgmTodayRuleData query_115;
        public LovePlusSpotBgmTodayRuleData query_117;
        public LovePlusSpotBgmTodayRuleData query_121;
        public LovePlusSpotBgmTodayRuleData query_127;
        public LovePlusSpotBgmTodayRuleData query_128;
        public LovePlusSpotBgmTodayRuleData query_129;

        internal void Validate()
        {
            if (table_entry_count != 107 || table_sha256 != ExpectedTableSha256)
            {
                throw new FormatException("LovePlus Today table identity differs.");
            }
            RequireNthWeekday(query_32, 32, new[] { 2, 11, 3, 0 }, 11, 3, 0);
            RequireNthWeekday(query_47, 47, new[] { 2, 9, 4, 0 }, 9, 4, 0);
            if (query_115 == null || query_115.query_id != 115 ||
                query_115.rule_type !=
                    "range_from_nth_weekday_offset_until_date_inclusive" ||
                query_115.month != 3 || query_115.ordinal != 3 ||
                query_115.day_of_week != 6 || query_115.start_day_offset != 1 ||
                query_115.end_month != 4 || query_115.end_day != 6)
            {
                throw new FormatException("LovePlus Today query 115 rule differs.");
            }
            RequireDatePairs(
                query_117, 117, "golden_week_with_substitute_holiday_extension",
                new[] { 4, 29 }, new[] { 5, 5 }, new[] { 5, 6 });
            if (query_121 == null || query_121.query_id != 121 ||
                query_121.rule_type != "range_from_nth_weekday_until_date_exclusive" ||
                query_121.month != 7 || query_121.ordinal != 4 ||
                query_121.day_of_week != 0 ||
                !PairEquals(query_121.end_exclusive, 9, 1))
            {
                throw new FormatException("LovePlus Today query 121 rule differs.");
            }
            RequireDatePairs(
                query_127, 127, "annual_range_across_year_boundary",
                new[] { 12, 22 }, new[] { 1, 6 }, null);
            RequireDatePairs(
                query_128, 128, "annual_range_inclusive",
                new[] { 12, 19 }, new[] { 12, 25 }, null);
            if (query_129 == null || query_129.query_id != 129 ||
                query_129.rule_type != "range_from_nth_weekday_until_date_exclusive" ||
                query_129.month != 7 || query_129.ordinal != 2 ||
                query_129.day_of_week != 6 || query_129.end_month != 9 ||
                query_129.end_day != 1)
            {
                throw new FormatException("LovePlus Today query 129 rule differs.");
            }
        }

        internal bool Matches(int queryId, DateTime calendar)
        {
            LovePlusSpotBgmTodayRuleData rule;
            switch (queryId)
            {
                case 32:
                    rule = query_32;
                    return calendar.Date == NthWeekday(calendar.Year, rule);
                case 47:
                    rule = query_47;
                    return calendar.Date == NthWeekday(calendar.Year, rule);
                case 115:
                    rule = query_115;
                    var query115Start = NthWeekday(calendar.Year, rule)
                        .AddDays(rule.start_day_offset);
                    var query115End = new DateTime(
                        calendar.Year, rule.end_month, rule.end_day);
                    return calendar.Date >= query115Start && calendar.Date <= query115End;
                case 117:
                    var query117Start = DateFromPair(calendar.Year, query_117.start);
                    var query117End = DateFromPair(
                        calendar.Year,
                        MaySixIsSubstituteHoliday(calendar.Year)
                            ? query_117.substitute_end_inclusive
                            : query_117.normal_end_inclusive);
                    return calendar.Date >= query117Start && calendar.Date <= query117End;
                case 121:
                    rule = query_121;
                    var query121Start = NthWeekday(calendar.Year, rule);
                    var query121End = DateFromPair(calendar.Year, rule.end_exclusive);
                    return calendar.Date >= query121Start && calendar.Date < query121End;
                case 127:
                    return InAnnualRangeAcrossYearBoundary(
                        calendar, query_127.start, query_127.end_inclusive);
                case 128:
                    return calendar.Date >= DateFromPair(calendar.Year, query_128.start) &&
                        calendar.Date <= DateFromPair(calendar.Year, query_128.end_inclusive);
                case 129:
                    rule = query_129;
                    var start = NthWeekday(calendar.Year, rule);
                    var end = new DateTime(calendar.Year, rule.end_month, rule.end_day);
                    return calendar.Date >= start && calendar.Date < end;
                default:
                    throw new ArgumentOutOfRangeException(nameof(queryId));
            }
        }

        private static bool MaySixIsSubstituteHoliday(int year)
        {
            var day = new DateTime(year, 5, 6).DayOfWeek;
            return day == DayOfWeek.Monday || day == DayOfWeek.Tuesday ||
                day == DayOfWeek.Wednesday;
        }

        private static bool InAnnualRangeAcrossYearBoundary(
            DateTime calendar,
            int[] start,
            int[] end)
        {
            var date = calendar.Date;
            var startThisYear = DateFromPair(date.Year, start);
            var endThisYear = DateFromPair(date.Year, end);
            return date >= startThisYear || date <= endThisYear;
        }

        private static DateTime DateFromPair(int year, int[] pair)
        {
            return new DateTime(year, pair[0], pair[1]);
        }

        private static void RequireDatePairs(
            LovePlusSpotBgmTodayRuleData rule,
            int queryId,
            string ruleType,
            int[] first,
            int[] second,
            int[] third)
        {
            if (rule == null || rule.query_id != queryId || rule.rule_type != ruleType ||
                !PairEquals(rule.start, first[0], first[1]))
            {
                throw new FormatException($"LovePlus Today query {queryId} rule differs.");
            }
            var secondActual = queryId == 117
                ? rule.normal_end_inclusive
                : rule.end_inclusive;
            if (!PairEquals(secondActual, second[0], second[1]) ||
                (third != null &&
                    !PairEquals(rule.substitute_end_inclusive, third[0], third[1])))
            {
                throw new FormatException($"LovePlus Today query {queryId} range differs.");
            }
        }

        private static bool PairEquals(int[] pair, int first, int second) =>
            pair != null && pair.Length == 2 && pair[0] == first && pair[1] == second;

        private static DateTime NthWeekday(
            int year,
            LovePlusSpotBgmTodayRuleData rule)
        {
            var first = new DateTime(year, rule.month, 1);
            var offset = (rule.day_of_week - (int)first.DayOfWeek + 7) % 7;
            return first.AddDays(offset + (rule.ordinal - 1) * 7);
        }

        private static void RequireNthWeekday(
            LovePlusSpotBgmTodayRuleData rule,
            int queryId,
            int[] expectedRaw,
            int month,
            int ordinal,
            int dayOfWeek)
        {
            if (rule == null || rule.query_id != queryId ||
                rule.rule_type != "nth_weekday" || rule.raw_rule == null ||
                rule.raw_rule.Length != expectedRaw.Length || rule.month != month ||
                rule.ordinal != ordinal || rule.day_of_week != dayOfWeek)
            {
                throw new FormatException($"LovePlus Today query {queryId} rule differs.");
            }
            for (var index = 0; index < expectedRaw.Length; index++)
            {
                if (rule.raw_rule[index] != expectedRaw[index])
                {
                    throw new FormatException($"LovePlus Today query {queryId} bytes differ.");
                }
            }
        }
    }

    [Serializable]
    public sealed class LovePlusSpotBgmTodayRuleData
    {
        public int query_id;
        public string rule_type;
        public int[] raw_rule = Array.Empty<int>();
        public int month;
        public int ordinal;
        public int day_of_week;
        public int start_day_offset;
        public int end_month;
        public int end_day;
        public int[] start = Array.Empty<int>();
        public int[] normal_end_inclusive = Array.Empty<int>();
        public int[] substitute_end_inclusive = Array.Empty<int>();
        public int[] end_exclusive = Array.Empty<int>();
        public int[] end_inclusive = Array.Empty<int>();
    }

    public sealed class LovePlusSpotBgmContext
    {
        public LovePlusSpotBgmContext(
            int rawSpotId,
            DateTime originalCalendar,
            int contextMode,
            LovePlusSpotScheduleContext spotSchedule,
            uint? relationshipGirlSelector = null,
            int? originalRelationshipState = null)
        {
            if (rawSpotId < short.MinValue || rawSpotId > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(rawSpotId));
            }
            SpotSchedule = spotSchedule ?? throw new ArgumentNullException(nameof(spotSchedule));
            if (relationshipGirlSelector.HasValue && relationshipGirlSelector.Value >= 3)
            {
                throw new ArgumentOutOfRangeException(nameof(relationshipGirlSelector));
            }
            if (relationshipGirlSelector.HasValue != originalRelationshipState.HasValue)
            {
                throw new ArgumentException(
                    "Original relationship girl and state must either both be present or both absent.");
            }

            RawSpotId = rawSpotId;
            OriginalCalendar = originalCalendar;
            ContextMode = contextMode;
            RelationshipGirlSelector = relationshipGirlSelector;
            OriginalRelationshipState = originalRelationshipState;
            TodayCalendar = originalCalendar;
            ScheduleClock = () => originalCalendar;
            ScheduleContext = _ => SpotSchedule;
            ScheduleTodayPresent = true;
        }

        //Native24 has three independent dates: Process+50, the root's Today
        //snapshot, and a fresh602494 sample only for3645f0 schedule queries.
        public LovePlusSpotBgmContext(int rawSpotId, DateTime processClock, int contextMode,
            DateTime? todayCalendar, Func<DateTime> scheduleClock,
            Func<int, LovePlusSpotScheduleContext> scheduleContext,
            uint? relationshipGirlSelector = null, int? originalRelationshipState = null, bool scheduleTodayPresent = true)
            : this(rawSpotId, processClock, contextMode, new LovePlusSpotScheduleContext(-1, 3),
                relationshipGirlSelector, originalRelationshipState)
        {
            TodayCalendar = todayCalendar;
            ScheduleTodayPresent = scheduleTodayPresent;
            ScheduleClock = scheduleClock ?? throw new ArgumentNullException(nameof(scheduleClock));
            ScheduleContext = scheduleContext ?? throw new ArgumentNullException(nameof(scheduleContext));
        }

        public int RawSpotId { get; }
        public DateTime OriginalCalendar { get; }
        public int ContextMode { get; }
        public LovePlusSpotScheduleContext SpotSchedule { get; }
        public uint? RelationshipGirlSelector { get; }
        public int? OriginalRelationshipState { get; }
        public DateTime? TodayCalendar { get; }
        public bool ScheduleTodayPresent { get; }
        internal Func<DateTime> ScheduleClock { get; }
        internal Func<int, LovePlusSpotScheduleContext> ScheduleContext { get; }
    }

    public sealed class LovePlusSpotScheduleContext
    {
        public LovePlusSpotScheduleContext(int currentSpotRoot, int spotRootCategory)
        {
            if (currentSpotRoot < short.MinValue || currentSpotRoot > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(currentSpotRoot));
            }
            CurrentSpotRoot = currentSpotRoot;
            SpotRootCategory = spotRootCategory;
        }

        public int CurrentSpotRoot { get; }
        public int SpotRootCategory { get; }
    }

    public sealed class LovePlusSpotBgmResolution
    {
        internal LovePlusSpotBgmResolution(
            int rawSpotId,
            int resolverSpotId,
            uint? bgmSelector,
            bool stopBgm,
            uint? ambienceSelector,
            bool stopAmbience,
            int? spotScheduleState)
        {
            RawSpotId = rawSpotId;
            ResolverSpotId = resolverSpotId;
            BgmSelector = bgmSelector;
            StopBgm = stopBgm;
            AmbienceSelector = ambienceSelector;
            StopAmbience = stopAmbience;
            SpotScheduleState = spotScheduleState;
        }

        public int RawSpotId { get; }
        public int ResolverSpotId { get; }
        public uint? BgmSelector { get; }
        public bool StopBgm { get; }
        public uint? AmbienceSelector { get; }
        public bool StopAmbience { get; }
        public int? SpotScheduleState { get; }
    }

    internal sealed class LovePlusSpotBgmResolver
    {
        private const uint BgmDynamicBase = 0xFFFFF000u;
        private const uint AmbienceDynamicBase = 0x0FFFF100u;

        private readonly LovePlusAudioDocument audio;
        private readonly LovePlusSpotBgmData data;

        internal LovePlusSpotBgmResolver(
            LovePlusAudioDocument audioDocument,
            LovePlusSpotBgmData spotData)
        {
            audio = audioDocument ?? throw new ArgumentNullException(nameof(audioDocument));
            data = spotData ?? throw new ArgumentNullException(nameof(spotData));
        }

        internal bool TryResolve(
            LovePlusSpotBgmContext context,
            out LovePlusSpotBgmResolution resolution, Action<uint?, bool> applyBgm = null)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }
            if (!data.TryNormalizeAndFind(
                    context.RawSpotId, out var resolverSpotId, out var pair))
            {
                //35d558 falls through to both200ms stop paths for a background
                //outside the three original pair banks, including initial-1.
                applyBgm?.Invoke(null, true);
                resolution = new LovePlusSpotBgmResolution(context.RawSpotId, resolverSpotId,
                    null, true, null, true, null);
                return true;
            }

            var bgmSource = pair.bgm_source;
            if (data.UsesModeOverride(resolverSpotId))
            {
                var mode = MatchesToday(32, context)
                    ? 1
                    : MatchesToday(47, context)
                        ? 2
                        : 0;
                if (mode != 0)
                {
                    bgmSource = data.mode_override_selectors[mode];
                }
            }

            if (!TryResolveBgm(
                    bgmSource, context, out var bgmSelector, out var stopBgm))
            {
                resolution = null;
                return false;
            }
            //35d728 starts/keeps BGM before the ambience branch samples602494.
            applyBgm?.Invoke(bgmSelector, stopBgm);
            if (!TryResolveAmbience(
                    pair.ambience_source, resolverSpotId, context,
                    out var ambienceSelector, out var stopAmbience,
                    out var spotScheduleState))
            {
                resolution = null;
                return false;
            }
            resolution = new LovePlusSpotBgmResolution(
                context.RawSpotId,
                resolverSpotId,
                bgmSelector,
                stopBgm,
                ambienceSelector,
                stopAmbience,
                spotScheduleState);
            return true;
        }

        private bool TryResolveBgm(
            uint source,
            LovePlusSpotBgmContext context,
            out uint? selector,
            out bool stop)
        {
            if (source < BgmDynamicBase || source > BgmDynamicBase + 12u)
            {
                return ResolveDirect(source, out selector, out stop);
            }
            var row = data.BgmOpcode(checked((int)(source - BgmDynamicBase)));
            switch (row.action)
            {
                case "stop_bgm":
                    selector = null;
                    stop = true;
                    return true;
                case "select_by_week_cycle_field":
                    var week = WeekCycleIndex(context.OriginalCalendar);
                    var weekRow = LovePlusAudioWeekCycleTable.Get(week);
                    var tableIndex = row.opcode == 2
                        ? weekRow.BgmA
                        : weekRow.BgmB;
                    return Select(row.selectors, tableIndex, out selector, out stop);
                case "select_by_opaque_query":
                    return Select(
                        row.selectors,
                        MatchesToday(129, context) ? 1 : 0,
                        out selector,
                        out stop);
                case "select_by_month_quarter":
                    return Select(
                        row.selectors, MonthQuarter(context.OriginalCalendar.Month),
                        out selector, out stop);
                case "select_sdBgmGirl_without_starting_playback":
                    var girl = checked((uint)row.girl_selector);
                    var useRelationship = context.ContextMode == 0 &&
                        context.RelationshipGirlSelector == girl &&
                        context.OriginalRelationshipState.HasValue;
                    if (!audio.TryResolveGirlBgm(
                            girl,
                            context.OriginalRelationshipState,
                            useRelationship,
                            out var entry))
                    {
                        selector = null;
                        stop = false;
                        return false;
                    }
                    selector = entry.selector;
                    stop = false;
                    return true;
                case "select_by_generic_time_band_group":
                    var genericBand = GenericTimeBand(context.OriginalCalendar.Hour);
                    return Select(
                        row.selectors,
                        genericBand == 0 || genericBand >= 4 ? 0 : 1,
                        out selector,
                        out stop);
                default:
                    selector = null;
                    stop = false;
                    return false;
            }
        }

        private bool TryResolveAmbience(
            uint source,
            int resolverSpotId,
            LovePlusSpotBgmContext context,
            out uint? selector,
            out bool stop,
            out int? spotScheduleState)
        {
            spotScheduleState = null;
            if (source < AmbienceDynamicBase || source > AmbienceDynamicBase + 28u)
            {
                return ResolveDirect(source, out selector, out stop);
            }
            var row = data.AmbienceOpcode(checked((int)(source - AmbienceDynamicBase)));
            var seasonalBand = SeasonalTimeBand(context.OriginalCalendar);
            switch (row.action)
            {
                case "stop_ambience":
                    selector = null;
                    stop = true;
                    return true;
                case "select_by_seasonal_time_band":
                    return Select(row.selectors, seasonalBand, out selector, out stop);
                case "select_by_spot_schedule_state":
                    if (!TryResolveSpotScheduleState(
                            resolverSpotId, context, out var directScheduleState))
                    {
                        selector = null;
                        stop = false;
                        return false;
                    }
                    spotScheduleState = directScheduleState;
                    return Select(
                        row.selectors, directScheduleState < 3 ? 0 : 1,
                        out selector, out stop);
                case "select_by_seasonal_time_with_summer_day_override":
                    var summerIndex = seasonalBand == 0 &&
                        MonthQuarter(context.OriginalCalendar.Month) == 1 ? 3 : seasonalBand;
                    return Select(row.selectors, summerIndex, out selector, out stop);
                case "select_by_seasonal_time_with_schedule_override":
                    if (!TryResolveSpotScheduleState(
                            resolverSpotId, context, out var overrideScheduleState))
                    {
                        selector = null;
                        stop = false;
                        return false;
                    }
                    spotScheduleState = overrideScheduleState;
                    return Select(
                        row.selectors,
                        overrideScheduleState == 0 ? 3 : seasonalBand,
                        out selector,
                        out stop);
                case "select_by_opaque_query_then_seasonal_time_band":
                    return Select(
                        MatchesToday(129, context)
                            ? row.alternate_selectors
                            : row.selectors,
                        seasonalBand,
                        out selector,
                        out stop);
                case "select_by_month_when_seasonal_band_zero_otherwise_by_seasonal_band":
                    return seasonalBand == 0
                        ? Select(
                            row.selectors,
                            MonthQuarter(context.OriginalCalendar.Month),
                            out selector,
                            out stop)
                        : Select(
                            row.alternate_selectors,
                            seasonalBand,
                            out selector,
                            out stop);
                case "select_by_generic_time_band_group":
                    var genericBand = GenericTimeBand(context.OriginalCalendar.Hour);
                    return Select(
                        row.selectors,
                        genericBand >= 1 && genericBand <= 3 ? 0 : 1,
                        out selector,
                        out stop);
                default:
                    selector = null;
                    stop = false;
                    return false;
            }
        }

        private bool TryResolveSpotScheduleState(
            int resolverSpotId,
            LovePlusSpotBgmContext context,
            out int state)
        {
            var clock = context.ScheduleClock();
            var weekIndex = WeekCycleIndex(clock);
            return data.spot_schedule.TryResolveState(
                resolverSpotId,
                clock,
                GenericTimeBand(clock.Hour),
                LovePlusAudioWeekCycleTable.Get(weekIndex),
                data.today_predicates,
                context.ScheduleContext(resolverSpotId),
                context.ScheduleTodayPresent,
                out state);
        }

        private bool MatchesToday(int query, LovePlusSpotBgmContext context) =>
            context.TodayCalendar.HasValue && data.today_predicates.Matches(query, context.TodayCalendar.Value);

        private static bool Select(
            uint[] selectors,
            int index,
            out uint? selector,
            out bool stop)
        {
            if (selectors == null || index < 0 || index >= selectors.Length)
            {
                selector = null;
                stop = true;
                return true;
            }
            return ResolveDirect(selectors[index], out selector, out stop);
        }

        private static bool ResolveDirect(
            uint source,
            out uint? selector,
            out bool stop)
        {
            if (source == uint.MaxValue)
            {
                selector = null;
                stop = true;
                return true;
            }
            selector = source;
            stop = false;
            return true;
        }

        private int GenericTimeBand(int hour)
        {
            var band = 0;
            for (var index = 1; index < data.generic_time_band_hour_starts.Length; index++)
            {
                if (hour < data.generic_time_band_hour_starts[index])
                {
                    break;
                }
                band = index;
            }
            return band;
        }

        private int SeasonalTimeBand(DateTime calendar)
        {
            var quarter = MonthQuarter(calendar.Month);
            var offset = quarter * 3;
            if (calendar.Hour < data.seasonal_time_band_thresholds[offset])
            {
                // ARM 0x0070e14c returns 3 here; wrapper 0x00149128 maps it to 0.
                return 0;
            }
            if (calendar.Hour < data.seasonal_time_band_thresholds[offset + 1])
            {
                return 0;
            }
            return calendar.Hour < data.seasonal_time_band_thresholds[offset + 2] ? 1 : 2;
        }

        private static int MonthQuarter(int month)
        {
            if (month >= 3 && month <= 5)
            {
                return 0;
            }
            if (month >= 6 && month <= 8)
            {
                return 1;
            }
            return month >= 9 && month <= 11 ? 2 : 3;
        }

        private static int WeekCycleIndex(DateTime calendar)
        {
            var date = calendar.Date;
            var first = new DateTime(date.Year, 1, 1);
            var zeroBased = ((date - first).Days + (int)first.DayOfWeek) / 7;
            return zeroBased % 52 + 1;
        }
    }
}
