using System;

namespace LovePlus.Scenario
{
    /// <summary>Original347/932/943..946 conversation writes. Requests affect
    /// future coordinates; the visible outfit is not replaced during dialogue.</summary>
    public static class LovePlusLoverAppearanceRequests
    {
        public static void Configure(NativeCommandRegistry commands, LovePlusLoverDateOutfit outfit,
            LovePlusLoverModeState lover, byte replay)
        {
            foreach (var command in new uint[] { 347, 932, 943, 944, 945, 946 })
            {
                var native = command;
                commands.Register(native, context =>
                {
                    if (native == 347 || native == 932)
                    {
                        if (native == 347 && context.Arguments.Count < 2)
                            return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                        if (outfit.Completed)
                            throw new InvalidOperationException("The hair length request's Date outfit has retired.");
                        if (!LovePlusRelationshipParameterCommands.TryGetBoundInputs(context.Runtime, out var inputs))
                            inputs = new LovePlusRelationshipParameterCommands.Inputs { Lover = lover, Replay = replay };
                        if (!ReferenceEquals(inputs.Lover, lover))
                            throw new InvalidOperationException("The hair length request cannot borrow another Date's Relationship.");
                        return LovePlusHairLengthRequestCommands.Execute(context, inputs, () =>
                        {
                            //932 does not read or initialize Appearance.
                            if (native == 347) outfit.Prepared.Owner = lover.Appearance.Copy();
                            outfit.Prepared.Relationship = lover.FashionRelationship.Copy();
                        });
                    }
                    if (outfit.Completed)
                        throw new InvalidOperationException("The appearance request's Date outfit has retired.");
                    if (!LovePlusRelationshipParameterCommands.TryGetBoundInputs(context.Runtime, out var appearanceInputs))
                        appearanceInputs = new LovePlusRelationshipParameterCommands.Inputs { Lover = lover, Replay = replay };
                    if (appearanceInputs.RelationshipPresent && appearanceInputs.ProcessPresent &&
                        !ReferenceEquals(appearanceInputs.Lover, lover))
                        throw new InvalidOperationException("Appearance request cannot borrow another Date's Relationship.");
                    return ExecuteRequest(context, appearanceInputs, () =>
                    {
                        outfit.SynchronizeAppearanceChanges();
                        outfit.Prepared.Relationship = lover.FashionRelationship.Copy();
                    });
                }, replace: true);
            }
        }

        internal static ScenarioCommandResult ExecuteRequest(NativeCommandContext context)
        {
            LovePlusRelationshipParameterCommands.TryGetBoundInputs(context.Runtime, out var inputs);
            return ExecuteRequest(context, inputs);
        }

        private static ScenarioCommandResult ExecuteRequest(NativeCommandContext context,
            LovePlusRelationshipParameterCommands.Inputs inputs, Action synchronize = null)
        {
            inputs?.Validate?.Invoke();
            var argc = context.Arguments.Count;
            var lover = inputs?.Replay == 0 ? MatchingLover(context, inputs) : null;
            if (lover != null)
            {
                Apply(checked((uint)context.Operation.function_id), argc < 2 ? 0u : context.RequireArgument(argc - 2),
                    lover.Appearance, lover.FashionRelationship);
                synchronize?.Invoke();
            }
            return ScenarioCommandResult.Completed((uint)argc);
        }

        internal static ScenarioCommandResult ReadFashionType(NativeCommandContext context)
        {
            LovePlusRelationshipParameterCommands.TryGetBoundInputs(context.Runtime, out var inputs);
            inputs?.Validate?.Invoke();
            return ReadFashionType(context, MatchingLover(context, inputs));
        }

        internal static ScenarioCommandResult ReadFashionType(NativeCommandContext context, LovePlusLoverModeState lover)
        {
            if (!Matches(context, lover)) return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            var style = lover.Appearance?.style_263 ??
                throw new NotSupportedException("The actual Lover fashion style field is unavailable.");
            return ScenarioCommandResult.Completed(unchecked((uint)(int)style));
        }

        private static LovePlusLoverModeState MatchingLover(NativeCommandContext context,
            LovePlusRelationshipParameterCommands.Inputs inputs) =>
            inputs?.ProcessPresent == true && inputs.RelationshipPresent && Matches(context, inputs.Lover)
                ? inputs.Lover : null;

        private static bool Matches(NativeCommandContext context, LovePlusLoverModeState lover)
        {
            var girl = context.Arguments.Count == 0 ? 0u : context.RequireLastArgument();
            return girl < 3 && lover?.HasNativeRecord == true && (lover.NativeMode == 2 || lover.NativeMode == 3) &&
                girl == (uint)lover.GirlId;
        }

        public static void Apply(uint native, uint value, LovePlusLoverAppearanceState owner,
            LovePlusLoverFashionRelationship relation)
        {
            if (native == 347 || native == 932)
            {
                LovePlusHairLengthRequestCommands.Apply(native, value, owner, relation);
                return;
            }
            if (owner == null) throw new NotSupportedException("The actual Lover appearance record is unavailable.");
            var unsigned = unchecked((byte)value);
            var signed = unchecked((sbyte)value);
            switch (native)
            {
                case 943:
                    if (unsigned == 2 && owner.hair_preferences_215?.Length != 72)
                        throw new NotSupportedException("The original hair preference matrix is unavailable.");
                    owner.hair_request_31e = unsigned;
                    if (unsigned == 2) Array.Clear(owner.hair_preferences_215, 0, 72);
                    break;
                case 944: owner.type_request_320 = unsigned; break;
                case 945: owner.color_request_31f = unsigned; break;
                case 946: owner.preference_264 = signed; break;
                default: throw new ArgumentOutOfRangeException(nameof(native));
            }
        }
    }
}
