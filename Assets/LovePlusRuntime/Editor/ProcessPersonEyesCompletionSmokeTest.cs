using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original full baseline oracle, real VM ownership/driver,
    /// and all nine retail912 query CFG suffixes. A controlled wait prelude
    /// admits actual Process ticks before the untouched query/branch blocks;
    /// it is not a claim of naturally entering the whole912 parent activity.
    /// Presentation/audio terminals are explicit;961 and76 are production.</summary>
    public static class ProcessPersonEyesCompletionSmokeTest
    {
        private const string OriginalCode = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int checks;
        private static readonly DateTime Clock = new DateTime(2026, 11, 16, 12, 0, 0);
        private static readonly string[][] Sources =
        {
            new[] { "a912", "2d6f283283a246fd0937b3ccf3b1ef3ccba86e9cb1c8e89b22d332b64fb0e32c", "c332148e9c051d4d70bff8fb142b8750ee874817e9631b8495f42a5efcc8476b" },
            new[] { "k912", "feb426cae105e3dcb84b24a186f80bec10e5ca68ba1c2f471b81ac2bdea1309b", "f5204a8b1dd86d9fad35a59cfae13f9681f7042c865b9d551f04f064c1f9657f" },
            new[] { "t912", "7a9cd4801b78e872754389c83e3dddab17bad82d4eddc42fc4bdce37c16999ee", "eaff44cb85179b6233afed7397d3d7940d7d6d61633332e625946f480528074e" },
            new[] { "a104", "f0132d1afc9ebe5053d7fd2a022e9d284f69c6aa12efacc9abd44f98953fcf13", "65da2932434a8b22c2ae1f16de608a13ced261fe5c56f7eca94f0f2e7f8f48a9" },
            new[] { "k104", "1d14be115923a777bc528098657becc9d6d38a7c4f2e89b0bea0867afab6adea", "82a735efbbd9e0084321a73b253a06c71c27108d2bf9e1cf752610872ab4cb8c" },
            new[] { "t104", "8dade7110c8f5c23df19818d46f2217d8aacaf40961e20d694f904b5345ee9fd", "86ad39bfd4a01393ccf82d0929539198305d2306920766b3f768bb94bb09b405" }
        };

        public static void RunFromCommandLine()
        {
            var previous = Directory.GetCurrentDirectory();
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                Directory.SetCurrentDirectory(root);
                Need(Digest(File.ReadAllBytes("extracted/partition0/exefs/code.bin")) == OriginalCode, "Original code identity.");
                Debug.Log(ProcessPersonEyesSmokeTest.RunChecks());
                Debug.Log(ProcessPersonEyesCommandSmokeTest.RunChecks());
                VerifyLegacyHomeScene(root);
                VerifyEnvironment();
                VerifyRetailSuffixes(root);
                Debug.Log("LOVEPLUS_PROCESS_PERSON_EYES_COMPLETION_PASS checks=" + checks +
                    " baseline5309/retail9-sites27-suffixes/original-branch-leaves; no-device-claim");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { Directory.SetCurrentDirectory(previous); }
        }

        private static void VerifyLegacyHomeScene(string root)
        {
            // Run the same route and background command that faulted on Android.
            var path = Path.Combine(root, "build/LovePlusContentFull/v1/scenarios/script/p011.scenario.json.gz");
            var bytes = File.ReadAllBytes(path);
            Need(Digest(bytes) == "aeef225ee09fd5e57122f9cabaa97d8423457a898adb1275994a5dfc284b983e", "Formal p011 IR changed.");
            using var memory = new MemoryStream(bytes);
            using var gzip = new GZipStream(memory, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            var scene = ScenarioIrDocument.FromJson(reader.ReadToEnd()).RequireObject(72);
            var savePath = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_LEGACY_HOME_SAVE");
            var save = string.IsNullOrWhiteSpace(savePath) ? null : LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Deserialize(File.ReadAllText(savePath)));
            var state = save?.ScenarioState ?? new ScenarioGameState();
            var map = new LovePlusDownloadedSpotEventState(state);
            Need(!map.TryReadAudioScheduleContext(5, out _), "Regression fixture must lack the downloaded section3 source.");
            LovePlusSpotScheduleContext ReadMap(int target) => map.TryReadAudioScheduleContext(target, out var context)
                ? context : throw new NotSupportedException("The installed audio Map has no complete observed section3 source.");

            var background = new ScriptBackground();
            var dispatch = new Dispatch();
            var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null, background: background), dispatch)
            { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            vm.BindScriptClock(Clock);
            LovePlusSharedFlagProcessOwners.BindState(vm, 0, 0, null, counterPresent: false);
            LovePlusProcessPersonEyesCommands.Bind(vm, new LovePlusProcessPersonEyesCommands.Inputs
            {
                HardwareClock = () => Clock, MonotonicNanoseconds = () => 0,
                ProcessClock = () => vm.ScriptInputClock,
                ResolveBaseline = (spot, clock) => LovePlusRenewalEnvironment.ResolveProcessPersonEyes(spot, clock, _ => false, false, ReadMap),
                ReadRenewalValue = () => null
            });
            var audio = NativeAudioVolumeSmokeTest.Document();
            LovePlusAudioProcessCommands.Bind(vm, new LovePlusAudioProcessCommands.Inputs
            {
                Document = audio, Relationship = save?.Progression.LoverMode, ContextMode = () => 0,
                Clock = () => vm.ScriptInputClock, ScheduleClock = () => Clock,
                ScheduleContext = _ => throw new InvalidOperationException("The p011 room audio must not query the downloaded schedule.")
            });
            var status = vm.Start(scene);
            for (var i = 0; i < 8 && status == ScenarioRuntimeStatus.Suspended; i++)
                status = vm.Resume(vm.PendingTicket);
            Need(status == ScenarioRuntimeStatus.Completed && dispatch.Count == 1, "Legacy Home p011 stopped: " + vm.Error);
            var eyes = LovePlusProcessPersonEyesCommands.ForProcess(vm);
            Need(eyes.Background == 489 && eyes.Baseline == 0, "p011 did not publish the fixed indoor baseline.");
            Need(!map.TryReadAudioScheduleContext(5, out _), "Script manufactured missing section3 data.");
            Debug.Log("LOVEPLUS_LEGACY_HOME_P011_PASS: command55, command24 and scene dispatch completed");
        }

        private sealed class ScriptBackground : IScenarioBackgroundSink, IScenarioOriginalBackgroundIdentitySource
        {
            public int CurrentRawBackground { get; private set; }
            public int CurrentBackgroundOverride => CurrentRawBackground;
            public void SetBackground(uint selector, uint optionMask0, uint optionMask1) => CurrentRawBackground = (int)selector;
        }

        private static void VerifyEnvironment()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/process-person-eyes-host-native.json"));
            Need((string)proof["code_sha256"] == OriginalCode, "Host original code identity.");
            var count = 0;
            foreach (var row in proof["baseline"]["cases"])
            {
                var background = (int)row[0];
                var date = DateTime.Parse((string)row[1], CultureInfo.InvariantCulture).Date.AddHours((int)row[2]);
                var query = (int)row[3];
                var source = row[4];
                LovePlusSpotScheduleContext ReadMap(int root)
                {
                    if (source.Type == JTokenType.Null) return new LovePlusSpotScheduleContext(-1, 3);
                    var first = source["rows"].FirstOrDefault(pair => (int)pair[0] == root);
                    return new LovePlusSpotScheduleContext((int)source["locked"], first == null ? 3 : (int)first[1]);
                }
                Need(LovePlusRenewalEnvironment.ResolveProcessPersonEyes(background, date, q => q == query,
                    query == 999, ReadMap) == (int)row[5], "Real3645f0 baseline mismatch: " + row);
                count++;
            }
            Need(count == 5309, "Full baseline oracle coverage changed.");
            //The original wrapper is exhaustively checked by the Python
            //oracle; retain every signed16 run, including literal overrides.
            foreach (var run in proof["roots"]["runs"])
                for (var background = (int)run["start"]; background <= (int)run["end"]; background++)
                {
                    var expected = (int)run["root"];
                    if (background >= 36 && background <= 45 || background >= 221 && background <= 224 ||
                        background >= 483 && background <= 485) expected = 6;
                    else if (background >= 168 && background <= 169 || background >= 219 && background <= 220 || background == 489) expected = 5;
                    Need(LovePlusRenewalEnvironment.ProcessPersonEyesRoot(background) == expected, "Full signed16 SpotParam root: " + background);
                }
            Debug.Log("LOVEPLUS_PROCESS_PERSON_EYES_ENVIRONMENT_PASS cases=" + count + " roots=65536 programme-comparison=14days");
        }

        private static void VerifyRetailSuffixes(string root)
        {
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            if (string.IsNullOrWhiteSpace(content)) content = Path.Combine(root, "build/LovePlusContentFull/v1");
            var declared = JObject.Parse(File.ReadAllText(Path.Combine(content, "catalog.json")))["packages"]
                .SelectMany(package => package["files"]).ToDictionary(row => (string)row["path"]);
            var documents = new Dictionary<string, ScenarioIrDocument>();
            var scripts = new ScenarioScriptCatalog();
            foreach (var source in Sources)
            {
                Need(Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/romfs/script/bin/script", source[0] + ".sbin2"))) == source[1],
                    "Formal SBN changed: " + source[0]);
                var relative = "scenarios/script/" + source[0] + ".scenario.json.gz";
                var bytes = File.ReadAllBytes(Path.Combine(content, relative));
                Need(Digest(bytes) == source[2] && (string)declared[relative]["sha256"] == source[2] && bytes.Length == (int)declared[relative]["size"],
                    "Formal IR/catalog identity: " + source[0]);
                using var memory = new MemoryStream(bytes);
                using var gzip = new GZipStream(memory, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + source[0] + ".sbin2", StringComparison.Ordinal), "Non-formal source.");
                documents.Add(source[0], document); scripts.Add(document);
            }
            var names = documents.SelectMany(pair => pair.Value.objects.Select(obj => (Token: obj.route.Key, Name: pair.Key)))
                .ToDictionary(pair => pair.Token, pair => pair.Name);
            var sites = 0;
            foreach (var prefix in new[] { "a", "k", "t" })
            {
                var document = documents[prefix + "912"];
                var actualSites = document.objects.SelectMany(obj => obj.blocks.SelectMany(block => block.operations)
                    .Where(op => op.op == "call_native" && op.function_id == 961).Select(op => obj.index)).ToArray();
                Need(actualSites.SequenceEqual(new[] { 59, 60, 61 }), "Formal961 sites changed.");
                foreach (var index in actualSites)
                foreach (var desired in new[] { 0u, 3u, 4u })
                {
                    var original = document.RequireObject(index);
                    var queryBlock = original.blocks.Single(block => block.operations.Any(op => op.op == "call_native" && op.function_id == 961));
                    var query = queryBlock.operations.Single(op => op.op == "call_native" && op.function_id == 961);
                    Need(query.argument_count == 0 && query.source_offsets[0] == (prefix == "a" ? 0x3e0 : 0x3a0), "Formal query offset/arity changed.");
                    var fixture = new ScenarioObjectIr
                    {
                        index = original.index, route = original.route, local_storage_size = original.local_storage_size,
                        entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "controlled-eye-wait" } },
                        blocks = new[] { new ScenarioBasicBlock
                        {
                            label = "controlled-eye-wait", offset = -100,
                            operations = new[] { new ScenarioOperation { op = "call_native", function_id = 65000,
                                argument_count = 0, arguments = Array.Empty<ScenarioArgument>(), source_offsets = new[] { -100 } } },
                            state_out = new ScenarioBlockState
                            {
                                accumulator = new ScenarioExpression { kind = "constant", value = new JValue(0L) },
                                condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0L) }
                            },
                            terminator = new ScenarioTerminator { op = "jump", target = queryBlock.label }
                        }}.Concat(original.blocks).ToArray()
                    };
                    var state = new ScenarioGameState();
                    var sharedBefore = state.CaptureRandomState();
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    foreach (var terminal in new uint[] { 1, 5, 20, 50, 52, 53, 54, 215, 592, 596 })
                        commands.Register(terminal, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                    commands.Register(65000, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Platform)));
                    var dispatch = new Dispatch();
                    var runtime = new ScenarioRuntime(state, commands, dispatch, scripts)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
                    runtime.BindScriptClock(Clock);
                    LovePlusSharedFlagProcessOwners.BindState(runtime, 0, 0, null, counterPresent: false);
                    long now = 0;
                    double renewalNow = 0;
                    var eyes = new LovePlusRenewalPersonEyes(); eyes.SelectTutorial();
                    LovePlusProcessPersonEyesCommands.Bind(runtime, new LovePlusProcessPersonEyesCommands.Inputs
                    {
                        TickEnabled = true, HardwareClock = () => Clock, MonotonicNanoseconds = () => now,
                        ProcessClock = () => runtime.ScriptInputClock, ResolveBaseline = (_, __) => throw new InvalidOperationException("No background writer in this suffix."),
                        ReadRenewalValue = () => eyes.Read(renewalNow)
                    });
                    var calls = new List<(string Name, int Object)>();
                    var queries = 0;
                    runtime.ScriptCallStarted += (_, target) => calls.Add((names[target.route.Key], target.index));
                    runtime.NativeCommandExecuted += (context, result) =>
                    {
                        if (context.Operation.function_id != 961) return;
                        queries++;
                        Need(result.ReturnValue == desired, "Production961 read did not preserve actual producer cache.");
                    };
                    Need(runtime.Start(fixture) == ScenarioRuntimeStatus.Suspended, "Controlled prelude did not suspend.");
                    var attempts = 0;
                    do
                    {
                        now += 1000000000; renewalNow += 1;
                        LovePlusProcessPersonEyesCommands.Tick(runtime);
                    }
                    while (LovePlusProcessPersonEyesCommands.ForProcess(runtime).Value != desired && attempts++ < 120);
                    Need(attempts < 120, "Actual Renewal producer did not reach the requested branch sample.");
                    Need(runtime.Resume(runtime.PendingTicket) == ScenarioRuntimeStatus.Completed, "Retail query suffix failed: " + runtime.Error);
                    var leaf = (desired == 3 ? 79 : desired == 4 ? 82 : 76) + index - 59;
                    Need(queries == 1 && calls.Count == 1 && calls[0] == (prefix + "104", leaf) && dispatch.Count > 0,
                        "Original query/CFG picked the wrong dialogue leaf: " + prefix + index + " value=" + desired +
                        " queries=" + queries + " calls=" + string.Join(",", calls) + " dispatches=" + dispatch.Count);
                    Need(state.ReadGlobal(3) == (desired == 3 || desired == 4 ? 1u : 0u), "Original refusal branch flag.");
                    var recorded = documents[prefix + "104"].RequireObject(leaf).blocks.SelectMany(block => block.operations)
                        .Single(operation => operation.op == "call_native" && operation.function_id == 76);
                    Need(state.ReadBitFlag((uint)recorded.arguments.Last().value.value) == 1, "Production76 leaf history write was bypassed.");
                    Need(sharedBefore.SequenceEqual(state.CaptureRandomState()), "Person eyes consumed the shared game RNG.");
                    LovePlusProcessPersonEyesCommands.Retire(runtime);
                    sites++;
                }
            }
            Need(sites == 27, "Nine sites times three branches were not all executed.");
            Debug.Log("LOVEPLUS_PROCESS_PERSON_EYES_RETAIL_PASS sites=9 suffixes=" + sites + " leaves76..84");
        }

        private sealed class Dispatch : IScenarioDispatchHandler
        {
            public int Count;
            public ScenarioCommandResult Execute(ScenarioRuntime runtime, ScenarioOperation operation)
            {
                Count++;
                return ScenarioCommandResult.Completed();
            }
        }
        private static string Digest(byte[] value)
        { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(value)).Replace("-", "").ToLowerInvariant(); }
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
