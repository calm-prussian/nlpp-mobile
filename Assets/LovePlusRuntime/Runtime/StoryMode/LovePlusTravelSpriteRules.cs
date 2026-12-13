using System;

namespace LovePlus.Scenario
{
    /// <summary>Retail421 seasonal mask and423's pure40fe54 eligibility.
    /// Descriptor and default-hair production remain with the actual Fashion owner.</summary>
    public static class LovePlusTravelSpriteRules
    {
        public static uint SeasonMask(int month)
        {
            month = unchecked((sbyte)month);
            if (month < 1 || month > 12) return 4;
            if (month <= 2 || month == 12) return 3;
            return month < 6 ? 0u : month < 9 ? 1u : 2u;
        }

        public static uint TravelSeasonMask(int month) => unchecked((sbyte)month) == 3 ? 3u : SeasonMask(month);

        public static int SchoolClothingKind(int body)
        {
            body = unchecked((short)body);
            var table = LovePlusTravelSpriteRuleData.SchoolBodies;
            for (var i = 0; i < table.Length; i++)
                if (body == table[i]) return i % 2;
            return -1;
        }

        public static int SquaredSkinDistance(int girl, byte red, byte green, byte blue)
        {
            var colors = LovePlusTravelSpriteRuleData.DefaultSkin;
            var r = girl >= 0 && girl < 3 ? colors[girl * 3] : 0;
            var g = girl >= 0 && girl < 3 ? colors[girl * 3 + 1] : 0;
            var b = girl >= 0 && girl < 3 ? colors[girl * 3 + 2] : 0;
            var dr = red - r; var dg = green - g; var db = blue - b;
            return dr * dr + dg * dg + db * db;
        }

        public static bool CanDisplay(int body, int bodyFamily, int month, int hair,
            Func<int> defaultHair, int squaredSkinDistance)
        {
            if (squaredSkinDistance >= 401) return false;
            if (bodyFamily == 4 || SchoolClothingKind(body) >= 0) return true;
            var season = SeasonMask(month);
            if (season != 1 && season != 3) return false;
            if (defaultHair == null) throw new ArgumentNullException(nameof(defaultHair));
            return unchecked((short)hair) == unchecked((short)defaultHair());
        }
    }
}
