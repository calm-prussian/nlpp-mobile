using System;

namespace LovePlus.Scenario
{
    /// <summary>487124 categories1/2/3/8,487214 bits9/10, and Mail+416d.
    /// Initialized only for genuinely new saves. It never repairs old unknown history.</summary>
    public sealed class LovePlusLoverDateArchiveHistory
    {
        private const uint Known=0x4c510000, Clocks=Known+16, Bits=Known+256, Mail=Known+272;
        private static readonly int[] Categories={1,2,3,8};
        private readonly ScenarioGameState state;
        public LovePlusLoverDateArchiveHistory(ScenarioGameState state)
        {this.state=state ?? throw new ArgumentNullException(nameof(state));}
        public bool IsAvailable=>state.ReadNativeValue(Known)==1;

        //486e40/486da0(-1): zero expanded clocks and zero bit history.
        //2791ec: fill Mail+416d..417b with ff, not zero-age sent messages.
        public void InitializeNewSave()
        {
            // Validate every independent owner before writing any part of this
            // constructor. A zero-valued residual is still saved evidence.
            for(uint i=0;i<3;i++)RequireAbsent(Known+i);
            for(uint i=0;i<180;i++)RequireAbsent(Clocks+i);
            for(uint i=0;i<2;i++)RequireAbsent(Bits+i);
            for(uint i=0;i<15;i++)RequireAbsent(Mail+i);
            new LovePlusLoverEventTotalDays(state).RequireCanInitializeNewSave();
            new LovePlusLoverKissOutcomeHistory(state).RequireCanInitializeNewHistory();
            for(uint i=0;i<180;i++)state.WriteNativeValue(Clocks+i,0);
            state.WriteNativeValue(Bits,0);state.WriteNativeValue(Bits+1,0);
            for(uint i=0;i<15;i++)state.WriteNativeValue(Mail+i,255);
            //3e66a8 explicitly initializes Player+30 owner ushort+26 to0.
            //This differs from kiss attempts+24 and elapsed contact days+34.
            state.WriteNativeValue(Known+1,1);state.WriteNativeValue(Known+2,0);
            new LovePlusLoverEventTotalDays(state).InitializeNewSave();
            new LovePlusLoverKissOutcomeHistory(state).InitializeNewHistory();
            state.WriteNativeValue(Known,1);
        }

        private void RequireAbsent(uint key)
        {
            if(state.TryReadNativeValue(key,out _))
                throw new InvalidOperationException("Archive history or residual fields already exist.");
        }

        public bool Append(int category,LovePlusLoverDateStageRules.Clock clock,bool deduplicateDay)
        {
            var bank=Array.IndexOf(Categories,category);
            if(bank<0)throw new ArgumentOutOfRangeException(nameof(category));
            if(!IsAvailable)return false;
            if(deduplicateDay)
            {
                var unknown=false;
                for(var i=0;i<15;i++)
                {
                    var key=Clocks+(uint)(bank*45+i*3);
                    if(!state.TryReadNativeValue(key,out var year) || !state.TryReadNativeValue(key+1,out var middle))
                    {unknown=true;continue;}
                    if(year==clock.year && (byte)middle==clock.month && (byte)(middle>>8)==clock.day)return false;
                }
                if(unknown)throw new NotSupportedException("The saved archive day deduplication history is incomplete.");
            }
            for(var i=14;i>0;i--)
                for(uint word=0;word<3;word++)
                    state.CopyNativeValue(Clocks+(uint)(bank*45+(i-1)*3)+word,Clocks+(uint)(bank*45+i*3)+word);
            Write(bank,0,clock);return true;
        }

        //3b07d4 after a live return; exactly one shift per completed Date.
        public bool RecordDateReturn(LovePlusLoverDateScriptState date)
        {
            if(date==null)throw new ArgumentNullException(nameof(date));
            if(!IsAvailable || date.IsReplay)return false;
            if(!state.TryReadNativeValue(Bits,out var first) || !state.TryReadNativeValue(Bits+1,out var second))
                throw new NotSupportedException("The saved date-return bit history is incomplete.");
            state.WriteNativeValue(Bits,(ushort)((first<<1)|(date.GetFlag(17)!=0?1u:0u)));
            state.WriteNativeValue(Bits+1,(ushort)((second<<1)|(date.GetFlag(18)!=0?1u:0u)));
            return true;
        }

        //288770→2780e0 records sending, never receiving or opening a letter.
        public bool RecordMailSent()
        {
            if(!IsAvailable)return false;
            for(uint i=14;i>0;i--)state.CopyNativeValue(Mail+i-1,Mail+i);
            state.WriteNativeValue(Mail,0);return true;
        }
        public bool AdvanceMailDays(uint days)
        {
            if(!IsAvailable)return false;
            for(uint i=0;i<15;i++)
            {
                if(!state.TryReadNativeValue(Mail+i,out var raw))continue;
                var age=unchecked((sbyte)raw);
                if(age>=0)state.WriteNativeValue(Mail+i,Math.Min(127u,unchecked((uint)age+days)));
            }
            return true;
        }

