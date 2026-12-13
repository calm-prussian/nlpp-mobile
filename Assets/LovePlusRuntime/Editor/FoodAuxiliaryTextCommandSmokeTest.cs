using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class FoodAuxiliaryTextCommandSmokeTest
    {
        private static int checks, originalFrames;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = originalFrames = 0;
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            OriginalTextFrames(text); IndependentQueries(); TextPresenceAndLifetime(text); GalleryHosts(text); CapsuleHosts(text);
            LoverEventReplaySmokeTest.RunFoodAuxiliaryTextHostChecks(text, Need);
            return "LOVEPLUS_FOOD_AUXILIARY_TEXT_PASS originalFrames=" + originalFrames + " checks=" + checks +
                " real-TRB/762-763-two-independent-text-owners/no-Process/word-width/original-read-before-discard/" +
                "unknown-and-unsafe-NULL/VM-stage-scope-retirement/default607-614-870/" +
                "ordinary-prefetch0-1/DateReplay/Memory-Mini-Capsule-private-owners; controlledBodies=1 naturalRoutes=0 UI=0 device=0";
        }
        private static JObject Proof(string name)
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/" + name + ".json"));
            Need((string)doc["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong original code identity.");
            return doc;
        }
        private static ScenarioRuntime Vm(out NativeCommandRegistry commands)
        {
            commands = LovePlusNativeCommands.CreateDefault(null);
            foreach (var id in new uint[] { 607, 614, 762, 763, 870 })
                Need(commands.IsRegistered(id), "Default native is not registered: " + id);
            return new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
        }
        private static void OriginalTextFrames(LovePlusFriendMailTextCatalog text)
        {
            var vm = Vm(out _); var before = JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
            foreach (var row in Proof("lover_food_text_native")["rows"])
            {
                //Original out-of-range decoder scratch is not a known string.
                if (unchecked((ushort)(uint)row["food"]) > 630) continue;
                var reads = new List<string>(); var labels = new List<int>();
                LovePlusLoverFoodTextCommands.Bind(vm, new LovePlusLoverFoodTextCommands.Inputs
                {
                    TextManagerPresent = true, OutputPresent = (bool)row["present"],
                    ReadText = (category, item) => { reads.Add(category + ":" + item); return text.Resolve(category, item); },
                    SetSlot = (slot, value) => { labels.Add(slot); Need(value == text.Resolve((int)row["native"] == 763 ? (ushort)0x6301 : (ushort)0x6300,
                        unchecked((ushort)(uint)row["food"])), "Actual food text category/word narrowing differs."); }
                });
                var args = new[] { (uint)row["slot"], (uint)row["food"], 0u }.Take((int)row["arity"]).Reverse().ToArray();
                Need(Query(vm, (int)row["native"], args) == (uint)row["result"], "Original text argc return differs.");
                Need(reads.SequenceEqual(row["loads"].Select(a => (uint)a[1] + ":" + (uint)a[2])) &&
                    labels.SequenceEqual(row["labels"].Select(a => (int)a[0])), "Original TRB-read-before-slot/output-discard order differs.");
                originalFrames++;
            }
            Need(before == JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()), "Food text changed saved state or RNG.");
        }
        private static void IndependentQueries()
        {
            var vm = Vm(out _); var before = JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
            for (var argc = 0; argc <= 4; argc++) Need(Query(vm, 607, Enumerable.Repeat(uint.MaxValue, argc).ToArray()) == argc,
                "607 invented text or another return instead of retail argc.");
            foreach (var row in Proof("lover_food_element_native")["rows"].Where(r => (int)r["native"] == 614))
            {
                var presence = (int)row["presence"];
                LovePlusFoodSelectionCommands.Bind(vm, new LovePlusFoodSelectionCommands.Inputs
                {
                    Flags = new LovePlusSharedFlagCommands.Inputs { ProcessPresent = presence >= 1 },
                    FoodManagerPresent = presence >= 2, FoodChildPresent = presence >= 3
                });
                var args = new[] { (uint)row["food"], 0u, 0u }.Take((int)row["arity"]).Reverse().ToArray();
                Need(Query(vm, 614, args) == (uint)row["result"], "Default614 arity/owner/byte field differs."); originalFrames++;
            }
            var menus = Proof("lover_food_preference_native");
            foreach (var row in menus["cases"])
            { Need(Query(vm, (int)row["native"], (uint)row["selector"], (uint)row["category"]) == (uint)row["result"], "Menu full-word query differs."); originalFrames++; }
            foreach (var row in menus["arities"])
            { Need(Query(vm, (int)row["native"], row["arguments"].Values<uint>().Reverse().ToArray()) == (uint)row["result"], "Original menu opcode87 argc return differs."); originalFrames++; }
            Need(before == JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()), "Independent food queries changed flags/RNG.");
        }
        private static void TextPresenceAndLifetime(LovePlusFriendMailTextCatalog text)
        {
            var vm = Vm(out _); var reads = 0; var writes = 0;
            var input = new LovePlusLoverFoodTextCommands.Inputs { TextManagerPresent = false, OutputPresent = false,
                ReadText = (_, __) => { reads++; return "unused"; }, SetSlot = (_, __) => writes++ };
            LovePlusLoverFoodTextCommands.Bind(vm, input);
            Need(Query(vm, 762, 1, 24) == 2 && reads == 0 && writes == 0, "Proved NULL text service/output published invented text.");
            input.OutputPresent = true;
            Need(vm.Start(Program(762, 1, 24)) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException && writes == 0,
                "Unsafe uninitialized text buffer was converted into an empty publication.");
            Need(Query(vm, 763, 1, 44) == 2 && reads == 0, "Discarded NULL-service buffer needed a fabricated string.");
            input.TextManagerPresent = null;
            Need(vm.Start(Program(762, 1, 24)) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException, "Unknown service became NULL.");
            input.TextManagerPresent = true; input.OutputPresent = null;
            Need(vm.Start(Program(762, 1, 24)) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException && reads == 1 && writes == 0,
                "Unknown output published text or skipped the original prior TRB read.");
            Need(Query(vm, 762, 1, 44) == 2 && reads == 2 && writes == 0, "Invalid slot did not read before discarding text.");
            using (var bank = new LovePlusScriptTextBank())
            using (var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank))
            {
                LovePlusLoverFoodTextCommands.Bind(vm, scope, text);
                Need(Query(vm, 762, 0x10001, 280) == 2 && bank.TryRead(24, out var label) && label == text.Resolve(0x6300, 1),
                    "Actual replacement text bank missed food-u16/slot-byte narrowing with no Process.");
                scope.Dispose();
                Need(vm.Start(Program(763, 1, 25)) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException,
                    "Disposed food text scope accepted a late write.");
            }
            var process = new LovePlusLoverScriptProcessState(); vm.LoverScriptProcess = process;
            LovePlusLoverFoodTextCommands.Bind(vm, new LovePlusLoverFoodTextCommands.Inputs
            { TextManagerPresent = true, OutputPresent = true, Catalog = text, SetSlot = (_, __) => writes++ });
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(vm.Start(Program(762, 1, 24)) == ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException && writes == 0,
                "Replacement Process reused another text binding.");
        }
        private static void GalleryHosts(LovePlusFriendMailTextCatalog text)
        {
            var catalog = LovePlusEventGalleryCatalog.FromJson(File.ReadAllText("unity-assets/content/LovePlusDemo/Runtime/EventGallery/catalog.json"));
            for (var girl = 0; girl < 3; girl++)
            foreach (var category in new[] { "memory", "minidrama" })
            {
                var entry = catalog.AllEntries.First(e => e.Girl == girl && e.category == category && e.Index == (category == "memory" ? 76 : 1));
                using (var owner = new LovePlusEventGalleryPlaybackContext(entry, new DateTime(2030, 5, 17), new LovePlusSharedBandSettingsSnapshot { band = 0 }, text))
                using (var bank = new LovePlusScriptTextBank())
                using (var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(owner.State, commands);
                    owner.BindRuntime(vm, commands); LovePlusLoverFoodTextCommands.Bind(vm, scope, text, () => owner.Validate(vm));
                    var before = JsonConvert.SerializeObject(owner.State.CaptureSnapshot());
                    Need(Query(vm, 762, 1, 24) == 2 && Query(vm, 763, 1, 25) == 2 && bank.TryRead(24, out var label) &&
                        label == text.Resolve(0x6300, 1), "Private Memory/Mini scope was not used by actual handlers.");
                    Need(before == JsonConvert.SerializeObject(owner.State.CaptureSnapshot()), "Private food text changed its source state.");
                    owner.Retire(); Need(vm.Start(Program(762, 1, 24)) == ScenarioRuntimeStatus.Faulted, "Retired Gallery accepted a food label.");
                }
            }
        }
        private static void CapsuleHosts(LovePlusFriendMailTextCatalog text)
        {
            var catalog = LovePlusCapsuleGalleryCatalog.FromJson(File.ReadAllText(
                Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_CATALOG") ??
                "unity-assets/content/LovePlusDemo/Runtime/CapsuleGallery/catalog.json"));
            var folder = Path.Combine(Path.GetTempPath(), "loveplus-food-text-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            try
            {
                var store = new LovePlusJsonSaveStore(folder);
                for (var girl = 0; girl < 3; girl++)
                {
                    var associated = store.LoadCapsuleAssociatedSlot(girl); var entry = catalog.AllEntries.First(e => e.Girl == girl);
                    var clock = new DateTime(2030, 5, 17, 12, 0, 0);
                    var inputs = LovePlusCapsulePlaybackInputs.Prepare(entry, clock, LovePlusCapsulePlaybackInputs.OwnerPresence.Absent, null, associated.ProfileGirl);
                    var session = new LovePlusCapsulePlaybackSession(entry, false, false, null);
                    using (var bank = new LovePlusScriptTextBank())
                    using (var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank))
                    {
                        session.Prepare(associated, inputs, true, null);
                        var vm = session.CreateRuntime(LovePlusNativeCommands.CreateDefault(null)); session.InitializeText(scope, text);
                        var before = JsonConvert.SerializeObject(session.Context.State.CaptureSnapshot());
                        Need(Query(vm, 762, 1, 24) == 2 && Query(vm, 763, 1, 25) == 2 && bank.TryRead(25, out var label) &&
                            label == text.Resolve(0x6301, 1), "Capsule did not bind its actual initialized text scope.");
                        Need(before == JsonConvert.SerializeObject(session.Context.State.CaptureSnapshot()), "Capsule labels changed private saved state.");
                        session.Stop(LovePlusCapsulePlaybackSession.ExitKind.End, () => { });
                        Need(vm.Start(Program(762, 1, 24)) == ScenarioRuntimeStatus.Faulted, "Stopped Capsule accepted a late text write.");
                        session.SaveExitCommon(false, _ => { }); session.Dispose();
                    }
                }
                Need(Directory.GetFiles(folder).Length == 0, "Private text playback published a source save.");
            }
            finally { Directory.Delete(folder, true); }
        }
        internal static ScenarioObjectIr Program(int native, params uint[] arguments)
        {
            var result = new ScenarioExpression { kind = "operation_result", source_offset = 0 };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { Call(native, arguments) },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static uint Query(ScenarioRuntime vm, int native, params uint[] arguments)
        { Need(vm.Start(Program(native, arguments)) == ScenarioRuntimeStatus.Completed, "Native failed: " + native + " " + vm.Error); return vm.ReturnValue; }
        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
    }

    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunFoodAuxiliaryTextHostChecks(LovePlusFriendMailTextCatalog text, Action<bool, string> need)
        {
            for (var girl = 0; girl < 3; girl++)
            foreach (var prefetch in new byte[] { 0, 1 })
            {
                var archive = FoodHostArchive(prefetch, out var root);
                var beforeArchive = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                using (var fixture = Fixture.Create(girl, archive, root, prefetch))
                using (var bank = new LovePlusScriptTextBank())
                using (var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank))
                {
                    var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands);
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    LovePlusLoverFoodTextCommands.Bind(vm, scope, text);
                    ushort[] words;
                    using (var comparison = new LovePlusLoverDateArchiveReader(archive))
                    { need(comparison.Select(root, prefetch), "Comparison archive could not select the actual root."); words = FoodHostRemaining(comparison); }
                    var before = JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
                    need(vm.Start(Object(RootToken, new[] { Call(762, 0, 1, 24), Call(763, 2, 1, 25) }, Result(2))) == ScenarioRuntimeStatus.Completed &&
                        vm.ReturnValue == 2 && bank.TryRead(24, out var name) && name == text.Resolve(0x6300, 1), "Ordinary food text did not run its real body.");
                    need(words.SequenceEqual(FoodHostRemaining(fixture.Reader)) && before == JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()),
                        "Food labels consumed typed query archive words or changed saved state/RNG.");
                    fixture.Session.Complete(vm);
                    var rejected = false;
                    try { rejected = vm.Start(Object(RootToken, new[] { Call(762, 0, 1, 24) }, Result(0))) == ScenarioRuntimeStatus.Faulted; }
                    catch (InvalidOperationException) { rejected = true; }
                    need(rejected, "Completed ordinary session lost its outer food text guard.");
                }
                need(beforeArchive == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Food text altered its source archive.");
            }
            for (var girl = 0; girl < 3; girl++) FoodAuxiliaryDateText(girl, text, need);
        }

        private static void FoodAuxiliaryDateText(int girl, LovePlusFriendMailTextCatalog text, Action<bool, string> need)
        {
            var row = FoodHostProof("lover_date_archive_replay_native")["rows"].First(r => (int)r["girl"] == girl && (int)r["count"] == 1);
            var archive = LoverArchiveReplayDataSmokeTest.CreateArchive(row);
            var beforeArchive = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            var state = new ScenarioGameState(); var progression = new LovePlusProgressionState();
            var abilities = row["raw_abilities"].Values<short>().ToArray();
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, abilities[axis]);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var source = Fingerprint(state, progression);
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                need(reader.Select(0, 0), "Date replay text fixture could not select the actual archive.");
                var data = LovePlusLoverDateArchiveReplayData.Decode(archive, reader,
                    new LovePlusLoverDateArchiveReplayData.Context(girl, DateTime.Parse((string)row["seed_clock"]), abilities,
                        new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1)));
                using (var owner = new LovePlusLoverDateReplaySession(state, progression, data,
                    LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")), 1, 2))
                using (var bank = new LovePlusScriptTextBank())
                using (var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank))
                {
                    var commands = Commands(); var vm = new ScenarioRuntime(owner.State, commands);
                    owner.BindStage(commands, vm, (_, __) => { }, _ => { });
                    LovePlusLoverFoodTextCommands.Bind(vm, scope, text);
                    var before = JsonConvert.SerializeObject(owner.State.CaptureSnapshot());
                    need(vm.Start(Object(RootToken, new[] { Call(762, 0, 1, 24), Call(763, 2, 1, 25) }, Result(2))) == ScenarioRuntimeStatus.Completed &&
                        vm.ReturnValue == 2 && bank.TryRead(25, out var detail) && detail == text.Resolve(0x6301, 1),
                        "Actual DateReplay text handlers required an invented FoodDraw or failed to publish detail.");
                    need(before == JsonConvert.SerializeObject(owner.State.CaptureSnapshot()) && !GiftHasArchiveReader(owner.CurrentStage.Process),
                        "Date food text changed private flags/RNG or installed an ordinary query reader.");
                    owner.CompleteStage(vm);
                    need(vm.Start(Object(RootToken, new[] { Call(762, 0, 1, 24) }, Result(0))) == ScenarioRuntimeStatus.Faulted,
                        "Retired DateReplay stage accepted another food name.");
                }
            }
            need(source == Fingerprint(state, progression) && beforeArchive == JsonConvert.SerializeObject(archive.CaptureSnapshot()),
                "DateReplay food labels altered source save or archive.");
        }
    }
}
