namespace LovePlus.Scenario
{
    /// <summary>35fa58 maps a signed16 map to its lunch-box background, or -1.
    /// Native1068 tests only availability; it does not start dining or consume an item.</summary>
    public static class LovePlusLoverDateLunchBoxMap
    {
        public static short Background(uint rawMap)
        {
            switch (unchecked((short)rawMap))
            {
                case 1: return 33;
                case 2: return 217;
                case 204: return 282;
                case 302: return 311;
                case 303: return 34;
                case 401: return 343;
                case 405: return 357;
                case 11502: return 344;
                default: return -1;
            }
        }
    }
}
