using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    //Explicit lifecycle boundaries and a real suspended VM; no original event qualification claim.
    public static class LovePlusLplusLifetimeSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        private sealed class Host : LovePlusLplusHomeSession.IHost
        {
            public int Released;
            private sealed class Wait : LovePlusLplusHomeSession.IDialog
            { public bool Complete => false; public int Result => 0; }
            public LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context c) => new Wait();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context c) => new Wait();
            public LovePlusLplusHomeSession.IWait Fade(bool show) => new Wait();
            public LovePlusLplusHomeSession.IDialog ShowGuide(int id, int kind) => new Wait();
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context c) => new Wait();
            public ulong SelectObjectScript(LovePlusLplusHomeSession.Context c) => 0;
            public LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context c, LovePlusLplusHomeSession.Playback p) => new Wait();
            public void Release(LovePlusLplusHomeSession.Context c) { Released++; }
        }

        public static void RunFromCommandLine()
        {
            checks = 0;
            for (var girl = 0; girl < 3; girl++)
                foreach (var kind in new[] { ScenarioTicketKind.Dialogue, ScenarioTicketKind.Platform })
                    Verify(girl, kind);
            Debug.Log("LOVEPLUS_LPLUS_LIFETIME_OK checks=" + checks + " girls=3 cancellation/external-failure/stale-loader/stale-owner/END/text-release/no-state-write");
        }

        private static void Verify(int girl, ScenarioTicketKind kind)
        {
            var root = new GameObject("Lplus lifetime component"); root.SetActive(false);
            var folder = Path.Combine(Path.GetTempPath(), "lplus-lifetime-" + Guid.NewGuid().ToString("N"));
            var owners = new List<LovePlusLplusHomeSession>();
            try
            {
                var demo = root.AddComponent<LovePlusDemoBootstrap>();
                var live = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder));
                live.Progression.LoverMode.CompleteConfession(girl, live.Progression.Relationship((uint)girl),
                    live.Progression.Calendar.OriginalDate);
                LovePlusLplusHomeSession.InitializeFirstPortableEntry(live.ScenarioState);
                LovePlusLplusSettings.InitializePortable(live.ScenarioState);
                Set(demo, "persistentSession", live);
                Set(demo, "fashionPresentation", root.AddComponent<LovePlusFashionPresentationController>());
                Set(demo, "scenarioPresentation", root.AddComponent<UnityScenarioPresentationSink>());
                Set(demo, "dialogueTextResolver", new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()));
                var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                var expectedMenu = catalog.Resolve(0x6300, 23);
                using (var homeText = (LovePlusLoverDateTextScope)Invoke(demo, "CreateLoverHomeTextScope"))
                {
                    homeText.SetNativeSlot(5, "observed proposal");
                    homeText.SetNativeSlot(24, expectedMenu);
                    homeText.SetNativeSlot(43, string.Empty);
                }
                var bank = (LovePlusScriptTextBank)Field(demo, "loverHomeScriptText");
                var now = new DateTime(2012, 4, 16, 9, 30, 0);
                object Pending(LovePlusLplusHomeSession session)
                {
                    var type = typeof(LovePlusDemoBootstrap).GetNestedType("LplusScriptWait", BindingFlags.NonPublic);
                    return Activator.CreateInstance(type, session, now, (byte)1);
                }
                (LovePlusLplusHomeSession session, Host host) Owner()
                {
                    var host = new Host();
                    var owner = new LovePlusLplusHomeSession(girl, live.ScenarioState, host, () => now,
                        at => new LovePlusLplusTimetable(girl, at, 3, _ => 0),
                        _ => Array.Empty<ushort>(), _ => 0, _ => { }, () => (0u, (short)255));
                    owners.Add(owner); return (owner, host);
                }
                (ScenarioRuntime vm, ScenarioAsyncTicket ticket, Func<int> writes) Vm()
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var ticket = new ScenarioAsyncTicket(kind, 65000, "lplus-lifetime");
                    var writes = 0;
                    commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
                    commands.Register(65001, _ => { writes++; return ScenarioCommandResult.Completed(); });
                    var vm = new ScenarioRuntime(live.ScenarioState, commands);
                    vm.BindScriptClock(now);
                    Need(vm.Start(Object()) == ScenarioRuntimeStatus.Suspended, "Fixture VM did not suspend.");
                    return (vm, ticket, () => writes);
                }
                LovePlusLoverDateTextScope Bind(LovePlusLplusHomeSession owner, object pending, ScenarioRuntime vm)
                {
                    Set(demo, "lplusHomeSession", owner); Set(demo, "lplusPendingScript", pending);
                    Set(demo, "lplusScriptClock", now);
                    //Explicit captured B5 weather input for this isolated
                    //lifetime fixture. Natural Home capture has PlayMode proof;
                    //this fixture does not provide its calendar qualification.
                    Set(demo, "lplusProcessWeather", (uint?)2u);
                    Invoke(demo, "BindLplusScriptContext", pending, vm);
                    Need(vm.ScriptWeather == 2u, "L+ VM lost its captured B5 weather input.");
                    var text = (LovePlusLoverDateTextScope)Field(demo, "lplusScriptText");
                    var resolver = (LovePlusDialogueTextResolver)Field(demo, "dialogueTextResolver");
                    var menu = resolver.Resolve(catalog.Resolve(0x200, 24), false);
                    var empty = resolver.Resolve(catalog.Resolve(0x200, 43), false);
                    Need(text.UsesSharedNativeBank && menu.IsFullyResolved && menu.Text == expectedMenu &&
                        empty.IsFullyResolved && empty.Text == catalog.Resolve(0x200, 43),
                        "L+ dropped the observed Home menu or empty text.");
                    return text;
                }
                void VerifyReleasedText(LovePlusLoverDateTextScope text)
                {
                    var rejected = false;
                    try { text.SetNativeSlot(24, "stale L+ write"); }
                    catch (ObjectDisposedException) { rejected = true; }
                    Need(rejected && text.IsDisposed && !bank.IsRetired &&
                        bank.TryRead(5, out var proposal) && proposal == "observed proposal" &&
                        bank.TryRead(24, out var menu) && menu == expectedMenu &&
                        bank.TryRead(43, out var empty) && empty == string.Empty,
                        "L+ retirement changed Home text or accepted a stale write.");
                    var resolver = (LovePlusDialogueTextResolver)Field(demo, "dialogueTextResolver");
                    Need(!resolver.Resolve(catalog.Resolve(0x200, 24), false).IsFullyResolved,
                        "L+ retirement left its resolver binding active.");
                }
                var before = JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot());
                var old = Owner(); var pendingA = Pending(old.session); var a = Vm(); var textA = Bind(old.session, pendingA, a.vm);
                Invoke(demo, "StopLplusHome");
                Need(a.vm.Status == ScenarioRuntimeStatus.Faulted && a.vm.PendingTicket == null &&
                    a.vm.Error is OperationCanceledException, "L+ cancellation left its VM ticket resumable.");
                RejectResume(a.vm, a.ticket);
                Need(textA.IsDisposed && old.host.Released == 1 && a.writes() == 0, "Cancellation leaked bindings or executed continuation.");
                VerifyReleasedText(textA);
                old.session.Dispose(); Need(old.host.Released == 1, "Owner released twice.");

                var next = Owner(); var pendingB = Pending(next.session); var b = Vm(); var textB = Bind(next.session, pendingB, b.vm);
                var oldFailure = Field(pendingA, "Failure");
                var staleLoad = (IEnumerator)Invoke(demo, "LoadLplusScript", old.session.Current, 0ul, pendingA);
                Need(!staleLoad.MoveNext() && ReferenceEquals(oldFailure, Field(pendingA, "Failure")),
                    "Retired loader entered resource setup or overwrote its failure.");
                Invoke(demo, "CompleteLplusScript", pendingA, a.vm);
                Invoke(demo, "FailLplusScript", pendingA, new FormatException("foreign late failure"));
                Need(ReferenceEquals(Field(demo, "lplusScriptRuntime"), b.vm) && !textB.IsDisposed &&
                    b.vm.PendingTicket == b.ticket && !((LovePlusLplusHomeSession.IWait)pendingB).Complete,
                    "Old completion/failure retired the next activity.");

                expectedMenu = catalog.Resolve(0x6300, 24);
                textB.SetNativeSlot(24, expectedMenu);
                var failure = new FormatException("Expected L+ external failure");
                Invoke(demo, "FailLplusScript", pendingB, failure);
                Need(b.vm.Status == ScenarioRuntimeStatus.Faulted && b.vm.PendingTicket == null &&
                    ReferenceEquals(b.vm.Error, failure) && ReferenceEquals(Field(pendingB, "Failure"), failure),
                    "External failure did not invalidate its actual VM or preserve its exception.");
                RejectResume(b.vm, b.ticket);
                Need(textB.IsDisposed && b.writes() == 0, "Failed activity kept text or executed a late result.");
                VerifyReleasedText(textB);

                var final = Owner(); var pendingC = Pending(final.session); var c = Vm(); var textC = Bind(final.session, pendingC, c.vm);
                Need(c.vm.Resume(c.ticket) == ScenarioRuntimeStatus.Completed && c.writes() == 1, "Actual END did not complete.");
                Invoke(demo, "CompleteLplusScript", pendingC, c.vm);
                Need(c.vm.Status == ScenarioRuntimeStatus.Completed && c.vm.Error == null &&
                    ((LovePlusLplusHomeSession.IWait)pendingC).Complete && textC.IsDisposed,
                    "Normal completion became cancellation or retained its text.");
                VerifyReleasedText(textC);
                Invoke(demo, "FailLplusScript", pendingB, failure);
                Need(c.vm.Status == ScenarioRuntimeStatus.Completed && ReferenceEquals(b.vm.Error, failure), "Late failure changed a completed/new VM.");
                Need(before == JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()), "Lifetime handling changed game state or RNG.");
                Invoke(demo, "ForgetLoverHomeScriptText");
                Need(bank.IsRetired, "Changing Home kept the prior L+ text observations.");
                using (var fresh = (LovePlusLoverDateTextScope)Invoke(demo, "CreateLoverHomeTextScope"))
                {
                    var nextBank = (LovePlusScriptTextBank)Field(demo, "loverHomeScriptText");
                    Need(!nextBank.TryRead(5, out _) && !nextBank.TryRead(24, out _) && !nextBank.TryRead(43, out _),
                        "Another Home inherited the previous L+ text.");
                }
            }
            finally
            {
                foreach (var owner in owners) owner.Dispose();
                UnityEngine.Object.DestroyImmediate(root);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static ScenarioObjectIr Object()
        {
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { Call(65000), Call(65001) },
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero } } } };
        }
        private static object Field(object target, string name) => target.GetType().GetField(name,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static object Invoke(object target, string name, params object[] args)
        {
            var method = target.GetType().GetMethod(name, Private);
            if (args.Length == 0 && method.GetParameters().Length == 1 && method.GetParameters()[0].IsOptional)
                args = new object[] { Type.Missing };
            try { return method.Invoke(target, args); }
            catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static void RejectResume(ScenarioRuntime vm, ScenarioAsyncTicket ticket)
        { try { vm.Resume(ticket); } catch (InvalidOperationException) { return; } throw new InvalidOperationException("Retired VM accepted its old ticket."); }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
