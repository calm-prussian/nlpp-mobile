namespace LovePlus.Scenario
{
    /// <summary>Native61 ->3ad644. The map argument is independent of Date.mainMap;
    /// only area4 reads the execution month from Date.context+48.</summary>
    public static class LovePlusLoverDateWalkRules
    {
        // Native858 ->364370. This is a SpotParam flag with special selector
        // overrides, not an indoor or static/dynamic-renderer classification.
        public static uint BackgroundFlag858(uint rawBackground) =>
            LovePlusLoverDateStageRules.IsExcluded(unchecked((short)rawBackground)) ? 1u : 0u;

        // The caller owns Date presence and the no-argument default (467).
        public static uint WalkingBackground(uint rawMap, int executionMonth)
        {
            var map = unchecked((short)rawMap);
            uint background;
            switch (LovePlusMapAreaRules.Area(rawMap))
            {
                case 0: background = 478; break;
                case 1: background = 468; break;
                case 2: background = 474; break;
                case 3: background = 475; break;
                case 4:
                    var month = unchecked((sbyte)executionMonth);
                    background = month >= 9 && month <= 11 ? 470u : 469u;
                    break;
                case 6: background = 480; break;
                case 7: background = 476; break;
                default: background = 467; break;
            }
            switch (map)
            {
                case 1: case 2: return 479;
                case 5: case 6: return 467;
                case 303: case 304: case 305: case 306: case 309: case 311: return 471;
                case 602: return 468;
                default: return background;
            }
        }
    }
}
