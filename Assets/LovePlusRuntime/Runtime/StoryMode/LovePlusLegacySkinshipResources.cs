using System;
using System.Collections.Generic;
using System.IO;

namespace LovePlus.Scenario
{
    /// <summary>Independent8bfaac FEE/FF0/FEF legacy data owner. This is not
    /// FF1/8bfaa8 and not the Renewal voice catalog or visible model readiness.</summary>
    public sealed class LovePlusLegacySkinshipResources : IDisposable
    {
        public interface IHost
        {
            void Request(uint resource, Action<byte[]> completed);
            void Release(uint resource);
        }
        private static readonly uint[] Groups = { 0x0fee0000, 0x0ff00000, 0x0fef0000 };
        private readonly IHost host;
        private int generation;
        private bool disposed;
        private ScenarioRuntime runtime;
        private Func<int, uint> characterType;
        public int Girl { get; private set; } = -1;
        public uint CharacterType { get; private set; } = 4;
        public uint MotionBank { get; private set; } = 1;
        public byte LoadedMask { get; private set; }
        public bool Pending { get; private set; }
        public byte[] Judge { get; private set; }
        public byte[] Motions { get; private set; }
        public byte[] Commands { get; private set; }
        public byte[] Reactions { get; private set; }
        public ushort[] JudgeCategories { get; private set; } = new ushort[9];
        public ushort[] ReactionCategories { get; private set; } = new ushort[48];
        public int JudgeCount => Judge?.Length / 48 ?? 0;
        public int MotionCount => Motions?.Length / 16 ?? 0;
        public int CommandCount => Commands?.Length / 4 ?? 0;
        public int ReactionCount => Reactions?.Length / 20 ?? 0;
        public bool SceneReady => LoadedMask == 7 && !Pending;
        public bool Ready => SceneReady && JudgeCount > 0 && MotionCount > 0 && CommandCount > 0 && ReactionCount > 0;
        public LovePlusLegacySkinshipResources(IHost host) { this.host=host??throw new ArgumentNullException(nameof(host)); }

