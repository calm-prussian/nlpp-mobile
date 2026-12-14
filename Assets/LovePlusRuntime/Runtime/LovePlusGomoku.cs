using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // Freestyle: overlines win too. Black moves first. No game-world RNG is consumed.
    public sealed partial class LovePlusGomoku
    {
        public const int Side = 15;
        private static readonly int[] Dx = {1,0,1,1}, Dy = {0,1,1,-1};
        private readonly byte[] cells = new byte[225];
        private readonly List<byte> moves = new List<byte>();
        public int Count => moves.Count;
        public int Last => Count == 0 ? -1 : moves[Count-1];
        public int Turn => 1 + Count % 2;
        public int Result { get; private set; } // 0 ongoing, black 1, white 2, draw 3
        public int this[int i] => cells[i];
        public string Encode() => Convert.ToBase64String(moves.ToArray());

        public bool Play(int i)
        {
            if (Result != 0 || (uint)i >= 225 || cells[i] != 0) return false;
            int color = Turn;
            cells[i] = (byte)color;
            moves.Add((byte)i);
            if (Score(i,color) == Win) Result = color;
            else if (Count == 225) Result = 3;
            return true;
        }

        public bool UndoPair()
        {
            if (Result != 0 || Count < 2) return false;
            for (int n=0;n<2;n++) { cells[Last]=0; moves.RemoveAt(Count-1); }
            return true;
        }

        private const int Win = 1000000;
        private int Score(int i,int color) => Score(i,color,out _);
        private int Score(int i,int color,out int threats)
        {
            threats=0;
            int score=0;
            for (int axis=0;axis<4;axis++)
            {
                int length=1, open=0;
                for (int sign=-1;sign<=1;sign+=2)
                {
                    int dx=sign*Dx[axis], dy=sign*Dy[axis];
                    int x=i%Side+dx, y=i/Side+dy;
                    while ((uint)x<Side && (uint)y<Side)
                    {
                        int stone=cells[y*Side+x];
                        if (stone==0) open++;
                        if (stone!=color) break;
                        length++; x+=dx; y+=dy;
                    }
                }
                if (length>=5) return Win;
                if (open==0) continue;
                if(length==4 || (length==3 && open==2)) threats++;
                score+=length==4 ? (open==2?30000:5500) : length==3 ? (open==2?2400:220)
                    : length==2 ? (open==2?130:35) : open;
            }
            return score;
        }

        public int Choose(Random random,int level,int style)
        {
            if (Result!=0) return -1;
            int best=-1, value=-1;
            for (int i=0;i<225;i++)
            {
                if (cells[i]!=0) continue;
                int attack=Score(i,Turn), block=Score(i,3-Turn);
                if (attack==Win) return i;
                int center=14-Math.Abs(i%15-7)-Math.Abs(i/15-7);
                int v=block==Win ? Win : attack*(style==1?13:10)/10 + block*(style==0?12:9)/10
                    + center*3 + random.Next(level>=3?12:level==2?90:420);
                if (v>value) { best=i; value=v; }
            }
            return best;
        }
    }

    [Serializable]
    public sealed class LovePlusGameJournal
    {
        public bool stats=true, memories=true, recordMoves, chat=true, undo=true, personality=true;
        public bool friendship, cost, hideModel, immersive, portrait;
        public LovePlusGomokuBrain brain=new LovePlusGomokuBrain();
        public int difficulty;
        public int wins, losses, draws;
        public string rewardDate;
        public List<string> recent = new List<string>();
        public List<string> scoresheets = new List<string>();

        public LovePlusGameJournal Copy()
        {
            var copy=(LovePlusGameJournal)MemberwiseClone();
            copy.brain=brain?.Copy() ?? new LovePlusGomokuBrain();
            copy.recent=recent==null?new List<string>():new List<string>(recent);
            copy.scoresheets=scoresheets==null?new List<string>():new List<string>(scoresheets);
            if (copy.difficulty<0 || copy.difficulty>3) copy.difficulty=0;
            return copy;
        }

        public void Finish(LovePlusGomoku board, bool resigned, DateTime now, int seconds, int takebacks)
        {
            if (!resigned && board.Result==0) throw new InvalidOperationException("Unfinished match");
            board.Learn(brain,resigned,takebacks);
            int result=resigned?2:board.Result;
            if (stats)
            {
                if (result==1) wins++;
                else if (result==2) losses++;
                else draws++;
            }
            string time=now.ToString("yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture);
            string outcome=resigned?"认输":result==1?"胜":result==2?"负":"和";
            if (memories)
            {
                recent.Insert(0,$"{time}  五子棋 · {outcome}  {board.Count}手  {seconds}秒  悔棋{takebacks}次");
                if (recent.Count>100) recent.RemoveRange(100,recent.Count-100);
            }
            if (recordMoves) scoresheets.Add(time+"|"+outcome+"|"+board.Encode());
        }
    }
}
