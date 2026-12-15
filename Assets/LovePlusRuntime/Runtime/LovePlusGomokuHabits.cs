using System;
using System.Collections.Generic;
using System.Text;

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
        public int[] DecisionCandidates { get; private set; }=Array.Empty<int>();
        public int[] DecisionMisses { get; private set; }=Array.Empty<int>();
        public int DecisionAdvice { get; private set; }=-1;
        public int DecisionPly { get; private set; }

        private void ClearDecision(string message,int ply=0)
        {
            LastDecision=message;
            DecisionCandidates=DecisionMisses=Array.Empty<int>();
            DecisionAdvice=-1;
            DecisionPly=ply;
        }

        public void MarkRequested(bool serious) =>
            LastDecision+=serious?"\n你请她认真下，她采用了经典模式的认真档。":"\n你请她手下留情。";

        private static string DecisionCell(int index) => $"{index%Side+1}列 {index/Side+1}行";

        private void ExplainClassic(int move,List<(int cell,int score,int attack,int guard,int center,int noise)> ranking)
        {
            if(move<0) return;
            string reason=Score(move,2)==Win?"她可以在这里直接连五。":
                Score(move,1)==Win?"她要堵住你下一手的五连。":
                "她选这里来"+ShapePurpose(Inspect(move,2).shape,Inspect(move,1).shape,move)+"。";
            ClearDecision($"{reason}\n第 {Count+1} 手 · {DecisionCell(move)} · 经典模式",Count+1);
            if(ranking==null) return;
            ranking.Sort((a,b)=>a.score==b.score?a.cell.CompareTo(b.cell):b.score.CompareTo(a.score));
            DecisionCandidates=new int[Math.Min(3,ranking.Count)];
            var report=new StringBuilder(LastDecision);
            for(int i=0;i<DecisionCandidates.Length;i++)
            {
                var c=ranking[i];
                DecisionCandidates[i]=c.cell;
                report.Append($"\n{i+1}. {DecisionCell(c.cell)} · {c.score}");
            }
            var best=ranking[0];
            report.Append($"\n进攻 {best.attack} · 防守 {best.guard}\n中心 {best.center} · 随机 {best.noise}");
            LastDecision=report.ToString();
        }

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

        private struct DecisionThreat
        {
            public readonly int index;
            public readonly string description;
            public readonly bool noticed;

            public DecisionThreat(int index,Pattern enemy,bool noticed)
            {
                this.index=index;
                this.noticed=noticed;
                description=enemy.score==Win?"连五":enemy.threats>=2?"双重威胁":
                    (enemy.shape&(Shape.OpenFour|Shape.HalfFour|Shape.BrokenFour))!=0?"造四":
                    (enemy.shape&Shape.OpenThree)!=0?"活三":"跳三";
            }
        }

        private string ShapePurpose(Shape own,Shape enemy,int cell)
        {
            if((own&(Shape.TwoFours|Shape.FourThree|Shape.TwoThrees))!=0) return "同时制造两处威胁";
            if((enemy&(Shape.TwoFours|Shape.FourThree|Shape.TwoThrees))!=0) return "阻止你制造双重威胁";
            if((own&Shape.OpenFour)!=0) return "形成两头都能赢的活四";
            if((own&Shape.HalfFour)!=0) return "连成四子";
            if((own&Shape.BrokenFour)!=0) return "造出缺一子的四";
            if((enemy&(Shape.OpenFour|Shape.HalfFour|Shape.BrokenFour))!=0) return "防止你在这里造四";
            if((own&Shape.OpenThree)!=0) return "形成两头都空着的活三";
            if((enemy&Shape.OpenThree)!=0) return "阻止你在这里造活三";
            if((own&Shape.BrokenThree)!=0) return "形成跳三";
            if((enemy&Shape.BrokenThree)!=0) return "阻止你造跳三";
            if((own&Shape.HalfThree)!=0) return "连成三子";
            if((enemy&Shape.HalfThree)!=0) return "阻止你连成三子";
            if((own&(Shape.OpenTwo|Shape.HalfTwo))!=0) return "把两颗白子连起来";
            if((enemy&(Shape.OpenTwo|Shape.HalfTwo))!=0) return "挡住黑子延伸的方向";
            return Distance(cell,Last)<=2?"在你上一手附近布局":"另找空位布局";
        }

        private string Purpose(Choice candidate)
        {
            if(candidate.features.attack>=WinningSignal) return "连五";
            if(candidate.features.guard>=WinningSignal) return "封堵连五";
            ulong flags=candidate.features.flags;
            return ShapePurpose((Shape)(flags&2047),(Shape)((flags>>11)&2047),candidate.index);
        }

        private static readonly float WinningSignal=(float)Math.Log(1+Win)/10f;

        private void ExplainDecision(Plan plan,Choice pick,Choice original,List<DecisionThreat> threats,
            bool profiling,bool changed,int advice,bool directionHint,string reason,bool forced)
        {
            DecisionPly=Count+1;
            DecisionAdvice=advice;
            DecisionCandidates=new int[Math.Min(3,candidates.Count)];
            var missed=new List<int>();
            var report=new StringBuilder();
            report.AppendLine(reason);
            report.AppendLine($"第 {DecisionPly} 手 · {DecisionCell(pick.index)}");
            string intent=plan==Plan.Attack?"偏向进攻":plan==Plan.Defend?"偏向防守":"攻守均衡";
            report.AppendLine($"本手策略 · {intent}");
            report.AppendLine(forced?"普通评分前 3（连五或封堵优先）":"普通评分前 3（求助前）");
            for(int i=0;i<DecisionCandidates.Length;i++)
            {
                Choice candidate=candidates[i];
                DecisionCandidates[i]=candidate.index;
                report.AppendLine($"{i+1}. {DecisionCell(candidate.index)} · {Purpose(candidate)} · {candidate.value:F2}");
            }
            float forkBonus=.6f*pick.features.fork;
            report.AppendLine($"最终落点 {pick.value:F2} = 攻防 {pick.baseValue:F2}（进攻信号 {pick.features.attack:F2}，防守信号 {pick.features.guard:F2}） + 位置 {pick.position:F2} + 双威胁 {forkBonus:F2} + 学习 {pick.learning:F2} + 习惯 {pick.preference:F2} + 随机 {pick.noise:F2}");
            if(threats.Count==0) report.AppendLine("没发现你能直接连五、造四或造活三的位置。");
            else
            {
                foreach(var threat in threats)
                {
                    report.AppendLine($"{(threat.noticed?"注意到":"遗漏")} · 你的{threat.description}点 · {DecisionCell(threat.index)}");
                    if(!threat.noticed) missed.Add(threat.index);
                }
            }
            DecisionMisses=missed.ToArray();
            if(Asked)
            {
                string help;
                if(directionHint)
                {
                    Choice suggestion=candidates.Find(candidate=>candidate.index==advice);
                    bool guard=suggestion.features.guard>suggestion.features.attack;
                    float bonus=guard?pick.features.guard:pick.features.attack;
                    help=$"提示{(guard?"防守":"进攻")}，最终落点评分增加 {bonus:F2} 至 {pick.value+bonus:F2}";
                }
                else help=Followed && advice!=original.index?"采纳教练落点":Followed?"双方首选相同":"保留原选";
                report.AppendLine($"教练 · {help} · 原选 {DecisionCell(original.index)} · 建议 {DecisionCell(advice)} · 最终 {DecisionCell(pick.index)}");
            }
            else report.AppendLine("未求助");
            report.Append(!profiling?"未参考习惯":changed?"习惯改变了首选位置":"参考习惯，首选不变");
            LastDecision=report.ToString();
        }
    }
}
