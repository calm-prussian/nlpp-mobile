using System;
using System.IO;
using System.Linq;
using System.Text;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ModelDebugIdentitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_MODEL_DEBUG_IDENTITY_OK: file/packed JSON, fresh owners, sparse BIN and strict region/header/chunk bounds");
        }

        public static void RunAll()
        {
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-model-identity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var path = Path.Combine(directory, "model-store.bin");
                var glb = Glb();
                var prefix = Enumerable.Repeat((byte)0xa5, 37).ToArray();
                var suffix = Enumerable.Repeat((byte)0x5a, 41).ToArray();
                File.WriteAllBytes(path, prefix.Concat(glb).Concat(suffix).ToArray());
                var packed = Asset(path, prefix.Length, glb.Length);
                CheckIdentity(packed.ReadIdentity());
                Require(packed.ReadModelBytes().SequenceEqual(glb), "Existing packed model reads changed.");
                var first = packed.ReadIdentity();
                first["nodes"][0]["extras"]["globalBoneId"] = -1;
                CheckIdentity(packed.ReadIdentity());
                Require(!ReferenceEquals(first, packed.ReadIdentity()), "Identity reader reused a mutable document.");

                foreach (var region in new[]
                {
                    Tuple.Create(-1L, glb.Length), Tuple.Create(long.MaxValue, glb.Length),
                    Tuple.Create((long)prefix.Length, -1), Tuple.Create((long)prefix.Length, 0),
                    Tuple.Create((long)prefix.Length, 19), Tuple.Create((long)prefix.Length + 1, glb.Length),
                    Tuple.Create((long)prefix.Length, glb.Length - 1), Tuple.Create((long)prefix.Length, glb.Length + 1),
                    Tuple.Create((long)prefix.Length, int.MaxValue)
                }) Reject(() => Asset(path, region.Item1, region.Item2).ReadIdentity());

                File.WriteAllBytes(path, glb);
                CheckIdentity(Asset(path, 0, 0).ReadIdentity());
                Require(Asset(path, 0, 0).ReadModelBytes().SequenceEqual(glb), "Existing file model reads changed.");
                foreach (var header in new[]
                {
                    Tuple.Create(0, 0u), Tuple.Create(4, 1u),
                    Tuple.Create(8, (uint)glb.Length - 4), Tuple.Create(8, uint.MaxValue),
                    Tuple.Create(12, 0u), Tuple.Create(12, 1u), Tuple.Create(12, uint.MaxValue),
                    Tuple.Create(12, 64u * 1024 * 1024 + 4), Tuple.Create(12, (uint)glb.Length - 19),
                    Tuple.Create(16, 0x004e4942u)
                })
                {
                    var invalid = (byte[])glb.Clone();
                    using (var writer = new BinaryWriter(new MemoryStream(invalid, true)))
                    {
                        writer.BaseStream.Position = header.Item1;
                        writer.Write(header.Item2);
                    }
                    File.WriteAllBytes(path, invalid);
                    Reject(() => Asset(path, 0, 0).ReadIdentity());
                }
                foreach (var size in new[] { 0, 19, glb.Length - 1 })
                {
                    File.WriteAllBytes(path, glb.Take(size).ToArray());
                    Reject(() => Asset(path, 0, 0).ReadIdentity());
                }

                // Sparse GLB framing larger than a managed byte[] proves that
                // identity inspection does not read/allocate the complete BIN.
                var largeLength = (long)int.MaxValue + 257;
                var jsonLength = BitConverter.ToUInt32(glb, 12);
                using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(glb, 0, 20 + (int)jsonLength);
                    stream.Position = 8; writer.Write((uint)largeLength);
                    stream.Position = 20 + jsonLength;
                    writer.Write((uint)(largeLength - stream.Position - 8)); writer.Write(0x004e4942u);
                    stream.SetLength(largeLength);
                }
                CheckIdentity(Asset(path, 0, 0).ReadIdentity());
                Reject(() => new LovePlusModelDebugAsset().ReadIdentity());
            }
            finally { Directory.Delete(directory, true); }
        }

        private static byte[] Glb()
        {
            var document = new JObject
            {
                ["nodes"] = new JArray(
                    new JObject { ["name"] = "bone_0", ["extras"] = new JObject { ["globalBoneId"] = 148 } },
                    new JObject { ["name"] = "bone_1", ["extras"] = new JObject { ["globalBoneId"] = 918 } }),
                ["extras"] = new JObject { ["nativeSourceIds"] = new JArray(148, 918) },
                ["images"] = new JArray(new JObject { ["bufferView"] = 0 }),
                ["buffers"] = new JArray(new JObject { ["byteLength"] = 8 }),
                ["accessors"] = new JArray(new JObject { ["count"] = 100000 })
            };
            var text = document.ToString(Newtonsoft.Json.Formatting.None);
            var json = Encoding.UTF8.GetBytes(text + new string(' ', (4 - Encoding.UTF8.GetByteCount(text) % 4) % 4));
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(0x46546c67u); writer.Write(2u); writer.Write((uint)(20 + json.Length + 16));
                writer.Write((uint)json.Length); writer.Write(0x4e4f534au); writer.Write(json);
                writer.Write(8u); writer.Write(0x004e4942u); writer.Write(new byte[8]);
                return stream.ToArray();
            }
        }

        private static LovePlusModelDebugAsset Asset(string path, long offset, int length)
        {
            var asset = new LovePlusModelDebugAsset();
            Set(asset, "Entry", new LovePlusModelDebugEntry { id = "bounded-fixture", status = "previewable",
                store_offset = offset, store_length = length });
            var file = new LovePlusContentFileResult();
            Set(file, "FullPath", path); Set(file, "Status", LovePlusContentFileStatus.Available);
            Set(asset, "StoreFile", file);
            return asset;
        }

        private static void Set(object owner, string property, object value) =>
            owner.GetType().GetProperty(property).SetValue(owner, value);

        private static void CheckIdentity(JObject identity)
        {
            Require((int)identity["nodes"][0]["extras"]["globalBoneId"] == 148 &&
                (int)identity["nodes"][1]["extras"]["globalBoneId"] == 918,
                "Original per-part BONE IDs changed.");
            Require(identity["extras"]?["nativeSourceIds"] is JArray && identity.Count == 2,
                "Identity reader retained geometry or texture metadata.");
        }

        private static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            catch (EndOfStreamException) { return; }
            throw new InvalidOperationException("Invalid GLB identity framing was accepted.");
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
