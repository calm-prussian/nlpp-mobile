using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureGiftInventoryOwners(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusProgressionState progression, LovePlusEventGalleryPlaybackContext gallery,
            LovePlusLoverModeState relationship, byte replay, int contextMode, Action validate)
        {
            //54f77c's manager owns C0(slot9) and B5(slot10). Date borrows
            //that manager, Calling borrows its Context, TripHome creates the
            //same manager. Reuse the existing view rather than a second UI.
            if (activePlayMode is DemoPlayMode.LoverDate or DemoPlayMode.CallingDate or DemoPlayMode.LoverTravel ||
                activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveDate != null ||
                gallery != null || IsScheduledLoverScene || activePlayMode is DemoPlayMode.StoryOpening or DemoPlayMode.PostActionReaction)
                ConfigureScenarioItemSprite(commands, replay);

            var mode = runtime.LoverScriptProcess?.ContextClockMode ?? runtime.LoverDateStageContext?.Process?.ContextClockMode ??
                (gallery != null ? (byte)0 : activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveDate != null
                    ? loverArchiveDate.Data.ContextClockMode : activePlayMode == DemoPlayMode.Skip ||
                        activePlayMode == DemoPlayMode.LoverDate && loverDateSession.Entry.IsSkip ||
                        relationship?.IsActive != true ? (byte)0 : (byte)1);
            var confession = gallery != null ? gallery.ProfileDate : progression?.ProfileConfessionDate;
            LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var parameters);
            var inputs = new LovePlusGiftInventoryCommands.Inputs
            {
                Replay = replay,
                Inventory = gallery?.ItemInventory ?? LovePlusLoverItemSession.BoundInventory(runtime) ?? relationship?.Inventory,
                Clock = () => runtime.ScriptInputClock,
                Relationship = parameters ?? new LovePlusRelationshipParameterCommands.Inputs
                {
                    Replay = replay, ContextMode = contextMode, Lover = relationship,
                    Friends = gallery != null ? gallery.OrdinaryRecord : progression != null ? progression.Relationship : null,
                    PlayerState = runtime.GameState, Validate = validate
                },
                ContextMode = contextMode, ContextClockMode = mode,
                ConfessionDate = () => confession,
                BirthdayRecordPresent = gallery == null,
                MapState = runtime.GameState, Validate = validate
            };
            //Ordinary replay has already captured its real dispatcher in the
            //archive callbacks. Rebind inputs without bypassing those readers.
            if (activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveEvent != null)
                LovePlusGiftInventoryCommands.Bind(runtime, inputs);
            else
                LovePlusGiftInventoryCommands.Configure(commands, runtime, inputs);
        }
    }
}
