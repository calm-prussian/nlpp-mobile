using System;
using LovePlus.Scenario;

namespace LovePlus.Models
{
    // Automatic overlay owner +0x80..0x90 / +0x1e8,+0x1e9,+0x1ee,+0x1ef.
    // Separate from the script-controlled upper region at owner +0x10.
    public sealed class LovePlusNativeAutoUpperState
    {
        private readonly Func<string, int> duration;
        private readonly Func<string, string, bool> excludes;
        public string Resource { get; private set; }
        public bool Pending { get; private set; }
        public bool Ready { get; private set; }
        public bool Inactive { get; private set; }
        public bool Transitioning { get; private set; }
        public float DurationMilliseconds { get; private set; }
        public float ElapsedMilliseconds { get; private set; }
        public LovePlusNativeMotionRegionState.Descriptor Descriptor { get; private set; }

        public LovePlusNativeAutoUpperState(Func<string, int> duration, Func<string, string, bool> excludes)
        {
            this.duration = duration;
            this.excludes = excludes;
        }

        private LovePlusNativeMotionRegionState.Descriptor Create(string first, string second = null,
            float firstFrame = 0, float secondFrame = 0)
        {
            float Frame(string key, float value) => key == null ? 0 :
                Math.Min(duration(key), Math.Max(0, (float)Math.Floor(value)));
            return new LovePlusNativeMotionRegionState.Descriptor
            {
                First = new LovePlusNativeMotionRegionState.Clock { Resource = first, Frame = Frame(first, firstFrame) },
                Second = new LovePlusNativeMotionRegionState.Clock { Resource = second, Frame = Frame(second, secondFrame) }
            };
        }

        internal void Reset()
        {
            Resource = null;
            Descriptor = null;
            Pending = Ready = Inactive = Transitioning = false;
            DurationMilliseconds = ElapsedMilliseconds = 0;
        }

        public void Select(string resource)
        {
            // 0x221194 does not reset the inactive/transition history flags.
            if (Resource != null) Descriptor = null;
            Resource = resource;
            Pending = true;
            Ready = false;
        }

        public void ChangeBody(string resource, float blend, string previous, float frame, float previousFrame)
        {
            if (!Ready || Resource == null) return;
            var inactive = excludes(Resource, resource);
            if (Inactive == inactive) return;
            Descriptor = inactive ? Create(resource, Resource, 0, Descriptor?.First.Frame ?? 0) :
                Create(Resource, previous ?? resource, 0, previous == null ? frame : previousFrame);
            Descriptor.Weight = 1;
            // 0x222de4 clears the newly activated clock's ended bit.
            if (!inactive) Descriptor.First.Flags &= ~2u;
            DurationMilliseconds = blend;
            ElapsedMilliseconds = 0;
            Transitioning = true;
            Inactive = inactive;
        }

        private void CompleteTransition()
        {
            Descriptor = Inactive ? null : Create(Resource, null, Descriptor?.First.Frame ?? 0);
            Transitioning = false;
        }

        public void ReleaseResourceGroup(uint group, Func<string, uint> resourceId)
        {
            // Same CMN/low-bit test as the original region release branch.
            if (!Transitioning || group != 0xffff0000u) return;
            var key = Inactive ? Descriptor?.First.Resource : Descriptor?.Second.Resource;
            if (key != null && (resourceId(key) & 1u) != 0) CompleteTransition();
        }

        public void Tick(float milliseconds)
        {
            if (Pending)
            {
                Descriptor = Create(Resource);
                Pending = false;
                Ready = true;
            }
            if (!Ready) return;
            var mode = 1;
            if (Transitioning)
            {
                ElapsedMilliseconds += milliseconds;
                if (ElapsedMilliseconds < DurationMilliseconds)
                {
                    Descriptor.Weight = 1f - ElapsedMilliseconds / DurationMilliseconds;
                    mode = 0;
                }
                else CompleteTransition();
            }
            if (Descriptor == null) return;
            void Step(LovePlusNativeMotionRegionState.Clock clock)
            {
                if (clock.Resource == null) { clock.Flags |= 2; return; }
                LovePlusNativeMotionTiming.StepClock(ref clock.Frame, duration(clock.Resource), 1,
                    milliseconds * 30f * .001f, ref clock.Flags, mode);
            }
            Step(Descriptor.First);
            Step(Descriptor.Second);
        }
    }
}
