using System;
namespace LovePlus.Scenario
{
    //1828d4 states8..23 after native camera and model readiness. The portable
    //camera adapter must acknowledge its actual close before completion.
    public sealed class LovePlusPhotographyLifecycle
    {
        public byte Phase { get; private set; } = 8;
        public float Timer { get; private set; }
        public bool CloseRequested { get; private set; }
        public bool IsFinishing => Phase != 8 || cancel;
        public bool IsCompleted => Phase == 23;
        private bool cancel;
        public void RequestFinish() { if (Phase == 8) cancel = true; }
        public void Advance(float seconds, LovePlusPhotographyFeedback feedback, int remainingPhotographs,
            bool audioBusy, bool cameraClosed)
        {
            if (seconds < 0 || float.IsNaN(seconds) || feedback == null) throw new ArgumentException();
            switch (Phase)
            {
                case 8:
                    if (feedback.Suspended)
                    { if (feedback.Ended) { Phase = 18; Timer = 0; } return; }
                    if (feedback.Clock.Remaining <= 0) { feedback.Suspend(); Phase = 9; Timer = 0; }
                    else if (remainingPhotographs == 0) { feedback.Suspend(); Phase = 12; Timer = 0; }
                    else if (cancel) { feedback.Suspend(); Phase = 15; Timer = 0; }
                    return;
                case 9: case 12:
                    Timer -= seconds;
                    if (Timer <= 0) { Phase++; Timer = 2; }
                    return;
                case 15: case 18:
                    Timer -= seconds;
                    if (Timer <= 0) { Phase++; Timer = 0; }
                    return;
                case 10: case 13: case 16:
                    Timer -= seconds;
                    if (Timer <= 0) { feedback.QueueEnding(Phase == 10 ? 400 : Phase == 13 ? 410 : 420); Phase++; Timer = 1; }
                    return;
                case 19:
                    Timer -= seconds;
                    if (Timer <= 0) { Phase = 20; Timer = 1; }
                    return;
                case 11: case 14: case 17: case 20:
                    Timer -= seconds;
                    if (Timer > 0) return;
                    var action = feedback.ActionNumber;
                    if (Phase == 11 && action == 409 || Phase == 14 && action == 419 || Phase == 17 && action == 429 ||
                        Phase == 20 && (action == 469 || action == 479 || action == 489 || action == 499)) Phase = 21;
                    return;
                case 21:
                    if (!audioBusy) { Phase = 22; CloseRequested = true; }
                    return;
                case 22:
                    if (cameraClosed) Phase = 23;
                    return;
            }
        }
    }
}
