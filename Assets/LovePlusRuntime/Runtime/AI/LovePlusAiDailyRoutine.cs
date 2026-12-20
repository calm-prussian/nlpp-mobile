using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.AI
{
    public enum LovePlusAiTimePreset
    {
        RealTime = 0,
        Morning = 1,
        Noon = 2,
        Sunset = 3,
        Nightwear = 4,
        LateNight = 5
    }

    public enum LovePlusAiOutfitScheduleKind
    {
        Casual = 0,
        SchoolUniform = 1,
        Nightwear = 2
    }

    public sealed class LovePlusAiRoutineSnapshot
    {
        public int Girl;
        public DateTime EffectiveClock;
        public LovePlusAiTimePreset Preset;
        public int DayKind;
        public string DayKindLabel;
        public uint WeatherCode;
        public string WeatherLabel;
        public sbyte ActivityId;
        public ushort LabelId;
        public string ActivityTitle;
        public string ActivityNarrative;
        public string PeriodLabel;
        public int RoomTimeBucket;
        public LovePlusAiOutfitScheduleKind OutfitKind;
        public string InitialMood;
        public float InitialMoodIntensity;
        public string WelcomeExpression;
        public uint WelcomeMotion;
    }

    /// <summary>
    /// Bridges the original 3DS L+ 56-slot daily timetable (LovePlusLplusTimetable)
    /// and time-of-day appearance rules into the standalone upper-body AI room,
    /// without mutating original L+ or Story save state.
    /// </summary>
    public static class LovePlusAiDailyRoutine
    {
        public static readonly (LovePlusAiTimePreset Preset, string Title, int Hour, int Minute)[] Presets =
        {
            (LovePlusAiTimePreset.RealTime, "跟随现实时间", -1, -1),
            (LovePlusAiTimePreset.Morning, "清晨 07:15 · 晨起准备", 7, 15),
            (LovePlusAiTimePreset.Noon, "午间 12:25 · 午休时光", 12, 25),
            (LovePlusAiTimePreset.Sunset, "傍晚 17:40 · 放学归家", 17, 40),
            (LovePlusAiTimePreset.Nightwear, "夜晚 21:30 · 睡衣放松", 21, 30),
            (LovePlusAiTimePreset.LateNight, "深夜 23:45 · 困倦夜聊", 23, 45),
        };

        public static string PresetShortName(LovePlusAiTimePreset preset) => preset switch
        {
            LovePlusAiTimePreset.Morning => "模拟清晨",
            LovePlusAiTimePreset.Noon => "模拟午间",
            LovePlusAiTimePreset.Sunset => "模拟傍晚",
            LovePlusAiTimePreset.Nightwear => "模拟夜晚",
            LovePlusAiTimePreset.LateNight => "模拟深夜",
            _ => "现实时间"
        };

        public static DateTime ResolveEffectiveClock(DateTime realNow, LovePlusAiTimePreset preset)
        {
            if (preset == LovePlusAiTimePreset.RealTime) return realNow;
            foreach (var item in Presets)
            {
                if (item.Preset == preset && item.Hour >= 0)
                    return new DateTime(realNow.Year, realNow.Month, realNow.Day, item.Hour, item.Minute, 0, realNow.Kind);
            }
            return realNow;
        }

        public static LovePlusAiRoutineSnapshot Evaluate(int girl, DateTime realNow, LovePlusAiTimePreset preset = LovePlusAiTimePreset.RealTime,
            Func<ushort, string> localizedLabelResolver = null)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            var clock = ResolveEffectiveClock(realNow, preset);
            var isVacationOrHoliday = LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock);
            var dayKind = isVacationOrHoliday
                ? (clock.DayOfWeek == DayOfWeek.Sunday ? 3 : 2)
                : clock.DayOfWeek == DayOfWeek.Sunday ? 3
                : clock.DayOfWeek == DayOfWeek.Saturday ? 1 : 0;

            var weatherCode = LovePlusLoverWeatherResolver.TryResolve(clock, false, out var weatherState, out _)
                ? weatherState.Weather
                : 0u;
            if (weatherCode > 3) weatherCode = 0u;

            var timetable = new LovePlusLplusTimetable(girl, clock, dayKind, _ => weatherCode);
            var activity = timetable.ActivityAt(clock);
            var labelId = timetable.LabelAt(clock);
            var nativeWeekday = dayKind >= 2 ? 0 : (int)clock.DayOfWeek;
            var appearanceCategory = LovePlusLplusPresentation.AppearanceCategory(activity, nativeWeekday, false);

            string localized = null;
            if (localizedLabelResolver != null)
            {
                try { localized = CleanLabel(localizedLabelResolver(labelId)); }
                catch { localized = null; }
            }
            else
            {
                try { localized = CleanLabel(LovePlusFriendMailTextCatalog.TryLoadFromResources()?.Resolve(0x4000, labelId)); }
                catch { localized = null; }
            }

            var (fallbackTitle, narrative) = DescribeActivity(girl, activity, dayKind, clock.Hour);
            var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(clock.Month);
            var roomTimeBucket = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(season, clock.Hour);

            var outfitKind = ResolveOutfitKind(activity, appearanceCategory, dayKind);
            var (mood, intensity, face, motion) = ResolveMoodAndWelcomePose(activity, clock.Hour);

            return new LovePlusAiRoutineSnapshot
            {
                Girl = girl,
                EffectiveClock = clock,
                Preset = preset,
                DayKind = dayKind,
                DayKindLabel = dayKind == 0 ? "平日（上学日）" : dayKind == 1 ? "周六" : dayKind == 2 ? "学校假期" : "休息日",
                WeatherCode = weatherCode,
                WeatherLabel = weatherCode switch { 1u => "多云", 2u => "下雨", 3u => "下雪", _ => "晴朗" },
                ActivityId = activity,
                LabelId = labelId,
                ActivityTitle = !string.IsNullOrEmpty(localized) ? localized : fallbackTitle,
                ActivityNarrative = narrative,
                PeriodLabel = DescribePeriod(clock.Hour),
                RoomTimeBucket = roomTimeBucket,
                OutfitKind = outfitKind,
                InitialMood = mood,
                InitialMoodIntensity = intensity,
                WelcomeExpression = face,
                WelcomeMotion = motion
            };
        }

        public static uint? SelectRoutineClothSelector(
            LovePlusAiRoutineSnapshot routine,
            LovePlusAiWardrobeCatalog wardrobe,
            IReadOnlyCollection<uint> loadableClothes)
        {
            if (routine == null || wardrobe == null || routine.OutfitKind == LovePlusAiOutfitScheduleKind.Casual)
                return null;

            var outfits = wardrobe.Outfits(routine.Girl);
            if (outfits == null || outfits.Count == 0) return null;
            bool CanUse(uint selector) => loadableClothes == null || loadableClothes.Count == 0 || loadableClothes.Contains(selector);
            var daySeed = routine.EffectiveClock.DayOfYear + routine.Girl * 7;

            if (routine.OutfitKind == LovePlusAiOutfitScheduleKind.Nightwear)
            {
                var nightwear = outfits.Where(o => o.category == "居家睡衣" && CanUse(o.selector)).ToArray();
                if (nightwear.Length == 0) return null;
                return nightwear[daySeed % nightwear.Length].selector;
            }

            if (routine.OutfitKind == LovePlusAiOutfitScheduleKind.SchoolUniform)
            {
                var uniforms = outfits.Where(o => o.category == "校服" && CanUse(o.selector)).ToArray();
                if (uniforms.Length == 0) return null;
                var month = routine.EffectiveClock.Month;
                LovePlusAiWardrobeCatalog.Outfit[] seasonal;
                if (month >= 6 && month <= 9)
                    seasonal = uniforms.Where(o => o.label.Contains("夏")).ToArray();
                else if (month == 5 || month == 10)
                    seasonal = uniforms.Where(o => o.label.Contains("过渡") || o.label.Contains("开衫") || o.label.Contains("春") || o.label.Contains("针织")).ToArray();
                else
                    seasonal = uniforms.Where(o => o.label.Contains("冬") || o.label.Contains("毛衣") || o.label.Contains("外套")).ToArray();

                var pool = seasonal.Length > 0 ? seasonal : uniforms;
                return pool[daySeed % pool.Length].selector;
            }

            return null;
        }

        public static string BuildOpeningGreeting(LovePlusAiRoutineSnapshot routine, LovePlusAiHeroineMemory memory, bool offlineMode)
        {
            var girl = routine.Girl;
            var visitNote = BuildVisitPrefix(girl, routine, memory);
            var body = BuildActivityGreetingBody(girl, routine);
            var tail = offlineMode ? "（当前为离线演示模式，配置在线服务后可开启自由对话与日语语音）" : "";
            return string.IsNullOrEmpty(tail) ? visitNote + body : visitNote + body + "\n" + tail;
        }

        private static string BuildVisitPrefix(int girl, LovePlusAiRoutineSnapshot routine, LovePlusAiHeroineMemory memory)
        {
            if (memory == null || memory.visit_count <= 1 || string.IsNullOrEmpty(memory.last_visit_utc))
                return "";
            if (!DateTime.TryParse(memory.last_visit_utc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var lastUtc))
                return "";
            var delta = DateTime.UtcNow - lastUtc.ToUniversalTime();
            if (delta.TotalMinutes >= 1 && delta.TotalMinutes < 30)
            {
                return girl switch
                {
                    0 => "咦，这么快又回来找我啦？嘻嘻，我很开心。 ",
                    1 => "怎么刚走一会儿又回来了？……也不是不欢迎你啦。 ",
                    _ => "欢迎回来，刚才是不是还有话没和我说完呀？ "
                };
            }
            if (delta.TotalDays >= 3)
            {
                return girl switch
                {
                    0 => "好几天没见你来找我聊天，我还一直惦记着你呢。 ",
                    1 => "隔了好几天才露面……哼，我还以为你忙忘了呢。 ",
                    _ => "好久不见啦，这几天过得还好吗？我一直等着你来呢。 "
                };
            }
            return "";
        }

        private static string BuildActivityGreetingBody(int girl, LovePlusAiRoutineSnapshot routine)
        {
            var h = routine.EffectiveClock.Hour;
            if (routine.ActivityId == 1 || h < 6 || h >= 23)
            {
                return girl switch
                {
                    0 => "呼啊……这么晚了还没睡吗？我已经换好睡衣准备休息了，小声陪你聊一会儿哦。",
                    1 => "哈欠……都这么晚了还不睡？我正准备窝着休息呢，稍微陪你聊几句也不是不行。",
                    _ => "这么晚还不睡呀？我已经换上居家服放松啦，睡不着的话，我陪你聊会儿天吧。"
                };
            }
            if (routine.ActivityId == 2 || routine.ActivityId == 3 || h < 9)
            {
                return girl switch
                {
                    0 => "早上好！我正在做早上的准备呢，今天一早就能见到你，感觉会是很棒的一天。",
                    1 => "早啊……我刚整理好没多久。今天这么早就来找我，有什么事想聊？",
                    _ => "早安～刚收拾好正准备开始今天的事呢，一大早听到你的消息真开心。"
                };
            }
            if (routine.ActivityId >= 4 && routine.ActivityId <= 9 || routine.ActivityId == 27 || routine.ActivityId == 28)
            {
                return girl switch
                {
                    0 => "正好趁现在课间空档和你连线一下，等会儿还要继续上课呢，想和我说什么？",
                    1 => "现在正好有一点休息时间……咳，长话短说哦，你在忙什么呢？",
                    _ => "刚好趁休息空档看看你～今天上午过得顺利吗？"
                };
            }
            if (routine.ActivityId == 10 || (h >= 11 && h <= 13))
            {
                return girl switch
                {
                    0 => "午安！现在正好是午饭和午休时间，你今天中午吃过饭了吗？",
                    1 => "中午好，我正在午休呢。你中午吃了什么好吃的？",
                    _ => "午安呀～现在正好是午休时间，一起来放松聊聊天吧。"
                };
            }
            if (routine.ActivityId >= 11 && routine.ActivityId <= 15)
            {
                return girl switch
                {
                    0 => "下午好！刚忙完网球部和学校这边的事，正想找你聊聊天呢。",
                    1 => "下午好，刚结束图书委员和放学后的事，总算可以松一口气啦。",
                    _ => "下午好～刚忙完放学后的安排，现在正好有空陪你说话。"
                };
            }
            if (routine.ActivityId == 16)
            {
                return girl switch
                {
                    0 => "你来啦！我刚才正在房间里温习功课，正好放下笔休息一下陪你聊聊。",
                    1 => "我刚在看书做题呢……刚好也有点累了，就陪你聊一会儿吧。",
                    _ => "欢迎过来～我刚才正在整理功课，正好停下来休息，今天过得怎么样？"
                };
            }
            if (routine.ActivityId == 19 || routine.ActivityId == 20 || routine.ActivityId == 26 || h >= 21)
            {
                return girl switch
                {
                    0 => "晚上好～我已经洗完澡换上睡衣在房间里放松啦，今天一天辛苦了哦。",
                    1 => "晚上好，我已经洗漱完换上居家服了……今天过得怎么样，跟我说说吧。",
                    _ => "晚上好呀～刚洗完澡换了舒服的居家睡衣，今晚慢慢陪你聊会儿天吧。"
                };
            }
            return girl switch
            {
                0 => "你来啦！我现在正好在房间里休息，今天有什么想和我分享的事吗？",
                1 => "来得正好，我正待在房间里听歌放松呢。今天想聊些什么？",
                _ => "欢迎来找我～我现在正好在房间悠闲休息，随时都可以陪你聊天哦。"
            };
        }

        private static LovePlusAiOutfitScheduleKind ResolveOutfitKind(sbyte activity, int appearanceCategory, int dayKind)
        {
            if (appearanceCategory == 6 || appearanceCategory == 10 || appearanceCategory == 15 ||
                activity == 1 || activity == 2 || activity == 19 || activity == 20 || activity == 26)
                return LovePlusAiOutfitScheduleKind.Nightwear;

            if (appearanceCategory == 0 || appearanceCategory == 1 ||
                (activity >= 4 && activity <= 9) || (activity >= 11 && activity <= 15) || activity == 27 || activity == 28 ||
                (dayKind == 0 && (activity == 3 || activity == 10)))
                return LovePlusAiOutfitScheduleKind.SchoolUniform;

            return LovePlusAiOutfitScheduleKind.Casual;
        }

        private static (string Mood, float Intensity, string Face, uint Motion) ResolveMoodAndWelcomePose(sbyte activity, int hour)
        {
            if (activity == 1 || activity == 26 || hour < 6 || hour >= 23)
                return (LovePlusAiMoodState.Affectionate, 0.48f, "face_054", 700u);
            if (activity == 2 || activity == 3 || hour < 9)
                return (LovePlusAiMoodState.Happy, 0.58f, "face_001", 70u);
            if (activity == 19 || activity == 20 || hour >= 21)
                return (LovePlusAiMoodState.Affectionate, 0.55f, "face_005", 70u);
            if (activity == 16)
                return (LovePlusAiMoodState.Curious, 0.45f, "face_005", 48u);
            return (LovePlusAiMoodState.Calm, 0.40f, "face_005", 70u);
        }

        private static string DescribePeriod(int hour)
        {
            if (hour < 5) return "深夜";
            if (hour < 9) return "清晨";
            if (hour < 11) return "上午";
            if (hour < 14) return "午间";
            if (hour < 17) return "下午";
            if (hour < 19) return "傍晚";
            if (hour < 23) return "夜晚";
            return "深夜";
        }

        private static (string Title, string Narrative) DescribeActivity(int girl, sbyte activity, int dayKind, int hour)
        {
            var clubName = girl == 0 ? "网球部活动" : girl == 1 ? "图书委员与阅读" : "放学后打工与社团";
            var hobbyName = girl == 0 ? "在房间看书与练习料理笔记" : girl == 1 ? "在房间戴耳机听摇滚乐与看书" : "在房间泡茶看书、整理家务";
            switch (activity)
            {
                case 1: return ("就寝休息", "深夜就寝时段，已换上居家睡衣，略带睡意与温柔");
                case 2: return ("晨起洗漱", "刚起床洗漱整理，准备迎接新的一天");
                case 3: return ("早餐与晨间准备", dayKind <= 1 ? "吃早饭并整理书包准备出门上学" : "休息日早晨悠闲享用早餐");
                case 4:
                case 5: return ("上学途中", "穿着校服准备前往学校");
                case 6:
                case 7:
                case 27: return ("学校上课时间", "在学校上课学习中，趁短暂空档回复消息");
                case 8:
                case 9:
                case 28: return ("学校课间休息", "刚下课在教室课间休息，穿着校服和你聊天");
                case 10: return (dayKind == 0 ? "学校午休与午餐" : "午饭时光", dayKind == 0 ? "在学校吃午饭度过午休" : "在家悠闲吃午饭休息");
                case 11:
                case 12:
                case 13: return (clubName, "放学后参与" + clubName);
                case 14:
                case 15: return ("放学归家", "傍晚刚从外面回到家里房间，准备放松一下");
                case 16: return ("温习功课", "在房间书桌前认真写作业、温习功课");
                case 17: return ("晚餐时光", "正在享用晚饭或刚吃完晚饭休息");
                case 18: return ("房间自由放松", hobbyName);
                case 19: return ("沐浴洗漱", "刚洗完澡吹干头发，换上了舒适的居家睡衣");
                case 20: return ("睡衣夜间放松", "穿着居家睡衣在夜晚柔和灯光的房间里放松夜聊");
                case 21:
                case 22:
                case 23:
                case 24:
                case 25: return ("假日休闲时光", "休息日穿着私服享受散步、逛街或个人兴趣时光");
                case 26: return ("睡前准备", "夜深了刚刷完牙做好睡前准备，穿着居家睡衣");
                default:
                    return (hour >= 21 || hour < 6 ? "夜间居家休息" : "房间日常时光", hobbyName);
            }
        }

        private static string CleanLabel(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var cleaned = raw.Replace("\r", "").Replace("\n", " ").Trim();
            return cleaned.Length == 0 ? null : cleaned;
        }
    }
}
