using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusGomokuAdaptation
    {
        private const int HistoryLimit = 20;
        private const int InitialGames = 3;

        [Serializable]
        public struct Game
        {
            public int result;
            public bool resigned;
            public int undos;
            public int hints;
            public int easy;
            public int serious;
        }

        // 0 disabled, 1 gentle (70%), 2 balanced (50%), 3 challenge (35%).
        public int mode;
        public List<Game> history = new List<Game>();

        public int Count => Math.Min(HistoryLimit, history?.Count ?? 0);

        // Positive values make the opponent play more seriously.
        public float Adjustment
        {
            get
            {
                int count = Count;
                if (mode < 1 || mode > 3 || count <= InitialGames) return 0f;

                float targetRate = mode==1 ? .70f : mode==2 ? .50f : .35f;
                float performance = 0f;
                float adjustment = 0f;
                int streak = 0;
                int start = history.Count - count;
                for (int index = start; index < history.Count; index++)
                {
                    Game game = history[index];
                    if (game.result == 1 && !game.resigned)
                        streak = Math.Min(4, Math.Max(0, streak) + 1);
                    else if (game.result == 2 || game.resigned)
                        streak = Math.Max(-4, Math.Min(0, streak) - 1);
                    else
                        streak = 0;

                    performance += (GameSignal(game) + (.5f-targetRate)*1.3f - performance) * 0.28f;
                    if (index - start >= InitialGames)
                    {
                        float target = Clamp(performance + streak * 0.06f, -1f, 1f);
                        adjustment += Clamp((target - adjustment) * 0.5f, -0.16f, 0.16f);
                    }
                }
                return adjustment;
            }
        }

        public LovePlusGomokuAdaptation Copy()
        {
            var copy = new LovePlusGomokuAdaptation { mode = (uint)mode<=3 ? mode : 0 };
            if (Count > 0)
                copy.history.AddRange(history.GetRange(history.Count - Count, Count));
            return copy;
        }

        public void Record(int result, bool resigned, int undos, int hints, int easy, int serious)
        {
            if (result < 1 || result > 3) return;
            if (history == null) history = new List<Game>();

            history.Add(new Game
            {
                result = result,
                resigned = resigned,
                undos = Math.Max(0, undos),
                hints = Math.Max(0, hints),
                easy = Math.Max(0, easy),
                serious = Math.Max(0, serious)
            });
            if (history.Count > HistoryLimit)
                history.RemoveRange(0, history.Count - HistoryLimit);
        }

        private static float GameSignal(Game game)
        {
            float result = game.result == 1 ? 0.65f : game.result == 2 ? -0.65f : 0f;
            if (game.resigned) result = -0.9f;

            result -= Clamp(game.undos, 0f, 3f) * 0.08f;
            result -= Clamp(game.hints, 0f, 3f) * 0.06f;
            result -= Clamp(game.easy, 0f, 3f) * 0.10f;
            result += Clamp(game.serious, 0f, 3f) * 0.17f;
            return Clamp(result, -1f, 1f);
        }

        private static float Clamp(float value, float minimum, float maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }
}
