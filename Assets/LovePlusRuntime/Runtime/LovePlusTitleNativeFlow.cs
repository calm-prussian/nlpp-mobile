using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public enum LovePlusTitlePhase
    {
        Hidden,
        Intro,
        TouchStart,
        Menu,
        Exiting
    }

    public enum LovePlusTitleGirlPhase
    {
        Absent,
        Loading,
        Entering,
        Looping,
        Exiting
    }

    public readonly struct LovePlusTitleDispatch
    {
        public LovePlusTitleDispatch(int selection, int processId, bool isConditionalBridge)
        {
            Selection = selection;
            ProcessId = processId;
            IsConditionalBridge = isConditionalBridge;
        }

        public int Selection { get; }
        public int ProcessId { get; }
        public bool IsConditionalBridge { get; }
    }

    /// <summary>
    /// Portable projection of the native Title process at 0x003c8840 and the
    /// UI timing. The TitleGirl host reports motion and script completion
    /// independently of the BCLAN presentation clock.
    /// See docs/learning/title-girl-playback-codebin-20260929.md.
    /// </summary>
    public sealed class LovePlusTitleNativeFlow
    {
        // Original 20-frame Hline/Vline reveal, then the 131-frame logo act.
        public const float IntroSeconds = 21f / 60f + 131f / 60f;
        public const float ExitSeconds = 0.40f;

        private static readonly LovePlusTitleDispatch[] DispatchTable =
        {
            new LovePlusTitleDispatch(0, 0x1e, false),
            new LovePlusTitleDispatch(1, 0x30, false),
            new LovePlusTitleDispatch(2, 0x16, false),
            new LovePlusTitleDispatch(3, 0x29, false),
            new LovePlusTitleDispatch(4, 0x09, false),
            new LovePlusTitleDispatch(5, 0x89, true)
        };

        private static readonly HashSet<int> ConfirmedSpecialVariants =
            new HashSet<int> { 0, 2, 5, 7, 9, 10, 11, 12 };

        private float phaseSeconds;
        private float girlPhaseSeconds;

        public LovePlusTitlePhase Phase { get; private set; } = LovePlusTitlePhase.Hidden;
        public LovePlusTitleGirlPhase GirlPhase { get; private set; } =
            LovePlusTitleGirlPhase.Absent;
        public int BackgroundVariant { get; private set; }
        public int SelectedMenuIndex { get; private set; } = 1;
        public float PhaseProgress => PhaseDuration <= 0f
            ? 1f
            : Math.Min(1f, phaseSeconds / PhaseDuration);
        public float GirlPhaseProgress => GirlPhaseDuration <= 0f
            ? 1f
            : Math.Min(1f, girlPhaseSeconds / GirlPhaseDuration);

        private float PhaseDuration => Phase == LovePlusTitlePhase.Intro
            ? IntroSeconds
            : Phase == LovePlusTitlePhase.Exiting
                ? ExitSeconds
                : 0f;
        // Character progress is owned by native motion/VM readiness, never a UI timer.
        private float GirlPhaseDuration => 0f;

        public static IReadOnlyList<LovePlusTitleDispatch> Dispatches => DispatchTable;

        public static int SelectBackgroundVariant(DateTime now, int? specialVariant = null)
        {
            if (specialVariant.HasValue)
            {
                if (!ConfirmedSpecialVariants.Contains(specialVariant.Value))
                {
                    throw new ArgumentOutOfRangeException(nameof(specialVariant));
                }
                return specialVariant.Value;
            }
            return now.Month == 6 ? 9 : 7; // 733428 extracts month, not weekday.
        }

        public void Enter(DateTime now, bool hasValidTitleGirl, int? specialVariant = null)
        {
            BackgroundVariant = SelectBackgroundVariant(now, specialVariant);
            SelectedMenuIndex = 1;
            Phase = LovePlusTitlePhase.Intro;
            phaseSeconds = 0f;
            GirlPhase = hasValidTitleGirl
                ? LovePlusTitleGirlPhase.Loading
                : LovePlusTitleGirlPhase.Absent;
            girlPhaseSeconds = 0f;
        }

        public void Advance(float deltaSeconds, bool titleGirlResourcesReady)
        {
            if (deltaSeconds < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            }
            phaseSeconds += deltaSeconds;
            girlPhaseSeconds += deltaSeconds;
            if (Phase == LovePlusTitlePhase.Intro && phaseSeconds >= IntroSeconds)
            {
                Phase = LovePlusTitlePhase.TouchStart;
                phaseSeconds = 0f;
            }
            if (Phase == LovePlusTitlePhase.TouchStart &&
                GirlPhase == LovePlusTitleGirlPhase.Loading &&
                titleGirlResourcesReady)
            {
                GirlPhase = LovePlusTitleGirlPhase.Entering;
                girlPhaseSeconds = 0f;
            }
        }

        public void SetGirlPlaybackPhase(LovePlusTitleGirlPhase phase)
        {
            if (Phase != LovePlusTitlePhase.TouchStart || GirlPhase == LovePlusTitleGirlPhase.Absent) return;
            GirlPhase = phase;
        }

        public bool OpenMenu()
        {
            if (Phase != LovePlusTitlePhase.TouchStart)
            {
                return false;
            }
            Phase = LovePlusTitlePhase.Menu;
            phaseSeconds = 0f;
            // The portrait belongs to the Touch Start composition. A late load
            // must not make it appear over the second-stage menu.
            GirlPhase = LovePlusTitleGirlPhase.Absent;
            girlPhaseSeconds = 0f;
            return true;
        }

        // A mobile back navigation resumes the menu, rather than replaying the
        // cold-start logo, greeting and Touch Start process.
        public void ResumeMenu()
        {
            if (Phase == LovePlusTitlePhase.Hidden)
                throw new InvalidOperationException("Enter a Title visit before resuming its menu.");
            Phase = LovePlusTitlePhase.Menu;
            phaseSeconds = 0f;
            GirlPhase = LovePlusTitleGirlPhase.Absent;
            girlPhaseSeconds = 0f;
        }

        public void MoveSelection(int delta)
        {
            if (Phase != LovePlusTitlePhase.Menu || delta == 0)
            {
                return;
            }
            SelectedMenuIndex = (SelectedMenuIndex + Math.Sign(delta) + DispatchTable.Length) %
                DispatchTable.Length;
        }

        public void FocusSelection(int selection)
        {
            if (Phase != LovePlusTitlePhase.Menu)
            {
                throw new InvalidOperationException("Title menu is not active.");
            }
            if (selection < 0 || selection >= DispatchTable.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(selection));
            }
            SelectedMenuIndex = selection;
        }

        public LovePlusTitleDispatch Select(int selection)
        {
            FocusSelection(selection);
            Phase = LovePlusTitlePhase.Exiting;
            phaseSeconds = 0f;
            if (GirlPhase != LovePlusTitleGirlPhase.Absent)
            {
                GirlPhase = LovePlusTitleGirlPhase.Exiting;
                girlPhaseSeconds = 0f;
            }
            return DispatchTable[selection];
        }

        public void Hide()
        {
            Phase = LovePlusTitlePhase.Hidden;
            GirlPhase = LovePlusTitleGirlPhase.Absent;
            phaseSeconds = 0f;
            girlPhaseSeconds = 0f;
        }
    }
}
