using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDateReplayHostSmokeTest
    {
        private static readonly ConstructorInfo nativeContextConstructor = typeof(NativeCommandContext).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(ScenarioRuntime), typeof(ScenarioOperation), typeof(IReadOnlyList<uint>) }, null);

        private static ScenarioCommandResult InvokeReplayProbe(uint native, NativeCommandHandler handler,
            NativeCommandContext probe)
        {
            // Shared dispatchers read the callee opcode from the incoming call frame.
            var operation = new ScenarioOperation
                { op = "call_native", function_id = native, argument_count = probe.Arguments.Count };
            var call = (NativeCommandContext)nativeContextConstructor.Invoke(
                new object[] { probe.Runtime, operation, probe.Arguments });
            return handler(call);
        }

        private static void VerifyReplayOwnerBoundaries(int girl, JToken row, LovePlusLoverDateArchive source,
            ScenarioGameState sourceState, LovePlusProgressionState progression)
        {
            var state = ScenarioGameState.FromSnapshot(sourceState.CaptureSnapshot());
            LovePlusDownloadedSpotEventState.InitializeNewPlayer(state);
            state.WriteNativeValue(unchecked(0xA5000000u + 533u * 65537u), 0x12345678);
            state.WriteNativeValue(LovePlusLoverStatisticsState.PlayerRoomCountKey, 91);
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"));
            var history = new LovePlusNativeWeatherHistory { records = new byte[192 * 48], mode = 1, current = 0, next = 1 };
            for (var i = 0; i < 192; i++) history.records[i * 48 + 0x20] = history.records[i * 48 + 0x21] = 255;
            history.records[0xc] = 1; state.NativeWeather.enabled = true; state.NativeWeather.history = history;
            var writerCommands = LovePlusNativeCommands.CreateDefault(null);
            ulong selected = 0;
            writerCommands.Register(802, c =>
            {
                selected = LovePlusLoverRoomEventCommands.Execute(c, new LovePlusLoverScriptProcessState(), database).ScriptCallToken;
                return ScenarioCommandResult.Completed();
            }, replace: true);
            var writer = new ScenarioRuntime(state, writerCommands);
            Need(writer.Start(Caller(Call(802, 0, (uint)girl))) == ScenarioRuntimeStatus.Completed && selected != 0 && history.current == 1,
                "Actual room writer did not produce a nonzero unrelated weather record.");
            history.mode = 0; history.current = 0;
            var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1);
            var abilities = row["raw_abilities"].Select(value => (short)value).ToArray();
            LovePlusLoverDateArchiveReplayData Decode(LovePlusLoverDateArchiveReader reader)
            {
                Need(reader.Select(0, 0), "Boundary source head is unavailable.");
                return LovePlusLoverDateArchiveReplayData.Decode(source, reader,
                    new LovePlusLoverDateArchiveReplayData.Context(girl, DateTime.Parse((string)row["seed_clock"]), abilities, profile));
            }
            using (var reader = new LovePlusLoverDateArchiveReader(source))
            using (var session = new LovePlusLoverDateReplaySession(state, progression, Decode(reader), database, 1, 2))
            {
                session.Data.WriteParameter(4, 0xbeef);
                session.Progression.LoverMode.Inventory.owned = null;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                var bad = new LovePlusLoverScriptProcessState(1, archiveReplay: reader);
                var live = typeof(LovePlusLoverDateScriptState).GetProperty("LiveProcess", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (var retained in new[] { false, true })
                {
                    if (retained) live.SetValue(session.Date, bad);
                    var before = BoundaryFingerprint(session, reader, source);
                    var rejected = false;
                    try { session.BindStage(commands, runtime, (_, _) => { }, _ => { }, process: retained ? null : bad); }
                    catch (InvalidOperationException error)
                    { rejected = error.Message == "DateHost replay process must not carry an ordinary archive reader."; }
                    Need(rejected && session.CurrentStage == null && runtime.LoverScriptProcess == null &&
                        before == BoundaryFingerprint(session, reader, source) && (!retained || ReferenceEquals(live.GetValue(session.Date), bad)),
                        "Reader ingress changed the private owner/source or published a stage.");
                    if (retained) live.SetValue(session.Date, null);
                }
                var confessionProperty = typeof(LovePlusProgressionState).GetProperty("ProfileConfessionDate");
                var entryClock = session.Entry.ExecutedAt;
                var confession = new DateTime(entryClock.Year - 1, entryClock.Month == 1 ? 3 : 1, entryClock.Day);
                confessionProperty.SetValue(session.Progression, confession);
                Need(session.Data.ContextClockMode == 1, "Monthly fixture must use the actual restored RTM clock byte.");
                var good = new LovePlusLoverScriptProcessState(1);
                session.BindStage(commands, runtime, (_, _) => { }, _ => { }, process: good);
                Need(ReferenceEquals(session.CurrentStage.Process, good), "A rejected reader poisoned the next valid bind.");
                var handlers = new Dictionary<uint, NativeCommandHandler>();
                foreach (var id in new uint[] { 3, 4, 399, 802, 803, 805, 806, 807, 808, 819,
                    822, 823, 829, 830, 831, 832, 833, 859, 860, 861, 1004,
                    1024, 1025, 1026, 1027, 1028, 1029, 1030, 1092, 1120, 533, 534, 535 })
                { Need(commands.TryGetHandler(id, out var handler), "Scoped replay handler is missing."); handlers.Add(id, handler); }
                ScenarioCommandResult Invoke(uint id, NativeCommandContext probe) =>
                    InvokeReplayProbe(id, handlers[id], probe);
                NativeCommandContext retainedContext = null;
                commands.Register(65012, c =>
                {
                    retainedContext = c;
                    var foreign = new ScenarioRuntime(session.State, commands) { LoverDateStageContext = session.CurrentStage };
                    var foreignProbe = (NativeCommandContext)nativeContextConstructor.Invoke(
                        new object[] { foreign, c.Operation, c.Arguments });
                    var beforeForeign = BoundaryFingerprint(session, reader, source);
                    foreach (var id in new uint[] { 3, 4, 802, 803, 805, 806, 807, 808, 819, 822,
                        823, 829, 830, 831, 832, 833, 860, 861, 1024, 1025, 1026, 1027, 1028, 1029, 1030 })
                        Reject(() => Invoke(id, foreignProbe));
                    Need(beforeForeign == BoundaryFingerprint(session, reader, source), "Cross-VM invocation changed replay data.");
                    foreach (var id in new uint[] { 802, 803 })
                    {
                        var before = BoundaryFingerprint(session, reader, source);
                        var result = Invoke(id, c);
                        Need(result.ReturnValue == (uint)c.Arguments.Count && result.ScriptCallToken == 0 &&
                            before == BoundaryFingerprint(session, reader, source), "Date room query consumed unrelated history or lost arity.");
                    }
                    foreach (var id in new uint[] { 822, 823 })
                    {
                        var before = BoundaryFingerprint(session, reader, source);
                        var result = Invoke(id, c);
                        Need(result.ReturnValue == (id == 822 ? (uint)c.Arguments.Count : 0xbeefu) &&
                            result.ScriptCallToken == 0 && before == BoundaryFingerprint(session, reader, source),
                            "Date room counter gate/query used current history, changed parameter4 or lost arity.");
                    }
                    var availabilityBefore = BoundaryFingerprint(session, reader, source);
                    var clock = session.CurrentStage.Clock;
                    var stageClock = new DateTime((int)clock.year, clock.month, clock.day, clock.hour, clock.minute, clock.second);
                    Need(Invoke(819, c).ReturnValue == LovePlusLoverDateAvailability.FamilyAtHome(
                        session.Entry.RequirementClock, session.Data.ArchivedContext.ReplayProfile, session.Progression.ProfileConfessionDate,
                        (DayOfWeek)session.Data.NativeWeekday) &&
                        Invoke(1120, c).ReturnValue == LovePlusLoverDateAvailability.Swimming(
                            session.Calendar, stageClock, (uint)c.Arguments.Count) &&
                        availabilityBefore == BoundaryFingerprint(session, reader, source),
                        "Date availability used a current clock/profile or changed state.");
                    var originalDate = session.Date.CaptureSnapshot();
                    var originalRaw = LovePlusReviewedStateQueryCommands.RawBackground(runtime);
                    var originalOverride = LovePlusReviewedStateQueryCommands.BackgroundOverride(runtime);
                    foreach (var part in new uint[] { 9, 13, 18, 19 })
                    {
                        session.Date.SetPart(part);
                        var effectsApply = part >= 10 && part <= 18;
                        foreach (var background in new[] { 483, 489 })
                        {
                            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, originalRaw, 0x10000 + background);
                            foreach (var skills in new[] { new[] { -1, -1, -1 },
                                new[] { 20, -1, -1 }, new[] { 20, 19, -1 } })
                            {
                                session.Date.SetSelectedSkills(skills);
                                var expected = effectsApply && skills[1] == 19 ? 0u :
                                    (effectsApply && skills[0] == 20 || background == 483) ? 1u : 0u;
                                var moodBefore = BoundaryFingerprint(session, reader, source);
                                Need(Invoke(859, c).ReturnValue == expected &&
                                    moodBefore == BoundaryFingerprint(session, reader, source),
                                    "Date spot mood lost the current background, ordered skills, stage gate or read-only boundary.");
                            }
                        }
                    }
                    session.Date.SetSelectedSkills(originalDate.selected_skills);
                    session.Date.SetPart(originalDate.stage);
                    LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, originalRaw, originalOverride);
                    var groupBefore = BoundaryFingerprint(session, reader, source);
                    var expectedGroup = c.Arguments.Count == 0 ? 0u :
                        (uint)LovePlusLoverItemCatalog.Group(unchecked((uint)(short)c.RequireLastArgument()));
                    Need(Invoke(1004, c).ReturnValue == expectedGroup &&
                        groupBefore == BoundaryFingerprint(session, reader, source),
                        "Item group query required unknown ownership or lost original signed16 conversion.");
                    foreach (var cached in new uint[] { 0, 1, 2 })
                    {
                        session.Date.RecordGiftReaction(cached);
                        var before = BoundaryFingerprint(session, reader, source);
                        Need(Invoke(1092, c).ReturnValue == (c.Arguments.Count < 2 ? 2u : cached) &&
                            before == BoundaryFingerprint(session, reader, source),
                            "Cached Date gift reaction read current inventory/relationship or changed the archive.");
                    }
                    var monthlyBefore = BoundaryFingerprint(session, reader, source);
                    Need(Invoke(399, c).ReturnValue == 1 && monthlyBefore == BoundaryFingerprint(session, reader, source),
                        "Monthly query used current RTC/current Profile instead of its private original stage owners.");
                    confessionProperty.SetValue(session.Progression, null);
                    monthlyBefore = BoundaryFingerprint(session, reader, source);
                    Need(Invoke(399, c).ReturnValue == 1 && monthlyBefore == BoundaryFingerprint(session, reader, source),
                        "The already-bound monthly query borrowed the newer Profile's unknown date.");
                    confessionProperty.SetValue(session.Progression, confession);
                    foreach (var id in new uint[] { 533, 534, 535 })
                    {
                        var before = BoundaryFingerprint(session, reader, source);
                        var rejected = false;
                        try { Invoke(id, c); }
                        catch (NotSupportedException error) { rejected = error.Message.EndsWith(": " + id, StringComparison.Ordinal); }
                        Need(rejected && before == BoundaryFingerprint(session, reader, source), "Unrestored replay food wrote a saved cache or source.");
                    }
                    return ScenarioCommandResult.Completed();
                });
                commands.Register(65013, c =>
                {
                    Need(Invoke(805, c).ReturnValue == 2 && Invoke(807, c).ReturnValue == 2,
                        "A Date diary replay opened the DVD/CD menu or discarded arity.");
                    foreach (var id in new uint[] { 806, 808, 829, 830 })
                    {
                        try { Invoke(id, c); }
                        catch (NotSupportedException error) when (error.Message == "This Date has no bound media inventory or candidates.")
                        {
                            continue;
                        }
                        throw new InvalidOperationException("An unbound replay candidate used the current inventory.");
                    }
                    Need(Invoke(3, c).ReturnValue == 1 && Invoke(4, c).ReturnValue == 0 &&
                        Invoke(1024, c).ReturnValue == (uint)session.Data.RecordedEvents.Count,
                        "The replay VM lost its actual modes or loaded count.");
                    Need(Invoke(1027, c).ReturnValue == 2 && Invoke(1028, c).ReturnValue == 1 &&
                        Invoke(1030, c).ReturnValue == 2 && Invoke(1029, c).ReturnValue == 0x0042,
                        "The replay VM did not write/read its own flag and low word.");
                    return ScenarioCommandResult.Completed();
                });
                var program = Caller(Call(133, 112, 2));
                program.blocks[0].operations = new[] { Call(65012, 100), Call(65012, 102, uint.MaxValue),
                    Call(65012, 104, 17, 19, 23), Call(802, 106, uint.MaxValue), Call(803, 108, 17), Call(822, 109, 17, 23), Call(823, 110, 31), Call(399, 111), Call(1092, 113, 4, (uint)girl), Call(1004, 114, 513), Call(819, 115), Call(1120, 116), Call(133, 112, 2) };
                program.blocks[0].operations = new[] { Call(65013, 98, 0x10042, 7) }
                    .Concat(program.blocks[0].operations).ToArray();
                Need(runtime.Start(program) == ScenarioRuntimeStatus.Completed && runtime.TokenCallDepth == 0 &&
                    session.State.NativeWeather.history.current == 0,
                    "Actual Date room dispatch entered an unrelated callee or faulted: " + runtime.Error);
                void Old()
                {
                    var before = BoundaryFingerprint(session, reader, source);
                    foreach (var id in handlers.Keys) Reject(() => Invoke(id, retainedContext));
                    Need(before == BoundaryFingerprint(session, reader, source), "Retired stage handler changed state/history/source.");
                }
                foreach (var id in new uint[] { 3, 4, 1024, 1025, 1026, 1027, 1028, 1029, 1030 })
                    Reject(() => Invoke(id, retainedContext));
                session.CompleteStage(runtime);
                Old();
                var nextCommands = LovePlusNativeCommands.CreateDefault(null);
                var next = new ScenarioRuntime(session.State, nextCommands);
                session.BindStage(nextCommands, next, (_, _) => { }, _ => { });
                Need(ReferenceEquals(session.CurrentStage.Process, good), "Next stage replaced the validated process unexpectedly.");
                Old(); session.Dispose(); Old();
            }
            foreach (var cancelDuringLighting in new[] { false, true })
            using (var reader = new LovePlusLoverDateArchiveReader(source))
            using (var session = new LovePlusLoverDateReplaySession(state, progression, Decode(reader), database, 1, 2))
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var token = session.Data.RecordedEvents[0].Token;
                var child = Child(token, new[] { Call(65014, 1) }, Constant(0));
                var runtime = new ScenarioRuntime(session.State, commands,
                    scriptResolver: new ScenarioScriptCatalog().Add(child));
                var prepared = 0;
                var enteredChild = false;
                commands.Register(65014, _ =>
                {
                    enteredChild = true;
                    return ScenarioCommandResult.Completed();
                });
                session.RecordPrepared += _ =>
                {
                    prepared++;
                    if (!cancelDuringLighting) session.Dispose();
                };
                session.BindStage(commands, runtime, (_, _) => { }, _ =>
                {
                    if (cancelDuringLighting && runtime.Status == ScenarioRuntimeStatus.Running) session.Dispose();
                });
                Need(runtime.Start(Caller(Call(1026, 0, 0))) == ScenarioRuntimeStatus.Faulted &&
                    session.CurrentStage == null && !enteredChild && prepared == (cancelDuringLighting ? 0 : 1),
                    "Canceling replay during presentation still announced or entered the old child.");
            }
            using (var reader = new LovePlusLoverDateArchiveReader(source))
            using (var session = new LovePlusLoverDateReplaySession(state, progression, Decode(reader), database, 1, 2))
            {
                typeof(LovePlusProgressionState).GetProperty("ProfileConfessionDate").SetValue(session.Progression, null);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(session.State, commands);
                session.BindStage(commands, runtime, (_, _) => { }, _ => { });
                var before = BoundaryFingerprint(session, reader, source);
                Need(runtime.Start(Caller(Call(399, 0))) == ScenarioRuntimeStatus.Faulted &&
                    runtime.Error is NotSupportedException error &&
                    error.Message.Contains("calendar Profile+38 date", StringComparison.Ordinal) &&
                    before == BoundaryFingerprint(session, reader, source),
                    "A monthly query without a captured Profile date fabricated the result.");
            }
            foreach (var id in new[] { 533, 534, 535 })
            using (var reader = new LovePlusLoverDateArchiveReader(source))
            using (var session = new LovePlusLoverDateReplaySession(state, progression, Decode(reader), database, 1, 2))
            {
                session.Data.WriteParameter(4, 0xbeef);
                session.Progression.LoverMode.Inventory.owned = null;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                session.BindStage(commands, runtime, (_, _) => { }, _ => { });
                var before = BoundaryFingerprint(session, reader, source);
                Need(runtime.Start(Caller(Call(id, 0))) == ScenarioRuntimeStatus.Faulted && runtime.PendingTicket == null &&
                    runtime.Error is NotSupportedException && runtime.Error.Message.EndsWith(": " + id, StringComparison.Ordinal) &&
                    before == BoundaryFingerprint(session, reader, source), "Actual unbound food opcode did not fail without cache/ticket writes.");
            }
        }

        private static string BoundaryFingerprint(LovePlusLoverDateReplaySession session,
            LovePlusLoverDateArchiveReader reader, LovePlusLoverDateArchive source)
            => JsonConvert.SerializeObject(new { state = session.State.CaptureSnapshot(), save = LovePlusSaveCodec.Capture(session.Progression, session.State, 2, DateTimeOffset.UnixEpoch),
                date = session.Date.CaptureSnapshot(), parameters = session.Data.Parameters, source = source.CaptureSnapshot(), reader.CurrentEvent, reader.RecordEnabled,
                readerState = typeof(LovePlusLoverDateArchiveReader).GetField("archive", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(reader) });
    }
}
