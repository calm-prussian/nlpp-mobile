using System;

namespace LovePlus.Scenario
{
    public sealed class LovePlusGomokuReplay
    {
        private const int BoardSize = LovePlusGomoku.Side * LovePlusGomoku.Side;
        private const int MaxEncodedLength = ((BoardSize + 2) / 3) * 4;
        private readonly byte[] moves;
        private readonly string[] explanations;

        public int Count => moves.Length;
        public int Result { get; }
        public int Highlight { get; }
        public LovePlusGomoku.Review FinishReview { get; private set; }

        private LovePlusGomokuReplay(byte[] moves, string[] explanations, int result, int highlight)
        {
            this.moves = moves;
            this.explanations = explanations;
            Result = result;
            Highlight = highlight;
        }

        public static bool TryOpen(string base64, out LovePlusGomokuReplay replay)
        {
            replay = null;
            if (base64 == null || base64.Length > MaxEncodedLength) return false;

            byte[] moves;
            try
            {
                moves = Convert.FromBase64String(base64);
            }
            catch (FormatException)
            {
                return false;
            }

            var board = new LovePlusGomoku();
            foreach (int move in moves)
                if (!board.Play(move)) return false;

            var position = new LovePlusGomoku();
            var explanations = new string[moves.Length + 1];
            explanations[0] = "开局，黑方先行。";
            int highlight = 0;
            int bestRank = -1;
            for (int i = 0; i < moves.Length; i++)
            {
                int ply = i + 1;
                explanations[ply] = position.PlayReplayMove(moves[i], out int rank);
                if (rank <= bestRank) continue;
                bestRank = rank;
                highlight = ply;
            }

            LovePlusGomoku.Review finish=null;
            if(board.Result==1 || board.Result==2)
            {
                finish=new LovePlusGomoku.Review();
                board.AnalyzeFinish(finish);
                highlight=finish.KeyPly;
                explanations[highlight]=finish.Moment+"\n"+finish.KeyExplanation;
            }
            replay = new LovePlusGomokuReplay(moves, explanations, board.Result, highlight) {FinishReview=finish};
            return true;
        }

        public LovePlusGomoku At(int ply)
        {
            ValidatePly(ply);
            var board = new LovePlusGomoku();
            for (int i = 0; i < ply; i++)
                board.Play(moves[i]);
            return board;
        }

        public string Explain(int ply)
        {
            ValidatePly(ply);
            return explanations[ply];
        }

        private void ValidatePly(int ply)
        {
            if ((uint)ply > (uint)Count) throw new ArgumentOutOfRangeException(nameof(ply));
        }
    }

    public sealed partial class LovePlusGomoku
    {
        internal string PlayReplayMove(int move, out int rank)
        {
            int color = Turn;
            int opponent = 3 - color;
            int attack = Score(move, color, out int threats);
            int guard = Score(move, opponent);
            string side = color == 1 ? "黑方" : "白方";
            string position = $"{side}落在 {1 + move % Side}列 {1 + move / Side}行。";

            Play(move);
            if (Result == color)
            {
                // Prefer the preceding tactical decision to the final winning tap.
                rank = 3;
                return position + " 连成五子，赢下本局。";
            }
            if (Result == 3)
            {
                rank = 1;
                return position + " 棋盘已满，本局和棋。";
            }
            if (CountReplayWinningPoints(opponent, 1) > 0)
            {
                rank = 6;
                return position + (guard == Win
                    ? " 堵住了一个五连点，但对手仍可一步取胜。"
                    : " 对手可以一步连五。");
            }
            if (guard == Win)
            {
                rank = 5;
                return position + " 封住了对手一步连五的落点。";
            }
            if (CountReplayWinningPoints(color, 2) >= 2)
            {
                rank = 4;
                return position + " 留下至少两个五连点，对手一手无法全部封堵。";
            }
            if (threats >= 2)
            {
                rank = 3;
                return position + " 在两个或更多方向同时形成棋形威胁。";
            }
            if (attack >= 5500)
            {
                rank = 2;
                return position + " 形成四子威胁。";
            }
            if (guard >= 5500)
            {
                rank = 2;
                return position + " 抢占了对手形成四子的落点。";
            }
            if (attack >= 2400)
            {
                rank = 1;
                return position + " 形成三子攻势。";
            }
            if (guard >= 2400)
            {
                rank = 1;
                return position + " 抢占了对手的进攻点。";
            }

            rank = 0;
            return position + (attack >= 130 ? " 与同色棋子形成连线。" : " 暂无直接威胁。");
        }

        private int CountReplayWinningPoints(int color, int limit)
        {
            int count = 0;
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] == 0 && Score(i, color) == Win && ++count == limit)
                    break;
            }
            return count;
        }
    }
}
