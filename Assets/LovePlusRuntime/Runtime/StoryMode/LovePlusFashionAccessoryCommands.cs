using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Original195/196/197/609 inputs from the actual Fashion manager
    /// and the182-captured FashionCheck. No renderer or generic native keys.</summary>
    public static partial class LovePlusFashionAccessoryCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public byte Replay;
            public Func<uint, LovePlusLoverFashionCheckAppearance> Fashion;
            public Func<uint, LovePlusLoverAppearanceState> Appearance;
            public Action<uint> AppearanceChanged;
            public Func<LovePlusLoverFashionCheckContext> Check;
            public Action Validate;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Inputs> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Inputs>();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, inputs);
        }

        public static bool TryReadBinding(ScenarioRuntime runtime, out Inputs inputs)
        {
            if (runtime == null) { inputs = null; return false; }
            return bindings.TryGetValue(runtime, out inputs);
        }

        private static Inputs Read(NativeCommandContext context)
        {
            if (bindings.TryGetValue(context.Runtime, out var inputs))
            {
                inputs.Validate?.Invoke();
                return inputs;
            }
            var process = context.Runtime.LoverScriptProcess ?? context.Runtime.LoverDateStageContext?.Process;
            if (process == null) return new Inputs { ProcessPresent = false };
            //Keep gates which do not read Fashion: invalid girl195 and replay
            //609 can complete from the known Process even before host binding.
            return new Inputs
            {
                Replay = process.Replay,
                Fashion = _ => throw new NotSupportedException("Accessory commands need the actual Process Fashion manager binding."),
                Check = () => throw new NotSupportedException("Accessory queries need the actual captured FashionCheck binding.")
            };
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(195, context =>
            {
                if (context.Arguments.Count == 0) return ScenarioCommandResult.Completed(0);
                var input = Read(context);
                var girl = context.RequireLastArgument();
                var fashion = input.ProcessPresent && girl < 3 ? input.Fashion?.Invoke(girl) : null;
                return ScenarioCommandResult.Completed(fashion == null ? 0 : (fashion.Flags70 >> 3) & 1);
            }, replace: true);
            commands.Register(196, context => ScenarioCommandResult.Completed(context.Arguments.Count == 0 ? 0 :
                ReadCheck(context)?.ReadAccessoryPosition() ?? 0), replace: true);
            commands.Register(197, context => ScenarioCommandResult.Completed(context.Arguments.Count == 0 ? 2 :
                ReadCheck(context)?.ReadAccessoryAppeal() ?? 2), replace: true);
            commands.Register(609, context =>
            {
                var arity = (uint)context.Arguments.Count;
                if (arity < 2) return ScenarioCommandResult.Completed(arity);
                var input = Read(context);
                if (!input.ProcessPresent || input.Replay != 0) return ScenarioCommandResult.Completed(arity);
                var girl = context.RequireLastArgument();
                var fashion = girl < 3 ? input.Fashion?.Invoke(girl) : null;
                if (fashion == null || fashion.Field58 == -1) return ScenarioCommandResult.Completed(arity);
                //421c98 acquires421f7c before testing the response value. Keep
                //its actual mode2 record and lazy initialization side effects.
                var appearance = input.Appearance?.Invoke(girl);
                var response = context.RequireArgument(context.Arguments.Count - 2);
                if (appearance != null)
                {
                    WritePreference(appearance, fashion.Field58, response);
                    //Acquisition may have initialized the real Appearance even
                    //when this response does not write a preference.
                    input.AppearanceChanged?.Invoke(girl);
                }
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
        }

        private static LovePlusLoverFashionCheckContext ReadCheck(NativeCommandContext context)
        {
            //196/197 use the same global singleton as183/184, even when
            //the querying Process does not own that check. Existing portable
            //component fixtures retain their explicit independent Check seam.
            if (LovePlusFashionFeedbackCheckCommands.IsBound(context.Runtime))
            {
                LovePlusFashionFeedbackCheckCommands.CurrentForProcess(context.Runtime);
                return LovePlusFashionFeedbackCheckCommands.CurrentGlobalContext;
            }
            return Read(context).Check?.Invoke();
        }

        public static bool WritePreference(LovePlusLoverAppearanceState appearance, short selector, uint response)
        {
            if (appearance == null || selector == -1 || response != 1 && response != 3) return false;
            var target = response == 1 ? appearance.accessory_requested_26e : appearance.accessory_banned_282;
            if (target?.Length != 10)
                throw new NotSupportedException("Original accessory preference history is unknown.");
            target[0] = selector;
            return true;
        }
    }
}
