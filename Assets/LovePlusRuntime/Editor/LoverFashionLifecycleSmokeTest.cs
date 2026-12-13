using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFashionLifecycleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var count = Verify(root);
            Debug.Log("LOVEPLUS_LOVER_FASHION_LIFECYCLE_OK: " + count +
                " native lifecycle/dispatcher cases; live appearance, unknown legacy history, duplicate clocks, persistence and isolation.");
        }

        public static int Verify(string root)
        {
            var count = VerifyNative(root);
            VerifyPersistenceAndLiveFlags();
            return count;
        }

        public static int VerifyNative(string root)
        {
            var rows = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "tools/data/lover_fashion_lifecycle_native.json")))["cases"];
            foreach (var row in rows)
            {
                var game = new ScenarioGameState();
                var history = new LovePlusLoverFashionHistory(game);
                history.InitializeNewSave();
                for (var i = 14; i >= 0; i--) history.Append(new LovePlusLoverDateStageRules.Clock
                { year = (uint)(2000 + i), month = 1, day = 2, weekday = 3, hour = 4, minute = 5, second = 6, millisecond = (ushort)i });
                var currentClock = new LovePlusLoverDateStageRules.Clock
                { year = 2012, month = 4, day = 15, weekday = 0, hour = 12, minute = 34, second = 56, millisecond = 789 };
                var scenePresent = true;
                var appearancePresent = true;
                var failCreation = false;
                var context = new LovePlusLoverFashionCheckContext(girl =>
                {
                    if (failCreation) throw new OutOfMemoryException("Explicit fixture allocation failure.");
                    return appearancePresent ? new LovePlusLoverFashionCheckAppearance(() => 10, () => 0x17) : null;
                }, () => scenePresent ? new[] { 6, 6, 6, 6 } : null, () => currentClock,
                    row["history"] != null && !(bool)row["history"] ? null : history, (byte?)row["replay"] ?? 0);
                context.Start(0);
                var action = (string)row["action"];
                var consumed = (int?)row["consumed"] ??
                    (action == "dispatcher-lifecycle" || action == "end-twice" ||
                     action == "replace-consumed-then-consume-end-same-date" || action == "allocation-fails-after-old-flush" ? 1 : 0);
                if (consumed != 0) context.Current.Consume(1);
                var commands = new NativeCommandRegistry(); context.Configure(commands);
                var vm = new ScenarioRuntime(game, commands);
                switch (action)
                {
                    case "start": context.Start(0); break;
                    case "end": context.End(); break;
                    case "owner-presence":
                        scenePresent = (bool)row["scene"]; appearancePresent = (bool)row["appearance"];
                        context.Start(0); break;
                    case "184": Invoke(vm, 184, row["vm_push_arguments"].ToObject<uint[]>()); break;
                    case "dispatcher-lifecycle": Invoke(vm, (int)row["native"], row["vm_push_arguments"].ToObject<uint[]>()); break;
                    case "end-twice": context.End(); context.End(); break;
                    case "replace-consumed-then-consume-end-same-date":
                        context.Start(0); context.Current.Consume(1); context.End(); break;
                    case "allocation-fails-after-old-flush":
                        failCreation = true;
                        try { context.Start(0); throw new InvalidOperationException("Creation failure was lost."); }
                        catch (OutOfMemoryException) { }
                        break;
                    default: throw new InvalidOperationException("Unknown native lifecycle fixture " + action);
                }
                var expected = row["after"];
                Require((context.Current != null) == ((uint)expected["owner"] != 0), "Fashion owner lifecycle differs: " + action);
                if (context.Current != null)
                {
                    var packed = (uint)expected["check"][6];
                    Require(context.Current.SelectableTypes == (byte)packed && context.Current.WasConsumed == ((packed & 0xff00) != 0),
                        "Fashion mask/consumption differs: " + row);
                }
                for (var i = 0; i < 15; i++)
                {
                    Require(history.TryRead(i, out var clock), "Known native history became unavailable.");
                    Require(Fields(clock).SequenceEqual(expected["queue"][i].ToObject<uint[]>()),
                        "Original timestamp FIFO differs: " + action + " index=" + i);
                }
                // Disposing a consumed stage without native189 has the same flush.
                if (context.Current != null && context.Current.WasConsumed && (byte?)row["replay"] == 0)
                    context.Dispose();
            }
            return rows.Count();
        }

        private static void VerifyPersistenceAndLiveFlags()
        {
            var live = new ScenarioGameState();
            var history = new LovePlusLoverFashionHistory(live);
            Require(!history.TryRead(0, out _) && !history.IsFullyKnown, "Legacy history was invented.");
            var flags = 1u;
            var first = new LovePlusLoverFashionCheckAppearance(() => 9, () => flags);
            var secondFlags = 16u;
            var second = new LovePlusLoverFashionCheckAppearance(() => -1, () => secondFlags);
            var selected = first;
            var timestamp = new LovePlusLoverDateStageRules.Clock
            { year = uint.MaxValue, month = 255, day = 254, weekday = 253, hour = 252, minute = 251, second = 250, millisecond = ushort.MaxValue };
            var context = new LovePlusLoverFashionCheckContext(_ => selected, () => new[] { 6, 6, 6, 6 }, () => timestamp, history);
            var commands = new NativeCommandRegistry(); context.Configure(commands);
            var vm = new ScenarioRuntime(live, commands);
            Invoke(vm, 182, 0);
            Require(Invoke(vm, 185) == 1, "Initial appearance flags missing.");
            flags = 4;
            selected = second;
            Require(Invoke(vm, 185) == 0 && Invoke(vm, 193) == 1,
                "Check froze flags or changed its captured appearance owner before182.");
            Invoke(vm, 184, 1, 2);
            Require(Invoke(vm, 183) == 5, "184 must consume last VM push.");
            Invoke(vm, 182, 0);
            Require(Invoke(vm, 187) == 1 && Invoke(vm, 183) == 3 && history.KnownMask == 1,
                "Replacement failed to flush old check/read the new appearance.");
            secondFlags = 0;
            Require(Invoke(vm, 187) == 0, "Replacement queries captured stale check.");
            Invoke(vm, 184, 1); context.Dispose(); context.Dispose();
            Require(Invoke(vm, 183) == 0 && Invoke(vm, 187) == 0 && history.KnownMask == 3,
                "Repeated teardown double-counted or retained singleton state.");
            var copy = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                JsonConvert.SerializeObject(live.CaptureSnapshot())));
            var copied = new LovePlusLoverFashionHistory(copy);
            for (var i = 0; i < 2; i++)
                Require(copied.TryRead(i, out var clock) && Fields(clock).SequenceEqual(Fields(timestamp)), "Raw invalid clock was normalized/lost.");
            Require(!copied.TryRead(2, out _), "Copy fabricated unknown legacy tail.");
            for (var i = 0; i < 20; i++) copied.Append(new LovePlusLoverDateStageRules.Clock { year = (uint)i });
            Require(copied.IsFullyKnown && copied.TryRead(14, out var oldest) && oldest.year == 5 && history.KnownMask == 3,
                "FIFO capacity or transaction isolation differs.");
            var absent = new LovePlusLoverFashionCheckContext(_ => first, () => null, () => timestamp);
            absent.Start(0); Require(absent.Current.SelectableTypes == 0 && !absent.Current.WasConsumed, "Missing scene fabricated abilities.");
        }

        private static uint[] Fields(LovePlusLoverDateStageRules.Clock clock) => new[]
        { clock.year, clock.month, clock.day, clock.weekday, clock.hour, clock.minute, clock.second, clock.millisecond };

        private static uint Invoke(ScenarioRuntime runtime, int id, params uint[] arguments)
        {
            var operation = new ScenarioOperation
            {
                op = "call_native", function_id = id, argument_count = arguments.Length, source_offsets = new[] { 0, 1 },
                arguments = arguments.Select((value, index) => new ScenarioArgument
                { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
            };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            var status = runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { operation },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            });
            Require(status == ScenarioRuntimeStatus.Completed, "Fashion command failed: " + runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
