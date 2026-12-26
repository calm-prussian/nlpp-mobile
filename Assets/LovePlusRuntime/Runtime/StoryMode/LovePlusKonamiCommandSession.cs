using System;

namespace LovePlus.Scenario
{
    public enum KonamiCommandToken : byte
    {
        None = 0,
        A = 1,
        B = 2,
        Up = 5,
        Down = 6,
        Left = 7,
        Right = 8
    }

    /// <summary>
    /// Original 10-step Konami Command state machine (code.bin 0x400c88 -> 0x3ec338 -> 0x3e6a14 / 0x3e6840,
    /// sequence table @ 0x7c8034: Up, Up, Down, Down, Left, Right, Left, Right, B, A).
    /// Activated by native 957 (alternateKonamiCommand), queried via native 956 (getInputCommandStatus),
    /// and terminated via native 955 (termInputCommand). When completed while a voice/apology wait is
    /// active (0x3ed94c -> 0x3e760c), cancels the active voice wait so the script branches on 956 == 1.
    /// </summary>
    public sealed class LovePlusKonamiCommandSession
    {
        public static readonly KonamiCommandToken[] CanonicalSequence =
        {
            KonamiCommandToken.Up,
            KonamiCommandToken.Up,
            KonamiCommandToken.Down,
            KonamiCommandToken.Down,
            KonamiCommandToken.Left,
            KonamiCommandToken.Right,
            KonamiCommandToken.Left,
            KonamiCommandToken.Right,
            KonamiCommandToken.B,
            KonamiCommandToken.A
        };

        public bool IsActive { get; private set; }
        public int Progress { get; private set; }
        public uint Status { get; private set; }
        public event Action Completed;

        public void StartAlternateKonamiCommand()
        {
            IsActive = true;
            Progress = 0;
            Status = 0u;
        }

        public void Terminate()
        {
            IsActive = false;
            Progress = 0;
            Status = 0u;
        }

        public void Reset() => Terminate();

        public bool PushInput(KonamiCommandToken token)
        {
            if (!IsActive || Status != 0u || token == KonamiCommandToken.None)
                return false;

            if (token == CanonicalSequence[Progress])
            {
                Progress++;
                if (Progress >= CanonicalSequence.Length)
                {
                    Status = 1u;
                    IsActive = false;
                    Completed?.Invoke();
                    return true;
                }
                return false;
            }

            // KMP prefix fallback for leading [Up, Up, Down]:
            // - If already at Progress == 2 (saw Up, Up) and another Up arrives, stay at Progress = 2.
            // - Otherwise any Up restarts at Progress = 1.
            if (token == KonamiCommandToken.Up)
                Progress = Progress == 2 ? 2 : 1;
            else
                Progress = 0;

            return false;
        }

        public void Configure(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));

            commands.Register(957, context =>
            {
                StartAlternateKonamiCommand();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(956, _ =>
                ScenarioCommandResult.Completed(Status), replace: true);

            commands.Register(955, context =>
            {
                Terminate();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }
    }
}
