using System;

namespace LovePlus.Scenario
{
    /// <summary>Application-lifetime 8bfa8c controller, lazily created by
    /// native602, queried by native608, and retired by native1045.</summary>
    public sealed class LovePlusMiniGameControllerState
    {
        public static LovePlusMiniGameControllerState Application { get; private set; } = new LovePlusMiniGameControllerState();
        private readonly Func<bool> allocate;
        public bool Created { get; private set; }
        public uint Kind { get; private set; }
        public int OutcomeValue { get; private set; }
        public bool FailedEarly { get; private set; }
        public uint ReadType() => Created ? Kind : 0u; // 410da0
        public uint ReadDateSuccessFlag() => (!Created || !FailedEarly) ? 1u : 0u; // 3f55cc case 0x5c -> 410e10

        public LovePlusMiniGameControllerState(Func<bool> allocate = null) { this.allocate = allocate ?? (() => true); }
        public void Select(uint kind)
        {
            if (!Created && !allocate()) return;
            Created = true;
            Kind = kind;
            OutcomeValue = 0;
            FailedEarly = true;
        }

        public void RecordOutcome(int outcomeValue, bool failedEarly) // 410e38
        {
            if (!Created && !allocate()) return;
            Created = true;
            OutcomeValue = outcomeValue;
            FailedEarly = failedEarly;
        }

        private void Retire()
        {
            Created = false;
            Kind = 0;
            OutcomeValue = 0;
            FailedEarly = false;
        }

        public static void Configure(NativeCommandRegistry commands, LovePlusMiniGameControllerState controller = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            var owner = controller ?? Application;
            commands.Register(602, command =>
            {
                var argc = command?.Arguments?.Count ?? 0;
                if (argc != 0) owner.Select(command.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)argc);
            }, replace: true);
            commands.Register(608, _ =>
                ScenarioCommandResult.Completed(owner.ReadDateSuccessFlag()), replace: true);
            commands.Register(1045, command =>
            {
                owner.Retire();
                return ScenarioCommandResult.Completed((uint)(command?.Arguments?.Count ?? 0));
            }, replace: true);
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void BeginApplication() => Application = new LovePlusMiniGameControllerState();
    }
}
