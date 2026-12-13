using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    // The exporter retains the original BONE IDs in glTF node extras.
    // bone_N is a local slot, never a cross-model identity (native 0x741174).
    public sealed class LovePlusModelIdentity : MonoBehaviour
    {
        public Dictionary<string, int> BoneIds { get; private set; }
        internal IReadOnlyDictionary<string, int> ControllerBoneIds { get; set; }
        public JObject Document { get; private set; }

        public static async Task<(JObject Document, bool Decoded)> PrepareAlongsideAsync(
            Func<JObject> readIdentity, Func<Task<bool>> decode, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Both readers consume immutable input. glTF's Unity work starts
            // on the calling owner thread; only identity parsing is scheduled
            // off-thread. Join even on synchronous decoder failure, so cleanup
            // cannot abandon a worker that still owns the input/file handle.
            var identity = Task.Run(readIdentity, cancellationToken);
            Task<bool> decoding;
            try { decoding = decode(); }
            catch (Exception exception) { decoding = Task.FromException<bool>(exception); }
            await Task.WhenAll(identity, decoding);
            cancellationToken.ThrowIfCancellationRequested();
            return (await identity, await decoding);
        }

        public void Initialize(byte[] glb)
        {
            using (var stream = new MemoryStream(glb, false)) Initialize(stream);
        }

        public void Initialize(Stream stream)
        {
            InitializeParsedDocument(ReadDocument(stream));
        }

        public static JObject ReadDocument(Stream stream, bool metadataOnly = true)
        {
            using (var reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                if (reader.ReadUInt32() != 0x46546c67 || reader.ReadUInt32() != 2)
                    throw new InvalidDataException("Invalid glTF identity header.");
                var length = reader.ReadUInt32();
                var jsonLength = reader.ReadInt32();
                if (reader.ReadUInt32() != 0x4e4f534a || length < 20 || jsonLength < 2 ||
                    jsonLength > 64 * 1024 * 1024 || jsonLength > length - 20)
                    throw new InvalidDataException("Invalid glTF identity JSON range.");
                var json = reader.ReadBytes(jsonLength);
                if (json.Length != jsonLength) throw new EndOfStreamException();
                var text = Encoding.UTF8.GetString(json);
                if (!metadataOnly) return JObject.Parse(text);
                // glTFast owns geometry, textures and animation accessors. This
                // component only consumes BONE identities and source extras;
                // do not allocate a second DOM for the large accessor tables.
                using (var jsonReader = new JsonTextReader(new StringReader(text)))
                {
                    if (!jsonReader.Read() || jsonReader.TokenType != JsonToken.StartObject)
                        throw new InvalidDataException("glTF identity JSON must be an object.");
                    var document = new JObject();
                    while (jsonReader.Read() && jsonReader.TokenType != JsonToken.EndObject)
                    {
                        if (jsonReader.TokenType != JsonToken.PropertyName)
                            throw new InvalidDataException("Invalid glTF identity property.");
                        var name = (string)jsonReader.Value;
                        if (!jsonReader.Read()) throw new EndOfStreamException();
                        if (name == "nodes" || name == "extras") document[name] = JToken.ReadFrom(jsonReader);
                        else jsonReader.Skip();
                    }
                    return document;
                }
            }
        }

        // Transfer the fresh parser result from a worker; it has no other owner.
        // Embedded shared documents still use InitializeDocument's deep copy.
        internal void InitializeParsedDocument(JObject document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            InitializeBoneIds();
        }

        public void InitializeDocument(JObject document)
        {
            Document = (JObject)(document ?? throw new ArgumentNullException(nameof(document))).DeepClone();
            InitializeBoneIds();
        }

        private void InitializeBoneIds()
        {
            BoneIds = ReadBoneIds(Document);
        }

        internal static Dictionary<string, int> ReadBoneIds(JObject document)
        {
            var boneIds = new Dictionary<string, int>(StringComparer.Ordinal);
            var ids = new HashSet<int>();
            foreach (var node in document["nodes"] ?? new JArray())
            {
                var id = (int?)node["extras"]?["globalBoneId"];
                if (!id.HasValue) continue;
                var name = (string)node["name"];
                if (string.IsNullOrEmpty(name) || !ids.Add(id.Value) || !boneIds.TryAdd(name, id.Value))
                    throw new InvalidDataException("Duplicate or unnamed original BONE identity.");
            }
            return boneIds;
        }

        public Dictionary<int, Transform> BoneTransforms()
        {
            var result = new Dictionary<int, Transform>();
            foreach (var bone in GetComponentsInChildren<Transform>(true))
            {
                // Native BONE ownership is independent of model visibility.
                // Hidden embedded avatars are rebound before their on command.
                if (bone.GetComponentInParent<LovePlusModelIdentity>(true) != this) continue;
                if (!(ControllerBoneIds ?? BoneIds).TryGetValue(bone.name, out var id)) continue;
                if (result.ContainsKey(id))
                    throw new InvalidDataException("Ambiguous original BONE ID: " + id);
                result.Add(id, bone);
            }
            return result;
        }

        public static Transform ResolveBone(Transform bone,
            IReadOnlyDictionary<string, int> sourceIds, IReadOnlyDictionary<int, Transform> hostBones,
            Transform nativeUnmatchedBone = null)
        {
            if (bone == null) return null;
            if (!sourceIds.TryGetValue(bone.name, out var id))
                throw new InvalidDataException("Missing original BONE metadata for " + bone.name);
            if (hostBones.TryGetValue(id, out var host)) return host;
            if (nativeUnmatchedBone == null)
                throw new InvalidDataException("Host lacks the original BONE identity for " + bone.name);
            return nativeUnmatchedBone;
        }

        public static Transform[] ResolveSkinBones(SkinnedMeshRenderer renderer,
            IReadOnlyDictionary<string, int> sourceIds, IReadOnlyDictionary<int, Transform> hostBones,
            Transform nativeUnmatchedBone = null)
        {
            // Original BONE/controller palettes can contain unused joints that
            // do not exist in the character's host skeleton. Only nonzero skin
            // influences require metadata. The composite binder can explicitly
            // supply its controller slot 0: original 0x68f468..0x68f478 writes
            // zero when a KNOWN source ID has no match. Missing export metadata
            // is not that native case and must still fail for weighted joints.
            var used = new HashSet<int>();
            using (var weights = renderer.sharedMesh.GetAllBoneWeights())
                foreach (var weight in weights)
                    if (weight.weight > 0f) used.Add(weight.boneIndex);
            var source = renderer.GetComponent<LovePlusControllerSkinMesh>()?.SourceBones ?? renderer.bones;
            var result = new Transform[source.Length];
            for (var index = 0; index < source.Length; index++)
            {
                var bone = source[index];
                if (bone != null && sourceIds.TryGetValue(bone.name, out var id) &&
                    (hostBones.TryGetValue(id, out var host) || nativeUnmatchedBone != null))
                    result[index] = host != null ? host : nativeUnmatchedBone;
                else if (used.Contains(index))
                    throw new InvalidDataException("Host lacks a weighted original BONE identity: " + bone?.name);
                else result[index] = bone;
            }
            return result;
        }
    }
}
