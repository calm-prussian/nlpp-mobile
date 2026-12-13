using System;

namespace LovePlus.Scenario
{
    /// <summary>1174 reads the live bit bank, except three archived flags in ScriptProcess replay1.</summary>
    public static class LovePlusLoverDateBitFlag
    {
        public static void Configure(NativeCommandRegistry commands, LovePlusLoverDateScriptState date = null,
            byte scriptReplay = 0, bool scriptPresent = true, bool flagsPresent = true,
            Action<NativeCommandContext> validate = null)
        {
            commands.Register(1174, c =>
            {
                validate?.Invoke(c);
                if (!scriptPresent || c.Arguments.Count == 0) return ScenarioCommandResult.Completed();
                var runtime = c.Runtime;
                var hasBinding = LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var flags);
                if (hasBinding)
                {
                    flags.Validate?.Invoke();
                    if (!flags.ProcessPresent) return ScenarioCommandResult.Completed();
                }
                else if (LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var reviewed) && !reviewed.ProcessPresent)
                    return ScenarioCommandResult.Completed();
                var replay = LovePlusScriptProcessCommands.GetProcess(runtime)?.Replay ?? flags?.Replay ?? scriptReplay;
                var flag = c.RequireLastArgument();
                var index = RecordedIndex(flag);
                if (date != null && replay == 1 && index >= 0)
                    return ScenarioCommandResult.Completed(unchecked((uint)date.GetArchiveFlag((uint)index)));
                if (!flagsPresent || !LovePlusSharedFlagCommands.ContainsBitFlag(flag))
                    return ScenarioCommandResult.Completed();
                if (!hasBinding) return ScenarioCommandResult.Completed(c.GameState.ReadBitFlag(flag));
                if (flags.BitOwnerPresent == false) return ScenarioCommandResult.Completed();
                if (flags.BitOwnerPresent != true || flags.BitState == null)
                    throw new NotSupportedException("Date bit query needs the actual ScriptProcess Bit bank.");
                return ScenarioCommandResult.Completed(flags.BitState.ReadBitFlag(flag));
            }, replace: true);
        }

        // Original3aff90 table7a3020. This is separate from native837/838's public flags.
        public static int RecordedIndex(uint flag)
        {
            switch (flag)
            {
                case 0x04000026: return 6;
                case 0x0400063a: return 9;
                case 0x04000027: return 13;
                default: return -1;
            }
        }
    }

}
