using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Production transactions against the complete ARM ordinary and
    /// cross-mode meeting reply matrices. No source-text assertions.</summary>
    public static class SkipMailReplySmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static readonly DateTime Now = new DateTime(2012, 4, 9, 8, 0, 0);
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo RestorePlan = typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom", Hidden);
        private static readonly MethodInfo RestoreAppointments = typeof(LovePlusLoverAppointmentState).GetMethod("Restore",
            BindingFlags.Static | BindingFlags.NonPublic, null,
            new[] { typeof(LovePlusLoverAppointmentSnapshot), typeof(bool) }, null);

        private sealed class Input
        {
            public LovePlusLoadedSave Loaded;
            public LovePlusSkipSession Skip;
            public LovePlusProgressionState Progression;
            public ScenarioGameState State;
            public LovePlusFriendMail Incoming;
            public LovePlusSaveDocument Document;
            public DateTime Clock;
            public string Fingerprint, Friends, RtmAppointments, SkipAppointments;
        }

        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
        }

        public static void RunAll(string root)
        {
            var folder = Path.Combine(Path.GetTempPath(), "skip-mail-reply-" + Guid.NewGuid().ToString("N"));
            try
            {
                var baselines = NewBaselines(root, folder);
                var original = baselines.Select(value => JsonConvert.SerializeObject(value)).ToArray();
                var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
                var normal = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skip_mail_reply_native.json")));
                var meeting = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skip_meeting_reply_native.json")));
                Need((string)normal["code_sha256"] == CodeHash && (string)meeting["code_sha256"] == CodeHash,
                    "Reply fixture belongs to a different original binary.");
                var ordinaryCount = 0;
                foreach (var section in new[] { "finite", "boundaries", "owners", "emojis", "costs", "disabled" })
                foreach (var row in normal[section])
                {
                    var input = Prepare(baselines[(int)row["girl"]], row, false, resolver);
                    var tx = new LovePlusLoverMailReplyTransaction(input.Document, input.Skip);
                    var expectedSuccess = row["outgoing"].Any();
                    var rejected = false;
                    try { tx.Send(input.Incoming.Id, (int)row["reply"], (int)row["emoji"], input.Clock,
                        input.Skip == null ? input.Clock.DayOfWeek == DayOfWeek.Sunday : input.Skip.Plan.Weekday == 0, false); }
                    catch (InvalidOperationException) { if (expectedSuccess) throw; rejected = true; }
                    Need(rejected == !expectedSuccess && tx.IsCompleted == expectedSuccess,
                        "Ordinary reply acceptance differs: " + row);
                    VerifyCommon(input, tx.Progression, tx.State, tx.Outgoing, expectedSuccess, row, "after_callbacks", false);
                    if (!expectedSuccess)
                        Need(Fingerprint(tx.Progression, tx.State) == input.Fingerprint,
                            "Rejected ordinary reply changed its isolated owners: " + row);
                    ordinaryCount++;
                }
                Need(ordinaryCount == 7398, "Ordinary reply matrix lost cases: " + ordinaryCount);

                var meetingCount = 0;
                foreach (var section in new[] { "replies", "retained", "emojis" })
                foreach (var row in meeting[section])
                {
                    var input = Prepare(baselines[(int)row["girl"]], row, true, resolver);
                    var beforePlan = JsonConvert.SerializeObject(input.Skip.Plan.Capture());
                    var tx = new LovePlusLoverMeetingMailReplyTransaction(input.Document, skip: input.Skip);
                    tx.Send(input.Incoming.Id, (int)row["reply"], input.Clock, input.Skip.Plan.Weekday == 0,
                        false, (int)row["emoji"]);
                    Need(tx.IsCompleted && tx.ConfirmationId == 0, "Skip meeting created an RTM confirmation: " + row);
                    VerifyCommon(input, tx.Progression, tx.State, tx.Outgoing, true, row, "callbacks", true);
                    Need(JsonConvert.SerializeObject(tx.SkipAppointments.CaptureSnapshot().records) ==
                        JsonConvert.SerializeObject(input.Skip.Appointments.CaptureSnapshot().records),
                        "Meeting reply rewrote a saved physical appointment: " + row);
                    Need((string)row["before_records"] == (string)row["records"], "ARM fixture unexpectedly rewrote physical records.");
                    for (var slot = 0; slot < 4; slot++)
                        VerifyRecord(tx.SkipAppointments.Record(slot), Bytes((string)row["records"]), slot * 16,
                            "Meeting physical slot " + slot + ": " + row);
                    var draft = Bytes((string)row["draft"]);
                    VerifyRecord(tx.SkipAppointments.Draft, draft, 0, "Meeting retained draft: " + row);
                    var owner = row["draft_owner"].Values<int>().ToArray();
                    Need(tx.SkipAppointments.DraftKind == unchecked((sbyte)owner[0]) &&
                        tx.SkipAppointments.DraftCommitted == (owner[1] != 0), "Meeting draft selector/commit differs: " + row);
                    Need(beforePlan == JsonConvert.SerializeObject(input.Skip.Plan.Capture()) &&
                        input.Skip.Plan.CurrentSlot == (byte)row["after_slot"] && input.Skip.Plan.Weekday == (byte)row["after_weekday"],
                        "Meeting reply advanced the independent Skip plan: " + row);
                    Need(JsonConvert.SerializeObject(input.Skip.Appointments.CaptureSnapshot()) == input.SkipAppointments,
                        "Meeting transaction published into the live Skip appointment owner.");
                    Need(tx.State.ReadNativeValue(LovePlusLoverStatisticsState.AvailabilityKey + 1193) == (uint)row["day_b8"],
                        "Skip reply published RTM aggregate Date+b8: " + row);
                    meetingCount++;
                }
                Need(meetingCount == 1848, "Meeting reply matrix lost cases: " + meetingCount);
                for (var girl = 0; girl < 3; girl++)
                    Need(original[girl] == JsonConvert.SerializeObject(baselines[girl]), "Reply matrix changed its RTM source baseline.");
                Debug.Log("LOVEPLUS_SKIP_MAIL_REPLY_OK ordinary=" + ordinaryCount + " meeting=" + meetingCount +
                    " complete ARM/Feeling/RNG/callback/queue/outgoing/AP/draft/physical-record/isolation/bit4 cases");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        private static LovePlusSaveDocument[] NewBaselines(string root, string folder)
        {
            var result = new LovePlusSaveDocument[3];
            for (var girl = 0; girl < 3; girl++)
                result[girl] = NewBaseline(root, Path.Combine(folder, girl.ToString()), girl, Now);
            return result;
        }

        //Shared with Host/Event CPU checks; all clock/Home/Name owners come
        //from the real new-game and confession/Home entry before fixture scalars.
        public static LovePlusSkipSession CreateSkipBaseline(int girl, int character, int feeling, DateTime now)
        {
            var folder = Path.Combine(Path.GetTempPath(), "skip-mail-input-" + Guid.NewGuid().ToString("N"));
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var baseline = NewBaseline(root, folder, girl, now);
                baseline.progression.lover_mode.shared.character_type = character;
                baseline.progression.lover_mode.feeling = feeling;
                return new LovePlusSkipSession(baseline, now,
                    new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources()), () => now);
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        private static LovePlusSaveDocument NewBaseline(string root, string folder, int girl, DateTime now)
        {
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder), localNowProvider: () => now);
            session.StartNewGame();
            session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
            session.Progression.Relationship((uint)girl).SetCharacterType(0);
            session.Progression.FriendMode.Complete(girl);
            session.Progression.LoverMode.CompleteConfession(girl, session.Progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(now.Year, now.Month, now.Day, LovePlusOriginalCalendarDateSeed.Id));
            session.StoryMode.CompleteFriendMode();
            new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database)).InitializeLoverHome(observedTime: now);
            Need(LovePlusLoverPlayerNameSession.TryReadCurrent(session.ScenarioState, out _, out _),
                "Genuine new Home did not construct its calling-name owner.");
            return session.Save();
        }

        private static Input Prepare(LovePlusSaveDocument baseline, JToken row, bool meeting,
            LovePlusLoverScheduleEventResolver resolver)
        {
            //Fixture inputs replace explicit saved scalar/record values on a
            //genuine new Home; clocks, Profile, Name and other owners remain real.
            var original = LovePlusSaveCodec.Restore(baseline);
            var document = LovePlusSaveCodec.Capture(original.Progression, original.ScenarioState, 0, storyMode: original.StoryMode);
            var lover = document.progression.lover_mode;
            lover.shared.character_type = meeting ? 0 : (int)row["character"];
            lover.feeling = (int)row["feeling"];
            var friend = document.progression.friend_mode;
            friend.mail = Array.Empty<LovePlusFriendMailSnapshot>();
            friend.pending_mail = Array.Empty<LovePlusFriendPendingMailSnapshot>();
            friend.pending_mail_elapsed_units = 0; friend.pending_mail_suppress_next_pulse = false;
            friend.incoming_mail_sequence = meeting ? 122u : 76u; friend.outgoing_mail_sequence = 0;
            var initialCallbacks = meeting ? new[] { 0, 0 } : row["callbacks"].Values<int>().ToArray();
            friend.mail_callback_value_10 = initialCallbacks[0]; friend.mail_callback_previous_10 = initialCallbacks[0];
            friend.mail_callback_value_1c = initialCallbacks[1]; friend.mail_callback_previous_1c = initialCallbacks[1];
            document.progression.player_active = new LovePlusPlayerActiveSnapshot
            { current = meeting ? 0 : (int)row["active"], base_maximum = 99 };
            var input = new Input { Loaded = LovePlusSaveCodec.Restore(document), Clock = meeting ? Now : Clock(row["clock"]) };
            input.Progression = input.Loaded.Progression; input.State = input.Loaded.ScenarioState;
            if (meeting || row["skip_slot"].Type != JTokenType.Null)
            {
                input.Skip = new LovePlusSkipSession(LovePlusSaveCodec.Capture(input.Progression, input.State, 0,
                    storyMode: input.Loaded.StoryMode), input.Clock, resolver, () => input.Clock);
                var plan = input.Skip.Plan.Capture();
                plan.current_slot = (byte)row[meeting ? "slot" : "skip_slot"];
                plan.weekday = (byte)row[meeting ? "weekday" : "skip_weekday"];
                RestorePlan.Invoke(input.Skip.Plan, new object[] { plan });
                input.Progression = input.Skip.Progression; input.State = input.Skip.State;
            }
            if (meeting)
            {
                var raw = Bytes((string)row["before_records"]);
                var appointment = new LovePlusLoverAppointmentSnapshot
                {
                    records = Enumerable.Range(0, 4).Select(slot => Record(raw, slot * 16)).ToArray(),
                    draft = Record(Bytes((string)row["before_draft"]), 0), draft_kind = 0,
                    draft_committed = (int)row["prior_status"] >= 1 && (int)row["prior_status"] <= 3
                };
                var actual = (LovePlusLoverAppointmentState)RestoreAppointments.Invoke(null, new object[] { appointment, true });
                typeof(LovePlusSkipSession).GetProperty("Appointments").SetValue(input.Skip, actual);
            }
            input.State.WriteNativeValue(0x4c4d0408, meeting ? (1u << 10) | (1u << 2) | (1u << 21) : 1u << 10);
            input.State.WriteNativeValue(0x4c4d0409, 0);
            input.State.WriteNativeValue(LovePlusLoverStatisticsState.AvailabilityKey + 1193, meeting ? 90u : 0u);
            input.State.WriteNativeValue(LovePlusLoverStatisticsState.AvailabilityKey + 1192, 1);
            var seeded = input.State.CaptureSnapshot();
            seeded.random_state_words = new[] { 123456789u, 362436069u, 521288629u, (uint)row["seed"] };
            input.State.RestoreSnapshot(seeded);
            input.Incoming = input.Progression.FriendMode.Communications.TryReceiveNative((int)row["girl"],
                (int)row["parent"], input.Progression.Calendar.Day, input.Progression.Calendar.DayPart);
            Need(input.Incoming.NativeSequence == (meeting ? 123u : 77u), "Installed incoming sequence differs.");
            new LovePlusLoverMailDateEffects(input.State).ObserveDateReplyEnabled(input.Incoming,
                meeting || (bool)row["reply_enabled"]);
            input.Document = LovePlusSaveCodec.Capture(input.Progression, input.State, 0,
                storyMode: input.Skip?.Story ?? input.Loaded.StoryMode);
            input.Fingerprint = Fingerprint(input.Progression, input.State);
            input.Friends = Friends(input.Progression);
            input.RtmAppointments = JsonConvert.SerializeObject(input.Progression.LoverMode.Appointments.CaptureSnapshot());
            input.SkipAppointments = input.Skip == null ? null : JsonConvert.SerializeObject(input.Skip.Appointments.CaptureSnapshot());
            return input;
        }

        private static void VerifyCommon(Input input, LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusFriendMail outgoing, bool success, JToken row, string callbackField, bool meeting)
        {
            Need(!ReferenceEquals(progression, input.Progression) && !ReferenceEquals(state, input.State), "Reply borrowed live transaction roots.");
            Need(state.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()), "Reply RNG differs: " + row);
            Need(progression.LoverMode.Feeling == (int)row["after_feeling"], "Reply Feeling differs: " + row);
            var callbacks = progression.FriendMode.MailCallbacks;
            Need(new[] { callbacks.Value10, callbacks.Previous10.Value, callbacks.Value1C, callbacks.Previous1C.Value }
                .SequenceEqual(row[callbackField].Values<int>()), "Reply callbacks differ: " + row);
            Need(progression.PlayerActive.Current == (meeting ? 0 : (int)row["after_active"]), "Reply AP differs: " + row);
            Need(state.ReadNativeValue(0x4c4d0408) == (uint)row["private"], "Reply notification flags differ: " + row);
            Need(state.ReadNativeValue(LovePlusLoverStatisticsState.AvailabilityKey + 1193) == (uint)row["day_b8"],
                "Reply changed the independent RTM Date+b8 owner: " + row);
            Need(new LovePlusLoverMailFeelingClock(state).TryRead(out var sentClock) &&
                LovePlusLoverTelephoneManagerSession.NativeClock(sentClock) == (ulong)row["mailclock"], "Reply mail clock differs: " + row);
            Need(Friends(progression) == input.Friends, "Lover reply changed a Friend relationship: " + row);
            Need(JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot()) == input.RtmAppointments,
                "Ordinary/Skip reply changed the RTM appointment owner: " + row);
            var box = progression.FriendMode.Communications;
            var sent = box.Mail.Where(mail => mail.Direction == LovePlusFriendMailDirection.Outgoing).ToArray();
            Need(sent.Length == (success ? 1 : 0), "Reply outgoing storage count differs: " + row);
            if (success)
            {
                Need(outgoing != null && sent[0].Id == outgoing.Id && outgoing.NativeMailId == (int)row["reply"] &&
                    outgoing.GirlSelector == (int)row["girl"] && outgoing.NativeSequence == 1 &&
                    outgoing.ParentSequence == input.Incoming.NativeSequence, "Reply outgoing identity/parent differs: " + row);
                var answered = box.Mail.Single(mail => mail.Id == input.Incoming.Id);
                Need(answered.IsReplied && new LovePlusLoverMailDateEffects(state).TryReadDateReplyEnabled(answered, out var enabled) && !enabled,
                    "Sent reply retained the incoming reply bit: " + row);
            }
            var queued = box.PendingMail.Capture();
            Need(queued.Length == row["queued"].Count(), "Reply queue count differs: " + row);
            for (var index = 0; index < queued.Length; index++)
            {
                var expected = row["queued"][index];
                Need(queued[index].native_mail_id == (int)expected["id"] && queued[index].girl_selector == (int)expected["girl"] &&
                    queued[index].remaining_ticks == (int)expected["delay"] && queued[index].parent_sequence == outgoing.NativeSequence,
                    "Reply queue ID/delay/parent differs: " + row);
            }
            Need(Fingerprint(input.Progression, input.State) == input.Fingerprint && !input.Incoming.IsReplied,
                "Reply transaction mutated its live baseline: " + row);
        }

        private static DateTime Clock(JToken value)
        { var fields = value.Values<int>().ToArray(); return new DateTime(fields[0], fields[1], fields[2], fields[3], fields[4], 0); }
        private static byte[] Bytes(string value) => Enumerable.Range(0, value.Length / 2)
            .Select(index => Convert.ToByte(value.Substring(index * 2, 2), 16)).ToArray();
        private static LovePlusLoverAppointmentRecordSnapshot Record(byte[] raw, int offset) =>
            new LovePlusLoverAppointmentRecordSnapshot
            {
                date = new DateTime(2000, 1, 1).AddMilliseconds(BitConverter.ToInt64(raw, offset)).ToString("O"),
                spot = BitConverter.ToInt16(raw, offset + 8), status = raw[offset + 10], flags = raw[offset + 11],
                native_empty_date_known = false
            };
        private static void VerifyRecord(LovePlusLoverAppointmentRecord record, byte[] raw, int offset, string label)
        {
            Need(record.TryReadNativeDate(out var date) && LovePlusLoverTelephoneManagerSession.NativeClock(date) == BitConverter.ToUInt64(raw, offset) &&
                record.Spot == BitConverter.ToInt16(raw, offset + 8) && record.Status == raw[offset + 10] && record.Flags == raw[offset + 11], label);
        }
        private static string Friends(LovePlusProgressionState progression) => JsonConvert.SerializeObject(
            Enumerable.Range(0, 3).Select(girl => progression.Relationship((uint)girl)).ToArray());
        private static string Fingerprint(LovePlusProgressionState progression, ScenarioGameState state)
        {
            var document = LovePlusSaveCodec.Capture(progression, state, 0);
            return JsonConvert.SerializeObject(new { document.progression, document.scenario_state });
        }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
