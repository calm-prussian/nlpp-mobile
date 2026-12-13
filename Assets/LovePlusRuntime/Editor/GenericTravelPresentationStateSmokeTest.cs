using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using LovePlus.Demo;
using LovePlus.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Command/owner components only. Fake presentation records ABI;
    /// it is not a graphical travel-CG or BookMonth renderer acceptance.</summary>
    public static class GenericTravelPresentationStateSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_GENERIC_TRAVEL_PRESENTATION_PASS " + Verify());

        public static string Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/travel_sprite_command_native.json"));
            var state = new ScenarioGameState(); state.WriteGlobal(60, 71); state.WriteNativeValue(421, 81);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var count = 0;
            foreach (var row in proof["commands"])
            {
                var sprite = (bool)row["process"] ? new Sprite() : null;
                var background = new Background();
                var registry = new NativeCommandRegistry();
                LovePlusTravelSpriteCommands.Configure(registry, sprite, background);
                var vm = new ScenarioRuntime(state, registry) { RejectGenericPortableCommands = true };
                if ((bool)row["process"])
                    LovePlusTravelSpriteCommands.Bind(vm, new LovePlusTravelSpriteCommands.Inputs
                    {
                        Replay = (byte)row["replay"], Month = () => (int)row["month"],
                        LiveHairFamily = () => 2,
                        CurrentGirl = () => 0,
                        Appearance = _ => null, //Original command fixture has no Fashion owner.
                        Validate = () => { }
                    });
                var result = Execute(vm, Call((int)row["native"], row["arguments"].Values<uint>().ToArray()));
                Need(result == (uint)row["result"], "Original travel-sprite return differs.");
                var nativeEvents = row["events"].ToArray();
                var actual = new List<string>();
                if (sprite?.Shown == true)
                {
                    actual.Add("show"); actual.Add("background"); actual.Add("gallery");
                    var expected = nativeEvents[0];
                    Need(sprite.Selector == (uint)expected["registers"][1] && sprite.Girl == (uint)expected["registers"][2] &&
                        sprite.Variant == unchecked((int)(uint)expected["registers"][3]) &&
                        sprite.Season == (uint)expected["stack"][0] && sprite.Display == ((uint)expected["stack"][1] != 0),
                        "Travel sprite lost selector/girl/season/variant/display ABI.");
                    Need(sprite.Gallery == (sprite.Selector, sprite.Girl, sprite.Season, sprite.Variant),
                        "The requested gallery tuple differs from the displayed tuple.");
                    Need(background.Values.SequenceEqual(new[] { false }), "Travel show did not hide its background.");
                }
                else if (sprite?.Ended == true)
                {
                    actual.Add("hide"); actual.Add("background");
                    Need(background.Values.SequenceEqual(new[] { true }), "Travel close did not restore its background.");
                }
                else Need(background.Values.Count == 0, "A no-op travel command changed the background.");
                Need(actual.SequenceEqual(nativeEvents.Select(item => (string)item["kind"])), "Original travel presentation call shape differs.");
                Unchanged(vm, state, before); count++;
            }

            LovePlusVisibleFashion.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeVisibleFashion.json"));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json"));
            var queries = new NativeCommandRegistry();
            LovePlusTravelSpriteCommands.Configure(queries, null, null);
            var runtime = new ScenarioRuntime(state, queries) { RejectGenericPortableCommands = true };
            var eligibility = 0;
            foreach (var row in proof["eligibility"])
            {
                var girl = (uint)row["girl"];
                var look = new LovePlusCoordinateAppearance { Hair = (int)row["hair"] };
                look.Cloth[0] = (int)row["body"];
                look.Color = row["skin"].Values<uint>().ToArray(); //Historical JSON label; native hair tint.
                LovePlusTravelSpriteCommands.Bind(runtime, new LovePlusTravelSpriteCommands.Inputs
                {
                    Replay = 0, Month = () => (int)row["month"], CurrentGirl = () => girl,
                    LiveHairFamily = () => throw new Exception("423 must read its Fashion hair, not live210."),
                    Appearance = requested => requested == girl ? look : throw new Exception("Wrong Fashion heroine."),
                    Validate = () => { }
                });
                var result = eligibility % 2 == 0 ? Execute(runtime, Call(423)) : Execute(runtime, Call(423, 999, girl));
                Need(result == (uint)row["result"], "423 differs from original40fe54: " + row);
                Unchanged(runtime, state, before); eligibility++;
            }
            VerifyRetirement(state);
            var visibility = VerifyItemAbi(state, before);
            VerifyVisibilityLayers();
            return $"opcode={count} eligibility={eligibility} itemABI={visibility}; guarded transient components, no graphics claims";
        }

        private static void VerifyRetirement(ScenarioGameState state)
        {
            var active = true; var sprite = new Sprite(); var background = new Background();
            var registry = new NativeCommandRegistry();
            LovePlusTravelSpriteCommands.Configure(registry, sprite, background);
            var vm = new ScenarioRuntime(state, registry);
            LovePlusTravelSpriteCommands.Bind(vm, new LovePlusTravelSpriteCommands.Inputs
            { Month = () => 3, Appearance = _ => null, LiveHairFamily = () => 2,
                Validate = () => { if (!active) throw new InvalidOperationException("retired"); } });
            active = false;
            foreach (var native in new[] { 421, 422, 423 })
                NeedFailure(vm, native, native == 421 ? new uint[] { 2062, 0 } : Array.Empty<uint>());
            Need(!sprite.Shown && !sprite.Ended && background.Values.Count == 0, "Retired VM changed a newer presentation.");
            //Fewer than two421 args return before reading the original owner.
            Need(Execute(vm, Call(421, 2062)) == 1, "421 read an owner for insufficient arguments.");
        }

        private static int VerifyItemAbi(ScenarioGameState state, string before)
        {
            var count = 0;
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 1 }, new uint[] { 0, 379 },
                new uint[] { 256, 0x10000 + 379 }, new uint[] { 7, 11, 1, 0xffff } })
            foreach (var present in new[] { false, true })
            {
                var registry = new NativeCommandRegistry(); var sink = present ? new Item() : null;
                LovePlusCharacterItemVisibilityCommands.Configure(registry, sink);
                var vm = new ScenarioRuntime(state, registry);
                if (sink != null) sink.Current = vm;
                Need(Execute(vm, Call(1065, args)) == args.Length, "1065 did not preserve arity.");
                if (present && args.Length >= 2)
                    Need(sink.Calls == 1 && sink.Selector == unchecked((short)args[args.Length - 1]) &&
                        sink.Visible == (args[args.Length - 2] != 0), "1065 ABI truncation or visibility differs.");
                else Need(sink == null || sink.Calls == 0, "1065 read an absent owner or incomplete arguments.");
                Unchanged(vm, state, before);
                if (present)
                {
                    sink.Current = null;
                    NeedFailure(vm, 1065, new uint[] { 1, 379 });
                }
                count++;
            }
            return count;
        }

        private static void VerifyVisibilityLayers()
        {
            var root = new GameObject("Item visibility component fixture");
            var body = new GameObject("Body node"); body.transform.SetParent(root.transform, false);
            var item = new GameObject("book::Item node"); item.transform.SetParent(root.transform, false);
            var mesh = new GameObject("book::Item mesh"); mesh.transform.SetParent(item.transform, false);
            var renderer = mesh.AddComponent<MeshRenderer>();
            var shader = Shader.Find("Hidden/InternalErrorShader") ?? Shader.Find("UI/Default");
            Need(shader != null, "The Unity component fixture needs a builtin shader.");
            var material = new Material(shader) { name = "Fixture source material" };
            var hidden = new Material(shader) { name = "Fixture hidden material" };
            try
            {
                renderer.sharedMaterial = material;
                //Explicit already-published fixture. Bypass GLB/resource loading,
                //then run the actual visibility methods rather than reimplement them.
                var model = (LovePlusLoadedDebugModel)FormatterServices.GetUninitializedObject(typeof(LovePlusLoadedDebugModel));
                Field(model, "<Container>k__BackingField", item);
                Field(model, "renderers", new Renderer[] { renderer });
                Field(model, "hiddenRoles", new HashSet<string>(StringComparer.Ordinal));
                Field(model, "hiddenRenderers", new HashSet<string>(StringComparer.Ordinal));
                Field(model, "hiddenMaterials", new HashSet<string>(StringComparer.Ordinal));
                Field(model, "pbrMaterials", new Dictionary<Renderer, Material[]> { [renderer] = new[] { material } });
                Field(model, "unlitMaterials", new Dictionary<Renderer, Material[]> { [renderer] = new[] { material } });
                Field(model, "hiddenMaterial", hidden);
                var session = (LovePlusExternalModelCommandSession)FormatterServices.GetUninitializedObject(typeof(LovePlusExternalModelCommandSession));
                var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
                Field(session, "fallbackAvatar", avatar); Field(session, "active", true);
                Field(session, "publishedVisuals", new Dictionary<IDisposable, GameObject>
                { [new Marker()] = body, [model] = item });
                bool Visible() => renderer.enabled && renderer.gameObject.activeInHierarchy;

                session.SetVisible(false); model.SetRendererVisible(renderer, true);
                Need(!Visible(), "An item show request escaped the hidden actor channel.");
                session.SetVisible(true); Need(Visible(), "Actor show did not restore the saved item request.");
                model.SetRendererVisible(renderer, false); session.SetVisible(false); session.SetVisible(true);
                Need(!Visible(), "Actor hide/show forgot the independent item hide request.");
                model.SetRoleVisible("book", false); model.SetRendererVisible(renderer, true);
                Need(!Visible(), "An item command removed an independent role hide.");
                model.SetRoleVisible("book", true); Need(Visible(), "Role restore lost the item request.");
                model.SetMaterialVisible(material.name, false);
                model.SetRendererVisible(renderer, false); model.SetRendererVisible(renderer, true);
                session.SetVisible(false); session.SetVisible(true);
                Need(renderer.sharedMaterial == hidden && !model.IsMaterialVisible(material.name),
                    "Item or actor visibility removed an independent material hide.");
                model.SetMaterialVisible(material.name, true);
                Need(renderer.sharedMaterial == material, "Material restore lost its actual source material.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material); UnityEngine.Object.DestroyImmediate(hidden);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void Field(object owner, string name, object value) => owner.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, value);
        private sealed class Marker : IDisposable { public void Dispose() { } }

        private static void Unchanged(ScenarioRuntime vm, ScenarioGameState state, string before)
        {
            Need(vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0 &&
                before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Presentation command changed saved state/RNG or waited.");
        }
        private static void NeedFailure(ScenarioRuntime vm, int native, uint[] args)
        { try { Execute(vm, Call(native, args)); } catch (InvalidOperationException) { return; } throw new Exception("Retired owner accepted native" + native); }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private sealed class Sprite : IScenarioExplicitEventSpriteSink
        {
            public uint EventSpriteMaskIndex => 71;
            public int EventSpriteVariant => 81;
            public bool Shown, Ended, Display;
            public uint Selector, Girl, Season;
            public int Variant;
            public (uint, uint, uint, int) Gallery;
            public void StartEventSprite(uint selector, uint girl, bool display) => throw new Exception("Travel used the implicit lookup.");
            public void StartEventSprite(uint selector, uint girl, uint season, int variant, bool display)
            { Shown = true; Selector = selector; Girl = girl; Season = season; Variant = variant; Display = display; Gallery = (selector, girl, season, variant); }
            public void EndEventSprite() => Ended = true;
        }
        private sealed class Background : IScenarioBackgroundSink, IScenarioBackgroundVisibilitySink
        {
            public readonly List<bool> Values = new List<bool>();
            public void SetBackground(uint value, uint first, uint second) => throw new Exception("Travel rewrote the background selector.");
            public void SetBackgroundVisible(bool visible) => Values.Add(visible);
        }
        private sealed class Item : IScenarioCharacterItemVisibilitySink
        {
            public ScenarioRuntime Current;
            public int Calls; public short Selector; public bool Visible;
            public void SetCharacterItemVisible(NativeCommandContext context, short selector, bool visible)
            {
                if (!ReferenceEquals(context.Runtime, Current)) throw new InvalidOperationException("retired item sink");
                Calls++; Selector = selector; Visible = visible;
            }
        }
    }
}
