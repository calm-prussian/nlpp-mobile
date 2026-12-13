using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Production registration and lifecycle integration, alongside
    /// the native-backed model, text and independent-bank companion suites.</summary>
    public static class FoodAuxiliaryCommandSmokeTest
    {
        private static int checks;
        private static readonly int[] modelIds = { 566, 698, 744, 745, 755, 756, 827, 828 };
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            DefaultContracts(); LiveMessages(); CompletionUnlink(); RetiredRegistrations();
            return "LOVEPLUS_FOOD_AUXILIARY_COMMAND_PASS checks=" + checks +
                " default-and-live-registration/arity/real-selector/fullword/floatbits/piece/noop/697-completion-unlink/old-VM; UI=existing device=0";
        }

        private static void DefaultContracts()
        {
            foreach (var id in modelIds)
            for (var argc = 0; argc <= 5; argc++)
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                LovePlusFoodDrawCommands.Bind(vm, new LovePlusFoodDrawCommands.Inputs
                { ManagerPresent = false, FoodChildPresent = false, ProcessKvsPresent = null });
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
                Need(Query(vm, id, Enumerable.Repeat(1u, argc).ToArray()) == argc,
                    "Default model command did not preserve arity: " + id);
                Need(before == Newtonsoft.Json.JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()),
                    "Absent model command wrote invented persistent state: " + id);
            }
            foreach (var id in new[] { 607, 826 })
            for (var argc = 0; argc <= 7; argc++)
            {
                var vm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null))
                { RejectGenericPortableCommands = true };
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
                Need(Query(vm, id, Enumerable.Repeat(uint.MaxValue, argc).ToArray()) == argc,
                    "Retail no-op required a guessed host or returned a business value: " + id);
                Need(before == Newtonsoft.Json.JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()),
                    "Retail no-op wrote native cache: " + id);
            }
        }

        private static void LiveMessages()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
            using (var manager = Manager())
            {
                manager.Configure(commands, vm); manager.BeginInitialize();
                Need(Query(vm, 566, 0x80000000) == 1 && manager.MenuSelector == 0x80000000,
                    "566 narrowed the original selector or changed its owner.");
                manager.BeginFoodset(405);
                Query(vm, 744, 0);
                var dish = manager.Dishes.First(d => d.IsVisible);
                Need(dish.HasBodyClone, "744 failed to create the real logical body clone.");
                Query(vm, 755, Bits(3), Bits(2), Bits(1), 0);
                Query(vm, 756, Bits(60), Bits(50), Bits(40), 0);
                Need(dish.Position.SequenceEqual(new[] { 1f, 2f, 3f }) &&
                    Math.Abs(dish.Rotation[0] - 40f * 0.01745329238474369f) < .000001f,
                    "755/756 changed float word order or original degree conversion.");
                Query(vm, 745, 0); Need(!dish.HasBodyClone, "745 retained the clone wrapper.");
                Query(vm, 827, 0, 4); Query(vm, 828, 257);
                Need(manager.PieceLength == 4 && manager.PieceType == 1,
                    "827 signed numeric arguments or828 low byte differ.");
                Query(vm, 697, 31); Query(vm, 698, 7, 8, 9);
                Need(!manager.FoodsetLinked && manager.FoodsetBone == 31,
                    "698 incorrectly gated arity or cleared the retained bone token.");
                manager.Release(); Need(manager.MenuSelector == 0x80000000, "565 destroyed566's retained selector.");
            }
        }

        private static void CompletionUnlink()
        {
            foreach (var lunchBox in new[] { false, true })
            {
                using var manager = new LovePlusLoverFoodManagerState(null, 0, m => m.CompleteInitialLoad(m.PendingTicket), _ => { }, () => { });
                manager.BeginInitialize(); manager.LinkFoodset(31);
                if (lunchBox) manager.BeginLunchBox(246808); else manager.BeginFoodset(405);
                var ticket = manager.PendingTicket;
                Need(manager.FoodsetLinked && manager.FoodsetBone == 31,
                    "Teardown/construction cleared the link before original state8.");
                Need(manager.CompleteFoodsetPresentation(ticket) && !manager.FoodsetLinked && manager.FoodsetBone == 31,
                    "Actual completion omitted original26779c(child,0) or cleared token.");
                manager.LinkFoodset(43);
                Need(!manager.CompleteFoodsetPresentation(ticket) && manager.FoodsetLinked && manager.FoodsetBone == 43,
                    "A stale completion unlinked a newer command's bone.");
            }
        }

        private static void RetiredRegistrations()
        {
            foreach (var id in modelIds)
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
                using var manager = Manager();
                manager.Configure(commands, vm);
                var nextCommands = LovePlusNativeCommands.CreateDefault(null);
                manager.Configure(nextCommands, new ScenarioRuntime(new ScenarioGameState(), nextCommands));
                Need(vm.Start(ScriptRandomAndFoodOffsetCommandSmokeTest.Program(
                    ScriptRandomAndFoodOffsetCommandSmokeTest.Call(id, 0))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is InvalidOperationException, "Old model registration reached the new scene: " + id);
            }
        }

        private static LovePlusLoverFoodManagerState Manager() => new(null, 0,
            m => m.CompleteInitialLoad(m.PendingTicket), m => m.CompleteFoodsetPresentation(m.PendingTicket), () => { });
        private static uint Bits(float value) => unchecked((uint)BitConverter.SingleToInt32Bits(value));
        private static uint Query(ScenarioRuntime vm, int id, params uint[] args)
        {
            Need(vm.Start(ScriptRandomAndFoodOffsetCommandSmokeTest.Program(
                ScriptRandomAndFoodOffsetCommandSmokeTest.Call(id, 0, args))) == ScenarioRuntimeStatus.Completed,
                "Food auxiliary command failed: " + id + ": " + vm.Error);
            return vm.ReturnValue;
        }
        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
