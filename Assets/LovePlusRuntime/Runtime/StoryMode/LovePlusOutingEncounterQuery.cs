using System;

namespace LovePlus.Scenario
{
    internal sealed class LovePlusOutingEncounterQuery
    {
        private readonly int timeBand;
        private readonly LovePlusProgressionState progression;

        internal LovePlusOutingEncounterQuery(DateTime clock, LovePlusProgressionState progression)
        {
            timeBand = LovePlusLoverTelephoneRules.TimeBandForHour(clock.Hour);
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
        }

        // 401aa4: the daytime relationship roll precedes the encounter flag.
        internal ScenarioCommandResult Execute(NativeCommandContext context)
        {
            var runtime = context.Runtime;
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var inputs);
            inputs?.Validate?.Invoke();
            if (inputs?.ProcessPresent == false || (process?.Replay ?? inputs?.Replay ?? 0) != 0 ||
                timeBand < 2 || timeBand > 4)
                return ScenarioCommandResult.Completed(0);
            var count = context.Arguments.Count;
            var girl = count < 2 ? 0u : context.RequireArgument(count - 2);
            if (girl >= 3) return ScenarioCommandResult.Completed(0);

            LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var relationship);
            relationship?.Validate?.Invoke();
            if (relationship != null && (!relationship.ProcessPresent || !relationship.RelationshipPresent))
                return ScenarioCommandResult.Completed(0);
            var lover = relationship == null ? progression.LoverMode : relationship.Lover;
            int kind, feeling;
            if (lover?.NativeMode == 2 && lover.GirlId == girl)
            {
                kind = lover.CharacterType ?? throw new InvalidOperationException("Encounter needs the selected Lover type.");
                feeling = lover.Feeling ?? throw new InvalidOperationException("Encounter needs the selected Lover feeling.");
            }
            else
            {
                var friend = relationship == null ? progression.Relationship(girl) : relationship.Friends?.Invoke(girl);
                if (friend == null) return ScenarioCommandResult.Completed(0);
                kind = friend.CharacterType;
                feeling = friend.Feeling;
            }
            var level = LovePlusGirlFeelingRules.Level(kind, unchecked((short)feeling));
            if (level >= 3 && LovePlusScriptRandomCommands.ReadBounded(runtime, 100) < 20)
                return ScenarioCommandResult.Completed(1);
            var selector = count == 0 ? 0u : context.RequireLastArgument();
            var flag = selector switch
            {
                64 or 65 => 0x04000014u,
                66 or 67 or 68 or 69 or 254 or 255 or 256 or 257 => 0x04000012u,
                _ => 0u
            };
            if (flag == 0 || inputs?.BitOwnerPresent == false) return ScenarioCommandResult.Completed(0);
            var bits = inputs == null ? context.GameState : inputs.BitState ??
                throw new InvalidOperationException("Encounter needs the current Process Bit owner.");
            return ScenarioCommandResult.Completed(bits.ReadBitFlag(flag));
        }
    }
}
