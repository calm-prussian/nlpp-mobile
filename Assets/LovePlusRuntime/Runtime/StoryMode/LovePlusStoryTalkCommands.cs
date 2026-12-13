using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Action short talk and walking selections belong to the current ScriptProcess.</summary>
    public static class LovePlusStoryTalkCommands
    {
        private sealed class Binding
        {
            internal ScenarioGameState State;
            internal LovePlusLoverScriptProcessState Process;
            internal LovePlusLoverDateStageContext Stage;
            internal Func<ulong> ShortTalk;
            internal Func<uint, ulong> WalkingTalk;
            internal LovePlusOutingEncounterQuery Encounter;
            internal Action Validate;
            internal ulong WalkingToken;

            internal void Reset(ScenarioObjectIr script, int entry, IReadOnlyList<uint> arguments)
            {
                WalkingToken = 0;
            }
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        internal static void BindFriend(ScenarioRuntime runtime, Func<ulong> shortTalk,
            Func<uint, ulong> walkingTalk, LovePlusOutingEncounterQuery encounter, Action validate)
        {
            if (runtime.Status != ScenarioRuntimeStatus.Idle || bindings.TryGetValue(runtime, out _))
                throw new InvalidOperationException("Friend talk needs one unused ScriptProcess.");
            var binding = new Binding
            {
                State = runtime.GameState,
                Process = Process(runtime),
                Stage = runtime.LoverDateStageContext,
                ShortTalk = shortTalk,
                WalkingTalk = walkingTalk,
                Encounter = encounter,
                Validate = validate
            };
            bindings.Add(runtime, binding);
            runtime.ExecutionStarted += binding.Reset;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in new uint[] { 304, 305, 306, 315, 316, 341 })
                commands.Register(id, Execute, replace: true);
            ConfigureEmptyCafeAndMove(commands);
        }

        // An unbound script host has no selected conversation. Date diary
        // replay has the same results because its admitted root clears both
        // caches and it does not receive the ordinary archive reader.
        internal static void ConfigureEmptyCafeAndMove(NativeCommandRegistry commands,
            Action<NativeCommandContext> validate = null)
        {
            foreach (var id in new uint[] { 203, 204, 206, 207 })
                commands.Register(id, c =>
                {
                    validate?.Invoke(c);
                    return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                }, replace: true);
            commands.Register(208, c =>
            {
                validate?.Invoke(c);
                return ScenarioCommandResult.Completed(0);
            }, replace: true);
        }

        internal static ScenarioCommandResult Call(NativeCommandContext command, ulong token) => token == 0
            ? ScenarioCommandResult.Completed((uint)command.Arguments.Count)
            : ScenarioCommandResult.CallingScript(token, (uint)command.Arguments.Count);

        private static LovePlusLoverScriptProcessState Process(ScenarioRuntime runtime) =>
            runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;

        private static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            var runtime = command.Runtime;
            var id = command.Operation.function_id;
            var argc = (uint)command.Arguments.Count;
            if (id == 315 && argc == 0) return ScenarioCommandResult.Completed(0);

            var process = Process(runtime);
            if (bindings.TryGetValue(runtime, out var binding))
            {
                if (!ReferenceEquals(binding.State, runtime.GameState) ||
                    !ReferenceEquals(binding.Process, process) ||
                    !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) ||
                    binding.Stage?.IsDisposed == true)
                    throw new InvalidOperationException("Talk selection belongs to a retired ScriptProcess.");
                binding.Validate?.Invoke();
            }

            // A standalone VM supplies its own ephemeral cache. A host may
            // explicitly observe the original Process pointer as absent.
            var present = true;
            var replay = process?.Replay ?? 0;
            if (LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var input))
            {
                input.Validate?.Invoke();
                present = input.ProcessPresent;
                replay = process?.Replay ?? input.Replay;
            }

            switch (id)
            {
                case 304:
                    // Diary registers the actual archive reader. A missing
                    // reader for replay1 leaves the existing selection intact.
                    if (present && replay != 1)
                    {
                        var search = binding?.ShortTalk ?? runtime.CommandTalkSearch;
                        runtime.CommandTalkScriptToken = search?.Invoke() ?? 0;
                    }
                    break;
                case 305:
                    return ScenarioCommandResult.Completed(present
                        ? LovePlusFriendModeNativeRules.CommandTalkGirl(runtime.CommandTalkScriptToken) : 3u);
                case 306:
                    return Call(command, present ? runtime.CommandTalkScriptToken : 0);
                case 315:
                    if (present && replay != 1 && binding != null)
                        binding.WalkingToken = binding.WalkingTalk(command.RequireLastArgument());
                    break;
                case 316:
                    return Call(command, present ? binding?.WalkingToken ?? 0 : 0);
                case 341:
                    return present && replay == 0 && binding?.Encounter != null
                        ? binding.Encounter.Execute(command) : ScenarioCommandResult.Completed(0);
            }
            return ScenarioCommandResult.Completed(argc);
        }
    }
}
