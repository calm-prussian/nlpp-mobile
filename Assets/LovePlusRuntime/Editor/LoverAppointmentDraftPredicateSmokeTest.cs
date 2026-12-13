using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original298/297 component inputs and read boundaries, plus the
    /// real portable appointment writer/clone/JSON chain. No player files, clock,
    /// qualification flags, native results or original predicate outputs are set.</summary>
    public static class LoverAppointmentDraftPredicateSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private const uint TripKindFlag = 0x04000885;
        private static readonly DateTime NativeEpoch = new DateTime(2000, 1, 1);

        private sealed class Fixture
        {
            public string schema, code_sha256;
            public Constructor constructor;
            public Row[] cases;
        }
        private sealed class Constructor { public long draftMilliseconds; }
        private sealed class Row
        {
            public string name, current, draft, accepted, error;
            public short selector, operand;
            public int status, mode, weekday;
            public bool present, resetDraft, byteOwner;
            public long rawDraftMilliseconds;
            public uint argument, auxiliary, kind;
            public string[] unknown, reads;
            public long? quotient;
            public int? result;
        }

        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var golden = Path.Combine(root, "tools/data/appointment_draft_predicate_native.json");
            var fixture = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(golden));
            Need(fixture?.schema == "loveplus-appointment-draft-predicate-native-v1" &&
                fixture.code_sha256 == CodeHash && fixture.cases != null && fixture.cases.Length > 0 &&
                fixture.constructor != null, "Invalid appointment predicate golden.");
            var code = Path.Combine(root, "extracted/partition0/exefs/code.bin");
            using (var stream = File.OpenRead(code))
            using (var sha = SHA256.Create())
                Need(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() ==
                    fixture.code_sha256, "Original code.bin identity differs from the golden.");

            var observed = new List<object>();
            var missing = 0;
            for (var index = 0; index < fixture.cases.Length; index++)
            {
                var row = fixture.cases[index];
                Need(row != null && (row.selector == 297 || row.selector == 298) && row.reads != null &&
                    row.unknown != null && !string.IsNullOrEmpty(row.name), "Malformed native row " + index);
                var state = new ScenarioGameState();
                //Known-null original Byte owner makes its actual getter return0.
                //This is an explicit component binding, not a legacy-unknown bank.
                state.WriteU8Flag(TripKindFlag, row.byteOwner ? row.kind : 0u);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var input = new CaseInput(row);
                var context = new LovePlusLoverDreamConditionContext(state, input);
                var available = context.TryEvaluate(row.selector, row.argument, row.auxiliary, row.operand,
                    out var actual, out var diagnostic);
                var label = "case" + index + ":" + row.name + "/" + row.selector;
                if (row.error == null)
                {
                    Need(row.result.HasValue && available && diagnostic == null && actual == (row.result.Value != 0),
                        label + " native result differs; expected=" + row.result + " actual=" + actual + " " + diagnostic);
                }
                else
                {
                    missing++;
                    Need(!row.result.HasValue && row.error.StartsWith("required_missing_input:", StringComparison.Ordinal),
                        label + " did not preserve an actual missing-input stop.");
                    var required = row.error.Substring("required_missing_input:".Length);
                    Need(!available && diagnostic != null && diagnostic.Contains(MissingField(required, row.selector).ToString()),
                        label + " did not fail at the original required field: " + diagnostic);
                }
                Need(input.NativeReads.SetEquals(row.reads), label + " native read set differs: " +
                    string.Join(",", input.NativeReads.OrderBy(value => value)) + " expected=" + string.Join(",", row.reads));
                Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), label + " mutated condition state/RNG.");
                observed.Add(new
                {
                    index, row.name, row.selector, available, actual, diagnostic,
                    originalResult = row.result, originalError = row.error, originalQuotient = row.quotient,
                    fields = input.Fields.Select(field => field.ToString()).OrderBy(value => value).ToArray(),
                    nativeReads = input.NativeReads.OrderBy(value => value).ToArray()
                });
            }

            var lifecycle = CheckActualOwnerLifecycle(fixture);
            var output = Path.Combine(root, "build/lover-selector298-20261102/csharp-result.json");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output, JsonConvert.SerializeObject(new
            {
                schema = "loveplus-appointment-draft-predicate-csharp-v1", passed = true,
                originalCodeSha256 = fixture.code_sha256, nativeCases = fixture.cases.Length,
                nativeMissingInputCases = missing, lifecycleChecks = lifecycle.Count,
                lifecycle, cases = observed,
                scope = "All frozen native rows, exact field-read sets and real temporary appointment writer/JSON chain; no player save, device, natural trip qualification or UI claim."
            }, Formatting.Indented));
            Debug.Log("LOVEPLUS_APPOINTMENT_DRAFT_PREDICATE_OK nativeCases=" + fixture.cases.Length +
                " missing=" + missing + " lifecycle=" + lifecycle.Count +
                " exact-read-sets/reset-sentinel/uint-argument/signed-division/TripKind/legacy-unknown; " + output);
        }

        public static void RunRelatedFromCommandLine()
        {
            RunFromCommandLine();
            HomeSdRulesSmokeTest.RunFromCommandLine();
            LoverAppointmentDreamSmokeTest.RunFromCommandLine();
            Debug.Log(LoverArchiveSummaryOwnerSmokeTest.RunChecks(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))));
            LoverCancellationSmokeTest.RunFromCommandLine();
            LoverClockSynchronizationTransactionSmokeTest.RunFromCommandLine();
            LoverDateScriptSmokeTest.RunFromCommandLine();
            LoverDateResultsSmokeTest.RunFromCommandLine();
            LoverFeelingOwnersSmokeTest.RunFromCommandLine();
            LoverHomeAvailabilitySmokeTest.RunFromCommandLine();
            LoverHomeFashionClockSmokeTest.RunFromCommandLine();
            LoverIncomingAppointmentSmokeTest.RunFromCommandLine();
            LoverIncomingBiorhythmSmokeTest.RunFromCommandLine();
            LoverIncomingInvitationCandidateSmokeTest.RunFromCommandLine();
            LoverIncomingMeetingCandidateSmokeTest.RunFromCommandLine();
            LoverIncomingTelephoneSmokeTest.RunFromCommandLine();
            LoverCallingDateSmokeTest.RunFromCommandLine();
            LoverCallingDatePublicationSmokeTest.RunFromCommandLine();
            LoverBirthdayAnniversaryEntrySmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_APPOINTMENT_DRAFT_RELATED_OK suites=19");
        }

        private static List<string> CheckActualOwnerLifecycle(Fixture fixture)
        {
            var checkedCases = new List<string>();
            var resetDate = FromNativeMilliseconds(fixture.constructor.draftMilliseconds);
            var resetOracle = fixture.cases.Single(row => row.selector == 298 && row.resetDraft &&
                row.status == 1 && row.present && row.argument == 0 && row.auxiliary == 0 && row.operand == 5);
            Need(resetOracle.result.HasValue && resetOracle.error == null, "Missing original reset-Draft predicate oracle.");
            var resetExpected = resetOracle.result.Value != 0;
            Need(resetDate == new DateTime(1900, 1, 1), "Actual native reset no longer denotes1900.");
            var owner = new LovePlusLoverAppointmentState();
            CheckEmptyDraft(owner, resetDate, checkedCases, "constructor");
            CheckEmptyAcceptedRecords(owner, resetDate, checkedCases, "constructor");
            Need(!ReferenceEquals(owner.Draft, owner.Draft), "Draft getter did not clone the record.");
            var clone = RoundTrip(owner);
            CheckEmptyDraft(clone, resetDate, checkedCases, "new-json-roundtrip");
            CheckEmptyAcceptedRecords(clone, resetDate, checkedCases, "new-json-roundtrip");

            owner.BeginDraft(3);
            CheckEmptyDraft(owner, resetDate, checkedCases, "begin-kind3");
            var unselected = Serialize(owner);
            clone = RoundTrip(owner);
            clone.CommitDraft(false);
            Need(clone.Record(3).Status == 1 && clone.Record(3).Date == resetDate &&
                RoundTrip(clone).Record(3).Date == resetDate && unselected == Serialize(owner),
                "Actual119 must copy the known reset timestamp without changing another owner.");
            checkedCases.Add("native119 copies known reset1900; ordinary initial Calendar has no cancel UI");
            var unknownSnapshot = owner.CaptureSnapshot();
            unknownSnapshot.draft.native_empty_date_known = null;
            var unknownDraft = LovePlusLoverAppointmentState.Restore(unknownSnapshot);
            var unknownBefore = Serialize(unknownDraft);
            Expect<NotSupportedException>(() => unknownDraft.CommitDraft(false), "Missing draft date was manufactured.");
            Need(unknownBefore == Serialize(unknownDraft), "Unknown-date commit changed the owner.");

            var accepted = new DateTime(2027, 11, 9, 18, 26, 43).AddTicks(1200000);
            owner.SelectDate(accepted);
            owner.SelectSpot(201);
            Need(owner.Draft.Date == accepted && owner.Draft.TryReadNativeDate(out var selected) && selected == accepted &&
                owner.CaptureSnapshot().draft.native_empty_date_known == false,
                "Selecting a real date lost its time or retained the reset marker.");
            owner.CommitDraft(false);
            Need(owner.Record(3).IsActive && owner.Record(3).Status == 1 && owner.Record(3).Date == accepted &&
                owner.Record(3).TryReadNativeDate(out var committed) && committed == accepted,
                "Actual fourth-slot commit did not preserve the selected date.");
            checkedCases.Add("Begin/SelectDate/SelectSpot/Commit creates real active fourth record");
            clone = RoundTrip(owner);
            Need(clone.Record(3).Date == accepted && clone.Draft.Date == accepted &&
                clone.Draft.TryReadNativeDate(out var roundTripDate) && roundTripDate == accepted &&
                clone.CaptureSnapshot().draft.native_empty_date_known == false,
                "Actual selected/committed time changed in JSON.");
            checkedCases.Add("real date and cleared marker survive JSON");

            var original = Serialize(owner);
            clone.BeginDraft(6);
            Need(clone.DraftKind == 3 && clone.Draft.Date == accepted &&
                clone.Draft.TryReadNativeDate(out var copied) && copied == accepted,
                "Real kind6 did not clone the existing fourth record into Draft.");
            clone.SelectDate(accepted.AddDays(1));
            Need(clone.Record(3).Date == accepted && owner.Record(3).Date == accepted && Serialize(owner) == original,
                "Selecting a cloned draft changed accepted/current records.");
            clone.CommitDraft(true);
            Need(clone.Record(3).Status == 2 && clone.Record(3).Date == accepted.AddDays(1) &&
                owner.Record(3).Date == accepted && Serialize(owner) == original,
                "Draft/accepted clone isolation failed at commit.");
            checkedCases.Add("kind6 clone/select/commit isolates the original owner");

            owner.ResetDraft();
            CheckEmptyDraft(owner, resetDate, checkedCases, "real-reset-after-commit");
            Need(owner.Record(3).IsActive && owner.Record(3).Date == accepted,
                "ResetDraft cancelled or changed the accepted fourth record.");
            checkedCases.Add("Reset keeps accepted fourth while replacing only Draft");
            CheckActualPredicate(owner, true, resetExpected, checkedCases, "new reset Draft independent from future accepted date");

            //The accepted record is created only by Begin/Select/Commit above.
            //Delete/null just its saved status, retaining its real selected date.
            //Missing is an old observation gap, not native status0/inactive.
            foreach (var explicitNull in new[] { false, true })
            {
                var label = explicitNull ? "explicit-null-fourth-status" : "missing-fourth-status";
                var partialJson = ReadJson(Serialize(owner));
                var fourth = (JObject)partialJson["records"][3];
                if (explicitNull) fourth["status"] = JValue.CreateNull();
                else fourth.Remove("status");
                var partial = RestoreJson(partialJson);
                var partialRecord = partial.Record(3);
                Need(partialRecord.Date == accepted && partialRecord.TryReadNativeDate(out var knownAccepted) &&
                    knownAccepted == accepted && !partialRecord.TryReadNativeStatus(out _) &&
                    partial.CaptureSnapshot().records[3].status == null,
                    label + ": restore/record clone turned unknown status into0 or lost the real date.");
                Expect<NotSupportedException>(() => { _ = partialRecord.Status; },
                    label + ": public Status hid an unknown native observation.");
                CheckActualStatusUnknown(partial, checkedCases, label + " stops298 at fourth status");
                partial = RoundTrip(partial);
                Need(partial.Record(3).Date == accepted && !partial.Record(3).TryReadNativeStatus(out _) &&
                    partial.CaptureSnapshot().records[3].status == null &&
                    ReadJson(Serialize(partial))["records"][3]["status"]?.Type == JTokenType.Null,
                    label + ": capture/clone/JSON promoted unknown accepted status.");
                checkedCases.Add(label + ": real date survives; status remains nullable through clone/JSON");
                partial.ResetDraft();
                CheckEmptyDraft(partial, resetDate, checkedCases, label + " actual Draft reset");
                Need(partial.Record(3).Date == accepted && !partial.Record(3).TryReadNativeStatus(out _) &&
                    partial.CaptureSnapshot().records[3].status == null,
                    label + ": ResetDraft fabricated accepted fourth status.");
                CheckActualStatusUnknown(partial, checkedCases, label + " remains unknown after ResetDraft");
                partial.Clear(3);
                var cleared = partial.Record(3);
                Need(cleared.TryReadNativeStatus(out var clearedStatus) && clearedStatus == 0 &&
                    !cleared.Date.HasValue && cleared.TryReadNativeDate(out var clearedDate) && clearedDate == resetDate &&
                    partial.CaptureSnapshot().records[3].native_empty_date_known == true,
                    label + ": actual Clear failed to establish native status0/reset date.");
                var clearInput = new TrackingInput(RealInput(partial));
                Need(new LovePlusLoverDreamConditionContext(new ScenarioGameState(), clearInput)
                    .TryEvaluate(298, 7, uint.MaxValue, 0, out var clearResult, out var clearError) &&
                    !clearResult && clearError == null && clearInput.Fields.SetEquals(new[]
                    { LovePlusLoverDreamField.AppointmentOwnerPresent, LovePlusLoverDreamField.AppointmentSlot3Status }),
                    label + ": real Clear did not produce inactive298 short-circuit.");
                var clearRoundTrip = RoundTrip(partial);
                Need(clearRoundTrip.Record(3).TryReadNativeStatus(out var readBackStatus) && readBackStatus == 0 &&
                    clearRoundTrip.Record(3).TryReadNativeDate(out var readBackDate) && readBackDate == resetDate &&
                    !clearRoundTrip.Record(3).Date.HasValue,
                    label + ": actual Clear known fields did not survive JSON.");
                checkedCases.Add(label + ": only real Clear establishes0/reset1900 and inactive298");
            }

            var legacyJson = ReadJson(Serialize(owner));
            ((JObject)legacyJson["draft"]).Remove("native_empty_date_known");
            foreach (var record in legacyJson["records"].Children<JObject>()) record.Remove("native_empty_date_known");
            var legacy = RestoreJson(legacyJson);
            Need(legacy.Record(3).IsActive && legacy.Record(3).Date == accepted && !legacy.Draft.Date.HasValue &&
                !legacy.Draft.TryReadNativeDate(out _) && legacy.CaptureSnapshot().draft.native_empty_date_known == null,
                "Legacy active fourth record fabricated a missing Draft reset timestamp.");
            CheckActualPredicate(legacy, false, resetExpected, checkedCases, "legacy active fourth cannot read unknown Draft");
            var legacyRoundTrip = RoundTrip(legacy);
            Need(!legacyRoundTrip.Draft.TryReadNativeDate(out _) && legacyRoundTrip.Record(3).Date == accepted &&
                legacyRoundTrip.CaptureSnapshot().draft.native_empty_date_known == null,
                "Legacy unknown Draft was promoted during roundtrip.");
            checkedCases.Add("legacy missing marker remains unknown through clone/JSON");

            var explicitlyUnknown = (JObject)legacyJson.DeepClone();
            explicitlyUnknown["draft"]["native_empty_date_known"] = false;
            Need(!RestoreJson(explicitlyUnknown).Draft.TryReadNativeDate(out _), "False marker invented an empty date.");
            checkedCases.Add("explicit false marker with null UI date remains unknown");
            var inactive = RoundTrip(legacy);
            inactive.Clear(3);
            var inactiveState = new ScenarioGameState();
            var inactiveInput = new TrackingInput(RealInput(inactive));
            var inactiveContext = new LovePlusLoverDreamConditionContext(inactiveState, inactiveInput);
            Need(inactiveContext.TryEvaluate(298, 7, uint.MaxValue, 0, out var inactiveResult, out var inactiveError) &&
                !inactiveResult && inactiveError == null &&
                inactiveInput.Fields.SetEquals(new[] { LovePlusLoverDreamField.AppointmentOwnerPresent,
                    LovePlusLoverDreamField.AppointmentSlot3Status }),
                "Inactive fourth record read unknown Draft or unrelated fields.");
            checkedCases.Add("inactive fourth short-circuits unknown Draft/current date");

            legacy.ResetDraft();
            CheckEmptyDraft(legacy, resetDate, checkedCases, "legacy-after-actual-reset");
            CheckActualPredicate(legacy, true, resetExpected, checkedCases, "real reset establishes previously unknown Draft");
            legacy.BeginDraft(3);
            var realDate = new DateTime(2000, 1, 1, 0, 0, 0);
            legacy.SelectDate(realDate);
            Need(legacy.Draft.TryReadNativeDate(out var epoch) && epoch == realDate &&
                legacy.CaptureSnapshot().draft.native_empty_date_known == false,
                "Actual native zero milliseconds confused2000 with reset1900.");
            checkedCases.Add("actual2000 date differs from reset sentinel");

            var conflicts = ReadJson(Serialize(legacy));
            conflicts["draft"]["native_empty_date_known"] = true;
            Expect<FormatException>(() => RestoreJson(conflicts), "Conflicting Draft date/marker was accepted.");
            conflicts = ReadJson(Serialize(owner));
            conflicts["records"][3]["native_empty_date_known"] = true;
            Expect<FormatException>(() => RestoreJson(conflicts), "Conflicting accepted date/marker was accepted.");
            checkedCases.Add("Draft and accepted real-date/empty-marker conflicts are rejected");
            Need(LovePlusLoverAppointmentState.Restore(null) == null, "Absent owner became a fresh native constructor.");

            var noOwner = new LovePlusLoverDreamProgressionInput(new LovePlusProgressionState(),
                new DateTime(2027, 11, 4, 23, 59, 0));
            var noOwnerContext = new LovePlusLoverDreamConditionContext(new ScenarioGameState(), noOwner);
            Need(!noOwner.TryRead(LovePlusLoverDreamField.AppointmentOwnerPresent, 0, out _) &&
                !noOwnerContext.TryEvaluate(298, 0, 0, 0, out _, out var unknownOwnerError) &&
                unknownOwnerError.Contains(LovePlusLoverDreamField.AppointmentOwnerPresent.ToString()),
                "Unknown appointment owner was silently treated as absent.");
            noOwner.AppointmentOwnerPresent = false;
            Need(noOwner.TryRead(LovePlusLoverDreamField.AppointmentOwnerPresent, 0, out var absent) && absent == 0 &&
                noOwnerContext.TryEvaluate(298, 0, 0, 0, out var absentResult, out _) && !absentResult,
                "Explicit known-null appointment owner was not a valid short-circuit.");
            checkedCases.Add("unknown appointment owner differs from explicit known absence");

            var overridden = RealInput(owner);
            overridden.AppointmentOwnerPresent = false;
            var overriddenTrace = new TrackingInput(overridden);
            Need(new LovePlusLoverDreamConditionContext(new ScenarioGameState(), overriddenTrace)
                .TryEvaluate(298, 7, 0, 0, out var overriddenResult, out _) && !overriddenResult &&
                overriddenTrace.Fields.SetEquals(new[] { LovePlusLoverDreamField.AppointmentOwnerPresent }) &&
                !overridden.TryRead(LovePlusLoverDreamField.AppointmentDraftDateTicks, 0, out _),
                "Explicit absence fell through to the unrelated progression owner.");
            checkedCases.Add("explicit absence cannot borrow an available fallback owner");

            //Use the actual native297 NULL rows to verify its boolean
            //inversions through the production adapter, with an active
            //fallback owner and an unknown TripKind deliberately present.
            var nullRows = fixture.cases.Where(row => row.selector == 297 && !row.present && row.error == null).ToArray();
            Need(nullRows.Length == 24, "Missing native297 NULL-owner rows.");
            foreach (var native in nullRows)
            {
                var trace = new TrackingInput(overridden);
                Need(new LovePlusLoverDreamConditionContext(new ScenarioGameState(), trace)
                    .TryEvaluate(297, native.argument, native.auxiliary, native.operand, out var value, out var error) &&
                    error == null && value == (native.result == 1) &&
                    trace.Fields.SetEquals(new[] { LovePlusLoverDreamField.HasStudyAppointment }),
                    "297 explicit absence borrowed the fallback/status/TripKind or lost original inversion.");
            }
            Need(!overridden.TryRead(LovePlusLoverDreamField.AppointmentSlot3Status, 0, out _) &&
                !overridden.TryRead(LovePlusLoverDreamField.AppointmentSlot3DateTicks, 0, out _),
                "Direct fourth-record readers ignored explicit owner absence.");
            checkedCases.Add("297 native NULL rows keep inversion and never borrow fallback status/TripKind");

            var progression = new LovePlusProgressionState();
            progression.LoverMode.CommitAppointments(owner);
            var actualFallback = new LovePlusLoverDreamProgressionInput(progression, new DateTime(2027, 11, 4));
            Need(actualFallback.TryRead(LovePlusLoverDreamField.AppointmentOwnerPresent, 0, out var present) && present == 1 &&
                actualFallback.TryRead(LovePlusLoverDreamField.AppointmentDraftDateTicks, 0, out var ticks) && ticks == resetDate.Ticks,
                "Actual progression appointment owner did not provide its known reset Draft.");
            checkedCases.Add("actual committed progression owner binds its own Draft");

            var byteState = new ScenarioGameState();
            byteState.WriteU8Flag(TripKindFlag, 3);
            var byteInput = new LovePlusLoverDreamProgressionInput(new LovePlusProgressionState(),
                new DateTime(2027, 11, 4), byteFlagsAvailable: true) { AppointmentOwner = owner };
            var byteContext = new LovePlusLoverDreamConditionContext(byteState, byteInput);
            Need(byteContext.Evaluate(297, 1, 3, 0) && !byteContext.Evaluate(297, 1, 1, 0),
                "297 did not read the real04000885 TripKind independently of Draft/reset.");
            var unknownByteInput = new LovePlusLoverDreamProgressionInput(new LovePlusProgressionState(),
                new DateTime(2027, 11, 4), byteFlagsAvailable: false) { AppointmentOwner = owner };
            Need(!new LovePlusLoverDreamConditionContext(byteState, unknownByteInput)
                .TryEvaluate(297, 1, 3, 0, out _, out var unknownByteError) &&
                unknownByteError.Contains(LovePlusLoverDreamField.U8FlagsAvailable.ToString()),
                "Unknown byte owner was confused with a known-null byte getter result0.");
            checkedCases.Add("297 uses TripKind and rejects an unknown byte owner");
            var precisionOracle = fixture.cases.Single(row => row.name == "whole_millisecond_boundary" &&
                row.draft == "2027-11-03T00:00:00" && row.operand == 0);
            foreach (var fraction in new[] { 1L, 9999L })
            {
                var precise = RoundTrip(owner);
                precise.BeginDraft(6);
                var exact = new DateTime(2027, 11, 3).AddTicks(fraction);
                precise.SelectDate(exact);
                var before = Serialize(precise);
                Need(new LovePlusLoverDreamConditionContext(new ScenarioGameState(), RealInput(precise))
                    .Evaluate(298, precisionOracle.argument, precisionOracle.auxiliary, precisionOracle.operand) ==
                    (precisionOracle.result == 1) && precise.Draft.Date == exact && before == Serialize(precise),
                    "Sub-millisecond legacy input changed native packed-ms division or the stored timestamp.");
            }
            checkedCases.Add("sub-millisecond legacy timestamps read at native ms precision without storage mutation");
            foreach (var slot in new[] { 0, 1, 3 })
            {
                var partialSnapshot = owner.CaptureSnapshot();
                partialSnapshot.records[slot].status = null;
                var partial = LovePlusLoverAppointmentState.Restore(partialSnapshot);
                partial.BeginDraft(2); partial.SelectDate(accepted.AddHours(1)); partial.SelectSpot(201);
                var before = Serialize(partial);
                Expect<NotSupportedException>(() => partial.BeginDraft(slot == 3 ? 6 : 5),
                    "Unknown status allowed editing an unavailable accepted record.");
                Need(before == Serialize(partial), "Failed BeginDraft reset the existing live temporary owner.");
            }
            checkedCases.Add("BeginDraft5/6 preflight only needed status and preserve prior Draft on unknown");
            var unfinished = RoundTrip(owner);
            unfinished.BeginDraft(0); unfinished.SelectDate(accepted); unfinished.CommitDraft(false);
            unfinished.MarkDateExecuted();
            var unknownLater = unfinished.CaptureSnapshot(); unknownLater.records[3].status = null;
            unfinished = LovePlusLoverAppointmentState.Restore(unknownLater);
            var unfinishedBefore = Serialize(unfinished);
            Expect<NotSupportedException>(() => unfinished.ClearFinished(), "ClearFinished accepted an unknown later record.");
            Need(unfinishedBefore == Serialize(unfinished) && unfinished.Record(0).Status == 6,
                "ClearFinished changed an earlier completed slot before rejecting a later unknown status.");
            checkedCases.Add("ClearFinished preflights statuses before clearing any completed slot");
            return checkedCases;
        }

        private static void CheckActualPredicate(LovePlusLoverAppointmentState owner, bool draftKnown, bool expected,
            List<string> checkedCases, string label)
        {
            var before = Serialize(owner);
            var input = new TrackingInput(RealInput(owner));
            var state = new ScenarioGameState();
            var stateBefore = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var ok = new LovePlusLoverDreamConditionContext(state, input)
                .TryEvaluate(298, 0, uint.MaxValue, 5, out var result, out var diagnostic);
            if (draftKnown)
                Need(ok && result == expected && diagnostic == null && input.Fields.SetEquals(new[]
                {
                    LovePlusLoverDreamField.AppointmentOwnerPresent, LovePlusLoverDreamField.AppointmentSlot3Status,
                    LovePlusLoverDreamField.AppointmentDraftDateTicks, LovePlusLoverDreamField.CurrentDateTicks
                }), label + ": actual reset Draft did not satisfy the original negative-age branch.");
            else
                Need(!ok && diagnostic != null && diagnostic.Contains(LovePlusLoverDreamField.AppointmentDraftDateTicks.ToString()) &&
                    input.Fields.SetEquals(new[] { LovePlusLoverDreamField.AppointmentOwnerPresent,
                        LovePlusLoverDreamField.AppointmentSlot3Status, LovePlusLoverDreamField.AppointmentDraftDateTicks }),
                    label + ": unknown Draft did not stop before current date.");
            Need(before == Serialize(owner) && stateBefore == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                label + ": evaluation changed owner/state/RNG.");
            checkedCases.Add(label);
        }

        private static LovePlusLoverDreamProgressionInput RealInput(LovePlusLoverAppointmentState owner) =>
            new LovePlusLoverDreamProgressionInput(new LovePlusProgressionState(), new DateTime(2027, 11, 4, 23, 59, 0))
            { AppointmentOwner = owner };

        private static void CheckActualStatusUnknown(LovePlusLoverAppointmentState owner,
            List<string> checkedCases, string label)
        {
            var before = Serialize(owner);
            var state = new ScenarioGameState();
            var stateBefore = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var input = new TrackingInput(RealInput(owner));
            Need(!new LovePlusLoverDreamConditionContext(state, input)
                .TryEvaluate(298, 7, uint.MaxValue, 0, out _, out var diagnostic) &&
                diagnostic != null && diagnostic.Contains(LovePlusLoverDreamField.AppointmentSlot3Status.ToString()) &&
                input.Fields.SetEquals(new[] { LovePlusLoverDreamField.AppointmentOwnerPresent,
                    LovePlusLoverDreamField.AppointmentSlot3Status }),
                label + ": unknown accepted status did not stop before Draft/current date.");
            Need(before == Serialize(owner) && stateBefore == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                label + ": failed read changed owner/state/RNG.");
            checkedCases.Add(label);
        }

        private static void CheckEmptyAcceptedRecords(LovePlusLoverAppointmentState owner, DateTime originalReset,
            List<string> checkedCases, string label)
        {
            for (var slot = 0; slot < 4; slot++)
            {
                var record = owner.Record(slot);
                Need(!record.Date.HasValue && record.TryReadNativeDate(out var date) && date == originalReset &&
                    record.TryReadNativeStatus(out var status) && status == 0 &&
                    owner.CaptureSnapshot().records[slot].native_empty_date_known == true,
                    label + ": new accepted record" + slot + " lost UI-null/native1900/status0 observations.");
            }
            checkedCases.Add(label + ": all four real constructor records retain native1900/status0");
        }

        private static void CheckEmptyDraft(LovePlusLoverAppointmentState owner, DateTime originalReset,
            List<string> checkedCases, string label)
        {
            Need(!owner.Draft.Date.HasValue && owner.Draft.TryReadNativeDate(out var date) && date == originalReset &&
                owner.Draft.TryReadNativeStatus(out var status) && status == 0 &&
                owner.CaptureSnapshot().draft.native_empty_date_known == true,
                label + ": UI-null Draft lost the real native reset date/known marker.");
            checkedCases.Add(label + ": UI null, native1900 known");
        }

        private static string Serialize(LovePlusLoverAppointmentState value) => JsonConvert.SerializeObject(value.CaptureSnapshot());
        private static JObject ReadJson(string json)
        {
            //These are literal save strings. JObject's default automatic date
            //coercion changes O-format strings before the legacy-field edit.
            using (var text = new StringReader(json))
            using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(reader);
        }
        private static LovePlusLoverAppointmentState RestoreJson(JObject value) =>
            LovePlusLoverAppointmentState.Restore(value.ToObject<LovePlusLoverAppointmentSnapshot>());
        private static LovePlusLoverAppointmentState RoundTrip(LovePlusLoverAppointmentState value) =>
            LovePlusLoverAppointmentState.Restore(JsonConvert.DeserializeObject<LovePlusLoverAppointmentSnapshot>(Serialize(value)));
        private static DateTime FromNativeMilliseconds(long milliseconds) =>
            NativeEpoch.AddTicks(checked(milliseconds * TimeSpan.TicksPerMillisecond));
        private static LovePlusLoverDreamField MissingField(string original, short selector) => original switch
        {
            "fourth_status" => selector == 297 ? LovePlusLoverDreamField.HasStudyAppointment :
                LovePlusLoverDreamField.AppointmentSlot3Status,
            "draft_date" => LovePlusLoverDreamField.AppointmentDraftDateTicks,
            "current_YMD" => LovePlusLoverDreamField.CurrentDateTicks,
            "byte04000885" => LovePlusLoverDreamField.U8FlagsAvailable,
            _ => throw new InvalidOperationException("Unknown original missing-input name: " + original)
        };

        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
        private static void Expect<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException(message);
        }

        private sealed class CaseInput : ILovePlusLoverDreamConditionInput
        {
            private readonly Row row;
            private readonly HashSet<string> unknown;
            public readonly HashSet<LovePlusLoverDreamField> Fields = new HashSet<LovePlusLoverDreamField>();
            public readonly HashSet<string> NativeReads = new HashSet<string>();
            public CaseInput(Row row) { this.row = row; unknown = new HashSet<string>(row.unknown); }
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value)
            {
                Need(index == 0, "Unexpected indexed appointment read.");
                Fields.Add(field); value = 0;
                switch (field)
                {
                    case LovePlusLoverDreamField.AppointmentOwnerPresent:
                        Need(row.selector == 298, "297 introduced an unrelated presence field read.");
                        value = row.present ? 1 : 0; return true;
                    case LovePlusLoverDreamField.AppointmentSlot3Status:
                        Need(row.selector == 298 && row.present, "298 read status after known-null owner.");
                        NativeReads.Add("fourth_status"); value = row.status;
                        return !unknown.Contains("fourth_status");
                    case LovePlusLoverDreamField.HasStudyAppointment:
                        Need(row.selector == 297, "298 read297's activity/kind adapter.");
                        if (!row.present) return true;
                        NativeReads.Add("fourth_status"); value = row.status >= 1 && row.status <= 3 ? 1 : 0;
                        return !unknown.Contains("fourth_status");
                    case LovePlusLoverDreamField.AppointmentDraftDateTicks:
                        Need(row.selector == 298, "297 read the independent Draft timestamp.");
                        NativeReads.Add("draft_date");
                        if (unknown.Contains("draft_date")) return false;
                        value = FromNativeMilliseconds(row.rawDraftMilliseconds).Ticks; return true;
                    case LovePlusLoverDreamField.CurrentDateTicks:
                        Need(row.selector == 298, "297 read current date.");
                        NativeReads.Add("current_YMD");
                        if (unknown.Contains("current_YMD")) return false;
                        value = DateTime.Parse(row.current, CultureInfo.InvariantCulture, DateTimeStyles.None).Ticks; return true;
                    case LovePlusLoverDreamField.U8FlagsAvailable:
                        Need(row.selector == 297, "298 read ByteKind/byte-owner availability.");
                        if (row.byteOwner) NativeReads.Add("byte04000885");
                        value = row.byteOwner && unknown.Contains("byte04000885") ? 0 : 1; return true;
                    default:
                        throw new InvalidOperationException("Unrelated original predicate field was read: " + field);
                }
            }
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value) =>
                throw new InvalidOperationException("Read-only appointment predicate wrote " + field);
        }

        private sealed class TrackingInput : ILovePlusLoverDreamConditionInput
        {
            private readonly ILovePlusLoverDreamConditionInput inner;
            public readonly HashSet<LovePlusLoverDreamField> Fields = new HashSet<LovePlusLoverDreamField>();
            public TrackingInput(ILovePlusLoverDreamConditionInput inner) { this.inner = inner; }
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value)
            {
                Need(index == 0 && (field == LovePlusLoverDreamField.AppointmentOwnerPresent ||
                    field == LovePlusLoverDreamField.HasStudyAppointment ||
                    field == LovePlusLoverDreamField.AppointmentSlot3Status ||
                    field == LovePlusLoverDreamField.AppointmentDraftDateTicks ||
                    field == LovePlusLoverDreamField.CurrentDateTicks), "Unrelated actual-owner field: " + field);
                Fields.Add(field); return inner.TryRead(field, index, out value);
            }
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value) =>
                throw new InvalidOperationException("Read-only actual-owner predicate wrote " + field);
        }
    }
}
