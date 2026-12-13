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
    /// <summary>Whole descriptor/model separation and seven real native bodies.
    /// Existing original144/576 matrices supply the saved-TRS/parent oracle;
    /// raw descriptor setup below is a component boundary, not a natural UI.</summary>
    public static class FoodTransformOwnerSmokeTest
    {
        private const string OriginalHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_FOOD_TRANSFORM_OWNER_PASS checks=" + RunChecks() +
            " original144-saved-TRS/576-parent/582-u32/700-floatbits/625-model-before-ready/real-empty600-descriptor/single-slot/lifecycle; graphics=0 natural=0 device=0");

        public static int RunChecks()
        {
            checks = 0;
            VerifySavedOriginal();
            VerifyParentOriginal();
            VerifyWholeNumericContract();
            VerifyPresenceLifecycle();
            VerifySingleSlotAndRetirement();
            VerifyTemporaryReplacement();
            return checks;
        }

        private sealed class Fixture : IDisposable
        {
            public readonly ScenarioGameState State = new();
            public readonly NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusLoverFoodManagerState Owner;
            public LovePlusLoverFoodManagerData.Dish Dish => Owner.Dishes.First(d => d.IsVisible);

            public Fixture(uint foodset = 0, int presence = 3, bool model = false, byte replay = 0)
            {
                Vm = new ScenarioRuntime(State, Commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = presence > 0 ? new LovePlusLoverScriptProcessState(replay) : null };
                Owner = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), 0,
                    m => m.CompleteInitialLoad(m.PendingTicket), _ => { }, () => { });
                //Configure only the actual owner/KVS/generation. The tested
                //registry remains the real public default, without test bodies.
                Owner.Configure(new NativeCommandRegistry(), Vm);
                Owner.ReceiveTableOffsetGirl(0);
                Owner.BeginInitialize(); Owner.BeginFoodset(foodset);
                if (model) Need(Owner.ObserveFoodsetModelCreated(Owner.PendingTicket), "Actual model observation was rejected.");
                LovePlusFoodDrawCommands.Bind(Vm, new LovePlusFoodDrawCommands.Inputs
                {
                    ProcessPresent = presence >= 1, ManagerPresent = presence >= 2, FoodChildPresent = presence >= 3,
                    Manager = presence >= 2 ? Owner : null, ProcessKvs = Vm.ProcessKvs,
                    ProcessKvsPresent = true
                });
            }
            public void Dispose() => Owner.Dispose();
        }

        private static JObject Original(string filename)
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/" + filename));
            Need((string)doc["code_sha256"] == OriginalHash, "The original food executable changed.");
            return doc;
        }

        private static void VerifySavedOriginal()
        {
            var doc = Original("lover_food_transform_stack_native.json");
            Need(doc["rows"].Count() == 144, "Original saved-TRS matrix scope changed.");
            var ordinal = 0;
            foreach (var row in doc["rows"])
            {
                using var f = new Fixture(presence: (int)row["presence"], model: (bool)row["model"], replay: Replay(ordinal++));
                SetCurrent(f.Dish, doc["current"].Values<uint>().ToArray());
                SetSaved(f.Dish, doc["saved"].Values<uint>().ToArray());
                var before = Fingerprint(f.State);
                var argc = (int)row["arity"]; var selector = (uint)row["selector"];
                var args = argc == 0 ? Array.Empty<uint>() : argc == 1 ? new[] { selector } : new uint[] { 0, selector };
                Need(Execute(f.Vm, (int)row["native"], args) == (uint)row["result"], "Original saved-TRS return differs.");
                Need(Current(f.Dish).SequenceEqual(row["current"].Values<uint>()), "Original current TRS copy differs.");
                Need(Saved(f.Dish).SequenceEqual(row["saved"].Values<uint>()), "Original single saved TRS copy differs.");
                Need(before == Fingerprint(f.State), "Saved TRS native wrote a persistent/cache/RNG bank.");
            }
        }

        private static void VerifyParentOriginal()
        {
            var doc = Original("lover_food_parent_native.json");
            Need(doc["rows"].Count() == 576, "Original signed parent matrix scope changed.");
            var ordinal = 0;
            foreach (var row in doc["rows"])
            {
                using var f = new Fixture(presence: (int)row["presence"], model: (bool)row["model"], replay: Replay(ordinal++));
                f.Owner.SetDishParent(0, 17);
                var before = Fingerprint(f.State);
                var argc = (int)row["arity"]; var selector = (uint)row["selector"]; var bone = (uint)row["bone"];
                var args = argc == 0 ? Array.Empty<uint>() : argc == 1 ? new[] { selector } :
                    argc == 2 ? new[] { bone, selector } : new uint[] { 0, bone, selector };
                Need(Execute(f.Vm, 753, args) == (uint)row["result"], "Original753 arity return differs.");
                Need(unchecked((uint)f.Dish.ParentBone) == (uint)row["stored"], "Original signed full-word bone differs.");
                Need(before == Fingerprint(f.State), "753 wrote persistent/cache/RNG state.");
                //The native model mode/affine fields are renderer observations.
                //This pure runtime test compares their actual ParentBone input;
                //the existing Presenter consumes its sign and exact BONE token.
            }
        }

        private static void VerifyWholeNumericContract()
        {
            //Frozen complete opcode87 witnesses from transform-opcode-native,
            //not another implementation of the conversion being tested.
            using var f = new Fixture(foodset: 600);
            Need(f.Owner.Dishes.Count == 0 && f.Owner.FoodsetDescriptorPresent && !f.Owner.FoodsetModelPresent,
                "The real empty foodset600 lost its independent descriptor.");
            var before = Fingerprint(f.State);
            Need(Execute(f.Vm, 582, 51, 104, 0) == 3 &&
                Words(f.Owner.FoodsetPosition).SequenceEqual(new uint[] { 0, 0x42d00000, 0x424c0000 }) &&
                Words(f.Owner.FoodsetRotation).All(v => v == 0), "582 changed unsigned/reverse-stack/empty-descriptor rules.");
            Need(Execute(f.Vm, 700, 0x42700000, 0x42480000, 0x42200000, 0x41f00000, 0x41a00000, 0x41200000) == 6 &&
                Words(f.Owner.FoodsetPosition).SequenceEqual(new uint[] { 0x41200000, 0x41a00000, 0x41f00000 }) &&
                Words(f.Owner.FoodsetRotation).SequenceEqual(new uint[] { 0x3f32b8c2, 0x3f5f66f3, 0x3f860a92 }),
                "700 changed raw floatbits/reverse-stack/degree conversion.");
            Execute(f.Vm, 582, uint.MaxValue, 0x80000000, 0x7fffffff);
            Need(Words(f.Owner.FoodsetPosition).SequenceEqual(new uint[] { 0x4f000000, 0x4f000000, 0x4f800000 }) &&
                Words(f.Owner.FoodsetRotation).All(v => v == 0), "582 narrowed or signed the original unsigned words.");
            Need(before == Fingerprint(f.State), "Whole-food transforms wrote save/query-cache/RNG state.");
            var p = Words(f.Owner.FoodsetPosition); var r = Words(f.Owner.FoodsetRotation);
            Need(Execute(f.Vm, 582, 1, 2) == 2 && Execute(f.Vm, 700, 1, 2, 3, 4, 5) == 5 &&
                Words(f.Owner.FoodsetPosition).SequenceEqual(p) && Words(f.Owner.FoodsetRotation).SequenceEqual(r),
                "Wrong transform arity mutated the live descriptor.");
        }

        private static void VerifyPresenceLifecycle()
        {
            using var f = new Fixture(); var owner = f.Owner; var ticket = owner.PendingTicket;
            Need(owner.FoodsetDescriptorPresent && !owner.FoodsetModelPresent && !owner.FoodsetPresentationReady,
                "Descriptor/model/whole-resource readiness collapsed into one state.");
            Execute(f.Vm, 625, 0); Need(owner.FoodsetVisible, "625 remembered a hidden state before any aggregate model existed.");
            Need(owner.ObserveFoodsetModelCreated(ticket) && !owner.FoodsetPresentationReady,
                "Actual model creation prematurely published ready.");
            Execute(f.Vm, 625, 0); Need(!owner.FoodsetVisible, "625 ignored an existing model before whole-resource ready.");
            Execute(f.Vm, 625, 0x100); Need(owner.FoodsetVisible, "625 narrowed full-u32 nonzero to one byte.");
            Execute(f.Vm, 625, 0); Need(owner.CompleteFoodsetPresentation(ticket) && !owner.FoodsetVisible,
                "Later readiness reset a625 model visibility decision.");
            Execute(f.Vm, 697, 31); Execute(f.Vm, 697, 0);
            Need(!owner.FoodsetLinked && owner.FoodsetBone == 31, "697(0) cleared its retained original bone token.");
            Execute(f.Vm, 697, uint.MaxValue);
            Need(owner.FoodsetLinked && owner.FoodsetBone == uint.MaxValue, "697 treated a nonzero full-word token as753 detach.");
            owner.Release();
            Need(!owner.FoodsetDescriptorPresent && !owner.FoodsetModelPresent && !owner.FoodsetPresentationReady &&
                owner.FoodsetLinked && owner.FoodsetBone == uint.MaxValue, "Release collapsed descriptor teardown and retained link state.");
            Need(!owner.ObserveFoodsetModelCreated(ticket), "A retired model callback republished its old request.");
            var oldPosition = Words(owner.FoodsetPosition);
            Execute(f.Vm, 582, 1, 2, 3);
            Need(Words(owner.FoodsetPosition).SequenceEqual(oldPosition), "582 wrote a nonexistent descriptor.");
            Execute(f.Vm, 697, 12);
            Need(owner.FoodsetLinked && owner.FoodsetBone == 12, "697 incorrectly required a loaded descriptor/model.");
            owner.BeginInitialize(); owner.BeginFoodset(0);
            Need(owner.FoodsetDescriptorPresent && !owner.FoodsetModelPresent && Words(owner.FoodsetPosition).All(v => v == 0) &&
                owner.FoodsetLinked && owner.FoodsetBone == 12, "Replacement reset the wrong food owner state.");
            Need(!owner.ObserveFoodsetModelCreated(ticket) && !owner.FoodsetModelPresent,
                "A stale renderer callback borrowed the next descriptor.");
        }

        private static void VerifySingleSlotAndRetirement()
        {
            var f = new Fixture(); var owner = f.Owner;
            owner.SetDishTransform(0, false, 5, 6, 7); Execute(f.Vm, 742, 0);
            owner.SetDishTransform(0, false, 8, 9, 10); Execute(f.Vm, 742, 0);
            owner.SetDishTransform(0, false, 0, 0, 0); Execute(f.Vm, 743, 0);
            Need(f.Dish.Position.SequenceEqual(new[] { 8f, 9f, 10f }), "742 grew a stack instead of overwriting one slot.");
            Execute(f.Vm, 743, 0);
            Need(f.Dish.Position.SequenceEqual(new[] { 8f, 9f, 10f }), "743 consumed its saved slot.");
            Execute(f.Vm, 753, 31, 0); Execute(f.Vm, 742, 0); Execute(f.Vm, 753, uint.MaxValue, 0); Execute(f.Vm, 743, 0);
            Need(f.Dish.ParentBone == -1, "TRS restoration also restored a parent bone.");
            var ticket = owner.PendingTicket;
            f.Dispose();
            Need(!owner.ObserveFoodsetModelCreated(ticket), "A disposed model callback published presence.");
            Need(!owner.FoodsetDescriptorPresent && !owner.FoodsetModelPresent, "Final manager retirement retained model/descriptor presence.");
            var actions = new Action[]
            {
                () => owner.SetFoodsetVisible(false), () => owner.LinkFoodset(31),
                () => owner.SetFoodsetTransform(1, 2, 3, 4, 5, 6), () => owner.SetFoodsetTableY(1),
                () => owner.SetDishTransform(0, false, 1, 2, 3), () => owner.SaveDishTransform(0),
                () => owner.RestoreDishTransform(0), () => owner.SetDishParent(0, 31)
            };
            foreach (var action in actions)
            {
                var rejected = false;
                try { action(); } catch (ObjectDisposedException) { rejected = true; }
                Need(rejected, "A retired food owner accepted a transform/parent/save/visibility write.");
            }
        }

        private static void VerifyTemporaryReplacement()
        {
            using (var f = new Fixture())
            {
                var owner = f.Owner;
                Need(owner.CompleteFoodsetPresentation(owner.PendingTicket), "Initial food model did not complete.");
                owner.TemporaryRequested += () => { }; //Actual resource completion is deliberately still pending.
                owner.BeginTemporaryFood(true, 0, 0);
                var temporary = owner.TemporaryFood; var temporaryTicket = owner.PendingTicket;
                Need(temporary != null && temporaryTicket != null && owner.IsTemporaryPresentationCurrent(temporaryTicket),
                    "The temporary model fixture is not an actual pending resource request.");
                owner.BeginLunchBox(246808);
                var lunchBoxTicket = owner.PendingTicket;
                Need(lunchBoxTicket != null && !ReferenceEquals(lunchBoxTicket, temporaryTicket) && owner.State == 6 &&
                    owner.IsLunchBox && owner.TemporaryFood == null && owner.FoodsetDescriptorPresent && !owner.FoodsetModelPresent,
                    "A pending623 model blocked661 or its retirement cleared the new foodset ticket.");
                Need(!owner.CompleteTemporaryPresentation(temporaryTicket) && ReferenceEquals(owner.PendingTicket, lunchBoxTicket),
                    "A late temporary model completion consumed the replacing661 request.");
            }
            using (var f = new Fixture())
            {
                var owner = f.Owner; var genuineLoad = owner.PendingTicket;
                owner.BeginLunchBox(246808);
                Need(ReferenceEquals(owner.PendingTicket, genuineLoad) && !owner.IsLunchBox &&
                    owner.TryReadProcessValue(0x5fb9cab4, out var failure) && failure == 0x2e,
                    "A genuinely pending foodset load was displaced by another661.");
                owner.Release(); owner.BeginInitialize(uint.MaxValue);
                var kvs = f.Vm.ProcessKvs;
                kvs.Publish(LovePlusLoverFoodManagerState.FoodsetHash, 77);
                Need(owner.State == 4 && owner.PendingTicket == null &&
                    kvs.TryReadPending(LovePlusLoverFoodManagerState.FoodsetHash, out var pending) && !pending,
                    "The unsupported model-girl preflight fixture is not at its actual completed initialization boundary.");
                var rejected = false;
                try { owner.BeginLunchBox(246808); } catch (NotSupportedException) { rejected = true; }
                Need(rejected && owner.PendingTicket == null && owner.State == 4 && !owner.FoodsetDescriptorPresent &&
                    kvs.Read(LovePlusLoverFoodManagerState.FoodsetHash) == 77 &&
                    kvs.TryReadPending(LovePlusLoverFoodManagerState.FoodsetHash, out pending) && !pending,
                    "Unsupported raw model-girl input replaced a ticket/descriptor or dirtied the retained result before failing.");
                rejected = false;
                try { Execute(f.Vm, 661, 246808); }
                catch (InvalidOperationException error) { rejected = error.InnerException is NotSupportedException; }
                Need(rejected && owner.PendingTicket == null &&
                    kvs.Read(LovePlusLoverFoodManagerState.FoodsetHash) == 77 &&
                    kvs.TryReadPending(LovePlusLoverFoodManagerState.FoodsetHash, out pending) && !pending,
                    "The default661 adapter dirtied its old result before rejecting an unsupported model-girl input.");
            }
        }

        //Narrow reflection establishes the original raw descriptor fields only;
        //production writes and reads below always use the real public commands.
        private static void SetCurrent(LovePlusLoverFoodManagerData.Dish dish, uint[] raw)
        {
            var names = new[] { "Position", "Rotation", "Scale" };
            for (var i = 0; i < names.Length; i++) typeof(LovePlusLoverFoodManagerData.Dish).GetProperty(names[i])
                .SetValue(dish, Array.AsReadOnly(raw.Skip(i * 3).Take(3).Select(Float).ToArray()));
        }
        private static void SetSaved(LovePlusLoverFoodManagerData.Dish dish, uint[] raw)
        {
            var names = new[] { "SavedPosition", "SavedRotation", "SavedScale" };
            for (var i = 0; i < names.Length; i++) typeof(LovePlusLoverFoodManagerData.Dish)
                .GetField(names[i], BindingFlags.NonPublic | BindingFlags.Instance).SetValue(dish, raw.Skip(i * 3).Take(3).Select(Float).ToArray());
        }
        private static uint[] Current(LovePlusLoverFoodManagerData.Dish d) => Words(d.Position.Concat(d.Rotation).Concat(d.Scale));
        private static uint[] Saved(LovePlusLoverFoodManagerData.Dish d) => Words(new[] { "SavedPosition", "SavedRotation", "SavedScale" }
            .SelectMany(name => (float[])typeof(LovePlusLoverFoodManagerData.Dish).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(d)));
        private static float Float(uint value) => BitConverter.Int32BitsToSingle(unchecked((int)value));
        private static uint[] Words(IEnumerable<float> values) => values.Select(v => unchecked((uint)BitConverter.SingleToInt32Bits(v))).ToArray();
        private static byte Replay(int ordinal) => new byte[] { 0, 1, 2, 255 }[ordinal % 4];
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());

        private static uint Execute(ScenarioRuntime runtime, int native, params uint[] arguments)
        {
            var call = new ScenarioOperation { op = "call_native", function_id = native, argument_count = arguments.Length,
                source_offsets = new[] { 0, 1 }, arguments = arguments.Select((v, n) => new ScenarioArgument
                { push_index = n, value = new ScenarioExpression { kind = "constant", value = v } }).ToArray() };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            var status = runtime.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { call },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } });
            if (status != ScenarioRuntimeStatus.Completed) throw new InvalidOperationException("Food transform VM failed: " + native, runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
