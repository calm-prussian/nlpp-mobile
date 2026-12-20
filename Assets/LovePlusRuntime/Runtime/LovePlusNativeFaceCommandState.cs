using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public readonly struct LovePlusFaceCommand
    {
        public uint Selector { get; }
        public bool Queued { get; }
        public bool AppendToQueue { get; }
        public int DelayMilliseconds { get; }
        public int StrengthPercent { get; }

        // 0x3f7c58/0x3f7ca0: the VM business arguments are stack ordered.
        public LovePlusFaceCommand(uint selector, bool queued, IReadOnlyList<uint> arguments = null,
            bool appendToQueue = false, float? interactionGauge = null)
        {
            Selector = selector;
            Queued = queued;
            AppendToQueue = appendToQueue;
            var count = arguments?.Count ?? 0;
            DelayMilliseconds = !queued && count >= 2 ? unchecked((int)arguments[count - 2]) : 0;
            StrengthPercent = count >= (queued ? 2 : 3)
                ? unchecked((int)arguments[count - (queued ? 2 : 3)]) : 50;
            if (queued && StrengthPercent < 0) StrengthPercent = 50;
            //3eb2d8/72fcdc: the legacy cache is read only under the actual C2 backup latch.
            if (!queued && interactionGauge.HasValue)
            {
                var bonus = Math.Max(0f, Math.Min(.5f, interactionGauge.Value - .5f));
                StrengthPercent = (int)Math.Max(0f, Math.Min(100f, StrengthPercent + bonus * 100f));
            }
        }
    }

    public readonly struct LovePlusFaceApplication
    {
        public uint Selector { get; }
        public float Strength { get; }
        public float BlendMilliseconds { get; }
        public LovePlusFaceApplication(uint selector, float strength, float blendMilliseconds)
        { Selector = selector; Strength = strength; BlendMilliseconds = blendMilliseconds; }
    }

    // 0x1fc670 / 0x1fcbd8 / 0x1fe2bc: state belongs to the script model
    // owner, not to a disposable renderer. Delays and facial blends are separate.
    public sealed class LovePlusNativeFaceCommandState
    {
        public uint? PendingSelector { get; private set; }
        public float PendingStrength { get; private set; } = .5f;
        private readonly uint?[] queuedSelectors = new uint?[5];
        private readonly float[] queuedStrengths = { .5f, .5f, .5f, .5f, .5f };
        public uint? QueuedSelector => queuedSelectors[0];
        public float QueuedStrength => queuedStrengths[0];
        public uint? QueuedSelectorAt(int index) => queuedSelectors[index];
        public float QueuedStrengthAt(int index) => queuedStrengths[index];
        public int DelayRemainingMilliseconds { get; private set; }
        public LovePlusFaceApplication? Current { get; private set; }

        public LovePlusFaceApplication? Request(LovePlusFaceCommand command, bool ready, bool bodyPending)
        {
            if (command.Selector >= 64) return null;
            var strength = command.StrengthPercent * .01f;
            if (command.Queued)
            {
                var slot = 0;
                if (command.AppendToQueue)
                {
                    while (slot < queuedSelectors.Length && queuedSelectors[slot].HasValue) slot++;
                    if (slot == queuedSelectors.Length) return null;
                }
                else Array.Clear(queuedSelectors, 0, queuedSelectors.Length);
                queuedSelectors[slot] = command.Selector;
                queuedStrengths[slot] = Math.Max(0, Math.Min(1, strength));
                return null;
            }
            Array.Clear(queuedSelectors, 0, queuedSelectors.Length);
            if (!ready || bodyPending || command.DelayMilliseconds > 0)
            {
                PendingSelector = command.Selector;
                PendingStrength = strength;
                if (ready && !bodyPending) DelayRemainingMilliseconds = command.DelayMilliseconds;
                return null;
            }
            // Immediate requests do NOT overwrite +d0/+d8/+11c. An earlier
            // pending face can still fire later. Original literal 0x1fc72c=100.
            return Apply(command.Selector, strength, 100f);
        }

        public LovePlusFaceApplication? RequestWithBlend(uint selector, float strength, float blendMilliseconds,
            bool ready, bool bodyPending)
        {
            if (selector >= 64) return null;
            var clamped = Math.Max(0f, Math.Min(1f, strength));
            Array.Clear(queuedSelectors, 0, queuedSelectors.Length);
            PendingSelector = null;
            PendingStrength = clamped;
            DelayRemainingMilliseconds = 0;
            if (!ready || bodyPending)
            {
                PendingSelector = selector;
                return null;
            }
            return Apply(selector, clamped, Math.Max(50f, blendMilliseconds));
        }

        public LovePlusFaceApplication? Tick(int milliseconds, bool ready, bool bodyPending)
        {
            if (!ready || bodyPending) return null;
            if (DelayRemainingMilliseconds > 0)
            {
                DelayRemainingMilliseconds = unchecked(DelayRemainingMilliseconds - Math.Max(0, milliseconds));
                if (DelayRemainingMilliseconds > 0) return null;
            }
            if (!PendingSelector.HasValue) return null;
            var selector = PendingSelector.Value;
            PendingSelector = null; // The strength and deadline are retained.
            return Apply(selector, PendingStrength, 500f); // 0x1fe3c8
        }

        public LovePlusFaceApplication? StartMotion(uint? nativeFace, bool consumeQueued, bool returningToStandby = false)
        {
            if (consumeQueued) PrepareMotion(returningToStandby);
            var selector = PendingSelector ?? nativeFace;
            return selector.HasValue ? Apply(selector.Value, PendingStrength, 500f) : null;
        }

        public void PrepareMotion(bool returningToStandby)
        {
            // 0x1fe4c0 preserves the currently rendered face on automatic
            // standby; 0x1fe4d8 copies queued selector AND strength to +d0.
            // This happens when scheduling, BEFORE the future body start.
            PendingSelector = returningToStandby ? Current?.Selector : QueuedSelector;
            PendingStrength = returningToStandby ? PendingStrength : QueuedStrength;
            //1fd958 shifts five independent face slots; the last strength
            //word remains unchanged even after its selector becomes empty.
            for (var i = 0; i < 4; i++)
            {
                queuedSelectors[i] = queuedSelectors[i + 1];
                queuedStrengths[i] = queuedStrengths[i + 1];
            }
            queuedSelectors[4] = null;
        }

        private LovePlusFaceApplication? Apply(uint selector, float strength, float blend)
        {
            if (selector >= 64) return null;
            Current = new LovePlusFaceApplication(selector, strength, blend);
            return Current;
        }
    }
}
