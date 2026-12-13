#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual completed save bytes -> ordinary Home clock
    /// transaction -> actual original condition directory -> disk roundtrip.
    /// No completion/qualification bits, dates, records, RNG or results set.
    /// This checks restored qualification, not a second original script END.</summary>
    public static class LoverBirthdayCompletionRenewalSmokeTest
    {
        private sealed class FileIdentity { public string path, sha256; public long bytes; }
        private sealed class Source
        {
            public string id, kind, sourceClock, resetBoundary, nextCelebration, rootBase, lateRoot;
            public int girl, raw; public uint completionFlag;
            public FileIdentity source, common, evidence, report;
        }
        private sealed class Inputs { public string schema, scope; public int expectedCases; public FileIdentity[] original, runtime_sources; public Source[] cases; }
        private static readonly DateTimeOffset SaveStamp = DateTimeOffset.UnixEpoch;
        private static string root, output;
        private static LovePlusLoverSleepEventResolver picker;
        private static LovePlusFriendConditionDatabase database;

        public static void RunFromCommandLine()
        {
            root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var manifest = Environment.GetEnvironmentVariable("LOVEPLUS_BIRTHDAY_RENEWAL_INPUTS") ??
                Path.Combine(root, "build/lover-fixed-birthday-qa-20261102/reset-journey/inputs.json");
            output = Environment.GetEnvironmentVariable("LOVEPLUS_BIRTHDAY_RENEWAL_OUTPUT") ??
                Path.Combine(root, "build/lover-fixed-birthday-qa-20261102/reset-journey/run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Need(!Directory.Exists(output), "Do not overwrite prior evidence."); Directory.CreateDirectory(output);
            var inputs = JsonConvert.DeserializeObject<Inputs>(File.ReadAllText(manifest));
            Need(inputs?.schema == "loveplus-birthday-completion-renewal-inputs-v1" && inputs.cases != null && inputs.cases.Length == inputs.expectedCases && inputs.expectedCases >= 7,
                "Expected the declared exact count of actual completed observations.");
            //Original code/cache identities are strict. Runtime source hashes
            //are the audit snapshot and are reported separately from live QA.
            foreach (var file in inputs.original) Verify(file);
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            picker = LovePlusLoverSleepEventResolver.LoadFromResources();
            var results = new List<object>();
            foreach (var source in inputs.cases) results.Add(Run(source));
            File.WriteAllText(Path.Combine(output, "result.json"), JsonConvert.SerializeObject(new
            {
                schema = "loveplus-birthday-completion-renewal-result-v1", passed = true, sourceManifest = Identity(manifest),
                cases = results, scope = inputs.scope,
                limits = "Ordinary Home clock observes monthly and exact reset-boundary dates with disk Save/TryLoad. Explicit QA clock observations, no year of daily player actions, long-save stress, second event END or device proof."
            }, Formatting.Indented));
            Debug.Log("LOVEPLUS_BIRTHDAY_COMPLETION_RENEWAL_OK cases=" + results.Count + " ordinary-monthly-and-boundary-clock/full-original-directory/save-reload; " + output);
        }

        private static object Run(Source source)
        {
            Verify(source.source); Verify(source.common); Verify(source.evidence); Verify(source.report);
            var directory = Path.Combine(output, source.id); Directory.CreateDirectory(directory);
            var saves = Path.Combine(directory, "saves"); Directory.CreateDirectory(saves);
            //Byte copies only. Never use a fixture to set the original completion
            //flag, Profile date or current clock on these real END observations.
            File.Copy(Resolve(source.source.path), Path.Combine(saves, "save01.json"));
            File.Copy(Resolve(source.common.path), Path.Combine(saves, "common-band-settings.json"));
            var now = Parse(source.sourceClock);
            var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saves), "save01", () => now);
            Need(persistent.TryLoad() && !persistent.HasScheduledEventCheckpoint &&
                persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                "Source was not a real saved completed Home boundary: " + source.id);
            Need(persistent.Progression.LoverMode.GirlId == source.girl && persistent.Progression.LoverMode.CharacterType == source.raw &&
                persistent.StoryMode.LoverCurrentDay.ObservedAt == now && persistent.StoryMode.LoverCurrentDay.IsEmpty,
                "Source identity, time, personality or empty real plan differs.");
            Need(ReadSavedBit(persistent.ScenarioState, source.completionFlag) == 1, "Source has no actual completion writer.");
            var originalDiary = JsonConvert.SerializeObject(persistent.StoryMode.LoverDiary.Current.CaptureSnapshot());
            var rewards = RewardFingerprint(persistent);
            var friendDate = JsonConvert.SerializeObject(Capture(persistent).progression.calendar);
            var application = new LovePlusApplicationClockState();
            var steps = new List<object>(); var milestones = new List<object>();
            var beforeBoundary = Parse(source.resetBoundary).AddDays(-1).Date + now.TimeOfDay;
            var boundary = Parse(source.resetBoundary).Date + now.TimeOfDay;
            var next = Parse(source.nextCelebration);
            Need(now < beforeBoundary && boundary < next, "Reset sequence is not strictly forward.");
            Probe(persistent, source, now, false, directory, "completed-same-day", milestones);
            var first = now.AddDays(1);
            var targets = new SortedSet<DateTime> { first, beforeBoundary, boundary, next };
            for (var month = 1; now.AddMonths(month) < next; month++) targets.Add(now.AddMonths(month));
            foreach (var target in targets)
            {
                var previous = now; now = target;
                var host = NewHost(persistent);
                var resolver = new LovePlusLoverScheduleEventResolver(picker);
                var fashion = new LovePlusLoverHomeFashionState((uint)source.girl);
                host.ObserveLoverClock(now,
                    (progression, state, day, slot, execution, recent) => resolver.ResolveAction(
                        progression, state, day, slot, execution, now, persistent.StoryMode.Profile, recent),
                    fashion, application);
                Need(host.LoverCurrentDay.ObservedAt == now && host.LoverCurrentDay.Date == now.Date &&
                    persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                    "Ordinary clock did not publish its target.");
                var flag = ReadSavedBit(persistent.ScenarioState, source.completionFlag);
                Need(flag == (now.Date < boundary.Date ? 1u : 0u), "Completion reset occurred at the wrong original boundary.");
                Need(JsonConvert.SerializeObject(Capture(persistent).progression.calendar) == friendDate,
                    "Ordinary RTC clock advanced the independent Friend day.");
                Need(RewardFingerprint(persistent) == rewards, "Calendar reset altered original inventory/gift history.");
                Need(JsonConvert.SerializeObject(persistent.StoryMode.LoverDiary.FindArchivedDay(Parse(source.sourceClock))) == originalDiary,
                    "Clock observation lost or rewrote the actual completed original Diary.");
                var beforeRepeatedClock = FullFingerprint(persistent);
                host.ObserveLoverClock(now, null, fashion, application);
                Need(beforeRepeatedClock == FullFingerprint(persistent), "Same clock repeated RNG or state writes.");
                persistent.Save(SaveStamp);
                var expected = FullFingerprint(persistent);
                Need(persistent.TryLoad() && FullFingerprint(persistent) == expected && !persistent.HasScheduledEventCheckpoint,
                    "Ordinary daily save/reload changed the completed root owners.");
                steps.Add(new { previous, target = now, completionFlag = flag,
                    elapsed = persistent.StoryMode.LoverCurrentDay.ElapsedDays,
                    rawPersonality = persistent.Progression.LoverMode.CharacterType,
                    feeling = persistent.Progression.LoverMode.Feeling,
                    completeFingerprintSha256 = HashText(expected), save = Identity(Path.Combine(saves, "save01.json")) });
                if (now.Date == first.Date)
                    Probe(persistent, source, now, false, directory, "completed-plus-one-day", milestones);
                if (now.Date == beforeBoundary.Date)
                    Probe(persistent, source, now, false, directory, "before-original-reset", milestones);
                if (now.Date == boundary.Date)
                    Probe(persistent, source, now, false, directory, "original-reset-published", milestones);
            }
            Probe(persistent, source, next, true, directory, "next-year-original-qualification", milestones);
            File.WriteAllText(Path.Combine(directory, "clock-observations.json"), JsonConvert.SerializeObject(steps, Formatting.Indented));
            Verify(source.source); Verify(source.common); Verify(source.evidence); Verify(source.report);
            return new { source.id, source.kind, source.girl, source.raw, source.source, source.common,
                source.resetBoundary, source.nextCelebration, ordinaryObservations = steps.Count,
                elapsedCalendarDays = (next.Date - Parse(source.sourceClock).Date).Days, milestones,
                originalRewardFingerprint = HashText(rewards), clockObservations = Identity(Path.Combine(directory, "clock-observations.json")),
                finalSave = Identity(Path.Combine(saves, "save01.json")), secondRootEndExecuted = false };
        }

        private static void Probe(LovePlusPersistentSession live, Source source, DateTime now, bool requireRenewed,
            string directory, string label, List<object> observations)
        {
            var before = FullFingerprint(live);
            var captured = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, 1, SaveStamp, live.StoryMode);
            var loaded = LovePlusSaveCodec.Restore(captured); //All query writes stay private.
            var progression = loaded.Progression; var state = loaded.ScenarioState; var day = loaded.StoryMode.LoverCurrentDay;
            var profile = loaded.StoryMode.Profile;
            var calendar = new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, source.girl);
            Func<DateTime, ScenarioGameState, LovePlusLoverDreamConditionContext> conditions = (time, query) =>
                Conditions(progression, loaded.StoryMode, time, query);
            var context = conditions(now, state);
            var rtc = LovePlusLoverHomeInterruptResolver.Resolve(state, now, 0x38, 0, picker, context.Evaluate,
                count => (int)state.NextRandom((uint)count));
            var rootBase = ulong.Parse(source.rootBase, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var lateRoot = ulong.Parse(source.lateRoot, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (requireRenewed)
                Need(rtc != null && (rtc.Token & 0xffffffffff000000UL) == rootBase,
                    "Next-year full original RTC graph did not restore the original celebration family; actual=" + rtc?.Token.ToString("x16"));
            else if (label == "completed-same-day")
                Need(rtc == null || (rtc.Token & 0xffffffffff000000UL) != rootBase,
                    "Completed celebration repeated on the same day.");
            var forced = new LovePlusLoverScheduleEventResolver(picker);
            var directoryRows = LovePlusLoverScheduleDirectory.Build(day.Date, calendar.ScheduleDayKind(day.Date),
                progression.LoverMode.Appointments, day.Plan.IsSelectionLocked,
                slot => new LovePlusLoverScheduleCandidate(day.Plan.Record(slot).Category, day.Plan.Record(slot).Event),
                (slot, time) =>
                {
                    var query = ScenarioGameState.FromSnapshot(state.CaptureSnapshot()); var condition = conditions(time, query);
                    return forced.ResolveForced(time, condition.Evaluate, null, count => (int)query.NextRandom((uint)count), query.ReadBitFlag);
                },
                (slot, time, subtype) =>
                {
                    var query = ScenarioGameState.FromSnapshot(state.CaptureSnapshot()); var condition = conditions(time, query);
                    return forced.ResolveOptional(time, subtype, condition.Evaluate, null, count => (int)query.NextRandom((uint)count), query.ReadBitFlag);
                }, calendar.TryIsDay(day.Date, 141, out var sports) ? sports : throw new NotSupportedException("Calendar141 unknown."),
                calendar.SchoolCalendarClass(day.Date));
            //Evaluate the complete original girl fixed query before the common
            //priority winner can hide an otherwise eligible belated branch.
            var lateState = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            var lateTime = LovePlusLoverScheduleDirectory.SlotTime(day.Date, 3);
            var fixedContext = conditions(lateTime, lateState);
            var fixedMatches = database.Evaluate(new[] { 0x6e4a522au, 0xa88797c7u, 0x05647f57u }[source.girl],
                fixedContext.Evaluate, readResultFlag: lateState.ReadBitFlag).ToArray();
            if (label == "completed-plus-one-day")
                Need(!fixedMatches.Any(value => value.Token == lateRoot), "Actual completed flag failed to block belated SINF.");
            //Also exercise the public RTC transaction on an independent copy.
            //No script starts and its selected state is never saved or merged.
            var launchCopy = LovePlusSaveCodec.Restore(captured);
            var trial = new LovePlusStoryModeSession(launchCopy.Progression, launchCopy.ScenarioState,
                launchCopy.StoryMode, LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
            var launched = trial.TryBeginLoverHomeInterrupt(now, query =>
                LovePlusLoverHomeInterruptResolver.Resolve(query, now, 0x38, 0, picker, Conditions(launchCopy.Progression, launchCopy.StoryMode, now, query).Evaluate,
                    count => (int)query.NextRandom((uint)count)));
            if (requireRenewed) Need(launched != null && (launched.Token & 0xffffffffff000000UL) == rootBase,
                "Public Home RTC transaction lost the renewed root family.");
            Need(before == FullFingerprint(live), "Private full-directory/RTC probe changed the live completed save.");
            var snapshotPath = Path.Combine(directory, label + ".json");
            File.WriteAllText(snapshotPath, LovePlusSaveCodec.Serialize(captured));
            observations.Add(new { label, clock = now, completion = ReadSavedBit(live.ScenarioState, source.completionFlag),
                rtc = rtc == null ? null : new { rtc.Type, rtc.Subtype, token = rtc.Token.ToString("x16") },
                actualLaunch = launched?.Token.ToString("x16"),
                fixedMatches = fixedMatches.Select(value => new { value.Index, value.NativeIdentity, value.Priority, token = value.Token.ToString("x16") }).ToArray(),
                directory = directoryRows.Select((rows, slot) => new { slot, rows = rows.Select(row => new
                    { row.Category, token = row.Event?.Token.ToString("x16"), subtype = row.Event?.Subtype }).ToArray() }).ToArray(),
                snapshot = Identity(snapshotPath) });
        }

        private static LovePlusStoryModeSession NewHost(LovePlusPersistentSession persistent) =>
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
        private static uint ReadSavedBit(ScenarioGameState state, uint id)
        {
            var values = state.CaptureSnapshot().bit_flags.Where(value => value.id == id).ToArray();
            Need(values.Length == 1, "Original completion record is missing, not known0."); return values[0].value;
        }
        private static string RewardFingerprint(LovePlusPersistentSession persistent) => JsonConvert.SerializeObject(new
        {
            inventory = persistent.Progression.LoverMode.Inventory,
            giftHistory = persistent.ScenarioState.CaptureSnapshot().native_values.Where(value =>
                value.id >= 0x4c470000u && value.id <= 0x4c470031u || value.id >= 0x4c520000u && value.id <= 0x4c5200cbu).ToArray()
        });
        private static LovePlusSaveDocument Capture(LovePlusPersistentSession persistent) =>
            LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, SaveStamp, persistent.StoryMode);
        private static string FullFingerprint(LovePlusPersistentSession persistent) => JsonConvert.SerializeObject(new
        { save = Capture(persistent), band = persistent.ScenarioState.SharedBandSettings?.Capture() });
        private static LovePlusLoverDreamConditionContext Conditions(LovePlusProgressionState progression,
            LovePlusStoryModeState story, DateTime time, ScenarioGameState query)
        {
            var profile = story.Profile;
            var calendar = new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, progression.LoverMode.GirlId);
            var weather = LovePlusLoverWeatherResolver.TryApply(query, time, calendar.ForcedSunny(time));
            var input = new LovePlusLoverDreamProgressionInput(progression, time,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                scenarioState: query, playerProfile: profile, weatherAvailable: weather,
                currentDay: story.LoverCurrentDay, calendarEnabled: true)
            { NativeClockTime = story.LoverCurrentDay.ObservedAt, IsFriendContext = false,
                IgnoreFixedStudySessionCapacity = true, StorageTaskPresent = true, StorageTaskError = 0 };
            return new LovePlusLoverDreamConditionContext(query, input);
        }
        private static string Resolve(string path) => Path.GetFullPath(Path.Combine(root, path));
        private static DateTime Parse(string text) => DateTime.SpecifyKind(DateTime.Parse(text,
            CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind), DateTimeKind.Unspecified);
        private static string HashText(string text) { using (var sha = SHA256.Create()) return Hash(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))); }
        private static string Hash(byte[] value) => BitConverter.ToString(value).Replace("-", "").ToLowerInvariant();
        private static object Identity(string path)
        { using (var file = File.OpenRead(path)) using (var sha = SHA256.Create()) return new { path, bytes = file.Length, sha256 = Hash(sha.ComputeHash(file)) }; }
        private static void Verify(FileIdentity value)
        {
            var path = Resolve(value.path); Need(new FileInfo(path).Length == value.bytes, "Source size changed: " + value.path);
            using (var file = File.OpenRead(path)) using (var sha = SHA256.Create())
                Need(Hash(sha.ComputeHash(file)) == value.sha256, "Source SHA changed: " + value.path);
        }
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
#endif
