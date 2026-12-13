using System;

namespace LovePlus.Scenario
{
    /// <summary>Explicit standalone components. Production hosts bind the
    /// actual parameter transaction and independent flag owner instead.</summary>
    public static class LovePlusFriendStateProcessOwners
    {
        public static LovePlusFriendStateCommands.Inputs ForProgression(LovePlusProgressionState progression,
            ScenarioGameState state, byte replay = 0, bool processPresent = true, bool flagsPresent = true)
        {
            var lover = progression?.LoverMode;
            return new LovePlusFriendStateCommands.Inputs
            {
                ProcessPresent = processPresent, Replay = replay,
                RelationshipPresent = progression != null,
                RelationshipMode = lover?.HasNativeRecord == true ? lover.NativeMode : 1,
                ActiveLoverGirl = lover?.HasNativeRecord == true ? (uint?)lover.GirlId : uint.MaxValue,
                Friends = progression == null ? null : progression.Relationship,
                FlagOwnerPresent = flagsPresent, Flags = state,
                PlayerPresent = progression != null, History = state,
                ReadPlayerType = () => progression?.FriendMode.MailCallbacks.PersonalityKind
            };
        }
    }
}
