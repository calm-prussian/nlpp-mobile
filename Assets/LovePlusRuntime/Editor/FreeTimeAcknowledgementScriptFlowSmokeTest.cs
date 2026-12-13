using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original a/k/t901 polling loop with real526/native1/527,
    /// host input/close,532/global57 and531. Request permission owners are
    /// explicit component inputs; graphics/animation callbacks are boundaries.
    /// The State1/2 acknowledgement witnesses are controlled task inputs,
    /// not a recovered natural state producer or a played reaction script.</summary>
    public static class FreeTimeAcknowledgementScriptFlowSmokeTest
    {
        private static int checks, normalCases, acknowledgementCases;
        private static readonly string[] Girls = { "t", "k", "a" };
        private sealed class Source
        {
            public readonly string Script, Sbin, Dbin, Ir;
            public Source(string script, string sbin, string dbin, string ir)
            { Script = script; Sbin = sbin; Dbin = dbin; Ir = ir; }
        }
        private static readonly Source[] Sources =
        {
            new Source("t901", "476caeed3f8b00bae5f4a4cdabcd5105191261eb1f06268e40f7f274001c6e13", "8524506e49a6fbc37339046aff710ee76dc6c774aa666b5d004d4f457e69955c", "f4707995280ec58efac05f3838a23d40e3cc30dfe12607ecc32f5b73e51a7b88"),
            new Source("k901", "77ad416b57cbe24789ff57f9466168ddd7ba5588f5102179402a47ec9e3a301b", "5732a129cb52ce380c1dc4401587f09b663178d09cca7e58793ade836ffc8e90", "55ea278e442df4ed19243119f180b5f6931ab4fa125943220d5e28f5744215ce"),
            new Source("a901", "5f6a0856ed627bc86bbc0ba58fbdbcbc98feac7dbf60c06e3e6111e6340b2e43", "b0b993fc74d71f947128229647f365fca5b9ac25056275bb28622d13dc7bd42a", "da36cc22f26cef64940398af288bf3d8f7b269729a147d85807f55dab82a1856"),
        };

        public static void RunFromCommandLine()
        {
            checks = normalCases = acknowledgementCases = 0;
            var documents = LoadOriginalLoops();
            for (var girl = 0; girl < 3; girl++)
            foreach (var mode in new[] { 3, 4, 7, 8, 11 })
            {
                foreach (var menu in Menus(mode))
                    RunNormal(documents[Girls[girl]], girl, mode, menu, ExpectedMenuResult(mode, menu));
                RunNormal(documents[Girls[girl]], girl, mode, -1, 0);
                if (mode == 3 || mode == 4 || mode == 8)
                    RunNormal(documents[Girls[girl]], girl, mode, -2, 4);
                foreach (var controlledState in new byte[] { 1, 2 })
                    RunAcknowledgement(documents[Girls[girl]], girl, mode, controlledState);
            }
            Need(normalCases == 66 && acknowledgementCases == 30, "The three-girl/five-mode matrix lost a witness.");
            Debug.Log("LOVEPLUS_FREE_TIME_ACKNOWLEDGEMENT_FORMAL_FLOW_PASS checks=" + checks + " normal=" + normalCases +
                " acknowledgement=" + acknowledgementCases + " original-a-k-t901/real526-1-527/528-529/532-global57-531/input-close;" +
                " request_owner_inputs=1 controlled_state1_2_ready89=1 graphics=0 natural_state1_2_producer=0 device=0");
        }

        private static Dictionary<string, ScenarioObjectIr> LoadOriginalLoops()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var content = string.IsNullOrWhiteSpace(configured) ? Path.Combine(root, "build/LovePlusContentFull/v1") : configured;
            Need(Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original code image changed.");
            var catalog = JObject.Parse(File.ReadAllText(Path.Combine(content, "catalog.json")));
            var declared = catalog["packages"].SelectMany(package => package["files"]).ToDictionary(row => (string)row["path"]);
            var documents = new Dictionary<string, ScenarioObjectIr>();
            foreach (var source in Sources)
            {
                var path = Path.Combine(root, "extracted/partition0/romfs/script/bin/script", source.Script);
                Need(Digest(File.ReadAllBytes(path + ".sbin2")) == source.Sbin &&
                    Digest(File.ReadAllBytes(path + ".dbin2")) == source.Dbin, "Original formal901 SBN/DBN changed: " + source.Script);
                var relative = "scenarios/script/" + source.Script + ".scenario.json.gz";
                var bytes = File.ReadAllBytes(Path.Combine(content, relative));
                Need(Digest(bytes) == source.Ir && (string)declared[relative]["sha256"] == source.Ir &&
                    bytes.Length == (int)declared[relative]["size"], "Original formal901 IR changed.");
                using var memory = new MemoryStream(bytes);
                using var gzip = new GZipStream(memory, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + source.Script + ".sbin2", StringComparison.Ordinal),
                    "901 input came from a different script bank.");
                var obj = document.RequireObject(0);
                Need(document.objects.Length == 1 && obj.entry_points.Length == 1 && obj.entry_points[0].selector == 0,
                    "901 declared object/selector shape changed.");
                var operations = obj.blocks.SelectMany(block => block.operations).ToArray();
                Need(!operations.Any(op => op.op.StartsWith("dispatch", StringComparison.Ordinal)),
                    "Original901 unexpectedly contains dialogue or a script call.");
                foreach (var site in new[] { (526L, 0x4e), (1L, 0x5e), (527L, 0x6e), (528L, 0xee), (529L, 0x104), (532L, 0x120), (531L, 0x134) })
                {
                    var operation = operations.Single(op => op.op == "call_native" && op.function_id == site.Item1);
                    Need(operation.argument_count == 0 && operation.source_offsets[0] == site.Item2,
                        "Original901 native site/arity moved: " + site);
                }
                Need(operations.Single(op => op.op == "slot_write").domain == "global" &&
                    operations.Single(op => op.op == "slot_write").slot == 57, "901 lost its real end-type publication.");
                documents.Add(source.Script.Substring(0, 1), obj);
            }
            return documents;
        }

        private static IEnumerable<int> Menus(int mode) => mode == 3 ? Enumerable.Range(12, 6) :
            mode == 4 ? new[] { 6, 7, 8, 9 } : mode == 7 ? new[] { 5, 6, 7 } :
            mode == 8 ? new[] { 9 } : Array.Empty<int>();
        private static byte ExpectedMenuResult(int mode, int menu) => mode == 3 ? (byte)(menu + 10) :
            mode == 4 ? (byte)(menu < 8 ? 1 : 5) : mode == 7 ? (byte)(menu == 5 ? 11 : menu == 6 ? 13 : 15) : (byte)18;

        private static LovePlusLoverFreeTimeRequest Request(int girl, int mode, int input)
        {
            var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
            snapshot.invite_to_eat_rest = (short)(input == 6 ? 1 : 2);
            snapshot.extra_spots_remaining = (short)(input == 8 ? 1 : 2);
            snapshot.waypoint = 0; snapshot.hunger = -3;
            snapshot.flags[2] = snapshot.flags[3] = snapshot.flags[4] = snapshot.flags[6] = snapshot.flags[7] =
                snapshot.flags[20] = snapshot.flags[21] = 0;
            snapshot.action_plan = new byte[18];
            for (var index = 12; index < 18; index++) snapshot.action_plan[index] = 1;
            var date = LovePlusLoverDateScriptState.Restore(snapshot);
            if (mode == 3)
                //Explicit visible-Fashion permission and selected-plan inputs;
                //this is not a natural producer of the six conversation topics.
                return LovePlusLoverFreeTimeRequest.ForSpecialDate((uint)girl, date, 3, true);
            if (mode == 4) return LovePlusLoverFreeTimeRequest.ForDate((uint)girl, date, 0);
            if (mode == 7)
            {
                var inventory = LovePlusLoverItemInventory.CreateNew();
                inventory.mediaOwned[0] = inventory.mediaOwned[30] = true;
                return LovePlusLoverFreeTimeRequest.ForPlayerRoom((uint)girl, date, inventory);
            }
            if (mode == 8) return LovePlusLoverFreeTimeRequest.ForGirlRoom((uint)girl, date);
            return LovePlusLoverFreeTimeRequest.ForCallingDate((uint)girl, -3);
        }

        private static void RunNormal(ScenarioObjectIr loop, int girl, int mode, int input, byte expected)
        {
            using var fixture = new Fixture(loop, Request(girl, mode, input));
            var ticket = fixture.Start();
            Need(fixture.Calls.Select(call => call.Native).SequenceEqual(new long[] { 526, 1 }),
                "Normal901 must wait before its first527 query.");
            fixture.Close(ticket, input);
            fixture.Complete(ticket, expected);
            Need(fixture.Calls.Select(call => call.Native).SequenceEqual(new long[] { 526, 1, 527, 532, 531 }),
                "Normal input entered a fabricated reaction/event state.");
            Need(fixture.Calls.Where(call => call.Native == 526 || call.Native == 527).All(call => call.Result == 0),
                "Normal task published state1/2 without a known producer.");
            normalCases++;
        }

        private static void RunAcknowledgement(ScenarioObjectIr loop, int girl, int mode, byte controlledState)
        {
            using var fixture = new Fixture(loop, Request(girl, mode, -1));
            var firstWait = fixture.Start();
            var task = fixture.Session.Task;
            Need(task != null && !task.AcknowledgementRequested && !task.AcknowledgementObserved && !task.EndRequested,
                "A fresh actual task already contained acknowledgement or input state.");
            //Explicit raw task boundary inputs, not natural gameplay producers.
            //Do not overwrite528/529, inject a script result, or clear State
            //after the call. The real phase6/step1 close path must clear it.
            ControlledTaskInput(task, "State", controlledState);
            ControlledTaskInput(task, "ReadyByte", (byte)1);
            Need(fixture.Session.IsComplete(firstWait), "The controlled original89 input did not release the first poll.");
            var status = fixture.Runtime.Resume(firstWait, 0);
            var secondWait = fixture.Runtime.PendingTicket;
            var native = controlledState == 1 ? 528L : 529L;
            Need(status == ScenarioRuntimeStatus.Suspended && secondWait != null &&
                ReferenceEquals(secondWait, fixture.Session.CreateAllWaitTicket()), "Acknowledgement did not return to the real526/native1 wait.");
            Need(fixture.Calls.Select(call => call.Native).SequenceEqual(new long[] { 526, 1, 527, native, 526, 1 }),
                "Original901 did not select its actual state1/2 branch and loop back.");
            var acknowledged = fixture.Calls.Single(call => call.Native == native);
            Need(acknowledged.Offset == (controlledState == 1 ? 0xee : 0x104) && acknowledged.Arity == 0 && acknowledged.Result == 0,
                "The original zero-argument528/529 opcode site/result was replaced.");
            Need(ReferenceEquals(task, fixture.Session.Task) && ReferenceEquals(task, fixture.Process.CurrentFreeTimeTask) &&
                task.State == controlledState && task.ReadyByte == 0 && task.AcknowledgementByte == 1 &&
                task.AcknowledgementPolledByte == 0 && task.EndingByte == 0,
                "528/529 changed State, invented an input, or bypassed the original89/8a acknowledgement.");
            Need(ReferenceEquals(secondWait, fixture.Session.CreateAllWaitTicket()) &&
                ReferenceEquals(secondWait, fixture.Session.CreateAllWaitTicket()) && !task.CompletionReady &&
                !task.AcknowledgementObserved, "Pure ticket inspection consumed the registered526 handshake.");
            fixture.CloseAcknowledged(secondWait, task, controlledState);
            fixture.Complete(secondWait, 0);
            Need(task.IsRetired && fixture.Process.CurrentFreeTimeTask == null,
                "531 failed to retire the actual Process-owned task after acknowledgement.");
            Need(fixture.Calls.Select(call => call.Native).SequenceEqual(new long[] { 526, 1, 527, native, 526, 1, 527, 532, 531 }),
                "The acknowledgement path did not naturally return through state0/end/RETURN.");
            acknowledgementCases++;
        }

        private static void ControlledTaskInput(LovePlusLoverFreeTimeTaskState task, string property, object value)
        {
            var field = typeof(LovePlusLoverFreeTimeTaskState).GetField("<" + property + ">k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Need(field != null, "The controlled original task input contract changed: " + property);
            field.SetValue(task, value);
        }

        private sealed class Fixture : IDisposable
        {
            public readonly LovePlusLoverFreeTimeSession Session;
            public readonly ScenarioGameState Game = new ScenarioGameState();
            public readonly NativeCommandRegistry Commands;
            public readonly ScenarioRuntime Runtime;
            public readonly LovePlusLoverScriptProcessState Process = new LovePlusLoverScriptProcessState(0);
            public readonly List<(long Native, uint Result, int Offset, int Arity)> Calls = new List<(long, uint, int, int)>();
            private readonly ScenarioObjectIr loop;
            private readonly LovePlusLoverFreeTimeRequest request;
            private readonly uint[] randomBefore;
            private int shown, closed;

            public Fixture(ScenarioObjectIr loop, LovePlusLoverFreeTimeRequest request)
            {
                this.loop = loop; this.request = request;
                Session = new LovePlusLoverFreeTimeSession((owner, generation) => shown++, generation => closed++);
                Session.BindProcess(Process);
                Commands = LovePlusNativeCommands.CreateDefault(null, createAllWaitTicket: Session.CreateAllWaitTicket);
                Session.Configure(Commands, new LovePlusLoverDateScriptState(), 0);
                Commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("FreeTime generic fallback: " + fallback.FunctionId);
                Runtime = new ScenarioRuntime(Game, Commands) { LoverScriptProcess = Process, RejectGenericPortableCommands = true };
                Runtime.NativeCommandExecuted += (context, result) => Calls.Add((context.Operation.function_id, result.ReturnValue,
                    context.Operation.source_offsets[0], context.Arguments.Count));
                Game.WriteGlobal(57, 0xdeadbeef);
                randomBefore = Game.CaptureRandomState();
            }

            public ScenarioAsyncTicket Start()
            {
                Session.Start(request);
                Need(shown == 1 && Session.Request.Girl == request.Girl && Session.Request.Mode == request.Mode &&
                    Session.Task != null && ReferenceEquals(Session.Task, Process.CurrentFreeTimeTask) &&
                    !Session.Task.IsRetired && Session.Task.State == 0 && Session.Task.Mode == request.Mode,
                    "Actual request/Process task owners were replaced at startup.");
                Need(request.AllowsBackgroundInteraction && !Session.SubmitMenu(Session.Generation, 0),
                    "Free-time background/disabled menu permissions changed.");
                if (!request.AllowsSpecialInteraction)
                    Need(!Session.SubmitBackgroundFeedback(Session.Generation, true), "A mode without special feedback accepted it.");
                Need(!Session.CompleteClose(Session.Generation), "Free-time close completed before any actual input.");
                var status = Runtime.Start(loop, 0); var ticket = Runtime.PendingTicket;
                Need(status == ScenarioRuntimeStatus.Suspended && ticket != null &&
                    ReferenceEquals(ticket, Session.CreateAllWaitTicket()) && !Session.IsComplete(ticket) &&
                    Game.ReadGlobal(57) == 0xdeadbeef, "Original901 did not await the current presentation owner.");
                return ticket;
            }
            public void Close(ScenarioAsyncTicket ticket, int input)
            {
                Need(!Session.SubmitBackgroundFeedback(Session.Generation - 1, false), "A stale generation reached the current menu.");
                Need(input >= 0 ? Session.SubmitMenu(Session.Generation, input) :
                    Session.SubmitBackgroundFeedback(Session.Generation, input == -2), "Actual enabled input was rejected.");
                Need(closed == 1 && !Session.IsComplete(ticket), "The native wait finished before its real close acknowledgement.");
                Need(Session.CompleteClose(Session.Generation) && Session.IsComplete(ticket), "The actual close failed to release native1.");
            }
            public void CloseAcknowledged(ScenarioAsyncTicket ticket, LovePlusLoverFreeTimeTaskState task, byte controlledState)
            {
                Need(Session.SubmitBackgroundFeedback(Session.Generation, false) && task.EndRequested && closed == 0 &&
                    task.State == controlledState && !task.CompletionReady,
                    "Input bypassed the unobserved acknowledgement and closed the task immediately.");
                Need(!Session.CompleteClose(Session.Generation) && ReferenceEquals(ticket, Session.CreateAllWaitTicket()) &&
                    !task.CompletionReady && !task.AcknowledgementObserved,
                    "A close/ticket inspection advanced the unpolled acknowledgement.");
                Need(Session.PollRegistered526() && task.AcknowledgementObserved && closed == 1 &&
                    task.State == 0 && !task.CompletionReady && ReferenceEquals(ticket, Session.CreateAllWaitTicket()),
                    "The real registered526 poll lost old-busy order or phase6/step1 state clearing.");
                Need(Session.CompleteClose(Session.Generation) && task.CompletionReady && Session.IsComplete(ticket) &&
                    !Session.PollRegistered526(), "Actual close completion did not release the next registered poll.");
            }
            public void Complete(ScenarioAsyncTicket ticket, byte expected)
            {
                Need(Runtime.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed && Runtime.PendingTicket == null,
                    "Original901 did not execute its real532/531/RETURN: " + Runtime.Error);
                Need(Game.ReadGlobal(57) == expected && !Session.IsActive && Session.CreateAllWaitTicket() == null,
                    "Original901 lost its result or failed to release its own task.");
                Need(Game.CaptureSnapshot().native_values.Length == 0 && Game.CaptureSnapshot().bit_flags.Length == 0 &&
                    Game.CaptureRandomState().SequenceEqual(randomBefore), "A transient free-time task wrote persistent compatibility state or RNG.");
            }
            public void Dispose() => Session.Dispose();
        }

        private static string Digest(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2"))); }
        private static void Need(bool valid, string message) { checks++; if (!valid) throw new InvalidOperationException(message); }
    }
}
