using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual671 VM dispatch, original ARM golden grades and
    /// independent Profile/Process lifetimes. No UI or device execution.</summary>
    public static class LovePlusPlayerRhythmCommandSmokeTest
    {
        private const string CodeSha = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int checks, originalMathQueries, initializedOpcodeQueries;

        public static void Run()
        {
            checks = originalMathQueries = initializedOpcodeQueries = 0;
            try
            {
                OriginalGrades();
                InitializedProfileGrades();
                AbsenceAndUnknown();
                LifetimeAndPrivateInputs();
                ExistingDateAdapter();
                Report(true, null);
            }
            catch (Exception error)
            {
                Report(false, error.ToString());
                throw;
            }
        }

        public static void RunFromCommandLine() => Run();

        private static void OriginalGrades()
        {
            var bytes = File.ReadAllBytes("tools/data/lover_biorhythm_native.json");
            using (var sha = SHA256.Create())
                Need(string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2"))) ==
                    "e44b19d2167c5b497af36b9200f8a87be78ae7bea0c261eac9b948505c71ad10",
                    "The original biorhythm fixture identity changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            Need((string)proof["schema"] == "loveplus-lover-biorhythm-native-v1" &&
                (string)proof["code_sha256"] == CodeSha, "The original code identity changed.");
            var vm = NewRuntime();
            var before = JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
            var index = 0;
            foreach (var row in proof["cases"])
            {
                var profile = Profile((int)row[1], (int)row[2]);
                var baseDate = new DateTime((int)row[0], 4, 9);
                var clock = new DateTime((int)row[3], (int)row[4], (int)row[5]);
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(new byte[] { 0, 1, 2, 255 }[index++ % 4]);
                LovePlusPlayerRhythmCommands.Bind(vm, Inputs(profile, baseDate, clock));
                for (uint axis = 0; axis < 4; axis++)
                {
                    Need(Query(vm, 671, axis) == (uint)row[7 + (int)axis * 2], "Original ARM grade differs: " + row + "/" + axis);
                    originalMathQueries++;
                }
            }
            Need(originalMathQueries == 2880, "The original grade comparison lost cases.");
            Need(JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()) == before,
                "Rhythm queries mutated save state or consumed shared RNG.");
        }

        //750290 ->75b50c initializes8aabf8 to-3155673600000;
        //the actual3e3fd8 constructor copies1900-01-01 into Profile+38.
        //These216 full-opcode87 observations are retained in
        //build/friend-affection-personality-command-review-20261117/player/initialized-profile-native.json.
        private static readonly int[][] InitializedCases =
        {
            new[] { 1, 1, 2012, 4, 9, 0, 1, 4, 2, 6 },
            new[] { 1, 1, 2026, 11, 17, 12, 1, 5, 7, 4 },
            new[] { 1, 1, 2027, 1, 1, 23, 1, 1, 1, 1 },
            new[] { 2, 29, 2012, 4, 9, 0, 7, 6, 1, 2 },
            new[] { 2, 29, 2026, 11, 17, 12, 7, 3, 3, 3 },
            new[] { 2, 29, 2027, 1, 1, 23, 8, 2, 2, 7 },
            new[] { 12, 31, 2012, 4, 9, 0, 5, 4, 2, 3 },
            new[] { 12, 31, 2026, 11, 17, 12, 4, 5, 8, 2 },
            new[] { 12, 31, 2027, 1, 1, 23, 3, 1, 2, 6 }
        };

        private static void InitializedProfileGrades()
        {
            var vm = NewRuntime();
            foreach (var row in InitializedCases)
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay);
                LovePlusPlayerRhythmCommands.Bind(vm, Inputs(Profile(row[0], row[1]), new DateTime(1900, 1, 1),
                    new DateTime(row[2], row[3], row[4], row[5], 0, 0)));
                foreach (var selector in new uint[] { 0, 1, 2, 3, 4, uint.MaxValue })
                {
                    var expected = (uint)row[6 + (selector < 4 ? (int)selector : 1)];
                    Need(Query(vm, 671, selector) == expected, "Initialized Profile1900/full-u32/replay original grade differs.");
                    initializedOpcodeQueries++;
                }
            }
            Need(initializedOpcodeQueries == 216, "The initialized constructor opcode matrix lost cases.");
        }

        private static void AbsenceAndUnknown()
        {
            var vm = NewRuntime();
            Need(Query(vm, 671) == 0 && Query(vm, 671, 0, 1) == 2 && Query(vm, 671, 0, 1, 2) == 3,
                "Arity failure inspected an unbound owner.");
            Fault(vm, typeof(NotSupportedException), 0);
            LovePlusPlayerRhythmCommands.Bind(vm, new LovePlusPlayerRhythmCommands.Inputs { ProcessPresent = false });
            Need(Query(vm, 671, 0) == 1, "An explicitly absent Process did not preserve argc.");
            LovePlusPlayerRhythmCommands.Bind(vm, new LovePlusPlayerRhythmCommands.Inputs());
            Fault(vm, typeof(NotSupportedException), 0);
            LovePlusPlayerRhythmCommands.Bind(vm, new LovePlusPlayerRhythmCommands.Inputs { ProcessPresent = true });
            Fault(vm, typeof(NotSupportedException), 0);
            LovePlusPlayerRhythmCommands.Bind(vm, new LovePlusPlayerRhythmCommands.Inputs
            {
                ProcessPresent = true, ProfilePresent = false,
                BaseDate = () => throw new Exception("Absent Profile read a base date."),
                Clock = () => throw new Exception("Absent Profile read a clock.")
            });
            Need(Query(vm, 671, 0) == 4, "Missing Profile was confused with an unknown present Profile.");
            var input = Inputs(null, new DateTime(1900, 1, 1), new DateTime(2012, 4, 9));
            LovePlusPlayerRhythmCommands.Bind(vm, input); Fault(vm, typeof(NotSupportedException), 0);
            input.Profile = Profile(1, 1); input.BaseDate = () => null;
            LovePlusPlayerRhythmCommands.Bind(vm, input); Fault(vm, typeof(NotSupportedException), 0);
            input.BaseDate = () => new DateTime(1900, 1, 1); input.Clock = () => null;
            LovePlusPlayerRhythmCommands.Bind(vm, input); Fault(vm, typeof(NotSupportedException), 0);
            LovePlusPlayerRhythmCommands.Retire(vm);
            Need(Query(vm, 671, 0, 1) == 2, "Arity failure inspected a retired owner.");
        }

        private static void LifetimeAndPrivateInputs()
        {
            var vm = NewRuntime();
            var valid = true;
            var input = Inputs(Profile(1, 1), new DateTime(1900, 1, 1), new DateTime(2012, 4, 9));
            input.Validate = () => { if (!valid) throw new ObjectDisposedException("rhythm-parent"); };
            LovePlusPlayerRhythmCommands.Bind(vm, input);
            Need(Query(vm, 671, 0) == 1, "Private Profile did not produce its original grade.");
            input.ProfilePresent = false;
            Need(Query(vm, 671, 0) == 1, "Caller mutation replaced the sealed Profile presence.");
            vm.BindScriptClock(new DateTime(2027, 1, 1));
            Need(Query(vm, 671, 1) == 4, "Rhythm borrowed an unrelated runtime clock.");
            var foreign = new ScenarioRuntime(vm.GameState, LovePlusNativeCommands.CreateDefault(null));
            Fault(foreign, typeof(NotSupportedException), 0);
            valid = false; Fault(vm, typeof(ObjectDisposedException), 0); valid = true;
            LovePlusPlayerRhythmCommands.Retire(vm); Fault(vm, typeof(InvalidOperationException), 0);
            input.ProfilePresent = true;
            LovePlusPlayerRhythmCommands.Bind(vm, input);
            Need(Query(vm, 671, 0) == 1, "Retired binding poisoned its replacement.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Fault(vm, typeof(InvalidOperationException), 0);
            LovePlusPlayerRhythmCommands.Bind(vm, input);
            using (var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(),
                LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2012, 4, 9, 12, 0, 0), 12, 0)))
            {
                vm.LoverDateStageContext = stage;
                Fault(vm, typeof(InvalidOperationException), 0);
                LovePlusPlayerRhythmCommands.Bind(vm, input);
                Need(Query(vm, 671, 0) == 1, "Bound Date stage changed the explicit Process clock.");
                stage.Dispose(); Fault(vm, typeof(InvalidOperationException), 0);
            }
        }

        private static void ExistingDateAdapter()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var clock = new DateTime(2009, 12, 31);
            LovePlusLoverDateClockQueries.Configure(commands, Profile(1, 1), new DateTime(2011, 4, 9), () => clock, null);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
            Need(Query(vm, 671, 0) == 6 && Query(vm, 670, 0) == 52,
                "Existing explicit Date rhythm inputs were lost.");
            LovePlusPlayerRhythmCommands.Bind(vm, Inputs(Profile(1, 1), new DateTime(1900, 1, 1), new DateTime(2012, 4, 9)));
            Need(Query(vm, 671, 0) == 1, "Date671 did not delegate to the actual common Profile owner.");
            Need(Query(vm, 670, 0) == 52, "The671 adapter changed the independent670 query.");
        }

        private static LovePlusPlayerRhythmCommands.Inputs Inputs(LovePlusPlayerProfile profile, DateTime date, DateTime clock) =>
            new LovePlusPlayerRhythmCommands.Inputs
            { ProcessPresent = true, ProfilePresent = true, Profile = profile, BaseDate = () => date, Clock = () => clock };

        private static LovePlusPlayerProfile Profile(int month, int day) =>
            new LovePlusPlayerProfile("山田", "太郎", "やまだ", "たろう", month, day);

        private static ScenarioRuntime NewRuntime() =>
            new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));

        private static uint Query(ScenarioRuntime vm, int native, params uint[] arguments)
        {
            var status = vm.Start(Program(native, arguments));
            Need(status == ScenarioRuntimeStatus.Completed, "Rhythm VM failed: " + vm.Error);
            Need(vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0, "Pure rhythm query created an async wait.");
            return vm.ReturnValue;
        }

        private static ScenarioObjectIr Program(int native, uint[] arguments)
        {
            var operation = new ScenarioOperation
            {
                op = "call_native", function_id = native, argument_count = arguments.Length, source_offsets = new[] { 0, 1 },
                arguments = arguments.Select((value, index) => new ScenarioArgument
                { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
            };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { operation },
                    state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
        }

        private static void Fault(ScenarioRuntime vm, Type type, params uint[] arguments)
        {
            var status = vm.Start(Program(671, arguments));
            Need(status == ScenarioRuntimeStatus.Faulted && type.IsInstanceOfType(vm.Error),
                "The expected rhythm input/lifetime rejection did not occur: " + vm.Error);
        }

        private static void Need(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Report(bool passed, string error)
        {
            var report = JsonConvert.SerializeObject(new
            {
                schema = "loveplus-friend-state-rhythm-test-v1", passed, code_sha256 = CodeSha, checks,
                original_math_queries = originalMathQueries, initialized_opcode_queries = initializedOpcodeQueries,
                initialized_profile_date = "1900-01-01", natural_routes = false, pixels = false, device = false, error
            }, Formatting.Indented);
            var output = Environment.GetEnvironmentVariable("LOVEPLUS_FRIEND_STATE_RHYTHM_REPORT");
            if (string.IsNullOrWhiteSpace(output)) Console.WriteLine(report);
            else
            {
                var full = Path.GetFullPath(output);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllText(full, report + Environment.NewLine);
            }
        }
    }
}
