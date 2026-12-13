using System;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController
    {
        //Logical model/C2 descriptor at the actual on/publication boundary;
        //pending Fashion changes do not change this snapshot.
        public LovePlusCoordinateAppearance CaptureCommittedCoordinateAppearance(uint girl) =>
            RequireState(girl).CommittedDescriptor?.Copy();
        public (sbyte Mode,byte Strength) CaptureLplusSuntanOverride(uint girl)
        { var state=RequireState(girl);return(state.SuntanOverride,state.SuntanOverrideStrength); }
        public LovePlusCoordinateHistory CaptureLplusCoordinateHistory(uint girl)
        {
            var copy = new LovePlusCoordinateHistory();
            CopyLplusHistory(RequireState(girl).CoordinateHistory,copy);return copy;
        }
        private static void CopyLplusHistory(LovePlusCoordinateHistory source,LovePlusCoordinateHistory target)
        {
            target.Temporary=source.Temporary?.Copy();target.Casual=source.Casual?.Copy();
            target.BathSelector=source.BathSelector;target.BathVariant=source.BathVariant;target.LookKind=source.LookKind;
            Array.Copy(source.RecentSelectors,target.RecentSelectors,3);
            Array.Copy(source.RecentVariants,target.RecentVariants,3);
        }
        public void ApplyLplusAlternateCoordinate(uint girl,LovePlusLplusAlternateCoordinate.Prepared prepared,bool publishAppearance=false)
        {
            if(prepared?.Fashion==null||prepared.History==null)throw new ArgumentNullException(nameof(prepared));
            InitializeCharacter(girl);var state=RequireState(girl);
            RestoreCoordinateAppearance(state,girl,prepared.Fashion);
            state.BodyField05=unchecked((sbyte)prepared.BodyStyle);
            state.CoordinateContext=checked((uint)prepared.Context);
            CopyLplusHistory(prepared.History,state.CoordinateHistory);
            ObservePreparedFashionFeedback(state,prepared.Coordinate,(uint)prepared.Context);
            state.HasCloth=prepared.Fashion.Cloth.Any(v=>v>=0);state.HasPendingFashion=true;
            if(publishAppearance)PublishAppearanceState(girl,state);
        }
        //413150 then422384. This restores Fashion, not the published Actor.
        public void RestoreLplusCachedCoordinate(uint girl, LovePlusCoordinateAppearance cached)
        {
            if (cached == null) throw new ArgumentNullException(nameof(cached));
            InitializeCharacter(girl);
            var state = RequireState(girl);
            RestoreCoordinateAppearance(state, girl, cached);
            Array.Clear(state.ItemSlots, 0, state.ItemSlots.Length);
            state.HasCloth = cached.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
        }

        //230da0/1fc730 receives the Girl cache, not the possibly newer Fashion
        //descriptor. Use a separate publication view so filtering and variant
        //suppression never overwrite the authoritative Fashion owner.
        public void CompleteLplusCachedAppearance(uint girl, LovePlusCoordinateAppearance cached, bool publish)
        {
            var state = RequireState(girl);
            if (cached == null) throw new ArgumentNullException(nameof(cached));
            if (publish)
            {
                var view = new CharacterState
                {
                    HasInitialAppearance = true, CoordinateContext = state.CoordinateContext,
                    Mp3Equip = state.Mp3Equip, CoatEquip = state.CoatEquip, OuterEquip = state.OuterEquip,
                    PresentBoxInitialized = state.PresentBoxInitialized,
                    PresentBoxItemSelector = state.PresentBoxItemSelector,
                    DirectPublishedAppearance = cached.Copy()
                };
                RestoreCoordinateAppearance(view, girl, cached);
                var axis=LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl);
                for(var slot=0;slot<4;slot++)
                    if(cached.Cloth[slot]>=0&&!database.TryResolveVisibleCloth(axis,(uint)cached.Cloth[slot],cached.Variants[slot],out _))
                        throw new NotSupportedException("Original L+ cached cloth resource is unresolved: "+cached.Cloth[slot]+"/"+cached.Variants[slot]);
                view.HasCloth = cached.Cloth.Any(value => value >= 0);
                CommitPreparedState(girl, view, prepareEquipment: false);
                state.HasCommittedFashion = view.HasCommittedFashion;
                state.VisualVariantPublished = view.VisualVariantPublished;
                state.CommittedDescriptor = view.CommittedDescriptor?.Copy();
            }
            //The original candidate has been processed even when its IDs did
            //not qualify a model publication. No general Fashion event is sent.
            state.HasPendingFashion = false;
        }
    }
}
