using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeTextStreamSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            try
            {
                var type = typeof(LovePlusCatalogJson).Assembly.GetType("LovePlus.Content.LovePlusReadOnlyNativeArrayStream");
                if (type == null) throw new InvalidOperationException("Native text input still needs a whole managed copy");
                Stream Open(NativeArray<byte> bytes) => (Stream)Activator.CreateInstance(type, bytes);
                var expected = Encoding.UTF8.GetBytes(new string('x', 4095) + "原版の物理\n" + new string('x', 17000));
                using (var data = new NativeArray<byte>(expected, Allocator.Persistent))
                {
                    using (var stream = Open(data))
                    {
                        var output = new byte[expected.Length];
                        var position = 0;
                        while (position < output.Length)
                        {
                            var read = stream.Read(output, position, Math.Min(37, output.Length - position));
                            if (read == 0) throw new InvalidDataException("Native stream ended early");
                            position += read;
                        }
                        if (!output.SequenceEqual(expected) || stream.ReadByte() != -1 || stream.Read(output, 0, 0) != 0)
                            throw new InvalidDataException("Native stream changed bytes or EOF");
                        stream.Seek(-3, SeekOrigin.End);
                        if (stream.Position != expected.Length - 3 || stream.ReadByte() != expected[expected.Length - 3])
                            throw new InvalidDataException("Native stream seek changed");
                        Expect<ArgumentOutOfRangeException>(() => stream.Read(output, -1, 1));
                        Expect<ArgumentException>(() => stream.Read(output, output.Length, 1));
                        Expect<NotSupportedException>(() => stream.Write(output, 0, 1));
                        stream.Dispose();
                        Expect<ObjectDisposedException>(() => stream.ReadByte());
                    }
                    // Stream disposal must never free Unity's borrowed asset storage.
                    if (data[0] != expected[0]) throw new InvalidOperationException("Borrowed storage was disposed");
                    var decoded = await Task.Run(() =>
                    {
                        using (var stream = Open(data))
                        using (var reader = new StreamReader(stream, Encoding.UTF8, true, 4096))
                            return reader.ReadToEnd();
                    });
                    if (decoded != Encoding.UTF8.GetString(expected))
                        throw new InvalidDataException("Worker decoding changed multibyte text");
                }
                var temporary = new TextAsset("独立した読み取りバッファ");
                var owned = default(NativeArray<byte>);
                try
                {
                    owned = new NativeArray<byte>(temporary.GetData<byte>(), Allocator.Persistent);
                    UnityEngine.Object.DestroyImmediate(temporary);
                    var retained = await Task.Run(() =>
                    {
                        using (var stream = Open(owned))
                        using (var reader = new StreamReader(stream, Encoding.UTF8, true, 4096))
                            return reader.ReadToEnd();
                    });
                    if (retained != "独立した読み取りバッファ")
                        throw new InvalidDataException("Source destruction invalidated the owned worker buffer");
                }
                finally
                {
                    if (owned.IsCreated) owned.Dispose();
                    if (temporary != null) UnityEngine.Object.DestroyImmediate(temporary);
                }
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativePhysics");
                var original = JObject.Parse(asset.text);
                var native = asset.GetData<byte>();
                var parsed = await Task.Run(() =>
                {
                    using (var stream = Open(native))
                    using (var reader = new StreamReader(stream, Encoding.UTF8, true, 4096))
                        return JObject.Load(new Newtonsoft.Json.JsonTextReader(reader));
                });
                if (!JToken.DeepEquals(original, parsed)) throw new InvalidDataException("Raw TextAsset bytes changed physics JSON");
                var database = typeof(LovePlusNativePhysicsController).GetField("database", BindingFlags.Static | BindingFlags.NonPublic);
                if (database.GetValue(null) != null) throw new InvalidOperationException("Expected a fresh physics database");
                await Task.WhenAll(LovePlusNativePhysicsController.PrepareAsync(), LovePlusNativePhysicsController.PrepareAsync());
                var baseline = original.ToObject<LovePlusNativePhysicsDocument>();
                if (!JToken.DeepEquals(JToken.FromObject(baseline), JToken.FromObject(database.GetValue(null))))
                    throw new InvalidDataException("Actual shared asynchronous preparation changed physics data");
                GC.KeepAlive(asset);
                Debug.Log("LOVEPLUS_NATIVE_TEXT_STREAM_OK: borrowed storage, source destruction, worker UTF8, actual shared physics preparation");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void Expect<T>(Action operation) where T : Exception
        {
            try { operation(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
    }
}
