using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Finite DTO compatibility cases; original player files are optional read-only inputs.</summary>
    public static class Lvr01SaveCompatibilitySmokeTest
    {
        private static readonly string[] Optional = {
            "feeling", "friendship", "elapsed_counter", "shared.character_type"
        };
        private static readonly DateTimeOffset Stamp = new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);

        public static void RunFromCommandLine() => Debug.Log(RunChecks());

        public static string RunChecks()
        {
            var partial = 0;
            var required = 0;
            var invalid = 0;
            foreach (var girl in Enumerable.Range(0, 3))
                foreach (var version in new[] { 1, 2, 3 })
                {
                    var source = NewDocument(girl, version);
                    for (var mask = 1; mask < 16; mask++)
                        foreach (var explicitNull in new[] { false, true })
                        {
                            var changed = (JObject)source.DeepClone();
                            for (var i = 0; i < Optional.Length; i++)
                                if ((mask & (1 << i)) != 0)
                                    RemoveOrNull(changed, "progression.lover_mode." + Optional[i], explicitNull);
                            var loaded = Load(changed);
                            var owner = loaded.Progression.LoverMode;
                            var captured = owner.CaptureSnapshot();
                            var values = new int?[] { captured.feeling, captured.friendship,
                                captured.elapsed_counter, captured.shared.character_type };
                            var expected = new[] { 128, 0, 0, girl };
                            for (var i = 0; i < Optional.Length; i++)
                                Need(values[i] == ((mask & (1 << i)) != 0 ? (int?)null : expected[i]),
                                    "Unknown field was invented or a known sibling was lost: " + Optional[i]);
                            var again = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                                LovePlusSaveCodec.Serialize(Capture(loaded))));
                            Need(JsonConvert.SerializeObject(captured) ==
                                JsonConvert.SerializeObject(again.Progression.LoverMode.CaptureSnapshot()),
                                "Nullable owner did not survive formal save restore.");
                            VerifyDependencyGuards(owner, mask);
                            partial++;
                        }

                    // Known zero is valid for all four values and is distinct from missing/null.
                    var zero = (JObject)source.DeepClone();
                    foreach (var field in Optional)
                        zero.SelectToken("progression.lover_mode." + field).Replace(0);
                    var known = Load(zero).Progression.LoverMode;
                    Need(known.Feeling == 0 && known.Friendship == 0 && known.DaysSinceCounterReset == 0 &&
                        known.CharacterType == 0, "Explicit native zero became unknown.");

                    foreach (var path in new[] { "schema", "format_version", "revision",
                        "progression.lover_mode.schema", "progression.lover_mode.availability",
                        "progression.lover_mode.native_mode", "progression.lover_mode.girl_id" })
                        foreach (var explicitNull in new[] { false, true })
                        {
                            var changed = (JObject)source.DeepClone();
                            RemoveOrNull(changed, path, explicitNull);
                            Reject(() => Load(changed), "Missing owner identity was silently defaulted: " + path);
                            required++;
                        }
                    var limits = new[] { new[] { -1, 256 }, new[] { -1, 0x183b3 },
                        new[] { -1, 65531 }, new[] { -1, 4 } };
                    for (var i = 0; i < Optional.Length; i++)
                        foreach (var value in limits[i])
                        {
                            var changed = (JObject)source.DeepClone();
                            changed.SelectToken("progression.lover_mode." + Optional[i]).Replace(value);
                            Reject(() => Load(changed), "Invalid known value was accepted: " + Optional[i]);
                            invalid++;
                        }
                    var missingOwner = (JObject)source.DeepClone();
                    RemoveOrNull(missingOwner, "progression.lover_mode", false);
                    Need(Load(missingOwner).Progression.LoverMode.Availability == LovePlusLoverStateAvailability.NotStarted,
                        "A pre-Lover save was rejected or unlocked.");
                }
            VerifyLegacyRelationship();
            VerifyAmbiguousRelationship();
            VerifyProfileFallback();
            return "LOVEPLUS_LVR01_COMPATIBILITY_OK partial=" + partial + " required=" + required +
                " invalid=" + invalid + " zero=9 preLover=9 legacyRelationship=3 ambiguousRelationship=13 profileFallback=16";
        }

        private static JObject NewDocument(int girl, int version)
        {
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), date,
                new LovePlusLoverTransitionSource { character_type = girl, byte_40 = 19 });
            var document = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 42, Stamp);
            document.schema = version == 1 ? LovePlusSaveDocument.LegacySchema :
                version == 2 ? LovePlusSaveDocument.PreviousSchema : LovePlusSaveDocument.Schema;
            document.format_version = version;
            return Parse(LovePlusSaveCodec.Serialize(document));
        }

        private static void VerifyDependencyGuards(LovePlusLoverModeState owner, int mask)
        {
            var before = JsonConvert.SerializeObject(owner.CaptureSnapshot());
            if ((mask & 8) != 0 || (mask & 1) != 0)
            {
                Reject(() => owner.ApplyDateFeelingLevel(2), "Date feeling used unknown input.");
                Need(before == JsonConvert.SerializeObject(owner.CaptureSnapshot()), "Failed date feeling modified its owner.");
            }
            if ((mask & 4) != 0)
            {
                Reject(() => owner.AdvanceRtcDays(new DateTime(2012, 4, 9), new DateTime(2012, 4, 10)),
                    "Day advance used unknown elapsed history.");
                Need(before == JsonConvert.SerializeObject(owner.CaptureSnapshot()), "Failed RTC advance modified its owner.");
                Reject(() => owner.ApplyKnownDateAdvance(new LovePlusOriginalCalendarDate(2012, 4, 10, LovePlusOriginalCalendarDateSeed.Id)),
                    "Known day advance used unknown elapsed history.");
                Need(before == JsonConvert.SerializeObject(owner.CaptureSnapshot()), "Failed known day advance modified its owner.");
            }
            if ((mask & 8) != 0)
            {
                var restored = LovePlusLoverModeState.FromSnapshot(owner.CaptureSnapshot());
                restored.SuspendForFriendReplay();
                var suspended = JsonConvert.SerializeObject(restored.CaptureSnapshot());
                Reject(() => restored.ResumeFromFriend(new LovePlusLoverTransitionSource { character_type = 1 }, true),
                    "Retrospect compared an unknown old character type.");
                Need(suspended == JsonConvert.SerializeObject(restored.CaptureSnapshot()), "Failed resume changed old records.");
            }
        }

        private static void VerifyLegacyRelationship()
        {
            var source = NewDocument(0, 3);
            // This reproduces the earliest actual v3 relationship shape, without player data.
            foreach (var row in (JArray)source["progression"]["relationships"])
            {
                var legacy = new[] { "girl_selector", "friendship", "tokimeki", "feeling", "evaluation", "contact_unlocked" };
                foreach (var property in ((JObject)row).Properties().Where(p => !legacy.Contains(p.Name)).ToArray())
                    property.Remove();
                row["feeling"] = -5;
            }
            var loaded = Load(source);
            foreach (var girl in Enumerable.Range(0, 3))
            {
                var relation = loaded.Progression.Relationship((uint)girl);
                Need(relation.Feeling == LovePlusFriendModeNativeRules.ApplyGirlFeelingDelta(
                    new LovePlusProgressionState().Relationship((uint)girl).Feeling, -5), "Legacy schema0 feeling migration changed.");
                Need(relation.CharacterType >= 0 && relation.CharacterType <= 3, "Legacy personality migration unavailable.");
            }
            var roundtrip = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(Capture(loaded))));
            Need(JsonConvert.SerializeObject(Capture(loaded).progression) ==
                JsonConvert.SerializeObject(Capture(roundtrip).progression), "Legacy relationship upgrade was unstable.");
        }

        private static void VerifyAmbiguousRelationship()
        {
            var later = new JObject { ["character_type"] = 2, ["character_type_points"] = new JArray(0, 0, 0, 0),
                ["native_candidate_score"] = 1, ["native_tie_break_score"] = 1,
                ["mail_read_count"] = 1, ["telephone_call_count"] = 1, ["encounter_count"] = 1,
                ["character_type_change_state"] = 1, ["native_personality"] = new JObject(), ["native_relationship_40"] = 0 };
            foreach (var property in later.Properties())
            {
                var source = NewDocument(0, 3);
                var row = (JObject)source["progression"]["relationships"][0];
                foreach (var name in later.Properties().Select(p => p.Name).Append("schema").ToArray())
                    row.Property(name)?.Remove();
                row[property.Name] = property.Value.DeepClone();
                Reject(() => Load(source), "Missing schema silently discarded later record: " + property.Name);
            }
            foreach (var version in new[] { 1, 2, 3 })
            {
                var source = NewDocument(0, version);
                source["progression"]["relationships"][0]["schema"] = null;
                Reject(() => Load(source), "Explicit null relationship schema was guessed.");
            }
        }

        private static void VerifyProfileFallback()
        {
            foreach (var length in Enumerable.Range(9, 8))
                foreach (var explicitNull in new[] { false, true })
                {
                    var source = NewDocument(0, 3);
                    var profile = (JObject)source["story_mode"]["profile"];
                    profile["given_name"] = new string('名', length);
                    RemoveOrNull(source, "story_mode.profile.handle_name", explicitNull);
                    var loaded = Load(source);
                    Need(!loaded.StoryMode.Profile.HasStoredHandleName &&
                        loaded.StoryMode.Profile.HandleName == new string('名', length), "Legacy display fallback was truncated.");
                    Need(Capture(loaded).story_mode.profile.handle_name == null, "Display fallback fabricated stored HN.");
                    var again = Load(Parse(LovePlusSaveCodec.Serialize(Capture(loaded))));
                    Need(!again.StoryMode.Profile.HasStoredHandleName &&
                        again.StoryMode.Profile.GivenName == new string('名', length), "Legacy name upgrade changed known data.");
                }
            Reject(() => new LovePlusPlayerProfile("姓", "名", "せい", "めい", new string('名', 9),
                1, 1, LovePlusBloodType.A, "東京都"), "New explicit HN exceeded the original eight-character limit.");
            var known = new LovePlusPlayerProfile("姓", "名", "せい", "めい", "呼び名", 1, 1,
                LovePlusBloodType.A, "東京都");
            Need(known.HasStoredHandleName, "A real HN became a display fallback.");
        }

        /// <summary>Use a private copy per SHA, and check every read-only source before and after.</summary>
        public static string RunHistoricalChecks(string manifestPath, string outputDirectory)
        {
            var manifest = Parse(File.ReadAllText(manifestPath));
            Need((string)manifest["schema"] == "lvr01-historical-upgrade-inputs-v1", "Unexpected historical manifest.");
            Directory.CreateDirectory(outputDirectory);
            var results = new JArray();
            var checkpoints = 0;
            var sourceFiles = 0;
            foreach (var row in manifest["cases"])
            {
                var sha = (string)row["sha256"];
                var copy = (string)row["copy"];
                var sources = row["source_paths"].Select(v => (string)v).ToArray();
                Need(Hash(copy) == sha && sources.All(p => Hash(p) == sha), "Historical input hash mismatch.");
                var original = LovePlusSaveCodec.Deserialize(File.ReadAllText(copy));
                Need(original.format_version == (int)row["format_version"], "Source format identity changed.");
                var checkpoint = JsonConvert.SerializeObject(original.scheduled_event_checkpoint);
                var directory = Path.Combine(outputDirectory, sha);
                var destination = Path.GetFullPath(Path.Combine(directory, "save02.json"));
                Need(!sources.Append(copy).Any(path => Path.GetDirectoryName(Path.GetFullPath(path)) == Path.GetFullPath(directory)),
                    "Upgrade output overlaps a read-only input.");
                Directory.CreateDirectory(directory);
                File.Copy(copy, destination, true);
                var store = new LovePlusJsonSaveStore(directory);
                var session = new LovePlusPersistentSession(store, "save02", () => Stamp.LocalDateTime);
                Need(session.TryLoad() && session.Revision == original.revision, "Formal historical load failed.");
                var before = CaptureSession(session);
                var saved = session.Save(Stamp);
                Need(saved.revision == original.revision + 1, "Upgrade revision was not monotonic.");
                Need(JsonConvert.SerializeObject(saved.scheduled_event_checkpoint) == checkpoint, "Checkpoint was lost during upgrade.");
                var reopened = new LovePlusPersistentSession(store, "save02", () => Stamp.LocalDateTime);
                Need(reopened.TryLoad() && reopened.HasScheduledEventCheckpoint == session.HasScheduledEventCheckpoint,
                    "Saved checkpoint did not survive process reconstruction.");
                Need(before == CaptureSession(reopened), "Known restored history changed after disk upgrade.");
                var savedAgain = reopened.Save(Stamp);
                Need(savedAgain.revision == original.revision + 2 && before == CaptureSession(reopened),
                    "Second formal save was unstable.");
                // Recover the first upgraded generation through the real .bak path.
                File.WriteAllText(Path.Combine(directory, "save02.json"), "{broken");
                var recovered = new LovePlusPersistentSession(store, "save02", () => Stamp.LocalDateTime);
                Need(recovered.TryLoad() && recovered.Revision == original.revision + 1 && before == CaptureSession(recovered),
                    "Historical upgrade backup did not recover the preserved state.");
                Need(Hash(copy) == sha && sources.All(p => Hash(p) == sha), "Historical source changed during test.");
                if (session.HasScheduledEventCheckpoint) checkpoints++;
                sourceFiles += sources.Length;
                results.Add(new JObject { ["sha256"] = sha, ["format_version"] = original.format_version,
                    ["checkpoint"] = session.HasScheduledEventCheckpoint, ["diskUpgrade"] = true,
                    ["secondSave"] = true, ["backupRecovery"] = true, ["sourceHashUnchanged"] = true });
            }
            File.WriteAllText(Path.Combine(outputDirectory, "results.json"), results.ToString(Formatting.Indented));
            return "LOVEPLUS_LVR01_HISTORICAL_OK unique=" + results.Count + " sourceFiles=" + sourceFiles +
                " checkpoints=" + checkpoints + " diskUpgrade=" + results.Count + " backupRecovery=" + results.Count;
        }

        private static string CaptureSession(LovePlusPersistentSession session) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(session.Progression,
                session.ScenarioState, 0, Stamp, session.StoryMode));
        private static LovePlusSaveDocument Capture(LovePlusLoadedSave loaded) => LovePlusSaveCodec.Capture(
            loaded.Progression, loaded.ScenarioState, loaded.Revision, Stamp, loaded.StoryMode);
        private static LovePlusLoadedSave Load(JObject document) =>
            LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(document.ToString(Formatting.None)));
        private static JObject Parse(string text)
        {
            using (var input = new StringReader(text))
            using (var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(reader);
        }
        private static void RemoveOrNull(JObject root, string path, bool explicitNull)
        {
            var value = root.SelectToken(path);
            Need(value != null, "Fixture field unavailable: " + path);
            if (explicitNull) value.Replace(JValue.CreateNull());
            else ((JProperty)value.Parent).Remove();
        }
        private static string Hash(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(stream).Select(b => b.ToString("x2")));
        }
        private static void Reject(Action action, string message)
        {
            try { action(); }
            catch (Exception e) when (e is FormatException || e is ArgumentException ||
                e is InvalidOperationException || e is NotSupportedException) { return; }
            throw new InvalidOperationException(message);
        }
        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
