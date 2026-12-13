using System;

namespace LovePlus.Scenario
{
    /// <summary>ScriptProcess+184 TripDream task. Original commands only mutate
    /// the task; Update owns the asynchronous load/end phases.</summary>
    public sealed class LovePlusTravelDreamSession : IDisposable
    {
        public const string GamePollFrameLabel = "tripDreamIsGame:frame";

        public interface IPresentation : IDisposable
        {
            bool MainPending { get; }
            bool FaceTransitioning { get; }
            void PrepareScene(byte scene, int hair);
            void CloseMain();
            void RequestMain(byte scene, int hair, uint resource);
            void ReleaseAuxiliary(uint resource);
            void RequestAuxiliary(uint resource);
            bool AuxiliaryReady(uint resource);
            void InitializeFace(LovePlusLoverTravelDreamControl.Frame frame);
            void InitializeFloatingEffects();
            void InitializeBubbles();
            void Render(uint method, int value, int slot);
            void WarmupBubbles();
            void Advance(float deltaSeconds, LovePlusLoverTravelDreamControl.Frame frame);
            void DisposeFace();
            void CleanupScene();
        }
        public interface IBlowInput
        {
            void SetBlowInputActive(bool active);
            int ReadBlowLevel();
        }
        private static readonly uint[] MainResources = { 0, 374603776,374734848,365428736,374669312,374734848,365625344,374996992,374996992,375062528,365559808,375128064,375062528,365756416,374800384,374865920,365494272,374931456,374865920,365690880 };
        private readonly Func<IPresentation> createPresentation;
        private readonly Func<int> currentGirl;
        private readonly Func<LovePlusLoverAppearanceState> currentAppearance;
        private IPresentation presentation;
        private LovePlusTravelDreamLoadingState loading;
        private ScenarioRuntime ownerRuntime;
        private LovePlusLoverScriptProcessState ownerProcess;
        private bool retired;
        private int hair;
        private int blowCount;
        private float blowElapsed;
        public LovePlusLoverTravelDreamControl.Frame Frame { get; private set; }
        public bool Created => loading != null;
        public bool IsSceneActive => Created && Frame != null && Frame.State != 0;
        public LovePlusTravelDreamSession(Func<IPresentation> factory, Func<int> girl,
            Func<LovePlusLoverAppearanceState> appearance)
        {
            createPresentation = factory ?? throw new ArgumentNullException(nameof(factory));
            currentGirl = girl ?? throw new ArgumentNullException(nameof(girl));
            currentAppearance = appearance ?? throw new ArgumentNullException(nameof(appearance));
        }
        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime = null,
            Func<ScenarioAsyncTicket> createRegisteredWait = null)
        {
            if (retired || ownerRuntime != null || runtime?.TravelDream != null)
                throw new InvalidOperationException("TripDream cannot replace its script owner.");
            ownerRuntime = runtime;
            ownerProcess = runtime?.LoverScriptProcess;
            if (runtime != null) runtime.TravelDream = this;
            foreach (var native in new uint[] { 1121,1122,1123,1124,1125,1126,1127,1128,1129,1133 })
            {
                var id = native;
                commands.Register(id, context =>
                {
                    if (retired || (ownerRuntime != null && !Owns(context.Runtime)))
                        throw new InvalidOperationException("TripDream belongs to a retired or foreign script.");
                    var value = Apply(id, context.Arguments.Count == 0 ? 0u : context.RequireLastArgument(),
                        context.Arguments.Count);
                    // Opcode87 registers 1126 and yields even when its result
                    // is zero. Most retail scripts branch straight back to it.
                    if (id == 1126)
                        context.CompleteAfterAsyncRegistration = () => PollGameOnNextFrame(value);
                    if (createRegisteredWait != null && id is 1123 or 1124 or 1129)
                    {
                        context.CompleteAfterAsyncRegistration = () =>
                        {
                            var ticket = createRegisteredWait();
                            return ticket == null ? ScenarioCommandResult.CompletedNativeWait(value) :
                                ScenarioCommandResult.Suspended(ticket, value, preserveNativeReturnValue: true);
                        };
                    }
                    return ScenarioCommandResult.Completed(value);
                }, replace: true);
            }
        }

