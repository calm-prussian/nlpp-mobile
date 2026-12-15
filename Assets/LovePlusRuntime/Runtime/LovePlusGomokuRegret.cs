using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusGomoku
    {
        public readonly struct Regret
        {
            public readonly float Chance;
            public readonly string Reason;
            internal Regret(float chance,string reason) { Chance=chance; Reason=reason; }
        }

        private bool relaxedMove;

        // Assess the selected white stone before committing it. Never roll the play RNG
        // or ask the live learner for a second choice.
        public Regret AssessRegret(int move,LovePlusGomokuBrain brain,int level,int style)
        {
            if(Count<7 || Turn!=2 || Result!=0 || relaxedMove || (uint)move>=225 ||
               cells[move]!=0 || Score(move,2)==Win) return default;

            Regret Mistake(string reason,int skill,float severity,bool attack)
            {
                float ability=brain.natural
                    ? .65f*Skill(brain,skill)+.35f*Skill(brain,10)
                    : level>=3?.90f:level==2?.55f:.25f;
                // Recognition and willingness are separate. A stronger player
                // notices more of her own mistakes, but makes fewer of them.
                float notice=.24f+.66f*ability;
                float ask=style==0?(attack?.59f:.76f):
                          style==1?(attack?.88f:.64f):
                          style==2?(attack?.46f:.52f):.62f;
                return new Regret(notice*ask*severity,reason);
            }

            int block=-1, danger=0, finish=-1;
            for(int i=0;i<225;i++)
            {
                if(cells[i]!=0) continue;
                if(Score(i,2)==Win) {finish=i;break;}
                if(Score(i,1)==Win) {block=i;danger++;}
            }
            if(finish>=0) return Mistake(DecisionCell(finish)+"本可直接连五",0,1f,true);
            if(danger>0)
                return danger==1 && block!=move
                    ? Mistake("漏防唯一连五点 "+DecisionCell(block),1,.92f,false)
                    : default;

            // Neither side has a winning square yet. Verify actual continuations
            // rather than equating every four (including blocked fours) with a fork.
            int played=NewWinningPoints(move,2);
            if(played>=2) return default;
            int fork=-1, forks=0;
            for(int i=0;i<225;i++)
            {
                if(cells[i]!=0) continue;
                if(i!=move && Inspect(i,2).score>=5500 && NewWinningPoints(i,2)>=2)
                    return Mistake(DecisionCell(i)+"本可同时造出两个连五点",3,.56f,true);
                if(played==0 && Inspect(i,1).score>=5500 && NewWinningPoints(i,1)>=2)
                { fork=i; forks++; }
            }
            // A forcing counterattack can be a sound alternative to blocking.
            if(forks==1 && fork!=move)
            {
                cells[move]=2;
                try
                {
                    if(NewWinningPoints(fork,1)>=2)
                        return Mistake("没挡住你在"+DecisionCell(fork)+"制造两个连五点的机会",6,.40f,false);
                }
                finally { cells[move]=0; }
            }
            return default;
        }

        // Only points sharing a five-cell segment with this move can become wins.
        private int NewWinningPoints(int move,int color)
        {
            cells[move]=(byte)color;
            try
            {
                int count=0;
                for(int axis=0;axis<4;axis++)
                    for(int step=-4;step<=4;step++)
                    {
                        int x=move%Side+step*Dx[axis],y=move/Side+step*Dy[axis];
                        if((uint)x>=Side || (uint)y>=Side) continue;
                        int cell=x+y*Side;
                        if(cells[cell]==0 && Score(cell,color)==Win && ++count>=2) return 2;
                    }
                return count;
            }
            finally { cells[move]=0; }
        }
    }
}
