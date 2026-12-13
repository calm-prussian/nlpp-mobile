using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private sealed class RoomEventProof
        {
            public uint Native, Stage;
            public uint[] Arguments;
            public ulong Token;
            public bool NativeDispatchObserved, Started, SawDialogue, Returned;
            public uint ReturnValue;
            public object FoodAtDialogue;
        }
        private static readonly List<RoomEventProof> roomEventCalls = new List<RoomEventProof>();
        private static readonly List<object> roomFoodCommands = new List<object>();
        private static readonly List<object> feedingQueries = new List<object>();
        private static int foodHerResults, foodMeResults;
        private static readonly List<object> dateEventGiftCommands = new List<object>();
        private static readonly HashSet<ScenarioRuntime> roomEventRuntimes = new HashSet<ScenarioRuntime>();
        private static readonly Dictionary<ulong, uint> roomEventKinds = new Dictionary<ulong, uint>();
        private static void ResetRoomEvents()
        {
            roomEventCalls.Clear(); roomFoodCommands.Clear(); feedingQueries.Clear(); dateEventGiftCommands.Clear(); roomEventRuntimes.Clear(); roomEventKinds.Clear();
            foodHerResults = foodMeResults = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_room_event_native.json"));
            foreach (var table in proof["tables"])
            {
                var query = proof["graph"]["queries"].Single(value => Convert.ToUInt32((string)value["hash"], 16) == (uint)table["hash"]);
                foreach (var row in query["paths"])
                    roomEventKinds[Convert.ToUInt64((string)row["token"], 16) & 0xffffffffffff0000UL] = (uint)table["command"];
            }
        }
        private static void ObserveRoomEvents(ScenarioRuntime runtime, LovePlusLoverDateSession session)
        {
            if (runtime == null) return;
            if (roomEventRuntimes.Add(runtime))
            {
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    var id = context.Operation.function_id;
                    ObserveAdvancedObento(context, result, session);
                    if (requiredFeeding != null && session.Date.Stage == 8 &&
                        (id is 77 or 82 or 85 || id >= 533 && id <= 563 || id is 571 or 588 or 603 or 611 or 872 or 1083))
                    {
                        if (id == 541 && result.ReturnValue != 0) foodHerResults++;
                        if (id == 552 && result.ReturnValue != 0) foodMeResults++;
                        feedingQueries.Add(new { id, phase, stage = session.Date.Stage, arguments = context.Arguments.ToArray(),
                            result = result.ReturnValue, source = runtime.CurrentScenarioObject?.route?.Key,
                            offsets = context.Operation.source_offsets,
                            globals = new[] { 46, 47, 93, 95, 97 }.ToDictionary(slot => slot, context.GameState.ReadGlobal),
                            random = context.GameState.CaptureRandomState() });
                        File.WriteAllText(Path.Combine(output, "feeding-queries.json"), JArray.FromObject(feedingQueries).ToString());
                    }
                    if (id == 1009 || id == 352 || id == 894 || id == 399)
                        dateEventGiftCommands.Add(new { id, stage = session.Date.Stage, arguments = context.Arguments,
                            result = result.ReturnValue, source = runtime.CurrentScenarioObject?.route?.Key });
                    if (id == 564 || id == 565 || id == 569 || id == 625 || id == 623 || id == 624 || id == 741 || id == 661)
                        roomFoodCommands.Add(new { id, stage = session.Date.Stage, arguments = context.Arguments,
                            source = runtime.CurrentScenarioObject?.route?.Key, food = CaptureRoomFood(session) });
                    if (context.Operation.function_id != 802 && context.Operation.function_id != 803) return;
                    roomEventCalls.Add(new RoomEventProof { Native = (uint)context.Operation.function_id,
                        Stage = session.Date.Stage, Arguments = context.Arguments.ToArray(), Token = result.ScriptCallToken,
                        NativeDispatchObserved = true });
                };
                runtime.ScriptCallStarted += (_, target) =>
                {
                    var item = roomEventCalls.LastOrDefault(value => !value.Started &&
                        (value.Token & 0xffffffffffff0000UL) == target.route.Key);
                    if (item != null) item.Started = true;
                };
                runtime.ScriptCallReturned += (target, result) =>
                {
                    var item = roomEventCalls.LastOrDefault(value => value.Started && !value.Returned &&
                        (value.Token & 0xffffffffffff0000UL) == target.route.Key);
                    if (item != null) { item.Returned = true; item.ReturnValue = result; }
                };
            }
            var current = runtime.CurrentScenarioObject?.route?.Key ?? 0;
            if (runtime.TokenCallDepth == 0 || !roomEventKinds.TryGetValue(current, out var native)) return;
            var active = roomEventCalls.LastOrDefault(value => value.Started && !value.Returned &&
                (value.Token & 0xffffffffffff0000UL) == current);
            if (active == null)
            {
                //A callee can start and suspend before the Editor's first tick.
                //This proves its actual nested frame; it does not invent a
                //missed NativeCommandExecuted observation.
                active = new RoomEventProof { Native = native, Stage = session.Date.Stage,
                    Token = current, Started = true, Arguments = Array.Empty<uint>() };
                roomEventCalls.Add(active);
            }
            if (!active.SawDialogue && runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
            {
                active.SawDialogue = true;
                active.FoodAtDialogue = CaptureRoomFood(session, true);
                Capture("original-room-dialogue-" + native + "-" + roomEventCalls.Count);
            }
        }

        private static object CaptureRoomFood(LovePlusLoverDateSession session, bool fullScene = false)
        {
            var presenter = Get<LovePlusLoverFoodPresenter>("loverDateFoodPresenter");
            var type = typeof(LovePlusLoverFoodPresenter);
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var models = new List<LovePlus.Models.LovePlusLoadedDebugModel>();
            if (presenter != null)
            {
                var parts = (System.Collections.IEnumerable)type.GetField("parts", flags).GetValue(presenter);
                foreach (var part in parts)
                    models.Add((LovePlus.Models.LovePlusLoadedDebugModel)part.GetType().GetField("Model").GetValue(part));
            }
            var manager = session.FoodManager;
            return new
            {
                state = manager?.State, foodset = manager?.Foodset, visible = manager?.FoodsetVisible,
                ready = manager?.FoodsetPresentationReady, dishes = manager?.Dishes.Select(dish => new
                { dish.IsVisible, dish.FoodPartsVisible, dish.PresentationReady, dish.Consumed }).ToArray(),
                parts = models.Select(model => new { name = model.Container.name,
                    active = model.Container.activeInHierarchy,
                    parent = model.Container.transform.parent?.name,
                    renderers = model.Renderers.Where(renderer => renderer.enabled && renderer.gameObject.activeInHierarchy)
                        .Select(renderer => renderer.name).ToArray() }).ToArray(),
                sceneRenderers = fullScene ? UnityEngine.Object.FindObjectsOfType<UnityEngine.Renderer>()
                    .Where(renderer => renderer.enabled && renderer.gameObject.activeInHierarchy)
                    .Select(renderer => new { renderer.name,
                        path = UnityEditor.AnimationUtility.CalculateTransformPath(renderer.transform, null),
                        materials = renderer.sharedMaterials.Where(material => material != null).Select(material => new
                        {
                            material.name, model = material.GetTag("LovePlusSourceModel", false),
                            texture = material.mainTexture?.name
                        }).ToArray() }).ToArray() : null,
                sceneImages = fullScene ? UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.RawImage>()
                    .Where(image => image.enabled && image.gameObject.activeInHierarchy)
                    .Select(image => new { image.name, texture = image.texture?.name,
                        path = UnityEditor.AnimationUtility.CalculateTransformPath(image.transform, null) }).ToArray() : null
            };
        }
    }
}
