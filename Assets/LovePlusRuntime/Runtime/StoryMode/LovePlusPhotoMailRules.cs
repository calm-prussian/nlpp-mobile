using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Byte-accurate 3DS Photo Mail (LP_PHOTO_MAIL) staging, delivery, and 3D
    /// capture descriptor rules recovered from code.bin FUN_0028657c,
    /// FUN_00284228, FUN_0027f564, FUN_0027e744, and FUN_00422f58.
    /// </summary>
    public static class LovePlusPhotoMailRules
    {
        // Persisted staged Photo Mail slot (native mailbox + 0x426e / Section 15 + 0x2F2F).
        public const uint StagedKnownKey = 0x4c4d0f00u;
        public const uint StagedMailIdKey = 0x4c4d0f01u;
        public const uint StagedExtraByteKey = 0x4c4d0f02u;
        public const uint StagedDayKey = 0x4c4d0f03u;

        // Exact 22 casual clothing unlock bit indices scanned by FUN_0028657c (0..14 and 31..37; 15..30 swimsuits skipped).
        public static readonly IReadOnlyList<byte> EligibleTryOnClothingBits = Array.AsReadOnly(new byte[]
        {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14,
            31, 32, 33, 34, 35, 36, 37
        });

        private static readonly int[] OutingSpots = { 4, 25, 28, 1, 18, 165, 166 };
        private static readonly int[] ShoppingSpots = { 17, 230, 232, 419, 420, 421, 424, 71, 65, 102, 103, 104, 170, 308, 309, 310 };
        private static readonly int[] TryOnSpots = { 421, 102 };
        private static readonly int[] BedroomSpots = { 37, 41, 44 };
        private static readonly short[] YukataClothSelectors = { 85, 170, 250 };
        private static readonly uint[] SummerFestivalStoryFlags = { 0x94001f04u, 0x8b001f22u, 0x81001f0au };

        private static readonly int[,] OutingAndShoppingMotions =
        {
            { 568, 568 },
            { 628, 640 },
            { 702, 708 }
        };

        private static readonly int[,] BedroomSelfieMotions =
        {
            { 586, 592 },
            { 652, 658 },
            { 720, 726 }
        };

        private static readonly int[] TryOnMotions = { 580, 646, 714 };

        private static readonly int[,] YukataMotions =
        {
            { 568, 568, 580 },
            { 628, 640, 646 },
            { 702, 708, 714 }
        };

        public readonly struct CapturePlan
        {
            public CapturePlan(
                int mailId,
                int girl,
                int spotSelector,
                int clockHour,
                int motionSelector,
                int cameraSelector,
                short? overrideCloth0,
                byte overrideVariant0,
                bool clearBottomSlot1,
                int? overrideHairSelector,
                bool removeCoat,
                bool clearOuterAndHandProps)
            {
                MailId = mailId;
                Girl = girl;
                SpotSelector = spotSelector;
                ClockHour = clockHour;
                MotionSelector = motionSelector;
                CameraSelector = cameraSelector;
                OverrideCloth0 = overrideCloth0;
                OverrideVariant0 = overrideVariant0;
                ClearBottomSlot1 = clearBottomSlot1;
                OverrideHairSelector = overrideHairSelector;
                RemoveCoat = removeCoat;
                ClearOuterAndHandProps = clearOuterAndHandProps;
            }

            public int MailId { get; }
            public int Girl { get; }
            public int SpotSelector { get; }
            public int ClockHour { get; }
            public int MotionSelector { get; }
            public int CameraSelector { get; }
            public short? OverrideCloth0 { get; }
            public byte OverrideVariant0 { get; }
            public bool ClearBottomSlot1 { get; }
            public int? OverrideHairSelector { get; }
            public bool RemoveCoat { get; }
            public bool ClearOuterAndHandProps { get; }
        }

        /// <summary>
        /// All 10 native mail IDs that set LP_PHOTO_MAIL attachment flag 0x20 in code.bin
        /// (8 single-heroine Lover Photo Mails + 2 StreetPass 2-girl Photo Mails).
        /// Note: 0x584 is unconditionally rejected in FUN_00284228 and sent text-only by FUN_002861c4.
        /// </summary>
        public static bool IsPhotoMailId(int nativeMailId) =>
            nativeMailId is 0x57B or 0x57C or 0x58B or 0x58C or 0x58D or 0x58E or 0x58F or 0x590 or 0x597 or 0x5A5;

        public static uint EncodeDayKey(DateTime date) =>
            (uint)(date.Year * 10000 + date.Month * 100 + date.Day);

        // FUN_003cd050: 1-based 7-day block of month ((day - 1) / 7 + 1).
        public static int WeekOfMonth(DateTime date) => (date.Day - 1) / 7 + 1;

        public static bool TryReadStaged(ScenarioGameState state, out int mailId, out byte extraByte)
        {
            mailId = 0;
            extraByte = 0;
            if (state == null ||
                !state.TryReadNativeValue(StagedKnownKey, out var known) || known != 1u ||
                !state.TryReadNativeValue(StagedMailIdKey, out var rawId) || rawId == 0u)
            {
                return false;
            }
            mailId = (int)rawId;
            extraByte = state.TryReadNativeValue(StagedExtraByteKey, out var rawExtra)
                ? (byte)(rawExtra & 0xFFu)
                : (byte)0;
            return IsPhotoMailId(mailId);
        }

        public static void StageExplicit(ScenarioGameState state, DateTime date, int mailId, byte extraByte = 0)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (!IsPhotoMailId(mailId)) throw new ArgumentOutOfRangeException(nameof(mailId));
            state.WriteNativeValue(StagedKnownKey, 1u);
            state.WriteNativeValue(StagedMailIdKey, (uint)mailId);
            state.WriteNativeValue(StagedExtraByteKey, extraByte);
            state.WriteNativeValue(StagedDayKey, EncodeDayKey(date));
        }

        public static void ConsumeStaged(ScenarioGameState state)
        {
            if (state == null) return;
            if (state.TryReadNativeValue(StagedKnownKey, out var known) && known != 0u)
                state.WriteNativeValue(StagedKnownKey, 0u);
        }

        public static bool ClearStagedOnDayChange(ScenarioGameState state, DateTime currentDay)
        {
            if (state == null) return false;
            if (state.TryReadNativeValue(StagedDayKey, out var stagedDay) &&
                stagedDay == EncodeDayKey(currentDay))
            {
                return false;
            }
            var changed = false;
            if (state.TryReadNativeValue(StagedKnownKey, out var known) && known != 0u)
            {
                state.WriteNativeValue(StagedKnownKey, 0u);
                changed = true;
            }
            if (state.TryReadNativeValue(StagedDayKey, out var dayKey) && dayKey != 0u)
            {
                state.WriteNativeValue(StagedDayKey, 0u);
                changed = true;
            }
            return changed;
        }

        /// <summary>
        /// Evaluates code.bin FUN_0028657c once per calendar day (matching Lover startup
        /// staging in FUN_004ce32c state 8). Returns true if persisted state changed.
        /// </summary>
        public static bool EnsureStagedForDay(
            ScenarioGameState state,
            LovePlusProgressionState progression,
            DateTime now,
            LovePlusLoverCalendar calendar)
        {
            if (state == null || progression?.LoverMode?.IsActive != true) return false;
            var lover = progression.LoverMode;
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue || !lover.Friendship.HasValue)
                return false;

            var todayKey = EncodeDayKey(now);
            if (state.TryReadNativeValue(StagedDayKey, out var evaluatedDay) && evaluatedDay == todayKey)
                return false;

            if (TryEvaluateStagingCascade(state, progression, now, calendar, out var mailId, out var extraByte))
            {
                state.WriteNativeValue(StagedKnownKey, 1u);
                state.WriteNativeValue(StagedMailIdKey, (uint)mailId);
                state.WriteNativeValue(StagedExtraByteKey, extraByte);
                state.WriteNativeValue(StagedDayKey, todayKey);
                return true;
            }

            // Record that today's cascade was evaluated so RNG-bearing branches
            // (or later state checks) are not re-polled every second on the same day.
            var hadPending = state.TryReadNativeValue(StagedKnownKey, out var prevKnown) && prevKnown != 0u;
            if (hadPending) state.WriteNativeValue(StagedKnownKey, 0u);
            state.WriteNativeValue(StagedDayKey, todayKey);
            return true;
        }

        /// <summary>
        /// Priority cascade from code.bin FUN_0028657c (param_5 = 0).
        /// </summary>
        public static bool TryEvaluateStagingCascade(
            ScenarioGameState state,
            LovePlusProgressionState progression,
            DateTime now,
            LovePlusLoverCalendar calendar,
            out int stagedMailId,
            out byte extraByte)
        {
            stagedMailId = 0;
            extraByte = 0;
            if (state == null || progression?.LoverMode?.IsActive != true) return false;
            var lover = progression.LoverMode;
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue || !lover.Friendship.HasValue)
                return false;

            var girl = lover.GirlId;
            if (girl < 0 || girl > 2) return false;

            // 1. 0x5A5 (1445): 4th Sunday of August Summer Festival Yukata photo.
            if (EvaluateCondition(state, progression, 0x5A5, now, holiday: true, calendar, deliveryPhase: false))
            {
                stagedMailId = 0x5A5;
                return true;
            }

            // 2. 0x58E (1422): Solo shopping photo (relDays % 30 == 23, flags_20c & 0x80 != 0).
            if (EvaluateCondition(state, progression, 0x58E, now, holiday: false, calendar, deliveryPhase: false))
            {
                stagedMailId = 0x58E;
                return true;
            }

            // 3. 0x597 (1431): Trying on clothes photo (relDays % 30 == 23, flags_20c & 0x80 == 0).
            // If all 22 eligible casual bits are already unlocked, FUN_0028657c falls through to 0x590.
            if (EvaluateCondition(state, progression, 0x597, now, holiday: false, calendar, deliveryPhase: false))
            {
                var lockedBits = CollectLockedTryOnClothingBits(lover.Appearance);
                if (lockedBits.Count > 0)
                {
                    stagedMailId = 0x597;
                    extraByte = lockedBits[(int)state.NextRandom((uint)lockedBits.Count)];
                    return true;
                }
            }

            // 4. 0x590 (1424): Special date hairstyle preview photo.
            if (EvaluateCondition(state, progression, 0x590, now, holiday: false, calendar, deliveryPhase: false) &&
                TrySelectDistinctPreviewHairChoice(girl, lover.Appearance, state.NextRandom, out var hairChoice))
            {
                stagedMailId = 0x590;
                extraByte = hairChoice;
                return true;
            }

            // (5. 0x57B / 0x584 / 0x57C: StreetPass 2-girl buffer; skipped when no StreetPass partner is buffered.)

            // 6. 0x58F (1423): "Today's Me ♪" rank >= 5 milestone bedroom selfie.
            if (EvaluateCondition(state, progression, 0x58F, now, holiday: false, calendar, deliveryPhase: false))
            {
                stagedMailId = 0x58F;
                return true;
            }

            // 7. 0x58B / 0x58C / 0x58D (1419..1421): Sunday or school-vacation Wednesday outing photo.
            if (EvaluateCondition(state, progression, 0x58B, now, holiday: true, calendar, deliveryPhase: false))
            {
                stagedMailId = 0x58B + (int)state.NextRandom(3u);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Evaluates code.bin FUN_00284228 with param_5 = 1 (delivery phase inside FUN_0027e744).
        /// </summary>
        public static bool CanDeliverStaged(
            ScenarioGameState state,
            LovePlusProgressionState progression,
            int mailId,
            DateTime now,
            bool holiday,
            LovePlusLoverCalendar calendar,
            uint? relationshipDaysOverride = null) =>
            EvaluateCondition(state, progression, mailId, now, holiday, calendar, deliveryPhase: true, relationshipDaysOverride);

        private static bool EvaluateCondition(
            ScenarioGameState state,
            LovePlusProgressionState progression,
            int mailId,
            DateTime now,
            bool holiday,
            LovePlusLoverCalendar calendar,
            bool deliveryPhase,
            uint? relationshipDaysOverride = null)
        {
            var lover = progression?.LoverMode;
            if (state == null || lover?.IsActive != true ||
                !lover.CharacterType.HasValue || !lover.Feeling.HasValue || !lover.Friendship.HasValue)
            {
                return false;
            }

            var girl = lover.GirlId;
            var busyToday = IsBusyWithDateToday(state, lover, now);
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);

            switch (mailId)
            {
                case 0x5A5:
                {
                    if (now.DayOfWeek != DayOfWeek.Sunday || now.Month != 8 || WeekOfMonth(now) != 4)
                        return false;
                    if (!deliveryPhase) return true;
                    if (now.Hour < 15 || now.Hour > 17) return false;
                    var stage = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value);
                    if (stage < 2) return false;
                    return SummerFestivalStoryFlags.Any(flag => state.ReadBitFlag(flag) != 0);
                }

                case 0x58E:
                case 0x597:
                {
                    var rank = LovePlusFriendModeNativeRules.RelationshipRank(lover.Friendship.Value);
                    if (rank < 4 || busyToday || lover.Appearance == null) return false;
                    uint relDays;
                    if (relationshipDaysOverride.HasValue) relDays = relationshipDaysOverride.Value;
                    else if (!new LovePlusLoverStatisticsState(state).TryReadClockTotal(0x10, out relDays)) return false;
                    if ((relDays % 30u) != 23u) return false;
                    var altParity = (lover.Appearance.flags_20c & 0x80u) != 0;
                    if (mailId == 0x58E ? !altParity : altParity) return false;
                    if (!deliveryPhase) return true;
                    var effectiveHoliday = calendar != null
                        ? (now.DayOfWeek == DayOfWeek.Sunday || calendar.IsSchoolHoliday(now))
                        : holiday;
                    return effectiveHoliday ? band == 3 : band == 4;
                }

                case 0x590:
                {
                    if (HasReceived(state, progression, 0x590, girl)) return false;
                    if (!IsAppointmentActive(lover.Appointments?.Record(1))) return false;
                    return HasReceived(state, progression, 0x4c4, girl);
                }

                case 0x58F:
                {
                    var rank = LovePlusFriendModeNativeRules.RelationshipRank(lover.Friendship.Value);
                    if (rank < 5 || HasReceived(state, progression, 0x58F, girl)) return false;
                    return ((now.DayOfYear - 1) % 7) != 0;
                }

                case 0x58B:
                case 0x58C:
                case 0x58D:
                {
                    if (busyToday) return false;
                    if (now.DayOfWeek != DayOfWeek.Sunday)
                    {
                        if (now.DayOfWeek != DayOfWeek.Wednesday || !IsLongSchoolVacation(calendar, now))
                            return false;
                    }
                    if (!deliveryPhase) return true;
                    return mailId switch
                    {
                        0x58B => band == 2,
                        0x58C => band == 3,
                        _ => band == 4
                    };
                }

                default:
                    return false;
            }
        }

        public static bool IsBusyWithDateToday(ScenarioGameState state, LovePlusLoverModeState lover, DateTime now)
        {
            if (state != null && state.ReadBitFlag(0x0400063cu) != 0) return true;
            var appts = lover?.Appointments;
            if (appts != null)
            {
                for (var slot = 0; slot <= 1; slot++)
                {
                    var rec = appts.Record(slot);
                    if (IsAppointmentActive(rec) && rec.Date.HasValue && rec.Date.Value.Date == now.Date)
                        return true;
                }
            }
            return false;
        }

        private static bool IsAppointmentActive(LovePlusLoverAppointmentRecord record) =>
            record != null && record.TryReadNativeStatus(out var status) && status is >= 1 and <= 3;

        private static bool IsLongSchoolVacation(LovePlusLoverCalendar calendar, DateTime now)
        {
            if (calendar == null) return false;
            return (calendar.TryIsDay(now, 115, out var summer) && summer) ||
                   (calendar.TryIsDay(now, 121, out var winter) && winter) ||
                   (calendar.TryIsDay(now, 127, out var spring) && spring);
        }

        private static bool HasReceived(ScenarioGameState state, LovePlusProgressionState progression, int mailId, int girl)
        {
            if (new LovePlusLoverMailNotificationState(state).TryReadReceived(mailId, girl, out var received))
                return received;
            return progression?.FriendMode?.Communications?.Mail?.Any(m =>
                m.Direction == LovePlusFriendMailDirection.Incoming &&
                m.NativeMailId == mailId &&
                m.GirlSelector == girl) == true;
        }

        public static List<byte> CollectLockedTryOnClothingBits(LovePlusLoverAppearanceState appearance)
        {
            var result = new List<byte>(EligibleTryOnClothingBits.Count);
            var words = appearance?.clothing_unlock_2bc;
            foreach (var bit in EligibleTryOnClothingBits)
            {
                var wordIndex = bit >> 5;
                var unlocked = words != null && wordIndex < words.Length &&
                    (words[wordIndex] & (1u << (bit & 31))) != 0u;
                if (!unlocked) result.Add(bit);
            }
            return result;
        }

        public static bool TrySelectDistinctPreviewHairChoice(
            int girl,
            LovePlusLoverAppearanceState appearance,
            Func<uint, uint> nextRandom,
            out byte hairChoice)
        {
            hairChoice = 0;
            if (appearance == null || appearance.hair_210 < 0 || nextRandom == null) return false;
            var family = (int)appearance.hair_210;
            var currentChoice = (int)appearance.hair_212;
            var currentSel = LovePlusLoverDateHair.Selector(girl, family, currentChoice);
            var currentHair = currentSel >= 0 ? LovePlusCoordinateAccessories.GetHairBySelector((uint)girl, currentSel) : null;

            bool IsValid(int candidate)
            {
                if (candidate < 0 || candidate >= 21 || candidate == currentChoice) return false;
                var sel = LovePlusLoverDateHair.Selector(girl, family, candidate);
                if (sel < 0 || sel == currentSel) return false;
                var rec = LovePlusCoordinateAccessories.GetHairBySelector((uint)girl, sel);
                if (rec == null) return false;
                if (currentHair != null && rec.family == currentHair.family && rec.style == currentHair.style)
                    return false;
                return true;
            }

            var valid = new List<byte>(21);
            for (var c = 0; c < 21; c++)
                if (IsValid(c)) valid.Add((byte)c);
            if (valid.Count == 0) return false;

            // Mirror FUN_0028657c rejection sampling (draws mod 24, skips 21..23 & current hair),
            // bounded to 64 attempts before deterministic fallback over valid candidates.
            for (var attempt = 0; attempt < 64; attempt++)
            {
                var draw = (int)nextRandom(24u);
                if (draw < 21 && IsValid(draw))
                {
                    hairChoice = (byte)draw;
                    return true;
                }
            }

            hairChoice = valid[(int)nextRandom((uint)valid.Count)];
            return true;
        }

        /// <summary>
        /// Exact code.bin FUN_00422f58 + DAT_007a7640 casual try-on outfit table for mail 0x597.
        /// </summary>
        public static bool TryResolveTryOnOutfit(int girl, int clothBit, out short clothSelector, out byte variant)
        {
            clothSelector = -1;
            variant = 0;
            if (girl < 0 || girl > 2) return false;
            if (clothBit >= 0 && clothBit <= 14)
            {
                var baseSelector = girl == 0 ? 383 : girl == 1 ? 399 : 414;
                clothSelector = (short)(baseSelector + clothBit / 2);
                variant = (byte)(clothBit % 2);
                return true;
            }
            if (clothBit == 31)
            {
                clothSelector = (short)(girl == 0 ? 469 : girl == 1 ? 533 : 599);
                variant = 0;
                return true;
            }
            if (clothBit >= 32 && clothBit <= 37)
            {
                var baseSelector = girl == 0 ? 502 : girl == 1 ? 566 : 632;
                var group = (clothBit - 32) / 2;
                var sub = (clothBit - 32) % 2;
                clothSelector = (short)(baseSelector + group * 7);
                variant = (byte)((girl == 2 ? 101 : 1) + sub);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Maps each single-girl Photo Mail motion selector (0x007bd7a2) to its dedicated
        /// PHOTOMAIL .cdb camera preset selector (75..79 Manaka, 157..161 Rinko, 241..245 Nene).
        /// </summary>
        public static int CameraSelectorForMotion(int girl, int motionSelector)
        {
            return girl switch
            {
                0 => motionSelector switch
                {
                    568 => 75,
                    574 => 76,
                    580 => 77,
                    586 => 78,
                    592 => 79,
                    _ => 75
                },
                1 => motionSelector switch
                {
                    628 => 157,
                    640 => 158,
                    646 => 159,
                    652 => 160,
                    658 => 161,
                    _ => 157
                },
                _ => motionSelector switch
                {
                    702 => 241,
                    708 => 242,
                    714 => 243,
                    720 => 244,
                    726 => 245,
                    _ => 241
                }
            };
        }

        /// <summary>
        /// Maps each direct MotionList index from code.bin 0x007bd7a2 (passed directly to
        /// FUN_005b8bd0 -> FUN_0021fab0 by MailPhoto::ApplyPose 0x00279708) to its physical
        /// LPAP package ID and dedicated PHOTOMAIL clip name in loveplus_animations.lpap.
        /// </summary>
        public static bool TryResolveDirectMotionResource(int motionListIndex, out int physicalPackageId, out string clipName)
        {
            switch (motionListIndex)
            {
                case 568: physicalPackageId = 3083; clipName = "m_31007_10"; return true;
                case 574: physicalPackageId = 3089; clipName = "m_31017_10"; return true;
                case 580: physicalPackageId = 3095; clipName = "m_31027_10"; return true;
                case 586: physicalPackageId = 3101; clipName = "m_31037_10"; return true;
                case 592: physicalPackageId = 3107; clipName = "m_31047_10"; return true;
                case 628: physicalPackageId = 3143; clipName = "m_31107_10"; return true;
                case 640: physicalPackageId = 3155; clipName = "m_31127_10"; return true;
                case 646: physicalPackageId = 3161; clipName = "m_31137_10"; return true;
                case 652: physicalPackageId = 3167; clipName = "m_31147_10"; return true;
                case 658: physicalPackageId = 3173; clipName = "m_31157_10"; return true;
                case 702: physicalPackageId = 3217; clipName = "m_31227_10"; return true;
                case 708: physicalPackageId = 3223; clipName = "m_31237_10"; return true;
                case 714: physicalPackageId = 3229; clipName = "m_31247_10"; return true;
                case 720: physicalPackageId = 3235; clipName = "m_31257_10"; return true;
                case 726: physicalPackageId = 3241; clipName = "m_31267_10"; return true;
                default:
                    physicalPackageId = 0;
                    clipName = null;
                    return false;
            }
        }

        /// <summary>
        /// Builds the exact 3D Photo Mail capture plan from code.bin FUN_0027f564.
        /// Uses a caller-supplied RNG (presentation/capture RNG, never mutating ScenarioGameState RNG after receipt).
        /// </summary>
        public static CapturePlan BuildCapturePlan(
            int mailId,
            int girl,
            byte? downloadedGroup,
            LovePlusLoverAppearanceState appearance,
            Func<uint, uint> nextRandom)
        {
            girl = Math.Max(0, Math.Min(2, girl));
            uint Draw(uint max) => nextRandom != null && max > 1 ? nextRandom(max) % max : 0u;

            switch (mailId)
            {
                case 0x58B:
                case 0x58C:
                case 0x58D:
                {
                    var forbidden = mailId == 0x58D ? 165 : 166;
                    var spot = 4;
                    for (var attempt = 0; attempt < 30; attempt++)
                    {
                        var candidate = OutingSpots[(int)Draw((uint)OutingSpots.Length)];
                        if (candidate != forbidden)
                        {
                            spot = candidate;
                            break;
                        }
                    }
                    var hour = mailId == 0x58B ? 9 : mailId == 0x58C ? 12 : 17;
                    var motion = OutingAndShoppingMotions[girl, (int)Draw(2u)];
                    return new CapturePlan(mailId, girl, spot, hour, motion, CameraSelectorForMotion(girl, motion),
                        overrideCloth0: null, overrideVariant0: 0, clearBottomSlot1: false,
                        overrideHairSelector: null, removeCoat: false, clearOuterAndHandProps: true);
                }

                case 0x58E:
                {
                    var spot = ShoppingSpots[(int)Draw((uint)ShoppingSpots.Length)];
                    var motion = OutingAndShoppingMotions[girl, (int)Draw(2u)];
                    return new CapturePlan(mailId, girl, spot, 12, motion, CameraSelectorForMotion(girl, motion),
                        overrideCloth0: null, overrideVariant0: 0, clearBottomSlot1: false,
                        overrideHairSelector: null, removeCoat: false, clearOuterAndHandProps: false);
                }

                case 0x58F:
                {
                    var spot = BedroomSpots[girl];
                    var motion = BedroomSelfieMotions[girl, (int)Draw(2u)];
                    return new CapturePlan(mailId, girl, spot, 12, motion, CameraSelectorForMotion(girl, motion),
                        overrideCloth0: null, overrideVariant0: 0, clearBottomSlot1: false,
                        overrideHairSelector: null, removeCoat: true, clearOuterAndHandProps: true);
                }

                case 0x590:
                {
                    var spot = BedroomSpots[girl];
                    var motion = BedroomSelfieMotions[girl, (int)Draw(2u)];
                    int? hairSelector = null;
                    if (appearance != null && appearance.hair_210 >= 0 && downloadedGroup.HasValue)
                    {
                        var resolved = LovePlusLoverDateHair.Selector(girl, appearance.hair_210, downloadedGroup.Value);
                        if (resolved >= 0) hairSelector = resolved;
                    }
                    return new CapturePlan(mailId, girl, spot, 12, motion, CameraSelectorForMotion(girl, motion),
                        overrideCloth0: null, overrideVariant0: 0, clearBottomSlot1: false,
                        overrideHairSelector: hairSelector, removeCoat: true, clearOuterAndHandProps: true);
                }

                case 0x597:
                {
                    var spot = TryOnSpots[(int)Draw((uint)TryOnSpots.Length)];
                    var motion = TryOnMotions[girl];
                    short? cloth0 = null;
                    byte var0 = 0;
                    if (TryResolveTryOnOutfit(girl, downloadedGroup ?? 0, out var resolvedCloth, out var resolvedVar))
                    {
                        cloth0 = resolvedCloth;
                        var0 = resolvedVar;
                    }
                    return new CapturePlan(mailId, girl, spot, 12, motion, CameraSelectorForMotion(girl, motion),
                        overrideCloth0: cloth0, overrideVariant0: var0, clearBottomSlot1: false,
                        overrideHairSelector: null, removeCoat: true, clearOuterAndHandProps: true);
                }

                case 0x5A5:
                {
                    var spot = BedroomSpots[girl];
                    var motion = YukataMotions[girl, (int)Draw(3u)];
                    return new CapturePlan(mailId, girl, spot, 12, motion, CameraSelectorForMotion(girl, motion),
                        overrideCloth0: YukataClothSelectors[girl], overrideVariant0: 0, clearBottomSlot1: true,
                        overrideHairSelector: null, removeCoat: true, clearOuterAndHandProps: true);
                }

                default:
                {
                    var spot = BedroomSpots[girl];
                    var motion = OutingAndShoppingMotions[girl, 0];
                    return new CapturePlan(mailId, girl, spot, 12, motion, CameraSelectorForMotion(girl, motion),
                        overrideCloth0: null, overrideVariant0: 0, clearBottomSlot1: false,
                        overrideHairSelector: null, removeCoat: true, clearOuterAndHandProps: true);
                }
            }
        }
    }
}
