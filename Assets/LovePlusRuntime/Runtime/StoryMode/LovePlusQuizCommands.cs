using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Native QuizProcess is a transient child of the actual ScriptProcess.</summary>
    public static class LovePlusQuizCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public byte Replay;
            public Func<DateTime?> Clock;
            public LovePlusLoverModeState Lover;
            public DateTime? ProfileConfessionDate;
            public Func<string, string> TextResolver;
            public Func<LovePlusLoverQuizHistory> StartHistory;
            public bool? TextManagerPresent;
            public Func<ushort, ushort, string> ReadText;
            public Action<int, string> SetTextSlot;
            public Action Validate;
        }

        private sealed class Owner
        {
            public ScenarioGameState State;
            public LovePlusLoverQuizSession Session;
        }

        private sealed class Binding
        {
            public readonly ScenarioGameState State;
            public readonly Inputs Input = new();
            public bool Observed;
            public LovePlusLoverScriptProcessState PrivateProcess;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public bool Sealed;
            public bool Retired;
            public Owner Owner;
            public Action TextValidate;
            public Action SessionValidate;
            public ScenarioAsyncTicket QuestionTicket;
            public Binding(ScenarioRuntime runtime)
            {
                State = runtime.GameState;
                runtime.ExecutionResumed += (ticket, value) =>
                {
                    if (!ReferenceEquals(ticket, QuestionTicket)) return;
                    QuestionTicket = null;
                    // A retained input callback must not continue a retired VM
                    // even when its script returns directly after784.
                    try { ResolveProcess(runtime, this); }
                    catch (Exception error) { runtime.ReportExternalFailure(error); }
                };
            }
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private static readonly ConditionalWeakTable<LovePlusLoverScriptProcessState, Owner> owners = new();
        private static Binding For(ScenarioRuntime runtime) => bindings.GetValue(runtime, value => new Binding(value));

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            var binding = For(runtime);
            ValidateState(runtime, binding);
            if (binding.Sealed && binding.Input.ProcessPresent != input.ProcessPresent)
                throw new InvalidOperationException("An admitted Quiz Process cannot change presence.");
            binding.Observed = true;
            binding.Input.ProcessPresent = input.ProcessPresent;
            binding.Input.Replay = input.Replay;
            binding.Input.Clock = input.Clock ?? binding.Input.Clock;
            binding.Input.Lover = input.Lover ?? binding.Input.Lover;
            binding.Input.ProfileConfessionDate = input.ProfileConfessionDate ?? binding.Input.ProfileConfessionDate;
            binding.Input.TextResolver = input.TextResolver ?? binding.Input.TextResolver;
            binding.Input.StartHistory = input.StartHistory ?? binding.Input.StartHistory;
            binding.Input.TextManagerPresent = input.TextManagerPresent ?? binding.Input.TextManagerPresent;
            binding.Input.ReadText = input.ReadText ?? binding.Input.ReadText;
            binding.Input.SetTextSlot = input.SetTextSlot ?? binding.Input.SetTextSlot;
            binding.Input.Validate = input.Validate ?? binding.Input.Validate;
            ApplyConfiguration(binding);
        }

        public static void BindProcessFromObservedRuntime(ScenarioRuntime runtime, LovePlusLoverModeState lover = null,
            DateTime? profileConfessionDate = null, Action validate = null)
        {
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            var observed = LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var input);
            var prior = For(runtime);
            if (process == null && !observed && !prior.Observed)
                throw new NotSupportedException("Quiz has no observed ScriptProcess presence.");
            Bind(runtime, new Inputs
            {
                ProcessPresent = process != null || (observed ? input.ProcessPresent : prior.Input.ProcessPresent),
                Replay = process?.Replay ?? (observed ? input.Replay : prior.Input.Replay),
                Clock = () => runtime.ScriptInputClock,
                Lover = lover,
                ProfileConfessionDate = profileConfessionDate,
                StartHistory = () => new LovePlusLoverQuizHistory(runtime.GameState),
                Validate = validate
            });
        }

        public static void BindText(ScenarioRuntime runtime, LovePlusLoverDateTextScope scope,
            LovePlusFriendMailTextCatalog catalog, Action validate = null)
        {
            if (runtime == null || scope == null || catalog == null) throw new ArgumentNullException();
            var binding = For(runtime);
            ValidateState(runtime, binding);
            binding.Input.TextManagerPresent = true;
            binding.Input.ReadText = (category, item) => catalog.Resolve(category, item);
            binding.Input.SetTextSlot = scope.SetNativeSlot;
            binding.TextValidate = () =>
            {
                if (scope.IsDisposed) throw new ObjectDisposedException(nameof(LovePlusLoverDateTextScope));
                validate?.Invoke();
            };
        }

        public static void ConfigureSession(ScenarioRuntime runtime, LovePlusLoverModeState lover,
            DateTime? profileConfessionDate, Func<string, string> textResolver = null, Action validate = null)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            var binding = For(runtime);
            ValidateState(runtime, binding);
            // A standalone or embedded QuizContext explicitly admits a real
            // Process. Resolve a late-installed typed Process at first use.
            binding.Observed = true;
            binding.Input.Lover = lover ?? binding.Input.Lover;
            binding.Input.ProfileConfessionDate = profileConfessionDate ?? binding.Input.ProfileConfessionDate;
            binding.Input.TextResolver = textResolver ?? binding.Input.TextResolver;
            binding.Input.StartHistory ??= () => new LovePlusLoverQuizHistory(runtime.GameState);
            binding.Input.Clock = () => runtime.ScriptInputClock;
            binding.SessionValidate = validate ?? binding.SessionValidate;
            ApplyConfiguration(binding);
        }

        private static void ValidateState(ScenarioRuntime runtime, Binding binding)
        {
            if (binding.Retired || !ReferenceEquals(binding.State, runtime.GameState))
                throw new InvalidOperationException("Quiz belongs to a replaced scenario state.");
            binding.Input.Validate?.Invoke();
        }

        private static LovePlusLoverScriptProcessState ResolveProcess(ScenarioRuntime runtime, Binding binding)
        {
            ValidateState(runtime, binding);
            binding.SessionValidate?.Invoke();
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (process != null && binding.Observed && !binding.Input.ProcessPresent)
                throw new InvalidOperationException("Quiz's observed missing Process conflicts with the actual owner.");
            if (process == null && !binding.Observed)
            {
                if (!LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var input))
                    throw new NotSupportedException("Quiz requires observed ScriptProcess presence, replay and lifetime.");
                binding.Observed = true;
                binding.Input.ProcessPresent = input.ProcessPresent;
                binding.Input.Replay = input.Replay;
            }
            if (process == null && binding.Input.ProcessPresent)
                process = binding.PrivateProcess ??= new LovePlusLoverScriptProcessState(binding.Input.Replay);
            if (binding.Sealed && (!ReferenceEquals(binding.Process, process) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext)))
                throw new InvalidOperationException("Quiz belongs to a retired or replaced ScriptProcess.");
            if (!binding.Sealed)
            {
                binding.Process = process;
                binding.Stage = runtime.LoverDateStageContext;
                binding.Sealed = true;
            }
            if (process?.Kvs.IsDisposed == true || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("The Quiz ScriptProcess has retired.");
            return process;
        }

        private static Owner GetOwner(ScenarioRuntime runtime, Binding binding, LovePlusLoverScriptProcessState process)
        {
            var owner = owners.GetValue(process, _ =>
            {
                var session = new LovePlusLoverQuizSession();
                session.ValidateOwner = () =>
                {
                    if (process.Kvs.IsDisposed)
                        throw new InvalidOperationException("The Quiz parent Process has retired.");
                };
                return new Owner { State = runtime.GameState, Session = session };
            });
            if (!ReferenceEquals(owner.State, runtime.GameState))
                throw new InvalidOperationException("Quiz child has retired or belongs to another state.");
            binding.Owner = owner;
            ApplyConfiguration(binding);
            return owner;
        }

        private static void ApplyConfiguration(Binding binding)
        {
            if (binding.Owner == null) return;
            var quiz = binding.Owner.Session;
            quiz.Lover = binding.Input.Lover ?? quiz.Lover;
            quiz.ProfileConfessionDate = binding.Input.ProfileConfessionDate ?? quiz.ProfileConfessionDate;
            quiz.TextResolver = binding.Input.TextResolver ?? quiz.TextResolver;
        }

        public static LovePlusLoverQuizSession Session(ScenarioRuntime runtime)
        {
            var binding = For(runtime);
            var process = ResolveProcess(runtime, binding) ??
                throw new InvalidOperationException("There is no actual Quiz ScriptProcess.");
            return GetOwner(runtime, binding, process).Session;
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime == null || !bindings.TryGetValue(runtime, out var binding)) return;
            binding.Retired = true;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands, IScenarioPresentationSink presentation)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in new uint[] { 783, 784, 785, 786, 787, 788, 844, 845, 846 })
                commands.Register(native, context => Execute(context, presentation), replace: true);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context, IScenarioPresentationSink presentation = null)
        {
            var native = context.Operation.function_id;
            var argc = (uint)context.Arguments.Count;
            // Even an arity-only operation must reject a retained handler from
            // a retired VM. This does not instantiate the native +158 child.
            if (bindings.TryGetValue(context.Runtime, out var existing))
            {
                ValidateState(context.Runtime, existing);
                existing.SessionValidate?.Invoke();
            }
            if (argc == 0 && native is 783 or 785 or 787 or 788)
            {
                if (existing?.Sealed == true) ResolveProcess(context.Runtime, existing);
                return ScenarioCommandResult.Completed(argc);
            }
            // The default registry also serves deliberately ownerless VMs.
            // Its absent Process follows the original argc return; an explicitly
            // admitted production owner still requires its exact lifetime.
            if ((existing == null || !existing.Observed) &&
                LovePlusScriptProcessCommands.GetProcess(context.Runtime) == null &&
                !LovePlusReviewedStateQueryCommands.TryGetInputs(context.Runtime, out _))
                return ScenarioCommandResult.Completed(argc);
            var binding = For(context.Runtime);
            var process = ResolveProcess(context.Runtime, binding);
            if (process == null) return ScenarioCommandResult.Completed(argc);
            var quiz = GetOwner(context.Runtime, binding, process).Session;
            switch (native)
            {
                case 783:
                    Initialize(context, binding, process, quiz);
                    return ScenarioCommandResult.Completed(argc);
                case 784:
                    binding.QuestionTicket = quiz.Show(context.GameState, presentation);
                    return ScenarioCommandResult.Suspended(binding.QuestionTicket, argc);
                case 785:
                    return ScenarioCommandResult.Completed(quiz.CheckAnswer(context.RequireLastArgument()));
                case 786:
                    return ScenarioCommandResult.Completed(quiz.Correct);
                case 787:
                    quiz.SetCategory(context.RequireLastArgument());
                    return ScenarioCommandResult.Completed(argc);
                case 788:
                    var weekday = context.RequireLastArgument();
                    var category = quiz.CategoryFromWeek(weekday);
                    var value = ReadSubjectText(context.Runtime, binding, category, out var output);
                    quiz.SetCategoryFromWeek(weekday);
                    output?.Invoke(33, value);
                    return ScenarioCommandResult.Completed(argc);
                case 844:
                    return ScenarioCommandResult.Completed(quiz.IsFinished ? 1u : 0u);
                case 845:
                    return ScenarioCommandResult.Completed(quiz.CanRetry ? 1u : 0u);
                case 846:
                    quiz.Retry();
                    return ScenarioCommandResult.Completed(argc);
                default:
                    throw new ArgumentOutOfRangeException(nameof(context));
            }
        }

        private static string ReadSubjectText(ScenarioRuntime runtime, Binding binding, byte category,
            out Action<int, string> output)
        {
            binding.TextValidate?.Invoke();
            var input = binding.Input;
            var read = input.ReadText;
            output = input.SetTextSlot;
            var present = input.TextManagerPresent;
            if (!present.HasValue && LovePlusLoverFoodTextCommands.TryGetBoundInputs(runtime, out var text))
            {
                text.Validate?.Invoke();
                present = text.OutputPresent;
                read = text.ReadText ?? (text.Catalog == null ? null :
                    new Func<ushort, ushort, string>((table, index) => text.Catalog.Resolve(table, index)));
                output = text.SetSlot;
            }
            if (!present.HasValue)
                throw new NotSupportedException("Quiz weekday subject requires the actual replacement-text owner.");
            if (present == false)
            {
                output = null;
                //3e8fa8 still resolves the TRB label before checking8bfacc.
                return category < 5 ? (read ?? ((table, index) =>
                    LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(table, index)))(0x209, category) : string.Empty;
            }
            if (output == null)
                throw new NotSupportedException("Quiz subject text has no bound slot33 consumer.");
            return category < 5 ? (read ?? throw new NotSupportedException("Quiz subject text has no original TRB reader."))(0x209, category)
                : string.Empty;
        }

        private static void Initialize(NativeCommandContext context, Binding binding,
            LovePlusLoverScriptProcessState process, LovePlusLoverQuizSession quiz)
        {
            DateTime? clock = null;
            LovePlusLoverQuizHistory history = null;
            if (process.Replay == 0)
            {
                clock = binding.Input.Clock?.Invoke() ?? context.Runtime.ScriptInputClock;
                if (!clock.HasValue)
                    throw new NotSupportedException("Quiz initialization requires its captured ScriptProcess clock.");
                if (binding.Input.StartHistory == null)
                    throw new NotSupportedException("Quiz initialization requires its observed SaveRecord history owner.");
                history = binding.Input.StartHistory();
                new LovePlusLoverStatisticsState(context.GameState).RequireQuizHistory(20);
            }
            quiz.Initialize(context.RequireLastArgument());
            if (process.Replay != 0) return;
            history?.Append(clock.Value);
            LovePlusLoverQuizCommands.Initialize(context);
            new LovePlusLoverStatisticsState(context.GameState).RecordQuizClock(clock.Value);
        }
    }
}
