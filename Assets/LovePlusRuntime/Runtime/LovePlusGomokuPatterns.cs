using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusGomoku
    {
        // One bit per learned feature after the original four continuous values.
        // Keep positions stable across saves. No per-square heap allocations.
        [Flags]
        private enum Shape : ushort
        {
            HalfTwo=1, OpenTwo=2, HalfThree=4, OpenThree=8,
            HalfFour=16, OpenFour=32, BrokenThree=64, BrokenFour=128,
            TwoThrees=256, FourThree=512, TwoFours=1024
        }

        private struct Pattern
        {
            public int score, threats;
            public Shape shape;
        }

        // Score the empty point as if occupied. Inspect the first gap on each
        // side too, but only count a broken line that can still fit five.
        private Pattern Inspect(int i,int color)
        {
            var p=new Pattern();
            int threes=0, fours=0;
            for(int axis=0;axis<4;axis++)
            {
                int length=1,open=0,extension=0,closedExtension=0;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    int dx=sign*Dx[axis],dy=sign*Dy[axis];
                    int x=i%Side+dx,y=i/Side+dy;
                    while((uint)x<Side && (uint)y<Side && cells[y*Side+x]==color)
                    {
                        length++; x+=dx; y+=dy;
                    }
                    if((uint)x>=Side || (uint)y>=Side || cells[y*Side+x]!=0) continue;
                    open++;
                    x+=dx; y+=dy;
                    int beyond=0;
                    while((uint)x<Side && (uint)y<Side && cells[y*Side+x]==color)
                    {
                        beyond++; x+=dx; y+=dy;
                    }
                    if((uint)x<Side && (uint)y<Side && cells[y*Side+x]==0)
                        extension=Math.Max(extension,beyond);
                    else closedExtension=Math.Max(closedExtension,beyond);
                }
                if(length+closedExtension>=4 || open==2) extension=Math.Max(extension,closedExtension);
                if(length>=5) return new Pattern {score=Win};
                if(open==0) continue;
                int value=open;
                bool four=length==4,three=length==3 && open==2;
                if(length==2) {p.shape|=open==2?Shape.OpenTwo:Shape.HalfTwo; value=open==2?130:35;}
                if(length==3) {p.shape|=three?Shape.OpenThree:Shape.HalfThree; value=three?2400:220;}
                if(four) {p.shape|=open==2?Shape.OpenFour:Shape.HalfFour; value=open==2?30000:5500;}
                if(extension>0 && length<4)
                {
                    if(length+extension>=4)
                    {
                        p.shape|=Shape.BrokenFour;
                        four=true; value=5500;
                    }
                    else if(length+extension==3)
                    {
                        p.shape|=Shape.BrokenThree;
                        value=Math.Max(value,open==2?1500:220);
                    }
                }
                if(four) fours++;
                else if(three) threes++;
                p.score+=value;
            }
            if(threes>=2) p.shape|=Shape.TwoThrees;
            if(fours>0 && threes>0) p.shape|=Shape.FourThree;
            if(fours>=2) p.shape|=Shape.TwoFours;
            p.threats=threes+fours;
            return p;
        }

        private static int Distance(int i,int j) =>
            Math.Max(Math.Abs(i%Side-j%Side),Math.Abs(i/Side-j/Side));

        private static bool Aligned(int i,int j) =>
            i%Side==j%Side || i/Side==j/Side || Math.Abs(i%Side-j%Side)==Math.Abs(i/Side-j/Side);

        private enum Plan { Balanced, Attack, Defend }

        private Plan Intent(int style,float judgement)
        {
            if(Count<5) return Plan.Balanced;
            // Only use the two moves already played, not unseen candidate threats.
            int own=Score(moves[Count-2],2),other=Score(Last,1);
            float bias=style==1?.32f:style==0?-.32f:0;
            if(own>=2400 && other>=5500 && judgement<.5f && style!=0) return Plan.Attack;
            float urgency=(float)Math.Log((1f+own)/(1f+other))*(.55f+.45f*judgement)+bias;
            if(own>=220 && urgency>.45f) return Plan.Attack;
            if(other>=220 && urgency<-.45f) return Plan.Defend;
            return Plan.Balanced;
        }

        private ulong Context(int i,int attack,int defense,Plan plan,bool near,bool recent)
        {
            int edge=Math.Min(Math.Min(i%Side,Side-1-i%Side),Math.Min(i/Side,Side-1-i/Side));
            ulong mask=0;
            // Bits 22..27: space and local attention.
            if(edge==0) mask|=1UL<<22;
            if(edge==1) mask|=1UL<<23;
            if(Count>=2 && Distance(i,moves[Count-2])<=1) mask|=1UL<<24;
            if(near) mask|=1UL<<25;
            if(near && Aligned(i,Last)) mask|=1UL<<26;
            if(recent) mask|=1UL<<27;
            // Bits 28..35: opening, competing purposes and attack/defense choices.
            if(Count<=7 && edge>=4) mask|=1UL<<28;
            if(attack>=130 && defense>=130) mask|=1UL<<29;
            if(attack>=220 && defense<130) mask|=1UL<<30;
            if(defense>=220 && attack<130) mask|=1UL<<31;
            if(plan==Plan.Attack && attack>=130) mask|=1UL<<32;
            if(plan==Plan.Attack && defense>=220) mask|=1UL<<33;
            if(plan==Plan.Defend && defense>=130) mask|=1UL<<34;
            if(plan==Plan.Defend && attack>=220) mask|=1UL<<35;
            return mask;
        }
    }
}
