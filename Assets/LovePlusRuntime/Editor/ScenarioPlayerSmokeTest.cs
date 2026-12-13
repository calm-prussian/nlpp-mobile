using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScenarioPlayerSmokeTest
    {
        [MenuItem("LovePlus/Verify Scenario Player M3")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Scenario Player M3 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_SCENARIO_PLAYER_M3_OK");
        }

        private static void RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = Path.Combine(repository, "build", "LovePlusContentM3", "v1");
            var scan = LovePlusExternalContentScanner.Scan(contentRoot, false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "M3 content scan");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            Require(catalog.entries.Length == 7, "catalog entries");
            Require(catalog.Search("p000").Any(value => value.id == "script/p000"), "catalog search");

            TestImplementationStatuses();
            TestStrictUnknown(scan, catalog);
            TestPauseContinueAndRestart();
            TestDebuggerAndReadableSource();
            TestP000Opening(scan, catalog);
            TestT117ChoiceBranches(scan, catalog);
        }

        private static void TestImplementationStatuses()
        {
            var registry = new NativeCommandRegistry(enableDevelopmentFallbacks: true)
                .Register(1, _ => ScenarioCommandResult.Completed())
                .Register(
                    2,
                    _ => ScenarioCommandResult.Completed(),
                    NativeCommandImplementationStatus.Portable)
                .RegisterDevelopmentNoOp(3, "M2 smoke fallback");
            Require(
                registry.GetImplementationStatus(1) == NativeCommandImplementationStatus.Verified &&
                registry.GetImplementationStatus(2) == NativeCommandImplementationStatus.Portable &&
                registry.GetImplementationStatus(3) == NativeCommandImplementationStatus.DevelopmentFallback &&
                registry.GetImplementationStatus(4) == NativeCommandImplementationStatus.Unimplemented,
                "implementation statuses");
        }

        private static void TestStrictUnknown(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var loaded = LovePlusScenarioPlayerLoader.Load(
                scan, catalog.RequireEntry("fixture/unimplemented"));
            using (var session = new LovePlusScenarioPlayerSession(loaded))
            {
                var preflight = LovePlusScenarioPreflight.Analyze(
                    loaded, session.CreateCommandRegistry());
                Require(
                    preflight.NativeCallCount == 1 &&
                    preflight.UnimplementedCommandCount == 1 &&
                    preflight.Commands[0].FunctionId == 4294967294u,
                    "strict unknown preflight");
                var status = session.Start();
                Require(status == ScenarioRuntimeStatus.Faulted, "strict unknown status");
                Require(
                    session.Fault != null &&
                    session.Fault.kind == "unimplemented" &&
                    session.Fault.functionId == 4294967294L &&
                    session.Fault.function == "m2StrictUnknown" &&
                    session.Fault.sourceOffset == 4 &&
                    session.Fault.arguments.SequenceEqual(new uint[] { 17, 34 }),
                    "structured unknown fault");
                Require(
                    session.Trace.Any(value => value.kind == "fault") &&
                    session.Trace.Any(value =>
                        value.kind == "instruction" &&
                        value.functionId == 4294967294L &&
                        value.status == "unimplemented") &&
                    session.ExportTraceJson().Contains("loveplus-scenario-player-trace-v2"),
                    "strict unknown trace");
            }

            using (var session = new LovePlusScenarioPlayerSession(loaded))
            {
                Require(session.StartDebug() == ScenarioRuntimeStatus.DebugPaused &&
                    session.Runtime.CurrentDebugPause.reason == ScenarioDebugPauseReason.Entry,
                    "strict unknown debug entry");
                Require(session.DebugContinue() == ScenarioRuntimeStatus.DebugPaused &&
                    session.Runtime.CurrentDebugPause.reason ==
                        ScenarioDebugPauseReason.ErrorBreakpoint &&
                    session.CaptureDebugSnapshot().error.Contains("not registered"),
                    "strict unknown error breakpoint");
                Require(session.DebugContinue() == ScenarioRuntimeStatus.Faulted &&
                    session.Fault?.kind == "unimplemented",
                    "strict unknown debug fault continuation");
            }
        }

        private static void TestDebuggerAndReadableSource()
        {
            var dialogueReadable = ScenarioReadableSource.FromText(
                "fixture/dialogue-readable",
                @"scenario ""fixture:dialogue"" {
object 0 {
  label L_0048:
    Nene ""Can we talk?""
    // ASM: 0048 DISPATCH_ID 0
}
}");
            Require(
                dialogueReadable.TryResolve(0, new[] { 0x48 }, out var dialogueLocation) &&
                dialogueLocation.line == "Nene \"Can we talk?\"",
                "dialogue readable source mapping");

            var document = ScenarioIrDocument.FromJson(DebuggerScenarioJson());
            var scenarioObject = document.RequireObject(0);
            var readable = ScenarioReadableSource.FromText(
                "fixture/debugger.galgame.txt",
                DebuggerReadableSource());
            var entry = new LovePlusScenarioPlayerCatalogEntry
            {
                id = "fixture/debugger",
                title = "Debugger",
                bank = "fixture",
                script = "debugger",
                packageId = "fixture",
                fileId = "debugger",
                defaultObjectIndex = 0,
                defaultEntrySelector = 0
            };
            var loaded = new LovePlusLoadedScenario(
                entry,
                document,
                scenarioObject,
                new ScenarioScriptCatalog().Add(document),
                null,
                null,
                new Dictionary<ScenarioObjectIr, ScenarioReadableSource>
                {
                    { scenarioObject, readable }
                });
            var sink = new LovePlusScenarioPlayerPresentationSink();
            var motions = 0;
            sink.MotionRequested += (_, __) => motions++;

            using (var session = new LovePlusScenarioPlayerSession(loaded, sink))
            {
                Require(session.StartDebug() == ScenarioRuntimeStatus.DebugPaused &&
                    session.Runtime.ExecutedSteps == 0 && motions == 0,
                    "debug pause at entry");
                Require(session.TryResolveCurrentSource(out var source) &&
                    source.lineNumber == 6 && source.sourceOffset == 4 &&
                    source.line.Contains("local[2]"),
                    "readable source mapping");

                Require(session.DebugStep() == ScenarioRuntimeStatus.DebugPaused &&
                    session.Runtime.ExecutedSteps == 1 && motions == 0 &&
                    session.CaptureDebugSnapshot().locals.Any(value =>
                        value.slot == 2 && value.value == 9),
                    "single operation step and local snapshot");
                session.AddNativeBreakpoint(76);
                Require(session.CanSkipCurrentOperation &&
                    session.SkipCurrentPresentationCommand() == ScenarioRuntimeStatus.DebugPaused &&
                    motions == 0 &&
                    session.Trace.Any(value => value.status == "skipped_once"),
                    "presentation skip once");
                Require(!session.CanSkipCurrentOperation &&
                    session.Runtime.CurrentDebugOperation.function_id == 76,
                    "state command skip locked");
                Require(session.DebugContinue() == ScenarioRuntimeStatus.Completed &&
                    session.Runtime.GameState.ReadBitFlag(7) == 1,
                    "state command executes normally");

                Require(session.Restart() == ScenarioRuntimeStatus.DebugPaused,
                    "debug restart pauses at entry");
                session.AddSourceOffsetBreakpoint(8);
                Require(session.DebugContinue() == ScenarioRuntimeStatus.DebugPaused &&
                    session.Runtime.CurrentDebugPause.reason ==
                        ScenarioDebugPauseReason.SourceOffsetBreakpoint && motions == 0,
                    "source offset breakpoint");
                session.RemoveSourceOffsetBreakpoint(8);
                session.AddNativeBreakpoint(50);
                Require(session.Restart() == ScenarioRuntimeStatus.DebugPaused &&
                    session.DebugContinue() == ScenarioRuntimeStatus.DebugPaused &&
                    session.Runtime.CurrentDebugPause.reason ==
                        ScenarioDebugPauseReason.NativeBreakpoint,
                    "native breakpoint");
                Require(session.ExportTraceJson().Contains("debugSnapshot"),
                    "debug trace snapshot export");
            }

            var staticCoverage = LovePlusScenarioStaticCoverage.Analyze(
                loaded, LovePlusScenarioPlayerCommands.Create(sink, null));
            Require(staticCoverage.ReachableObjectCount == 1 &&
                staticCoverage.NativeCallCount == 2 &&
                staticCoverage.Commands.Count == 2,
                "static closure coverage");
        }

        private static void TestPauseContinueAndRestart()
        {
            var document = ScenarioIrDocument.FromJson(WaitScenarioJson());
            var entry = new LovePlusScenarioPlayerCatalogEntry
            {
                id = "fixture/timer",
                title = "Timer",
                bank = "fixture",
                script = "timer",
                packageId = "fixture",
                fileId = "timer",
                defaultObjectIndex = 0,
                defaultEntrySelector = 0
            };
            var loaded = new LovePlusLoadedScenario(
                entry,
                document,
                document.RequireObject(0),
                new ScenarioScriptCatalog().Add(document),
                null,
                null);
            using (var session = new LovePlusScenarioPlayerSession(loaded))
            {
                Require(
                    session.Start() == ScenarioRuntimeStatus.Suspended &&
                    session.Runtime.PendingTicket.Kind == ScenarioTicketKind.Timer,
                    "timer suspension");
                session.SetPaused(true);
                session.Tick(100);
                Require(session.Runtime.Status == ScenarioRuntimeStatus.Suspended, "timer pause");
                session.SetPaused(false);
                session.Tick(100);
                Require(session.Runtime.Status == ScenarioRuntimeStatus.Completed, "timer auto continue");

                Require(session.Restart() == ScenarioRuntimeStatus.Suspended, "timer restart");
                Require(session.Continue() == ScenarioRuntimeStatus.Completed, "manual timer continue");
            }
        }

        private static void TestP000Opening(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var loaded = LovePlusScenarioPlayerLoader.Load(scan, catalog.RequireEntry("script/p000"));
            var sink = new LovePlusScenarioPlayerPresentationSink();
            var dialogues = new List<string>();
            sink.DialoguePresented += line => dialogues.Add(line.Text);
            using (var session = new LovePlusScenarioPlayerSession(loaded, sink))
            {
                var preflight = LovePlusScenarioPreflight.Analyze(
                    loaded, session.CreateCommandRegistry());
                Require(preflight.UnimplementedCommandCount == 0, "p000 preflight coverage");
                Require(loaded.TryResolveReadableSource(
                        loaded.ScenarioObject,
                        new[] { 0x48 },
                        out var readable) &&
                    readable.line.Contains("setBackGround"),
                    "p000 packaged readable source");
                var status = session.Start();
                var resumes = 0;
                while (status == ScenarioRuntimeStatus.Suspended &&
                       !session.CanChoose && resumes++ < 100)
                {
                    status = session.Continue();
                }
                Require(
                    status == ScenarioRuntimeStatus.Suspended && session.CanChoose,
                    "p000 first choice");
                Require(
                    sink.CurrentChoices.Select(value => value.Text).SequenceEqual(new[]
                    {
                        "很有学生样的简洁房间",
                        "成熟又时尚的房间",
                        "沉稳雅致的和风房间"
                    }),
                    "p000 Chinese choice text");
                Require(
                    dialogues.Contains("这里就是十羽野市啊……。") &&
                    session.Trace.Any(value => value.kind == "instruction") &&
                    session.Trace.Any(value => value.kind == "token64_call") &&
                    session.Trace.Any(value => value.kind == "dispatch"),
                    "p000 dialogue and trace");
                Require(
                    session.Trace.Count(value => value.kind == "instruction") ==
                    session.Runtime.ExecutedSteps,
                    "p000 complete executed instruction list");
            }
        }

        private static void TestT117ChoiceBranches(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var loaded = LovePlusScenarioPlayerLoader.Load(scan, catalog.RequireEntry("NLP_01/t117"));
            var sink = new LovePlusScenarioPlayerPresentationSink();
            var visible = new List<string>();
            sink.DialoguePresented += line => visible.Add("D:" + line.Text);
            sink.ChoicesPresented += choices => visible.Add("C:" + choices[0].Text);
            using (var session = new LovePlusScenarioPlayerSession(loaded, sink))
            {
                var preflight = LovePlusScenarioPreflight.Analyze(
                    loaded, session.CreateCommandRegistry());
                Require(
                    preflight.ChoiceCount == 1 &&
                    preflight.ChoiceOptionCount == 6 &&
                    preflight.UnimplementedCommandCount == 0,
                    "t117 preflight");

                var firstStatus = session.Start();
                var firstVisible = visible.FirstOrDefault();
                Require(firstStatus == ScenarioRuntimeStatus.Suspended && session.CanChoose,
                    "t117 choice suspension");
                Require(sink.CurrentChoices.Count == 6, "t117 six choices");
                Require(session.Choose(0) == ScenarioRuntimeStatus.Completed, "t117 first branch");

                visible.Clear();
                Require(session.Restart() == ScenarioRuntimeStatus.Suspended, "t117 restart");
                Require(visible.FirstOrDefault() == firstVisible, "t117 deterministic restart");
                Require(session.Choose(5) == ScenarioRuntimeStatus.Completed, "t117 last branch");
            }
        }

        private static string WaitScenarioJson() => @"
{
  'schema': 'loveplus-scenario-ir-v6',
  'source': 'debug://timer',
  'source_format': 'synthetic',
  'objects': [{
    'index': 0,
    'local_storage_size': 0,
    'route': { 'dispatch_route_high': 4026531841, 'dispatch_route_low': 0 },
    'entry_points': [{ 'index': 0, 'selector': 0, 'target': 'L_0', 'code_offset': 0 }],
    'blocks': [{
      'label': 'L_0',
      'offset': 0,
      'operations': [{
        'op': 'call_native',
        'function_id': 5,
        'function': 'waitTime',
        'argument_count': 1,
        'arguments': [{ 'push_index': 0, 'value': { 'kind': 'constant', 'value': 10 } }],
        'source_offsets': [4]
      }],
      'state_out': {
        'accumulator': { 'kind': 'operation_result', 'operation': 'call_native', 'source_offset': 4 },
        'condition_flag': { 'kind': 'constant', 'value': 0 }
      },
      'terminator': { 'op': 'return', 'value': { 'kind': 'constant', 'value': 0 } }
    }]
  }]
}";

        private static string DebuggerReadableSource() => @"scenario ""fixture:debugger"" {

