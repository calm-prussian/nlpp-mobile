using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>109 original opcode matrix and actual restored telephone
    /// transaction bindings. Direct byte changes are controlled owner-memory
    /// fixtures, not natural production of those special-day values. Existing
    /// incoming birthday/anniversary cases use the actual calendar producer.
    /// The bounded command bodies do not establish outgoing8 or new UI.</summary>
    public static class TelephoneSpecialDayCommandSmokeTest
    {
        private const ulong RootToken = 0x1403840000100000ul, ChildToken = 0x1403840000110000ul;
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static int checks, cases;

        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var bytes = File.ReadAllBytes(Path.Combine(root, "tools/data/special_day_queries_native.json"));
            Need(Digest(bytes) == "146c19280c760099ee6f6a22b22ce6dfcf20f9fb32f1606980dee1ef5b80b5a9",
                "Frozen original special-day opcode fixture changed; regenerate and review it first.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            Need((string)proof["schema"] == "loveplus-special-day-queries-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" &&
                Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) == (string)proof["code_sha256"],
                "Original109 fixture/native identity changed.");
            VerifyOriginalMatrix(proof);
            VerifyDefaultAndDynamicOwner();
            VerifyLifetime();
            for (var girl = 0; girl < 3; girl++)
                foreach (var kind in new[] { "incoming-birthday", "incoming-anniversary", "conversation", "answerphone", "cancellation", "invitation" })
                    VerifyActualTransaction(girl, kind);
            VerifyBootstrapRetirement();
            Debug.Log("LOVEPLUS_TELEPHONE_SPECIAL_DAY_OK checks=" + checks + " cases=" + cases +
                " original640-opcode/all256-byte/arity/Process-Telephone-presence/replay/dynamic-owner/nested/same-VM/actual-incoming-calendar/ordinary-answerphone-cancel-invitation/commit/retire/foreign/replaced/Bootstrap-retire/no-KVS-RNG-UI;" +
                " controlled-component-body-and-byte-memory=1 outgoing8-entry=0 natural-full-telephone-flow=0 device=0");
        }

        private static void VerifyOriginalMatrix(JObject proof)
        {
            var rows = proof["cases"].Where(row => (int)row["native"] == 109).ToArray();
            Need(rows.Length == 640 && rows.Where(row => (bool?)row["full_byte_scan"] == true)
                .Select(row => (int)row["condition"]).Distinct().Count() == 256, "Original109 matrix scope changed.");
            foreach (var row in rows)
            {
                var state = Poison(); var before = Fingerprint(state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var present = (bool)row["process_present"]; var telephone = (bool)row["telephone_present"];
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = present ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null };
                var owner = Owner(state, (byte)row["condition"]);
                if (present && telephone) LovePlusTelephoneSpecialDayCommands.ConfigureTransaction(commands, vm, owner, () => true);
                else LovePlusTelephoneSpecialDayCommands.Configure(commands, vm, new LovePlusTelephoneSpecialDayCommands.Inputs
                {
                    ProcessPresent = present, TelephonePresent = telephone,
                    ReadSpecialDay = () => throw new InvalidOperationException("Absent original owner was read.")
                });
                Need(vm.Start(Object(RootToken, new[] { Call(109, 0, row["arguments"].Values<uint>().ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "Original109 opcode differs: " + row);
                Need(Fingerprint(state) == before, "109 wrote native args/history/clock/RNG or dispatched a UI.");
                Need(commands.GetImplementationStatus(109) != NativeCommandImplementationStatus.DevelopmentFallback,
                    "109 used a development fallback.");
                cases++;
            }
        }

        private static void VerifyDefaultAndDynamicOwner()
        {
            foreach (var arity in new[] { 0, 1, 2, 7 })
            {
                var state = Poison(); var before = Fingerprint(state);
                //A global manager with a nonzero byte is deliberately unrelated
                //to this VM's missing Process+8c observation.
                LovePlusLoverTelephoneManagerSession.For(state).ApplyReturnedManager(
                    new LovePlusLoverDateParentReturn.TelephoneManager { condition_45 = 255 });
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                Need(vm.Start(Object(RootToken, new[] { Call(109, 0, Enumerable.Repeat(uint.MaxValue, arity).ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == arity, "Unbound109 borrowed the global manager instead of preserving arity.");
                Need(before == Fingerprint(state), "Default absent Telephone109 mutated saved roots."); cases++;
            }
            foreach (var typed in new[] { false, true })
            {
                var state = Poison(); var before = Fingerprint(state);
                var observed = new List<uint>();
                var child = Object(ChildToken, new[] { Call(65000, 100), Call(109, 110, uint.MaxValue), Observe(120, 110) }, Result(110), 1);
                var script = Object(RootToken, new[] { Call(109, 0, 1, 2, 3), Observe(1, 0),
                    new ScenarioOperation { op = "dispatch_token64", source_offsets = new[] { 2 },
                        token_hex = "0x" + ChildToken.ToString("x16"),
                        target_route_high = (uint)(ChildToken >> 32), target_route_low = (uint)(ChildToken & 0xffff0000), entry_selector = 0 } }, Constant(0));
                var resolver = new ScenarioScriptCatalog().Add(child);
                var nestedCommands = LovePlusNativeCommands.CreateDefault(null);
                var actual = new ScenarioRuntime(state, nestedCommands, scriptResolver: resolver) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = typed ? new LovePlusLoverScriptProcessState(3) : null };
                var nestedOwner = Owner(state, 128);
                nestedCommands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                nestedCommands.Register(65000, _ => { SetCondition(nestedOwner, 255); return ScenarioCommandResult.Completed(); });
                LovePlusTelephoneSpecialDayCommands.ConfigureTransaction(nestedCommands, actual, nestedOwner, () => true);
                NeedRejected(() => LovePlusTelephoneSpecialDayCommands.ConfigureTransaction(nestedCommands,
                    new ScenarioRuntime(state, nestedCommands), nestedOwner, () => true),
                    "One actual Telephone transaction was rebound to another VM.");
                var status = actual.Start(script);
                Need(status == ScenarioRuntimeStatus.Completed,
                    "Nested109 fixture did not END: typed=" + typed + " status=" + status + " error=" + actual.Error +
                    " observed=" + string.Join(",", observed) + " depth=" + actual.TokenCallDepth);
                Need(observed.SequenceEqual(new uint[] { 128, 255 }),
                    "109 did not read the changed unsigned byte from the same nested owner: typed=" + typed +
                    " observed=" + string.Join(",", observed));
                Need(actual.TokenCallDepth == 0, "Nested109 left a token frame after END.");
                Need(before == Fingerprint(state), "Dynamic/nested109 changed persistent state or RNG."); cases++;
            }
        }

        private static void VerifyLifetime()
        {
            foreach (var kind in new[] { "foreign", "replaced", "active", "host", "completed", "revision", "retired" })
            {
                var state = Poison(); var commands = LovePlusNativeCommands.CreateDefault(null);
                var process = new LovePlusLoverScriptProcessState(0);
                var vm = new ScenarioRuntime(state, commands) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                var owner = Owner(state, 0xc8); var active = true; var host = true;
                LovePlusTelephoneSpecialDayCommands.ConfigureTransaction(commands, vm, owner, () => active);
                LovePlusTelephoneSpecialDayCommands.BindHostValidation(vm, () =>
                { if (!host) throw new InvalidOperationException("Actual telephone host retired."); });
                var caller = vm;
                switch (kind)
                {
                    case "foreign": caller = new ScenarioRuntime(state, commands) { LoverScriptProcess = process }; break;
                    case "replaced": vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(0); break;
                    case "active": active = false; break;
                    case "host": host = false; break;
                    case "completed": owner.CompleteOriginalScript(state, false); break;
                    case "revision": LovePlusLoverTelephoneManagerSession.For(state).ApplyReturnedManager(
                        new LovePlusLoverDateParentReturn.TelephoneManager()); break;
                    case "retired":
                        LovePlusTelephoneSpecialDayCommands.Retire(vm);
                        LovePlusTelephoneSpecialDayCommands.ConfigureDefault(commands);
                        NeedRejected(() => LovePlusTelephoneSpecialDayCommands.ConfigureTransaction(commands, vm, owner, () => true),
                            "A retired Telephone owner was configured again.");
                        break;
                }
                var before = Fingerprint(state);
                Need(caller.Start(Object(RootToken, new[] { Call(109, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                    caller.Error is InvalidOperationException, "109 accepted its " + kind + " owner/VM.");
                Need(before == Fingerprint(state), "Rejected109 mutated saved roots."); cases++;
            }
        }

        private static void VerifyActualTransaction(int girl, string kind)
        {
            var state = new ScenarioGameState();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
            new LovePlusLoverDateParentReturn(state).InitializeNewSave();
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.Relationship((uint)girl).SetCharacterType(girl == 1 ? 1 : 0);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), date);
            progression.LoverMode.ApplyClockFeeling(240);
            progression.PlayerActive.Add(100 - progression.PlayerActive.Current);
            var now = new DateTime(2012, 4, 9, kind.StartsWith("incoming", StringComparison.Ordinal) ? 0 : 18, 0, 0);
            if (kind == "cancellation")
            {
                //Use the same verified record shape as the existing actual
                //cancellation tests: status1 is active, with a real future
                //date/spot and an explicitly observed non-empty native clock.
                //The transaction then performs its own original cancellation;
                //do not bypass its HasDate admission check.
                var appointments = progression.LoverMode.Appointments.CaptureSnapshot();
                appointments.records[0].date = new DateTime(2012, 4, 15, 12, 0, 0).ToString("O");
                appointments.records[0].native_empty_date_known = false;
                appointments.records[0].spot = 201;
                appointments.records[0].status = 1;
                appointments.records[0].flags = 0xa0;
                progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointments));
                Need(progression.LoverMode.Appointments.HasDate, "Controlled cancellation source lacks its actual active appointment.");
            }
            Need(progression.LoverMode.IsActive && progression.LoverMode.CharacterType.HasValue &&
                progression.LoverMode.Feeling.HasValue && progression.LoverMode.Friendship.HasValue &&
                progression.LoverMode.Appointments != null && progression.PlayerActive.Effective >= 8,
                "Actual telephone fixture lacks the restored relationship/appointment/Active owners: girl=" + girl + " kind=" + kind);
            var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("姓", "名", "せい", "めい", 4,
                kind == "incoming-birthday" ? 9 : 10), new DateTime(2012, 4, 9), girl);
            ScenarioGameState transactionState;
            Action<NativeCommandRegistry, ScenarioRuntime, LovePlusFriendSpotVisitContext> configure;
            Action<ScenarioRuntime> commit;
            uint expected;
            if (kind.StartsWith("incoming", StringComparison.Ordinal))
            {
                new LovePlusLoverIncomingTelephoneState(state).ObserveClock(now.AddMinutes(-1));
                var manager = LovePlusLoverTelephoneManagerSession.For(state);
                Need(manager.PollIncoming(state, progression.LoverMode, LovePlusLoverDayState.CreateFresh(now), calendar, now, 0, false) &&
                    manager.IncomingKind == 4, "Actual calendar did not produce the restored special incoming call.");
                var transaction = new LovePlusLoverIncomingTelephoneTransaction(state, progression.LoverMode, now, calendar);
                transactionState = transaction.State; configure = transaction.Configure; commit = transaction.Commit;
                expected = kind == "incoming-birthday" ? 1u : 2u;
            }
            else if (kind == "cancellation")
            {
                var transaction = new LovePlusLoverCancellationTransaction(state, progression, now, false);
                transactionState = transaction.State; configure = transaction.Configure; commit = transaction.Commit; expected = 0;
            }
            else if (kind == "invitation")
            {
                var transaction = new LovePlusLoverInvitationTransaction(state, progression, now, (_, __) => false, _ => false);
                transactionState = transaction.State;
                configure = (commands, runtime, visit) => transaction.Configure(commands, runtime, visit,
                    _ => throw new InvalidOperationException("Bounded109 component opened an appointment UI."));
                commit = transaction.Commit; expected = 0;
            }
            else
            {
                if (kind == "answerphone") new LovePlusLoverDateParentReturn(state).ObserveRecentCall(3,
                    checked((ulong)((now.Ticks - new DateTime(2000, 1, 1).Ticks) / TimeSpan.TicksPerMillisecond)));
                var transaction = kind == "answerphone" ? LovePlusLoverTelephoneTransaction.CreateAnswerphone(state, progression.LoverMode, now) :
                    new LovePlusLoverTelephoneTransaction(state, progression.LoverMode, now, false);
                transactionState = transaction.State; configure = transaction.Configure; commit = transaction.Commit; expected = 0;
            }
            var source = Fingerprint(state); var before = Fingerprint(transactionState);
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(transactionState, registry) { RejectGenericPortableCommands = true };
            //Production telephone scenes currently model their already-created
            //ScriptProcess by this actual VM, without a typed component.
            configure(registry, vm, new LovePlusFriendSpotVisitContext(date, mode: 1, lover: progression.LoverMode,
                nativeDateContextPresent: false));
            var observed = new List<uint>();
            registry.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
            Need(vm.Start(Object(RootToken, new[] { Call(109, 0), Observe(1, 0), Call(109, 2, 0xffffffff, 17), Observe(3, 2) }, Result(2))) ==
                ScenarioRuntimeStatus.Completed && observed.SequenceEqual(new[] { expected, expected }), "Actual " + kind + "109 binding failed: " + vm.Error);
            Need(before == Fingerprint(transactionState) && source == Fingerprint(state), "109 published or changed its actual transaction roots before END commit.");
            commit(vm);
            Need(vm.Start(Object(RootToken, new[] { Call(109, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                vm.Error is InvalidOperationException, "Committed " + kind + "109 callback remained callable.");
            cases++;
        }

        private static void VerifyBootstrapRetirement()
        {
            var go = new GameObject("Telephone special-day retirement smoke"); go.SetActive(false);
            try
            {
                var bootstrap = go.AddComponent<LovePlusDemoBootstrap>();
                var state = Poison(); var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands);
                LovePlusTelephoneSpecialDayCommands.ConfigureTransaction(commands, vm, Owner(state, 2), () => true);
                typeof(LovePlusDemoBootstrap).GetField("loverTelephoneSpecialDayRuntime", Instance).SetValue(bootstrap, vm);
                typeof(LovePlusDemoBootstrap).GetMethod("DisposeLoverTelephoneScriptBindings", Instance).Invoke(bootstrap, null);
                Need(typeof(LovePlusDemoBootstrap).GetField("loverTelephoneSpecialDayRuntime", Instance).GetValue(bootstrap) == null &&
                    vm.Start(Object(RootToken, new[] { Call(109, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is InvalidOperationException, "Actual Bootstrap script cleanup did not retire109."); cases++;
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        private static LovePlusLoverTelephoneManagerSession.OutgoingCall Owner(ScenarioGameState state, byte condition) =>
            (LovePlusLoverTelephoneManagerSession.OutgoingCall)Activator.CreateInstance(
                typeof(LovePlusLoverTelephoneManagerSession.OutgoingCall), Instance, null, new object[]
                { LovePlusLoverTelephoneManagerSession.For(state), LovePlusLoverTelephoneManagerSession.For(state).Revision,
                    new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = 4, condition_45 = condition, outgoing_46 = 9 }, (byte?)null }, null);
        private static void SetCondition(LovePlusLoverTelephoneManagerSession.OutgoingCall owner, byte value) =>
            ((LovePlusLoverDateParentReturn.TelephoneManager)owner.GetType().GetField("local", Instance).GetValue(owner)).condition_45 = value;
        private static ScenarioGameState Poison()
        {
            var state = new ScenarioGameState();
            foreach (var selector in new uint[] { 0, 1, 255, uint.MaxValue })
                state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(109, selector), 0xdeadbeef);
            return state;
        }
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static ScenarioOperation Call(int id, int offset, params uint[] args) => new ScenarioOperation
        {
            op = "call_native", function_id = id, argument_count = args.Length, source_offsets = new[] { offset },
            arguments = args.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray()
        };
        private static ScenarioOperation Observe(int offset, int source) => new ScenarioOperation
        {
            op = "call_native", function_id = 65001, argument_count = 1, source_offsets = new[] { offset },
            arguments = new[] { new ScenarioArgument { push_index = 0, value = Result(source) } }
        };
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioExpression Result(int offset) => new ScenarioExpression { kind = "operation_result", source_offset = offset };
        private static ScenarioObjectIr Object(ulong token, ScenarioOperation[] operations, ScenarioExpression result, int index = 0) => new ScenarioObjectIr
        {
            index = index, route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(token >> 32), dispatch_route_low = (uint)(token & 0xffff0000) },
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                state_out = new ScenarioBlockState { accumulator = result, condition_flag = Constant(0) },
                terminator = new ScenarioTerminator { op = "return", value = result } } }
        };
        private static string Digest(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2"))); }
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
        private static void NeedRejected(Action call, string message)
        { try { call(); } catch (InvalidOperationException) { checks++; return; } throw new InvalidOperationException(message); }
    }
}
