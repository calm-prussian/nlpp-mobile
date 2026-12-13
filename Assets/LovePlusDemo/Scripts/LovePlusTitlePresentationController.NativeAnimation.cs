using System;
using LovePlus.Scenario;
using LovePlus.UiAnimation;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusTitlePresentationController
    {
        private enum OriginalUiPhase { Hidden, Intro, Touch, LeavingTouch, EnteringMenu, Menu, Confirming, LeavingMenu, Content }
        private OriginalUiPhase originalUiPhase;
        private LovePlusTitlePresentationPack originalUiPack;
        private LovePlusBclanPanePlayer[] originalMenuPlayers = Array.Empty<LovePlusBclanPanePlayer>();
        private LovePlusBclanPanePlayer originalMenuHeading;
        private readonly int[] originalMenuActs = { -1, -1, -1, -1, -1, -1 };
        private bool originalHorizontalEntered;
        private bool originalVerticalEntered;
        private bool portraitVerticalOpening;
        private bool portraitVerticalCloseRequested;
        private float originalTouchReveal;
        private CanvasGroup originalTouchCaptionOpacity;
        private bool originalTouchPressed;
        private float originalControlTicks;
        // 2eee30 initializes control+2c=12. 2be2d0/6c33a8 sample the
        // complete 21-frame menu acts over this independent control duration.
        private const float OriginalControlDurationTicks = 12f;
        private int originalPendingSelection = -1;
        private int originalPressedMenuSelection = -1;
        private int originalMenuPointerId;

        // The original Hline component is rotated -90 degrees in the merged
        // portrait presentation. It is the upright strip on the phone; Vline
        // is the horizontal Logo band and must stay open during Touch exit.
        private LovePlusBclanPanePlayer PortraitVerticalLinePlayer => horizontalLinePlayer;
        private LovePlusTitleStateAComponent PortraitVerticalLine => originalUiPack.common_background.horizontal_line;

        public bool UsesOriginalUiTransitions =>
            originalUiPack?.state_a?.logo?.Act(2) != null &&
            originalUiPack.common_background?.horizontal_line?.Act(0) != null &&
            originalUiPack.common_background.horizontal_line.Act(1) != null &&
            originalUiPack.common_background.horizontal_line.Act(2) != null &&
            originalUiPack.common_background.vertical_line?.Act(3) != null &&
            originalUiPack.menu?.button?.Act(6) != null &&
            originalUiPack.menu.heading?.Act(2) != null &&
            originalMenuHeading != null && originalMenuPlayers.Length == 6;

        public bool OriginalMenuReady => originalUiPhase == OriginalUiPhase.Menu && !menuSuspended;
        public string OriginalUiState => originalUiPhase.ToString();

        public void RegisterOriginalUiActs(LovePlusTitlePresentationPack pack,
            LovePlusBclanPanePlayer[] buttonPlayers, LovePlusBclanPanePlayer heading)
        {
            originalUiPack = pack;
            originalMenuPlayers = buttonPlayers ?? Array.Empty<LovePlusBclanPanePlayer>();
            originalMenuHeading = heading;
        }

        private void ResetOriginalUiAnimation()
        {
            originalUiPhase = OriginalUiPhase.Intro;
            originalPendingSelection = -1;
            originalPressedMenuSelection = -1;
            originalHorizontalEntered = originalVerticalEntered = false;
            portraitVerticalOpening = false;
            contentWhiteStripClosing = false;
            portraitVerticalCloseRequested = false;
            originalControlTicks = 0f;
            originalTouchReveal = 0f;
            originalTouchPressed = false;
            if (touchPlayer != null) touchPlayer.PlaybackSpeed = 1f;
            Array.Fill(originalMenuActs, -1);
            if (!UsesOriginalUiTransitions) return;
            originalMenuHeading.Prepare(originalUiPack.menu.heading.Act(0));
            for (var index = 0; index < originalMenuPlayers.Length; index++)
                originalMenuPlayers[index].Prepare(originalUiPack.menu.button.Act(0));
        }

        public void OnTouchPressed()
        {
            if (!UsesOriginalUiTransitions || originalUiPhase != OriginalUiPhase.Touch || touchExitRequested) return;
            if (originalTouchPressed) return;
            originalTouchPressed = true;
            playSoundEffect?.Invoke(0x01000318u);
            touchPlayer.PlaybackSpeed = 1f;
            touchPlayer.Play(originalUiPack.state_a.touch.Act(2), true);
        }

        public void OnTouchReleased(bool inside)
        {
            if (!UsesOriginalUiTransitions || originalUiPhase != OriginalUiPhase.Touch || touchExitRequested) return;
            if (!inside) { StartOriginalTouchIdle(); return; }
            originalTouchPressed = true;
            touchPlayer.PlaybackSpeed = 1f;
            touchPlayer.Play(originalUiPack.state_a.touch.Act(3), true);
        }

        private void StartOriginalTouchIdle()
        {
            originalTouchPressed = false;
            // Live phone captions need a visibly slow show/hide cycle. Keep
            // the retail 70-frame curve, but run idle at one third speed; press and
            // accepted release continue at their original speed.
            touchPlayer.PlaybackSpeed = originalTouchCaptionOpacity != null ? 1f / 3f : 1f;
            touchAnimationStarted = touchPlayer.Play(originalUiPack.state_a.touch.Act(1), true);
        }

        public void OnMenuPressed(int selection, int pointerId)
        {
            if (!UsesOriginalUiTransitions || !OriginalMenuReady || selection < 0 || selection >= 6 ||
                originalPressedMenuSelection >= 0) return;
            originalPressedMenuSelection = selection;
            originalMenuPointerId = pointerId;
            flow.FocusSelection(selection);
            RefreshOriginalMenuSelection();
        }

        public void OnMenuReleased(int selection, int pointerId)
        {
            if (selection != originalPressedMenuSelection || pointerId != originalMenuPointerId) return;
            ClearOriginalMenuPress();
        }

        private void ClearOriginalMenuPress()
        {
            originalPressedMenuSelection = -1;
            if (OriginalMenuReady) RefreshOriginalMenuSelection();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ClearOriginalMenuPress();
        }

        private void OnDisable() => ClearOriginalMenuPress();

        private void BeginOriginalTouchExit()
        {
            touchExitRequested = true;
            originalUiPhase = OriginalUiPhase.LeavingTouch;
            originalControlTicks = 0f;
            originalTouchPressed = false;
            touchPlayer.PlaybackSpeed = 1f;
            // The original release resource is looped; once the result has
            // been accepted its control retires. Hold the transparent end
            // while the merged TitleGirl finishes, instead of flashing again.
            touchPlayer.Play(originalUiPack.state_a.touch.Act(3), true, playOnce: true);
            logoPlayer.Prepare(originalUiPack.state_a.logo.Act(2));
            PortraitVerticalLinePlayer.Play(PortraitVerticalLine.Act(1), true);
            if (girlPlayback?.Active == true && !girlPlayback.Finished)
            {
                girlPlayback.Begin();
                girlPlayback.RequestExit();
            }
            ApplyOriginalUiGroups();
        }

        private void BeginOriginalMenuSelection(int selection)
        {
            if (!OriginalMenuReady || selection < 0 || selection >= 6) return;
            if (selection == 1) prepareStoryContent?.Invoke();
            flow.FocusSelection(selection);
            originalPressedMenuSelection = -1;
            RefreshOriginalMenuSelection();
            originalPendingSelection = selection;
            originalUiPhase = OriginalUiPhase.Confirming;
            PlayMenuConfirmation(selection);
            // 2be51c: confirmation Act04, then the control callback releases
            // the selected result. Input stays locked until that act completes.
            PlayOriginalMenuButton(selection, 4);
            ApplyOriginalUiGroups();
        }

        private void SetOriginalMenuSuspended(bool suspended)
        {
            menuSuspended = suspended;
            originalPressedMenuSelection = -1;
            originalPendingSelection = -1;
            if (!suspended)
                StartOriginalMenuEntrance();
            else
                originalUiPhase = OriginalUiPhase.Menu;
            ApplyOriginalUiGroups();
        }

        private void StartOriginalMenuEntrance()
        {
            originalUiPhase = OriginalUiPhase.EnteringMenu;
            originalPressedMenuSelection = -1;
            originalControlTicks = 0f;
            portraitVerticalOpening = true;
            contentWhiteStripClosing = false;
            portraitVerticalCloseRequested = false;
            originalMenuHeading.Prepare(originalUiPack.menu.heading.Act(2));
            for (var index = 0; index < 6; index++) PlayOriginalMenuButton(index, 6);
            PortraitVerticalLinePlayer.Play(PortraitVerticalLine.Act(2), true);
        }

        private void PlayOriginalMenuButton(int index, int act)
        {
            if (originalMenuActs[index] == act && act != 4 && act != 5 && act != 6) return;
            originalMenuActs[index] = act;
            if (act == 5 || act == 6)
                originalMenuPlayers[index].Prepare(originalUiPack.menu.button.Act(act));
            else
                originalMenuPlayers[index].Play(originalUiPack.menu.button.Act(act), true);
        }

        private void RefreshOriginalMenuSelection()
        {
            if (originalUiPhase != OriginalUiPhase.Menu) return;
            for (var index = 0; index < 6; index++)
                PlayOriginalMenuButton(index, index == originalPressedMenuSelection ? 2 : 1);
        }

        private void SampleOriginalControl(LovePlusBclanPanePlayer player, LovePlusTitleStateAComponent asset, int act)
        {
            var frames = asset.Act(act).sections.pai1.frame_size;
            player.Sample(Mathf.Floor(Mathf.Max(0, frames - 1) *
                Mathf.Clamp01(originalControlTicks / OriginalControlDurationTicks)));
        }

        private void AdvanceOriginalMenuControl(float delta, int buttonAct, int headingAct)
        {
            originalControlTicks = Mathf.Min(OriginalControlDurationTicks, originalControlTicks + delta * 60f);
            SampleOriginalControl(originalMenuHeading, originalUiPack.menu.heading, headingAct);
            foreach (var player in originalMenuPlayers)
                SampleOriginalControl(player, originalUiPack.menu.button, buttonAct);
        }

        private void AdvanceOriginalUiAnimation(float delta)
        {
            horizontalLinePlayer?.Advance(delta);
            verticalLinePlayer?.Advance(delta);
            highlightMarkPlayer?.Advance(delta);
            if (logoAnimationStarted && originalUiPhase != OriginalUiPhase.LeavingTouch)
                logoPlayer?.Advance(delta);
            copyrightPlayer?.Advance(delta);
            if (touchAnimationStarted || originalUiPhase == OriginalUiPhase.LeavingTouch)
                touchPlayer?.Advance(delta);
            originalMenuHeading.Advance(delta);
            foreach (var player in originalMenuPlayers) player.Advance(delta);
            if (portraitVerticalOpening && PortraitVerticalLinePlayer.Finished)
            {
                portraitVerticalOpening = false;
                PortraitVerticalLinePlayer.Play(PortraitVerticalLine.Act(0), true);
                if (portraitVerticalCloseRequested)
                {
                    portraitVerticalCloseRequested = false;
                    PortraitVerticalLinePlayer.Play(PortraitVerticalLine.Act(1), true);
                }
            }

            switch (originalUiPhase)
            {
                case OriginalUiPhase.Intro:
                    if (!originalHorizontalEntered && horizontalLinePlayer.Finished)
                    {
                        originalHorizontalEntered = true;
                        horizontalLinePlayer.Play(originalUiPack.common_background.horizontal_line.Act(0), true);
                    }
                    if (!originalVerticalEntered && verticalLinePlayer.Finished)
                    {
                        originalVerticalEntered = true;
                        verticalLinePlayer.Play(originalUiPack.common_background.vertical_line.Act(3), true);
                    }
                    if (!logoAnimationStarted && originalHorizontalEntered && originalVerticalEntered)
                        logoAnimationStarted = logoPlayer.Play(logoIntroAct, true);
                    if (logoAnimationStarted && logoPlayer.Finished && flow.Phase == LovePlusTitlePhase.TouchStart)
                    {
                        originalUiPhase = OriginalUiPhase.Touch;
                        StartOriginalTouchIdle();
                        originalTouchReveal = 0f;
                    }
                    break;
                case OriginalUiPhase.Touch:
                    // 2bdcb0 fades the touch node over the original control's
                    // 12 ticks; its 70-frame loop retains an independent clock.
                    originalTouchReveal = Mathf.Min(1f, originalTouchReveal + delta * 60f / 12f);
                    break;
                case OriginalUiPhase.LeavingTouch:
                    originalControlTicks = Mathf.Min(OriginalControlDurationTicks, originalControlTicks + delta * 60f);
                    SampleOriginalControl(logoPlayer, originalUiPack.state_a.logo, 2);
                    if (originalControlTicks >= OriginalControlDurationTicks && PortraitVerticalLinePlayer.Finished &&
                        (girlPlayback?.Active != true || girlPlayback.Finished))
                    {
                        if (!flow.OpenMenu()) break;
                        girlPlayback?.Cancel();
                        titleGirlRoot?.SetActive(false);
                        titleGirlComposite?.ReleaseCharacter();
                        StartOriginalMenuEntrance();
                    }
                    break;
                case OriginalUiPhase.EnteringMenu:
                    AdvanceOriginalMenuControl(delta, 6, 2);
                    if (originalControlTicks >= OriginalControlDurationTicks)
                    {
                        originalUiPhase = OriginalUiPhase.Menu;
                        originalMenuHeading.Play(originalUiPack.menu.heading.Act(0), true);
                        RefreshOriginalMenuSelection();
                    }
                    break;
                case OriginalUiPhase.Confirming:
                    if (originalPendingSelection < 0 || !originalMenuPlayers[originalPendingSelection].Finished) break;
                    var selection = originalPendingSelection;
                    originalPendingSelection = -1;
                    if (tryHandleMenuOverlay?.Invoke(selection) == true)
                    {
                        originalUiPhase = OriginalUiPhase.Menu;
                        break;
                    }
                    pendingDispatch = flow.Select(selection);
                    hasPendingDispatch = true;
                    originalUiPhase = OriginalUiPhase.LeavingMenu;
                    originalControlTicks = 0f;
                    originalMenuHeading.Prepare(originalUiPack.menu.heading.Act(1));
                    for (var index = 0; index < 6; index++) PlayOriginalMenuButton(index, 5);
                    if (portraitVerticalOpening) portraitVerticalCloseRequested = true;
                    else PortraitVerticalLinePlayer.Play(PortraitVerticalLine.Act(1), true);
                    break;
                case OriginalUiPhase.LeavingMenu:
                    AdvanceOriginalMenuControl(delta, 5, 1);
                    // Options, FileSelect, Gallery and Data Management stay on
                    // Title and wait for the independent strip, including a
                    // queued close. The native IDs are 0/1/2/3 (not visual order).
                    var contentStripClosed = pendingDispatch.Selection > 3 ||
                        (!portraitVerticalOpening && !portraitVerticalCloseRequested && PortraitVerticalLinePlayer.Finished);
                    if (hasPendingDispatch && originalControlTicks >= OriginalControlDurationTicks && contentStripClosed &&
                        (pendingDispatch.Selection != 1 || storyContentReady?.Invoke() != false))
                    {
                        hasPendingDispatch = false;
                        dispatch(pendingDispatch);
                        return;
                    }
                    break;
            }
            if (originalUiPhase == OriginalUiPhase.Touch && !originalTouchPressed && originalTouchCaptionOpacity != null)
            {
                // The source bottoms out at64/255, which leaves live type
                // legible over the Girl. Map the idle low point to a short
                // fully hidden interval for both glyphs and their outline.
                originalTouchCaptionOpacity.alpha = Mathf.InverseLerp(.3f, 1f, originalTouchCaptionOpacity.alpha);
            }
            ApplyOriginalUiGroups();
        }

        private void ApplyOriginalUiGroups()
        {
            introGroup.alpha = originalUiPhase == OriginalUiPhase.Content ? 0f : 1f;
            SetTitleLogoVisible(originalUiPhase == OriginalUiPhase.Intro ||
                                originalUiPhase == OriginalUiPhase.Touch || originalUiPhase == OriginalUiPhase.LeavingTouch);
            var showTouch = originalUiPhase == OriginalUiPhase.Touch || originalUiPhase == OriginalUiPhase.LeavingTouch;
            touchGroup.gameObject.SetActive(showTouch);
            touchGroup.alpha = originalUiPhase == OriginalUiPhase.Touch ? originalTouchReveal : showTouch ? 1f : 0f;
            touchGroup.interactable = touchGroup.blocksRaycasts = originalUiPhase == OriginalUiPhase.Touch && !touchExitRequested;
            touchSurfaceGroup.interactable = touchSurfaceGroup.blocksRaycasts = touchGroup.interactable;
            var showMenu = originalUiPhase == OriginalUiPhase.EnteringMenu || originalUiPhase == OriginalUiPhase.Menu ||
                           originalUiPhase == OriginalUiPhase.Confirming || originalUiPhase == OriginalUiPhase.LeavingMenu;
            menuGroup.gameObject.SetActive(showMenu && !menuSuspended);
            menuGroup.alpha = 1f;
            menuGroup.interactable = menuGroup.blocksRaycasts = OriginalMenuReady;
        }
    }
}
