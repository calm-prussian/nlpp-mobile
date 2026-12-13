using System;

namespace LovePlus.Scenario
{
    /// <summary>Original43e050 private Relationship/Player-name projection and
    /// the independent fresh ItemMaster allocated by43dd44.</summary>
    public sealed class LovePlusCapsulePrivateRelationship
    {
        private readonly LovePlusRelationshipState[] friends;
        public ScenarioGameState State { get; }
        public LovePlusLoverModeState Lover { get; }
        //A fresh Process Master is allocated after association, independently
        //of the selected Relationship and Fashion inventory.
        public LovePlusLoverItemInventory ItemInventory { get; }
        public LovePlusLoverRelationshipReadContext Reads { get; }
        public bool IsKnownEmptySlot { get; }

        private LovePlusCapsulePrivateRelationship(int girl, ScenarioGameState state,
            LovePlusLoverModeState source, byte[] names, uint? oldGirl, int? oldType, uint oldLevel,
            LovePlusCoordinateAppearance selected)
        {
            friends = new LovePlusRelationshipState[3];
            var personalities = new LovePlusNativePersonalityState[3];
            for (var axis = 0; axis < 3; axis++)
            {
                var personality = LovePlusNativePersonalityState.CreateFriend((uint)axis);
                personality.SetAxesForType(oldGirl == (uint)axis ? oldType.Value : LovePlusFriendModeNativeRules.NaturalCharacterType((uint)axis));
                personality.ConfirmPending();
                personalities[axis] = personality;
                friends[axis] = axis == girl ? new LovePlusRelationshipState((uint)axis) :
                    new LovePlusRelationshipState((uint)axis, characterType: personality.kind, nativePersonality: personality);
                if (axis != girl) friends[axis].AddFeeling(-friends[axis].Feeling);
            }
            State = state;
            ItemInventory = LovePlusGiftItemMasterState.InitializeNewOwner(State,
                replacingCopiedRecords: source != null);
            var previousLover = oldGirl.HasValue ? source : null;
            Lover = LovePlusLoverModeState.CreateCapsuleProjection(girl, previousLover, personalities[girl], oldGirl == (uint)girl ? oldLevel : 0, selected);
            LovePlusLoverHerNameSession.RestoreGalleryNames(State, Lover, names);
            Reads = new LovePlusLoverRelationshipReadContext(Lover, axis => friends[axis]);
            IsKnownEmptySlot = source == null;
        }

        //Only a caller with a genuinely known empty native slot descriptor may
        //take this branch. Missing/corrupt portable files are never empty slots.
        public static LovePlusCapsulePrivateRelationship FromKnownEmptySlot(int girl, LovePlusCoordinateAppearance selected)
        {
            ValidateEntry(girl, selected);
            var state = new ScenarioGameState();
            //The known-empty path retains43dbdc's real Player+18 constructor:
            //3e3530 builds four3e0d14 records, each initialized to128.
            var abilities = new LovePlusPlayerAbilityState(state);
            abilities.InitializeOriginalDefaults();
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
            LovePlusLoverHerNameSession.InitializeNewPlayer(state);
            state.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, 0); //actual private U8 constructor.
            return new LovePlusCapsulePrivateRelationship(girl, state, null, new byte[3], null, null, 0, selected);
        }

        //Supplied owners must be the actual associated slot's selected native
        //Relationship/Player/bit/U8/TIME, not FileSelect's projected normal bank.
        public static LovePlusCapsulePrivateRelationship FromAssociatedOwners(int girl,
            ScenarioGameState sourceState, LovePlusLoverModeState source, LovePlusCoordinateAppearance selected)
        {
            ValidateEntry(girl, selected);
            if (sourceState == null || source == null) throw new ArgumentNullException();
            if (source.Availability == LovePlusLoverStateAvailability.NotStarted)
            {
                var friendNames = LovePlusLoverHerNameSession.CaptureEffectiveNames(sourceState, source);
                var friendState = ScenarioGameState.FromSnapshot(sourceState.CaptureSnapshot());
                return new LovePlusCapsulePrivateRelationship(girl, friendState, source, friendNames, null, null, 0, selected);
            }
            if (!source.HasNativeRecord || source.NativeMode != 2 && source.NativeMode != 3 || source.GirlId < 0 || source.GirlId > 2)
                throw new NotSupportedException("Associated Capsule native Relationship selection is unavailable.");
            if (!source.CharacterType.HasValue || !source.Friendship.HasValue || !source.RecordByte50.HasValue)
                throw new NotSupportedException("Associated Capsule type, experience or selected name is unknown.");
            var names = LovePlusLoverHerNameSession.CaptureEffectiveNames(sourceState, source);
            var level = (uint)LovePlusLoverFeelingTick.FriendshipLevel((uint)source.Friendship.Value);
            var state = ScenarioGameState.FromSnapshot(sourceState.CaptureSnapshot());
            return new LovePlusCapsulePrivateRelationship(girl, state, source, names, (uint)source.GirlId, source.CharacterType.Value, level, selected);
        }

        public LovePlusRelationshipState OrdinaryRecord(uint girl) => girl < 3 ? friends[girl] : throw new ArgumentOutOfRangeException(nameof(girl));

        private static void ValidateEntry(int girl, LovePlusCoordinateAppearance selected)
        {
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if (selected == null) throw new ArgumentNullException(nameof(selected));
            selected.ToNativeDescriptor();
        }
    }
}
