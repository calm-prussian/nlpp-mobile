using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>ScriptProcess+174, original3f2920/3a6d88/3a6cdc. Names are
    /// original TRB indices; native choices remain one-based including cancel.</summary>
    public sealed class LovePlusLoverHerNameSession
    {
        private const uint NamesKnown = 0x4c510160, NamesBase = 0x4c510161;
        private static readonly byte[][] Bounds = { new byte[]{0,9,26,34,45},new byte[]{0,9,26,34,45},new byte[]{0,9,30,38,49} };
        private static readonly uint[][] SpecialFlags = {new uint[]{0x940000b3,0x940000b4},new uint[]{0x8b0000a5,0x8b0000a1},new uint[]{0x8b0000a2,0x8b0000a2}};
        /// <summary>Observed original owners, distinct from any private replay state.
        /// A null presence/reader is unknown; false is an observed native NULL.</summary>
        public sealed class Inputs
        {
            public bool? RelationshipPresent, PlayerPresent, BitPresent, U8Present, MapPresent;
            public Func<uint, int, byte?> ReadGlobalMapCount;
            public Func<int, short?> ReadAbilityAxis;
            public Func<uint, uint> NextRandom;
            public Func<uint, byte?> ReadU8Flag;
            public Func<uint, uint> ReadBitFlag;
            public Action<uint, uint> WriteBitFlag;
            public Action ClearPendingKiss;
            public Func<int?> ReadSelectedGirl;
            public Action Validate;
        }

        private Inputs input;
        private uint requestedGirl;
        public uint RequestedGirl => requestedGirl;
        public byte SelectedName => selected;
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusFriendMailTextCatalog text;
        private readonly Action<int,string> setText;
        private byte[] candidates;
        private byte selected;
        public bool IsCreated => candidates != null;
        public IReadOnlyList<byte> Candidates => candidates == null ? throw new InvalidOperationException("Her-name owner is not created.") : Array.AsReadOnly(candidates);
        public LovePlusLoverHerNameSession(ScenarioGameState state, LovePlusLoverModeState lover,
            LovePlusFriendMailTextCatalog text, Action<int,string> setText = null, Inputs inputs = null)
        { this.state=state??throw new ArgumentNullException(nameof(state));this.lover=lover??throw new ArgumentNullException(nameof(lover));this.text=text;this.setText=setText;input=inputs; }
        public void RebindInputs(Inputs inputs)
        {
            if (IsCreated && !ReferenceEquals(input, inputs))
                throw new InvalidOperationException("A live HerName child cannot replace its captured original owners.");
            inputs?.Validate?.Invoke(); input=inputs;
        }
        //26a8f4 initializes the three ordinary relationship records to name0.
        //A missing legacy record is never assigned this constructor value.
        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if(state.ReadNativeValue(NamesKnown)!=0)throw new InvalidOperationException("Original calling-name records already exist.");
            ResetFriendNamesForRetrospect(state);
        }
        public static void ResetFriendNamesForRetrospect(ScenarioGameState state)
        { state.WriteNativeValue(NamesKnown,1);for(uint i=0;i<3;i++)state.WriteNativeValue(NamesBase+i,0); }

        internal static void RestoreFriendName(ScenarioGameState state, int girl, byte name)
        {
            if (girl < 0 || girl > 2 || name >= Bounds[girl][4])
                throw new FormatException("Invalid original calling name.");
            state.WriteNativeValue(NamesBase + (uint)girl, name);
        }

        // 3ffde8 -> 268fa8 -> 26abd0: writes Friend-stage relationship+50 calling name when NamesKnown is initialized.
        internal static void TryWriteFriendEncounterName(ScenarioGameState state, int girl, byte name)
        {
            if (state == null || girl < 0 || girl > 2 || name >= Bounds[girl][4]) return;
            if (state.ReadNativeValue(NamesKnown) != 1) return;
            state.WriteNativeValue(NamesBase + (uint)girl, name);
        }
        internal static byte[] CaptureEffectiveNames(ScenarioGameState state, LovePlusLoverModeState lover)
        {
            var result = new byte[3];
            for (var girl = 0; girl < 3; girl++) result[girl] = ReadName(state, lover, girl);
            return result;
        }

        //43e050 writes effective records. The selected girl's underlying
        //ordinary record stays at its real269004 constructor name0.
        internal static void RestoreGalleryNames(ScenarioGameState state, LovePlusLoverModeState lover, byte[] names)
        {
            if (state == null || lover == null || !lover.IsActive || names?.Length != 3) throw new ArgumentException();
            var normalized = new byte[3];
            for (var girl = 0; girl < 3; girl++) normalized[girl] = names[girl] < Bounds[girl][4] ? names[girl] : (byte)0;
            for (var girl = 0; girl < 3; girl++) state.WriteNativeValue(NamesBase + (uint)girl, girl == lover.GirlId ? 0u : normalized[girl]);
            lover.SetCallingName(normalized[lover.GirlId]);
            state.WriteNativeValue(NamesKnown, 1);
        }

        public static bool TryReadName(ScenarioGameState state,LovePlusLoverModeState lover,int girl,out byte value)
        {
            value=0;if(girl<0||girl>2)return false;
            //268d84 selects the Lover bank only in mode2. Mode3 still reads
            //the independent Friend records, even though 268f5c can write Lover.
            if (lover.NativeMode == 2 && lover.HasNativeRecord && lover.GirlId==girl)
            {
                if (!lover.RecordByte50.HasValue) return false;
                value=lover.RecordByte50.Value; return true;
            }
            if (state.ReadNativeValue(NamesKnown)!=1 || !state.TryReadNativeValue(NamesBase+(uint)girl,out var name))return false;
            if(name>=Bounds[girl][4])throw new FormatException("Invalid relationship calling name.");
            value=(byte)name;return true;
        }
        public static byte ReadName(ScenarioGameState state,LovePlusLoverModeState lover,int girl)
        {
            if(girl<0||girl>2)throw new ArgumentOutOfRangeException(nameof(girl));
            if (!TryReadName(state,lover,girl,out var value))
                throw new InvalidOperationException("Original relationship+50 calling name is unavailable.");
            return value;
        }
        private bool Present(bool? observed, string owner) => input == null ||
            (observed ?? throw new NotSupportedException("Her-name " + owner + " presence is unknown."));
        private void Validate() => input?.Validate?.Invoke();
        private bool RelationshipPresent => Present(input?.RelationshipPresent, "Relationship");
        private bool PlayerPresent => Present(input?.PlayerPresent, "Player");
        private byte ReadMapCount(int spot)
        {
            if (!Present(input?.MapPresent, "global Map")) return 0;
            if (input == null) return LovePlusFriendSpotCounts.Read(state, 2, spot);
            return input.ReadGlobalMapCount?.Invoke(2, spot) ??
                throw new NotSupportedException("Her-name global Map counter is unknown: " + spot + ".");
        }
        public string Label(int oneBased)
        {
            Validate();
            if(text==null)throw new InvalidOperationException("Original calling-name text catalog is unavailable.");
            if(oneBased<1||oneBased>Candidates.Count)throw new ArgumentOutOfRangeException(nameof(oneBased));
            return oneBased==1?text.Resolve(0x20b,4):text.Resolve((ushort)(0x202+requestedGirl),Candidates[oneBased-1]);
        }
        public void Create(uint girl)
        {
            Validate(); requestedGirl=girl; candidates=new byte[1]; selected=0;
            //3a68c4 clears both independent fields before testing the relation
            //or girl. NULL owners skip their own writes; unknown is not NULL.
            if (PlayerPresent)
            {
                if (input == null) LovePlusKissSessionCounters.ClearPendingForCallingName(state);
                else (input.ClearPendingKiss ?? throw new NotSupportedException("Her-name Player Conversation is unknown."))();
            }
            if (Present(input?.BitPresent, "Bit"))
            {
                if (input == null) state.WriteBitFlag(0x0400001d,0);
                else (input.WriteBitFlag ?? throw new NotSupportedException("Her-name Bit writer is unknown."))(0x0400001d,0);
            }
            //The raw constructor buffer remains zero, count1, on this path.
            if (!RelationshipPresent || girl>=3) return;
            var current=ReadName(state,lover,(int)girl);
            candidates=BuildCandidates((int)girl,current,SpecialEligible,input==null?state.NextRandom:
                input.NextRandom??throw new NotSupportedException("Her-name shared Process RNG is unknown."));
        }
        public bool SpecialEligible(int index)
        {
            Validate();
            switch(index)
            {
                case 0:case 1:return true;
                case 2:return ReadMapCount(10707)>=3;
                case 3:return ReadMapCount(10201)>=3;
                case 4:return ReadMapCount(10402)>=3;
                case 5:
                    if (!Present(input?.U8Present, "U8")) return false;
                    var key=(requestedGirl+1)*0x01000000+9;
                    return (input == null ? state.ReadU8Flag(key) : input.ReadU8Flag?.Invoke(key) ??
                        throw new NotSupportedException("Her-name U8 qualification is unknown."))>=3;
                case 6:case 7:
                    if (!Present(input?.BitPresent, "Bit")) return false;
                    var flag=SpecialFlags[requestedGirl][index-6];
                    return (input == null ? state.ReadBitFlag(flag) :
                        (input.ReadBitFlag ?? throw new NotSupportedException("Her-name Bit qualification is unknown."))(flag))!=0;
                default:return false;
            }
        }
        public static byte[] BuildCandidates(int girl,byte current,Func<int,bool> eligible,Func<uint,uint> random)
        {
            if(girl<0||girl>2)throw new ArgumentOutOfRangeException(nameof(girl));
            var result=new List<byte>{4};var bounds=Bounds[girl];var counts=new[]{3,3,3,2};
            for(var category=0;category<4;category++)
            {
                var pool=new List<byte>();
                for(var value=(int)bounds[category];value<bounds[category+1];value++)
                    if(value!=current&&(category!=2||eligible(value-bounds[2])))pool.Add((byte)value);
                if(category==2&&pool.Count<counts[category])
                    for(var value=(int)bounds[2];value<bounds[3]&&pool.Count<counts[category];value++)
                        if(value!=current&&!pool.Contains((byte)value))pool.Add((byte)value);
                Shuffle(pool,random);result.AddRange(pool.Take(counts[category]));
            }
            for(var i=0;i<10;i++)
            { var a=1+(int)random((uint)(result.Count-1));var b=1+(int)random((uint)(result.Count-1));var value=result[a];result[a]=result[b];result[b]=value; }
            return result.ToArray();
        }
        private static void Shuffle(List<byte> pool,Func<uint,uint> random)
        { for(var i=0;i<10;i++){var a=(int)random((uint)pool.Count);var b=(int)random((uint)pool.Count);var v=pool[a];pool[a]=pool[b];pool[b]=v;} }
        public void Select(int oneBased)
        {
            Validate(); if(!IsCreated)return;
            if(oneBased<2||oneBased>Candidates.Count)oneBased=2;
            //Native indexes the cleared 50-byte buffer even for count1.
            selected=oneBased-1<candidates.Length?candidates[oneBased-1]:(byte)0;
            if (!RelationshipPresent || setText == null) return;
            setText(28,requestedGirl>=3?string.Empty:
                (text??throw new InvalidOperationException("Original calling-name text catalog is unavailable."))
                    .Resolve((ushort)(0x202+requestedGirl),selected));
        }
        public static int Evaluate(int girl,uint name,int feeling,int friendshipLevel,int fullAbilities,Func<int,bool> special)
        {
            if(girl<0||girl>2||name>=Bounds[girl][4])return 2;
            var bounds=Bounds[girl];
            if(name<bounds[1]){if(friendshipLevel<2)return 1;}
            else if(name<bounds[2]){if(friendshipLevel<5)return 1;}
            else if(name<bounds[3])
            { if(fullAbilities<2||friendshipLevel<7||feeling<3)return 1;return special((int)name-bounds[2])?0:1; }
            else return 2;
            return feeling<3?1:0;
        }
        public int Result()
        {
            Validate();
            if(!IsCreated||!PlayerPresent||!RelationshipPresent||requestedGirl>=3||
                !lover.HasNativeRecord||(lover.NativeMode!=2&&lover.NativeMode!=3)||lover.GirlId!=(int)requestedGirl)return 1;
            var character=lover.CharacterType??throw new NotSupportedException("Her-name Lover personality is unknown.");
            var feeling=lover.Feeling??throw new NotSupportedException("Her-name Lover feeling is unknown.");
            var friendship=lover.Friendship??throw new NotSupportedException("Her-name Lover friendship is unknown.");
            var full=0;
            //3a6d88 does not read Player Ability for the first two categories
            //or the always-rejected fourth category. Scalars are signed16.
            if(selected>=Bounds[requestedGirl][2]&&selected<Bounds[requestedGirl][3])
                for(var i=0;i<4;i++)
                {
                    var raw=input==null?LovePlusLightweightQueryCommands.ReadAbilityAxis(state,i):input.ReadAbilityAxis?.Invoke(i);
                    if(!raw.HasValue)throw new NotSupportedException("Her-name Player ability axis "+i+" is unknown.");
                    if(LovePlusAbilityDisplay.GetHeartCount(raw.Value)>4)full++;
                }
            return Evaluate((int)requestedGirl,selected,LovePlusGirlFeelingRules.Level(character,feeling),
                LovePlusLoverFeelingTick.FriendshipLevel((uint)friendship),full,SpecialEligible);
        }
        public void CommitSelected()
        {
            Validate();
            //3a6cdc rechecks acceptance, then 26abd0 writes only the Lover bank.
            if(IsCreated&&Result()==0)lover.SetCallingName(selected);
            if(text!=null)
            {
                var present=RelationshipPresent;
                var selectedGirl=present?(input==null?(lover.NativeMode==2||lover.NativeMode==3?lover.GirlId:-1):input.ReadSelectedGirl?.Invoke()??
                    throw new NotSupportedException("Her-name selected Relationship girl is unknown.")):-1;
                //3f30b8 always refreshes all three names, including without +174.
                for(var girl=0;girl<3;girl++)
                {
                    var value=present?ReadName(state,lover,girl):(byte)0;
                    var label=text.Resolve((ushort)(0x202+girl),value);setText?.Invoke(6+girl,label);
                    if(girl==selectedGirl)setText?.Invoke(9,label);
                }
            }
        }
        public void Destroy(){candidates=null;selected=0;}
        public ScenarioCommandResult ExecuteCore(NativeCommandContext context,
            Func<LovePlusLoverHerNameSession,ScenarioCommandResult> show)
        {
            Validate(); var arity=(uint)context.Arguments.Count;
            switch(context.Operation.function_id)
            {
                case 331:if(arity!=0)Create(context.RequireLastArgument());break;
                case 332:Select(arity==0?1:unchecked((int)context.RequireLastArgument()));break;
                case 333:return ScenarioCommandResult.Completed((uint)Result());
                case 928:Destroy();break;
                case 959:
                    var result=(show??throw new NotSupportedException("Her-name SelectWindow host is unavailable."))(this);
                    return result.IsSuspended?ScenarioCommandResult.Suspended(result.Ticket,arity,true):ScenarioCommandResult.CompletedNativeWait(arity);
                case 960:CommitSelected();break;
                default:throw new ArgumentOutOfRangeException(nameof(context),"Not a HerName command.");
            }
            return ScenarioCommandResult.Completed(arity);
        }
        public void Configure(NativeCommandRegistry commands,Func<LovePlusLoverHerNameSession,ScenarioCommandResult> show)
        {
            if(commands==null)throw new ArgumentNullException(nameof(commands));
            foreach(var id in new uint[]{331,332,333,928,959,960})
                commands.Register(id,c=>LovePlusCallingNameCommands.TryExecuteBound(c,out var result)?result:ExecuteCore(c,show),replace:true);
        }
    }
}
