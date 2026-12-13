using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public enum LovePlusBloodType
    {
        Unknown = 0,
        A = 1,
        B = 2,
        O = 3,
        AB = 4
    }

    public sealed class LovePlusBirthplaceRegion
    {
        public LovePlusBirthplaceRegion(string name, params string[] birthplaces)
        {
            Name = name;
            Birthplaces = Array.AsReadOnly(birthplaces ?? Array.Empty<string>());
        }

        public string Name { get; }
        public IReadOnlyList<string> Birthplaces { get; }
    }

    /// <summary>
    /// Mobile-facing profile choices. Name text uses the device keyboard;
    /// reading candidates retain the native pronunciation-code contract.
    /// </summary>
    public static class LovePlusPlayerProfileCatalog
    {
        private static LovePlusNativeProfileReadingCatalog nativeReadingCatalog;

        private static readonly string[] Kana =
        {
            "あ", "い", "う", "え", "お",
            "か", "き", "く", "け", "こ",
            "さ", "し", "す", "せ", "そ",
            "た", "ち", "つ", "て", "と",
            "な", "に", "ぬ", "ね", "の",
            "は", "ひ", "ふ", "へ", "ほ",
            "ま", "み", "む", "め", "も",
            "や", "ゆ", "よ",
            "ら", "り", "る", "れ", "ろ",
            "わ", "を", "ん",
            "ぁ", "ぃ", "ぅ", "ぇ", "ぉ", "っ", "ゃ", "ゅ", "ょ", "ゎ",
            "゛", "゜", "ー"
        };

        private static readonly IReadOnlyDictionary<string, string> Dakuten =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["か"] = "が", ["き"] = "ぎ", ["く"] = "ぐ", ["け"] = "げ", ["こ"] = "ご",
                ["さ"] = "ざ", ["し"] = "じ", ["す"] = "ず", ["せ"] = "ぜ", ["そ"] = "ぞ",
                ["た"] = "だ", ["ち"] = "ぢ", ["つ"] = "づ", ["て"] = "で", ["と"] = "ど",
                ["は"] = "ば", ["ひ"] = "び", ["ふ"] = "ぶ", ["へ"] = "べ", ["ほ"] = "ぼ"
            };

        private static readonly IReadOnlyDictionary<string, string> Handakuten =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["は"] = "ぱ", ["ひ"] = "ぴ", ["ふ"] = "ぷ", ["へ"] = "ぺ", ["ほ"] = "ぽ"
            };

        private static readonly LovePlusBirthplaceRegion[] Regions =
        {
            new LovePlusBirthplaceRegion(
                "北海道・東北", "北海道", "青森県", "岩手県", "宮城県", "秋田県", "山形県", "福島県"),
            new LovePlusBirthplaceRegion(
                "関東", "茨城県", "栃木県", "群馬県", "埼玉県", "千葉県", "東京都", "神奈川県"),
            new LovePlusBirthplaceRegion(
                "甲信越・北陸", "新潟県", "富山県", "石川県", "福井県", "山梨県", "長野県"),
            new LovePlusBirthplaceRegion(
                "東海", "岐阜県", "静岡県", "愛知県", "三重県"),
            new LovePlusBirthplaceRegion(
                "近畿", "滋賀県", "京都府", "大阪府", "兵庫県", "奈良県", "和歌山県"),
            new LovePlusBirthplaceRegion(
                "中国・四国", "鳥取県", "島根県", "岡山県", "広島県", "山口県", "徳島県", "香川県", "愛媛県", "高知県"),
            new LovePlusBirthplaceRegion(
                "九州・沖縄", "福岡県", "佐賀県", "長崎県", "熊本県", "大分県", "宮崎県", "鹿児島県", "沖縄県", "海外")
        };

        private static readonly HashSet<string> BirthplaceSet = new HashSet<string>(
            Regions.SelectMany(region => region.Birthplaces),
            StringComparer.Ordinal);

        public static IReadOnlyList<string> ReadingInitials => Kana;
        public static IReadOnlyList<LovePlusBirthplaceRegion> BirthplaceRegions => Regions;

        public static IReadOnlyList<LovePlusReadingCandidate> FindReadings(
            string query,
            bool familyName)
        {
            if (string.IsNullOrEmpty(query))
            {
                return Array.Empty<LovePlusReadingCandidate>();
            }
            // Both surname and given-name Call01 states use the same mode-1
            // resolver. NativeReadingCode stays attached for later voice calls.
            _ = familyName;
            nativeReadingCatalog ??=
                LovePlusNativeProfileReadingCatalog.LoadFromResources();
            return nativeReadingCatalog.Find(query);
        }

        public static string AppendReadingKey(
            string query,
            string key,
            int maximumTextElements)
        {
            query ??= string.Empty;
            if (key == "゛" || key == "゜")
            {
                var elements = new List<string>();
                var enumerator = System.Globalization.StringInfo
                    .GetTextElementEnumerator(query);
                while (enumerator.MoveNext())
                {
                    elements.Add(enumerator.GetTextElement());
                }
                if (elements.Count == 0)
                {
                    return query;
                }
                var replacements = key == "゛" ? Dakuten : Handakuten;
                if (!replacements.TryGetValue(elements[elements.Count - 1], out var replacement))
                {
                    return query;
                }
                elements[elements.Count - 1] = replacement;
                return string.Concat(elements);
            }
            if (new System.Globalization.StringInfo(query).LengthInTextElements >=
                maximumTextElements)
            {
                return query;
            }
            return query + key;
        }

        public static bool IsBirthplace(string value) =>
            !string.IsNullOrEmpty(value) && BirthplaceSet.Contains(value);

        public static string RequireBirthplace(string value)
        {
            if (!IsBirthplace(value))
            {
                throw new ArgumentException("请从列表中选择出身地。", nameof(value));
            }
            return value;
        }

        public static string BloodTypeLabel(LovePlusBloodType bloodType) =>
            bloodType == LovePlusBloodType.Unknown ? "未选择" : bloodType + "型";
    }
}
