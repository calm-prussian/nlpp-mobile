using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusGiftInventoryCommands
    {
        internal static ScenarioCommandResult ExecuteQuery(NativeCommandContext command, Inputs input)
        {
            if (command == null || input == null) throw new ArgumentNullException();
            switch (command.Operation.function_id)
            {
                case 345:
                    if (command.Arguments.Count < 2 || !input.ProcessPresent || input.Replay == 1)
                        return QueryDone(2);
                    var item = unchecked((ushort)command.RequireArgument(command.Arguments.Count - 2));
                    var girl = command.RequireLastArgument();
                    if (girl >= 3 || item > 512 || input.ItemMasterPresent == false) return QueryDone(2);
                    var relationship = input.Relationship;
                    if (relationship == null)
                        LovePlusRelationshipParameterCommands.TryGetBoundInputs(command.Runtime, out relationship);
                    if (relationship?.RelationshipPresent == false) return QueryDone(2);
                    if (!QueryChild(input, 6)) return QueryDone(2);
                    if (relationship == null)
                        throw QueryUnknown("Process Relationship");
                    relationship.Validate?.Invoke();
                    var usesLover = relationship.Lover?.NativeMode == 2 && relationship.Lover.GirlId == girl;
                    var personality = usesLover
                        ? relationship.Lover.CharacterType ?? throw QueryUnknown("Lover personality")
                        : (relationship.Friends?.Invoke(girl) ?? throw QueryUnknown("Friend relationship record")).CharacterType;
                    var reactionScore = LovePlusLoverGiftEffects.ScoreForQuery(girl, unchecked((uint)personality), item);
                    return QueryDone(reactionScore >= 7 ? 0u : reactionScore >= 3 ? 1u : 2u);

                case 972:
                    if (command.Arguments.Count < 3 || !input.ProcessPresent || !QueryChild(input, 6))
                        return QueryDone(0);
                    return LovePlusLoverGiftEffects.ExecuteScoreQuery(command);

                case 1004:
                    if (command.Arguments.Count == 0 || !input.ProcessPresent || !QueryChild(input, 6))
                        return QueryDone(0);
                    return QueryDone((uint)LovePlusLoverItemCatalog.Group(
                        unchecked((uint)(short)command.RequireLastArgument())));

                case 399:
                    if (!input.ProcessPresent || input.TodayPresent == false ||
                        input.ContextMode == 1 || input.ContextClockMode == 0) return QueryDone(0);
                    QueryPresent(input.TodayPresent, "Process+120 calendar");
                    //410a70 receives the independent signed e4/e5, not Replay.
                    //Only their actual boolean producers are represented here.
                    //Outside that domain ARM masks the native pointer itself;
                    //inventing a boolean rule would silently change behavior.
                    if (!input.ContextMode.HasValue || !input.ContextClockMode.HasValue)
                        throw QueryUnknown("Process+e4/e5 calendar modes");
                    if (input.ContextMode != 0 || input.ContextClockMode != 1)
                        throw new NotSupportedException("The actual calendar e4/e5 values are outside the observed boolean producer domain.");
                    if (!QueryPresent(input.TodayProfilePresent, "calendar Profile")) return QueryDone(0);
                    var clock = input.Clock?.Invoke() ?? throw QueryUnknown("captured Process+50 clock");
                    var confession = input.ConfessionDate?.Invoke() ?? throw QueryUnknown("calendar Profile+38 date");
                    return QueryDone(LovePlusLoverMonthlyAnniversary.Evaluate(clock, confession, realTime: true, friendMode: false));

                default: throw new ArgumentOutOfRangeException(nameof(command));
            }
        }

        internal static ScenarioCommandResult ExecuteDateReaction(NativeCommandContext command, byte replay,
            LovePlusLoverDateStateCommands.Inputs dateInput)
        {
            if (replay == 1 && dateInput != null)
                return ReadDateReplayReaction(command, dateInput.Date,
                    dateInput.Entry == null ? null : dateInput.Gift);

            TryGetBoundInputs(command.Runtime, out var processInput);
            return ScoreLiveDateReaction(command, dateInput?.Date, processInput);
        }

        internal static ScenarioCommandResult ReadDateReplayReaction(NativeCommandContext command,
            LovePlusLoverDateScriptState date, Inputs dateContext)
        {
            if (date.TryReadGiftReaction(out var cached)) return QueryDone(cached);
            //3adbfc dereferences Date+4 on this uncached branch.
            if (dateContext == null) throw QueryUnknown("Date context for the uncached replay");
            if (dateContext.ItemMasterPresent == false || dateContext.Relationship?.RelationshipPresent == false)
                return QueryDone(0);

            return QueryDone(ScoreDateReaction(command.RequireLastArgument(), date.CarriedPresent,
                dateContext, dateContext.Relationship));
        }

        internal static ScenarioCommandResult ScoreLiveDateReaction(NativeCommandContext command,
            LovePlusLoverDateScriptState date, Inputs process)
        {
            var item = unchecked((ushort)command.RequireArgument(command.Arguments.Count - 2));
            var girl = command.RequireLastArgument();
            var reaction = 2u;
            if (girl < 3 && item <= 512)
            {
                if (process == null) throw QueryUnknown("Process ItemMaster");
                process.Validate?.Invoke();
                var relationship = process.Relationship;
                if (relationship == null)
                    LovePlusRelationshipParameterCommands.TryGetBoundInputs(command.Runtime, out relationship);
                reaction = ScoreDateReaction(girl, item, process, relationship);
            }
            date?.RecordGiftReaction(reaction);
            return QueryDone(reaction);
        }

        private static uint ScoreDateReaction(uint girl, uint item, Inputs master,
            LovePlusRelationshipParameterCommands.Inputs relationship)
        {
            if (girl >= 3 || item > 512 || relationship?.RelationshipPresent == false || !QueryChild(master, 6))
                return 2;

            if (relationship == null) throw QueryUnknown("gift relationship record");
            relationship.Validate?.Invoke();
            var usesLover = relationship.Lover?.NativeMode == 2 && relationship.Lover.GirlId == girl;
            var personality = usesLover
                ? relationship.Lover.CharacterType ?? throw QueryUnknown("Lover personality")
                : (relationship.Friends?.Invoke(girl) ?? throw QueryUnknown("Friend relationship record")).CharacterType;
            var score = LovePlusLoverGiftEffects.ScoreForQuery(girl, unchecked((uint)personality), (int)item);
            return score >= 7 ? 0u : score >= 3 ? 1u : 2u;
        }

        private static bool QueryChild(Inputs input, int category)
        {
            if (!QueryPresent(input.ItemMasterPresent, "ItemMaster")) return false;
            return QueryPresent(input.CategoryPresent?.Invoke(category), "ItemMaster category" + category);
        }
        private static bool QueryPresent(bool? present, string owner) => present ?? throw QueryUnknown(owner);
        private static NotSupportedException QueryUnknown(string owner) =>
            new NotSupportedException("The actual gift query " + owner + " has not been observed.");
        private static ScenarioCommandResult QueryDone(uint value) => ScenarioCommandResult.Completed(value);
    }
}
