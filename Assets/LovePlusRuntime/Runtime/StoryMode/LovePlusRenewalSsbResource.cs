using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>560e54 request,554a44 SSB conversion,560ed4 release. No saved-player state.</summary>
    public sealed class LovePlusRenewalSsbResource
    {
        public readonly struct Row
        {
            public readonly ushort Id;
            public readonly byte Filter0, Filter1, Filter2, Filter3, Filter4;
            public readonly uint Token;
            public Row(ushort id, byte f0, byte f1, byte f2, byte f3, byte f4, uint token)
            { Id=id; Filter0=f0; Filter1=f1; Filter2=f2; Filter3=f3; Filter4=f4; Token=token; }
        }
        private readonly LovePlusRenewalResourceSession.IHost host;
        private Row[] rows;
        private int generation;
        private uint resource;
        public bool Pending { get; private set; }
        public bool Ready => rows != null && !Pending;
        public int Girl { get; private set; } = -1;
        public uint CharacterType { get; private set; } = 4;
        public IReadOnlyList<Row> Rows => rows == null ? Array.Empty<Row>() : Array.AsReadOnly(rows);
        public LovePlusRenewalSsbResource(LovePlusRenewalResourceSession.IHost host)
        { this.host = host ?? throw new ArgumentNullException(nameof(host)); }

        public void Request(int girl, uint characterType)
        {
            if (girl == -1 || Pending || Ready) return;
            Girl = girl; CharacterType = characterType;
            resource = 0x0ff10000u | unchecked((ushort)(girl + 1));
            Pending = true; var ticket = ++generation;
            host.RequestSsb(resource, bytes => Complete(ticket, bytes));
        }
        public bool Complete(int ticket, byte[] bytes)
        {
            if (ticket != generation || !Pending) return false;
            if (bytes == null || bytes.Length < 16) throw new ArgumentException("Missing original SSB header.");
            //Original554a44 checks version and requested girl's ID, not a guessed filename.
            if (U16(bytes,8) != 1 || U16(bytes,12) != Girl) return false;
            var count = unchecked((short)U16(bytes,10));
            if (count < 0 || bytes.Length < 16 + count * 12) throw new ArgumentException("Invalid original SSB row extent.");
            var parsed = new Row[count];
            for (var i=0;i<count;i++)
            {
                var offset=16+i*12;
                parsed[i]=new Row(U16(bytes,offset),bytes[offset+2],bytes[offset+3],bytes[offset+4],bytes[offset+5],bytes[offset+6],U32(bytes,offset+8));
            }
            rows=parsed; Pending=false;
            //554a44 releases the source archive after copying its rows.
            host.ReleaseSsb(resource); resource=0;
            return true;
        }
        public void Release()
        {
            generation++;
            if (resource != 0) host.ReleaseSsb(resource);
            resource=0; rows=null; Pending=false; Girl=-1; CharacterType=4;
        }
        private static ushort U16(byte[] bytes,int at) => (ushort)(bytes[at] | bytes[at+1]<<8);
        private static uint U32(byte[] bytes,int at) => (uint)(bytes[at] | bytes[at+1]<<8 | bytes[at+2]<<16 | bytes[at+3]<<24);
    }
}
