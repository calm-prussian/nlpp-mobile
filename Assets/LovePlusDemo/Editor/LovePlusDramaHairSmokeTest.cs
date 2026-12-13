using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDramaHairSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/drama_hair_native.json"));
            Need((string)data["code_sha256"] == LovePlusCapsuleGalleryCatalog.CodeSha256, "original input identity");
            var host = new GameObject("Drama hair native command test");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(LovePlusFashionDocument.FromJson(File.ReadAllText("build/LovePlusContent/v1/performance/unity_fashion_v1.json")));
                var commands = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                foreach (var row in data["rows"])
                {
                    var girl = (uint)row["girl"]; var mode = (int)row["mode"];
                    var type = new[] { 3, 3, 2 }[girl]; var args = row["args"].ToObject<uint[]>();
                    var source = LovePlusLoverAppearanceState.CreateNew();
                    source.EnsureInitializedForFashion(girl, (uint)type); source.hair_210 = (sbyte)row["family"];
                    var lover = mode == 0 ? null : LovePlusLoverModeState.FromSnapshot(new LovePlusLoverModeSnapshot
                    {
                        availability = 1, native_mode = mode, girl_id = (int)girl,
                        relationship_started_date = "2027-01-01", last_update_date = "2027-01-01",
                        shared = new LovePlusLoverTransitionSource { character_type = type }, appearance = source,
                        counters = new byte[LovePlusLoverModeState.CounterCount]
                    });
                    var expectedStyle = lover == null ? null : JObject.FromObject(lover.Appearance);
                    if (expectedStyle != null) expectedStyle["hair_210"] = (sbyte)row["family_after"];
                    fashion.ResetCharacter(girl);
                    fashion.SetHair(0, 0, girl); fashion.SetHairColor(17, 23, 31, girl); fashion.SetSuntan(1, 3, girl);
                    var before = fashion.CaptureCoordinateAppearance(girl); var tuple = fashion.CaptureState(girl);
                    var reads = 0;
                    fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                    {
                        AcquireDramaHairAppearance = axis =>
                        { Need(axis == girl, "actual last argument selects this owner"); reads++; return LovePlusDramaHair.AcquireLover(axis, lover); },
                        NextRandom = _ => throw new InvalidOperationException("Drama hair must not draw RNG.")
                    });
                    var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                    Need(Execute(runtime, Call(1055, args)) == (uint)row["result"], "original arity/result and synchronous completion");
                    Need(reads == (args.Length == 0 ? 0 : 1), "arity0 does not read Fashion owner");
                    var after = fashion.CaptureCoordinateAppearance(girl); var afterTuple = fashion.CaptureState(girl);
                    Need(after.Hair == (args.Length == 0 ? before.Hair : (int)row["selector"]), "exact original display selector: " + row);
                    after.Hair = before.Hair;
                    Need(after.ToNativeDescriptor().SequenceEqual(before.ToNativeDescriptor()) &&
                        tuple.HairFieldOne == afterTuple.HairFieldOne && tuple.HairFieldTwo == afterTuple.HairFieldTwo,
                        "preserve display fields other than original +34");
                    Need(lover == null || JToken.DeepEquals(expectedStyle, JObject.FromObject(lover.Appearance)),
                        "only actual original lazy Style initialization is retained");
                }
                VerifyRelationshipDefaults(fashion, commands);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
            Debug.Log("LOVEPLUS_DRAMA_HAIR_OK: " + ((JArray)data["rows"]).Count + " original opcode/selector/owner cases");
        }

        private static void VerifyRelationshipDefaults(LovePlusFashionPresentationController fashion, NativeCommandRegistry commands)
        {
            foreach (var mode in new[] { 0, 2, 3 })
            foreach (var partner in new[] { 0, 1 })
            {
                var appearance = LovePlusLoverAppearanceState.CreateNew();
                appearance.EnsureInitializedForFashion((uint)partner, 3);
                appearance.hair_210 = 2;
                appearance.hair_212 = 6;
                appearance.suntan_26b = 2;
                appearance.progress_26c = 18;
                var lover = mode == 0 ? null : LovePlusLoverModeState.FromSnapshot(new LovePlusLoverModeSnapshot
                {
                    availability = 1, native_mode = mode, girl_id = partner,
                    relationship_started_date = "2027-01-01", last_update_date = "2027-01-01",
                    shared = new LovePlusLoverTransitionSource { character_type = 3 }, appearance = appearance,
                    counters = new byte[LovePlusLoverModeState.CounterCount]
                });
                fashion.ResetCharacter(0);
                fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                {
                    ScriptRelationshipAppearance = girl => LovePlusSavedAppearance.ForFashionRelationship(lover, girl)
                });
                var state = new ScenarioGameState();
                state.WriteSavedAppearance(0, new LovePlusSavedAppearance
                    { hair_field02 = 4, hair_field04 = 0, suntan_progress = 18, suntan_mode = 1 });
                var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
                Need(Execute(runtime, Call(40, 0)) == 1 &&
                    Execute(runtime, Call(42, 258, uint.MaxValue, 0)) == 3, "40/42 preserve arity");
                var result = fashion.CaptureState(0);
                var matches = mode != 0 && partner == 0;
                Need(result.HairSelector == (matches ? 6u : 0u) &&
                    result.SuntanMode == (matches ? 2u : uint.MaxValue) &&
                    result.SuntanStrength == (matches ? 2u : 0u),
                    "40/42 use current Relationship and ignore a stale saved projection");
                Need(Execute(runtime, Call(40, 99, 0, 4, 0)) == 4 &&
                    fashion.CaptureState(0).HairSelector == 23 &&
                    Execute(runtime, Call(42, 257, 258, 0)) == 3 &&
                    fashion.CaptureState(0).SuntanStrength == 1, "40/42 explicit tail inputs");
            }
            Debug.Log("LOVEPLUS_FASHION_RELATIONSHIP_DEFAULTS_OK 6 native mode/girl combinations");
        }

        private static void Need(bool value, string reason)
        { if (!value) throw new InvalidOperationException("Drama hair: " + reason); }
    }
}
