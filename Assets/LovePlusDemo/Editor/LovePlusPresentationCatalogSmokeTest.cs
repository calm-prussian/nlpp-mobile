using System;
using System.IO;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusPresentationCatalogSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = LovePlusExternalContentRoot.DefaultPath;
            CompareDocument<LovePlusPresentationDocument>(Path.Combine(root, "performance", "unity_presentation_v3.json"),
                LovePlusPresentationDocument.FromJson);
            CompareDocument<LovePlusFashionDocument>(Path.Combine(root, "performance", "unity_fashion_v1.json"),
                LovePlusFashionDocument.FromJson);
            // Real package constructors retain their validation and lookup paths.
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(root,
                new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
            if (!LovePlusPerformanceLibrary.TryCreate(scan, out var library, out var error))
                throw new InvalidDataException(error);
            if (Environment.GetEnvironmentVariable("LOVEPLUS_VERIFY_CATALOG_REUSE") == "1")
            {
                if (!LovePlusPerformanceLibrary.TryCreate(scan, out var reused, out error, library))
                    throw new InvalidDataException(error);
                if (!ReferenceEquals(library.Presentation, reused.Presentation) || !ReferenceEquals(library.Fashion, reused.Fashion))
                    throw new InvalidOperationException("Already validated startup documents were parsed again");
                var previousSettings = JsonConvert.DefaultSettings;
                try
                {
                    JsonConvert.DefaultSettings = () => new JsonSerializerSettings();
                    if (!LovePlusPerformanceLibrary.TryCreate(scan, out var custom, out error, library))
                        throw new InvalidDataException(error);
                    if (ReferenceEquals(library.Presentation, custom.Presentation) || ReferenceEquals(library.Fashion, custom.Fashion))
                        throw new InvalidOperationException("Catalog reuse bypassed a custom serialization policy");
                    JsonConvert.DefaultSettings = null;
                    var bytes = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_presentation_v3").bytes;
                    if (ReferenceEquals(custom.Presentation, custom.ReadPresentation(bytes)))
                        throw new InvalidOperationException("Default parsing reused a document prepared under custom settings");
                    if (!LovePlusPerformanceLibrary.TryCreate(scan, out var reset, out error, custom) ||
                        ReferenceEquals(custom.Presentation, reset.Presentation))
                        throw new InvalidOperationException("External library retained a previous custom policy: " + error);
                }
                finally { JsonConvert.DefaultSettings = previousSettings; }
                VerifyDocumentReuse();
            }
            VerifyEmbeddedPresentationReuse(library);
            VerifyAdditionalCatalogs(scan, library);
            GC.KeepAlive(library);
            VerifyTextureIndex(root);
            Debug.Log("LOVEPLUS_PRESENTATION_CATALOG_STREAM_OK");
        }

        private static void VerifyEmbeddedPresentationReuse(LovePlusPerformanceLibrary library)
        {
            var method = typeof(LovePlusPerformanceLibrary).GetMethod("ReadPresentation", new[] { typeof(byte[]) });
            if (method == null) throw new InvalidOperationException("Embedded presentation still parses independently");
            LovePlusPresentationDocument Read(byte[] bytes)
            {
                try { return (LovePlusPresentationDocument)method.Invoke(library, new object[] { bytes }); }
                catch (TargetInvocationException exception) { throw exception.InnerException ?? exception; }
            }
            var bytes = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_presentation_v3").bytes;
            if (!ReferenceEquals(library.Presentation, Read(bytes)))
                throw new InvalidOperationException("Identical APK/external presentation parsed twice");
            var json = System.Text.Encoding.UTF8.GetString(bytes);
            var changed = Read(System.Text.Encoding.UTF8.GetBytes(json.Replace('\n', '\r')));
            if (ReferenceEquals(changed, library.Presentation) ||
                JsonConvert.SerializeObject(changed) != JsonConvert.SerializeObject(library.Presentation))
                throw new InvalidOperationException("Changed embedded bytes did not take the validated parse path");
            foreach (var invalid in new[] { "{}", json + " {}" })
            {
                try { Read(System.Text.Encoding.UTF8.GetBytes(invalid)); }
                catch (FormatException) { continue; }
                throw new InvalidOperationException("Embedded reuse bypassed schema/trailing-content validation");
            }
            var settings = JsonConvert.DefaultSettings;
            try
            {
                JsonConvert.DefaultSettings = () => new JsonSerializerSettings();
                if (ReferenceEquals(library.Presentation, Read(bytes)))
                    throw new InvalidOperationException("Embedded reuse bypassed custom serializer settings");
            }
            finally { JsonConvert.DefaultSettings = settings; }
            Debug.Log("LOVEPLUS_EMBEDDED_PRESENTATION_REUSE_OK: exact bytes, changes, invalid data, custom settings");
        }

        private static void VerifyDocumentReuse()
        {
            var path = Path.GetTempFileName();
            try
            {
                var calls = 0;
                JObject Parse(TextReader input)
                {
                    calls++;
                    using (var reader = new JsonTextReader(input) { CloseInput = false })
                        return LovePlusCatalogJson.CreateSerializer().Deserialize<JObject>(reader);
                }
                File.WriteAllText(path, "{\"value\":1}");
                var first = LovePlusCatalogDocument<JObject>.Read(path, Parse);
                var same = LovePlusCatalogDocument<JObject>.Read(path, Parse, first);
                if (!ReferenceEquals(first, same) || calls != 1) throw new InvalidOperationException("Duplicate catalog parse");
                var timestamp = File.GetLastWriteTimeUtc(path);
                File.WriteAllText(path, "{\"value\":2}");
                File.SetLastWriteTimeUtc(path, timestamp);
                var changed = LovePlusCatalogDocument<JObject>.Read(path, Parse, first);
                if (ReferenceEquals(first, changed) || calls != 2 || (int)changed.Document["value"] != 2)
                    throw new InvalidOperationException("Catalog reused stale same-size/same-time bytes");
                File.WriteAllText(path, "{\"value\":2} {}");
                try
                {
                    LovePlusCatalogDocument<JObject>.Read(path, Parse, changed);
                    throw new InvalidOperationException("Prepared catalog bypassed trailing-content validation");
                }
                catch (JsonException) { }
                File.WriteAllText(path, "{\"value\":1}");
                if (!ReferenceEquals(first, LovePlusCatalogDocument<JObject>.Read(path, Parse, first)))
                    throw new InvalidOperationException("Failed parse corrupted the prepared catalog");
                JObject OtherParser(TextReader reader) => JObject.Parse(reader.ReadToEnd());
                if (ReferenceEquals(first, LovePlusCatalogDocument<JObject>.Read(path, OtherParser, first)))
                    throw new InvalidOperationException("Different parser reused a prepared document");
                File.Delete(path);
                try
                {
                    LovePlusCatalogDocument<JObject>.Read(path, Parse, first);
                    throw new InvalidOperationException("Missing source was hidden by a prepared document");
                }
                catch (FileNotFoundException) { }
                Debug.Log("LOVEPLUS_CATALOG_EXACT_REUSE_OK");
            }
            finally { File.Delete(path); }
        }

        private static void VerifyAdditionalCatalogs(LovePlusContentScanResult scan, LovePlusPerformanceLibrary performance)
        {
            void Compare<T>(string json, T actual)
            {
                var expected = JsonConvert.DeserializeObject<T>(json);
                if (!JToken.DeepEquals(JToken.FromObject(expected), JToken.FromObject(actual)))
                    throw new InvalidOperationException(typeof(T).Name + " changed during catalog parsing");
                foreach (var input in new[] { "{}", "null", json })
                    if (JsonConvert.SerializeObject(JsonConvert.DeserializeObject<T>(input)) !=
                        JsonConvert.SerializeObject(LovePlusCatalogJson.Deserialize<T>(input)))
                        throw new InvalidOperationException(typeof(T).Name + " default fields changed");
                foreach (var input in new[] { "{", json + " {}" })
                {
                    try { LovePlusCatalogJson.Deserialize<T>(input); }
                    catch (JsonException) { continue; }
                    throw new InvalidOperationException(typeof(T).Name + " accepted invalid/trailing JSON");
                }
            }
            string Read(string package, string id) => File.ReadAllText(scan.FindFile(package, id).FullPath);
            Compare(Read(LovePlusPerformanceLibrary.PackageId, LovePlusPerformanceLibrary.CatalogFileId), performance.Catalog);
            if (!LovePlusModelDebugLibrary.TryCreate(scan, out var models, out var modelError))
                throw new InvalidDataException(modelError);
            if (!LovePlusAnimationPackLibrary.TryCreate(scan, out var animations, out var animationError))
                throw new InvalidDataException(animationError);
            // Compare the exact public result from production constructors, not
            // just an isolated parser invoked with a different input.
            Compare(Read(LovePlusModelDebugLibrary.PackageId, LovePlusModelDebugLibrary.CatalogFileId), models.Document);
            Compare(Read(LovePlusAnimationPackLibrary.PackageId, LovePlusAnimationPackLibrary.CatalogFileId), animations.Catalog);
            using (var stream = File.OpenRead(scan.FindFile(LovePlusAnimationPackLibrary.PackageId,
                       LovePlusAnimationPackLibrary.PackFileId).FullPath))
            using (var reader = new BinaryReader(stream))
            {
                stream.Position = 16;
                var offset = checked((long)reader.ReadUInt64());
                var length = checked((int)reader.ReadUInt64());
                stream.Position = offset;
                Compare(System.Text.Encoding.UTF8.GetString(reader.ReadBytes(length)), animations.Index);
            }
            Debug.Log("LOVEPLUS_ADDITIONAL_CATALOGS_OK: actual model/animation/performance constructors");
        }

        private static void VerifyTextureIndex(string root)
        {
            var library = new LovePlusFashionTextureLibrary(root);
            var actual = (System.Collections.IDictionary)typeof(LovePlusFashionTextureLibrary)
                .GetField("entries", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(library);
            var original = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(root, "images", "all", "index.json")))["entries"];
            if (actual.Count != original.Count) throw new InvalidOperationException("Image index count changed");
            foreach (var row in original)
            {
                var entry = JObject.FromObject(actual[(string)row["path"]]);
                foreach (var field in new[] { "path", "pack", "offset", "length", "sha256" })
                    if (!JToken.DeepEquals(entry[field], row[field]))
                        throw new InvalidOperationException("Image index field changed: " + row["path"] + "/" + field);
            }
            foreach (var ordinal in new[] { 0, original.Count / 2, original.Count - 1 })
                library.Read(new LovePlusFashionTextureOverrideData { path = (string)original[ordinal]["path"] });
            Debug.Log("LOVEPLUS_PRESENTATION_IMAGE_INDEX_OK: entries=" + original.Count);
        }

        private static void CompareDocument<T>(string path, Func<string, T> fromJson)
        {
            var method = typeof(T).GetMethod("FromReader", new[] { typeof(TextReader) });
            if (method == null) throw new InvalidOperationException(typeof(T).Name + " lacks streaming input");
            T Read(TextReader input)
            {
                try { return (T)method.Invoke(null, new object[] { input }); }
                catch (TargetInvocationException exception) { throw exception.InnerException ?? exception; }
            }
            var json = File.ReadAllText(path);
            var expected = JsonConvert.SerializeObject(fromJson(json));
            using (var reader = File.OpenText(path))
                if (JsonConvert.SerializeObject(Read(reader)) != expected)
                    throw new InvalidOperationException(typeof(T).Name + " streaming changed the actual document");
            foreach (var invalid in new[] { "{", "null", "{}", json + " {}" })
            {
                using (var reader = new StringReader(invalid))
                {
                    try { Read(reader); }
                    catch (FormatException) { continue; }
                    throw new InvalidOperationException(typeof(T).Name + " accepted malformed input");
                }
            }
            // The caller, not the parser, owns its reader.
            using (var reader = new StringReader(json))
            {
                Read(reader);
                if (reader.Read() != -1) throw new InvalidOperationException("Reader did not reach EOF");
            }
        }
    }
}
