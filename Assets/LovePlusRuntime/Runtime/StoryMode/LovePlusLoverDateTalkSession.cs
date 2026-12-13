using System;

namespace LovePlus.Scenario
{
    /// <summary>The Date owns this session across stages;3f4180 clears the
    /// process-local cafe/move tokens at each new stage.203 selects,204 records
    /// and calls,205 classifies the selected original cafe token.</summary>
    public sealed partial class LovePlusLoverDateTalkSession
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusLoverDateScriptState date;
        private LovePlusLoverCallingTalkResolver resolver;
        public ulong CafeToken { get; private set; }
        public ulong MoveToken { get; private set; }

        public LovePlusLoverDateTalkSession(ScenarioGameState state, LovePlusLoverModeState lover,
            LovePlusLoverDateScriptState date)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            this.date = date ?? throw new ArgumentNullException(nameof(date));
        }

        public void Configure(NativeCommandRegistry commands, LovePlusLoverCallingConditionContext conditions,
            ScenarioRuntime runtime = null)
        {
            if (commands == null || conditions == null) throw new ArgumentNullException();
            var stage = runtime?.LoverDateStageContext;
            var process = stage?.Process;
            var directProcess = runtime?.LoverScriptProcess;
            if (runtime != null && (!ReferenceEquals(runtime.GameState, state) || process == null ||
                stage.IsDisposed || runtime.Status != ScenarioRuntimeStatus.Idle ||
                (directProcess != null && !ReferenceEquals(directProcess, process))))
                throw new InvalidOperationException("The Date conversations require their idle Date stage and Process.");

            bool IsCurrent(ScenarioRuntime owner) => ReferenceEquals(owner.GameState, state) && (runtime == null ||
                ReferenceEquals(owner, runtime) && ReferenceEquals(owner.LoverDateStageContext, stage) &&
                ReferenceEquals(owner.LoverScriptProcess ?? stage.Process, process) && !stage.IsDisposed && !process.Kvs.IsDisposed);

            void Validate(ScenarioRuntime owner)
            {
                if (!IsCurrent(owner)) throw new InvalidOperationException("The Date conversations belong to a retired stage.");
            }

            void Register(uint native, NativeCommandHandler handler) => commands.Register(native, c =>
            {
                Validate(c.Runtime);
                return handler(c);
            }, replace: true);

            // 3f4180 clears Process+238..+244 on root admission. Nested
            // calls and resumes only use the settled selection.
            CafeToken = MoveToken = 0;
            if (runtime != null)
                runtime.ExecutionStarted += (_, _, _) =>
                {
                    if (IsCurrent(runtime)) CafeToken = MoveToken = 0;
                };
            ConfigureHomeTalk(commands, conditions);
            if (process?.Replay == 1 || process == null && date.IsReplay)
            {
                // DateHost clears Process+4c. Its replay uses recorded Date
                // events through 1026, independent of these caches.
                LovePlusStoryTalkCommands.ConfigureEmptyCafeAndMove(commands, c => Validate(c.Runtime));
                Register(205, _ => ScenarioCommandResult.Completed(0));
                return;
            }

            ulong Resolve(string family, uint girl) => girl < 3
                ? (resolver ??= LovePlusLoverCallingTalkResolver.LoadFromResources()).Resolve(
                    family, (int)girl, conditions.Evaluate, state)
                : 0;

            Register(203, context =>
            {
                var count = (uint)context.Arguments.Count;
                if (count != 0)
                {
                    // 3a6f18 runs even when the full incoming girl is invalid.
                    if (!LovePlusKissSessionCounters.TryConsumeCafeThreshold(state, out _))
                        throw new InvalidOperationException("The pending kiss-start counter is unavailable.");
                    CafeToken = Resolve("cafe", context.RequireLastArgument());
                }
                return ScenarioCommandResult.Completed(count);
            });
            Register(204, context =>
            {
                // 3ae754 prepares a Date event before the nested call.
                if (CafeToken != 0) date.RecordEvent(CafeToken);
                return LovePlusStoryTalkCommands.Call(context, CafeToken);
            });
            Register(205, _ => ScenarioCommandResult.Completed(
                LovePlusLoverCallingTalkResolver.IsNameChange(CafeToken) ? 1u : 0u));
            Register(206, context =>
            {
                var count = (uint)context.Arguments.Count;
                if (count != 0) MoveToken = Resolve("move", context.RequireLastArgument());
                return ScenarioCommandResult.Completed(count);
            });
            Register(207, context => LovePlusStoryTalkCommands.Call(context, MoveToken));
            Register(208, _ => ScenarioCommandResult.Completed(MoveToken == 0 ? 0u : 1u));
        }
    }
}
