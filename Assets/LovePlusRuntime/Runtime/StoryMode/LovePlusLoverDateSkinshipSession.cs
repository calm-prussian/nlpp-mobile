using System;

namespace LovePlus.Scenario
{
    /// <summary>One ordinary DatePlay's two distinct interaction owners. Bind
    /// before DateSession.BindStage and pass Process to that method; retain
    /// this session when its stage VM and presentation objects are replaced.</summary>
    public sealed class LovePlusLoverDateSkinshipSession
    {
        private readonly LovePlusLoverDateSession date;
        private readonly Func<uint> touchConditions;
        private ScenarioRuntime boundRuntime;
        private readonly Func<int, bool> resourcesReady;
        public LovePlusLoverSkinshipHost Host { get; }
        public LovePlusLoverSkinshipControlOwner Control { get; }
        public LovePlusLoverScriptProcessState Process { get; }

        public LovePlusLoverDateSkinshipSession(LovePlusLoverDateSession date,
            Func<uint> touchConditions, Func<int, bool> resourcesReady,
            Action<LovePlusRenewalSkinshipRequest> present)
        {
            this.date = date ?? throw new ArgumentNullException(nameof(date));
            this.touchConditions = touchConditions ?? throw new ArgumentNullException(nameof(touchConditions));
            this.resourcesReady = resourcesReady;
            Host = new LovePlusLoverSkinshipHost(date.State, date.Progression.LoverMode,
                () => date.Date.CurrentBackground, _ => throw new InvalidOperationException("Renewal presenter was not bound."));
            Host.ConfigureRenewalPresentation(present);
            Host.KissCompletionHistoryRequested += () =>
            {
                var stage = date.CurrentStage ?? throw new InvalidOperationException("Kiss completion lost its live ScriptProcess clock.");
                LovePlusRenewalKissCompletion.Record(date.State, date.Progression.PlayerActive,
                    Host.CapturedKissBackground, Control.KissEventKind, LovePlusRenewalDateContext.Clock(date), date.Date.IsReplay);
            };
            Host.ConfigureOrdinaryContext(() => LovePlusRenewalDateContext.Capture(date, this.touchConditions()));
            Control = new LovePlusLoverSkinshipControlOwner(date.Progression.LoverMode, date.Date, Host.SetInterruptEnabled,
                initializeInterruptPresentation: Host.ReinitializeInterrupt);
            Process = new LovePlusLoverScriptProcessState(0, Control,
                contextClockMode: date.Entry.IsSkip ? (byte)0 : (byte)1);
            Host.ConfigureInterludeEventKind(() => Control.KissEventKind);
        }
        public void Bind(NativeCommandRegistry commands, ScenarioRuntime runtime)
        {
            if (commands == null || runtime == null || !ReferenceEquals(runtime.GameState, date.State))
                throw new InvalidOperationException("Ordinary interaction must share the DatePlay transaction.");
            if (boundRuntime != null)
            {
                boundRuntime.ExecutionStarted -= OnStart;
                boundRuntime.ScriptCallStarted -= OnCall;
                boundRuntime.ScriptCallReturned -= OnReturn;
            }
            boundRuntime = runtime;
            runtime.ExecutionStarted += OnStart;
            runtime.ScriptCallStarted += OnCall;
            runtime.ScriptCallReturned += OnReturn;
            runtime.LoverSkinshipHost = Host;
            Process.Configure(commands);
            commands.Register(1090, context =>
            {
                //402d28 ->57a528: a live DatePlay keeps relationship+40.
                //558d98 clears temporary+52 while retaining its previous flag.
                LovePlusScriptProcessCommands.ValidateCommandOwner(context, Process);
                Control.OrdinaryReaction.ExitSkinshipScript();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(228, context => LovePlusLegacySkinshipResources.ExecuteReadyQuery(context, Process,
                resourcesReady == null ? null : () => resourcesReady(date.Progression.LoverMode.GirlId)), replace: true);
        }
        private void OnStart(ScenarioObjectIr value, int selector, System.Collections.Generic.IReadOnlyList<uint> args) => RefreshInterrupt();
        private void OnCall(ScenarioOperation operation, ScenarioObjectIr target) => RefreshInterrupt();
        private void OnReturn(ScenarioObjectIr returned, uint value) => RefreshInterrupt();
        private void RefreshInterrupt()
        {
            var token = boundRuntime.CurrentScenarioObject?.route?.Key ?? 0;
            Process.InitializeInterrupt(LovePlusOrdinaryInterruptRules.Prohibited(token),
                unchecked((sbyte)boundRuntime.TokenCallDepth), LovePlusOrdinaryInterruptRules.ScriptNumber(token) == 912,
                boundRuntime);
        }
    }
}
