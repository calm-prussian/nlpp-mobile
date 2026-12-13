using System;

namespace LovePlus.Scenario
{
    public interface ILovePlusTravelOvernightPresentation
    {
        void SetEyes(uint selector);
        void SetMouth(uint selector);
        void SetEyebrow(uint selector);
        void SetCheek(bool enabled);
        void SetFaceType(uint selector);
        void ChangeScene(uint selector);
        void SetFade(bool brighten);
        void StartMouth();
        void StopMouth();
        uint ReadAndResetScenarioStatus();
        uint ReadVoiceId();
        bool IsCommandBusy(uint commandId);
    }

    /// <summary>Scoped opcode bridge for the travel Overnight task (5a9dbc).</summary>
    public sealed class LovePlusTravelOvernightCommands : IScenarioTicketCompletionSource, IDisposable
    {
        public const uint FadeDurationMilliseconds = 500; // Initialized by 74d8e8.

        private static readonly uint[] CommandIds =
        {
            426, 427, 429, 430, 431, 432, 433, 434, 435, 436, 437, 438,
            442, 444, 445, 446, 459, 460, 461
        };

        private readonly ILovePlusTravelOvernightPresentation presentation;
        private readonly ScenarioAllPresentationBarrier barrier;
        private readonly Func<ScenarioRuntime, uint, bool> isCommonCommandBusy;
        private ScenarioRuntime ownerRuntime;
        private ScenarioAsyncTicket waitTicket;
        private bool disposed;

        public LovePlusTravelOvernightCommands(ILovePlusTravelOvernightPresentation presentation,
            ScenarioAllPresentationBarrier barrier = null, Func<ScenarioRuntime, uint, bool> isCommonCommandBusy = null)
        {
            this.presentation = presentation ?? throw new ArgumentNullException(nameof(presentation));
            this.barrier = barrier ?? new ScenarioAllPresentationBarrier();
            this.isCommonCommandBusy = isCommonCommandBusy;
        }

        public void Configure(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusTravelOvernightCommands));
            foreach (var id in CommandIds)
                commands.Register(id, Execute, replace: true);
        }

        private ScenarioCommandResult Execute(NativeCommandContext context)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusTravelOvernightCommands));
            ownerRuntime ??= context.Runtime;
            if (!ReferenceEquals(ownerRuntime, context.Runtime))
                throw new InvalidOperationException("Travel overnight commands belong to a different scenario.");

            var id = (uint)context.Operation.function_id;
            var arity = (uint)context.Arguments.Count;
            var selector = arity == 0 ? 0 : context.RequireLastArgument();
            switch (id)
            {
                case 426: presentation.SetEyes(selector); break;
                case 427: presentation.SetMouth(selector); break;
                case 431: return ScenarioCommandResult.Completed(presentation.ReadAndResetScenarioStatus());
                case 432: return ScenarioCommandResult.Completed(unchecked((ushort)presentation.ReadVoiceId()));
                case 434: presentation.SetEyebrow(selector); break;
                case 435: presentation.SetCheek(selector == 1); break;
                case 436: presentation.SetFaceType(selector); break;
                case 438: presentation.ChangeScene(selector); break;
                case 444: presentation.SetFade(brighten: false); break;
                case 446:
                    if (selector is 4 or 6) presentation.SetFade(brighten: selector == 6);
                    break;
                case 459: presentation.StartMouth(); break;
                case 460: presentation.StopMouth(); break;
            }

            // Both original bridge predicates return true (5a9ca4/5a9d30).
            // 429/430/433/442/461 have no command body in this host, and 437
            // is synchronous. The travel task already owns the background.
            if (id is 429 or 430 or 433 or 438 or 442 or 444 or 446 or 461)
            {
                context.RegistersSceneAsyncCommand = true;
                context.CompleteAfterAsyncRegistration = () => CompleteAfterRegistration(context.Runtime, arity);
            }
            return ScenarioCommandResult.Completed(arity);
        }

        private ScenarioCommandResult CompleteAfterRegistration(ScenarioRuntime runtime, uint arity)
        {
            // Snapshot this slice, including earlier common commands and the
            // original capacity limit already applied by the VM.
            var registered = runtime.RegisteredAsyncCommands;
            var slice = new uint[registered.Count];
            for (var i = 0; i < slice.Length; i++) slice[i] = registered[i];
            // The native bridge always yields, even when state6 will report
            // ready. Do not run the task predicate during opcode dispatch.
            var canPoll = false;
            waitTicket = barrier.CreateScopedWaitTicket(runtime, () => !canPoll || IsSliceBusy(runtime, slice));
            canPoll = true;
            return ScenarioCommandResult.Suspended(waitTicket, arity, preserveNativeReturnValue: true);
        }

        private bool IsSliceBusy(ScenarioRuntime runtime, uint[] slice)
        {
            if (disposed) return false;
            // 5a99d8 checks the task fades first. Their completion is required
            // only when 444 or 446 is in this actual registration slice.
            foreach (var id in slice)
                if (id is 444 or 446 && presentation.IsCommandBusy(id)) return true;
            if (isCommonCommandBusy == null) return false;
            foreach (var id in slice)
                if (Array.IndexOf(CommandIds, id) < 0 && isCommonCommandBusy(runtime, id)) return true;
            return false;
        }

        public bool IsComplete(ScenarioAsyncTicket ticket)
        {
            if (disposed || ticket == null || ticket != waitTicket || !barrier.IsComplete(ticket)) return false;
            waitTicket = null;
            return true;
        }

        public void Dispose()
        {
            disposed = true;
            ownerRuntime = null;
            waitTicket = null;
        }
    }
}
