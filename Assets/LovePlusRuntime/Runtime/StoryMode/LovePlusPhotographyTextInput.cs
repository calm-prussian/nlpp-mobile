using System;
using System.Text;

namespace LovePlus.Scenario
{
    // Portable text input substitutes only the original recognizer result.
    // It does not manufacture microphone amplitude, event+33 or an emotion delta.
    public static class LovePlusPhotographyTextInput
    {
        private static readonly string[] Words = {"タカネ","マナカ","コバヤカワ","リンコ","アネガサキ","ネネ","チーズ","ハイチーズ","トルヨ","コッチ","スキ","ダイスキ","アイシテル","アイラブユー","ワ","ハイポーズ","ポーズ","ピース","ソノママ","ストップ","マッテ","トマッテ","リラックス","ヤスンデ","アワテナイデ","イイヨ","スゴクイイヨ","ソノチョウシ","テンションアゲテ","ザ","ザザ","ザザザ","ザザザザ","ザザザザザ","ガ","ガガ","ガガガ","ガガガガ","ガガガガガ","カ","カカ","カカカ","カカカカ","カカカカカ"};
        public static bool TryRecognize(string text, out int recognitionId)
        {
            recognitionId = -1;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var normalized = new StringBuilder();
            foreach (var character in text.Normalize(NormalizationForm.FormKC).Trim())
            {
                if (char.IsWhiteSpace(character)) continue;
                normalized.Append(character >= '\u3041' && character <= '\u3096'
                    ? (char)(character + 0x60) : character);
            }
            var word = normalized.ToString();
            for (var i = 0; i < Words.Length; i++)
                if (string.Equals(word, Words[i], StringComparison.Ordinal))
                { recognitionId = i; return true; }
            return false;
        }
        public static string OriginalWord(int recognitionId)
        {
            if (recognitionId < 0 || recognitionId >= Words.Length)
                throw new ArgumentOutOfRangeException(nameof(recognitionId));
            return Words[recognitionId];
        }
    }
}
