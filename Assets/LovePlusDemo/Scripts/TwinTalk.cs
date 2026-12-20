using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using LovePlus.Scenario;

namespace LovePlus.Demo.Bee
{
    // Resolve the selected script bank at runtime. A selector, a DBIN record,
    // a text index and a voice ID are four separate namespaces.
    internal sealed class TwinTalk
    {
        internal sealed class Line
        {
            internal uint Voice, Motion, Face, ReturnMotion=1303, ReturnFace;
            internal string Text;
            internal string[] Options=Array.Empty<string>();
        }
        readonly Dictionary<int,Line> lines=new Dictionary<int,Line>();
        internal Line Get(int selector)=>lines.TryGetValue(selector,out var line)?line:null;

        internal TwinTalk(string root,int girl)
        {
            string name=new[]{"t134","k134","a134"}[girl];
            ScenarioObjectIr script;
            using(var file=File.OpenRead(Path.Combine(root,"scenarios","script",name+".scenario.json.gz")))
            using(var stream=new GZipStream(file,CompressionMode.Decompress))
            using(var reader=new StreamReader(stream))
                script=ScenarioIrDocument.FromJson(reader.ReadToEnd()).RequireObject(0);
            var dir=Path.Combine(root,"scene-data");
            SceneDataObject data;
            using(var pack=new SceneDataPackReader(File.ReadAllText(Path.Combine(dir,"scene_data_index_v1.json")),
                Path.Combine(dir,"loveplus_scene_data_v1.pack")))
                data=pack.ReadScene("lp2:script:"+name).RequireObject(0);
            foreach(var entry in script.entry_points)
            {
                var block=Array.Find(script.blocks,b=>b.label==entry.target);
                if(block==null) continue;
                var line=new Line();
                foreach(var op in block.operations)
                {
                    if(op.op=="call_native" && op.arguments?.Length>0)
                    {
                        var arg=op.arguments[op.arguments.Length-1].value;
                        if(arg?.kind!="constant" || arg.value==null) continue;
                        uint id=unchecked((uint)(long)arg.value);
                        switch(op.function_id)
                        {
                            case 50: line.Motion=id; break;
                            case 53: line.Face=id; break;
                            case 52: line.ReturnMotion=id; break;
                            case 54: line.ReturnFace=id; break;
                        }
                    }
                    if(op.op=="dispatch_id")
                    {
                        var r=Array.Find(data.records,x=>x.index==op.dispatch_id);
                        if(r==null || r.kind!="dialogue") continue;
                        line.Text=data.TextAt(r.dialogue_text_index);
                        if(r.values?.Length>0) line.Voice=(uint)(r.values[0].voice?.voice_id??0);
                    }
                    if(op.op=="dispatch_id_group" && op.dispatch_ids?.Length>0)
                        line.Options=Array.ConvertAll(op.dispatch_ids,i=>data.TextAt(
                            Array.Find(data.records,r=>r.index==i).option_text_index));
                }
                if(!string.IsNullOrWhiteSpace(line.Text)) lines[entry.selector]=line;
            }
        }
    }

    // Independent of the flight RNG. Idle question checks follow the original
    // 1800/300 update counters and the 20 + 3 per failed check probability.
    internal sealed class TwinConversation
    {
        readonly Random random;
        readonly int[] questions={21,22,23,24,25,26,27,28,29,30};
        int cursor, next=1800, chance=20;
        internal int AnswerTicks {get;private set;}
        internal bool Asking=>AnswerTicks>0;
        internal TwinConversation(int seed)
        {
            random=new Random(seed);
            Shuffle();
        }
        void Shuffle()
        {
            for(int i=9;i>0;i--)
            {
                int j=random.Next(i+1);
                int tmp=questions[i];questions[i]=questions[j];questions[j]=tmp;
            }
        }
        internal int Check(bool force)
        {
            if(Asking || (!force && --next>0)) return 0;
            next=300;
            if(!force && random.Next(100)>=chance){chance+=3;return 0;}
            chance=20;
            if(cursor==10){Shuffle();cursor=0;}
            AnswerTicks=135;
            return questions[cursor++];
        }
        internal int Answer(int option)
        {
            if(!Asking) return 0;
            AnswerTicks=0;
            // Event 14 for response 1, 15 for responses 2/3, 16 on timeout.
            return (option<0?161:option==0?141:151)+random.Next(3);
        }
        internal int TickAnswer()=>AnswerTicks==1?Answer(-1):CountDown();
        int CountDown(){if(Asking) AnswerTicks--;return 0;}
    }
}
