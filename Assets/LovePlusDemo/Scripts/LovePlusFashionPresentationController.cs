using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>
    /// Preserves the original per-girl fashion state and resolves script selectors
    /// through the recovered FSP/package contract. Set commands update pending
    /// composition slots; the original on command commits the assembled state.
    /// </summary>
    public sealed partial class LovePlusFashionPresentationController : MonoBehaviour, IScenarioFashionSink,
        IScenarioCapturedPresentBoxFashionSink, IScenarioFashionOffCleanupSink
    {
        private sealed class CharacterState
        {
            public uint ClothSelector;
            public uint ClothVariant;
            public readonly uint?[] ClothSlotSelectors = new uint?[4];
            public readonly uint[] ClothSlotVariants = new uint[4];
            public readonly LovePlusFashionResolution[] ClothSlots =
                new LovePlusFashionResolution[4];
            public readonly uint?[] ItemSlots = new uint?[7];
            public readonly uint?[] GeneratedItemSlots = new uint?[3];
            public readonly LovePlusCoordinateHistory CoordinateHistory = new LovePlusCoordinateHistory();
            public RawView FashionFeedback;
            public LovePlusCoordinateAppearance PendingArchivedPresentation;
            public sbyte BodyField05 = -1;
            public uint? HairFieldOne;
            public uint? HairFieldTwo;
            public uint? HairSelector;
            public uint HairVariant;
            public byte ColorKind;
            public LovePlusFashionResolution HairResolution;
            public readonly uint[] HairColor = new uint[3];
            public uint SuntanMode;
            public uint? SuntanStrength;
            //Independent Fashion+85/+86 inputs. Restoring a computed
            //descriptor must not turn its resulting skin into an override.
            public sbyte SuntanOverride = -1;
            public byte SuntanOverrideStrength;
            public uint CoordinateContext;
            public uint LockMode;
            public readonly LovePlusFashionActivityMode ActivityMode = new LovePlusFashionActivityMode();
            // 0x422418..0x422424: owner construction enables MP3 and outer.
            // Explicit equip commands may change them before initialization.
            public uint Mp3Equip = 1;
            public uint CoatEquip;
            public uint OuterEquip = 1;
            public bool PresentBoxInitialized;
            public uint? PresentBoxItemSelector;
            public bool HasCloth;
            public bool HasCommittedFashion;
            public bool HasPendingFashion;
            public bool VisualVariantPublished;
            public bool HasInitialAppearance;
            public LovePlusLplusActivityProps LplusActivityProps;
            //Only an ephemeral L+ publication view sets this; never stored on
            //the live Fashion owner or reused for later script commands.
            public LovePlusCoordinateAppearance DirectPublishedAppearance;
            public LovePlusCoordinateAppearance CommittedDescriptor;
        }

        private readonly CharacterState[] states =
        {
            new CharacterState(), new CharacterState(), new CharacterState()
        };
        private LovePlusFashionDocument database;
        internal LovePlusFashionDocument Database => database;
        private LovePlusFashionCoordinateResolver coordinateResolver;
        private LovePlusFashionCoordinateEnvironment coordinateEnvironment =
            LovePlusFashionCoordinateEnvironment.PortableDefault();
        private Action<bool> setAllocatedPresentBoxVisible;
        private Func<uint, bool> isAllocatedPresentBoxVisible;

        internal void BindPresentBoxPresentation(Action<bool> setVisible, Func<uint, bool> isVisible)
        {
            setAllocatedPresentBoxVisible = setVisible;
            isAllocatedPresentBoxVisible = isVisible;
        }

        private bool IsPresentBoxVisible(uint girl) => isAllocatedPresentBoxVisible?.Invoke(girl) == true;

        public event Action<LovePlusFashionResolution> VisualVariantRequested;
        public event Action<LovePlusFashionVisualState> VisualStateRequested;
        public event Action<LovePlusCommittedFashionState> FashionCommitted;
        public event Action<LovePlusFashionAppearanceState> AppearanceChanged;
        public event Action<LovePlusFashionItemVisualState>
            ItemVisualStateRequested;

        public void Initialize(LovePlusFashionDocument fashionDatabase)
        {
            database = fashionDatabase ?? throw new ArgumentNullException(nameof(fashionDatabase));
            coordinateResolver = new LovePlusFashionCoordinateResolver(database);
        }

        public void SetCoordinateEnvironment(
            LovePlusFashionCoordinateEnvironment environment)
        {
            coordinateEnvironment = environment ??
                throw new ArgumentNullException(nameof(environment));
        }

        public void InitializeCharacter(uint girlAxis) =>
            InitializeCharacterState(RequireState(girlAxis), girlAxis, logInitialAppearance: true);

        private void InitializeCharacterState(CharacterState state, uint girlAxis, bool logInitialAppearance)
        {
            if (state.HasInitialAppearance)
            {
                return;
            }
            if (database == null ||
                !database.TryGetInitialAppearance(girlAxis, out var appearance) ||
                !database.TryGetFashionHairDefault(
                    girlAxis,
                    out var hairDefault))
            {
                throw new InvalidOperationException(
                    $"LovePlus initial appearance is missing for story girl {girlAxis}.");
            }

            // The original base hair is acquired directly by the character
            // loader, outside the Fashion selector table. Keep the original
            // lazy Fashion tuple ready for a later partial hair command, but
            // do not turn it into a visible selector during startup.
            state.HairFieldOne =
                checked((uint)hairDefault.hair_lookup_field_02);
            state.HairFieldTwo =
                checked((uint)hairDefault.hair_lookup_field_04);
            state.HairSelector = null;
            state.HairResolution = null;
            for (var index = 0; index < state.HairColor.Length; index++)
            {
                state.HairColor[index] =
                    checked((uint)appearance.hair_color_rgb[index]);
            }
            state.HasInitialAppearance = true;
            InitializeFashionFeedbackRaw(state);
            if (logInitialAppearance)
            {
                Debug.Log(
                    "LOVEPLUS_FASHION_INITIAL_APPEARANCE: " +
                    $"storyGirl={girlAxis}, presentationAxis={appearance.character_axis}, " +
                    $"hairFields=[{appearance.hair_lookup_field_02}," +
                    $"{appearance.hair_lookup_field_04}], " +
                    $"hairColor=[{string.Join(",", state.HairColor)}], " +
                    "hairSelector=preserve-base, " +
                    $"hairModel={appearance.hair_model_base}, " +
                    $"fashionFallback={hairDefault.hair_selector}/" +
                    $"{hairDefault.hair_model_base}", this);
            }
        }

        public void ResetCharacter(uint girlAxis)
        {
            if (girlAxis >= states.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(girlAxis), $"LovePlus girl axis must be 0..2, received {girlAxis}.");
            }
            states[girlAxis] = new CharacterState();
            InitializeCharacter(girlAxis);
            Debug.Log(
                $"LOVEPLUS_FASHION_CHARACTER_RESET: storyGirl={girlAxis}",
                this);
        }

        public void ResetAllCharacters()
        {
            for (var girlAxis = 0; girlAxis < states.Length; girlAxis++)
            {
                ResetCharacter(checked((uint)girlAxis));
            }
        }

        public void ResetTransientEquipment()
        {
            // Match native Fashion owner constructor (0x422418..0x422424):
            // each independent Friend Mode scenario starts with MP3=1, Coat=0, Outer=1.
            for (var girlAxis = 0; girlAxis < states.Length; girlAxis++)
            {
                var state = states[girlAxis];
                if (state == null || state.LockMode != 0) continue;
                state.Mp3Equip = 1;
                state.CoatEquip = 0;
                state.OuterEquip = 1;
            }
        }

        public bool TryGetHairSelector(uint girlAxis, out uint selector)
        {
            var value = RequireState(girlAxis).HairSelector;
            selector = value.GetValueOrDefault();
            return value.HasValue;
        }

        public LovePlusFashionStateSnapshot CaptureState(uint girlAxis)
        {
            var state = RequireState(girlAxis);
            return new LovePlusFashionStateSnapshot(
                girlAxis,
                state.ClothSelector,
                state.ClothVariant,
                state.ClothSlotSelectors,
                ActiveItems(state),
                state.HairFieldOne,
                state.HairFieldTwo,
                state.HairSelector,
                state.HairColor,
                state.SuntanMode,
                state.SuntanStrength,
                state.CoordinateContext,
                state.LockMode,
                state.Mp3Equip,
                state.CoatEquip,
                state.OuterEquip,
                state.PresentBoxInitialized,
                IsPresentBoxVisible(girlAxis),
                state.HasCloth,
                state.HasCommittedFashion,
                state.HasPendingFashion);
        }

        public LovePlusFashionItemVisualState CaptureItemVisualState(
            uint girlAxis)
        {
            var state = RequireState(girlAxis);
            return BuildItemVisualState(girlAxis, state);
        }

        public void SetCloth(uint selector, uint variant, uint girlAxis)
        {
            if (girlAxis >= states.Length) return;
            var state = RequireState(girlAxis);
            var nativeSelector = unchecked((short)selector);
            var nativeVariant = variant & 0xffu;
            var presentationAxis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girlAxis);
            if (database == null)
                throw new InvalidOperationException("LovePlus fashion database is not initialized.");

            LovePlusFashionRecordData baseRecord = null;
            if (nativeSelector != -1 && (nativeSelector < 0 ||
                !database.TryGetClothRecord(presentationAxis, (uint)nativeSelector, 0, out baseRecord))) return;

            InitializeCharacter(girlAxis);
            // Both 36 and drama hair use 421f7c's matching mode-2 Style.
            var loverStyle = coordinateEnvironment.AcquireDramaHairAppearance?.Invoke(girlAxis);
            var slot = nativeSelector == -1 ? 2 : ClothSlotForRecord(baseRecord);
            //4220f4/41d3ec first update the raw FSP fields. A missing exact
            //portable mesh or palette never rejects a valid native selector.
            if (slot == 0) ApplyBodyOuterPolicy(state, baseRecord);
            state.ClothSlotSelectors[slot] = nativeSelector < 0 ? (uint?)null : (uint)nativeSelector;
            state.ClothSlotVariants[slot] = nativeVariant;
            if (slot != 2 && database.TryGetClothRecord(presentationAxis, (uint)nativeSelector,
                    nativeVariant, out var requestedRecord) && requestedRecord.linked_leg_selector >= 0)
            {
                ApplyLinkedLegRecord(state, presentationAxis, requestedRecord);
                LovePlusScriptClothingSeen.Record(loverStyle, girlAxis, requestedRecord.linked_leg_selector,
                    state.ClothSlotVariants[2]);
            }
            if (slot == 0)
            {
                ApplyBodyItemResetPolicy(state);
                ApplyClothHairStyle(state, loverStyle, girlAxis, presentationAxis, nativeSelector);
            }
            if (slot == 0 || slot == 3)
            {
                ClearManualItemSlots(state);
                AddClothImplicitItems(state, (uint)nativeSelector);
            }
            ApplySlotThreeBodyFallback(state, girlAxis, presentationAxis, slot);
            LovePlusScriptClothingSeen.Record(loverStyle, girlAxis, nativeSelector, nativeVariant);

            if (state.ClothSlotSelectors[0].HasValue)
            {
                state.ClothSelector = state.ClothSlotSelectors[0].Value;
                state.ClothVariant = state.ClothSlotVariants[0];
            }
            state.HasCloth |= slot != 2 || nativeSelector >= 0;
            state.HasPendingFashion = true;
            state.VisualVariantPublished = false;
            state.CoordinateContext = 0;
            InitializeFashionFeedbackRaw(state);
            state.FashionFeedback.context = 0;
            state.ClothSlots[slot] = nativeSelector >= 0 &&
                database.TryResolveVisibleCloth(presentationAxis, (uint)nativeSelector, nativeVariant, out var resolution)
                ? resolution : null;
            if (nativeSelector >= 0 && state.ClothSlots[slot] == null)
                Debug.LogWarning($"LOVEPLUS_FASHION_CLOTH_UNRESOLVED: storyGirl={girlAxis}, " +
                    $"presentationAxis={presentationAxis}, selector={nativeSelector}, variant={nativeVariant}", this);
            else if (state.ClothSlots[slot] is LovePlusFashionResolution visual)
            {
                var compositeReady = visual.DemoVariant?.RequiredItemsSatisfied(ActiveItemSet(state)) == true;
                var hasPortableMapping = visual.DemoVariant != null || visual.Resource.model_components.Length > 0 ||
                    visual.Resource.portable_model_components.Length > 0;
                if (!hasPortableMapping)
                    Debug.LogError($"LOVEPLUS_FASHION_VISUAL_NOT_BUILT: storyGirl={girlAxis}, " +
                        $"presentationAxis={presentationAxis}, selector={nativeSelector}, " +
                        $"variant={nativeVariant}, package={visual.Resource.physical_package:D5}", this);
                Debug.Log($"LOVEPLUS_FASHION_CLOTH_RESOLVED: storyGirl={girlAxis}, " +
                    $"presentationAxis={presentationAxis}, selector={nativeSelector}, variant={nativeVariant}, " +
                    $"package={visual.Resource.physical_package:D5}, " +
                    $"descriptor={visual.Resource.descriptor_type}:{visual.Resource.descriptor_name}, " +
                    $"geometry={visual.Resource.geometry_action}, model={string.Join(",", visual.Resource.model_bases)}, " +
                    $"linkedLeg={visual.Record.linked_leg_selector}, slot={slot}, " +
                    $"visualMapped={hasPortableMapping}, compositeReady={compositeReady}", this);
            }
        }

        private void ApplyClothHairStyle(CharacterState state, LovePlusLoverAppearanceState loverStyle,
            uint girl, int presentationAxis, int selector)
        {
            // 41d51c -> 422a9c selects a wardrobe hairstyle. 417fd0 keeps
            // the current raw hair family, with 421f7c/default only for -1.
            var style = selector switch
            {
                84 or 85 or 108 or 109 or 169 or 170 or 189 or 190 or 249 or 250 or 274 or 275 or
                395 or 397 or 411 or 413 or 426 or 428 or
                957 or 958 or 959 or 960 or 961 or 974 or 975 or 976 or 977 or 978 or
                991 or 992 or 993 or 994 or 995 => 5,
                86 or 171 or 251 => 6,
                103 or 185 or 270 => 7,
                101 or 104 or 194 or 271 => 8,
                _ => -1
            };
            if (style < 0) return;

            var family = state.HairSelector.HasValue
                ? LovePlusLoverDatePreferences.HairLength(girl, unchecked((short)state.HairSelector.Value))
                : loverStyle?.hair_210 ?? LovePlusLoverClothingSelection.DefaultHair(girl);
            var chosen = LovePlusLoverDateHair.Selector((int)girl, family, style);
            if (chosen < 0) return;

            // 41d568 writes only Fashion+34. Publication still waits for on.
            state.HairSelector = (uint)chosen;
            state.HairResolution = database.TryResolveHair(presentationAxis, (uint)style, (uint)family, out var hair) &&
                hair.Selector == (uint)chosen ? hair : null;
        }

        public void Commit(uint girlAxis)
        {
            InitializeCharacter(girlAxis);
            var state = RequireState(girlAxis);
            if (state.PendingArchivedPresentation != null)
            {
                var archived = state.PendingArchivedPresentation;
                state.PendingArchivedPresentation = null;
                CompleteLplusCachedAppearance(girlAxis, archived, publish: true);
                return;
            }
            CommitPreparedState(girlAxis, state, prepareEquipment: true);
        }

        private void CommitPreparedState(uint girlAxis, CharacterState state, bool prepareEquipment)
        {
            if (prepareEquipment) PrepareEquipmentOwner(girlAxis, state);
            if (!state.HasCloth || database == null)
            {
                // An on command still owns hair/skin when no cloth command was
                // issued. Recreating the base model must reapply that state.
                PublishAppearanceState(girlAxis, state);
                PublishItemVisualState(girlAxis, state);
                return;
            }
            state.HasPendingFashion = false;
            state.HasCommittedFashion = true;
            state.CommittedDescriptor = VisibleAppearance(girlAxis,state);
            var presentationAxis =
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girlAxis);
            var slotSummary = string.Join(
                ",",
                state.ClothSlots.Select(value =>
                    value == null ? "-" : $"0x{value.Selector:x}"));
            Debug.Log(
                $"LOVEPLUS_FASHION_COMMIT: storyGirl={girlAxis}, " +
                $"presentationAxis={presentationAxis}, " +
                $"slots=[{slotSummary}], " +
                $"items=[{string.Join(",", ActiveItems(state))}]",
                this);
            var effectiveCloth = EffectiveClothResolutions(girlAxis, state);
            var effectivePrimary = effectiveCloth.FirstOrDefault();
            if (effectivePrimary != null)
            {
                FashionCommitted?.Invoke(
                    BuildCommittedState(
                        girlAxis, state, effectivePrimary, effectiveCloth));
                PublishVisualState(
                    girlAxis, state, effectivePrimary, effectiveCloth);
                TryPublishVisualVariant(state, effectivePrimary);
            }
            PublishItemVisualState(girlAxis, state);
        }

        public void AddItem(uint selector, uint girlAxis)
        {
            selector = unchecked((uint)(short)selector);
            if (selector == uint.MaxValue) return;
            InitializeCharacter(girlAxis);
            var state = RequireState(girlAxis);
            var slot = InsertItem(state, selector);
            if (slot < 0)
            {
                return;
            }
            Debug.Log(
                $"LOVEPLUS_FASHION_ITEM_ADDED: storyGirl={girlAxis}, " +
                $"presentationAxis={LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girlAxis)}, " +
                $"selector={selector}, slot={slot}", this);
            PublishCommittedVisualState(girlAxis, state);
            PublishItemVisualState(girlAxis, state);
        }

        private static int InsertItem(CharacterState state, uint selector)
        {
            if (state.ItemSlots.Any(value => value == selector))
            {
                return -1;
            }
            // code.bin 0x421da4..0x421de0: prefer the first empty
            // manual slot (4..6); when all are full, replace slot 4.
            var slot = 4;
            for (var index = 4; index <= 6; index++)
            {
                if (!state.ItemSlots[index].HasValue)
                {
                    slot = index;
                    break;
                }
            }
            state.ItemSlots[slot] = selector;
            return slot;
        }

        public void RemoveItem(uint selector, uint girlAxis)
        {
            selector = unchecked((uint)(short)selector);
            InitializeCharacter(girlAxis);
            var state = RequireState(girlAxis);
            var slot = Array.IndexOf(state.ItemSlots, (uint?)selector);
            if (slot < 0) return;
            state.ItemSlots[slot] = null;
            if (state.PresentBoxItemSelector == selector &&
                Array.IndexOf(state.ItemSlots, (uint?)selector) < 0)
            {
                state.PresentBoxItemSelector = null;
                state.PresentBoxInitialized = false;
            }
            if (state.HasCloth && database != null && database.TryResolveCloth(
                    LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girlAxis),
                    state.ClothSelector,
                    state.ClothVariant,
                out var resolution) &&
                resolution.DemoVariant != null &&
                !resolution.DemoVariant.RequiredItemsSatisfied(
                    ActiveItemSet(state)))
            {
                state.VisualVariantPublished = false;
            }
            Debug.Log(
                $"LOVEPLUS_FASHION_ITEM_REMOVED: girlAxis={girlAxis}, " +
                $"selector={selector}, slot={slot}, " +
                $"remaining=[{string.Join(",", ActiveItems(state))}]",
                this);
            PublishCommittedVisualState(girlAxis, state);
            PublishItemVisualState(girlAxis, state);
        }

        // Native 0x3ec0a0 (34 off) calls 0x41aafc(fashion, 0/1/2) before clearing StudioGirl.
        // Mutates Fashion.ItemSlots silently without publishing an async character reload.
        public void ClearPresentBoxItemsOnOff(uint girlAxis)
        {
            if (girlAxis >= states.Length) return;
            var state = states[girlAxis];
            var removed = false;
            for (var slot = 0; slot < state.ItemSlots.Length; slot++)
            {
                var item = state.ItemSlots[slot];
                if (item.HasValue && LovePlusPresentBoxRules.IsBoxSelector(item.Value))
                {
                    state.ItemSlots[slot] = null;
                    removed = true;
                }
            }
            if (removed || state.PresentBoxItemSelector.HasValue || state.PresentBoxInitialized)
            {
                state.PresentBoxItemSelector = null;
                state.PresentBoxInitialized = false;
            }
        }

        public void ClearItems(uint girlAxis)
        {
            var state = RequireState(girlAxis);
            Array.Clear(state.ItemSlots, 0, state.ItemSlots.Length);
            state.PresentBoxItemSelector = null;
            state.PresentBoxInitialized = false;
            state.VisualVariantPublished = false;
            Debug.Log($"LOVEPLUS_FASHION_ITEMS_CLEARED: girlAxis={girlAxis}", this);
            PublishCommittedVisualState(girlAxis, state);
            PublishItemVisualState(girlAxis, state);
        }

        public void SetHair(uint? fieldOne, uint? fieldTwo, uint girlAxis)
        {
            InitializeCharacter(girlAxis);
            var state = RequireState(girlAxis);
            if (database == null || !database.TryGetFashionHairDefault(girlAxis, out var defaults))
                throw new InvalidOperationException("Missing original hair defaults for girl " + girlAxis);
            // The command layer supplies saved values. Null means no saved field,
            // never "keep the preceding scene's display-only hairstyle".
            state.HairFieldOne = LovePlusSavedAppearance.ResolveHairArgument(fieldOne, null) ??
                unchecked((uint)defaults.hair_lookup_field_02);
            state.HairFieldTwo = LovePlusSavedAppearance.ResolveHairArgument(fieldTwo, null) ??
                unchecked((uint)defaults.hair_lookup_field_04);
            var presentationAxis =
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girlAxis);
            if (state.HairFieldOne.HasValue &&
                state.HairFieldTwo.HasValue &&
                database != null &&
                database.TryResolveHair(
                    presentationAxis,
                    state.HairFieldOne.Value,
                    state.HairFieldTwo.Value,
                    out var resolution))
            {
                state.HairSelector = resolution.Selector;
                state.HairResolution = resolution;
                Debug.Log(
                    $"LOVEPLUS_FASHION_HAIR_RESOLVED: girlAxis={girlAxis}, " +
                    $"presentationAxis={presentationAxis}, " +
                    $"field02={state.HairFieldOne.Value}, " +
                    $"field04={state.HairFieldTwo.Value}, " +
                    $"selector={resolution.Selector}, " +
                    $"package={resolution.Resource.physical_package:D5}, " +
                    $"model={string.Join(",", resolution.Resource.model_bases)}",
                    this);
            }
            else
            {
                state.HairSelector = null;
                state.HairResolution = null;
                Debug.LogWarning(
                    $"LOVEPLUS_FASHION_HAIR_UNRESOLVED: girlAxis={girlAxis}, " +
                    $"presentationAxis={presentationAxis}, " +
                    $"field02={state.HairFieldOne?.ToString() ?? "preserved"}, " +
                    $"field04={state.HairFieldTwo?.ToString() ?? "preserved"}",
                    this);
            }
            Debug.Log(
                $"LOVEPLUS_FASHION_HAIR_STATE: girlAxis={girlAxis}, " +
                $"field02={state.HairFieldOne?.ToString() ?? "preserved"}, " +
                $"field04={state.HairFieldTwo?.ToString() ?? "preserved"}", this);
            PublishAppearanceState(girlAxis, state);
            PublishCommittedVisualState(girlAxis, state);
        }

        public void SetHairColor(
            uint value0,
            uint value1,
            uint value2,
            uint girlAxis)
        {
            InitializeCharacter(girlAxis);
            var state = RequireState(girlAxis);
            state.HairColor[0] = value0 & 0xffu;
            state.HairColor[1] = value1 & 0xffu;
            state.HairColor[2] = value2 & 0xffu;
            Debug.Log(
                $"LOVEPLUS_FASHION_HAIR_COLOR: girlAxis={girlAxis}, " +
                $"values=[{string.Join(",", state.HairColor)}]",
                this);
            PublishAppearanceState(girlAxis, state);
            PublishCommittedVisualState(girlAxis, state);
        }

        public void SetSuntan(uint mode, uint? strength, uint girlAxis)
        {
            InitializeCharacter(girlAxis);
            var state = RequireState(girlAxis);
            var nativeMode = unchecked((sbyte)(byte)(mode & 0xffu));
            state.SuntanOverride = nativeMode;
            state.SuntanOverrideStrength = (byte)Math.Min(strength ?? 1u,3u);
            // The command layer resolves saved state before reaching the owner.
            // 0x4223b0 preserves the signed mode byte, including negative values.
            state.SuntanMode = unchecked((uint)nativeMode);
            state.SuntanStrength = nativeMode > 0 ? Math.Min((strength ?? 1u) & 0xffu, 3u) : 0u;
            Debug.Log(
                $"LOVEPLUS_FASHION_SUNTAN_STATE: girlAxis={girlAxis}, " +
                $"mode={state.SuntanMode}, level={state.SuntanStrength ?? 0u}",
                this);
            PublishAppearanceState(girlAxis, state);
            PublishCommittedVisualState(girlAxis, state);
        }

        public void Coordinate(uint context, uint girlAxis) => Coordinate(context, girlAxis, coordinateEnvironment);

        public void Coordinate(uint context, uint girlAxis, LovePlusFashionCoordinateEnvironment environment)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            var state = RequireState(girlAxis);
            if (coordinateResolver == null)
            {
                throw new InvalidOperationException(
                    "LovePlus Fashion coordinate resolver is not initialized.");
            }
            var result = coordinateResolver.Resolve(
                girlAxis, context, state.LockMode, environment, state.Mp3Equip, state.CoordinateHistory);
            if (result.Locked)
            {
                Debug.Log(
                    $"LOVEPLUS_FASHION_COORDINATE_LOCKED: " +
                    $"girlAxis={girlAxis}, context={result.Context}, " +
                    $"lock={state.LockMode}",
                    this);
                return;
            }
            state.CoordinateContext = result.Context;
            ObserveUntrackedFashionCoordinate(state, result.Context);
            if (result.Resolved)
            {
                var entryCasual = state.CoordinateHistory.Casual;
                if (result.RestoreFriendDefaults)
                    ApplyFriendCoordinatePrelude(state, girlAxis);
                var initialHair = state.HairSelector.HasValue ? (int)state.HairSelector.Value : -1;
                if (result.RestoredClothes != null) RestoreCoordinateClothes(state, girlAxis, result.RestoredClothes);
                foreach (var assignment in result.Assignments)
                {
                    ApplyCoordinateAssignment(
                        state,
                        girlAxis,
                        assignment.Slot,
                        assignment.Selector,
                        assignment.Variant);
                }
                if (result.HairField02.HasValue)
                    ApplyCoordinateHair(state, girlAxis, result.HairField02.Value);
                if (result.Context == 8 && result.RestoreFriendDefaults) state.CoatEquip = 1;
                var nativeState = environment.CurrentState?.Invoke();
                var random = environment.NextRandom ?? (nativeState == null ? (Func<uint, uint>)null : nativeState.NextRandom);
                var date = environment.CurrentDate?.Invoke();
                if (result.RestoreFriendDefaults && random != null && date != null)
                {
                    if (result.UsedCasualResolver)
                    {
                        if (state.CoordinateHistory.Casual == null) state.CoordinateHistory.Casual = new LovePlusCoordinateAppearance();
                        var current = CaptureCoordinateAppearance(girlAxis);
                        Array.Copy(current.Cloth, state.CoordinateHistory.Casual.Cloth, 4);
                        Array.Copy(current.Variants, state.CoordinateHistory.Casual.Variants, 4);
                    }
                    database.TryGetFashionHairDefault(girlAxis, out var hairDefault);
                    var appearance = LovePlusCoordinateCommon.ApplyFriend(girlAxis, result.Context,
                        CaptureCoordinateAppearance(girlAxis), initialHair, hairDefault.hair_lookup_field_04,
                        state.BodyField05, date.Month, environment.CurrentCharacterType?.Invoke(girlAxis) ?? 0,
                        environment.CurrentRuntimeKind?.Invoke(girlAxis) ?? 2,
                        environment.CurrentBackground?.Invoke() ?? -1, random,
                        state.CoordinateHistory.Temporary, entryCasual, out var chosenItems, out var beforeClears);
                    RestoreCoordinateAppearance(state, girlAxis, appearance);
                    if (result.Context == 3 || result.Context == 22)
                    {
                        if (state.CoordinateHistory.Temporary == null)
                        {
                            state.CoordinateHistory.Temporary = beforeClears.Copy();
                            state.CoordinateHistory.Temporary.CopyItemsFrom(chosenItems);
                        }
                    }
                    else if (state.CoordinateHistory.Temporary == null)
                    {
                        if (state.CoordinateHistory.Casual == null) state.CoordinateHistory.Casual = new LovePlusCoordinateAppearance();
                        if (result.Context == 2 || result.Context == 23) state.CoordinateHistory.Casual = beforeClears.Copy();
                        var school = result.Context == 1 || result.Context == 8 || result.Context == 11 ||
                            result.Context == 19 || result.Context == 21 || result.Branch == "native-friend-location-school";
                        if (!school && result.Context != 6) state.CoordinateHistory.Casual.CopyItemsFrom(chosenItems);
                    }
                }
                if (result.RestoreFriendDefaults || result.HairField02.HasValue)
                    PublishAppearanceState(girlAxis, state);
                var slotSummary = string.Join(
                    ",",
                    result.Assignments.Select(value =>
                        $"{value.Slot}:{value.Selector}/v{value.Variant}"));
                Debug.Log(
                    $"LOVEPLUS_FASHION_COORDINATE_FIXED: " +
                    $"girlAxis={girlAxis}, context={result.Context}, " +
                    $"branch={result.Branch}, " +
                    $"slots=[{slotSummary}]",
                    this);
            }
            else
            {
                Debug.LogWarning(
                    $"LOVEPLUS_FASHION_COORDINATE_RESOLVER_PENDING: " +
                    $"girlAxis={girlAxis}, context={result.Context}, " +
                    $"reason={result.Branch}, " +
                    "owner context is preserved without inventing an outfit",
                    this);
            }
            Debug.Log(
                $"LOVEPLUS_FASHION_COORDINATE: girlAxis={girlAxis}, " +
                $"context={result.Context}",
                this);
        }

        //DatePlay has already executed419320 against its transaction owners.
        //Apply that exact descriptor; calling Coordinate again would reroll it.
        public void ApplyDateOutfit(uint girl, LovePlusLoverDateCoordinate.PreparedOutfit prepared)
        {
            if (prepared?.Coordinate?.Appearance == null || prepared.Clothing == null)
                throw new ArgumentException("A live prepared date outfit is required.", nameof(prepared));
            var appearance = prepared.Coordinate.Appearance;
            InitializeCharacter(girl);
            var state = RequireState(girl);
            state.LplusActivityProps = null;
            RestoreCoordinateAppearance(state, girl, appearance);
            state.BodyField05 = unchecked((sbyte)prepared.Clothing.BodyStyle);
            state.CoordinateContext = (uint)prepared.Context;
            if (prepared.Context == 1 || prepared.Context == 4 ||
                (prepared.Context != 3 && prepared.Context != 22 && prepared.Casual != null))
                state.CoordinateHistory.Casual = prepared.Casual?.Copy();
            state.CoordinateHistory.Temporary = prepared.Coordinate.Temporary?.Copy();
            ObservePreparedFashionFeedback(state, prepared.Coordinate, (uint)prepared.Context);
            state.FashionFeedback.BindPreferredStyle(prepared.Clothing.PreferredStyleSatisfied,
                value => prepared.Clothing.PreferredStyleSatisfied = value);
            state.HasCloth = appearance.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            PublishAppearanceState(girl, state);
        }

        //3b157c/3ae55c restore the recorded semantic descriptor, without a
        //second coordinate roll or an edit of the player's live appearance.
        public void ApplyArchivedDateAppearance(uint girl, LovePlusCoordinateAppearance appearance) =>
            ApplyArchivedDateAppearance(girl, appearance, false);

        public void ApplyArchivedDateAppearance(uint girl, LovePlusCoordinateAppearance appearance,
            bool restoreTemporary)
        {
            if (appearance == null) throw new ArgumentNullException(nameof(appearance));
            InitializeCharacter(girl);
            var state = RequireState(girl);
            RestoreCoordinateAppearance(state, girl, appearance);
            state.BodyField05 = unchecked((sbyte)(LovePlusCoordinateAccessories.GetBody(girl, appearance.Cloth[0])?.style ?? -1));
            //3b1690/3b169c:421060 copies the archived descriptor into the
            //actual+40 child, then413150 restores the current raw descriptor.
            //Neither transfer changes+58,+70,+a8 or+87.
            if (restoreTemporary) state.CoordinateHistory.Temporary = appearance.Copy();
            state.HasCloth = appearance.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            PublishAppearanceState(girl, state);
        }

        //The RTC transaction already ran the native daily cleanup and rebuilt
        //context2. Discard every stale visual/temporary owner before copying its
        //result; do not call Coordinate again or consume a second RNG sequence.
        public void ApplyHomeDailyOutfit(uint girl, LovePlusLoverCasualCoordinate.Prepared prepared)
        {
            if (prepared?.Visible == null) throw new ArgumentNullException(nameof(prepared));
            ResetCharacter(girl);
            var state = RequireState(girl);
            RestoreCoordinateAppearance(state, girl, prepared.Visible);
            state.BodyField05 = unchecked((sbyte)prepared.BodyStyle);
            state.CoordinateContext = 2;
            state.CoordinateHistory.Casual = prepared.Casual?.Copy();
            ObservePreparedFashionFeedback(state, prepared.Coordinate, 2);
            state.HasCloth = prepared.Visible.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            PublishAppearanceState(girl, state);
        }

        public void ApplyScheduledCasualOutfit(uint girl, int context, LovePlusLoverCasualCoordinate.Prepared prepared)
        {
            if (prepared?.Visible == null) throw new ArgumentNullException(nameof(prepared));
            if (context != 2 && context != 23) throw new ArgumentOutOfRangeException(nameof(context));
            InitializeCharacter(girl);
            var state = RequireState(girl);
            RestoreCoordinateAppearance(state, girl, prepared.Visible);
            state.BodyField05 = unchecked((sbyte)prepared.BodyStyle);
            state.CoordinateContext = (uint)context;
            state.CoordinateHistory.Casual = prepared.Casual?.Copy();
            ObservePreparedFashionFeedback(state, prepared.Coordinate, (uint)context);
            state.HasCloth = prepared.Visible.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            PublishAppearanceState(girl, state);
        }

        public void ApplyTravelOutfit(uint girl, LovePlusLoverTravelCoordinate.Prepared prepared)
        {
            if (prepared?.Visible == null) throw new ArgumentNullException(nameof(prepared));
            InitializeCharacter(girl);
            var state = RequireState(girl);
            RestoreCoordinateAppearance(state, girl, prepared.Visible);
            state.BodyField05 = unchecked((sbyte)prepared.BodyStyle);
            state.CoordinateContext = (uint)prepared.Context;
            state.CoordinateHistory.Casual = prepared.Casual?.Copy();
            state.CoordinateHistory.Temporary = null;
            ObservePreparedFashionFeedback(state, prepared.Coordinate, (uint)prepared.Context);
            state.HasCloth = prepared.Visible.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            PublishAppearanceState(girl, state);
        }

        public void ApplyLockedTravelReplayOutfit(uint girl, LovePlusCoordinateAppearance appearance)
        {
            var state = RequireState(girl);
            RestoreCoordinateAppearance(state, girl, appearance);
            state.HasCloth = appearance.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            state.VisualVariantPublished = false;
        }

        public void ApplyMeetingOutfit(uint girl, LovePlusLoverMeetingCoordinate.Prepared prepared)
        {
            if (prepared?.Visible == null) throw new ArgumentNullException(nameof(prepared));
            InitializeCharacter(girl);
            var state = RequireState(girl);
            RestoreCoordinateAppearance(state, girl, prepared.Visible);
            state.BodyField05 = unchecked((sbyte)prepared.BodyStyle);
            state.CoordinateContext = checked((uint)prepared.Context);
            state.CoordinateHistory.Casual = prepared.Casual?.Copy();
            ObservePreparedFashionFeedback(state, prepared.Coordinate, (uint)prepared.Context);
            state.HasCloth = prepared.Visible.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            if (prepared.Context == 8) state.CoatEquip = 1; //41c01c always enables its coat.
            PublishAppearanceState(girl, state);
        }

        public void CoordinateLplusActivity(uint girl, LovePlusLplusActivityProps activity)
        {
            if (activity == null) throw new ArgumentNullException(nameof(activity));
            var previous = coordinateEnvironment.CurrentBackground;
            try
            {
                //1f3664 passes175 for context0 and-1 otherwise, independently
                //of the rendered room background.
                coordinateEnvironment.CurrentBackground = () => activity.CoordinateBackground;
                Coordinate((uint)activity.CoordinateContext, girl);
            }
            finally { coordinateEnvironment.CurrentBackground = previous; }
        }

        public void SetLplusActivityProps(uint girl, LovePlusLplusActivityProps activity)
        {
            var state = RequireState(girl);
            state.LplusActivityProps = activity;
            if (activity?.ManualItem >= 0) InsertItem(state, (uint)activity.ManualItem);
        }

        public void ClearLplusActivityProps()
        {
            for (var index = 0; index < states.Length; index++)
                states[index].LplusActivityProps = null;
        }

        public LovePlusCoordinateAppearance CaptureLplusCasual(uint girl) =>
            RequireState(girl).CoordinateHistory.Casual?.Copy();

        public void ApplyLplusNightwear(uint girl, uint context, LovePlusLplusNightwear.Prepared prepared)
        {
            if ((context != 10 && context != 15) || prepared?.Visible == null)
                throw new ArgumentException("An original L+ sleep-clothing coordinate is required.");
            InitializeCharacter(girl);
            var state = RequireState(girl);
            RestoreCoordinateAppearance(state, girl, prepared.Visible);
            state.BodyField05 = unchecked((sbyte)prepared.BodyStyle);
            state.CoordinateContext = context;
            state.CoordinateHistory.Casual = prepared.Casual?.Copy();
            state.CoordinateHistory.Temporary = null;
            ObservePreparedFashionFeedback(state, prepared.Coordinate, context);
            state.HasCloth = prepared.Visible.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            PublishAppearanceState(girl, state);
        }

        public LovePlusCoordinateAppearance CaptureVisibleCoordinateAppearance(uint girl) =>
            VisibleAppearance(girl, RequireState(girl));

        public byte ReadActivityAppearanceMode(uint girl) => RequireState(girl).ActivityMode.Value;
        public IDisposable BeginActivityAppearanceMode(uint girl, byte mode) => RequireState(girl).ActivityMode.Begin(mode);
        public void ResetActivityAppearanceModes()
        { foreach (var state in states) state.ActivityMode.Set(0); }

        //Actual41d7ac background0/filter0. Absence of the selected girl's
        //Lover owner is explicit; no current background/umbrella is consulted.
        public LovePlusCoordinateAppearance CaptureUnfilteredCoordinateAppearance(uint girl, LovePlusLoverAppearanceState lover)
        {
            var state = RequireState(girl);
            var appearance = CaptureCoordinateAppearance(girl);
            return lover == null
                ? LovePlusVisibleFashion.PrepareFriend(girl, appearance, 0, state.ActivityMode.Value,
                    state.CoatEquip, state.OuterEquip, database, filterBackground: false)
                : LovePlusVisibleFashion.PrepareLover(girl, appearance, 0, state.ActivityMode.Value,
                    state.CoatEquip, state.OuterEquip, database, lover, filterBackground: false);
        }

        //3b1770 passes background0 and filtering0 for the entry archive. The
        //original still resolves manual/generated accessory conflicts here.
        public LovePlusCoordinateAppearance CaptureDateEntryAppearance(uint girl, LovePlusLoverAppearanceState lover)
        {
            var state = RequireState(girl);
            return LovePlusVisibleFashion.PrepareLover(girl, CaptureCoordinateAppearance(girl), 0, 0,
                state.CoatEquip, state.OuterEquip, database, lover, filterBackground: false);
        }

        public byte CaptureEquipment(uint girl) => unchecked((byte)RequireState(girl).Mp3Equip);

        public void ApplyCompletedDateOutfit(uint girl, LovePlusLoverDateOutfitCompletion.Result completion)
        {
            if (completion?.VisibleAppearance == null)
                throw new ArgumentException("Date ending must rebuild the ordinary appearance first.", nameof(completion));
            var state = RequireState(girl);
            RestoreCoordinateAppearance(state, girl, completion.VisibleAppearance);
            state.BodyField05 = unchecked((sbyte)completion.VisibleBodyStyle);
            state.CoordinateHistory.Temporary = null;
            state.HasCloth = completion.VisibleAppearance.Cloth.Any(value => value >= 0);
            state.HasPendingFashion = true;
            PublishAppearanceState(girl, state);
        }

        private void ApplyFriendCoordinatePrelude(CharacterState state, uint girlAxis)
        {
            // 0x419638 -> 0x41ec18, no Lover/snapshot override. These are
            // direct owner writes: do not run cloth setter side effects here.
            InitializeCharacter(girlAxis);
            var defaults = LovePlusNativeFriendPrelude.Resolve(girlAxis, state.Mp3Equip,
                coordinateEnvironment.FriendStoryStage?.Invoke(girlAxis) ?? 0);
            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girlAxis);
            state.ClothSelector = defaults.Body;
            state.ClothVariant = state.ClothSlotVariants[0];
            state.ClothSlotSelectors[0] = defaults.Body;
            state.ClothSlots[0] = database.TryResolveCloth(axis, defaults.Body, state.ClothVariant, out var body) ? body : null;
            if (database.TryResolveCloth(axis, defaults.Body, 0, out var baseBody))
                state.BodyField05 = unchecked((sbyte)Convert.ToByte(baseBody.Record.raw_hex.Substring(10, 2), 16));
            state.ClothSlotSelectors[2] = defaults.Leg < 0 ? (uint?)null : (uint)defaults.Leg;
            state.ClothSlotVariants[2] = defaults.LegVariant;
            state.ClothSlots[2] = defaults.Leg >= 0 && database.TryResolveCloth(axis, (uint)defaults.Leg,
                defaults.LegVariant, out var leg) ? leg : null;
            if (!database.TryGetFashionHairDefault(girlAxis, out var hair))
                throw new InvalidOperationException("Missing native Friend hair defaults.");
            ApplyCoordinateHair(state, girlAxis, (uint)hair.hair_lookup_field_02);
            if (state.HairSelector != defaults.Hair)
                throw new InvalidOperationException("Friend prelude hair disagrees with the original FSP lookup.");
            Array.Copy(defaults.HairColor, state.HairColor, state.HairColor.Length);
            var snapshot = state.CoordinateHistory.Temporary ?? state.CoordinateHistory.Casual;
            if (snapshot != null) RestoreCoordinateClothes(state, girlAxis, snapshot);
            state.HasCloth = true;
            state.HasPendingFashion = true;
            state.VisualVariantPublished = false;
        }

        public LovePlusCoordinateAppearance CaptureCoordinateAppearance(uint girlAxis) =>
            CaptureCoordinateDescriptor(RequireState(girlAxis));

        private static LovePlusCoordinateAppearance CaptureCoordinateDescriptor(CharacterState state)
        {
            return new LovePlusCoordinateAppearance
            {
                Cloth = state.ClothSlotSelectors.Select(value => value.HasValue ? (int)value.Value : -1).ToArray(),
                Variants = state.ClothSlotVariants.ToArray(),
                Items = state.ItemSlots.Select(value => value.HasValue ? unchecked((int)value.Value) : -1).ToArray(),
                GeneratedItems = state.GeneratedItemSlots.Select(value => value.HasValue ? (int)value.Value : -1).ToArray(),
                Hair = state.HairSelector.HasValue ? (int)state.HairSelector.Value : -1,
                HairVariant = state.HairVariant, ColorKind = state.ColorKind,
                Color = state.HairColor.ToArray(), SuntanMode = unchecked((int)state.SuntanMode),
                SuntanStrength = state.SuntanStrength ?? 0
            };
        }

        private void RestoreCoordinateClothes(CharacterState state, uint girl, LovePlusCoordinateAppearance appearance)
        {
            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl);
            for (var slot = 0; slot < 4; slot++)
            {
                var selector = appearance.Cloth[slot];
                state.ClothSlotSelectors[slot] = selector < 0 ? (uint?)null : (uint)selector;
                state.ClothSlotVariants[slot] = appearance.Variants[slot];
                state.ClothSlots[slot] = selector >= 0 && database.TryResolveVisibleCloth(axis, (uint)selector,
                    appearance.Variants[slot], out var record) ? record : null;
            }
            state.ClothSelector = unchecked((uint)appearance.Cloth[0]);
            state.ClothVariant = appearance.Variants[0];
            state.BodyField05 = unchecked((sbyte)(LovePlusCoordinateAccessories.GetBody(girl, appearance.Cloth[0])?.style ?? -1));
        }

        private void RestoreCoordinateAppearance(CharacterState state, uint girl, LovePlusCoordinateAppearance appearance)
        {
            // Apply the final value once. Running script setters here would
            // erase generated items or execute linked-cloth side effects twice.
            var style = state.BodyField05;
            RestoreCoordinateClothes(state, girl, appearance);
            state.BodyField05 = style;
            for (var index = 0; index < 7; index++)
                state.ItemSlots[index] = appearance.Items[index] == -1 ? (uint?)null : unchecked((uint)(short)appearance.Items[index]);
            if (state.PresentBoxItemSelector.HasValue &&
                Array.IndexOf(state.ItemSlots, state.PresentBoxItemSelector) < 0)
            {
                state.PresentBoxItemSelector = null;
                state.PresentBoxInitialized = false;
            }
            for (var index = 0; index < 3; index++) state.GeneratedItemSlots[index] = appearance.GeneratedItems[index] < 0 ? (uint?)null : (uint)appearance.GeneratedItems[index];
            if (state.HairSelector != unchecked((uint)appearance.Hair))
            {
                var record = LovePlusCoordinateAccessories.GetHairBySelector(girl, appearance.Hair);
                if (record != null)
                {
                    state.HairFieldOne = (uint)record.style;
                    state.HairFieldTwo = (uint)record.family;
                    state.HairResolution = database.TryResolveHair(LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                        (uint)record.style, (uint)record.family, out var hair) ? hair : null;
                }
                else
                {
                    // 0x4132bc resolves special costume hair independently of
                    // the FSP family/style table. A null resolution would keep
                    // the previous model despite changing the owner selector.
                    state.HairResolution = LovePlusNativeSpecialHair.TryResolve(
                        LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                        unchecked((uint)appearance.Hair), out var special) ? special : null;
                }
                state.HairSelector = appearance.Hair < 0 ? (uint?)null : (uint)appearance.Hair;
            }
            Array.Copy(appearance.Color, state.HairColor, 3);
            state.HairVariant = appearance.HairVariant;
            state.ColorKind = appearance.ColorKind;
            state.SuntanMode = unchecked((uint)appearance.SuntanMode);
            state.SuntanStrength = appearance.SuntanStrength;
        }

        private void ApplyCoordinateHair(CharacterState state, uint girlAxis, uint field02)
        {
            if (!database.TryGetFashionHairDefault(girlAxis, out var defaults))
                throw new InvalidOperationException("Missing native Friend hair defaults.");
            state.HairFieldOne = field02;
            state.HairFieldTwo = (uint)defaults.hair_lookup_field_04;
            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girlAxis);
            state.HairResolution = database.TryResolveHair(axis, field02, state.HairFieldTwo.Value, out var hair) ? hair : null;
            state.HairSelector = state.HairResolution?.Selector;
        }

        public void SetLockMode(uint mode, uint girlAxis)
        {
            var lockMode = mode & 0xffu;
            RequireState(girlAxis).LockMode = lockMode;
            Debug.Log(
                $"LOVEPLUS_FASHION_LOCK: girlAxis={girlAxis}, mode={lockMode}",
                this);
        }

        public void SetMp3Equip(uint equip, uint girlAxis)
        {
            InitializeCharacter(girlAxis);
            var state = RequireState(girlAxis);
            state.Mp3Equip = equip & 0xffu;
            Debug.Log(
                $"LOVEPLUS_FASHION_MP3: girlAxis={girlAxis}, equip={equip & 0xffu}",
                this);
            PublishCommittedVisualState(girlAxis, state);
            PublishItemVisualState(girlAxis, state);
        }

        public void SetCoatEquip(uint equip, uint girlAxis)
        {
            InitializeCharacter(girlAxis);
            var state = RequireState(girlAxis);
            state.CoatEquip = equip & 0xffu;
            Debug.Log(
                $"LOVEPLUS_FASHION_COAT: girlAxis={girlAxis}, " +
                $"equip={state.CoatEquip}", this);
            PublishCommittedVisualState(girlAxis, state);
        }

        public void SetOuterEquip(uint equip, uint girlAxis)
        {
            var state = RequireState(girlAxis);
            state.OuterEquip = equip == 0 ? 0u : 1u;
            Debug.Log(
                $"LOVEPLUS_FASHION_OUTER: girlAxis={girlAxis}, " +
                $"equip={state.OuterEquip}", this);
            PublishCommittedVisualState(girlAxis, state);
        }

        public void InitializePresentBox(bool option, uint girlAxis)
        {
            var clock = coordinateEnvironment.CurrentDate?.Invoke() ??
                throw new InvalidOperationException("Present box needs an explicit calendar date.");
            InitializePresentBox(option, girlAxis, checked((byte)clock.Day));
        }

        public void InitializePresentBox(bool option, uint girlAxis, byte scriptDay)
        {
            InitializeCharacter(girlAxis);
            var state = RequireState(girlAxis);
            var selector = LovePlusPresentBoxRules.Selector(option, scriptDay);
            // 421d6c stages a Fashion attachment. Studio allocates it when
            // the descriptor is next applied, for example by the script's on.
            var slot = InsertItem(state, selector);
            state.PresentBoxInitialized = true;
            state.PresentBoxItemSelector = selector;
            Debug.Log($"LOVEPLUS_FASHION_PRESENT_BOX_INITIALIZED: girlAxis={girlAxis}, day={scriptDay}, selector={selector}, slot={slot}", this);
        }

        public void SetPresentBoxVisible(bool visible, uint girlAxis) =>
            setAllocatedPresentBoxVisible?.Invoke(visible);

        private void ApplyCoordinateAssignment(
            CharacterState state,
            uint girlAxis,
            int slot,
            uint selector,
            uint variant)
        {
            var clear = selector == uint.MaxValue;
            state.ClothSlotSelectors[slot] = clear ? (uint?)null : selector;
            state.ClothSlotVariants[slot] = variant & 0xffu;
            state.ClothSlots[slot] = null;
            state.HasPendingFashion = true;
            state.VisualVariantPublished = false;
            if (slot == 0 || slot == 3)
            {
                ClearManualItemSlots(state);
            }
            if (clear) return;
            if (slot == 0)
            {
                state.ClothSelector = selector;
                state.ClothVariant = variant & 0xffu;
                state.HasCloth = true;
            }

            var presentationAxis =
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girlAxis);
            if (database.TryResolveVisibleCloth(
                    presentationAxis,
                    selector,
                    variant,
                    out var resolution))
            {
                if (slot == 0 && database.TryResolveCloth(
                        presentationAxis, selector, 0, out var baseRecord))
                {
                    ApplyBodyOuterPolicy(state, baseRecord.Record);
                }
                state.ClothSlots[slot] = resolution;
                ApplyLinkedLegState(state, presentationAxis, resolution);
            }
            else
            {
                Debug.LogWarning(
                    $"LOVEPLUS_FASHION_COORDINATE_STATE_ONLY: " +
                    $"girlAxis={girlAxis}, slot={slot}, selector={selector}, " +
                    $"variant={variant}", this);
            }
            if (slot == 0)
            {
                ApplyBodyItemResetPolicy(state);
            }
            if (slot == 0 || slot == 3)
            {
                AddClothImplicitItems(state, selector);
            }
        }

        private void ApplyLinkedLegState(CharacterState state, int presentationAxis, LovePlusFashionResolution resolution) =>
            ApplyLinkedLegRecord(state, presentationAxis, resolution?.Record);

        private void ApplyLinkedLegRecord(CharacterState state, int presentationAxis, LovePlusFashionRecordData record)
        {
            if (record == null || record.linked_leg_selector < 0) return;
            var selector = checked((uint)record.linked_leg_selector);
            //4175c0 returns the linked selector and FSP byte14 as its variant.
            var variant = record.family == "cloth" && record.raw_hex?.Length >= 30
                ? Convert.ToByte(record.raw_hex.Substring(28, 2), 16) : (byte)0;
            state.ClothSlotSelectors[2] = selector;
            state.ClothSlotVariants[2] = variant;
            state.ClothSlots[2] = database.TryResolveVisibleCloth(presentationAxis, selector, variant, out var linkedLeg)
                ? linkedLeg : null;
        }

        private void ApplySlotThreeBodyFallback(
            CharacterState state,
            uint storyGirl,
            int presentationAxis,
            int changedSlot)
        {
            if (changedSlot != 3 || state.ClothSlotSelectors[0].HasValue ||
                !database.TryGetCoordinateBodyFallback(storyGirl, state.ClothSlotSelectors[1].HasValue,
                    out var fallbackSelector)) return;

            //41d684 writes just the replacement selector to the body slot.
            state.ClothSlotSelectors[0] = fallbackSelector;
            state.ClothSlots[0] = database.TryResolveVisibleCloth(presentationAxis, fallbackSelector,
                state.ClothSlotVariants[0], out var fallback) ? fallback : null;
            if (!state.HasCloth && !state.HasPendingFashion && !state.ClothSlotSelectors[2].HasValue)
            {
                // Before a portable owner has received any clothing write, its
                // slots are still lazy. Preserve the native 4223c8 starting leg.
                var initialLeg = storyGirl switch { 0 => 678u, 1 => 772u, _ => 866u };
                state.ClothSlotSelectors[2] = initialLeg;
                state.ClothSlots[2] = database.TryResolveCloth(presentationAxis, initialLeg, 0, out var leg)
                    ? leg : null;
            }
        }

        private static void ClearManualItemSlots(CharacterState state)
        {
            for (var slot = 4; slot <= 6; slot++)
            {
                state.ItemSlots[slot] = null;
            }
            if (state.PresentBoxItemSelector.HasValue &&
                Array.IndexOf(state.ItemSlots, state.PresentBoxItemSelector) < 0)
            {
                state.PresentBoxItemSelector = null;
                state.PresentBoxInitialized = false;
            }
        }

        private void AddClothImplicitItems(CharacterState state, uint selector)
        {
            // 0x41d56c..0x41d604 uses the same insertion function as
            // fashionAddItem. These are not reserved slots 0..3.
            if (database.TryGetClothImplicitItems(selector, out var items))
            {
                foreach (var item in items)
                {
                    InsertItem(state, checked((uint)item));
                }
            }
        }

        // Take a read-only snapshot for a separate actor. Do not reroll the
        // coordinate or republish a change to the live story presentation.
        internal LovePlusCommittedFashionState CaptureTwinOutfit(uint girl)
        {
            var state=RequireState(girl);
            var cloth=EffectiveClothResolutions(girl,state);
            return cloth.Count==0 ? null : BuildCommittedState(girl,state,cloth[0],cloth);
        }

        // Builds an isolated 3D Photo Mail outfit snapshot from code.bin FUN_0027f564
        // without mutating the live story CharacterState or persistent Lover appearance.
        internal LovePlusCommittedFashionState BuildIsolatedPhotoMailOutfit(
            uint girl,
            LovePlusPhotoMailRules.CapturePlan plan,
            int resolvedBackgroundId,
            LovePlusLoverAppearanceState loverAppearance,
            int personality = 0)
        {
            if (database == null || girl >= states.Length) return null;
            var ownerAppearance = loverAppearance != null ? loverAppearance.Copy() : LovePlusLoverAppearanceState.CreateNew();
            ownerAppearance.EnsureInitializedForFashion(girl, (uint)Mathf.Clamp(personality, 0, 3));

            LovePlusCoordinateAppearance working;
            if (ownerAppearance.casual_descriptor_0c?.Cloth != null &&
                ownerAppearance.casual_descriptor_0c.Cloth.Any(value => value >= 0))
            {
                working = ownerAppearance.casual_descriptor_0c.Copy();
                if (working.Hair < 0 && ownerAppearance.hair_210 >= 0)
                {
                    var hairSel = LovePlusLoverDateHair.Selector((int)girl, ownerAppearance.hair_210, ownerAppearance.hair_212);
                    if (hairSel >= 0) working.Hair = hairSel;
                }
            }
            else if (states[girl].HasCloth)
            {
                working = CaptureCoordinateDescriptor(states[girl]);
            }
            else
            {
                var defaults = LovePlusNativeFriendPrelude.Resolve(girl, 0u, 0);
                working = new LovePlusCoordinateAppearance
                {
                    Hair = (int)defaults.Hair
                };
                working.Cloth[0] = (int)defaults.Body;
                working.Cloth[2] = defaults.Leg;
                working.Variants[2] = defaults.LegVariant;
                Array.Copy(defaults.HairColor, working.Color, Math.Min(defaults.HairColor.Length, working.Color.Length));
            }

            if (working.Hair < 0)
            {
                var defaults = LovePlusNativeFriendPrelude.Resolve(girl, 0u, 0);
                working.Hair = (int)defaults.Hair;
            }

            if (plan.OverrideCloth0.HasValue)
            {
                if (plan.ClearBottomSlot1)
                {
                    working.Cloth[0] = plan.OverrideCloth0.Value;
                    working.Variants[0] = plan.OverrideVariant0;
                    working.Cloth[1] = -1;
                    working.Variants[1] = 0;
                }
                else
                {
                    var staged = new CharacterState { HasInitialAppearance = true };
                    RestoreCoordinateAppearance(staged, girl, working);
                    ApplyCoordinateAssignment(staged, girl, 0, unchecked((uint)plan.OverrideCloth0.Value), plan.OverrideVariant0);
                    working = CaptureCoordinateDescriptor(staged);
                }
            }

            if (plan.OverrideHairSelector.HasValue && plan.OverrideHairSelector.Value >= 0)
                working.Hair = plan.OverrideHairSelector.Value;

            if (plan.RemoveCoat)
            {
                working.Cloth[3] = -1;
                working.Variants[3] = 0;
            }

            if (plan.ClearOuterAndHandProps)
            {
                for (var i = 4; i < working.Items.Length; i++) working.Items[i] = -1;
                for (var i = 0; i < working.GeneratedItems.Length; i++) working.GeneratedItems[i] = -1;
            }

            if (resolvedBackgroundId >= 0)
            {
                working = LovePlusVisibleFashion.PrepareLover(
                    girl,
                    working,
                    resolvedBackgroundId,
                    1,
                    plan.RemoveCoat ? 0u : 1u,
                    plan.ClearOuterAndHandProps ? 0u : 1u,
                    database,
                    ownerAppearance);
            }

            var view = new CharacterState
            {
                HasInitialAppearance = true,
                CoatEquip = plan.RemoveCoat ? 0u : 1u,
                OuterEquip = plan.ClearOuterAndHandProps ? 0u : 1u,
                DirectPublishedAppearance = working.Copy()
            };
            RestoreCoordinateAppearance(view, girl, working);
            view.HasCloth = working.Cloth.Any(value => value >= 0);
            view.HasCommittedFashion = view.HasCloth;
            var cloth = EffectiveClothResolutions(girl, view);
            return cloth.Count == 0 ? null : BuildCommittedState(girl, view, cloth[0], cloth);
        }

        // Captures the live L+ outfit projected for VR Camera (0x1f3664 -> 0x41d7ac bg=487/mode=1
        // with mode=2 activity props so clothes, hairstyle, hair color, suntan, and worn personal
        // accessories match L+ Mode identically without attaching mode=0 hand-held scene props).
        internal LovePlusCoordinateAppearance CaptureLplusOutfitForVrCamera(
            uint girl,
            sbyte activity,
            int nativeWeekday,
            int dayOfMonth,
            bool alternateOutfit)
        {
            if (database == null || girl >= states.Length) return null;
            var state = RequireState(girl);
            var lplusLover = coordinateEnvironment.CurrentLoverAppearance?.Invoke(girl)?.Copy();
            if (lplusLover == null) return CaptureVisibleCoordinateAppearance(girl);

            var raw = CaptureCoordinateDescriptor(state);
            var manualProp = state.LplusActivityProps?.ManualItem ?? -1;
            if (manualProp >= 0)
            {
                for (var i = 4; i < raw.Items.Length; i++)
                {
                    if (raw.Items[i] == manualProp)
                        raw.Items[i] = -1;
                }
            }

            var itemMask = scriptItemMask?.Read(girl) ?? 0;
            var visible = LovePlusVisibleFashion.PrepareLover(
                girl, raw, 487, 1,
                state.CoatEquip, state.OuterEquip, database, lplusLover, itemMask);
            var mode2Props = LovePlusLplusActivityProps.Resolve(
                (int)girl, activity, mode: 2, nativeWeekday, dayOfMonth, alternateOutfit);
            return mode2Props.ApplyVisible(visible);
        }

        // Evaluates L+ Mode's exact visible appearance (0x1f3664 -> 0x419320 -> 0x41d7ac bg=487/mode=1)
        // on isolated clones of CharacterState, LoverModeState, and ScenarioGameState so cold-start
        // VR Camera matches L+ Mode identically without mutating live Fashion or save/RNG state.
        internal LovePlusCoordinateAppearance EvaluateIsolatedLplusVisibleAppearance(
            uint girl,
            DateTime clock,
            sbyte activity,
            bool isHoliday,
            bool isSchoolHoliday,
            LovePlusLoverModeState lover,
            ScenarioGameState sourceScenarioState,
            bool specialClothesAvailable = false,
            byte itemMask = 0)
        {
            if (database == null || girl >= states.Length ||
                lover == null || !lover.CharacterType.HasValue || !lover.Feeling.HasValue ||
                lover.Appearance == null || lover.FashionRelationship == null ||
                lover.Inventory == null || sourceScenarioState == null)
            {
                return null;
            }

            var clonedState = sourceScenarioState.CloneInMemory();
            LovePlusLplusHomeSession.InitializeFirstPortableEntry(clonedState);
            new LovePlusLoverSpecialItemState(clonedState).InitializePortableEnabledBank();

            var clonedLover = LovePlusLoverModeState.FromSnapshot(lover.CaptureSnapshot());
            var appearanceCopy = clonedLover.Appearance;
            var relationshipCopy = clonedLover.FashionRelationship;
            var personality = clonedLover.CharacterType.Value;
            var feeling = clonedLover.Feeling.Value;
            appearanceCopy.EnsureInitializedForFashion(girl, (uint)Mathf.Clamp(personality, 0, 3));

            var isolated = new CharacterState
            {
                Mp3Equip = 1u,
                CoatEquip = 0u,
                OuterEquip = 1u,
                SuntanOverride = -1,
                SuntanOverrideStrength = 0
            };
            isolated.ActivityMode.Set(2);
            InitializeCharacterState(isolated, girl, logInitialAppearance: false);

            var props = LovePlusLplusActivityProps.Resolve(
                (int)girl,
                activity,
                mode: 2,
                isHoliday ? 0 : (int)clock.DayOfWeek,
                clock.Day,
                alternateOutfit: false);
            var category = props.CoordinateContext;
            var charm = unchecked((short)new LovePlusPlayerAbilityState(clonedState).Get(3));

            bool OwnsSecondary(int item) =>
                clonedLover.Inventory.TryReadSecondaryOwned(item, out var owned) && owned;
            Func<int, bool> ownsSpecial = clonedLover.Inventory.ReadDateAccessoryOwnership;

            if (category == 10 || category == 15)
            {
                var prepared = LovePlusLplusNightwear.Prepare(
                    girl, category, clock, personality, feeling,
                    appearanceCopy, relationshipCopy,
                    OwnsSecondary, ownsSpecial, clonedState.NextRandom,
                    equipment: 1, charm, previousCasual: null,
                    activityMode: 2, suntanOverride: -1, overrideStrength: 0);
                RestoreCoordinateAppearance(isolated, girl, prepared.Visible);
            }
            else if (category == 13)
            {
                var prepared = LovePlusLplusAlternateCoordinate.Prepare(new LovePlusLplusAlternateCoordinate.Inputs
                {
                    Girl = girl,
                    Clock = clock,
                    Personality = personality,
                    Feeling = feeling,
                    Owner = appearanceCopy,
                    Relationship = relationshipCopy,
                    History = new LovePlusCoordinateHistory(),
                    OwnsItem = OwnsSecondary,
                    OwnsSpecialItem = ownsSpecial,
                    NextRandom = clonedState.NextRandom,
                    ReadEventMask = () => LovePlusLplusEventClothingMask.ReadFromPresentOwner(
                        girl, new LovePlusLoverSpecialItemState(clonedState)),
                    SpecialContentAvailable = specialClothesAvailable,
                    SpecialEvent = clonedState.ReadU8Flag(0x0400083b) != 0,
                    Equipment = 1,
                    Charm = charm,
                    ActivityMode = 2,
                    State = clonedState,
                    SuntanOverride = -1,
                    OverrideStrength = 0
                });
                appearanceCopy = prepared.Owner;
                RestoreCoordinateAppearance(isolated, girl, prepared.Fashion);
            }
            else if (category == 6)
            {
                var prepared = LovePlusLoverSwimsuit.PrepareSchool(
                    girl, clock,
                    LovePlusNativeLocationCoordinate.NormalizeBackground(props.CoordinateBackground),
                    clonedLover, clonedState, database,
                    equipment: 1, temporary: null, casual: null,
                    tanMode: -1, tanStrength: 0, activityMode: 2);
                appearanceCopy = prepared.Owner;
                RestoreCoordinateAppearance(isolated, girl, prepared.Coordinate.Appearance);
            }
            else if (category == 0 || category == 1)
            {
                var prepared = LovePlusLoverMeetingCoordinate.Prepare(
                    girl, category, clock,
                    props.CoordinateBackground,
                    personality, feeling,
                    appearanceCopy, relationshipCopy,
                    OwnsSecondary, ownsSpecial, clonedState.NextRandom,
                    equipment: 1, charm, clonedState,
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock),
                    previousCasual: null,
                    specialEvent: false,
                    activityMode: 2,
                    suntanOverride: -1, overrideStrength: 0);
                RestoreCoordinateAppearance(isolated, girl, prepared.Visible);
            }
            else if (category == 2 ||
                     category < 0 ||
                     category > byte.MaxValue ||
                     !TryApplyIsolatedLplusFixedCoordinate(
                         isolated, girl, (byte)category, clock, props.CoordinateBackground,
                         clonedLover, clonedState, OwnsSecondary, ownsSpecial, ref appearanceCopy))
            {
                var prepared = LovePlusLoverCasualCoordinate.Prepare(
                    girl, 2, clock,
                    personality, feeling,
                    appearanceCopy, relationshipCopy,
                    OwnsSecondary, ownsSpecial, clonedState.NextRandom,
                    equipment: 1, charm,
                    previousCasual: null,
                    specialEvent: clonedState.ReadU8Flag(0x0400083b) != 0,
                    activityMode: 2,
                    temporary: null,
                    suntanOverride: -1, overrideStrength: 0);
                RestoreCoordinateAppearance(isolated, girl, prepared.Visible);
            }

            var rawDescriptor = CaptureCoordinateDescriptor(isolated);
            var lplusVisible = LovePlusVisibleFashion.PrepareLover(
                girl,
                rawDescriptor,
                487,
                1,
                isolated.CoatEquip,
                isolated.OuterEquip,
                database,
                appearanceCopy,
                itemMask);
            return props.ApplyVisible(lplusVisible);
        }

        private bool TryApplyIsolatedLplusFixedCoordinate(
            CharacterState isolated,
            uint girl,
            byte kind,
            DateTime clock,
            int background,
            LovePlusLoverModeState clonedLover,
            ScenarioGameState clonedState,
            Func<int, bool> owns,
            Func<int, bool> ownsSpecial,
            ref LovePlusLoverAppearanceState appearanceOut)
        {
            if (coordinateResolver == null) return false;
            var personality = clonedLover.CharacterType.Value;
            var feeling = clonedLover.Feeling.Value;
            var owner = clonedLover.Appearance.Copy();
            var relationship = clonedLover.FashionRelationship.Copy();
            owner.EnsureInitializedForFashion(girl, checked((uint)personality));

            var date = LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(clock);
            var inputs = new LovePlusFashionCoordinateEnvironment
            {
                CurrentDate = () => date,
                CurrentState = () => clonedState,
                CurrentLoverGirl = () => clonedLover.GirlId,
                CurrentCharacterType = selectedGirl => selectedGirl == girl
                    ? personality
                    : coordinateEnvironment.CurrentCharacterType?.Invoke(selectedGirl) ?? 0,
                CurrentRuntimeKind = selectedGirl => selectedGirl == girl
                    ? LovePlusGirlFeelingRules.Level(personality, feeling)
                    : coordinateEnvironment.CurrentRuntimeKind?.Invoke(selectedGirl),
                CurrentLoverAppearance = selectedGirl => selectedGirl == girl
                    ? owner
                    : coordinateEnvironment.CurrentLoverAppearance?.Invoke(selectedGirl),
                NextRandom = clonedState.NextRandom,
                CurrentBackground = () => background,
                CurrentResolvedBackground = () => LovePlusNativeLocationCoordinate.NormalizeBackground(background),
                CurrentHour = () => clock.Hour,
                IsLplusActive = () => true,
            };

            var result = coordinateResolver.Resolve(
                girl, kind, isolated.LockMode, inputs, isolated.Mp3Equip, isolated.CoordinateHistory);
            if (result.Locked || !result.Resolved) return false;

            var charm = unchecked((short)new LovePlusPlayerAbilityState(clonedState).Get(3));
            var specialEvent = clonedState.ReadU8Flag(0x0400083b) != 0;
            var specialRestore = specialEvent && clonedState.ReadU8Flag(0x0400083c) != 0;
            var normalizedBg = LovePlusNativeLocationCoordinate.NormalizeBackground(background);

            var casual = (owner.casual_descriptor_0c ?? new LovePlusCoordinateAppearance()).Copy();
            var ordinary = LovePlusLoverOrdinaryAppearance.Rebuild(
                girl, owner, relationship,
                unchecked((byte)isolated.Mp3Equip),
                isolated.SuntanOverride,
                isolated.SuntanOverrideStrength);
            var selected = ordinary.Appearance;
            Array.Copy(casual.Cloth, selected.Cloth, 4);
            Array.Copy(casual.Variants, selected.Variants, 4);
            var initialHair = selected.Hair;
            var initialBodyStyle = LovePlusLoverDateAccessories.GetBody(girl, selected.Cloth[0])?.style ?? -1;

            RestoreCoordinateAppearance(isolated, girl, selected);
            isolated.BodyField05 = unchecked((sbyte)initialBodyStyle);
            foreach (var assignment in result.Assignments)
            {
                ApplyCoordinateAssignment(isolated, girl, assignment.Slot, assignment.Selector, assignment.Variant);
                LovePlusScriptClothingSeen.Record(owner, girl, unchecked((int)assignment.Selector), checked((byte)assignment.Variant));
            }

            var assigned = CaptureCoordinateDescriptor(isolated);
            var bodyStyle = (int)isolated.BodyField05;
            var school = kind == 11 || kind == 19 || kind == 20 || kind == 21;
            var restoreAccessories = specialRestore ? casual : null;
            var coordinate = LovePlusLoverDateCoordinate.Complete(
                girl, kind, assigned, initialHair, bodyStyle,
                clock.Month, personality,
                LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling),
                charm, 2, normalizedBg, owner, owns, ownsSpecial, clonedState.NextRandom,
                restoreAccessories, school: school, specialEvent: specialEvent);
            RestoreCoordinateAppearance(isolated, girl, coordinate.Appearance);
            appearanceOut = owner;
            return true;
        }

        // Builds an isolated 3D Lover outfit snapshot for VR Camera matching the current
        // L+ Mode model, clothes, hairstyle, hair color, and accessories without mutating
        // live CharacterState or persistent Lover appearance.
        internal LovePlusCommittedFashionState BuildIsolatedLoverOutfit(
            uint girl,
            LovePlusLoverAppearanceState loverAppearance,
            LovePlusCoordinateAppearance lplusVisibleAppearance = null,
            int personality = 0)
        {
            if (database == null || girl >= states.Length) return null;
            var ownerAppearance = loverAppearance != null ? loverAppearance.Copy() : LovePlusLoverAppearanceState.CreateNew();
            ownerAppearance.EnsureInitializedForFashion(girl, (uint)Mathf.Clamp(personality, 0, 3));

            LovePlusCoordinateAppearance working;
            var alreadyLplusFiltered = false;
            if (lplusVisibleAppearance?.Cloth != null && lplusVisibleAppearance.Cloth.Any(value => value >= 0))
            {
                working = lplusVisibleAppearance.Copy();
                alreadyLplusFiltered = true;
            }
            else if (ownerAppearance.casual_descriptor_0c?.Cloth != null &&
                     ownerAppearance.casual_descriptor_0c.Cloth.Any(value => value >= 0))
            {
                working = ownerAppearance.casual_descriptor_0c.Copy();
            }
            else if (states[girl].HasCloth)
            {
                working = CaptureCoordinateDescriptor(states[girl]);
            }
            else
            {
                var defaults = LovePlusNativeFriendPrelude.Resolve(girl, 0u, 0);
                working = new LovePlusCoordinateAppearance
                {
                    Hair = (int)defaults.Hair
                };
                working.Cloth[0] = (int)defaults.Body;
                working.Cloth[2] = defaults.Leg;
                working.Variants[2] = defaults.LegVariant;
                Array.Copy(defaults.HairColor, working.Color, Math.Min(defaults.HairColor.Length, working.Color.Length));
            }

            if (working.Hair < 0 && ownerAppearance.hair_210 >= 0)
            {
                var hairSel = LovePlusLoverDateHair.Selector((int)girl, ownerAppearance.hair_210, ownerAppearance.hair_212);
                if (hairSel >= 0) working.Hair = hairSel;
            }
            if (working.Hair < 0)
            {
                var defaults = LovePlusNativeFriendPrelude.Resolve(girl, 0u, 0);
                working.Hair = (int)defaults.Hair;
            }

            // Raw saved/runtime coordinate descriptors carry candidate seasonal accessories
            // (including candidate umbrella in Items[3] and winter coat in Cloth[3]).
            // Project fallback descriptors through L+ Mode's 0x41d7ac(background=487, mode=1)
            // filter so candidate umbrellas and outdoor coats are never published onto the model.
            if (!alreadyLplusFiltered)
            {
                try
                {
                    if (!ownerAppearance.display_accessory_330.HasValue)
                        ownerAppearance.display_accessory_330 = -1;
                    if (!ownerAppearance.display_accessory_seen_32c.HasValue)
                        ownerAppearance.display_accessory_seen_32c = 0u;
                    working = LovePlusVisibleFashion.PrepareLover(
                        girl, working, 487, 1,
                        coatEquip: 0u, outerEquip: 1u,
                        database, ownerAppearance);
                }
                catch
                {
                    working.Cloth[3] = -1;
                    working.Variants[3] = 0;
                    for (var slot = 0; slot < 4; slot++)
                        working.Items[slot] = -1;
                }
            }

            var view = new CharacterState
            {
                HasInitialAppearance = true,
                CoatEquip = 0u,
                OuterEquip = 1u,
                DirectPublishedAppearance = working.Copy()
            };
            RestoreCoordinateAppearance(view, girl, working);
            view.HasCloth = working.Cloth.Any(value => value >= 0);
            view.HasCommittedFashion = view.HasCloth;
            var cloth = EffectiveClothResolutions(girl, view);
            return cloth.Count == 0 ? null : BuildCommittedState(girl, view, cloth[0], cloth);
        }

        private void PublishCommittedVisualState(uint storyGirl, CharacterState state)
        {
            if (!state.HasCloth || !state.HasCommittedFashion ||
                state.HasPendingFashion || database == null)
            {
                return;
            }
            PrepareEquipmentOwner(storyGirl, state);
            var effectiveCloth =
                EffectiveClothResolutions(storyGirl, state);
            var effectivePrimary = effectiveCloth.FirstOrDefault();
            if (effectivePrimary != null)
            {
                state.CommittedDescriptor = VisibleAppearance(storyGirl,state);
                FashionCommitted?.Invoke(
                    BuildCommittedState(
                        storyGirl,
                        state,
                        effectivePrimary,
                        effectiveCloth));
                PublishVisualState(
                    storyGirl, state, effectivePrimary, effectiveCloth);
                TryPublishVisualVariant(state, effectivePrimary);
            }
        }

        private void PublishAppearanceState(uint storyGirl, CharacterState state)
        {
            if (state.HasCloth && state.HasCommittedFashion &&
                !state.HasPendingFashion)
            {
                return;
            }
            var shown = VisibleAppearance(storyGirl, state);
            AppearanceChanged?.Invoke(
                new LovePlusFashionAppearanceState(
                    storyGirl,
                    HasTitleVisibleOwner(storyGirl) ? VisibleHairResolution(storyGirl, state) : state.HairResolution,
                    state.HairColor,
                    state.SuntanMode,
                    state.SuntanStrength,
                    VisibleGeneratedItems(storyGirl, state),
                    shown.ColorKind,
                    shown.HairVariant));
        }

        private LovePlusCommittedFashionState BuildCommittedState(
            uint girlAxis,
            CharacterState state,
            LovePlusFashionResolution resolution,
            IEnumerable<LovePlusFashionResolution> clothResolutions)
        {
            var shown = VisibleAppearance(girlAxis, state);
            return new LovePlusCommittedFashionState(
                girlAxis,
                resolution,
                VisibleHairResolution(girlAxis, state),
                VisibleActiveItems(girlAxis, state),
                state.HairColor,
                state.SuntanMode,
                state.SuntanStrength,
                state.CoordinateContext,
                state.Mp3Equip,
                state.CoatEquip,
                state.OuterEquip,
                clothResolutions,
                VisibleGeneratedItems(girlAxis, state),
                shown.ColorKind,
                shown.HairVariant);
        }

        private IEnumerable<uint> VisibleGeneratedItems(
            uint storyGirl,
            CharacterState state) =>
            VisibleAppearance(storyGirl, state).GeneratedItems
                .Where(value => value >= 0)
                .Select(value => (uint)value);

        private IEnumerable<uint> VisibleActiveItems(
            uint storyGirl,
            CharacterState state)
        {
            var shown = VisibleAppearance(storyGirl, state);
            return shown.GeneratedItems.Where(value => value >= 0)
                .Concat(shown.Items.Where(IsRenderableItem)).Select(value => (uint)value)
                .Distinct();
        }

        private LovePlusCoordinateAppearance VisibleAppearance(uint girl, CharacterState state)
        {
            var appearance = CaptureCoordinateDescriptor(state);
            if (HasTitleVisibleOwner(girl)) return PrepareTitleVisibleAppearance(girl, state, appearance);
            if (state.DirectPublishedAppearance != null) return state.DirectPublishedAppearance.Copy();
            var itemMask = scriptItemMask?.Read(girl) ?? 0;
            if (state.LplusActivityProps != null)
            {
                var lplusLover = coordinateEnvironment.CurrentLoverAppearance?.Invoke(girl) ??
                    throw new InvalidOperationException("Original L+ visible appearance needs its Lover owner.");
                //1f3664 always uses original41d7ac background487/mode1,
                //then applies activity props to the visible copy only.
                var lplusVisible = LovePlusVisibleFashion.PrepareLover(girl, appearance, 487, 1,
                    state.CoatEquip, state.OuterEquip, database, lplusLover, itemMask);
                return state.LplusActivityProps.ApplyVisible(lplusVisible);
            }
            // Standalone inspectors have no ScriptProcess background and use
            // the original unfiltered descriptor path (prepare argument 4=0).
            if (coordinateEnvironment.CurrentBackground == null) return appearance;
            var nativeState = coordinateEnvironment.CurrentState?.Invoke();
            var lover = coordinateEnvironment.CurrentLoverAppearance?.Invoke(girl);
            var prepared = lover == null ? LovePlusVisibleFashion.PrepareFriend(girl, appearance,
                coordinateEnvironment.CurrentBackground(), state.ActivityMode.Value,
                state.CoatEquip, state.OuterEquip, database, itemMask) :
                LovePlusVisibleFashion.PrepareLover(girl, appearance,
                    coordinateEnvironment.CurrentBackground(), state.ActivityMode.Value,
                    state.CoatEquip, state.OuterEquip, database, lover, itemMask);
            return nativeState == null ? prepared : LovePlusScriptUmbrella.Apply(girl, prepared,
                coordinateEnvironment.CurrentResolvedBackground?.Invoke() ?? -1,
                coordinateEnvironment.CurrentScriptWeather?.Invoke() ?? nativeState.NativeWeather.weather,
                coordinateEnvironment.CurrentScriptUmbrellaMode?.Invoke() ?? 1u, itemMask,
                coordinateEnvironment.CurrentScriptDateUmbrellaPending?.Invoke(),
                coordinateEnvironment.IsLplusActive?.Invoke() == true);
        }

        private LovePlusFashionResolution VisibleHairResolution(uint girl, CharacterState state)
        {
            var selector = VisibleAppearance(girl, state).Hair;
            if (selector == state.HairSelector) return state.HairResolution;
            var record = LovePlusCoordinateAccessories.GetHairBySelector(girl, selector);
            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl);
            if (record != null && database.TryResolveHair(axis, (uint)record.style, (uint)record.family, out var hair))
                return hair;
            return LovePlusNativeSpecialHair.TryResolve(axis, unchecked((uint)selector), out var special) ? special : null;
        }

        private void PrepareEquipmentOwner(
            uint storyGirl,
            CharacterState state)
        {
            if (database == null ||
                !database.TryGetMp3EquipmentRule(
                    storyGirl, state.Mp3Equip, out var rule))
            {
                return;
            }
            // 0x41d7d0..0x41d904 changes the persistent owner BEFORE
            // copying its visible descriptor. Capture methods stay read-only.
            var body = state.ClothSlotSelectors[0];
            var item = checked((uint)rule.item_selector);
            var add = rule.item_action == "add" ||
                (body.HasValue && rule.AddsItemFor(body.Value));
            if (add)
            {
                InsertItem(state, item);
            }
            else
            {
                var index = Array.IndexOf(state.ItemSlots, (uint?)item);
                if (index >= 0) state.ItemSlots[index] = null;
            }
            if (!body.HasValue || !rule.TryMapBody(body.Value, out var mapped))
            {
                return;
            }
            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(storyGirl);
            if (!database.TryResolveCloth(axis, mapped, 0, out var resolution))
                throw new InvalidOperationException($"Native equipment body is unresolved: {mapped}.");
            // 0x41d3ec: the remap always uses variant zero, clears the outer
            // slot unless the base record is type 1, applies linked legs,
            // then replaces manual items with this cloth's native additions.
            ApplyBodyOuterPolicy(state, resolution.Record);
            state.ClothSlotSelectors[0] = mapped;
            state.ClothSlotVariants[0] = 0;
            state.ClothSlots[0] = resolution;
            state.ClothSelector = mapped;
            state.ClothVariant = 0;
            ApplyLinkedLegState(state, axis, resolution);
            ApplyBodyItemResetPolicy(state);
            ClearManualItemSlots(state);
            AddClothImplicitItems(state, mapped);
        }

        private static void ApplyBodyOuterPolicy(
            CharacterState state, LovePlusFashionRecordData baseRecord)
        {
            // 0x41d4dc..0x41d500 inspects variant zero, even when the
            // requested visible variant is different.
            state.BodyField05 = unchecked((sbyte)Convert.ToByte(
                baseRecord.raw_hex.Substring(10, 2), 16));
            if (baseRecord.type == 1) return;
            state.ClothSlotSelectors[1] = null;
            state.ClothSlotVariants[1] = 0;
            state.ClothSlots[1] = null;
        }

        private static void ApplyBodyItemResetPolicy(CharacterState state)
        {
            // 0x41d510 / 0x41d5c8: only the signed -1 field clears slot 3
            // and the four leading item slots. Other bodies preserve them.
            if (state.BodyField05 != -1) return;
            state.ClothSlotSelectors[3] = null;
            state.ClothSlotVariants[3] = 0;
            state.ClothSlots[3] = null;
            Array.Clear(state.ItemSlots, 0, 4);
        }

        private IReadOnlyList<LovePlusFashionResolution>
            EffectiveClothResolutions(uint storyGirl, CharacterState state)
        {
            if (HasTitleVisibleOwner(storyGirl) || state.DirectPublishedAppearance != null ||
                coordinateEnvironment.CurrentBackground != null)
            {
                var shown = VisibleAppearance(storyGirl, state);
                var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(storyGirl);
                if (HasTitleVisibleOwner(storyGirl))
                    return Enumerable.Range(0, 4).Select(slot => shown.Cloth[slot] >= 0 &&
                        LovePlusTitleVisibleFashion.TryResolveCloth(database, axis, (uint)shown.Cloth[slot],
                            shown.Variants[slot], out var titleCloth) ? titleCloth : null)
                        .Where(value => value != null).ToArray();
                return Enumerable.Range(0, 4).Select(slot => shown.Cloth[slot] >= 0 &&
                    database.TryResolveVisibleCloth(axis, (uint)shown.Cloth[slot], shown.Variants[slot], out var resolved)
                    ? resolved : null).Where(value => value != null).ToArray();
            }
            var resolutions = state.ClothSlots.ToArray();
            if (state.CoatEquip == 1)
            {
                resolutions[3] = null;
            }
            if (state.OuterEquip == 0 && resolutions[0] != null &&
                database.TryResolveOuterUnequippedCloth(
                    LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                        storyGirl),
                    resolutions[0].Selector,
                    resolutions[0].Variant,
                    out var outerBase))
            {
                resolutions[0] = outerBase;
            }
            return resolutions.Where(value => value != null).ToArray();
        }

        private static int ClothSlotForRecord(
            LovePlusFashionRecordData record)
        {
            if (record.family == "leg")
            {
                return 2;
            }
            switch (record.type)
            {
                case 2:
                    return 1;
                case 3:
                    return 3;
                case 0:
                case 1:
                case 4:
                    return 0;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(record.type), record.type,
                        "LovePlus cloth FSP type must be 0..4.");
            }
        }

        private void PublishVisualState(
            uint storyGirl,
            CharacterState state,
            LovePlusFashionResolution resolution,
            IEnumerable<LovePlusFashionResolution> clothResolutions)
        {
            if (resolution.DemoVariant != null)
            {
                var shown = VisibleAppearance(storyGirl, state);
                VisualStateRequested?.Invoke(
                    new LovePlusFashionVisualState(
                        resolution,
                        VisibleHairResolution(storyGirl, state),
                        VisibleActiveItems(storyGirl, state),
                        state.HairColor,
                        state.SuntanMode,
                        state.SuntanStrength,
                        state.Mp3Equip,
                        clothResolutions,
                        shown.ColorKind,
                        shown.HairVariant));
            }
        }

        private void TryPublishVisualVariant(
            CharacterState state,
            LovePlusFashionResolution resolution)
        {
            if (state.VisualVariantPublished || resolution.DemoVariant == null ||
                !resolution.DemoVariant.RequiredItemsSatisfied(
                    ActiveItemSet(state)))
            {
                return;
            }
            state.VisualVariantPublished = true;
            Debug.Log(
                $"LOVEPLUS_FASHION_VISUAL_COMPOSITE_READY: " +
                $"presentationAxis={resolution.CharacterAxis}, selector={resolution.Selector}, " +
                $"variant={resolution.Variant}, " +
                $"items=[{string.Join(",", ActiveItems(state))}]", this);
            VisualVariantRequested?.Invoke(resolution);
        }

        private void PublishItemVisualState(uint girlAxis, CharacterState state) =>
            ItemVisualStateRequested?.Invoke(BuildItemVisualState(girlAxis, state));

        private LovePlusFashionItemVisualState BuildItemVisualState(uint girlAxis, CharacterState state)
        {
            var shown = state.HasCloth && state.HasCommittedFashion ? VisibleAppearance(girlAxis, state) :
                CaptureCoordinateAppearance(girlAxis);
            if ((!state.HasCloth || !state.HasCommittedFashion) && coordinateEnvironment.CurrentBackground != null &&
                state.LplusActivityProps == null && state.DirectPublishedAppearance == null && !HasTitleVisibleOwner(girlAxis))
            {
                // Native3ebb1c applies the umbrella layer on every on-character
                // publication, including when no new outfit was committed.
                // Keep the raw Fashion slots unchanged; this is a visible copy.
                var native = coordinateEnvironment.CurrentState?.Invoke();
                if (native != null)
                    shown = LovePlusScriptUmbrella.Apply(girlAxis, shown,
                        coordinateEnvironment.CurrentResolvedBackground?.Invoke() ?? -1,
                        coordinateEnvironment.CurrentScriptWeather?.Invoke() ?? native.NativeWeather.weather,
                        coordinateEnvironment.CurrentScriptUmbrellaMode?.Invoke() ?? 1u,
                        scriptItemMask?.Read(girlAxis) ?? 0,
                        coordinateEnvironment.CurrentScriptDateUmbrellaPending?.Invoke(),
                        coordinateEnvironment.IsLplusActive?.Invoke() == true);
            }
            return new LovePlusFashionItemVisualState(
                girlAxis,
                shown.Items.Select(value => IsRenderableItem(value) ? (uint?)value : null),
                Array.Empty<uint>(),
                state.PresentBoxItemSelector,
                IsPresentBoxVisible(girlAxis),
                shown.GeneratedItems.Where(value => value >= 0).Select(value => (uint)value),
                state.HasCommittedFashion);
        }

        // 421d6c stores the raw number independently of FSP/model availability.
        private bool IsRenderableItem(int value) =>
            value >= 0 && database != null &&
            (database.TryGetItemSelector((uint)value, out _) ||
             LovePlusNativeSpecialItem.Contains((uint)value));

        private static uint[] ActiveItems(CharacterState state) =>
            state.ItemSlots
                .Concat(state.GeneratedItemSlots)
                .Where(value => value.HasValue)
                .Select(value => value.Value)
                .ToArray();

        private static HashSet<uint> ActiveItemSet(CharacterState state) =>
            new HashSet<uint>(ActiveItems(state));

        private CharacterState RequireState(uint girlAxis)
        {
            if (girlAxis >= states.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(girlAxis), $"LovePlus girl axis must be 0..2, received {girlAxis}.");
            }
            return states[girlAxis];
        }
    }
}
