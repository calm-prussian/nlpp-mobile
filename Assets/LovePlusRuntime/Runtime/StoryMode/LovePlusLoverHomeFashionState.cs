using System;

namespace LovePlus.Scenario
{
    /// <summary>Home's actual runtime Fashion owner. Its constructor corresponds
    /// to4223c8, independently of the Unity renderer's previous visible outfit.
    /// Child Date/L+ tasks own their own Fashion and finish their own cleanup.</summary>
    public sealed class LovePlusLoverHomeFashionState
    {
        public uint Girl { get; }
        public uint Revision { get; private set; }
        public LovePlusLoverCasualCoordinate.Prepared Current { get; private set; }
        private LovePlusCoordinateAppearance temporary;
        private byte exposureGate6d;
        private byte exposureGate6e;
        private short exposureSelector50 = -1;

        public LovePlusLoverHomeFashionState(uint girl)
        {
            if (girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            Girl = girl;
        }
        public LovePlusLoverHomeFashionState Copy() => new LovePlusLoverHomeFashionState(Girl)
        {
            Revision = Revision, temporary = temporary?.Copy(), exposureGate6d = exposureGate6d,
            exposureGate6e = exposureGate6e, exposureSelector50 = exposureSelector50,
            Current = Current == null ? null : new LovePlusLoverCasualCoordinate.Prepared
            { Visible = Current.Visible.Copy(), Casual = Current.Casual?.Copy(), BodyStyle = Current.BodyStyle }
        };
        internal void Publish(LovePlusLoverHomeFashionState staged)
        {
            if (staged == null || staged.Girl != Girl) throw new ArgumentException();
            var copy = staged.Copy(); Current = copy.Current; temporary = copy.temporary;
            exposureGate6d = copy.exposureGate6d; exposureGate6e = copy.exposureGate6e;
            exposureSelector50 = copy.exposureSelector50; Revision = copy.Revision;
        }

        //Called only on the isolated RTC transaction; no renderer state is read.
        public void AdvanceTransaction(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime previous, DateTime now, uint elapsedDays, Func<uint, uint> random = null, int? effectiveDays = null)
        {
            if (lover == null || !lover.IsActive || lover.GirlId != Girl || !lover.CharacterType.HasValue ||
                !lover.Feeling.HasValue || lover.Appearance == null || lover.FashionRelationship == null || lover.Inventory?.secondaryOwned == null)
                throw new NotSupportedException("Original Home Fashion owners are unavailable.");
            var days = effectiveDays ?? (now.Date - previous.Date).Days;
            if (days <= 0) throw new ArgumentOutOfRangeException(nameof(now));
            RebuildDaily(state, lover, now, elapsedDays, days,
                previous.Month != now.Month || previous.Year != now.Year, true, true, random);
        }

        //4d1368 calls423d00(0,1,1), then419320(context2). Unlike positive
        //days it neither refreshes the leg time flags nor runs425748 afterwards.
        public void SynchronizeBackwardTransaction(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime target, uint elapsedDays, Func<uint, uint> random = null)
        {
            if (lover == null || !lover.IsActive || lover.GirlId != Girl || !lover.CharacterType.HasValue ||
                !lover.Feeling.HasValue || lover.Appearance == null || lover.FashionRelationship == null || lover.Inventory?.secondaryOwned == null)
                throw new NotSupportedException("Original Home Fashion owners are unavailable.");
            RebuildDaily(state, lover, target, elapsedDays, 0, true, false, false, random);
        }

        public void SynchronizeForwardTransaction(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime previous, DateTime target, uint elapsedDays, int? effectiveDays = null)
        {
            var days = effectiveDays ?? (target.Date - previous.Date).Days;
            if (days <= 0 || lover?.GirlId != Girl || lover.Appearance == null || lover.Inventory?.secondaryOwned == null)
                throw new NotSupportedException("Original forward synchronization Fashion owner is unavailable.");
            RebuildDaily(state, lover, target, elapsedDays, days,
                previous.Month != target.Month || previous.Year != target.Year, false, true, null);
        }

        private void RebuildDaily(ScenarioGameState state, LovePlusLoverModeState lover, DateTime now,
            uint elapsedDays, int days, bool seasonBoundary, bool updateLeg, bool refreshUnlock, Func<uint, uint> random)
        {
            //4d10b8 reads the already advanced statistics+24; it does not
            //query the root Clock elapsed value supplied for other operations.
            var leg = 0;
            if (updateLeg)
            {
                var progressDay = new LovePlusProgressDayCounterState(state).ReadNullable();
                if (LovePlusFriendTimeFlags.IsEnabledWithProgressDay(state, 0x0400000e, progressDay, 0, 0)) leg = 3;
                if (LovePlusFriendTimeFlags.IsEnabledWithProgressDay(state, 0x0400000f, progressDay, 0, 0)) leg = 2;
                if (LovePlusFriendTimeFlags.IsEnabledWithProgressDay(state, 0x04000010, progressDay, 0, 0)) leg = 1;
            }
            var completed = LovePlusLoverDateOutfitCompletion.Complete(lover.Appearance,
                lover.FashionRelationship, temporary, exposureGate6d, exposureGate6e, exposureSelector50, true);
            var owner = completed.Owner;
            owner.EnsureInitializedForFashion(Girl, (uint)lover.CharacterType.Value);
            LovePlusLoverCasualCoordinate.ResetPersistentDailyOwner(owner, state, days, seasonBoundary);
            if (updateLeg)
                owner.leg_kind_26a = unchecked((byte)leg);
            Func<int, bool> owns = id => lover.Inventory.TryReadSecondaryOwned(id, out var value)
                ? value : throw new NotSupportedException("Original private-clothing inventory is unavailable.");
            var charm = unchecked((short)new LovePlusPlayerAbilityState(state).Get(3));
            Current = LovePlusLoverCasualCoordinate.Prepare(Girl, 2, now, lover.CharacterType.Value,
                lover.Feeling.Value, owner, completed.Relationship, owns,
                lover.Inventory.ReadDateAccessoryOwnership, random ?? state.NextRandom, 1, charm);
            //425748(owner,0,flags): all three heroine-specific selectors map
            //to the same72cd8c table index0. No mail-history owner is supplied.
            if (refreshUnlock && (state.ReadBitFlag(0x94003a46) != 0 || state.ReadBitFlag(0x8b003aa8) != 0 || state.ReadBitFlag(0x81003a32) != 0))
            {
                if (!owner.display_accessory_unlock_328.HasValue)
                    throw new NotSupportedException("Original display-accessory unlock bank is unavailable.");
                owner.display_accessory_unlock_328 |= 1u;
            }
            lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
            { Owner = owner, Relationship = completed.Relationship });
            temporary = null; exposureGate6d = exposureGate6e = 0; exposureSelector50 = -1;
            Revision++;
        }
    }
}
