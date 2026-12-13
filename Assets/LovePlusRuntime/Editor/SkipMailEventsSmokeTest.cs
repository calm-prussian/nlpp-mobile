using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>27e744 producer differential. Receipt and selected-ID delegates
    /// have exactly the documented Python hook postconditions. This test does
    /// not claim qualification, mailbox allocation, generated text or Feeling.</summary>
    public static class SkipMailEventsSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo RestorePlan = typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom", Hidden);
        private static readonly MethodInfo RestoreAppointments = typeof(LovePlusLoverAppointmentState).GetMethod("Restore",
            BindingFlags.Static | BindingFlags.NonPublic, null,
            new[] { typeof(LovePlusLoverAppointmentSnapshot), typeof(bool) }, null);
        private static readonly MethodInfo SubmitRequest = typeof(LovePlusLoverDateMailRequests).GetMethod("SubmitHostRequest", Hidden);
        private static readonly ConstructorInfo MailConstructor = typeof(LovePlusFriendMail).GetConstructors(Hidden).Single();

        private sealed class Receipt
        {
            public int Id, Girl;
            public bool Check, Success;
            public LovePlusFriendMail Mail;
        }

        public static void RunFromCommandLine() => RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));

        public static void RunAll(string root)
        {
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skip_mail_events_native.json")));
            Need((string)fixture["schema"] == "loveplus-skip-mail-events-native-v1" &&
                (string)fixture["code_sha256"] == CodeHash && (string)fixture["entry"] == "0x27e744",
                "Skip event fixture belongs to a different ARM entry or binary.");
            Need(((string)fixture["hooks"]["0x280190"]).StartsWith("Controlled receipt result", StringComparison.Ordinal),
                "Skip event fixture changed its receipt boundary.");
            var baselineTime = new DateTime(2012, 4, 9, 18, 0, 0);
            var baselines = Enumerable.Range(0, 3).Select(girl =>
            {
                var skip = SkipMailReplySmokeTest.CreateSkipBaseline(girl, 3, 128, baselineTime);
                return JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(skip.Progression, skip.State, 0, storyMode: skip.Story));
            }).ToArray();
            var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            var count = 0;
            foreach (var row in fixture["rows"])
            {
                var input = row["input"];
                var output = row["output"];
                var label = "Skip event case " + count + " " + (string)row["group"] + " input=" + input.ToString(Formatting.None);
                var girl = Int(input, "girl", 0);
                var now = new DateTime(2012, 4, Int(input, "day", 9), Int(input, "hour", 18), 0, 0);
                var document = JsonConvert.DeserializeObject<LovePlusSaveDocument>(baselines[girl]);
                document.progression.lover_mode.shared.character_type = Int(input, "character", 3);
                document.progression.lover_mode.feeling = Int(input, "feeling", 128);
                document.progression.lover_mode.friendship = Int(input, "friendship", 0);
                var skip = new LovePlusSkipSession(document, now, resolver, () => now);
                Prepare(skip, input);
                var state = skip.State;
                var flags = new LovePlusLoverMailNotificationState(state);
                var bank = new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                {
                    category = (byte)Int(input, "mail_category", 0),
                    requests = System.Array.Empty<LovePlusLoverDateMailRequests.Request>()
                });
                var receipts = new List<Receipt>();
                var selections = new JArray();
                var requests = new JArray();
                var calendar = new JArray();
                LovePlusSkipMailEventSources source = null;
                source = new LovePlusSkipMailEventSources(skip,
                    (id, recipient, check) =>
                    {
                        var success = id != 0 && Bool(input, "receipt_success", true);
                        if (input["accept_ids"] != null) success = input["accept_ids"].Values<int>().Contains(id);
                        if (input["reject_ids"]?.Values<int>().Contains(id) == true) success = false;
                        var mail = success ? EmptyReceipt(id, recipient) : null;
                        receipts.Add(new Receipt { Id = id, Girl = recipient, Check = check, Success = success, Mail = mail });
                        if (success)
                        {
                            flags.ObserveReceived(id, recipient, true);
                            if (id == 0x707) source.RecordContactReceipt(recipient, skip.Plan.Weekday);
                        }
                        return mail;
                    },
                    (recipient, kind) =>
                    {
                        var selected = Int(input, "selected_id", 1800);
                        selections.Add(new JArray(recipient, kind, selected));
                        return selected;
                    },
                    (kind, recipient) =>
                    {
                        requests.Add(new JArray(kind, recipient));
                        SubmitRequest.Invoke(bank, new object[] { (byte)kind, (byte)recipient });
                    });
                SetMailBytes(source, input);
                foreach (var received in Array(input, "received"))
                    flags.ObserveReceived((int)received[0], (int)received[1], true);
                source.Poll(now, (byte)Int(input, "changes", 8), new LovePlusSkipMailEventSources.AuxiliaryOwners
                {
                    calendar = (date, predicate) =>
                    {
                        Need(date == skip.Appointments.Draft.Date && predicate == 129, label + ": Calendar owner/argument differs.");
                        calendar.Add(predicate);
                        return Bool(input, "calendar_129", true);
                    }
                });

                Need(receipts.Count == output["receipts"].Count(), label + ": receipt call count differs.");
                for (var index = 0; index < receipts.Count; index++)
                {
                    var actual = receipts[index]; var expected = output["receipts"][index];
                    Need(actual.Id == (int)expected["id"] && actual.Girl == (int)expected["girl"] &&
                        actual.Check == (bool)expected["check"] && actual.Success == (bool)expected["success"],
                        label + ": receipt call " + index + " differs; actual=" + actual.Id + "/" + actual.Girl +
                        "/" + actual.Check + "/" + actual.Success + " expected=" + expected);
                    //The original group exists in the request even on rejection;
                    //the three-argument portable callback exposes it on the
                    //returned stored record only. No rejected record is made.
                    if (actual.Success)
                        Need((actual.Mail.NativeDownloadedGroup ?? 0) == (byte)expected["extra"],
                            label + ": stored downloaded-event group differs.");
                }
                Equal(output["selections"], selections, label + ": selection callbacks differ.");
                Equal(output["submitted_requests"], requests, label + ": request callbacks differ.");
                Equal(output["requests"], new JArray(bank.CaptureSnapshot().requests.Select(r => new JArray(r.kind, r.girl))),
                    label + ": original request-bank result differs.");
                Equal(output["calendar_calls"], calendar, label + ": Calendar calls differ.");
                foreach (var pair in (JObject)output["mail_bytes"])
                {
                    var nativeOffset = int.Parse(pair.Key, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    byte actual;
                    if (nativeOffset == 0x4122) actual = bank.Category;
                    else NeedRead(source, nativeOffset, out actual, label);
                    Need(actual == (byte)pair.Value, label + ": Mail+" + pair.Key + " differs: " + actual + " != " + pair.Value);
                }
                var privateFlags = new JArray(Enumerable.Range(0, 63).Where(bit =>
                    (state.ReadNativeValue(0x4c4d0408u + (uint)(bit / 32)) & (1u << (bit % 32))) != 0));
                Equal(output["private_flags"], privateFlags, label + ": private flags differ.");
                var enabled = new JArray();
                var map = LovePlusMailRingtoneState.Catalog.globalBits;
                for (var id = 1; id <= 1832; id++)
                    for (var recipient = 0; recipient < (map[id] < 0 ? 3 : 1); recipient++)
                    {
                        Need(flags.TryReadReceived(id, recipient, out var present), label + ": unknown received bit " + id);
                        if (present) enabled.Add(new JArray(id, recipient));
                    }
                Equal(output["received"], enabled, label + ": received-ID banks differ.");
                Equal(output["fashion_flags"], new JArray(Enumerable.Range(0, 20).Where(index =>
                    skip.Progression.LoverMode.FashionRelationship.flags_84[index] != 0)), label + ": fashion flags differ.");
                Need(skip.Progression.LoverMode.Appearance.flags_20c == (uint)output["appearance_flags"],
                    label + ": Appearance flags differ.");
                Equal(output["bit_flags"], new JArray(state.SnapshotBitFlags().OrderBy(p => p.Key)
                    .Select(p => new JArray(p.Key, p.Value))), label + ": bit owner differs.");
                Equal(output["byte_flags"], new JArray(state.SnapshotU8Flags().OrderBy(p => p.Key)
                    .Select(p => new JArray(p.Key, p.Value))), label + ": byte owner differs.");
                Need(state.CaptureRandomState().SequenceEqual(output["rng"].Values<uint>()), label + ": final RNG words differ.");
                VerifyDrawReference(input, output, label);
                count++;
            }
            Need(count == 1953, "Skip event fixture lost cases: " + count);
            Debug.Log("LOVEPLUS_SKIP_MAIL_EVENTS_OK cases=" + count +
                " original27e744/changes0,8,12/multiple-girls/appearance/private-flags/weekday/clocks/date-statistics/downloaded544/requests/receipt-boundary/RNG");
        }

        private static void Prepare(LovePlusSkipSession skip, JToken input)
        {
            var state = skip.State;
            var snapshot = state.CaptureSnapshot();
            //Explicit flag-bank fixture inputs replace the fresh game's story
            //flags. Persistent native owners continue to come from genuine Home.
            snapshot.bit_flags = Array(input, "bit_flags").Select(flag => new ScenarioStateValue
                { id = (uint)flag, value = 1 }).ToArray();
            snapshot.u8_flags = Array(input, "byte_flags").Select(pair => new ScenarioStateValue
                { id = (uint)pair[0], value = (uint)pair[1] }).ToArray();
            snapshot.random_state_words = new[] { 123456789u, 362436069u, 521288629u, (uint)Int(input, "seed", 88675123) };
            state.RestoreSnapshot(snapshot);
            var flags = new LovePlusLoverMailNotificationState(state);
            for (var bit = 6; bit < 63; bit++) flags.ObservePrivateFlag(bit, false);
            foreach (var bit in Array(input, "private_flags")) flags.ObservePrivateFlag((int)bit, true);
            var plan = skip.Plan.Capture(); plan.current_slot = (byte)Int(input, "slot", 3);
            plan.weekday = (byte)Int(input, "weekday", 1); RestorePlan.Invoke(skip.Plan, new object[] { plan });
            var date = new DateTime(2012, 4, Int(input, "appointment_day", 10), Int(input, "appointment_hour", 12), 0, 0);
            var appointments = skip.Appointments.CaptureSnapshot();
            appointments.draft = new LovePlusLoverAppointmentRecordSnapshot
                { date = date.ToString("O", CultureInfo.InvariantCulture), spot = Int(input, "appointment_spot", 1),
                  status = (byte)Int(input, "appointment_status", 0), native_empty_date_known = false };
            typeof(LovePlusSkipSession).GetProperty("Appointments").SetValue(skip,
                RestoreAppointments.Invoke(null, new object[] { appointments, true }));
            typeof(LovePlusLoverDayState).GetProperty("ElapsedDays").SetValue(skip.Story.LoverCurrentDay,
                (uint)Int(input, "clock_elapsed24", 0));
            typeof(LovePlusFriendMailCallbackState).GetProperty("PersonalityKind").SetValue(skip.Progression.FriendMode.MailCallbacks,
                (int?)Int(input, "player_type", 3));
            state.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey,
                state.ReadNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey) | 1);
            state.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1, (uint)Int(input, "clock_total10", 0));
            state.WriteNativeValue(LovePlusLoverStatisticsState.ClockCounterB8AvailableKey, 1);
            state.WriteNativeValue(LovePlusLoverStatisticsState.ClockCounterB8Key, (uint)Int(input, "clock_b8", 0));
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateStartCounterKey,
                unchecked((ushort)Int(input, "date_total10", 0)));
            var sent = new DateTime(2012, Bool(input, "sent_old", false) ? 3 : 4,
                Int(input, Bool(input, "sent_old", false) ? "day" : "sent_day", 9), 18, 0, 0);
            new LovePlusLoverMailFeelingClock(state).ObserveOriginalClock(sent);
            var downloaded = new byte[LovePlusDownloadedSpotEventState.SourceSize];
            var values = Array(input, "downloaded").Values<byte>().ToArray();
            System.Array.Copy(values, 0, downloaded, 0x21c, values.Length);
            new LovePlusDownloadedSpotEventState(state).ImportOriginalSource(downloaded);
            var appearance = skip.Progression.LoverMode.Appearance;
            var a = input["appearance"] ?? new JObject();
            appearance.flags_20c = (uint)Int(a, "flags", 0);
            appearance.cooldown_26d = (sbyte)Int(a, "cooldown26d", 0);
            appearance.cooldown_2b8 = (sbyte)Int(a, "cooldown2b8", 0);
            appearance.hair_210 = (sbyte)Int(a, "hair210", -1);
            appearance.hair_212 = (sbyte)Int(a, "hair212", 0);
            var oldClothing = Ints(a, "old_clothing", new[] { 0, 0, 0 });
            var newClothing = Ints(a, "new_clothing", new[] { 0, 0, 0 });
            appearance.clothing_25d = (byte)oldClothing[0]; appearance.clothing_25e = (byte)oldClothing[1];
            appearance.clothing_25f = (byte)oldClothing[2]; appearance.clothing_260 = (byte)newClothing[0];
            appearance.clothing_261 = (byte)newClothing[1]; appearance.clothing_262 = (byte)newClothing[2];
            var fashion = skip.Progression.LoverMode.FashionRelationship.flags_84;
            System.Array.Clear(fashion, 0, fashion.Length);
            foreach (var bit in Array(input, "fashion_flags")) fashion[(int)bit] = 1;
        }

        private static void SetMailBytes(LovePlusSkipMailEventSources source, JToken input)
        {
            source.ObserveMailByte(0x4123, (byte)Int(input, "mail_cooldown", 255));
            source.ObserveMailByte(0x4124, (byte)Int(input, "mail_visit_count", 0));
            source.ObserveMailByte(0x417c, (byte)Int(input, "mail_retry", 0));
            source.ObserveMailByte(0x425b, (byte)Int(input, "mail_week_mask", 0));
            var days = Ints(input, "contact_weekdays", new[] { 7, 7, 7 });
            for (var index = 0; index < 3; index++) source.ObserveMailByte(0x4258 + index, (byte)days[index]);
            var remembered = Ints(input, "remembered_downloaded", new int[18]);
            for (var index = 0; index < 18; index++) source.ObserveMailByte(0x425c + index, (byte)remembered[index]);
        }

        private static LovePlusFriendMail EmptyReceipt(int id, int girl)
        {
            var arguments = MailConstructor.GetParameters().Select(parameter =>
                parameter.HasDefaultValue ? parameter.DefaultValue : null).ToArray();
            arguments[0] = "event-fixture-" + id + "-" + girl;
            arguments[1] = girl; arguments[2] = LovePlusFriendMailDirection.Incoming;
            arguments[3] = id; arguments[4] = 0; arguments[5] = 0u;
            arguments[6] = 0; arguments[7] = 0; arguments[8] = false; arguments[9] = false;
            return (LovePlusFriendMail)MailConstructor.Invoke(arguments);
        }

        private static void VerifyDrawReference(JToken input, JToken output, string label)
        {
            var state = new ScenarioGameState(); var snapshot = state.CaptureSnapshot();
            snapshot.random_state_words = new[] { 123456789u, 362436069u, 521288629u, (uint)Int(input, "seed", 88675123) };
            state.RestoreSnapshot(snapshot);
            foreach (var draw in output["draws"])
                Need(state.NextRandom((uint)draw[0]) == (uint)draw[1], label + ": original draw reference differs.");
            Need(state.CaptureRandomState().SequenceEqual(output["rng"].Values<uint>()), label + ": original draw count differs.");
        }

        private static JArray Array(JToken token, string key) => token[key] as JArray ?? new JArray();
        private static int[] Ints(JToken token, string key, int[] fallback) => token[key]?.Values<int>().ToArray() ?? fallback;
        private static int Int(JToken token, string key, int fallback) => token[key] == null ? fallback : (int)token[key];
        private static bool Bool(JToken token, string key, bool fallback) => token[key] == null ? fallback : (bool)token[key];
        private static void NeedRead(LovePlusSkipMailEventSources source, int offset, out byte value, string label)
        { Need(source.TryReadMailByte(offset, out value), label + ": unknown Mail+" + offset.ToString("x")); }
        private static void Equal(JToken expected, JToken actual, string label)
        { Need(JToken.DeepEquals(expected, actual), label + " actual=" + actual.ToString(Formatting.None) + " expected=" + expected.ToString(Formatting.None)); }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
