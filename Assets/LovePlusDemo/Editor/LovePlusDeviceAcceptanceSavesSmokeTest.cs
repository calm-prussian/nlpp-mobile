using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine.UI;
using UnityEditor;
using UnityEngine;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDeviceAcceptanceSavesSmokeTest
    {
        public static void ExportPhotographyFixturesFromCommandLine()
        {
            var output = Path.GetFullPath(Path.Combine("build", "lvr11-photography-fixtures"));
            var time = DateTime.ParseExact(Environment.GetEnvironmentVariable("LOVEPLUS_PHOTOGRAPHY_QA_APPOINTMENT"),
                "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
            var clock = time.AddMinutes(-10);
            for (var girl = 0; girl < 3; girl++)
            {
                var directory = Path.Combine(output, time.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture), $"girl-{girl}");
                if (Directory.Exists(directory)) throw new IOException("Photography fixture output already exists: " + directory);
                var store = new LovePlusJsonSaveStore(directory);
                var player = new LovePlusPersistentSession(store);
                player.StartNewGame();
                player.Progression.OpeningProfile.SetRoomStyle(1);
                player.StoryMode.BeginOpening();
                player.StoryMode.CompleteOpening();
                player.Progression.FriendMode.Complete(girl);
                var lover = player.Progression.LoverMode;
                lover.CompleteConfession(girl, player.Progression.Relationship((uint)girl), player.Progression.Calendar.OriginalDate);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(player.ScenarioState);
                LovePlusRenewalRomanticStatistics.InitializeNewRelationship(player.ScenarioState, girl);
                player.StoryMode.CompleteFriendMode();
                player.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(player.ScenarioState);
                new LovePlusStoryModeSession(player.Progression, player.ScenarioState, player.StoryMode,
                    LovePlusStoryModeDemoContent.Create()).InitializeLoverHome(observedTime: clock);
                lover.ApplyClockFeeling(255);
                var abilities = new LovePlusPlayerAbilityState(player.ScenarioState);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
                lover.Appointments.BeginDraft(0);
                lover.Appointments.SelectDate(time);
                lover.Appointments.SelectSpot(201);
                lover.Appointments.CommitDraft(false);
                var document = LovePlusSaveCodec.Capture(player.Progression, player.ScenarioState, 1,
                    DateTimeOffset.UtcNow, player.StoryMode);
                document.progression.profile_confession_date = clock.Date.AddDays(-7).ToString("O", CultureInfo.InvariantCulture);
                store.Save(player.SlotName, document);
                Require(player.TryLoad() && player.Progression.LoverMode.GirlId == girl &&
                    player.Progression.LoverMode.Appointments.Record(0).Date == time &&
                    new LovePlusCameraWork(player.ScenarioState).ReadOriginalField(0x34) == 0,
                    "The photography fixture must reload with its exact appointment and zero photographs.");
            }
            Debug.Log("LOVEPLUS_PHOTOGRAPHY_FIXTURES_OK " + output);
        }

        public static void RunFromCommandLine()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-acceptance-" + Guid.NewGuid().ToString("N"));
            try
            {
                var original = Path.Combine(root, "LovePlusSaves");
                Require(LovePlusDeviceAcceptanceSaves.ResolveRoot(root, false, true) == original &&
                    !Directory.Exists(root), "Release ignores the acceptance request without any I/O");
                Require(LovePlusDeviceAcceptanceSaves.ResolveRoot(root, true, false) == original &&
                    !Directory.Exists(root), "normal development launch retains the original root");
                Directory.CreateDirectory(original);
                File.WriteAllText(Path.Combine(original, "save01.json"), "original-save");
                File.WriteAllText(Path.Combine(original, "save01.bak"), "original-backup");
                File.WriteAllText(Path.Combine(original, "unrelated.txt"), "not-a-save");
                var first = LovePlusDeviceAcceptanceSaves.ResolveRoot(root, true, true);
                var second = LovePlusDeviceAcceptanceSaves.ResolveRoot(root, true, true);
                Require(first != second && first != original && Directory.GetFiles(first).Length == 2,
                    "every acceptance launch gets an independent save-only copy");
                Require(File.ReadAllText(Path.Combine(first, "save01.bak")) == "original-backup",
                    "backup bytes preserved");
                File.WriteAllText(Path.Combine(first, "save01.json"), "test-progress");
                Require(File.ReadAllText(Path.Combine(original, "save01.json")) == "original-save" &&
                    File.ReadAllText(Path.Combine(second, "save01.json")) == "original-save",
                    "test progress cannot overwrite original or another run");
                var stable = LovePlusDeviceAcceptanceSaves.ResolveRecoveryRoot(root, true, true, "kill-choice_02");
                Require(stable == Path.Combine(root, "FriendModeDebug", "RecoveryAcceptance", "kill-choice_02", "saves"),
                    "stable recovery root has a fixed isolated layout");
                File.WriteAllText(Path.Combine(stable, "save01.json"), "interrupted-progress");
                Require(LovePlusDeviceAcceptanceSaves.ResolveRecoveryRoot(root, true, true, "kill-choice_02") == stable &&
                    File.ReadAllText(Path.Combine(stable, "save01.json")) == "interrupted-progress",
                    "cold process relaunch retains the same independent checkpoint");
                Require(File.ReadAllText(Path.Combine(original, "save01.json")) == "original-save",
                    "stable recovery cannot overwrite the player's saves");
                foreach (var unsafeId in new[] { "..", "../LovePlusSaves", "/tmp/outside", "a/b", "a\\b", "汉字", new string('a', 65) })
                {
                    var rejected = false;
                    try { LovePlusDeviceAcceptanceSaves.ResolveRecoveryRoot(root, true, true, unsafeId); }
                    catch (ArgumentException) { rejected = true; }
                    Require(rejected, "path-like and unbounded case IDs are rejected: " + unsafeId);
                }
                Require(LovePlusDeviceAcceptanceSaves.ResolveRecoveryRoot(root, false, true, "../invalid") == original &&
                    LovePlusDeviceAcceptanceSaves.ResolveRecoveryRoot(root, true, false, "../invalid") == original,
                    "release and ordinary launches ignore recovery commands and case IDs");
                VerifyRealButtonDispatch();
                VerifyActiveScriptSnapshot(root);
                Debug.Log("LOVEPLUS_DEVICE_ACCEPTANCE_SAVES_OK");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void VerifyRealButtonDispatch()
        {
            var target = new GameObject("Recovery Choice Probe", typeof(RectTransform), typeof(Button));
            try
            {
                var button = target.GetComponent<Button>();
                var invoked = 0;
                button.onClick.AddListener(() => invoked++);
                var invoke = typeof(LovePlusDemoBootstrap).GetMethod("InvokeRecoveryAcceptanceButton",
                    BindingFlags.NonPublic | BindingFlags.Static);
                Require(invoke != null, "the mailbox dispatch seam exists");
                invoke.Invoke(null, new object[] { button });
                Require(invoked == 1, "recovery input invokes the actual registered UI callback");
                button.interactable = false;
                var rejected = false;
                try { invoke.Invoke(null, new object[] { button }); }
                catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException)
                { rejected = true; }
                Require(rejected && invoked == 1, "disabled UI cannot be bypassed by the mailbox");
                button.interactable = true;
                target.SetActive(false);
                rejected = false;
                try { invoke.Invoke(null, new object[] { button }); }
                catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException)
                { rejected = true; }
                Require(rejected && invoked == 1, "hidden UI cannot be bypassed by the mailbox");
            }
            finally { UnityEngine.Object.DestroyImmediate(target); }
        }

        private static void VerifyActiveScriptSnapshot(string root)
        {
            var target = new GameObject("Recovery snapshot host");
            target.SetActive(false);
            try
            {
                var host = target.AddComponent<LovePlusDemoBootstrap>();
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(root));
                session.BeginEvent("active-script-observation");
                session.ScenarioState.WriteGlobal(43, 17);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(LovePlusDemoBootstrap);
                type.GetField("persistentSession", flags).SetValue(host, session);
                type.GetField("recoveryAcceptanceRoot", flags).SetValue(host, root);
                var commandType = type.GetNestedType("RecoveryAcceptanceCommand", BindingFlags.NonPublic);
                var command = Activator.CreateInstance(commandType);
                commandType.GetField("id").SetValue(command, "active-snapshot");
                commandType.GetField("action").SetValue(command, "snapshot");
                type.GetMethod("ExecuteRecoveryAcceptanceCommand", flags).Invoke(host, new[] { command });
                var captured = JObject.Parse(File.ReadAllText(Path.Combine(root, "snapshot.json")));
                Require((string)captured["schema"] == "loveplus-active-script-diagnostic-v1" &&
                    !(bool)captured["loadable_save"] &&
                    session.Progression.ActiveEventId == "active-script-observation" &&
                    session.ScenarioState.ReadGlobal(43) == 17 && !session.CanSave,
                    "mid-script diagnostics preserve the active VM and cannot become a legal save");
                session.AbortEvent();
                commandType.GetField("id").SetValue(command, "boundary-snapshot");
                type.GetMethod("ExecuteRecoveryAcceptanceCommand", flags).Invoke(host, new[] { command });
                LovePlusSaveCodec.Deserialize(File.ReadAllText(Path.Combine(root, "snapshot.json")));
                Require(session.Revision == 0, "diagnostic snapshot does not increment save revision");
            }
            finally { UnityEngine.Object.DestroyImmediate(target); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
