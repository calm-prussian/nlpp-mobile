using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCapsuleFallbackSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var native = JObject.Parse(File.ReadAllText("tools/data/capsule_fallback_native.json"));
            Need((string)native["code_sha256"] == LovePlusCapsuleGalleryCatalog.CodeSha256, "original input identity");
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText("build/LovePlusContent/v1/performance/unity_fashion_v1.json"));
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-capsule-fallback-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var host = new GameObject("Private Capsule Fashion checks");
            try
            {
                var presenter = host.AddComponent<LovePlusFashionPresentationController>(); presenter.Initialize(database);
                presenter.ResetAllCharacters();
                presenter.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                { CurrentState = () => throw new Exception("Borrowed live root"), CurrentBackground = () => throw new Exception("Borrowed live background") });
                var live = Enumerable.Range(0, 3).Select(g => JsonConvert.SerializeObject(presenter.CaptureState((uint)g))).ToArray();
                var visible = Enumerable.Range(0, 3).Select(g => presenter.CaptureCoordinateAppearance((uint)g).ToNativeDescriptor()).ToArray();
                var events = 0;
                presenter.AppearanceChanged += _ => events++; presenter.FashionCommitted += _ => events++;
                presenter.ItemVisualStateRequested += _ => events++; presenter.VisualStateRequested += _ => events++;
                var store = new LovePlusJsonSaveStore(directory);
                foreach (var row in native["rows"])
                {
                    var document = Source(row); store.Save("save01", document);
                    var disk = File.ReadAllBytes(Path.Combine(directory, "save01.json"));
                    var associated = store.LoadCapsuleAssociatedSlot(0); var girl = (uint)row["girl"];
                    var selected = (int)row["mode"] == 2 && (uint)row["selected"] == girl;
                    var actual = associated.CaptureFashion(girl, 0x8b, false, presenter.CaptureCapsuleAssociatedFashion);
                    Array.Fill(actual.Items, -1); //43d6c0 clears only these after41d7ac.
                    var expected = row["expected"].ToObject<LovePlusCoordinateAppearance>();
                    Need(actual.ToNativeDescriptor().SequenceEqual(expected.ToNativeDescriptor()), "60 native constructed/associated/filter0 descriptors: " + row["mode"] + "/" + girl + "/" + row["selected"] + "/" + row["variant"]);
                    var privateLover = PrivateLover(associated);
                    var after = JObject.FromObject(privateLover.Appearance);
                    foreach (var field in ((JObject)row["after"]).Properties())
                    {
                        //IsValid is a computed portable getter, absent from
                        //the native descriptor. Compare all actual42 bytes.
                        if (field.Name == "casual_descriptor_0c" || field.Name == "date_descriptor_48")
                            Need(after[field.Name].ToObject<LovePlusCoordinateAppearance>().ToNativeDescriptor().SequenceEqual(
                                field.Value.ToObject<LovePlusCoordinateAppearance>().ToNativeDescriptor()), "exact native Style descriptor " + field.Name);
                        else Need(JToken.DeepEquals(after[field.Name], field.Value), "exact native private Style field " + field.Name);
                    }
                    Need(File.ReadAllBytes(Path.Combine(directory, "save01.json")).SequenceEqual(disk), "associated normal save stays byte identical");
                    for (uint axis = 0; axis < 3; axis++)
                        Need(live[axis] == JsonConvert.SerializeObject(presenter.CaptureState(axis)) &&
                            visible[axis].SequenceEqual(presenter.CaptureCoordinateAppearance(axis).ToNativeDescriptor()), "live Fashion state isolated");
                    Need(events == 0, "no live presentation/event side effects");
                    var before = JsonConvert.SerializeObject(privateLover.CaptureSnapshot());
                    Expect<InvalidOperationException>(() => associated.CaptureFashion(girl, 0x8b, false, (g, a, f) =>
                    { if (a != null) a.flags_20c = 12345; throw new InvalidOperationException("Explicit projection failure"); }));
                    Need(JsonConvert.SerializeObject(privateLover.CaptureSnapshot()) == before, "failed private projection cannot publish partial state");
                    Expect<ArgumentOutOfRangeException>(() => associated.CaptureFashion(girl, 0, false, presenter.CaptureCapsuleAssociatedFashion));
                    Expect<ArgumentOutOfRangeException>(() => associated.CaptureFashion(girl, 0x8b, true, presenter.CaptureCapsuleAssociatedFashion));
                    if (selected)
                    {
                        var original = document.progression.lover_mode.appearance;
                        document.progression.lover_mode.appearance = null; store.Save("save01", document);
                        associated = store.LoadCapsuleAssociatedSlot(0);
                        Expect<InvalidOperationException>(() => associated.CaptureFashion(girl, 0x8b, false,
                            (g, a, f) => throw new Exception("Unknown Style must fail before the presenter")));
                        original.casual_descriptor_0c = null; document.progression.lover_mode.appearance = original;
                        store.Save("save01", document); associated = store.LoadCapsuleAssociatedSlot(0);
                        Expect<InvalidOperationException>(() => associated.CaptureFashion(girl, 0x8b, false,
                            (g, a, f) => throw new Exception("Unknown casual descriptor must fail before the presenter")));
                    }
                }
                Need(events == 0, "all source branches leave live callbacks untouched");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); Directory.Delete(directory, true); }
            Debug.Log("LOVEPLUS_CAPSULE_FALLBACK_OK: " + checks + " original Fashion/associated-save/unknown/isolation checks");
        }

        private static LovePlusSaveDocument Source(JToken row)
        {
            var game = new ScenarioGameState();
            LovePlusLoverHerNameSession.InitializeNewPlayer(game); LovePlusLoverPlayerNameSession.InitializeNativeConstructor(game);
            var document = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), game, 17);
            var girl = (int)row["selected"]; var personality = LovePlusNativePersonalityState.CreateFriend((uint)girl);
            document.progression.profile_girl = (uint)row["girl"];
            var relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
            relationship.growth_value_7c = 0; relationship.growth_previous_7e = 0; relationship.growth_lower_80 = 0; relationship.growth_upper_82 = 32;
            document.progression.lover_mode = new LovePlusLoverModeSnapshot
            {
                availability = 1, native_mode = (int)row["mode"], girl_id = girl,
                relationship_started_date = "2027-03-01", last_update_date = "2027-03-01",
                shared = new LovePlusLoverTransitionSource { character_type = personality.kind, pending_type = personality.pending,
                    byte_40 = 0, byte_50 = 0, native_personality = personality },
                appearance = row["source"].ToObject<LovePlusLoverAppearanceState>(), fashion_relationship = relationship,
                daily_relationship = LovePlusLoverRelationshipDaily.CreateNew(), feeling = 128, feeling_previous = 128,
                friendship = 0, friendship_previous = 0, counters = new byte[LovePlusLoverModeState.CounterCount], elapsed_counter = 0
            };
            return document;
        }

        private static LovePlusLoverModeState PrivateLover(LovePlusCapsuleAssociatedSave associated) =>
            (LovePlusLoverModeState)typeof(LovePlusCapsuleAssociatedSave).GetField("lover", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(associated);
        private static void Need(bool value, string label) { checks++; if (!value) throw new InvalidOperationException(label); }
        private static void Expect<T>(Action action) where T : Exception
        { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
