using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class UniqueRandomCommandSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static readonly ScenarioUniqueRandom.Seed Seed = new(new DateTime(2026, 11, 14, 18, 31, 59), 2, 29);
        private static int checks, cases;

        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = cases = 0;
            var bytes = File.ReadAllBytes("tools/data/unique_random_native.json");
            Need(Digest(bytes) == "4058eb447a6a20a3b116ffd1ddfe799ac2d6703528282920a152572e82f605e1" &&
                Digest(File.ReadAllBytes("extracted/partition0/exefs/code.bin")) == CodeHash,
                "Original unique-random fixture or code changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            Need((string)proof["code_sha256"] == CodeHash && (int)proof["random_calls"] == 0,
                "Unique random no longer uses the locked original mode1 sequence.");
            foreach (var row in proof["rows"]) NativeSequence(row);
            AbiAndAbsence(); UnknownAndZeroCapacity(); SharedProcessLifetime();
            return "LOVEPLUS_UNIQUE_RANDOM_COMMAND_PASS cases=" + cases + " checks=" + checks +
                " original747-748-849/45-sequences/arity/byte-narrowing/no-shared-RNG/actual-Process/nested/resume/replacement/retirement; UI=none device=0";
        }

        private sealed class Fixture
        {
            public readonly NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
            public readonly ScenarioGameState State = new();
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusUniqueRandomCommands.Inputs Inputs = new();
            public Fixture(byte replay = 0)
            {
                Vm = new ScenarioRuntime(State, Commands)
                {
                    RejectGenericPortableCommands = true,
                    LoverScriptProcess = new LovePlusLoverScriptProcessState(replay), UniqueRandomSeed = () => Seed
                };
                LovePlusUniqueRandomCommands.Bind(Vm, Inputs);
            }
            public uint Run(int native, params uint[] args)
            {
                Need(Vm.Start(Program(Call(native, 10, args))) == ScenarioRuntimeStatus.Completed,
                    "Unique command failed: " + native + " " + Vm.Error);
                Need(Vm.PendingTicket == null && Vm.RegisteredAsyncCommands.Count == 0,
                    "Unique command unexpectedly started a UI or wait.");
                return Vm.ReturnValue;
            }
        }

        private static void NativeSequence(JToken row)
        {
            var f = new Fixture();
            var clock = row["clock"].Values<int>().ToArray();
            var birthday = row["birthday"].Values<int>().ToArray();
            f.Vm.UniqueRandomSeed = () => new ScenarioUniqueRandom.Seed(
                new DateTime(clock[0], clock[1], clock[2], clock[3], clock[4], clock[5]), birthday[0], birthday[1]);
            var random = f.State.CaptureRandomState();
            for (var repeat = 0; repeat < 2; repeat++)
            {
                Need(f.Run(747, (uint)row["capacity"]) == 1, "747 failed to preserve original arity.");
                foreach (var draw in row["results"])
                    Need(f.Run(748, (uint)draw["bound"]) == (uint)draw["result"],
                        "Original seed/byte bound/history/retry result differs: " + draw);
                //A second747 must replace this used history, not append to it.
            }
            Need(f.Run(849) == 0 && !f.Vm.UniqueRandom.HasOwner && f.Run(748, 13) == 0,
                "849 left the original transient child alive.");
            Need(f.State.CaptureRandomState().SequenceEqual(random), "Unique random consumed the shared game RNG.");
            cases++;
        }

        private static void AbiAndAbsence()
        {
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            foreach (var present in new[] { false, true })
            foreach (var native in new[] { 747, 849 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 3 }, new uint[] { 17, 257 } })
            {
                var f = new Fixture(replay); var control = new ScenarioUniqueRandom();
                f.Vm.UniqueRandom.Initialize(3, Seed); control.Initialize(3, Seed);
                Need(f.Vm.UniqueRandom.Next(13) == control.Next(13), "The history fixture differs.");
                f.Inputs.ProcessPresent = present;
                if (!present) f.Vm.UniqueRandomSeed = () => throw new InvalidOperationException("Absent Process consulted seed");
                var random = f.State.CaptureRandomState();
                Need(f.Run(native, args) == args.Length, "Init/delete returned a status instead of original arity.");
                if (!present)
                    Need(f.Run(748, 7) == 0 && f.Vm.UniqueRandom.HasOwner &&
                        f.Vm.UniqueRandom.Next(17) == control.Next(17), "Missing Process mutated or consumed its existing child.");
                else if (native == 849)
                    Need(!f.Vm.UniqueRandom.HasOwner && f.Run(748, 7) == 0, "Delete did not retire the same child.");
                else if (args.Length != 0)
                {
                    var expected = new ScenarioUniqueRandom(); expected.Initialize(unchecked((byte)args.Last()), Seed);
                    Need(f.Run(748, 11, 257) == expected.Next(1), "Unique arguments did not use the last unsigned byte.");
                }
                Need(f.State.CaptureRandomState().SequenceEqual(random), "ABI/no-owner path consumed shared RNG.");
                cases++;
            }
        }

        private static void UnknownAndZeroCapacity()
        {
            var f = new Fixture(); var control = new ScenarioUniqueRandom();
            f.Vm.UniqueRandom.Initialize(3, Seed); control.Initialize(3, Seed);
            f.Vm.UniqueRandom.Next(7); control.Next(7);
            f.Vm.UniqueRandomSeed = () => throw new NotSupportedException("Unknown original raw birthday year");
            Need(f.Vm.Start(Program(Call(747, 10, 3))) == ScenarioRuntimeStatus.Faulted &&
                f.Vm.Error is NotSupportedException && f.Vm.UniqueRandom.Next(13) == control.Next(13),
                "Unknown native seed was invented or destroyed the previous usable child.");
            f.Vm.UniqueRandomSeed = () => Seed;
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { 256 }, new uint[] { 3, 0 } })
            {
                Need(f.Run(747, args) == args.Length && f.Vm.UniqueRandom.HasOwner,
                    "Zero-capacity original child was silently discarded or resized.");
                Need(f.Vm.Start(Program(Call(748, 10, 7))) == ScenarioRuntimeStatus.Faulted &&
                    f.Vm.Error is NotSupportedException, "Unsafe zero-capacity native draw fabricated a value.");
            }
            cases++;
        }

        private static void SharedProcessLifetime()
        {
            var f = new Fixture(); var control = new ScenarioUniqueRandom(); control.Initialize(3, Seed);
            f.Run(747, 3);
            var other = new ScenarioRuntime(f.State, f.Commands) { LoverScriptProcess = f.Vm.LoverScriptProcess };
            Need(ReferenceEquals(f.Vm.UniqueRandom, other.UniqueRandom), "Two VMs split the actual Process+17c child.");
            Need(f.Run(748, 7) == control.Next(7) &&
                other.Start(Program(Call(748, 10, 7))) == ScenarioRuntimeStatus.Completed &&
                other.ReturnValue == control.Next(7), "Borrowed VM/root replaced the actual sequence history.");

            const ulong childToken = 0x1403840000110000UL;
            var child = Program(Call(748, 100, 7)); child.index = 1;
            child.route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(childToken >> 32), dispatch_route_low = 0x110000 };
            var nested = new ScenarioRuntime(f.State, f.Commands, scriptResolver: new ScenarioScriptCatalog().Add(child))
                { LoverScriptProcess = f.Vm.LoverScriptProcess };
            f.Commands.Register(65002, _ => ScenarioCommandResult.CallingScript(childToken));
            Need(nested.Start(Program(Call(65002, 10))) == ScenarioRuntimeStatus.Completed &&
                nested.ReturnValue == control.Next(7), "Nested CALL/RETURN separated or cleared unique history.");

            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Timer, 1);
            f.Commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
            Need(f.Vm.Start(Program(Call(65000, 10), Call(748, 20, 7))) == ScenarioRuntimeStatus.Suspended &&
                f.Vm.Resume(ticket) == ScenarioRuntimeStatus.Completed && f.Vm.ReturnValue == control.Next(7),
                "Resume replaced or cleared the same unique child.");

            var retired = f.Vm.UniqueRandom;
            f.Vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(f.Vm.Start(Program(Call(849, 10))) == ScenarioRuntimeStatus.Faulted &&
                f.Vm.Error is InvalidOperationException && retired.Next(7) == control.Next(7),
                "An old binding could destroy a replacement Process or consume its old child.");
            LovePlusUniqueRandomCommands.Bind(f.Vm, f.Inputs);
            Need(f.Run(748, 7) == 0 && !ReferenceEquals(retired, f.Vm.UniqueRandom),
                "New Process inherited a retired Process's child.");
            f.Inputs.Validate = () => throw new InvalidOperationException("Retired actual scene");
            Need(f.Vm.Start(Program(Call(747, 10, 3))) == ScenarioRuntimeStatus.Faulted &&
                !f.Vm.UniqueRandom.HasOwner, "Retired scene recreated a unique child.");
            cases++;
        }

        private static string Digest(byte[] bytes)
        { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2"))); }
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
