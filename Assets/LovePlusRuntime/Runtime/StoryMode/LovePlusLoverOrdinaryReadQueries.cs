using System;

namespace LovePlus.Scenario
{
    //Scoped to DiaryApply's actual active normal-bank private relationship and
    //Player/flag environment; not a global missing-owner fallback.
    internal static class LovePlusLoverOrdinaryReadQueries
    {
        internal static void Configure(NativeCommandRegistry commands, ScenarioGameState state,
            LovePlusProgressionState progression)
        {
            if (commands == null || state == null || progression == null)
                throw new ArgumentNullException();
            var lover = progression.LoverMode;
            if (lover?.IsActive != true || lover.GirlId < 0 || lover.GirlId >= 3 ||
                progression.FriendMode?.MailCallbacks == null)
                throw new InvalidOperationException("Ordinary read queries require the actual applied normal-bank owners.");
            commands.Register(493, c => LovePlusLoverAppearanceRequests.ReadFashionType(c, lover), replace: true);
            commands.Register(781, c =>
            {
                var kind = progression.FriendMode.MailCallbacks.PersonalityKind;
                if (!kind.HasValue) throw new NotSupportedException("The recorded PlayerType kind is unavailable.");
                return ScenarioCommandResult.Completed(unchecked((uint)kind.Value));
            }, replace: true);
            commands.Register(105, c => ScenarioCommandResult.Completed(
                c.Runtime.CallingNameVoice?.ReadKind() ?? LovePlusScriptCallingNameVoice.ReadPlayerKind(c.GameState)), replace: true);
            commands.Register(294, c => LovePlusFriendStateCommands.TryExecuteBound(c, out var result)
                ? result
                : LovePlusFriendStateCommands.Execute(c,
                    LovePlusFriendStateProcessOwners.ForProgression(progression, state, 1)), replace: true);
            LovePlusLoverRelationshipAbilityQueries.ConfigureDefault(commands);
        }
    }
}
