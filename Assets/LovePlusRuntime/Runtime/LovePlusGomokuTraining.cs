using System;

namespace LovePlus.Scenario
{
    public sealed class LovePlusGomokuTraining
    {
        private readonly LovePlusGomokuBrain brain;
        private readonly Random random;
        private readonly int rounds, level, style;
        private LovePlusGomokuBrain player;
        private readonly float multiplier;

        public LovePlusGomoku Game { get; private set; }
        public int Completed { get; private set; }
        public int Wins { get; private set; }
        public int Losses { get; private set; }
        public int Draws { get; private set; }
        public bool Done => Completed >= rounds;
        public string Explanation { get; private set; }

        public LovePlusGomokuTraining(LovePlusGomokuBrain brain,int rounds,int level,int style,int seed,float multiplier=.25f)
        {
            this.brain=brain ?? throw new ArgumentNullException(nameof(brain));
            if(!brain.natural) throw new InvalidOperationException("Training requires natural growth.");
            if(!(multiplier>0 && multiplier<=1)) throw new ArgumentOutOfRangeException(nameof(multiplier));
            this.multiplier=multiplier;
            if(rounds<1) throw new ArgumentOutOfRangeException(nameof(rounds));
            this.rounds=rounds;
            this.level=level;
            this.style=style;
            random=new Random(seed);
            StartRound();
        }

        private void StartRound()
        {
            Game=new LovePlusGomoku();
            player=brain.Copy();
            player.coach=false;
            Explanation="教练执黑先行。";
        }

        public void Step()
        {
            if(Done) return;
            if(Game.Result!=0) StartRound();

            int color=Game.Turn;
            int move=color==1 ? Game.Choose(random,level,-1) : Game.Reply(random,3,style,player,allowHabits:false,diagnose:false);
            Explanation=Game.DescribeTrainingMove(move);
            if(!Game.Play(move)) throw new InvalidOperationException("The training move was invalid.");
            if(Game.Result==0) return;

            Completed++;
            if(Game.Result==2) Wins++;
            else if(Game.Result==1) Losses++;
            else Draws++;
            Game.Learn(brain,false,0,multiplier,true);
            if(Game.Result==3) Explanation+=" 棋盘已满，本局和棋。";
        }
    }

    public sealed partial class LovePlusGomoku
    {
        internal string DescribeTrainingMove(int move)
        {
            int color=Turn;
            int attack=Score(move,color,out int forks);
            int guard=Score(move,3-color);
            string side=color==1 ? "教练（黑）" : "女友（白）";
            int column=1+move%Side;
            string position=$"{side}落在 {column}列 {1+move/Side}行。";
            if(attack==Win) return position+" 连成五子，赢下本局。";
            if(guard==Win) return position+" 堵住对手的一个五连点。";
            for(int i=0;i<cells.Length;i++)
                if(i!=move && cells[i]==0 && Score(i,3-color)==Win) return position+" 对手仍有一步连五的机会。";
            if(forks>=2) return position+" 同时制造两个威胁。";
            if(attack>=5500) return position+" 形成四子威胁。";
            if(guard>=5500) return position+" 抢占对手形成四子的点。";
            if(attack>=2400) return position+" 形成三子攻势。";
            if(guard>=2400) return position+" 抢占对手的进攻点。";
            if(Count==0) return position+" 先在棋盘上占位。";
            return position+(attack>=130 ? " 与同色棋子形成连线。" : " 这一手暂时没有直接威胁。");
        }
    }
}
