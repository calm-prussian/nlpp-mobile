using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class TravelMemorialPresentSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("build/travel-memorial-20261112/native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong original memorial evidence.");
            var checks = 1;
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState(); state.WriteNativeValue(1117, 99); state.WriteNativeValue(1118, 98);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            foreach (var row in proof["setters"])
            {
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                process.SetMemorialPresent((uint)row["initial"]);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = (bool)row["process"] ? process : null };
                Need(Execute(vm, Call(1117, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"] &&
                    process.MemorialPresentId == (ushort)row["stored"], "1117 differs from complete original opcode."); checks++;
            }
            foreach (var row in proof["queries"])
            {
                // FFFF is an explicit original memory fixture, not a value the
                // real1117 producer can create. Exercise all produced inputs.
                if ((uint)row["initial"] > 512) continue;
                using var reader = Reader((byte)row["enabled"], row["presents"].Values<ushort>().ToArray());
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"],
                    archiveReplay: (bool)row["archive"] ? reader : null);
                process.SetMemorialPresent((uint)row["initial"]);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true, LoverScriptProcess = process };
                process.Configure(commands);
                for (var i = 0; i < (int)row["present_cursor"]; i++) Execute(vm, Call(1000, 3));
                var input = LovePlusLoverTravelInputRecorder.FromRecordedBytes(row["bytes"].Values<byte>().ToArray());
                if ((bool)row["legacy"]) process.BindTravelInputArchive(input);
                Need(Execute(vm, Call(1118, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "1118 native prefetch/Trip query value differs: " + row); checks++;
                Need(input.ReadCursor == (int)row["next_byte"] && input.Capture().SequenceEqual(row["recorded"].Values<byte>()),
                    "Trip u16 recording/read cursor differs from original."); checks++;
                if ((byte)row["replay"] == 1 && (bool)row["archive"] && (byte)row["enabled"] != 0)
                {
                    var next = (int)row["next_present"];
                    var expected = next < 4 ? row["presents"].Values<uint>().ElementAt(next) : 0u;
                    Need(Execute(vm, Call(1000, 3)) == expected, "1118 did not share the existing1000 present cursor."); checks++;
                }
            }
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Memorial query/setter wrote native/save/RNG keys."); checks++;
            var live = new LovePlusLoverScriptProcessState();
            Need(live.MemorialPresentId == 464, "New Process lost its original no-memorial value."); checks++;
            var current = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true, LoverScriptProcess = live };
            var first = new LovePlusLoverTravelInputRecorder(); var second = new LovePlusLoverTravelInputRecorder();
            live.BindTravelInputArchive(first); live.BindTravelInputArchive(second); live.ReleaseTravelInputArchive(first);
            Execute(current, Call(1117, 4)); Need(Execute(current, Call(1118, 3)) == 4 && first.Count == 0 && second.Capture().SequenceEqual(new byte[] { 4, 0 }),
                "Retiring an old Trip archive detached the replacement owner."); checks++;
            live.ReleaseTravelInputArchive(second); Execute(current, Call(1118, 3));
            Need(second.Count == 2, "Released Trip record kept receiving query words."); checks++;
            var fresh = new ScenarioRuntime(state, commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState(), RejectGenericPortableCommands = true };
            Need(Execute(fresh, Call(1118, 3)) == 464, "A new Process inherited another memorial ID."); checks++;
            var missing = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            try { Execute(missing, Call(1118, 3)); throw new InvalidOperationException("Missing Process was fabricated."); }
            catch (InvalidOperationException error) when (error.InnerException is NotSupportedException) { checks++; }
            Debug.Log("LOVEPLUS_TRAVEL_MEMORIAL_PASS checks=" + checks +
                " opcode1117; produced1118 states; shared prefetch; Trip capacity/tail/read; isolation; no UI; device=0");
        }

        // Called by the existing real travel fixture after preparation/OpenHome.
        // It uses a separate Resume clone, actual due token and private gift
        // owner. No fabricated original script completion is published.
        public static int VerifyTravelOwner(LovePlusLoverTravelSession source, LovePlusFriendConditionDatabase database, DateTime clock)
        {
            var baseline = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(source.Progression,
                source.State, 1, DateTimeOffset.UnixEpoch, source.Story));
            using var session = LovePlusLoverTravelSession.Resume(source.State, source.Progression, source.Story, clock, database);
            session.OpenHome(clock);
            var due = clock.Date.AddSeconds(session.Queue.Entries[0].DueSeconds);
            if (due < clock) due = clock;
            var token = session.DueToken(due);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            session.ConfigureMemorialCommands(commands, due);
            var vm = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
            session.BindScript(vm, token, due);
            var travelFashionBefore = JsonConvert.SerializeObject(session.State.CaptureSnapshot());
            Need(Execute(vm, Call(195, (uint)session.Progression.LoverMode.GirlId)) ==
                ((session.HomeOutfit.Coordinate.ChangeFlags >> 3) & 1),
                "Travel195 did not read its actual TripHome coordinate owner.");
            Need(JsonConvert.SerializeObject(session.State.CaptureSnapshot()) == travelFashionBefore,
                "Travel195 changed the private player or random stream.");
            session.Progression.LoverMode.Inventory.RecordPurchase(4, due.Year, due.Month, due.Day);
            LovePlusLoverGiftSelection selected = null;
            var shown = 0;
            ScenarioCommandResult Show()
            {
                shown++;
                selected = new LovePlusLoverGiftSelection(session.State, session.Progression.LoverMode.Inventory);
                return ScenarioCommandResult.Completed(0);
            }
            session.ConfigureMemorialGiftSelection(commands, due, Show, Show);
            Need(Execute(vm, Call(997)) == LovePlusLoverGiftSession.GiftCandidates(session.Progression.LoverMode.Inventory).Count,
                "Travel997 did not use the actual private inventory filter.");
            session.State.WriteGlobal(0, 0x12345678); session.State.WriteGlobal(1, 0x23456789);
            Execute(vm, Call(968));
            Need(shown == 1 && selected != null && selected.Submit(4) &&
                session.State.ReadGlobal(0) == 0x12345678, "Travel968 did not defer confirmed output to its real child poll.");
            Need(selected.Poll() && session.State.ReadGlobal(0) == 4 && session.State.ReadGlobal(1) == 0,
                "Travel968's actual selection child did not publish its confirmed item.");
            Execute(vm, Call(1117, session.State.ReadGlobal(0)));
            var item = Execute(vm, Call(1118, 3));
            Need(item == 4, "Actual Travel Process did not retain the selected memorial item.");
            Execute(vm, Call(351, item, (uint)session.Progression.LoverMode.GirlId));
            var inventory = session.Progression.LoverMode.Inventory;
            Need(!inventory.owned[4] && inventory.TryReadSecondaryOwned(4, out var given) && given &&
                inventory.TryReadGivenDate(4, out var date) && date == due.Date,
                "Travel351 did not publish actual item transfer/history in its transaction.");
            var saved = LovePlusSaveCodec.Capture(session.Progression, session.State, 1, DateTimeOffset.UnixEpoch, session.Story);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
            Need(restored.Progression.LoverMode.Inventory.TryReadSecondaryOwned(4, out var retained) && retained,
                "Memorial gift disappeared across save/load.");
            Execute(vm, Call(968));
            Need(selected.Submit(null) && selected.Poll() && session.State.ReadGlobal(1) == 1,
                "Travel968 cancellation did not retain its original result.");
            Execute(vm, Call(1117, session.State.ReadGlobal(1) == 1 ? 464u : session.State.ReadGlobal(0)));
            Need(Execute(vm, Call(1118, 3)) == 464, "Cancelled p089 selection leaked a previously chosen memorial item.");
            session.Dispose();
            try { Execute(vm, Call(195, (uint)session.Progression.LoverMode.GirlId)); throw new InvalidOperationException("Retired Travel Fashion owner accepted command."); }
            catch (InvalidOperationException error) when (error.InnerException is InvalidOperationException) { }
            try { Execute(vm, Call(351, item, (uint)session.Progression.LoverMode.GirlId)); throw new InvalidOperationException("Retired gift owner accepted command."); }
            catch (InvalidOperationException error) when (error.InnerException is InvalidOperationException) { }
            Need(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(source.Progression, source.State, 1,
                DateTimeOffset.UnixEpoch, source.Story)) == baseline, "Private Travel gift mutated its parent transaction.");
            Debug.Log("LOVEPLUS_TRAVEL_MEMORIAL_OWNER_PASS checks=13 actual997/968 child poll; private gift transfer/save/cancel; actual195 Fashion/read/retire; natural_scene=0");
            return 13;
        }

        private static LovePlusLoverDateArchiveReader Reader(byte enabled, ushort[] presents)
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); archive.BeginRecord();
            foreach (var value in presents) archive.AppendWord(value);
            for (var i = 0; i < 5; i++) archive.AppendWord(0);
            var result = new LovePlusLoverDateArchiveReader(archive);
            Need(result.Select(0, enabled), "Original archive prefetch fixture failed to select event0.");
            return result;
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
