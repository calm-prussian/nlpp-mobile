using System;

namespace LovePlus.Scenario
{
    /// <summary>Native144 selects or reads the Process event, then records the
    /// separate Date pending event and calls the token in the current VM.</summary>
    public static class LovePlusLoverDateEventCommands
    {
        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverDateScriptState date, LovePlusLoverDateConditionContext conditions,
            LovePlusLoverDateEventResolver resolver,
            Action<LovePlusLoverDateEventResolver.Candidate> selected = null)
        {
            if (commands == null || runtime == null || date == null || conditions == null || resolver == null)
                throw new ArgumentNullException();
            commands.Register(144, command =>
            {
                if (!ReferenceEquals(command.Runtime, runtime))
                    throw new InvalidOperationException("Date event selection belongs to another VM.");
                var count = (uint)command.Arguments.Count;
                if (count == 0) return ScenarioCommandResult.Completed(count);
                var process = LovePlusScriptProcessCommands.GetProcess(runtime);
                if (process == null) return ScenarioCommandResult.Completed(count);

                ulong token;
                LovePlusLoverDateEventResolver.Candidate candidate = null;
                if (process.Replay == 1) token = ReadReplayToken(process);
                else
                {
                    candidate = resolver.Resolve(command.RequireLastArgument(), conditions.Evaluate,
                        bound => (int)runtime.GameState.NextRandom((uint)bound));
                    token = candidate?.Token ?? 0;
                }
                if (token != 0) date.RecordEvent(token);
                if (process.Replay != 1) selected?.Invoke(candidate);
                return Call(token, count);
            }, replace: true);
        }

        internal static ScenarioCommandResult ExecuteWithoutDateResolver(NativeCommandContext command)
        {
            var count = (uint)command.Arguments.Count;
            if (count == 0) return ScenarioCommandResult.Completed(count);
            var process = LovePlusScriptProcessCommands.GetProcess(command.Runtime);
            if (process == null) return ScenarioCommandResult.Completed(count);
            if (process.Replay == 1) return Call(ReadReplayToken(process), count);
            if (command.RequireLastArgument() < 3)
                throw new NotSupportedException("Native144 has a live Process but no location-event resolver.");
            return ScenarioCommandResult.Completed(count);
        }

        private static ulong ReadReplayToken(LovePlusLoverScriptProcessState process)
        {
            var reader = process.ArchiveReplayReader;
            return process.ArchiveSelectionReadEnabled && reader?.NextEvent() == true
                ? reader.ReadEvent().token : 0;
        }

        private static ScenarioCommandResult Call(ulong token, uint count) => token == 0
            ? ScenarioCommandResult.Completed(count) : ScenarioCommandResult.CallingScript(token, count);
    }
}
