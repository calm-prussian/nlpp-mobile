using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original567/568/RNG fixtures and the actual Manager's request,
    /// KVS and retained-bank contracts. Resource readiness is an explicit
    /// component input; the shared adapter and real graphics run separately.</summary>
    public static class FoodRecipePresentationCommandSmokeTest
    {
        private const uint CountHash = 0x4ec036ab, SelectedHash = 0xb13d7c9b;
        private static int checks, originalRows;
        private static readonly uint[] Keys = { 0xb6fa3d11, 0xb13d7c9b, 0x5135b61b, 0x138e5521,
            0x08abcef8, 0x846c2350, 0x4ec036ab, 0x8bd11494 };

        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = originalRows = 0;
            var original = JObject.Parse(File.ReadAllText("tools/data/food_recipe_text_opcode_native.json"));
            Need((string)original["code_sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong original recipe fixture.");
            OriginalCollectors(original); OriginalSelections(original);
            TextAndBitPresence(); OutputFailure(); MissingSlots(); RetainedLifetime(); InitializeAndFoodsetRequests();
            return "LOVEPLUS_FOOD_RECIPE_PRESENTATION_PASS originalRows=" + originalRows + " checks=" + checks +
                " independent-Bit-and-shared-RNG/full-pool-shuffle/text-NULL-early-return/unsafe-Bit-NULL/" +
                "unknown-before-dirty/output-failure-order/missing-slots/565-vs-END/shared-bank/" +
                "564-full-u32/569-arity-and-real-ready; graphicsService=explicit UI=0 device=0";
        }

        private static void OriginalCollectors(JObject original)
        {
            foreach (var row in original["rows"])
            using (var fixture = new Fixture())
            {
                var bit = Bits(row["recipes"].Values<uint>());
                var bitRandom = bit.CaptureRandomState();
                var random = new ScenarioGameState(); random.ReseedRandom((uint)row["seed"]);
                //These unrelated recipe bits must not leak from the random owner.
                random.WriteBitFlag(0x0400004f, 1);
                var result = Generate(fixture.Manager, bit, random, true);
                var expected = row["menu"].Values<uint>().ToArray();
                Need(result == (uint)row["result"] && fixture.Manager.RecipeMenu.SequenceEqual(expected),
                    "Original full candidate selection differs.");
                Need(fixture.Labels.SequenceEqual(expected) && random.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()),
                    "Recipe labels or complete shared RNG state differ from ARM.");
                Need(bit.CaptureRandomState().SequenceEqual(bitRandom), "Recipe collection consumed the Bit owner's unrelated RNG.");
                Need(fixture.Kvs.Read(CountHash) == result && !Pending(fixture.Kvs, CountHash),
                    "Successful recipe generation did not publish its own Process result.");
                originalRows++;
            }
        }

        private static void OriginalSelections(JObject original)
        {
            foreach (var row in original["selects"])
            {
                //Arity is the adapter's gate. This exercises the genuine
                //single-index receiver and all original full-width indices.
                if (row["args"].Count() != 1) continue;
                using (var fixture = new Fixture())
                {
                    var bit = Bits(Enumerable.Range(1, 6).Select(i => (uint)i));
                    var random = new ScenarioGameState(); random.ReseedRandom(99);
                    Generate(fixture.Manager, bit, random, true);
                    var before = random.CaptureRandomState(); var labels = fixture.LabelCalls;
                    var result = Select(fixture.Manager, (uint)row["index"]);
                    Need(result == (uint)row["result"] && fixture.Kvs.Read(SelectedHash) == result &&
                        !Pending(fixture.Kvs, SelectedHash), "Original568 full-u32 index or fallback1 differs.");
                    Need(random.CaptureRandomState().SequenceEqual(before) && fixture.LabelCalls == labels,
                        "Reading a retained recipe regenerated RNG or text.");
                    originalRows++;
                }
            }
        }

        private static void TextAndBitPresence()
        {
            using (var fixture = new Fixture())
            {
                var bit = Bits(new uint[] { 8, 9, 10, 11, 12, 13, 14 });
                var random = new ScenarioGameState(); random.ReseedRandom(99);
                Generate(fixture.Manager, bit, random, true);
                var menu = fixture.Manager.RecipeMenu.ToArray(); var before = random.CaptureRandomState(); var labels = fixture.LabelCalls;
                fixture.Kvs.Publish(CountHash, 77);
                Need(Generate(fixture.Manager, null, null, false) == 0 && !Pending(fixture.Kvs, CountHash) &&
                    fixture.Manager.RecipeMenu.SequenceEqual(menu) && fixture.LabelCalls == labels &&
                    random.CaptureRandomState().SequenceEqual(before),
                    "Actual NULL TextManager read Bit/RNG, erased the retained bank or failed to publish0.");
                fixture.Kvs.Publish(CountHash, 77);
                Reject<NotSupportedException>(() => Generate(fixture.Manager, null, random, true));
                Need(fixture.Kvs.Read(CountHash) == 77 && !Pending(fixture.Kvs, CountHash) &&
                    random.CaptureRandomState().SequenceEqual(before) && fixture.Manager.RecipeMenu.SequenceEqual(menu),
                    "Unsafe NULL Bit input manufactured fallback recipes or changed a previous result.");
                fixture.Manager.BindRecipeMenuTextSlots(null);
                Reject<NotSupportedException>(() => Generate(fixture.Manager, bit, random, true));
                Need(fixture.Kvs.Read(CountHash) == 77 && !Pending(fixture.Kvs, CountHash) &&
                    random.CaptureRandomState().SequenceEqual(before), "Unknown text consumer changed KVS/RNG before rejection.");
            }
            using (var fixture = new Fixture())
            {
                fixture.Kvs.Publish(SelectedHash, 93);
                Reject<NotSupportedException>(() => Select(fixture.Manager, 0));
                Need(fixture.Kvs.Read(SelectedHash) == 93 && !Pending(fixture.Kvs, SelectedHash),
                    "Unknown retained menu was treated as an empty bank or dirtied before rejection.");
                Need(Generate(fixture.Manager, null, null, false) == 0 && !fixture.Manager.HasGeneratedRecipeMenu,
                    "NULL text manufactured a known menu in an unobserved bank.");
            }
        }

        private static void OutputFailure()
        {
            using (var fixture = new Fixture())
            {
                var bit = Bits(new uint[] { 1, 2, 3, 4, 5, 6, 7 });
                var random = new ScenarioGameState(); random.ReseedRandom(99);
                var expected = ScenarioGameState.FromSnapshot(random.CaptureSnapshot());
                var expectedMenu = LovePlusLoverFoodManagerState.CollectRecipeMenu(bit, expected);
                fixture.Kvs.Publish(CountHash, 71);
                fixture.Manager.BindRecipeMenuText(_ => throw new IOException("Actual text consumer failed."));
                Reject<IOException>(() => Generate(fixture.Manager, bit, random, true));
                Need(fixture.Manager.RecipeMenu.SequenceEqual(expectedMenu) &&
                    random.CaptureRandomState().SequenceEqual(expected.CaptureRandomState()) &&
                    fixture.Kvs.Read(CountHash) == 71 && Pending(fixture.Kvs, CountHash),
                    "Text output failure reordered or rolled back native menu/RNG/KVS effects.");
            }
        }

        private static void MissingSlots()
        {
            using (var fixture = new Fixture())
            {
                fixture.Kvs.Remove(CountHash); fixture.Kvs.Remove(SelectedHash);
                var random = new ScenarioGameState();
                Need(Generate(fixture.Manager, Bits(Array.Empty<uint>()), random, true) == 0 &&
                    fixture.Manager.RecipeMenu.Count == 2 && !fixture.Kvs.ContainsKey(CountHash),
                    "Recipe generation invented a missing Process KVS slot.");
                Need(Select(fixture.Manager, 0) == 0 && !fixture.Kvs.ContainsKey(SelectedHash),
                    "Recipe selection invented a missing Process KVS slot.");
            }
        }

        private static void RetainedLifetime()
        {
            using (var bank = new LovePlusLoverRecipeMenuBank())
            {
                uint[] menu;
                using (var fixture = new Fixture(bank))
                {
                    Generate(fixture.Manager, Bits(new uint[] { 3, 7, 19 }), new ScenarioGameState(), true);
                    menu = fixture.Manager.RecipeMenu.ToArray();
                    fixture.Kvs.Publish(SelectedHash, 77);
                    fixture.Manager.ReleaseProcessPresentation();
                    Need(Keys.All(fixture.Kvs.ContainsKey) && fixture.Kvs.Read(SelectedHash) == 77 &&
                        fixture.Manager.RecipeMenu.SequenceEqual(menu), "END model release incorrectly unregistered KVS or cleared global menu.");
                    fixture.Manager.Release();
                    Need(Keys.All(k => !fixture.Kvs.ContainsKey(k)) && fixture.Manager.HasFoodOwner &&
                        fixture.Manager.RecipeMenu.SequenceEqual(menu), "565 did not remove all eight keys or destroyed retained child/menu.");
                }
                using (var next = new Fixture(bank))
                    Need(Select(next.Manager, 0) == menu[0] && next.Manager.RecipeMenu.SequenceEqual(menu),
                        "A later Process borrowing the same Home bank lost the retained recipes.");
            }
        }

        private static void InitializeAndFoodsetRequests()
        {
            //Original complete564+25e738 observations: each raw word is safe
            //for shared initial resources. Later out-of-range model selection
            //is deliberately not inferred from that initialization proof.
            foreach (var girl in new uint[] { 0, 2, 3, 0x100, 0x80000000, uint.MaxValue })
            using (var fixture = new Fixture())
            {
                var result = Request(fixture.Manager, "RequestInitialize", fixture.Context(), girl);
                Need(!result.IsSuspended && result.ReturnValue == 0 && fixture.Manager.State == 4 &&
                    (uint)typeof(LovePlusLoverFoodManagerState).GetField("girl", BindingFlags.Instance | BindingFlags.NonPublic)
                        .GetValue(fixture.Manager) == girl && fixture.Kvs.Read(Keys[0]) == 1,
                    "564 initialization clamped/rejected the original full-u32 selected girl.");
            }
            using (var fixture = new Fixture())
            {
                fixture.Kvs.Publish(LovePlusLoverFoodManagerState.FoodsetHash, 77);
                var result = Request(fixture.Manager, "RequestFoodset", fixture.Context(0, 1), 1u, 0x100u);
                var ticket = fixture.Manager.PendingTicket; var calls = fixture.ShowCalls;
                Need(result.IsSuspended && ticket != null && fixture.Manager.State == 6 && fixture.Manager.Effect == 0x100 &&
                    fixture.Kvs.Read(LovePlusLoverFoodManagerState.FoodsetHash) == 77 &&
                    Pending(fixture.Kvs, LovePlusLoverFoodManagerState.FoodsetHash),
                    "569 did not preserve the old result while waiting for real model/resource readiness.");
                foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 7, 8, 9 } })
                {
                    result = Request(fixture.Manager, "RequestFoodset", fixture.Context(args), 222u, 999u);
                    Need(!result.IsSuspended && result.ReturnValue == args.Length && fixture.ShowCalls == calls &&
                        ReferenceEquals(ticket, fixture.Manager.PendingTicket) && fixture.Manager.ResumeValue == 2,
                        "Wrong569 arity started/waited another request or changed the pending request's return.");
                }
                Need(fixture.Manager.CompleteFoodsetPresentation(ticket) && fixture.Manager.State == 4 &&
                    fixture.Kvs.Read(LovePlusLoverFoodManagerState.FoodsetHash) == 1 &&
                    !Pending(fixture.Kvs, LovePlusLoverFoodManagerState.FoodsetHash),
                    "Actual resource/model completion did not publish the original foodset result.");
            }
        }

        private static ScenarioGameState Bits(IEnumerable<uint> recipes)
        {
            var bit = new ScenarioGameState(); foreach (var recipe in recipes) bit.WriteBitFlag(0x0400004e + recipe, 1);
            return bit;
        }
        private static bool Pending(LovePlusProcessKvs kvs, uint key) => kvs.TryReadPending(key, out var pending) && pending;
        private static uint Generate(LovePlusLoverFoodManagerState manager, ScenarioGameState bit, ScenarioGameState random, bool text) =>
            Invoke<uint>(manager, "GenerateRecipeMenu", bit, random, text);
        private static uint Select(LovePlusLoverFoodManagerState manager, uint index) => Invoke<uint>(manager, "SelectRecipeMenu", index);
        private static ScenarioCommandResult Request(LovePlusLoverFoodManagerState manager, string method,
            NativeCommandContext context, params object[] args) => Invoke<ScenarioCommandResult>(manager, method,
                new object[] { context }.Concat(args).ToArray());
        private static T Invoke<T>(object owner, string name, params object[] args)
        {
            //Narrow reflection keeps the production business API internal;
            //it does not alter any runtime owner, result, RNG or inventory.
            try { return (T)owner.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, args); }
            catch (TargetInvocationException error)
            { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static void Reject<T>(Action action) where T : Exception
        { try { action(); } catch (T) { checks++; return; } throw new InvalidOperationException("Unsupported input was accepted: " + typeof(T).Name); }
        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }

        private sealed class Fixture : IDisposable
        {
            public readonly LovePlusLoverFoodManagerState Manager;
            public readonly LovePlusProcessKvs Kvs;
            public readonly ScenarioRuntime Runtime;
            public readonly NativeCommandRegistry Commands = new NativeCommandRegistry();
            public uint[] Labels = Array.Empty<uint>();
            public int LabelCalls, ShowCalls;
            public Fixture(LovePlusLoverRecipeMenuBank bank = null)
            {
                Runtime = new ScenarioRuntime(new ScenarioGameState(), Commands); Kvs = Runtime.ProcessKvs;
                Manager = new LovePlusLoverFoodManagerState(null, 0, m => m.CompleteInitialLoad(m.PendingTicket),
                    _ => ShowCalls++, () => { }, recipeMenuBank: bank);
                Manager.BindProcessKvs(Kvs); Manager.BeginInitialize();
                Manager.BindRecipeMenuText(labels => { Labels = labels.ToArray(); LabelCalls++; });
            }
            public NativeCommandContext Context(params uint[] args)
            {
                NativeCommandContext captured = null;
                Commands.Register(65000, c => { captured = c; return ScenarioCommandResult.Completed((uint)c.Arguments.Count); }, replace: true);
                var operation = LoverDateScriptSmokeTest.Call(65000, args);
                var expression = new ScenarioExpression { kind = "operation_result", source_offset = 0 };
                var script = new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { operation },
                        state_out = new ScenarioBlockState { accumulator = expression,
                            condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                        terminator = new ScenarioTerminator { op = "return", value = expression } } }
                };
                Need(Runtime.Start(script) == ScenarioRuntimeStatus.Completed && captured != null, "Could not obtain an actual VM command context.");
                return captured;
            }
            public void Dispose() => Manager.Dispose();
        }
    }
}