        public bool TryQualifications(DateTime executedAt,out byte[] result)
        {
            var items=new LovePlusLoverSpecialItemState(state);
            bool? acquired=items.TryOwns(22,out var owned) ? (bool?)owned : null;
            ushort? contact=state.ReadNativeValue(Known+1)==1 && state.TryReadNativeValue(Known+2,out var actual)
                ? (ushort?)actual : null;
            return TryQualifications(executedAt,acquired,contact,out result);
        }

        public void ObserveNativeContact26(ushort actual)
        {state.WriteNativeValue(Known+2,actual);state.WriteNativeValue(Known+1,1);}

        internal void RestoreImported(LovePlusLoverDateStageRules.Clock[][] categoryClocks,
            ushort bit9, ushort bit10, ReadOnlySpan<byte> mailSentAges)
        {
            if (categoryClocks != null && categoryClocks.Length == Categories.Length)
            {
                for (var bank = 0; bank < Categories.Length; bank++)
                {
                    var clocks = categoryClocks[bank];
                    for (var i = 0; i < 15; i++)
                        Write(bank, i, clocks != null && i < clocks.Length ? clocks[i] : default);
                }
            }
            state.WriteNativeValue(Bits, bit9);
            state.WriteNativeValue(Bits + 1, bit10);
            for (var i = 0; i < 15; i++)
                state.WriteNativeValue(Mail + (uint)i, i < mailSentAges.Length ? mailSentAges[i] : 255u);
            state.WriteNativeValue(Known, 1);
        }

        //3af418. enabled22 is the actual72e748 special-item owner result;
        //contactValue is Player->Conversation+26, needed only when bit3 is set.
        public bool TryQualifications(DateTime executedAt,bool? enabled22,ushort? contactValue,out byte[] result)
        {
            result=null;if(!IsAvailable || !enabled22.HasValue)return false;
            var values=new byte[10];
            var categories=new[]{3,8,2,1};
            for(var i=0;i<categories.Length;i++)
            {
                if(!TryCountRecent(categories[i],executedAt,i<2?30:10,10,out var count))return false;
                values[i]=(byte)(count>=10?1:0);
            }
            if(values[3]!=0)
            {if(!contactValue.HasValue)return false;values[9]=(byte)(contactValue.Value>100?1:0);}
            var flags=0;for(uint i=0;i<20;i++)if(state.ReadU8Flag(0x040007f9+i)==2)flags++;
            values[4]=(byte)(flags>14?1:0);values[5]=(byte)(enabled22.Value?1:0);
            if(!state.TryReadNativeValue(Bits,out var first) || !state.TryReadNativeValue(Bits+1,out var second))return false;
            values[6]=(byte)(PopCount((ushort)first)>=8?1:0);
            values[8]=(byte)(PopCount((ushort)second)>=8?1:0);
            var sent=0;
            for(uint i=0;i<15;i++)
            {if(!state.TryReadNativeValue(Mail+i,out var raw))return false;var age=unchecked((sbyte)raw);if(age<0 || age>7)break;sent++;}
            values[7]=(byte)(sent>=15?1:0);result=values;return true;
        }

        public int CountRecent(int category,DateTime now,int days)
        {
            if(!IsAvailable)throw new InvalidOperationException("History is unavailable.");
            if(!TryCountRecent(category,now,days,15,out var count))
                throw new NotSupportedException("The saved recent archive date history is incomplete.");
            return count;
        }
        private bool TryCountRecent(int category,DateTime now,int days,int limit,out int count)
        {
            var bank=Array.IndexOf(Categories,category);if(bank<0)throw new ArgumentOutOfRangeException(nameof(category));
            count=0;
            for(var i=0;i<limit;i++)
            {
                var key=Clocks+(uint)(bank*45+i*3);
                if(!state.TryReadNativeValue(key,out var year))return false;
                if(year<2000 || year>9999)break;
                if(!state.TryReadNativeValue(key+1,out var middle))return false;
                var month=(byte)middle;var date=(byte)(middle>>8);
                if(month<1 || month>12 || date<1 || date>DateTime.DaysInMonth((int)year,month))break;
                var day=new DateTime((int)year,month,date);
                if((now.Date-day).TotalDays>days)break;
                count++;
            }
            return true;
        }
        private static int PopCount(ushort mask)
        {var count=0;while(mask!=0){count+=mask&1;mask>>=1;}return count;}
        private void Write(int bank,int index,LovePlusLoverDateStageRules.Clock c)
        {
            var key=Clocks+(uint)(bank*45+index*3);state.WriteNativeValue(key,c.year);
            state.WriteNativeValue(key+1,(uint)c.month|((uint)c.day<<8)|((uint)c.weekday<<16)|((uint)c.hour<<24));
            state.WriteNativeValue(key+2,(uint)c.minute|((uint)c.second<<8)|((uint)c.millisecond<<16));
        }
    }
}
