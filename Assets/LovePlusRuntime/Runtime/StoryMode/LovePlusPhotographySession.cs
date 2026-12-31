using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace LovePlus.Scenario
{
    //Portable Task88 host. The original player CameraWork remains separate from
    //global8a825c session fields and ScriptProcess+150 readiness/completion.
    public sealed partial class LovePlusPhotographySession
    {
        private readonly LovePlusCameraWork work;
        private readonly LovePlusLoverSharedStock stock;
        private readonly ScenarioGameState game;
        private Func<uint,uint> feelingLevel;
        private Func<int> background;
        private Func<uint,int> dateEffects;
        private bool standbyActive;
        private Func<byte> feedbackDateRecords;
        public void BindFeedbackDate(Func<byte> loadedRecordCount) => feedbackDateRecords = loadedRecordCount ?? throw new ArgumentNullException(nameof(loadedRecordCount));
        public byte FeedbackDateRecordCount => (feedbackDateRecords ?? throw new InvalidOperationException("Photography requires actual Date+32a owner."))();
        private Func<int,int> feedbackPersonality;
        public void BindFeedbackPersonality(Func<int,int> readPersonality) => feedbackPersonality = readPersonality ?? throw new ArgumentNullException(nameof(readPersonality));
        public bool HasFeedbackPersonality => feedbackPersonality != null;
        public int FeedbackPersonality => (feedbackPersonality ?? throw new InvalidOperationException("Photography personality owner is not bound."))(Girl);
        public byte[] FeedbackSettings => CaptureFeedbackSettings();
        public void ObserveFeedbackEmotion(int emotion)
        {
            if (!taskExists || finished || emotion < 0 || emotion > 255) throw new InvalidOperationException("No valid active photography emotion owner.");
            taskEmotion = emotion;
        }
        public int Pose { get; private set; } = 8;
        public uint Difficulty { get; private set; }
        public uint InitialMotion => Difficulty == 0 ? 542u : Difficulty == 4 ? 533u : 530u;
        public LovePlusPhotographyFraming Framing => Pose == 8 ? null : LovePlusPhotographyFraming.For(Girl,Pose);
        public void BindPoseOwners(Func<uint,uint> feelingLevel,Func<int> background,Func<uint,int> dateEffects,bool standbyActive)
        {
            this.feelingLevel=feelingLevel??throw new ArgumentNullException(nameof(feelingLevel));
            this.background=background??throw new ArgumentNullException(nameof(background));
            this.dateEffects=dateEffects;
            this.standbyActive=standbyActive;
        }
        public static uint ResolveDifficulty(uint feeling,uint experience,int background,bool standby,int increase,int decrease)
        {
            var result=LovePlusPhotographyPose.ClampLevel(feeling,experience);
            if(increase!=0&&result<4)result++;
            else if(increase==0&&decrease!=0&&result>0)result--;
            var value=unchecked((short)background);
            return standby || value>=177&&value<=212 || value>=454&&value<=465 ||
                value>=5002&&value<=5085 || value>=5094&&value<=5164 ? 4u : result;
        }
        private bool exists, taskExists, ready, finished;
        private bool sceneFilmInitialized;
        public bool IsStoryView { get; private set; }
        private int? storyFilter;
        private bool storyInterruptEnabled = true;
        private ScenarioRuntime storyCameraRuntime;
        private LovePlusLoverScriptProcessState storyCameraProcess;
        private LovePlusLoverDateStageContext storyCameraStage;
        private byte[] eventPhotograph;
        private Task<byte[]> eventPhotographTask;
        public bool HasEventPhotographView { get; private set; }
        private int? taskEmotion;
        public LovePlusPhotographyStudio Studio { get; }=new LovePlusPhotographyStudio();
        public ILovePlusPhotographyDualScene DualScene { get; set; }
        public int Girl { get; private set; }
        public uint DurationSeconds { get; private set; }
        public int CaptureFilterItem { get => nativePhotographyState.FilterItem ?? -1; private set => nativePhotographyState.FilterItem = value; }
        // 1702d0 passes camera+74 to 178738 on the armed match. Native1103
        // sets slot1, the soft-focus filter, even if it is not equipped.
        public int CapturedFilterItem => PrepareMatchedStoryFrame ? 0 : CaptureFilterItem;
        public bool RequiresSceneMask => CapturedFilterItem >= 2 && CapturedFilterItem <= 5;
        public int Capacity { get => nativePhotographyState.Capacity ?? 0; private set => nativePhotographyState.Capacity = value; }
        public int Remaining { get => nativePhotographyState.Remaining ?? 0; private set => nativePhotographyState.Remaining = value; }
        public bool StorageUnavailable { get; set; }
        public uint CompletedPhotographs { get; private set; }
        public uint ResumeValue { get; private set; }
        public bool IsFinished => finished;
        public bool IsEnded => !taskExists || finished;
        private Func<LovePlusPhotographySession, uint, ScenarioAsyncTicket> createRegisteredWait;

        public void BindRegisteredWait(Func<LovePlusPhotographySession, uint, ScenarioAsyncTicket> createWait) =>
            createRegisteredWait = createWait ?? throw new ArgumentNullException(nameof(createWait));

        private ScenarioCommandResult WaitForTask(NativeCommandContext context, uint native, bool complete,
            Func<LovePlusPhotographySession, ScenarioCommandResult> standalone)
        {
            ResumeValue = (uint)context.Arguments.Count;
            // The blocking command still dispatches the retained bank when it cannot be appended.
            if (createRegisteredWait != null && context.Runtime.RegisteredAsyncCommands.Count > 0)
            {
                context.CompleteAfterAsyncRegistration = () =>
                {
                    var ticket = createRegisteredWait(this, native);
                    return ticket == null ? ScenarioCommandResult.CompletedNativeWait(ResumeValue) :
                        ScenarioCommandResult.Suspended(ticket, ResumeValue, preserveNativeReturnValue: true);
                };
                return ScenarioCommandResult.Completed(ResumeValue);
            }
            if (complete) return ScenarioCommandResult.Completed(ResumeValue);
            var result = (standalone ?? throw new InvalidOperationException("Photography has no loading wait host."))(this);
            return result.IsSuspended
                ? ScenarioCommandResult.Suspended(result.Ticket, ResumeValue, preserveNativeReturnValue: true)
                : ScenarioCommandResult.Completed(ResumeValue);
        }
        public bool IsReady => OriginalReady(false, ready, taskExists ? (byte?)(finished ? 23 : ready ? 4 : 0) : null);
        public static bool OriginalReady(bool modelBusy, bool cameraReady, byte? taskPhase) =>
            !modelBusy && cameraReady && (!taskPhase.HasValue || taskPhase.Value >= 4);
        public static bool ResetsBackgroundPositions(int? modelType, int? childType) =>
            modelType.HasValue && childType.HasValue && modelType.Value >= 300 && modelType.Value <= 321 &&
            childType.Value >= 300 && childType.Value <= 321;
        public static bool OriginalEnded(byte? taskPhase) => !taskPhase.HasValue || taskPhase.Value == 23;
        public LovePlusPhotographySession(ScenarioGameState state, LovePlusLoverSharedStock stock = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            work = new LovePlusCameraWork(state);
            this.stock = stock;
            game = state;
        }
        public static uint ReadOriginalRemaining(bool processPresent, byte replay, bool cameraPresent,
            byte unavailable, int remaining) => processPresent && replay == 1 || !cameraPresent || unavailable != 0
                ? 0u : unchecked((uint)Math.Max(0, remaining));

        internal static ScenarioCommandResult ExecuteWithoutCamera(NativeCommandContext context) =>
            ScenarioCommandResult.Completed(context.Operation.function_id switch
            {
                1106 or 1107 or 1112 => 0u,
                1109 => 1u,
                _ => (uint)context.Arguments.Count
            });
        public byte ControlRequest => NativeGyroOwner?.ScriptControlRequest ?? 0;
        public static uint MapOriginalControlState(byte? rawState)
        {
            if (!rawState.HasValue) return 0;
            switch (rawState.Value)
            {
                case 0: case 1: case 2: case 8: return 1;
                case 3: case 22: return 3;
                case 4: return 4;
                case 19: case 20: case 21: return 2;
                default: return rawState.Value >= 5 && rawState.Value <= 18 ? 5u : 0u;
            }
        }
        public static byte OriginalControlRequest(uint native, bool cameraPresent, byte? rawState, byte previous)
        {
            if (!cameraPresent) return previous;
            var mapped = MapOriginalControlState(rawState);
            return native == 695 && mapped < 3 ? (byte)2 :
                native == 696 && mapped > 1 ? (byte)3 : previous;
        }
        public void Create()
        {
            if (!work.IsKnown) throw new NotSupportedException("此存档尚未记录原相机装备状态。");
            CreateNativeGyroOwner();
            exists = true;
        }
        //TripMode4c3174/state6 calls173d68 before starting its script.
        //This global camera/film owner precedes native947 and Task88.
        public void InitializeSceneFilm(bool storageLimitFlag = false) => InitializeSceneFilmCore(storageLimitFlag, false);

        // DatePlay initializes +1c0/+1c1 from the descriptor and clamps the
        // signed capacity to 0..99. Home/TripMode substitute five below one.
        internal void InitializeDateFilm() => InitializeSceneFilmCore(false, true);

        private void InitializeSceneFilmCore(bool storageLimitFlag, bool date)
        {
            if (taskExists || sceneFilmInitialized)
                throw new InvalidOperationException("Photography scene film is already active.");
            Create();
            InitializeNativeSceneSettings();
            var configured = unchecked((sbyte)work.CaptureOriginalSettings()[3]);
            if (configured < 1) configured = date ? (sbyte)0 : (sbyte)5;
            Capacity = Math.Min(99, (int)configured);
            Remaining = storageLimitFlag ? Math.Max(0, Math.Min(Capacity, configured - 1)) : Capacity;
            sceneFilmInitialized = true;
        }
        private bool StoryInterruptEnabled => storyCameraRuntime == null ? storyInterruptEnabled :
            !storyCameraProcess.Kvs.IsDisposed && storyCameraStage?.IsDisposed != true &&
            ReferenceEquals(storyCameraRuntime.LoverScriptProcess ?? storyCameraRuntime.LoverDateStageContext?.Process,
                storyCameraProcess) && ReferenceEquals(storyCameraRuntime.LoverDateStageContext, storyCameraStage) &&
            storyCameraProcess.CameraInterrupt;
        public bool CanOpenStoryView => StoryInterruptEnabled && !taskExists && !IsStoryView && work.IsKnown;
        public bool HasSceneFilm => sceneFilmInitialized;
        internal bool HasCameraWork => work.IsKnown;

        public bool PrepareMatchedStoryFrame => nativePhotographyState.Armed != 0 &&
            nativePhotographyState.Matched != 0 && nativePhotographyState.PrepareMatchedFrame;

        public void OpenStoryView(int girl)
        {
            if (!CanOpenStoryView || girl < 0 || girl > 2)
                throw new InvalidOperationException("Story camera cannot open in the current scene.");
            if (!sceneFilmInitialized) InitializeSceneFilm();
            storyFilter ??= ReadCaptureFilter();
            CaptureFilterItem = storyFilter.Value;
            Girl = girl;
            Pose = 8;
            IsStoryView = true;
            ready = false;
            finished = false;
        }

        public void CloseStoryView()
        {
            if (!IsStoryView) return;
            IsStoryView = false;
            CloseNativeGyroView();
            ObserveNativeControlViewClosed();
            ready = false;
            finished = false;
        }

        public void AcceptPhotographyShutter()
        {
            if ((!taskExists && !IsStoryView) || !ready || finished)
                throw new InvalidOperationException("The photography shutter is not active.");
            var state = nativePhotographyState;
            if (state.Armed == 0) return;
            if (state.Once != 0) state.Matched = 0;
            else if (game.NextRandom(100) < state.Probability) state.Matched = state.Once = 1;
        }

        // Native 170734 uses the previous held flag on release and a latched
        // press. The short limit is inclusive, the held close limit exclusive.
        public static bool IsShortShutterRelease(float heldSeconds) => heldSeconds >= 0f && heldSeconds <= .4f;
        public static bool IsLongShutterHold(float heldSeconds) => heldSeconds > .8f;

        public void CycleStoryFilter(int direction)
        {
            if (!IsStoryView || !ready || finished || (direction != -1 && direction != 1))
                throw new InvalidOperationException("Story camera filter selection is unavailable.");
            var index = CaptureFilterItem + 1;
            // 174498 / 1744cc cycle standard (zero) and the actual owned filters.
            do { index = (index + direction + 19) % 19; }
            while (index != 0 && (nativeFilterAvailability != null ? !nativeFilterAvailability[index] : stock == null || !stock.IsOwned(0, index - 1)));
            storyFilter = CaptureFilterItem = index - 1;
        }

        public void ConfigureStoryCameraCommands(NativeCommandRegistry commands, Action<NativeCommandContext> validate,
            bool cameraAvailable = true, bool replay = false, ScenarioRuntime runtime = null)
        {
            if (runtime != null)
            {
                storyCameraProcess = LovePlusScriptProcessCommands.GetProcess(runtime) ??
                    throw new InvalidOperationException("The story camera requires its actual Process.");
                storyCameraRuntime = runtime;
                storyCameraStage = runtime.LoverDateStageContext;
                LovePlusScriptProcessCommands.BindContextMode(runtime, 0);
            }
            LovePlusCameraPresentationCommands.ConfigurePhotography(commands, this, validate);
            //The supported scene has an actual CameraUI even while the film
            //and old-save CameraWork fields are still lazily materialized.
            if(cameraAvailable&&!replay)CreateNativeGyroOwner();
            commands.Register(522, context =>
            {
                validate(context);
                if (runtime != null)
                {
                    if (!ReferenceEquals(context.Runtime, runtime) ||
                        !ReferenceEquals(LovePlusScriptProcessCommands.GetProcess(runtime), storyCameraProcess))
                        throw new InvalidOperationException("The story camera interrupt belongs to a retired Process.");
                    return LovePlusScriptProcessCommands.Execute(context);
                }
                if (!replay && context.Arguments.Count != 0) storyInterruptEnabled = context.RequireLastArgument() != 0;
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            for (uint native = 1103; native <= 1107; native++)
            {
                var id = native;
                commands.Register(id, context =>
                {
                    validate(context);
                    uint result = (uint)context.Arguments.Count;
                    if (NativeGyroOwner == null || NativeGyroOwner.IsDestroyed || (id == 1104 && result == 0))
                        return ScenarioCommandResult.Completed(id == 1106 || id == 1107 ? 0 : result);
                    var state = nativePhotographyState;
                    state.ProbabilityWritten = true;
                    switch (id)
                    {
                        case 1103:
                            state.Matched = state.Once = state.Probability = 0;
                            state.PrepareMatchedFrame = true;
                            break;
                        case 1104:
                            state.Probability = unchecked((byte)context.RequireLastArgument());
                            break;
                        case 1105:
                            state.Armed = 1;
                            state.Matched = 0;
                            break;
                        case 1106:
                            result = state.Armed != 0 && state.Matched != 0 ? 1u : 0u;
                            state.Armed = 0;
                            break;
                        case 1107:
                            result = unchecked((uint)(sbyte)state.Once);
                            state.ClearProbability();
                            break;
                    }
                    return ScenarioCommandResult.Completed(result);
                }, replace: true);
            }
        }

        public void ConfigureEventPhotographCommands(NativeCommandRegistry commands, Action<NativeCommandContext> validate,
            Action<byte[]> present)
        {
            LovePlusCameraPresentationCommands.ConfigurePhotography(commands, this, validate);
            commands.Register(1108, context =>
            {
                validate(context);
                HasEventPhotographView = true;
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(1109, context =>
            {
                validate(context);
                if (!HasEventPhotographView) return ScenarioCommandResult.Completed(1);
                var show = context.Arguments.Count == 0 || context.RequireLastArgument() != 0;
                var frame = show ? ResolveEventPhotograph() : null;
                ClearEventPhotographBuffer();
                HasEventPhotographView = show;
                present(frame);
                return ScenarioCommandResult.Completed(!show || frame != null ? 1u : 0u);
            }, replace: true);
        }

        private byte[] ResolveEventPhotograph() =>
            eventPhotograph ?? eventPhotographTask?.GetAwaiter().GetResult();

        private void ClearEventPhotographBuffer()
        {
            eventPhotograph = null;
            eventPhotographTask = null;
        }

        public bool CaptureEventPhotograph(byte[] png)
        {
            if (!HasEventPhotographView) return false;
            if ((!taskExists && !IsStoryView) || !ready || finished || Remaining <= 0)
                throw new InvalidOperationException("相机当前无法拍摄。");
            // 172f28 RAM-only transfer used when storage is unavailable (+0xa5 != 0) or during non-saving gallery replays.
            BufferEventPhotographPreview(png);
            Remaining--;
            return true;
        }

        public bool CaptureEventPhotographAsync(Task<byte[]> pngTask)
        {
            if (!HasEventPhotographView) return false;
            if ((!taskExists && !IsStoryView) || !ready || finished || Remaining <= 0)
                throw new InvalidOperationException("相机当前无法拍摄。");
            BufferEventPhotographPreviewAsync(pngTask);
            Remaining--;
            return true;
        }

        public bool BufferEventPhotographPreview(byte[] png)
        {
            if (!HasEventPhotographView) return false;
            if (png == null) throw new ArgumentNullException(nameof(png));
            if (eventPhotograph == null && eventPhotographTask == null)
                eventPhotograph = png;
            return true;
        }

        public bool BufferEventPhotographPreviewAsync(Task<byte[]> pngTask)
        {
            if (!HasEventPhotographView) return false;
            if (pngTask == null) throw new ArgumentNullException(nameof(pngTask));
            if (eventPhotograph == null && eventPhotographTask == null)
                eventPhotographTask = pngTask;
            return true;
        }
        public void Prepare3D(int girl,uint durationSeconds)
        {
            if(taskExists)return;
            if(feelingLevel==null||background==null)throw new InvalidOperationException("Photography pose owners are not bound.");
            var feeling=feelingLevel((uint)girl);
            var experience=work.ReadOriginalField(0x20);
            var difficulty=ResolveDifficulty(feeling,experience,background(),standbyActive,dateEffects?.Invoke(13)??0,dateEffects?.Invoke(14)??0);
            Prepare2D(girl,durationSeconds);
            Pose=LovePlusPhotographyPose.Select((uint)girl,feeling,experience,game.NextRandom);
            Difficulty=difficulty;
        }
        public void Prepare2D(int girl, uint durationSeconds)
        {
            if (!exists) throw new InvalidOperationException("Original VR camera has not been created.");
            if (taskExists) return;
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            var settings = FeedbackSettings;
            //Filters and special bodies require their actual image processing;
            //do not silently replace an equipped effect with an unfiltered photo.
            //Descriptor byte1 alone is ambiguous: no filter and item0 both
            //produce0. Original410560 uses the selected owned item and adds1.
            var selectedFilter = festivalSettings ? CaptureFilterItem : ReadCaptureFilter();
            //3f1ff0 computes difficulty for both903(kind8) and902.
            if (feelingLevel != null && background != null)
                Difficulty = ResolveDifficulty(feelingLevel((uint)girl), work.ReadOriginalField(0x20),
                    background(), standbyActive, dateEffects?.Invoke(13) ?? 0, dateEffects?.Invoke(14) ?? 0);
            else
                throw new InvalidOperationException("Photography feedback requires actual difficulty owners.");
            if(settings[9]!=0 && !HasFeedbackPersonality)
                throw new InvalidOperationException("Special camera body requires its actual personality feedback owner.");
            Pose = 8;
            CaptureFilterItem = selectedFilter;
            Girl = girl;
            DurationSeconds = durationSeconds;
            if (!sceneFilmInitialized)
            {
                Capacity = Math.Max(0, Math.Min(99, settings[3] < 1 ? 5 : (int)settings[3]));
                Remaining = Capacity;
            }
            taskExists = true;
            taskEmotion = 128; //1835ac constructs its independent emotion owner.
            ready = false;
            finished = false;
        }
        public void MarkPresentationReady()
        {
            if ((!taskExists && !IsStoryView) || finished) throw new InvalidOperationException("No active photography view.");
            // 170e94 draws when the ordinary camera transitions into the viewfinder.
            if (IsStoryView && !ready)
            {
                game.NextRandomUnitFloat();
                EnterNativeGyroView();
            }
            ready = true;
            ObserveNativeControlViewReady();
        }
        public void Finish()
        {
            if ((!taskExists && !IsStoryView) || !ready) throw new InvalidOperationException("Photography presentation is not ready.");
            finished = true;
            ObserveNativeControlViewClosed();
        }
        public LovePlusPhotoRecord Capture(LovePlusPhotoAlbum album, byte[] png, DateTime clock, int width, int height)
        {
            // 0x172f28: when VRCameraEventView (1108) is active, buffer the first shot for 1109:showPhoto AND still run
            // SaveThread into PhotoAlbum unless storage is unavailable (+0xa5 != 0).
            if (HasEventPhotographView && StorageUnavailable)
            {
                CaptureEventPhotograph(png);
                return null;
            }
            if ((!taskExists && !IsStoryView) || !ready || finished || Remaining <= 0 || StorageUnavailable)
                throw new InvalidOperationException("相机当前无法拍摄。");
            //Validate the mutable original owner before publishing any file.
            work.RequireCanRecordCompletedPhotograph();
            if (HasEventPhotographView) BufferEventPhotographPreview(png);
            var source = IsStoryView ? "original-story-camera" : Pose == 8 ? "original-task88-2d" : "original-task88-pose";
            var record = album.Save(png, clock, Girl, width, height, source, CapturedFilterItem, background?.Invoke());
            Remaining = Math.Max(0, Math.Min(Capacity, Remaining - 1));
            CompletedPhotographs = unchecked(CompletedPhotographs + 1);
            work.RecordCompletedPhotograph();
            return record;
        }

        public void BeginAsyncCapture(out string source, out int girl, out int filterItem, out int? backgroundId)
        {
            if ((!taskExists && !IsStoryView) || !ready || finished || Remaining <= 0 || StorageUnavailable)
                throw new InvalidOperationException("相机当前无法拍摄。");
            work.RequireCanRecordCompletedPhotograph();
            source = IsStoryView ? "original-story-camera" : Pose == 8 ? "original-task88-2d" : "original-task88-pose";
            girl = Girl;
            filterItem = CapturedFilterItem;
            backgroundId = background?.Invoke();
            Remaining = Math.Max(0, Math.Min(Capacity, Remaining - 1));
            CompletedPhotographs = unchecked(CompletedPhotographs + 1);
            work.RecordCompletedPhotograph();
        }

        // Raw5 spends film once the frame buffers are acquired. Raw6/7 own
        // the subsequent readback and file task, even on a storage failure.
        public int? ReserveStoryPhotograph()
        {
            if (!IsStoryView || !ready || finished || Remaining <= 0 || StorageUnavailable)
                throw new InvalidOperationException("相机当前无法拍摄。");
            work.RequireCanRecordCompletedPhotograph();
            var location = background?.Invoke();
            Remaining--;
            return location;
        }

        public void CompleteStoryPhotograph()
        {
            if (!IsStoryView || !ready || finished) throw new InvalidOperationException("Story camera view has been retired.");
            work.RecordCompletedPhotograph();
            CompletedPhotographs = unchecked(CompletedPhotographs + 1);
        }
        private int ReadCaptureFilter()
        {
            var selected = (work.ReadOriginalField(0x59) & 4) == 0 ? -1 :
                unchecked((short)work.ReadOriginalField(0x10));
            // 410560 reads the equipped item from the actual category0 owner.
            return selected >= 0 && selected < 18 && stock != null && stock.IsOwned(0, selected) ? selected : -1;
        }
        public byte[] FilterCapturedPixels(byte[] rgba, int width, int height, byte[] sceneMask = null)
        {
            var filter = CapturedFilterItem;
            if (filter < 0) return rgba;
            if (filter < 2) return LovePlusCameraSoftFocus.Apply(rgba, width, height, filter == 0 ? 8 : 3);
            if (RequiresSceneMask) return LovePlusCameraMasked.Apply(rgba, sceneMask, width, height, filter);
            return filter < 14 ? LovePlusCameraColor.Apply(rgba, width, height, filter)
                : LovePlusCameraTone.Apply(rgba, width, height, filter);
        }

        public static uint[] DecodeTaskArguments(uint native, IReadOnlyList<uint> args)
        {
            if (native != 902 && native != 903) throw new ArgumentOutOfRangeException(nameof(native));
            if (args == null || args.Count == 0) return null;
            return new[] { args[args.Count - 1], args.Count > 1 ? args[args.Count - 2] : 60u,
                args.Count > 2 ? unchecked((byte)args[args.Count - 3]) : native == 903 ? 8u : 0u };
        }
        public void Configure(NativeCommandRegistry commands, Action<uint> setCamera,
            Action<LovePlusPhotographySession> preparePresentation,
            Func<LovePlusPhotographySession, ScenarioCommandResult> waitForCompletion,
            Action closePresentation,
            Func<LovePlusPhotographySession, ScenarioCommandResult> waitForReadiness = null, Action resetBackgroundPositions = null, Action<LovePlusPhotographyStudio> applyStudio = null,
            Action<NativeCommandContext> validate = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            LovePlusCameraPresentationCommands.ConfigurePhotography(commands, this, validate);
            var installed = new NativeCommandRegistry();
            installed.Register(951, context =>
            {
                if (context.Arguments.Count != 0 &&
                    LovePlusCameraPresentationCommands.Read(context.Runtime)?.ProcessPresent != false)
                {
                    Studio.Change3DMode(context.RequireLastArgument() != 0);
                    applyStudio?.Invoke(Studio);
                }
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            },replace:true);
            installed.Register(695, context =>
            {
                NativeGyroOwner?.RequestScriptPreparation();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            installed.Register(947, context =>
            {
                if (context.Arguments.Count > 0)
                {
                    Create();
                    var girl = unchecked((int)context.RequireLastArgument());
                    var threeDimensional = context.Arguments.Count > 1 && context.RequireArgument(context.Arguments.Count - 2) != 0;
                    setCamera(CameraSelector(girl, threeDimensional));
                }
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            installed.Register(903, context =>
            {
                var request = DecodeTaskArguments(903, context.Arguments);
                if (request != null && exists)
                {
                    var girl = unchecked((int)request[0]);
                    setCamera(CameraSelector(girl, false));
                    if (!taskExists)
                    {
                        if (request[2] == 8) Prepare2D(girl, request[1]);
                        else Prepare3D(girl, request[1]);
                        preparePresentation(this);
                    }
                }
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            installed.Register(902, context =>
            {
                var request=DecodeTaskArguments(902,context.Arguments);
                if(request!=null&&exists)
                {
                    var girl=unchecked((int)request[0]);
                    setCamera(CameraSelector(girl,true));
                    if(!taskExists)
                    {
                        if(request[2]==8)Prepare2D(girl,request[1]);else Prepare3D(girl,request[1]);
                        preparePresentation(this);
                    }
                }
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            },replace:true);
            installed.Register(949, context => WaitForTask(context, 949, IsReady, waitForReadiness), replace: true);
            installed.Register(950, context => WaitForTask(context, 950, IsEnded, waitForCompletion), replace: true);
            installed.Register(904, context => ScenarioCommandResult.Completed(IsReady ? 1u : 0u), replace: true);
            installed.Register(905, context => ScenarioCommandResult.Completed(!taskExists || finished ? 1u : 0u), replace: true);
            foreach(var ending in new uint[]{906,907})
            {
                var native=ending;
                installed.Register(native,context=>
                {
                    work.CompletePhotography(taskExists?taskEmotion:null,false);
                    game.WriteBitFlag(0x04000643,1);
                    Studio.Change3DMode(false);applyStudio?.Invoke(Studio);
                    NativeGyroOwner?.RequestScriptClose();
                    closePresentation();taskExists=false;ready=false;finished=false;taskEmotion=null;
                    ObserveNativeControlViewClosed();
                    //The portable host explicitly has no native dual-screen pair.
                    //A host that provides it must supply actual HardwarePosition.
                    if(native==906&&DualScene!=null&&DualScene.HardwarePosition==1)
                    {DualScene.SetSceneVisible(1,true);DualScene.SetBackgroundVisible(1,false);}
                    return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                },replace:true);
            }
            installed.Register(1059, context =>
            {
                (resetBackgroundPositions ?? throw new InvalidOperationException("Photography has no actual background owner."))();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            installed.Register(1112, context =>
            {
                var runtime = context.Runtime;
                var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
                return ScenarioCommandResult.Completed(ReadOriginalRemaining(process != null, process?.Replay ?? 0,
                    NativeGyroOwner is { IsDestroyed: false }, StorageUnavailable ? (byte)1 : (byte)0, Remaining));
            }, replace: true);
            installed.CopyHandlersTo(commands, c => validate?.Invoke(c));
        }
        //3ef470/3ef4bc ->21d430. Values verified in original7b1b44 table.
        public static uint CameraSelector(int girl, bool threeDimensional) => threeDimensional
            ? (girl == 1 ? 138u : girl == 2 ? 220u : 53u)
            : (girl == 1 ? 85u : girl == 2 ? 167u : 0u);
    }
}
