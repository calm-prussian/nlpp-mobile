using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // 3f46f8 case3 selects states9/10/8 by the FINAL registered command.
    // A missing audio owner completes that wait; unrelated screen/camera work
    // must not replace it. State7 uses the same transient selector as native50.
    public static class ScenarioRegisteredAllWait
    {
        // Audio and model tasks may still dispatch specially as the last entry.
        // The state6 predicate completes these commands immediately. The
        // intentionally skipped recognizers retain their slots and are ready
        // without creating a recognition task.
        public static bool IsState6Immediate(uint native) =>
            native is 20 or 21 or 34 or 50 or 259 or 357 or 630 or 631 or 649 or 650 or 655 or 658 or 659 or
                805 or 806 or 807 or 808 or
                929 or 931 or 934 or 942 or 959 or 973 or 1014 or 1036 or 1082 or 1109 or 1126 or 1135 or 1137 or 1139;

        public static bool TryCreate(IReadOnlyList<uint> registered, IScenarioAudioSink audio,
            out ScenarioAsyncTicket ticket, short motionTaskSelector = -1)
        {
            ticket = null;
            if (registered == null || registered.Count == 0) return false;
            switch (registered[registered.Count - 1])
            {
                case 50:
                    ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Motion, unchecked((ushort)motionTaskSelector),
                        "cmdAllWait:motionTask", motionWaitKind: ScenarioMotionWaitKind.ModelTask);
                    return true;
                case 20:
                    ticket = audio?.CreateWaitTicket(ScenarioAudioWaitKind.Voice);
                    return true;
                case 21:
                    ticket = audio?.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect);
                    return true;
                case 51:
                    ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Motion, label: "cmdAllWait:motionRelease",
                        motionWaitKind: ScenarioMotionWaitKind.Release);
                    return true;
                default:
                    return false;
            }
        }
    }
}
