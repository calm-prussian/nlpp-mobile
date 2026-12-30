using System;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController
    {
        private object scriptItemMaskManager;
        private LovePlusFashionItemMaskState scriptItemMask;

        internal LovePlusFashionItemMaskState SelectScriptItemMaskOwner(object manager)
        {
            scriptItemMaskManager = manager;
            return scriptItemMask = LovePlusFashionDisplayCommands.ItemMaskForManager(manager);
        }

        internal void ReleaseScriptItemMaskOwner(object manager)
        {
            if (ReferenceEquals(scriptItemMaskManager, manager)) SelectScriptItemMaskOwner(null);
        }

        internal bool IsCoordinateLocked(uint girl) => (RequireState(girl).LockMode & 0xffu) != 0;

        internal LovePlusCoordinateAppearance CaptureLplusTemporary(uint girl) =>
            RequireState(girl).CoordinateHistory.Temporary?.Copy();

        // 0x419428..0x41aa14: execute a fixed Lover coordinate composition
        // (5, 7, 11, 19, 20, 21, 24, 25) through the full native Lover pipeline:
        // ordinary appearance rebuild (0x41ec18), fixed slot assignment (0x41d3ec),
        // common tail (0x419ee8: accessories, seasonal defaults, SpecialHair,
        // ConstrainToSchool, cloth implicit items), and casual cache commit.
        internal bool ApplyLoverFixedCoordinate(ScenarioRuntime runtime, LovePlusLoverModeState lover, byte kind, uint girl,
            Func<int, bool> owns, Func<int, bool> ownsSpecial)
        {
            if (lover == null || !lover.IsActive || lover.GirlId != girl ||
                lover.Appearance == null || lover.FashionRelationship == null ||
                !lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                return false;
            InitializeCharacter(girl);
            var state = RequireState(girl);
            if (coordinateResolver == null)
                throw new InvalidOperationException("LovePlus Fashion coordinate resolver is not initialized.");

            var inputs = coordinateEnvironment.ForScript(runtime);
            inputs.CurrentLoverGirl = () => lover.GirlId;
            inputs.CurrentRuntimeKind = selectedGirl => lover.GirlId == selectedGirl
                ? LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value)
                : coordinateEnvironment.CurrentRuntimeKind?.Invoke(selectedGirl);
            var result = coordinateResolver.Resolve(girl, kind, state.LockMode, inputs, state.Mp3Equip, state.CoordinateHistory);
            if (result.Locked) return true;
            if (!result.Resolved) return false;

            var clock = runtime.ScriptInputClock ??
                throw new InvalidOperationException("Script fixed coordinate requires the actual Process clock.");
            var personality = lover.CharacterType.Value;
            var feeling = lover.Feeling.Value;
            var charm = unchecked((short)new LovePlusPlayerAbilityState(runtime.GameState).Get(3));
            var activityMode = ReadActivityAppearanceMode(girl);
            var specialEvent = runtime.GameState.ReadU8Flag(0x0400083b) != 0;
            var specialRestore = specialEvent && runtime.GameState.ReadU8Flag(0x0400083c) != 0;
            var background = LovePlusNativeLocationCoordinate.NormalizeBackground(
                LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime));

            var owner = lover.Appearance.Copy();
            var relationship = lover.FashionRelationship.Copy();
            owner.EnsureInitializedForFashion(girl, checked((uint)personality));
            var entryCasual = state.CoordinateHistory.Casual;
            var casual = (entryCasual ?? owner.casual_descriptor_0c ?? new LovePlusCoordinateAppearance()).Copy();
            var temporary = state.CoordinateHistory.Temporary;
            var ordinary = LovePlusLoverOrdinaryAppearance.Rebuild(girl, owner, relationship,
                unchecked((byte)state.Mp3Equip), state.SuntanOverride, state.SuntanOverrideStrength);
            var selected = ordinary.Appearance;
            var clothes = temporary ?? casual;
            Array.Copy(clothes.Cloth, selected.Cloth, 4);
            Array.Copy(clothes.Variants, selected.Variants, 4);
            if (temporary != null)
            {
                selected.Hair = temporary.Hair;
                selected.Color = (uint[])temporary.Color.Clone();
                selected.ColorKind = temporary.ColorKind;
                selected.HairVariant = unchecked((ushort)relationship.value_70);
            }
            var initialHair = selected.Hair;
            var initialBodyStyle = LovePlusLoverDateAccessories.GetBody(girl, selected.Cloth[0])?.style ?? -1;

            RestoreCoordinateAppearance(state, girl, selected);
            state.BodyField05 = unchecked((sbyte)initialBodyStyle);
            foreach (var assignment in result.Assignments)
            {
                ApplyCoordinateAssignment(state, girl, assignment.Slot, assignment.Selector, assignment.Variant);
                LovePlusScriptClothingSeen.Record(owner, girl, unchecked((int)assignment.Selector), checked((byte)assignment.Variant));
            }
            var assigned = CaptureCoordinateAppearance(girl);
            var bodyStyle = (int)state.BodyField05;
            // 0x419a4c..0x419c84: school flag (owner+0x89 == 1) is set for 11, 19, 20, 21.
            var school = kind == 11 || kind == 19 || kind == 20 || kind == 21;
            var restoreAccessories = temporary ?? entryCasual ?? (specialRestore ? casual : null);
            var coordinate = LovePlusLoverDateCoordinate.Complete(girl, kind, assigned, initialHair, bodyStyle,
                clock.Month, personality, LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling),
                charm, activityMode, background, owner, owns, ownsSpecial, runtime.GameState.NextRandom,
                restoreAccessories, school: school, specialEvent: specialEvent);
            if (temporary == null)
            {
                if (!school) casual.CopyItemsFrom(coordinate.SnapshotItems);
                owner.casual_descriptor_0c = casual.Copy();
            }
            coordinate.Temporary = temporary?.Copy();

            lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                { Owner = owner, Relationship = relationship });
            RestoreCoordinateAppearance(state, girl, coordinate.Appearance);
            state.BodyField05 = unchecked((sbyte)bodyStyle);
            state.CoordinateContext = kind;
            state.CoordinateHistory.Casual = casual.Copy();
            ObservePreparedFashionFeedback(state, coordinate, kind);
            state.HasCloth = coordinate.Appearance.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            state.VisualVariantPublished = false;
            PublishAppearanceState(girl, state);
            return true;
        }

        internal void CoordinateFromScript(ScenarioRuntime runtime, LovePlusLoverModeState lover, byte kind, uint girl)
        {
            var inputs = coordinateEnvironment.ForScript(runtime);
            inputs.CurrentLoverGirl = () => lover.IsActive ? lover.GirlId : -1;
            inputs.CurrentRuntimeKind = selectedGirl => lover.IsActive && lover.GirlId == selectedGirl &&
                lover.CharacterType.HasValue && lover.Feeling.HasValue
                    ? LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value)
                    : coordinateEnvironment.CurrentRuntimeKind?.Invoke(selectedGirl);
            Coordinate(kind, girl, inputs);
        }

        internal void ApplyScriptSchoolSwimsuit(ScenarioRuntime runtime, LovePlusLoverModeState lover, uint girl)
        {
            var clock = runtime.ScriptInputClock ??
                throw new InvalidOperationException("Script school swimsuit requires the actual Process clock.");
            var background = LovePlusNativeLocationCoordinate.NormalizeBackground(
                LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime));
            ApplyLplusSchoolCoordinate(girl, clock, background, lover, runtime.GameState, activityMode: 0);
        }

        // 0x1f3664 -> 0x419320 case 6 -> 0x41cecc: L+ sleeping/waking/Sunday-breakfast
        // homewear/nightwear pipeline, staged into Fashion before GirlTask cache compare.
        public void ApplyLplusSchoolCoordinate(uint girl, DateTime clock, int background,
            LovePlusLoverModeState lover, ScenarioGameState nativeState, byte? activityMode = null)
        {
            InitializeCharacter(girl);
            var state = RequireState(girl);
            var effectiveActivityMode = activityMode ?? ReadActivityAppearanceMode(girl);
            var prepared = LovePlusLoverSwimsuit.PrepareSchool(girl, clock,
                LovePlusNativeLocationCoordinate.NormalizeBackground(background), lover, nativeState, database,
                unchecked((byte)state.Mp3Equip), state.CoordinateHistory.Temporary, state.CoordinateHistory.Casual,
                state.SuntanOverride, state.SuntanOverrideStrength, effectiveActivityMode);
            lover.ApplyPreparedDateAppearance(prepared);
            RestoreCoordinateAppearance(state, girl, prepared.Coordinate.Appearance);
            state.BodyField05 = (sbyte)prepared.Clothing.BodyStyle;
            state.CoordinateContext = 6;
            state.CoordinateHistory.Casual = prepared.Casual;
            state.FashionFeedback.context = 6;
            state.HasCloth = true;
            state.HasPendingFashion = true;
            state.VisualVariantPublished = false;
        }

        // 0x1f3664 -> 0x419320 fixed Lover contexts (11, 19, 21, etc.) staged for L+ GirlTask cache.
        public bool ApplyLplusFixedCoordinate(uint girl, byte kind, DateTime clock, int background,
            LovePlusLoverModeState lover, ScenarioGameState nativeState)
        {
            if (lover == null || !lover.IsActive || lover.GirlId != girl ||
                lover.Appearance == null || lover.FashionRelationship == null ||
                !lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                return false;
            InitializeCharacter(girl);
            var state = RequireState(girl);
            if (coordinateResolver == null)
                throw new InvalidOperationException("LovePlus Fashion coordinate resolver is not initialized.");

            var date = LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(clock);
            var inputs = new LovePlusFashionCoordinateEnvironment
            {
                CurrentDate = () => date,
                CurrentState = () => nativeState,
                CurrentLoverGirl = () => lover.GirlId,
                CurrentCharacterType = selectedGirl => selectedGirl == girl
                    ? lover.CharacterType.Value
                    : coordinateEnvironment.CurrentCharacterType?.Invoke(selectedGirl) ?? 0,
                CurrentRuntimeKind = selectedGirl => selectedGirl == girl
                    ? LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value)
                    : coordinateEnvironment.CurrentRuntimeKind?.Invoke(selectedGirl),
                CurrentLoverAppearance = selectedGirl => selectedGirl == girl
                    ? lover.Appearance
                    : coordinateEnvironment.CurrentLoverAppearance?.Invoke(selectedGirl),
                NextRandom = nativeState.NextRandom,
                CurrentBackground = () => background,
                CurrentResolvedBackground = () => LovePlusNativeLocationCoordinate.NormalizeBackground(background),
                CurrentHour = () => clock.Hour,
                IsLplusActive = () => true,
            };
            var result = coordinateResolver.Resolve(girl, kind, state.LockMode, inputs, state.Mp3Equip, state.CoordinateHistory);
            if (result.Locked) return true;
            if (!result.Resolved) return false;

            Func<int, bool> owns = lover.Inventory == null
                ? (Func<int, bool>)(_ => false)
                : item => lover.Inventory.TryReadSecondaryOwned(item, out var owned)
                    ? owned
                    : throw new InvalidOperationException("Original L+ fixed-coordinate inventory is unavailable.");
            Func<int, bool> ownsSpecial = lover.Inventory == null
                ? (Func<int, bool>)(_ => false)
                : lover.Inventory.ReadDateAccessoryOwnership;

            var personality = lover.CharacterType.Value;
            var feeling = lover.Feeling.Value;
            var charm = unchecked((short)new LovePlusPlayerAbilityState(nativeState).Get(3));
            var activityMode = ReadActivityAppearanceMode(girl);
            var specialEvent = nativeState.ReadU8Flag(0x0400083b) != 0;
            var specialRestore = specialEvent && nativeState.ReadU8Flag(0x0400083c) != 0;
            var normalizedBg = LovePlusNativeLocationCoordinate.NormalizeBackground(background);

            var owner = lover.Appearance.Copy();
            var relationship = lover.FashionRelationship.Copy();
            owner.EnsureInitializedForFashion(girl, checked((uint)personality));
            var entryCasual = state.CoordinateHistory.Casual;
            var casual = (entryCasual ?? owner.casual_descriptor_0c ?? new LovePlusCoordinateAppearance()).Copy();
            var temporary = state.CoordinateHistory.Temporary;
            var ordinary = LovePlusLoverOrdinaryAppearance.Rebuild(girl, owner, relationship,
                unchecked((byte)state.Mp3Equip), state.SuntanOverride, state.SuntanOverrideStrength);
            var selected = ordinary.Appearance;
            var clothes = temporary ?? casual;
            Array.Copy(clothes.Cloth, selected.Cloth, 4);
            Array.Copy(clothes.Variants, selected.Variants, 4);
            if (temporary != null)
            {
                selected.Hair = temporary.Hair;
                selected.Color = (uint[])temporary.Color.Clone();
                selected.ColorKind = temporary.ColorKind;
                selected.HairVariant = unchecked((ushort)relationship.value_70);
            }
            var initialHair = selected.Hair;
            var initialBodyStyle = LovePlusLoverDateAccessories.GetBody(girl, selected.Cloth[0])?.style ?? -1;

            RestoreCoordinateAppearance(state, girl, selected);
            state.BodyField05 = unchecked((sbyte)initialBodyStyle);
            foreach (var assignment in result.Assignments)
            {
                ApplyCoordinateAssignment(state, girl, assignment.Slot, assignment.Selector, assignment.Variant);
                LovePlusScriptClothingSeen.Record(owner, girl, unchecked((int)assignment.Selector), checked((byte)assignment.Variant));
            }
            var assigned = CaptureCoordinateAppearance(girl);
            var bodyStyle = (int)state.BodyField05;
            var school = kind == 11 || kind == 19 || kind == 20 || kind == 21;
            var restoreAccessories = temporary ?? entryCasual ?? (specialRestore ? casual : null);
            var coordinate = LovePlusLoverDateCoordinate.Complete(girl, kind, assigned, initialHair, bodyStyle,
                clock.Month, personality, LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling),
                charm, activityMode, normalizedBg, owner, owns, ownsSpecial, nativeState.NextRandom,
                restoreAccessories, school: school, specialEvent: specialEvent);
            if (temporary == null)
            {
                if (!school) casual.CopyItemsFrom(coordinate.SnapshotItems);
                owner.casual_descriptor_0c = casual.Copy();
            }
            coordinate.Temporary = temporary?.Copy();

            lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                { Owner = owner, Relationship = relationship });
            RestoreCoordinateAppearance(state, girl, coordinate.Appearance);
            state.BodyField05 = unchecked((sbyte)bodyStyle);
            state.CoordinateContext = kind;
            state.CoordinateHistory.Casual = casual.Copy();
            ObservePreparedFashionFeedback(state, coordinate, kind);
            state.HasCloth = coordinate.Appearance.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            state.VisualVariantPublished = false;
            return true;
        }

        //41b724/41d3ec writes pending slots. The script's actual native33/on
        //owns model publication; this command does not open a new UI.
        public void ApplyFashionShowClothing(uint girl, int slot, short selector, byte variant)
        {
            InitializeCharacter(girl);
            var state = RequireState(girl);
            ApplyCoordinateAssignment(state, girl, slot, unchecked((uint)selector), variant);
            if (slot == 3) ApplySlotThreeBodyFallback(state, girl,
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl), slot);
        }

        public void ApplyFashionShowHair(uint girl, short selector, int family, int style)
        {
            InitializeCharacter(girl);
            if (database == null || !database.TryResolveHair(LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                (uint)style, (uint)family, out var hair) || hair.Selector != (uint)selector)
                throw new InvalidOperationException("The original hair show FSP is unavailable: " + selector);
            var state = RequireState(girl);
            //42205c writes+34 and shared+6f only. In particular, it preserves
            //the input fields, hair variant, color, tan and saved preferences.
            state.HairSelector = (uint)selector;
            state.HairResolution = hair;
            state.HasPendingFashion = true;
            state.VisualVariantPublished = false;
        }

        public void ApplyFashionShowSchoolFallback(uint girl, DateTime clock,
            LovePlusLoverModeState lover, ScenarioGameState nativeState)
        {
            var appearance = LovePlusDramaHair.AcquireLover(girl, lover) ??
                throw new NotSupportedException("Fashion show school fallback needs its actual Lover Style.");
            if (!lover.CharacterType.HasValue || lover.Inventory == null || nativeState == null)
                throw new NotSupportedException("Fashion show school fallback owners are unknown.");
            var state = RequireState(girl);
            var selected = CaptureCoordinateAppearance(girl);
            LovePlusLoverMeetingCoordinate.SelectTitleSchool(girl, clock, lover.CharacterType.Value,
                unchecked((byte)state.Mp3Equip), selected, appearance,
                item => lover.Inventory.TryReadSecondaryOwned(item, out var owns) ? owns :
                    throw new NotSupportedException("Fashion show fallback inventory ownership is unknown."),
                nativeState.ReadU8Flag(0x0400083b) != 0);
            for (var slot = 0; slot < 4; slot++)
                ApplyCoordinateAssignment(state, girl, slot, unchecked((uint)selected.Cloth[slot]), selected.Variants[slot]);
            ApplySlotThreeBodyFallback(state, girl, LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl), 3);
        }
    }
}
