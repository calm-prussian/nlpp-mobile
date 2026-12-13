using System;
namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverModeState
    {
        public void SetLegacyRelationship40(byte value) { RequireRecord(); shared.byte_40 = value; }
        public void AddLegacyPersonalityFirst(int delta)
        {
            var owner = shared?.native_personality ?? throw new NotSupportedException("Original personality axes are unavailable.");
            owner.AddFirst(delta); SyncPersonality(owner);
        }
        public void AddLegacyPersonalitySecond(int delta)
        {
            var owner = shared?.native_personality ?? throw new NotSupportedException("Original personality axes are unavailable.");
            owner.AddSecond(delta); SyncPersonality(owner);
        }
    }
}
