using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Native820: ScriptProcess guards,35ed94 background mapping,
    /// then the shared location experience owner364a8c.</summary>
    public static class LovePlusLoverDateSpotLevel
    {
        public static uint Read(ScenarioGameState game, IReadOnlyList<uint> arguments,
            bool scriptPresent, bool scenePresent, bool sharedOwnerPresent, byte scriptReplay)
        {
            if (arguments == null) throw new ArgumentNullException(nameof(arguments));
            if (arguments.Count == 0 || !scriptPresent || !scenePresent ||
                !sharedOwnerPresent || scriptReplay == 1) return 1;
            if (game == null) throw new ArgumentNullException(nameof(game));
            var spot = LovePlusMapBackgroundRules.MainMap(arguments[arguments.Count - 1]);
            return unchecked((uint)LovePlusFriendSpotHistory.ReadLevel(game, spot));
        }

        public static void Configure(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(820, command =>
            {
                if (command.Arguments.Count == 0) return ScenarioCommandResult.Completed(1);
                var process = LovePlusScriptProcessCommands.GetProcess(command.Runtime);
                if (process == null || process.Replay == 1 ||
                    !LovePlusGirlsRoomQueryCommands.TryReadMapForCommand(command, out var map))
                    return ScenarioCommandResult.Completed(1);
                return ScenarioCommandResult.Completed(Read(map, command.Arguments, true, true, true, process.Replay));
            }, replace: true);
        }
    }
}
