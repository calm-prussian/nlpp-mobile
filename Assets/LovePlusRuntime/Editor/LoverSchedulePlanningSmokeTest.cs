using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverSchedulePlanningSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var state = new ScenarioGameState();
            var day = LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 10, 25));
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var cancelled = new LovePlusLoverSchedulePlanningSession(progression, state, day, Directory);
            cancelled.Select(0, 1);
            Require(cancelled.TryPreview(null, null, out var preview, out var remaining) &&
                preview.Difference == 8 && remaining == 22 && !cancelled.IsCommitted,
                "Preview must quote the four-slot difference without committing.");
            Require(cancelled.TryPreview(null, null, out _, out remaining) && remaining == 22,
                "Repeated preview charged Active twice.");
            Require(day.IsEmpty && progression.PlayerActive.Current == 30 &&
                JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Cancelled preview published state.");
            var transaction = new LovePlusLoverSchedulePlanningSession(progression, state, day, Directory);
            Require(transaction.TryCommit(null, null, out var result) && result.Difference == 8,
                "Four original ordinary actions did not cost eight.");
            Require(progression.PlayerActive.Current == 22 && Enumerable.Range(0, 4).All(slot => day.Category(slot) == 3),
                "Committed plan/Active disagree.");
            Require(JsonConvert.SerializeObject(state.CaptureSnapshot()) != before, "Confirmed picker RNG was lost.");
            Reject(() => transaction.TryCommit(null, null, out _));
            var roundTrip = LovePlusLoverDayState.Restore(JsonConvert.DeserializeObject<LovePlusLoverDaySnapshot>(
                JsonConvert.SerializeObject(day.CaptureSnapshot())));
            Require(roundTrip.Plan != null && roundTrip.Category(0) == 3 && roundTrip.Grade(0) == 5,
                "Plan did not survive save JSON.");
            var repeated = new LovePlusLoverSchedulePlanningSession(progression, state, day, Directory);
            Require(repeated.TryPreview(null, null, out preview, out remaining) &&
                preview.Difference == 0 && remaining == 22,
                "Unchanged plan preview must not quote its total cost as a new charge.");
            Require(repeated.TryCommit(null, null, out result) && result.Difference == 0 && progression.PlayerActive.Current == 22,
                "Repeated plan charged twice.");
            var conflict = new LovePlusLoverSchedulePlanningSession(progression, state, day, Directory);
            progression.PlayerActive.Add(-1);
            Reject(() => conflict.TryCommit(null, null, out _));
            Require(progression.PlayerActive.Current == 21, "Conflict overwrote live state.");
            var snapshot = day.CaptureSnapshot();
            snapshot.plan = null;
            var legacy = LovePlusLoverDayState.Restore(snapshot);
            Require(legacy.Plan == null && legacy.Category(0) == 3, "Legacy plan was fabricated.");
            var invalid = day.CaptureSnapshot(); invalid.categories[0] = 4;
            try { LovePlusLoverDayState.Restore(invalid); throw new Exception("Inconsistent plan was accepted."); }
            catch (FormatException) { }
            var poor = LovePlusLoverDayState.CreateFreshClock(day.Date);
            progression.PlayerActive.Add(-99);
            var denied = new LovePlusLoverSchedulePlanningSession(progression, state, poor, Directory);
            before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Require(!denied.TryPreview(null, null, out preview, out remaining) &&
                preview.Status == LovePlusLoverSchedulePlanApplyStatus.InsufficientActive && remaining == -8,
                "An unaffordable draft should still show its signed deficit.");
            Require(!denied.TryCommit(null, null, out result) &&
                result.Status == LovePlusLoverSchedulePlanApplyStatus.InsufficientActive && poor.IsEmpty &&
                JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Unaffordable plan partially committed.");
            VerifyOutingForecast(progression, day.Date);
            VerifyLegacyOutingMap(day.Date);
            VerifyIncrementalPreparation();
            Debug.Log("LOVEPLUS_LOVER_PLANNING_OK cancel/confirm/repeat/conflict/JSON/legacy/insufficient");
        }

        private static void VerifyOutingForecast(LovePlusProgressionState progression, DateTime date)
        {
            var state = new ScenarioGameState();
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var axis = 0; axis < LovePlusPlayerAbilityState.AbilityCount; axis++)
                abilities.Set(axis, 128);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            progression.PlayerActive.Add(30);
            var planner = new LovePlusLoverSchedulePlanningSession(progression, state,
                LovePlusLoverDayState.CreateFreshClock(date), (draft, plan) =>
                {
                    var rows = Directory(draft, plan);
                    rows[0] = new[] { new LovePlusLoverScheduleCandidate(3), new LovePlusLoverScheduleCandidate(2) };
                    return rows;
                });
            var draftBefore = JsonConvert.SerializeObject(planner.State.CaptureSnapshot());
            planner.Select(0, 1);
            Require(planner.NeedsOutingDestination && planner.TryPreview(null, null, out var pending, out var remaining) &&
                pending.Difference == 6 && remaining == progression.PlayerActive.Effective - 6,
                "An unresolved outing should quote zero Active in preview.");
            Require(!planner.TryCommit(null, null, out var rejected) &&
                rejected.Status == LovePlusLoverSchedulePlanApplyStatus.MissingMapCost,
                "An unresolved outing must not commit.");
            Require(planner.PreviewAbilityDeltas().SequenceEqual(new[] { 0, 67, 0, 0 }),
                "An outing without a destination must not predict a location's effects.");
            planner.Select(0, 1, 7, 0);
            Require(!planner.NeedsOutingDestination && planner.TryPreview(new int?[] { 3, null, null, null },
                null, out var selected, out remaining) && selected.Difference == 9 &&
                remaining == progression.PlayerActive.Effective - 9,
                "The confirmed destination should update only the quoted Active before commit.");
            Require(planner.PreviewAbilityDeltas().SequenceEqual(new[] { -24, 67, 30, 0 }),
                "RTM preview must use the selected outing's signed effects in slot order.");
            Require(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before &&
                JsonConvert.SerializeObject(planner.State.CaptureSnapshot()) == draftBefore,
                "Forecasting an outing changed an ability or RNG owner.");
        }

        private static void VerifyIncrementalPreparation()
        {
            // Pure fixture; UI yielding/cancellation is checked by Play Mode.
            Task.Run(async () =>
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                var live = new ScenarioGameState();
                var day = LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 10, 25));
                var before = JsonConvert.SerializeObject(live.CaptureSnapshot());
                var immediate = new LovePlusLoverSchedulePlanningSession(progression, live, day, Directory);
                var prepared = await LovePlusLoverSchedulePlanningSession.CreateIncrementallyAsync(
                    progression, live, day, (draft, plan) => Directory(draft, plan));
                Require(JsonConvert.SerializeObject(immediate.State.CaptureSnapshot()) ==
                    JsonConvert.SerializeObject(prepared.State.CaptureSnapshot()) &&
                    immediate.Candidates.SelectMany(rows => rows.Select(row => row.Category)).SequenceEqual(
                        prepared.Candidates.SelectMany(rows => rows.Select(row => row.Category))),
                    "Incremental preparation changed candidate order/private RNG.");
                using var cancellation = new CancellationTokenSource();
                var read = 0;
                IEnumerable<IReadOnlyList<LovePlusLoverScheduleCandidate>> Cancelled(ScenarioGameState draft,
                    LovePlusLoverSchedulePlanState plan)
                {
                    foreach (var row in Directory(draft, plan))
                    { read++; cancellation.Cancel(); yield return row; }
                }
                try
                {
                    await LovePlusLoverSchedulePlanningSession.CreateIncrementallyAsync(
                        progression, live, day, Cancelled, cancellation.Token);
                    throw new InvalidOperationException("Cancelled preparation returned a usable planner.");
                }
                catch (OperationCanceledException) { }
                Require(read == 1 && JsonConvert.SerializeObject(live.CaptureSnapshot()) == before &&
                    day.IsEmpty && progression.PlayerActive.Current == 30,
                    "Cancelled preparation continued querying or published its private draft.");
                Require(prepared.TryCommit(null, null, out var result) && result.Difference == 8 &&
                    progression.PlayerActive.Current == 22,
                    "Asynchronous plan no longer uses the original commit boundary.");
            }).GetAwaiter().GetResult();
        }

        private static IReadOnlyList<LovePlusLoverScheduleCandidate>[] Directory(
            ScenarioGameState state, LovePlusLoverSchedulePlanState plan)
        {
            state.NextRandom(100);
            return Enumerable.Range(0, 4).Select(slot => (IReadOnlyList<LovePlusLoverScheduleCandidate>)
                new[] { new LovePlusLoverScheduleCandidate(3), new LovePlusLoverScheduleCandidate(4) }).ToArray();
        }

        private static void VerifyLegacyOutingMap(DateTime date)
        {
            const uint firstRecord = 0xa5f60100, firstCount = 0xa5f61000, cooldown = 0xa5f61fff;
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var state = new ScenarioGameState();
            state.WriteNativeValue(firstRecord, 0x0f21); // Existing experience differs from the original baseline.
            state.WriteNativeValue(firstRecord + 2, 0); // An existing locked row, not a missing row.
            state.WriteNativeValue(firstCount + 10, 0); // Original count is nonzero here.
            state.WriteNativeValue(cooldown, 12);
            var existing = state.SnapshotNativeValues();
            var defaults = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(defaults);
            var day = LovePlusLoverDayState.CreateFreshClock(date);
            var ordinary = new LovePlusLoverSchedulePlanningSession(progression, state, day, Directory);
            var preview = ordinary.CreateOutingMapPreview();
            Require(MapMatches(preview) && MapKeysStillMissing(), "Legacy map preview changed an existing or live record.");
            Require(ordinary.TryCommit(null, null, out _) && MapKeysStillMissing(),
                "Confirming a plan without an outing published the legacy map baseline.");

            var outing = new LovePlusLoverSchedulePlanningSession(progression, state, day, (draft, plan) =>
            {
                var rows = Directory(draft, plan);
                rows[0] = new[] { new LovePlusLoverScheduleCandidate(3), new LovePlusLoverScheduleCandidate(2) };
                return rows;
            });
            var choice = LovePlusLoverOutingMap.Catalogue.Single(row => row.Spot == 9);
            outing.Select(0, 1, choice.Variant, choice.Extra);
            var costs = new int?[] { choice.Cost, null, null, null };
            Require(outing.TryPreview(costs, null, out _, out _) && MapKeysStillMissing(),
                "Selecting a valid destination or previewing its cost published the legacy map baseline.");
            Require(outing.TryCommit(costs, null, out _) && MapMatches(state),
                "Final outing confirmation did not fill only missing map values.");

            bool MapKeysStillMissing() => !state.TryReadNativeValue(firstRecord + 1, out _) &&
                !state.TryReadNativeValue(firstCount, out _);
            bool MapMatches(ScenarioGameState target) => defaults.SnapshotNativeValues().All(entry =>
                target.TryReadNativeValue(entry.Key, out var value) &&
                value == (existing.TryGetValue(entry.Key, out var saved) ? saved : entry.Value));
        }
        private static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Invalid plan transaction accepted.");
        }
        private static void Require(bool value, string detail)
        { if (!value) throw new InvalidOperationException(detail); }
    }
}
