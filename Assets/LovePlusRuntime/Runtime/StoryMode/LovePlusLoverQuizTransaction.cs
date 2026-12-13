using System;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed class LovePlusLoverQuizTransaction
    {
        private readonly ScenarioGameState liveState;
        private readonly string baseline;
        private readonly LovePlusLoverModeState liveLover;
        private readonly string baselineLover;
        public LovePlusLoverModeState Lover { get; }
        public ScenarioGameState State { get; }
        public bool IsCommitted { get; private set; }

        public LovePlusLoverQuizTransaction(ScenarioGameState state, LovePlusLoverModeState lover)
        {
            liveLover = lover ?? throw new ArgumentNullException(nameof(lover));
            baselineLover = JsonConvert.SerializeObject(lover.CaptureSnapshot());
            Lover = lover.CopyForTransaction();
            liveState = state ?? throw new ArgumentNullException(nameof(state));
            if (!new LovePlusLoverStatisticsState(state).TryRead(203, 0, out _))
                throw new InvalidOperationException("Original quiz statistics are missing from this save.");
            baseline = JsonConvert.SerializeObject(state.CaptureSnapshot());
            State = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
        }

        public void Commit(ScenarioRuntime runtime)
        {
            if (IsCommitted || runtime == null || !ReferenceEquals(runtime.GameState, State) ||
                runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only a completed original quiz may commit once.");
            if (JsonConvert.SerializeObject(liveState.CaptureSnapshot()) != baseline)
                throw new InvalidOperationException("Live state changed while answering; quiz was not committed.");
            if (JsonConvert.SerializeObject(liveLover.CaptureSnapshot()) != baselineLover)
                throw new InvalidOperationException("Live relationship changed while answering; quiz was not committed.");
            var prepared = Lover.CopyForTransaction();
            var expected = JsonConvert.DeserializeObject<LovePlusLoverModeSnapshot>(baselineLover);
            var unchanged = prepared.CaptureSnapshot();
            //937 changes the active partner's feeling/friendship and its actual fashion owner.
            //Other relationship, inventory, appointment and lifetime fields remain protected.
            unchanged.appearance = expected.appearance;
            unchanged.feeling = expected.feeling; unchanged.feeling_previous = expected.feeling_previous;
            unchanged.friendship = expected.friendship; unchanged.friendship_previous = expected.friendship_previous;
            if (LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var parameterInputs) &&
                ReferenceEquals(parameterInputs.Lover, Lover))
                parameterInputs.HairLengthRequests?.RestoreProtectedFields(unchanged, expected);
            if (unchanged.shared != null && expected.shared != null)
            {
                //94/95 may alter only the two personality scalar values and
                //their previous words; kind/pending/change/bounds remain fixed.
                _ = LovePlusRelationshipParameterCommands.CopyParameterAxes(expected.shared.native_personality,
                    unchanged.shared.native_personality);
                unchanged.shared.native_personality = expected.shared.native_personality;
                unchanged.shared.axis_1c = expected.shared.axis_1c;
                unchanged.shared.axis_28 = expected.shared.axis_28;
            }
            if (JsonConvert.SerializeObject(unchanged) != baselineLover)
                throw new InvalidOperationException("Quiz changed an unrelated relationship owner.");
            var preparedState = ScenarioGameState.FromSnapshot(State.CaptureSnapshot());
            liveLover.CommitQuizActivity(prepared);
            liveLover.CommitParameterFieldsFrom(prepared);
            liveState.RestoreSnapshot(preparedState.CaptureSnapshot());
            IsCommitted = true;
        }
    }
}
