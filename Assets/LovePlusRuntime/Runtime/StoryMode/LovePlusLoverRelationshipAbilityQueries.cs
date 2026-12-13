using System;

namespace LovePlus.Scenario
{
    //Original376/377 use the actual eligible Process and the ability Player.
    //No Date singleton, calendar, inventory, RNG or historical eligibility bit.
    public static class LovePlusLoverRelationshipAbilityQueries
    {
        internal static void ConfigureDefault(NativeCommandRegistry commands)
        {
            commands.Register(376, Execute, replace: true);
            commands.Register(377, Execute, replace: true);
        }

        private static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            var runtime = command.Runtime;
            if (LovePlusScriptProcessCommands.GetProcess(runtime) == null ||
                !LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var input) ||
                !input.ProcessPresent || !input.RelationshipPresent || !input.PlayerPresent ||
                input.ContextMode != 0 || input.Lover?.NativeMode != 2 || !input.Lover.IsActive)
                return ScenarioCommandResult.Completed();

            input.Validate?.Invoke();
            var player = input.PlayerState ??
                throw new NotSupportedException("The seasonal query has no observed Player ability owner.");
            return ScenarioCommandResult.Completed(Read((uint)command.Operation.function_id, player, input.Lover));
        }

        public static uint Evaluate(uint native, int girl, int characterType, int feeling,
            Func<int, uint> readAbility)
        {
            if (native != 376 && native != 377) throw new ArgumentOutOfRangeException(nameof(native));
            if (girl < 0 || girl >= 3) return 0;
            if (LovePlusGirlFeelingRules.Level(characterType, feeling) < 3) return 0;
            var axis = native == 376 ? (girl == 0 ? 1 : girl == 1 ? 0 : 3) :
                (girl == 0 ? 2 : girl == 1 ? 3 : 1);
            if (readAbility == null) throw new ArgumentNullException(nameof(readAbility));
            //3efbc4 LDRSH ->3e0a44. Do not saturate a32-bit word before narrowing.
            return LovePlusLoverDatePowerRules.Grade(unchecked((short)readAbility(axis))) >= 4 ? 1u : 0u;
        }

        //The caller already represents the actual mode2 Process/Player owner;
        //missing portable fields are unknown, not original absent-owner zeros.
        //Only the selected ability is required, and only after the feeling gate.
        public static uint Read(uint native, ScenarioGameState state, LovePlusLoverModeState lover)
        {
            if (state == null || lover == null) throw new ArgumentNullException();
            if (!lover.IsActive || lover.NativeMode != 2)
                throw new InvalidOperationException("The actual applied mode2 relationship owner is required.");
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new NotSupportedException("The actual relationship type/feeling fields are unavailable.");
            return Evaluate(native, lover.GirlId, lover.CharacterType.Value, lover.Feeling.Value, axis =>
            {
                if (!state.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)axis), out var value))
                    throw new NotSupportedException("The selected actual Player ability field is unavailable.");
                return value;
            });
        }
    }
}
