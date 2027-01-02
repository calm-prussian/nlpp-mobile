using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class ScenarioIrDocument
    {
        public string schema;
        public string source;
        public string source_format;
        public ScenarioObjectIr[] objects = Array.Empty<ScenarioObjectIr>();

        public static ScenarioIrDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("Scenario IR JSON is empty.", nameof(json));
            }

            var document = LovePlus.Content.LovePlusCatalogJson.Deserialize<ScenarioIrDocument>(json);
            if (document == null || document.schema != "loveplus-scenario-ir-v6")
            {
                throw new FormatException($"Unsupported Scenario IR schema: {document?.schema ?? "<missing>"}");
            }

            document.objects ??= Array.Empty<ScenarioObjectIr>();
            return document;
        }

        public ScenarioObjectIr RequireObject(int objectIndex)
        {
            foreach (var candidate in objects)
            {
                if (candidate != null && candidate.index == objectIndex)
                {
                    return candidate;
                }
            }

            throw new FormatException($"Scenario IR object {objectIndex} was not found.");
        }
    }

    [Serializable]
    public sealed class ScenarioObjectIr
    {
        public int index;
        public int local_storage_size;
        public ScenarioLocalDescriptor[] auxiliary_descriptors = Array.Empty<ScenarioLocalDescriptor>();
        public ScenarioLocalDescriptor[] local_descriptors = Array.Empty<ScenarioLocalDescriptor>();
        public ScenarioDispatchRoute route;
        public ScenarioEntryPoint[] entry_points = Array.Empty<ScenarioEntryPoint>();
        public ScenarioBasicBlock[] blocks = Array.Empty<ScenarioBasicBlock>();
        [NonSerialized] private string cachedDiagnosticLabel;

        public string DiagnosticLabel => cachedDiagnosticLabel ??=
            route != null ? "0x" + route.Key.ToString("x16", System.Globalization.CultureInfo.InvariantCulture) : "obj";

        public ScenarioEntryPoint RequireEntryBySelector(int selector)
        {
            foreach (var entry in entry_points ?? Array.Empty<ScenarioEntryPoint>())
            {
                if (entry != null && entry.selector == selector)
                {
                    return entry;
                }
            }

            throw new FormatException($"Scenario object {index} has no entry selector {selector}.");
        }
    }

    [Serializable]
    public sealed class ScenarioLocalDescriptor
    {
        public int index;
        public int descriptor_type;
        public uint value;
    }

    [Serializable]
    public sealed class ScenarioDispatchRoute
    {
        public uint dispatch_route_high;
        public uint dispatch_route_low;

        public ulong Key => ((ulong)dispatch_route_high << 32) | dispatch_route_low;
    }

    [Serializable]
    public sealed class ScenarioEntryPoint
    {
        public int index;
        public int selector;
        public string target;
        public int code_offset;
    }

    [Serializable]
    public sealed class ScenarioBasicBlock
    {
        public string label;
        public int offset;
        public ScenarioOperation[] operations = Array.Empty<ScenarioOperation>();
        public ScenarioBlockState state_out;
        public ScenarioTerminator terminator;
    }

    [Serializable]
    public sealed class ScenarioBlockState
    {
        public ScenarioExpression accumulator;
        public ScenarioExpression condition_flag;
    }

    [Serializable]
    public sealed class ScenarioOperation
    {
        public string op;
        public long function_id;
        public string function;
        public int argument_count;
        public ScenarioArgument[] arguments = Array.Empty<ScenarioArgument>();
        public int[] source_offsets = Array.Empty<int>();

        public string domain;
        public int slot;
        public ScenarioExpression value;

        public int dispatch_id;
        public int[] dispatch_ids = Array.Empty<int>();
        public string token_hex;
        public uint target_route_high;
        public uint target_route_low;
        public int entry_selector;
        public int count;
    }

    [Serializable]
    public sealed class ScenarioArgument
    {
        public int push_index;
        public ScenarioExpression value;
    }

    [Serializable]
    public sealed class ScenarioTerminator
    {
        public string op;
        public string target;
        public int target_offset;
        public string fallthrough;
        public int fallthrough_offset;
        public string sense;
        public ScenarioExpression condition;
        public ScenarioExpression value;
    }

    [Serializable]
    public sealed class ScenarioExpression
    {
        public string kind;
        // Scenario IR uses "value" both for a constant scalar and for the
        // nested operand of a truthy expression. Keep the lossless JSON token.
        public JToken value;
        [NonSerialized] internal bool has_int_value;
        [NonSerialized] internal long int_value;
        [NonSerialized] internal ScenarioExpression nested_value;
        public int source_offset;
        public string domain;
        public int slot;
        public string name;
        public string operation;
        public string @operator;
        public ScenarioExpression operand;
        public ScenarioExpression left;
        public ScenarioExpression right;
    }

    /// <summary>
    /// Compact string-pooled binary Scenario IR codec (magic "LPIR", version 1).
    /// Eliminates runtime GZip decompression, JSON lexing, and per-constant JToken
    /// heap allocations while preserving 100% of ScenarioIrDocument semantics.
    /// </summary>
    public static class ScenarioBinaryIrCodec
    {
        public const uint Magic = 0x5249504Cu; // "LPIR" little-endian
        public const ushort Version = 1;

        public static bool HasValidHeader(byte[] bytes) =>
            bytes != null && bytes.Length >= 8 &&
            bytes[0] == (byte)'L' && bytes[1] == (byte)'P' &&
            bytes[2] == (byte)'I' && bytes[3] == (byte)'R' &&
            (ushort)(bytes[4] | (bytes[5] << 8)) == Version;

        public static byte[] Encode(ScenarioIrDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            using var memory = new MemoryStream(4096);
            WriteTo(memory, document);
            return memory.ToArray();
        }

        public static void WriteTo(Stream stream, ScenarioIrDocument document)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (document == null) throw new ArgumentNullException(nameof(document));

            var pool = new StringPool();
            var objects = document.objects ?? Array.Empty<ScenarioObjectIr>();
            var objectPayloads = new byte[objects.Length][];

            // Pass 1: encode object payloads so the string pool collects every string.
            pool.Intern(document.source);
            pool.Intern(document.source_format);
            for (var i = 0; i < objects.Length; i++)
            {
                using var objStream = new MemoryStream(512);
                using var objWriter = new BinaryWriter(objStream, Encoding.UTF8, leaveOpen: true);
                WriteObject(objWriter, objects[i], pool);
                objWriter.Flush();
                objectPayloads[i] = objStream.ToArray();
            }

            // Pass 2: write header, string pool, metadata, directory table, and object payloads.
            using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            writer.Write(Magic);
            writer.Write(Version);
            writer.Write((ushort)0); // flags

            var strings = pool.Strings;
            WriteVarUInt(writer, (uint)strings.Count);
            for (var i = 0; i < strings.Count; i++)
            {
                var utf8 = Encoding.UTF8.GetBytes(strings[i]);
                WriteVarUInt(writer, (uint)utf8.Length);
                writer.Write(utf8);
            }

            WriteVarUInt(writer, pool.Ref(document.source));
            WriteVarUInt(writer, pool.Ref(document.source_format));
            WriteVarUInt(writer, (uint)objects.Length);

            uint runningOffset = 0;
            for (var i = 0; i < objects.Length; i++)
            {
                var obj = objects[i];
                writer.Write(obj?.index ?? -1);
                var hasRoute = obj?.route != null;
                writer.Write(hasRoute ? (byte)1 : (byte)0);
                writer.Write(hasRoute ? obj.route.dispatch_route_high : 0u);
                writer.Write(hasRoute ? obj.route.dispatch_route_low : 0u);
                writer.Write(runningOffset);
                var len = (uint)objectPayloads[i].Length;
                writer.Write(len);
                runningOffset += len;
            }

            for (var i = 0; i < objectPayloads.Length; i++)
            {
                writer.Write(objectPayloads[i]);
            }
            writer.Flush();
        }

        public static ScenarioIrDocument Decode(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            using var memory = new MemoryStream(bytes, writable: false);
            return Decode(memory);
        }

        public static ScenarioIrDocument Decode(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            var magic = reader.ReadUInt32();
            if (magic != Magic)
                throw new FormatException($"Invalid binary Scenario IR magic: 0x{magic:x8}");
            var version = reader.ReadUInt16();
            if (version != Version)
                throw new FormatException($"Unsupported binary Scenario IR version: {version}");
            _ = reader.ReadUInt16(); // flags

            var stringCount = checked((int)ReadVarUInt(reader));
            var pool = new string[stringCount];
            for (var i = 0; i < stringCount; i++)
            {
                var len = checked((int)ReadVarUInt(reader));
                pool[i] = len == 0 ? string.Empty : Encoding.UTF8.GetString(reader.ReadBytes(len));
            }

            var doc = new ScenarioIrDocument
            {
                schema = "loveplus-scenario-ir-v6",
                source = ReadString(reader, pool),
                source_format = ReadString(reader, pool)
            };

            var objectCount = checked((int)ReadVarUInt(reader));
            // Skip directory table when decoding the full document sequentially.
            var dirBytes = checked(objectCount * 21);
            if (stream.CanSeek) stream.Seek(dirBytes, SeekOrigin.Current);
            else reader.ReadBytes(dirBytes);

            var objects = new ScenarioObjectIr[objectCount];
            for (var i = 0; i < objectCount; i++)
            {
                objects[i] = ReadObject(reader, pool);
            }
            doc.objects = objects;
            return doc;
        }

        private sealed class StringPool
        {
            private readonly Dictionary<string, uint> lookup = new Dictionary<string, uint>(StringComparer.Ordinal);
            public readonly List<string> Strings = new List<string>(256);

            public uint Intern(string value)
            {
                if (value == null) return 0u;
                if (lookup.TryGetValue(value, out var existing)) return existing;
                var id = (uint)(Strings.Count + 1);
                Strings.Add(value);
                lookup.Add(value, id);
                return id;
            }

            public uint Ref(string value) => Intern(value);
        }

        private static void WriteVarUInt(BinaryWriter writer, uint value)
        {
            while (value >= 0x80u)
            {
                writer.Write((byte)((value & 0x7Fu) | 0x80u));
                value >>= 7;
            }
            writer.Write((byte)value);
        }

        private static uint ReadVarUInt(BinaryReader reader)
        {
            uint result = 0;
            var shift = 0;
            while (true)
            {
                var b = reader.ReadByte();
                result |= (uint)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return result;
                shift += 7;
                if (shift > 35) throw new FormatException("Corrupt varint in binary Scenario IR.");
            }
        }

        private static void WriteVarInt(BinaryWriter writer, int value)
        {
            var zigzag = (uint)((value << 1) ^ (value >> 31));
            WriteVarUInt(writer, zigzag);
        }

        private static int ReadVarInt(BinaryReader reader)
        {
            var zigzag = ReadVarUInt(reader);
            return (int)((zigzag >> 1) ^ (uint)-(int)(zigzag & 1u));
        }

        private static void WriteVarLong(BinaryWriter writer, long value)
        {
            var zigzag = (ulong)((value << 1) ^ (value >> 63));
            while (zigzag >= 0x80ul)
            {
                writer.Write((byte)((zigzag & 0x7Ful) | 0x80ul));
                zigzag >>= 7;
            }
            writer.Write((byte)zigzag);
        }

        private static long ReadVarLong(BinaryReader reader)
        {
            ulong zigzag = 0;
            var shift = 0;
            while (true)
            {
                var b = reader.ReadByte();
                zigzag |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
                if (shift > 70) throw new FormatException("Corrupt varlong in binary Scenario IR.");
            }
            return (long)(zigzag >> 1) ^ -(long)(zigzag & 1ul);
        }

        private static string ReadString(BinaryReader reader, string[] pool)
        {
            var index = ReadVarUInt(reader);
            if (index == 0) return null;
            return pool[checked((int)(index - 1))];
        }

        private static void WriteObject(BinaryWriter writer, ScenarioObjectIr obj, StringPool pool)
        {
            if (obj == null)
            {
                writer.Write((byte)0);
                return;
            }
            writer.Write((byte)1);
            WriteVarInt(writer, obj.index);
            WriteVarInt(writer, obj.local_storage_size);
            if (obj.route != null)
            {
                writer.Write((byte)1);
                writer.Write(obj.route.dispatch_route_high);
                writer.Write(obj.route.dispatch_route_low);
            }
            else writer.Write((byte)0);

            WriteDescriptors(writer, obj.auxiliary_descriptors);
            WriteDescriptors(writer, obj.local_descriptors);

            var entries = obj.entry_points ?? Array.Empty<ScenarioEntryPoint>();
            WriteVarUInt(writer, (uint)entries.Length);
            for (var i = 0; i < entries.Length; i++)
            {
                var ep = entries[i];
                if (ep == null) { writer.Write((byte)0); continue; }
                writer.Write((byte)1);
                WriteVarInt(writer, ep.index);
                WriteVarInt(writer, ep.selector);
                WriteVarUInt(writer, pool.Ref(ep.target));
                WriteVarInt(writer, ep.code_offset);
            }

            var blocks = obj.blocks ?? Array.Empty<ScenarioBasicBlock>();
            WriteVarUInt(writer, (uint)blocks.Length);
            for (var i = 0; i < blocks.Length; i++)
                WriteBlock(writer, blocks[i], pool);
        }

        private static ScenarioObjectIr ReadObject(BinaryReader reader, string[] pool)
        {
            if (reader.ReadByte() == 0) return null;
            var obj = new ScenarioObjectIr
            {
                index = ReadVarInt(reader),
                local_storage_size = ReadVarInt(reader)
            };
            if (reader.ReadByte() != 0)
            {
                obj.route = new ScenarioDispatchRoute
                {
                    dispatch_route_high = reader.ReadUInt32(),
                    dispatch_route_low = reader.ReadUInt32()
                };
            }
            obj.auxiliary_descriptors = ReadDescriptors(reader);
            obj.local_descriptors = ReadDescriptors(reader);

            var entryCount = checked((int)ReadVarUInt(reader));
            if (entryCount > 0)
            {
                var entries = new ScenarioEntryPoint[entryCount];
                for (var i = 0; i < entryCount; i++)
                {
                    if (reader.ReadByte() == 0) continue;
                    entries[i] = new ScenarioEntryPoint
                    {
                        index = ReadVarInt(reader),
                        selector = ReadVarInt(reader),
                        target = ReadString(reader, pool),
                        code_offset = ReadVarInt(reader)
                    };
                }
                obj.entry_points = entries;
            }

            var blockCount = checked((int)ReadVarUInt(reader));
            if (blockCount > 0)
            {
                var blocks = new ScenarioBasicBlock[blockCount];
                for (var i = 0; i < blockCount; i++)
                    blocks[i] = ReadBlock(reader, pool);
                obj.blocks = blocks;
            }
            return obj;
        }

        private static void WriteDescriptors(BinaryWriter writer, ScenarioLocalDescriptor[] descriptors)
        {
            var items = descriptors ?? Array.Empty<ScenarioLocalDescriptor>();
            WriteVarUInt(writer, (uint)items.Length);
            for (var i = 0; i < items.Length; i++)
            {
                var d = items[i];
                if (d == null) { writer.Write((byte)0); continue; }
                writer.Write((byte)1);
                WriteVarInt(writer, d.index);
                WriteVarInt(writer, d.descriptor_type);
                WriteVarUInt(writer, d.value);
            }
        }

        private static ScenarioLocalDescriptor[] ReadDescriptors(BinaryReader reader)
        {
            var count = checked((int)ReadVarUInt(reader));
            if (count == 0) return Array.Empty<ScenarioLocalDescriptor>();
            var items = new ScenarioLocalDescriptor[count];
            for (var i = 0; i < count; i++)
            {
                if (reader.ReadByte() == 0) continue;
                items[i] = new ScenarioLocalDescriptor
                {
                    index = ReadVarInt(reader),
                    descriptor_type = ReadVarInt(reader),
                    value = ReadVarUInt(reader)
                };
            }
            return items;
        }

        private static void WriteBlock(BinaryWriter writer, ScenarioBasicBlock block, StringPool pool)
        {
            if (block == null) { writer.Write((byte)0); return; }
            writer.Write((byte)1);
            WriteVarUInt(writer, pool.Ref(block.label));
            WriteVarInt(writer, block.offset);

            var ops = block.operations ?? Array.Empty<ScenarioOperation>();
            WriteVarUInt(writer, (uint)ops.Length);
            for (var i = 0; i < ops.Length; i++)
                WriteOperation(writer, ops[i], pool);

            if (block.state_out != null)
            {
                writer.Write((byte)1);
                WriteExpression(writer, block.state_out.accumulator, pool);
                WriteExpression(writer, block.state_out.condition_flag, pool);
            }
            else writer.Write((byte)0);

            WriteTerminator(writer, block.terminator, pool);
        }

        private static ScenarioBasicBlock ReadBlock(BinaryReader reader, string[] pool)
        {
            if (reader.ReadByte() == 0) return null;
            var block = new ScenarioBasicBlock
            {
                label = ReadString(reader, pool),
                offset = ReadVarInt(reader)
            };
            var opCount = checked((int)ReadVarUInt(reader));
            if (opCount > 0)
            {
                var ops = new ScenarioOperation[opCount];
                for (var i = 0; i < opCount; i++)
                    ops[i] = ReadOperation(reader, pool);
                block.operations = ops;
            }
            if (reader.ReadByte() != 0)
            {
                block.state_out = new ScenarioBlockState
                {
                    accumulator = ReadExpression(reader, pool),
                    condition_flag = ReadExpression(reader, pool)
                };
            }
            block.terminator = ReadTerminator(reader, pool);
            return block;
        }

        private static void WriteOperation(BinaryWriter writer, ScenarioOperation op, StringPool pool)
        {
            if (op == null) { writer.Write((ushort)0); return; }
            ushort mask = 1; // bit 0: non-null
            if (op.function_id != 0) mask |= 1 << 1;
            if (op.function != null) mask |= 1 << 2;
            if (op.argument_count != 0) mask |= 1 << 3;
            if (op.arguments != null && op.arguments.Length > 0) mask |= 1 << 4;
            if (op.source_offsets != null && op.source_offsets.Length > 0) mask |= 1 << 5;
            if (op.domain != null) mask |= 1 << 6;
            if (op.slot != 0) mask |= 1 << 7;
            if (op.value != null) mask |= 1 << 8;
            if (op.dispatch_id != 0) mask |= 1 << 9;
            if (op.dispatch_ids != null && op.dispatch_ids.Length > 0) mask |= 1 << 10;
            if (op.token_hex != null) mask |= 1 << 11;
            if (op.target_route_high != 0 || op.target_route_low != 0) mask |= 1 << 12;
            if (op.entry_selector != 0) mask |= 1 << 13;
            if (op.count != 0) mask |= 1 << 14;

            writer.Write(mask);
            WriteVarUInt(writer, pool.Ref(op.op));
            if ((mask & (1 << 1)) != 0) WriteVarLong(writer, op.function_id);
            if ((mask & (1 << 2)) != 0) WriteVarUInt(writer, pool.Ref(op.function));
            if ((mask & (1 << 3)) != 0) WriteVarInt(writer, op.argument_count);
            if ((mask & (1 << 4)) != 0)
            {
                WriteVarUInt(writer, (uint)op.arguments.Length);
                for (var i = 0; i < op.arguments.Length; i++)
                {
                    var arg = op.arguments[i];
                    if (arg == null) { writer.Write((byte)0); continue; }
                    writer.Write((byte)1);
                    WriteVarInt(writer, arg.push_index);
                    WriteExpression(writer, arg.value, pool);
                }
            }
            if ((mask & (1 << 5)) != 0)
            {
                WriteVarUInt(writer, (uint)op.source_offsets.Length);
                for (var i = 0; i < op.source_offsets.Length; i++) WriteVarInt(writer, op.source_offsets[i]);
            }
            if ((mask & (1 << 6)) != 0) WriteVarUInt(writer, pool.Ref(op.domain));
            if ((mask & (1 << 7)) != 0) WriteVarInt(writer, op.slot);
            if ((mask & (1 << 8)) != 0) WriteExpression(writer, op.value, pool);
            if ((mask & (1 << 9)) != 0) WriteVarInt(writer, op.dispatch_id);
            if ((mask & (1 << 10)) != 0)
            {
                WriteVarUInt(writer, (uint)op.dispatch_ids.Length);
                for (var i = 0; i < op.dispatch_ids.Length; i++) WriteVarInt(writer, op.dispatch_ids[i]);
            }
            if ((mask & (1 << 11)) != 0) WriteVarUInt(writer, pool.Ref(op.token_hex));
            if ((mask & (1 << 12)) != 0)
            {
                writer.Write(op.target_route_high);
                writer.Write(op.target_route_low);
            }
            if ((mask & (1 << 13)) != 0) WriteVarInt(writer, op.entry_selector);
            if ((mask & (1 << 14)) != 0) WriteVarInt(writer, op.count);
        }

        private static ScenarioOperation ReadOperation(BinaryReader reader, string[] pool)
        {
            var mask = reader.ReadUInt16();
            if ((mask & 1) == 0) return null;
            var op = new ScenarioOperation { op = ReadString(reader, pool) };
            if ((mask & (1 << 1)) != 0) op.function_id = ReadVarLong(reader);
            if ((mask & (1 << 2)) != 0) op.function = ReadString(reader, pool);
            if ((mask & (1 << 3)) != 0) op.argument_count = ReadVarInt(reader);
            if ((mask & (1 << 4)) != 0)
            {
                var count = checked((int)ReadVarUInt(reader));
                var args = new ScenarioArgument[count];
                for (var i = 0; i < count; i++)
                {
                    if (reader.ReadByte() == 0) continue;
                    args[i] = new ScenarioArgument
                    {
                        push_index = ReadVarInt(reader),
                        value = ReadExpression(reader, pool)
                    };
                }
                op.arguments = args;
            }
            if ((mask & (1 << 5)) != 0)
            {
                var count = checked((int)ReadVarUInt(reader));
                var offsets = new int[count];
                for (var i = 0; i < count; i++) offsets[i] = ReadVarInt(reader);
                op.source_offsets = offsets;
            }
            if ((mask & (1 << 6)) != 0) op.domain = ReadString(reader, pool);
            if ((mask & (1 << 7)) != 0) op.slot = ReadVarInt(reader);
            if ((mask & (1 << 8)) != 0) op.value = ReadExpression(reader, pool);
            if ((mask & (1 << 9)) != 0) op.dispatch_id = ReadVarInt(reader);
            if ((mask & (1 << 10)) != 0)
            {
                var count = checked((int)ReadVarUInt(reader));
                var ids = new int[count];
                for (var i = 0; i < count; i++) ids[i] = ReadVarInt(reader);
                op.dispatch_ids = ids;
            }
            if ((mask & (1 << 11)) != 0) op.token_hex = ReadString(reader, pool);
            if ((mask & (1 << 12)) != 0)
            {
                op.target_route_high = reader.ReadUInt32();
                op.target_route_low = reader.ReadUInt32();
            }
            if ((mask & (1 << 13)) != 0) op.entry_selector = ReadVarInt(reader);
            if ((mask & (1 << 14)) != 0) op.count = ReadVarInt(reader);
            return op;
        }

        private static void WriteTerminator(BinaryWriter writer, ScenarioTerminator term, StringPool pool)
        {
            if (term == null) { writer.Write((byte)0); return; }
            byte mask = 1;
            if (term.target != null) mask |= 1 << 1;
            if (term.target_offset != 0) mask |= 1 << 2;
            if (term.fallthrough != null) mask |= 1 << 3;
            if (term.fallthrough_offset != 0) mask |= 1 << 4;
            if (term.sense != null) mask |= 1 << 5;
            if (term.condition != null) mask |= 1 << 6;
            if (term.value != null) mask |= 1 << 7;
            writer.Write(mask);
            WriteVarUInt(writer, pool.Ref(term.op));
            if ((mask & (1 << 1)) != 0) WriteVarUInt(writer, pool.Ref(term.target));
            if ((mask & (1 << 2)) != 0) WriteVarInt(writer, term.target_offset);
            if ((mask & (1 << 3)) != 0) WriteVarUInt(writer, pool.Ref(term.fallthrough));
            if ((mask & (1 << 4)) != 0) WriteVarInt(writer, term.fallthrough_offset);
            if ((mask & (1 << 5)) != 0) WriteVarUInt(writer, pool.Ref(term.sense));
            if ((mask & (1 << 6)) != 0) WriteExpression(writer, term.condition, pool);
            if ((mask & (1 << 7)) != 0) WriteExpression(writer, term.value, pool);
        }

        private static ScenarioTerminator ReadTerminator(BinaryReader reader, string[] pool)
        {
            var mask = reader.ReadByte();
            if ((mask & 1) == 0) return null;
            var term = new ScenarioTerminator { op = ReadString(reader, pool) };
            if ((mask & (1 << 1)) != 0) term.target = ReadString(reader, pool);
            if ((mask & (1 << 2)) != 0) term.target_offset = ReadVarInt(reader);
            if ((mask & (1 << 3)) != 0) term.fallthrough = ReadString(reader, pool);
            if ((mask & (1 << 4)) != 0) term.fallthrough_offset = ReadVarInt(reader);
            if ((mask & (1 << 5)) != 0) term.sense = ReadString(reader, pool);
            if ((mask & (1 << 6)) != 0) term.condition = ReadExpression(reader, pool);
            if ((mask & (1 << 7)) != 0) term.value = ReadExpression(reader, pool);
            return term;
        }

        private static void WriteExpression(BinaryWriter writer, ScenarioExpression expr, StringPool pool)
        {
            if (expr == null) { writer.Write((ushort)0); return; }
            byte valueKind = 0; // 0=none, 1=int64, 2=nestedExpr
            long intVal = 0;
            ScenarioExpression nestedExpr = null;
            if (expr.has_int_value)
            {
                valueKind = 1;
                intVal = expr.int_value;
            }
            else if (expr.nested_value != null)
            {
                valueKind = 2;
                nestedExpr = expr.nested_value;
            }
            else if (expr.value != null && expr.value.Type != JTokenType.Null)
            {
                if (expr.value.Type == JTokenType.Object)
                {
                    valueKind = 2;
                    nestedExpr = expr.value.ToObject<ScenarioExpression>();
                }
                else
                {
                    valueKind = 1;
                    intVal = expr.value.Value<long>();
                }
            }

            ushort mask = 1;
            if (valueKind == 1) mask |= 1 << 1;
            else if (valueKind == 2) mask |= 1 << 2;
            if (expr.source_offset != 0) mask |= 1 << 3;
            if (expr.domain != null) mask |= 1 << 4;
            if (expr.slot != 0) mask |= 1 << 5;
            if (expr.name != null) mask |= 1 << 6;
            if (expr.operation != null) mask |= 1 << 7;
            if (expr.@operator != null) mask |= 1 << 8;
            if (expr.operand != null) mask |= 1 << 9;
            if (expr.left != null) mask |= 1 << 10;
            if (expr.right != null) mask |= 1 << 11;

            writer.Write(mask);
            WriteVarUInt(writer, pool.Ref(expr.kind));
            if (valueKind == 1) WriteVarLong(writer, intVal);
            else if (valueKind == 2) WriteExpression(writer, nestedExpr, pool);
            if ((mask & (1 << 3)) != 0) WriteVarInt(writer, expr.source_offset);
            if ((mask & (1 << 4)) != 0) WriteVarUInt(writer, pool.Ref(expr.domain));
            if ((mask & (1 << 5)) != 0) WriteVarInt(writer, expr.slot);
            if ((mask & (1 << 6)) != 0) WriteVarUInt(writer, pool.Ref(expr.name));
            if ((mask & (1 << 7)) != 0) WriteVarUInt(writer, pool.Ref(expr.operation));
            if ((mask & (1 << 8)) != 0) WriteVarUInt(writer, pool.Ref(expr.@operator));
            if ((mask & (1 << 9)) != 0) WriteExpression(writer, expr.operand, pool);
            if ((mask & (1 << 10)) != 0) WriteExpression(writer, expr.left, pool);
            if ((mask & (1 << 11)) != 0) WriteExpression(writer, expr.right, pool);
        }

        private static ScenarioExpression ReadExpression(BinaryReader reader, string[] pool)
        {
            var mask = reader.ReadUInt16();
            if ((mask & 1) == 0) return null;
            var expr = new ScenarioExpression { kind = ReadString(reader, pool) };
            if ((mask & (1 << 1)) != 0)
            {
                expr.has_int_value = true;
                expr.int_value = ReadVarLong(reader);
            }
            else if ((mask & (1 << 2)) != 0)
            {
                expr.nested_value = ReadExpression(reader, pool);
            }
            if ((mask & (1 << 3)) != 0) expr.source_offset = ReadVarInt(reader);
            if ((mask & (1 << 4)) != 0) expr.domain = ReadString(reader, pool);
            if ((mask & (1 << 5)) != 0) expr.slot = ReadVarInt(reader);
            if ((mask & (1 << 6)) != 0) expr.name = ReadString(reader, pool);
            if ((mask & (1 << 7)) != 0) expr.operation = ReadString(reader, pool);
            if ((mask & (1 << 8)) != 0) expr.@operator = ReadString(reader, pool);
            if ((mask & (1 << 9)) != 0) expr.operand = ReadExpression(reader, pool);
            if ((mask & (1 << 10)) != 0) expr.left = ReadExpression(reader, pool);
            if ((mask & (1 << 11)) != 0) expr.right = ReadExpression(reader, pool);
            return expr;
        }
    }
}
