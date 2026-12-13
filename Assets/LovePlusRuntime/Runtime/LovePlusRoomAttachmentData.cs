using System;

namespace LovePlus.Models
{
    /// <summary>
    /// Original 0x1d1530..0x1d1690 stationary 3D room attachments (seasonal bedding
    /// and nighttime curtains) and fallback clock derivation from BGParam contextMask.
    /// </summary>
    public static class LovePlusRoomAttachmentData
    {
        private static readonly byte[][] PeriodThresholds =
        {
            new byte[] { 7, 16, 17 },
            new byte[] { 7, 16, 17 },
            new byte[] { 6, 17, 18 },
            new byte[] { 6, 17, 18 },
            new byte[] { 6, 17, 18 },
            new byte[] { 5, 18, 19 },
            new byte[] { 5, 18, 19 },
            new byte[] { 5, 18, 19 },
            new byte[] { 6, 17, 18 },
            new byte[] { 6, 17, 18 },
            new byte[] { 6, 17, 18 },
            new byte[] { 7, 16, 17 },
        };

        private static readonly string[] WinterBeddingModels =
        {
            "Package_02429/i_obj_031_00",
            "Package_02430/i_obj_032_00",
            "Package_02431/i_obj_033_00",
        };

        private static readonly string[] SummerBeddingModels =
        {
            "Package_02508/i_obj_107_00",
            "Package_02509/i_obj_108_00",
            "Package_02510/i_obj_109_00",
        };

        private static readonly string[] NightCurtainModels =
        {
            "Package_02498/i_obj_101_00",
            "Package_02502/i_obj_103_00",
            "Package_02506/i_obj_105_00",
        };

        /// <summary>
        /// Original 0x70e14c period band: 0 = day, 1 = evening, 2 = night.
        /// </summary>
        public static int TimeBand(DateTime clock)
        {
            var thresholds = PeriodThresholds[clock.Month - 1];
            return clock.Hour < thresholds[0] ? 2 :
                clock.Hour < thresholds[1] ? 0 :
                clock.Hour < thresholds[2] ? 1 : 2;
        }

        /// <summary>
        /// Original 0x1d1530..0x1d1550: months 1..4 and 10..12 use winter bedding;
        /// months 5..9 use summer bedding.
        /// </summary>
        public static string SeasonalBeddingModel(int sceneType, int month)
        {
            if ((uint)sceneType >= 9) return null;
            var girl = sceneType / 3;
            var winter = month <= 4 || month >= 10;
            return winter ? WinterBeddingModels[girl] : SummerBeddingModels[girl];
        }

        /// <summary>
        /// Original 0x1d1554..0x1d1690: night band (2) attaches closed curtains.
        /// </summary>
        public static string NightCurtainModel(int sceneType, DateTime clock)
        {
            if ((uint)sceneType >= 9 || TimeBand(clock) != 2) return null;
            return NightCurtainModels[sceneType / 3];
        }

        public static DateTime FallbackClock(uint contextMask)
        {
            var month = (contextMask & 0x02u) != 0 ? 7 :
                (contextMask & 0x04u) != 0 ? 10 :
                (contextMask & 0x08u) != 0 ? 1 : 4;
            var hour = (contextMask & 0x40u) != 0 ? 22 :
                (contextMask & 0x20u) != 0 ? 17 : 12;
            return new DateTime(2026, month, 15, hour, 0, 0);
        }
    }
}
