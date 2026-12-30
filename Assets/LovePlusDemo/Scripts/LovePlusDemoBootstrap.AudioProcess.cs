using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureAudioProcessOwners(ScenarioRuntime runtime, LovePlusLoverModeState relationship,
            int contextMode, Action validateOwner, bool useGlobalMap = false)
        {
            if (runtime == null || audioPresentation?.Document == null)
                throw new InvalidOperationException("Script audio requires its verified document and VM.");
            var document = audioPresentation.Document;
            var map = new LovePlusDownloadedSpotEventState(runtime.GameState);
            LovePlusAudioProcessCommands.Bind(runtime, new LovePlusAudioProcessCommands.Inputs
            {
                Document = document,
                Relationship = relationship,
                ContextMode = () => contextMode,
                Clock = () => runtime.ScriptInputClock,
                //16c008 initializes App+ac before Title.16c890 replaces it
                //across game modes; Home/Travel retirement does not remove it.
                ScheduleTodayPresent = true,
                //The new root builds its own Today snapshot before entering
                //the VM. Only3645f0's two ambience branches sample real RTC.
                ScheduleClock = () => runtime.RealTimeClock(),
                ScheduleContext = spot =>
                {
                    var root = document.spot_bgm.RootForSpot(spot);
                    if (useGlobalMap) return ReadAudioGlobalMapContext(root);
                    if (!map.TryReadAudioScheduleContext(root, out var context))
                        throw new NotSupportedException("Location audio requires the complete observed Map environment source.");
                    return context;
                },
                Validate = validateOwner
            });
        }

        private int ScriptAudioContextMode()
        {
            //Context+98 is independent of Context+99 and replay+298. Gallery
            //explicitly chooses Friend1 versus Lover0; Home/Date/Travel copy0.
            if (eventGalleryReplay)
                return (eventGalleryContext ?? throw new InvalidOperationException("Gallery audio context is unavailable.")).IsFriendMode ? 1 : 0;
            if (activePlayMode is DemoPlayMode.LoverShop or DemoPlayMode.LoverDate or DemoPlayMode.CallingDate or DemoPlayMode.DokodemoDate or DemoPlayMode.LoverTravel or
                DemoPlayMode.LoverTelephone or DemoPlayMode.LoverQuiz or DemoPlayMode.LplusHome or
                DemoPlayMode.LoverDeferredEvent or DemoPlayMode.LoverArchiveReplay or DemoPlayMode.Skip)
                return 0;
            //Unassociated standalone preview retains3e914c's Context98=0.
            if (activePlayMode is DemoPlayMode.ScriptBankReplay or DemoPlayMode.SceneReplay) return 0;
            if (activePlayMode == DemoPlayMode.ScheduledEvent)
                return storyModeSession != null && (storyModeSession.IsExecutingLoverAction ||
                    storyModeSession.IsExecutingLoverHomeInterrupt || storyModeSession.IsExecutingLoverHomeSecondary ||
                    storyModeSession.IsExecutingLoverSleepEvent) ? 0 : 1;
            //These launches use Friend4b291c, including a retained mode3 partner
            //in the Friend bank. Relationship activity is not a mode producer.
            if (activePlayMode is DemoPlayMode.Story or DemoPlayMode.StoryOpening or DemoPlayMode.PostActionReaction or
                DemoPlayMode.FriendTelephone or DemoPlayMode.DailyActivity) return 1;
            throw new NotSupportedException("This script launch has no observed Context+98 audio mode.");
        }
    }
}
