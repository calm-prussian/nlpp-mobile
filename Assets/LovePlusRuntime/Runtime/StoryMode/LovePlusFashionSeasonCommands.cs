using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Retail489's saved Halloween choice and1178's Process month.
    /// Neither command acquires clothes or opens a presentation.</summary>
    public static class LovePlusFashionSeasonCommands
    {
        public const uint HalloweenChoiceFlag = 0x040001ec;

        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public bool ByteFlagsPresent = true;
            public Func<sbyte?> Month;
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
            if (bindings.TryGetValue(context.Runtime, out var input))
            {
                input.Validate?.Invoke();
                return input;
            }
            var runtime = context.Runtime;
            return new Inputs
            {
                ProcessPresent = runtime.LoverScriptProcess != null || runtime.LoverDateStageContext != null,
                ByteFlagsPresent = false,
                Month = () => runtime.ScriptInputClock.HasValue ? (sbyte?)runtime.ScriptInputClock.Value.Month : null
            };
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(489, context =>
            {
                var arity = (uint)context.Arguments.Count;
                if (arity == 0) return ScenarioCommandResult.Completed(arity);
                var input = Read(context);
                if (!input.ProcessPresent || !input.ByteFlagsPresent) return ScenarioCommandResult.Completed(arity);
                var choice = context.GameState.ReadU8Flag(HalloweenChoiceFlag);
                var girl = context.RequireLastArgument();
                return ScenarioCommandResult.Completed(choice < 3 && girl < 3
                    ? LovePlusFashionSeasonRuleData.Halloween[choice * 3 + girl] : arity);
            }, replace: true);
            commands.Register(1178, context =>
            {
                var input = Read(context);
                if (!input.ProcessPresent) return ScenarioCommandResult.Completed(0);
                var month = input.Month?.Invoke() ??
                    throw new NotSupportedException("Coat season needs the current ScriptProcess month.");
                //ldrsb followed by unsigned BLS: raw zero is true; negative
                //bytes are false. Keep those ABI edges independent of DateTime.
                return ScenarioCommandResult.Completed(unchecked((uint)month) <= 2 || month == 12 ? 1u : 0u);
            }, replace: true);
        }
    }
}
