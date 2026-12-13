using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusRelationshipParameterTransaction relationshipParameterWork;
        private ScenarioRuntime relationshipParameterRuntime;
        private object relationshipParameterOwner;

        //Runs after the real scene adapters, before live archive capture. The
        //ordinary replay has already wrapped these bodies with its real reader.
        private LovePlusLoverModeState ConfigureRelationshipParameterOwners(NativeCommandRegistry commands,
            ScenarioRuntime runtime, LovePlusProgressionState progression, LovePlusEventGalleryPlaybackContext gallery,
            LovePlusLoverModeState relationship, byte replay, int contextMode, Action validateOwner)
        {
            LovePlusRelationshipParameterCommands.TryGetConfigurationInputs(runtime, out var inputs);
            var partialOwner = CurrentRelationshipParameterOwner();
            if (partialOwner != null)
            {
                //These activities clone only State/Lover in their existing
                //contract. Give their remaining Friend/Player fields the same
                //commit/cancel boundary, rather than writing the live Player.
                var source = loverInvitationTransaction?.ParameterProgression ??
                    loverCancellationTransaction?.ParameterProgression ?? progression;
                if (source == null) throw new InvalidOperationException("Parameter activity has no actual source Player.");
                if (!ReferenceEquals(relationshipParameterRuntime, runtime) || !ReferenceEquals(relationshipParameterOwner, partialOwner))
                {
                    relationshipParameterWork = new LovePlusRelationshipParameterTransaction(source, relationship,
                        loverInvitationTransaction?.ParameterPlayerAxes ?? inputs?.PlayerAxes);
                    relationshipParameterRuntime = runtime;
                    relationshipParameterOwner = partialOwner;
                }
                var work = relationshipParameterWork;
                inputs = work.CreateInputs(runtime.GameState, replay, contextMode, () =>
                {
                    validateOwner();
                    if (!ReferenceEquals(relationshipParameterRuntime, runtime) ||
                        !ReferenceEquals(relationshipParameterOwner, partialOwner) || !ReferenceEquals(relationshipParameterWork, work) ||
                        !ReferenceEquals(CurrentRelationshipParameterOwner(), partialOwner))
                        throw new InvalidOperationException("The parameter activity has retired.");
                });
            }
            else if (inputs == null)
            {
                inputs = new LovePlusRelationshipParameterCommands.Inputs
                {
                    Replay = replay, ContextMode = contextMode, Lover = relationship,
                    Friends = gallery != null ? gallery.OrdinaryRecord : progression != null ? progression.Relationship : null,
                    PlayerState = runtime.GameState,
                    PlayerAxes = gallery == null ? progression?.FriendMode.MailCallbacks : null,
                    //Gallery's private Player is actual, while its nonzero
                    //replay prevents writes to an unrequested axis owner.
                    DatePresent = false
                };
            }
            var previousValidation = inputs.Validate;
            inputs.Validate = () => { previousValidation?.Invoke(); validateOwner(); };
            inputs.Replay = replay;
            inputs.ContextMode = contextMode;
            //Only fill the explicit scene Player's ability root. Existing Date,
            //telephone and replay relationships/callback owners stay private.
            inputs.PlayerState ??= runtime.GameState;
            if (partialOwner == null && gallery == null && progression != null)
            {
                //Scheduled interaction adapters own Relationship but do not
                //receive the enclosing Player's two personality axes.
                inputs.Friends ??= progression.Relationship;
                inputs.PlayerAxes ??= progression.FriendMode.MailCallbacks;
            }
            if (activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveEvent != null)
                LovePlusRelationshipParameterCommands.Bind(runtime, inputs);
            else
                LovePlusRelationshipParameterCommands.Configure(commands, runtime, inputs);
            return inputs.Lover;
        }

        private object CurrentRelationshipParameterOwner() => activePlayMode == DemoPlayMode.LoverQuiz ? (object)loverQuizTransaction :
            activePlayMode == DemoPlayMode.LoverTelephone ? (object)loverIncomingTelephoneTransaction ??
                (object)loverTelephoneTransaction ?? (object)loverInvitationTransaction ?? loverCancellationTransaction : null;

        private void ValidateRelationshipParameterCommit(ScenarioRuntime runtime, object owner)
        {
            if (relationshipParameterWork == null || !ReferenceEquals(relationshipParameterRuntime, runtime) ||
                !ReferenceEquals(relationshipParameterOwner, owner))
                throw new InvalidOperationException("The completed activity has no matching parameter transaction.");
            relationshipParameterWork.ValidateCommit();
        }

        private void CommitRelationshipParameters(ScenarioRuntime runtime, object owner)
        {
            if (!ReferenceEquals(relationshipParameterRuntime, runtime) || !ReferenceEquals(relationshipParameterOwner, owner))
                throw new InvalidOperationException("Parameter publication belongs to another activity.");
            relationshipParameterWork.Commit();
            RetireRelationshipParameterWork();
        }

        private void RetireRelationshipParameterWork()
        {
            relationshipParameterWork = null;
            relationshipParameterRuntime = null;
            relationshipParameterOwner = null;
        }
    }
}
