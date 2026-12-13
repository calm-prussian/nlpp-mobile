using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverLunchBoxPresentationSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_LUNCHBOX_PRESENTATION_OK: " + Verify());
        public static int Verify()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(),
                "tools/data/lover_lunchbox_presentation_native.json")));
            foreach (var row in doc["sets"])
            {
                var actual = LovePlusLoverFoodManagerData.CreateLunchBox((uint)row["packed"], (uint)row["girl"]);
                for (var i = 0; i < actual.Count; i++)
                {
                    var dish = actual[i]; var expected = row["dishes"][i];
                    Require(dish.Element == (uint)expected["element"] && dish.Metadata.SequenceEqual(expected["metadata"].ToObject<uint[]>()) &&
                        dish.Nodes.SequenceEqual(expected["nodes"].ToObject<uint[]>()), "Original lunchbox dish differs: " + row);
                    Vector(dish.Position.Concat(dish.Rotation).Concat(dish.Scale).ToArray(), expected["transform"].ToObject<float[]>());
                    Require(dish.Parts.Count == expected["parts"].Count(), "Lunchbox part count differs.");
                    for (var part = 0; part < dish.Parts.Count; part++)
                    {
                        var p = dish.Parts[part];
                        Require(new[] { p.ModelId, p.MetadataId, p.TextureId, p.IsBody ? 1u : 0u }.SequenceEqual(
                            expected["parts"][part].ToObject<uint[]>()), "Original lunchbox resource differs.");
                    }
                }
            }
            foreach (var row in doc["transforms"])
            {
                var owner = new LovePlusLoverFoodManagerState(null, 0,
                    value => value.CompleteInitialLoad(value.PendingTicket), value => value.CompleteFoodsetPresentation(value.PendingTicket), () => { });
                owner.BeginInitialize();
                if ((bool)row["present"]) owner.BeginLunchBox(0);
                var commands = LovePlusNativeCommands.CreateDefault(null); owner.Configure(commands);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                var id = (int)row["native"]; var index = (uint)row["index"];
                var bits = row["values"].ToObject<float[]>().Select(value => unchecked((uint)BitConverter.SingleToInt32Bits(value))).ToArray();
                var args = id == 697 ? new[] { index } : id == 698 ? Array.Empty<uint>() :
                    id == 700 ? bits.Reverse().ToArray() : new[] { bits[2], bits[1], bits[0], index };
                Execute(runtime, Call(id, args));
                Require(owner.FoodsetLinked == ((int)row["linked"] != 0) && owner.FoodsetBone == (uint)row["bone"], "Food attachment differs.");
                if ((bool)row["present"])
                {
                    Vector(owner.FoodsetPosition.Concat(owner.FoodsetRotation).Concat(new[] { 1f, 1f, 1f }).ToArray(), row["root"].ToObject<float[]>());
                    for (var i = 0; i < owner.Dishes.Count; i++)
                        Vector(owner.Dishes[i].Position.Concat(owner.Dishes[i].Rotation).Concat(owner.Dishes[i].Scale).ToArray(), row["dishes"][i].ToObject<float[]>());
                }
                owner.Dispose();
            }
            foreach (var row in doc["visibility"])
            {
                var owner = new LovePlusLoverFoodManagerState(null, 0,
                    value => value.CompleteInitialLoad(value.PendingTicket), value => value.CompleteFoodsetPresentation(value.PendingTicket), () => { });
                owner.BeginInitialize();
                if ((bool)row["present"]) owner.BeginLunchBox(0);
                owner.SetFoodsetVisible(((uint)row["initial"] & 2) != 0);
                var before = owner.FoodsetVisible;
                var commands = new NativeCommandRegistry(); owner.Configure(commands);
                Execute(new ScenarioRuntime(new ScenarioGameState(), commands), Call(625, (uint)row["value"]));
                Require(owner.FoodsetVisible == ((bool)row["present"] ? ((uint)row["result"] & 2) != 0 : before),
                    "Native625 visibility changed without its actual draw node.");
                owner.Dispose();
            }
            using (var owner = new LovePlusLoverFoodManagerState(null, 0,
                value => value.CompleteInitialLoad(value.PendingTicket),
                value => value.CompleteFoodsetPresentation(value.PendingTicket), () => { }))
            {
                owner.BeginInitialize();
                owner.BeginLunchBox(0);
                owner.SetFoodsetTransform(5, 6, 7, 10, 20, 30);
                var commands = new NativeCommandRegistry();
                owner.Configure(commands);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                Execute(runtime, Call(582, 51u, 100u, 0u));
                Vector(owner.FoodsetPosition.ToArray(), new[] { 0f, 100f, 51f });
                Vector(owner.FoodsetRotation.ToArray(), new float[3]);
                Execute(runtime, Call(582, 1u, 2u));
                Vector(owner.FoodsetPosition.ToArray(), new[] { 0f, 100f, 51f });
            }
            return 2 + doc["visibility"].Count() + doc["sets"].Count() + doc["transforms"].Count();
        }
        private static void Vector(float[] actual, float[] expected)
        { Require(actual.Length == expected.Length && actual.Zip(expected, (a, b) => Math.Abs(a - b) <= 0.0000001f).All(value => value), "Original food transform differs."); }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
