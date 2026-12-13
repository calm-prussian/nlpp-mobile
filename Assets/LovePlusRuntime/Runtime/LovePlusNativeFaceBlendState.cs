using System;

namespace LovePlus.Models
{
    // 0x22428c / 0x22452c descriptor policy and 0x224164 blend clock.
    // Resource keys survive renderer replacement; no Transform references here.
    public sealed class LovePlusNativeFaceBlendState
    {
        public string Selected { get; private set; }
        public string Source { get; private set; }
        public string Destination { get; private set; }
        public float Weight { get; private set; }
        public float Duration { get; private set; }
        public float Elapsed { get; private set; }
        public bool Active { get; private set; }
        public string ReturnResource { get; set; }
        public int HoldRemaining { get; private set; }

        public bool Request(string resource, float milliseconds, float holdMilliseconds = 0)
        {
            if (string.IsNullOrEmpty(resource) || resource == Selected) return false;
            if (Selected == null)
            {
                Source = resource;
                Destination = null;
                Active = false;
            }
            else
            {
                Source = Weight > .5f ? Destination : Source;
                Destination = resource;
                Duration = milliseconds;
                Elapsed = 0;
                Active = true;
            }
            Selected = resource;
            Weight = 0;
            // 224624's signed float-to-int conversion saturates at the
            // signed limits (e.g. 626's INT_MAX rounds to 2^31 as a float).
            HoldRemaining = holdMilliseconds >= int.MaxValue ? int.MaxValue :
                holdMilliseconds <= int.MinValue ? int.MinValue : (int)holdMilliseconds;
            return true;
        }

        public void Tick(float milliseconds)
        {
            // 0x224164 checks the old countdown before subtracting whole ms.
            // Return requests use the two literals at 0x224280/0x224284.
            if (ReturnResource != null && Selected != null)
            {
                if (HoldRemaining <= 0) Request(ReturnResource, 100, 10000);
                else HoldRemaining -= (int)milliseconds;
            }
            if (!Active) return;
            Elapsed += Math.Max(0, milliseconds);
            if (Elapsed >= Duration) { Active = false; Weight = 1; }
            else Weight = Math.Max(0, Math.Min(1, Elapsed / Duration));
        }
    }
}
