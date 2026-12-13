using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    // Explicit component inputs; the separate UI test executes actual meeting scripts.
    public static class LovePlusCallingDateTextSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunFromCommandLine()
        {
            for (var girl = 0; girl < 3; girl++) Verify(girl);
            Debug.Log("LOVEPLUS_CALLING_DATE_TEXT_OK girls=3 actual762, Home/meeting/rebind/re-entry/retirement/stale-callback/source-isolation");
        }

        private static void Verify(int girl)
        {
            var root = new GameObject("Calling text component"); root.SetActive(false);
            var folder = Path.Combine(Path.GetTempPath(), "calling-text-" + Guid.NewGuid().ToString("N"));
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var now = new DateTime(2012, 4, 15, 12, 0, 0);
                var live = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder), localNowProvider: () => now);
                var lover = live.Progression.LoverMode;
                lover.CompleteConfession(girl, live.Progression.Relationship((uint)girl), live.Progression.Calendar.OriginalDate);
                lover.Appointments.BeginDraft(2); lover.Appointments.SelectDate(now);
                lover.Appointments.SelectSpot(101); lover.Appointments.CommitDraft(true);
                Set(host, "persistentSession", live);
                var first = Resolver(); Set(host, "dialogueTextResolver", first);
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                var scope = (LovePlusLoverDateTextScope)Invoke(host, "CreateLoverHomeTextScope");
                var bank = (LovePlusScriptTextBank)Get(host, "loverHomeScriptText");
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodTextCommands.Configure(commands, scope.SetNativeSlot, text);
                Execute(new ScenarioRuntime(live.ScenarioState, commands), Call(762, 23, 24));
                scope.SetNativeSlot(5, "explicit observed proposal"); scope.SetNativeSlot(43, string.Empty);
                scope.Dispose();
                var before = Fingerprint(live);
                for (var entry = 0; entry < 2; entry++)
                {
                    var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState,
                        live.Revision, storyMode: live.StoryMode));
                    Set(host, "callingDateSession", new LovePlusLoverCallingDateSession(copy.ScenarioState, copy.Progression, now));
                    var modeType = typeof(LovePlusDemoBootstrap).GetNestedType("DemoPlayMode", BindingFlags.NonPublic);
                    Invoke(host, "PrepareLoverHomeTextScene", Enum.Parse(modeType, "CallingDate"));
                    Require(ReferenceEquals(bank, Get(host, "loverHomeScriptText")) && !bank.IsRetired,
                        "CallingDate discarded the observed Home text owner.");
                    scope = (LovePlusLoverDateTextScope)Invoke(host, "CreateLoverHomeTextScope");
                    Set(host, "callingDateText", scope);
                    var next = Resolver(); scope.Rebind(next);
                    Require(next.Resolve(text.Resolve(0x200, 24), false).Text == text.Resolve(0x6300, 23) &&
                        next.Resolve(text.Resolve(0x200, 5), false).Text == "explicit observed proposal" &&
                        bank.TryRead(43, out var empty) && empty == string.Empty &&
                        next.Resolve(text.Resolve(0x200, 43), false).IsFullyResolved &&
                        next.Resolve(text.Resolve(0x200, 43), false).Text == text.Resolve(0x200, 43),
                        "Meeting rebind lost an observed value or confused known empty with unknown.");
                    var late = (Action<int, string>)scope.SetNativeSlot;
                    Invoke(host, "StopCallingDateSession");
                    Require(scope.IsDisposed && !bank.IsRetired && bank.TryRead(24, out _),
                        "Meeting exit retired Home observations or retained its activity binding.");
                    Reject(() => late(24, "late result"));
                    Require(!next.Resolve(text.Resolve(0x200, 24), false).IsFullyResolved,
                        "Meeting exit left a resolver binding.");
                }
                Require(before == Fingerprint(live), "Text handoff changed save state, progression or RNG.");
                Invoke(host, "ForgetLoverHomeScriptText");
                Require(bank.IsRetired && Get(host, "loverHomeScriptText") == null, "Root reset retained observations.");
                using (var fresh = (LovePlusLoverDateTextScope)Invoke(host, "CreateLoverHomeTextScope"))
                {
                    bank = (LovePlusScriptTextBank)Get(host, "loverHomeScriptText");
                    Require(!bank.TryRead(24, out _) && !bank.TryRead(5, out _) && !bank.TryRead(43, out _),
                        "Another Home inherited the preceding owner's observations.");
                    Invoke(host, "ForgetLoverHomeScriptText");
                    Require(fresh.IsDisposed, "Root reset failed to retire a borrowed consumer.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static LovePlusDialogueTextResolver Resolver() => new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
        private static string Fingerprint(LovePlusPersistentSession value) => JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(value.Progression, value.ScenarioState, value.Revision, DateTimeOffset.UnixEpoch, value.StoryMode));
        private static object Get(object host, string name) => host.GetType().GetField(name, Private).GetValue(host);
        private static void Set(object host, string name, object value) => host.GetType().GetField(name, Private).SetValue(host, value);
        private static object Invoke(object host, string name, params object[] args) => host.GetType().GetMethod(name, Private).Invoke(host, args);
        private static void Reject(Action action)
        { try { action(); } catch (ObjectDisposedException) { return; } throw new InvalidOperationException("A stale text callback was accepted."); }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
