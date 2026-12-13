using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusTitlePresentationController
    {
        public void ShowMenu(DateTime now, int backgroundVariant)
        {
            var continuingVisit = Phase != LovePlusTitlePhase.Hidden && titleRoot.activeSelf;
            if (!continuingVisit) Show(now, false, true, backgroundVariant);
            prepareStoryContent?.Invoke();
            cancelPendingAppearance?.Invoke();
            girlPlayback?.Cancel();
            titleGirlRoot?.SetActive(false);
            titleGirlComposite?.ReleaseCharacter();
            flow.ResumeMenu();
            StoryContentActive = false;
            touchExitRequested = true;
            hasPendingDispatch = false;
            menuSuspended = false;
            entranceHoldRemaining = 0f;
            SetTitleLogoVisible(false);
            touchGroup.gameObject.SetActive(false);
            touchSurfaceGroup.interactable = touchSurfaceGroup.blocksRaycasts = false;
            if (UsesOriginalUiTransitions)
            {
                originalHorizontalEntered = originalVerticalEntered = true;
                if (!continuingVisit)
                    verticalLinePlayer.Play(originalUiPack.common_background.vertical_line.Act(3), true);
                StartOriginalMenuEntrance();
                ApplyOriginalUiGroups();
            }
            else
            {
                introGroup.alpha = 1f;
                menuGroup.gameObject.SetActive(true);
                menuGroup.alpha = 1f;
                menuGroup.interactable = menuGroup.blocksRaycasts = true;
                RefreshSelection();
            }
        }

        public void ShowStoryContent()
        {
            if (Phase == LovePlusTitlePhase.Hidden || titleRoot == null || !titleRoot.activeSelf)
                throw new InvalidOperationException("Story content requires its live Title host.");
            var continuingContent = StoryContentActive;
            cancelPendingAppearance?.Invoke();
            girlPlayback?.Cancel();
            titleGirlRoot?.SetActive(false);
            titleGirlComposite?.ReleaseCharacter();
            flow.ResumeMenu();
            StoryContentActive = true;
            hasPendingDispatch = false;
            originalPendingSelection = -1;
            menuSuspended = true;
            touchExitRequested = true;
            touchGroup.gameObject.SetActive(false);
            touchSurfaceGroup.interactable = touchSurfaceGroup.blocksRaycasts = false;
            menuGroup.gameObject.SetActive(false);
            menuGroup.interactable = menuGroup.blocksRaycasts = false;
            introGroup.alpha = 0f;
            SetTitleLogoVisible(false);
            if (UsesOriginalUiTransitions)
            {
                originalUiPhase = OriginalUiPhase.Content;
                // Returning from profile/overwrite keeps the existing line
                // clock. Direct FileSelect entry from another screen has no
                // visible menu strip to retire, so hold its native closed pose.
                if (!continuingContent && (portraitVerticalOpening || !PortraitVerticalLinePlayer.Finished))
                {
                    portraitVerticalOpening = portraitVerticalCloseRequested = false;
                    PortraitVerticalLinePlayer.Prepare(PortraitVerticalLine.Act(1));
                    PortraitVerticalLinePlayer.Sample(PortraitVerticalLine.Act(1).sections.pai1.frame_size-1);
                }
            }
        }

        private bool contentWhiteStripClosing;
        public bool ContentWhiteStripFinished => !UsesOriginalUiTransitions ||
            (!portraitVerticalOpening && (!contentWhiteStripClosing || PortraitVerticalLinePlayer.Finished));

        public void AnimateContentWhiteStrip(bool opening)
        {
            if (!UsesOriginalUiTransitions) return;
            if (originalUiPhase != OriginalUiPhase.Content)
                throw new InvalidOperationException("Content strip animation requires the live Title content host.");
            portraitVerticalCloseRequested = false;
            portraitVerticalOpening = opening;
            contentWhiteStripClosing = !opening;
            PortraitVerticalLinePlayer.Play(PortraitVerticalLine.Act(opening ? 2 : 1), true);
        }
    }
}
