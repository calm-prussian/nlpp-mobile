using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDatePreparation
    {
        private LovePlusLoverDateAbilityPreview.Context previewContext;
        private int[] selectionAvailable;
        private IReadOnlyList<int> selectionAvailableView;

        /// <summary>The actual live map/calendar input is optional only for old
        /// explicit component fixtures, never reconstructed from a UI label.</summary>
        public LovePlusLoverDateAbilityPreview.Context AbilityPreviewContext => previewContext;
        public IReadOnlyList<int> AbilitySelectionAvailableGrades => selectionAvailableView;

        /// <summary>6d357c's live, uncommitted projection. It shares the same
        /// rule evaluator as135 publication, without changing Player/Date/RNG.</summary>
        public LovePlusLoverDateAbilityPreview CaptureAbilityPreview(int[] selected)
        {
            if (!abilitySelectionActive || selectionAvailable == null)
                throw new InvalidOperationException("Ability preview needs the active135 selection task.");
            ValidateAbilityGrades(selected, selectionAvailable);
            return LovePlusLoverDateAbilityPreview.Create(selected, selectionAvailable, biorhythm, DateType,
                meetsRequirements(selected), alternateSkills, previewContext);
        }
    }
}
