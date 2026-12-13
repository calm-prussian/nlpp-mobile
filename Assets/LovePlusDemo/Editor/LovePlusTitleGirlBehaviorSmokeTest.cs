using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTitleGirlBehaviorSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            RunExternalCancellationFromCommandLine();
            RunPendingCancellationFromCommandLine();
            RunSelectionOrderFromCommandLine();
            LovePlusTitleVisibleFashionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_TITLE_GIRL_BEHAVIOR_OK");
        }

        public static void RunPendingCancellationFromCommandLine()
        {
            var holder = new GameObject("TitleGirl pending owner cancellation");
            holder.SetActive(false);
            var avatar = holder.AddComponent<LovePlusCharacterAvatarController>();
            var external = new LovePlusExternalModelCommandSession(holder.transform, avatar);
            var host = holder.AddComponent<LovePlusDemoBootstrap>();
            var directory = Path.GetFullPath("build/title-completion-20261116/pending-" +
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-ffff"));
            try
            {
                var input = typeof(LovePlusDemoBootstrap).GetNestedType("TitleAppearancePreparation", BindingFlags.NonPublic);
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "qa");
                var prepared = Activator.CreateInstance(input);
                input.GetField("Session").SetValue(prepared, session);
                input.GetField("State").SetValue(prepared, session.ScenarioState);
                Set(host, "persistentSession", session);
                Set(host, "scenarioFashionSession", external);
                Set(host, "pendingTitleAppearance", prepared);
                Set(host, "pendingTitleActor", external);
                Set(host, "pendingTitleActorLifetime", external.LifetimeGeneration);
                Set(host, "titleLoverAppearanceLoading", true);
                Set(external, "active", true);
                typeof(LovePlusDemoBootstrap).GetMethod("CancelPendingTitleLoverAppearance", Private).Invoke(host, null);
                Require(!external.IsActive && !Get<bool>(host, "titleLoverAppearanceLoading"),
                    "Pending Title appearance survived cancellation.");

                Set(host, "pendingTitleAppearance", prepared);
                Set(host, "pendingTitleActor", external);
                Set(host, "pendingTitleActorLifetime", external.LifetimeGeneration);
                Set(host, "titleLoverAppearanceLoading", true);
                external.Deactivate();
                Set(external, "active", true);
                typeof(LovePlusDemoBootstrap).GetMethod("CancelPendingTitleLoverAppearance", Private).Invoke(host, null);
                Require(external.IsActive, "Pending Title cancelled a replacement actor.");
                Debug.Log("LOVEPLUS_TITLE_PENDING_OK matching owner retired and replacement preserved");
            }
            finally
            {
                external.Dispose();
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        public static void RunSelectionOrderFromCommandLine()
        {
            var holder = new GameObject("TitleGirl production selection order");
            holder.SetActive(false);
            var avatar = holder.AddComponent<LovePlusCharacterAvatarController>();
            var external = new LovePlusExternalModelCommandSession(holder.transform, avatar);
            var host = holder.AddComponent<LovePlusDemoBootstrap>();
            var fashion = holder.AddComponent<LovePlusFashionPresentationController>();
            var directory = Path.GetFullPath("build/title-completion-20261116/selection-order-" +
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-ffff"));
            Directory.CreateDirectory(directory);
            try
            {
                var contentRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ??
                    Path.GetFullPath("build/LovePlusContent/v1");
                fashion.Initialize(LovePlusFashionDocument.FromJson(File.ReadAllText(
                    Path.Combine(contentRoot, "performance/unity_fashion_v1.json"))));
                Set(host, "scenarioFashionSession", external);
                Set(host, "fashionPresentation", fashion);
                var count = 0;
                foreach (var girl in new[] { 0, 1, 2 })
                foreach (var clock in new[]
                {
                    new DateTime(2026, 5, 18, 12, 0, 0),
                    new DateTime(2026, 5, 18, 22, 0, 0),
                    new DateTime(2026, 7, 28, 12, 0, 0),
                    new DateTime(2026, 10, 31, 12, 0, 0)
                })
                {
                    var live = CreateLover(directory, "actual-" + count, girl, clock);
                    var expected = CreateLover(directory, "expected-" + count, girl, clock);
                    live.ScenarioState.ReseedRandom((uint)(0x215ab + count));
                    expected.ScenarioState.ReseedRandom((uint)(0x215ab + count));
                    Set(host, "persistentSession", live);
                    var originalAppearance = Newtonsoft.Json.JsonConvert.SerializeObject(live.Progression.LoverMode.Appearance);
                    // Independent order from3c7930: state0 Fashion419320,
                    // state1 full044/113 selector. The coordinate rules have a
                    // separate534-row original ARM corpus.
                    var lover = expected.Progression.LoverMode;
                    var outfit = LovePlusTitleLoverCoordinate.Prepare((uint)girl, clock,
                        expected.StoryMode.Profile, expected.Progression.ProfileConfessionDate ?? lover.RelationshipStartedDate,
                        lover, expected.ScenarioState, 1,
                        unchecked((short)new LovePlusPlayerAbilityState(expected.ScenarioState).Get(3)),
                        new LovePlusTitleSystemState());
                    var selection = new LovePlusTitleGirlSelection(expected, girl, clock);
                    var actual = (LovePlusTitleGirlSelection)typeof(LovePlusDemoBootstrap)
                        .GetMethod("PrepareTitleGirlSelection", Private).Invoke(host, new object[] { girl, clock });
                    var cached = Get<object>(host, "preparedTitleAppearance");
                    var prepared = (LovePlusTitleLoverCoordinate.Prepared)cached.GetType()
                        .GetField("Prepared").GetValue(cached);
                    var failure = (Exception)cached.GetType().GetField("Failure").GetValue(cached);
                    Require(failure == null && prepared != null,
                        "Production Title could not prepare its declared Lover fixture: " + failure);
                    Require(actual.Token == selection.Token &&
                            live.ScenarioState.CaptureRandomState().SequenceEqual(expected.ScenarioState.CaptureRandomState()),
                        "Production Title chose its greeting before the original wardrobe random draws.");
                    Require(prepared.Branch == outfit.Branch &&
                            prepared.Outfit.Visible.Cloth.SequenceEqual(outfit.Outfit.Visible.Cloth) &&
                            prepared.Outfit.Visible.Variants.SequenceEqual(outfit.Outfit.Visible.Variants) &&
                            prepared.Outfit.Visible.Items.SequenceEqual(outfit.Outfit.Visible.Items),
                        "The cached wardrobe differs from the independently prepared original coordinate.");
                    Require(Newtonsoft.Json.JsonConvert.SerializeObject(live.Progression.LoverMode.Appearance) == originalAppearance,
                        "Selecting a pending Title prematurely committed the prepared wardrobe owner.");
                    count++;
                }
                Debug.Log("LOVEPLUS_TITLE_SELECTION_ORDER_OK:" + count + " three-girl wardrobe-before-greeting cases, exact process RNG and deferred wardrobe commit");
            }
            finally
            {
                external.Dispose();
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static LovePlusPersistentSession CreateLover(string directory, string slot, int girl, DateTime clock)
        {
            var value = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(directory, slot)),
                slot, () => clock);
            value.StartNewGame(new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう", 1, 1), clock);
            value.Progression.OpeningProfile.SetCharacter(girl);
            value.Progression.OpeningProfile.SetRoomStyle(1);
            value.StoryMode.BeginOpening();
            value.StoryMode.CompleteOpening();
            value.Progression.Relationship((uint)girl).SetCharacterType(0);
            value.Progression.FriendMode.Complete(girl);
            value.Progression.LoverMode.CompleteConfession(girl, value.Progression.Relationship((uint)girl),
                value.Progression.Calendar.OriginalDate);
            value.StoryMode.CompleteFriendMode();
            var scheduler = new LovePlusStoryModeSession(value.Progression, value.ScenarioState,
                value.StoryMode, LovePlusStoryModeDemoContent.Create());
            scheduler.InitializeLoverHome(observedTime: clock);
            return value;
        }

        public static void RunExternalCancellationFromCommandLine()
        {
            var holder = new GameObject("TitleGirl external owner cancellation");
            holder.SetActive(false);
            var avatar = holder.AddComponent<LovePlusCharacterAvatarController>();
            var external = new LovePlusExternalModelCommandSession(holder.transform, avatar);
            var title = holder.AddComponent<LovePlusTitleGirlPlayback>();
            try
            {
                Set(external, "active", true);
                var queue = Get<LovePlusMotionPlaybackQueue>(external, "motionQueue");
                queue.Request(268, new uint[] { 0, 1000, 268 }, false);
                queue.Request(530, new uint[] { 1000, 500, 530 }, true);
                Set(title, "external", external);
                BindLifetime(title, external);
                title.Cancel();
                Require(!external.IsActive && !queue.HasCurrent && !queue.HasQueued,
                    "Leaving Title retained the external TitleGirl actor and its body queue.");

                Set(external, "active", true);
                Set(title, "external", external);
                BindLifetime(title, external);
                // A scene boundary retired the Title actor and reuses the same
                // session object. A delayed Title cancellation must not retire
                // that new owner or alter its queued command.
                external.Deactivate();
                Set(external, "active", true);
                queue.Request(545, new uint[] { 545 }, false);
                queue.Request(546, new uint[] { 546 }, true);
                title.Cancel();
                Require(external.IsActive && queue.CurrentSelector == 545 && queue.QueuedSelector == 546,
                    "An old Title cancellation retired the replacement scene's external actor.");
                Debug.Log("LOVEPLUS_TITLE_GIRL_CANCELLATION_OK external queue retirement and stale owner protection");
            }
            finally
            {
                title.Cancel();
                external.Dispose();
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void BindLifetime(LovePlusTitleGirlPlayback title,
            LovePlusExternalModelCommandSession external)
        {
            var field = typeof(LovePlusTitleGirlPlayback).GetField("externalLifetime", Private);
            if (field != null) field.SetValue(title, Get<int>(external, "lifetimeGeneration"));
        }

        private static T Get<T>(object target, string name) =>
            (T)target.GetType().GetField(name, Private).GetValue(target);

        private static void Set(object target, string name, object value) =>
            target.GetType().GetField(name, Private).SetValue(target, value);

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
