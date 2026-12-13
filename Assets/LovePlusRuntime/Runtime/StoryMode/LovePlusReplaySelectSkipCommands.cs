using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Native1082/402804: advance the actual primary archive reader,
    /// preserving one ref ushort across every read. No secondary buffer is filled.</summary>
    public static class LovePlusReplaySelectSkipCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public byte Replay;
            public Action Validate;
            //Unknown differs from an observed null Process+4c. Non-replay1
            //and nonpositive counts never inspect these archive inputs.
            public bool? ArchivePresent;
            public LovePlusLoverDateArchiveReader ArchiveReader;
            //Ordinary replay supplies its existing per-node word-budget reader.
            //The argument is the previous ref value, including its EOF default.
            public Func<ushort, ushort> ReadPrimaryWord;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Inputs> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Inputs>();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime); bindings.Add(runtime, inputs);
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(1082, Execute, replace: true);
        }

        internal static ScenarioCommandResult Execute(NativeCommandContext context)
        {
            bindings.TryGetValue(context.Runtime, out var input);
            LovePlusLoverScriptProcessState process = null;
            if (input != null)
            {
                input.Validate?.Invoke();
                if (!input.ProcessPresent || input.Replay != 1) return ScenarioCommandResult.Completed(0);
            }
            else
            {
                process = context.Runtime.LoverScriptProcess;
                if (process == null && context.Runtime.LoverDateStageContext != null)
                {
                    if (context.Runtime.LoverDateStageContext.IsDisposed)
                        throw new InvalidOperationException("Replay selection skip belongs to a retired Date stage.");
                    process = context.Runtime.LoverDateStageContext.Process;
                }
                if (process == null)
                    throw new NotSupportedException("Replay selection skip requires its actual ScriptProcess or explicit absence.");
                if (process.Replay != 1) return ScenarioCommandResult.Completed(0);
            }
            //402820 follows the Process/replay checks. The entire last word is
            //interpreted as signed32; no byte narrowing or four-element clamp.
            var count = context.Arguments.Count == 0 ? 0 : unchecked((int)context.RequireLastArgument());
            if (count <= 0) return ScenarioCommandResult.Completed(0);
            var present = input != null ? input.ArchivePresent : process.HasArchiveReader ? true : (bool?)null;
            if (present == false) return ScenarioCommandResult.Completed(0);
            if (!present.HasValue)
                throw new NotSupportedException("Replay selection skip has no observed primary archive owner.");
            var reader = input != null ? input.ArchiveReader : process.ArchiveReplayReader;
            if (reader == null)
                throw new NotSupportedException("The present replay archive has no actual primary reader.");
            ushort value = 0;
            for (var index = 0; index < count && reader.HasReadableWord; index++)
            {
                if (index >= 1024) throw new FormatException("Replay selection archive word chain is cyclic.");
                if (input?.ReadPrimaryWord != null) value = input.ReadPrimaryWord(value);
                else reader.ReadWord(ref value); //false may still write the terminal word.
            }
            //After EOF the original remaining calls leave the same ref value
            //and cursor untouched; omit those redundant synchronous calls.
            return ScenarioCommandResult.Completed(value);
        }
    }
}
