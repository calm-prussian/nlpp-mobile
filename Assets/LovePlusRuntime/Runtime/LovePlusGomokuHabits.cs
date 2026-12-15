using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // Each sample contains aggregate counts only. No coordinates or move lists.
    [Serializable]
    public sealed class LovePlusGomokuHabits
    {
        public const int Window=20, Minimum=4;
        private static readonly string[] Names={
            "首手居中","横向连子","纵向连子","左上到右下","左下到右上","跟进上手","主动造四","封堵白棋"
        };
        public bool enabled;
        public List<Sample> history=new List<Sample>();
        public int Games => history?.Count ?? 0;

        [Serializable]
        public sealed class Sample
        {
            public int turns, dangers;
            public int[] hits=new int[8];
            public int Total(int i) => i==0?1:i<=5?turns-1:i==6?turns:dangers;
            public bool Valid()
            {
                if(turns<1 || turns>113 || dangers<0 || dangers>turns || hits?.Length!=8) return false;
                for(int i=0;i<8;i++) if(hits[i]<0 || hits[i]>Total(i)) return false;
                return true;
            }
        }

        public LovePlusGomokuHabits Copy()
        {
            var result=new LovePlusGomokuHabits {enabled=enabled};
            for(int i=Math.Max(0,Games-Window);i<Games;i++)
            {
                var s=history[i];
                if(s?.Valid()!=true) continue;
                result.history.Add(new Sample {turns=s.turns,dangers=s.dangers,hits=(int[])s.hits.Clone()});
            }
            return result;
        }

        public void Clear() => history=new List<Sample>();

        internal void Record(Sample s)
        {
            if(!enabled || !s.Valid()) return;
            history??=new List<Sample>();
            history.Add(s);
            if(history.Count>Window) history.RemoveRange(0,history.Count-Window);
        }

        private int Count(int i,out int total)
        {
            total=0;
            int hits=0;
            if(history!=null)
                foreach(var s in history)
                {
                    if(s?.Valid()!=true) continue;
                    hits+=s.hits[i];
                    total+=s.Total(i);
                }
            return hits;
        }

        public string Describe(int i)
        {
            int hits=Count(i,out int n);
            return n==0 ? Names[i]+"  暂无样本" : $"{Names[i]}  {100f*hits/n:0}%（{hits}/{n}）";
        }

        // Shrink sparse evidence towards neutral. In particular, one missed
        // block is not enough to infer a habit. These are priors, not win odds.
        private float Evidence(int i,float baseline,int prior)
        {
            int hits=Count(i,out int total);
            return (hits-baseline*total)/(total+prior);
        }

        internal void ReadBias(float[] bias)
        {
            bias[0]=Evidence(0,.5f,6);
            float sum=0;
            for(int i=1;i<=4;i++) sum+=(bias[i]=Evidence(i,0,16));
            for(int i=1;i<=4;i++) bias[i]-=sum/4;
            bias[5]=Evidence(5,.5f,16);
            bias[6]=Evidence(6,.1f,20);
            bias[7]=Evidence(7,.5f,8);
        }
    }

    public sealed partial class LovePlusGomoku
    {
        private float[] habitBias;
        public string LastDecision { get; private set; }="等她落子后再来看看吧。";
        public void MarkRequested(bool serious) =>
            LastDecision=serious?"你请她认真下。\n这一手按经典模式的认真档选择。":"你请她手下留情。\n她优先找附近威胁较小的位置。";

        private bool Connects(int cell,int axis)
        {
            for(int sign=-1;sign<=1;sign+=2)
            {
                int x=cell%Side+Dx[axis]*sign,y=cell/Side+Dy[axis]*sign;
                if((uint)x<Side && (uint)y<Side && cells[y*Side+x]==1) return true;
            }
            return false;
        }

        // Replay only the final sequence so undone moves cannot survive in the sample.
        private LovePlusGomokuHabits.Sample PlayerSample()
        {
            var sample=new LovePlusGomokuHabits.Sample();
            var board=new LovePlusGomoku();
            for(int k=0;k<Count;k++)
            {
                int p=moves[k];
                if(k%2==0)
                {
                    sample.turns++;
                    if(k==0) sample.hits[0]=Distance(p,112)<=2?1:0;
                    else
                    {
                        for(int axis=0;axis<4;axis++)
                            if(board.Connects(p,axis)) sample.hits[1+axis]++;
                        if(Distance(p,moves[k-2])<=2) sample.hits[5]++;
                    }
                    const Shape fours=Shape.OpenFour|Shape.HalfFour|Shape.BrokenFour;
                    if((board.Inspect(p,1).shape&fours)!=0) sample.hits[6]++;
                    if(k>=8)
                    {
                        if(board.Score(p,2)==Win) {sample.dangers++;sample.hits[7]++;}
                        else for(int j=0;j<225;j++)
                            if(board.cells[j]==0 && board.Score(j,2)==Win) {sample.dangers++;break;}
                    }
                }
                board.cells[p]=(byte)(1+k%2);
            }
            return sample;
        }

        // Adjust only the ranking of ordinary candidates, never the visibility
        // of a hidden threat, a forced win/block, or the coach's analysis.
        private static readonly float LinkSignal=(float)Math.Log(131)/10f;
        private static readonly float ThreeSignal=(float)Math.Log(1501)/10f;
        private float Preference(int i,float attack,float defense,bool near)
        {
            float change=0;
            if(Count<=5 && Distance(i,112)<=2) change+=habitBias[0]*.28f;
            if(near) change+=habitBias[5]*.24f;
            if(defense>=LinkSignal)
            {
                for(int axis=0;axis<4;axis++)
                    if(Connects(i,axis)) change+=habitBias[axis+1]*.45f;
                if(defense>=ThreeSignal) change+=habitBias[6]*.5f;
            }
            if(attack>=ThreeSignal) change-=habitBias[7]*.28f;
            return Math.Max(-.32f,Math.Min(.32f,change));
        }

        private void ExplainDecision(Plan plan,int move,int realWins,int noticedWins,int realThrees,
            int seenThrees,bool profiling,bool changed,string reason)
        {
            string intent=plan==Plan.Attack?"偏向进攻":plan==Plan.Defend?"偏向防守":"攻守均衡";
            string threat=realWins==0?"你没有一步连五的机会":
                $"你的连五点 {realWins} 个，发现 {noticedWins} 个";
            string threes=realThrees==0?"你没有可造活三的点":$"可造活三 {realThrees} 处，发现 {seenThrees} 处";
            string advice=!Asked?"未求助":Followed?"落点与教练建议一致":"求助后选择了别处";
            string memory=!profiling?"未参考习惯":changed?"习惯改变了首选位置":
                "参考习惯，首选不变";
            LastDecision=$"第 {Count+1} 手 · {intent}\n{threat}\n{threes}\n{advice}\n{memory}\n{move%15+1}列 {move/15+1}行 · {reason}";
        }
    }
}
