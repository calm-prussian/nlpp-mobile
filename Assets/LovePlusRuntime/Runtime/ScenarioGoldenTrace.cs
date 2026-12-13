using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Records the platform-neutral ScenarioRuntime boundary in a format that can
    /// be compared with a trace captured from the original 3DS VM. The contract
    /// intentionally records VM push-order arguments and source-visible waits;
    /// it does not claim recovered logical parameter order.
    /// </summary>
    public sealed class ScenarioGoldenTraceRecorder : IDisposable
    {
        public const string Schema = "loveplus-golden-trace-v1";

        private readonly ScenarioRuntime runtime;
        private readonly ScenarioGameState gameState;
        private readonly JObject document;
        private readonly JObject scenario;
        private readonly JArray events;
        private readonly uint[] initialGlobals;
        private readonly IReadOnlyDictionary<uint, uint> initialBitFlags;
        private readonly IReadOnlyDictionary<uint, byte> initialU8Flags;
        private JObject activeNativeCall;
        private bool disposed;

        public ScenarioGoldenTraceRecorder(
            ScenarioRuntime runtime,
            string sceneId,
            string sourceKind = "unity_runtime",
            string sourceBuild = null)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            gameState = runtime.GameState;
            initialGlobals = gameState.SnapshotGlobals();
            initialBitFlags = gameState.SnapshotBitFlags();
            initialU8Flags = gameState.SnapshotU8Flags();
            events = new JArray();
            scenario = new JObject
            {
                ["scene_id"] = sceneId ?? string.Empty,
                ["object_index"] = -1,
                ["entry_selector"] = -1,
                ["arguments"] = new JArray()
            };
            document = new JObject
            {
                ["schema"] = Schema,
                ["source"] = new JObject
                {
                    ["kind"] = sourceKind,
                    ["implementation"] = "LovePlus.Scenario.ScenarioRuntime",
                    ["build"] = sourceBuild ?? string.Empty,
                    ["evidence"] = "executed"
                },
                ["contract"] = new JObject
                {
                    ["integer_width_bits"] = 32,
                    ["argument_order"] = "vm_push_order",
                    ["waits"] = "explicit_suspend_resume_events",
                    ["state"] = "initial_to_final_deltas"
                },
                ["scenario"] = scenario,
                ["events"] = events
            };

            runtime.ExecutionStarted += OnExecutionStarted;
            runtime.NativeCommandStarted += OnNativeCommandStarted;
            runtime.NativeCommandExecuted += OnNativeCommandExecuted;
            runtime.NativeCommandFailed += OnNativeCommandFailed;
            runtime.ExecutionResumed += OnExecutionResumed;
            runtime.ExecutionCompleted += OnExecutionCompleted;
            runtime.ExecutionFaulted += OnExecutionFaulted;
        }

        public JObject Document => (JObject)document.DeepClone();

        public string ToJson() => document.ToString(Formatting.Indented) + "\n";

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            runtime.ExecutionStarted -= OnExecutionStarted;
            runtime.NativeCommandStarted -= OnNativeCommandStarted;
            runtime.NativeCommandExecuted -= OnNativeCommandExecuted;
            runtime.NativeCommandFailed -= OnNativeCommandFailed;
            runtime.ExecutionResumed -= OnExecutionResumed;
            runtime.ExecutionCompleted -= OnExecutionCompleted;
            runtime.ExecutionFaulted -= OnExecutionFaulted;
            disposed = true;
        }

        private void OnExecutionStarted(
            ScenarioObjectIr scenarioObject,
            int entrySelector,
            IReadOnlyList<uint> arguments)
        {
            scenario["object_index"] = scenarioObject.index;
            scenario["entry_selector"] = entrySelector;
            scenario["arguments"] = new JArray(arguments.Select(value => new JValue(value)));
            AppendEvent(new JObject
            {
                ["kind"] = "execution_start",
                ["object_index"] = scenarioObject.index,
                ["entry_selector"] = entrySelector,
                ["arguments"] = new JArray(arguments.Select(value => new JValue(value)))
            });
        }

        private void OnNativeCommandStarted(NativeCommandContext context)
        {
            if (activeNativeCall != null)
            {
                throw new InvalidOperationException("Golden Trace saw overlapping native calls.");
            }

            activeNativeCall = new JObject
            {
                ["kind"] = "native_call",
                ["block"] = runtime.CurrentBlockLabel ?? string.Empty,
                ["source_offset"] = FirstSourceOffset(context.Operation),
                ["function_id"] = context.Operation.function_id,
                ["function"] = context.Operation.function ?? string.Empty,
                ["arguments"] = new JArray(context.Arguments.Select(value => new JValue(value)))
            };
            AppendEvent(activeNativeCall);
        }

        private void OnNativeCommandExecuted(
            NativeCommandContext context,
            ScenarioCommandResult result)
        {
            RequireActiveNative(context);
            if (context.CompatibilityFallback != null)
            {
                activeNativeCall["compatibility_fallback"] = new JObject
                {
                    ["action"] = context.CompatibilityFallback.Action,
                    ["reason"] = context.CompatibilityFallback.Reason
                };
            }
            activeNativeCall["result"] = result.IsSuspended
                ? new JObject
                {
                    ["status"] = "suspended",
                    ["ticket"] = Ticket(result.Ticket)
                }
                : new JObject
                {
                    ["status"] = "completed",
                    ["return_value"] = result.ReturnValue
                };
            activeNativeCall = null;
        }

        private void OnNativeCommandFailed(NativeCommandContext context, Exception exception)
        {
            RequireActiveNative(context);
            activeNativeCall["result"] = new JObject
            {
                ["status"] = "faulted",
                ["error_type"] = exception.GetType().FullName,
                ["error"] = exception.Message
            };
            activeNativeCall = null;
        }

        private void OnExecutionResumed(ScenarioAsyncTicket ticket, uint returnValue)
        {
            AppendEvent(new JObject
            {
                ["kind"] = "resume",
                ["ticket"] = Ticket(ticket),
                ["return_value"] = returnValue
            });
        }

        private void OnExecutionCompleted(uint returnValue, int executedSteps)
        {
            AppendEvent(new JObject
            {
                ["kind"] = "execution_complete",
                ["return_value"] = returnValue,
                ["executed_steps"] = executedSteps
            });
            document["final"] = new JObject
            {
                ["status"] = "completed",
                ["return_value"] = returnValue,
                ["executed_steps"] = executedSteps,
                ["state_deltas"] = BuildStateDeltas()
            };
        }

        private void OnExecutionFaulted(Exception exception)
        {
            AppendEvent(new JObject
            {
                ["kind"] = "execution_fault",
                ["error_type"] = exception.GetType().FullName,
                ["error"] = exception.Message
            });
            document["final"] = new JObject
            {
                ["status"] = "faulted",
                ["error_type"] = exception.GetType().FullName,
                ["error"] = exception.Message,
                ["executed_steps"] = runtime.ExecutedSteps,
                ["state_deltas"] = BuildStateDeltas()
            };
        }

        private void AppendEvent(JObject value)
        {
            value.AddFirst(new JProperty("sequence", events.Count));
            events.Add(value);
        }

        private JArray BuildStateDeltas()
        {
            var deltas = new JArray();
            var finalGlobals = gameState.SnapshotGlobals();
            for (var slot = 0; slot < initialGlobals.Length; slot++)
            {
                if (initialGlobals[slot] != finalGlobals[slot])
                {
                    deltas.Add(StateDelta("global", slot, initialGlobals[slot], finalGlobals[slot]));
                }
            }

            var finalBitFlags = gameState.SnapshotBitFlags();
            foreach (var key in initialBitFlags.Keys.Union(finalBitFlags.Keys).OrderBy(value => value))
            {
                var before = initialBitFlags.TryGetValue(key, out var initialValue) ? initialValue : 0u;
                var after = finalBitFlags.TryGetValue(key, out var finalValue) ? finalValue : 0u;
                if (before != after)
                {
                    deltas.Add(StateDelta("bit_flag", key, before, after));
                }
            }

            var finalU8Flags = gameState.SnapshotU8Flags();
            foreach (var key in initialU8Flags.Keys.Union(finalU8Flags.Keys).OrderBy(value => value))
            {
                var before = initialU8Flags.TryGetValue(key, out var initialValue) ? initialValue : (byte)0;
                var after = finalU8Flags.TryGetValue(key, out var finalValue) ? finalValue : (byte)0;
                if (before != after)
                {
                    deltas.Add(StateDelta("u8_flag", key, before, after));
                }
            }
            return deltas;
        }

        private static JObject StateDelta(string domain, long key, uint before, uint after) =>
            new JObject
            {
                ["domain"] = domain,
                ["key"] = key,
                ["before"] = before,
                ["after"] = after
            };

        private static int FirstSourceOffset(ScenarioOperation operation) =>
            operation.source_offsets != null && operation.source_offsets.Length > 0
                ? operation.source_offsets[0]
                : -1;

        private static JObject Ticket(ScenarioAsyncTicket ticket) =>
            new JObject
            {
                ["kind"] = TicketKind(ticket.Kind),
                ["payload"] = ticket.Payload,
                ["label"] = ticket.Label
            };

        private static string TicketKind(ScenarioTicketKind kind)
        {
            switch (kind)
            {
                case ScenarioTicketKind.Timer: return "timer";
                case ScenarioTicketKind.Motion: return "motion";
                case ScenarioTicketKind.Dialogue: return "dialogue";
                case ScenarioTicketKind.Choice: return "choice";
                case ScenarioTicketKind.AllPresentation: return "all_presentation";
                case ScenarioTicketKind.Platform: return "platform";
                case ScenarioTicketKind.MiniGameScriptCall: return "minigame_script_call";
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }

        private void RequireActiveNative(NativeCommandContext context)
        {
            if (activeNativeCall == null ||
                (long)activeNativeCall["function_id"] != context.Operation.function_id)
            {
                throw new InvalidOperationException("Golden Trace native call completion does not match its start.");
            }
        }
    }
}
