using System;
using System.IO;

namespace LovePlus.Scenario
{
    /// <summary>Portable encoding of the three original typed pools. Uses the
    /// existing ScenarioGameState save channel, without storing native pointers.</summary>
    public static class LovePlusLoverDateArchiveStore
    {
        private const uint VersionKey=0x4c410000, LengthKey=VersionKey+1, WindVersionKey=VersionKey+2, DataKey=VersionKey+16;
        private const int SerializedLength = 12818;
        private const int PackedWordCount = (SerializedLength + 3) / 4;
        private const uint WindDataKey = DataKey + PackedWordCount;
        private const byte MissingWind = byte.MaxValue;
        public static void InitializeNewSave(ScenarioGameState state)
        {
            if(state==null)throw new ArgumentNullException(nameof(state));
            // Presence includes a saved zero. A partial bank is historical data,
            // not an empty new owner that this constructor may overwrite.
            if (state.TryReadNativeValue(VersionKey, out _) || state.TryReadNativeValue(LengthKey, out _))
                throw new InvalidOperationException("Archive owner already contains saved data.");
            for (uint index = 0; index < PackedWordCount; index++)
                if (state.TryReadNativeValue(DataKey + index, out _))
                    throw new InvalidOperationException("Archive owner already contains saved data.");
            Store(state,LovePlusLoverDateArchive.CreateNew());
        }

        public static bool TryRead(ScenarioGameState state,out LovePlusLoverDateArchive archive)
        {
            archive=null;if(state==null)throw new ArgumentNullException(nameof(state));
            if (!state.TryReadNativeValue(VersionKey, out var version) || version != 1 ||
                !state.TryReadNativeValue(LengthKey, out var length)) return false;
            if(length!=SerializedLength)throw new InvalidDataException("Invalid typed archive length.");
            var bytes=new byte[length];
            for (var offset = 0; offset < bytes.Length; offset += 4)
            {
                if (!state.TryReadNativeValue(DataKey + (uint)(offset / 4), out var value)) return false;
                for (var index = 0; index < 4 && offset + index < bytes.Length; index++)
                    bytes[offset + index] = (byte)(value >> (index * 8));
            }
            using(var reader=new BinaryReader(new MemoryStream(bytes,false)))
            {
                var snapshot=LovePlusLoverDateArchive.CreateNew().CaptureSnapshot();
                ReadCursor(reader,snapshot.event_cursor);ReadCursor(reader,snapshot.word_cursor);
                foreach(var e in snapshot.events)
                {
                    e.used=reader.ReadByte();e.token=reader.ReadUInt64();e.background=reader.ReadUInt16();
                    e.descriptor=reader.ReadUInt16();e.word=reader.ReadUInt16();e.ordinal=reader.ReadUInt16();
                    e.next=reader.ReadUInt16();e.weather=reader.ReadUInt32();e.lighting=reader.ReadUInt32();
                }
                foreach(var w in snapshot.words){w.sequence=reader.ReadUInt16();w.value=reader.ReadUInt16();w.next=reader.ReadUInt16();}
                foreach(var d in snapshot.descriptors){d.references=reader.ReadUInt32();d.semantic=reader.ReadBytes(42);}
                if (state.TryReadNativeValue(WindVersionKey, out var windVersion) && windVersion == 1)
                {
                    for (var i = 0; i < snapshot.events.Length; i++)
                    {
                        if (!state.TryReadNativeValue(WindDataKey + (uint)(i / 4), out var word)) break;
                        var packed = (byte)((word >> ((i % 4) * 8)) & 0xff);
                        snapshot.events[i].wind = packed == MissingWind ? (byte?)null : packed;
                    }
                }
                archive=LovePlusLoverDateArchive.FromSnapshot(snapshot);return true;
            }
        }

        public static void Store(ScenarioGameState state,LovePlusLoverDateArchive archive)
        {
            if(state==null || archive==null)throw new ArgumentNullException();
            var snapshot=archive.CaptureSnapshot();
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                WriteCursor(writer,snapshot.event_cursor);WriteCursor(writer,snapshot.word_cursor);
                foreach(var e in snapshot.events)
                {
                    writer.Write(e.used);writer.Write(e.token);writer.Write(e.background);writer.Write(e.descriptor);
                    writer.Write(e.word);writer.Write(e.ordinal);writer.Write(e.next);writer.Write(e.weather);writer.Write(e.lighting);
                }
                foreach(var w in snapshot.words){writer.Write(w.sequence);writer.Write(w.value);writer.Write(w.next);}
                foreach(var d in snapshot.descriptors){writer.Write(d.references);writer.Write(d.semantic);}
                var bytes=stream.ToArray();
                for(var offset=0;offset<bytes.Length;offset+=4)
                {
                    uint value=0;
                    for(var i=0;i<4 && offset+i<bytes.Length;i++)value|=(uint)bytes[offset+i]<<(i*8);
                    state.WriteNativeValue(DataKey+(uint)(offset/4),value);
                }
                state.WriteNativeValue(LengthKey,(uint)bytes.Length);state.WriteNativeValue(VersionKey,1);
                var hasWind = false;
                for (var i = 0; i < snapshot.events.Length; i++)
                    if (snapshot.events[i].wind.HasValue) { hasWind = true; break; }
                if (hasWind || state.TryReadNativeValue(WindVersionKey, out _))
                {
                    for (var offset = 0; offset < snapshot.events.Length; offset += 4)
                    {
                        uint word = 0;
                        for (var i = 0; i < 4 && offset + i < snapshot.events.Length; i++)
                        {
                            var packed = snapshot.events[offset + i].wind ?? MissingWind;
                            word |= (uint)packed << (i * 8);
                        }
                        state.WriteNativeValue(WindDataKey + (uint)(offset / 4), word);
                    }
                    state.WriteNativeValue(WindVersionKey, 1);
                }
            }
        }
        private static void WriteCursor(BinaryWriter w,LovePlusLoverDateArchive.Cursor c)
        {w.Write(c.previous);w.Write(c.current);w.Write(c.search);w.Write(c.ordinal);w.Write(c.enabled);}
        private static void ReadCursor(BinaryReader r,LovePlusLoverDateArchive.Cursor c)
        {c.previous=r.ReadUInt16();c.current=r.ReadUInt16();c.search=r.ReadUInt16();c.ordinal=r.ReadUInt16();c.enabled=r.ReadByte();}
    }
}
