using System;

namespace LovePlus.Scenario
{
    public interface IScenarioMotionWaitOwner
    {
        bool IsMotionComplete { get; }
        bool IsMotionStartPending { get; }
        float MotionFrame { get; }
        bool PollMotionCompletion(bool requestRelease);
        bool HasMotionReached(uint elapsedMilliseconds);
    }

    public interface IScenarioMotionTaskWaitOwner
    {
        bool IsModelTaskReady { get; }
        bool IsMotionResourceReady(short selector);
        bool IsCurrentMotionResource(short selector);
    }

    public interface IScenarioNativeMotionReleaseOwner
    {
        bool PollNativeMotionRelease();
    }

    // Native3ec80c:51 releases through7259e0;751 reads ScriptProcess+306;
    // 752 compares a signed millisecond threshold with truncated descriptor
    // frames /30. It neither observes a stopwatch nor treats zero as "end".
    public static class ScenarioMotionWaitRules
    {
        public static bool IsComplete(ScenarioAsyncTicket ticket, IScenarioMotionWaitOwner owner)
        {
            if (ticket == null || ticket.Kind != ScenarioTicketKind.Motion) return false;
            if (ticket.MotionStartProcess != null) return !ticket.MotionStartProcess.MotionStartPending;
            if (owner == null) return true;
            switch (ticket.MotionWaitKind)
            {
                case ScenarioMotionWaitKind.ModelTask:
                    var selector = unchecked((short)ticket.Payload);
                    if (selector == -1) return true;
                    if (!(owner is IScenarioMotionTaskWaitOwner taskOwner))
                        throw new NotSupportedException("Motion owner has no model task completion contract.");
                    // Preserve the native query order and short-circuits:
                    // ready resources skip the identity query; blocked ones
                    // do not query the task manager at all.
                    return (taskOwner.IsMotionResourceReady(selector) || !taskOwner.IsCurrentMotionResource(selector)) &&
                        taskOwner.IsModelTaskReady;
                case ScenarioMotionWaitKind.Release: return PollRelease(owner);
                case ScenarioMotionWaitKind.Start: return !owner.IsMotionStartPending;
                case ScenarioMotionWaitKind.FrameElapsed: return HasElapsed(ticket.Payload, owner.MotionFrame);
                default: return ticket.Payload == 0 ? owner.IsMotionComplete : owner.HasMotionReached(ticket.Payload);
            }
        }

        public static bool PollRelease(IScenarioMotionWaitOwner owner) =>
            owner is IScenarioNativeMotionReleaseOwner nativeOwner
                ? nativeOwner.PollNativeMotionRelease()
                : owner?.PollMotionCompletion(true) ?? true;

        public static bool HasElapsed(uint rawMilliseconds, float frame)
        {
            // 7411e4 VCVT.U32.F32 saturates, truncating the fractional frame.
            var whole = float.IsNaN(frame) || frame <= 0 ? 0u :
                (double)frame >= uint.MaxValue ? uint.MaxValue : (uint)frame;
            var seconds = Round(whole * .03333333507180214f);
            var threshold = Round(unchecked((int)rawMilliseconds) * .001f);
            return seconds > threshold;
        }

        private static float Round(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
