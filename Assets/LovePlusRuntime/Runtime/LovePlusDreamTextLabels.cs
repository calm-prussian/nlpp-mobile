using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Chinese UI translations indexed by the original77-entry dictionary.
    /// These labels are never recognition input and never change native IDs.
    /// Pronunciation variants remain separate entries, including duplicates.
    /// </summary>
    public static class LovePlusDreamTextLabels
    {
        private static readonly string[] Chinese =
        {
            "我要成为兔子国的国民，啾！", // 0
            "我要成为国民，啾！", // 1
            "我绝对不会出轨。", // 2
            "宁宁大人万岁！", // 3
            "嘭嘭咕噜！", // 4
            "嘭嘭拳！", // 5
            "嘭嘭踢！", // 6
            "我爱你。", // 7: I love you
            "我需要你。", // 8: I need you
            "我想要你。", // 9: I want you
            "我爱你！", // 10
            "耶！", // 11
            "是的。", // 12
            "不是。", // 13
            "F！", // 14
            "F——！（拖长声音）", // 15
            "O！", // 16
            "R！", // 17
            "E！", // 18
            "E！（另一种发音）", // 19
            "E——！（拖长声音）", // 20
            "V！", // 21
            "V——！（拖长声音）", // 22
            "V！（另一种发音）", // 23
            "V——！（另一种发音）", // 24
            "没关系。", // 25
            "没关系！", // 26
            "宁宁大人万——岁！", // 27
            "嘭嘭嘭！", // 28
            "兴趣爱好", // 29
            "兴趣爱好是？", // 30
            "您的兴趣爱好", // 31
            "您的兴趣爱好是？", // 32
            "喜欢的东西", // 33
            "喜欢的东西是？", // 34
            "您喜欢的东西", // 35
            "您喜欢的东西是？", // 36
            "做饭（拖长声音）", // 37
            "做饭呢？（拖长声音）", // 38
            "擅长的料理（拖长声音）", // 39
            "您擅长的料理是？（拖长声音）", // 40
            "做饭", // 41
            "做饭呢？", // 42
            "擅长的料理", // 43
            "您擅长的料理是？", // 44
            "做饭（另一种发音）", // 45
            "做饭呢？（另一种发音）", // 46
            "擅长的料理（另一种发音）", // 47
            "您擅长的料理是？（另一种发音）", // 48
            "吱——！（猴叫）", // 49
            "吱吱！（猴叫）", // 50
            "吱吱——！（猴叫）", // 51
            "吱吱！（另一种猴叫）", // 52
            "吱吱——！（另一种猴叫）", // 53
            "汪！", // 54
            "汪汪！", // 55
            "哇！", // 56
            "哇哇！", // 57
            "啾——啾啾！（鸟叫）", // 58
            "喔喔喔！（鸡叫）", // 59
            "蹦蹦——！", // 60
            "喵喵！", // 61
            "嘭嘭咕噜！", // 62: duplicate original word, distinct native ID
            "嘭嘭——拳！", // 63
            "嘭嘭——踢！", // 64
            "嘎嘎嘎嘎嘎！", // 65
            "嘎嘎嘎嘎！", // 66
            "嘎嘎嘎！", // 67
            "嘎嘎！", // 68
            "嘎！", // 69
            "沙沙沙沙沙！", // 70
            "沙沙沙沙！", // 71
            "沙沙沙！", // 72
            "沙沙！", // 73
            "沙！", // 74
            "啪嗒！", // 75
            "砰！" // 76
        };

        public static int Count => Chinese.Length;

        public static string GetLabel(int originalDictionaryIndex)
        {
            if (originalDictionaryIndex < 0 || originalDictionaryIndex >= Chinese.Length)
                throw new ArgumentOutOfRangeException(nameof(originalDictionaryIndex));
            return Chinese[originalDictionaryIndex];
        }
    }
}
