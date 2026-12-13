using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDeferredLiveSmokeTest
    {
        // An explicit completed-relationship fixture is the starting boundary.
        // All later ability/feeling/history changes belong to normal settlement.
        public static void RunObentoCultivationFromCommandLine()
        {
            var root = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_CULTIVATION_OUTPUT") ??
                throw new InvalidOperationException("A new cultivation output is required."));
            Need(!Directory.Exists(root), "Cultivation evidence must use a new directory.");
            var continuation = Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_CULTIVATION_CONTINUE");
            var throughInput = Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_CULTIVATION_THROUGH");
            var through = string.IsNullOrEmpty(throughInput) ? (DateTime?)null : DateTime.ParseExact(throughInput, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var contact = Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_CULTIVATION_CONTACT") == "1";
            var onlyGirl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_CULTIVATION_GIRL"), out var requestedGirl) ? requestedGirl : -1;
            Need(onlyGirl >= -1 && onlyGirl <= 2 && (string.IsNullOrEmpty(continuation) || onlyGirl >= 0), "A continued source requires its actual girl.");
            for (var girl = 0; girl < 3; girl++)
            {
                if (onlyGirl >= 0 && girl != onlyGirl) continue;
                var directory = Path.Combine(root, "girl-" + girl);
                if (string.IsNullOrEmpty(continuation))
                    Generate(directory, girl, sourceClock: new DateTime(2027, 6, 26, 9, 0, 0), ignoreStudyCapacity: false);
                else
                {
                    Directory.CreateDirectory(directory);
                    File.Copy(continuation, Path.Combine(directory, "save01.json"));
                    var common = Path.Combine(Path.GetDirectoryName(continuation), "common-band-settings.json");
                    if (File.Exists(common)) File.Copy(common, Path.Combine(directory, Path.GetFileName(common)));
                }
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
                Need(persistent.TryLoad() && persistent.CanSave && !persistent.HasScheduledEventCheckpoint &&
                    persistent.Progression.LoverMode.GirlId == girl, "Initial cultivation save did not load at its completed Home boundary.");
                var days = new List<object>();
                var mails = new List<object>();
                var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
                for (var iteration = 0; iteration < 40; iteration++)
                {
                    var before = new LovePlusPlayerAbilityState(persistent.ScenarioState).Snapshot().ToArray();
                    if (before.All(value => value >= 252) && (!through.HasValue || persistent.StoryMode.LoverCurrentDay.Date >= through.Value)) break;
                    var observed = persistent.StoryMode.LoverCurrentDay.ObservedAt.Value;
                    if (contact && new LovePlusLoverMailFeelingClock(persistent.ScenarioState).TryDaysSinceSend(observed, out var since) && since >= 7)
                    {
                        //Same isolated transaction/publication as the real compose UI.
                        //A real outgoing record, AP cost, RNG and response queue are
                        //retained; never write the contact clock directly.
                        var mailCalendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile, persistent.Progression.ProfileConfessionDate, girl);
                        persistent.Save();
                        var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision, storyMode: persistent.StoryMode);
                        persistent.BeginEvent("lover-mail-compose");
                        var transaction = new LovePlusLoverMailComposeTransaction(baseline);
                        var id = LovePlusLoverMailComposeTransaction.Options(0, transaction.Progression, transaction.State).First();
                        bool Query(int flag) { Need(mailCalendar.TryIsDay(observed, flag, out var value), "Mail calendar unavailable."); return value; }
                        var holiday = observed.DayOfWeek == DayOfWeek.Sunday || new[] { 115, 121, 127, 111 }.Any(Query);
                        var trip = new[] { 0x01000012u, 0x02000012u, 0x03000012u }.Any(flag => persistent.ScenarioState.ReadBitFlag(flag) != 0);
                        var busy = LovePlusLoverTelephoneRules.IsCalendarBusy(LovePlusLoverTelephoneRules.TimeBandForHour(observed.Hour), Query, true, trip);
                        transaction.Send(0, id, -1, observed, holiday, busy);
                        persistent.PublishCompletedLoverMailCompose(transaction, baseline);
                        persistent.Save();
                        mails.Add(new { observed, id, sequence = transaction.Outgoing.NativeSequence,
                            cost = LovePlusLoverMailComposeTransaction.Cost(id, -1) });
                    }
                    var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                        persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
                    var day = host.LoverCurrentDay;
                    var calendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile, persistent.Progression.ProfileConfessionDate, girl);
                    var planner = new LovePlusLoverSchedulePlanningSession(persistent.Progression, persistent.ScenarioState, day,
                        (state, plan) => Build(persistent, state, day, plan, calendar, resolver, false));
                    var predicted = before.ToArray();
                    for (var slot = 0; slot < 4; slot++)
                    {
                        if (day.Plan.IsSelectionLocked(slot)) continue;
                        var candidate = planner.Candidates[slot].Select((row, index) => new { row, index })
                            .Where(value => value.row.Event == null && value.row.Category >= 3 && value.row.Category <= 19)
                            .Select(value => new { value.index, effects = LovePlusLoverActionResolver.SourceEffects(new LovePlusScheduleAction(value.row.Category)) })
                            .OrderByDescending(value => Enumerable.Range(0, 4).Sum(axis => Math.Min(Math.Max(0, 252 - predicted[axis]), value.effects[axis])))
                            .FirstOrDefault();
                        if (candidate == null) continue;
                        planner.Select(slot, candidate.index);
                        for (var axis = 0; axis < 4; axis++) predicted[axis] += candidate.effects[axis];
                    }
                    var selections = Enumerable.Range(0, 4).Select(planner.Selection).ToArray();
                    Need(planner.TryCommit(null, null, out _), "Actual training plan did not commit.");
                    var date = day.Date;
                    var now = day.ObservedAt.Value.Date.AddDays(1).AddHours(9);
                    host.ObserveLoverClock(now, (p, state, current, slot, clock, recent) =>
                        resolver.ResolveAction(p, state, current, slot, clock, now, persistent.StoryMode.Profile, recent));
                    persistent.Save();
                    var completed = Path.Combine(directory, "day-" + date.ToString("yyyyMMdd") + ".json");
                    File.Copy(Path.Combine(directory, "save01.json"), completed);
                    Need(persistent.TryLoad(), "Training result did not reload.");
                    var after = new LovePlusPlayerAbilityState(persistent.ScenarioState).Snapshot().ToArray();
                    days.Add(new { date, now, before, selections, after, feeling = persistent.Progression.LoverMode.Feeling,
                        save = completed, sha256 = Hash(File.ReadAllBytes(completed)) });
                }
                var final = new LovePlusPlayerAbilityState(persistent.ScenarioState).Snapshot().ToArray();
                File.WriteAllText(Path.Combine(directory, "cultivation.json"), JsonConvert.SerializeObject(new {
                    girl, continuation, continuationSha256 = string.IsNullOrEmpty(continuation) ? null : Hash(File.ReadAllBytes(continuation)),
                    days, mails, through, final, homeClock = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode, LovePlusStoryModeDemoContent.Create()).LoverCurrentDay.ObservedAt,
                    feeling = persistent.Progression.LoverMode.Feeling,
                    map204 = LovePlusFriendSpotHistory.ReadLevel(persistent.ScenarioState, 204),
                    sourceSha256 = Hash(File.ReadAllBytes(Path.Combine(directory, "save01.json"))),
                    scope = "Explicit post-guide relationship, or continued completed save; legal directory selections, grades, RNG, clock settlement, optional real compose transactions and save/reload are actual. No ability, Feeling, contact-clock, obento count, TIME or packed-result injection. Computer Runtime logic only, not compose UI proof."
                }, Formatting.Indented));
                Need(final.All(value => value >= 252), "Training did not naturally reach four grade6 abilities.");
                Need(!through.HasValue || persistent.StoryMode.LoverCurrentDay.Date >= through.Value, "Training did not reach its requested observation date.");
                Debug.Log("LOVEPLUS_OBENTO_CULTIVATION_OK girl=" + girl + " days=" + days.Count + " abilities=" + string.Join(",", final));
            }
        }

        public static void RunObentoCooldownFromCommandLine()
        {
            var source = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_COOLDOWN_SOURCE") ?? throw new InvalidOperationException("Actual completed obento source is required."));
            var output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_COOLDOWN_OUTPUT") ?? throw new InvalidOperationException("A new cooldown output is required."));
            var mainText = Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_COOLDOWN_MAIN");
            var main = string.IsNullOrEmpty(mainText) ? 14u : uint.Parse(mainText, System.Globalization.CultureInfo.InvariantCulture);
            Need(main >= 6 && main <= 18, "Cooldown proof requires an original advanced main6..18.");
            byte?[] Counts(ScenarioGameState state) => Enumerable.Range(0, 13)
                .Select(i => state.TryReadU8Flag(0x040001f4u + (uint)i, out var value) ? (byte?)value : null).ToArray();
            Need(!Directory.Exists(output), "Use new cooldown evidence.");
            var rows = new List<object>();
            var offsets = new[] { (0, -1), (2, 23), (3, 4), (3, 5), (3, 6), (9, 23), (10, 5), (10, 6) };
            foreach (var offset in offsets)
            {
                var directory = Path.Combine(output, offset.Item1 + "-" + offset.Item2);
                Directory.CreateDirectory(directory);
                File.Copy(source, Path.Combine(directory, "save01.json"));
                var common = Path.Combine(Path.GetDirectoryName(source), "common-band-settings.json");
                if (File.Exists(common)) File.Copy(common, Path.Combine(directory, Path.GetFileName(common)));
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
                Need(persistent.TryLoad() && persistent.CanSave, "Actual cooldown source did not load.");
                Need(persistent.ScenarioState.ReadU8Flag(0x040001eeu + main) == 1, "Cooldown proof requires the requested actual first acquisition.");
                var counts = Counts(persistent.ScenarioState);
                var observed = persistent.StoryMode.LoverCurrentDay.ObservedAt.Value;
                var target = offset.Item1 == 0 ? observed : observed.Date.AddDays(offset.Item1).AddHours(offset.Item2);
                var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
                var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
                host.ObserveLoverClock(target, (p, state, current, slot, clock, recent) => resolver.ResolveAction(p, state, current, slot, clock, target, persistent.StoryMode.Profile, recent));
                persistent.Save(); Need(persistent.TryLoad(), "Observed cooldown did not reload.");
                var elapsed = persistent.StoryMode.LoverCurrentDay.ElapsedDays;
                var date = LovePlusFriendTimeFlags.IsEnabled(persistent.ScenarioState, 0x04000008, elapsed, target.Hour, 0);
                var home = LovePlusFriendTimeFlags.IsEnabled(persistent.ScenarioState, 0x04000007, elapsed, target.Hour, 0);
                Need(date == (offset.Item1 < 3 || offset.Item1 == 3 && offset.Item2 <= 5) &&
                    home == (offset.Item1 < 10 || offset.Item1 == 10 && offset.Item2 <= 5), "Actual 884 cooldown differs at its original hour boundary.");
                Need(Counts(persistent.ScenarioState).SequenceEqual(counts), "Clock observation changed advanced counter presence or value.");
                rows.Add(new { target, elapsed, dateCooldown = date, homeCooldown = home,
                    counts = Counts(persistent.ScenarioState),
                    saveSha256 = Hash(File.ReadAllBytes(Path.Combine(directory, "save01.json"))) });
            }
            File.WriteAllText(Path.Combine(output, "cooldown.json"), JsonConvert.SerializeObject(new { source,
                sourceSha256 = Hash(File.ReadAllBytes(source)), main, rows,
                scope = "Actual completed Date/884 save, normal Home clock observations and save/reload, read-only mode0 TIME queries. No deadline/history injection; not a second natural obento event or all13 qualification proof." }, Formatting.Indented));
            Debug.Log("LOVEPLUS_OBENTO_COOLDOWN_OK rows=" + rows.Count);
        }

        public static void RunObentoMediaSourceFromCommandLine()
        {
            var source = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_MEDIA_SOURCE") ?? throw new InvalidOperationException("Actual completed training day is required."));
            var output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_MEDIA_OUTPUT") ?? throw new InvalidOperationException("A new outing output is required."));
            Need(!Directory.Exists(output), "Use a new actual music-store source.");
            Directory.CreateDirectory(output);
            File.Copy(source, Path.Combine(output, "save01.json"));
            var common = Path.Combine(Path.GetDirectoryName(source), "common-band-settings.json");
            if (File.Exists(common)) File.Copy(common, Path.Combine(output, Path.GetFileName(common)));
            var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(output), "save01");
            Need(persistent.TryLoad() && persistent.CanSave && !persistent.HasScheduledEventCheckpoint, "Completed training source did not reload.");
            var girl = persistent.Progression.LoverMode.GirlId;
            var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
            var date = host.LoverCurrentDay.ObservedAt.Value;
            var level = LovePlusFriendSpotHistory.ReadLevel(persistent.ScenarioState, 10);
            var calendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile, persistent.Progression.ProfileConfessionDate, girl);
            Need(LovePlusLoverOutingMap.Candidates(persistent.ScenarioState, date, 0, calendar).Any(row => row.Spot == 10), "Music store must be actually selectable; never seed its map history.");
            ConfirmAndSettle(persistent, host, output, girl, date, date.Date.AddDays(1).AddHours(9),
                outing: true, media: true, ignoreStudyCapacity: false, balanceMediaAbility: true);
            Need(new LovePlusPlayerAbilityState(persistent.ScenarioState).Snapshot().All(value => value >= 252), "Actual outing plan did not retain the required six-grade abilities.");
            var path = Path.Combine(output, "receipt.json");
            var receipt = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path));
            receipt["continuedSource"] = source;
            receipt["continuedSourceSha256"] = Hash(File.ReadAllBytes(source));
            receipt["actualMusicMapLevel"] = level;
            receipt["scope"] = "Actual completed cultivation save; naturally available initial music-store map, legal outing tuple/cost and ordinary sport selections, normal offline settlement and formal reload. No map, inventory, ability, Feeling or event qualification injection. Actual live purchase is separate UI evidence.";
            File.WriteAllText(path, receipt.ToString(Formatting.Indented));
            Debug.Log("LOVEPLUS_OBENTO_MEDIA_SOURCE_OK girl=" + girl + " actualMapLevel=" + level);
        }
    }
}
