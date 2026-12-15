using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // Per-save, per-partner. No board history is retained in the learner.
    [Serializable]
    public sealed class LovePlusGomokuBrain
    {
        public bool natural, coach, imitate=true, showHelp=true;
        public int frequency=1, strength=1, limit=3, rate=1;
        public int games, requests, accepted;
        public int tier=1;
        public int trainingGames, trainingWins, trainingDraws;
        public float[] credit=new float[5];
        public int[] lastGain=new int[5];
        // Counts of decisions with an attacking opportunity, defense, open three,
        // fork or opening. Undo restores the snapshot before a decision.
        public int[] experience=new int[5];
        public float[] weights=new float[4];

        public LovePlusGomokuBrain Copy()
        {
            var copy=(LovePlusGomokuBrain)MemberwiseClone();
            if ((uint)tier>4) copy.tier=1;
            copy.experience=new int[5];
            for(int i=0; experience!=null && i<Math.Min(5,experience.Length);i++)
                copy.experience[i]=Math.Max(0,experience[i]);
            copy.credit=new float[5];
            copy.lastGain=new int[5];
            for(int i=0;i<5;i++)
            {
                if(credit!=null && i<credit.Length && credit[i]>=0 && credit[i]<1) copy.credit[i]=credit[i];
                if(lastGain!=null && i<lastGain.Length) copy.lastGain[i]=Math.Max(0,lastGain[i]);
            }
            copy.weights=new float[4];
            for(int i=0; weights!=null && i<Math.Min(4,weights.Length);i++)
                copy.weights[i]=float.IsNaN(weights[i])?0:Math.Max(-1f,Math.Min(1f,weights[i]));
            if((uint)frequency>2) copy.frequency=1;
            if((uint)strength>2) copy.strength=1;
            if((uint)rate>2) copy.rate=1;
            if(limit!=0 && limit!=1 && limit!=3 && limit!=5) copy.limit=3;
            return copy;
        }

        public void ResetLearning()
        {
            games=requests=accepted=trainingGames=trainingWins=trainingDraws=0;
            credit=new float[5]; lastGain=new int[5];
            experience=new int[5];
            weights=new float[4];
        }
    }

    public sealed partial class LovePlusGomoku
    {
        private struct Features
        {
            public float attack, guard, center, fork;

            public float Value(float[] w) =>
                attack*w[0]+guard*w[1]+center*w[2]+fork*w[3];

            public void Add(float[] w,float scale)
            {
                w[0]+=attack*scale; w[1]+=guard*scale;
                w[2]+=center*scale; w[3]+=fork*scale;
            }
        }

        private struct Choice
        {
            public int index;
            public Features features;
            public float value, tactical;
        }

        private readonly List<Features> trace=new List<Features>();
        private readonly List<Features> lessons=new List<Features>();
        private readonly List<Choice> candidates=new List<Choice>(225);
        public int Requests { get; private set; }
        public int Accepted { get; private set; }
        public bool Asked { get; private set; }
        public bool Followed { get; private set; }
        private bool settled;
        private readonly Stack<(int ply,int traceCount,int lessonCount,int requests,int accepted,int[] seen)> checkpoints
            = new Stack<(int,int,int,int,int,int[])>();

        private void RollbackDecision()
        {
            while(checkpoints.Count>0 && checkpoints.Peek().ply>=Count)
            {
                var previous=checkpoints.Pop();
                trace.RemoveRange(previous.traceCount,trace.Count-previous.traceCount);
                lessons.RemoveRange(previous.lessonCount,lessons.Count-previous.lessonCount);
                Requests=previous.requests;
                Accepted=previous.accepted;
                previous.seen.CopyTo(observed,0);
            }
            Asked=Followed=false;
        }

        private float ResignationCredit()
        {
            if(Count<8) return 0;
            int white=0,black=0,finishes=0;
            for(int i=0;i<cells.Length;i++)
            {
                if(cells[i]!=0) continue;
                int a=Score(i,2);
                if(a==Win) finishes++;
                white=Math.Max(white,a);
                black=Math.Max(black,Score(i,1));
            }
            if(black==Win) return 0;
            if(finishes>=2) return 1;
            if(white>=5500 && white>black) return .5f;
            return black>=5500 ? 0 : .1f;
        }

        // Evaluate the most dangerous black reply after each shortlisted white move.
        // Do not push simulated stones onto the real move or learning history.
        private float LookAhead(Choice choice)
        {
            cells[choice.index]=2;
            try
            {
                int danger=0, threats=0, forced=-1;
                for(int j=0;j<cells.Length;j++)
                {
                    if(cells[j]!=0) continue;
                    int reply=Score(j,1);
                    if(reply==Win) return -Win;
                    if(Score(j,2)==Win) { threats++; forced=reply; }
                    danger=Math.Max(danger,reply);
                }
                if(threats>=2) return Win;
                if(threats==1) danger=forced;
                return choice.tactical - (float)Math.Log(1+danger);
            }
            finally { cells[choice.index]=0; }
        }

        private static int Rank(Choice a,Choice b) => b.value.CompareTo(a.value);

        private readonly int[] observed=new int[5];
        private static readonly float[] Accuracy={0f,.28f,.55f,.83f,1f};
        private static readonly float[] Scatter={7f,5.2f,2.9f,1f,.35f};

        public static float Skill(LovePlusGomokuBrain brain,int skill)
        {
            float initial=Accuracy[brain.tier];
            float count=brain.experience[skill];
            float pace=brain.rate==0?160:brain.rate==1?80:40;
            return initial+(1-initial)*count/(count+pace);
        }

        // A missed pattern must not reappear via the raw score or the fork bonus.
        private static int Perceive(int score,int threats,bool attackOrGuard,bool three,bool fork)
        {
            if (score==Win) return attackOrGuard?Win:35;
            if (threats>=2 && !fork) return 130;
            if (score>=5500 && !attackOrGuard) return 130;
            if (score>=2400 && score<5500 && !three) return 130;
            return score;
        }

        public int Reply(Random rng,int level,int style,LovePlusGomokuBrain brain,float adjustment=0)
        {
            Asked=Followed=false;
            if(Result!=0 || Turn!=2) return -1;
            // A deliberately relaxed move is not a training example.
            if(adjustment<0 && rng.NextDouble() < -adjustment*(style==0?.82:style==1?.60:.72))
                return RequestedReply(rng,false);
            if(!brain.natural) return Choose(rng,adjustment>0 && rng.NextDouble()<adjustment ? 3 : level,style);
            checkpoints.Push((Count,trace.Count,lessons.Count,Requests,Accepted,(int[])observed.Clone()));
            candidates.Clear();
            int block=-1, risk=0, win=-1;
            bool expert=brain.tier==4 || (adjustment>0 && rng.NextDouble()<adjustment);
            bool seeAttack=expert || rng.NextDouble()<Skill(brain,0);
            bool seeGuard=expert || rng.NextDouble()<Skill(brain,1);
            bool seeThree=expert || rng.NextDouble()<Skill(brain,2);
            bool seeFork=expert || rng.NextDouble()<Skill(brain,3);
            float opening=Skill(brain,4);
            float scatter=.35f+(Scatter[brain.tier]-.35f)*(1-Skill(brain,0))/(1.001f-Accuracy[brain.tier]);
            int seen=Count<=7?16:0;
            for(int i=0;i<225;i++)
            {
                if(cells[i]!=0) continue;
                int attack=Score(i,2,out int forks), defense=Score(i,1,out int enemyForks);
                if(attack>=5500) seen|=1;
                if(defense>=5500) seen|=2;
                if((attack>=2400 && attack<5500) || (defense>=2400 && defense<5500)) seen|=4;
                if(forks>=2 || enemyForks>=2) seen|=8;
                if(!expert)
                {
                    attack=Perceive(attack,forks,seeAttack,seeThree,seeFork);
                    defense=Perceive(defense,enemyForks,seeGuard,seeThree,seeFork);
                }
                if(attack==Win && win<0) win=i;
                if(defense==Win) block=i;
                risk=Math.Max(risk,defense);
                var f=new Features {
                    attack=(float)Math.Log(1+attack)/10f, guard=(float)Math.Log(1+defense)/10f,
                    center=1-(Math.Abs(i%15-7)+Math.Abs(i/15-7))/14f,
                    fork=seeFork && (forks>=2 || enemyForks>=2)?1:0
                };
                float baseValue=(float)Math.Log(1+attack*(style==1?1.3:1)+defense*(style==0?1.2:.9));
                float noise=(float)rng.NextDouble()*(expert?(level==1?1.1f:level==2?.35f:.08f):scatter);
                if(brain.tier==0) baseValue*=Math.Max(Skill(brain,0),opening);
                candidates.Add(new Choice {index=i,features=f,tactical=baseValue+f.fork,
                    value=baseValue+.25f*opening*f.center+.6f*f.fork+noise+f.Value(brain.weights)});
            }
            for(int k=0;k<5;k++) if((seen & (1<<k))!=0) observed[k]++;
            if(win>=0) return win;
            if(block>=0) return block;
            if(candidates.Count==0) return -1;
            candidates.Sort(Rank);
            Choice original=candidates[0], pick=original;
            bool uncertain=candidates.Count>1 && original.value-candidates[1].value<.35f;
            if(brain.coach && Count>=5 && candidates.Count>=2 && (uncertain || risk>=2400) &&
                (brain.limit==0 || Requests<brain.limit))
            {
                double chance=(brain.frequency==0?.12:brain.frequency==1?.4:.85)
                    *(style==1?.8:style==0?1.12:1)*(risk>=2400?1.2:1);
                if(rng.NextDouble()<chance)
                {
                    Asked=true; Requests++;
                    var advice=original;
                    float best=float.NegativeInfinity;
                    for(int k=0;k<Math.Min(8,candidates.Count);k++)
                    {
                        var c=candidates[k];
                        float score=LookAhead(c);
                        if(score>best) { best=score; advice=c; }
                    }
                    if(brain.strength==2) pick=advice;
                    else if(brain.strength==1)
                    {
                        if(rng.NextDouble()<(style==1?.55:.82)) pick=advice;
                    }
                    else
                    {
                        // Hint: favor the suggested direction, without revealing a square.
                        bool guard=advice.features.guard>advice.features.attack;
                        float high=float.NegativeInfinity;
                        for(int k=0;k<Math.Min(8,candidates.Count);k++)
                        {
                            var c=candidates[k];
                            float score=c.value+(guard?c.features.guard:c.features.attack);
                            if(score>high) { high=score; pick=c; }
                        }
                    }
                    Followed=pick.index==advice.index;
                    if(Followed) Accepted++;
                    if(brain.imitate && advice.index!=original.index)
                    {
                        var a=advice.features; var b=original.features;
                        lessons.Add(new Features { attack=a.attack-b.attack,guard=a.guard-b.guard,
                            center=a.center-b.center,fork=a.fork-b.fork });
                    }
                }
            }
            trace.Add(pick.features);
            return pick.index;
        }

        // Backward sweep over this game's decision states, with a TD(0) target.
        // Forced moves are omitted. The terminal reward is always from white's view.
        internal void Learn(LovePlusGomokuBrain brain,bool resigned,int takebacks,float multiplier=1f,bool training=false)
        {
            if(settled) return;
            settled=true;
            if(!brain.natural) return;
            brain.requests+=Requests; brain.accepted+=Accepted;
            if(resigned) multiplier*=ResignationCredit();
            if(multiplier<=0 || (!resigned && Result==0)) return;
            if(!training && trace.Count==0) return;
            float step=brain.rate==0?.008f:brain.rate==1?.024f:.05f;
            step*=multiplier;
            float target=resigned || Result==2?1f:Result==1?-1f:0f;
            var w=brain.weights;
            for(int i=trace.Count-1;i>=0;i--)
            {
                var f=trace[i];
                float prediction=f.Value(w);
                float error=Math.Max(-1f,Math.Min(1f,target-prediction));
                f.Add(w,step*error);
                target=.95f*prediction;
            }
            if(brain.imitate)
                foreach(var lesson in lessons) lesson.Add(w,step*.5f);
            for(int i=0;i<4;i++) w[i]=Math.Max(-1f,Math.Min(1f,w[i]));
            for(int k=0;k<5;k++)
            {
                float earned=brain.credit[k]+observed[k]*multiplier;
                int whole=(int)earned;
                brain.credit[k]=earned-whole;
                brain.lastGain[k]=Math.Min(int.MaxValue-brain.experience[k],whole);
                brain.experience[k]+=brain.lastGain[k];
            }
            if(training)
            {
                brain.trainingGames++;
                if(Result==2) brain.trainingWins++;
                if(Result==3) brain.trainingDraws++;
            }
            else brain.games++;
        }
    }
}