object 0 {

  label L_0000:
    local[2] = 9;
    // ASM：0004 STORE_LOCAL 2
    motion(motion_selector: 123);
    // ASM：0008 CALL_NATIVE 50 motion
    setBitFlag(value: 1, flag: 7);
    // ASM：000c CALL_NATIVE 76 setBitFlag
}
}";

        private static string DebuggerScenarioJson() => @"
{
  'schema': 'loveplus-scenario-ir-v6',
  'source': 'debug://debugger',
  'source_format': 'synthetic',
  'objects': [{
    'index': 0,
    'local_storage_size': 4,
    'route': { 'dispatch_route_high': 4026531842, 'dispatch_route_low': 0 },
    'entry_points': [{ 'index': 0, 'selector': 0, 'target': 'L_0', 'code_offset': 0 }],
    'blocks': [{
      'label': 'L_0',
      'offset': 0,
      'operations': [{
        'op': 'slot_write',
        'domain': 'local',
        'slot': 2,
        'value': { 'kind': 'constant', 'value': 9 },
        'source_offsets': [4]
      }, {
        'op': 'call_native',
        'function_id': 50,
        'function': 'motion',
        'argument_count': 1,
        'arguments': [{ 'push_index': 0, 'value': { 'kind': 'constant', 'value': 123 } }],
        'source_offsets': [8]
      }, {
        'op': 'call_native',
        'function_id': 76,
        'function': 'setBitFlag',
        'argument_count': 2,
        'arguments': [
          { 'push_index': 0, 'value': { 'kind': 'constant', 'value': 1 } },
          { 'push_index': 1, 'value': { 'kind': 'constant', 'value': 7 } }
        ],
        'source_offsets': [12]
      }],
      'state_out': {
        'accumulator': { 'kind': 'constant', 'value': 0 },
        'condition_flag': { 'kind': 'constant', 'value': 0 }
      },
      'terminator': { 'op': 'end_stream' }
    }]
  }]
}";

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Scenario Player M3 smoke failed: " + label);
            }
        }
    }
}
