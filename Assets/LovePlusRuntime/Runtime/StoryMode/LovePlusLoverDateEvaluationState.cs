using System;

namespace LovePlus.Scenario
{
    /// <summary>Original DatePlay +3c4/+3d8 counters, not persistent date history.
    /// Construct once per date transaction and retain across stage scripts.</summary>
    public sealed class LovePlusLoverDateEvaluationState
    {
        [Serializable]
        public sealed class Snapshot
        {
            public bool replay;
            public int points, previous_points, possible_points, previous_possible_points;
        }
        public bool IsReplay { get; }
        public int Points { get; private set; }
        public int PreviousPoints { get; private set; }
        public int PossiblePoints { get; private set; }
        public int PreviousPossiblePoints { get; private set; }

        // 3b0438 builds both original bounded owners with range0..1000 and value0.
        public LovePlusLoverDateEvaluationState(bool isReplay = false)
        { IsReplay = isReplay; }

        public Snapshot CaptureSnapshot() => new Snapshot
        {
            replay = IsReplay, points = Points, previous_points = PreviousPoints,
            possible_points = PossiblePoints, previous_possible_points = PreviousPossiblePoints
        };

        public static LovePlusLoverDateEvaluationState Restore(Snapshot snapshot)
        {
            if (snapshot == null || !Valid(snapshot.points) || !Valid(snapshot.previous_points) ||
                !Valid(snapshot.possible_points) || !Valid(snapshot.previous_possible_points))
                throw new ArgumentException("Invalid date evaluation snapshot.", nameof(snapshot));
            return new LovePlusLoverDateEvaluationState(snapshot.replay)
            {
                Points = snapshot.points, PreviousPoints = snapshot.previous_points,
                PossiblePoints = snapshot.possible_points, PreviousPossiblePoints = snapshot.previous_possible_points
            };
        }
        private static bool Valid(int value) => value >= 0 && value <= 1000;

        public void SetPoints(int value) //137→3add0c
        {
            if (IsReplay) return;
            PreviousPoints = Points;
            Points = Math.Max(0, Math.Min(1000, value));
        }

        public void Add(int points, int possiblePoints) //138→3ada14
        {
            if (IsReplay) return;
            SetPoints(unchecked(Points + points));
            PreviousPossiblePoints = PossiblePoints;
            PossiblePoints = Math.Max(0, Math.Min(1000, unchecked(PossiblePoints + possiblePoints)));
        }

        public uint Grade //3ada9c, only the eventual date exit publishes to history.
        {
            get
            {
                if (PossiblePoints <= 0) return 0;
                var percent = (float)((float)(Points * 100f) / PossiblePoints);
                return percent >= 90f ? 4u : percent >= 70f ? 3u : percent >= 40f ? 2u : percent >= 10f ? 1u : 0u;
            }
        }

        public void Configure(NativeCommandRegistry commands, bool scriptReplay = false)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(804, c => ScenarioCommandResult.Completed(Grade), replace: true);
            commands.Register(136, c => ScenarioCommandResult.Completed((uint)Points), replace: true);
            commands.Register(137, c =>
            {
                if (c.Arguments.Count == 0 || scriptReplay) return ScenarioCommandResult.Completed();
                SetPoints(unchecked((int)c.RequireLastArgument()));
                return ScenarioCommandResult.Completed();
            }, replace: true);
            commands.Register(138, c =>
            {
                if (c.Arguments.Count == 0 || scriptReplay) return ScenarioCommandResult.Completed();
                // Dispatcher pops points first; the VM pushes [possible,points].
                var points = unchecked((int)c.RequireLastArgument());
                var possible = c.Arguments.Count == 1 ? points : unchecked((int)c.RequireArgument(c.Arguments.Count - 2));
                Add(points, possible);
                return ScenarioCommandResult.Completed();
            }, replace: true);
        }
    }
}
