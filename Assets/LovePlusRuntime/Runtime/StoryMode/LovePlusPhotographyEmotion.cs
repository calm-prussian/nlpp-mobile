using System;
namespace LovePlus.Scenario
{
    //Task88's independent emotion owner.1835ac constructor starts at128.
    //These are188-series reaction points, not permanent Lover feeling.
    public sealed class LovePlusPhotographyEmotion
    {
        private readonly int girl,personality,difficulty,balance,positive,negative;
        public int Value { get; private set; }=128;
        public int LastDelta { get; private set; }
        public bool ReactionFlag { get; private set; }
        public LovePlusPhotographyEmotion(int girl,int personality,int difficulty,int balance=0,int positive=0,int negative=0)
        {
            if(girl<0||girl>2||personality<0||personality>2||difficulty<0||difficulty>4||
                balance<0||balance>3||positive<0||positive>3||negative<0||negative>3)throw new ArgumentOutOfRangeException();
            this.girl=girl;this.personality=personality;this.difficulty=difficulty;
            this.balance=balance;this.positive=positive;this.negative=negative;
        }
        public int Reaction()
        {
            var band=Value<=64?0:Value<=192?1:2;
            var index=(((girl*3+personality)*5+difficulty)*3+band)*2;
            ReactionFlag=Reactions[index+1]!=0;return Reactions[index];
        }
        public void ApplyDelta(int delta)
        {
            var scale=1f;
            if(balance!=0)scale=delta>0?Boost[balance]:Reduction[balance];
            if(positive!=0&&delta>0)scale*=Boost[positive];
            if(negative!=0&&delta<0)scale*=Boost[negative];
            LastDelta=(int)(delta*scale);
            Value=Math.Max(0,Math.Min(255,unchecked(Value+LastDelta)));
        }
        private static readonly float[] Boost={1,1.1f,1.3f,1.5f};
        private static readonly float[] Reduction={1,.9f,.7f,.5f};
        private static readonly byte[] Reactions={
            3,1,3,0,2,0,
            3,1,2,0,1,0,
            3,1,2,0,1,0,
            2,1,1,0,0,0,
            1,1,0,0,0,0,
            3,1,3,0,2,0,
            3,1,2,0,1,0,
            3,1,2,0,1,0,
            2,1,1,0,0,0,
            1,1,0,0,0,0,
            3,1,3,0,2,0,
            3,1,2,0,1,0,
            3,1,2,0,1,0,
            2,1,1,0,0,0,
            1,1,0,0,0,0,
            3,1,3,0,2,0,
            3,1,2,0,1,0,
            3,1,2,0,1,0,
            2,1,1,0,0,0,
            1,1,0,0,0,0,
            3,1,3,0,2,0,
            3,1,2,0,1,0,
            3,1,2,0,1,0,
            2,1,1,0,0,0,
            1,1,0,0,0,0,
            3,1,3,0,2,0,
            3,1,2,0,1,0,
            3,1,2,0,1,0,
            2,1,1,0,0,0,
            1,1,0,0,0,0,
            3,1,3,0,2,0,
            3,1,2,0,1,0,
            3,1,2,0,1,0,
            2,1,1,0,0,0,
            1,1,0,0,0,0,
            3,1,3,0,2,0,
            3,1,2,0,1,0,
            3,1,2,0,1,0,
            2,1,1,0,0,0,
            1,1,0,0,0,0,
            3,1,3,0,2,0,
            3,1,2,0,1,0,
            3,1,2,0,1,0,
            2,1,1,0,0,0,
            1,1,0,0,0,0,
        };
    }
}
