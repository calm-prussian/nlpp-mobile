using UnityEngine;

namespace LovePlus.Scenario
{
    public readonly struct LovePlusRenewalCollisionShape
    {
        public LovePlusRenewalCollisionShape(int originalBoneId, int boneSlot, byte region,
            float ax, float ay, float az, float bx, float by, float bz, float radius)
        {
            OriginalBoneId = originalBoneId;
            BoneSlot = boneSlot;
            Region = region;
            // MCB signed coordinates/radii use 1/256 native units. The imported
            // character coordinate conversion mirrors X and uses 0.01 metres.
            const float unit = 0.01f / 256f;
            A = new Vector3(-ax, ay, az) * unit;
            B = new Vector3(-bx, by, bz) * unit;
            Radius = radius * unit;
        }

        public int OriginalBoneId { get; }
        // Reference export slot retained for diagnostics; binding uses OriginalBoneId.
        public int BoneSlot { get; }
        public byte Region { get; }
        public Vector3 A { get; }
        public Vector3 B { get; }
        public float Radius { get; }
    }
}
