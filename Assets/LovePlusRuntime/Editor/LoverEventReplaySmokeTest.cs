using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Explicit ordinary archive components. Nested bodies are controlled
    /// return/wait fixtures, not original full gameplay or natural qualification.</summary>
    public static partial class LoverEventReplaySmokeTest
    {
        private const ulong RootToken = 0x1403840000100000ul;
        private const ulong ChildToken = 0x1403840000110000ul;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            VerifyCourtRtcDayRead();
            var count = 0;
            foreach (var girl in Enumerable.Range(0, 3))
            {
                VerifyNested(girl); count++;
                VerifyPrefetch(girl); count++;
                VerifyCaches(girl); count++;
                VerifyCancellation(girl); count++;
                VerifyZeroAndCycle(girl); count++;
                VerifyEndOfWordsAndMovie(girl); count++;
                VerifyRecordedPhotographQueries(girl); count++;
                VerifyOutingLevelReplay(girl); count++;
                VerifyElectronicsChoice(girl); count++;
                VerifySkippedDescriptor(girl); count++;
                VerifySchoolHolidayQueryWithoutPrefetch(girl); count++;
            }
            return "LOVEPLUS_ORDINARY_REPLAY_COMPONENT_OK cases=" + count +
                " three-girl/clock/Fashion/nested/native-callback/shared-prefetch/zero/cache/EOF/cancel/stale/source-isolation";
        }

        private static void VerifySchoolHolidayQueryWithoutPrefetch(int girl)
        {
            // Issues #26 & #27 regression: SD diary records use prefetch == 0, so CALL_NATIVE 382
            // (isSchoolHoliday) executes the live calendar query against Process+0xe5 (Context+0x99 == 1).
            var source = LovePlusLoverDateArchive.CreateNew();
            var root = source.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(source);
            writer.Start(RootToken, 2, 17);
            using (var fixture = Fixture.Create(girl, source, root, 0))
            {
                var commands = Commands();
                var vm = new ScenarioRuntime(fixture.Session.State, commands);
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(fixture.Session.Process?.ContextClockMode == 1 && vm.LoverScriptProcess?.ContextClockMode == 1,
                    "Ordinary event replay must set Process ContextClockMode == 1 (0x4b99b4 Context+0x99 = 1).");
                var calendar = new LovePlusLoverCalendar(fixture.Session.Profile,
                    fixture.Session.Progression.ProfileConfessionDate, fixture.Session.Progression.LoverMode.GirlId);
                LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs
                {
                    Replay = vm.LoverScriptProcess.Replay,
                    CalendarMode = vm.LoverScriptProcess.ContextClockMode,
                    Clock = () => vm.ScriptInputClock,
                    Weekday = () => vm.ScriptInputWeekday,
                    Calendar = calendar,
                });
                // Fixture.Clock is 2026-10-25 (Sunday) -> isSchoolHoliday must return 1 without throwing.
                var status = vm.Start(Object(RootToken, new[] { Call(382, 0) }, Result(0)));
                Need(status == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1,
                    "Ordinary replay CALL_NATIVE 382 failed on Sunday clock: status=" + status + ", err=" + vm.Error);
                fixture.Session.Complete(vm);
            }
        }

        private static void VerifyElectronicsChoice(int girl)
        {
            var source = LovePlusLoverDateArchive.CreateNew();
            var root = source.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(source);
            writer.Start(RootToken, 2, 17);
            writer.RecordChoice(7);
            writer.RecordChoice(0);
            var baseline = JsonConvert.SerializeObject(source.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, source, root, 0))
            {
                var commands = Commands();
                var observed = new List<uint>();
                commands.Register(65001, c =>
                {
                    observed.Add(c.RequireLastArgument());
                    return ScenarioCommandResult.Completed();
                });
                var vm = new ScenarioRuntime(fixture.Session.State, commands);
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(1054, 0), Observe(1, 0),
                    Call(1054, 2), Observe(3, 2), Call(1054, 4), Observe(5, 4) }, Constant(0))) ==
                    ScenarioRuntimeStatus.Completed && observed.SequenceEqual(new uint[] { 7, 0, 1 }),
                    "Electronics replay did not consume the raw word, terminal zero and EOF default without opening a menu.");
                fixture.Session.Complete(vm);
            }
            Need(JsonConvert.SerializeObject(source.CaptureSnapshot()) == baseline,
                "Electronics replay changed the source diary.");
        }

        private static void VerifyNested(int girl)
        {
            var source = LovePlusLoverDateArchive.CreateNew(); var root = source.BeginRecord();
            var first = Appearance(girl, 1); var second = Appearance((girl + 1) % 3, 2);
            var writer = new LovePlusLoverEventArchiveWriter(source);
            writer.Start(RootToken, 2, 17); writer.Show(first.ToNativeDescriptor());
            writer.RecordQuery(77, 0xdeadcafe); writer.RecordChoice(2);
            writer.AppendSelectedToken(ChildToken); writer.RecordQuery(77, 0x11223344);
            writer.Show(second.ToNativeDescriptor());
            var original = JsonConvert.SerializeObject(source.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, source, root, 0))
            {
                var shown = new List<byte[]>(); var shownGirls = new List<uint>(); var lights = new List<uint>();
                var observed = new List<uint>(); var queries = 0; var shows = 0;
                var commands = Commands();
                commands.Register(33, c => { shows++; return ScenarioCommandResult.Completed((uint)c.Arguments.Count); }, replace: true);
                commands.Register(77, c =>
                {
                    queries++;
                    c.GameState.WriteNativeValue(0xdead0100, (uint)queries);
                    return ScenarioCommandResult.Completed(0x01020304);
                }, replace: true);
                commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3);
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
                var child = Object(ChildToken, new[] { Call(77, 100), Observe(101, 100), Call(33, 102, (uint)((girl + 1) % 3)) }, Constant(19), 1);
                var main = Object(RootToken, new[] { Call(33, 0, (uint)girl), Call(77, 10), Observe(11, 10),
                    Call(65000, 20), Call(144, 30, (uint)girl) }, Result(30));
                var vm = new ScenarioRuntime(fixture.Session.State, commands,
                    scriptResolver: new ScenarioScriptCatalog().Add(child));
                fixture.Session.Bind(commands, vm, (id, appearance) => { shownGirls.Add(id); shown.Add(appearance.ToNativeDescriptor()); }, lights.Add);
                Need(vm.LoverScriptProcess == fixture.Session.Process && fixture.Session.Process.Replay == 1 &&
                    vm.SpotVisitContext.NativeDateContextPresent == false && vm.LoverDateStageContext == null &&
                    vm.ScriptInputClock == fixture.Clock && vm.ScriptClockHour == fixture.Clock.Hour,
                    "Ordinary replay lost its recorded process/clock or created DatePlay.");
                Need(vm.Start(main) == ScenarioRuntimeStatus.Suspended && vm.PendingTicket == ticket,
                    "Ordinary root did not suspend at its actual SceneData input.");
                Reject(() => fixture.Session.Complete(vm), "Pending ordinary root completed early.");
                Need(fixture.Session.TryReadChoice(ticket, out var value) && value == 2 &&
                    fixture.Session.TryReadChoice(ticket, out var repeated) && repeated == value,
                    "Ordinary SceneData did not use one idempotent word read.");
                Need(vm.Resume(ticket, value) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1 &&
                    vm.TokenCallDepth == 0 && vm.CaptureDebugSnapshot().arguments.Single(v => v.slot == 1).value == 19,
                    "Native144 nested RETURN replaced arity or left a separate VM/frame.");
                Need(queries == 2 && observed.SequenceEqual(new[] { 0xdeadcafeu, 0x11223344u }) &&
                    fixture.Session.State.ReadNativeValue(0xdead0100) == 2,
                    "Recorded query skipped its native dispatcher, read after wrong event, or used live result.");
                Need(shows == 2 && shownGirls.SequenceEqual(new[] { (uint)girl, (uint)((girl + 1) % 3) }) &&
                    shown[0].SequenceEqual(first.ToNativeDescriptor()) && shown[1].SequenceEqual(second.ToNativeDescriptor()) &&
                    vm.ScriptWeather == 2 && lights.SequenceEqual(new[] { 17u }),
                    "Ordinary first/later33 or captured environment differs from its linked archive.");
                fixture.Session.Complete(vm);
                Reject(() => fixture.Session.Complete(vm), "Ordinary root completed twice.");
                var stale = new ScenarioRuntime(fixture.Session.State, commands);
                Need(stale.Start(Object(RootToken, new[] { Call(144, 0, (uint)girl) }, Constant(0))) == ScenarioRuntimeStatus.Faulted,
                    "Completed ordinary owner accepted a foreign VM callback.");
            }
            Need(original == JsonConvert.SerializeObject(source.CaptureSnapshot()), "Nested replay mutated saved pool/cursors.");
        }

        private static void VerifyPrefetch(int girl)
        {
            var source = LovePlusLoverDateArchive.CreateNew(); var root = source.BeginRecord();
            source.WriteCurrentToken(RootToken); source.WriteCurrentEnvironment(1, 9);
            //The trailing word keeps all eight prefetch words nonterminal;
            //the original final-word false return must not zero secondary3.
            foreach (var word in new ushort[] { 11, 22, 33, 44, 2, 3, 1, 2, 9 }) source.AppendWord(word);
            var original = JsonConvert.SerializeObject(source.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, source, root, 1))
            {
                var observed = new List<uint>(); var queryCalls = 0;
                var commands = Commands();
                //1118 now runs its actual Process handler before the outer
                //archive callback; mocking it would lose the first prefetch.
                foreach (var id in new uint[] { 345, 382, 350, 1009, 77 })
                    commands.Register(id, c => { queryCalls++; return ScenarioCommandResult.Completed(0xabcdef01); }, replace: true);
                commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                var choices = new List<ScenarioAsyncTicket>();
                commands.Register(65000, _ =>
                {
                    var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3); choices.Add(ticket);
                    return ScenarioCommandResult.Suspended(ticket);
                });
                var nativeMenu = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3,
                    choiceListKind: ScenarioChoiceListKind.NativeMenu);
                commands.Register(65002, _ => ScenarioCommandResult.Suspended(nativeMenu));
                var main = Object(RootToken, new[] { Call(345, 0), Observe(1, 0), Call(65000, 2),
                    Call(382, 3), Observe(4, 3), Call(1000, 40, 0), Observe(41, 40), Call(350, 5), Observe(6, 5), Call(1009, 7), Observe(8, 7),
                    Call(1118, 9), Observe(10, 9), Call(1118, 42, 0), Observe(43, 42), Call(77, 11), Observe(12, 11), Call(65002, 13),
                    Call(65000, 14), Call(345, 15), Observe(16, 15) }, Constant(0));
                var vm = new ScenarioRuntime(fixture.Session.State, commands);
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(main) == ScenarioRuntimeStatus.Suspended && observed.SequenceEqual(new[] { 2u }),
                    "Prefetch345 did not run its native dispatcher then use secondary0.");
                Need(fixture.Session.TryReadChoice(vm.PendingTicket, out var first) && first == 3 &&
                    fixture.Session.TryReadChoice(vm.PendingTicket, out var repeated) && repeated == 3,
                    "345 and SceneData did not share one secondary cursor.");
                Need(vm.Resume(vm.PendingTicket, first) == ScenarioRuntimeStatus.Suspended && vm.PendingTicket == nativeMenu,
                    "Prefetch component did not reach its unrelated native menu.");
                Need(!fixture.Session.TryReadChoice(nativeMenu, out _) &&
                    observed.SequenceEqual(new[] { 2u, 1u, 11u, 22u, 33u, 44u, 0u, 0xabcdef01u }),
                    "Prefetch382/SceneData, present queries, or unrelated query used the wrong cursor/result.");
                Need(vm.Resume(nativeMenu, 1) == ScenarioRuntimeStatus.Suspended,
                    "Native menu did not reach the second SceneData input.");
                Need(fixture.Session.TryReadChoice(vm.PendingTicket, out var second) && second == 2,
                    "Native menu consumed ordinary secondary3.");
                Need(vm.Resume(vm.PendingTicket, second) == ScenarioRuntimeStatus.Completed &&
                    observed.SequenceEqual(new[] { 2u, 1u, 11u, 22u, 33u, 44u, 0u, 0xabcdef01u, 0u }),
                    "Exhausted secondary cursor did not retain0, or original345/1009 guards differ.");
                //Bind installs real345/350/1009; prefetched382 bypasses its
                //mock. Only the deliberately unrelated77 callback survives.
                Need(queryCalls == 1, "Only the unrelated77 mock should survive real gift owner registration.");
                ushort sentinel = 0;
                Need(fixture.Reader.HasReadableWord && !fixture.Reader.ReadWord(ref sentinel) && sentinel == 9,
                    "Prefetched queries incorrectly consumed the independent linked word cursor.");
                fixture.Session.Complete(vm);
            }
            Need(original == JsonConvert.SerializeObject(source.CaptureSnapshot()), "Prefetch replay moved saved reader cursors.");
        }

        private static void VerifyCaches(int girl)
        {
            const ulong excludedCafe = 0x1400360000010000ul;
            var tokens = new[] { 0x1403840000210000ul, 0x1403840000220000ul,
                0x1403840000230000ul, 0x1403840000240000ul };
            var source = LovePlusLoverDateArchive.CreateNew(); var root = source.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(source); writer.Start(RootToken, 0, 0);
            foreach (var token in new[] { tokens[0], tokens[1], excludedCafe, tokens[2], tokens[3] })
                writer.AppendSelectedToken(token);
            using (var fixture = Fixture.Create(girl, source, root, 0))
            {
                var commands = Commands(); var calls = 0;
                commands.Register(65003, _ =>
                {
                    Need(fixture.Session.CafeToken == 0 && fixture.Session.MoveToken == tokens[1] &&
                        fixture.Session.WalkingToken == tokens[3], "EOF did not clear cafe while retaining move/walking caches.");
                    return ScenarioCommandResult.Completed();
                });
                var scripts = new ScenarioScriptCatalog();
                for (var i = 0; i < tokens.Length; i++) scripts.Add(Object(tokens[i], Array.Empty<ScenarioOperation>(), Constant((uint)(7 + i)), i + 1));
                var vm = new ScenarioRuntime(fixture.Session.State, commands, scriptResolver: scripts);
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                vm.ScriptCallStarted += (_, __) => calls++;
                var main = Object(RootToken, new[] { Call(203, 0, (uint)girl), Call(203, 20), Call(204, 21, 77),
                    Call(206, 1, (uint)girl), Call(203, 22, (uint)girl), Call(204, 23),
                    Call(304, 2), Call(315, 3, (uint)girl), Call(203, 4, (uint)girl), Call(206, 5, (uint)girl),
                    Call(304, 6), Call(315, 7, (uint)girl), Call(144, 8, (uint)girl), Call(145, 9, (uint)girl),
                    Call(65003, 10), Call(204, 11), Call(207, 12, 17), Call(316, 13, 19), Call(306, 14, 23) }, Result(14));
                Need(vm.Start(main) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1 && calls == 4 &&
                    vm.CommandTalkScriptToken == tokens[2] && vm.CaptureDebugSnapshot().arguments.Single(v => v.slot == 1).value == 9,
                    "Zero arity, excluded cafe token, EOF or same-VM calls lost their original cache behavior.");
                fixture.Session.Complete(vm);
            }
        }

        private static void VerifyCancellation(int girl)
        {
            var source = LovePlusLoverDateArchive.CreateNew(); var root = source.BeginRecord();
            source.WriteCurrentToken(RootToken); source.WriteCurrentEnvironment(0, 0); source.AppendWord(2);
            using (var fixture = Fixture.Create(girl, source, root, 0))
            {
                var commands = Commands(); var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3);
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
                commands.Register(77, c => { c.GameState.WriteNativeValue(0xdead0123, 99); return ScenarioCommandResult.Completed(); }, replace: true);
                var vm = new ScenarioRuntime(fixture.Session.State, commands);
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(65000, 0), Call(77, 1) }, Constant(0))) == ScenarioRuntimeStatus.Suspended,
                    "Cancellation fixture did not reach its pending choice.");
                Need(fixture.Session.TryReadChoice(ticket, out var choice) && choice == 2,
                    "Cancellation fixture did not consume its pending choice.");
                fixture.Session.State.WriteNativeValue(0xdead0124, 88);
                fixture.Session.Dispose();
                Reject(() => fixture.Session.TryReadChoice(ticket, out _), "Disposed owner consumed a late choice.");
                Reject(() => fixture.Session.Complete(vm), "Disposed owner completed late.");
                Reject(() => vm.Resume(ticket, choice), "Cancelled replay accepted its retired VM ticket.");
                Need(vm.PendingTicket == null && vm.Status == ScenarioRuntimeStatus.Faulted &&
                    !vm.GameState.TryReadNativeValue(0xdead0123, out _),
                    "Cancel retained a pending ticket or invoked its live query handler.");
                Need(!vm.GameState.TryReadNativeValue(0xdead0124, out _), "Cancel did not restore the private baseline.");
            }
        }

        private static void VerifyZeroAndCycle(int girl)
        {
            foreach (var cycle in new[] { false, true })
            {
                var source = LovePlusLoverDateArchive.CreateNew(); var root = source.BeginRecord();
                source.WriteCurrentToken(RootToken); source.WriteCurrentEnvironment(0, 0);
                if (cycle)
                {
                    var snapshot = source.CaptureSnapshot(); snapshot.events[root].next = root;
                    source = LovePlusLoverDateArchive.FromSnapshot(snapshot);
                }
                else { source.AppendEvent(); source.WriteCurrentToken(0); }
                using (var fixture = Fixture.Create(girl, source, root, 0))
                {
                    var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands);
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    var result = vm.Start(Object(RootToken, new[] { Call(144, 0, (uint)girl) }, Result(0)));
                    Need(cycle ? result == ScenarioRuntimeStatus.Faulted && vm.Error is FormatException :
                        result == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1 && vm.TokenCallDepth == 0,
                        "Zero recorded token became a missing route, or an archive event cycle was accepted.");
                    if (!cycle) fixture.Session.Complete(vm);
                }
            }
        }

        private sealed class Fixture : IDisposable
        {
            public ScenarioGameState SourceState; public LovePlusProgressionState SourceProgression;
            public LovePlusLoverDiaryReplayContext Context; public LovePlusLoverDateArchiveReader Reader;
            public LovePlusLoverEventReplaySession Session; public DateTime Clock;
            private string baseline;
            private bool sharedRandom;
            public static Fixture Create(int girl, LovePlusLoverDateArchive source, ushort root, byte prefetch,
                int? recordedPlayerKind = 3, short? homeActionMap = null, object fashionManagerOwner = null,
                int? archivedGirl = null, bool initializeFashion = false, ScenarioRandomStream processRandom = null)
            {
                var result = new Fixture { Clock = new DateTime(2026, 10, 25, 18, 23, 45, 678),
                    SourceState = new ScenarioGameState(), SourceProgression = new LovePlusProgressionState() };
                var progression = result.SourceProgression; var state = result.SourceState;
                result.sharedRandom = processRandom != null;
                if (result.sharedRandom) state.BindRandomStream(processRandom);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                if (initializeFashion)
                {
                    progression.LoverMode.Appearance.EnsureInitializedForFashion((uint)girl,
                        checked((uint)progression.LoverMode.CharacterType.Value));
                    progression.LoverMode.Appearance.hair_210 = 0;
                    progression.LoverMode.Appearance.hair_212 = 0;
                }
                progression.OpeningProfile.SetRoomStyle((uint)girl);
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, axis * 17 + girl);
                var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 2, 2);
                var entry = LovePlusLoverArchiveSummaryState.CreateCaptured(LovePlusLoverArchiveSummaryState.EncodeClock(result.Clock),
                    LovePlusLoverArchiveSummaryState.EncodeClock(result.Clock), 10, root, 0x02000000,
                    LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state));
                entry.prefetch = prefetch;
                if (archivedGirl.HasValue && archivedGirl != girl)
                {
                    var recorded = new LovePlusProgressionState();
                    recorded.LoverMode.CompleteConfession(archivedGirl.Value, recorded.Relationship((uint)archivedGirl.Value),
                        recorded.Calendar.OriginalDate);
                    entry.context = LovePlusLoverDiaryContextSnapshot.Capture(profile, recorded, state);
                }
                entry.context.player_type.kind = recordedPlayerKind;
                result.baseline = Fingerprint(state, progression, result.sharedRandom);
                result.Context = LovePlusLoverDiaryReplayContext.Apply(entry, state, progression, profile);
                result.Reader = new LovePlusLoverDateArchiveReader(source);
                Need(result.Reader.Select(root, prefetch), "Explicit ordinary root could not be selected.");
                result.Session = new LovePlusLoverEventReplaySession(result.Context, result.Reader, 2,
                    homeActionMap: homeActionMap, fashionManagerOwner: fashionManagerOwner, processRandom: processRandom);
                return result;
            }
            public void Dispose()
            {
                Session?.Dispose(); Reader?.Dispose(); Context?.Dispose();
                Need(baseline == Fingerprint(SourceState, SourceProgression, sharedRandom), "Ordinary replay changed real source state/progression beyond its process RNG.");
            }
        }
        private static string Fingerprint(ScenarioGameState state, LovePlusProgressionState progression, bool sharedRandom = false)
        {
            var snapshot = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch);
            if (sharedRandom)
            {
                snapshot.scenario_state.random_state = 0;
                snapshot.scenario_state.random_state_words = Array.Empty<uint>();
            }
            return JsonConvert.SerializeObject(snapshot);
        }
        private static NativeCommandRegistry Commands()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            commands.Register(33, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
            commands.Register(181, c =>
            {
                if (c.Arguments.Count > 0 && c.RequireLastArgument() <= 3) c.Runtime.ScriptWeather = c.RequireLastArgument();
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            return commands;
        }
        private static LovePlusCoordinateAppearance Appearance(int girl, int variant) => new LovePlusCoordinateAppearance
        {
            Cloth = new[] { 100 + girl, -1, -1, -1 }, Variants = new uint[] { (uint)variant, 0, 0, 0 }, Hair = 200 + girl,
            HairVariant = (uint)variant, Color = new uint[] { 11, 22, 33 }, ColorKind = 1, SuntanMode = 0, SuntanStrength = 3
        };
        private static ScenarioOperation Observe(int offset, int source) => new ScenarioOperation
        {
            op = "call_native", function_id = 65001, argument_count = 1, source_offsets = new[] { offset },
            arguments = new[] { new ScenarioArgument { push_index = 0, value = Result(source) } }
        };
        private static ScenarioOperation Call(int id, int offset, params uint[] args) => new ScenarioOperation
        {
            op = "call_native", function_id = id, argument_count = args.Length, source_offsets = new[] { offset },
            arguments = args.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray()
        };
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioExpression Result(int offset) => new ScenarioExpression { kind = "operation_result", source_offset = offset };
        private static ScenarioObjectIr Object(ulong token, ScenarioOperation[] operations, ScenarioExpression result, int index = 0) => new ScenarioObjectIr
        {
            index = index, route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(token >> 32), dispatch_route_low = (uint)(token & 0xffff0000) },
            entry_points = new[] { new ScenarioEntryPoint { selector = (int)(token & 0xffff), target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                state_out = new ScenarioBlockState { accumulator = result, condition_flag = Constant(0) },
                terminator = new ScenarioTerminator { op = "return", value = result } } }
        };
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action, string message)
        {
            try { action(); } catch (Exception e) when (e is InvalidOperationException || e is ObjectDisposedException) { return; }
            throw new InvalidOperationException(message);
        }
    }
}
