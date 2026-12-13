using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>3f9ab4 reads unsigned Telephone+45 through this actual
    /// ScriptProcess+8c. It ignores arguments/replay and preserves arity when
    /// either owner is absent. It never reads the persistent answerphone type.</summary>
    public static class LovePlusTelephoneSpecialDayCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public bool TelephonePresent;
            public Func<byte> ReadSpecialDay;
            public Action Validate;
            public byte Replay;
            public Action<int, uint> WriteFlag;
        }

        private sealed class ProcessBinding
        {
            public ScenarioRuntime Runtime;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState TypedProcess;
            public LovePlusLoverDateStageContext DateStage;
            public LovePlusLoverScriptProcessState DateProcess;
            public bool ProcessPresent, TelephonePresent, Retired;
            public Func<byte> ReadSpecialDay;
            public Action Validate, ValidateHost;
            public byte Replay;
            public Action<int, uint> WriteFlag;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, ProcessBinding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, ProcessBinding>();
        private static readonly ConditionalWeakTable<LovePlusLoverTelephoneManagerSession.OutgoingCall, ProcessBinding> owners =
            new ConditionalWeakTable<LovePlusLoverTelephoneManagerSession.OutgoingCall, ProcessBinding>();

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(109, Execute, replace: true);
        }

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            if (bindings.TryGetValue(runtime, out var previous) && previous.Retired)
                throw new InvalidOperationException("A retired telephone ScriptProcess cannot be rebound.");
            bindings.Remove(runtime);
            bindings.Add(runtime, new ProcessBinding
            {
                Runtime = runtime, State = runtime.GameState,
                TypedProcess = runtime.LoverScriptProcess,
                DateStage = runtime.LoverDateStageContext, DateProcess = runtime.LoverDateStageContext?.Process,
                ProcessPresent = inputs.ProcessPresent, TelephonePresent = inputs.TelephonePresent,
                ReadSpecialDay = inputs.ReadSpecialDay, Validate = inputs.Validate,
                Replay = inputs.Replay, WriteFlag = inputs.WriteFlag
            });
        }

        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Inputs inputs)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            Bind(runtime, inputs);
            ConfigureHost(commands, runtime);
        }

        public static void ConfigureTransaction(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverTelephoneManagerSession.OutgoingCall owner, Func<bool> isActive)
        {
            if (commands == null || runtime == null || owner == null || isActive == null)
                throw new ArgumentNullException();
            if (owners.TryGetValue(owner, out var previous))
            {
                if (previous.Retired || !ReferenceEquals(previous.Runtime, runtime) ||
                    !bindings.TryGetValue(runtime, out var current) || !ReferenceEquals(current, previous))
                    throw new InvalidOperationException("Telephone transaction belongs to its original ScriptProcess VM.");
                ConfigureHost(commands, runtime);
                return;
            }
            //Formal telephone hosts already constructed their ScriptProcess
            //when Configure is called. Some model that process by the VM,
            //without a typed LoverScriptProcess component. That null is an
            //identity observation, not evidence that the native owner is absent.
            Configure(commands, runtime, new Inputs
            {
                ProcessPresent = true, TelephonePresent = true, ReadSpecialDay = owner.ReadSpecialDay,
                WriteFlag = (index, value) => owner.SetFlag(runtime.GameState, index, value),
                Validate = () =>
                {
                    if (!isActive()) throw new InvalidOperationException("Telephone transaction has retired.");
                }
            });
            owners.Add(owner, bindings.GetValue(runtime, _ => throw new InvalidOperationException("Missing telephone binding.")));
        }

        public static void BindHostValidation(ScenarioRuntime runtime, Action validate)
        {
            if (runtime == null || validate == null) throw new ArgumentNullException();
            if (!bindings.TryGetValue(runtime, out var binding) || binding.Retired)
                throw new InvalidOperationException("Telephone host validation requires its active transaction binding.");
            binding.ValidateHost = validate;
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && bindings.TryGetValue(runtime, out var binding)) binding.Retired = true;
        }

        private static void ConfigureHost(NativeCommandRegistry commands, ScenarioRuntime runtime)
        {
            foreach (var native in new uint[] { 109, 620 })
            {
                var id = native;
                commands.Register(id, context =>
                {
                    if (!ReferenceEquals(context.Runtime, runtime))
                        throw new InvalidOperationException("Telephone command belongs to another VM.");
                    return id == 109 ? Execute(context) : Execute620(context);
                }, replace: true);
            }
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context)
        {
            var arity = (uint)context.Arguments.Count;
            //An unbound registry has no Telephone+8c observation. In particular,
            //do not create or borrow a global manager for an unrelated VM.
            if (!bindings.TryGetValue(context.Runtime, out var binding)) return ScenarioCommandResult.Completed(arity);
            var runtime = context.Runtime;
            if (binding.Retired || !ReferenceEquals(binding.State, context.GameState) ||
                !ReferenceEquals(binding.TypedProcess, runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.DateStage, runtime.LoverDateStageContext) ||
                !ReferenceEquals(binding.DateProcess, runtime.LoverDateStageContext?.Process) ||
                runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("Telephone query belongs to a retired or replaced ScriptProcess.");
            binding.Validate?.Invoke();
            binding.ValidateHost?.Invoke();
            if (!binding.ProcessPresent || !binding.TelephonePresent) return ScenarioCommandResult.Completed(arity);
            if (binding.ReadSpecialDay == null)
                throw new NotSupportedException("The actual Telephone+45 reader is unavailable.");
            return ScenarioCommandResult.Completed(binding.ReadSpecialDay());
        }
        public static ScenarioCommandResult Execute620(NativeCommandContext context)
        {
            var arity = (uint)context.Arguments.Count;
            if (arity < 2) return ScenarioCommandResult.Completed(arity);
            if (!bindings.TryGetValue(context.Runtime, out var binding)) return ScenarioCommandResult.Completed(arity);
            //Reuse the same actual VM/transaction lifetime, without consuming
            //the109 value or borrowing the live manager's persistent record.
            var runtime = context.Runtime;
            if (binding.Retired || !ReferenceEquals(binding.State, context.GameState) ||
                !ReferenceEquals(binding.TypedProcess, runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.DateStage, runtime.LoverDateStageContext) ||
                runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("Telephone flag writer belongs to a retired ScriptProcess.");
            binding.Validate?.Invoke(); binding.ValidateHost?.Invoke();
            var replay = runtime.LoverScriptProcess?.Replay ?? runtime.LoverDateStageContext?.Process?.Replay ?? binding.Replay;
            if (!binding.ProcessPresent || !binding.TelephonePresent || replay != 0) return ScenarioCommandResult.Completed(arity);
            if (binding.WriteFlag == null) throw new NotSupportedException("The actual Telephone flag record is unavailable.");
            var flag = unchecked((sbyte)context.RequireLastArgument());
            if (flag >= 0 && flag < 64) binding.WriteFlag(flag, context.RequireArgument(context.Arguments.Count - 2));
            return ScenarioCommandResult.Completed(arity);
        }
    }
}
