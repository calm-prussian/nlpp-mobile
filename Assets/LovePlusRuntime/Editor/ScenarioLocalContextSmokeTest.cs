using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScenarioLocalContextSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var shared = Object(1);
            shared.entry_points = new[] { Entry(0, "main"), Entry(1, "init") };
            shared.blocks = new[]
            {
                Block("main", new[] { Write(7), Call(shared, 1, 10), Read(20) }, Local(20)),
                Block("init", new[] { Write(0x0300002e) }, Constant(19))
            };
            var catalog = new ScenarioScriptCatalog().Add(shared);
            var runtime = new ScenarioRuntime(new ScenarioGameState(),
                LovePlusNativeCommands.CreateDefault(null), scriptResolver: catalog);
            Require(runtime.Start(shared) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 0x0300002e,
                "same-object init entry lost its local write: " + runtime.ReturnValue + " " + runtime.Error);

            var other = Object(2);
            other.entry_points = new[] { Entry(0, "write"), Entry(1, "read") };
            other.blocks = new[]
            {
                Block("write", new[] { Write(99) }, Constant(0)),
                Block("read", new[] { Read(20) }, Local(20))
            };
            catalog.Add(other);
            shared.blocks = new[] { Block("main", new[] { Write(7), Call(other, 0, 10),
                Call(other, 1, 11) }, Result(11)) };
            Require(runtime.Start(shared) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 99,
                "repeated loaded-object entry did not retain its locals");
            Require(runtime.CaptureDebugSnapshot().locals.Single(value => value.slot == 1).value == 7,
                "distinct objects leaked local writes into their caller");
            var replacement = Object(3);
            replacement.blocks = new[] { Block("main", new[] { Read(20) }, Local(20)) };
            catalog.Add(replacement);
            shared.blocks = new[] { Block("main", new[] { Call(other, 0, 10), Call(replacement, 0, 11) }, Result(11)) };
            Require(runtime.Start(shared) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 99,
                "cache miss must reuse the first unprotected physical local storage");
            TestDescriptorCases();
            TestAuxiliaryReadTable();
            TestOverlappingDescriptors();
            TestContextCapacity();
            TestOriginalInitializer();
            Debug.Log("LOVEPLUS_SCENARIO_LOCAL_CONTEXT_OK");
        }

        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            ScenarioRuntimeSmokeTest.RunFromCommandLine();
            FriendQuestOriginalScriptSmokeTest.RunFromCommandLine();
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(Application.dataPath,
                "..", "build/LovePlusContent/v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            for (var girl = 0; girl < 3; girl++)
                FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog, false,
                    outputSuffix: "vm-local-context");
            Debug.Log("LOVEPLUS_SCENARIO_LOCAL_CONTEXT_REGRESSION_OK routes=3");
        }

        public static void RunRivalryRegressionFromCommandLine()
        {
            RunFromCommandLine();
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(Application.dataPath,
                "..", "build/LovePlusContent/v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            FriendModeHeadlessReplaySmokeTest.Replay(2, scan, catalog, false, 1,
                new DateTime(2026, 1, 10), outputSuffix: "vm-local-context");
            Debug.Log("LOVEPLUS_SCENARIO_LOCAL_CONTEXT_RIVALRY_REGRESSION_OK routes=1");
        }

        private static void TestDescriptorCases()
        {
            var cases = JArray.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "..", "build/vm-local-descriptor-cases.json")));
            foreach (var row in cases)
            {
                var obj = Object(1);
                obj.local_descriptors = new[]
                {
                    new ScenarioLocalDescriptor { descriptor_type = 0x44, value = 0 },
                    new ScenarioLocalDescriptor { descriptor_type = (int)row["descriptor_type"], value = (uint)row["offset"] }
                };
                obj.blocks = new[] { Block("main", new[] { Write((uint)row["input"]), Read(20) }, Local(20)) };
                var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
                Require(runtime.Start(obj) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == (uint)row["expected"],
                    "descriptor differs from original ARM: " + row + " " + runtime.Error);
            }
            Require(cases.Count == 84, "original descriptor matrix count");
        }

        private static void TestOriginalInitializer()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var evidence = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "docs/learning/friend-bit-local-initializers-v1.json")));
            var count = 0;
            // Test evidence selects original objects; no production logic reads it.
            foreach (var file in evidence["files"].Where(row => ((string)row["file"]).StartsWith("script/")))
            foreach (var row in file["witnesses"].GroupBy(item => (string)item["entry_token"]).Select(group => group.First()))
            {
                var token = Convert.ToUInt64(((string)row["entry_token"]).Substring(2), 16);
                TestOriginalInitializerRoute(scan, catalog, token, (uint)row["flag"]);
                count++;
            }
            Require(count == 16, "original initializer wrapper count");
            Debug.Log("LOVEPLUS_SCENARIO_LOCAL_INITIALIZERS_OK routes=" + count);
        }

        private static void TestOriginalInitializerRoute(LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog, ulong token, uint expectedFlag)
        {
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
            using (var session = new LovePlusScenarioPlayerSession(loaded))
            {
                var commands = session.CreateCommandRegistry();
                var seen = false;
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, session.Presentation), loaded.Scripts);
                runtime.NativeCommandStarted += context =>
                {
                    if (context.Operation.function_id != 76) return;
                    seen = true;
                    Require(context.Arguments[1] == expectedFlag,
                        "original initializer parameter was lost before native76: " + token.ToString("x16"));
                };
                var status = runtime.Start(loaded.ScenarioObject, 2);
                var resumes = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 512)
                {
                    var ticket = runtime.PendingTicket;
                    status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice
                        ? ticket.EncodeChoiceIndex(0) : 0);
                }
                Require(status == ScenarioRuntimeStatus.Completed && seen,
                    "original entry2 did not reach its bit write: " + token.ToString("x16") + " " + runtime.Error);
            }
        }

        private static void TestAuxiliaryReadTable()
        {
            var obj = Object(1);
            obj.auxiliary_descriptors = new[] { new ScenarioLocalDescriptor { descriptor_type = 0x44, value = 4 } };
            obj.local_descriptors = new[]
            {
                new ScenarioLocalDescriptor { descriptor_type = 0x44, value = 0 },
                new ScenarioLocalDescriptor { descriptor_type = 0x44, value = 4 }
            };
            var first = Write(7);
            first.slot = 0;
            obj.blocks = new[] { Block("main", new[] { first, Write(99), Read(20) }, Local(20)) };
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            Require(runtime.Start(obj) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 7,
                "LOAD_LOCAL must index auxiliary followed by local descriptors, STORE_LOCAL only locals");
        }

        private static void TestContextCapacity()
        {
            var objects = Enumerable.Range(1, 11).Select(Object).ToArray();
            var catalog = new ScenarioScriptCatalog();
            foreach (var obj in objects) catalog.Add(obj);
            for (var index = 0; index < 9; index++)
                objects[index].blocks = new[] { Block("main", new[] { Call(objects[index + 1], 0, 10) }, Result(10)) };
            objects[9].blocks = new[] { Block("main", Array.Empty<ScenarioOperation>(), Constant(19)) };
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null),
                scriptResolver: catalog);
            Require(runtime.Start(objects[0]) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 19,
                "ten active original object contexts must execute and unwind");
            objects[9].blocks = new[] { Block("main", new[] { Call(objects[10], 0, 10) }, Result(10)) };
            objects[10].blocks = new[] { Block("main", Array.Empty<ScenarioOperation>(), Constant(19)) };
            Require(runtime.Start(objects[0]) == ScenarioRuntimeStatus.Faulted &&
                runtime.Error != null && runtime.Error.Message.Contains("context capacity exhausted"),
                "eleventh distinct active object must not overwrite an ancestor: " + runtime.Error);
        }

        private static void TestOverlappingDescriptors()
        {
            var obj = Object(1);
            obj.local_descriptors = new[]
            {
                new ScenarioLocalDescriptor { descriptor_type = 0x44, value = 0 },
                new ScenarioLocalDescriptor { descriptor_type = 0x42, value = 0 }
            };
            var first = Write(0x1234abcdu);
            first.slot = 0;
            obj.blocks = new[] { Block("main", new[] { first, Read(20) }, Local(20)) };
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            Require(runtime.Start(obj) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 0x1234,
                "overlapping local descriptors must expose big-endian bytes");
            obj.local_descriptors[0] = new ScenarioLocalDescriptor { descriptor_type = 0x41, value = 4 };
            obj.local_descriptors[1] = new ScenarioLocalDescriptor { descriptor_type = 0x83, value = 4 };
            first.value = Constant(0xa5);
            var read = Read(20);
            read.slot = 0;
            var result = Local(20);
            result.slot = 0;
            foreach (var clear in new[] { false, true })
            {
                var operations = clear ? new[] { first, Write(99), Write(0), read }
                    : new[] { first, Write(99), read };
                obj.blocks = new[] { Block("main", operations, result) };
                Require(runtime.Start(obj) == ScenarioRuntimeStatus.Completed &&
                    runtime.ReturnValue == (clear ? 0xa5 : 0xadu), "bit writes must preserve neighboring bits");
            }
        }

        private static ScenarioObjectIr Object(int id) => new ScenarioObjectIr
        {
            index = id,
            route = new ScenarioDispatchRoute { dispatch_route_high = 0x10004900,
                dispatch_route_low = (uint)id << 16 },
            entry_points = new[] { Entry(0, "main") }
        };
        private static ScenarioEntryPoint Entry(int selector, string target) =>
            new ScenarioEntryPoint { selector = selector, target = target };
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioExpression Local(int offset) => new ScenarioExpression
            { kind = "slot_read", domain = "local", slot = 1, source_offset = offset };
        private static ScenarioExpression Result(int offset) => new ScenarioExpression
            { kind = "operation_result", source_offset = offset };
        private static ScenarioOperation Read(int offset) => new ScenarioOperation
            { op = "slot_snapshot", domain = "local", slot = 1, source_offsets = new[] { offset } };
        private static ScenarioOperation Write(uint value) => new ScenarioOperation
            { op = "slot_write", domain = "local", slot = 1, value = Constant(value) };
        private static ScenarioOperation Call(ScenarioObjectIr obj, int selector, int offset) => new ScenarioOperation
        {
            op = "dispatch_token64", target_route_high = obj.route.dispatch_route_high,
            target_route_low = obj.route.dispatch_route_low, entry_selector = selector,
            token_hex = "0x" + (obj.route.Key | (uint)selector).ToString("x16"), source_offsets = new[] { offset }
        };
        private static ScenarioBasicBlock Block(string label, ScenarioOperation[] operations, ScenarioExpression value) =>
            new ScenarioBasicBlock { label = label, operations = operations,
                state_out = new ScenarioBlockState { accumulator = value, condition_flag = Constant(0) },
                terminator = new ScenarioTerminator { op = "return", value = value } };
        private static void Require(bool value, string detail)
        {
            if (!value) throw new InvalidOperationException("Scenario local context: " + detail);
        }
    }
}
