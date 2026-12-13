using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class InvitationBusinessCommandSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(RunChecks(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))));

        public static string RunChecks(string root)
        {
            var checks = 0;
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/appointment_business_native.json")));
            LovePlusLoverInvitationTransaction call = null;
            foreach (var row in proof["rows"])
            {
                if ((int)row["turn"] == 0)
                {
                    call = NewCall((int)row["girl"], (int)row["feeling"], (int)row["flags"] != 0);
                    call.Appointments.SelectDate(new DateTime(2024, 4, 22, 18, 0, 0));
                    Set(call, "PermittedBands", (byte)60);
                    Seed(call.State, (uint)row["seed"]);
                }
                call.State.WriteGlobal(1, 0xa5);
                var rtcReads = 0;
                call.BindRealtimeClock(() => { rtcReads++; return call.Now; });
                call.ProposeAlternative();
                Need(call.Appointments.Draft.Spot == (int)row["spot"] && call.MeetingAccepted &&
                    call.DateAccepted && call.PlaceAccepted && call.Appointments.ReadAutomaticProposalAccepted() &&
                    call.State.CaptureRandomState().SequenceEqual(row["random_state"].Values<uint>()),
                    "Original full proposal/current latch/shared PRNG differs: " + row +
                    " actual=" + call.Appointments.Draft.Spot + " rng=" + string.Join(",", call.State.CaptureRandomState()), ref checks);
                Need(call.State.ReadGlobal(1) == 0xa5, "Native120 changed the selector's global1 result.", ref checks);
                Need(rtcReads == (int)row["rtc_reads"], "Native120 observed the RTC at different producer nodes.", ref checks);
            }
            var appointment = call.Appointments;
            var clone = appointment.CopyForTransaction();
            Need(clone.ReadAutomaticProposalAccepted() && !ReferenceEquals(clone, appointment), "RAM appointment copy lost independent94.", ref checks);
            Need(!LovePlusLoverAppointmentState.Restore(appointment.CaptureSnapshot()).ReadAutomaticProposalAccepted() &&
                !JsonConvert.SerializeObject(appointment.CaptureSnapshot()).Contains("automatic"),
                "The transient proposal latch was added to persistent save data.", ref checks);
            appointment.BeginUnselectedTelephoneDraft();
            Need(appointment.ReadAutomaticProposalAccepted(), "Changing only draft kind cleared native94.", ref checks);
            appointment.BeginDraft(0);
            Need(appointment.ReadAutomaticProposalAccepted() == ((int)proof["lifecycle"]["kind_change"] != 0),
                "Native5d4c98 incorrectly reset the proposal latch.", ref checks);
            appointment.ResetDraft();
            Need(appointment.ReadAutomaticProposalAccepted() == ((int)proof["lifecycle"]["reset"] != 0),
                "Native5d3064 did not reset the proposal latch.", ref checks);
            VerifyRtc(ref checks);
            VerifyDateSearch(root, ref checks);
            VerifyNativeHandlers(ref checks);
            VerifyPrivateRelationship(ref checks);
            return "LOVEPLUS_INVITATION_BUSINESS_OK checks=" + checks +
                " original72 full proposal/shared PRNG, independent94, captured time/RTC, actual DraftKind/argc/replay/VM";
        }

        private static void VerifyDateSearch(string root, ref int checks)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/appointment_date_search_native.json")));
            foreach (var row in proof["rows"])
            {
                //The actual Skip parent already has its separate routed
                //acceptance fixture. These component rows use a real RTM call.
                if ((bool)row["skip"]) continue;
                var call = NewCall();
                var clocks = row["clocks"].Values<DateTime>().ToArray();
                var reads = 0;
                call.BindRealtimeClock(() => clocks[Math.Min(reads++, clocks.Length - 1)]);
                if ((bool)row["busy"]) SetBusyCalendar(call);
                call.Appointments.ResetDraft();
                call.Appointments.BeginDraft((int)row["draft_kind"]);
                Set(call, "PermittedBands", (byte)85);
                var selected = (DateTime)typeof(LovePlusLoverInvitationTransaction)
                    .GetMethod("PrepareAlternativeDate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(call, null);
                Need(selected == (DateTime)row["date"] && call.PermittedBands == (int)row["mask"] &&
                    reads == row["rtc"].Count(), "Original Reset1900 search/mask/RTC differs: " + row["name"], ref checks);
            }
            var empty = proof["empty_proposal"];
            var noPlace = NewCall();
            SetBusyCalendar(noPlace);
            noPlace.Appointments.ResetDraft(); noPlace.Appointments.BeginDraft(0);
            Set(noPlace, "PermittedBands", (byte)85);
            Seed(noPlace.State, 1234);
            var rtcReads = 0;
            noPlace.BindRealtimeClock(() => { rtcReads++; return (DateTime)empty["clock"]; });
            noPlace.ProposeAlternative();
            noPlace.Appointments.Draft.TryReadNativeDate(out var retained);
            Need(retained == (DateTime)empty["date"] && noPlace.PermittedBands == (int)empty["mask"] &&
                noPlace.Appointments.Draft.Spot == (int)empty["spot"] && rtcReads == (int)empty["rtc_count"] &&
                noPlace.MeetingAccepted && noPlace.DateAccepted && noPlace.PlaceAccepted &&
                noPlace.Appointments.ReadAutomaticProposalAccepted() &&
                noPlace.State.CaptureRandomState().SequenceEqual(empty["random_state"].Values<uint>()),
                "The failed search/-1 proposal skipped its original time gate or changed PRNG.", ref checks);
            foreach (var row in proof["other_kinds"])
            {
                var call = NewCall();
                call.Appointments.ResetDraft(); call.Appointments.BeginDraft((int)row["kind"]);
                if (!(bool)row["reset"]) call.Appointments.SelectDate(new DateTime(2024, 4, 22, 18, 0, 0));
                Set(call, "PermittedBands", (byte)60);
                Seed(call.State, 1234);
                var reads = 0;
                call.BindRealtimeClock(() => { reads++; return (DateTime)row["clock"]; });
                call.ProposeAlternative();
                call.Appointments.Draft.TryReadNativeDate(out var date);
                Need(date == (DateTime)row["date"] && call.Appointments.Draft.Spot == (int)row["spot"] &&
                    call.PermittedBands == (int)row["mask"] && reads == (int)row["rtc_reads"] &&
                    call.MeetingAccepted && call.DateAccepted && call.PlaceAccepted &&
                    call.Appointments.ReadAutomaticProposalAccepted() &&
                    call.State.CaptureRandomState().SequenceEqual(row["random_state"].Values<uint>()),
                    "The full120 candidate/RTC/PRNG kind gate differs: " + row["kind"], ref checks);
            }
        }

        private static void SetBusyCalendar(LovePlusLoverInvitationTransaction call) =>
            typeof(LovePlusLoverInvitationTransaction).GetField("calendar", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(call, new Func<DateTime, int, bool>((_, query) => query == 32));

        private static void VerifyRtc(ref int checks)
        {
            var calls = 0;
            var now = new DateTime(2026, 11, 22, 7, 0, 0);
            DateTime Clock() { calls++; return now; }
            var selected = new DateTime(2026, 11, 22, 18, 0, 0);
            Need(LovePlusLoverAppointmentTime.CheckTime(Clock, selected, 60, 204, false) == 2 && calls == 1,
                "117's original early clock did not classify the late closed venue.", ref checks);
            now = now.Date.AddHours(17);
            Need(LovePlusLoverAppointmentTime.CheckTime(Clock, selected, 60, 204, false) == -1 && calls == 2,
                "117 retained the captured call clock across the original live RTC boundary.", ref checks);
            Need(LovePlusLoverAppointmentTime.CheckTime(Clock, selected.Date.AddHours(12), 60, 204, false) == 0 && calls == 2,
                "A directly legal117 time unnecessarily read the RTC.", ref checks);
            Need(LovePlusLoverAppointmentTime.CheckTime(Clock, selected, 60, 204, false, true) == 2 && calls == 2,
                "Skip's117 path read the realtime clock.", ref checks);
            var transaction = NewCall();
            transaction.Appointments.SelectDate(selected);
            transaction.Appointments.SelectSpot(204);
            Set(transaction, "PermittedBands", (byte)60);
            transaction.BindRealtimeClock(Clock);
            var random = transaction.State.CaptureRandomState();
            Need(transaction.CheckTime() == -1 && calls == 3 && random.SequenceEqual(transaction.State.CaptureRandomState()),
                "The actual invitation query did not use its own RTC or consumed RNG.", ref checks);
            transaction.Appointments.BeginDraft(2);
            Need(transaction.CheckTime() == -1 && calls == 3, "Calling-date kind2 borrowed ordinary time rules.", ref checks);
        }

        private static void VerifyNativeHandlers(ref int checks)
        {
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            foreach (var argc in new[] { 0, 1, 3 })
            foreach (var native in new[] { 119, 120, 127 })
            {
                var call = NewCall();
                call.Appointments.SelectDate(new DateTime(2024, 4, 22, 18, 0, 0));
                call.Appointments.SelectSpot(201);
                Set(call, "PermittedBands", (byte)60);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(call.State, commands)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState(replay), RealTimeClock = () => call.Now };
                call.Configure(commands, vm, new LovePlusFriendSpotVisitContext(
                    new LovePlusOriginalCalendarDate(2024, 4, 15, LovePlusOriginalCalendarDateSeed.Id),
                    mode: 1, lover: call.ParameterProgression.LoverMode, nativeDateContextPresent: false), _ => ScenarioCommandResult.Completed());
                var before = JsonConvert.SerializeObject(call.Appointments.CaptureSnapshot());
                var points = call.Active.Current;
                var random = call.State.CaptureRandomState();
                var arguments = argc == 0 ? Array.Empty<uint>() : argc == 1 ? new uint[] { 256 } : new uint[] { 17, 19, 0 };
                Need(Execute(vm, Call(native, arguments)) == argc, "An invitation action replaced its original argc result.", ref checks);
                if (replay != 0)
                    Need(before == JsonConvert.SerializeObject(call.Appointments.CaptureSnapshot()) && points == call.Active.Current &&
                        random.SequenceEqual(call.State.CaptureRandomState()), "A replay performed an invitation write or PRNG draw.", ref checks);
                else if (native == 119)
                    Need(call.Appointments.DraftCommitted && call.Appointments.Draft.IsGirlInvited == (argc == 1),
                        "119 zero args/last complete32-bit Boolean differs.", ref checks);
                var foreign = new ScenarioRuntime(call.State, commands);
                Need(Fails(() => Execute(foreign, Call(native))), "Another VM executed a retained appointment action.", ref checks);
            }
            var typed = NewCall();
            typed.Appointments.BeginDraft(3); //The actual draft, despite ordinary outgoing2.
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(typed.State, registry) { RealTimeClock = () => typed.Now };
            typed.Configure(registry, runtime, new LovePlusFriendSpotVisitContext(
                new LovePlusOriginalCalendarDate(2024, 4, 15, LovePlusOriginalCalendarDateSeed.Id),
                mode: 1, lover: typed.ParameterProgression.LoverMode, nativeDateContextPresent: false), _ => ScenarioCommandResult.Completed());
            var initial = typed.Active.Current;
            Execute(runtime, Call(127));
            Need(initial == typed.Active.Current, "127 derived a nonzero travel cost from the outer call kind.", ref checks);
        }

        private static void VerifyPrivateRelationship(ref int checks)
        {
            var call = NewCall(0, 192);
            call.Appointments.SelectDate(new DateTime(2024, 4, 22, 18, 0, 0));
            Set(call, "PermittedBands", (byte)60);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(call.State, commands) { RealTimeClock = () => call.Now };
            call.Configure(commands, vm, new LovePlusFriendSpotVisitContext(
                new LovePlusOriginalCalendarDate(2024, 4, 15, LovePlusOriginalCalendarDateSeed.Id),
                mode: 1, lover: call.ParameterProgression.LoverMode, nativeDateContextPresent: false), _ => ScenarioCommandResult.Completed());
            var work = (LovePlusLoverModeState)typeof(LovePlusLoverModeState)
                .GetMethod("CopyForTransaction", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(call.ParameterProgression.LoverMode, null);
            work.ApplyClockFeeling(240);
            LovePlusRelationshipParameterCommands.Bind(vm, new LovePlusRelationshipParameterCommands.Inputs
                { Lover = work, PlayerState = call.State, Replay = 0, ContextMode = 0 });
            Seed(call.State, 1234);
            var expected = call.State.CaptureSnapshot();
            var manual = ScenarioGameState.FromSnapshot(expected);
            var map = (ScenarioGameState)typeof(LovePlusSharedMapState)
                .GetMethod("CreateLegacyPreview", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { manual });
            var spot = LovePlusLoverInvitationSuggestion.Select(map, work,
                call.Now, call.Appointments.Draft.Date.Value, 60, -1, 0, false,
                (_, _) => false, false, nextRandom: manual.NextRandom, readRealtime: () => call.Now);
            Execute(vm, Call(120));
            Need(call.Appointments.Draft.Spot == spot && call.ParameterProgression.LoverMode.Feeling == 192 && work.Feeling == 240,
                "120 selected from live Relationship instead of the actual private parameter work.", ref checks);
        }

        private static LovePlusLoverInvitationTransaction NewCall(int girl = 0, int feeling = 240, bool incoming = false)
        {
            var state = new ScenarioGameState();
            for (uint index = 0; index < 112; index++) state.WriteNativeValue(0xa5f60100 + index, 1 | 50u << 8);
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusLoverDateParentReturn(state).InitializeNewSave();
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, 252);
            var progression = new LovePlusProgressionState();
            progression.Relationship((uint)girl).SetCharacterType(girl == 1 ? 1 : 0);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            progression.LoverMode.ApplyClockFeeling(feeling);
            var now = new DateTime(2024, 4, 15, 18, 0, 0);
            if (incoming) LovePlusLoverTelephoneManagerSession.For(state).ApplyReturnedManager(
                new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = 2, incoming_47 = 2,
                    clock = LovePlusLoverTelephoneManagerSession.NativeClock(now) });
            var call = new LovePlusLoverInvitationTransaction(state, progression, now,
                (_, _) => false, _ => false, incomingKind: incoming ? (byte)2 : (byte)0);
            call.BindRealtimeClock(() => call.Now);
            return call;
        }
        private static void Seed(ScenarioGameState state, uint seed)
        {
            var snapshot = state.CaptureSnapshot(); var words = new uint[4]; words[0] = seed;
            for (var i = 1; i < 4; i++) words[i] = unchecked(words[i - 1] * 1812433253 + 1);
            snapshot.random_state_words = words; state.RestoreSnapshot(snapshot);
        }
        private static void Set(object owner, string name, object value) =>
            owner.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance).SetValue(owner, value);
        private static bool Fails(Action action) { try { action(); return false; } catch (InvalidOperationException) { return true; } }
        private static void Need(bool condition, string message, ref int checks)
        { if (!condition) throw new InvalidOperationException(message); checks++; }
    }
}
