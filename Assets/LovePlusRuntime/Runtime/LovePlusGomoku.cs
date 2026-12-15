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
            RollbackDecision();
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

        // Presentation only. Never draw from the move generator for timing.
        public float ReplySeconds(int move, double variation)
        {
            if (Result != 0 || Turn != 2 || (uint)move >= 225 || cells[move] != 0)
                throw new ArgumentOutOfRangeException(nameof(move));
            float t = (float)Math.Max(0, Math.Min(1, variation));
            int attack = Score(move, 2, out int forks);
            if (attack == Win) return .4f + .4f * t;
            if (Asked) return 3f + 2f * t;
            if (Count <= 5) return .6f + .6f * t;
            int block = Score(move, 1, out int enemyForks);
            if (attack >= 5500 || block >= 5500 || forks + enemyForks >= 2)
                return 2f + 2f * t;
            return 1f + t;
        }

        public string Comment(int cell)
        {
            if ((uint)cell>=225 || cells[cell]!=0 || Turn!=1) return "先选一个空位吧。";
            int attack=Score(cell,1,out int forks);
            int guard=Score(cell,2);
            if (attack==Win) return "这手能直接连五！";
            if (guard==Win) return "堵住我的五连了呢。";
            for(int i=0;i<225;i++)
                if(cells[i]==0 && Score(i,2)==Win) return "小心，我下一手能连五。";
            if (forks>=2) return "一下子造出两个威胁！";
            if (attack>=5500) return "这手能连成四子。";
            if (attack>=2400) return "活三！我得小心了。";
            if (guard>=2400) return "会挡住我的进攻呢。";
            return attack>=130 ? "能和旁边的黑子连起来。" : "暂时没有直接威胁。";
        }

        public int RequestedReply(Random rng,bool serious,bool diagnose=true)
        {
            Asked=Followed=false;
            if (Result!=0 || Turn!=2) return -1;
            relaxedMove=!serious;
            if (serious)
            {
                int move=Choose(rng,3,-1,diagnose);
                return move;
            }
            // Prefer a quiet nearby square instead of a forced win or block.
            int pick=-1, count=0;
            for(int i=0;i<225;i++)
            {
                if(cells[i]!=0 || Score(i,1)>=2400 || Score(i,2)>=2400) continue;
                if(Math.Abs(i%Side-Last%Side)>2 || Math.Abs(i/Side-Last/Side)>2) continue;
                if(rng.Next(++count)==0) pick=i;
            }
            if(pick<0)
            {
                pick=Choose(rng,1,-1,diagnose);
                if(diagnose)
                {
                    LastDecision+="\n附近没有符合放松模式条件的空位，改用经典模式的简单档。";
                }
            }
            else if(diagnose)
                ClearDecision($"她在你上一手附近随机挑了个威胁较小的位置。\n第 {Count+1} 手 · {DecisionCell(pick)}",Count+1);
            return pick;
        }

        public int Choose(Random random,int level,int style) => Choose(random,level,style,false);

        private int Choose(Random random,int level,int style,bool diagnose)
        {
            var ranking=diagnose?new List<(int cell,int score,int attack,int guard,int center,int noise)>():null;
            if (Result!=0) return -1;
            int best=-1, value=-1;
            for (int i=0;i<225;i++)
            {
                if (cells[i]!=0) continue;
                int attack=Score(i,Turn), block=Score(i,3-Turn);
                if (attack==Win) { if(diagnose) ExplainClassic(i,null); return i; }
                int center=14-Math.Abs(i%15-7)-Math.Abs(i/15-7);
                int push=attack*(style==1?13:10)/10, defense=block*(style==0?12:9)/10;
                int noise=block==Win?0:random.Next(level>=3?12:level==2?90:420);
                int v=block==Win ? Win : push+defense+center*3+noise;
                ranking?.Add((i,v,push,defense,center*3,noise));
                if (v>value) { best=i; value=v; }
            }
            if(diagnose && best>=0) ExplainClassic(best,value==Win?null:ranking);
            return best;
        }
    }

    [Serializable]
    public sealed partial class LovePlusGameJournal
    {
        public bool stats=true, memories=true, recordMoves, chat=true, undo=true, personality=true;
        public bool friendship, cost, hideModel, immersive, portrait;
        public LovePlusGomokuBrain brain=new LovePlusGomokuBrain();
        public LovePlusGomokuAdaptation adaptation=new LovePlusGomokuAdaptation();
        public int difficulty;
        public bool coordinates, noGuides, showDecision;
        public int quietSteps;
        public int wins, losses, draws;
        public string rewardDate;
        public List<string> recent = new List<string>();
        public List<string> scoresheets = new List<string>();

        public LovePlusGameJournal Copy()
        {
            var copy=(LovePlusGameJournal)MemberwiseClone();
            copy.adaptation=adaptation?.Copy() ?? new LovePlusGomokuAdaptation();
            copy.brain=brain?.Copy() ?? new LovePlusGomokuBrain();
            copy.recent=recent==null?new List<string>():new List<string>(recent);
            copy.scoresheets=scoresheets==null?new List<string>():new List<string>(scoresheets);
            if (copy.difficulty<0 || copy.difficulty>3) copy.difficulty=0;
            if ((uint)copy.quietSteps>4) copy.quietSteps=0;
            return copy;
        }

        public LovePlusGomoku.Review Finish(LovePlusGomoku board, bool resigned, DateTime now, int seconds, int takebacks, bool assisted=false, DateTime? gameTime=null, bool skip=false, string interactions=null,int style=-1)
        {
            if (!resigned && board.Result==0) throw new InvalidOperationException("Unfinished match");
            var review=board.ReviewGame(resigned,style);
            if (!assisted) board.Learn(brain,resigned,takebacks);
            board.Study(review,brain,assisted,resigned);
            int result=resigned?2:board.Result;
            if (stats)
            {
                if (result==1) wins++;
                else if (result==2) losses++;
                else draws++;
            }
            string time=now.ToString("yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture);
            string outcome=resigned?"认输":result==1?"胜":result==2?"负":"和";
            if (assisted) outcome+="（辅助）";
            if (gameTime.HasValue) time+=(skip?" SKIP ":" RT ")+gameTime.Value.ToString("MM/dd HH:mm",System.Globalization.CultureInfo.InvariantCulture);
            string id=Guid.NewGuid().ToString("N");
            if (memories)
            {
                var moment=review.Moment;
                var form=resigned || assisted ? "" : "|"+review.Summary(result);
                var notes=(interactions??"").Replace("|"," ");
                recent.Insert(0,$"{time}  五子棋 · {outcome}  {board.Count}手  {seconds}秒  悔棋{takebacks}次|{id}|{moment}|{notes}{form}");
                if (recent.Count>100) recent.RemoveRange(100,recent.Count-100);
            }
            if (recordMoves) scoresheets.Add(time+"|"+outcome+"|"+board.Encode()+"|"+id);
            return review;
        }
    }
}
