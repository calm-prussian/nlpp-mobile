using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureFashionDisplayCommands(ScenarioRuntime runtime, LovePlusLoverModeState lover, byte replay,
            object itemMaskManager, Action validateItemMaskManager)
        {
            if (runtime == null || fashionPresentation == null || lover == null) throw new ArgumentNullException();
            var manager = ResolveScriptFashionManager(runtime, lover);
            var validateManager = ScriptFashionManagerValidation(runtime, manager);
            LovePlusFashionDisplayCommands.Bind(runtime, new LovePlusFashionDisplayCommands.Inputs
            {
                ItemMask = fashionPresentation.SelectScriptItemMaskOwner(itemMaskManager),
                Coordinate = (kind, girl) => ComposeScriptFashion(runtime, lover, kind, girl),
                CurrentGirl = () => ResolveScriptDisplayedGirl(runtime, lover),
                Clock = () => runtime.ScriptInputClock ??
                    throw new NotSupportedException("Fashion display has no actual Process clock."),
                AcquireOwner = girl => new LovePlusFashionDisplayCommands.Owner
                {
                    Cache = fashionPresentation.ShoppingSwimwearCache(manager, girl),
                    AcquireAppearance = () => LovePlusDramaHair.AcquireLover(girl, lover),
                    ApplyClothing = (slot, selector, variant) =>
                        fashionPresentation.ApplyFashionShowClothing(girl, slot, selector, variant),
                    ApplyHair = (selector, family, style) =>
                        fashionPresentation.ApplyFashionShowHair(girl, selector, family, style),
                    ApplySchoolFallback = clock =>
                        fashionPresentation.ApplyFashionShowSchoolFallback(girl, clock, lover, runtime.GameState)
                },
                Validate = () =>
                {
                    validateManager();
                    validateItemMaskManager();
                }
            });
        }

        private void ComposeScriptFashion(ScenarioRuntime runtime, LovePlusLoverModeState lover, byte kind, uint girl)
        {
            if (fashionPresentation.IsCoordinateLocked(girl)) return;
            if (lover != null && lover.IsActive && lover.GirlId == girl &&
                lover.Appearance != null && lover.FashionRelationship != null &&
                lover.CharacterType.HasValue && lover.Feeling.HasValue)
            {
                // 0x419ebc: context 9 and >32 recurse into context 1.
                if (kind == 9 || kind > 32) kind = 1;
                if (kind == 6)
                {
                    fashionPresentation.ApplyScriptSchoolSwimsuit(runtime, lover, girl);
                    return;
                }
                // 0x43dd44 leaves FashionManager+0x18 (Inventory) null for Gallery/Capsule;
                // 0x41d30c/0x41a0fc treat a null inventory as owning no secondary items.
                Func<int, bool> owns = lover.Inventory == null
                    ? (Func<int, bool>)(_ => false)
                    : item => lover.Inventory.TryReadSecondaryOwned(item, out var owned)
                        ? owned
                        : throw new InvalidOperationException("Original clothing inventory is unavailable.");
                Func<int, bool> ownsSpecial = lover.Inventory == null
                    ? (Func<int, bool>)(_ => false)
                    : lover.Inventory.ReadDateAccessoryOwnership;
                var clock = runtime.ScriptInputClock ??
                    throw new InvalidOperationException("Script coordinate requires the actual Process clock.");
                var tan = fashionPresentation.CaptureLplusSuntanOverride(girl);
                var equipment = fashionPresentation.CaptureEquipment(girl);
                var charm = unchecked((short)new LovePlusPlayerAbilityState(runtime.GameState).Get(3));
                var activityMode = fashionPresentation.ReadActivityAppearanceMode(girl);
                var specialEvent = runtime.GameState.ReadU8Flag(0x0400083b) != 0;
                if (kind == 10 || kind == 15)
                {
                    var outfit = LovePlusLplusNightwear.Prepare(girl, kind, clock, lover,
                        owns, ownsSpecial, runtime.GameState.NextRandom, equipment, charm,
                        fashionPresentation.CaptureLplusCasual(girl),
                        activityMode: activityMode, suntanOverride: tan.Mode, overrideStrength: tan.Strength);
                    fashionPresentation.ApplyLplusNightwear(girl, kind, outfit);
                    return;
                }
                var personality = lover.CharacterType.Value;
                var feeling = lover.Feeling.Value;
                var previousCasual = fashionPresentation.CaptureLplusCasual(girl);
                var previousTemporary = fashionPresentation.CaptureLplusTemporary(girl);
                var background = LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime);
                if (kind == 0 || kind == 1)
                {
                    var appearance = lover.Appearance.Copy();
                    var relationship = lover.FashionRelationship.Copy();
                    var prepared = LovePlusLoverMeetingCoordinate.Prepare(girl, kind, clock,
                        background, personality, feeling, appearance, relationship,
                        owns, ownsSpecial, runtime.GameState.NextRandom, equipment, charm,
                        runtime.GameState, LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock),
                        previousCasual, specialEvent, activityMode, tan.Mode, tan.Strength);
                    lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = appearance, Relationship = relationship });
                    fashionPresentation.ApplyMeetingOutfit(girl, prepared);
                    return;
                }
                if (kind == 2 || kind == 23)
                {
                    var appearance = lover.Appearance.Copy();
                    var relationship = lover.FashionRelationship.Copy();
                    var privateOutfit = LovePlusLoverCasualCoordinate.Prepare(girl, kind, clock,
                        personality, feeling, appearance, relationship,
                        owns, ownsSpecial, runtime.GameState.NextRandom, equipment, charm,
                        previousCasual, specialEvent, activityMode,
                        kind == 2 ? previousTemporary : null, tan.Mode, tan.Strength);
                    lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = appearance, Relationship = relationship });
                    fashionPresentation.ApplyScheduledCasualOutfit(girl, kind, privateOutfit);
                    return;
                }
                if (kind == 3 || kind == 22)
                {
                    var level = LovePlusGirlFeelingRules.Level(personality, feeling);
                    LovePlusLoverDateCoordinate.PreparedOutfit dateOutfit;
                    if (kind == 3 && previousTemporary?.IsValid == true)
                    {
                        var owner = lover.Appearance.Copy();
                        var outfitRelationship = lover.FashionRelationship.Copy();
                        var reuse = LovePlusLoverDateCoordinate.Reuse(girl, clock.Month, personality, level, charm,
                            owner, outfitRelationship, new LovePlusLoverDateCoordinate.Result { Temporary = previousTemporary },
                            owns, ownsSpecial, runtime.GameState.NextRandom,
                            tan.Mode, tan.Strength, activityMode, specialEvent);
                        dateOutfit = new LovePlusLoverDateCoordinate.PreparedOutfit
                        {
                            Context = 3, Casual = previousCasual, Owner = owner, Relationship = outfitRelationship,
                            Coordinate = reuse, Clothing = new LovePlusLoverDateClothing.Result
                                { BodyStyle = LovePlusLoverDateAccessories.GetBody(girl, reuse.Appearance.Cloth[0])?.style ?? -1 }
                        };
                    }
                    else
                    {
                        dateOutfit = LovePlusLoverDateCoordinate.Prepare(girl, kind, clock.Month, personality,
                            feeling, level, charm, activityMode, LovePlusNativeLocationCoordinate.NormalizeBackground(background),
                            lover.Appearance, lover.FashionRelationship, owns, ownsSpecial, runtime.GameState.NextRandom,
                            tan.Mode, tan.Strength, specialEvent);
                    }
                    lover.ApplyPreparedDateAppearance(dateOutfit);
                    fashionPresentation.ApplyDateOutfit(girl, dateOutfit);
                    return;
                }
                if (kind == 4)
                {
                    var swimOutfit = LovePlusLoverSwimsuit.Prepare(girl, clock,
                        LovePlusNativeLocationCoordinate.NormalizeBackground(background), personality, feeling, charm,
                        lover.Appearance, lover.FashionRelationship, owns, ownsSpecial, runtime.GameState.NextRandom,
                        new LovePlusLoverSwimsuit.Cache(), runtime.GameState, previousTemporary, previousCasual,
                        equipment: equipment, suntanOverride: tan.Mode, overrideStrength: tan.Strength,
                        activityMode: activityMode);
                    lover.ApplyPreparedDateAppearance(swimOutfit);
                    fashionPresentation.ApplyDateOutfit(girl, swimOutfit);
                    return;
                }
                if (kind == 8)
                {
                    var titleOwner = lover.Appearance.Copy();
                    if (previousCasual != null && titleOwner.casual_descriptor_0c == null)
                        titleOwner.casual_descriptor_0c = previousCasual.Copy();
                    var titleOutfit = LovePlusTitleLoverCoordinate.Prepare(girl, clock,
                        persistentSession?.StoryMode?.Profile,
                        persistentSession?.Progression?.ProfileConfessionDate ?? lover.RelationshipStartedDate,
                        personality, feeling, titleOwner, lover.FashionRelationship,
                        owns, ownsSpecial, runtime.GameState.NextRandom, runtime.GameState,
                        equipment, charm, titleSystemState?.SpecialClothesAvailable((int)girl) ?? false);
                    lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = titleOutfit.Owner, Relationship = titleOutfit.Relationship });
                    fashionPresentation.ApplyMeetingOutfit(girl, titleOutfit.Outfit);
                    return;
                }
                if (kind >= 12 && kind <= 14)
                {
                    var history = fashionPresentation.CaptureLplusCoordinateHistory(girl);
                    var altOwner = lover.Appearance.Copy();
                    if (history.Casual == null && altOwner.casual_descriptor_0c == null)
                        altOwner.casual_descriptor_0c = new LovePlusCoordinateAppearance();
                    var specialItems = new LovePlusLoverSpecialItemState(runtime.GameState);
                    var alternate = LovePlusLplusAlternateCoordinate.Prepare(new LovePlusLplusAlternateCoordinate.Inputs
                    {
                        Girl = girl,
                        Context = kind,
                        Clock = clock,
                        Personality = personality,
                        Feeling = feeling,
                        Charm = charm,
                        Equipment = equipment,
                        ActivityMode = activityMode,
                        SuntanOverride = tan.Mode,
                        OverrideStrength = tan.Strength,
                        Owner = altOwner,
                        Relationship = lover.FashionRelationship,
                        History = history,
                        State = runtime.GameState,
                        OwnsItem = owns,
                        OwnsSpecialItem = ownsSpecial,
                        NextRandom = runtime.GameState.NextRandom,
                        ReadEventMask = () => runtime.GameState.ReadNativeValue(
                            LovePlusLoverSpecialItemState.EnabledAvailabilityKey) == 1
                            ? LovePlusLplusEventClothingMask.ReadFromPresentOwner(girl, specialItems)
                            : 0u,
                        SpecialContentAvailable = titleSystemState?.SpecialClothesAvailable((int)girl) ?? false,
                        SpecialEvent = specialEvent
                    });
                    lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = alternate.Owner, Relationship = alternate.Relationship });
                    fashionPresentation.ApplyLplusAlternateCoordinate(girl, alternate, publishAppearance: true);
                    return;
                }
                if (kind >= 16 && kind <= 18)
                {
                    var appearance = lover.Appearance.Copy();
                    var relationship = lover.FashionRelationship.Copy();
                    var lookKind = -1;
                    var look = LovePlusLoverMeetingCoordinate.PrepareLook(girl, kind, clock,
                        background, personality, feeling, appearance, relationship,
                        owns, ownsSpecial, runtime.GameState.NextRandom, equipment, charm,
                        ref lookKind, previousCasual, specialEvent);
                    lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = appearance, Relationship = relationship });
                    fashionPresentation.ApplyMeetingOutfit(girl, look);
                    return;
                }
                if (kind == 26)
                {
                    var appearance = lover.Appearance.Copy();
                    var relationship = lover.FashionRelationship.Copy();
                    var travelSpecial = LovePlusLoverTravelSpecialCoordinate.Prepare(girl, clock,
                        personality, feeling, appearance, relationship, owns, ownsSpecial,
                        runtime.GameState.NextRandom, equipment, charm,
                        previousCasual ?? appearance.casual_descriptor_0c ?? new LovePlusCoordinateAppearance(),
                        specialEvent);
                    lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = appearance, Relationship = relationship });
                    fashionPresentation.ApplyTravelOutfit(girl, travelSpecial);
                    return;
                }
                if (kind >= 27 && kind <= 32)
                {
                    var tripKind = (kind - 27) / 2 + 1;
                    var tripDay = (kind - 27) % 2;
                    var previousTrips = (int)runtime.GameState.ReadU8Flag(0x04000885u + (uint)tripKind);
                    var atamiHairFlag = runtime.GameState.ReadBitFlag(0x0400069e) != 0;
                    var appearance = lover.Appearance.Copy();
                    var relationship = lover.FashionRelationship.Copy();
                    var travel = LovePlusLoverTravelCoordinate.Prepare(girl, tripKind, tripDay, clock,
                        previousTrips, personality, feeling, appearance, relationship, owns, ownsSpecial,
                        runtime.GameState.NextRandom, equipment, charm, atamiHairFlag, previousCasual);
                    lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = appearance, Relationship = relationship });
                    fashionPresentation.ApplyTravelOutfit(girl, travel);
                    return;
                }
                // Fixed Lover compositions (5, 7, 11, 19, 20, 21, 24, 25): run the full
                // 0x419428..0x41aa14 Lover pipeline (ordinary rebuild, slots, Complete tail, casual cache).
                if (fashionPresentation.ApplyLoverFixedCoordinate(runtime, lover, kind, girl, owns, ownsSpecial))
                    return;
            }
            fashionPresentation.CoordinateFromScript(runtime, lover, kind, girl);
        }

        //7291c0: Process+e4 and the actual Relationship root, shared by
        //fashion display and Scene83. Replay byte and visible actor are not substitutes.
        private uint ResolveScriptDisplayedGirl(ScenarioRuntime runtime, LovePlusLoverModeState lover)
        {
            if (eventGalleryReplay)
                return (eventGalleryContext ?? throw new InvalidOperationException("The Gallery root is unavailable.")).CurrentGirl;
            if (activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveEvent != null)
                return loverArchiveEvent.ResolveFashionDisplayGirl();
            //72693c cannot return a Lover in native mode1/3, independently
            //of e4. SkipModeHome4c150c explicitly supplies Context+98=0.
            if (lover.NativeMode != 2) return uint.MaxValue;
            if (activePlayMode != DemoPlayMode.Skip && activePlayMode != DemoPlayMode.ScheduledEvent && activePlayMode != DemoPlayMode.LplusHome &&
                activePlayMode != DemoPlayMode.LoverDate && activePlayMode != DemoPlayMode.CallingDate &&
                activePlayMode != DemoPlayMode.DokodemoDate &&
                activePlayMode != DemoPlayMode.LoverTravel &&
                !(activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveDate != null))
                throw new NotSupportedException("This host's Process+e4 has not been observed.");
            if (lover.NativeMode == 2 && !lover.HasNativeRecord)
                throw new NotSupportedException("The current Lover record is unknown.");
            return lover.NativeMode == 2 ? unchecked((uint)lover.GirlId) : uint.MaxValue;
        }

        private object ResolveScriptFashionManager(ScenarioRuntime runtime, LovePlusLoverModeState lover)
        {
            if (eventGalleryReplay)
                return (eventGalleryContext ?? throw new InvalidOperationException("The Gallery Fashion root is unavailable.")).FashionManagerOwner;
            if (activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveEvent != null)
                return loverArchiveEvent.FashionDisplayManagerOwner;
            if (activePlayMode == DemoPlayMode.Skip && skipSession != null)
                return skipSession;
            //The Home+d4 manager survives its ScriptProcess. Ordinary replay
            //borrows it too;4b5740 restores only the display descriptor, not
            //the shared+60 candidates or+6f last displayed hairstyle.
            if ((IsScheduledLoverScene || activePlayMode == DemoPlayMode.CallingDate) && lover.IsActive)
                return EnsureHomeScenePresentation().FashionManagerOwner;
            return (object)runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process ?? (object)runtime;
        }

        private Action ScriptFashionManagerValidation(ScenarioRuntime runtime, object manager)
        {
            var gallery = eventGalleryReplay ? eventGalleryContext : null;
            var ordinary = activePlayMode == DemoPlayMode.LoverArchiveReplay ? loverArchiveEvent : null;
            var home = homeStudioPresentation != null && ReferenceEquals(homeStudioPresentation.FashionManagerOwner, manager)
                ? homeStudioPresentation : null;
            var process = runtime.LoverScriptProcess;
            var stage = runtime.LoverDateStageContext;
            var stageProcess = stage?.Process;
            return () =>
            {
                if (!ReferenceEquals(scenarioDriver?.Runtime, runtime) || !ReferenceEquals(activeScenarioState, runtime.GameState))
                    throw new InvalidOperationException("Fashion manager belongs to a retired ScriptProcess.");
                if (!ReferenceEquals(runtime.LoverScriptProcess, process) || !ReferenceEquals(runtime.LoverDateStageContext, stage) ||
                    !ReferenceEquals(stage?.Process, stageProcess) || stage?.IsDisposed == true ||
                    process?.Kvs.IsDisposed == true || stageProcess?.Kvs.IsDisposed == true)
                    throw new InvalidOperationException("Fashion manager cannot borrow a replacement ScriptProcess.");
                if (gallery != null)
                {
                    if (!ReferenceEquals(eventGalleryContext, gallery)) throw new InvalidOperationException("The Gallery root has retired.");
                    gallery.Validate(runtime);
                }
                if (ordinary != null)
                {
                    if (!ReferenceEquals(loverArchiveEvent, ordinary)) throw new InvalidOperationException("The ordinary replay has retired.");
                    ordinary.RequireFashionDisplayBinding(runtime);
                }
                if (home != null && (home.IsRetired || !ReferenceEquals(homeStudioPresentation, home)))
                    throw new InvalidOperationException("The Home Fashion root has retired.");
            };
        }
    }
}
