using System;
using System.IO;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFashionTextureIndexSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var resolver = new LovePlusCatalogJson();
            var flags = BindingFlags.Public | BindingFlags.NonPublic;
            var indexType = typeof(LovePlusFashionTextureLibrary).GetNestedType("Index", flags);
            var entryType = typeof(LovePlusFashionTextureLibrary).GetNestedType("Entry", flags);
            foreach (var type in new[] { indexType, entryType })
            {
                var contract = (JsonObjectContract)resolver.ResolveContract(type);
                foreach (var property in contract.Properties)
                    if (property.ValueProvider.GetType().DeclaringType != typeof(LovePlusCatalogJson))
                        throw new InvalidOperationException("Texture index still uses reflected field access: " + type.Name + "." + property.PropertyName);
            }
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (string.IsNullOrEmpty(root)) throw new InvalidOperationException("Set LOVEPLUS_EXTERNAL_CONTENT_ROOT.");
            var path = Path.Combine(root, "images", "all", "index.json");
            object Read(JsonSerializer serializer)
            {
                serializer.CheckAdditionalContent = true;
                using (var input = File.OpenText(path))
                using (var reader = new JsonTextReader(input)) return serializer.Deserialize(reader, indexType);
            }
            var baseline = Read(new JsonSerializer { ContractResolver = new DefaultContractResolver() });
            var optimized = Read(LovePlusCatalogJson.CreateSerializer());
            if (!JToken.DeepEquals(JToken.FromObject(baseline), JToken.FromObject(optimized)))
                throw new InvalidOperationException("Texture index DTO changed under static field access.");
            // Existing read path still validates archive bounds and SHA-256.
            var library = new LovePlusFashionTextureLibrary(root);
            var entries = (Array)indexType.GetField("entries").GetValue(baseline);
            if (entries.Length == 0) throw new InvalidOperationException("No actual texture entries.");
            for (var index = 0; index < Math.Min(entries.Length, 4); index++)
            {
                var entry = entries.GetValue(index);
                var source = (string)entryType.GetField("path").GetValue(entry);
                var bytes = library.Read(new LovePlus.Scenario.LovePlusFashionTextureOverrideData { path = source });
                if (bytes.Length != (int)entryType.GetField("length").GetValue(entry))
                    throw new InvalidOperationException("Texture payload length changed.");
            }
            Debug.Log("LOVEPLUS_TEXTURE_INDEX_OK: entries=" + entries.Length);
            LovePlusCatalogJsonGenerator.VerifyFromCommandLine();
        }
    }
}
