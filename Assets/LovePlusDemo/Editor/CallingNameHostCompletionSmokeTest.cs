using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual non-Date Bootstrap naming binder, text bank, menu
    /// buttons, VM and transaction-owned inputs. Controlled starting owners
    /// do not claim natural cafe qualification, pixels or mobile acceptance.</summary>
    public static class CallingNameHostCompletionSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            var parameter = typeof(LovePlusDemoBootstrap).GetMethod("ShowLoverCallingNameSelection", Private).GetParameters().Last();
            Need((ScenarioResumeValueBinding)parameter.DefaultValue == ScenarioResumeValueBinding.ArgumentSlot0,
                "The real naming page default still overwrites the native result.");
            VerifyHerCommit();
            VerifyPlayerCommit();
            VerifyCancelAndRelease();
            VerifyDirectProposalVoice();
            VerifyIndependentQualificationOwners();
            VerifyUnknownGlobalMap();
            VerifyUnknownCafeToken();
            return "LOVEPLUS_CALLING_NAME_HOST_COMPLETION_PASS checks=" + checks +
                " actual-non-Date-Bootstrap/real-13-owner-adapter/private-Player-Profile/Bit-U8/global-Map-not-schedule-or-private/Conversation-SpecialItem-NULL/acquired-not-enabled/44slots/real-menu-buttons/arg0-only/commit-cancel/END-cleanup/native8-proposal-voice; natural=0 pixels=0 device=0";
        }

        private sealed class Fixture : IDisposable
        {
            public readonly GameObject Root, CanvasRoot, CameraRoot;
            public readonly LovePlusDemoBootstrap Host;
            public readonly ScenarioRuntimeDriver Driver;
            public readonly UnityScenarioPresentationSink Presentation;
            public readonly ScenarioGameState VmState = new(), PlayerState = new(), BitState = new(), U8State = new(), GlobalMap = new(),
                ConversationState = new(), SpecialItemState = new();
            public readonly NativeCommandRegistry Commands;
            public readonly LovePlusPlayerProfile Profile = new("相川", "亘", "あいかわ", "わたる", "亘", 1, 1,
                LovePlusBloodType.A, "東京都", 0xb77, 1000);
            public readonly AudioClip VoiceClip;
            public readonly List<uint> VoiceRequests = new();
            public readonly LovePlusLoverScriptProcessState Process = new();
            public readonly LovePlusLoverModeState Lover;
            public readonly LovePlusFriendMailTextCatalog Catalog;
            public readonly LovePlusScriptTextBank Bank = new();
            public readonly LovePlusLoverDateTextScope Scope;
            public readonly List<(uint native, uint result)> Trace = new();
            public readonly List<uint[]> Observed = new();
            public ScenarioRuntime Runtime => Driver.Runtime;
            public GameObject Page => Get<GameObject>(Host, "loverDateMenu");
            public Fixture(bool conversationPresent = true, bool specialItemPresent = true)
            {
                Root = new GameObject("Calling name actual non-Date host"); Root.SetActive(false);
                Host = Root.AddComponent<LovePlusDemoBootstrap>();
                Driver = Root.AddComponent<ScenarioRuntimeDriver>();
                Presentation = Root.AddComponent<UnityScenarioPresentationSink>();
                var source = Root.AddComponent<AudioSource>(); source.playOnAwake = false;
                Presentation.Initialize(source, null, null, null, null);
                VoiceClip = AudioClip.Create("Controlled calling-name host clip", 1600, 1, 16000, false);
                Presentation.VoiceResolver = _ => VoiceClip;
                Presentation.VoiceRequested += VoiceRequests.Add;
                Presentation.SpecialVoiceResolver = _ => 0xdecafbad;
                Commands = LovePlusNativeCommands.CreateDefault(Presentation);
                Set(Host, "scenarioPresentation", Presentation);
                Set(Host, "scenarioDriver", Driver); Set(Host, "activeScenarioState", VmState);
                var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                mode.SetValue(Host, Enum.Parse(mode.FieldType, "ScheduledEvent"));
                CanvasRoot = new GameObject("Actual naming menu canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                var canvas = CanvasRoot.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scale = CanvasRoot.GetComponent<CanvasScaler>(); scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scale.referenceResolution = new Vector2(268, 430);
                Set(Host, "safeAreaRoot", (RectTransform)CanvasRoot.transform); Set(Host, "canvas", canvas);
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                Need(font != null, "The current actual naming menu font is unavailable."); Set(Host, "uiFont", font);
                CameraRoot = new GameObject("Naming diagnostic camera", typeof(Camera), typeof(LovePlusCameraPresentationController));
                CameraRoot.GetComponent<Camera>().enabled = false;
                Set(Host, "worldCamera", CameraRoot.GetComponent<Camera>());
                Set(Host, "cameraPresentation", CameraRoot.GetComponent<LovePlusCameraPresentationController>());

                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var lover = progression.LoverMode.CaptureSnapshot();
                lover.shared.character_type = 0; lover.shared.byte_50 = 5; lover.feeling = 255; lover.friendship = 65535;
                Lover = LovePlusLoverModeState.FromSnapshot(lover);
                LovePlusLoverHerNameSession.InitializeNewPlayer(VmState);
                LovePlusSharedMapState.InitializeNewPlayer(VmState);
                LovePlusSharedMapState.InitializeNewPlayer(PlayerState);
                LovePlusSharedMapState.InitializeNewPlayer(GlobalMap);
                LovePlusLoverPlayerNameSession.InitializeNewPlayer(PlayerState, Profile);
                LovePlusCallingNameKissCounters.InitializeNewPlayer(PlayerState);
                LovePlusKissSessionCounters.InitializeNewPlayer(PlayerState);
                LovePlusKissSessionCounters.InitializeNewPlayer(VmState);
                LovePlusKissSessionCounters.TryApplyDelta(PlayerState, 7);
                LovePlusKissSessionCounters.TryApplyDelta(VmState, 13);
                new LovePlusLoverStatisticsState(PlayerState).InitializeNewSave();
                new LovePlusLoverSpecialItemState(PlayerState).InitializeNewSave();
                new LovePlusLoverStatisticsState(ConversationState).InitializeNewSave();
                new LovePlusLoverSpecialItemState(SpecialItemState).InitializeNewSave();
                new LovePlusPlayerEventCounterState(PlayerState).InitializeNewPlayer();
                for (var axis = 0; axis < 4; axis++)
                { new LovePlusPlayerAbilityState(VmState).Set(axis, 0); new LovePlusPlayerAbilityState(PlayerState).Set(axis, 255); }
                for (var i = 0; i < 3; i++) LovePlusFriendSpotCounts.Increment(GlobalMap, 2, 10707);
                for (var i = 0; i < 2; i++) LovePlusFriendSpotCounts.Increment(GlobalMap, 2, 10202);
                BitState.WriteBitFlag(0x0400001d, 1); VmState.WriteBitFlag(0x0400001d, 1);
                BitState.WriteBitFlag(0x04000003, 1); BitState.WriteBitFlag(0x04000004, 1);
                VmState.WriteBitFlag(0x04000003, 1); VmState.WriteBitFlag(0x04000004, 1);
                U8State.WriteU8Flag(0x01000009, 3);
                Catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                Scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), Catalog, Bank);
                Set(Host, "sceneScriptText", Scope); Set(Host, "sceneScriptTextState", VmState);
                Driver.Initialize(VmState, Commands); Runtime.LoverScriptProcess = Process;
                Runtime.BindScriptInputs(new DateTime(2026, 11, 17, 16, 0, 0), Profile);
                void Validate()
                {
                    if (!ReferenceEquals(Get<ScenarioRuntimeDriver>(Host, "scenarioDriver"), Driver) ||
                        !ReferenceEquals(Runtime.GameState, VmState)) throw new InvalidOperationException("The real host fixture retired.");
                }
                LovePlusRelationshipParameterCommands.Bind(Runtime, new LovePlusRelationshipParameterCommands.Inputs
                {
                    ContextMode = 0, RelationshipPresent = true, PlayerPresent = true,
                    Lover = Lover, Friends = progression.Relationship, PlayerState = PlayerState, Validate = Validate
                });
                LovePlusSharedFlagCommands.Bind(Runtime, new LovePlusSharedFlagCommands.Inputs
                {
                    ProcessPresent = true, BitOwnerPresent = true, U8OwnerPresent = true, TimeOwnerPresent = false,
                    BitState = BitState, U8State = U8State, Validate = Validate
                });
                LovePlusGirlsRoomQueryCommands.Bind(Runtime, new LovePlusGirlsRoomQueryCommands.Inputs
                { SharedMapPresent = true, SharedMapState = VmState, GlobalMapPresent = true, Lover = Lover, Validate = Validate });
                LovePlusScriptRandomCommands.Bind(Runtime, new LovePlusScriptRandomCommands.Inputs { Validate = Validate });
                //Actual Map without downloaded schedule source is distinct
                //from absent Map. Use the real Bootstrap observation method.
                Invoke(Host, "ObserveAudioGlobalMapWithoutSource", new object(), GlobalMap);
                Invoke(Host, "ConfigureCallingNameOwners", Runtime, Lover, Profile, (Action)Validate, null,
                    conversationPresent ? ConversationState : null, conversationPresent,
                    specialItemPresent ? SpecialItemState : null, specialItemPresent);
                Invoke(Host, "RefreshCallingNameVoiceBinding");
                Runtime.NativeCommandExecuted += (c, result) => Trace.Add((unchecked((uint)c.Operation.function_id), result.ReturnValue));
                Commands.Register(65000, c =>
                {
                    Observed.Add(new[] { c.RequireLastArgument(), c.Runtime.CaptureDebugSnapshot().arguments.Single(x => x.slot == 0).value });
                    return ScenarioCommandResult.Completed();
                });
            }
            public Button Choice(int number) => Page.GetComponentsInChildren<Button>().Single(b => b.name == "Date Name Choice " + number);
            public void Select(int number)
            {
                while (ChoiceOnPage(number) == null)
                    Page.GetComponentsInChildren<Button>().Single(b => b.name == "下一页").onClick.Invoke();
                Choice(number).onClick.Invoke();
            }
            private Button ChoiceOnPage(int number) => Page.GetComponentsInChildren<Button>().SingleOrDefault(b => b.name == "Date Name Choice " + number);
            public ScenarioRuntimeStatus Start(params ScenarioOperation[] operations) => Driver.StartScenario(Program(operations));
            public void Dispose()
            {
                Invoke(Host, "RetireCallingNameCommands");
                Presentation.RetireVoicePlayback();
                Scope.Dispose(); Bank.Dispose();
                Set(Host, "sceneScriptText", null); Set(Host, "scenarioDriver", null);
                if (CanvasRoot != null) UnityEngine.Object.DestroyImmediate(CanvasRoot);
                if (CameraRoot != null) UnityEngine.Object.DestroyImmediate(CameraRoot);
                if (Root != null) UnityEngine.Object.DestroyImmediate(Root);
                if (VoiceClip != null) UnityEngine.Object.DestroyImmediate(VoiceClip);
            }
        }

        private static void VerifyHerCommit()
        {
            using var f = new Fixture();
            Need(f.Presentation.SpecialVoiceResolver(0xffff0008) == 0xdecafbad,
                "A voice-only managed wrapper was mistaken for an existing PlayerName child.");
            Need(f.Start(Call(331, 0, 0), Call(959, 2), ArgumentSnapshot(4), CallArgument(332, 6, 4),
                Call(333, 8), Observe(10, 8), Call(960, 12), Call(928, 14)) == ScenarioRuntimeStatus.Suspended,
                "The real non-Date HerName host did not open its existing page: " + f.Runtime.Error);
            var her = LovePlusCallingNameCommands.HerForProcess(f.Runtime);
            Need(her?.IsCreated == true && her.SpecialEligible(2) && her.SpecialEligible(5),
                "HerName did not read actual global Map and independent Process U8 owner.");
            Need(LovePlusFriendSpotCounts.Read(f.VmState, 2, 10707) == 0 &&
                LovePlusKissSessionCounters.TryRead(f.PlayerState, out _, out var actualPending) && actualPending == 0 &&
                LovePlusKissSessionCounters.TryRead(f.VmState, out _, out var privatePending) && privatePending == 13 &&
                f.BitState.ReadBitFlag(0x0400001d) == 0 && f.VmState.ReadBitFlag(0x0400001d) == 1,
                "331 borrowed VM private counts/flags instead of the supplied actual Player and Bit banks.");
            var selected = her.Candidates.Select((name, index) => (name, choice: index + 1))
                .First(x => x.choice > 1 && x.name >= 26 && x.name < 34);
            f.Select(selected.choice);
            Need(f.Runtime.Status == ScenarioRuntimeStatus.Completed && f.Observed.Single().SequenceEqual(new uint[] { 0, (uint)selected.choice }),
                "Actual private ability axes or HerName result/selection publication differ: " + f.Runtime.Error);
            Need(f.Lover.RecordByte50 == selected.name &&
                LovePlusLoverHerNameSession.ReadName(f.VmState, new LovePlusLoverModeState(), 0) == 0 &&
                f.Bank.TryRead(28, out var proposed) && proposed == f.Catalog.Resolve(0x202, selected.name) &&
                f.Bank.TryRead(9, out var current) && current == proposed,
                "960 did not commit only the actual Lover or publish its real44-slot text.");
            Need(!her.IsCreated && f.Page == null && LovePlusCallingNameCommands.HerForProcess(f.Runtime) == null,
                "HerName END/destruction left a live child or naming view.");
            Need(f.Trace.Any(x => x.native == 331 && x.result == 1) && f.Trace.Any(x => x.native == 332 && x.result == 1),
                "Real HerName host lost setter argc.");
        }

        private static void VerifyPlayerCommit()
        {
            using var f = new Fixture();
            Need(f.Start(Call(334, 0, 2, 0), Call(973, 2, 17), ArgumentSnapshot(4), CallArgument(335, 6, 4),
                CallArgument(336, 8, 4), Observe(10, 8), Call(974, 12)) == ScenarioRuntimeStatus.Suspended,
                "The real non-Date PlayerName host did not open its existing page: " + f.Runtime.Error);
            var player = LovePlusCallingNameCommands.PlayerForProcess(f.Runtime);
            Need(player?.IsCreated == true && player.Candidates.Any(x => x.Kind == 1), "Actual PlayerName candidate owner is absent.");
            var given = player.Candidates.Select((entry, index) => (entry, choice: index + 1)).First(x => x.entry.Kind == 1);
            Need(player.Label(given.choice).Contains(f.Profile.GivenName), "The current private Profile was replaced while building menu labels.");
            var selected = player.Candidates.Select((entry, index) => (entry, choice: index + 1))
                .First(x => x.entry.Kind == 3 && x.entry.Code == 962);
            Need(LovePlusFriendSpotCounts.Read(f.PlayerState, 2, 10202) == 0 &&
                LovePlusFriendSpotCounts.Read(f.GlobalMap, 2, 10202) == 2,
                "The controlled private/global map inputs are not distinct.");
            f.Select(selected.choice);
            Need(f.Runtime.Status == ScenarioRuntimeStatus.Completed && f.Observed.Single().SequenceEqual(new uint[] { 1, (uint)selected.choice }),
                "336 ignored the actual global Map or failed to preserve its acceptance result: " + f.Runtime.Error);
            Need(LovePlusLoverPlayerNameSession.TryReadCurrent(f.PlayerState, out var kind, out var code) && kind == 3 && code == 962 &&
                !LovePlusLoverPlayerNameSession.TryReadCurrent(f.VmState, out _, out _) &&
                f.BitState.ReadBitFlag(0x04000003) == 0 && f.BitState.ReadBitFlag(0x04000004) == 0 &&
                f.VmState.ReadBitFlag(0x04000003) == 1 && f.VmState.ReadBitFlag(0x04000004) == 1,
                "PlayerName submission wrote a private VM substitute or wrong independent Bit bank.");
            Need(f.Trace.Any(x => x.native == 334 && x.result == 2) && f.Trace.Any(x => x.native == 973 && x.result == 1) &&
                f.Trace.Any(x => x.native == 335 && x.result == 1) && !player.IsCreated && f.Page == null,
                "PlayerName real UI/argc or final child cleanup differs.");
        }

        private static void VerifyCancelAndRelease()
        {
            using var f = new Fixture();
            LovePlusLoverPlayerNameSession.TryReadCurrent(f.PlayerState, out var beforeKind, out var beforeCode);
            Need(f.Start(Call(334, 0, 2, 0), Call(973, 2), Observe(4, 2), Call(974, 6)) == ScenarioRuntimeStatus.Suspended,
                "PlayerName cancel fixture did not open.");
            var oldCancel = f.Choice(1).onClick;
            oldCancel.Invoke(); oldCancel.Invoke();
            Need(f.Runtime.Status == ScenarioRuntimeStatus.Completed && f.Observed.Single().SequenceEqual(new uint[] { 0, 1 }) &&
                LovePlusLoverPlayerNameSession.TryReadCurrent(f.PlayerState, out var kind, out var code) && kind == beforeKind && code == beforeCode &&
                f.Page == null && Get<ScenarioAsyncTicket>(f.Host, "callingNameMenuTicket") == null,
                "Cancel committed a name, overwrote973's result or retained a view ticket.");
            Need(f.Start(Call(331, 0, 0), Call(959, 2), Observe(4, 2), Call(928, 6)) == ScenarioRuntimeStatus.Suspended,
                "HerName cancel fixture did not open.");
            oldCancel.Invoke();
            Need(f.Runtime.Status == ScenarioRuntimeStatus.Suspended, "An old player-name callback cancelled the newer HerName ticket.");
            f.Select(1);
            Need(f.Runtime.Status == ScenarioRuntimeStatus.Completed && f.Lover.RecordByte50 == 5 && f.Page == null,
                "HerName cancellation changed persistent calling name or failed cleanup.");
        }

        private static void VerifyDirectProposalVoice()
        {
            using var f = new Fixture();
            LovePlusLoverPlayerNameSession.Entry proposed = null;
            uint? expectedVoice = null;
            f.Commands.Register(65001, c =>
            {
                var child = LovePlusCallingNameCommands.PlayerForProcess(c.Runtime);
                proposed = child.Candidates[0];
                var code = proposed.Kind < 2 && LovePlusLoverPlayerNameSession.TryReadPronunciation(f.PlayerState, proposed.Kind, out var stored)
                    ? stored : unchecked((ushort)proposed.Code);
                expectedVoice = LovePlusNativeNameVoice.Lookup(code, 0);
                Need(expectedVoice.HasValue && f.Presentation.SpecialVoiceResolver(0xffff0008) == expectedVoice,
                    "The real proposal voice binding used the unrelated voice-only wrapper.");
                return ScenarioCommandResult.Completed();
            });
            Need(f.Start(Call(334, 0, 0, 0), Call(65001, 2), Call(8, 4, 0xffff, 64, 500, 0xffff0008),
                Call(337, 6), Call(974, 8)) == ScenarioRuntimeStatus.Completed &&
                proposed != null && LovePlusLoverPlayerNameSession.TryReadCurrent(f.PlayerState, out var kind, out var code) && kind == proposed.Kind &&
                (kind < 2 || code == proposed.Code), "337 did not use the actual unconditionally accepted proposal: " + f.Runtime.Error);
            var slot = f.Presentation.VoicePlayback.Queue.Slots.Single(x => x.Selector != uint.MaxValue);
            Need(f.VoiceRequests.SequenceEqual(new[] { expectedVoice.Value }) && slot.Selector == expectedVoice &&
                slot.DelayMilliseconds == 500 && slot.Tag == -1 && slot.Volume == 127 &&
                f.Bank.TryRead(5, out var text) && !string.IsNullOrEmpty(text),
                "Actual native8 bypassed the calling-name wrapper, text scope or original queue metadata.");
            Need(f.Presentation.SpecialVoiceResolver(0xffff0008) == 0xdecafbad,
                "The deleted proposal child was still used by the scene voice binding.");
        }

        private static void VerifyIndependentQualificationOwners()
        {
            //Original common nickname index14 is code2945 and reads the
            //actual SpecialItem acquired bank, independently of enabled.
            using (var f = new Fixture())
            {
                var special = new LovePlusLoverSpecialItemState(f.SpecialItemState);
                special.Acquire(6);
                Need(special.TryEnabled(6, out var enabled) && !enabled, "Acquire unexpectedly enabled the fixture item.");
                VerifyQualification(f, 2945, true);
            }
            using (var f = new Fixture())
            {
                var special = new LovePlusLoverSpecialItemState(f.SpecialItemState);
                special.Enable(6);
                //A wrong borrow of the independent Player would accept.
                new LovePlusLoverSpecialItemState(f.PlayerState).Acquire(6);
                Need(special.TryOwns(6, out var acquired) && !acquired, "Enable unexpectedly acquired the fixture item.");
                VerifyQualification(f, 2945, false);
            }
            using (var f = new Fixture(specialItemPresent: false)) VerifyQualification(f, 2945, true);
            //Known Conversation0 must reject index4/code963. Proven NULL
            //allows it; neither path borrows the Player's fallback counter.
            using (var f = new Fixture())
            {
                var valueKey = (uint)typeof(LovePlusLoverStatisticsState)
                    .GetField("CallingNameCountValue", BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue();
                f.PlayerState.WriteNativeValue(valueKey, 10);
                VerifyQualification(f, 963, false);
            }
            using (var f = new Fixture(conversationPresent: false)) VerifyQualification(f, 963, true);
        }

        private static void VerifyQualification(Fixture f, int nameCode, bool accepted)
        {
            LovePlusLoverPlayerNameSession.TryReadCurrent(f.PlayerState, out var beforeKind, out var beforeCode);
            Need(f.Start(Call(334, 0, 2, 0), Call(973, 2), ArgumentSnapshot(4), CallArgument(335, 6, 4),
                CallArgument(336, 8, 4), Observe(10, 8)) == ScenarioRuntimeStatus.Suspended,
                "Qualification's real menu did not open: " + f.Runtime.Error);
            var player = LovePlusCallingNameCommands.PlayerForProcess(f.Runtime);
            var selected = player.Candidates.Select((entry, index) => (entry, choice: index + 1))
                .Single(x => x.entry.Kind == 3 && x.entry.Code == nameCode);
            f.Select(selected.choice);
            Need(f.Runtime.Status == ScenarioRuntimeStatus.Completed &&
                f.Observed.Single().SequenceEqual(new uint[] { accepted ? 1u : 0u, (uint)selected.choice }),
                "The real supplied Conversation/SpecialItem qualification differs: code=" + nameCode + " error=" + f.Runtime.Error);
            Need(LovePlusLoverPlayerNameSession.TryReadCurrent(f.PlayerState, out var kind, out var code) &&
                kind == (accepted ? 3 : beforeKind) && code == (accepted ? nameCode : beforeCode) &&
                !player.IsCreated && f.Page == null,
                "Qualification commit/rejection or root END cleanup differs: " + nameCode);
        }

        private static void VerifyUnknownGlobalMap()
        {
            using var f = new Fixture();
            Invoke(f.Host, "ObserveAudioGlobalMapUnknown", new object());
            Need(f.Start(Call(331, 0, 0)) == ScenarioRuntimeStatus.Faulted && f.Runtime.Error is NotSupportedException,
                "An unknown live global Map was converted into known zero eligibility.");
        }

        private static void VerifyUnknownCafeToken()
        {
            using var f = new Fixture();
            Need(f.Start(Call(205, 0)) == ScenarioRuntimeStatus.Faulted && f.Runtime.Error is NotSupportedException,
                "A present Process's unobserved CafeToken was converted into a false zero result.");
        }

        private static ScenarioOperation Call(uint native, int offset, params uint[] args) => new()
        {
            op = "call_native", function_id = (int)native, argument_count = args.Length, source_offsets = new[] { offset },
            arguments = args.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray()
        };
        private static ScenarioOperation ArgumentSnapshot(int offset) => new() { op = "slot_snapshot", domain = "argument", slot = 0, source_offsets = new[] { offset } };
        private static ScenarioOperation CallArgument(uint native, int offset, int snapshot) => new()
        {
            op = "call_native", function_id = (int)native, argument_count = 1, source_offsets = new[] { offset },
            arguments = new[] { new ScenarioArgument { push_index = 0, value = new ScenarioExpression { kind = "slot_read", domain = "argument", slot = 0, source_offset = snapshot } } }
        };
        private static ScenarioOperation Observe(int offset, int source) => new()
        {
            op = "call_native", function_id = 65000, argument_count = 1, source_offsets = new[] { offset },
            arguments = new[] { new ScenarioArgument { push_index = 0, value = Result(source) } }
        };
        private static ScenarioObjectIr Program(ScenarioOperation[] operations)
        {
            var result = operations.Length == 0 ? Constant(0) : Result(operations.Last().source_offsets[0]);
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = Constant(0) },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static ScenarioExpression Constant(uint value) => new() { kind = "constant", value = value };
        private static ScenarioExpression Result(int offset) => new() { kind = "operation_result", operation = "call_native", source_offset = offset };
        private static object Invoke(object target, string name, params object[] values)
        {
            var method = target.GetType().GetMethod(name, Private);
            var parameters = method.GetParameters();
            if (values.Length < parameters.Length)
                values = values.Concat(parameters.Skip(values.Length).Select(p => p.HasDefaultValue ? p.DefaultValue : Type.Missing)).ToArray();
            return method.Invoke(target, values);
        }
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Private).GetValue(target);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
