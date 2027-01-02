using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusRenewalResourceAssets renewalDateResources;
        private LovePlusLegacySkinshipResources renewalDateLegacy;
        private LovePlusLegacySkinshipResources scheduledLegacy;
        private LovePlusLoverScheduledSkinshipSession scheduledInteraction;
        private LovePlusRenewalResourceAssets scheduledRenewalResources;
        private LovePlusOrdinaryDialogueCache scheduledDialogueCache;
        private LovePlusLoverDateTextScope scheduledItemText;
        private LovePlusLoverPlayerNameSession scheduledVoiceNames;
        private LovePlusLegacySkinshipResources lplusLegacy;
        private LovePlusLoverTravelSession travelSkinshipOwner;
        private ScenarioRuntime travelSkinshipRuntime;
        private LovePlusLoverSkinshipHost travelSkinshipHost;
        private LovePlusLoverSkinshipControlOwner travelSkinshipControl;
        private LovePlusLegacySkinshipResources travelLegacy;
        private LovePlusLegacySkinshipSession travelLegacySession;
        private LovePlusRenewalResourceAssets travelRenewalResources;
        private LovePlusOrdinaryDialogueCache travelDialogueCache;
        // 0x3ef050 / 0x3ef740 indexes NativeUmbrella's allowed_backgrounds table by
        // the resolved resource background_id (10000+), not the logical selector.
        private int? CaptureUmbrellaQueryBackground() => backgroundPresentation?.Current?.Resource == null
            ? null : (int?)backgroundPresentation.CurrentRawBackground;
        private static uint ReadLegacyCharacterType(LovePlusProgressionState progression,int girl) =>
            progression.LoverMode.IsActive&&progression.LoverMode.GirlId==girl ?
                unchecked((uint)progression.LoverMode.CharacterType.Value) : unchecked((uint)progression.Relationship((uint)girl).CharacterType);
        private void BindLplusLegacyResources(NativeCommandRegistry commands)
        {
            lplusLegacy ??= new LovePlusLegacySkinshipResources(new LovePlusLegacySkinshipResourceAssets());
            lplusLegacy.Bind(scenarioDriver.Runtime,commands,girl=>ReadLegacyCharacterType(persistentSession.Progression,girl));
        }
        private void DisposeLoverDateSkinshipResources()
        {
            if (scenarioPresentation != null) scenarioPresentation.DialogueCache = null;
            DisposeLegacyDateSkinship();
            renewalDateLegacy?.Dispose(); renewalDateLegacy=null;
            renewalDateInteraction?.Control.Dispose();
            renewalDateResources?.Dispose(); renewalDateResources = null;
        }
        private LovePlusLoverDateSession renewalDateOwner;
        private LovePlusLoverSkinshipHost renewalDateHost;
        private LovePlusLoverDateSkinshipSession renewalDateInteraction;

        private LovePlusLoverSkinshipHost ConfigureLoverDateSkinshipRuntime(
            LovePlusLoverDateSession session, NativeCommandRegistry commands) =>
            ConfigureLoverDateSkinshipRuntime(session, commands, () => LovePlusRenewalVoiceConditions.Capture(
                session.Date.CurrentBackground, LovePlusRenewalDateContext.Clock(session),
                fashionPresentation.CaptureVisibleCoordinateAppearance((uint)session.Progression.LoverMode.GirlId)));

        // Call after constructing the stage VM and before starting it. The
        // DatePlay transaction, and therefore its controller hearts, survive
        // stage-script disposal. A different date receives a new controller.
        private LovePlusLoverSkinshipHost ConfigureLoverDateSkinshipRuntime(
            LovePlusLoverDateSession session, NativeCommandRegistry commands, Func<uint> touchConditionFlags)
        {
            if (session == null || commands == null || touchConditionFlags == null) throw new ArgumentNullException();
            if (!ReferenceEquals(renewalDateOwner, session))
            {
                DisposeLoverDateSkinshipResources();
                renewalDateOwner = session;
                ordinaryScenePresentation = new LovePlusOrdinaryScenePresentationState();
                scenarioPresentation.DialogueCache = new LovePlusOrdinaryDialogueCache();
                renewalDateLegacy=new LovePlusLegacySkinshipResources(new LovePlusLegacySkinshipResourceAssets());
                renewalDateInteraction = new LovePlusLoverDateSkinshipSession(session, touchConditionFlags,
                    resourcesReady: null, present: BeginLoverRenewalStage);
                renewalDateResources = new LovePlusRenewalResourceAssets();
                renewalDateInteraction.Control.BindResources(renewalDateResources,
                    () => backgroundPresentation?.Current?.Resource == null ? -1 : unchecked((int)backgroundPresentation.Current.Resource.background_id));
                BindLegacyKissDrawPresentation(renewalDateInteraction.Control, renewalDateResources);
                renewalDateHost = renewalDateInteraction.Host;
            }
            BindLoverRenewalSkinship(scenarioDriver.Runtime, renewalDateHost);
            ConfigureRenewalInterludes(commands);
            renewalDateInteraction.Bind(commands, scenarioDriver.Runtime);
            ConfigureOrdinaryStarEffects(renewalDateInteraction.Control);
            renewalDateHost.BindShortKissCommand(commands,
                () => renewalDateInteraction.Control.KissEventKind,
                () => backgroundPresentation?.Current?.Resource == null ? -1 :
                    unchecked((int)backgroundPresentation.Current.Resource.background_id));
            renewalDateLegacy.Bind(scenarioDriver.Runtime,commands,girl=>ReadLegacyCharacterType(session.Progression,girl));
            ConfigureLegacyDateSkinship(commands);
            ConfigureOrdinarySceneBackup(commands);
            if (renewalDateHost.InterruptEnabled) SetOrdinaryDialogueInput(true);
            return renewalDateHost;
        }

        private void ConfigureLoverSkinshipRuntime(NativeCommandRegistry commands)
        {
            // Live scheduled scripts use the full persistent checkpoint or the
            // isolated Skip transaction (4c04f4/4c0690 SkinshipControlOwner 0xcf).
            if (!IsScheduledLoverScene || ScheduledLoverProgression?.LoverMode.IsActive != true ||
                !IsDeferredScene && !IsSkipActionScene && !persistentSession.HasScheduledEventCheckpoint) return;
            var clock = CurrentLoverScriptTime ??
                throw new InvalidOperationException("Scheduled interaction requires its checkpoint's script clock.");
            var progression = ScheduledLoverProgression;
            var calendar = new LovePlusLoverCalendar(ScheduledLoverStory.Profile,
                progression.ProfileConfessionDate, progression.LoverMode.GirlId);
            var interaction = new LovePlusLoverScheduledSkinshipSession(activeScenarioState, progression,
                playerActiveSession?.State, clock, calendar, () => backgroundPresentation.CurrentScriptBackground,
                () => LovePlusRenewalVoiceConditions.Capture(backgroundPresentation.CurrentScriptBackground, clock,
                    fashionPresentation.CaptureVisibleCoordinateAppearance((uint)progression.LoverMode.GirlId)),
                legacyReady: null);
            // Binding disposes the previous scene; publish the new owner after it.
            BindLoverRenewalSkinship(scenarioDriver.Runtime, interaction.Host);
            scheduledInteraction = interaction;
            ConfigureOrdinaryStarEffects(interaction.Control);
            scheduledRenewalResources = new LovePlusRenewalResourceAssets();
            interaction.Control.BindResources(scheduledRenewalResources,
                () => backgroundPresentation?.Current?.Resource == null ? -1 :
                    unchecked((int)backgroundPresentation.Current.Resource.background_id));
            BindLegacyKissDrawPresentation(interaction.Control, scheduledRenewalResources);
            if (!IsDeferredScene) interaction.Process.CopyHomeActionMap(scheduledActionMap);
            interaction.Bind(commands, scenarioDriver.Runtime);
            ConfigureScheduledInteractionFashion(commands, interaction);
            interaction.Host.BindShortKissCommand(commands, () => interaction.Control.KissEventKind,
                () => backgroundPresentation?.Current?.Resource == null ? -1 :
                    unchecked((int)backgroundPresentation.Current.Resource.background_id));
            ConfigureRenewalInterludes(commands);
            scheduledLegacy=new LovePlusLegacySkinshipResources(new LovePlusLegacySkinshipResourceAssets());
            scheduledLegacy.Bind(scenarioDriver.Runtime,commands,girl=>ReadLegacyCharacterType(progression,girl));
            ConfigureScheduledLegacySkinship(commands, interaction,
                () => LovePlusRenewalVoiceConditions.Capture(backgroundPresentation.CurrentScriptBackground, clock,
                    fashionPresentation.CaptureVisibleCoordinateAppearance((uint)progression.LoverMode.GirlId)));
            LovePlusVisibleFashionQueries.Configure(commands, fashionPresentation.CaptureVisibleCoordinateAppearance);
            var runtime = scenarioDriver.Runtime;
            LovePlusLoverDateUmbrellaQuery.ConfigureScheduled(commands, runtime, interaction.Process,
                CaptureUmbrellaQueryBackground, CaptureInteractionQueryAppearance);
            if (IsSkipActionScene)
            {
                skipText = CreateLoverHomeTextScope();
                BindLoverCallingNameText(skipText, activeScenarioState, progression.LoverMode, ScheduledLoverStory.Profile);
                skipText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(clock));
                BindSceneCallingNameVoice(ref skipVoiceNames, skipText,
                    activeScenarioState, progression.LoverMode, ScheduledLoverStory.Profile);
                ConfigureScheduledTravelInvitation(commands, interaction, calendar);
                LovePlusLoverPledgeState.Configure(commands, skipText.SetNativeSlot, () => progression.LoverMode.GirlId);
            }
            else
            {
                scheduledItemText = CreateLoverHomeTextScope();
                BindLoverCallingNameText(scheduledItemText, activeScenarioState, progression.LoverMode, ScheduledLoverStory.Profile);
                scheduledItemText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(clock));
                var entry = storyModeSession?.StoryMode.PendingFollowupEvent;
                if (storyModeSession?.IsExecutingLoverHomeSecondary == true && entry != null && entry.Type == 8 && entry.Subtype == 0x2f)
                {
                    interaction.Process.ConfigureSeasonalSpotChoices(commands, scheduledItemText.SetNativeSlot,
                        LovePlusFriendMailTextCatalog.LoadFromResources());
                    interaction.GuardSceneCommands(commands, 1098, 1099, 1100, 1101);
                }
                BindSceneCallingNameVoice(ref scheduledVoiceNames, scheduledItemText,
                    activeScenarioState, progression.LoverMode, ScheduledLoverStory.Profile);
                ConfigureScheduledTravelInvitation(commands, interaction, calendar);
                LovePlusLoverPledgeState.Configure(commands, scheduledItemText.SetNativeSlot, () => progression.LoverMode.GirlId);
            }
            scheduledDialogueCache = new LovePlusOrdinaryDialogueCache();
            scenarioPresentation.DialogueCache = scheduledDialogueCache;
            LovePlusOrdinarySceneCommands.BindStudioSlots(commands, EnsureHomeScenePresentation().State, backgroundPresentation);
            ConfigureHomeSceneBackup(commands);
            interaction.GuardSceneCommands(commands, 8, 747, 748, 849, 890, 893, 913, 967, 43, 226, 228, 516, 517, 815, 518, 951, 1018, 1161,
                1151, 1152, 1153, 1154, 1155, 1156, 1157, 1158, 1159, 1177, 1009, 351, 345, 972, 968);
        }

        private void ConfigureTravelSkinshipRuntime(NativeCommandRegistry commands, LovePlusLoverTravelSession session)
        {
            if (session == null || !session.Progression.LoverMode.IsActive) return;
            var runtime = scenarioDriver.Runtime;
            var clock = loverTravelScriptClock;
            var state = session.State;
            var lover = session.Progression.LoverMode;
            Func<int> readBg = () => backgroundPresentation.CurrentScriptBackground;
            Func<uint> touchConditions = () => LovePlusRenewalVoiceConditions.Capture(
                backgroundPresentation.CurrentScriptBackground, clock,
                fashionPresentation.CaptureVisibleCoordinateAppearance((uint)lover.GirlId));
            if (session.IsReplay)
            {
                DisposeTravelSkinshipResources();
                var replayControl = new LovePlusLoverSkinshipControlOwner(lover, null, _ => { }, clock);
                session.Process.SetInteractionOwner(replayControl);
                travelSkinshipOwner = session;
                travelSkinshipRuntime = runtime;
                travelSkinshipControl = replayControl;
                travelRenewalResources = new LovePlusRenewalResourceAssets();
                replayControl.BindResources(travelRenewalResources,
                    () => backgroundPresentation?.Current?.Resource == null ? -1 :
                        unchecked((int)backgroundPresentation.Current.Resource.background_id));
                BindLegacyKissDrawPresentation(replayControl, travelRenewalResources);
                travelLegacy = new LovePlusLegacySkinshipResources(new LovePlusLegacySkinshipResourceAssets());
                travelLegacy.Bind(runtime, commands, girl => ReadLegacyCharacterType(session.Progression, girl));
                ConfigureTravelLegacySkinship(commands, session, replayControl, clock, touchConditions);
                LovePlusVisibleFashionQueries.Configure(commands, fashionPresentation.CaptureVisibleCoordinateAppearance);
                commands.Register(1090, context =>
                {
                    replayControl.OrdinaryReaction.ExitSkinshipScript();
                    return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                }, replace: true);
                commands.Register(228, context => LovePlusLegacySkinshipResources.ExecuteReadyQuery(context, session.Process, null), replace: true);
                travelDialogueCache = new LovePlusOrdinaryDialogueCache();
                scenarioPresentation.DialogueCache = travelDialogueCache;
                return;
            }
            var calendar = new LovePlusLoverCalendar(session.Story.Profile,
                session.Progression.ProfileConfessionDate, lover.GirlId);
            var host = new LovePlusLoverSkinshipHost(state, lover, readBg,
                _ => throw new InvalidOperationException("Travel interaction presenter was not bound."));
            var control = new LovePlusLoverSkinshipControlOwner(lover, null, host.SetInterruptEnabled, clock, host.ReinitializeInterrupt);
            host.ConfigureInterludeEventKind(() => control.KissEventKind);
            host.ConfigureOrdinaryContext(() =>
            {
                var spot = readBg();
                var environment = LovePlusRenewalEnvironment.ResolveWithoutReputation(spot, clock,
                    query => calendar.TryIsDay(clock, query, out var value) ? value :
                        throw new NotSupportedException("Travel interaction calendar query unavailable: " + query),
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock));
                var ability = new LovePlusPlayerAbilityState(state);
                return new LovePlusRenewalOrdinaryContext(environment.PersonEyeLevel, environment.SpecialSpot,
                    LovePlusRenewalAccidentBackground.Contains(spot), clock, ability.TotalGrade, lover.Feeling.Value, touchConditions());
            });
            host.KissCompletionHistoryRequested += () =>
                LovePlusRenewalKissCompletion.Record(state, session.Progression.PlayerActive,
                    host.CapturedKissBackground, control.KissEventKind, clock, replay: false, hasPlayerOwner: true);
            // Binding disposes the previous interaction owner before attaching the new one.
            BindLoverRenewalSkinship(runtime, host);
            session.Process.SetInteractionOwner(control);
            travelSkinshipOwner = session;
            travelSkinshipRuntime = runtime;
            travelSkinshipHost = host;
            travelSkinshipControl = control;
            ConfigureOrdinaryStarEffects(control);
            travelRenewalResources = new LovePlusRenewalResourceAssets();
            control.BindResources(travelRenewalResources,
                () => backgroundPresentation?.Current?.Resource == null ? -1 :
                    unchecked((int)backgroundPresentation.Current.Resource.background_id));
            BindLegacyKissDrawPresentation(control, travelRenewalResources);
            host.BindShortKissCommand(commands, () => control.KissEventKind,
                () => backgroundPresentation?.Current?.Resource == null ? -1 :
                    unchecked((int)backgroundPresentation.Current.Resource.background_id));
            ConfigureRenewalInterludes(commands);
            travelLegacy = new LovePlusLegacySkinshipResources(new LovePlusLegacySkinshipResourceAssets());
            travelLegacy.Bind(runtime, commands, girl => ReadLegacyCharacterType(session.Progression, girl));
            ConfigureTravelLegacySkinship(commands, session, control, clock, touchConditions);
            LovePlusVisibleFashionQueries.Configure(commands, fashionPresentation.CaptureVisibleCoordinateAppearance);
            LovePlusLoverDateUmbrellaQuery.ConfigureScheduled(commands, runtime, session.Process,
                CaptureUmbrellaQueryBackground, CaptureInteractionQueryAppearance);
            commands.Register(1090, context =>
            {
                lover.SetLegacyRelationship40(0);
                control.OrdinaryReaction.ExitSkinshipScript();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(228, context => LovePlusLegacySkinshipResources.ExecuteReadyQuery(context, session.Process, null), replace: true);
            travelDialogueCache = new LovePlusOrdinaryDialogueCache();
            scenarioPresentation.DialogueCache = travelDialogueCache;
            runtime.ExecutionStarted += OnTravelSkinshipStart;
            runtime.ScriptCallStarted += OnTravelSkinshipCall;
            runtime.ScriptCallReturned += OnTravelSkinshipReturn;
        }

        private void OnTravelSkinshipStart(ScenarioObjectIr value, int selector, System.Collections.Generic.IReadOnlyList<uint> args) =>
            RefreshTravelSkinshipInterrupt();
        private void OnTravelSkinshipCall(ScenarioOperation operation, ScenarioObjectIr target) =>
            RefreshTravelSkinshipInterrupt();
        private void OnTravelSkinshipReturn(ScenarioObjectIr returned, uint value) =>
            RefreshTravelSkinshipInterrupt();

        private void RefreshTravelSkinshipInterrupt()
        {
            if (travelSkinshipOwner == null || travelSkinshipRuntime == null || travelSkinshipOwner.IsDisposed) return;
            var token = travelSkinshipRuntime.CurrentScenarioObject?.route?.Key ?? 0;
            travelSkinshipOwner.Process.InitializeInterrupt(LovePlusOrdinaryInterruptRules.Prohibited(token),
                unchecked((sbyte)travelSkinshipRuntime.TokenCallDepth),
                LovePlusOrdinaryInterruptRules.ScriptNumber(token) == 912, travelSkinshipRuntime);
        }

        private void DisposeTravelSkinshipResources()
        {
            if (travelSkinshipRuntime != null)
            {
                travelSkinshipRuntime.ExecutionStarted -= OnTravelSkinshipStart;
                travelSkinshipRuntime.ScriptCallStarted -= OnTravelSkinshipCall;
                travelSkinshipRuntime.ScriptCallReturned -= OnTravelSkinshipReturn;
                if (ReferenceEquals(travelSkinshipRuntime.LoverSkinshipHost, travelSkinshipHost))
                    travelSkinshipRuntime.LoverSkinshipHost = null;
            }
            if (travelSkinshipOwner != null && !travelSkinshipOwner.IsDisposed)
                travelSkinshipOwner.Process.SetInteractionOwner(null);
            DisposeTravelLegacyPresentation();
            travelLegacySession?.Dispose(); travelLegacySession = null;
            travelLegacy?.Dispose(); travelLegacy = null;
            travelRenewalResources?.Dispose(); travelRenewalResources = null;
            if (scenarioPresentation != null && ReferenceEquals(scenarioPresentation.DialogueCache, travelDialogueCache))
                scenarioPresentation.DialogueCache = null;
            travelDialogueCache = null;
            travelSkinshipHost?.Dispose(); travelSkinshipHost = null;
            travelSkinshipControl?.Dispose(); travelSkinshipControl = null;
            travelSkinshipRuntime = null;
            travelSkinshipOwner = null;
        }

        private void ConfigureScheduledInteractionFashion(NativeCommandRegistry commands,
            LovePlusLoverScheduledSkinshipSession session)
        {
            //419320 context0/1/2/23 uses the same live Lover/Fashion owners.
            //Retain +44 across nested scripts, and publish only into this checkpoint.
            LovePlusCoordinateAppearance casual = null;
            var lookKind = -1; //Fashion+6c is transient and shared by nested scripts.
            LovePlusLoverDateCoordinate.PreparedOutfit dateOutfit = null;
            var swimsuit = new LovePlusLoverSwimsuit.Cache();
            commands.Register(43, context =>
            {
                var completed = ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                if (!LovePlusFashionDisplayCommands.TryReadCoordinate(context, out var kind, out var girl) ||
                    girl >= 3 || fashionPresentation.IsCoordinateLocked(girl)) return completed;
                if (!ReferenceEquals(context.Runtime.LoverScriptProcess, session.Process))
                    throw new InvalidOperationException("Scheduled coordinate requires the actual Process.");
                var lover = ScheduledLoverProgression.LoverMode;
                var clock = context.Runtime.ScriptInputClock ??
                    throw new InvalidOperationException("Scheduled coordinate requires the actual Process clock.");
                var background = LovePlusReviewedStateQueryCommands.EffectiveBackground(context.Runtime);
                if (girl == lover.GirlId && (kind == 3 || kind == 4))
                {
                    var charm = unchecked((short)new LovePlusPlayerAbilityState(context.GameState).Get(3));
                    var personality = lover.CharacterType.Value;
                    var feeling = lover.Feeling.Value;
                    var level = LovePlusGirlFeelingRules.Level(personality, feeling);
                    Func<uint, uint> random = context.GameState.NextRandom;
                    bool Owns(int item) => lover.Inventory.TryReadSecondaryOwned(item, out var owned) ? owned :
                        throw new NotSupportedException("Scheduled clothing inventory is unavailable.");
                    if (kind == 4)
                    {
                        dateOutfit = LovePlusLoverSwimsuit.Prepare(girl, clock,
                            LovePlusNativeLocationCoordinate.NormalizeBackground(background), personality, feeling, charm,
                            lover.Appearance, lover.FashionRelationship, Owns, lover.Inventory.ReadDateAccessoryOwnership,
                            random, swimsuit, context.GameState, dateOutfit?.Coordinate?.Temporary, casual,
                            dateOutfit?.Coordinate?.ChangeFlags ?? 0, dateOutfit?.Coordinate?.AccessoryToCheck ?? -1);
                        casual = dateOutfit.Casual;
                    }
                    else if (dateOutfit?.Coordinate?.Temporary?.IsValid == true)
                    {
                        var owner = lover.Appearance.Copy();
                        var outfitRelationship = lover.FashionRelationship.Copy();
                        var reuse = LovePlusLoverDateCoordinate.Reuse(girl, clock.Month, personality, level, charm,
                            owner, outfitRelationship, dateOutfit.Coordinate, Owns,
                            lover.Inventory.ReadDateAccessoryOwnership, random);
                        dateOutfit = new LovePlusLoverDateCoordinate.PreparedOutfit
                        {
                            Context = 3, Casual = casual, Owner = owner, Relationship = outfitRelationship,
                            Coordinate = reuse, Clothing = new LovePlusLoverDateClothing.Result {
                                BodyStyle = LovePlusLoverDateAccessories.GetBody(girl, reuse.Appearance.Cloth[0])?.style ?? -1 }
                        };
                    }
                    else dateOutfit = LovePlusLoverDateCoordinate.Prepare(girl, 3, clock.Month, personality,
                        feeling, level, charm, 0, LovePlusNativeLocationCoordinate.NormalizeBackground(background),
                        lover.Appearance, lover.FashionRelationship, Owns,
                        lover.Inventory.ReadDateAccessoryOwnership, random);
                    lover.ApplyPreparedDateAppearance(dateOutfit);
                    fashionPresentation.ApplyDateOutfit(girl, dateOutfit);
                    return completed;
                }
                if (girl != lover.GirlId || (kind > 2 && kind != 23 && (kind < 16 || kind > 18)))
                {
                    ComposeScriptFashion(context.Runtime, lover, kind, girl);
                    if (girl == lover.GirlId)
                        casual = fashionPresentation.CaptureLplusCasual(girl) ?? casual;
                    return completed;
                }
                var appearance = lover.Appearance.Copy();
                var relationship = lover.FashionRelationship.Copy();
                if (kind >= 16 && kind <= 18)
                {
                    var look = LovePlusLoverMeetingCoordinate.PrepareLook(girl, kind, clock,
                        background, lover.CharacterType.Value, lover.Feeling.Value,
                        appearance, relationship,
                        item => lover.Inventory.TryReadSecondaryOwned(item, out var owned) ? owned :
                            throw new NotSupportedException("Scheduled look clothing inventory is unavailable."),
                        lover.Inventory.ReadDateAccessoryOwnership, context.GameState.NextRandom,
                        fashionPresentation.CaptureEquipment(girl),
                        unchecked((short)new LovePlusPlayerAbilityState(context.GameState).Get(3)), ref lookKind,
                        casual, context.GameState.ReadU8Flag(0x0400083b) != 0);
                    lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = appearance, Relationship = relationship });
                    casual = look.Casual;
                    fashionPresentation.ApplyMeetingOutfit(girl, look);
                    return completed;
                }
                if (kind == 2 || kind == 23)
                {
                    var privateOutfit = LovePlusLoverCasualCoordinate.Prepare(girl, kind, clock,
                        lover.CharacterType.Value, lover.Feeling.Value, appearance, relationship,
                        item => lover.Inventory.TryReadSecondaryOwned(item, out var owned) ? owned :
                            throw new NotSupportedException("Scheduled clothing inventory is unavailable."),
                        lover.Inventory.ReadDateAccessoryOwnership, context.GameState.NextRandom,
                        fashionPresentation.CaptureEquipment(girl),
                        unchecked((short)new LovePlusPlayerAbilityState(context.GameState).Get(3)),
                        casual, context.GameState.ReadU8Flag(0x0400083b) != 0);
                    lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = appearance, Relationship = relationship });
                    casual = privateOutfit.Casual;
                    fashionPresentation.ApplyScheduledCasualOutfit(girl, kind, privateOutfit);
                    return completed;
                }
                var prepared = LovePlusLoverMeetingCoordinate.Prepare(girl, kind, clock,
                    background, lover.CharacterType.Value, lover.Feeling.Value,
                    appearance, relationship,
                    item => lover.Inventory.TryReadSecondaryOwned(item, out var owned) ? owned :
                        throw new NotSupportedException("Scheduled clothing inventory is unavailable."),
                    lover.Inventory.ReadDateAccessoryOwnership, context.GameState.NextRandom,
                    fashionPresentation.CaptureEquipment(girl),
                    unchecked((short)new LovePlusPlayerAbilityState(context.GameState).Get(3)),
                    context.GameState, LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock),
                    casual, context.GameState.ReadU8Flag(0x0400083b) != 0);
                lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                    { Owner = appearance, Relationship = relationship });
                casual = prepared.Casual;
                fashionPresentation.ApplyMeetingOutfit(girl, prepared);
                return completed;
            }, replace: true);
        }

    }
}
