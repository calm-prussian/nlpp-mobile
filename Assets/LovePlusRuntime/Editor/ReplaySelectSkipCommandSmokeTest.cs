using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ReplaySelectSkipCommandSmokeTest
    {
        private const ulong RootToken = 0x1403840000100000UL;
        private const ulong ChildToken = 0x1403840000110000UL;
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/replay_select_skip_native.json"));
            Need((string)proof["schema"] == "loveplus-replay-select-skip-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Original1082 evidence identity differs.");
            VerifyOpcodeMatrix(proof);
            VerifyGates();
            VerifyTypedOwners();
            VerifyPrefetch();
            VerifyLargeAndCycle(proof);
            VerifyAsyncRegistration();
            VerifyOrdinaryAlignment();
            VerifyOrdinaryLifetime();
            VerifyDateHostArchiveAbsence();
            Debug.Log("LOVEPLUS_REPLAY_SELECT_SKIP_COMMAND_PASS checks=" + checks +
                " original1520/result-cursor/last-signed32/process-replay-first/unknown-vs-absent/EOF-ref/prefetch-primary/65536/async-immediate/nested/1079-alignment/node-budget/foreign-replaced-disposed/no-secondary-KVS-RNG; new_UI=0 natural_exam=0 device=0");
        }

        public static void RunDateHostAbsenceFromCommandLine()
        {
            checks = 0; VerifyDateHostArchiveAbsence();
            Debug.Log("LOVEPLUS_REPLAY_SELECT_SKIP_DATE_HOST_PASS checks=" + checks +
                " three actual DateReplay BindStage/+4c-null/positive-count/no-independent-Date-choice-consumption/foreign-replaced-expired-disposed; new_UI=0 natural_scene=0 device=0");
        }

        private static void VerifyDateHostArchiveAbsence()
        {
            JObject original;
            using (var input = new StringReader(File.ReadAllText("tools/data/lover_date_archive_replay_native.json")))
            using (var json = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None })
                original = JObject.Load(json);
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"));
            foreach (var girl in Enumerable.Range(0, 3))
            {
                var row = original["rows"].First(value => (int)value["girl"] == girl && (int)value["count"] == 1);
                var archive = LoverArchiveReplayDataSmokeTest.CreateArchive(row);
                var archiveBefore = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                var state = Poison(); var abilities = row["raw_abilities"].Select(value => (short)value).ToArray();
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, abilities[axis]);
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var sourceBefore = Snapshot(state);
                using (var reader = new LovePlusLoverDateArchiveReader(archive))
                {
                    Need(reader.Select(0, 0), "Actual Date archive head is unavailable.");
                    var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1);
                    var data = LovePlusLoverDateArchiveReplayData.Decode(archive, reader,
                        new LovePlusLoverDateArchiveReplayData.Context(girl, DateTime.Parse((string)row["seed_clock"]), abilities, profile));
                    using (var session = new LovePlusLoverDateReplaySession(state, progression, data, database, 1, 2))
                    {
                        var commands = Commands(); var vm = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                        session.BindStage(commands, vm, (_, __) => { }, _ => { });
                        var hostRoot = new GameObject("Date replay1082 binding preservation"); hostRoot.SetActive(false);
                        var host = hostRoot.AddComponent<LovePlusDemoBootstrap>();
                        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                        var dateField = typeof(LovePlusDemoBootstrap).GetField("loverArchiveDate", fields);
                        try
                        {
                            var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", fields);
                            mode.SetValue(host, Enum.Parse(mode.FieldType, "LoverArchiveReplay")); dateField.SetValue(host, session);
                            typeof(LovePlusDemoBootstrap).GetMethod("ConfigureReplaySelectSkipCommands", fields).Invoke(host,
                                new object[] { vm, (byte)1, (Action)(() => { throw new InvalidOperationException("The generic binder must preserve DateHost's binding."); }) });
                            Need(Run(vm, new uint[] { 3 }) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0,
                                "Actual Bootstrap replaced DateReplay's observed null archive binding.");
                        }
                        finally { dateField.SetValue(host, null); UnityEngine.Object.DestroyImmediate(hostRoot); }
                        var dateBefore = JsonConvert.SerializeObject(session.Date.CaptureSnapshot());
                        var process = session.CurrentStage.Process;
                        var foreign = new ScenarioRuntime(session.State, commands)
                        { RejectGenericPortableCommands = true, LoverScriptProcess = process, LoverDateStageContext = session.CurrentStage };
                        Need(Run(foreign, new uint[] { 3 }) == ScenarioRuntimeStatus.Faulted && foreign.Error is InvalidOperationException,
                            "Foreign VM borrowed DateHost's explicit archive absence.");
                        vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(1);
                        Need(Run(vm, new uint[] { 3 }) == ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException,
                            "DateHost accepted a replaced Process.");
                        vm.LoverScriptProcess = process;
                        Need(vm.Start(Object(RootToken, new[] { Call(1082, 10, 3), Call(1082, 20, 65536), Call(1082, 30, int.MaxValue) }, Result(30))) ==
                            ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0 &&
                            dateBefore == JsonConvert.SerializeObject(session.Date.CaptureSnapshot()),
                            "Actual DateReplay positive1082 accessed unknown/independent Date archive data instead of its observed null+4c.");
                        session.CompleteStage(vm);
                        Need(Run(vm, new uint[] { 3 }) == ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException,
                            "Expired Date replay stage accepted1082.");
                        session.Dispose();
                        Need(Run(vm, new uint[] { 3 }) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException,
                            "Disposed Date replay accepted1082.");
                    }
                }
                Need(Snapshot(state) == sourceBefore && archiveBefore == JsonConvert.SerializeObject(archive.CaptureSnapshot()),
                    "DateHost1082 changed source state/archive/RNG.");
            }
        }

        private static void VerifyOpcodeMatrix(JObject proof)
        {
            foreach (var row in proof["opcode_matrix"])
            {
                var words = row["words"].Values<uint>().ToArray();
                var archive = Archive(words, out var root); var beforeArchive = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                using (var reader = new LovePlusLoverDateArchiveReader(archive))
                {
                    Need(reader.Select(root, 0), "Original1082 component words could not be selected.");
                    var state = Poison(); var before = Snapshot(state); var commands = Commands();
                    var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                    LovePlusReplaySelectSkipCommands.Bind(vm, new LovePlusReplaySelectSkipCommands.Inputs
                    {
                        ProcessPresent = (bool)row["process_present"], Replay = (byte)row["replay"],
                        ArchivePresent = (bool)row["archive_present"], ArchiveReader = reader
                    });
                    Need(vm.Start(Object(RootToken, new[] { Call(1082, 10, row["arguments"].Values<uint>().ToArray()) }, Result(10))) ==
                        ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "Original1082 result differs: " + row);
                    var remaining = Remaining(reader); var cursor = (uint)row["cursor"];
                    Need(remaining.SequenceEqual(cursor == ushort.MaxValue ? Array.Empty<uint>() : words.Skip((int)cursor)),
                        "1082 consumed a different primary cursor than original opcode87.");
                    Need(Snapshot(state) == before && beforeArchive == JsonConvert.SerializeObject(archive.CaptureSnapshot()),
                        "1082 changed player/RNG/source archive state.");
                    Need(commands.GetImplementationStatus(1082) == NativeCommandImplementationStatus.Verified,
                        "1082 still has portable name-based registration.");
                }
            }
        }

        private static void VerifyGates()
        {
            var commands = Commands(); var state = Poison(); var before = Snapshot(state);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Need(Run(vm, Array.Empty<uint>()) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException,
                "1082 skipped the unknown Process check merely because it had no arguments.");
            var archive = Archive(new uint[] { 11, 22, 33 }, out var root);
            using (var disposed = new LovePlusLoverDateArchiveReader(archive))
            {
                disposed.Select(root, 0); disposed.Dispose();
                var input = new LovePlusReplaySelectSkipCommands.Inputs { ProcessPresent = false, Replay = 1, ArchiveReader = disposed };
                LovePlusReplaySelectSkipCommands.Bind(vm, input);
                Need(Run(vm, new uint[] { 3 }) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0,
                    "Explicit absent Process accessed its archive.");
                input.ProcessPresent = true;
                foreach (var replay in new byte[] { 0, 2, 255 })
                {
                    input.Replay = replay;
                    Need(Run(vm, new uint[] { 3 }) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0,
                        "Non-replay1 accessed an unknown/disposed archive.");
                }
                input.Replay = 1;
                foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { uint.MaxValue }, new uint[] { 0x80000000 } })
                    Need(Run(vm, args) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0,
                        "Nonpositive signed count accessed an unknown/disposed archive.");
                Need(Run(vm, new uint[] { 1 }) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException,
                    "An unknown primary archive was silently treated as absent.");
                input.ArchivePresent = false;
                Need(Run(vm, new uint[] { 3 }) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0,
                    "Explicit absent archive accessed a different reader.");
                input.ArchivePresent = true; input.ArchiveReader = null;
                Need(Run(vm, new uint[] { 1 }) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException,
                    "Present archive without its real reader was fabricated.");
                input.ArchiveReader = disposed;
                Need(Run(vm, new uint[] { 1 }) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException,
                    "A disposed primary reader became successful EOF.");
                var validations = 0;
                input.ProcessPresent = false; input.Validate = () => { validations++; throw new InvalidOperationException("Retired Process"); };
                Need(Run(vm, Array.Empty<uint>()) == ScenarioRuntimeStatus.Faulted && validations == 1,
                    "1082 validated argc before its retired actual Process.");
            }
            Need(Snapshot(state) == before, "1082 gating changed player/RNG state.");
        }

        private static void VerifyTypedOwners()
        {
            foreach (var dateFallback in new[] { false, true })
            {
                var archive = Archive(new uint[] { 11, 22, 33, 44 }, out var root);
                using (var reader = new LovePlusLoverDateArchiveReader(archive))
                {
                    reader.Select(root, 0);
                    var commands = Commands(); var state = Poison(); var before = Snapshot(state);
                    var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                    var process = new LovePlusLoverScriptProcessState(1, archiveReplay: reader);
                    var date = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(),
                        LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 11, 13, 12, 0, 0), 12, 0));
                    using (date)
                    {
                        if (dateFallback) { date.BindProcess(commands, process); date.Bind(vm); }
                        else vm.LoverScriptProcess = process;
                        Need(Run(vm, new uint[] { 17, 3 }) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 33 &&
                            Remaining(reader).SequenceEqual(new[] { 44u }), "1082 did not use its actual typed Process reader.");
                        if (dateFallback)
                        {
                            date.Dispose();
                            Need(Run(vm, new uint[] { 1 }) == ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException,
                                "Retired Date Process accepted an archive read.");
                        }
                    }
                    Need(Snapshot(state) == before, "Typed1082 changed player/RNG state.");
                }
            }
            var unknownVm = new ScenarioRuntime(Poison(), Commands())
                { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState(1) };
            Need(Run(unknownVm, new uint[] { 1 }) == ScenarioRuntimeStatus.Faulted && unknownVm.Error is NotSupportedException,
                "Typed Process without observed archive presence guessed a null original owner.");
        }

        private static void VerifyPrefetch()
        {
            var words = Enumerable.Range(1, 12).Select(value => (uint)value).ToArray();
            var archive = Archive(words, out var root);
            foreach (var prefetch in new byte[] { 1, 255 })
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                reader.Select(root, prefetch);
                var present = Enumerable.Range(0, 6).Select(i => reader.ReadPresent((uint)i)).ToArray();
                var secondary = Enumerable.Range(0, 6).Select(i => reader.ReadSecondary((uint)i)).ToArray();
                var vm = new ScenarioRuntime(Poison(), Commands()) { RejectGenericPortableCommands = true };
                LovePlusReplaySelectSkipCommands.Bind(vm, new LovePlusReplaySelectSkipCommands.Inputs
                    { Replay = 1, ArchivePresent = true, ArchiveReader = reader });
                Need(Run(vm, new uint[] { 2 }) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 10 &&
                    Remaining(reader).SequenceEqual(new uint[] { 11, 12 }), "1082 read prefetched secondary data instead of the current primary cursor.");
                Need(present.SequenceEqual(Enumerable.Range(0, 6).Select(i => reader.ReadPresent((uint)i))) &&
                    secondary.SequenceEqual(Enumerable.Range(0, 6).Select(i => reader.ReadSecondary((uint)i))),
                    "1082 overwrote prefetched present/secondary buffers.");
            }
        }

        private static void VerifyLargeAndCycle(JObject proof)
        {
            foreach (var input in new[] { new uint[] { 0x1234 }, Enumerable.Range(1, 1024).Select(i => (uint)i).ToArray() })
            {
                var archive = Archive(input, out var root);
                using (var reader = new LovePlusLoverDateArchiveReader(archive))
                {
                    reader.Select(root, 0); var reads = 0;
                    var vm = new ScenarioRuntime(Poison(), Commands()) { RejectGenericPortableCommands = true };
                    LovePlusReplaySelectSkipCommands.Bind(vm, new LovePlusReplaySelectSkipCommands.Inputs
                    {
                        Replay = 1, ArchivePresent = true, ArchiveReader = reader,
                        ReadPrimaryWord = previous => { reads++; reader.ReadWord(ref previous); return previous; }
                    });
                    Need(Run(vm, new uint[] { (uint)proof["large_count_complete"]["count"] }) == ScenarioRuntimeStatus.Completed &&
                        vm.ReturnValue == input.Last() && reads == input.Length && !reader.HasReadableWord,
                        "65536 skip narrowed the count, discarded terminal data or re-read stable EOF.");
                }
            }
            var huge = proof["huge_count_prefix"];
            var hugeArchive = Archive(new uint[] { 0x1111, 0x2222, 0x3333 }, out var hugeRoot);
            using (var reader = new LovePlusLoverDateArchiveReader(hugeArchive))
            {
                reader.Select(hugeRoot, 0); var vm = new ScenarioRuntime(Poison(), Commands()) { RejectGenericPortableCommands = true };
                LovePlusReplaySelectSkipCommands.Bind(vm, new LovePlusReplaySelectSkipCommands.Inputs
                    { Replay = 1, ArchivePresent = true, ArchiveReader = reader });
                Need(Run(vm, new uint[] { (uint)huge["signed_count"] }) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == (uint)huge["optimized_result_inference"],
                    "The justified stable-EOF optimization differs from the original bounded prefix.");
            }
            var cycle = Archive(new uint[] { 7 }, out var cycleRoot); var snapshot = cycle.CaptureSnapshot();
            var first = snapshot.events[cycleRoot].word; snapshot.words[first].next = first;
            using (var reader = new LovePlusLoverDateArchiveReader(LovePlusLoverDateArchive.FromSnapshot(snapshot)))
            {
                reader.Select(cycleRoot, 0); var vm = new ScenarioRuntime(Poison(), Commands()) { RejectGenericPortableCommands = true };
                LovePlusReplaySelectSkipCommands.Bind(vm, new LovePlusReplaySelectSkipCommands.Inputs
                    { Replay = 1, ArchivePresent = true, ArchiveReader = reader });
                Need(Run(vm, new uint[] { 65536 }) == ScenarioRuntimeStatus.Faulted && vm.Error is FormatException,
                    "Cyclic archive escaped the bounded primary-reader guard.");
            }
        }

        private static void VerifyAsyncRegistration()
        {
            var archive = Archive(new uint[] { 11, 22, 33 }, out var root);
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                reader.Select(root, 0); var commands = Commands(); var vm = new ScenarioRuntime(Poison(), commands) { RejectGenericPortableCommands = true };
                LovePlusReplaySelectSkipCommands.Bind(vm, new LovePlusReplaySelectSkipCommands.Inputs
                    { Replay = 1, ArchivePresent = true, ArchiveReader = reader });
                var observed = false;
                commands.Register(65001, _ =>
                {
                    observed = vm.RegisteredAsyncCommands.SequenceEqual(new uint[] { 1082, 1082 }) &&
                        ScenarioRegisteredAllWait.IsState6Immediate(1082);
                    return ScenarioCommandResult.Completed();
                });
                Need(vm.Start(Object(RootToken, new[] { Call(1082, 10, 1), Call(1082, 20, 2), Call(65001, 30), Call(1, 40) }, Constant(0))) ==
                    ScenarioRuntimeStatus.Completed && observed && vm.PendingTicket == null,
                    "1082 lost original ordered async registration or added an extra wait/UI.");
            }
        }

        private static void VerifyOrdinaryAlignment()
        {
            foreach (var words in new[] { Array.Empty<uint>(), new uint[] { 1 }, new uint[] { 1, 2 },
                new uint[] { 1, 2, 3, 0x5678, 0x1234 }, new uint[] { 0xffff, 0, 2, 0xffff, 0xffff } })
            foreach (var count in new uint[] { 0, 1, 2, 3, 7 })
            using (var fixture = new OrdinaryFixture(words))
            {
                var commands = Commands(); var vm = fixture.Bind(commands);
                var suffix = words.Skip((int)Math.Min(count, (uint)words.Length)).ToArray();
                var expected = (suffix.Length > 0 ? suffix[0] : 0) | (suffix.Length > 1 ? suffix[1] << 16 : 0);
                Need(vm.Start(Object(RootToken, new[] { Call(1082, 10, count), Call(1079, 20) }, Result(20))) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == expected, "1082 failed to align the following ordinary1079 two-word callback.");
                fixture.Session.Complete(vm);
            }
            using (var fixture = new OrdinaryFixture(new uint[] { 11, 22, 33, 0x5678, 0x1234 }))
            {
                var commands = Commands(); commands.Register(65002, _ => ScenarioCommandResult.CallingScript(ChildToken));
                var child = Object(ChildToken, new[] { Call(1082, 100, 2) }, Result(100), 1);
                var vm = fixture.Bind(commands, new ScenarioScriptCatalog().Add(child));
                Need(vm.Start(Object(RootToken, new[] { Call(1082, 10, 1), Call(65002, 20), Call(1079, 30) }, Result(30))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0x12345678, "Nested1082 used a separate primary reader.");
                fixture.Session.Complete(vm);
            }
            using (var fixture = new OrdinaryFixture(new uint[] { 101, 102, 103, 104, 2, 3, 1, 4, 0xaaaa, 0xbbbb, 0x5678, 0x1234 }, 1))
            {
                var commands = Commands(); var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 4);
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket)); var vm = fixture.Bind(commands);
                Need(vm.Start(Object(RootToken, new[] { Call(1082, 10, 2), Call(65000, 20), Call(1079, 30) }, Result(30))) ==
                    ScenarioRuntimeStatus.Suspended && fixture.Session.TryReadChoice(ticket, out var choice) && choice == 2 &&
                    vm.Resume(ticket, choice) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0 &&
                    Remaining(fixture.Reader).SequenceEqual(new uint[] { 0x5678, 0x1234 }),
                    "1082 moved the prefetched choice cursor or consumed1079 data in nonzero-prefetch mode.");
                fixture.Session.Complete(vm);
            }
            var cycleArchive = Archive(new uint[] { 7 }, out var root); var state = cycleArchive.CaptureSnapshot();
            state.words[state.events[root].word].next = state.events[root].word;
            using (var fixture = new OrdinaryFixture(LovePlusLoverDateArchive.FromSnapshot(state), root))
            {
                var commands = Commands(); var vm = fixture.Bind(commands);
                Need(vm.Start(Object(RootToken, new[] { Call(1082, 10, 1024), Call(1079, 20) }, Result(20))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is FormatException, "1082 and1079 did not share the ordinary per-node cyclic-word budget.");
            }
        }

        private static void VerifyOrdinaryLifetime()
        {
            using (var fixture = new OrdinaryFixture(new uint[] { 11, 22, 33 }))
            {
                var commands = Commands(); var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Timer, 1);
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket)); var vm = fixture.Bind(commands);
                Need(vm.Start(Object(RootToken, new[] { Call(65000, 10), Call(1082, 20, 3) }, Result(20))) == ScenarioRuntimeStatus.Suspended,
                    "Ordinary lifetime fixture did not suspend before its read.");
                var foreign = new ScenarioRuntime(fixture.Session.State, commands)
                    { RejectGenericPortableCommands = true, LoverScriptProcess = fixture.Session.Process };
                Need(Run(foreign, new uint[] { 1 }) == ScenarioRuntimeStatus.Faulted && foreign.Error is InvalidOperationException,
                    "Foreign VM borrowed the ordinary Session reader through typed fallback.");
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(1, archiveReplay: fixture.Reader);
                Need(vm.Resume(ticket, 0) == ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException,
                    "Same VM replaced its Process but retained the old ordinary reader binding.");
                fixture.Session.Dispose();
                Need(Run(vm, new uint[] { 1 }) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException &&
                    Remaining(fixture.Reader).SequenceEqual(new uint[] { 11, 22, 33 }),
                    "Disposed ordinary Session accepted a callback or moved the source cursor.");
            }
        }

        private sealed class OrdinaryFixture : IDisposable
        {
            public readonly ScenarioGameState Source = Poison();
            public readonly LovePlusProgressionState Progression = new LovePlusProgressionState();
            public readonly LovePlusLoverDateArchive Archive;
            public readonly LovePlusLoverDateArchiveReader Reader;
            public readonly LovePlusLoverDiaryReplayContext Context;
            public readonly LovePlusLoverEventReplaySession Session;
            private readonly string beforeState, beforeProgression, beforeArchive;
            public OrdinaryFixture(uint[] words, byte prefetch = 0) : this(Record(words), prefetch) { }
            private OrdinaryFixture((LovePlusLoverDateArchive archive, ushort root) record, byte prefetch)
                : this(record.archive, record.root, prefetch) { }
            private static (LovePlusLoverDateArchive archive, ushort root) Record(uint[] words)
            {
                var archive = ReplaySelectSkipCommandSmokeTest.Archive(words, out var root); return (archive, root);
            }
            public OrdinaryFixture(LovePlusLoverDateArchive archive, ushort root, byte prefetch = 0)
            {
                Archive = archive;
                Progression.LoverMode.CompleteConfession(0, Progression.Relationship(0), Progression.Calendar.OriginalDate);
                Progression.OpeningProfile.SetRoomStyle(0);
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(Source).Set(axis, 20 + axis);
                var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 2, 2);
                var clock = new DateTime(2026, 11, 13, 12, 0, 0);
                var entry = LovePlusLoverArchiveSummaryState.CreateCaptured(LovePlusLoverArchiveSummaryState.EncodeClock(clock),
                    LovePlusLoverArchiveSummaryState.EncodeClock(clock), 10, root, 0x02000000,
                    LovePlusLoverDiaryContextSnapshot.Capture(profile, Progression, Source));
                beforeState = Snapshot(Source); beforeProgression = ProgressionSnapshot(); beforeArchive = JsonConvert.SerializeObject(Archive.CaptureSnapshot());
                Context = LovePlusLoverDiaryReplayContext.Apply(entry, Source, Progression, profile);
                Reader = new LovePlusLoverDateArchiveReader(Archive); Need(Reader.Select(root, prefetch), "Ordinary1082 archive selection failed.");
                Session = new LovePlusLoverEventReplaySession(Context, Reader, 2);
            }
            public ScenarioRuntime Bind(NativeCommandRegistry commands, IScenarioScriptResolver scripts = null)
            {
                var vm = new ScenarioRuntime(Session.State, commands, scriptResolver: scripts) { RejectGenericPortableCommands = true };
                Session.Bind(commands, vm, (_, __) => { }, _ => { }); return vm;
            }
            private string ProgressionSnapshot() => JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(Progression, Source, 0, DateTimeOffset.UnixEpoch).progression);
            public void Dispose()
            {
                Session.Dispose(); Reader.Dispose(); Context.Dispose();
                Need(Snapshot(Source) == beforeState && ProgressionSnapshot() == beforeProgression &&
                    JsonConvert.SerializeObject(Archive.CaptureSnapshot()) == beforeArchive, "Ordinary1082 changed source state/progression/archive/RNG.");
            }
        }
        private static NativeCommandRegistry Commands()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            commands.Register(33, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
            commands.Register(181, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
            return commands;
        }
        private static LovePlusLoverDateArchive Archive(uint[] words, out ushort root)
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 2, 17);
            foreach (var word in words) writer.RecordChoice(word);
            return archive;
        }
        private static uint[] Remaining(LovePlusLoverDateArchiveReader reader)
        {
            var result = new List<uint>();
            while (reader.HasReadableWord)
            {
                if (result.Count >= 1024) throw new FormatException("Component remaining reader is cyclic.");
                ushort value = 0; reader.ReadWord(ref value); result.Add(value);
            }
            return result.ToArray();
        }
        private static ScenarioRuntimeStatus Run(ScenarioRuntime vm, uint[] args) => vm.Start(Object(RootToken, new[] { Call(1082, 10, args) }, Result(10)));
        private static ScenarioGameState Poison()
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(1082), 0xdeadbeef); return state;
        }
        private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioExpression Result(int offset) => new ScenarioExpression { kind = "operation_result", source_offset = offset, operation = "call_native" };
        private static ScenarioOperation Call(int id, int offset, params uint[] arguments) => new ScenarioOperation
        {
            op = "call_native", function_id = id, function = id == 1082 ? "replayLoadSelectBuff" : null, argument_count = arguments.Length,
            source_offsets = new[] { offset }, arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray()
        };
        private static ScenarioObjectIr Object(ulong token, ScenarioOperation[] operations, ScenarioExpression result, int index = 0) => new ScenarioObjectIr
        {
            index = index, route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(token >> 32), dispatch_route_low = (uint)(token & 0xffff0000) },
            entry_points = new[] { new ScenarioEntryPoint { selector = (int)(token & 0xffff), target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                state_out = new ScenarioBlockState { accumulator = result, condition_flag = Constant(0) }, terminator = new ScenarioTerminator { op = "return", value = result } } }
        };
    }
}
