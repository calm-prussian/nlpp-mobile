using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual opcode87 query dispatch and Date/Skip owner lifetimes.
    /// Query bodies and invalid ABI fields are controlled component inputs;
    /// this does not claim natural event selection, rendered UI or device QA.</summary>
    public static class LocationEnvironmentCommandSmokeTest
    {
        private static readonly int[] EnvironmentQueries = { 56, 128, 129, 130, 1018 };
        private static int checks;

        public static void RunCompletionFromCommandLine()
        {
            RunFromCommandLine();
            RunRegressionFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_REFERENCE_ROOT");
            if (string.IsNullOrWhiteSpace(root)) root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            checks = 0;
            var originalCases = VerifyOriginalOpcodeCorpus(root);
            VerifyAbsentAndUnknownOwners();
            VerifySignedFieldsAndPureQueries();
            VerifyNestedAndResumedInputs();
            VerifyDateStageOwners();
            VerifySkipOwner(root);
            VerifyPlaybackWeatherOwners(root);
            VerifyRetainedQueries(root);
            Debug.Log("LOVEPLUS_LOCATION_ENVIRONMENT_COMMAND_PASS original-opcode-cases=" + originalCases + " checks=" + checks +
                " commands=17; actual-opcode87/signed-month-hour/full-u32-weather/signed16-background/" +
                "arity-replay/no-save-or-RNG-writes/nested-root-resume/Date-shared-Process/55-production/" +
                "global-vs-181-weather/real-Home-Skip-BindRuntime/Gallery-Capsule-zero-weather/retired-guards/12-retained-query-goldens;" +
                " controlled-query-body=1 natural-selected-full-script=0 pixels=0 device=0");
        }

        public static void RunRegressionFromCommandLine()
        {
            //These component entry points consume JSON/TRB and small catalog
            //TextAssets. Capsule's borrowed driver and the async dialogue
            //fixture create no rendered scene or texture readback.
            ReviewedStateQuerySmokeTest.Verify();
            LoverScriptProcessSmokeTest.RunFromCommandLine();
            LoverDateStageClockSmokeTest.RunFromCommandLine();
            NativeAsyncRegistrationSmokeTest.RunFromCommandLine();
            EventGalleryPlaybackContextSmokeTest.RunFromCommandLine();
            CapsulePlaybackSessionSmokeTest.RunFromCommandLine();
            RunPlaybackOwnersFromCommandLine();
            Debug.Log("LOVEPLUS_LOCATION_ENVIRONMENT_REGRESSION_PASS reviewed-state/ScriptProcess/DateStageClock/" +
                "native-async/Gallery-private-context/Capsule-playback-session/actual-playback-weather-owners; pixels=0 device=0");
        }

        public static void RunPlaybackOwnersFromCommandLine()
        {
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_REFERENCE_ROOT");
            if (string.IsNullOrWhiteSpace(root)) root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            checks = 0;
            VerifyPlaybackWeatherOwners(root);
            Debug.Log("LOVEPLUS_LOCATION_ENVIRONMENT_PLAYBACK_OWNERS_PASS checks=" + checks +
                " Gallery=6 Capsule=3; actual-BindRuntime/CreateRuntime/Context-weather-zero/" +
                "global-weather-independent/no-query-writes/retired-Process; pixels=0 device=0");
        }

        private static void VerifyPlaybackWeatherOwners(string root)
        {
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var gallery = LovePlusEventGalleryCatalog.LoadResource();
            for (var girl = 0; girl < 3; girl++)
            foreach (var id in new[] { "memory:" + girl + ":0", "minidrama:" + girl + ":1" })
            {
                using var context = new LovePlusEventGalleryPlaybackContext(gallery.RequireEntry(id),
                    new DateTime(2030, 7, 15, 23, 24, 25, 678), null, text);
                context.State.NativeWeather.ChangeWeather(3);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(context.State, commands)
                    { ScriptWeather = 3, RejectGenericPortableCommands = true };
                context.BindRuntime(vm, commands);
                Need(vm.ScriptWeather == 0 && context.State.NativeWeather.weather == 3 &&
                    ReferenceEquals(vm.LoverScriptProcess, context.Process) && vm.ScriptInputClock == context.Clock,
                    "Actual Gallery BindRuntime did not copy its explicit Context weather0 independently of global weather.");
                var before = Fingerprint(context.State);
                Query(vm, 56, uint.MaxValue); Query(vm, 128, 1); Query(vm, 129, 3);
                Query(vm, 130, 0); Query(vm, 1018, 1);
                Need(before == Fingerprint(context.State), "Gallery environment queries changed the private roots or shared RNG.");
                context.State.NativeWeather.ChangeWeather(2);
                before = Fingerprint(context.State);
                Query(vm, 1018, 1, 0, uint.MaxValue);
                Need(vm.ScriptWeather == 0 && context.State.NativeWeather.weather == 2 && before == Fingerprint(context.State),
                    "Gallery1018 replaced its real Process capture with a later global weather value.");
                context.Retire();
                Need(vm.LoverScriptProcess == null, "Gallery retirement retained the actual old Process binding.");
                foreach (var native in EnvironmentQueries) Fault<ObjectDisposedException>(vm, native, "retired Gallery playback");
            }

            var catalogPath = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_CATALOG");
            if (string.IsNullOrWhiteSpace(catalogPath))
                catalogPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/CapsuleGallery/catalog.json");
            var capsule = LovePlusCapsuleGalleryCatalog.FromJson(File.ReadAllText(catalogPath));
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-environment-capsule-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var empty = new LovePlusJsonSaveStore(directory).LoadCapsuleAssociatedSlot(0);
                for (var girl = 0; girl < 3; girl++)
                {
                    var entry = capsule.RequireEntry("capsule:" + girl + ":0");
                    var input = LovePlusCapsulePlaybackInputs.Prepare(entry, new DateTime(2030, 5, 17, 23, 24, 25, 678),
                        LovePlusCapsulePlaybackInputs.OwnerPresence.Absent, null, empty.ProfileGirl);
                    var session = new LovePlusCapsulePlaybackSession(entry, true, true,
                        new LovePlusSharedBandSettingsSnapshot { band = 2 });
                    using var bank = new LovePlusScriptTextBank();
                    using var scope = new LovePlusLoverDateTextScope(
                        new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank);
                    try
                    {
                        session.Prepare(empty, input, true, null);
                        session.Context.State.NativeWeather.ChangeWeather(3);
                        var vm = session.CreateRuntime(LovePlusNativeCommands.CreateDefault(null));
                        vm.RejectGenericPortableCommands = true;
                        Need(vm.ScriptWeather == 0 && session.Context.State.NativeWeather.weather == 3 &&
                            ReferenceEquals(vm.LoverScriptProcess, session.Process) && vm.ScriptInputClock == input.Clock,
                            "Actual Capsule CreateRuntime did not copy its explicit Context weather0 independently of global weather.");
                        session.InitializeText(scope, text);
                        var before = Fingerprint(session.Context.State);
                        Query(vm, 56, uint.MaxValue); Query(vm, 128, 0); Query(vm, 129, 3);
                        Query(vm, 130, 0); Query(vm, 1018, 1);
                        Need(before == Fingerprint(session.Context.State), "Capsule environment queries changed private Player/Relationship roots or shared RNG.");
                        session.Context.State.NativeWeather.ChangeWeather(2);
                        before = Fingerprint(session.Context.State);
                        Query(vm, 1018, 1, 0, uint.MaxValue);
                        Need(vm.ScriptWeather == 0 && session.Context.State.NativeWeather.weather == 2 && before == Fingerprint(session.Context.State),
                            "Capsule1018 replaced its actual Process capture with a later global weather value.");
                        session.Stop(LovePlusCapsulePlaybackSession.ExitKind.StartStop, () => { });
                        Need(vm.LoverScriptProcess == null, "Capsule stop retained the old actual Process binding.");
                        foreach (var native in EnvironmentQueries) Fault<ObjectDisposedException>(vm, native, "stopped Capsule playback");
                    }
                    finally
                    {
                        if (!session.IsStopped) session.Stop(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, () => { });
                        session.Dispose();
                    }
                }
                Need(Directory.GetFiles(directory).Length == 0, "Playback weather queries published a private Capsule save slot or common file.");
            }
            finally { Directory.Delete(directory, true); }
        }

        private static int VerifyOriginalOpcodeCorpus(string root)
        {
            var proof = Read(root, "location_environment_native.json");
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Environment opcode fixture is not from the locked original code.bin.");
            Need(proof["classification"].Count() == 17 && proof["classification"].All(row =>
                    (uint)row["immediate_wait"] == 0 && (uint)row["asynchronous_registration"] == 0 && (uint)row["archive_query"] == 0),
                "Original environment query wait/archive classification differs.");
            var state = PollutedState();
            state.NativeWeather.weather = 3;
            var before = Fingerprint(state);
            var count = 0;
            var seen = new HashSet<int>();
            foreach (var row in proof["cases"].Where(row => EnvironmentQueries.Contains((int)row["native"])))
            {
                uint Field(string name) => unchecked((uint)(long)(row["inputs"][name] ?? proof["defaults"][name]));
                var present = (bool)row["process_present"];
                var vm = Vm(state);
                if (present) vm.LoverScriptProcess = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                vm.ScriptBackground = 902;
                var month = unchecked((sbyte)Field("month_byte"));
                var hour = unchecked((sbyte)Field("hour_byte"));
                var weather = Field("weather_word");
                LovePlusReviewedStateQueryCommands.ObserveBackground(vm,
                    unchecked((int)Field("raw_background_word")), unchecked((int)Field("override_background_word")));
                LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs
                {
                    ProcessPresent = present, Replay = (byte)row["replay"],
                    Month = () => month, Hour = () => hour, Weather = () => weather,
                    EffectiveBackground = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(vm)
                });
                var native = (int)row["native"];
                Query(vm, native, (uint)row["result"], row["arguments"].Values<uint>().ToArray());
                seen.Add(native); count++;
            }
            Need(count == 2976 && seen.Count == EnvironmentQueries.Length,
                "Original56/128/129/130/1018 opcode corpus is incomplete: " + count);
            Need(before == Fingerprint(state), "Original environment opcode corpus changed save values or shared RNG.");
            return count;
        }

        private static void VerifyAbsentAndUnknownOwners()
        {
            var state = PollutedState();
            state.NativeWeather.weather = 3;
            var vm = Vm(state);
            vm.ScriptBackground = 151;
            foreach (var args in ArgumentShapes())
                foreach (var native in EnvironmentQueries)
                    Query(vm, native, native == 1018 ? 1u : 0u, args);

            //An explicitly absent Process must not borrow an unrelated clock,
            //renderer mirror, or weather copy which happens to be present.
            vm.BindScriptClock(new DateTime(2026, 8, 15, 22, 0, 0));
            vm.ScriptWeather = 3;
            LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs
            { ProcessPresent = false, Clock = () => throw new Exception("Absent Process read a clock.") });
            foreach (var native in EnvironmentQueries) Query(vm, native, native == 1018 ? 1u : 0u);

            foreach (var native in EnvironmentQueries)
            {
                var unknown = Vm(PollutedState());
                unknown.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                LovePlusReviewedStateQueryCommands.Bind(unknown, new LovePlusReviewedStateQueryCommands.Inputs
                { Month = () => null, Hour = () => null, Weather = () => null });
                if (native == 56) LovePlusReviewedStateQueryCommands.MarkBackgroundUnknown(unknown);
                Fault<NotSupportedException>(unknown, native, "present owner with unknown input");
            }

            //An explicitly unknown bound clock cannot borrow a different
            //captured clock left on the VM by another owner.
            var unknownClock = Vm(PollutedState());
            unknownClock.BindScriptClock(new DateTime(2026, 7, 15, 22, 0, 0));
            LovePlusReviewedStateQueryCommands.Bind(unknownClock, new LovePlusReviewedStateQueryCommands.Inputs
            { Clock = () => null });
            foreach (var native in new[] { 128, 129, 130 })
                Fault<NotSupportedException>(unknownClock, native, "explicitly unknown clock with unrelated VM input");

            //A missing original-identity presenter cannot turn its display
            //mirror into proof of the two independent Process background fields.
            var missing = new ScenarioRuntime(new ScenarioGameState(),
                LovePlusNativeCommands.CreateDefault(null, background: new MissingBackgroundIdentity()))
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(), RejectGenericPortableCommands = true };
            Execute(missing, Call(55, 10739));
            missing.ScriptBackground = 151;
            Fault<NotSupportedException>(missing, 56, "55 without original raw/override observation");
        }

        private static void VerifySignedFieldsAndPureQueries()
        {
            var state = PollutedState();
            var vm = Vm(state);
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            sbyte month = 1, hour = 0;
            uint weather = 0;
            var inputs = new LovePlusReviewedStateQueryCommands.Inputs
            {
                Clock = () => new DateTime(2030, 7, 15, 13, 0, 0),
                Month = () => month, Hour = () => hour, Weather = () => weather,
                EffectiveBackground = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(vm)
            };
            LovePlusReviewedStateQueryCommands.Bind(vm, inputs);
            var before = Fingerprint(state);
            //The original corpus covers all256 month/hour values. Here an
            //explicit signed field must take precedence over a valid but
            //different DateTime projection, with no mutation of player state.
            month = -1; hour = -1;
            Query(vm, 128, 4); Query(vm, 129, 0); Query(vm, 130, 1);
            foreach (var raw in new uint[] { 0, 1, 2, 3, 4, 255, 256, 0x10000, 0x80000000, uint.MaxValue })
            {
                weather = raw;
                foreach (var args in ArgumentShapes()) Query(vm, 1018, raw < 2 ? 1u : 0u, args);
            }
            foreach (var raw in new[] { -32768, -1, 0, 151, 32767, 65536 + 151 })
            {
                LovePlusReviewedStateQueryCommands.ObserveBackground(vm, raw, -1);
                vm.ScriptBackground = 902;
                Query(vm, 56, unchecked((uint)(short)raw));
                LovePlusReviewedStateQueryCommands.ObserveBackground(vm, 32767, raw);
                Query(vm, 56, unchecked((uint)(short)(raw == -1 ? 32767 : raw)), 17, 19);
            }
            month = 9; hour = 4; weather = 1;
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                inputs.Replay = replay;
                foreach (var args in ArgumentShapes())
                {
                    Query(vm, 128, 2, args); Query(vm, 129, 0, args);
                    Query(vm, 130, 1, args); Query(vm, 1018, 1, args);
                }
            }
            Need(Fingerprint(state) == before, "Pure environment queries changed save values or consumed shared RNG.");
        }

        private static void VerifyNestedAndResumedInputs()
        {
            var state = PollutedState();
            state.NativeWeather.weather = 1;
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var child = NativeAsyncRegistrationSmokeTest.Program(EnvironmentQueries.Select(id => Call(id)).ToArray());
            child.route = new ScenarioDispatchRoute { dispatch_route_high = 0x10004900, dispatch_route_low = 0x22000000 };
            var vm = new ScenarioRuntime(state, commands, scriptResolver: new ScenarioScriptCatalog().Add(child))
            { LoverScriptProcess = new LovePlusLoverScriptProcessState(), ScriptWeather = 1, RejectGenericPortableCommands = true };
            var captured = new DateTime(2026, 1, 15, 4, 59, 58);
            vm.BindScriptClock(captured);
            LovePlusReviewedStateQueryCommands.ObserveBackground(vm, 10739, 151);
            LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs
            {
                Clock = () => captured, Weather = () => vm.ScriptWeather,
                EffectiveBackground = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(vm)
            });
            var results = new List<string>();
            vm.NativeCommandExecuted += (context, result) =>
            {
                if (EnvironmentQueries.Contains((int)context.Operation.function_id))
                    results.Add(context.Operation.function_id + ":" + result.ReturnValue);
            };
            commands.Register(65000, _ =>
            {
                state.NativeWeather.ChangeWeather(3); vm.ScriptBackground = 777;
                vm.RealTimeClock = () => new DateTime(2030, 7, 3, 13, 0, 0);
                return ScenarioCommandResult.Completed();
            });
            commands.Register(65001, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation)));
            var nested = new ScenarioOperation { op = "dispatch_token64", target_route_high = 0x10004900,
                target_route_low = 0x22000000, entry_selector = 0, token_hex = "0x1000490022000000" };
            var program = NativeAsyncRegistrationSmokeTest.Program(Call(65000), nested, Call(65001),
                Call(56), Call(128), Call(129), Call(130), Call(1018));
            Need(vm.Start(program) == ScenarioRuntimeStatus.Suspended, "Nested environment fixture did not reach its real wait: " + vm.Error);
            var ticket = vm.PendingTicket;
            Need(vm.Resume(ticket) == ScenarioRuntimeStatus.Completed, "Environment query resume failed: " + vm.Error);
            var expected = new[] { "56:151", "128:3", "129:0", "130:1", "1018:1" };
            Need(results.SequenceEqual(expected.Concat(expected)), "Nested/resumed queries borrowed the later RTC, global weather or background mirror.");
            Query(vm, 128, 3); Query(vm, 129, 0); Query(vm, 1018, 1);
            Need(vm.ScriptInputClock == captured, "A repeated root query reset the captured Process clock.");
        }

        private static void VerifyDateStageOwners()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2026, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0); appointments.SelectDate(new DateTime(2026, 9, 19, 12, 0, 0));
            appointments.SelectSpot(303); appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, new DateTime(2026, 9, 19, 4, 31, 12));
            var state = PollutedState();
            state.NativeWeather.date = new LovePlusNativeDateWeatherState { selected = 1, baseline = 3 };
            var date = new LovePlusLoverDateScriptState();
            var evaluation = new LovePlusLoverDateEvaluationState();
            var calendar = new LovePlusLoverCalendar(null, null, 0);
            var sink = new OriginalBackground();
            sink.SetBackground(11000, 0, 0);
            var commands = LovePlusNativeCommands.CreateDefault(null, background: sink);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            using var stage = LovePlusLoverDateStageCommands.Configure(commands, vm, date, evaluation, entry,
                progression.LoverMode, calendar, progression.FriendMode.MailCallbacks, progression.Relationship);
            Query(vm, 56, uint.MaxValue);
            Query(vm, 128, 2); Query(vm, 129, 0); Query(vm, 130, 1); Query(vm, 1018, 1);
            Execute(vm, Call(55, 0x80000001, 0xdeadbeef, 10739));
            vm.ScriptBackground = 902;
            Query(vm, 56, 151); Query(vm, 1173, 10739);
            Query(vm, 1087, 0xdeadbeef); Query(vm, 1088, 0x80000001);
            state.NativeWeather.ChangeWeather(3);
            Query(vm, 1018, 1);
            Execute(vm, Call(181, 3));
            Query(vm, 1018, 0); Query(vm, 180, 3);
            Execute(vm, Call(181, 0));
            Query(vm, 1018, 1); Query(vm, 180, 0);
            vm.RealTimeClock = () => new DateTime(2030, 7, 1, 13, 0, 0);
            //Another component's public clock-hour mirror cannot supersede the
            //stage's independently captured original +50 input record.
            vm.ScriptClockHour = 13;
            Query(vm, 128, 2); Query(vm, 129, 0); Query(vm, 130, 1);
            Query(vm, 61, 471, 303);

            stage.Dispose();
            foreach (var native in EnvironmentQueries) Fault<InvalidOperationException>(vm, native, "disposed Date stage");
            date.SetPart(25);
            var nextCommands = LovePlusNativeCommands.CreateDefault(null, background: sink);
            var next = new ScenarioRuntime(state, nextCommands) { RejectGenericPortableCommands = true };
            using var nextStage = LovePlusLoverDateStageCommands.Configure(nextCommands, next, date, evaluation, entry,
                progression.LoverMode, calendar, progression.FriendMode.MailCallbacks, progression.Relationship);
            Need(ReferenceEquals(stage.Process, nextStage.Process), "Date stage transition replaced the actual shared Process.");
            Query(next, 56, 151); Query(next, 1173, 10739);
            Query(next, 1087, 0xdeadbeef); Query(next, 1088, 0x80000001);
            Query(next, 128, 2); Query(next, 129, 0); Query(next, 1018, 1);
            var separate = Vm(new ScenarioGameState());
            separate.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Query(separate, 56, uint.MaxValue);
        }

        private static void VerifySkipOwner(string root)
        {
            var resource = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime");
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(resource, "FriendMode/condition_database.bytes")));
            var resolver = new LovePlusLoverScheduleEventResolver(new LovePlusLoverSleepEventResolver(database,
                File.ReadAllBytes(Path.Combine(resource, "LoverMode/sleep_refine.bytes"))));
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-environment-skip-" + Guid.NewGuid().ToString("N"));
            try
            {
                var now = new DateTime(2026, 11, 11, 8, 32, 14);
                var confession = now.AddDays(-7);
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), localNowProvider: () => now);
                persistent.StartNewGame(); persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(confession.Year, confession.Month, confession.Day, LovePlusOriginalCalendarDateSeed.Id));
                typeof(LovePlusProgressionState).GetMethod("RecordProfileConfessionDate", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(persistent.Progression, new object[] { 0u, confession });
                persistent.StoryMode.CompleteFriendMode();
                var home = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                    LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                home.InitializeLoverHome(observedTime: now);
                var baseline = persistent.Save();
                var source = Fingerprint(persistent.ScenarioState);
                var skip = new LovePlusSkipSession(baseline, now, resolver, () => now);
                skip.BeginAction();
                Need(skip.HasPendingScript, "The actual new-save/Home/Skip resolver did not produce a pending script.");
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(skip.State, commands) { RejectGenericPortableCommands = true };
                skip.BindRuntime(commands, vm);
                Need(skip.ScriptProcess != null && ReferenceEquals(vm.LoverScriptProcess, skip.ScriptProcess),
                    "Skip environment fixture did not bind its actual Process.");
                var capturedWeather = vm.ScriptWeather;
                Need(capturedWeather.HasValue, "Skip did not capture its actual weather.");
                LovePlusReviewedStateQueryCommands.ObserveBackground(vm, 11000, 151);
                var before = Fingerprint(skip.State);
                Query(vm, 56, 151); Query(vm, 128, 2); Query(vm, 129, 2); Query(vm, 130, 0);
                Query(vm, 1018, capturedWeather.Value < 2 ? 1u : 0u);
                Need(before == Fingerprint(skip.State), "Skip environment reads changed its working save or RNG.");
                var foreign = new ScenarioRuntime(skip.State, commands) { RejectGenericPortableCommands = true };
                foreach (var native in EnvironmentQueries) Fault<InvalidOperationException>(foreign, native, "foreign Skip VM");
                var process = skip.ScriptProcess;
                var processProperty = typeof(LovePlusSkipSession).GetProperty("ScriptProcess");
                processProperty.SetValue(skip, new LovePlusLoverScriptProcessState());
                foreach (var native in EnvironmentQueries) Fault<InvalidOperationException>(vm, native, "replaced Skip Session Process");
                processProperty.SetValue(skip, process);
                now = new DateTime(2030, 7, 15, 23, 0, 0);
                skip.State.NativeWeather.ChangeWeather(capturedWeather.Value < 2 ? 3u : 0u);
                Query(vm, 128, 2); Query(vm, 129, 2); Query(vm, 130, 0);
                Query(vm, 1018, capturedWeather.Value < 2 ? 1u : 0u);
                Need(vm.ScriptInputClock == skip.ActionClock, "Skip did not retain the captured ActionClock.");
                skip.CompleteOriginalScript();
                Need(!skip.HasPendingScript && skip.Plan.CurrentSlot == 1, "Actual Skip completion did not retire its pending Process.");
                before = Fingerprint(skip.State);
                foreach (var native in EnvironmentQueries) Fault<InvalidOperationException>(vm, native, "completed Skip script");
                Need(before == Fingerprint(skip.State) && source == Fingerprint(persistent.ScenarioState),
                    "Retired Skip queries changed completed or live source state.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        private static void VerifyRetainedQueries(string root)
        {
            //Reuse original dispatcher goldens, taking representative boundaries
            //rather than rerunning the existing full signed16-domain suites.
            var vm = Vm(PollutedState());
            var map = Read(root, "map_background_native.json");
            foreach (var direction in new[] { "map_to_background", "background_to_map" })
                GoldenRows(vm, (int)map[direction]["native"], map[direction]["dispatch"], "result");
            GoldenRows(vm, 59, Read(root, "map_area_native.json")["dispatch"], "result");
            GoldenRows(vm, 60, Read(root, "station_background_native.json")["dispatch"], "result");
            GoldenRows(vm, 1085, Read(root, "spot_area_native.json")["dispatch"], "result");
            GoldenRows(vm, 1114, Read(root, "room_background_native.json")["cases"], "expected");
            GoldenRows(vm, 1115, Read(root, "spot_validity_native.json")["cases"], "expected");
            Query(vm, 61, 467); Query(vm, 61, 467, 303);
            Query(vm, 132, 0); Query(vm, 1087, 0); Query(vm, 1088, 0);
            Query(vm, 180, 1);
            vm.GameState.NativeWeather.weather = 0;
            vm.GameState.NativeWeather.date = new LovePlusNativeDateWeatherState { selected = 3, baseline = 1 };
            Query(vm, 180, 3);
            vm.GameState.NativeWeather.date.special = true; vm.GameState.NativeWeather.date.mode = 25;
            Query(vm, 180, 1, 99, uint.MaxValue);

            var warmth = Read(root, "lover_date_stage_clock_native.json")["warmth_cases"]
                .First(row => (uint)row["result"] != 0 && (int)row["month_byte"] >= 1 &&
                    (int)row["month_byte"] <= 12 && (int)row["scheduled_hour_byte"] <= 23);
            var appointments = new LovePlusLoverAppointmentState();
            var clock = new DateTime(2026, (int)warmth["month_byte"], 15, (int)warmth["scheduled_hour_byte"], 0, 0);
            appointments.BeginDraft(0); appointments.SelectDate(clock); appointments.SelectSpot(201); appointments.CommitDraft(false);
            using var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(),
                LovePlusLoverDateEntryContext.FromMainDateTask(appointments, clock));
            stage.Bind(vm); stage.SetResolvedBackground((int)warmth["background"]);
            Query(vm, 132, (uint)warmth["result"], 0, uint.MaxValue);
        }

        private static void GoldenRows(ScenarioRuntime vm, int native, JToken rows, string result)
        {
            var source = rows.ToArray();
            Need(source.Length != 0, "Missing original dispatcher rows for " + native);
            var indices = new[] { 0, 1, 2, source.Length / 2, source.Length - 2, source.Length - 1 }
                .Where(index => index >= 0 && index < source.Length).Distinct();
            foreach (var index in indices)
                Query(vm, native, (uint)source[index][result], source[index]["arguments"].Values<uint>().ToArray());
        }

        private static JObject Read(string root, string name) => JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data", name)));
        private static ScenarioRuntime Vm(ScenarioGameState state) => new ScenarioRuntime(state,
            LovePlusNativeCommands.CreateDefault(null)) { RejectGenericPortableCommands = true };
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static IEnumerable<uint[]> ArgumentShapes()
        {
            yield return Array.Empty<uint>(); yield return new[] { 0u }; yield return new[] { 91u, uint.MaxValue, 0x80000000u };
        }
        private static ScenarioGameState PollutedState()
        {
            var state = new ScenarioGameState();
            foreach (var native in EnvironmentQueries.Concat(new[] { 57, 58, 59, 60, 61, 132, 180, 1085, 1087, 1088, 1114, 1115 }))
            {
                state.WriteNativeValue((uint)native, 0xfedcba98);
                state.WriteNativeValue(unchecked(0xa5000000u + (uint)native * 65537u), 0xfedcba98);
            }
            return state;
        }
        private static void Query(ScenarioRuntime vm, int native, uint expected, params uint[] arguments)
        {
            var actual = Execute(vm, Call(native, arguments));
            Need(actual == expected, "Environment opcode87 mismatch native=" + native + " expected=" + expected + " actual=" + actual);
            Need(vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0,
                "Synchronous environment query unexpectedly registered a wait: " + native);
        }
        private static void Fault<T>(ScenarioRuntime vm, int native, string boundary) where T : Exception
        {
            var before = Fingerprint(vm.GameState);
            Need(vm.Start(NativeAsyncRegistrationSmokeTest.Program(Call(native))) == ScenarioRuntimeStatus.Faulted && vm.Error is T,
                "Environment query accepted " + boundary + ": native=" + native + " error=" + vm.Error);
            Need(before == Fingerprint(vm.GameState), "Rejected environment query changed save or RNG at " + boundary);
        }
        private static void Need(bool condition, string detail)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(detail);
        }
        private sealed class MissingBackgroundIdentity : IScenarioBackgroundSink
        { public void SetBackground(uint selector, uint option0, uint option1) { } }
        private sealed class OriginalBackground : IScenarioBackgroundSink, IScenarioBackgroundIdentitySource,
            IScenarioOriginalBackgroundIdentitySource
        {
            public int CurrentRawBackground { get; private set; } = -1;
            public int CurrentBackgroundOverride { get; private set; } = -1;
            public int CurrentScriptBackground => CurrentBackgroundOverride == -1 ? CurrentRawBackground : CurrentBackgroundOverride;
            public void SetBackground(uint selector, uint option0, uint option1)
            {
                CurrentRawBackground = unchecked((short)selector);
                CurrentBackgroundOverride = LovePlusReviewedStateQueryCommands.RawBackgroundOverride(selector, selector);
            }
        }
    }
}
