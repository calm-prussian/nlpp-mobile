namespace LovePlus.Scenario
{
    /// <summary>
    /// The six hearts count completed ability segments; the bar shows only
    /// progress within the current segment. code.bin 003e099c / 003e0a44,
    /// with thresholds at 007c6cd4, shared by Schedule and CmdJudge.
    /// </summary>
    public static class LovePlusAbilityDisplay
    {
        public const int HeartCount = 6;
        public const int PointsPerHeart = 42;
        public const int FullHeartValue = HeartCount * PointsPerHeart;

        public static int GetHeartCount(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
            {
                return 0;
            }
            if (value >= FullHeartValue)
            {
                return HeartCount;
            }
            return (int)(value / PointsPerHeart);
        }

        public static float GetBarFill(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
            {
                return 0f;
            }
            if (value >= FullHeartValue)
            {
                return 1f;
            }
            return (value - GetHeartCount(value) * PointsPerHeart) / PointsPerHeart;
        }
    }
}
