using System;

namespace LovePlus.Scenario
{
    /// <summary>Application-lifetime 8bfa8c controller, lazily created by
    /// native602 and retired by native1045.</summary>
    public sealed class LovePlusMiniGameControllerState
    {
        public static LovePlusMiniGameControllerState Application { get; private set; } = new LovePlusMiniGameControllerState();
        private readonly Func<bool> allocate;
        public bool Created { get; private set; }
        public uint Kind { get; private set; }
        public uint ReadType() => Created ? Kind : 0u; //410da0

        public LovePlusMiniGameControllerState(Func<bool> allocate = null) { this.allocate = allocate ?? (() => true); }
        public void Select(uint kind)
        {
            if (!Created && !allocate()) return;
            Created = true; Kind = kind;
        }

        private void Retire()
        {
            Created = false;
            Kind = 0;
        }

        public static void Configure(NativeCommandRegistry commands, LovePlusMiniGameControllerState controller = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            var owner = controller ?? Application;
            commands.Register(602, command =>
            {
                if (command.Arguments.Count != 0) owner.Select(command.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            }, replace: true);
            commands.Register(1045, command =>
            {
                owner.Retire();
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            }, replace: true);
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void BeginApplication() => Application = new LovePlusMiniGameControllerState();
    }
}
