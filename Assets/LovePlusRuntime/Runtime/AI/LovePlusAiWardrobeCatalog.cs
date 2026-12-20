using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.AI
{
    [UnityEngine.Scripting.Preserve]
    [JsonObject(MemberSerialization.OptOut)]
    public sealed class LovePlusAiWardrobeAction
    {
        public string outfit;
        public string hair_length;
        public string hair_style;
        public string hair_color;
        public string after_text_zh;
        public string after_text_ja;
        public string after_expression;
        public string after_motion;

        [JsonIgnore]
        public bool HasAnyChange =>
            !string.IsNullOrWhiteSpace(outfit) ||
            !string.IsNullOrWhiteSpace(hair_length) ||
            !string.IsNullOrWhiteSpace(hair_style) ||
            !string.IsNullOrWhiteSpace(hair_color);
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class LovePlusAiWardrobeCatalog
    {
        [UnityEngine.Scripting.Preserve]
        [JsonObject(MemberSerialization.OptOut)]
        public sealed class Outfit
        {
            public string id;
            public uint selector;
            public uint variant;
            public string label;
            public string category;
            public string style;
            public string season;
            public string[] tags;

            public bool Matches(string query)
            {
                if (string.IsNullOrWhiteSpace(query)) return true;
                return id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       (category ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       (style ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       (season ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       selector.ToString(CultureInfo.InvariantCulture) == query ||
                       (tags ?? Array.Empty<string>()).Any(t => t.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        [UnityEngine.Scripting.Preserve]
        [JsonObject(MemberSerialization.OptOut)]
        public sealed class Hairstyle
        {
            public string id;
            public uint selector;
            public int family;
            public int style;
            public string length_label;
            public string group;
            public string label;
            public string[] tags;

            public bool Matches(string query)
            {
                if (string.IsNullOrWhiteSpace(query)) return true;
                return id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       (length_label ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       (group ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       selector.ToString(CultureInfo.InvariantCulture) == query ||
                       (tags ?? Array.Empty<string>()).Any(t => t.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        [UnityEngine.Scripting.Preserve]
        [JsonObject(MemberSerialization.OptOut)]
        public sealed class HairColor
        {
            public byte kind;
            public string id;
            public string label;
            public string[] tags;

            public bool Matches(string query)
            {
                if (string.IsNullOrWhiteSpace(query)) return true;
                return id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       (tags ?? Array.Empty<string>()).Any(t => t.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        public readonly struct OutfitResolution
        {
            public bool Matched { get; }
            public bool IsReset { get; }
            public Outfit Selected { get; }
            public OutfitResolution(bool matched, bool isReset, Outfit selected)
            { Matched = matched; IsReset = isReset; Selected = selected; }
        }

        public readonly struct HairResolutionResult
        {
            public bool Matched { get; }
            public bool IsReset { get; }
            public Hairstyle Selected { get; }
            public HairResolutionResult(bool matched, bool isReset, Hairstyle selected)
            { Matched = matched; IsReset = isReset; Selected = selected; }
        }

        public readonly struct HairColorResolution
        {
            public bool Matched { get; }
            public bool IsReset { get; }
            public HairColor Selected { get; }
            public HairColorResolution(bool matched, bool isReset, HairColor selected)
            { Matched = matched; IsReset = isReset; Selected = selected; }
        }

        [JsonProperty] private string schema;
        [JsonProperty] private Outfit[][] outfits;
        [JsonProperty] private Hairstyle[][] hairstyles;
        [JsonProperty] private HairColor[] hair_colors;

        public IReadOnlyList<Outfit> Outfits(int girl) => outfits[girl];
        public IReadOnlyList<Hairstyle> Hairstyles(int girl) => hairstyles[girl];
        public IReadOnlyList<HairColor> HairColors => hair_colors;

        public static LovePlusAiWardrobeCatalog Load(string json)
        {
            var catalog = JsonConvert.DeserializeObject<LovePlusAiWardrobeCatalog>(json);
            if (catalog?.schema != "loveplus-ai-wardrobe-catalog-v1" ||
                catalog.outfits?.Length != 3 || catalog.hairstyles?.Length != 3 ||
                catalog.hair_colors == null || catalog.hair_colors.Length == 0 ||
                catalog.outfits.Any(g => g == null || g.Length == 0) ||
                catalog.hairstyles.Any(g => g == null || g.Length == 0))
                throw new FormatException("AI 衣橱与发型目录不完整。");
            return catalog;
        }

        public Outfit FindOutfit(int girl, uint selector) =>
            outfits[girl].FirstOrDefault(o => o.selector == selector);

        public Hairstyle FindHairstyle(int girl, int family, int style) =>
            hairstyles[girl].FirstOrDefault(h => h.family == family && h.style == style);

        public Hairstyle FindHairstyleBySelector(int girl, uint selector) =>
            hairstyles[girl].FirstOrDefault(h => h.selector == selector);

        public HairColor FindHairColor(byte kind) =>
            hair_colors.FirstOrDefault(c => c.kind == kind) ?? hair_colors[0];

        private static bool IsResetToken(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return false;
            var q = query.Trim().ToLowerInvariant();
            return q == "reset" || q == "default" || q == "original" || q == "restore" ||
                   q.Contains("恢复") || q.Contains("原本") || q.Contains("原来") || q.Contains("初始") || q.Contains("换回来");
        }

        private static bool IsRandomToken(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return false;
            var q = query.Trim().ToLowerInvariant();
            return q == "random" || q == "any" || q.Contains("随机") || q.Contains("随便") || q.Contains("换一套") ||
                   q.Contains("换件别的") || q.Contains("换一身") || q.Contains("换个新");
        }

        public OutfitResolution ResolveOutfit(int girl, string query, IReadOnlyCollection<uint> loadableSelectors,
            uint? currentSelector, Func<int, int> pickIndex = null)
        {
            if (string.IsNullOrWhiteSpace(query)) return default;
            if (IsResetToken(query)) return new OutfitResolution(true, true, null);

            var pool = outfits[girl]
                .Where(o => loadableSelectors == null || loadableSelectors.Contains(o.selector))
                .ToArray();
            if (pool.Length == 0) return default;
            pickIndex ??= count => 0;

            if (IsRandomToken(query))
            {
                // For generic "change clothes", prefer everyday/seasonal outfits over swimsuits.
                var everyday = pool.Where(o => o.category != "泳装" && o.selector != currentSelector).ToArray();
                if (everyday.Length == 0) everyday = pool.Where(o => o.selector != currentSelector).ToArray();
                if (everyday.Length == 0) everyday = pool;
                return new OutfitResolution(true, false, everyday[Math.Abs(pickIndex(everyday.Length)) % everyday.Length]);
            }

            var trimmed = query.Trim();
            var exact = pool.FirstOrDefault(o =>
                string.Equals(o.id, trimmed, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(o.label, trimmed, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return new OutfitResolution(true, false, exact);

            var tokens = SplitQueryTokens(trimmed);
            var wantsSwimsuit = trimmed.Contains("泳") || trimmed.Contains("比基尼");
            var bestScore = 0;
            var best = new List<Outfit>();

            foreach (var item in pool)
            {
                if (!wantsSwimsuit && item.category == "泳装") continue;
                var score = ScoreOutfit(item, trimmed, tokens);
                if (score <= 0) continue;
                if (score > bestScore) { bestScore = score; best.Clear(); }
                if (score == bestScore) best.Add(item);
            }

            if (best.Count == 0) return default;
            var different = best.Where(o => o.selector != currentSelector).ToList();
            var candidates = different.Count > 0 ? different : best;
            return new OutfitResolution(true, false, candidates[Math.Abs(pickIndex(candidates.Count)) % candidates.Count]);
        }

        private static int ScoreOutfit(Outfit item, string full, string[] tokens)
        {
            var score = 0;
            if (item.label.IndexOf(full, StringComparison.OrdinalIgnoreCase) >= 0) score += 8;
            if (string.Equals(item.category, full, StringComparison.OrdinalIgnoreCase)) score += 7;
            foreach (var token in tokens)
            {
                if (token.Length == 0) continue;
                if (string.Equals(item.category, token, StringComparison.OrdinalIgnoreCase)) score += 5;
                else if ((item.category ?? "").Contains(token)) score += 3;
                if (string.Equals(item.style, token, StringComparison.OrdinalIgnoreCase)) score += 4;
                if (string.Equals(item.season, token, StringComparison.OrdinalIgnoreCase)) score += 4;
                if (item.label.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) score += 4;
                if ((item.tags ?? Array.Empty<string>()).Any(t => string.Equals(t, token, StringComparison.OrdinalIgnoreCase))) score += 4;
                else if ((item.tags ?? Array.Empty<string>()).Any(t => t.Contains(token) || token.Contains(t))) score += 2;
            }
            return score;
        }

        public HairResolutionResult ResolveHair(int girl, string lengthQuery, string styleQuery,
            IReadOnlyCollection<(int family, int style)> loadableHairs, (int? family, int? style) currentHair,
            int defaultFamily, Func<int, int> pickIndex = null)
        {
            if (string.IsNullOrWhiteSpace(lengthQuery) && string.IsNullOrWhiteSpace(styleQuery))
                return default;
            if (IsResetToken(lengthQuery) || IsResetToken(styleQuery))
                return new HairResolutionResult(true, true, null);

            var pool = hairstyles[girl]
                .Where(h => loadableHairs == null || loadableHairs.Contains((h.family, h.style)))
                .ToArray();
            if (pool.Length == 0) return default;
            pickIndex ??= count => 0;

            var combined = ((lengthQuery ?? "") + " " + (styleQuery ?? "")).Trim();
            int? targetFamily = ParseHairFamily(lengthQuery) ?? ParseHairFamily(styleQuery);

            var exact = pool.FirstOrDefault(h =>
                string.Equals(h.id, styleQuery?.Trim(), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(h.id, combined, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(h.label, combined, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return new HairResolutionResult(true, false, exact);

            var familyPool = targetFamily.HasValue
                ? pool.Where(h => h.family == targetFamily.Value).ToArray()
                : currentHair.family.HasValue
                    ? pool.Where(h => h.family == currentHair.family.Value).ToArray()
                    : pool.Where(h => h.family == defaultFamily).ToArray();
            if (familyPool.Length == 0) familyPool = pool;

            if (IsRandomToken(styleQuery) || IsRandomToken(lengthQuery))
            {
                var source = targetFamily.HasValue ? familyPool : pool;
                var diff = source.Where(h => h.family != currentHair.family || h.style != currentHair.style).ToArray();
                if (diff.Length == 0) diff = source;
                return new HairResolutionResult(true, false, diff[Math.Abs(pickIndex(diff.Length)) % diff.Length]);
            }

            // Length-only request (e.g. "剪短发" / "留长发") keeps current style if available, else style 0.
            var cleanedStyle = StripLengthWords(styleQuery ?? lengthQuery ?? "");
            if (targetFamily.HasValue && string.IsNullOrWhiteSpace(cleanedStyle))
            {
                var keepStyle = currentHair.style ?? 0;
                var kept = familyPool.FirstOrDefault(h => h.style == keepStyle) ??
                           familyPool.FirstOrDefault(h => h.style == 0) ?? familyPool[0];
                return new HairResolutionResult(true, false, kept);
            }

            var tokens = SplitQueryTokens(cleanedStyle.Length > 0 ? cleanedStyle : combined);
            var searchPool = targetFamily.HasValue ? familyPool : familyPool.Concat(pool).Distinct().ToArray();
            var bestScore = 0;
            var best = new List<Hairstyle>();
            var activeFamily = targetFamily ?? currentHair.family ?? defaultFamily;

            foreach (var h in searchPool)
            {
                var score = ScoreHair(h, cleanedStyle, tokens);
                if (score <= 0) continue;
                // Slightly prefer keeping current hair length when user only asked for a style like "扎马尾".
                if (!targetFamily.HasValue && h.family == activeFamily) score += 2;
                if (score > bestScore) { bestScore = score; best.Clear(); }
                if (score == bestScore) best.Add(h);
            }

            if (best.Count == 0) return default;
            var different = best.Where(h => h.family != currentHair.family || h.style != currentHair.style).ToList();
            var candidates = different.Count > 0 ? different : best;
            return new HairResolutionResult(true, false, candidates[Math.Abs(pickIndex(candidates.Count)) % candidates.Count]);
        }

        private static int? ParseHairFamily(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var t = text.Trim().ToLowerInvariant();
            if (t == "short" || t.Contains("短发") || t.Contains("波波头") || t == "短") return 0;
            if (t == "medium" || t.Contains("中发") || t.Contains("中长") || t.Contains("及肩") || t.Contains("锁骨")) return 1;
            if (t == "long" || t.Contains("长发") || t == "长") return 2;
            return null;
        }

        private static string StripLengthWords(string text)
        {
            var s = (text ?? "").Trim();
            foreach (var word in new[] { "中长发", "短发", "中发", "长发", "及肩发", "short", "medium", "long", "的", "发型", "头发" })
                s = s.Replace(word, " ");
            return s.Trim();
        }

        private static int ScoreHair(Hairstyle item, string cleaned, string[] tokens)
        {
            var score = 0;
            // Prevent "单马尾" / "马尾" from accidentally matching "双马尾" unless "双" was asked.
            var wantsTwin = cleaned.Contains("双") || tokens.Any(t => t.Contains("双"));
            if (!wantsTwin && item.group == "双马尾" && (cleaned.Contains("马尾") || tokens.Contains("马尾")))
                return 0;
            if (wantsTwin && item.group == "双马尾") score += 8;

            if (!string.IsNullOrEmpty(cleaned))
            {
                if (string.Equals(item.group, cleaned, StringComparison.OrdinalIgnoreCase)) score += 7;
                if (item.label.IndexOf(cleaned, StringComparison.OrdinalIgnoreCase) >= 0) score += 6;
            }
            foreach (var token in tokens)
            {
                if (token.Length == 0) continue;
                if (string.Equals(item.group, token, StringComparison.OrdinalIgnoreCase)) score += 6;
                if (item.label.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) score += 4;
                if ((item.tags ?? Array.Empty<string>()).Any(t => string.Equals(t, token, StringComparison.OrdinalIgnoreCase))) score += 5;
                else if ((item.tags ?? Array.Empty<string>()).Any(t => t.Contains(token) || token.Contains(t))) score += 2;
            }
            return score;
        }

        public HairColorResolution ResolveHairColor(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return default;
            if (IsResetToken(query)) return new HairColorResolution(true, true, FindHairColor(0));
            var q = query.Trim();
            var exact = hair_colors.FirstOrDefault(c =>
                string.Equals(c.id, q, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.label, q, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return new HairColorResolution(true, exact.kind == 0, exact);

            var bestScore = 0;
            HairColor best = null;
            var tokens = SplitQueryTokens(q);
            foreach (var color in hair_colors)
            {
                var score = 0;
                if (color.label.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) score += 6;
                foreach (var token in tokens)
                {
                    if (token.Length == 0) continue;
                    if (color.label.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) score += 4;
                    if ((color.tags ?? Array.Empty<string>()).Any(t => string.Equals(t, token, StringComparison.OrdinalIgnoreCase))) score += 5;
                    else if ((color.tags ?? Array.Empty<string>()).Any(t => t.Contains(token) || token.Contains(t))) score += 2;
                }
                if (score > bestScore) { bestScore = score; best = color; }
            }
            return best == null ? default : new HairColorResolution(true, best.kind == 0, best);
        }

        private static string[] SplitQueryTokens(string query)
        {
            var normalized = (query ?? "").Trim();
            var parts = normalized.Split(new[] { ' ', '·', '、', ',', '，', '/', '+', '的', '色', '系' },
                StringSplitOptions.RemoveEmptyEntries);
            var list = new List<string> { normalized };
            foreach (var p in parts)
                if (p.Length > 0 && !list.Contains(p))
                    list.Add(p);
            foreach (var kw in new[] {
                "冬季校服", "夏季校服", "毛衣校服", "开衫校服", "校服", "制服", "体操服", "网球服", "运动服",
                "睡衣", "居家服", "家居服", "浴衣", "和服", "礼服", "连体泳装", "比基尼", "泳装", "泳衣",
                "春装", "夏装", "秋装", "冬装", "春季", "夏季", "秋季", "冬季",
                "连衣裙", "短裙", "长裙", "裙装", "裙子", "短裤", "长裤", "裤装", "外套",
                "淑女", "清纯", "休闲", "时尚", "成熟", "华丽", "暖色", "清亮", "深色", "柔和",
                "双马尾", "高马尾", "侧马尾", "单马尾", "马尾", "半扎发", "半扎", "丸子头", "盘发", "露额",
                "编发", "麻花辫", "微卷", "卷发", "披肩", "散发", "默认",
                "黑色", "乌黑", "黑发", "深棕", "暖茶", "茶色", "栗色", "摩卡", "奶茶", "亚麻", "蜜糖", "金色", "金发", "酒红", "银灰", "橘"
            })
            {
                if (normalized.Contains(kw) && !list.Contains(kw))
                    list.Add(kw);
            }
            return list.ToArray();
        }

        public string BuildPromptGuidance(int girl, string userInput)
        {
            var sb = new StringBuilder();
            sb.Append("\n【换装与换发型能力】当玩家明确希望你换衣服、换发型或换发色（且你根据人设与心情愿意配合）时，可在 JSON 中填写可选对象 wardrobe（不换装时省略或填 null）：");
            sb.Append("{\"outfit\":\"服装关键词或reset/random或null\",\"hair_length\":\"短发|中发|长发|reset|null\",\"hair_style\":\"发型关键词或reset/random或null\",\"hair_color\":\"发色关键词或reset或null\",\"after_text_zh\":\"换好后的中文展示台词\",\"after_text_ja\":\"换好后的自然日语台词\",\"after_expression\":\"换好后的face_xxx\",\"after_motion\":\"换好后的动作ID\"}。");
            sb.Append("\n若决定换装/换发型：主字段 text_zh/text_ja 先写去换装前的回应（如“好呀，稍微等我一下哦”），after_text_zh/after_text_ja 写换好回来展示并询问玩家觉得怎么样的台词（各不超过120字）。若因害羞/时机不合适而婉拒（例如突兀要求泳装），将 wardrobe 设为 null 并在台词中自然表达，绝对不要在 wardrobe 为 null 时声称已经换好。\n");
            sb.Append("可选服装类别：校服（冬季校服/夏季校服/开衫毛衣校服）、运动服（体操服/社团运动服）、居家睡衣、浴衣与礼服、春装/夏装/秋装/冬装私服（可组合 淑女/休闲/时尚/华丽 + 连衣裙/短裙/中长裙/短裤/长裤 + 暖色/清亮/深色/柔和）、泳装（连体泳装/比基尼），或填 random（随机日常穿搭）、reset（换回初始搭配）。\n");
            sb.Append("可选发型：hair_length 填 短发/中发/长发；hair_style 填 默认/散发/半扎发/马尾/高马尾/侧马尾/双马尾/微卷/盘发/露额/编发/random/reset。可选发色：自然原色/乌黑/深棕/暖茶/栗棕/摩卡/奶茶棕/亚麻金/蜜糖金/酒红棕/橘棕/银灰。\n");

            if (!string.IsNullOrWhiteSpace(userInput))
            {
                var matchedOutfits = outfits[girl].Where(o => ScoreOutfit(o, userInput, SplitQueryTokens(userInput)) >= 5).Take(6).ToArray();
                if (matchedOutfits.Length > 0)
                {
                    sb.Append("与玩家本句相关的具体服装候选：");
                    sb.Append(string.Join("；", matchedOutfits.Select(o => o.id + "(" + o.label + ")"))).Append("。\n");
                }
            }
            return sb.ToString();
        }
    }
}
