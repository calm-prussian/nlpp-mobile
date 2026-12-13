using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverCallingDateSession
    {
        private LovePlusLoverCallingTalkResolver talkResolver;
        private ulong cafeToken;
        public ulong SelectedCafeToken => cafeToken;
        private ulong moveToken;
        private ulong walkingToken;

        private ulong ResolveTalk(string family, uint girl)
        {
            if (girl >= 3) return 0;
            if (Conditions == null) throw new InvalidOperationException("Calling-date condition owners are not bound.");
            if (talkResolver == null) talkResolver = LovePlusLoverCallingTalkResolver.LoadFromResources();
            return talkResolver.Resolve(family, (int)girl, Conditions.Evaluate, State);
        }

        private void ValidateTalk(NativeCommandContext command)
        {
            if (disposed || returned || !ReferenceEquals(command.Runtime, runtime) ||
                !ReferenceEquals(command.GameState, State) ||
                !ReferenceEquals(command.Runtime.LoverScriptProcess, ScriptProcess) ||
                ScriptProcess.Kvs.IsDisposed || command.Runtime.LoverDateStageContext != null)
                throw new InvalidOperationException("Conversation selection belongs to a retired meeting.");
        }

        private void ConfigureTalkCommands(NativeCommandRegistry commands)
        {
            void Register(uint native, NativeCommandHandler handler) => commands.Register(native, c =>
            {
                ValidateTalk(c);
                return handler(c);
            }, replace: true);

            runtime.ExecutionStarted += ResetTalk;
            Register(203, c =>
            {
                var count = (uint)c.Arguments.Count;
                if (count != 0)
                {
                    // 3a6f18 runs before the café condition snapshot and query.
                    if (!LovePlusKissSessionCounters.TryConsumeCafeThreshold(State, out _))
                        throw new InvalidOperationException("Original pending kiss-start counter is unavailable.");
                    cafeToken = ResolveTalk("cafe", c.RequireLastArgument());
                }
                return ScenarioCommandResult.Completed(count);
            });
            Register(204, c => LovePlusStoryTalkCommands.Call(c, cafeToken));
            Register(205, _ => ScenarioCommandResult.Completed(
                LovePlusLoverCallingTalkResolver.IsNameChange(cafeToken) ? 1u : 0u));
            Register(206, c =>
            {
                var count = (uint)c.Arguments.Count;
                if (count != 0) moveToken = ResolveTalk("move", c.RequireLastArgument());
                return ScenarioCommandResult.Completed(count);
            });
            Register(207, c => LovePlusStoryTalkCommands.Call(c, moveToken));
            Register(208, _ => ScenarioCommandResult.Completed(moveToken != 0 ? 1u : 0u));
            Register(315, c =>
            {
                var argc = (uint)c.Arguments.Count;
                if (argc == 0) return ScenarioCommandResult.Completed(0);
                var girl = c.RequireLastArgument();
                var lover = Progression.LoverMode;
                walkingToken = girl >= 3 ? 0 : lover.NativeMode == 2 && lover.GirlId == girl
                    ? ResolveTalk("walking", girl)
                    : LovePlusLoverCallingTalkResolver.Fallback("walking", (int)girl);
                return ScenarioCommandResult.Completed(argc);
            });
            Register(316, c => LovePlusStoryTalkCommands.Call(c, walkingToken));
        }

        private void ResetTalk(ScenarioObjectIr script, int selector, IReadOnlyList<uint> args) =>
            cafeToken = moveToken = walkingToken = 0;
    }
}
