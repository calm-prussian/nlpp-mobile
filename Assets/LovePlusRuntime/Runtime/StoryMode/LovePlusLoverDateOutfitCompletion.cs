using System;

namespace LovePlus.Scenario
{
    /// <summary>Persisted portion of 421de8, through 421f60. The containing
    /// outfit may then attach the original display rebuild using actual Fashion inputs.</summary>
    public static class LovePlusLoverDateOutfitCompletion
    {
        public sealed class Result
        {
            public LovePlusLoverAppearanceState Owner;
            public LovePlusLoverFashionRelationship Relationship;
            public bool ExposureCommitted;
            public LovePlusCoordinateAppearance VisibleAppearance;
            public int VisibleBodyStyle;
            public bool VisibleAppearanceRebuilt => VisibleAppearance != null;
        }

        public static Result Complete(LovePlusLoverAppearanceState source,
            LovePlusLoverFashionRelationship relationship, LovePlusCoordinateAppearance temporary,
            byte? exposureGate6d, byte? exposureGate6e, short? exposureSelector50, bool loverMode)
        {
            if (source == null || relationship == null) throw new ArgumentNullException();
            if (!exposureGate6d.HasValue || exposureGate6d.Value != 0 && !exposureGate6e.HasValue)
                throw new InvalidOperationException("Original Fashion exposure gates are unavailable.");
            var exposed = exposureGate6d.Value != 0 && exposureGate6e.Value != 0;
            if (exposed && !exposureSelector50.HasValue)
                throw new InvalidOperationException("Original Fashion+50 exposure selector is unavailable.");
            var owner = source.Copy();
            var relation = relationship.Copy();
            //421e24..421e38: +50 is not necessarily the visible body selector.
            if (exposed) owner.CommitExposure(ExposureKind(exposureSelector50.Value), loverMode);
            if (temporary != null)
            {
                //413158 copies semantic descriptor fields, excluding its header/padding.
                owner.date_descriptor_48 = temporary.Copy();
                for (var i = 0; i < 3; i++)
                {
                    var selector = unchecked((short)temporary.GeneratedItems[i]);
                    if (selector == -1) continue;
                    var category = LovePlusLoverDateAccessories.GetItem(selector)?.category ?? -1;
                    if (category == 1) relation.flags_84[11] = 1;
                    else if (category == 2) relation.flags_84[18] = 1;
                }
            }
            if (relation.flags_84[6] != 0)
            {
                relation.flags_84[6] = 0;
                relation.flags_84[12] = 0;
            }
            return new Result { Owner = owner, Relationship = relation, ExposureCommitted = exposed };
        }

        //422c7c over the entire signed16 Fashion+50 input domain.
        public static uint ExposureKind(short selector)
        {
            switch (selector)
            {
                case 80: case 163: case 245: case 393: case 398: case 409: case 424: case 429:
                    return 1;
                case 79: case 162: case 244: case 392: case 408: case 423:
                case 466: case 467: case 468: case 469: case 530: case 531: case 532: case 533:
                case 596: case 597: case 598: case 599:
                    return 2;
                default: return 0;
            }
        }
    }
}
