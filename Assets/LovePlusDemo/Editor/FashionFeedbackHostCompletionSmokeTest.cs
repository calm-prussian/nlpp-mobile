using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Real Fashion producers and C2/raw separation. The controlled
    /// original inputs do not constitute natural route or device acceptance.</summary>
    public static class FashionFeedbackHostCompletionSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            VerifyRawFashionProducers();
            VerifyFormalChoiceFeedback(0);
            VerifyFormalChoiceFeedback(1);
            VerifyCancelAndRetire();
            return "LOVEPLUS_FASHION_FEEDBACK_HOST_COMPLETION_PASS checks=" + checks +
                " actual-Date-producer/raw-constructor/live-record/DateReplay-raw-vs-C2/metadata-preserved/independent87/actual-Bootstrap-binder/independent-Player-history/real-formal-SceneData-buttons/feedback-END/cancel-readonly-guard; natural=0 pixels=0 device=0";
        }

        private static void VerifyRawFashionProducers()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_outfit_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "The real Date producer evidence identity differs.");
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json"));
            var archive = JObject.Parse(File.ReadAllText("tools/data/lover_date_archive_replay_native.json"));
            var root = new GameObject("Fashion feedback actual producer checks"); root.SetActive(false);
            try
            {
                var fashion = root.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(LovePlusFashionDocument.FromJson(File.ReadAllText(
                    "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json")));
                for (uint girl = 0; girl < 3; girl++)
                {
                    Need(fashion.CaptureFashionFeedbackRaw(girl) == null,
                        "A raw observation allocated an uncreated Fashion child.");
                    var raw = fashion.EnsureFashionFeedbackRaw(girl);
                    Need(raw != null && raw.Field58 == -1 && raw.Flags70 == 0 && raw.Context == 0 &&
                        raw.Temporary == null && raw.PreferredStyleSatisfied == false,
                        "The actual lazy Fashion constructor fields differ.");
                    var row = proof["cases"].First(x => (uint)x["girl"] == girl && (int)x["month"] == 4);
                    var outfit = ProduceDate(row);
                    fashion.ApplyDateOutfit(girl, outfit.Prepared);
                    Need(ReferenceEquals(raw, fashion.CaptureFashionFeedbackRaw(girl)) &&
                        raw.Field58 == (short)row["accessory_to_check"] && raw.Flags70 == (uint)row["change_flags"] &&
                        raw.Context == outfit.Prepared.Context && Same(raw.Descriptor, outfit.Prepared.Coordinate.Appearance) &&
                        Same(raw.Temporary, outfit.Prepared.Coordinate.Temporary),
                        "Date Apply lost actual ARM-produced raw fields or changed record identity.");
                    raw.SetPreferredStyleSatisfied(true);
                    Need(raw.PreferredStyleSatisfied == true && outfit.Prepared.Clothing.PreferredStyleSatisfied,
                        "Fashion+87 did not remain connected to the actual prepared Date owner.");
                    var generated = Fingerprint(raw);
                    fashion.Commit(girl); fashion.Commit(girl);
                    Need(Fingerprint(raw) == generated,
                        "Actor rebuilding changed the actual Fashion feedback fields.");

                    var archivedRow = archive["rows"].First(x => (uint)x["girl"] == girl && (int)x["count"] == 0);
                    var bytes = Convert.FromBase64String((string)archivedRow["restored"]["date"]);
                    var descriptor = LovePlusLoverDateReplaySession.DecodeFashion(bytes.Skip(0x28).Take(0x3c).ToArray());
                    var field58 = raw.Field58; var flags70 = raw.Flags70; var context = raw.Context;
                    fashion.ApplyArchivedDateAppearance(girl, descriptor, restoreTemporary: true);
                    Need(Same(raw.Descriptor, descriptor) && Same(raw.Temporary, descriptor) &&
                        raw.Field58 == field58 && raw.Flags70 == flags70 && raw.Context == context && raw.PreferredStyleSatisfied == true,
                        "Initial DateReplay421060/413150 failed to restore+40 or cleared independent metadata.");
                    //The archived event's displayed descriptor is delivered to
                    //C2 by native33. A real generated outfit is used as a
                    //renderable component input, not fabricated model IDs.
                    var actor = outfit.Prepared.Coordinate.Appearance.Copy();
                    var before = Fingerprint(raw);
                    fashion.ApplyArchivedDatePresentation(girl, actor);
                    Need(Fingerprint(raw) == before, "Preparing archived C2 publication changed actual raw Fashion.");
                    fashion.Commit(girl);
                    Need(Fingerprint(raw) == before && Same(fashion.CaptureCommittedCoordinateAppearance(girl), actor),
                        "Actual archived native33 publication changed raw/query/temp owner or committed another descriptor.");
                    //A legacy Visible-only producer proves no58/70 output.
                    //It must not erase unknowns by supplying convenient zeros.
                    fashion.ApplyScheduledCasualOutfit(girl, 2, new LovePlusLoverCasualCoordinate.Prepared
                    { Visible = actor, BodyStyle = outfit.Prepared.Clothing.BodyStyle });
                    Need(ReferenceEquals(raw, fashion.CaptureFashionFeedbackRaw(girl)) &&
                        !raw.Field58.HasValue && !raw.Flags70.HasValue && raw.Context == 2 && raw.PreferredStyleSatisfied == true,
                        "Missing coordinate metadata was guessed zero or non-Date coordinate cleared+87.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static LovePlusLoverDateOutfit ProduceDate(JToken row) => ProduceDate(row, out _, out _);
        private static LovePlusLoverDateOutfit ProduceDate(JToken row, out LovePlusLoverModeState lover, out ScenarioGameState state)
        {
            var girl = (uint)row["girl"];
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var snapshot = progression.LoverMode.CaptureSnapshot();
            snapshot.shared.character_type = (int)row["personality"];
            snapshot.feeling = (int)row["feeling"];
            snapshot.appearance = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
            snapshot.fashion_relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
            foreach (var item in row["inventory"].Values<int>()) snapshot.inventory.secondaryOwned[item] = true;
            state = new ScenarioGameState(); new LovePlusPlayerAbilityState(state).Set(3, (int)row["charm"]);
            var appointment = new LovePlusLoverAppointmentState();
            appointment.BeginDraft(0); appointment.SelectDate(new DateTime(2012, 4, 15, 12, 0, 0));
            appointment.SelectSpot(201); appointment.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointment,
                new DateTime(2026, (int)row["month"], 15, 12, 0, 0));
            var draw = 0;
            lover = LovePlusLoverModeState.FromSnapshot(snapshot);
            var result = LovePlusLoverDateOutfit.PrepareOrdinary(state, lover, entry,
                _ => false, bound =>
                {
                    Need(draw < row["draws"].Count() && bound == (uint)row["draws"][draw][0],
                        "Actual Date producer consumed a different original RNG bound.");
                    return (uint)row["draws"][draw++][1];
                });
            Need(draw == row["draws"].Count(), "Actual Date producer skipped original RNG draws.");
            return result;
        }

        private sealed class Fixture : IDisposable
        {
            public readonly GameObject Root, CanvasRoot, Window, Options;
            public readonly LovePlusDemoBootstrap Host;
            public readonly ScenarioRuntimeDriver Driver;
            public readonly LovePlusFashionPresentationController Fashion;
            public readonly LovePlusDialoguePresenter Presenter;
            public readonly ScenarioGameState Vm = new(), Player, History = new();
            public readonly LovePlusLoverModeState Lover;
            public readonly List<uint> Observed = new();
            public readonly List<(uint native, uint value)> Trace = new();
            public readonly DateTime Clock = new(2026, 11, 17, 16, 0, 0);
            public ScenarioRuntime Runtime => Driver.Runtime;
            public Button FirstChoice => Options.GetComponentsInChildren<Button>().Single(x => x.name == "Scenario Choice 1");
            public Fixture(byte replay = 0)
            {
                Root = new GameObject("Actual non-Date Fashion feedback host"); Root.SetActive(false);
                Host = Root.AddComponent<LovePlusDemoBootstrap>(); Driver = Root.AddComponent<ScenarioRuntimeDriver>();
                Fashion = Root.AddComponent<LovePlusFashionPresentationController>();
                Fashion.Initialize(LovePlusFashionDocument.FromJson(File.ReadAllText(
                    "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json")));
                var row = JObject.Parse(File.ReadAllText("tools/data/lover_date_outfit_native.json"))["cases"]
                    .First(x => (uint)x["girl"] == 0 && (int)x["month"] == 4);
                var outfit = ProduceDate(row, out var lover, out var player);
                Lover = lover; Player = player;
                for (var axis = 0; axis < 4; axis++)
                { new LovePlusPlayerAbilityState(Player).Set(axis, 255); new LovePlusPlayerAbilityState(Vm).Set(axis, 0); }
                new LovePlusLoverFashionHistory(History).InitializeNewSave();
                Fashion.ApplyDateOutfit(0, outfit.Prepared);
                Fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                {
                    CurrentLoverAppearance = girl => girl == 0 ? Lover.Appearance : null,
                    CurrentState = () => Vm, CurrentBackground = () => 139
                });
                Set(Host, "scenarioDriver", Driver); Set(Host, "activeScenarioState", Vm);
                Set(Host, "fashionPresentation", Fashion);
                var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                mode.SetValue(Host, Enum.Parse(mode.FieldType, "LoverQuiz"));
                CanvasRoot = new GameObject("Actual feedback choices", typeof(RectTransform), typeof(Canvas));
                CanvasRoot.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                Window = new GameObject("Dialogue window", typeof(RectTransform)); Window.transform.SetParent(CanvasRoot.transform, false);
                var speaker = Text(Window.transform, "Speaker"); var line = Text(Window.transform, "Line");
                Options = new GameObject("Options", typeof(RectTransform)); Options.transform.SetParent(CanvasRoot.transform, false);
                var advanceRoot = new GameObject("Advance", typeof(RectTransform), typeof(Button));
                advanceRoot.transform.SetParent(Window.transform, false);
                Presenter = CanvasRoot.AddComponent<LovePlusDialoguePresenter>();
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                Need(font != null, "The actual shared choice font is unavailable.");
                Presenter.Initialize(Host, CanvasRoot, speaker, line, (RectTransform)Options.transform,
                    advanceRoot.GetComponent<Button>(), null, font);
                Set(Host, "dialoguePresenter", Presenter);
                var sink = Root.AddComponent<UnityScenarioPresentationSink>();
                sink.Initialize(null, null, null, null, null); Set(Host, "scenarioPresentation", sink);
                sink.ChoicesRequested += choices => Presenter.ShowScenarioChoices(choices,
                    (index, candidate) => Invoke(Host, "OnScenarioChoiceSelected", index, candidate));
                var folder = "resource/streaming/LovePlusDemo/Scenario/";
                using var pack = new SceneDataPackReader(File.ReadAllText(folder + "scene_data_index_v1.json"),
                    folder + "loveplus_scene_data_v1.pack");
                var scene = pack.ReadScene("lp2:script:a007").RequireObject(33);
                var dispatch = new SceneDataPresentationDispatchHandler(new SceneDataDispatchBinding(scene),
                    new SceneDataPresentationBinding(scene), sink);
                var commands = LovePlusNativeCommands.CreateDefault(sink, fashion: Fashion);
                commands.Register(65000, c => { Observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                Driver.Initialize(Vm, commands, dispatch);
                Runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay);
                Runtime.BindScriptInputs(Clock, new LovePlusPlayerProfile("相川", "亘", "あいかわ", "わたる", 1, 1));
                LovePlusReviewedStateQueryCommands.ObserveBackground(Runtime, 139, -1);
                void Validate()
                {
                    if (!ReferenceEquals(Get<ScenarioRuntimeDriver>(Host, "scenarioDriver"), Driver))
                        throw new InvalidOperationException("Actual controlled Fashion host retired.");
                }
                LovePlusRelationshipParameterCommands.Bind(Runtime, new LovePlusRelationshipParameterCommands.Inputs
                { ProcessPresent = true, PlayerPresent = true, RelationshipPresent = true,
                    ContextMode = 0, Lover = Lover, PlayerState = Player, Validate = Validate });
                Invoke(Host, "ConfigureFashionFeedbackOwners", Runtime, Lover, replay, (Action)Validate, true, History);
                Runtime.NativeCommandExecuted += (context, result) => Trace.Add(((uint)context.Operation.function_id, result.ReturnValue));
            }
            public ScenarioRuntimeStatus Start() => Driver.StartScenario(Program(
                Call(182, 0, 0), Call(183, 2), Observe(4, 2),
                Call(186, 6, 0), Observe(8, 6), Call(188, 10, 0), Observe(12, 10),
                new ScenarioOperation { op = "dispatch_id_group", dispatch_ids = new[] { 2, 3, 4 }, source_offsets = new[] { 14 } },
                new ScenarioOperation { op = "slot_snapshot", domain = "argument", slot = 0, source_offsets = new[] { 16 } },
                new ScenarioOperation { op = "call_native", function_id = 190, argument_count = 2, source_offsets = new[] { 18 },
                    arguments = new[] { new ScenarioArgument { push_index = 0, value = new ScenarioExpression
                        { kind = "slot_read", domain = "argument", slot = 0, source_offset = 16 } },
                        new ScenarioArgument { push_index = 1, value = Constant(0) } } },
                Call(192, 20, 1, 0), Call(194, 22, 1, 0), Call(184, 24, 1), Call(189, 26)));
            public void Dispose()
            {
                Presenter.HideScenarioContent(); Invoke(Host, "RetireFashionFeedbackCommands");
                UnityEngine.Object.DestroyImmediate(CanvasRoot); UnityEngine.Object.DestroyImmediate(Root);
            }
        }

        private static void VerifyFormalChoiceFeedback(byte replay)
        {
            using var f = new Fixture(replay);
            if (replay == 0)
            {
                //A valid distinct old preference makes192 change its field.
                //Observe immediately: later194 acquisition would otherwise
                //hide a stale saved_appearance projection left by192.
                f.Lover.Appearance.hair_212 = 23;
                f.Runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 192)
                        Need(f.Lover.Appearance.hair_212 != 23 &&
                            f.Runtime.GameState.ReadSavedAppearance(0)?.hair_field02 == f.Lover.Appearance.hair_212,
                            "192 changed the real Appearance but left native40's saved projection stale.");
                };
            }
            Need(f.Start() == ScenarioRuntimeStatus.Suspended && f.Runtime.PendingTicket.Kind == ScenarioTicketKind.Choice,
                "Actual Bootstrap/SceneData feedback did not wait for the formal choice: " + f.Runtime.Error);
            var raw = f.Fashion.CaptureFashionFeedbackRaw(0);
            var effective = f.Fashion.CaptureScriptQueryAppearance(0, -1);
            Need(f.Observed.SequenceEqual(new[] { 7u,
                unchecked((uint)LovePlusLoverDatePreferences.HairLength(0, effective.Hair)),
                unchecked((uint)(LovePlusLoverDateAccessories.GetBody(0, effective.Cloth[0])?.style ?? -1)) }),
                "The real host borrowed VM-private ability grades or the rendered-background query.");
            Need(OptionsText(f).Length == 3 && OptionsText(f).All(x => !string.IsNullOrWhiteSpace(x)),
                "Formal a007/33 choice labels did not reach the actual shared buttons.");
            //The original effective projection may itself mark display
            //history. Compare only the subsequent feedback writer gate.
            var before = JsonConvert.SerializeObject(f.Lover.CaptureSnapshot());
            var button = f.FirstChoice.onClick; button.Invoke(); button.Invoke();
            Need(f.Runtime.Status == ScenarioRuntimeStatus.Completed &&
                f.Trace.Any(x => x.native == 190 && x.value == 2) &&
                f.Trace.Any(x => x.native == 192 && x.value == 2) && f.Trace.Any(x => x.native == 194 && x.value == 2) &&
                LovePlusFashionFeedbackCheckCommands.CurrentGlobalContext == null,
                "Actual feedback buttons/arity/END cleanup differ: " + f.Runtime.Error);
            var after = JsonConvert.SerializeObject(f.Lover.CaptureSnapshot());
            Need(replay == 0 ? after != before && raw.PreferredStyleSatisfied == false : after == before,
                "Feedback failed to update the actual relationship or crossed the read-only replay gate.");
            Need(new LovePlusLoverFashionHistory(f.History).TryRead(0, out var history) &&
                history.year == (replay == 0 ? 2026u : 0u),
                "Consumed feedback was not published to the actual independent History owner or crossed its replay gate.");
        }

        private static void VerifyCancelAndRetire()
        {
            using var f = new Fixture();
            Need(f.Start() == ScenarioRuntimeStatus.Suspended, "Cancellation fixture did not wait.");
            var before = JsonConvert.SerializeObject(f.Lover.CaptureSnapshot());
            var old = f.FirstChoice.onClick;
            f.Presenter.HideScenarioContent(); Invoke(f.Host, "RetireFashionFeedbackCommands");
            old.Invoke();
            Need(f.Runtime.Status == ScenarioRuntimeStatus.Suspended && JsonConvert.SerializeObject(f.Lover.CaptureSnapshot()) == before &&
                LovePlusFashionFeedbackCheckCommands.CurrentGlobalContext == null,
                "A retired formal choice committed feedback or left a global check owner.");
            f.Driver.ResumePending(1);
            Need(f.Runtime.Status == ScenarioRuntimeStatus.Faulted && f.Runtime.Error is InvalidOperationException &&
                JsonConvert.SerializeObject(f.Lover.CaptureSnapshot()) == before,
                "A late retired VM escaped the command guard or changed relationship state.");
        }

        private static string[] OptionsText(Fixture f) => f.Options.GetComponentsInChildren<Button>()
            .Select(x => x.GetComponentInChildren<Text>().text).ToArray();
        private static Text Text(Transform parent, string name)
        { var root = new GameObject(name, typeof(RectTransform), typeof(Text)); root.transform.SetParent(parent, false); return root.GetComponent<Text>(); }
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Private).GetValue(target);
        private static object Invoke(object target, string name, params object[] values) => target.GetType().GetMethod(name, Private).Invoke(target, values);
        private static ScenarioOperation Call(uint native, int offset, params uint[] arguments) => new()
        { op = "call_native", function_id = (int)native, argument_count = arguments.Length, source_offsets = new[] { offset },
            arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray() };
        private static ScenarioOperation Observe(int offset, int source) => new()
        { op = "call_native", function_id = 65000, argument_count = 1, source_offsets = new[] { offset },
            arguments = new[] { new ScenarioArgument { push_index = 0, value = Result(source) } } };
        private static ScenarioExpression Constant(uint value) => new() { kind = "constant", value = value };
        private static ScenarioExpression Result(int offset) => new() { kind = "operation_result", operation = "call_native", source_offset = offset };
        private static ScenarioObjectIr Program(params ScenarioOperation[] operations) => new()
        { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } }, blocks = new[] {
            new ScenarioBasicBlock { label = "main", operations = operations,
                state_out = new ScenarioBlockState { accumulator = Constant(0), condition_flag = Constant(0) },
                terminator = new ScenarioTerminator { op = "return", value = Constant(0) } } } };

        private static string Fingerprint(LovePlusFashionPresentationController.RawView raw) => JsonConvert.SerializeObject(new
        { raw.Descriptor, raw.Temporary, raw.Field58, raw.Flags70, raw.Context, raw.PreferredStyleSatisfied });
        private static bool Same(LovePlusCoordinateAppearance a, LovePlusCoordinateAppearance b) =>
            JsonConvert.SerializeObject(a) == JsonConvert.SerializeObject(b);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
