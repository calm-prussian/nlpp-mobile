using System;

namespace LovePlus.Scenario
{
    public interface IScenarioCharacterItemVisibilitySink
    {
        void SetCharacterItemVisible(NativeCommandContext context, short selector, bool visible);
    }

    /// <summary>1065: current Actor+48, selector422984, attached renderer5b8a68.
    /// The command changes visibility, never equipment or inventory.</summary>
    public static class LovePlusCharacterItemVisibilityCommands
    {
        public static void Configure(NativeCommandRegistry commands, IScenarioCharacterItemVisibilitySink sink)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(1065, context =>
            {
                var count = context.Arguments.Count;
                if (count >= 2)
                    sink?.SetCharacterItemVisible(context, unchecked((short)context.RequireLastArgument()),
                        context.RequireArgument(count - 2) != 0);
                return ScenarioCommandResult.Completed((uint)count);
            }, replace: true);
        }
    }
}
