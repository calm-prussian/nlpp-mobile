using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController : IScenarioDramaHairSink
    {
        public void SetDramaHair(uint girlAxis)
        {
            var state = RequireState(girlAxis);
            var read = coordinateEnvironment.AcquireDramaHairAppearance ??
                throw new NotSupportedException("Original drama hair Relationship owner is unavailable.");
            var lover = read(girlAxis);
            var selector = LovePlusDramaHair.Resolve(girlAxis, lover?.hair_210, out var family, out var style);
            LovePlusFashionResolution resolution = null;
            if (selector >= 0 && (database == null || !database.TryResolveHair(
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girlAxis), (uint)style, (uint)family, out resolution) ||
                resolution.Selector != (uint)selector))
                throw new InvalidOperationException("Original drama hair FSP resolution is unavailable: " + selector);
            //41d6e8 writes only Fashion+34. Keep hair input fields, variant,
            //color, tan, clothing, accessories, and saved preference intact.
            state.HairSelector = selector < 0 ? (uint?)null : (uint)selector;
            state.HairResolution = resolution;
            PublishAppearanceState(girlAxis, state);
            PublishCommittedVisualState(girlAxis, state);
        }
    }
}
