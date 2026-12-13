using System;

namespace LovePlus.Scenario
{
    /// <summary>Original DatePlay route, arrival and continuation commands.
    /// Their state belongs to the shared Date; a stage VM only borrows it.</summary>
    public static class LovePlusLoverDateFlowCommands
    {
        private static readonly uint[] ids =
            { 133, 134, 138, 140, 141, 142, 143, 165, 166, 169, 170, 171, 173, 174, 175, 177, 178 };
        private static readonly uint[] auxiliaryIds =
            { 135, 144, 149, 152, 157, 181, 868, 869, 992, 993, 994, 998, 999, 1005, 1006, 1007, 1076, 1120 };
        private static readonly uint[] replayIds = { 3, 4, 1024, 1025, 1026, 1027, 1028, 1029, 1030 };
        private static readonly uint[] homeIds =
            { 802, 803, 805, 806, 807, 808, 819, 822, 823, 829, 830, 831, 832, 833, 860, 861 };

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in ids) commands.Register(id, ExecuteAbsent, replace: true);
        }

        //No DatePlay owner exists in ordinary non-Date script hosts. Never
        //emulate its transient score, counters or proposal side in save keys.
        public static ScenarioCommandResult ExecuteAbsent(NativeCommandContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (context.Runtime.LoverDateStageContext != null)
                throw new InvalidOperationException("The actual Date stage must install its own flow commands.");
            var id = context.Operation.function_id;
            if (id == 165) context.RequireLastArgument(); //Original argc0 reads an unprovided stack word.
            return ScenarioCommandResult.Completed(id switch
            {
                170 or 173 => (uint)context.Arguments.Count,
                140 => 1u,
                143 => uint.MaxValue,
                169 => 5u,
                133 or 134 or 138 or 141 or 142 or 165 or 166 or 171 or 174 or 175 or 177 or 178 => 0u,
                _ => throw new ArgumentOutOfRangeException(nameof(context), "Not a Date flow command.")
            });
        }

        /// <summary>Seal after installing actual stage-specific handlers. A
        /// live/Skip preparation override must be sealed again after replacing
        /// a handler; neither seal changes the original algorithm or replay gate.</summary>
        public static void Seal(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverDateStageContext stage, LovePlusLoverDateScriptState date, Action validate = null,
            bool retireOnRootEnd = false)
        {
            if (commands == null || runtime == null || stage == null || date == null)
                throw new ArgumentNullException();
            var state = runtime.GameState;
            var process = stage.Process;
            if (stage.IsDisposed || process == null || process.Kvs.IsDisposed ||
                !ReferenceEquals(stage.DateOwner, date) || !ReferenceEquals(date.LiveProcess, process) ||
                !ReferenceEquals(runtime.LoverDateStageContext, stage))
                throw new InvalidOperationException("Date flow commands require their initialized actual stage.");
            if (retireOnRootEnd) stage.TrackCommandExecution(runtime);
            foreach (var id in ids) Protect(id, required: true);
            // Individual hosts may install some auxiliary commands after the
            // shared stage setup. Protect those handlers on the final seal.
            foreach (var id in auxiliaryIds) Protect(id, required: false);
            foreach (var id in replayIds) Protect(id, required: false);
            foreach (var id in homeIds) Protect(id, required: false);
            foreach (var id in LovePlusLoverDateStateCommands.Ids) Protect(id, required: false);
            foreach (var id in new uint[] { 225, 226, 228, 238, 390, 402, 587, 601, 616, 663, 746, 781, 796, 820, 867,
                933, 934, 935, 937, 938, 943, 944, 945, 946, 963, 964, 968, 1015, 1016, 1042, 1043, 1063, 1064, 1090,
                1113, 1119, 1163, 1164 }) Protect(id, required: false);

            void Protect(uint id, bool required)
            {
                if (!commands.TryGetHandler(id, out var handler))
                {
                    if (required) throw new InvalidOperationException("The Date stage is missing flow command " + id + ".");
                    return;
                }
                commands.Register(id, context =>
                {
                    if (!ReferenceEquals(context.Runtime, runtime) || !ReferenceEquals(context.GameState, state) ||
                        stage.IsDisposed || stage.IsCommandExecutionRetired || process.Kvs.IsDisposed ||
                        runtime.Status is ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted ||
                        !ReferenceEquals(runtime.LoverDateStageContext, stage) || !ReferenceEquals(stage.DateOwner, date) ||
                        !ReferenceEquals(date.LiveProcess, process) || !ReferenceEquals(stage.Process, process) ||
                        !ReferenceEquals(runtime.LoverScriptProcess ?? process, process))
                        throw new InvalidOperationException("Date flow command belongs to a retired or different stage.");
                    validate?.Invoke();
                    return handler(context);
                }, commands.GetImplementationStatus(id), replace: true);
            }
        }
    }
}
