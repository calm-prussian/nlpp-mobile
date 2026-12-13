using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeAutoUpperPreparationSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            var fields = new[] { "data", "items", "policies", "excluded", "preparation" }
                .Select(name => typeof(LovePlusNativeAutoUpperPolicy).GetField(name,
                    BindingFlags.Static | BindingFlags.NonPublic)).ToArray();
            var phases = new List<string>();
            void Capture(string phase, double milliseconds) { phases.Add(phase); }
            LovePlusModelLoadTiming.Sampled += Capture;
            var result = 1;
            try
            {
                Require(fields.All(field => field != null && field.GetValue(null) == null),
                    "Preparation test needs a fresh policy cache");
                var json = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeAutoUpper").text;
                await Task.WhenAll(LovePlusNativeAutoUpperPolicy.PrepareAsync(),
                    LovePlusNativeAutoUpperPolicy.PrepareAsync());
                var prepared = fields[0].GetValue(null);
                var expected = JsonConvert.DeserializeObject(json, fields[0].FieldType);
                Require(JToken.DeepEquals(JToken.FromObject(expected), JToken.FromObject(prepared)),
                    "Worker preparation changed the original rule table");
                Require(phases.Count(phase => phase == "native-auto-upper/read-table") == 1 &&
                    phases.Count(phase => phase == "native-auto-upper/parse-table-worker") == 1,
                    "Shared preparation read or parsed the table more than once");
                await LovePlusNativeAutoUpperPolicy.PrepareAsync();
                Require(ReferenceEquals(prepared, fields[0].GetValue(null)), "Warm prepare replaced the table");
                // Native-oracle fixtures cover upper/hand policy and ordering,
                // not just whether the deserializer returned a non-null object.
                LovePlusNativeAutoUpperSmokeTest.RunFromCommandLine();
                var items = JObject.Parse(json)["items"].Select(row => (uint)row["selector"]).ToArray();
                var asynchronous = Enumerable.Range(0, 3).SelectMany(girl => items.Select(item =>
                    LovePlusNativeAutoUpperPolicy.SelectLayers(girl, new[] { item }))).ToArray();

                foreach (var field in fields) field.SetValue(null, null);
                var pending = LovePlusNativeAutoUpperPolicy.PrepareAsync();
                var synchronous = Enumerable.Range(0, 3).SelectMany(girl => items.Select(item =>
                    LovePlusNativeAutoUpperPolicy.SelectLayers(girl, new[] { item }))).ToArray();
                var synchronouslyPublished = fields[0].GetValue(null);
                await pending;
                Require(asynchronous.SequenceEqual(synchronous), "Synchronous/worker item selections differ");
                Require(ReferenceEquals(synchronouslyPublished, fields[0].GetValue(null)),
                    "Worker replaced a synchronously published complete table");
                Require(fields[4].GetValue(null) == null, "Completed preparation retained its task");

                var parse = typeof(LovePlusNativeAutoUpperPolicy).GetMethod("Parse",
                    BindingFlags.Static | BindingFlags.NonPublic);
                try
                {
                    parse.Invoke(null, new object[] { "{\"schema\":\"invalid\"}" });
                    throw new InvalidOperationException("Invalid table was accepted");
                }
                catch (TargetInvocationException exception) when (exception.InnerException is InvalidDataException) { }
                Require(ReferenceEquals(synchronouslyPublished, fields[0].GetValue(null)),
                    "Failed parsing corrupted the published cache");
                Debug.Log($"LOVEPLUS_AUTO_UPPER_PREPARATION_OK: shared/warm/synchronous-race; {asynchronous.Length} item-axis selections; native fixtures unchanged");
                result = 0;
            }
            catch (Exception exception) { Debug.LogException(exception); }
            finally { LovePlusModelLoadTiming.Sampled -= Capture; }
            EditorApplication.Exit(result);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
