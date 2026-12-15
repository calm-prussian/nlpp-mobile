using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusGomoku
    {
        private Review liveReview;
        private LovePlusGomokuBrain student;

        // Compare moves in the same position. These are local tactical checks,
        // not a full search or a promise that a quiet alternative wins.
        private readonly struct Example
        {
            public readonly int Point, Rank, Skill;
            public readonly string Idea;
            public readonly Features Pattern;
            public Example(int point,int rank,int skill,string idea,Features pattern)
            { Point=point; Rank=rank; Skill=skill; Idea=idea; Pattern=pattern; }
        }

        private Example Examine(int cell)
        {
            var own=Inspect(cell,2);
            var other=Inspect(cell,1);
            var pattern=new Features {
                attack=(float)Math.Log(1+own.score)/10f,
                guard=(float)Math.Log(1+other.score)/10f,
                fork=own.threats>=2 || other.threats>=2?1:0,
                flags=(ulong)own.shape | ((ulong)other.shape<<11)
            };
            Example Move(int rank,int skill,string idea)=>new Example(cell,rank,skill,idea,pattern);
            if(own.score==Win) return Move(10,0,"直接连五");
            if(other.score==Win) return Move(9,1,"堵住你的五连");
            if(own.score>=5500 && NewWinningPoints(cell,2)>=2) return Move(8,3,"同时留下两个赢点");
            if(own.score>=5500) return Move(7,5,"造四逼你防守");
            if(other.score>=5500 && NewWinningPoints(cell,1)>=2) return Move(6,6,"阻止你留下两个赢点");
            if(own.threats>=2) return Move(5,3,"制造双重威胁");
            if(other.threats>=2) return Move(4,6,"抢占你的双重威胁点");
            if((own.shape&Shape.OpenThree)!=0) return Move(3,2,"形成活三");
            if((other.shape&Shape.OpenThree)!=0) return Move(2,1,"阻止你形成活三");
            if((own.shape&Shape.OpenTwo)!=0) return Move(1,4,"连成两头通的两子");
            return Move(0,0,"布局");
        }

        private static void Reinforce(LovePlusGomokuBrain brain,Example preferred,Example original,bool guided)
        {
            var w=brain.weights;
            float step=(brain.rate==0?.008f:brain.rate==1?.024f:.05f)*(guided?1f:.5f);
            preferred.Pattern.Add(w,step);
            if(preferred.Point!=original.Point) original.Pattern.Add(w,-step);
            for(int i=0;i<w.Length;i++) w[i]=Math.Max(-1f,Math.Min(1f,w[i]));
        }

        private static readonly string[] LessonSkills={"进攻","防守","活三","双威胁","开局","连四","组合防守"};

        internal void Study(Review report,LovePlusGomokuBrain brain,bool assisted,bool resigned)
        {
            if(!brain.natural) {report.Lesson="经典模式不积累经验，切到成长模式后可以教她。";return;}
            if(assisted || resigned) {report.Lesson=assisted?"辅助局不额外学习。":"认输局不额外复盘学习。";return;}
            if(liveReview!=null || !settled || Result==0 || Count<2) return;
            liveReview=report;
            student=brain;
            report.CanTeach=true;
            int ply=report.KeyPly>0?report.KeyPly:Count;
            ply-=ply%2;
            report.TeachingPly=Result==2?ply-2:ply;
            // A black fork is already too late to stop. Study the preceding white
            // decision; if it also had no defense, don't penalize a forced loss.
            var position=PositionThrough(ply-1);
            var played=position.Examine(moves[ply-1]);
            var best=played;
            int danger=0;
            for(int i=0;i<225;i++)
            {
                if(position.cells[i]!=0) continue;
                var option=position.Examine(i);
                if(option.Rank>best.Rank) best=option;
                if(position.Score(i,1)==Win) danger++;
            }
            if((danger>1 && best.Rank<10) || best.Rank<2)
            {
                report.Lesson="第 "+ply+" 手没找到明确的攻防要点，只保留常规学习。";
                return;
            }
            Reinforce(brain,best,played,false);
            int skill=best.Skill;
            string gain="";
            if(brain.experience[skill]<int.MaxValue && brain.lastGain[skill]<int.MaxValue)
            {
                brain.experience[skill]++;
                brain.lastGain[skill]++;
                gain=" · "+LessonSkills[skill]+" +1";
            }
            string line=best.Point==played.Point
                ?"这手能"+best.Idea+"，我记住啦。"
                :"下在"+DecisionCell(best.Point)+"可以"+best.Idea+"。";
            report.Lesson=$"第 {ply} 手{gain}\n"+line;
        }

        public bool Teach(Review report,int ply,int cell,out string feedback)
        {
            feedback="这局现在不能再教了。";
            if(report==null || report!=liveReview || !report.CanTeach || !student.natural) return false;
            if(ply<2 || ply>Count || ply%2!=0 || (uint)cell>=225)
            {feedback="请选择白棋回合的空位。";return false;}
            var position=PositionThrough(ply-1);
            if(position.cells[cell]!=0) {feedback="这里已经有棋子啦。";return false;}
            int actual=moves[ply-1];
            if(actual==cell) {feedback="这就是我当时下的位置，换一个试试？";return false;}
            var proposed=position.Examine(cell);
            var played=position.Examine(actual);
            if(proposed.Rank!=10)
            {
                if(position.WinningSquares(2).Length>0) {feedback="我有一步能赢，先找找看？";return false;}
                var danger=position.WinningSquares(1);
                if(danger.Length>=2) {feedback="这一手已挡不住了，往前看看吧。";return false;}
                if(danger.Length==1 && danger[0]!=cell) {feedback="这样你下一手就能连五啦。";return false;}
            }
            if(proposed.Rank<=played.Rank || (proposed.Rank==1 && ply>8))
            {
                feedback="还看不出这手更有利。可以换个位置或回合。";
                return false;
            }
            Reinforce(student,proposed,played,true);
            report.CanTeach=false;
            report.Guidance=$"第 {ply} 手 · {DecisionCell(cell)}\n原来这里能{proposed.Idea}！下次我会多留意。";
            feedback=report.Guidance;
            return true;
        }
    }
}
