using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>One live scheduled scene's interaction manager. Nested scripts
    /// share the checkpoint state; no DatePlay or date skill owner is created.</summary>
    public sealed partial class LovePlusLoverScheduledSkinshipSession : IDisposable
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverModeState lover;
        private readonly Func<uint, LovePlusRelationshipState> friends;
        private readonly LovePlusPlayerActiveState playerActive;
        private readonly Func<int> background;
        private readonly Func<int, bool> legacyReady;
        private readonly LovePlusLoverCalendar calendar;
        private ScenarioRuntime runtime;
        private bool disposed;
        private int bindingGeneration;
        private byte? previousClockHour;
        private uint? previousWeather;
        public DateTime Clock { get; }
        public LovePlusLoverSkinshipHost Host { get; }
        public LovePlusLoverSkinshipControlOwner Control { get; }
        public LovePlusLoverScriptProcessState Process { get; }
        public LovePlusLegacySkinshipSession Legacy { get; private set; }

        public LovePlusLoverScheduledSkinshipSession(ScenarioGameState state, LovePlusProgressionState progression,
            LovePlusPlayerActiveState scriptActive, DateTime clock, LovePlusLoverCalendar calendar, Func<int> background,
            Func<uint> touchConditions, Func<int, bool> legacyReady)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            lover = progression.LoverMode;
            friends = progression.Relationship;
            //Native100 and RTM completion share the script Active transaction.
            //Skip 0x004c150c leaves ScriptContext+0x54 NULL (no script AP charges)
            //while StageContext+0x6c still binds Player (+0x0c PlayerActive, +0x30 Statistics).
            playerActive = scriptActive ?? progression.PlayerActive;
            this.background = background ?? throw new ArgumentNullException(nameof(background));
            this.calendar = calendar;
            this.legacyReady = legacyReady;
            if (calendar == null || touchConditions == null) throw new ArgumentNullException();
            Clock = clock;
            Host = new LovePlusLoverSkinshipHost(state, lover, background,
                _ => throw new InvalidOperationException("Scheduled interaction presenter was not bound."));
            Control = new LovePlusLoverSkinshipControlOwner(lover, null, Host.SetInterruptEnabled, Clock, Host.ReinitializeInterrupt);
            Process = new LovePlusLoverScriptProcessState(0, Control);
            Host.ConfigureInterludeEventKind(() => Control.KissEventKind);
            Host.ConfigureOrdinaryContext(() =>
            {
                var spot = background();
                var environment = LovePlusRenewalEnvironment.ResolveWithoutReputation(spot, Clock,
                    query => calendar.TryIsDay(Clock, query, out var value) ? value :
                        throw new NotSupportedException("Scheduled interaction calendar query unavailable: " + query),
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(Clock));
                var ability = new LovePlusPlayerAbilityState(state);
                return new LovePlusRenewalOrdinaryContext(environment.PersonEyeLevel, environment.SpecialSpot,
                    LovePlusRenewalAccidentBackground.Contains(spot), Clock, ability.TotalGrade, lover.Feeling.Value, touchConditions());
            });
            Host.KissCompletionHistoryRequested += RecordKissHistory;
        }

        public void Bind(NativeCommandRegistry commands, ScenarioRuntime value)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverScheduledSkinshipSession));
            if (commands == null || value == null || !ReferenceEquals(value.GameState, state))
                throw new InvalidOperationException("Scheduled interaction must share its checkpoint state.");
            if (value.LoverDateStageContext != null ||
                value.LoverSkinshipHost != null && !ReferenceEquals(value.LoverSkinshipHost, Host) ||
                value.LoverScriptProcess != null && !ReferenceEquals(value.LoverScriptProcess, Process))
                throw new InvalidOperationException("The runtime already belongs to another interaction scene.");
            if (runtime != null && (Host.ProgressRequested && Host.NativeResult == 0 ||
                runtime.PendingTicket?.Kind == ScenarioTicketKind.AllPresentation && runtime.RegisteredAsyncCommands.Contains(875u) ||
                Legacy?.Active == true || Legacy?.PendingTicket != null ||
                FoodInput?.PendingTicket != null || FoodManager?.PendingTicket != null || FoodKvsTicket != null))
                throw new InvalidOperationException("Finish or cancel the current interaction before rebinding its runtime.");
            Unbind();
            runtime = value;
            previousClockHour = runtime.ScriptClockHour;
            previousWeather = runtime.ScriptWeather;
            runtime.LoverSkinshipHost = Host;
            runtime.LoverScriptProcess = Process;
            LovePlusScriptProcessCommands.BindContextMode(runtime, 0);
            LovePlusSpotMoodCommands.BindHost(runtime, Clock, calendar, state, validate: () =>
            {
                if (disposed || !ReferenceEquals(this.runtime, value) || !ReferenceEquals(value.LoverScriptProcess, Process))
                    throw new InvalidOperationException("The ordinary interrupt environment has retired.");
            });
            runtime.ScriptClockHour = (byte)Clock.Hour;
            runtime.ScriptWeather = state.NativeWeather.weather;
            runtime.ExecutionStarted += OnStart;
            runtime.ScriptCallStarted += OnCall;
            runtime.ScriptCallReturned += OnReturn;
            var generation = bindingGeneration;
            Action<NativeCommandContext> validate = context => ValidateBinding(context, generation);
            Process.Configure(commands, validate);
            LovePlusTravelAppointmentCommands.Configure(commands, runtime, lover.Appointments, Process.Replay, validate);
            LovePlusTravelTicketValidity.Configure(commands, () => Clock, Process.Replay, validate: validate);
            commands.Register(962, context =>
            {
                validate(context);
                if (LovePlusLightweightQueryCommands.TryExecuteBound(context, 962, out var bound)) return bound;
                return ScenarioCommandResult.Completed(LovePlusLightweightQueryCommands.AbilityPointTotal(
                    axis => LovePlusLightweightQueryCommands.ReadAbilityAxis(state, axis)));
            }, replace: true);
            LovePlusRelationshipParameterCommands.Configure(commands, value, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = Process.Replay, ContextMode = 0, Lover = lover, Friends = friends,
                PlayerState = state, Validate = () =>
                {
                    if (disposed || generation != bindingGeneration || !ReferenceEquals(runtime, value))
                        throw new InvalidOperationException("Scheduled relationship parameters belong to a retired binding.");
                }
            }, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 94, 95, 96, 97, 857);
            LovePlusSharedFlagProcessOwners.BindState(value, 0, Process.Replay, () =>
            {
                if (disposed || generation != bindingGeneration || !ReferenceEquals(runtime, value))
                    throw new InvalidOperationException("Scheduled shared commands belong to a retired binding.");
            });
            LovePlusFoodProgressionCommands.BindProcess(value, () =>
            {
                if (disposed || generation != bindingGeneration || !ReferenceEquals(runtime, value))
                    throw new InvalidOperationException("Scheduled cooking commands belong to a retired binding.");
            });
            commands.Register(1090, context =>
            {
                validate(context);
                //57a528: without DatePlay, clear the live relationship+40;
                //558d98 also retains whether temporary+52 was ever set.
                lover.SetLegacyRelationship40(0);
                Control.OrdinaryReaction.ExitSkinshipScript();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(228, context =>
            {
                validate(context);
                return LovePlusLegacySkinshipResources.ExecuteReadyQuery(context, Process,
                    legacyReady == null ? null : () => legacyReady(lover.GirlId));
            }, replace: true);
            if (Legacy != null) BindLegacyCommands(commands);
        }

        // Attach only after Bind and resource adapters. The scheduled checkpoint
        // owns the task, player writes and script clock; presentation owns input.
        public LovePlusLegacySkinshipSession BindLegacy(NativeCommandRegistry commands,
            LovePlusLegacySkinshipResources resources, LovePlusLegacySkinshipSession.IKissHost presentation)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverScheduledSkinshipSession));
            if (runtime == null || commands == null || resources == null || presentation == null || Control.Resources == null)
                throw new InvalidOperationException("Bind the scheduled scene and resources before its legacy task.");
            if (Legacy != null) throw new InvalidOperationException("Scheduled legacy presentation is already bound.");
            Legacy = new LovePlusLegacySkinshipSession(lover, resources, Control.LegacyPoints, presentation,
                n => state.NextRandom(n), () => false, () => null, (flag, value) => state.WriteBitFlag(flag, value ? 1u : 0u),
                () => Control.Resources.Ssb, Control.OrdinaryReaction);
            Legacy.BindKissOwner(state, presentation, () => Control.KissEventKind, kind => Control.SetKissEventKind(kind),
                () => Control.CapturedBackground44,
                () => new LovePlusLoverScriptDateHistory(state).Record(Clock),
                () => new LovePlusLoverDateArchiveHistory(state).Append(1,
                    LovePlusLoverDateStageRules.Clock.FromDateTime(Clock), false),
                () => LovePlusLegacyKissPlayerState.QualifiesScheduledForever(state),
                () => playerActive?.RecordDailyEvent(0));
            BindLegacyCommands(commands);
            return Legacy;
        }

        private void BindLegacyCommands(NativeCommandRegistry commands)
        {
            Legacy.Configure(commands, runtime);
            Legacy.ConfigureKiss(commands);
            GuardSceneCommands(commands, 217, 218, 219, 220, 235, 862, 863,
                242, 243, 244, 245, 247, 248, 249, 252, 275, 225,
                1042, 1043, 239, 1041, 260, 250, 261, 266, 265, 254, 255, 259, 270, 267, 268);
        }

        // Call after installing presentation/resource adapters, which may replace
        // a handler installed by Bind (notably legacy-resource native228).
        public void GuardSceneCommands(NativeCommandRegistry commands, params uint[] ids)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverScheduledSkinshipSession));
            if (runtime == null || commands == null || ids == null)
                throw new InvalidOperationException("Bind the scheduled scene before guarding its adapters.");
            var generation = bindingGeneration;
            foreach (var id in ids)
            {
                if (!commands.TryGetHandler(id, out var handler))
                    throw new InvalidOperationException("Scheduled scene command is not registered: " + id);
                commands.Register(id, context =>
                {
                    ValidateBinding(context, generation);
                    return handler(context);
                }, replace: true);
            }
        }

        private void ValidateBinding(NativeCommandContext context, int generation)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverScheduledSkinshipSession));
            if (generation != bindingGeneration || !ReferenceEquals(context.Runtime, runtime) ||
                !ReferenceEquals(context.GameState, state) ||
                !ReferenceEquals(runtime?.LoverSkinshipHost, Host) || !ReferenceEquals(runtime?.LoverScriptProcess, Process))
                throw new InvalidOperationException("Scheduled interaction callback belongs to an inactive scene.");
        }

        private void RecordKissHistory()
        {
            //3f1700 checks scene replay/player owner, not DatePlay presence.
            LovePlusRenewalKissCompletion.Record(state, playerActive,
                Host.CapturedKissBackground, Control.KissEventKind, Clock, replay: false, hasPlayerOwner: true);
        }
        private void OnStart(ScenarioObjectIr value, int selector, IReadOnlyList<uint> args) => RefreshInterrupt();
        private void OnCall(ScenarioOperation operation, ScenarioObjectIr target) => RefreshInterrupt();
        private void OnReturn(ScenarioObjectIr returned, uint value) => RefreshInterrupt();
        private void RefreshInterrupt()
        {
            var token = runtime.CurrentScenarioObject?.route?.Key ?? 0;
            Process.InitializeInterrupt(LovePlusOrdinaryInterruptRules.Prohibited(token),
                unchecked((sbyte)runtime.TokenCallDepth), LovePlusOrdinaryInterruptRules.ScriptNumber(token) == 912,
                runtime);
        }
        private void Unbind()
        {
            bindingGeneration++;
            DisposePhotography();
            DisposeFood();
            Host.CancelPendingInteraction();
            if (runtime == null) return;
            runtime.ExecutionStarted -= OnStart;
            runtime.ScriptCallStarted -= OnCall;
            runtime.ScriptCallReturned -= OnReturn;
            // A newer owner may already have replaced either field. Teardown
            // may clear only our references and must not rewrite its clock.
            var ownsHost = ReferenceEquals(runtime.LoverSkinshipHost, Host);
            var ownsProcess = ReferenceEquals(runtime.LoverScriptProcess, Process);
            if (ownsHost && ownsProcess)
            {
                runtime.ScriptClockHour = previousClockHour;
                runtime.ScriptWeather = previousWeather;
            }
            if (ownsHost) runtime.LoverSkinshipHost = null;
            if (ownsProcess) runtime.LoverScriptProcess = null;
            runtime = null;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Legacy?.Dispose();
            Unbind();
            Host.KissCompletionHistoryRequested -= RecordKissHistory;
            Host.Dispose();
            Control.Dispose();
            LovePlusProcessKvsCommands.RetireProcess(Process);
        }
    }
}
