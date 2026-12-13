using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFashionDisplaySmokeTest
    {
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/fashion_display_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original display evidence identity differs.");
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var host = new GameObject("Original fashion show component checks");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                foreach (var row in proof["cases"].Concat(proof["hair"]).Concat(proof["shared"]))
                    VerifyProduced(row, fashion);
                VerifyCommands(fashion);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
            Debug.Log("LOVEPLUS_FASHION_DISPLAY_PASS checks=" + checks +
                " original pools/setters/RNG; repeated show; real160->490->1116 shared cache; actual pending/on; hair preferences retained; retirement; no UI; natural_scene=0 device=0");
        }

        private static void VerifyProduced(JToken row, LovePlusFashionPresentationController fashion)
        {
            var girl = (uint)row["girl"];
            fashion.ResetCharacter(girl);
            var cache = new LovePlusShoppingSwimwear.Cache();
            var appearance = LovePlusLoverAppearanceState.CreateNew();
            appearance.hair_210 = (sbyte)row["family"];
            appearance.hair_212 = (sbyte)row["current_style"];
            var clock = new DateTime(2026, (int)row["month"], 15);
            var beforeHair = new[] { appearance.hair_210, appearance.hair_212 };
            var commits = 0;
            Action<LovePlusCommittedFashionState> committed = _ => commits++;
            fashion.FashionCommitted += committed;
            try
            {
                foreach (var step in row["steps"])
                {
                    var random = new Queue<JToken>(step["draws"]);
                    uint Draw(uint bound)
                    {
                        Need(random.Count != 0, "Display consumed an extra original RNG draw.");
                        var next = random.Dequeue();
                        Need(bound == (uint)next[0], "Display changed original candidate order/count.");
                        return (uint)next[1];
                    }
                    var assignments = new List<int[]>();
                    void Apply(int slot, short selector, byte variant)
                    {
                        assignments.Add(new[] { slot, (int)selector, variant });
                        fashion.ApplyFashionShowClothing(girl, slot, selector, variant);
                    }
                    switch ((int)step["native"])
                    {
                        case 160:
                            LovePlusShoppingSwimwear.Generate(girl, 2, cache, appearance, _ => false, Draw);
                            break;
                        case 490:
                            LovePlusFashionDisplayRules.Clothing(girl, clock, cache, appearance, Draw, Apply,
                                () => throw new Exception("An original nonempty retail pool took school fallback."));
                            break;
                        case 491:
                            var before = JsonConvert.SerializeObject(appearance);
                            LovePlusFashionDisplayRules.Hair(girl, cache, appearance, Draw,
                                (selector, family, style) => fashion.ApplyFashionShowHair(girl, selector, family, style));
                            Need(before == JsonConvert.SerializeObject(appearance), "Hair display changed saved Appearance fields.");
                            Need(fashion.TryGetHairSelector(girl, out var hair) && hair == (uint)step["hair"], "Original shown hair differs.");
                            break;
                        case 1116:
                            LovePlusShoppingSwimwear.Keep(cache, 1, appearance);
                            Need(appearance.special_clothing_322 == (short)step["kept"][0] &&
                                appearance.special_clothing_variant_324 == (byte)step["kept"][1], "1116 did not consume490's actual shared first slot.");
                            break;
                        default: throw new Exception("Unknown original display fixture step.");
                    }
                    Need(random.Count == 0, "Display skipped an original RNG draw.");
                    if ((int)step["native"] == 490)
                    {
                        var expected = step["assignments"].Select(value => new[] { (int)value["slot"], (int)value["selector"], (int)value["variant"] }).ToArray();
                        Need(assignments.Count == expected.Length && assignments.Zip(expected, (a, b) => a.SequenceEqual(b)).All(v => v),
                            "Original wardrobe setter sequence differs.");
                        var visible = fashion.CaptureCoordinateAppearance(girl);
                        Need(visible.Cloth.Zip(step["cloth"], (selector, raw) => selector == (int)raw[0]).All(v => v) &&
                            visible.Variants.Zip(step["cloth"], (variant, raw) => variant == (uint)raw[1]).All(v => v),
                            "Actual pending Fashion clothes differ from original recursive setters.");
                    }
                    Need(cache.Capture().Select(g => new[] { (int)g.Selector, g.Variant })
                        .Zip(step["cache"], (a, b) => a.SequenceEqual(b.Values<int>())).All(v => v), "Original shared Fashion+60 slots differ.");
                    Need(cache.LastHairShowStyle == (sbyte)step["last_hair"], "Original Fashion+6f differs.");
                    Need(appearance.clothing_seen_298.SequenceEqual(step["seen"].Values<uint>()), "Original clothing seen effects differ.");
                    Need(appearance.hair_210 == beforeHair[0] && appearance.hair_212 == beforeHair[1], "Display changed permanent hair family/style.");
                    Need(commits == 0, "Display published models before the actual on command.");
                }
                fashion.Commit(girl);
                if (row["steps"].Any(step => (int)step["native"] == 490)) Need(commits == 1, "Actual on did not publish the prepared display clothes.");
            }
            finally { fashion.FashionCommitted -= committed; }
        }

        private static void VerifyCommands(LovePlusFashionPresentationController fashion)
        {
            foreach (var replay in new byte[] { 0, 1, 2 })
            {
                var commands = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                var game = new ScenarioGameState();
                var runtime = new ScenarioRuntime(game, commands) { RejectGenericPortableCommands = true };
                var appearance = LovePlusLoverAppearanceState.CreateNew();
                appearance.hair_210 = 2; appearance.hair_212 = 0;
                var manager = new object();
                var cache = fashion.ShoppingSwimwearCache(manager, 0);
                var current = true;
                var girl = 0u;
                LovePlusFashionDisplayCommands.Bind(runtime, new LovePlusFashionDisplayCommands.Inputs
                {
                    CurrentGirl = () => girl,
                    Clock = () => new DateTime(2026, 1, 15),
                    AcquireOwner = _ => new LovePlusFashionDisplayCommands.Owner
                    {
                        Cache = cache, AcquireAppearance = () => appearance,
                        ApplyClothing = (slot, selector, variant) => fashion.ApplyFashionShowClothing(0, slot, selector, variant),
                        ApplyHair = (selector, family, style) => fashion.ApplyFashionShowHair(0, selector, family, style),
                        ApplySchoolFallback = _ => throw new Exception("Unexpected school fallback")
                    },
                    Validate = () => { if (!current) throw new InvalidOperationException("Retired"); }
                });
                var commits = 0;
                Action<LovePlusCommittedFashionState> committed = _ => commits++;
                fashion.FashionCommitted += committed;
                try
                {
                    Need(Execute(runtime, Call(490)) == 0 && Execute(runtime, Call(491, 99, replay)) == 2,
                        "Display changed original arity or acquired a replay gate.");
                    Need(commits == 0, "Actual490/491 native dispatch committed before on.");
                    Execute(runtime, Call(33, 0));
                    Need(commits == 1, "Actual native33 did not publish the command-produced display model state.");
                }
                finally { fashion.FashionCommitted -= committed; }
                fashion.ResetCharacter(0);
                Need(ReferenceEquals(cache, fashion.ShoppingSwimwearCache(manager, 0)) && cache.LastHairShowStyle >= 0,
                    "Actor reset lost the original Fashion cache lifetime.");
                Need(fashion.ShoppingSwimwearCache(new object(), 0).LastHairShowStyle == -1,
                    "New Process borrowed the preceding display hair cache.");
                girl = uint.MaxValue;
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                Need(Execute(runtime, Call(490, 1, 2, 3)) == 3 && Execute(runtime, Call(491)) == 0 &&
                    before == JsonConvert.SerializeObject(game.CaptureSnapshot()), "Absent current Fashion mutated state/RNG.");
                current = false;
                try { Execute(runtime, Call(490)); throw new Exception("Retired display owner executed."); }
                catch (InvalidOperationException) { checks++; }
            }
        }

        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); checks++; }
    }
}