        internal static ScenarioCommandResult PollGameOnNextFrame(uint value) =>
            ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Timer,
                label: GamePollFrameLabel), value, preserveNativeReturnValue: true);

        private bool Owns(ScenarioRuntime runtime) => ReferenceEquals(runtime, ownerRuntime) &&
            ReferenceEquals(runtime.TravelDream, this) && ReferenceEquals(runtime.LoverScriptProcess, ownerProcess) &&
            ownerProcess?.Kvs.IsDisposed != true;

        // 3ec80c reads the same child for all three commands. Start and End
        // use different predicates even while the scene is being torn down.
        public bool IsRegisteredWaitPending(uint native) => Frame != null && native switch
        {
            1123 => Frame.State is 1 or 3,
            1124 => Frame.State != 0,
            1129 => Frame.Sliding,
            _ => false
        };

        public uint Apply(uint native, uint value, int arity)
        {
            if (retired) throw new ObjectDisposedException(nameof(LovePlusTravelDreamSession));
            var accumulator = (uint)arity;
            if (native == 1121)
            {
                loading ??= new LovePlusTravelDreamLoadingState();
                return accumulator;
            }
            if (native == 1122) { ReleaseTask(); return accumulator; }
            if (!Created) return accumulator;
            if (native == 1123)
            {
                if (arity != 1) return accumulator;
                var owner = currentAppearance();
                if (owner == null) return accumulator;
                var scene = unchecked((byte)value);
                if (scene == 0 || scene >= MainResources.Length)
                    throw new NotSupportedException("Original TripDream requested an unsupported scene " + scene);
                var selector = LovePlusLoverDateHair.Selector(currentGirl(), owner.hair_210, owner.hair_212);
                var sceneGirl = scene <= 6 ? 0u : scene <= 13 ? 1u : 2u;
                hair = LovePlusLoverDatePreferences.HairLength(sceneGirl, selector);
                if (hair == -1 || hair == 3) hair = LovePlusLoverClothingSelection.DefaultHair(sceneGirl);
                presentation ??= createPresentation() ?? throw new InvalidOperationException("TripDream presentation factory returned null.");
                CloseBlowInput();
                presentation.PrepareScene(scene, hair);
                // 5a1a8c resets these fields, but keeps the existing loaded resource.
                Frame ??= new LovePlusLoverTravelDreamControl.Frame();
                Frame.Scene = scene; Frame.State = 1; Frame.Step = 0;
                Frame.Ending = Frame.GameRequested = Frame.Sliding = Frame.Warmed = Frame.Shifted = Frame.Flag6 = Frame.Flag7 = false;
                Frame.Position = Frame.SlideFrom = Frame.SlideTarget = 0;
                Frame.SlideElapsed = Frame.SlideDuration = 0;
                Frame.Feedback = 0; Frame.BaseOffset = LovePlusLoverTravelDreamControl.BaseOffset(scene);
                loading.State = 1; loading.Step = 0;
                return accumulator;
            }
            if (Frame == null) return native == 1126 ? 0u : accumulator;
            return LovePlusLoverTravelDreamControl.Apply(Frame, native, value, arity, accumulator,
                presentation.Render, presentation.WarmupBubbles);
        }
        public void Advance(float deltaSeconds)
        {
            if (Frame == null || (ownerRuntime != null && !Owns(ownerRuntime))) return;
            switch (Frame.State)
            {
                case 1:
                    loading.Advance(Frame.Scene, MainResources[Frame.Scene], () => presentation.MainPending,
                        presentation.AuxiliaryReady, presentation.FaceTransitioning, presentation.CloseMain,
                        resource => presentation.RequestMain(Frame.Scene, hair, resource), presentation.ReleaseAuxiliary,
                        presentation.RequestAuxiliary, () => presentation.InitializeFace(Frame),
                        presentation.InitializeFloatingEffects, presentation.InitializeBubbles);
                    Frame.State = loading.State; Frame.Step = loading.Step;
                    break;
                case 2:
                    if (Frame.Ending) { CloseBlowInput(); Frame.State = 3; Frame.Step = 0; }
                    else if (Frame.GameRequested && (Frame.Scene == 7 || LovePlusLoverTravelDreamControl.IsBlowBubbleScene(Frame.Scene)))
                        AdvanceBlowInput(deltaSeconds);
                    break;
                case 3:
                    if (Frame.Step == 0) { presentation.DisposeFace(); Frame.Step = 1; }
                    else if (Frame.Step == 1)
                    {
                        presentation.CleanupScene(); Frame.Step = 0; Frame.State = 0;
                        Frame.Ending = Frame.GameRequested = false; Frame.Background = 0;
                        Frame.BackgroundCount = Frame.CheekCount = Frame.MouthCount = Frame.EyebrowCount = Frame.EyeCount = 0;
                    }
                    break;
            }
            // Native 5a3ed0 runs these after the state dispatch, including load/end frames.
            presentation.Advance(deltaSeconds, Frame);
        }

        private void AdvanceBlowInput(float deltaSeconds)
        {
            var input = presentation as IBlowInput;
            switch (Frame.Step)
            {
                case 0: // 5a4bd8 allocates and arms the original input task.
                    if (input == null) throw new NotSupportedException("The TripDream scene cannot accept blow input.");
                    Frame.Step = 1;
                    break;
                case 1: // Wait for the task to become usable before exposing input.
                    input.SetBlowInputActive(true);
                    Frame.Step = 2;
                    break;
                case 2:
                    var blowing = input.ReadBlowLevel() >= 20;
                    if (Frame.Scene == 7)
                    {
                        if (!blowing && (blowElapsed += deltaSeconds) < 180f) break;
                    }
                    else
                    {
                        Frame.Flag7 = blowing && !Frame.Flag6;
                        Frame.Flag6 = blowing;
                        if (Frame.Flag7) blowCount++;
                        if (blowCount < 3 && (blowElapsed += deltaSeconds) < 180f) break;
                    }
                    input.SetBlowInputActive(false);
                    Frame.Step = 3;
                    break;
                case 3: // Request +2 remains set until the input task is released.
                    CloseBlowInput();
                    Frame.GameRequested = Frame.Flag6 = Frame.Flag7 = false;
                    Frame.Step = 0;
                    break;
            }
        }

        private void CloseBlowInput()
        {
            (presentation as IBlowInput)?.SetBlowInputActive(false);
            blowCount = 0;
            blowElapsed = 0f;
        }

        public void Dispose()
        {
            retired = true;
            if (ReferenceEquals(ownerRuntime?.TravelDream, this)) ownerRuntime.TravelDream = null;
            ownerRuntime = null;
            ownerProcess = null;
            ReleaseTask();
        }

        private void ReleaseTask()
        {
            var previous = presentation;
            CloseBlowInput();
            presentation = null;
            Frame = null;
            loading = null;
            previous?.Dispose();
        }
    }
}
