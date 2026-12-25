using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>Original typed archive:192 events,1024 ushort nodes,32 Fashion
    /// descriptors. These are archive records, not a Date-session snapshot.</summary>
    public sealed class LovePlusLoverDateArchive
    {
        public const ushort None = ushort.MaxValue;

        [Serializable]
        public sealed class Event
        {
            [JsonProperty(Required = Required.Always)] public byte used;
            [JsonProperty(Required = Required.Always)] public ulong token;
            [JsonProperty(Required = Required.Always)] public ushort background = None, descriptor = None, word = None, ordinal, next = None;
            [JsonProperty(Required = Required.Always)] public uint weather = int.MaxValue, lighting;
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public uint? wind;
        }

        [Serializable]
        public sealed class Word
        {
            [JsonProperty(Required = Required.Always)] public ushort sequence = None, value, next = None;
        }

        [Serializable]
        public sealed class Descriptor
        {
            [JsonProperty(Required = Required.Always)] public uint references;
            //Only413158/4267b8 semantic bytes:four3-byte cloth slots +30 bytes.
            [JsonProperty(Required = Required.Always)] public byte[] semantic;
        }

        [Serializable]
        public sealed class Cursor
        {
            [JsonProperty(Required = Required.Always)] public ushort previous = None, current = None, search, ordinal;
            [JsonProperty(Required = Required.Always)] public byte enabled;
        }

        private static readonly byte[] DefaultSemantic = CreateDefaultSemantic();

        private static byte[] CreateDefaultSemantic()
        {
            var empty = new byte[42];
            for (var i = 0; i < 4; i++) { empty[i * 3] = 255; empty[i * 3 + 1] = 255; }
            for (var i = 12; i < 34; i++) empty[i] = 255;
            return empty;
        }

        private static bool IsDefaultEvent(Event e) =>
            e.used == 0 && e.token == 0 && e.background == None && e.descriptor == None &&
            e.word == None && e.ordinal == 0 && e.next == None && e.weather == int.MaxValue &&
            e.lighting == 0 && !e.wind.HasValue;

        private static bool IsDefaultWord(Word w) =>
            w.sequence == None && w.value == 0 && w.next == None;

        private static bool IsDefaultSemantic(byte[] semantic)
        {
            if (semantic == null || semantic.Length != 42) return false;
            for (var i = 0; i < 42; i++) if (semantic[i] != DefaultSemantic[i]) return false;
            return true;
        }

        [Serializable]
        [JsonConverter(typeof(SnapshotConverter))]
        public sealed class Snapshot
        {
            [JsonProperty(Required = Required.Always)] public Event[] events;
            [JsonProperty(Required = Required.Always)] public Word[] words;
            [JsonProperty(Required = Required.Always)] public Descriptor[] descriptors;
            [JsonProperty(Required = Required.Always)] public Cursor event_cursor, word_cursor;
        }

        private sealed class SnapshotConverter : JsonConverter<Snapshot>
        {
            public override void WriteJson(JsonWriter writer, Snapshot value, JsonSerializer serializer)
            {
                if (value == null) { writer.WriteNull(); return; }
                if (value.events?.Length != 192 || value.words?.Length != 1024 || value.descriptors?.Length != 32 ||
                    value.event_cursor == null || value.word_cursor == null)
                    throw new JsonSerializationException("Incomplete original archive pools.");

                writer.WriteStartObject();
                writer.WritePropertyName("v"); writer.WriteValue(2);

                writer.WritePropertyName("e");
                writer.WriteStartArray();
                for (var i = 0; i < 192; i++)
                {
                    var ev = value.events[i] ?? throw new JsonSerializationException("Null archive event entry.");
                    if (IsDefaultEvent(ev)) continue;
                    writer.WriteStartArray();
                    writer.WriteValue(i);
                    writer.WriteValue(ev.used);
                    writer.WriteValue(ev.token);
                    writer.WriteValue(ev.background);
                    writer.WriteValue(ev.descriptor);
                    writer.WriteValue(ev.word);
                    writer.WriteValue(ev.ordinal);
                    writer.WriteValue(ev.next);
                    writer.WriteValue(ev.weather);
                    writer.WriteValue(ev.lighting);
                    if (ev.wind.HasValue) writer.WriteValue(ev.wind.Value);
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();

                writer.WritePropertyName("w");
                writer.WriteStartArray();
                for (var i = 0; i < 1024; i++)
                {
                    var wd = value.words[i] ?? throw new JsonSerializationException("Null archive word entry.");
                    if (IsDefaultWord(wd)) continue;
                    writer.WriteStartArray();
                    writer.WriteValue(i);
                    writer.WriteValue(wd.sequence);
                    writer.WriteValue(wd.value);
                    writer.WriteValue(wd.next);
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();

                writer.WritePropertyName("d");
                writer.WriteStartArray();
                for (var i = 0; i < 32; i++)
                {
                    var ds = value.descriptors[i] ?? throw new JsonSerializationException("Null archive descriptor entry.");
                    if (ds.semantic?.Length != 42) throw new JsonSerializationException("Invalid archive descriptor semantic length.");
                    if (ds.references == 0 && IsDefaultSemantic(ds.semantic)) continue;
                    writer.WriteStartArray();
                    writer.WriteValue(i);
                    writer.WriteValue(ds.references);
                    writer.WriteValue(Convert.ToBase64String(ds.semantic));
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();

                writer.WritePropertyName("ec"); WriteCompactCursor(writer, value.event_cursor);
                writer.WritePropertyName("wc"); WriteCompactCursor(writer, value.word_cursor);
                writer.WriteEndObject();
            }

            public override Snapshot ReadJson(JsonReader reader, Type objectType, Snapshot existingValue,
                bool hasExistingValue, JsonSerializer serializer)
            {
                if (reader.TokenType == JsonToken.Null) return null;
                if (reader.TokenType != JsonToken.StartObject)
                    throw new JsonSerializationException("Expected object for typed_archive.");

                int? version = null;
                Event[] events = null;
                Word[] words = null;
                Descriptor[] descriptors = null;
                Cursor eventCursor = null, wordCursor = null;
                var hasV2Events = false;
                var hasV2Words = false;
                var hasV2Descriptors = false;
                var hasV2EventCursor = false;
                var hasV2WordCursor = false;
                var hasV1Field = false;

                while (reader.Read())
                {
                    if (reader.TokenType == JsonToken.EndObject) break;
                    if (reader.TokenType != JsonToken.PropertyName)
                        throw new JsonSerializationException("Unexpected token in typed_archive.");
                    var name = (string)reader.Value;
                    if (!reader.Read()) throw new JsonSerializationException("Unexpected EOF in typed_archive.");

                    switch (name)
                    {
                        case "v":
                            if (reader.TokenType != JsonToken.Integer)
                                throw new JsonSerializationException("Invalid typed_archive version.");
                            version = Convert.ToInt32(reader.Value);
                            if (version != 2) throw new JsonSerializationException("Unsupported typed_archive version: " + version);
                            break;
                        case "e":
                            events = ReadCompactEvents(reader);
                            hasV2Events = true;
                            break;
                        case "w":
                            words = ReadCompactWords(reader);
                            hasV2Words = true;
                            break;
                        case "d":
                            descriptors = ReadCompactDescriptors(reader);
                            hasV2Descriptors = true;
                            break;
                        case "ec":
                            eventCursor = ReadCompactCursor(reader);
                            hasV2EventCursor = true;
                            break;
                        case "wc":
                            wordCursor = ReadCompactCursor(reader);
                            hasV2WordCursor = true;
                            break;
                        case "events":
                            hasV1Field = true;
                            if (reader.TokenType == JsonToken.Null)
                                throw new JsonSerializationException("Null typed_archive.events.");
                            events = serializer.Deserialize<Event[]>(reader);
                            break;
                        case "words":
                            hasV1Field = true;
                            if (reader.TokenType == JsonToken.Null)
                                throw new JsonSerializationException("Null typed_archive.words.");
                            words = serializer.Deserialize<Word[]>(reader);
                            break;
                        case "descriptors":
                            hasV1Field = true;
                            if (reader.TokenType == JsonToken.Null)
                                throw new JsonSerializationException("Null typed_archive.descriptors.");
                            descriptors = serializer.Deserialize<Descriptor[]>(reader);
                            break;
                        case "event_cursor":
                            hasV1Field = true;
                            if (reader.TokenType == JsonToken.Null)
                                throw new JsonSerializationException("Null typed_archive.event_cursor.");
                            eventCursor = serializer.Deserialize<Cursor>(reader);
                            break;
                        case "word_cursor":
                            hasV1Field = true;
                            if (reader.TokenType == JsonToken.Null)
                                throw new JsonSerializationException("Null typed_archive.word_cursor.");
                            wordCursor = serializer.Deserialize<Cursor>(reader);
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }

                if (version == 2)
                {
                    if (hasV1Field || !hasV2Events || !hasV2Words || !hasV2Descriptors || !hasV2EventCursor || !hasV2WordCursor)
                        throw new JsonSerializationException("Incomplete v2 typed_archive.");
                }
                else
                {
                    if (hasV2Events || hasV2Words || hasV2Descriptors || hasV2EventCursor || hasV2WordCursor ||
                        events == null || words == null || descriptors == null || eventCursor == null || wordCursor == null)
                        throw new JsonSerializationException("Incomplete legacy typed_archive.");
                }

                return new Snapshot
                {
                    events = events,
                    words = words,
                    descriptors = descriptors,
                    event_cursor = eventCursor,
                    word_cursor = wordCursor
                };
            }

            private static void WriteCompactCursor(JsonWriter writer, Cursor c)
            {
                writer.WriteStartArray();
                writer.WriteValue(c.previous);
                writer.WriteValue(c.current);
                writer.WriteValue(c.search);
                writer.WriteValue(c.ordinal);
                writer.WriteValue(c.enabled);
                writer.WriteEndArray();
            }

            private static Cursor ReadCompactCursor(JsonReader reader)
            {
                if (reader.TokenType != JsonToken.StartArray)
                    throw new JsonSerializationException("Expected compact cursor array.");
                var prev = ReadU16(reader);
                var cur = ReadU16(reader);
                var search = ReadU16(reader);
                var ord = ReadU16(reader);
                var enabled = ReadU8(reader);
                ExpectEndArray(reader);
                return new Cursor { previous = prev, current = cur, search = search, ordinal = ord, enabled = enabled };
            }

            private static Event[] ReadCompactEvents(JsonReader reader)
            {
                if (reader.TokenType != JsonToken.StartArray)
                    throw new JsonSerializationException("Expected compact events array.");
                var events = new Event[192];
                for (var i = 0; i < 192; i++) events[i] = new Event();
                while (reader.Read())
                {
                    if (reader.TokenType == JsonToken.EndArray) return events;
                    if (reader.TokenType != JsonToken.StartArray)
                        throw new JsonSerializationException("Expected event tuple.");
                    var idx = ReadIndex(reader, 192);
                    var ev = events[idx];
                    ev.used = ReadU8(reader);
                    ev.token = ReadU64(reader);
                    ev.background = ReadU16(reader);
                    ev.descriptor = ReadU16(reader);
                    ev.word = ReadU16(reader);
                    ev.ordinal = ReadU16(reader);
                    ev.next = ReadU16(reader);
                    ev.weather = ReadU32(reader);
                    ev.lighting = ReadU32(reader);
                    if (!reader.Read()) throw new JsonSerializationException("Unexpected EOF in event tuple.");
                    if (reader.TokenType == JsonToken.EndArray)
                    {
                        ev.wind = null;
                    }
                    else
                    {
                        ev.wind = reader.TokenType == JsonToken.Null ? (uint?)null : ConvertU32(reader);
                        ExpectEndArray(reader);
                    }
                }
                throw new JsonSerializationException("Unterminated compact events array.");
            }

            private static Word[] ReadCompactWords(JsonReader reader)
            {
                if (reader.TokenType != JsonToken.StartArray)
                    throw new JsonSerializationException("Expected compact words array.");
                var words = new Word[1024];
                for (var i = 0; i < 1024; i++) words[i] = new Word();
                while (reader.Read())
                {
                    if (reader.TokenType == JsonToken.EndArray) return words;
                    if (reader.TokenType != JsonToken.StartArray)
                        throw new JsonSerializationException("Expected word tuple.");
                    var idx = ReadIndex(reader, 1024);
                    var wd = words[idx];
                    wd.sequence = ReadU16(reader);
                    wd.value = ReadU16(reader);
                    wd.next = ReadU16(reader);
                    ExpectEndArray(reader);
                }
                throw new JsonSerializationException("Unterminated compact words array.");
            }

            private static Descriptor[] ReadCompactDescriptors(JsonReader reader)
            {
                if (reader.TokenType != JsonToken.StartArray)
                    throw new JsonSerializationException("Expected compact descriptors array.");
                var descriptors = new Descriptor[32];
                for (var i = 0; i < 32; i++)
                    descriptors[i] = new Descriptor { semantic = (byte[])DefaultSemantic.Clone() };
                while (reader.Read())
                {
                    if (reader.TokenType == JsonToken.EndArray) return descriptors;
                    if (reader.TokenType != JsonToken.StartArray)
                        throw new JsonSerializationException("Expected descriptor tuple.");
                    var idx = ReadIndex(reader, 32);
                    var refs = ReadU32(reader);
                    if (!reader.Read() || reader.TokenType != JsonToken.String)
                        throw new JsonSerializationException("Expected base64 semantic string.");
                    byte[] semantic;
                    try { semantic = Convert.FromBase64String((string)reader.Value); }
                    catch (FormatException ex) { throw new JsonSerializationException("Invalid base64 semantic.", ex); }
                    if (semantic.Length != 42)
                        throw new JsonSerializationException("Invalid semantic length: " + semantic.Length);
                    ExpectEndArray(reader);
                    descriptors[idx].references = refs;
                    descriptors[idx].semantic = semantic;
                }
                throw new JsonSerializationException("Unterminated compact descriptors array.");
            }

            private static int ReadIndex(JsonReader reader, int bound)
            {
                if (!reader.Read() || reader.TokenType != JsonToken.Integer)
                    throw new JsonSerializationException("Expected integer index.");
                var value = Convert.ToInt64(reader.Value);
                if (value < 0 || value >= bound)
                    throw new JsonSerializationException("Archive index out of range: " + value);
                return (int)value;
            }

            private static byte ReadU8(JsonReader reader)
            {
                if (!reader.Read() || reader.TokenType != JsonToken.Integer)
                    throw new JsonSerializationException("Expected byte value.");
                try { return Convert.ToByte(reader.Value); }
                catch (OverflowException ex) { throw new JsonSerializationException("Byte overflow.", ex); }
            }

            private static ushort ReadU16(JsonReader reader)
            {
                if (!reader.Read() || reader.TokenType != JsonToken.Integer)
                    throw new JsonSerializationException("Expected ushort value.");
                try { return Convert.ToUInt16(reader.Value); }
                catch (OverflowException ex) { throw new JsonSerializationException("UInt16 overflow.", ex); }
            }

            private static uint ReadU32(JsonReader reader)
            {
                if (!reader.Read()) throw new JsonSerializationException("Unexpected EOF reading uint.");
                return ConvertU32(reader);
            }

            private static uint ConvertU32(JsonReader reader)
            {
                if (reader.TokenType != JsonToken.Integer)
                    throw new JsonSerializationException("Expected uint value.");
                try { return Convert.ToUInt32(reader.Value); }
                catch (OverflowException ex) { throw new JsonSerializationException("UInt32 overflow.", ex); }
            }

            private static ulong ReadU64(JsonReader reader)
            {
                if (!reader.Read() || reader.TokenType != JsonToken.Integer)
                    throw new JsonSerializationException("Expected ulong value.");
                try { return Convert.ToUInt64(reader.Value); }
                catch (OverflowException ex) { throw new JsonSerializationException("UInt64 overflow.", ex); }
            }

            private static void ExpectEndArray(JsonReader reader)
            {
                if (!reader.Read() || reader.TokenType != JsonToken.EndArray)
                    throw new JsonSerializationException("Expected end of compact tuple array.");
            }
        }

        private readonly Snapshot state;
        private LovePlusLoverDateArchive(Snapshot state) { this.state = state; }

        //3a905c/3a8e8c/412ddc constructors. An absent old save does not call this.
        public static LovePlusLoverDateArchive CreateNew()
        {
            return new LovePlusLoverDateArchive(new Snapshot
            {
                events = Enumerable.Range(0,192).Select(_ => new Event()).ToArray(),
                words = Enumerable.Range(0,1024).Select(_ => new Word()).ToArray(),
                descriptors = Enumerable.Range(0,32).Select(_ => new Descriptor { semantic = (byte[])DefaultSemantic.Clone() }).ToArray(),
                event_cursor = new Cursor(), word_cursor = new Cursor { search = None }
            });
        }

        internal static void ValidateSnapshot(Snapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (snapshot.events?.Length != 192 || snapshot.words?.Length != 1024 || snapshot.descriptors?.Length != 32)
                throw new ArgumentException("Incomplete original archive pools.", nameof(snapshot));
            for (var i = 0; i < 192; i++)
                if (snapshot.events[i] == null)
                    throw new ArgumentException("Incomplete original archive pools.", nameof(snapshot));
            for (var i = 0; i < 1024; i++)
                if (snapshot.words[i] == null)
                    throw new ArgumentException("Incomplete original archive pools.", nameof(snapshot));
            for (var i = 0; i < 32; i++)
                if (snapshot.descriptors[i]?.semantic?.Length != 42)
                    throw new ArgumentException("Incomplete original archive pools.", nameof(snapshot));
            ValidateCursor(snapshot.event_cursor, 192);
            ValidateCursor(snapshot.word_cursor, 1024);
        }

        public static LovePlusLoverDateArchive FromSnapshot(Snapshot snapshot)
        {
            ValidateSnapshot(snapshot);
            return new LovePlusLoverDateArchive(Clone(snapshot));
        }

        public Snapshot CaptureSnapshot() => Clone(state);

        //Ordinary ScriptProcess+4c writes the same typed pools as DatePlay,
        //but has no f002 header and does not store a background on native33.
        public void WriteCurrentToken(ulong token)
        {
            var item = ActiveEvent();
            if (item != null) item.token = token;
        }

        public void WriteCurrentEnvironment(uint weather, uint lighting, uint? wind = null)
        {
            var item = ActiveEvent();
            if (item != null) { item.weather = weather; item.lighting = lighting; item.wind = wind; }
        }

        public ushort AppendEvent() => NextEvent();
        public void AppendWord(ushort value) => WriteUShort(value);
        public void WriteCurrentAppearance(byte[] descriptor)
        {
            if (descriptor?.Length != 0x3c) throw new ArgumentException("An actual native Fashion descriptor is required.");
            WriteDescriptor(descriptor, 0);
        }

        //3a47a8 begins a new independent record in the shared pools.
        public ushort BeginRecord()
        {
            var cursor = state.event_cursor;
            var index = FindFree(cursor.search,state.events.Length,i => state.events[i].used == 0);
            if (index == None) return None;
            cursor.previous = None; cursor.current = index; cursor.search = (ushort)((index + 1) % 192);
            cursor.enabled = 1; cursor.ordinal = 0;
            var item = state.events[index]; item.used = 1; item.ordinal = 0; item.next = None; item.wind = null;
            return index;
        }

        /// <summary>3acc68. Inputs are complete observed Date/context owner
        /// images, including producers4f8/4fc/500..509. Callers must not fill
        /// unknown owners with zero. The original clamps Date+328 in place.</summary>
        public void WriteDate(byte[] date, byte[] context, IReadOnlyList<uint?> eventWind = null, uint? initialWind = null)
        {
            if (date == null || date.Length < 0x50a || context == null || context.Length < 0x70)
                throw new ArgumentException("Original Date and context owner images are required.");
            if (context[0x6e] != 0) return;
            var root = ActiveEvent();
            if (root != null) root.wind = initialWind;
            foreach (var word in BuildHeader(date,context)) WriteUShort(word);
            WriteDescriptor(date,0x28);
            var count = U16(date,0x328);
            for (var i = 0; i < count; i++)
            {
                if (NextEvent() == None) return;
                var offset = 0x68 + i * 0x58;
                var item = ActiveEvent();
                if (item != null)
                {
                    item.token = U32(date,offset) | ((ulong)U32(date,offset+4) << 32);
                    item.background = U16(date,offset+8);
                }
                WriteDescriptor(date,offset+0x18);
                if (item != null)
                {
                    item.weather = U32(date,offset+12); item.lighting = U32(date,offset+16);
                    item.wind = eventWind != null && i < eventWind.Count ? eventWind[i] : null;
                }
                WriteUShort(U16(date,offset+20));
            }
        }

        private static IEnumerable<ushort> BuildHeader(byte[] d, byte[] c)
        {
            var values = new List<ushort>(61) { 0xf002,U16(c,0x3c),U16(c,0x44),
                unchecked((ushort)(((uint)c[0x48]<<10)|((uint)(int)(sbyte)c[0x49]<<5)|(uint)(int)(sbyte)c[0x4b])),
                unchecked((ushort)((sbyte)c[0x4c]*60+(sbyte)c[0x4d])),
                (ushort)(c[0x42]*60+c[0x43]),
                (ushort)((d[0x27]<<8)|(c[0x6c]==0?2:0)|(c[0x6d]!=0?1:0)),
                Nibbles(d,0x47c),Nibbles(d,0x46c),U16(d,0x484),U16(c,0x40),
                (ushort)((U32(d,0x454)&15)|((U32(d,0x45c)&15)<<4)),
                (ushort)(d[0x4f8]|((U32(d,0x4fc)&15)<<8)),U16(d,0x3c8),U16(d,0x3dc),
                Bits(d,0x500,10),Bits(d,0x437,16) };
            for (var i=0;i<8;i++) values.Add(U16(d,0x32e+i*2));
            for (var i=0;i<9;i++) values.Add(i==3 ? (ushort)(d[0x4ec]<<8) : U16(d,0x340+i*4));
            for (var i=0;i<10;i++) values.Add(d[0x4e2+i]);
            for (var i=0;i<16;i++) values.Add(U16(d,0x3fe+i*2));
            var count = (ushort)Math.Min((int)U16(d,0x328),8);
            d[0x328]=(byte)count;d[0x329]=(byte)(count>>8);values.Add(count);
            return values;
        }

        private Event ActiveEvent()
        {
            var c=state.event_cursor;
            return c.enabled==0 || c.current==None || state.events[c.current].used==0 ? null : state.events[c.current];
        }

        private ushort NextEvent()
        {
            var c=state.event_cursor;
            if(c.enabled==0 || c.current==None)return None;
            var next=FindFree(c.search,192,i=>state.events[i].used==0);
            if(next==None)return None;
            state.events[c.current].next=next;c.previous=c.current;c.current=next;
            c.search=(ushort)((next+1)%192);c.ordinal++;
            var item=state.events[next];item.ordinal=c.ordinal;item.next=None;item.used=1;item.wind=null;
            return next;
        }

        private void WriteUShort(ushort value)
        {
            var item=ActiveEvent();if(item==null)return;
            var c=state.word_cursor;
            if(item.word==None)
            {
                var start=FindFree(c.search,1024,i=>state.words[i].sequence==None);
                if(start==None)return;
                c.previous=None;c.enabled=1;c.ordinal=0;c.current=start;item.word=start;
            }
            if(c.enabled==0 || c.current==None)return;
            var index=c.current;
            if(c.previous!=None)state.words[c.previous].next=index;
            var word=state.words[index];word.sequence=c.ordinal;word.value=value;word.next=None;
            c.search=(ushort)((index+1)%1024);c.previous=index;
            c.current=FindFree(c.search,1024,i=>state.words[i].sequence==None);c.ordinal++;
        }

        private void WriteDescriptor(byte[] source,int offset)
        {
            var item=ActiveEvent();if(item==null || item.descriptor!=None)return;
            var semantic=new byte[42];
            for(var i=0;i<4;i++)Array.Copy(source,offset+12+i*4,semantic,i*3,3);
            Array.Copy(source,offset+0x1c,semantic,12,30);
            var free=None;
            for(ushort i=0;i<32;i++)
            {
                var entry=state.descriptors[i];
                if(entry.semantic.SequenceEqual(semantic))
                { if(entry.references<None)entry.references++;item.descriptor=i;return; }
                if(free==None && entry.references==0)free=i;
            }
            if(free==None)return;
            state.descriptors[free].semantic=semantic;state.descriptors[free].references++;
            item.descriptor=free;
        }

        //3a3b38 reads the current owner's primary cursor. Live captures keep
        //both pool modes in writing state: do not build/select a replay copy
        //to service1054, since that would manufacture a readable cursor.
        public bool ReadCurrentWord(ref ushort value)
        {
            var events = state.event_cursor;
            var words = state.word_cursor;
            if (events.enabled != 0 || events.current == None || words.enabled != 0 || words.current == None)
                return false;
            if (events.current >= 192 || words.current >= 1024)
                throw new FormatException("Invalid current primary archive cursor.");
            var word = state.words[words.current];
            value = word.value;
            words.previous = words.current;
            words.current = word.next;
            return words.current != None;
        }

        //Replay adapters traverse actual linked streams, not reconstructed Date state.
        public IReadOnlyList<ushort> ReadWords(ushort eventIndex)
        {
            if(eventIndex>=192 || state.events[eventIndex].used==0)throw new ArgumentOutOfRangeException(nameof(eventIndex));
            var result=new List<ushort>();var index=state.events[eventIndex].word;
            var visited=new HashSet<ushort>();
            while(index!=None)
            {
                if(index>=1024 || !visited.Add(index))throw new InvalidOperationException("Corrupt archive word chain.");
                result.Add(state.words[index].value);index=state.words[index].next;
            }
            return result;
        }

        public IReadOnlyList<ushort> ReadEvents(ushort first)
        {
            var result=new List<ushort>();var index=first;var visited=new HashSet<ushort>();
            while(index!=None)
            {
                if(index>=192 || !visited.Add(index) || state.events[index].used==0)
                    throw new InvalidOperationException("Corrupt archive event chain.");
                result.Add(index);index=state.events[index].next;
            }
            return result;
        }

        private static ushort FindFree(int start,int size,Func<int,bool> free)
        {
            if (start == None)
            {
                //Original3a3bdc's uninitialized search begins its second pass
                //at0. It is valid while a real free record exists. A full pool
                //with this sentinel would walk outside the native array; do
                //not turn that unsupported input into a guessed success/EOF.
                for (var i = 0; i < size; i++) if (free(i)) return (ushort)i;
                throw new InvalidOperationException("Original uninitialized archive search has no in-range free record.");
            }
            for(var i=start;i<size;i++)if(free(i))return (ushort)i;
            for(var i=0;i<start;i++)if(free(i))return (ushort)i;
            return None;
        }
        private static ushort U16(byte[] b,int o)=>(ushort)(b[o]|b[o+1]<<8);
        private static uint U32(byte[] b,int o)=>(uint)(b[o]|b[o+1]<<8|b[o+2]<<16|b[o+3]<<24);
        private static ushort Nibbles(byte[] b,int o)=>(ushort)((U16(b,o)&15)|((U16(b,o+2)&15)<<4)|((U16(b,o+4)&15)<<8)|(U16(b,o+6)<<12));
        private static ushort Bits(byte[] b,int o,int count)
        { var result=0;for(var i=0;i<count;i++)if(b[o+i]!=0)result|=1<<i;return (ushort)result; }
        private static void ValidateCursor(Cursor c,int size)
        {
            if(c==null || (c.search!=None && c.search>=size) || (c.current!=None && c.current>=size) || (c.previous!=None && c.previous>=size))
                throw new ArgumentException("Invalid archive cursor.");
        }
        internal static Snapshot Clone(Snapshot s)
        {
            var events = new Event[s.events.Length];
            for (var i = 0; i < events.Length; i++)
            {
                var e = s.events[i];
                events[i] = new Event
                {
                    used = e.used, token = e.token, background = e.background, descriptor = e.descriptor,
                    word = e.word, ordinal = e.ordinal, next = e.next, weather = e.weather,
                    lighting = e.lighting, wind = e.wind
                };
            }
            var words = new Word[s.words.Length];
            for (var i = 0; i < words.Length; i++)
            {
                var w = s.words[i];
                words[i] = new Word { sequence = w.sequence, value = w.value, next = w.next };
            }
            var descriptors = new Descriptor[s.descriptors.Length];
            for (var i = 0; i < descriptors.Length; i++)
            {
                var d = s.descriptors[i];
                descriptors[i] = new Descriptor { references = d.references, semantic = (byte[])d.semantic.Clone() };
            }
            return new Snapshot
            {
                events = events,
                words = words,
                descriptors = descriptors,
                event_cursor = Clone(s.event_cursor),
                word_cursor = Clone(s.word_cursor)
            };
        }
        private static Cursor Clone(Cursor c)=>new Cursor{previous=c.previous,current=c.current,search=c.search,ordinal=c.ordinal,enabled=c.enabled};
    }
}
