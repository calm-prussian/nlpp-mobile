using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Direct global camera operations, without native26's background-mode write.</summary>
    public interface IScenarioCameraNativePresentation : IScenarioCameraSelectorSource
    {
        void SetCameraDirect(uint selector);
        void JumpCamera(LovePlusCameraJumpParameters parameters);
    }

    public interface IScenarioCameraShakeSink
    {
        void ShakeCamera(LovePlusCameraShakeParameters parameters);
    }

    public interface IScenarioCameraDirectPadState
    {
        void SetNativeDirectPadEnabled(bool enabled);
    }

    public static class LovePlusCameraPresentationCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public object ProcessOwner;
            public LovePlusOrdinaryScenePresentationState Studio;
            public Func<bool> CanRemapOutdoorCamera;
            // Actual Process+fc C2+74; null means the C2 child is absent.
            public Func<int?> CameraAxis;
            public Action<uint> PublishCameraAxis;
            public Action Validate;
        }

        private sealed class ProcessBinding
        {
            public Inputs Inputs;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }
        private sealed class ProcessCameraFields { public int SavedRemaining; }
        private sealed class PhotographyBinding
        {
            public Func<LovePlusPhotographySession> Existing;
            public Func<LovePlusPhotographySession> Create;
            public Action Validate;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, ProcessBinding> processes = new();
        private static readonly ConditionalWeakTable<object, ProcessCameraFields> fields = new();
        private static readonly ConditionalWeakTable<ScenarioRuntime, PhotographyBinding> photographs = new();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            if (inputs.ProcessPresent && inputs.ProcessOwner == null)
                throw new ArgumentException("Camera commands require the actual ScriptProcess identity.");
            processes.Remove(runtime);
            processes.Add(runtime, new ProcessBinding { Inputs = inputs, Process = runtime.LoverScriptProcess,
                Stage = runtime.LoverDateStageContext });
        }

        public static void BindPhotography(ScenarioRuntime runtime, Func<LovePlusPhotographySession> existing,
            Func<LovePlusPhotographySession> create, Action validate = null)
        {
            if (runtime == null || existing == null) throw new ArgumentNullException();
            photographs.Remove(runtime);
            photographs.Add(runtime, new PhotographyBinding { Existing = existing, Create = create,
                Validate = validate, Process = runtime.LoverScriptProcess, Stage = runtime.LoverDateStageContext });
        }

        // Session Configure methods do not receive a VM until their first
        // command. Their existing guard admits that VM before capturing it.
        public static void ConfigurePhotography(NativeCommandRegistry commands, LovePlusPhotographySession session,
            Action<NativeCommandContext> validate)
        {
            ScenarioRuntime owner = null;
            NativeCommandContext original = null;
            foreach (var id in new uint[] { 954, 1037, 1110 })
            {
                if (!commands.TryGetHandler(id, out var handler)) continue;
                commands.Register(id, command =>
                {
                    validate?.Invoke(command);
                    if (owner == null)
                    {
                        owner = command.Runtime; original = command;
                        BindPhotography(owner, () => session, () => { session.Create(); return session; },
                            () => validate?.Invoke(original));
                    }
                    else if (!ReferenceEquals(owner, command.Runtime))
                        throw new InvalidOperationException("Photography commands belong to another VM.");
                    return handler(command);
                }, replace: true);
            }
        }

        private static void RequireIdentity(ScenarioRuntime runtime, LovePlusLoverScriptProcessState process,
            LovePlusLoverDateStageContext stage)
        {
            if (!ReferenceEquals(runtime.LoverScriptProcess, process) || !ReferenceEquals(runtime.LoverDateStageContext, stage))
                throw new InvalidOperationException("Camera command belongs to another ScriptProcess.");
            if (stage?.IsDisposed == true)
                throw new ObjectDisposedException(nameof(LovePlusLoverDateStageContext));
        }

        public static Inputs Read(ScenarioRuntime runtime)
        {
            if (!processes.TryGetValue(runtime, out var binding)) return null;
            RequireIdentity(runtime, binding.Process, binding.Stage);
            binding.Inputs.Validate?.Invoke();
            return binding.Inputs;
        }

        private static Inputs ReadProcess(ScenarioRuntime runtime)
        {
            var inputs = Read(runtime);
            if (inputs == null && (runtime.LoverScriptProcess != null || runtime.LoverDateStageContext != null))
                throw new NotSupportedException("The actual ScriptProcess has no camera-command binding.");
            return inputs;
        }

        // The ordered signed16 pairs at 7c8110. Only the current outdoor
        // presentation qualification and mode 2/3 enable the lookup.
        private static readonly short[] OutdoorSelectors =
            { 0, 1, 7, 8, 11, 85, 86, 92, 93, 96, 167, 168, 174, 175, 178 };

        internal static short ResolveSelector(short selector, uint umbrellaMode, Inputs inputs)
        {
            if ((umbrellaMode == 2 || umbrellaMode == 3) &&
                Array.IndexOf(OutdoorSelectors, selector) >= 0 &&
                inputs?.CanRemapOutdoorCamera?.Invoke() == true)
                return (short)(selector + 1);
            return selector;
        }

        private static LovePlusPhotographySession Photography(ScenarioRuntime runtime, bool create)
        {
            if (!photographs.TryGetValue(runtime, out var binding))
            {
                if (create) throw new NotSupportedException("Festival photography has no actual camera owner/factory.");
                return null;
            }
            RequireIdentity(runtime, binding.Process, binding.Stage);
            binding.Validate?.Invoke();
            var session = binding.Existing();
            if (create && (session == null || !session.IsCreated))
                session = (binding.Create ?? throw new NotSupportedException("Festival camera creation is not bound."))();
            return session != null && session.IsCreated ? session : null;
        }

        private static IScenarioCameraNativePresentation NativeCamera(IScenarioCameraSink camera) =>
            camera as IScenarioCameraNativePresentation ?? throw new NotSupportedException(
                "The actual camera manager does not implement direct camera groups/jump presentation.");

        public static void ConfigureDefault(NativeCommandRegistry commands, IScenarioCameraSink camera = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (commands.TryGetHandler(33, out var show))
                commands.Register(33, command =>
                {
                    var result = show(command);
                    if (command.Arguments.Count != 0 && command.RequireLastArgument() < 3 &&
                        processes.TryGetValue(command.Runtime, out var binding) &&
                        binding.Inputs.ProcessPresent && binding.Inputs.PublishCameraAxis != null)
                    {
                        RequireIdentity(command.Runtime, binding.Process, binding.Stage);
                        binding.Inputs.Validate?.Invoke();
                        binding.Inputs.PublishCameraAxis(command.RequireLastArgument());
                    }
                    return result;
                }, replace: true);
            commands.Register(28, command =>
            {
                var argc = (uint)command.Arguments.Count;
                if (argc == 0) return ScenarioCommandResult.Completed(argc);
                var process = ReadProcess(command.Runtime);
                if (process == null || !process.ProcessPresent || camera == null) return ScenarioCommandResult.Completed(argc);
                var axis = process.CameraAxis?.Invoke() ?? -1;
                if (axis == -1) axis = 0;
                if (axis < 0 || axis > 2) throw new NotSupportedException("Camera C2+74 is outside the restored three-axis table.");
                var selector = LovePlusCameraGroupRows.Select(command.RequireLastArgument(), axis, command.Runtime.GameState.NextRandom);
                NativeCamera(camera).SetCameraDirect(unchecked((uint)selector));
                return ScenarioCommandResult.Completed(argc);
            }, replace: true);
            commands.Register(593, command =>
            {
                var process = ReadProcess(command.Runtime);
                if (process != null && process.ProcessPresent && camera != null)
                    NativeCamera(camera).JumpCamera(LovePlusCameraJumpParameters.Decode(command.Arguments));
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            }, replace: true);
            commands.Register(32, command =>
            {
                var argc = (uint)command.Arguments.Count;
                if (argc == 0) return ScenarioCommandResult.Completed(argc);
                var process = ReadProcess(command.Runtime);
                if (process != null && process.ProcessPresent && camera != null)
                    (camera as IScenarioCameraDirectPadState ?? throw new NotSupportedException(
                        "CameraManager+46 has no actual native32 sink."))
                        .SetNativeDirectPadEnabled(command.RequireLastArgument() != 0);
                return ScenarioCommandResult.Completed(argc);
            }, replace: true);
            commands.Register(954, command =>
            {
                var argc = (uint)command.Arguments.Count;
                if (argc == 0) return ScenarioCommandResult.Completed(argc);
                var process = ReadProcess(command.Runtime);
                if (process == null || !process.ProcessPresent) return ScenarioCommandResult.Completed(argc);
                var photo = Photography(command.Runtime, true);
                if (photo != null)
                {
                    var threeDimensional = argc > 1 && command.RequireArgument((int)argc - 2) != 0;
                    var saved = photo.BeginFestival(threeDimensional, command.RequireLastArgument());
                    fields.GetValue(process.ProcessOwner, _ => new ProcessCameraFields()).SavedRemaining = saved;
                    if (camera != null) NativeCamera(camera).SetCameraDirect(
                        LovePlusPhotographySession.CameraSelector(unchecked((int)command.RequireLastArgument()), threeDimensional));
                }
                return ScenarioCommandResult.Completed(argc);
            }, replace: true);
            commands.Register(1037, command =>
            {
                var photo = Photography(command.Runtime, false);
                if (photo != null)
                {
                    var process = ReadProcess(command.Runtime);
                    if (process == null || !process.ProcessPresent)
                        throw new NotSupportedException("Original1037 with an existing camera requires its actual ScriptProcess/Work.");
                    photo.RestoreFestival(fields.GetValue(process.ProcessOwner, _ => new ProcessCameraFields()).SavedRemaining);
                }
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            }, replace: true);
            commands.Register(1110, command =>
            {
                if (command.Arguments.Count != 0)
                    Photography(command.Runtime, false)?.SetSpotPhotographEndless(command.RequireLastArgument() != 0);
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            }, replace: true);
        }
    }
}
