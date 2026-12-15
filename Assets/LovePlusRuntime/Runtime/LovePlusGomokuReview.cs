using System;
using System.Globalization;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusGomoku
    {
        public sealed class Review
        {
            public int Attacks, Guards, Both;
            public string Moment="", Note="", Reply="";
            internal string Summary(int result) =>
                FormattableString.Invariant($"v1:{result}:{Attacks}:{Guards}:{Both}");
        }

        // Reconstruct the last decision from the final move list, never from
        // the live learner: undone moves and unplayed suggestions cannot leak in.
        public Review ReviewGame(bool resigned,int style)
        {
            var report=new Review();
            var scan=new LovePlusGomoku();
            int priority=0;
            string Line(string a,string b,string c,string neutral) =>
                style==0?a:style==1?b:style==2?c:neutral;
            for(int k=0;k<Count;k++)
            {
                int p=moves[k],side=scan.Turn;
                int attack=scan.Score(p,side,out int threats),defense=scan.Score(p,3-side);
                int rank=threats>=2?3:defense==Win?2:attack>=5500?1:0;
                if(attack!=Win && rank>priority)
                {
                    string action=rank==3?"制造双重威胁":rank==2?"挡住了五连":"形成四子威胁";
                    report.Moment=$"第 {k+1} 手，{(side==1?"黑棋":"白棋")}{action}。";
                    priority=rank;
                }
                // Ignore quiet moves, immediate wins and mandatory blocks
                // when measuring voluntary attacking vs defensive choices.
                if(side==2 && attack!=Win && defense!=Win)
                {
                    if(attack>=2400 && defense>=2400) report.Both++;
                    else if(attack>=2400) report.Attacks++;
                    else if(defense>=2400) report.Guards++;
                }
                if(!resigned && Result==1 && k==Count-2)
                {
                    int blackWins=0,whiteWin=-1;
                    for(int j=0;j<225;j++) if(scan[j]==0)
                    {
                        if(scan.Score(j,1)==Win) blackWins++;
                        if(whiteWin<0 && scan.Score(j,2)==Win) whiteWin=j;
                    }
                    string Cell(int n) => $"{n%Side+1}列{n/Side+1}行";
                    if(whiteWin>=0)
                    {
                        report.Note=$"第 {k+1} 手，白棋下在{Cell(whiteWin)}就能先连五。";
                        report.Reply=Line("原来我差一步就赢了呀。","啊！我明明能先赢的！","这一步真可惜呀。","错过了赢棋的机会。");
                    }
                    else if(blackWins>=2)
                    {
                        report.Note=$"轮到白棋下第 {k+1} 手时，你已有 {blackWins} 个连五点。只堵一处已经来不及了。";
                        report.Reply=Line("看来得再早一步防你呢。","两边都要堵，太狡猾了！","你给我出了道难题呢。","只堵一处还不够呢。");
                    }
                    else
                    {
                        report.Note=$"第 {k+1} 手，白棋下在{Cell(p)}。改下{Cell(Last)}，就能挡住你下一手的五连。";
                        report.Reply=attack>=2400
                            ? Line("我顾着进攻，漏防了呢。","光想着进攻了！","刚才该先挡一下呢。","进攻时漏防了。")
                            : Line("我该先挡住这里的。","啊，漏了这一手！","下次得留意那里呢。","这一步可以先防守。");
                    }
                }
                scan.Play(p);
            }
            if(resigned)
            {
                report.Note="你选择了认输，棋局在这里结束。";
                report.Reply=Line("休息一下再下吧。","下次再来啊！","今天就下到这里吧。","下次再来一局吧。");
            }
            else if(Result==2)
            {
                report.Note=$"第 {Count} 手，白棋下在{Last%Side+1}列{Last/Side+1}行，连成五子。";
                report.Reply=Line("连起来了！我赢了呢。","嘿嘿，五个！","这次让我赢了呀。","我连成五子了！");
            }
            else if(Result==3)
            {
                report.Note="棋盘已满，双方都没有连五。";
                report.Reply="棋盘都下满了呢。";
            }
            return report;
        }
    }

    public sealed partial class LovePlusGameJournal
    {
        public sealed class Form
        {
            public int Games, Attacks, Guards, Both;
            internal int Streak, Latest;
            public string Title => Games<3 || Attacks+Guards+Both<6 ? "还在观察" :
                Both*2>=Attacks+Guards ? "攻防兼顾" :
                Attacks*2>Guards*3 ? "主动进攻" :
                Guards*2>Attacks*3 ? "稳健防守" : "攻守均衡";
        }

        // The optional fifth field is ignored by older readers. Never create
        // a second history: removing a memory also removes its contribution.
        public Form RecentForm()
        {
            var f=new Form();
            if(!memories || recent==null) return f;
            bool streak=true;
            foreach(string row in recent)
            {
                if(f.Games>=20) break;
                var fields=(row??"").Split('|');
                if(fields.Length!=5 || !Guid.TryParseExact(fields[1],"N",out _))
                {streak=false;continue;}
                var parts=fields[4].Split(':');
                bool Number(int i,out int value) => int.TryParse(parts[i],NumberStyles.None,
                    CultureInfo.InvariantCulture,out value) && (uint)value<=112;
                if(parts.Length!=5 || parts[0]!="v1" || !Number(1,out int result) || result<1 || result>3 ||
                    !Number(2,out int attacks) || !Number(3,out int guards) || !Number(4,out int both) ||
                    attacks+guards+both>112) {streak=false;continue;}
                if(f.Games==0 && streak) f.Latest=result;
                if(streak && f.Latest==result) f.Streak++;
                else streak=false;
                f.Games++; f.Attacks+=attacks; f.Guards+=guards; f.Both+=both;
            }
            return f;
        }

        public string Welcome(int style)
        {
            var form=RecentForm();
            if(form.Streak>=2 && form.Latest==1)
                return style==1?"连输了，这次要赢！":style==2?"你连赢了，让我再试试？":"连输了，我想再试试。";
            if(form.Streak>=2 && form.Latest==2)
                return style==1?"我连赢啦，还来吗？":"我连赢了，再来一局？";
            if(form.Latest==3) return "上次和棋，今天分胜负？";
            if(form.Latest==1) return style==1?"上局输给你了，再来！":"上局你赢了，再来吗？";
            if(form.Latest==2) return "上局我赢了，这次呢？";
            return "今天也来一局吗？";
        }
    }
}
