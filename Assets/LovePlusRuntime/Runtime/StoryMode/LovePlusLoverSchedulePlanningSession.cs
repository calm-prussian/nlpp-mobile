using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>A private directory/selection transaction. Previewing original
    /// conditions can consume RNG, but cancellation never publishes it or charges
    /// Active. A confirmed plan is committed against all of its original owners.</summary>
    public sealed class LovePlusLoverSchedulePlanningSession
    {
        private static readonly Unity.Profiling.ProfilerMarker PreparationMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Schedule.PrepareSlot");
        private readonly LovePlusProgressionState progression;
        private readonly ScenarioGameState live;
        private readonly LovePlusLoverDayState day;
        private readonly (ulong Low, ulong High, long Length) stateBaseline, dayBaseline, activeBaseline, appointmentBaseline;
        private readonly LovePlusLoverSchedulePlanState plan;
        private readonly LovePlusPlayerActiveState active;
        private readonly LovePlusScheduleAction[] selections = new LovePlusScheduleAction[4];
        private readonly LovePlusScheduleAction[] outingSelections = new LovePlusScheduleAction[4];
        private readonly LovePlusLoverScheduleEvent[] events = new LovePlusLoverScheduleEvent[4];
        public ScenarioGameState State { get; }
        public IReadOnlyList<LovePlusLoverScheduleCandidate>[] Candidates { get; private set; }
        public bool IsCommitted { get; private set; }
        public bool NeedsOutingDestination => selections.Any(LovePlusLoverOutingMap.NeedsDestination);

        public LovePlusLoverSchedulePlanningSession(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusLoverDayState day,
            Func<ScenarioGameState, LovePlusLoverSchedulePlanState,
                IReadOnlyList<LovePlusLoverScheduleCandidate>[]> buildDirectory)
            : this(progression, state, day)
        {
            if (buildDirectory == null) throw new ArgumentNullException(nameof(buildDirectory));
            InitializeCandidates(buildDirectory(State, plan));
        }

        public static async Task<LovePlusLoverSchedulePlanningSession> CreateIncrementallyAsync(
            LovePlusProgressionState progression, ScenarioGameState state, LovePlusLoverDayState day,
            Func<ScenarioGameState, LovePlusLoverSchedulePlanState,
                IEnumerable<IReadOnlyList<LovePlusLoverScheduleCandidate>>> buildDirectory,
            CancellationToken cancellation = default)
        {
            if (buildDirectory == null) throw new ArgumentNullException(nameof(buildDirectory));
            cancellation.ThrowIfCancellationRequested();
            var session = new LovePlusLoverSchedulePlanningSession(progression, state, day);
            var rows = new List<IReadOnlyList<LovePlusLoverScheduleCandidate>>();
            using (var slots = buildDirectory(session.State, session.plan).GetEnumerator())
                while (true)
                {
                    cancellation.ThrowIfCancellationRequested();
                    bool more;
                    using (PreparationMarker.Auto())
                        more = slots.MoveNext();
                    if (!more) break;
                    rows.Add(slots.Current);
                    await Task.Yield();
                }
            cancellation.ThrowIfCancellationRequested();
            session.InitializeCandidates(rows.ToArray());
            return session;
        }

        private LovePlusLoverSchedulePlanningSession(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusLoverDayState day)
        {
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            live = state ?? throw new ArgumentNullException(nameof(state));
            this.day = day ?? throw new ArgumentNullException(nameof(day));
            if (!progression.LoverMode.IsActive || day.Plan == null || progression.PlayerActive == null)
                throw new NotSupportedException("Original Lover plan and Active owners are required.");
            var stateSnap = state.CaptureSnapshot();
            stateBaseline = LovePlusPersistentSession.ComputeSnapshotFingerprint(stateSnap);
            dayBaseline = LovePlusPersistentSession.ComputeSnapshotFingerprint(day.CaptureSnapshot());
            activeBaseline = LovePlusPersistentSession.ComputeSnapshotFingerprint(progression.PlayerActive.CaptureSnapshot());
            appointmentBaseline = LovePlusPersistentSession.ComputeSnapshotFingerprint(progression.LoverMode.Appointments?.CaptureSnapshot());
            State = ScenarioGameState.FromSnapshot(stateSnap);
            plan = LovePlusLoverSchedulePlanState.Restore(day.Plan.CaptureSnapshot());
            active = progression.PlayerActive.Copy();
        }

        private void InitializeCandidates(IReadOnlyList<LovePlusLoverScheduleCandidate>[] candidates)
        {
            Candidates = candidates;
            if (Candidates?.Length != 4 || Candidates.Any(rows => rows == null || rows.Count == 0))
                throw new InvalidOperationException("The original directory did not produce four nonempty slots.");
            for (var slot = 0; slot < 4; slot++)
            {
                var old = plan.Record(slot);
                // Retain the saved selection when present. The original UI
                // defaults to the first row, with unselected35..37 preferred.
                var selected = Candidates[slot].FirstOrDefault(row => row.Category == old.Category);
                if (selected == null)
                    selected = Candidates[slot].LastOrDefault(row => row.Category >= 35 && row.Category <= 37)
                        ?? Candidates[slot][0];
                selections[slot] = selected.Category == old.Category ? old.Action : new LovePlusScheduleAction(selected.Category);
                if (old.Category == 2)
                    outingSelections[slot] = old.Action;
                events[slot] = selected.Event;
            }
        }

        public LovePlusScheduleAction Selection(int slot) => selections[RequireSlot(slot)].Copy();

        public bool IsSlotLocked(int slot)
        {
            RequireSlot(slot);
            if (plan.IsSelectionLocked(slot)) return true;
            return TryGetExecutedDateSlot(out var executedSlot, out _) && executedSlot == slot;
        }

        private bool TryGetExecutedDateSlot(out int executedSlot, out byte executedCategory)
        {
            executedSlot = -1;
            executedCategory = 0;
            var appointments = progression.LoverMode.Appointments;
            return appointments != null &&
                appointments.TryGetExecutedMainDateAction(day.Date, out executedSlot, out executedCategory);
        }

        public ScenarioGameState CreateOutingMapPreview() => LovePlusSharedMapState.CreateLegacyPreview(State);

        public int[] PreviewAbilityDeltas()
        {
            var current = new LovePlusPlayerAbilityState(State).Snapshot();
            var scratch = new ScenarioGameState();
            var projected = new LovePlusPlayerAbilityState(scratch);
            for (var axis = 0; axis < current.Length; axis++)
            {
                projected.Set(axis, current[axis]);
                for (var flag = 0; flag < 2; flag++)
                {
                    var key = LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(axis, flag);
                    scratch.WriteNativeValue(key, State.ReadNativeValue(key));
                }
            }

            // 6d2480..6d24fc decodes each RTM category/variant/extra and
            // applies its raw effects in slot order, without grade or RNG.
            for (var slot = 0; slot < selections.Length; slot++)
            {
                var action = selections[slot];
                if (plan.Record(slot).EventProcessed != 0 || !LovePlusLoverActionResolver.Supports(action))
                    continue;
                var effects = LovePlusLoverActionResolver.SourceEffects(action);
                for (var axis = 0; axis < current.Length; axis++)
                    LovePlusOriginalAbilityEffectResolver.ApplyEffect(projected, scratch, axis, effects[axis]);
            }

            for (var axis = 0; axis < current.Length; axis++)
                current[axis] = projected.Get(axis) - current[axis];
            return current;
        }

        // Run the same native cost/lock validation as confirmation against copies.
        // Preview must never spend Active, publish directory RNG, or lock the plan.
        public bool TryPreview(int?[] newMapCosts, int?[] oldMapCosts,
            out LovePlusLoverSchedulePlanApplyResult result, out int remainingActive)
        {
            if (TryGetExecutedDateSlot(out var executedSlot, out var executedCategory) &&
                (selections[executedSlot] == null || selections[executedSlot].Category != executedCategory ||
                 selections[executedSlot].Variant != 0 || selections[executedSlot].Extra != 0))
            {
                result = new LovePlusLoverSchedulePlanApplyResult(LovePlusLoverSchedulePlanApplyStatus.SelectionLocked);
                remainingActive = active.Effective;
                return false;
            }
            var previewPlan = LovePlusLoverSchedulePlanState.Restore(plan.CaptureSnapshot());
            var previewActive = active.Copy();
            var valid = previewPlan.TryApplySelection(selections, previewActive,
                newMapCosts, oldMapCosts, out result, events, preview: true);
            // 6d39dc quotes old-new, then 2bfe88..2bff2c adds it to
            // Effective, caps refunds at Maximum and displays a signed deficit.
            remainingActive = valid || result.Status == LovePlusLoverSchedulePlanApplyStatus.InsufficientActive
                ? Math.Min(active.Maximum, active.Effective - result.Difference) : active.Effective;
            return valid;
        }

        public void Select(int slot, int candidateIndex, ushort variant = 0, ushort extra = 0)
        {
            if (IsCommitted) throw new InvalidOperationException("The plan is already committed.");
            RequireSlot(slot);
            if (candidateIndex < 0 || candidateIndex >= Candidates[slot].Count)
                throw new ArgumentOutOfRangeException(nameof(candidateIndex));
            var candidate = Candidates[slot][candidateIndex];
            var selected = new LovePlusScheduleAction(candidate.Category, variant, extra);
            var old = plan.Record(slot);
            if (plan.IsSelectionLocked(slot) && (old.Category != selected.Category ||
                old.Variant != variant || old.Extra != extra))
                throw new InvalidOperationException("This original action is locked.");
            if (TryGetExecutedDateSlot(out var executedSlot, out var executedCategory) &&
                executedSlot == slot && (selected.Category != executedCategory || variant != 0 || extra != 0))
                throw new InvalidOperationException("This original action is locked.");
            selections[slot] = selected;
            events[slot] = candidate.Event;
            if (candidate.Category == 2)
                outingSelections[slot] = selected;
        }

        public void CycleTo(int slot, int candidateIndex)
        {
            var rows = Candidates[RequireSlot(slot)];
            if (candidateIndex < 0 || candidateIndex >= rows.Count)
                throw new ArgumentOutOfRangeException(nameof(candidateIndex));
            var previousOuting = rows[candidateIndex].Category == 2 ? outingSelections[slot] : null;
            Select(slot, candidateIndex, previousOuting?.Variant ?? 0, previousOuting?.Extra ?? 0);
        }

        public bool TryCommit(int?[] newMapCosts, int?[] oldMapCosts,
            out LovePlusLoverSchedulePlanApplyResult result)
        {
            if (IsCommitted) throw new InvalidOperationException("The plan is already committed.");
            if (LovePlusPersistentSession.ComputeSnapshotFingerprint(live.CaptureSnapshot()) != stateBaseline ||
                LovePlusPersistentSession.ComputeSnapshotFingerprint(day.CaptureSnapshot()) != dayBaseline ||
                LovePlusPersistentSession.ComputeSnapshotFingerprint(progression.PlayerActive.CaptureSnapshot()) != activeBaseline ||
                LovePlusPersistentSession.ComputeSnapshotFingerprint(progression.LoverMode.Appointments?.CaptureSnapshot()) != appointmentBaseline)
                throw new InvalidOperationException("The Lover owners changed while planning; reopen the directory.");
            if (TryGetExecutedDateSlot(out var executedSlot, out var executedCategory) &&
                (selections[executedSlot] == null || selections[executedSlot].Category != executedCategory ||
                 selections[executedSlot].Variant != 0 || selections[executedSlot].Extra != 0))
            {
                result = new LovePlusLoverSchedulePlanApplyResult(LovePlusLoverSchedulePlanApplyStatus.SelectionLocked);
                return false;
            }
            if (!plan.TryApplySelection(selections, active, newMapCosts, oldMapCosts, out result, events)) return false;
            if (executedSlot >= 0)
                plan.RecordExecutedDateAction(executedSlot, executedCategory);
            // Only a valid, editable outing publishes the legacy map baseline.
            for (var slot = 0; slot < selections.Length; slot++)
            {
                if (IsSlotLocked(slot) || LovePlusLoverOutingMap.Find(selections[slot]) == null) continue;
                LovePlusSharedMapState.FillMissingRecords(State);
                break;
            }
            day.CommitPlan(plan);
            progression.CommitPlayerActive(active);
            live.RestoreSnapshot(State.CaptureSnapshot());
            IsCommitted = true;
            return true;
        }

        private static int RequireSlot(int slot) => slot >= 0 && slot < 4 ? slot :
            throw new ArgumentOutOfRangeException(nameof(slot));
    }
}
