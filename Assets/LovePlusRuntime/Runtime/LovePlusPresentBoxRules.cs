using System;

namespace LovePlus.Scenario
{
    public interface IScenarioCapturedPresentBoxFashionSink
    {
        void InitializePresentBox(bool option, uint girlAxis, byte scriptDay);
    }

    public static class LovePlusPresentBoxRules
    {
        // Native48 reads Process+55, then41ef94 chooses the original item0/1/2.
        public static uint Selector(bool option, byte scriptDay) =>
            (option ? 2u : 1u) - (uint)(scriptDay & 1);

        public static bool IsBoxSelector(uint selector) => selector <= 2;

        internal static ScenarioCommandResult Execute(NativeCommandContext context, IScenarioFashionSink fashion)
        {
            var count = context.Arguments.Count;
            var result = ScenarioCommandResult.Completed((uint)count);
            if (count < 2 || fashion == null) return result;
            var runtime = context.Runtime;
            var bound = LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var inputs);
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (bound && !inputs.ProcessPresent || process == null) return result;

            var option = context.RequireArgument(count - 2) != 0;
            var girl = context.RequireLastArgument();
            if (context.Operation.function_id == 49)
            {
                fashion.SetPresentBoxVisible(option, girl);
                return result;
            }
            if (girl >= LovePlusCharacterAxes.CharacterCount) return result;
            if (fashion is IScenarioCapturedPresentBoxFashionSink captured)
            {
                var clock = runtime.ScriptInputClock ?? throw new InvalidOperationException(
                    "Present-box Fashion requires the admitted ScriptProcess clock.");
                captured.InitializePresentBox(option, girl, checked((byte)clock.Day));
            }
            else fashion.InitializePresentBox(option, girl);
            return result;
        }
    }
}
