using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScriptTextCommandCompletionSmokeTest
    {
        private static int checks, frames;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = frames = 0;
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes("extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb"));
            ItemFrames(text); CookingFrames(text); RichFrames(); BandFrames(text); Boundaries(text); RichLifecycle();
            VerifyActualDateReplayText(text);
            return "LOVEPLUS_SCRIPT_TEXT_COMMAND_COMPLETION_PASS checks=" + checks + " originalFrames=" + frames +
                " ItemMaster0-6/TRB/44slots/800-independent/1038-zero-ready-consume-root-cleanup/764-765-preserved; no-new-UI/no-device-claim";
        }
        private static JObject Proof(string name)
        {
            var value = JObject.Parse(File.ReadAllText("tools/data/" + name + ".json"));
            Need((string)value["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original code identity.");
            return value;
        }
        private static ScenarioRuntime Vm(out NativeCommandRegistry commands)
        {
            commands = LovePlusNativeCommands.CreateDefault(null);
            return new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
        }

        private static void ItemFrames(LovePlusFriendMailTextCatalog text)
        {
            var proof = Proof("item-name-text-native"); var vm = Vm(out _);
            var state = JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
            foreach (var metadata in proof["metadata"])
                Need(LovePlusItemNameTextMetadata.Capacity((byte)metadata["category"]) == (int)metadata["capacity"], "Original category capacity.");
            foreach (var row in proof["cases"].Concat(proof["boundaries"]).Concat(proof["variants"]))
            {
                var shape = (string)row["shape"]; var writes = 0; var reads = 0;
                using var bank = new LovePlusScriptTextBank(); bank.Write(37, "old-item");
                LovePlusItemNameTextCommands.Bind(vm, new LovePlusItemNameTextCommands.Inputs
                {
                    ProcessPresent = shape != "no_process", ItemMasterPresent = shape != "no_master",
                    CategoryPresent = _ => true, TextManagerPresent = shape != "no_text", OutputPresent = shape != "no_output",
                    CurrentGirl = () => (int)row["hidden"] != 0 ? -1 : (int)row["girl"],
                    ReadText = (category, item) => { reads++; return text.Resolve(category, item); },
                    SetSlot = (slot, value) => { writes++; bank.Write(slot, value); }
                });
                var args = new List<uint>();
                if (row["variant"].Type != JTokenType.Null) args.Add(unchecked((uint)(long)row["variant"]));
                args.Add((uint)row["item"]); args.Add((uint)row["category"]); args.Add((uint)row["slot"]);
                Need(Query(vm, 967, args.ToArray()) == (uint)row["result"], "Original967 argc: " + row);
                Need(writes == (int)row["writes"] && bank.TryRead(37, out var value) && value == Decode((string)row["valueHex"]),
                    "Original967 metadata/variant/text/output differs: " + row);
                if (shape == "no_text") Need(reads == 0, "Proved absent TextResource was read.");
                frames++;
            }
            foreach (var row in proof["arity"])
            { Need(Query(vm, 967, row["arguments"].Values<uint>().ToArray()) == (uint)row["result"], "Wrong-arity967 required an owner."); frames++; }
            Need(state == JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()), "Item names consumed inventory, saved flags or RNG.");
        }

        private static void CookingFrames(LovePlusFriendMailTextCatalog text)
        {
            var vm = Vm(out _);
            foreach (var row in Proof("cooking-string-native")["rows"])
            {
                var loads = new List<string>(); var labels = new List<string>();
                LovePlusLoverFoodTextCommands.Bind(vm, new LovePlusLoverFoodTextCommands.Inputs
                {
                    TextManagerPresent = true, OutputPresent = (bool)row["output"],
                    ReadText = (category, item) => { var value = text.Resolve(category, item); loads.Add(category + ":" + item + ":" + value); return value; },
                    SetSlot = (slot, value) => labels.Add(slot + ":" + value)
                });
                Need(Query(vm, 800, row["args"].Values<uint>().ToArray()) == (uint)row["result"], "Default800 argc.");
                Need(loads.SequenceEqual(row["loads"].Select(a => (int)a[0] + ":" + (int)a[1] + ":" + (string)a[2])) &&
                    labels.SequenceEqual(row["labels"].Select(a => (int)a[0] + ":" + (string)a[1])), "800 Process/FoodDraw/replay independence and fixed34.");
                frames++;
            }
        }

        private static void RichFrames()
        {
            var proof = Proof("process-rich-text-native");
            foreach (var row in proof["rows"])
            {
                var vm = Vm(out _); var walletReads = 0;
                LovePlusProcessRichTextCommands.Bind(vm, new LovePlusProcessRichTextCommands.Inputs
                {
                    ProcessPresent = (bool)row["process"], PlayerPresent = (bool)row["player"], WalletPresent = true,
                    ReadWallet = () => { walletReads++; return (int)row["wallet"]; }
                });
                var owner = LovePlusProcessRichTextCommands.ForProcess(vm);
                Need(Query(vm, 1038, row["arguments"].Values<uint>().ToArray()) == (uint)row["result"], "Original1038 argc.");
                var writes = (bool)row["process"] && row["arguments"].Any();
                if (writes)
                    Need(owner.Amount == Decode((string)row["after"]["amountHex"]) && owner.Balance == Decode((string)row["after"]["balanceHex"]) &&
                        owner.AmountReady && owner.BalanceReady, "Actual formatter/Player routing differs: " + row);
                else Need(owner == null || !owner.AmountReady && !owner.BalanceReady, "Wrong-arity/absent Process wrote rich strings.");
                Need(walletReads == (writes && (bool)row["player"] ? 1 : 0), "1038 read absent/unneeded Player wallet.");
                frames++;
            }
            foreach (var row in proof["consumption"])
            {
                var owner = new LovePlusProcessRichTextState(); owner.Prepare(123, 456);
                foreach (var field in new[] { "AmountReady", "BalanceReady" }.Select((name, index) => new { name, index }))
                    typeof(LovePlusProcessRichTextState).GetProperty(field.name, BindingFlags.Public | BindingFlags.Instance)
                        .SetValue(owner, (int)row["beforeReady"][field.index] != 0);
                owner.ConsumePending(out var amount, out var balance);
                Need((amount != null) == ((uint)row["amountPointer"] != 0) && (balance != null) == ((uint)row["balancePointer"] != 0) &&
                    owner.AmountReady == ((int)row["after"]["ready"][0] != 0) && owner.BalanceReady == ((int)row["after"]["ready"][1] != 0),
                    "Original popup's asymmetric ready consumption differs.");
                frames++;
            }
            var cleared = new LovePlusProcessRichTextState(); cleared.Prepare(123, 456); cleared.ClearReady();
            Need(cleared.Amount == Decode((string)proof["rootClear"]["amountHex"]) &&
                cleared.Balance == Decode((string)proof["rootClear"]["balanceHex"]) && !cleared.AmountReady && !cleared.BalanceReady,
                "Original admitted-root block should retain buffer bytes.");
            cleared.ClearReady(true);
            Need(cleared.Amount == Decode((string)proof["cleanup"]["amountHex"]) && cleared.Balance == Decode((string)proof["cleanup"]["balanceHex"]),
                "Original cleanup must clear both31-byte buffers.");
        }

        private static void BandFrames(LovePlusFriendMailTextCatalog text)
        {
            foreach (var row in Proof("script-band-native")["abi"]["rows"])
            {
                var shape = (string)row[1]; var vm = Vm(out _); var state = vm.GameState;
                state.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, 3);
                state.RestoreSharedBandSettings(new LovePlusSharedBandSettingsSnapshot { band = 1 });
                var flags = shape == "flags" || shape == "both" || shape.StartsWith("flag_");
                var settings = shape == "descriptor" || shape == "both" || shape.StartsWith("flag_");
                using var bank = new LovePlusScriptTextBank();
                using var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank);
                using var owner = new LovePlusLoverScriptTextCommands(vm, scope, text, shape != "no_process", true,
                    (byte)row[2], flags, settings, !shape.StartsWith("flag_"));
                bank.Write(31, "old-band"); vm.ScriptTextCommands = owner;
                Need(Query(vm, (int)row[0], row[3].Values<uint>().ToArray()) == (uint)row[4], "Original764/765 ABI.");
                Need(state.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == (uint)row[5] &&
                    state.SharedBandSettings.TryRead(out var band) && band == (byte)row[6], "Band U8/Shared precedence/write order.");
                Need(bank.TryRead(31, out var actual) && actual == ((int)row[7] == 0 ? "old-band" : text.Resolve(0x208, unchecked((byte)(uint)row[3].Last()))),
                    "Actual shared slot31 changed incorrectly.");
                frames++;
            }
        }

        private static void Boundaries(LovePlusFriendMailTextCatalog text)
        {
            var absent = Vm(out _);
            Need(Query(absent, 967, 0, 2, 37) == 3 && Query(absent, 1038, 1) == 1, "Default missing Process did not preserve argc.");
            absent.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Fault(absent, 967, 0, 2, 37); Fault(absent, 1038, 1);
            var vm = Vm(out _); var reads = 0; var writes = 0;
            var input = new LovePlusItemNameTextCommands.Inputs { ProcessPresent = true, ItemMasterPresent = true,
                CategoryPresent = _ => true, TextManagerPresent = true, OutputPresent = false, CurrentGirl = () => 1,
                ReadText = (_, __) => { reads++; return "name"; }, SetSlot = (_, __) => writes++ };
            LovePlusItemNameTextCommands.Bind(vm, input);
            Need(Query(vm, 967, 0, 2, 37) == 3 && reads == 1 && writes == 0, "Original TRB read must precede output absence.");
            input.OutputPresent = null;
            Need(Query(vm, 967, 0, 2, 44) == 3 && reads == 2, "Invalid slot should discard before requiring output presence.");
            Fault(vm, 967, 0, 2, 37); Need(reads == 3, "Unknown output skipped the earlier TRB read.");
            input.OutputPresent = true; input.CategoryPresent = _ => false; Fault(vm, 967, 0, 2, 37);
            input.CategoryPresent = _ => null; Fault(vm, 967, 0, 2, 37);
            input.CategoryPresent = _ => true; input.TextManagerPresent = false;
            Need(Query(vm, 967, 0, 2, 37) == 3 && writes == 1, "Zero-initialized name buffer should publish known empty text with no TextResource.");
            input.TextManagerPresent = true;
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(); Fault(vm, 967, 0, 2, 37);
            var food = Vm(out _);
            LovePlusLoverFoodTextCommands.Bind(food, new LovePlusLoverFoodTextCommands.Inputs { TextManagerPresent = true, OutputPresent = true,
                Catalog = text, SetSlot = (slot, value) => { Need(slot == 34 && value == text.Resolve(0x6300, 1), "800 actual shared34."); } });
            Need(Query(food, 800, 1) == 1, "Default800 still generic.");
            food.LoverScriptProcess = new LovePlusLoverScriptProcessState(); Fault(food, 800, 1);
        }

        private static void RichLifecycle()
        {
            var vm = Vm(out _); vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            var alive = true;
            var input = new LovePlusProcessRichTextCommands.Inputs { ProcessPresent = true, PlayerPresent = true, WalletPresent = true,
                ReadWallet = () => 456, Validate = () => { if (!alive) throw new ObjectDisposedException("rich-fixture"); } };
            LovePlusProcessRichTextCommands.Bind(vm, input);
            Need(Query(vm, 1038, 123) == 1, "Rich prepare.");
            var owner = LovePlusProcessRichTextCommands.ForProcess(vm);
            LovePlusProcessRichTextCommands.ConsumePending(vm, out var amount, out var balance);
            Need(amount == "123" && balance == "456" && !owner.AmountReady && !owner.BalanceReady, "1038 two ready buffers must be consumed once.");
            LovePlusProcessRichTextCommands.ConsumePending(vm, out amount, out balance);
            Need(amount == null && balance == null, "No-ready is NULL, not an invented empty string.");
            Need(Query(vm, 1038, 0) == 1, "Zero amount prepare.");
            LovePlusProcessRichTextCommands.ConsumePending(vm, out amount, out balance);
            Need(amount == string.Empty && balance == "456", "Ready zero must be empty, not NULL/ASCII zero.");
            Need(Query(vm, 1038, 123) == 1, "Prepare before successful root clear.");
            Need(Query(vm, 1038) == 0 && !owner.AmountReady && !owner.BalanceReady && owner.Amount == "123", "Admitted root clears readiness but retains bytes.");
            Need(Query(vm, 1038, 123) == 1, "Prepare before shared VM replacement.");
            var next = Vm(out _); next.LoverScriptProcess = vm.LoverScriptProcess;
            LovePlusProcessRichTextCommands.Bind(next, input);
            Need(ReferenceEquals(owner, LovePlusProcessRichTextCommands.ForProcess(next)), "Actual shared Process lost rich buffers across VMs.");
            LovePlusProcessRichTextCommands.Retire(vm);
            Need(owner.AmountReady && owner.Amount == "123", "Retiring old VM erased active shared Process buffers.");
            alive = false;
            LovePlusProcessRichTextCommands.Retire(next);
            Need(!owner.AmountReady && !owner.BalanceReady && owner.Amount == string.Empty && owner.Balance == string.Empty,
                "Cleanup must clear bytes without invoking already-retired host validation.");
            Fault(next, 1038, 123);
            Need(!owner.AmountReady && owner.Amount == string.Empty,
                "Starting a retired VM must fault at dispatch without reviving or clearing a replacement owner.");
            var fresh = Vm(out _); LovePlusProcessRichTextCommands.Bind(fresh, new LovePlusProcessRichTextCommands.Inputs
                { ProcessPresent = true, PlayerPresent = false });
            Need(Query(fresh, 1038, 1) == 1, "Absent Player should produce empty wallet0.");
            Fault(fresh, 1038, uint.MaxValue);
            Need(LovePlusProcessRichTextState.Format(0) == string.Empty && LovePlusProcessRichTextState.Format(int.MaxValue) == "999999",
                "Original zero/cap numeric boundary.");
        }

        private static void VerifyActualDateReplayText(LovePlusFriendMailTextCatalog text)
        {
            var proof = JsonConvert.DeserializeObject<JObject>(File.ReadAllText("tools/data/lover_date_archive_replay_native.json"),
                new JsonSerializerSettings { DateParseHandling = DateParseHandling.None });
            var conditions = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"));
            foreach (var girl in Enumerable.Range(0, 3))
            {
                var row = proof["rows"].First(r => (int)r["girl"] == girl && (int)r["count"] == 1);
                var archive = LoverArchiveReplayDataSmokeTest.CreateArchive(row);
                var state = new ScenarioGameState(); var progression = new LovePlusProgressionState();
                var abilities = row["raw_abilities"].Values<short>().ToArray();
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, abilities[axis]);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                using var reader = new LovePlusLoverDateArchiveReader(archive);
                Need(reader.Select(0, 0), "DateReplay text fixture lost its actual archive head.");
                var data = LovePlusLoverDateArchiveReplayData.Decode(archive, reader,
                    new LovePlusLoverDateArchiveReplayData.Context(girl, DateTime.Parse((string)row["seed_clock"]), abilities,
                        new LovePlusPlayerProfile("family", "given", "family", "given", 1, 1)));
                using var session = new LovePlusLoverDateReplaySession(state, progression, data, conditions, 1, 2);
                using var bank = new LovePlusScriptTextBank();
                using var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(session.State, commands);
                session.BindStage(commands, vm, (_, _) => { }, _ => { },
                    setGiftName: (_, _) => throw new InvalidOperationException("DateReplay bypassed its bound common name handler."));
                LovePlusItemNameTextCommands.Bind(vm, new LovePlusItemNameTextCommands.Inputs
                {
                    ProcessPresent = true, ItemMasterPresent = true, CategoryPresent = _ => true,
                    TextManagerPresent = true, OutputPresent = true, CurrentGirl = () => girl,
                    Catalog = text, SetSlot = scope.SetNativeSlot
                });
                LovePlusLoverFoodTextCommands.Bind(vm, scope, text);
                var before = JsonConvert.SerializeObject(session.State.CaptureSnapshot());
                foreach (var category in new uint[] { 2, 5, 6 })
                {
                    Need(Query(vm, 967, 0, category, 37) == 3 && bank.TryRead(37, out var value) &&
                        value == text.Resolve(category == 2 ? (ushort)0x0400 : category == 5 ? (ushort)0x040c : (ushort)0x0404,
                            category == 5 ? girl * 20 : 0), "Actual DateReplay967 lost common metadata/text or native argc.");
                }
                Need(Query(vm, 800, 1) == 1 && bank.TryRead(34, out var cooking) && cooking == text.Resolve(0x6300, 1),
                    "Actual DateReplay800 failed its independent fixed34 text binding.");
                Need(before == JsonConvert.SerializeObject(session.State.CaptureSnapshot()),
                    "DateReplay text writes changed inventory, state or shared RNG.");
                session.CompleteStage(vm);
                Fault(vm, 967, 0, 2, 37);
            }
        }

        private static string Decode(string hex) => Encoding.UTF8.GetString(Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray());
        private static uint Query(ScenarioRuntime vm, int id, params uint[] args)
        {
            Need(vm.Start(Program(id, args)) == ScenarioRuntimeStatus.Completed, "Command" + id + " failed: " + vm.Error);
            return vm.ReturnValue;
        }
        private static void Fault(ScenarioRuntime vm, int id, params uint[] args)
        { Need(vm.Start(Program(id, args)) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException or InvalidOperationException,
            "Expected missing/retired input boundary: " + id + " " + vm.Error); }
        private static ScenarioObjectIr Program(int id, params uint[] args)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 10 };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation { op = "call_native", function_id = id,
                    function = "audited-text-command", argument_count = args.Length, source_offsets = new[] { 10 },
                    arguments = args.Select((v, i) => new ScenarioArgument { push_index = i, value = new ScenarioExpression { kind = "constant", value = new JValue(v) } }).ToArray() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static void Need(bool condition, string reason) { checks++; if (!condition) throw new InvalidOperationException(reason); }
    }
}
