using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    //Original2655b0/265684 clone wrapper and raw755/756 dispatch. Sources:
    //lover_food_body_clone_native.json plus the full569/661 state8 traces in
    //build/food-auxiliary-command-review-20261116/unlink-completion-native.json.
    public static class FoodAuxiliaryCloneSmokeTest
    {
        private const string OriginalHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_FOOD_AUXILIARY_CLONE_PASS checks=" + RunChecks() +
            " original512-clone-cases/early-wrapper-no-parent/TRS-snapshot/raw-float/full-index/569-661-completion-unlink; graphics=0 device=0");
        public static int RunChecks()
        {
            checks = 0;
            VerifyOriginalClones();
            VerifyEarlyWrapperAndSnapshots();
            VerifyFloatDispatch();
            VerifyLoadCompletionUnlink();
            return checks;
        }

        private sealed class Fixture : IDisposable
        {
            public readonly NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
            public readonly ScenarioGameState State = new();
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusLoverFoodManagerState Owner;
            public LovePlusLoverFoodManagerData.Dish Dish => Owner.Dishes.First(d => d.IsVisible);
            public Fixture(int presence = 3, bool model = false, byte replay = 0)
            {
                Vm = new ScenarioRuntime(State, Commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = presence > 0 ? new LovePlusLoverScriptProcessState(replay) : null };
                Owner = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), 0,
                    m => m.CompleteInitialLoad(m.PendingTicket), _ => { }, () => { });
                Owner.Configure(new NativeCommandRegistry(), Vm);
                Owner.ReceiveTableOffsetGirl(0);
                Owner.BeginInitialize(); Owner.BeginFoodset(405);
                if (model) Need(Owner.ObserveFoodsetModelCreated(Owner.PendingTicket), "The actual transform observation was rejected.");
                LovePlusFoodDrawCommands.Bind(Vm, new LovePlusFoodDrawCommands.Inputs
                {
                    ProcessPresent = presence >= 1, ManagerPresent = presence >= 2, FoodChildPresent = presence >= 3,
                    Manager = presence >= 2 ? Owner : null, ProcessKvsPresent = true, ProcessKvs = Vm.ProcessKvs
                });
            }
            public void Dispose() => Owner.Dispose();
        }

        private static void VerifyOriginalClones()
        {
            var original = JObject.Parse(File.ReadAllText("tools/data/lover_food_body_clone_native.json"));
            Need((string)original["code_sha256"] == OriginalHash, "The original clone executable changed.");
            var rows = original["rows"].Where(r => (int)r["native"] != 754).ToArray();
            Need(rows.Length == 512, "The original744/745 matrix scope changed.");
            var ordinal = 0;
            foreach (var row in rows)
            {
                using var f = new Fixture((int)row["presence"], true, Replay(ordinal++));
                SetTrs(f.Dish, original["source_trs"].Values<uint>().ToArray());
                if ((bool)row["clone"]) f.Owner.CreateBodyClone(0);
                var old = f.Dish.BodyClone;
                if (!(bool)row["body"])
                    Set(f.Dish, "Parts", f.Dish.Parts.Where(p => !p.IsBody).ToList().AsReadOnly());
                var created = 0; var released = 0;
                f.Owner.BodyCloneCreated += _ => created++;
                f.Owner.BodyCloneReleased += _ => released++;
                var before = Fingerprint(f.State);
                var argc = (int)row["arity"];
                var args = argc == 0 ? Array.Empty<uint>() : argc == 1 ? new[] { (uint)row["selector"] } :
                    argc == 2 ? new uint[] { 1271, (uint)row["selector"] } : new uint[] { (uint)row["visible"], 1271, (uint)row["selector"] };
                Need(Execute(f.Vm, (int)row["native"], args) == (uint)row["result"], "Original clone arity return differs.");
                Need(f.Dish.HasBodyClone == (bool)row["clone_after"], "Original clone presence differs.");
                var valid = argc == 1 && (int)row["presence"] == 3 && (uint)row["selector"] == 0;
                var creates = valid && (int)row["native"] == 744 && (bool)row["body"];
                Need(created == (creates ? 1 : 0), "A missing source wrapper incorrectly created or replaced its clone.");
                Need(released == (valid && old != null && ((int)row["native"] == 745 || creates) ? 1 : 0),
                    "Source-independent release/replacement differs.");
                if (creates)
                {
                    Need(!ReferenceEquals(f.Dish.BodyClone, old), "Re-clone reused the old snapshot owner.");
                    Need(Words(f.Dish.BodyClone.Position.Concat(f.Dish.BodyClone.Rotation).Concat(f.Dish.BodyClone.Scale))
                        .SequenceEqual(original["source_trs"].Values<uint>()), "Original clone did not copy all nine raw TRS words.");
                    Need(f.Dish.BodyClone.Body.ModelId == f.Dish.Parts.Single(p => p.IsBody).ModelId &&
                        f.Dish.BodyClone.ParentPresent, "Original resource or parent identity was lost.");
                }
                else if ((int)row["native"] == 744) Need(ReferenceEquals(f.Dish.BodyClone, old), "Absent source discarded a prior clone.");
                Need(before == Fingerprint(f.State), "Clone commands changed persistent, generic or RNG state.");
            }
        }

        private static void VerifyEarlyWrapperAndSnapshots()
        {
            foreach (var replay in new byte[] { 0, 1, 2 })
            using (var f = new Fixture(replay: replay))
            {
                //Complete original569(405) already creates body+c before the
                //resource-ready/model pass.744 must retain its logical wrapper.
                Need(f.Dish.Parts.Any(p => p.IsBody) && !f.Owner.FoodsetModelPresent, "The pre-model source wrapper is missing.");
                Execute(f.Vm, 744, 0);
                var early = f.Dish.BodyClone;
                Need(early != null && !early.ParentPresent, "Early744 invented a live parent or discarded its wrapper.");
                var saved = Words(early.Position.Concat(early.Rotation).Concat(early.Scale));
                Execute(f.Vm, 755, Word(30), Word(20), Word(10), 0);
                Execute(f.Vm, 756, Word(60), Word(50), Word(40), 0);
                Need(saved.SequenceEqual(Words(early.Position.Concat(early.Rotation).Concat(early.Scale))), "Later live TRS mutated the clone snapshot.");
                Need(f.Owner.CompleteFoodsetPresentation(f.Owner.PendingTicket), "The real completion producer failed.");
                Need(ReferenceEquals(f.Dish.BodyClone, early) && !early.ParentPresent,
                    "Later foodset loading invented a postponed clone render request.");
                Execute(f.Vm, 744, 0);
                var live = f.Dish.BodyClone;
                Need(live.ParentPresent && !ReferenceEquals(live, early) && live.Position.SequenceEqual(new[] { 10f, 20f, 30f }),
                    "Re-clone after real model completion did not capture current TRS under the actual parent.");
                Execute(f.Vm, 745, 0); Execute(f.Vm, 745, 0);
                Need(f.Dish.BodyClone == null, "Repeated745 retained its clone wrapper.");
            }
        }

        private static void VerifyFloatDispatch()
        {
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            foreach (var presence in new[] { 0, 1, 2, 3 })
            foreach (var model in new[] { false, true })
            using (var f = new Fixture(presence, model, replay))
            {
                var before = Words(f.Dish.Position.Concat(f.Dish.Rotation).Concat(f.Dish.Scale));
                Need(Execute(f.Vm, 755, Word(30), Word(20), Word(10), 0) == 4, "755 did not return argc.");
                Need(Words(f.Dish.Position).SequenceEqual(presence == 3 ? new uint[] { 1092616192, 1101004800, 1106247680 } : before.Take(3)),
                    "755 raw-float/reverse-stack/Process or optional-model contract differs.");
                Need(Execute(f.Vm, 756, Word(60), Word(50), Word(40), 0) == 4, "756 did not return argc.");
                //Frozen complete original message41 witnesses for40/50/60deg.
                Need(Words(f.Dish.Rotation).SequenceEqual(presence == 3 ? new uint[] { 1060288706, 1063216883, 1065749138 } : before.Skip(3).Take(3)),
                    "756 degree-to-radian words or absent owner contract differs.");
                foreach (var native in new[] { 755, 756 })
                foreach (var index in new[] { 1u, 0xffffu, 0x10000u, uint.MaxValue })
                {
                    var current = Words(f.Dish.Position.Concat(f.Dish.Rotation).Concat(f.Dish.Scale));
                    Need(Execute(f.Vm, native, Word(-1), Word(-2), Word(-3), index) == 4 &&
                        current.SequenceEqual(Words(f.Dish.Position.Concat(f.Dish.Rotation).Concat(f.Dish.Scale))),
                        "A full-width dish index wrapped or changed another dish.");
                }
                Need(Words(f.Dish.Scale).SequenceEqual(before.Skip(6)), "Local position/rotation changed dish scale.");
            }
        }

        private static void VerifyLoadCompletionUnlink()
        {
            foreach (var replay in new byte[] { 0, 1, 2 })
            foreach (var native in new[] { 569, 661 })
            using (var f = new Fixture(replay: replay))
            {
                Need(f.Owner.CompleteFoodsetPresentation(f.Owner.PendingTicket), "Initial meal completion failed.");
                Execute(f.Vm, 697, 31);
                Need(f.Owner.FoodsetLinked && f.Owner.FoodsetBone == 31, "Original697 setup failed.");
                Need(Start(f.Vm, native, new[] { native == 569 ? 405u : 246808u }) == ScenarioRuntimeStatus.Suspended,
                    "The real pending resource request did not suspend its component VM.");
                var ticket = f.Owner.PendingTicket;
                Need(ticket != null && f.Owner.FoodsetLinked && f.Owner.FoodsetBone == 31 && !f.Owner.FoodsetModelPresent,
                    "Model teardown cleared its owner link before original state8.");
                var observations = new List<bool>();
                f.Owner.TransformsChanged += () => observations.Add(f.Owner.FoodsetLinked);
                Need(f.Owner.CompleteFoodsetPresentation(ticket), "Original state8→9 completion failed.");
                Need(observations.Count > 0 && observations.All(linked => !linked),
                    "New-model observation temporarily rebuilt the old character follower.");
                Need(!f.Owner.FoodsetLinked && f.Owner.FoodsetBone == 31 && f.Owner.FoodsetPresentationReady &&
                    f.Vm.ProcessKvs.Read(LovePlusLoverFoodManagerState.FoodsetHash) == 1,
                    "State8 unlink lost its retained token or state9 completion result.");
                Need(f.Vm.Resume(ticket, 1) == ScenarioRuntimeStatus.Completed && f.Vm.ReturnValue == 1,
                    "The actual resource producer failed to resume the waiting load command.");
                Execute(f.Vm, 697, 43); f.Owner.BeginInitialize();
                Need(!f.Owner.PrepareFoodsetPresentationCompletion(ticket) && f.Owner.FoodsetLinked && f.Owner.FoodsetBone == 43,
                    "A stale resource completion cleared a newer owner's link.");
            }
        }

        private static byte Replay(int ordinal) => new byte[] { 0, 1, 2, 255 }[ordinal % 4];
        private static void Set(object value, string name, object content) => value.GetType().GetProperty(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(value, content);
        private static void SetTrs(LovePlusLoverFoodManagerData.Dish dish, uint[] raw)
        {
            Set(dish, "Position", Array.AsReadOnly(raw.Take(3).Select(Float).ToArray()));
            Set(dish, "Rotation", Array.AsReadOnly(raw.Skip(3).Take(3).Select(Float).ToArray()));
            Set(dish, "Scale", Array.AsReadOnly(raw.Skip(6).Take(3).Select(Float).ToArray()));
        }
        private static float Float(uint word) => BitConverter.Int32BitsToSingle(unchecked((int)word));
        private static uint Word(float value) => unchecked((uint)BitConverter.SingleToInt32Bits(value));
        private static uint[] Words(IEnumerable<float> values) => values.Select(Word).ToArray();
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 0, DateTimeOffset.UnixEpoch));
        private static uint Execute(ScenarioRuntime runtime, int native, params uint[] args)
        {
            var status = Start(runtime, native, args);
            if (status != ScenarioRuntimeStatus.Completed) throw new InvalidOperationException("Food auxiliary VM failed: " + native, runtime.Error);
            return runtime.ReturnValue;
        }
        private static ScenarioRuntimeStatus Start(ScenarioRuntime runtime, int native, uint[] args)
        {
            var call = new ScenarioOperation { op = "call_native", function_id = native, argument_count = args.Length,
                source_offsets = new[] { 0, 1 }, arguments = args.Select((value, index) => new ScenarioArgument
                { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray() };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            return runtime.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { call },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } });
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
