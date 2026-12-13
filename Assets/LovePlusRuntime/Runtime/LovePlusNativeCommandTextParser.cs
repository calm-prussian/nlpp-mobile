using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace LovePlus.Scenario
{
    public sealed class LovePlusNativeCommandInvocation
    {
        public LovePlusNativeCommandInvocation(
            uint functionId,
            string function,
            IReadOnlyList<uint> arguments,
            int lineNumber,
            string source)
        {
            FunctionId = functionId;
            Function = function;
            Arguments = arguments;
            LineNumber = lineNumber;
            Source = source;
        }

        public uint FunctionId { get; }
        public string Function { get; }
        public IReadOnlyList<uint> Arguments { get; }
        public int LineNumber { get; }
        public string Source { get; }
    }

    /// <summary>
    /// Parses the function-call notation emitted by the readable *.galgame.txt
    /// exporter. Parameter labels are documentation and are deliberately
    /// ignored; values retain their original unsigned VM bit patterns.
    /// </summary>
    public static class LovePlusNativeCommandTextParser
    {
        private static readonly Regex CallPattern = new Regex(
            @"^([A-Za-z_][A-Za-z0-9_]*)\s*\((.*)\)$",
            RegexOptions.CultureInvariant);

        private static readonly IReadOnlyDictionary<string, uint> FunctionIds =
            new ReadOnlyDictionary<string, uint>(
                new Dictionary<string, uint>(StringComparer.Ordinal)
                {
                    { "waitTime", 5u },
                    { "fadeout", 6u },
                    { "fadein", 7u },
                    { "sdVoiceCall", 8u },
                    { "sdBgmCall", 9u },
                    { "sdSeCall", 10u },
                    { "sdEnvCall", 11u },
                    { "sdBgmStop", 12u },
                    { "sdSeStop", 13u },
                    { "sdEnvStop", 14u },
                    { "sdBgmSetVol", 15u },
                    { "sdSeSetVol", 16u },
                    { "sdEnvSetVol", 17u },
                    { "sdFootStepsStart", 18u },
                    { "sdFootStepsEnd", 19u },
                    { "sdWaitVoice", 20u },
                    { "sdWaitSe", 21u },
                    { "sdBgmGirl", 23u },
                    { "sdBgmSpot", 24u },
                    { "setLipSync", 25u },
                    { "camSetType", 26u },
                    { "camMoveType", 27u },
                    { "camPan", 31u },
                    { "on", 33u },
                    { "off", 34u },
                    { "fashionSetCloth", 36u },
                    { "fashionAddItem", 37u },
                    { "fashionRemoveItem", 38u },
                    { "fashionClearItem", 39u },
                    { "fashionSetHairType", 40u },
                    { "fashionSetHairColor", 41u },
                    { "fashionSetSuntan", 42u },
                    { "fashionCoordinate", 43u },
                    { "fashionSetLockMode", 44u },
                    { "fashionSetMP3Equip", 45u },
                    { "fashionSetCoatEquip", 46u },
                    { "fashionSetOuterEquip", 47u },
                    { "fashionInitPresentBox", 48u },
                    { "fashionSetPresentBoxVisible", 49u },
                    { "motion", 50u },
                    { "motionWait", 51u },
                    { "nextMotion", 52u },
                    { "setFace", 53u },
                    { "setNextFace", 54u },
                    { "setBackGround", 55u },
                    { "bgMoveStop", 64u },
                    { "bgMoveStart", 65u },
                    { "bgMove3DSpeed", 1171u },
                    { "bgFadeOut", 66u },
                    { "bgFadeIn", 67u },
                    { "bgSetVibration", 68u },
                    { "startEventSprite", 69u },
                    { "endEventSprite", 70u },
                    { "endEventBgSprite", 74u },
                    { "setBitFlag", 76u },
                    { "getBitFlag", 77u },
                    { "setU8Flag", 78u },
                    { "getU8Flag", 79u },
                    { "getLoverGirlId", 90u },
                    { "getSeason", 128u },
                    { "setDateEventTouchIcon", 211u },
                    { "waitToTouch", 212u },
                    { "getStatusToTouch", 213u },
                    { "friendModePushEncounterLog", 302u },
                    { "turnFaceTowardCamera", 584u },
                    { "turnEyesTowardCamera", 585u },
                    { "setEyeDirection", 619u },
                    { "disableForceCheek", 1162u },
                    { "nextMotionQueue", 592u },
                    { "motionUpper", 594u },
                    { "changeWindVelocity", 1113u },
                    { "getWindVelocity", 587u },
                    { "dateGetWeather", 180u },
                    { "dateChangeWeather", 181u },
                    { "getWeather", 616u },
                    { "motionLower", 595u },
                    { "startEventBgSprite", 969u },
                    { "subMenuPushType", 1015u },
                    { "subMenuPopType", 1016u }
                });

        private static readonly IReadOnlyDictionary<string, int>
            ExactArgumentCounts = new ReadOnlyDictionary<string, int>(
                new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    // Recovered code.bin ABI: these commands always receive
                    // (equip, girl_axis). Treating a one-argument debug call as
                    // successful previously produced a silent no-op.
                    { "fashionSetCoatEquip", 2 },
                    { "fashionSetOuterEquip", 2 },
                    { "fashionInitPresentBox", 2 },
                    { "fashionSetPresentBoxVisible", 2 }
                });

        public static IReadOnlyDictionary<string, uint> SupportedFunctions => FunctionIds;

        public static IReadOnlyList<LovePlusNativeCommandInvocation> ParseMany(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new FormatException("请输入至少一条指令。");
            }

            var result = new List<LovePlusNativeCommandInvocation>();
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (var index = 0; index < lines.Length; index++)
            {
                var source = StripComment(lines[index]).Trim();
                if (string.IsNullOrWhiteSpace(source))
                {
                    continue;
                }
                if (source.EndsWith(";", StringComparison.Ordinal))
                {
                    source = source.Substring(0, source.Length - 1).TrimEnd();
                }
                result.Add(ParseLine(source, index + 1));
            }

            if (result.Count == 0)
            {
                throw new FormatException("输入中没有可执行的指令。");
            }
            return result;
        }

        private static LovePlusNativeCommandInvocation ParseLine(
            string source,
            int lineNumber)
        {
            var match = CallPattern.Match(source);
            if (!match.Success)
            {
                throw Error(lineNumber, "格式应为 functionName(parameter: value, ...)");
            }

            var function = match.Groups[1].Value;
            if (!FunctionIds.TryGetValue(function, out var functionId))
            {
                throw Error(
                    lineNumber,
                    $"当前调试注册表不认识指令 {function}；请先补充名称与 Native ID 的映射");
            }

            var body = match.Groups[2].Value.Trim();
            var arguments = string.IsNullOrEmpty(body)
                ? Array.Empty<uint>()
                : body.Split(',')
                    .Select((token, argumentIndex) =>
                        ParseArgument(token, lineNumber, argumentIndex))
                    .ToArray();
            if (ExactArgumentCounts.TryGetValue(
                    function, out var expectedArgumentCount) &&
                arguments.Length != expectedArgumentCount)
            {
                throw Error(
                    lineNumber,
                    $"{function} 需要 {expectedArgumentCount} 个参数，" +
                    $"实际收到 {arguments.Length} 个；请同时提供 equip 和 girl");
            }
            return new LovePlusNativeCommandInvocation(
                functionId,
                function,
                arguments,
                lineNumber,
                source);
        }

        private static uint ParseArgument(string token, int lineNumber, int argumentIndex)
        {
            var value = token.Trim();
            var colon = value.IndexOf(':');
            if (colon >= 0)
            {
                var label = value.Substring(0, colon).Trim();
                if (string.IsNullOrWhiteSpace(label) ||
                    value.IndexOf(':', colon + 1) >= 0)
                {
                    throw Error(lineNumber, $"参数 {argumentIndex + 1} 的名称标注无效");
                }
                value = value.Substring(colon + 1).Trim();
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                throw Error(lineNumber, $"参数 {argumentIndex + 1} 没有数值");
            }

            var negative = value.StartsWith("-", StringComparison.Ordinal);
            var unsignedText = negative ? value.Substring(1) : value;
            if (unsignedText.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (!uint.TryParse(
                        unsignedText.Substring(2),
                        NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture,
                        out var hexValue))
                {
                    throw Error(lineNumber, $"参数 {argumentIndex + 1} 不是有效的十六进制数: {value}");
                }
                return negative ? unchecked(0u - hexValue) : hexValue;
            }

            if (!long.TryParse(
                    value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var decimalValue) ||
                decimalValue < int.MinValue || decimalValue > uint.MaxValue)
            {
                throw Error(lineNumber, $"参数 {argumentIndex + 1} 不是有效的 32 位数值: {value}");
            }
            return unchecked((uint)decimalValue);
        }

        private static string StripComment(string value)
        {
            var comment = value.IndexOf("//", StringComparison.Ordinal);
            return comment < 0 ? value : value.Substring(0, comment);
        }

        private static FormatException Error(int lineNumber, string message) =>
            new FormatException($"第 {lineNumber} 行：{message}");
    }
}
