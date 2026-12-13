using System;

namespace LovePlus.Scenario
{
    // Original active Friend process branch of 3f55cc natives 78/79/80.
    // Raw ScenarioGameState storage remains usable by save/debug tooling;
    // script commands enforce the native owner contract at this boundary.
    internal static class LovePlusByteFlagCommands
    {
        internal static ScenarioCommandResult Set(NativeCommandContext context)
        {
            if (context.Arguments.Count >= 2)
            {
                var flag = context.RequireLastArgument();
                if (LovePlusFriendByteFlagTable.Contains(flag))
                    context.GameState.WriteU8Flag(flag, context.RequireArgument(context.Arguments.Count - 2));
            }
            return ScenarioCommandResult.Completed();
        }

        internal static ScenarioCommandResult Read(NativeCommandContext context)
        {
            if (context.Arguments.Count == 0) return ScenarioCommandResult.Completed(0);
            var flag = context.RequireLastArgument();
            return ScenarioCommandResult.Completed(LovePlusFriendByteFlagTable.Contains(flag)
                ? context.GameState.ReadU8Flag(flag) : 0);
        }

        internal static ScenarioCommandResult Add(NativeCommandContext context)
        {
            if (context.Arguments.Count >= 2)
            {
                var flag = context.RequireLastArgument();
                if (LovePlusFriendByteFlagTable.Contains(flag))
                {
                    // 25c944 adds in a 32-bit register, interprets the wrapped
                    // result as signed, then clamps to 0..255. A long sum or
                    // byte cast would disagree at native overflow boundaries.
                    var sum = unchecked((int)(context.GameState.ReadU8Flag(flag) +
                        context.RequireArgument(context.Arguments.Count - 2)));
                    context.GameState.WriteU8Flag(flag, (uint)Math.Max(0, Math.Min(255, sum)));
                }
            }
            return ScenarioCommandResult.Completed();
        }
    }
}
