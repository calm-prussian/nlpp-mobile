using System;

namespace LovePlus.Scenario
{
    /// <summary>The recognized-input priority block of original1866d8. False
    /// leaves the caller's other Task88 decisions intact; it is not an idle result.</summary>
    public static class LovePlusPhotographySpeechPriority
    {
        public static bool TrySelect(int girl, int pose, int currentAction, float cooldown,
            bool recognizerPresent, byte recognizedEvent, bool eventFifteenWithAmplitude,
            bool sustainedAmplitude, bool audioBusy, bool suspended, out int queuedAction)
        {
            if (girl < 0 || girl > 2 || pose < 0 || pose > 9)
                throw new ArgumentOutOfRangeException();
            queuedAction = 0;
            if (audioBusy || suspended || !recognizerPresent || (!(cooldown <= 0) && currentAction != 150))
                return false;
            var action = 0;
            if (recognizedEvent == girl * 2 + 1 || recognizedEvent == girl * 2 + 2)
                action = 300;
            else if (recognizedEvent >= 7 && recognizedEvent <= 10)
                action = 310;
            else if (recognizedEvent >= 11 && recognizedEvent <= 14)
                action = 320;
            if (action != 0 && currentAction != action)
                return Queue(action, pose, out queuedAction);
            // Native checks these flags after the preceding word groups, even
            // when a preceding group was suppressed because it is already active.
            if (eventFifteenWithAmplitude && currentAction != 330)
                return Queue(330, pose, out queuedAction);
            action = recognizedEvent >= 16 && recognizedEvent <= 18 ? 350 :
                recognizedEvent >= 23 && recognizedEvent <= 25 ? 360 :
                recognizedEvent >= 26 && recognizedEvent <= 29 ? 370 : 0;
            if (action != 0 && currentAction != action)
                return Queue(action, pose, out queuedAction);
            return sustainedAmplitude && currentAction != 380 && Queue(380, pose, out queuedAction);
        }

        private static bool Queue(int action, int pose, out int queuedAction)
        {
            queuedAction = action + (pose == 6 || pose == 7 ? 0 : 1000);
            return true;
        }
    }
}
