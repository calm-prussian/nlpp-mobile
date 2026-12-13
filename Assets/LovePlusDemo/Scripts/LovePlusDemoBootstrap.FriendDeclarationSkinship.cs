using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverSkinshipControlOwner friendDeclarationControl;
        private LovePlusRenewalResourceAssets friendDeclarationResources;
        private static HashSet<ulong> friendDeclarationTokens;

        private void ConfigureFriendDeclarationSkinshipRuntime(NativeCommandRegistry commands)
        {
            if (activePlayMode != DemoPlayMode.ScheduledEvent || eventGalleryReplay ||
                persistentSession.Progression.LoverMode.IsActive || !persistentSession.HasScheduledEventCheckpoint) return;
            var entry = storyModeSession?.CurrentExecutingEvent;
            if (entry == null || entry.HeroineIndex < 0 || entry.HeroineIndex > 2) return;
            // The original declaration STAT family supplies the identities, including all TYPE routes.
            // Do not classify by screenshot, translated text or one particular a002 object.
            if (friendDeclarationTokens == null)
            {
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                friendDeclarationTokens = new HashSet<ulong>(new[] { "tkn", "kby", "ang" }.SelectMany(girl =>
                    database.AllPossibleResults("condition_002" + girl + "_declaration_00")).Select(row => row.Token));
            }
            if (!friendDeclarationTokens.Contains(entry.Token)) return;
            var runtime = scenarioDriver.Runtime;
            var progression = persistentSession.Progression;
            var state = runtime.GameState;
            var friend = progression.Relationship((uint)entry.HeroineIndex);
            var date = progression.Calendar.OriginalDate;
            var clock = new DateTime(date.Year, date.Month, date.Day,
                LovePlusFriendModeHomeRoomResolver.VirtualHourForSlot((LovePlusFriendModeHomeSlot)progression.Calendar.DayPart), 0, 0);
            var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                progression.ProfileConfessionDate, entry.HeroineIndex);
            int Background() => backgroundPresentation.CurrentScriptBackground;
            var host = new LovePlusLoverSkinshipHost(state, friend, Background,
                _ => throw new InvalidOperationException("Friend declaration kiss presentation is not bound."));
            // The actual Friend relationship stays active until coda END; no temporary Lover is created.
            BindLoverRenewalSkinship(runtime, host);
            var control = new LovePlusLoverSkinshipControlOwner(friend, host.SetInterruptEnabled, clock);
            friendDeclarationControl = control;
            friendDeclarationResources = new LovePlusRenewalResourceAssets();
            control.BindResources(friendDeclarationResources, () => backgroundPresentation.CurrentRawBackground);
            BindLegacyKissDrawPresentation(control, friendDeclarationResources);
            var process = new LovePlusLoverScriptProcessState(0, control, contextClockMode: 0);
            runtime.LoverScriptProcess = process;
            void Validate(NativeCommandContext context)
            {
                if (!ReferenceEquals(scenarioDriver?.Runtime, runtime) || !ReferenceEquals(loverRenewalHost, host) ||
                    !ReferenceEquals(friendDeclarationControl, control) || !ReferenceEquals(runtime.LoverScriptProcess, process))
                    throw new InvalidOperationException("Friend declaration interaction belongs to a retired scene.");
            }
            process.Configure(commands, Validate);
            host.ConfigureInterludeEventKind(() => control.KissEventKind);
            host.ConfigureOrdinaryContext(() =>
            {
                var spot = Background();
                var environment = LovePlusRenewalEnvironment.ResolveWithoutReputation(spot, clock,
                    query => calendar.TryIsDay(clock, query, out var value) ? value :
                        throw new NotSupportedException("Friend declaration calendar query unavailable: " + query),
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock));
                return new LovePlusRenewalOrdinaryContext(environment.PersonEyeLevel, environment.SpecialSpot,
                    LovePlusRenewalAccidentBackground.Contains(spot), clock,
                    new LovePlusPlayerAbilityState(state).TotalGrade, friend.Feeling,
                    LovePlusRenewalVoiceConditions.Capture(spot, clock,
                        fashionPresentation.CaptureVisibleCoordinateAppearance(friend.GirlSelector)));
            });
            host.BindShortKissCommand(commands, () => control.KissEventKind, Background);
            host.KissCompletionHistoryRequested += () => LovePlusRenewalKissCompletion.Record(state,
                playerActiveSession?.State, host.CapturedKissBackground, control.KissEventKind, clock, false);
            ConfigureRenewalInterludes(commands);
            foreach (var id in new uint[] { 1161, 1151, 1152, 1153, 1154, 1155, 1156, 1157, 1158, 1159, 1177 })
            {
                commands.TryGetHandler(id, out var handler);
                commands.Register(id, context => { Validate(context); return handler(context); }, replace: true);
            }
        }
    }
}
