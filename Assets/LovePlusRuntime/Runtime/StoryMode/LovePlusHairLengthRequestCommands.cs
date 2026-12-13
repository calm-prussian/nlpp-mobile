using System;

namespace LovePlus.Scenario
{
    /// <summary>347/932 use729218's mode2/3 Relationship directly. They do
    /// not acquire/lazily initialize a Fashion Appearance through421f7c.</summary>
    public static class LovePlusHairLengthRequestCommands
    {
        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (command.Operation.function_id == 347 && command.Arguments.Count < 2) return Done(command);
            if (LovePlusRelationshipParameterCommands.TryGetBoundInputs(command.Runtime, out var inputs))
                return Execute(command, inputs);
            if (command.Runtime.LoverScriptProcess != null || command.Runtime.LoverDateStageContext != null)
                throw new NotSupportedException("Hair length requests require this Process's actual Relationship owner.");
            return Done(command);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext command,
            LovePlusRelationshipParameterCommands.Inputs inputs, Action synchronize = null)
        {
            if (command == null || inputs == null) throw new ArgumentNullException();
            var native = checked((uint)command.Operation.function_id);
            if (native != 347 && native != 932) throw new ArgumentOutOfRangeException(nameof(command));
            if (native == 347 && command.Arguments.Count < 2) return Done(command);
            inputs.Validate?.Invoke();
            if (!inputs.ProcessPresent || inputs.Replay != 0 || !inputs.RelationshipPresent) return Done(command);
            //Opcode87 zero-fills the parameter slots:932() targets girl0.
            var girl = command.Arguments.Count == 0 ? 0u : command.RequireLastArgument();
            var lover = inputs.Lover;
            if (lover?.HasNativeRecord != true || (lover.NativeMode != 2 && lover.NativeMode != 3) ||
                unchecked((uint)lover.GirlId) != girl) return Done(command);
            inputs.HairLengthRequests?.ValidateOwner(lover);
            Apply(native, native == 932 ? 0u : command.RequireArgument(command.Arguments.Count - 2),
                lover.Appearance, lover.FashionRelationship);
            inputs.HairLengthRequests?.RecordWrite(native, lover);
            synchronize?.Invoke();
            return Done(command);
        }

        public static void Apply(uint native, uint value, LovePlusLoverAppearanceState owner,
            LovePlusLoverFashionRelationship relation)
        {
            if (native != 347 && native != 932) throw new ArgumentOutOfRangeException(nameof(native));
            if (relation?.flags_84?.Length != 20)
                throw new NotSupportedException("The actual Relationship's twenty flags are unavailable.");
            if (native == 932)
            {
                relation.flags_84[19] = 1;
                return;
            }
            var requested = unchecked((sbyte)value);
            if (owner == null || !owner.hair_211.HasValue || !relation.growth_value_7c.HasValue ||
                !relation.growth_upper_82.HasValue)
                throw new NotSupportedException("The original hair length request inputs are unknown.");
            var changed = owner.hair_211.Value != requested;
            //Preflight only the original branch's reads before mutating an
            //incomplete legacy record. Overwritten previous values need not
            //be known; unchanged requests preserve current hair/cooldown.
            if (relation.growth_upper_82.Value > 0 && !relation.growth_lower_80.HasValue)
                throw new NotSupportedException("The original hair length request branch reads an unknown legacy field.");
            if (changed)
            {
                owner.cooldown_31a = requested != -1 && requested > owner.hair_210 ? (byte)32 : (byte)0;
                owner.hair_211 = requested;
            }
            relation.growth_previous_7e = relation.growth_value_7c;
            relation.growth_value_7c = relation.growth_upper_82.Value > 0
                ? (short)Math.Max(0, (int)relation.growth_lower_80.Value) : relation.growth_upper_82.Value;
            relation.flags_84[1] = 0;
            relation.flags_84[2] = 1;
        }

        private static ScenarioCommandResult Done(NativeCommandContext command)
            => ScenarioCommandResult.Completed((uint)command.Arguments.Count);
    }
}
