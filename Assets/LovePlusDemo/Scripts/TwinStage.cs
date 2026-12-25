using System;
using System.IO;

namespace LovePlus.Demo.Bee
{
    internal sealed class TwinStage
    {
        internal readonly struct Entry
        {
            internal readonly int Tick, Kind, Type, X;
            internal Entry(BinaryReader r)
            {
                Tick=r.ReadInt32(); Kind=r.ReadInt32(); Type=r.ReadInt32(); X=r.ReadInt32();
            }
        }

        internal readonly Entry[] Events;
        internal readonly byte[] Rows, Patterns;
        internal readonly int Number;
        internal int Height => Rows.Length * 8;

        internal TwinStage(int number, Func<string,byte[]> read)
        {
            Number=number;
            Rows=read($"135/stage{number}.twbdat");
            Patterns=read($"135/stage{number}.twbpat");
            if (Rows.Length<32 || Rows.Length>2048 || Rows.Length%2!=0 ||
                Patterns.Length%15!=0 || Patterns.Length>3840)
                throw new InvalidDataException("Invalid map dimensions");
            for (int i=0;i<Rows.Length;i+=2)
                if (Rows[i]*15>=Patterns.Length) throw new InvalidDataException("Invalid map row");
            if (number==3 && Array.Exists(Patterns, p=>p>=64)) throw new InvalidDataException("Invalid tile");
            using (var r=new BinaryReader(new MemoryStream(read($"132/EventTable_Stage{number}.twbdat"))))
            {
                int count=r.ReadInt32();
                if (count<1 || count>512 || r.BaseStream.Length!=4+count*16)
                    throw new InvalidDataException("Invalid event table");
                Events=new Entry[count];
                for(int i=0;i<count;i++)
                {
                    var e=Events[i]=new Entry(r);
                    if (e.Kind<0 || e.Kind>2 || (i==0)!=(e.Kind==2) || e.Tick<0 || e.Tick>36000 ||
                        e.Type<0 || e.Type>103 || e.X < -512 || e.X>512)
                        throw new InvalidDataException("Invalid event");
                }
            }
        }
    }
}
