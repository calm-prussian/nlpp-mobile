using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController
    {
        //The caller sets the actual activity mode before419320. All calendar,
        //relationship and RNG inputs belong to the selected Home descriptor.
        public LovePlusCoordinateAppearance PrepareYouthEntry(uint girl, long? nativeClock,
            LovePlusProgressionState progression, ScenarioGameState game) =>
            PrepareActivityCasualOutfit(girl,
                nativeClock.HasValue && LovePlusCapsuleHistory.TryDecodeClock(nativeClock.Value, out var clock)
                    ? clock : (DateTime?)null, progression, game);

        //Home Youth and L+ both run context2 against the actual activity mode.
        //The returned filter0 descriptor does not consume additional randomness.
        public LovePlusCoordinateAppearance PrepareActivityCasualOutfit(uint girl, DateTime? activityClock,
            LovePlusProgressionState progression, ScenarioGameState game)
        {
            if (progression == null || game == null) throw new ArgumentNullException();
            var state = RequireState(girl);
            var rootLover = progression.LoverMode;
            var lover = rootLover.HasNativeRecord && rootLover.NativeMode == 2 && rootLover.GirlId == girl ? rootLover : null;
            if (lover != null && lover.Appearance == null)
                throw new NotSupportedException("Activity Lover appearance is unknown.");
            //Native lock is checked before date expansion or costume RNG.
            if (state.LockMode != 0) return CaptureUnfilteredCoordinateAppearance(girl, lover?.Appearance);
            if (!activityClock.HasValue)
                throw new NotSupportedException("Activity clock cannot be expanded for Fashion.");
            var clock = activityClock.Value;
            if (lover == null)
            {
                var date = new LovePlusOriginalCalendarDate(clock.Year, clock.Month, clock.Day, LovePlusOriginalCalendarDateSeed.Id);
                var friend = progression.Relationship(girl);
                Coordinate(2, girl, new LovePlusFashionCoordinateEnvironment
                {
                    CurrentDate = () => date, CurrentHour = () => clock.Hour,
                    CurrentState = () => game, NextRandom = game.NextRandom,
                    CurrentLoverGirl = () => -1, CurrentLoverAppearance = _ => null,
                    CurrentCharacterType = _ => friend.CharacterType,
                    CurrentRuntimeKind = _ => LovePlusGirlFeelingRules.Level(friend.CharacterType, friend.Feeling),
                    CurrentBackground = () => 0,
                    FriendStoryStage = axis => LovePlusFriendContactMailResolver.QualificationKind(game, (int)axis)
                });
                return CaptureUnfilteredCoordinateAppearance(girl, null);
            }
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue || lover.FashionRelationship == null)
                throw new NotSupportedException("Youth selected Lover style inputs are unknown.");
            var appearance = lover.Appearance.Copy(); var relationship = lover.FashionRelationship.Copy();
            var before = game.CaptureRandomState();
            var preview = ScenarioGameState.FromSnapshot(new ScenarioGameStateSnapshot { globals = new uint[1], random_state_words = before });
            var draws = new List<KeyValuePair<uint, uint>>();
            uint Random(uint bound)
            { var value = preview.NextRandom(bound); draws.Add(new KeyValuePair<uint, uint>(bound, value)); return value; }
            var prepared = LovePlusLoverCasualCoordinate.Prepare(girl, 2, clock,
                lover.CharacterType.Value, lover.Feeling.Value, appearance, relationship,
                item => lover.Inventory != null && lover.Inventory.TryReadSecondaryOwned(item, out var owned) ? owned :
                    throw new NotSupportedException("Youth clothing inventory is unknown."),
                item => (lover.Inventory ?? throw new NotSupportedException("Youth accessory inventory is unknown.")).ReadDateAccessoryOwnership(item),
                Random, CaptureEquipment(girl), unchecked((short)new LovePlusPlayerAbilityState(game).Get(3)),
                state.CoordinateHistory.Casual, game.ReadU8Flag(0x0400083b) != 0, state.ActivityMode.Value,
                state.CoordinateHistory.Temporary,state.SuntanOverride,state.SuntanOverrideStrength);
            var captured = LovePlusVisibleFashion.PrepareLover(girl, prepared.Visible, 0, state.ActivityMode.Value,
                state.CoatEquip, state.OuterEquip, database, appearance, filterBackground: false);
            //Late unknown inputs fail on the private four-word stream. Commit
            //the same native draws only after all required fields were read.
            if (!game.CaptureRandomState().SequenceEqual(before)) throw new InvalidOperationException("Youth RNG changed during preparation.");
            foreach (var draw in draws)
                if (game.NextRandom(draw.Key) != draw.Value) throw new InvalidOperationException("Youth RNG plan changed.");
            lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit { Owner = appearance, Relationship = relationship });
            ApplyScheduledCasualOutfit(girl, 2, prepared);
            return captured;
        }
    }
}
