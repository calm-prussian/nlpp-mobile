using System;
using System.Collections.Generic;
using System.Linq;
namespace LovePlus.Scenario
{
    /// <summary>ScriptProcess+178 and persistent Player+3c NameCodeRecord.</summary>
    public sealed partial class LovePlusLoverPlayerNameSession
    {
        public sealed class Entry
        {
            public readonly int Kind,Code;
            public Entry(int kind,int code){Kind=kind;Code=code;}
        }
        /// <summary>Actual Process owners. A proved absent Relationship supplies
        /// level0 and a no-op reset; missing observations must remain errors.</summary>
        public sealed class Inputs
        {
            public Func<uint,int> ReadFriendshipLevel;
            public Action<uint> ResetDailyRelationship;
            public Func<int,bool> ReadNicknameQualification;
            public Func<uint,uint> Random;
            public Action<uint,uint> WriteBitFlag;
            public Func<string,uint,IReadOnlyList<int>> FindCallingReadings;
        }
        private const uint Known=0x4c510180, Codes=Known+1, KindKey=Known+6;
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusPlayerProfile profile;
        private readonly LovePlusFriendMailTextCatalog text;
        private readonly Action<int,string> setText;
        private readonly Func<int,bool> qualification;
        private Inputs inputs;
        private Entry[] entries;
        private uint selectedGirl = uint.MaxValue;
        public bool IsCreated=>entries!=null;
        public IReadOnlyList<Entry> Candidates=>entries==null?throw new InvalidOperationException("Player-name owner is not created."):Array.AsReadOnly(entries);
        public LovePlusLoverPlayerNameSession(ScenarioGameState state,LovePlusLoverModeState lover,LovePlusPlayerProfile profile,
            LovePlusFriendMailTextCatalog text,Action<int,string> setText=null,Func<int,bool> qualification=null,Inputs inputs=null)
        {this.state=state??throw new ArgumentNullException(nameof(state));this.lover=lover??throw new ArgumentNullException(nameof(lover));this.profile=profile??throw new ArgumentNullException(nameof(profile));this.text=text;this.setText=setText;this.qualification=qualification;this.inputs=inputs;}
        public void RebindInputs(Inputs value)
        {
            if(IsCreated&&!ReferenceEquals(inputs,value))
                throw new InvalidOperationException("A live PlayerName child cannot replace its actual Process inputs.");
            inputs=value;
        }
        //3e5720 constructor followed by1e29a8's two reading-code setters.
        public static void InitializeNewPlayer(ScenarioGameState state,LovePlusPlayerProfile profile)
        {
            if(state.ReadNativeValue(Known)!=0)throw new InvalidOperationException("Player calling-name owner already exists.");
            InitializeNativeConstructor(state);
            if(profile.FamilyNameReadingCode>=0)state.WriteNativeValue(Codes,NormalizeCode(profile.FamilyNameReadingCode));
            if(profile.GivenNameReadingCode>=0)state.WriteNativeValue(Codes+1,NormalizeCode(profile.GivenNameReadingCode));

        }
        public static void InitializeNativeConstructor(ScenarioGameState state)
        {
            if(state.ReadNativeValue(Known)!=0)throw new InvalidOperationException("Player calling-name owner already exists.");
            for(uint i=0;i<5;i++)state.WriteNativeValue(Codes+i,0);
            state.WriteNativeValue(KindKey,0);state.WriteNativeValue(Known,1);
            InitializeDailyConstructor(state);
            InitializeCustomConstructor(state);
        }
        private static uint NormalizeCode(int code)
        {
            code=unchecked((ushort)code);
            if(!(code<0x1444||code>=30000&&code<30136||code>=40000&&code<40150||code>=50000&&code<50154))code=0x3c0;
            return (uint)(code==0x93e?0x19e:code==0xb37?0x22c:code==0xb4b?0x53f:code);
        }
        private int Kind
        {
            get
            {
                if (!TryReadCurrent(state, out var kind, out _))
                    throw new InvalidOperationException("Original Player NameCodeRecord is unavailable.");
                return kind;
            }
        }
        public static bool TryReadPronunciation(ScenarioGameState state, int kind, out ushort code)
        {
            code = 0;
            if (state == null || kind < 0 || kind > 4 || state.ReadNativeValue(Known) != 1 ||
                !state.TryReadNativeValue(Codes + (uint)kind, out var value)) return false;
            code = unchecked((ushort)value);
            return true;
        }
        internal static void SetNativeCurrentKind(ScenarioGameState state, uint kind)
        {
            if (kind > 4 || state == null || !state.TryReadNativeValue(Known, out var known) || known != 1)
                throw new NotSupportedException("Original NameCode write owner is unknown.");
            state.WriteNativeValue(KindKey, kind);
        }
        public static bool TryReadCurrent(ScenarioGameState state,out int kind,out int code)
        {
            kind=code=0;
            if (state.ReadNativeValue(Known)!=1 || state.ReadNativeValue(DailyKnownKey)!=1 ||
                !state.TryReadNativeValue(DailyValuesKey+4,out var forced))return false;
            if(forced>255)throw new FormatException("Invalid original name override byte.");
            //729050 reads only+38 and, when it is zero,+20. Unrelated
            //cooldown bytes must not block a known current-name query.
            if (forced == 0)
            {
                if (!state.TryReadNativeValue(KindKey, out var value)) return false;
                kind = unchecked((int)value);
            }
            if(kind<0||kind>4)throw new FormatException("Invalid calling-name kind.");
            if (!state.TryReadNativeValue(Codes + (uint)kind, out var pronunciation)) { kind=0; return false; }
            code = unchecked((int)pronunciation); return true;
        }
        public void Create(uint girl,byte mode)
        {
            if(girl>2)throw new NotSupportedException("Original player-name heroine resource index is outside the recovered table.");
            if(inputs?.ResetDailyRelationship==null&&MatchesNativeLover(girl)&&lover.DailyRelationship==null)
                throw new InvalidOperationException("Original Lover calling-name timer bounds are unavailable.");
            if(!TryReadDailyNameOwner(state,out var dailyName))throw new InvalidOperationException("Original Player calling-name timer is unavailable.");
            var kind=Kind;var codes=Enumerable.Range(0,5).Select(i=>
                state.TryReadNativeValue(Codes+(uint)i,out var code) ? unchecked((int)code) :
                    throw new InvalidOperationException("Original calling-name pronunciation is unavailable.")).ToArray();
            var reading=inputs?.FindCallingReadings==null?LovePlusNativeProfileReadingCatalog.LoadFromResources():null;
            var family=inputs?.FindCallingReadings!=null?inputs.FindCallingReadings(profile.FamilyNameReading,girl):reading.FindCalling(profile.FamilyNameReading,(int)girl);
            var given=inputs?.FindCallingReadings!=null?inputs.FindCallingReadings(profile.GivenNameReading,girl):reading.FindCalling(profile.GivenNameReading,(int)girl);
            //3a6628 constructs the first entry only once.3a6160 resets the
            //count to1 but retains that entry; unknown modes retain the list.
            TryReadLegacyVoiceOverride(state, out var custom28, out var custom2c);
            var specialOverride = LovePlusNativeNameVoice.ResolveLegacyOverrideForGirl(custom28, girl);
            if(mode<=2)
                entries=BuildCandidates(mode,kind,codes,MergeReadings(family,given,codes[kind]),
                    mode==0?ReadFriendshipLevel(girl):0,Qualified,inputs?.Random??state.NextRandom,
                    entries==null?null:entries[0], specialOverride, custom2c != 0);
            else if(entries==null)entries=new[]{new Entry(5,-1)};
            selectedGirl=girl;
            if(inputs?.WriteBitFlag!=null)
            {inputs.WriteBitFlag(0x04000003,0);inputs.WriteBitFlag(0x04000004,0);}
            else {state.WriteBitFlag(0x04000003,0);state.WriteBitFlag(0x04000004,0);}
            if(inputs?.ResetDailyRelationship!=null)inputs.ResetDailyRelationship(girl);
            else if(MatchesNativeLover(girl))lover.DailyRelationship.ResetCounters(); //334 ->26c124, preserves +440.
            if(dailyName[4]!=0)TryResetDailyNameOwner(state); //3f32d0 ->3e53d0.
            if(mode<2)SetSlot(5,entries[0]);
        }
        private bool MatchesNativeLover(uint girl)
        {
            if(lover.NativeMode!=2&&lover.NativeMode!=3)return false;
            if(!lover.HasNativeRecord)throw new InvalidOperationException("Original Lover calling-name record is unavailable.");
            return girl<=2&&lover.GirlId==(int)girl;
        }
        private int ReadFriendshipLevel(uint girl)
        {
            if(inputs?.ReadFriendshipLevel!=null)return inputs.ReadFriendshipLevel(girl);
            if(!MatchesNativeLover(girl))return 0;
            if(!lover.Friendship.HasValue)throw new InvalidOperationException("Original Lover friendship is unavailable.");
            return LovePlusLoverFeelingTick.FriendshipLevel(unchecked((uint)lover.Friendship.Value));
        }
        public static int[] MergeReadings(IReadOnlyList<int> family,IReadOnlyList<int> given,int current)
        {
            var result=new List<int>();
            for(var i=0;i<Math.Max(family.Count,given.Count)&&result.Count<128;i++)
                foreach(var source in new[]{given,family})
                    if(i<source.Count&&source[i]>=0&&source[i]!=current&&!result.Contains(source[i]))result.Add(source[i]);
            return result.ToArray();
        }
        public static Entry[] BuildCandidates(byte mode,int kind,int[] codes,IReadOnlyList<int> readings,int friendshipLevel,Func<int,bool> qualified,Func<uint,uint> random,Entry previousFirst=null,int legacyOverrideCode=-1,bool legacyOverrideActive=false)
        {
            var result=new List<Entry>{previousFirst??new Entry(5,-1)};var current=codes[kind];
            // Original 003a55fc: when Player+3c custom_2c != 0 and custom_28 resolves for this heroine,
            // it takes priority as the proposed slot[0] entry (Kind = 4).
            if(legacyOverrideActive&&legacyOverrideCode>0&&legacyOverrideCode<0xc3ea&&legacyOverrideCode!=current&&(mode==0||mode==1))
            {
                result[0]=new Entry(4,legacyOverrideCode);
            }
            else if(mode==0)
            {
                var first=friendshipLevel>1?readings.FirstOrDefault(x=>x!=current):-1;
                if(friendshipLevel>1&&readings.Any(x=>x!=current))result[0]=new Entry(2,first);
                else if(result[0].Code<0)result[0]=new Entry(kind==1?0:1,codes[kind==1?0:1]);
            }
            else if(mode==1)
            {
                var index=0;
                if(kind==3&&current==LovePlusCallingNameTables.CommonCodes[0])
                    do{index=1+(int)random(23);}while(!qualified(index)||LovePlusCallingNameTables.CommonCodes[index]==current);
                result[0]=new Entry(3,LovePlusCallingNameTables.CommonCodes[index]);
            }
            else if(mode!=2)return result.ToArray();
            if(mode!=0&&mode!=1&&mode!=2)return result.ToArray();
            // Original 003a6160: appends Kind=4 legacy special nickname before family/given alternatives.
            if(legacyOverrideCode>=0&&legacyOverrideCode<0xc3ea&&kind!=4&&current!=legacyOverrideCode&&!result.Any(x=>x.Code==legacyOverrideCode))
                result.Add(new Entry(4,legacyOverrideCode));
            //3a6160 writes type3 for the family-code alternative (ARM STR #3).
            if(kind!=0&&!result.Any(x=>x.Kind==0))result.Add(new Entry(3,codes[0]));
            if(kind!=1&&!result.Any(x=>x.Kind==1))result.Add(new Entry(1,codes[1]));
            if(mode!=1)
            {
                var pool=readings.ToList();var limit=mode==0?12:24;
                if(pool.Count>limit)
                    for(var i=0;i<10;i++){var start=limit/3;var a=start+(int)random((uint)(pool.Count-start));var b=start+(int)random((uint)(pool.Count-start));var value=pool[a];pool[a]=pool[b];pool[b]=value;}
                var count=0;foreach(var code in pool)
                    if(code!=current&&!result.Any(x=>x.Code==code)){result.Add(new Entry(2,code));if(++count>=limit||result.Count>=92)break;}
            }
            if(mode!=0)
            {
                var pool=LovePlusCallingNameTables.CommonCodes.Where(x=>x!=current&&!result.Any(e=>e.Code==x)).ToList();
                for(var i=0;i<10;i++){var a=(int)random((uint)pool.Count);var b=(int)random((uint)pool.Count);var value=pool[a];pool[a]=pool[b];pool[b]=value;}
                foreach(var code in pool.Take(mode==1?12:24)){result.Add(new Entry(3,code));if(result.Count>=92)break;}
            }
            return result.ToArray();
        }
        private string Format(Entry entry)=>text.ResolvePlayerCallingName(profile.FamilyName,profile.GivenName,profile.FamilyNameReading,profile.GivenNameReading,unchecked((int)selectedGirl),entry.Kind,entry.Code);
        public string Label(int oneBased)
        {if(oneBased<1||oneBased>Candidates.Count)throw new ArgumentOutOfRangeException(nameof(oneBased));return oneBased==1?text.Resolve(0x20b,4):Format(entries[oneBased-1]);}
        private Entry At(int oneBased)=>entries[oneBased<1||oneBased>entries.Length?0:oneBased-1];
        private void SetSlot(int slot,Entry entry){if(text!=null)setText?.Invoke(slot,Format(entry));}
        public void Select(int oneBased)
        {if(!IsCreated)return;var entry=At(oneBased);if(oneBased!=1)entries[0]=entry;SetSlot(5,entry);}
        public bool Commit(int oneBased)
        {
            if(!IsCreated)return false;var entry=At(oneBased);var level=ReadFriendshipLevel(selectedGirl);
            if(entry.Kind==2&&level<2)return false;
            if(entry.Kind==3&&(level<3||!Qualified(Array.IndexOf(LovePlusCallingNameTables.CommonCodes,entry.Code))))return false;
            if(entry.Kind>1&&entry.Kind<5)state.WriteNativeValue(Codes+(uint)entry.Kind,NormalizeCode(entry.Code));
            if(entry.Kind<5)state.WriteNativeValue(KindKey,(uint)entry.Kind);
            SetSlot(4,entry);return true;
        }
        //337 ->3f3d58 applies the proposed first candidate without336's acceptance gate.
        public void CommitProposed()
        {
            if(entries==null)return; //Original process+178 null guard.
            var entry=entries[0];
            if(entry.Kind>1&&entry.Kind<5)state.WriteNativeValue(Codes+(uint)entry.Kind,NormalizeCode(entry.Code));
            if(entry.Kind<5)state.WriteNativeValue(KindKey,(uint)entry.Kind);
            SetSlot(4,entry);
        }
        private bool Qualified(int index)
        {
            if(inputs?.ReadNicknameQualification!=null)return inputs.ReadNicknameQualification(index);
            return EvaluateQualificationDefault(index);
        }
        public bool EvaluateQualificationDefault(int index)
        {
            if(qualification!=null)return qualification(index);
            switch(index)
            {
                case 2:return LovePlusFriendSpotCounts.Read(state,2,10202)>1;
                case 6:return LovePlusFriendSpotCounts.Read(state,0,10603)>49;
                case 7:return LovePlusFriendSpotCounts.Read(state,0,10603)>29;
                case 8:return state.ReadBitFlag(0x04000022)!=0;
                case 10:return LovePlusFriendSpotCounts.Read(state,2,10204)>19;
                case 15:return LovePlusFriendSpotCounts.Read(state,2,206)>19;
                case 16:return LovePlusFriendSpotCounts.Read(state,2,307)>9;
                case 17:return LovePlusFriendSpotCounts.Read(state,2,10201)>19;
                case 18:return EvaluateCounterQualification(index, unchecked((uint)(lover.Wallet??throw new InvalidOperationException("Original Wallet owner is unavailable.")).balance));
                case 14:if(new LovePlusLoverSpecialItemState(state).TryOwns(6,out var acquired))return acquired;throw new InvalidOperationException("Original special-item acquired bank is unavailable.");
                case 20:
                    var special=new LovePlusLoverSpecialItemState(state);var count=0;
                    for(uint i=1;i<167;i++){if(!special.TryOwns(i,out var own))throw new InvalidOperationException("Original special-item bank is unavailable.");if(own)count++;}return count>49;
                case 21:return LovePlusFriendSpotCounts.Read(state,0,11101)>29;
                case 22:return LovePlusFriendSpotCounts.Read(state,0,11103)>29;
                case 23:return LovePlusFriendSpotCounts.Read(state,0,11102)>29;
                case 3:case 5:case 9:case 11:
                    if(!LovePlusCallingNameKissCounters.TryRead(state,out var area,out var situation))throw new InvalidOperationException("Original Player+30 kiss location counters are unavailable.");
                    return EvaluateCounterQualification(index,index==5?situation:area);
                case 19:
                    if(new LovePlusPlayerEventCounterState(state).TryRead(out var events))return EvaluateCounterQualification(index,unchecked((uint)events));
                    throw new InvalidOperationException("Original Player event-counter owner is unavailable.");
                case 4:case 12:
                    if(new LovePlusLoverStatisticsState(state).TryReadCallingNameCount(out var conversations))return EvaluateCounterQualification(index,conversations);
                    throw new InvalidOperationException("Original Conversation+3c nickname qualification is unavailable.");
                default:return true;
            }
        }
        public static bool EvaluateCounterQualification(int category, uint value)
        {
            switch(category)
            {
                case 3:return unchecked((ushort)value)>19;
                case 4:return value>9;
                case 5:return unchecked((ushort)value)>9;
                case 9:return unchecked((ushort)value)>29;
                case 11:return unchecked((ushort)value)>49;
                case 12:return value>29;
                case 18:return unchecked((int)value)>4999;
                case 19:return unchecked((int)value)>99;
                default:throw new ArgumentOutOfRangeException(nameof(category));
            }
        }
        public void Destroy(){entries=null;selectedGirl=uint.MaxValue;}
        public ScenarioCommandResult ExecuteCore(NativeCommandContext context,Func<LovePlusLoverPlayerNameSession,ScenarioCommandResult> show)
        {
            var argc=context.Arguments.Count;
            switch(context.Operation.function_id)
            {
                case 334:
                    if(argc>=2)Create(context.RequireLastArgument(),unchecked((byte)context.RequireArgument(argc-2)));
                    break;
                case 335:Select(argc==0?2:unchecked((int)context.RequireLastArgument()));break;
                case 336:return ScenarioCommandResult.Completed(Commit(argc==0?2:unchecked((int)context.RequireLastArgument()))?1u:0u);
                case 337:CommitProposed();break;
                case 973:
                    if(show==null)throw new NotSupportedException("Player-name conversation has no actual selection window.");
                    var result=show(IsCreated?this:null);
                    return result.IsSuspended?ScenarioCommandResult.Suspended(result.Ticket,(uint)argc,true):ScenarioCommandResult.Completed((uint)argc);
                case 974:Destroy();break;
                default:throw new ArgumentOutOfRangeException(nameof(context));
            }
            return ScenarioCommandResult.Completed((uint)argc);
        }
        public void Configure(NativeCommandRegistry commands,Func<LovePlusLoverPlayerNameSession,ScenarioCommandResult> show)
        {
            foreach(var native in new uint[]{334,335,336,337,973,974})
                commands.Register(native,c=>LovePlusCallingNameCommands.TryExecuteBound(c,out var result)?result:ExecuteCore(c,show),replace:true);
        }
    }
}
