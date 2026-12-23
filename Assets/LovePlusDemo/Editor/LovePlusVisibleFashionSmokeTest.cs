using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusVisibleFashionSmokeTest
    {
        public static void RunItemMaskFromCommandLine()
        {
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            VerifyItemMaskCommands(database);
            Debug.Log("LOVEPLUS_ITEM_MASK_COMMANDS_OK");
        }

        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/fashion-complete-20260930/native-visible-descriptors.json"));
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText("build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var count = 0;
            foreach (var row in fixture["cases"])
            {
                var owner = Read(row["owner"]);
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(owner);
                var actual = LovePlusVisibleFashion.PrepareFriend((uint)row["girl"], owner, (int)row["background"], 0,
                    (uint)row["owner"]["coat_equip"], (uint)row["owner"]["outer_equip"], database);
                var expected = Read(row["expected"]);
                if (!actual.Cloth.SequenceEqual(expected.Cloth) || !actual.Variants.SequenceEqual(expected.Variants) ||
                    !actual.Items.SequenceEqual(expected.Items) || !actual.GeneratedItems.SequenceEqual(expected.GeneratedItems) ||
                    actual.Hair != expected.Hair || !actual.Color.SequenceEqual(expected.Color))
                    throw new InvalidOperationException($"Visible descriptor {count}: actual={Newtonsoft.Json.JsonConvert.SerializeObject(actual)} native={row}");
                if (Newtonsoft.Json.JsonConvert.SerializeObject(owner) != before)
                    throw new InvalidOperationException("Visible descriptor changed the coordinate owner/history");
                count++;
            }
            Debug.Log($"LOVEPLUS_VISIBLE_FASHION_OK: {count} complete native descriptors, owner preserved");
            VerifyPublication(fixture, database);
            VerifyUmbrellaCaller();
            VerifyItemMaskCommands(database);
        }

        private static void VerifyPublication(JObject fixture, LovePlusFashionDocument database)
        {
            var host = new GameObject("Native visible Fashion publication regression");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var type = fashion.GetType();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var count = 0;
                foreach (var row in fixture["cases"].Where(row => (int)row["owner"]["context"] == 1))
                {
                    var girl = (uint)row["girl"];
                    fashion.ResetCharacter(girl);
                    fashion.InitializeCharacter(girl);
                    var owner = type.GetMethod("RequireState", flags).Invoke(fashion, new object[] { girl });
                    type.GetMethod("RestoreCoordinateAppearance", flags).Invoke(fashion,
                        new object[] { owner, girl, Read(row["owner"]) });
                    owner.GetType().GetField("HasCloth").SetValue(owner, true);
                    owner.GetType().GetField("Mp3Equip").SetValue(owner, (uint)row["owner"]["equip"]);
                    owner.GetType().GetField("CoatEquip").SetValue(owner, (uint)row["owner"]["coat_equip"]);
                    owner.GetType().GetField("OuterEquip").SetValue(owner, (uint)row["owner"]["outer_equip"]);
                    fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                        { CurrentBackground = () => (int)row["background"] });
                    LovePlusCommittedFashionState committed = null;
                    LovePlusFashionItemVisualState items = null;
                    Action<LovePlusCommittedFashionState> capture = value => committed = value;
                    Action<LovePlusFashionItemVisualState> captureItems = value => items = value;
                    fashion.FashionCommitted += capture;
                    fashion.ItemVisualStateRequested += captureItems;
                    fashion.Commit(girl);
                    fashion.FashionCommitted -= capture;
                    fashion.ItemVisualStateRequested -= captureItems;
                    var expected = Read(row["expected"]);
                    var expectedItems = expected.GeneratedItems.Concat(expected.Items).Where(value => value >= 0)
                        .Select(value => (uint)value).Distinct().ToArray();
                    if (committed == null || !committed.NativeActiveItemOrder.SequenceEqual(expectedItems) ||
                        items == null || !items.ActiveItems.OrderBy(value => value).SequenceEqual(expectedItems.OrderBy(value => value)) ||
                        committed.HairResolution?.Selector != (uint)expected.Hair)
                        throw new InvalidOperationException("Prepared descriptor was lost before model/item publication: " + row);
                    if (!fashion.CaptureCoordinateAppearance(girl).Items.SequenceEqual(Read(row["owner"]).Items))
                        throw new InvalidOperationException("Publication cleared the saved candidate accessories");
                    count++;
                }
                if (count != 288) throw new InvalidOperationException("Incomplete visible Fashion publication fixture");
                Debug.Log($"LOVEPLUS_VISIBLE_FASHION_PUBLICATION_OK: {count} actual commits and item publications");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void VerifyUmbrellaCaller()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/fashion-complete-20260930/native-script-umbrella.json"));
            var count = 0;
            foreach (var row in fixture["cases"])
            {
                var before = Read(row["before"]);
                var actual = LovePlusScriptUmbrella.Apply((uint)row["girl"], before,
                    (int)row["background"], (uint)row["weather"], (uint)row["mode"]);
                if (!actual.Items.SequenceEqual(Read(row["expected"]).Items))
                    throw new InvalidOperationException("ScriptProcess umbrella differs from original caller: " + row);
                if (!before.Items.SequenceEqual(Read(row["before"]).Items))
                    throw new InvalidOperationException("ScriptProcess umbrella changed the source descriptor");
                count++;
            }
            if (count != 864) throw new InvalidOperationException("Incomplete original umbrella caller fixture");
            Debug.Log($"LOVEPLUS_SCRIPT_UMBRELLA_OK: {count} original on-character weather/type/background cases");
        }

        private static void VerifyItemMaskCommands(LovePlusFashionDocument database)
        {
            var fixture = JObject.Parse(File.ReadAllText("build/fashion-complete-20260930/native-item-mask.json"));
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState();
            var runtime = new ScenarioRuntime(state, registry) { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            uint Execute(ScenarioRuntime target, uint id, params uint[] args) => registry.Execute((NativeCommandContext)Activator.CreateInstance(
                typeof(NativeCommandContext), BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { target, new ScenarioOperation { op = "call_native", function_id = id,
                    function = "native-mask-fixture", argument_count = args.Length }, args }, null)).ReturnValue;
            uint LegacyKey(uint girl) => unchecked(0xA5000000u + 952u * 65537u + girl);
            foreach (var row in fixture["cases"])
            {
                var args = row["args"].Values<uint>().ToArray();
                var girl = args.Last();
                state.WriteNativeValue(LegacyKey(girl), 137);
                var otherGirl = (girl + 1) % 3;
                Execute(runtime, 952, 0, 0, girl);
                Execute(runtime, 952, (uint)row["initial"], girl);
                Execute(runtime, 952, 0, 0, otherGirl);
                Execute(runtime, 952, 91, otherGirl);
                var expected = (uint)row["expected"];
                if (Execute(runtime, 952, args) != args.Length ||
                    Execute(runtime, 1175, 123, girl) != expected ||
                    Execute(runtime, 1175, otherGirl) != 91 ||
                    state.ReadNativeValue(LegacyKey(girl)) != 137)
                    throw new InvalidOperationException("Item-mask command differs from original ARM: " + row);
            }
            Execute(runtime, 952, 0, 0, 0);
            Execute(runtime, 952, 256, 0x10002, 0);
            Execute(runtime, 952, uint.MaxValue, uint.MaxValue);
            if (Execute(runtime, 1175, 0) != 2 || Execute(runtime, 1175) != 0 ||
                Execute(runtime, 1175, uint.MaxValue) != 0 || Execute(runtime, 952, 0) != 1)
                throw new InvalidOperationException("Item-mask ABI lost optional full-word enable, arity or girl selector bounds.");
            var restored = new ScenarioRuntime(ScenarioGameState.FromSnapshot(state.CaptureSnapshot()), registry)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            var noProcess = new ScenarioRuntime(state, registry);
            if (Execute(restored, 1175, 0) != 0 || Execute(noProcess, 952, 4, 0) != 2 ||
                Execute(noProcess, 1175, 0) != 0 || Execute(runtime, 1175, 0) != 2)
                throw new InvalidOperationException("Fresh Fashion inherited an old mask, or absent Process wrote an existing Fashion.");
            state.WriteNativeValue(LovePlusScriptUmbrella.TypeStateKey, 2);
            Execute(runtime, 601, 255);
            if (state.ReadNativeValue(LovePlusScriptUmbrella.TypeStateKey) != 2)
                throw new InvalidOperationException("Invalid umbrella mode changed the ScriptProcess owner");
            foreach (var row in fixture["preparations"])
            {
                var actual = LovePlusVisibleFashion.PrepareFriend((uint)row["girl"], Read(row["owner"]),
                    (int)row["background"], 0, (uint)row["owner"]["coat_equip"], (uint)row["owner"]["outer_equip"],
                    database, (byte)row["mask"]);
                var expected = Read(row["expected"]);
                if (!actual.Cloth.SequenceEqual(expected.Cloth) || !actual.Items.SequenceEqual(expected.Items) ||
                    !actual.GeneratedItems.SequenceEqual(expected.GeneratedItems) || actual.Hair != expected.Hair)
                    throw new InvalidOperationException("Native item mask was lost during descriptor preparation: " + row);
            }
            VerifyMaskPublication(database, fixture, runtime, Execute);
            Debug.Log($"LOVEPLUS_ITEM_MASK_COMMANDS_OK: {fixture["cases"].Count()} original VM writes/getters, {fixture["preparations"].Count()} prepared descriptors");
        }

        private static void VerifyMaskPublication(LovePlusFashionDocument database, JObject fixture,
            ScenarioRuntime runtime, Func<ScenarioRuntime, uint, uint[], uint> execute)
        {
            var host = new GameObject("Fashion+5e projection and on regression");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                //Bind as the actual Bootstrap does even when the Process and
                //Fashion manager have distinct lifetimes.
                var manager = new object();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = fashion.GetType();
                var mask = (LovePlusFashionItemMaskState)type.GetMethod("SelectScriptItemMaskOwner", flags)
                    .Invoke(fashion, new[] { manager });
                LovePlusFashionDisplayCommands.Bind(runtime, new LovePlusFashionDisplayCommands.Inputs { ItemMask = mask });
                var count = 0;
                foreach (var row in fixture["preparations"].Where(row => (int)row["owner"]["context"] == 1 &&
                    (int)row["mask"] != 0))
                {
                    var girl = (uint)row["girl"];
                    var background = (int)row["background"];
                    fashion.ResetCharacter(girl);
                    var owner = type.GetMethod("RequireState", flags).Invoke(fashion, new object[] { girl });
                    type.GetMethod("RestoreCoordinateAppearance", flags).Invoke(fashion,
                        new object[] { owner, girl, Read(row["owner"]) });
                    owner.GetType().GetField("HasCloth").SetValue(owner, true);
                    owner.GetType().GetField("Mp3Equip").SetValue(owner, (uint)row["owner"]["equip"]);
                    owner.GetType().GetField("CoatEquip").SetValue(owner, (uint)row["owner"]["coat_equip"]);
                    owner.GetType().GetField("OuterEquip").SetValue(owner, (uint)row["owner"]["outer_equip"]);
                    fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment { CurrentBackground = () => background });
                    LovePlusCommittedFashionState committed = null;
                    Action<LovePlusCommittedFashionState> capture = value => committed = value;
                    fashion.FashionCommitted += capture;
                    execute(runtime, 952, new uint[] { 0, 0, girl });
                    execute(runtime, 952, new[] { (uint)row["mask"], girl });
                    if (committed != null) throw new InvalidOperationException("952 prematurely committed the Actor.");
                    var query = fashion.CaptureScriptQueryAppearance(girl, background);
                    fashion.Commit(girl);
                    fashion.FashionCommitted -= capture;
                    var expected = Read(row["expected"]);
                    var expectedItems = expected.GeneratedItems.Concat(expected.Items).Where(value => value >= 0)
                        .Select(value => (uint)value).Distinct();
                    if (!query.Items.SequenceEqual(expected.Items) || !query.GeneratedItems.SequenceEqual(expected.GeneratedItems) ||
                        committed == null || !committed.NativeActiveItemOrder.SequenceEqual(expectedItems))
                        throw new InvalidOperationException("Fashion+5e was lost before projection or actual on: " + row);
                    count++;
                }
                if (count == 0) throw new InvalidOperationException("Missing authored Fashion+5e publication cases.");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        internal static LovePlusCoordinateAppearance Read(JToken row) => new LovePlusCoordinateAppearance
        {
            Cloth = row["cloth"].Select(value => (int)value[0]).ToArray(),
            Variants = row["cloth"].Select(value => (uint)value[1]).ToArray(),
            Items = row["items"].Values<int>().ToArray(), GeneratedItems = row["generated_items"].Values<int>().ToArray(),
            Hair = (int)row["hair"], Color = row["color"].Values<uint>().ToArray()
        };

        public static void RunIndoorUmbrellaQueryFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            LovePlusScriptUmbrella.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeUmbrella.json")));
            var bgJson = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_backgrounds_v1");
            if (bgJson == null) throw new InvalidOperationException("Missing unity_backgrounds_v1 resource.");
            var bgDoc = LovePlusBackgroundDocument.FromJson(bgJson.text);

            var host = new GameObject("IndoorUmbrellaQueryHost");
            try
            {
                var bgController = host.AddComponent<LovePlusBackgroundPresentationController>();
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                typeof(LovePlusDemoBootstrap)
                    .GetField("backgroundPresentation", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(bootstrap, bgController);
                var captureMethod = typeof(LovePlusDemoBootstrap)
                    .GetMethod("CaptureUmbrellaQueryBackground", BindingFlags.Instance | BindingFlags.NonPublic);
                var currentProp = typeof(LovePlusBackgroundPresentationController)
                    .GetProperty("Current", BindingFlags.Instance | BindingFlags.Public);

                int? CaptureQueryBg() => (int?)captureMethod.Invoke(bootstrap, null);

                // Indoor Manaka room (logical selector 139 -> resolved background_id 10714..10717) on snowy/rainy day (weather=3).
                if (!bgDoc.TryResolve(139u, 0u, out var indoorRes))
                    throw new InvalidOperationException("Failed to resolve indoor Manaka room selector 139.");
                currentProp.SetValue(bgController, indoorRes);
                var indoorQueryBg = CaptureQueryBg();
                if (bgController.CurrentScriptBackground != 139 ||
                    indoorQueryBg != unchecked((short)indoorRes.Resource.background_id) ||
                    indoorQueryBg == 139)
                    throw new InvalidOperationException(
                        $"CaptureUmbrellaQueryBackground returned logical selector instead of resolved background_id: script={bgController.CurrentScriptBackground}, query={indoorQueryBg}, resolved={indoorRes.Resource.background_id}");

                if (LovePlusScriptUmbrella.IsAllowed(3u, 1u, null, false, indoorQueryBg, 77, 0))
                    throw new InvalidOperationException("Indoor room (selector 139, resolved " + indoorQueryBg + ") falsely allowed umbrella in weather=3.");
                if (LovePlusScriptUmbrella.CameraRemapAllowed(3u, false, indoorQueryBg, 77))
                    throw new InvalidOperationException("Indoor room falsely allowed umbrella camera remap.");

                // Verify native 226 scheduled umbrella query returns 1 (no umbrella) indoors and 0 (umbrella) outdoors.
                var state = new ScenarioGameState();
                var process = new LovePlusLoverScriptProcessState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands) { ScriptWeather = 3u, LoverScriptProcess = process };
                var visible = new LovePlusCoordinateAppearance();
                visible.Cloth[0] = 77;
                LovePlusLoverDateUmbrellaQuery.ConfigureScheduled(commands, runtime, process, CaptureQueryBg, _ => visible);
                uint Exec226() => commands.Execute((NativeCommandContext)Activator.CreateInstance(
                    typeof(NativeCommandContext), BindingFlags.Instance | BindingFlags.NonPublic, null,
                    new object[] { runtime, new ScenarioOperation { op = "call_native", function_id = 226,
                        function = "umbrella-query", argument_count = 1 }, new uint[] { 0 } }, null)).ReturnValue;
                if (Exec226() != 1u)
                    throw new InvalidOperationException("Native 226 indoors (selector 139) returned 0 (umbrella active) instead of 1.");

                // Outdoor spot (logical selector 0 -> resolved 10001..10006) in weather=3 must still allow umbrella.
                if (!bgDoc.TryResolve(0u, 0u, out var outdoorRes))
                    throw new InvalidOperationException("Failed to resolve outdoor selector 0.");
                currentProp.SetValue(bgController, outdoorRes);
                var outdoorQueryBg = CaptureQueryBg();
                if (outdoorQueryBg != unchecked((short)outdoorRes.Resource.background_id) ||
                    !LovePlusScriptUmbrella.IsAllowed(3u, 1u, null, false, outdoorQueryBg, 77, 0) ||
                    Exec226() != 0u)
                    throw new InvalidOperationException("Outdoor spot (selector 0, resolved " + outdoorQueryBg + ") failed umbrella allowance in weather=3.");

                Debug.Log($"LOVEPLUS_INDOOR_UMBRELLA_QUERY_OK indoor={indoorQueryBg}(sel=139,allowed=false) outdoor={outdoorQueryBg}(sel=0,allowed=true)");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