        //57adb0. Repeated33 reloads even the same heroine; no model-visible gate.
        public void CommitCharacter(int girl, uint type, uint motionBank = 1)
        {
            if(disposed)throw new ObjectDisposedException(nameof(LovePlusLegacySkinshipResources));
            if(girl==-1)return;
            if(girl<0||girl>2||motionBank<1||motionBank>4)throw new ArgumentOutOfRangeException();
            Release(); Girl=girl;CharacterType=type;MotionBank=motionBank;Pending=true;
            var requestedGeneration=generation;
            foreach(var group in Groups)
            {
                var resource=group | (group==0x0fee0000 ? 1u : group==0x0ff00000 ? motionBank : (uint)girl+1);
                host.Request(resource,data=>
                {
                    if(disposed||requestedGeneration!=generation)return;
                    if(Parse(group,data))host.Release(resource);
                });
            }
        }
        public void Release()
        {
            generation++;
            if(Pending||LoadedMask!=0)foreach(var group in Groups)
                host.Release(group | (group==0x0fee0000 ? 1u : group==0x0ff00000 ? MotionBank : (uint)(Girl+1)));
            LoadedMask=0;Pending=false;Judge=Motions=Commands=Reactions=null;
            JudgeCategories=new ushort[9];ReactionCategories=new ushort[48];Array.Fill(ReactionCategories,ushort.MaxValue);
            Girl=-1;CharacterType=4;MotionBank=1;
        }
        //3ec0a0 calls5787b0 only after561134 has completed all groups.
        public void HideCharacter() { if(SceneReady)Release(); }
        public static uint QueryReady(int argumentCount,bool hasProcess,bool hasInteraction,bool hasDataOwner,bool dataReady) =>
            argumentCount==0||!hasProcess||!hasInteraction ? 0u : !hasDataOwner||dataReady ? 1u : 0u;
        internal static ScenarioCommandResult ExecuteReadyQuery(NativeCommandContext context,
            LovePlusLoverScriptProcessState process, Func<bool> observeData = null)
        {
            if (context.Arguments.Count == 0 || process?.HasInteractionOwner != true)
                return ScenarioCommandResult.Completed();
            LovePlusScriptProcessCommands.ValidateCommandOwner(context, process);
            var resources = context.Runtime.LegacySkinshipResources;
            return ScenarioCommandResult.Completed(QueryReady(context.Arguments.Count, true, true,
                resources != null || observeData != null, resources?.Ready ?? observeData?.Invoke() ?? false));
        }
        public void Bind(ScenarioRuntime target, NativeCommandRegistry commands, Func<int,uint> readCharacterType)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLegacySkinshipResources));
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (readCharacterType == null) throw new ArgumentNullException(nameof(readCharacterType));
            UnbindRuntime();
            runtime=target;
            characterType=readCharacterType;
            runtime.LegacySkinshipResources = this;
            commands.Register(228, context =>
            {
                if (disposed || !ReferenceEquals(context.Runtime, runtime) ||
                    !ReferenceEquals(context.Runtime.LegacySkinshipResources, this))
                    throw new InvalidOperationException("Legacy resources belong to a retired or different script.");
                return ExecuteReadyQuery(context, LovePlusScriptProcessCommands.GetProcess(context.Runtime));
            }, replace: true);
        }
        internal void ShowScriptCharacter(int girl) => CommitCharacter(girl, characterType(girl));
        public void Dispose()
        {
            if(disposed)return;
            UnbindRuntime();
            Release();disposed=true;
        }
        private void UnbindRuntime()
        {
            if (runtime == null) return;
            if (ReferenceEquals(runtime.LegacySkinshipResources, this)) runtime.LegacySkinshipResources = null;
            runtime = null;
        }
        private bool Parse(uint group,byte[] bytes)
        {
            if(bytes==null||bytes.Length<16)return false;
            var magic=group==0x0fee0000?0x4a535441u:group==0x0ff00000?0x4d535441u:0x52535441u;
            var version=group==0x0fee0000?9:group==0x0ff00000?4:5;
            if(U32(bytes,0)!=magic||U32(bytes,4)!=bytes.Length||U16(bytes,8)!=version)return false;
            var count=unchecked((short)U16(bytes,10));
            if(count<0)throw new InvalidDataException("Negative original legacy table count.");
            if(group==0x0fee0000)
            {
                RequireLength(bytes,30+count*50);
                for(var i=0;i<9;i++)JudgeCategories[i]=U16(bytes,12+i*2);
                var rows=new byte[count*48];
                for(var i=0;i<count;i++)
                {
                    var source=30+i*50;var target=i*48;
                    Array.Copy(bytes,source,rows,target,24);
                    rows[target+24]=bytes[source+24];rows[target+25]=bytes[source+26];rows[target+26]=bytes[source+27];
                    rows[target+27]=bytes[source+28];rows[target+28]=bytes[source+30];
                    Array.Copy(bytes,source+32,rows,target+29,6);Array.Copy(bytes,source+38,rows,target+36,12);
                }
                Judge=rows;LoadedMask|=1;
            }
            else if(group==0x0ff00000)
            {
                RequireLength(bytes,16+count*16);
                var rows=new byte[count*16];short total=0;
                for(var i=0;i<count;i++)
                {
                    var source=16+i*16;var target=i*16;
                    rows[target]=bytes[source];
                    for(var k=0;k<4;k++){rows[target+4+k]=bytes[source+7-k];rows[target+8+k]=bytes[source+11-k];}
                    Array.Copy(bytes,source+12,rows,target+12,4);
                    total=unchecked((short)(total+U16(bytes,source+14)));
                }
                if(total<0)throw new InvalidDataException("Negative original legacy command count.");
                var cursor=16+count*16;RequireLength(bytes,cursor+total*4);
                var operations=new byte[total*4];
                for(var i=0;i<total;i++)
                {
                    var kind=bytes[cursor+i*4];operations[i*4]=kind;
                    if(kind>=1&&kind<=3)Array.Copy(bytes,cursor+i*4+2,operations,i*4+2,2);
                }
                Motions=rows;Commands=operations;LoadedMask|=2;
            }
            else
            {
                RequireLength(bytes,112+count*16);
                for(var i=0;i<48;i++)ReactionCategories[i]=U16(bytes,16+i*2);
                var rows=new byte[count*20];
                for(var i=0;i<count;i++)
                {
                    var source=112+i*16;var target=i*20;
                    Array.Copy(bytes,source,rows,target,2); //native zero-extends id to uint.
                    Array.Copy(bytes,source+2,rows,target+4,10);
                    Array.Copy(bytes,source+12,rows,target+16,4);
                }
                Reactions=rows;LoadedMask|=4;
            }
            if(LoadedMask==7)Pending=false;
            return true;
        }
        private static void RequireLength(byte[] bytes,int length){if(bytes.Length<length)throw new InvalidDataException("Truncated original legacy data table.");}
        private static ushort U16(byte[] data,int offset)=>(ushort)(data[offset]|data[offset+1]<<8);
        private static uint U32(byte[] data,int offset)=>(uint)(data[offset]|data[offset+1]<<8|data[offset+2]<<16|data[offset+3]<<24);
    }
}
