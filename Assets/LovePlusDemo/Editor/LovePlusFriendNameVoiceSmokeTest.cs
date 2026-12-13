using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFriendNameVoiceSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        public static void RunFromCommandLine()
        {
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-friend-name-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var root = new GameObject("Actual Friend name host"); root.SetActive(false);
            var clip = AudioClip.Create("Controlled name output", 16000, 1, 16000, false);
            try
            {
                var profile = new LovePlusPlayerProfile("相川", "亘", "あいかわ", "わたる", "亘", 4, 14,
                    LovePlusBloodType.A, "東京都", 0xb77, 1000);
                var live = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
                live.StartNewGame(profile, new DateTime(2026, 4, 1));
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var sink = root.AddComponent<UnityScenarioPresentationSink>();
                sink.Initialize(root.AddComponent<AudioSource>(), null, null, null, null); sink.VoiceResolver = _ => clip;
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var commands = LovePlusNativeCommands.CreateDefault(sink);
                driver.Initialize(live.ScenarioState, commands);
                using var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()),
                    LovePlusFriendMailTextCatalog.LoadFromResources());
                void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(host, value);
                Set("persistentSession", live); Set("scenarioPresentation", sink); Set("scenarioDriver", driver);
                Set("sceneScriptText", scope); Set("sceneScriptTextState", live.ScenarioState);
                var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                mode.SetValue(host, Enum.Parse(mode.FieldType, "ScheduledEvent"));
                typeof(LovePlusDemoBootstrap).GetMethod("ConfigureSceneScriptTextCommands", Private).Invoke(host, new object[] { commands, false });
                Need(!live.Progression.LoverMode.IsActive && driver.Runtime.CallingNameVoice != null && sink.SpecialVoiceResolver != null,
                    "Actual Friend host did not bind its independent Process name reader.");
                var requested = new List<uint>(); sink.VoiceRequested += requested.Add;
                var rng = live.ScenarioState.CaptureRandomState();
                Need(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(104, 1), LoverDateScriptSmokeTest.Call(8, 0xffff0000),
                    LoverDateScriptSmokeTest.Call(104, 0, 0), LoverDateScriptSmokeTest.Call(8, 0xffff0001))) == ScenarioRuntimeStatus.Completed,
                    "Real Friend native104/8 binding failed: " + driver.Runtime.Error);
                var expected = new[] { LovePlusNativeNameVoice.Lookup(1000, 0), LovePlusNativeNameVoice.Lookup(1000, 1) }
                    .Where(id => id.HasValue).Select(id => id.Value);
                Need(requested.SequenceEqual(expected) && driver.Runtime.CallingNameVoice.ProcessKind == 1 &&
                    LovePlusLoverPlayerNameSession.TryReadCurrent(live.ScenarioState, out var kind, out _) && kind == 0,
                    "Friend voices used saved current kind instead of the actual Process+278.");
                Need(rng.SequenceEqual(live.ScenarioState.CaptureRandomState()), "Friend name reading consumed RNG.");
                var retired = sink.SpecialVoiceResolver;
                typeof(LovePlusDemoBootstrap).GetMethod("RetireSceneScriptTextCommands", Private).Invoke(host, null);
                Need(sink.SpecialVoiceResolver == null && driver.Runtime.CallingNameVoice == null, "Friend retirement retained its name reader.");
                try { retired(0xffff0000); throw new Exception("Retired Friend resolver accepted a name."); }
                catch (InvalidOperationException) { }
                Debug.Log("LOVEPLUS_FRIEND_NAME_HOST_OK real Bootstrap/native104/native8/forced-kind/retirement");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(clip); Directory.Delete(directory, true); }
        }
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
