using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusBackgroundOwnerSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            var root = new GameObject("Background selected-save owner regression");
            root.SetActive(false);
            var saveRoot = Path.Combine(Path.GetTempPath(), "loveplus-background-owner-" + Guid.NewGuid().ToString("N"));
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var cameraObject = new GameObject("Background owner camera", typeof(Camera));
                cameraObject.transform.SetParent(root.transform);
                var controller = root.AddComponent<LovePlusBackgroundPresentationController>();
                var repository = Directory.GetParent(Application.dataPath).FullName;
                var document = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(
                    repository, "resource", "animations", "runtime", "unity_backgrounds_v1.json")));
                controller.Initialize(cameraObject.GetComponent<Camera>(), document);
                Set(host, "backgroundPresentation", controller);
                var store = new LovePlusJsonSaveStore(saveRoot);
                var preview = new LovePlusPersistentSession(store, "save01", () => new DateTime(2026, 3, 2));
                Set(host, "activeOpeningProfile", preview.Progression.OpeningProfile);
                controller.ConfigureRoomStyle(preview.Progression.OpeningProfile.RoomStyle);

                foreach (var style in new[] { 0, 2, 1 })
                {
                    var selected = new LovePlusPersistentSession(store, "save02", () => new DateTime(2026, 3, 2));
                    selected.Progression.OpeningProfile.SetRoomStyle(checked((uint)style));
                    selected.Save();
                    var loaded = new LovePlusPersistentSession(store, "save02");
                    Require(loaded.TryLoad(), "the selected profile must come from the real save codec");
                    Set(host, "persistentSession", loaded);
                    // Room UI / title preview may still hold a previous owner. Results
                    // must bind the loaded progression, rather than retaining it.
                    Invoke(host, "ConfigureNormalActionResultBackground", "original-03");
                    Require(controller.Current.Resource.background_id == 11016 + style * 16,
                        "Normal result selector 489 must bind the selected save's room style");
                }
                // The same host boundary is used before a scheduled scene starts.
                // Bind a different owner on each reuse, including an unselected new game.
                foreach (var style in new[] { 2, 0, 1 })
                {
                    var profile = new LovePlusOpeningProfileState();
                    profile.SetRoomStyle(checked((uint)style));
                    Invoke(host, "ConfigureScenarioBackgroundOwner", profile, true);
                    controller.SetBackground(489, 0);
                    Require(controller.Current.Resource.background_id == 11016 + style * 16,
                        "Scheduled scene must replace the controller's previous room owner");
                    controller.SetBackground(489, 0x40);
                    Require(controller.Current.Resource.background_id == 11018 + style * 16,
                        "Explicit script nighttime override must retain precedence");
                }
                // Original 4b2964 -> 54b81c -> 70d3f0 and 3626e8 -> 70e14c:
                // slots 0/1/2 are daytime; slot 3 is summer evening, otherwise night.
                foreach (var month in new[] { 3, 6, 9, 12 })
                {
                    var session = new LovePlusPersistentSession(store, "clock", () => new DateTime(2026, month, 2));
                    session.Progression.OpeningProfile.SetRoomStyle(2);
                    Set(host, "persistentSession", session);
                    var season = (month / 3 - 1) % 4;
                    for (var slot = 0; slot < 4; slot++)
                    {
                        var time = slot < 3 ? 0 : season == 1 ? 1 : 2;
                        var expectedMask = (1u << season) | (0x10u << time);
                        Invoke(host, "ConfigureNormalActionResultBackground", "original-03");
                        Require(controller.Current.ContextMask == expectedMask &&
                            controller.Current.Resource.background_id == 11048 + season * 4 + time,
                            $"Normal result context must follow native seasonal time: month={month}, slot={slot}");
                        Invoke(host, "ConfigureScenarioBackgroundOwner", session.Progression.OpeningProfile, true);
                        controller.SetBackground(489, 0);
                        Require(controller.Current.ContextMask == expectedMask,
                            "Scheduled script background must use the same current-slot clock");
                        Invoke(host, "ConfigureScenarioBackgroundOwner", session.Progression.OpeningProfile, false);
                        controller.SetBackground(489, 0);
                        Require(controller.Current.ContextMask == (0x10u | (1u << season)),
                            "Opening/replay context must remain daytime");
                        if (slot < 3) session.Progression.Calendar.AdvanceDayPart();
                    }
                }
                VerifyGirlRoomPersonality(host, controller);
                VerifySettledPlaybackClock(host, controller, store);
                VerifyDeferredDreamClock(host, controller, store);
                VerifyLoverInterruptClock(host, controller, store);
                Invoke(host, "ConfigureScenarioBackgroundOwner", new LovePlusOpeningProfileState(), false);
                var unknownRejected = false;
                try { controller.SetBackground(489, 0); }
                catch (InvalidOperationException) { unknownRejected = true; }
                Require(unknownRejected, "Unknown room profile must not inherit another save's room");
                Debug.Log("LOVEPLUS_BACKGROUND_OWNER_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        private static void VerifyGirlRoomPersonality(LovePlusDemoBootstrap host,
            LovePlusBackgroundPresentationController controller)
        {
            // Original 7bd478 room variants, including the unused type sentinel.
            var expected = new[,] { { 2, 0, 1, 0 }, { 2, 1, 0, 0 }, { 2, 1, 0, 0 } };
            for (var girl = 0; girl < 3; girl++)
            for (var type = 0; type < 4; type++)
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 1);
                snapshot.progression.lover_mode.shared.character_type = type;
                if (snapshot.progression.lover_mode.shared.native_personality != null)
                    snapshot.progression.lover_mode.shared.native_personality.kind = type;
                var staged = LovePlusSaveCodec.Restore(snapshot).Progression;
                // The staged Lover personality intentionally differs from the
                // persistent Friend owner; no live record is modified here.
                Invoke(host, "ConfigureScenarioBackgroundPersonality", staged);
                for (var viewedGirl = 0; viewedGirl < 3; viewedGirl++)
                {
                    controller.SetBackground((uint)(483 + viewedGirl), 0);
                    var viewedType = viewedGirl == girl ? type : staged.Relationship((uint)viewedGirl).CharacterType;
                    Require(controller.Current.Resource.background_id == 11094 + viewedGirl * 3 + expected[viewedGirl, viewedType],
                        "Girl room must follow the selected transaction personality, including other girls' independent records.");
                }
                Invoke(host, "ConfigureScenarioBackgroundPersonality", new LovePlusProgressionState());
                controller.SetBackground((uint)(483 + girl), 0);
                var friendType = new LovePlusProgressionState().Relationship((uint)girl).CharacterType;
                Require(controller.Current.Resource.background_id == 11094 + girl * 3 + expected[girl, friendType],
                    "Leaving a Lover transaction must not retain its room variant in another save.");
            }
        }

        private static void VerifySettledPlaybackClock(LovePlusDemoBootstrap host,
            LovePlusBackgroundPresentationController controller, LovePlusJsonSaveStore store)
        {
            var saved = new LovePlusPersistentSession(store, "settled", () => new DateTime(2026, 3, 2));
            saved.Progression.OpeningProfile.SetRoomStyle(1);
            var runtime = new LovePlusStoryModeSession(saved.Progression, saved.ScenarioState, saved.StoryMode,
                LovePlusStoryModeDemoContent.Create(), null);
            runtime.BeginOpening();
            var schedule = runtime.CompleteOpeningAndBuildSchedule(1);
            for (var slot = 0; slot < 4; slot++)
                runtime.CommitCandidate(slot, schedule.Slots[slot].Candidates.Select((candidate, index) => new { candidate, index })
                    .First(value => !value.candidate.EventState.IsEvent).index);
            runtime.ConfirmSchedule();
            for (var slot = 0; slot < 3; slot++)
            {
                var execution = runtime.ExecuteNextSlot();
                Require(!execution.IsStoryEvent && !execution.IsSilentSpecial,
                    "Clock regression must execute ordinary actions through the real session");
                Set(host, "persistentSession", saved);
                Invoke(host, "ConfigureNormalActionResultBackground", "original-03");
                var before = controller.Current.Resource.background_id;
                Require(controller.Current.ContextMask == 0x11, "Slots 0..2 start during daytime");
                runtime.SettleNormalResult();
                Require(saved.Progression.Calendar.DayPart == slot + 1,
                    "Real result settlement advances the calendar before playback finishes");
                saved.Save();
                var resumed = new LovePlusPersistentSession(store, "settled");
                Require(resumed.TryLoad(), "Settled playback must restore from the real codec");
                Set(host, "persistentSession", resumed);
                Invoke(host, "ConfigureNormalActionResultBackground", "original-03");
                Require(controller.Current.ContextMask == 0x11 &&
                    controller.Current.Resource.background_id == before,
                    "Cold-restored result playback must retain its pre-settlement background clock");
                runtime.AcknowledgeNormalResult();
            }
        }

        private static void VerifyDeferredDreamClock(LovePlusDemoBootstrap host,
            LovePlusBackgroundPresentationController controller, LovePlusJsonSaveStore store)
        {
            // Explicit component boundary fixture: original dream token and the
            // same deferred-day marker produced by SleepAndBuildNextDay. This is
            // a presentation regression, not a claim of natural dream eligibility.
            var saved = new LovePlusPersistentSession(store, "dream-clock", () => new DateTime(2026, 6, 2));
            saved.Progression.OpeningProfile.SetRoomStyle(1);
            for (var slot = 0; slot < 3; slot++) saved.Progression.Calendar.AdvanceDayPart();
            saved.StoryMode.BeginOpening();
            saved.StoryMode.CompleteOpening();
            var dream = LovePlusDreamGalleryCatalog.LoadResource().RequireEntry("dream:0:0");
            LovePlusNaturalDreamTransaction.DeferDayAdvance(saved.ScenarioState, saved.Progression.Calendar.Day);
            saved.StoryMode.BeginDayBoundaryEvent(new LovePlusEventState(2, 3, dream.Token, dream.Girl));
            saved.Save();
            var restored = new LovePlusPersistentSession(store, "dream-clock");
            Require(restored.TryLoad() && restored.StoryMode.CurrentDaySchedule == null &&
                restored.Progression.Calendar.DayPart == 3, "Dream boundary preserves the sleep day and has no schedule");
            Set(host, "persistentSession", restored);
            Invoke(host, "ConfigureScenarioBackgroundOwner", restored.Progression.OpeningProfile, true);
            controller.SetBackground(489, 0);
            Require(controller.Current.ContextMask == 0x42 && controller.Current.Resource.background_id == 11038,
                "Deferred summer dream uses completed-slot 21:00 night, not slot-3 18:00 evening");
        }

        private static void VerifyLoverInterruptClock(LovePlusDemoBootstrap host,
            LovePlusBackgroundPresentationController controller, LovePlusJsonSaveStore store)
        {
            var modeField = host.GetType().GetField("activePlayMode", Private);
            var previousMode = modeField.GetValue(host);
            modeField.SetValue(host, Enum.Parse(modeField.FieldType, "ScheduledEvent"));
            try
            {
                foreach (var month in new[] { 3, 6, 9, 12 })
                foreach (var hour in new[] { 2, 6, 12, 16, 17, 18, 19, 23 })
                {
                    // The Friend calendar deliberately differs from the RTC
                    // event date. Reload preserves the selected script clock.
                    var saved = new LovePlusPersistentSession(store, "lover-clock", () => new DateTime(2026, 3, 2));
                    saved.Progression.OpeningProfile.SetRoomStyle(2);
                    saved.StoryMode.BeginOpening(); saved.StoryMode.CompleteOpening();
                    saved.Progression.FriendMode.Complete(0);
                    saved.Progression.LoverMode.CompleteConfession(0, saved.Progression.Relationship(0), saved.Progression.Calendar.OriginalDate);
                    saved.StoryMode.CompleteFriendMode();
                    var runtime = new LovePlusStoryModeSession(saved.Progression, saved.ScenarioState,
                        saved.StoryMode, LovePlusStoryModeDemoContent.Create());
                    var selected = new DateTime(2026, month, 2, hour, 0, 0);
                    runtime.InitializeLoverHome(observedTime: selected);
                    Require(runtime.TryBeginMandatoryLoverTutorial(selected) != null, "Fresh relationship selects its mandatory tutorial.");
                    saved.Save();
                    var restored = new LovePlusPersistentSession(store, "lover-clock");
                    Require(restored.TryLoad(), "Lover interrupt clock must restore from the real codec.");
                    Set(host, "persistentSession", restored);
                    Set(host, "storyModeSession", new LovePlusStoryModeSession(restored.Progression,
                        restored.ScenarioState, restored.StoryMode, LovePlusStoryModeDemoContent.Create()));
                    // StartScheduledStoryEvent captures the Home clock before the
                    // background owner is admitted. This fixture enters after that step.
                    Set(host, "scheduledHomeScriptClock", selected);
                    Invoke(host, "ConfigureScenarioBackgroundOwner", restored.Progression.OpeningProfile, true);
                    controller.SetBackground(489, 0);
                    var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(month);
                    var time = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(season, hour);
                    Require(controller.Current.ContextMask == ((1u << season) | (0x10u << time)) &&
                        controller.Current.Resource.background_id == 11048 + season * 4 + time,
                        $"Lover interrupt must retain its selected RTC background: {selected:O}");
                }
            }
            finally
            {
                Set(host, "scheduledHomeScriptClock", null);
                modeField.SetValue(host, previousMode);
            }
        }

        private static void Set(object target, string name, object value) =>
            target.GetType().GetField(name, Private).SetValue(target, value);
        private static void Invoke(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, Private).Invoke(target, args);
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
