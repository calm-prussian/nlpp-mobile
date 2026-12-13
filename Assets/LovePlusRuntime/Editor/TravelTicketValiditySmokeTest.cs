using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TravelTicketValiditySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/travel_ticket_calendar_native.json"));
            var state = new ScenarioGameState();
            var count = 0;
            using (var output = new MemoryStream())
            using (var writer = new BinaryWriter(output))
            {
                for (var clock = new DateTime(1900, 1, 1); clock.Year < 2190; clock = clock.AddDays(1))
                {
                    foreach (var flag in new uint[] { 0x0400088a, 0x0400088b, 0x0400088c }) state.WriteU8Flag(flag, 77);
                    LovePlusTravelTicketValidity.Apply(state, clock);
                    writer.Write((ushort)clock.Year); writer.Write((byte)clock.Month); writer.Write((byte)clock.Day);
                    writer.Write((byte)state.ReadU8Flag(0x0400088a)); writer.Write((byte)state.ReadU8Flag(0x0400088b)); writer.Write((byte)state.ReadU8Flag(0x0400088c));
                    count++;
                }
                using (var sha = SHA256.Create()) Need(BitConverter.ToString(sha.ComputeHash(output.ToArray())).Replace("-", "").ToLowerInvariant() ==
                    (string)fixture["daily_output_sha256"], "Full daily original ticket writer output differs.");
            }
            var guards = JObject.Parse(File.ReadAllText("tools/data/travel_ticket_opcode_guards.json"))["rows"];
            foreach (var row in guards)
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusTravelTicketValidity.Configure(commands, () => (bool)row["process"] ? new DateTime(2026, 4, 1) : (DateTime?)null,
                    (byte)row["replay"], (bool)row["calendar"], (bool)row["bank"]);
                foreach (var flag in new uint[] { 0x0400088a, 0x0400088b, 0x0400088c }) state.WriteU8Flag(flag, 77);
                var runtime = Execute(state, commands, row["arguments"].Values<uint>().ToArray());
                Need(runtime.ReturnValue == (uint)row["result"] && state.ReadU8Flag(0x0400088a) == 77 &&
                    state.ReadU8Flag(0x0400088b) == 77 && state.ReadU8Flag(0x0400088c) == 77, "Original1119 absence/replay guard differs.");
            }
            var reads = JObject.Parse(File.ReadAllText("tools/data/travel_ticket_expiry_native.json"))["rows"];
            foreach (var row in reads)
            {
                var stored = row["stored"].Values<uint>().ToArray();
                for (var index = 0; index < 3; index++) state.WriteU8Flag(0x0400088a + (uint)index, stored[index]);
                Need(LovePlusTravelTicketValidity.Evaluate(state, DateTime.Parse((string)row["date"]), (uint)row["argument"], (short)row["operand"]) ==
                    (bool)row["result"], "Original299 expiry query differs: " + row);
            }
            foreach (byte replay in new byte[] { 0, 2 })
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusTravelTicketValidity.Configure(commands, () => new DateTime(2026, 4, 1), replay);
                var beforeRandom = state.CaptureRandomState();
                Need(Execute(state, commands, new uint[] { 7, 8, 9 }).ReturnValue == 3, "1119 did not retain its arity.");
                var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(state.CaptureSnapshot())));
                Need(restored.ReadU8Flag(0x0400088a) == 26 && restored.ReadU8Flag(0x0400088b) == 4 && restored.ReadU8Flag(0x0400088c) == 20 &&
                    state.CaptureRandomState().SequenceEqual(beforeRandom), "Ticket producer/save/RNG differs.");
                Need(!LovePlusTravelTicketValidity.Evaluate(restored, new DateTime(2026, 4, 19), 1, 0) &&
                    LovePlusTravelTicketValidity.Evaluate(restored, new DateTime(2026, 4, 20), 1, 0), "Expiry day boundary differs after save.");
            }
            Debug.Log("TRAVEL_TICKET_VALIDITY_OK daily=" + count + " guards=66 expiry=162 + actual writer/save/replay/RNG");
        }
        private static ScenarioRuntime Execute(ScenarioGameState state, NativeCommandRegistry commands, uint[] arguments)
        {
            var runtime = new ScenarioRuntime(state, commands);
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            runtime.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation {
                    op = "call_native", function_id = 1119, argument_count = arguments.Length, source_offsets = new[] { 0, 1 },
                    arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index,
                        value = new ScenarioExpression { kind = "constant", value = value } }).ToArray() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } });
            Need(runtime.Status == ScenarioRuntimeStatus.Completed, "1119 VM failed: " + runtime.Error);
            return runtime;
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
