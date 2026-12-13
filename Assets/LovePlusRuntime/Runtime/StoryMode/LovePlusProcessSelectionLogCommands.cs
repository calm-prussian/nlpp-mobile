using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>ScriptProcess+315 controls completed player choices only.
    /// Native1054 reads one primary archive word, independently of that flag.</summary>
    public static class LovePlusProcessSelectionLogCommands
    {
        private sealed class LocalState { public bool Enabled = true; }
        private sealed class ArchiveBinding
        {
            public byte ReadFlag;
            public LovePlusLoverDateArchiveReader Reader;
            public Func<ushort, ushort> ReadWord;
            public Action Validate;
            public ScenarioGameState GameState;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }

        //Friend and other portable Process hosts do not all expose the Lover
        //Process class. Their transient byte still belongs to this actual VM.
        private static readonly ConditionalWeakTable<ScenarioRuntime, LocalState> localStates =
            new ConditionalWeakTable<ScenarioRuntime, LocalState>();
        private static readonly ConditionalWeakTable<ScenarioRuntime, ArchiveBinding> archives =
            new ConditionalWeakTable<ScenarioRuntime, ArchiveBinding>();

        private static LovePlusLoverScriptProcessState ProcessFor(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("Selection logging belongs to a retired Date Process.");
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            if (process?.Kvs.IsDisposed == true)
                throw new InvalidOperationException("Selection logging belongs to a retired ScriptProcess.");
            return process;
        }

        /// <summary>3f4180 initializes315 to1 at each admitted root. Nested
        /// calls and async resume never enter this boundary.</summary>
        public static void ResetRoot(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            //This generic launch hook must not move an unrelated command's
            //existing retired-owner failure outside the VM Run boundary.
            //Do not revive/write an old stage; its command guard still runs.
            if (runtime.LoverDateStageContext?.IsDisposed == true) return;
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            if (process?.Kvs.IsDisposed == true) return;
            if (process != null)
            {
                process.ResetSelectionLogRoot();
                //Capture can expose the same live+4c pool via a callback,
                //without constructing the unrelated replay-reader wrapper.
                if (archives.TryGetValue(runtime, out var binding) && ReferenceEquals(binding.Process, runtime.LoverScriptProcess) &&
                    ReferenceEquals(binding.Stage, runtime.LoverDateStageContext))
                    process.SetArchiveSelectionReadEnabled(binding.ReadFlag != 0);
            }
            else localStates.GetValue(runtime, _ => new LocalState()).Enabled = true;
        }

        public static bool IsEnabled(ScenarioRuntime runtime)
        {
            var process = ProcessFor(runtime);
            return process != null ? process.SelectionLoggingEnabled :
                localStates.GetValue(runtime, _ => new LocalState()).Enabled;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(1054, ExecuteRead, replace: true);
            commands.Register(1165, ExecuteToggle, replace: true);
        }

        public static ScenarioCommandResult ExecuteToggle(NativeCommandContext context)
        {
            var process = ProcessFor(context.Runtime);
            if (context.Arguments.Count == 1)
            {
                var enabled = context.RequireLastArgument() == 1;
                if (process != null) process.SetSelectionLogging(enabled);
                else localStates.GetValue(context.Runtime, _ => new LocalState()).Enabled = enabled;
            }
            return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
        }

        //Ordinary replay retains its actual per-node budget and the same
        //reader consumed by native1082 and backend query callbacks.
        public static void BindArchiveReader(ScenarioRuntime runtime, byte archiveReadFlag,
            LovePlusLoverDateArchiveReader reader, Func<ushort, ushort> readPrimaryWord = null,
            Action validate = null)
        {
            if (runtime == null || reader == null && readPrimaryWord == null) throw new ArgumentNullException();
            validate?.Invoke();
            var binding = new ArchiveBinding
            {
                ReadFlag = archiveReadFlag, Reader = reader, ReadWord = readPrimaryWord, Validate = validate,
                GameState = runtime.GameState, Process = runtime.LoverScriptProcess,
                Stage = runtime.LoverDateStageContext
            };
            archives.Remove(runtime); archives.Add(runtime, binding);
        }

        public static ScenarioCommandResult ExecuteRead(NativeCommandContext context)
        {
            var process = ProcessFor(context.Runtime);
            ushort value = 1;
            if (archives.TryGetValue(context.Runtime, out var binding))
            {
                if (!ReferenceEquals(binding.GameState, context.Runtime.GameState) ||
                    !ReferenceEquals(binding.Process, context.Runtime.LoverScriptProcess) ||
                    !ReferenceEquals(binding.Stage, context.Runtime.LoverDateStageContext))
                    throw new InvalidOperationException("Selection replay belongs to a replaced ScriptProcess.");
                binding.Validate?.Invoke();
                //401a48 tests30f, not the independent replay byte298.
                if (binding.ReadFlag != 0)
                {
                    if (binding.ReadWord != null) value = binding.ReadWord(value);
                    else binding.Reader.ReadWord(ref value);
                }
            }
            else if (process != null && process.ArchiveSelectionReadEnabled && process.ArchiveReplayReader != null)
                process.ArchiveReplayReader.ReadWord(ref value);
            //An observed absent archive (including the ordinary live Process)
            //retains1. ReadWord may return false while writing its final word.
            return ScenarioCommandResult.Completed(value);
        }
    }
}
