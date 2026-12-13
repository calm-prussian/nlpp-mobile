using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual VM/default registrations versus locked opcode87
    /// observations. Controlled owners do not establish natural/device routes.</summary>
    public static class HairLengthRequestCommandSmokeTest
    {
        private const string OriginalSha = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int checks, frames;

        public static void RunFromCommandLine() => Debug.Log(RunChecks());

        public static string RunChecks()
        {
            checks = frames = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/hair_length_request_native.json"));
            Need((string)proof["schema"] == "hair-length-request-native-v1" &&
                (string)proof["code_sha256"] == OriginalSha, "Hair request original input identity differs.");
            foreach (var row in proof["rows"]) OriginalFrame(row);
            LegacyBranchReads();
            ProcessAndRetirement();
            ActualDateAndFutureCoordinate();
            SaveAndDailyConsumption();
            NarrowActivityPublication();
            return "LOVEPLUS_HAIR_LENGTH_REQUEST_PASS checks=" + checks + " originalFrames=" + frames +
                " actual-default-VM/argc/zero932/mode2-3/full-girl/signed8/replay/legacy-lazy/atomic-reject/actual-Date-producer/future-coordinate/save-codec/daily-consumption/narrow-activity-commit-cancel-conflict/actual-Quiz/retired-Process-stage; natural=0 pixels=0 device=0";
        }

        private sealed class Fixture
        {
            public readonly LovePlusProgressionState Progression = new();
            public readonly ScenarioGameState State = new();
            public readonly NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
            public readonly ScenarioRuntime Runtime;
            public readonly LovePlusRelationshipParameterCommands.Inputs Inputs;
            public readonly LovePlusLoverAppearanceState Owner;
            public readonly LovePlusLoverFashionRelationship Relation;
            public readonly LovePlusLoverModeState Lover;
            public bool Valid = true;

            public Fixture(int mode = 2, int girl = 0, byte replay = 0, bool process = true, bool relationship = true,
                bool noAppearance = false)
            {
                Progression.LoverMode.CompleteConfession(girl, Progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2026, 11, 17, LovePlusOriginalCalendarDateSeed.Id));
                var saved = Progression.LoverMode.CaptureSnapshot();
                if (noAppearance) saved.appearance = null;
                Lover = LovePlusLoverModeState.FromSnapshot(saved);
                Owner = Lover.Appearance; Relation = Lover.FashionRelationship;
                if (mode == 3) Lover.SuspendForFriendReplay();
                else if (mode == 0) Lover = new LovePlusLoverModeState();
                else if (mode == 1)
                {
                    var factory = typeof(LovePlusLoverModeState).GetMethod("CreateEventGalleryProjection",
                        BindingFlags.NonPublic | BindingFlags.Static);
                    Lover = (LovePlusLoverModeState)factory.Invoke(null, new object[]
                        { girl, Progression.Relationship((uint)girl).NativePersonality, true });
                    Need(Lover.NativeMode == 1 && !Lover.HasNativeRecord, "Mode1 fixture fabricated a Lover record.");
                }
                Runtime = new ScenarioRuntime(State, Commands)
                { LoverScriptProcess = process ? new LovePlusLoverScriptProcessState(replay) : null };
                Inputs = new LovePlusRelationshipParameterCommands.Inputs
                {
                    ProcessPresent = process, RelationshipPresent = relationship, Replay = replay, Lover = Lover,
                    Validate = () => { if (!Valid) throw new InvalidOperationException("The test host has retired."); }
                };
                LovePlusRelationshipParameterCommands.Bind(Runtime, Inputs);
                Runtime.NativeCommandExecuted += (context, result) =>
                {
                    Need(result.Ticket == null && context.CompatibilityFallback == null,
                        "A hair request suspended or entered a generic fallback.");
                };
            }

            public uint Call(int native, params uint[] args) => Query(Runtime, native, args);
            public string Fingerprint() => JsonConvert.SerializeObject(new { appearance = Owner, relationship = Relation,
                state = State.CaptureSnapshot() });
        }

        private static void OriginalFrame(JToken row)
        {
            var fixture = new Fixture((int)row["mode"], (int)row["girl"], (byte)row["replay"],
                (bool)row["process"], (bool)row["relationship"]);
            var before = row["before"];
            fixture.Owner.hair_210 = (sbyte)before["hair210"];
            fixture.Owner.hair_211 = (sbyte)before["hair211"];
            fixture.Owner.cooldown_31a = (byte)before["cooldown"];
            fixture.Relation.growth_value_7c = (short)before["growth"][0];
            fixture.Relation.growth_previous_7e = (short)before["growth"][1];
            fixture.Relation.growth_lower_80 = (short)before["growth"][2];
            fixture.Relation.growth_upper_82 = (short)before["growth"][3];
            fixture.Relation.flags_84 = before["flags"].ToObject<sbyte[]>();
            var vmBefore = JsonConvert.SerializeObject(fixture.State.CaptureSnapshot());
            var appearanceBefore = fixture.Owner.Copy();
            var result = fixture.Call((int)row["native"], row["arguments"].Values<uint>().ToArray());
            Need(result == (uint)row["result"], "Original opcode argc differs: " + row);
            Need(JToken.DeepEquals(Snapshot(fixture.Owner, fixture.Relation), row["after"]),
                "Original request mutation differs native=" + row["native"] + " args=" + row["arguments"] +
                " actual=" + Snapshot(fixture.Owner, fixture.Relation).ToString(Formatting.None) + " expected=" + row["after"]);
            Need(vmBefore == JsonConvert.SerializeObject(fixture.State.CaptureSnapshot()),
                "Hair request wrote VM KVS, consumed RNG or changed presentation state.");
            appearanceBefore.hair_211 = fixture.Owner.hair_211;
            appearanceBefore.cooldown_31a = fixture.Owner.cooldown_31a;
            Need(JToken.DeepEquals(JToken.FromObject(appearanceBefore), JToken.FromObject(fixture.Owner)),
                "A direct Relationship request lazily initialized or changed unrelated Appearance fields.");
            frames++;
        }

        private static JToken Snapshot(LovePlusLoverAppearanceState owner, LovePlusLoverFashionRelationship relation)
            => JToken.FromObject(new { hair210 = owner.hair_210, hair211 = owner.hair_211, cooldown = owner.cooldown_31a,
                growth = new[] { relation.growth_value_7c, relation.growth_previous_7e, relation.growth_lower_80, relation.growth_upper_82 },
                flags = relation.flags_84 });

        private static void LegacyBranchReads()
        {
            var same = new Fixture();
            same.Owner.hair_210 = -1; same.Owner.hair_211 = 1; same.Owner.cooldown_31a = 9;
            same.Relation.growth_previous_7e = null; same.Relation.growth_value_7c = 13;
            same.Relation.growth_lower_80 = null; same.Relation.growth_upper_82 = -2;
            Need(same.Call(347, 1, 0) == 2 && same.Owner.hair_210 == -1 && same.Owner.cooldown_31a == 9 &&
                same.Relation.growth_previous_7e == 13 && same.Relation.growth_value_7c == -2 &&
                same.Relation.growth_lower_80 == null, "Unchanged347 read unused current/cooldown/lower/oldPrevious.");

            var cancel = new Fixture();
            cancel.Owner.hair_210 = -1; cancel.Owner.hair_211 = 2;
            cancel.Relation.growth_previous_7e = null; cancel.Relation.growth_value_7c = 13;
            cancel.Relation.growth_lower_80 = -4;
            Need(cancel.Call(347, uint.MaxValue, 0) == 2 && cancel.Owner.hair_211 == -1 &&
                cancel.Owner.cooldown_31a == 0 && cancel.Relation.growth_value_7c == 0 &&
                cancel.Relation.growth_previous_7e == 13, "Cancel347 unnecessarily read current hair or old growth history.");

            foreach (var missing in new[] { "request", "growth", "upper", "lower", "flags" })
            {
                var unknown = new Fixture(); unknown.Owner.hair_210 = 0; unknown.Owner.hair_211 = 0;
                unknown.Owner.cooldown_31a = 9; unknown.Relation.growth_value_7c = 13;
                if (missing == "request") unknown.Owner.hair_211 = null;
                if (missing == "growth") unknown.Relation.growth_value_7c = null;
                if (missing == "upper") unknown.Relation.growth_upper_82 = null;
                if (missing == "lower") unknown.Relation.growth_lower_80 = null;
                if (missing == "flags") unknown.Relation.flags_84 = null;
                var before = unknown.Fingerprint();
                Fault(unknown.Runtime, 347, 2, 0);
                Need(before == unknown.Fingerprint(), "Rejected unknown347 input partially mutated state: " + missing);
            }

            var reset = new Fixture(noAppearance: true);
            reset.Relation.growth_value_7c = reset.Relation.growth_previous_7e =
                reset.Relation.growth_lower_80 = reset.Relation.growth_upper_82 = null;
            Need(reset.Call(932) == 0 && reset.Lover.Appearance == null && reset.Relation.flags_84[19] == 1 &&
                reset.Relation.growth_value_7c == null, "Zero932 required or initialized an unused Appearance/growth field.");
        }

        private static void ProcessAndRetirement()
        {
            var unbound = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            Need(Query(unbound, 347, 2, 0) == 2 && Query(unbound, 932) == 0,
                "Proved absent Process did not return original argc.");
            unbound.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(Query(unbound, 347, 2) == 1, "Short347 touched an unbound Process.");
            Fault(unbound, 347, 2, 0); Fault(unbound, 932);

            var shortArgs = new Fixture(); shortArgs.Valid = false;
            Need(shortArgs.Call(347) == 0 && shortArgs.Call(347, 2) == 1, "Short347 read a retired owner.");
            foreach (var native in new[] { 347, 932 })
            {
                var retired = new Fixture(); var before = retired.Fingerprint(); retired.Valid = false;
                Fault(retired.Runtime, native, 2, 0);
                Need(before == retired.Fingerprint(), "Retired actual host accepted a request write.");
                var replacement = new Fixture(); before = replacement.Fingerprint();
                replacement.Runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                Fault(replacement.Runtime, native, 2, 0);
                Need(before == replacement.Fingerprint(), "Replacement Process borrowed a request's retired Relationship.");
                var stage = new Fixture();
                stage.Runtime.LoverDateStageContext = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(),
                    LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 11, 17, 12, 0, 0), 12, 0));
                LovePlusRelationshipParameterCommands.Bind(stage.Runtime, stage.Inputs);
                before = stage.Fingerprint(); stage.Runtime.LoverDateStageContext.Dispose();
                Fault(stage.Runtime, native, 2, 0);
                Need(before == stage.Fingerprint(), "Disposed Date stage accepted a request write.");
            }
        }

        private static void SaveAndDailyConsumption()
        {
            var growthProof = JObject.Parse(File.ReadAllText("tools/data/lover_relationship_growth_native.json"));
            Need((string)growthProof["code_sha256"] == OriginalSha, "Daily growth oracle input differs.");
            foreach (var mode in new[] { 2, 3 })
            foreach (var realtime in new[] { false, true })
            {
                var fixture = new Fixture(mode);
                fixture.Owner.hair_210 = 0; fixture.Owner.hair_211 = -1;
                fixture.Relation.value_70 = 255; fixture.Relation.previous_72 = -7;
                fixture.Relation.growth_value_7c = 31;
                Need(fixture.Call(347, 2, 0) == 2 && fixture.Owner.hair_210 == 0 && fixture.Owner.hair_211 == 2 &&
                    fixture.Owner.cooldown_31a == 32, "Writer did not preserve current hair and store future long preference.");
                //Initialize the original daily fixture inputs independently
                //after checking347, then let932 produce flag19 through the VM.
                fixture.Relation.growth_value_7c = 31; fixture.Relation.growth_previous_7e = -9;
                fixture.Relation.flags_84 = Enumerable.Repeat((sbyte)3, 20).ToArray();
                fixture.Relation.flags_84[17] = 0; fixture.Relation.flags_84[19] = 0;
                Need(fixture.Call(932) == 0 && fixture.Relation.value_70 == 255 && fixture.Relation.flags_84[19] == 1,
                    "932 changed growth immediately instead of scheduling its daily reset.");
                var saved = LovePlusSaveCodec.Capture(fixture.Progression, fixture.State, 0, DateTimeOffset.UnixEpoch);
                saved.progression.lover_mode = fixture.Lover.CaptureSnapshot();
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
                var lover = restored.Progression.LoverMode;
                Need(lover.NativeMode == mode && lover.Appearance.hair_211 == 2 && lover.Appearance.cooldown_31a == 32 &&
                    lover.FashionRelationship.flags_84[19] == 1,
                    "Actual save codec lost the mode2/3 long request or pending932 flag.");
                var expected = growthProof["rows"].Single(row => (int)row["mode"] == (realtime ? 1 : 0) &&
                    (int)row["days"] == 1 && (int)row["flags"][17] == 0 && (int)row["flags"][19] == 1 &&
                    row["values"].Values<int>().SequenceEqual(new[] { 255, 0, 255, 31, 0, 32 }));
                var relation = lover.FashionRelationship;
                relation.AdvanceDays(1, realtime);
                Need(new[] { relation.value_70, relation.previous_72, relation.lower_74, relation.upper_76 }
                        .Select(value => (int)value).SequenceEqual(expected["value"].Values<int>()) &&
                    new[] { relation.growth_value_7c, relation.growth_previous_7e, relation.growth_lower_80, relation.growth_upper_82 }
                        .Select(value => (int)value.Value).SequenceEqual(expected["growth"].Values<int>()) &&
                    relation.flags_84.Select(value => (int)value).SequenceEqual(expected["result_flags"].Values<int>()),
                    "Saved932 flag did not feed the unchanged original daily growth consumer.");
                var after = relation.value_70;
                relation.AdvanceDays(1, realtime);
                Need(relation.flags_84[19] == 0 && relation.value_70 >= after,
                    "The one-shot932 daily reset was consumed more than once.");
            }
        }

        private static void ActualDateAndFutureCoordinate()
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json"));
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_outfit_native.json"));
            Need((string)proof["code_sha256"] == OriginalSha, "Date producer original input differs.");
            var growthConstructor = JObject.Parse(File.ReadAllText("tools/data/lover_appearance_requests_native.json"))["initial_growth"];
            for (uint girl = 0; girl < 3; girl++)
            {
                var row = proof["cases"].First(value => (uint)value["girl"] == girl && (int)value["month"] == 4);
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = progression.LoverMode.CaptureSnapshot();
                snapshot.shared.character_type = (int)row["personality"];
                snapshot.feeling = (int)row["feeling"];
                snapshot.appearance = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                snapshot.fashion_relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                foreach (var item in row["inventory"].Values<int>()) snapshot.inventory.secondaryOwned[item] = true;
                var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
                var state = new ScenarioGameState();
                new LovePlusPlayerAbilityState(state).Set(3, (int)row["charm"]);
                var appointment = new LovePlusLoverAppointmentState();
                appointment.BeginDraft(0); appointment.SelectDate(new DateTime(2012, 4, 15, 12, 0, 0));
                appointment.SelectSpot(201); appointment.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointment,
                    new DateTime(2026, 4, 15, 12, 0, 0));
                var draw = 0;
                var outfit = LovePlusLoverDateOutfit.PrepareOrdinary(state, lover, entry, _ => false, bound =>
                {
                    Need(draw < row["draws"].Count() && bound == (uint)row["draws"][draw][0],
                        "Actual Date producer consumed a different original RNG bound.");
                    return (uint)row["draws"][draw++][1];
                });
                Need(draw == row["draws"].Count(), "Actual Date producer skipped original RNG draws.");
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
                LovePlusRelationshipParameterCommands.Bind(runtime, new LovePlusRelationshipParameterCommands.Inputs { Lover = lover });
                LovePlusLoverAppearanceRequests.Configure(commands, outfit, lover, 0);
                //Explicit controlled Relationship inputs isolate the native
                //writer from the separately proved original Date producer.
                lover.Appearance.hair_210 = 0; lover.Appearance.hair_211 = -1;
                //This older Date fixture records+70/flags but not the separate
                //+7c owner. Supply its independently observed NEW-record
                //constructor here; production legacy records stay unknown.
                lover.FashionRelationship.growth_value_7c = (short)growthConstructor[(int)girl][0];
                lover.FashionRelationship.growth_previous_7e = (short)growthConstructor[(int)girl][1];
                lover.FashionRelationship.growth_lower_80 = (short)growthConstructor[(int)girl][2];
                lover.FashionRelationship.growth_upper_82 = (short)growthConstructor[(int)girl][3];
                var displayed = JsonConvert.SerializeObject(outfit.Prepared.Coordinate);
                var vmBefore = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Need(Query(runtime, 347, 2, girl) == 2 && Query(runtime, 932, girl) == 1,
                    "The actual Date adapter did not preserve original argc.");
                Need(lover.Appearance.hair_210 == 0 && lover.Appearance.hair_211 == 2 &&
                    outfit.Prepared.Owner.hair_211 == 2 && outfit.Prepared.Owner.cooldown_31a == 32 &&
                    lover.FashionRelationship.flags_84[19] == 1 && outfit.Prepared.Relationship.flags_84[19] == 1,
                    "Actual Date adapter lost the request or pending reset when synchronizing Prepared owners.");
                Need(displayed == JsonConvert.SerializeObject(outfit.Prepared.Coordinate) &&
                    vmBefore == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "A Date request replaced the current visible descriptor, wrote KVS or consumed RNG.");

                Func<int, bool> owns = id => lover.Inventory.TryReadSecondaryOwned(id, out var present) && present;
                LovePlusLoverDateCoordinate.PreparedOutfit Fresh(LovePlusLoverAppearanceState owner,
                    LovePlusLoverFashionRelationship relation) => LovePlusLoverDateCoordinate.Prepare(girl, 3, 4,
                    lover.CharacterType.Value, lover.Feeling.Value,
                    LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value), outfit.CapturedCharm,
                    0, 0, owner, relation, owns, _ => false, _ => 0);
                var waiting = Fresh(lover.Appearance, lover.FashionRelationship);
                Need(waiting.Owner.hair_210 == 0 && waiting.Owner.hair_211 == 2,
                    "A new context3 coordinate ignored the writer's 32-day growth cooldown.");
                var elapsed = lover.Appearance.Copy(); elapsed.AdvanceDays(32, true, false);
                var medium = Fresh(elapsed, lover.FashionRelationship);
                Need(medium.Owner.hair_210 == 1 && medium.Owner.hair_211 == 2 && medium.Owner.cooldown_31a == 32,
                    "The next context3 coordinate did not retain the original short-to-long intermediate family.");
                medium.Owner.AdvanceDays(32, true, false);
                var longer = Fresh(medium.Owner, medium.Relationship);
                Need(longer.Owner.hair_210 == 2 && longer.Owner.hair_211 == 2 && longer.Owner.cooldown_31a == 0,
                    "The future context3 coordinate did not consume the original long hair request after the second cooldown.");
                outfit.CompleteOrdinary(true);
                var ended = JsonConvert.SerializeObject(lover.CaptureSnapshot());
                Fault(runtime, 347, 1, girl); Fault(runtime, 932, girl);
                Need(ended == JsonConvert.SerializeObject(lover.CaptureSnapshot()),
                    "A completed actual Date outfit accepted a later request.");
            }
        }

        private static LovePlusProgressionState FreshProgression()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2026, 11, 17, LovePlusOriginalCalendarDateSeed.Id));
            progression.LoverMode.Appearance.hair_210 = 0;
            progression.LoverMode.Appearance.hair_211 = -1;
            progression.LoverMode.FashionRelationship.growth_value_7c = 13;
            return progression;
        }

        private static ScenarioRuntime ActivityVm(LovePlusRelationshipParameterTransaction transaction,
            ScenarioGameState state = null)
        {
            state ??= new ScenarioGameState();
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
            { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            LovePlusRelationshipParameterCommands.Bind(runtime, transaction.CreateInputs(state, 0, 0));
            return runtime;
        }

        private static void NarrowActivityPublication()
        {
            var source = FreshProgression();
            var before = ProgressionFingerprint(source);
            var cancelled = new LovePlusRelationshipParameterTransaction(source);
            var cancelledVm = ActivityVm(cancelled);
            Query(cancelledVm, 347, 2, 0); Query(cancelledVm, 932);
            Need(before == ProgressionFingerprint(source),
                "An uncommitted/cancelled narrow activity wrote the live Relationship.");

            var transaction = new LovePlusRelationshipParameterTransaction(source);
            var runtime = ActivityVm(transaction);
            Query(runtime, 347, 2, 0); Query(runtime, 932);
            var appearance = source.LoverMode.Appearance.Copy();
            var relationship = source.LoverMode.FashionRelationship.Copy();
            //These pre-existing sibling fields do not become publishable just
            //because this activity executed one of the two approved commands.
            transaction.Lover.Appearance.preference_264 = 2;
            transaction.Lover.Appearance.hair_request_31e = 2;
            transaction.Lover.FashionRelationship.flags_84[7] = 1;
            transaction.Lover.FashionRelationship.value_70 = 42;
            transaction.Lover.FashionRelationship.growth_upper_82 = 100;
            transaction.ValidateCommit(); transaction.Commit();
            appearance.hair_211 = 2; appearance.cooldown_31a = 32;
            relationship.growth_value_7c = 0; relationship.growth_previous_7e = 13;
            relationship.flags_84[1] = 0; relationship.flags_84[2] = 1; relationship.flags_84[19] = 1;
            Need(JToken.DeepEquals(JToken.FromObject(appearance), JToken.FromObject(source.LoverMode.Appearance)) &&
                JToken.DeepEquals(JToken.FromObject(relationship), JToken.FromObject(source.LoverMode.FashionRelationship)),
                "A successful narrow activity lost347/932 or published unrelated sibling fields.");
            var committed = ProgressionFingerprint(source);
            Fault(runtime, 347, 1, 0); Fault(runtime, 932);
            Need(committed == ProgressionFingerprint(source), "A committed activity accepted later writes.");

            source = FreshProgression(); before = ProgressionFingerprint(source);
            var unrelated = new LovePlusRelationshipParameterTransaction(source);
            unrelated.Lover.Appearance.hair_211 = 2; unrelated.Lover.Appearance.cooldown_31a = 32;
            unrelated.Lover.Appearance.preference_264 = 2;
            unrelated.Lover.FashionRelationship.growth_value_7c = 0;
            unrelated.Lover.FashionRelationship.flags_84[2] = unrelated.Lover.FashionRelationship.flags_84[19] = 1;
            unrelated.ValidateCommit(); unrelated.Commit();
            Need(before == ProgressionFingerprint(source),
                "An activity without347/932 gained new appearance/growth publication rights.");

            source = FreshProgression();
            var conflict = new LovePlusRelationshipParameterTransaction(source);
            runtime = ActivityVm(conflict); Query(runtime, 347, 2, 0); Query(runtime, 932);
            source.LoverMode.FashionRelationship.flags_84[19] = 7;
            before = ProgressionFingerprint(source);
            Reject(conflict.ValidateCommit, "A source hair request conflict was accepted.");
            Reject(conflict.Commit, "A source conflict left the narrow activity authorized to commit.");
            Need(before == ProgressionFingerprint(source), "Source conflict partially published request fields.");

            source = FreshProgression();
            var state = new ScenarioGameState(); new LovePlusLoverStatisticsState(state).InitializeNewSave();
            var quiz = new LovePlusLoverQuizTransaction(state, source.LoverMode);
            transaction = new LovePlusRelationshipParameterTransaction(source, quiz.Lover);
            runtime = ActivityVm(transaction, quiz.State);
            Query(runtime, 347, 2, 0); Query(runtime, 932);
            transaction.ValidateCommit(); quiz.Commit(runtime); transaction.Commit();
            Need(quiz.IsCommitted && source.LoverMode.Appearance.hair_211 == 2 &&
                source.LoverMode.Appearance.cooldown_31a == 32 && source.LoverMode.FashionRelationship.growth_value_7c == 0 &&
                source.LoverMode.FashionRelationship.growth_previous_7e == 13 && source.LoverMode.FashionRelationship.flags_84[19] == 1,
                "The real Quiz completion rejected or lost journal-authorized347/932 writes.");

            source = FreshProgression();
            state = new ScenarioGameState(); new LovePlusLoverStatisticsState(state).InitializeNewSave();
            quiz = new LovePlusLoverQuizTransaction(state, source.LoverMode);
            transaction = new LovePlusRelationshipParameterTransaction(source, quiz.Lover);
            runtime = ActivityVm(transaction, quiz.State); Query(runtime, 932);
            quiz.Lover.FashionRelationship.flags_84[7] = 1;
            before = ProgressionFingerprint(source);
            var invalidQuiz = quiz; var invalidRuntime = runtime;
            Reject(() => invalidQuiz.Commit(invalidRuntime), "932 journal authorized an unrelated Quiz Relationship flag.");
            Need(before == ProgressionFingerprint(source), "Rejected Quiz fields partially published to live Relationship.");
        }

        private static string ProgressionFingerprint(LovePlusProgressionState value)
            => JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(value, new ScenarioGameState(),
                0, DateTimeOffset.UnixEpoch).progression);

        private static void Reject(Action action, string reason)
        {
            try { action(); }
            catch (InvalidOperationException) { checks++; return; }
            throw new InvalidOperationException(reason);
        }

        private static uint Query(ScenarioRuntime runtime, int native, params uint[] arguments)
        {
            Need(runtime.Start(Program(native, arguments)) == ScenarioRuntimeStatus.Completed,
                "Hair request VM failed native=" + native + " " + runtime.Error);
            return runtime.ReturnValue;
        }

        private static void Fault(ScenarioRuntime runtime, int native, params uint[] arguments)
            => Need(runtime.Start(Program(native, arguments)) == ScenarioRuntimeStatus.Faulted &&
                runtime.Error is NotSupportedException or InvalidOperationException,
                "Unknown/retired hair request input was accepted native=" + native + " " + runtime.Error);

        private static ScenarioObjectIr Program(int native, uint[] arguments)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 10 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main",
                    operations = new[] { new ScenarioOperation { op = "call_native", function_id = native,
                        argument_count = arguments.Length, source_offsets = new[] { 10 },
                        arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index,
                            value = new ScenarioExpression { kind = "constant", value = new JValue(value) } }).ToArray() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
        }

        private static void Need(bool value, string reason)
        { checks++; if (!value) throw new InvalidOperationException(reason); }
    }
}
