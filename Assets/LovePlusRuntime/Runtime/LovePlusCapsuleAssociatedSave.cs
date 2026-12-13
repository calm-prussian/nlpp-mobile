using System;

namespace LovePlus.Scenario
{
    /// <summary>43daf0 normal Profile/Player plus shared Relationship/flags/TIME.</summary>
    public sealed class LovePlusCapsuleAssociatedSave
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverModeState lover;
        public int Slot { get; }
        public bool HasSave { get; }
        public LovePlusPlayerProfile Profile { get; }
        public DateTime? ProfileDate { get; }
        //Independent normal Profile+34. Missing legacy history is not inferred
        //from current/entry Lover or the selected Retrospect relationship.
        public uint? ProfileGirl { get; }
        public int? BirthYear => HasSave ? (int?)null : 2000;
        public int BirthMonth => HasSave ? Profile.BirthMonth : 1;
        public int BirthDay => HasSave ? Profile.BirthDay : 1;

        public static LovePlusCapsuleAssociatedSave CreateUnassociatedPreview() => new LovePlusCapsuleAssociatedSave(-1);

        internal LovePlusCapsuleAssociatedSave(int slot)
        {
            Slot = slot;
            ProfileGirl = uint.MaxValue;
            //The actual750290/75b50c date initialization precedes3e3fd8;
            //raw0 in an uninitialized component is not the game's default.
            ProfileDate = new DateTime(1900, 1, 1);
        }

        internal LovePlusCapsuleAssociatedSave(int slot, LovePlusSaveDocument document)
        {
            Slot = slot;
            //Native sections2/3 remain normal even when section18/Retrospect
            //was the last active bank. The other queried sections are shared.
            var loaded = LovePlusSaveCodec.RestoreFileSelectInformation(document);
            Profile = LovePlusPlayerProfile.FromSnapshot(loaded.StoryMode.Profile.CaptureSnapshot());
            ProfileDate = loaded.Progression.ProfileNativeDate;
            ProfileGirl = loaded.Progression.ProfileGirl;
            state = ScenarioGameState.FromSnapshot(loaded.ScenarioState.CaptureSnapshot());
            lover = loaded.Progression.LoverMode;
            HasSave = true;
        }

        public LovePlusCapsulePrivateRelationship CreateRelationship(int girl, LovePlusCoordinateAppearance selected) =>
            HasSave ? LovePlusCapsulePrivateRelationship.FromAssociatedOwners(girl, state, lover, selected) :
                LovePlusCapsulePrivateRelationship.FromKnownEmptySlot(girl, selected);

        //43dd44 creates a new Fashion with this normal Relationship before
        //43e050 resets it. Never borrow the active player's Fashion/Style.
        public LovePlusCoordinateAppearance CaptureFashion(uint girl, int background, bool filter,
            Func<uint, LovePlusLoverAppearanceState, LovePlusLoverFashionRelationship, LovePlusCoordinateAppearance> capture)
        {
            if (girl >= 3 || background != 0x8b || filter) throw new ArgumentOutOfRangeException();
            if (!HasSave || ProfileGirl != girl || lover == null ||
                (lover.Availability != LovePlusLoverStateAvailability.NotStarted &&
                 (!lover.HasNativeRecord || lover.NativeMode != 2 && lover.NativeMode != 3)))
                throw new InvalidOperationException("The actual associated Capsule Fashion relationship is unavailable.");
            if (capture == null) throw new ArgumentNullException(nameof(capture));
            //421f7c first uses72693c, which selects a Lover only in mode2.
            //Mode3 retains its saved Style for later43e050, but the freshly
            //constructed Fashion here has no Lover and uses ordinary defaults.
            var selected = lover.NativeMode == 2 && lover.GirlId == girl;
            LovePlusLoverAppearanceState appearance = null;
            LovePlusLoverFashionRelationship relationship = null;
            if (selected)
            {
                if (lover.Appearance?.casual_descriptor_0c == null || lover.FashionRelationship == null || !lover.CharacterType.HasValue)
                    throw new InvalidOperationException("Associated Capsule Style inputs are unknown.");
                appearance = lover.Appearance.Copy();
                relationship = lover.FashionRelationship.Copy();
                appearance.EnsureInitializedForFashion(girl, checked((uint)lover.CharacterType.Value));
            }
            var result = capture(girl, appearance, relationship) ??
                throw new InvalidOperationException("Associated Capsule Fashion returned no descriptor.");
            result.ToNativeDescriptor();
            //Only the private associated root receives native lazy/display
            //effects. A failed projection cannot publish a partial Style.
            if (selected) lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                { Owner = appearance, Relationship = relationship });
            return result.Copy();
        }

        public void BindScriptInputs(ScenarioRuntime runtime, DateTime clock)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            runtime.BindScriptClock(clock);
            if (!BirthYear.HasValue)
            {
                //A portable month/day pair does not prove the original raw
                //birthday year consumed by3a730c. Fail only if747 needs it.
                runtime.UniqueRandomSeed = () => throw new NotSupportedException("Associated Capsule raw birthday year is unknown.");
                return;
            }
            var seed = new ScenarioUniqueRandom.Seed(clock, BirthMonth, BirthDay);
            runtime.UniqueRandomSeed = () => seed;
        }

        public void InitializeText(LovePlusCapsulePrivateRelationship context,
            LovePlusLoverDateTextScope scope, LovePlusFriendMailTextCatalog text, DateTime clock,
            LovePlusPlayerProfile nameProfile = null)
        {
            if (context == null || scope == null || text == null) throw new ArgumentNullException();
            if (HasSave)
                LovePlusLoverScriptNameText.Initialize(context.State, context.Lover, nameProfile ?? Profile, text,
                    scope.SetNativeSlot, scope.SetNativeSlotUnavailable, true);
            else
            {
                var family = nameProfile?.FamilyName ?? text.Resolve(0x718a, 2);
                var given = nameProfile?.GivenName ?? text.Resolve(0x718a, 3);
                LovePlusLoverScriptNameText.InitializeProfileText(context.State, family, given, true, true,
                    text, scope.SetNativeSlot, scope.SetNativeSlotUnavailable);
                if (!LovePlusLoverPlayerNameSession.TryReadPronunciation(context.State, 0, out var code))
                    throw new InvalidOperationException("Known-empty Capsule Player constructor has no calling code.");
                scope.SetNativeSlot(4, text.ResolvePlayerCallingName(family, given, nameProfile?.FamilyNameReading ?? text.Resolve(0x718a, 4),
                    nameProfile?.GivenNameReading ?? text.Resolve(0x718a, 5), 0, 0, code));
                scope.SetNativeSlotUnavailable(5);
                for (var girl = 0; girl < 3; girl++)
                {
                    var name = LovePlusLoverHerNameSession.ReadName(context.State, context.Lover, girl);
                    var label = text.Resolve((ushort)(0x202 + girl), name);
                    scope.SetNativeSlot(6 + girl, label);
                    if (girl == context.Lover.GirlId) scope.SetNativeSlot(9, label);
                }
            }
            var rawClock = LovePlusLoverDateStageRules.Clock.FromDateTime(clock);
            rawClock.weekday = 0;
            scope.SetStageClock(rawClock);
        }
    }
}
