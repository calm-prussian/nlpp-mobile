using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusGomoku
    {
        // Store a short observation even when recording every position is off.
        internal string MemoryMoment()
        {
            var scan=new LovePlusGomoku();
            string moment="";
            int best=0;
            foreach(int move in moves)
            {
                int side=scan.Turn;
                int score=scan.Score(move,side,out int threats);
                int priority=threats>=2 ? 3 : scan.Score(move,3-side)==Win ? 2 : score>=5500 ? 1 : 0;
                if(score!=Win && priority>best)
                {
                    string action=priority==3?"制造双重威胁":priority==2?"挡住了五连":"形成四子威胁";
                    moment=$"第 {scan.Count+1} 手，{(side==1?"黑棋":"白棋")}{action}。";
                    best=priority;
                }
                scan.Play(move);
            }
            return moment;
        }
    }

    public sealed partial class LovePlusGameJournal
    {
        public sealed class Entry
        {
            internal int SummaryIndex=-1, SheetIndex=-1;
            internal string SummaryRaw, SheetRaw;
            public string Time="", Outcome="", Details="", Moment="", Interaction="", Moves;
            public bool Legacy;
            public bool HasSheet => SheetIndex>=0;
            public bool HasSummary => SummaryIndex>=0;

            public bool Open(out LovePlusGomokuReplay replay)
            {
                if(!LovePlusGomokuReplay.TryOpen(Moves,out replay)) return false;
                int expected=Outcome.StartsWith("胜")?1:Outcome.StartsWith("负")?2:Outcome.StartsWith("和")?3:
                    Outcome.StartsWith("认输")?0:-1;
                if(replay.Result==expected && replay.Count>0) return true;
                replay=null;
                return false;
            }
        }

        // An old timestamp has minute precision. Even a single matching pair
        // may have been written by separate matches with different settings.
        public List<Entry> History()
        {
            var list=new List<Entry>();
            var ids=new Dictionary<string,Entry>();
            var seen=new HashSet<string>();
            for(int i=0;i<recent.Count;i++)
            {
                var raw=recent[i];
                var fields=(raw??"").Split('|');
                var entry=new Entry { SummaryRaw=raw, SummaryIndex=i };
                const string separator="  五子棋 · ";
                int pos=fields[0].IndexOf(separator,StringComparison.Ordinal);
                if(pos<0) {entry.Details=fields[0];entry.Outcome="旧记录";}
                else
                {
                    entry.Time=fields[0].Substring(0,pos);
                    var text=fields[0].Substring(pos+separator.Length);
                    int end=text.IndexOf("  ",StringComparison.Ordinal);
                    entry.Outcome=end<0?text:text.Substring(0,end);
                    if(end>=0) entry.Details=text.Substring(end+2);
                }
                entry.Legacy=fields.Length<2 || !Guid.TryParseExact(fields[1],"N",out _);
                if(!entry.Legacy)
                {
                    string id=fields[1];
                    ids[id]=ids.ContainsKey(id)?null:entry;
                    if(fields.Length>2) entry.Moment=fields[2];
                    if(fields.Length>3) entry.Interaction=fields[3];
                }
                list.Add(entry);
            }
            for(int i=scoresheets.Count-1;i>=0;i--)
            {
                var raw=scoresheets[i];
                var fields=(raw??"").Split('|');
                bool legacy=fields.Length!=4 || !Guid.TryParseExact(fields[3],"N",out _);
                string stamp=fields[0], outcome=fields.Length>1?fields[1]:"未知";
                Entry entry;
                if(legacy || !seen.Add(fields[3]) || !ids.TryGetValue(fields[3],out entry) ||
                    entry==null || entry.Time!=stamp || entry.Outcome!=outcome)
                {
                    entry=new Entry {Time=stamp,Outcome=outcome,Legacy=legacy};
                    list.Add(entry);
                }
                entry.SheetIndex=i;
                entry.SheetRaw=raw;
                entry.Moves=fields.Length>=3?fields[2]:null;
            }
            // Stable for several matches played during the same minute.
            return list.OrderByDescending(
                e=>e.Time.Length>=16?e.Time.Substring(0,16):e.Time,StringComparer.Ordinal).ToList();
        }

        public bool RemoveEntry(Entry entry)
        {
            if(entry==null || (!entry.HasSummary && !entry.HasSheet)) return false;
            if(entry.HasSummary && (entry.SummaryIndex>=recent.Count || recent[entry.SummaryIndex]!=entry.SummaryRaw)) return false;
            if(entry.HasSheet && (entry.SheetIndex>=scoresheets.Count || scoresheets[entry.SheetIndex]!=entry.SheetRaw)) return false;
            if(entry.HasSummary) recent.RemoveAt(entry.SummaryIndex);
            if(entry.HasSheet) scoresheets.RemoveAt(entry.SheetIndex);
            return true;
        }
    }
}
