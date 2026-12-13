using System;

namespace LovePlus.Scenario
{
    public interface IScenarioMiniDreamScreenSink
    {
        bool BeginMiniDream(ScenarioRuntime process);
        void EndMiniDream(ScenarioRuntime process);
    }

    /// <summary>Short-dream dispatch 3f18e8 -> 40ecc4 -> 3ea7d4.
    /// This Process callback does not use the room minigame task.</summary>
    public static class LovePlusMiniDreamCommands
    {
        private static readonly string[] GirlCodes = { "tkn", "kby", "ang" };

        internal static ScenarioCommandResult Call(NativeCommandContext context)
        {
            var arity = (uint)context.Arguments.Count;
            var girl = arity == 0 ? 0 : context.RequireLastArgument();
            if (girl >= GirlCodes.Length || LovePlusScriptProcessCommands.GetProcess(context.Runtime) == null)
                return ScenarioCommandResult.Completed(arity);

            var token = Select(LovePlusFriendConditionDatabase.LoadFromResources(), context.GameState, girl);
            return token != 0 && context.Runtime.HasScriptCallback
                ? ScenarioCommandResult.CallingScript(token, arity)
                : ScenarioCommandResult.Completed(arity);
        }

        public static ulong Select(LovePlusFriendConditionDatabase database, ScenarioGameState state, uint girl)
        {
            if (girl >= GirlCodes.Length) return 0;
            var code = GirlCodes[girl];
            // The six original descriptors at 8d409c/8d46b4/8d4ccc
            // each contain 50 unconditional STAT rows, in this order.
            var queries = new[]
            {
                "condition_058" + code + "_simple_dream",
                "condition_073" + code + "_simple_dream_append_00",
                "condition_073" + code + "_simple_dream_append_01",
                "condition_106" + code + "_mini_dream_event_00",
                "condition_106" + code + "_mini_dream_event_01",
                "condition_106" + code + "_mini_dream_event_02",
            };
            var candidates = LovePlusFriendConditionSelection.Collect(database, queries, predicate =>
                predicate.Selector == 0 ? true :
                    throw new NotSupportedException("The original miniDream STAT query contains a new predicate."),
                state.ReadBitFlag);
            return LovePlusFriendConditionSelection.Pick(candidates, state)?.Result.Token ?? 0;
        }
    }
}
