using System;

namespace LovePlus.Scenario
{
    // Identical entry logic in the three original girl handlers. Continuation
    // actions21/41/111/121 have independent voice banks and are not collapsed here.
    public static class LovePlusPhotographyIdleEntry
    {
        public readonly struct Entry
        {
            public readonly int Motion, CurrentAction, NextAction, HeadState, EyeState;
            public readonly float ActionTimer;
            internal Entry(int motion, int action, int pose, int head, int eyes, float timer)
            {
                Motion = motion; CurrentAction = action;
                NextAction = action + 1 + (pose == 6 || pose == 7 ? 0 : 1000);
                HeadState = head; EyeState = eyes; ActionTimer = timer;
            }
        }
        public static Entry Enter(int action, int pose, byte awareness, int reaction,
            ref short previousMotion, ref float baselineDelay, ref uint counter)
        {
            if (action != 20 && action != 40 && action != 110 && action != 120)
                throw new ArgumentOutOfRangeException(nameof(action));
            var motion = LovePlusPhotographyBaseline.Select(pose, awareness, reaction, true,
                ref previousMotion, ref baselineDelay, ref counter);
            var head = reaction == 3 || reaction == 4 ? 130 : action == 20 ? 20 : action == 40 ? 90 : 70;
            var eyes = action == 20 && reaction != 3 && reaction != 4 ? 90 : 80;
            var timer = counter % 3 + 2;
            counter = unchecked(counter + 1);
            return new Entry(motion.Value, action, pose, head, eyes, timer);
        }
    }
}
