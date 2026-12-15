using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // Per-save, per-partner. No board history is retained in the learner.
    [Serializable]
    public sealed class LovePlusGomokuBrain
    {
        public LovePlusGomokuHabits habits=new LovePlusGomokuHabits();
        public bool natural, coach, imitate=true, showHelp=true;
        public int frequency=1, strength=1, limit=3, rate=1;
        public int games, requests, accepted;
        public int tier=1;
        public int trainingGames, trainingWins, trainingDraws;
        public const int SkillCount=11, WeightCount=40;
        // Preserve the old five experience slots and four preference slots.
        // New slots track fours, fork defense, focus, coverage, balance and judgement.
        internal void EnsureCapacity()
        {
            if(experience?.Length!=SkillCount) Array.Resize(ref experience,SkillCount);
            if(lastGain?.Length!=SkillCount) Array.Resize(ref lastGain,SkillCount);
            if(credit?.Length!=SkillCount) Array.Resize(ref credit,SkillCount);
            if(weights?.Length!=WeightCount) Array.Resize(ref weights,WeightCount);
        }

        public float[] credit=new float[SkillCount];
        public int[] lastGain=new int[SkillCount];
        // Counts of decisions with an attacking opportunity, defense, open three,
        // fork or opening. Undo restores the snapshot before a decision.
        public int[] experience=new int[SkillCount];
        public float[] weights=new float[WeightCount];

        public LovePlusGomokuBrain Copy()
        {
            var copy=(LovePlusGomokuBrain)MemberwiseClone();
            copy.habits=habits?.Copy() ?? new LovePlusGomokuHabits();
            if ((uint)tier>4) copy.tier=1;
            copy.experience=new int[SkillCount];
            for(int i=0; experience!=null && i<Math.Min(SkillCount,experience.Length);i++)
                copy.experience[i]=Math.Max(0,experience[i]);
            copy.credit=new float[SkillCount];
            copy.lastGain=new int[SkillCount];
            for(int i=0;i<SkillCount;i++)
            {
                if(credit!=null && i<credit.Length && credit[i]>=0 && credit[i]<1) copy.credit[i]=credit[i];
                if(lastGain!=null && i<lastGain.Length) copy.lastGain[i]=Math.Max(0,lastGain[i]);
            }
            copy.weights=new float[WeightCount];
            for(int i=0; weights!=null && i<Math.Min(WeightCount,weights.Length);i++)
                copy.weights[i]=float.IsNaN(weights[i])?0:Math.Max(-1f,Math.Min(1f,weights[i]));
            if((uint)frequency>2) copy.frequency=1;
            if((uint)strength>2) copy.strength=1;
            if((uint)rate>2) copy.rate=1;
            if(limit!=0 && limit!=1 && limit!=3 && limit!=5) copy.limit=3;
            return copy;
        }

        public void ResetLearning()
        {
            habits?.Clear();
            games=requests=accepted=trainingGames=trainingWins=trainingDraws=0;
            credit=new float[SkillCount]; lastGain=new int[SkillCount];
            experience=new int[SkillCount];
            weights=new float[WeightCount];
        }
    }

    public sealed partial class LovePlusGomoku
    {
        private struct Features
        {
            public float attack, guard, center, fork;
            public ulong flags;
            private const float Signal=.25f;

            public float Value(float[] w)
            {
                float total=attack*w[0]+guard*w[1]+center*w[2]+fork*w[3];
                ulong bits=flags;
                for(int i=4;bits!=0;i++,bits>>=1)
                    if((bits&1)!=0) total+=Signal*w[i];
                return total;
            }

            public void Add(float[] w,float scale)
            {
                w[0]+=attack*scale; w[1]+=guard*scale;
                w[2]+=center*scale; w[3]+=fork*scale;
                ulong bits=flags;
                for(int i=4;bits!=0;i++,bits>>=1)
                    if((bits&1)!=0) w[i]+=Signal*scale;
            }
        }

        private struct Choice
        {
            public int index;
            public Features features;
            public float value, tactical;
            public float baseValue, position, noise, learning, preference;
        }

        private readonly List<Features> trace=new List<Features>();
        private readonly List<(Features advice,Features original)> lessons=new List<(Features,Features)>();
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
            relaxedMove=false;
            ClearDecision("刚才的落子已撤回，等她再下一手。");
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

        private static int Rank(Choice a,Choice b)
        {
            int order=b.value.CompareTo(a.value);
            return order!=0?order:a.index.CompareTo(b.index);
        }

        private readonly int[] observed=new int[LovePlusGomokuBrain.SkillCount];
        private static readonly float[] Accuracy={0f,.28f,.55f,.83f,1f};
        private static readonly float[] Scatter={7f,5.2f,2.9f,1f,.35f};

        public static float Skill(LovePlusGomokuBrain brain,int skill)
        {
            brain.EnsureCapacity();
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
            if (score>=1500 && score<5500 && !three) return 130;
            return score;
        }

        public int Reply(Random rng,int level,int style,LovePlusGomokuBrain brain,float adjustment=0,bool allowHabits=true,bool diagnose=true)
        {
            Asked=Followed=false;
            if(Result!=0 || Turn!=2) return -1;
            relaxedMove=false;
            // A deliberately relaxed move is not a training example.
            if(adjustment<0 && rng.NextDouble() < -adjustment*(style==0?.82:style==1?.60:.72))
            {
                int move=RequestedReply(rng,false,diagnose);
                if(diagnose) LastDecision+="\n自动调节难度触发了放松模式。";
                return move;
            }
            if(!brain.natural)
            {
                int move=Choose(rng,adjustment>0 && rng.NextDouble()<adjustment ? 3 : level,style,diagnose);
                return move;
            }
            bool profiling=allowHabits && brain.habits?.enabled==true &&
                brain.habits.Games>=LovePlusGomokuHabits.Minimum;
            if(profiling)
            {
                habitBias??=new float[8];
                brain.habits.ReadBias(habitBias);
            }
            var threats=diagnose?new List<DecisionThreat>():null;
            checkpoints.Push((Count,trace.Count,lessons.Count,Requests,Accepted,(int[])observed.Clone()));
            candidates.Clear();
            int block=-1, risk=0, win=-1;
            bool expert=brain.tier==4 || (adjustment>0 && rng.NextDouble()<adjustment);
            float offense=Skill(brain,0),guard=Skill(brain,1),three=Skill(brain,2);
            float fork=Skill(brain,3),opening=Skill(brain,4),four=Skill(brain,5);
            float forkDefense=Skill(brain,6),focus=Skill(brain,7),coverage=Skill(brain,8);
            float balance=Skill(brain,9),judgement=Skill(brain,10);
            Plan plan=Intent(style,judgement);
            float distraction=plan==Plan.Attack ? .23f*(1-balance) : 0;
            float caution=plan==Plan.Defend ? .10f : 0;
            // One attention roll per turn. Multiple equivalent blocking points
            // must not give her repeated chances to notice the same threat.
            double attention=rng.NextDouble();
            bool seeThree=expert || rng.NextDouble()<three;
            bool seeFork=expert || rng.NextDouble()<fork;
            bool seeEnemyFork=expert || rng.NextDouble()<(.5f*fork+.5f*forkDefense);
            bool seeAttack=expert || rng.NextDouble()<offense-caution*(1-balance);
            bool seeFinish=expert || rng.NextDouble()<.18f+.5f*offense+.32f*four;
            float scatter=.35f+(Scatter[brain.tier]-.35f)*(1-offense)/(1.001f-Accuracy[brain.tier]);
            int seen=Count<=7?16:0;
            bool attacking=false,defending=false;
            for(int i=0;i<225;i++)
            {
                if(cells[i]!=0) continue;
                var own=Inspect(i,2);
                var enemy=Inspect(i,1);
                bool near=Distance(i,Last)<=2;
                bool recent=Count>=3 && Distance(i,moves[Count-3])<=2;
                bool local=near || (Distance(i,Last)<=4 && Aligned(i,Last));
                float attentionBonus=local ? .10f+.12f*focus : .15f*coverage-.11f;
                if(recent) attentionBonus+=.04f;
                // Extra focus has diminishing returns as her base defense improves.
                float boost=(attentionBonus+caution)*(1-.8f*guard)-distraction;
                float notice=guard+boost;
                bool seeGuard=expert || attention<notice;
                bool seeDanger=expert || attention<Math.Min(.985f,.12f+.50f*guard+.38f*four+boost);
                if(own.score>=5500) seen|=1;
                if(enemy.score>=5500) seen|=2;
                if((own.score>=1500 && own.score<5500) || (enemy.score>=1500 && enemy.score<5500)) seen|=4;
                if(own.threats>=2 || enemy.threats>=2) seen|=8;
                if(own.score==Win || enemy.score==Win) seen|=1<<5;
                if(enemy.threats>=2) seen|=1<<6;
                if(enemy.score>=220) seen|=1<<(local?7:8);
                attacking|=own.score>=1500;
                defending|=enemy.score>=1500;

                int attack=Perceive(own.score,own.threats,own.score==Win?seeFinish:seeAttack,seeThree,seeFork);
                int defense=Perceive(enemy.score,enemy.threats,enemy.score==Win?seeDanger:seeGuard,
                    seeThree && (seeGuard || local),seeEnemyFork && seeGuard);
                if(attack==Win && win<0) win=i;
                if(defense==Win) block=i;
                if(diagnose && (enemy.score==Win || enemy.threats>=2 ||
                    (enemy.shape&(Shape.OpenThree|Shape.BrokenThree|Shape.OpenFour|Shape.HalfFour|Shape.BrokenFour))!=0))
                    threats.Add(new DecisionThreat(i,enemy,defense==enemy.score));
                risk=Math.Max(risk,defense);
                ulong flags=Context(i,attack,defense,plan,near,recent);
                if(attack==own.score) flags|=(ulong)own.shape;
                if(defense==enemy.score) flags|=(ulong)enemy.shape<<11;
                var f=new Features {
                    attack=(float)Math.Log(1+attack)/10f, guard=(float)Math.Log(1+defense)/10f,
                    center=1-(Math.Abs(i%15-7)+Math.Abs(i/15-7))/14f,
                    fork=(own.threats>=2 && attack==own.score) || (enemy.threats>=2 && defense==enemy.score)?1:0,
                    flags=flags
                };
                float push=plan==Plan.Attack?1.25f:1;
                float defend=plan==Plan.Defend?1.25f:1;
                float baseValue=(float)Math.Log(1+attack*push*(style==1?1.3:1)+defense*defend*(style==0?1.2:.9));
                float noise=(float)rng.NextDouble()*(expert?(level==1?1.1f:level==2?.35f:.08f):scatter);
                if(brain.tier==0) baseValue*=Math.Max(offense,opening);
                float interest=near?(.10f+.18f*focus)*(1-distraction):0;
                float center=.25f*opening*f.center;
                float forkBonus=.6f*f.fork;
                float learning=f.Value(brain.weights);
                candidates.Add(new Choice {index=i,features=f,tactical=baseValue+f.fork,
                    value=baseValue+center+forkBonus+interest+noise+learning,
                    baseValue=baseValue,position=center+interest,noise=noise,learning=learning});
            }
            if(attacking && defending) seen|=1<<9;
            if(plan!=Plan.Balanced) seen|=1<<10;
            for(int k=0;k<observed.Length;k++) if((seen & (1<<k))!=0) observed[k]++;
            if(win>=0 || block>=0)
            {
                int forced=win>=0?win:block;
                if(diagnose)
                {
                    candidates.Sort(Rank);
                    Choice forcedPick=candidates.Find(candidate=>candidate.index==forced);
                    ExplainDecision(plan,forcedPick,forcedPick,threats,false,false,-1,false,
                        win>=0?"她看到这里能直接连成五子，先赢下这局。":"她看到你的连五点，所以下在这里封堵。",true);
                }
                return forced;
            }
            if(candidates.Count==0) return -1;
            int baseline=-1;
            if(profiling)
            {
                // Keep the unmodified winner for an exact counterfactual with the
                // same random draws. A preference can only break close decisions.
                float highest=float.NegativeInfinity;
                for(int k=0;k<candidates.Count;k++)
                {
                    var c=candidates[k];
                    if(c.value>highest) {highest=c.value;baseline=c.index;}
                    c.preference=Preference(c.index,c.features.attack,c.features.guard,Distance(c.index,Last)<=2);
                    c.value+=c.preference;
                    candidates[k]=c;
                }
            }
            candidates.Sort(Rank);
            Choice original=candidates[0], pick=original;
            int adviceIndex=-1;
            bool polledAdvice=false;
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
                    adviceIndex=advice.index;
                    if(brain.strength==2) pick=advice;
                    else if(brain.strength==1)
                    {
                        if(rng.NextDouble()<(style==1?.55:.82)) pick=advice;
                    }
                    else
                    {
                        polledAdvice=true;
                        // Hint: favor the suggested direction, without revealing a square.
                        bool suggestGuard=advice.features.guard>advice.features.attack;
                        float high=float.NegativeInfinity;
                        for(int k=0;k<Math.Min(8,candidates.Count);k++)
                        {
                            var c=candidates[k];
                            float score=c.value+(suggestGuard?c.features.guard:c.features.attack);
                            if(score>high) { high=score; pick=c; }
                        }
                    }
                    Followed=pick.index==advice.index;
                    if(Followed) Accepted++;
                    if(brain.imitate && advice.index!=original.index)
                    {
                        lessons.Add((advice.features,original.features));
                    }
                }
            }
            if(diagnose)
            {
                string purpose=Purpose(pick);
                string reason;
                if(polledAdvice) reason="教练提示了方向，她选择"+purpose+"。";
                else if(Asked && pick.index!=original.index) reason="她听了教练的建议，改为"+purpose+"。";
                else if(profiling && original.index!=baseline) reason="参考你的习惯后，她改为"+purpose+"。";
                else
                {
                    bool noiseChanged=candidates.Exists(c=>c.value-c.noise>pick.value-pick.noise);
                    reason="她选择"+purpose+"。"+(noiseChanged?"随机变化让这一手排到了第一。":"");
                }
                ExplainDecision(plan,pick,original,threats,profiling,original.index!=baseline,adviceIndex,
                    polledAdvice,reason,false);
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
            brain.EnsureCapacity();
            if(!training && !resigned && Result!=0 && brain.habits?.enabled==true)
                brain.habits.Record(PlayerSample());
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
                foreach(var lesson in lessons)
                {
                    lesson.advice.Add(w,step*.5f);
                    lesson.original.Add(w,-step*.5f);
                }
            for(int i=0;i<w.Length;i++) w[i]=Math.Max(-1f,Math.Min(1f,w[i]));
            for(int k=0;k<observed.Length;k++)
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
