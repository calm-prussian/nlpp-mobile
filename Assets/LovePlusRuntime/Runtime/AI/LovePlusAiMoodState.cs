using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.AI
{
    public readonly struct LovePlusAiFaceTarget
    {
        public uint Selector { get; }
        public float Strength { get; }
        public float BlendMilliseconds { get; }

        public LovePlusAiFaceTarget(uint selector, float strength, float blendMilliseconds)
        {
            Selector = selector;
            Strength = Math.Max(0f, Math.Min(1f, strength));
            BlendMilliseconds = Math.Max(0f, blendMilliseconds);
        }
    }

    /// <summary>
    /// Session-scoped emotional state for the AI Girlfriend room.
    /// Maintains mood continuity, smooth intensity momentum, natural idle decay,
    /// mood-matched baseline expressions, and recent-motion deduplication.
    /// </summary>
    public sealed class LovePlusAiMoodState
    {
        public const string Calm = "calm";
        public const string Happy = "happy";
        public const string Affectionate = "affectionate";
        public const string Shy = "shy";
        public const string Playful = "playful";
        public const string Curious = "curious";
        public const string Worried = "worried";
        public const string Sulky = "sulky";

        private static readonly HashSet<string> KnownMoods = new HashSet<string>(StringComparer.Ordinal)
        {
            Calm, Happy, Affectionate, Shy, Playful, Curious, Worried, Sulky
        };

        private readonly List<string> recentMotions = new List<string>(4);
        private double lastTurnAt;
        private double lastDecayTickAt;

        public string Mood { get; private set; } = Calm;
        public float Intensity { get; private set; } = 0.35f;
        public IReadOnlyList<string> RecentMotions => recentMotions;

        public string DisplayName => MoodName(Mood);

        public static string MoodName(string mood)
        {
            switch (mood)
            {
                case Happy: return "开心";
                case Affectionate: return "温柔";
                case Shy: return "害羞";
                case Playful: return "俏皮";
                case Curious: return "好奇";
                case Worried: return "关切";
                case Sulky: return "小情绪";
                default: return "平静";
            }
        }

        public static string NormalizeMood(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var key = raw.Trim().ToLowerInvariant();
            if (KnownMoods.Contains(key)) return key;
            switch (key)
            {
                case "joy": case "cheerful": case "excited": case "开心": case "高兴": return Happy;
                case "warm": case "loving": case "tender": case "温柔": case "亲昵": return Affectionate;
                case "embarrassed": case "blush": case "bashful": case "害羞": return Shy;
                case "teasing": case "amused": case "俏皮": case "调侃": return Playful;
                case "attentive": case "thinking": case "好奇": case "认真": return Curious;
                case "concerned": case "sad": case "comforting": case "关心": case "担忧": return Worried;
                case "annoyed": case "pout": case "angry": case "委屈": case "生气": return Sulky;
                case "neutral": case "normal": case "平静": return Calm;
                default: return null;
            }
        }

        public static string InferMoodFromPerformance(string expression, string motion)
        {
            if (expression == "shy") return Shy;
            if (expression == "smile") return Happy;
            if (LovePlusAiPerformanceCatalog.TryFace(expression, out var face))
            {
                switch (face)
                {
                    case 9: case 10: case 11: case 12: case 13: case 19: case 41: case 42: return Shy;
                    case 1: case 3: case 4: case 6: case 24: case 30: return Happy;
                    case 5: case 7: case 18: return Affectionate;
                    case 22: case 23: case 25: return Playful;
                    case 21: case 14: case 15: case 35: return Worried;
                    case 2: case 16: case 17: case 32: return Sulky;
                    case 40: case 38: case 39: return Curious;
                }
            }
            if (LovePlusAiPerformanceCatalog.TryMotion(motion, out var selector))
            {
                switch (selector)
                {
                    case 46: return Shy;
                    case 25: case 50: case 51: case 694: return Playful;
                    case 45: case 65: case 688: case 6: return Happy;
                    case 407: case 293: return Worried;
                    case 702: return Sulky;
                    case 48: case 519: case 1324: return Curious;
                }
            }
            return Calm;
        }

        public void Reset()
        {
            Mood = Calm;
            Intensity = 0.35f;
            recentMotions.Clear();
            lastTurnAt = 0;
            lastDecayTickAt = 0;
        }

        public void ApplyTurn(string requestedMood, float? requestedIntensity, string expression, string motion, double nowSeconds)
        {
            var resolved = NormalizeMood(requestedMood) ?? InferMoodFromPerformance(expression, motion);
            var targetIntensity = requestedIntensity.HasValue
                ? Math.Max(0.2f, Math.Min(1f, requestedIntensity.Value))
                : resolved == Calm ? 0.35f : resolved == Shy ? 0.82f : 0.68f;

            if (resolved == Mood && resolved != Calm)
            {
                // Reinforcing the same emotion builds warmth smoothly without jarring spikes.
                Intensity = Math.Min(1f, Intensity * 0.4f + targetIntensity * 0.6f + 0.06f);
            }
            else if (resolved == Calm && Mood != Calm && Intensity > 0.55f && !requestedIntensity.HasValue)
            {
                // Retain subtle emotional momentum for one turn instead of snapping cold immediately.
                Intensity = Math.Max(0.38f, Intensity * 0.58f);
                if (Mood == Shy) Mood = Affectionate;
                else if (Intensity < 0.44f) Mood = Calm;
            }
            else
            {
                Mood = resolved;
                Intensity = Intensity * 0.3f + targetIntensity * 0.7f;
            }

            RecordMotion(motion);
            lastTurnAt = nowSeconds;
            lastDecayTickAt = nowSeconds;
        }

        public void RecordMotion(string motion)
        {
            if (string.IsNullOrWhiteSpace(motion) || motion == "idle" || motion == "stand") return;
            recentMotions.Remove(motion);
            recentMotions.Add(motion);
            while (recentMotions.Count > 4)
                recentMotions.RemoveAt(0);
        }

        /// <summary>
        /// Gently relaxes transient blush and high-arousal moods during quiet idle time.
        /// Returns true if the baseline facial expression target changed.
        /// </summary>
        public bool TickDecay(double nowSeconds, bool speakingOrBusy)
        {
            if (speakingOrBusy || lastTurnAt <= 0)
            {
                lastDecayTickAt = nowSeconds;
                return false;
            }
            if (lastDecayTickAt <= 0) lastDecayTickAt = nowSeconds;
            var dt = Math.Max(0d, Math.Min(1d, nowSeconds - lastDecayTickAt));
            lastDecayTickAt = nowSeconds;
            if (dt <= 0d || Mood == Calm) return false;

            var before = GetBaselineFace().Selector;
            var idleElapsed = Math.Max(0d, nowSeconds - lastTurnAt);

            // Blush fades first into warm affection/calm so cheeks do not stay bright red in standby.
            if (Mood == Shy && idleElapsed >= 3.2d)
            {
                Mood = Intensity >= 0.62f ? Affectionate : Calm;
                Intensity = Math.Min(Intensity, 0.52f);
            }
            else if (idleElapsed >= 4.0d)
            {
                var decayRate = Mood == Sulky || Mood == Worried ? 0.032f : 0.025f;
                Intensity = Math.Max(0.30f, Intensity - (float)(dt * decayRate));
                if (Intensity <= 0.36f)
                {
                    Mood = Calm;
                    Intensity = 0.35f;
                }
            }

            return GetBaselineFace().Selector != before;
        }

        public LovePlusAiFaceTarget GetBaselineFace()
        {
            if (Intensity < 0.40f || Mood == Calm || Mood == Curious)
                return new LovePlusAiFaceTarget(0, 0.50f, 620f);

            switch (Mood)
            {
                case Happy:
                case Affectionate:
                    return new LovePlusAiFaceTarget(5, Math.Min(0.62f, 0.38f + Intensity * 0.25f), 560f);
                case Playful:
                    return new LovePlusAiFaceTarget(22, Math.Min(0.58f, 0.35f + Intensity * 0.24f), 560f);
                case Worried:
                    return new LovePlusAiFaceTarget(21, Math.Min(0.56f, 0.36f + Intensity * 0.22f), 560f);
                case Sulky:
                    return new LovePlusAiFaceTarget(2, Math.Min(0.55f, 0.35f + Intensity * 0.22f), 560f);
                case Shy:
                    // While still within immediate blush afterglow, keep a soft warm smile without max redness.
                    return new LovePlusAiFaceTarget(5, 0.52f, 580f);
                default:
                    return new LovePlusAiFaceTarget(0, 0.50f, 620f);
            }
        }

        public float ScaleTurnFaceStrength(uint selector, bool explicitRequest)
        {
            if (explicitRequest) return 0.95f;
            if (selector == 0) return 0.50f;
            // Blush selectors require >= 0.78 strength so cheek redness rises clearly above 0.5.
            var isBlush = selector == 9 || selector == 10 || selector == 11 || selector == 12 ||
                          selector == 13 || selector == 19 || selector == 41 || selector == 42;
            var floor = isBlush ? 0.80f : 0.56f;
            var ceiling = isBlush ? 0.96f : 0.90f;
            return Math.Max(floor, Math.Min(ceiling, floor + (ceiling - floor) * Intensity));
        }
    }
}
