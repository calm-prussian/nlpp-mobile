using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Original415/416 byte state and1147's limited preparation flags.
    /// These commands neither create overnight UI nor reset a whole trip.</summary>
    public static class LovePlusTravelPreparationCommands
    {
        public const uint FutonDistanceFlag = 0x0400083d;

        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public bool ByteFlagsPresent = true;
            public bool BitFlagsPresent = true;
            public byte Replay;
            public LovePlusLoverModeState Lover;
            public Action Validate;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Inputs> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Inputs>();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, inputs);
        }

        private static Inputs Read(NativeCommandContext context)
        {
            if (bindings.TryGetValue(context.Runtime, out var inputs))
            {
                inputs.Validate?.Invoke();
                return inputs;
            }
            var process = context.Runtime.LoverScriptProcess ?? context.Runtime.LoverDateStageContext?.Process;
            // A Process record alone does not bind its two independent flags
            // pointers. Formal owners publish them explicitly through Bind.
            return new Inputs { ProcessPresent = process != null, Replay = process?.Replay ?? 0,
                ByteFlagsPresent = false, BitFlagsPresent = false };
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in new uint[] { 415, 416 })
            {
                var native = id;
                commands.Register(id, context =>
                {
                    var count = (uint)context.Arguments.Count;
                    if (count != 1) return ScenarioCommandResult.Completed(count);
                    var input = Read(context);
                    if (input.ProcessPresent && input.ByteFlagsPresent && input.Replay == 0)
                    {
                        var value = (uint)unchecked((byte)context.RequireLastArgument());
                        if (native == 416)
                            value = Math.Min(2u, Math.Min(255u, context.GameState.ReadU8Flag(FutonDistanceFlag) + value));
                        context.GameState.WriteU8Flag(FutonDistanceFlag, value);
                    }
                    return ScenarioCommandResult.Completed(count);
                }, replace: true);
            }
            commands.Register(1147, context =>
            {
                var count = (uint)context.Arguments.Count;
                if (count == 0) return ScenarioCommandResult.Completed(count);
                var input = Read(context);
                var lover = input.Lover;
                var kind = unchecked((byte)context.RequireLastArgument());
                if (input.ProcessPresent && input.BitFlagsPresent && lover?.HasNativeRecord == true &&
                    (lover.NativeMode == 2 || lover.NativeMode == 3) && lover.GirlId >= 0 && lover.GirlId < 3 && kind >= 1 && kind <= 3)
                    foreach (var flag in LovePlusTravelPreparationRuleData.BeforeFlags[lover.GirlId * 3 + kind - 1])
                        context.GameState.WriteBitFlag(flag, 0);
                return ScenarioCommandResult.Completed(count);
            }, replace: true);
        }
    }
}
