using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private ScenarioRuntime friendStateRuntime;
        private void RetireFriendStateCommands()
        {
            LovePlusFriendStateCommands.Retire(friendStateRuntime);
            LovePlusPlayerRhythmCommands.Retire(friendStateRuntime);
            friendStateRuntime = null;
        }

        private void ConfigureFriendStateOwners(ScenarioRuntime runtime, LovePlusProgressionState progression,
            LovePlusEventGalleryPlaybackContext gallery, LovePlusPlayerProfile profile, byte replay, Action validate)
        {
            if (!LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var parameters) ||
                !LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var flags))
                throw new InvalidOperationException("Friend commands need this Process's actual relationship and Bit roots.");
            var lover = parameters.Lover;
            var journal = parameters.FriendStateWrites;
            // The developer replay already owns an active event. Its private
            // relationship copy does not persist the active script or cursor.
            var preview = progression != null && activePlayMode is (DemoPlayMode.SceneReplay or DemoPlayMode.ScriptBankReplay)
                ? progression.CreateDiagnosticCopy() : null;
            var friendLover = preview?.LoverMode ?? lover;
            RetireFriendStateCommands();
            friendStateRuntime = runtime;
            LovePlusFriendStateCommands.Bind(runtime, new LovePlusFriendStateCommands.Inputs
            {
                ProcessPresent = parameters.ProcessPresent, Replay = replay,
                RelationshipPresent = parameters.RelationshipPresent,
                //The ordinary Friend reset269004 enters mode1. A retained
                //Lover record carries its actual2/3, independent of e4.
                RelationshipMode = friendLover?.HasNativeRecord == true ? friendLover.NativeMode : 1,
                ActiveLoverGirl = friendLover?.HasNativeRecord == true ? (uint?)friendLover.GirlId : uint.MaxValue,
                Friends = preview == null ? parameters.Friends : preview.Relationship,
                FlagOwnerPresent = flags.BitOwnerPresent, Flags = flags.BitState,
                PlayerPresent = parameters.PlayerPresent, History = parameters.PlayerState,
                ReadPlayerType = () => (preview?.FriendMode.MailCallbacks ?? parameters.PlayerAxes)?.PersonalityKind,
                RecordWrite = journal == null ? null : journal.RecordWrite,
                Validate = () => { validate(); parameters.Validate?.Invoke(); flags.Validate?.Invoke(); journal?.ValidateOwner(); }
            });
            var actualProfile = activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveDate != null
                ? loverArchiveDate.Data.ArchivedContext.ReplayProfile
                : activePlayMode == DemoPlayMode.LoverDate ? loverDateSession.Profile
                : IsDeferredScene ? loverDeferred.Profile : profile;
            LovePlusPlayerRhythmCommands.Bind(runtime, new LovePlusPlayerRhythmCommands.Inputs
            {
                ProcessPresent = true, ProfilePresent = actualProfile != null, Profile = actualProfile,
                BaseDate = () => gallery != null ? gallery.ProfileDate : progression?.ProfileNativeDate,
                Clock = () => runtime.ScriptInputClock, Validate = validate
            });
        }
    }
}
