using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusScheduledShortKissUiSmokeTest
    {
        private static bool homeVisit;
        private static int homeStarCount, homeVisibleStars, homeTouchStages, homeRomanticStages, homeProducedHearts;
        private static object homeInputOwner;
        private static double homeHoldingSeconds, homeReleaseSeconds;
        private static float homeGauge, homeRemaining, homeProbeGauge, homeNextLog;
        private static int homeRegion;
        private static ulong HomeVisitToken
        {
            get
            {
                var types = Enumerable.Range(0, 4).Where(value => LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, value)).ToList();
                return new[] { 0x14001f0000000000UL, 0x0b001f0000000000UL, 0x01001f0000000000UL }[girl] |
                    (ulong)(3 - types.IndexOf(characterType)) << 16;
            }
        }

        public static void RunHomeVisitConfiguredFromCommandLine()
        {
            if (!int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_QA_GIRL"), out var selectedGirl) ||
                !int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_QA_CHARACTER_TYPE"), out var selectedType))
                throw new ArgumentException("Set explicit LOVEPLUS_QA_GIRL and LOVEPLUS_QA_CHARACTER_TYPE.");
            Run(selectedGirl, selectedType, true);
        }

        private static void ResetHomeVisitInput(bool clearStatistics = true)
        {
            homeInputOwner = null; homeHoldingSeconds = homeReleaseSeconds = 0; homeRegion = 0;
            homeGauge = homeRemaining = 0;
            if (clearStatistics) homeStarCount = homeVisibleStars = homeTouchStages = homeRomanticStages = homeProducedHearts = 0;
        }

        private static void PrepareHomeVisitConditions(LovePlusPersistentSession persistent)
        {
            // Mature abilities/feeling are explicit QA inputs. The preference
            // bit is written by its actual script, not assigned by the fixture.
            persistent.Progression.LoverMode.ApplyClockFeeling(255);
            var ability = new LovePlusPlayerAbilityState(persistent.ScenarioState);
            for (var axis = 0; axis < 4; axis++) ability.Set(axis, 255);
            var name = new[] { "t030", "k030", "a030" }[girl];
            var catalog = Get<LovePlusScenarioPlayerCatalogDocument>("scriptBankCatalog");
            var loaded = LovePlusScenarioPlayerLoader.Load(Get<LovePlusContentScanResult>("scriptBankScan"), catalog,
                catalog.Search(name).First(row => row.id == "script/" + name), 20, 0);
            var sink = new LovePlusScenarioPlayerPresentationSink();
            var registry = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: loaded.Presentations);
            var vm = new ScenarioRuntime(persistent.ScenarioState, registry,
                new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts) { RejectGenericPortableCommands = true };
            var status = vm.Start(loaded.ScenarioObject);
            for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
            {
                var ticket = vm.PendingTicket;
                status = vm.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice ? ticket.EncodeChoiceIndex(1) : 0);
            }
            Require(status == ScenarioRuntimeStatus.Completed && persistent.ScenarioState.ReadBitFlag(((uint)girl + 1) << 24 | 10u) == 1,
                "Original home-visit preference script did not complete: " + vm.Error);
        }

        private static void ObserveHomeVisitStar(NativeCommandContext context)
        {
            Require(context.Arguments.SequenceEqual(new uint[] { 0, 2 }), "Original home-visit star/sound request changed.");
            var presenters = UnityEngine.Object.FindObjectsOfType<LovePlusSkinshipStarPresenter>();
            Require(presenters.Any(value => value.ActiveEffects > 0), "Actual home-visit star did not create a live presenter.");
            homeStarCount++;
        }

        private static void CaptureHomeVisitStarIfReady()
        {
            if (homeVisibleStars >= homeStarCount) return;
            if (!UnityEngine.Object.FindObjectsOfType<LovePlusSkinshipStarPresenter>()
                .Any(value => value.GetComponentsInChildren<RawImage>().Any(image => image.color.a >= .35f))) return;
            homeVisibleStars++; Capture("home-star-visible-" + homeVisibleStars);
        }

        private static void DriveHomeVisitInput(LovePlusPersistentSession persistent)
        {
            var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
            var host = Get<LovePlusLoverSkinshipHost>("loverRenewalHost");
            if (input == null || !input.Active || host == null) return;
            input.SetEditorSamples(true);
            var touch = Get<LovePlusRenewalTouchOwner>("loverRenewalTouch");
            var romantic = Get<LovePlusRenewalTutorialRomanticSession>("loverRenewalRomantic");
            var current = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
            var owner = (object)touch ?? romantic ?? (object)current;
            if (!ReferenceEquals(owner, homeInputOwner))
            {
                homeInputOwner = owner; positions.Clear(); held = false; lastKissState = -1;
                homeHoldingSeconds = homeReleaseSeconds = kissSeconds = 0; homeRegion = 0;
                homeGauge = homeProbeGauge = romantic?.Gauge ?? 0; homeRemaining = romantic?.RemainingSeconds ?? 0; homeNextLog = 60;
                if (touch != null)
                {
                    homeTouchStages++; touch.AcceptedInput += () => acceptedInputs++;
                    Capture("home-touch-" + homeTouchStages); VerifyHomeQuality(persistent, touch);
                }
                if (romantic != null)
                {
                    homeRomanticStages++; romantic.AcceptedInput += () => acceptedInputs++;
                    romantic.Finished += result =>
                    {
                        homeProducedHearts = romantic.Kisses;
                        Debug.Log("HOME_VISIT_ROMANTIC_FINISHED result=" + result + " hearts=" + romantic.Kisses + " gauge=" + romantic.Gauge);
                    };
                    Capture("home-romantic-" + homeRomanticStages); VerifyHomeQuality(persistent, romantic);
                }
                input.FeedEditorSample(false, false, lastPoint); return;
            }
            if (current != null) { DriveKiss(input, current); return; }
            var press = false; byte region = 1;
            var busy = (bool)typeof(LovePlusDemoBootstrap).GetProperty("LoverRenewalVoiceBusy", Private).GetValue(demo);
            if (Get<string>("loverRenewalInputOwner") == null)
                press = host.InterruptEnabled && host.PersonEyes < 4 && !held;
            else if (touch != null)
            {
                region = new byte[] { 1, 2, 3, 6, 9 }[touch.Snapshot.Attempts % 5];
                press = touch.AcceptsInput && host.PersonEyes == 0 && !held && !busy;
            }
            else if (romantic != null)
            {
                // Use actual processed time; real voice loading pauses this owner.
                var seconds = homeRemaining - romantic.RemainingSeconds;
                if (held && seconds > 0)
                {
                    homeHoldingSeconds += seconds;
                    // Observe the displayed gauge for a whole second before
                    // rejecting a region; a few frames waste the native0.8s
                    // region debounce. Release before overusing a good region.
                    if (homeHoldingSeconds >= 4 || romantic.Gauge < homeGauge ||
                        homeHoldingSeconds >= 1 && romantic.Gauge - homeProbeGauge < homeHoldingSeconds * 2)
                    { homeRegion++; homeReleaseSeconds = .9; homeHoldingSeconds = 0; }
                }
                if (seconds > 0) { homeGauge = romantic.Gauge; homeRemaining = romantic.RemainingSeconds; }
                region = new byte[] { 1, 2, 12, 9, 3, 6 }[homeRegion % 6];
                if (homeReleaseSeconds > 0) homeReleaseSeconds -= seconds; else press = romantic.Kisses == 0;
                if (press && !held) { homeProbeGauge = romantic.Gauge; homeHoldingSeconds = 0; }
                if (romantic.RemainingSeconds <= homeNextLog)
                {
                    Debug.Log("HOME_VISIT_ROMANTIC remaining=" + romantic.RemainingSeconds + " gauge=" + romantic.Gauge +
                        " region=" + region + " resolved=" + input.Region + " held=" + held + " delta=" + input.Delta);
                    homeNextLog -= 5;
                }
            }
            var point = lastPoint;
            if (press && !TryFindHomeVisitPoint(input, region, romantic != null && held, out point))
            { if (romantic != null) homeRegion++; press = false; }
            input.FeedEditorSample(press, !press && held, point); held = press; lastPoint = point;
        }

        private static bool TryFindHomeVisitPoint(UnityRenewalSkinshipInput input, byte region, bool moving, out Vector2 result)
        {
            var rect = Get<Camera>("worldCamera").pixelRect;
            bool Usable(Vector2 point)
            {
                var delta = point - lastPoint;
                var movement = new Vector2(delta.x * 240 / rect.width, delta.y * 320 / rect.height).sqrMagnitude;
                return (!moving || movement > 9) && input.ResolveEditorRegion(point) == region;
            }
            if (!positions.TryGetValue(region, out var cached)) positions[region] = cached = new List<Vector2>();
            foreach (var point in cached) if (Usable(point)) { result = point; return true; }
            for (var y = rect.yMin + 4; y < rect.yMax; y += 8)
            for (var x = rect.xMin + 4; x < rect.xMax; x += 8)
            {
                var point = new Vector2(x, y); if (!Usable(point)) continue;
                if (cached.Count == 32) cached.RemoveAt(0); cached.Add(point); result = point; return true;
            }
            result = lastPoint; return false;
        }

        private static void VerifyHomeQuality(LovePlusPersistentSession persistent, object owner)
        {
            var settings = Get<LovePlusGameSettingsState>("gameSettings");
            var channels = (settings.UseHighDefinitionBackgrounds, settings.UseHighDefinitionCg);
            var state = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()); var progress = JsonConvert.SerializeObject(owner);
            var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation").Current;
            try
            {
                foreach (var enabled in new[] { false, true })
                {
                    settings.UseHighDefinitionBackgrounds = settings.UseHighDefinitionCg = enabled;
                    Call("ApplyGameSettings");
                    Require(JsonConvert.SerializeObject(owner) == progress && JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) == state,
                        "Home-visit quality switch advanced the live interaction or RNG."); qualitySwitches++;
                    Require(ReferenceEquals(owner, owner is LovePlusRenewalTouchOwner ? (object)Get<LovePlusRenewalTouchOwner>("loverRenewalTouch") :
                        Get<LovePlusRenewalTutorialRomanticSession>("loverRenewalRomantic")) &&
                        ReferenceEquals(background, Get<LovePlusBackgroundPresentationController>("backgroundPresentation").Current), "Quality switch replaced the live owner or background.");
                }
            }
            finally
            {
                settings.UseHighDefinitionBackgrounds = channels.Item1; settings.UseHighDefinitionCg = channels.Item2;
                Call("ApplyGameSettings");
            }
        }

        private static void VerifyHomeVisit(LovePlusPersistentSession persistent)
        {
            Require(cancelled && homeStarCount == 2 && homeVisibleStars == 2 && homeTouchStages == 2 && homeRomanticStages == 2 && qualitySwitches == 12,
                "Home-visit cancel/retry, native stars, three-stage or HD coverage was incomplete.");
            Require(kiss != null && kiss.Completed && !kiss.IsShort && LovePlusRenewalUiInputDriver.HasSuccessfulKiss(kiss) && kiss.AttemptCount >= homeProducedHearts &&
                homeProducedHearts > 0 && started && kindSet && heardVoice && acceptedInputs > 5 && pointerWaits > 0,
                "Live home-visit input, earned hearts, real kiss or voice did not complete.");
            Require(LovePlusRenewalKissStatistics.TryReadTotal(persistent.ScenarioState, out var total) && total == kiss.AttemptCount && total > 0,
                "Home-visit actual kiss attempts were not published exactly once.");
            Require(new LovePlusLoverDateArchiveHistory(persistent.ScenarioState).CountRecent(1, Clock, 10) == 1,
                "Home-visit kiss archive was missing or duplicated.");
            Require(persistent.Progression.PlayerActive.DailyFlags == (beforeDailyFlags | 1u) &&
                persistent.Progression.PlayerActive.DailyBonus == Math.Min(20, beforeDailyBonus + 5), "Home-visit Active reward was not published once.");
            var state = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
            var progression = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression);
            Require(persistent.TryLoad() && state == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) &&
                progression == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression) &&
                !persistent.HasScheduledEventCheckpoint && persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                "Completed home-visit state changed on formal readback.");
            Call("RecreateStoryModeSession");
            Require(!Get<LovePlusStoryModeSession>("storyModeSession").TryBeginDueLoverAction(Clock,
                (s, d, slot, time) => throw new InvalidOperationException("Completed home-visit action rerolled."), out _, out _), "Home visit repeated.");
        }
    }
}
