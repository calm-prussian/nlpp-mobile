using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController
    {
        private int ordinaryReplayDescriptorGeneration;

        //4b3260/4b5740 select Context+1c/Common+34, independently of
        //7291c0's current Lover. Only that existing child's Fashion+44
        //casual3c is restored. Current display, temporary, pending and the
        //manager's+60/+6f show caches keep their actual replay mutations.
        public IDisposable CaptureOrdinaryReplayDescriptors(uint? profileGirl, Func<bool> currentHome)
        {
            if (currentHome == null) throw new ArgumentNullException(nameof(currentHome));
            if (!profileGirl.HasValue)
                Debug.LogWarning("LOVEPLUS_ORDINARY_REPLAY_CASUAL_UNKNOWN Profile+34 is unavailable; no backup target is inferred.");
            var girl = profileGirl.HasValue && profileGirl.Value < states.Length
                ? (int)profileGirl.Value : -1;
            var casual = girl < 0 ? null : states[girl].CoordinateHistory.Casual?.Copy();
            return new OrdinaryReplayDescriptorScope(this, ++ordinaryReplayDescriptorGeneration,
                girl, casual, currentHome);
        }

        private sealed class OrdinaryReplayDescriptorScope : IDisposable
        {
            private LovePlusFashionPresentationController owner;
            private readonly int generation, girl;
            private readonly LovePlusCoordinateAppearance casual;
            private readonly Func<bool> currentHome;
            public OrdinaryReplayDescriptorScope(LovePlusFashionPresentationController owner, int generation,
                int girl, LovePlusCoordinateAppearance casual, Func<bool> currentHome)
            {
                this.owner = owner; this.generation = generation; this.girl = girl;
                this.casual = casual; this.currentHome = currentHome;
            }
            public void Dispose()
            {
                var target = owner; owner = null;
                if (target == null || target.ordinaryReplayDescriptorGeneration != generation || !currentHome()) return;
                target.ordinaryReplayDescriptorGeneration++;
                //41c788 also requires an existing+44 target; neither absence
                //at entry nor removal during replay creates a new descriptor.
                if (casual != null && target.states[girl].CoordinateHistory.Casual != null)
                    target.states[girl].CoordinateHistory.Casual = casual.Copy();
            }
        }
    }
}
