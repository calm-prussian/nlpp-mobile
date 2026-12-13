using System;

namespace LovePlus.Scenario
{
    /// <summary>Commands that borrow the actual global DatePlay and, where
    /// required by the original body, the calling ScriptProcess independently.</summary>
    public static class LovePlusLoverDateStateCommands
    {
        internal static readonly uint[] Ids = { 586, 589, 804, 836, 839, 840, 841, 873, 874, 1092 };
        private static readonly uint[] environmentIds = { 616, 663, 746 };

        public sealed class Inputs
        {
            internal LovePlusLoverDateScriptState Date { get; }
            internal LovePlusLoverDateEntryContext Entry { get; }
            internal LovePlusLoverDateEvaluationState Evaluation { get; }
            internal ScenarioGameState Map { get; }
            internal LovePlusGiftInventoryCommands.Inputs Gift { get; }

            public Inputs(LovePlusLoverDateScriptState date, LovePlusLoverDateEntryContext entry,
                LovePlusLoverDateEvaluationState evaluation, ScenarioGameState map,
                LovePlusRelationshipParameterCommands.Inputs relationship)
                : this(date, entry, evaluation, map, new LovePlusGiftInventoryCommands.Inputs { Relationship = relationship })
            { }

            internal Inputs(LovePlusLoverDateScriptState date, LovePlusLoverDateEntryContext entry,
                LovePlusLoverDateEvaluationState evaluation, ScenarioGameState map,
                LovePlusGiftInventoryCommands.Inputs gift)
            {
                Date = date ?? throw new ArgumentNullException(nameof(date));
                Entry = entry;
                Evaluation = evaluation;
                Map = map;
                Gift = gift;
            }
        }

        internal static void ConfigureDefault(NativeCommandRegistry commands, LovePlusScriptGlobalInputs globals)
        {
            foreach (var id in Ids)
                commands.Register(id, c => Execute(c, null, globals), replace: true);
        }

        internal static void ConfigureStage(NativeCommandRegistry commands, Inputs input)
        {
            foreach (var id in Ids)
                commands.Register(id, c => Execute(c, input, null), replace: true);
            foreach (var id in environmentIds)
                commands.Register(id, c => LovePlusReviewedStateQueryCommands.ExecuteEnvironmentQuery(c, id), replace: true);
        }

        private static ScenarioCommandResult Execute(NativeCommandContext command, Inputs stageInput,
            LovePlusScriptGlobalInputs globals)
        {
            var id = command.Operation.function_id;
            var argc = command.Arguments.Count;
            if (argc == 0 && id is (586 or 839 or 840 or 841 or 874))
                return ScenarioCommandResult.Completed();

            LovePlusLoverScriptProcessState process = null;
            if (id is 873 or 1092)
            {
                if (id == 1092 && argc < 2) return ScenarioCommandResult.Completed(2);
                process = LovePlusScriptProcessCommands.GetProcess(command.Runtime);
                if (process == null) return ScenarioCommandResult.Completed(id == 873 ? 1u : 2u);
            }

            var input = stageInput ?? globals?.ReadDateState();
            switch (id)
            {
                case 586:
                    return ScenarioCommandResult.Completed(input?.Date.CheckDateEffect(
                        unchecked((int)command.RequireLastArgument())) == true ? 1u : 0u);
                case 589:
                    return ScenarioCommandResult.Completed(input?.Entry?.DateType == 3 ? 1u : 0u);
                case 804:
                    return ScenarioCommandResult.Completed(input == null ? 0u :
                        (input.Evaluation ?? throw new NotSupportedException("The actual Date evaluation is unknown.")).Grade);
                case 836:
                    return ScenarioCommandResult.Completed(unchecked((uint)(input?.Entry?.DateType ?? 5)));
                case 839:
                case 840:
                case 841:
                case 874:
                    return WriteMap(command, input?.Date);
                case 873:
                    if (input == null) return ScenarioCommandResult.Completed(1);
                    LovePlusReviewedStateQueryCommands.TryGetInputs(command.Runtime, out var observed);
                    return LovePlusLoverDateAutomaticMap.Read(input.Map, input.Date, input.Entry, observed?.Calendar);
                case 1092:
                    return LovePlusGiftInventoryCommands.ExecuteDateReaction(command, process.Replay, input);
                default:
                    throw new ArgumentOutOfRangeException(nameof(command));
            }
        }

        internal static ScenarioCommandResult WriteMap(NativeCommandContext command, LovePlusLoverDateScriptState date)
        {
            var count = command.Arguments.Count;
            if (date != null && count != 0)
            {
                var map = command.RequireLastArgument();
                switch (command.Operation.function_id)
                {
                    case 839: date.SetAddedDestination(map); break;
                    case 840:
                    case 874: date.SetRainyMap(map); break;
                    case 841: date.SetDiningMap(map); break;
                    default: throw new ArgumentOutOfRangeException(nameof(command));
                }
            }
            return ScenarioCommandResult.Completed((uint)count);
        }
    }
}
