using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Live ordinary ScriptProcess event selectors and +238/+240/
    /// +248/+250 token caches. The scheduled checkpoint owns all writes.</summary>
    public sealed class LovePlusLoverOrdinaryEventSession : IDisposable
    {
        private readonly ScenarioRuntime runtime;
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverScriptProcessState process;
        private readonly LovePlusProgressionState progression;
        private readonly LovePlusLoverCallingConditionContext conditions;
        private readonly Func<int, DateTime, bool> specialSpot;
        private readonly DateTime clock;
        private LovePlusFriendConditionDatabase database;
        private LovePlusLoverCallingTalkResolver talks;
        private bool disposed, started;
        private uint selectedNative = uint.MaxValue;
        private ulong selectedToken;
        public ulong CafeToken { get; private set; }
        public ulong MoveToken { get; private set; }
        public ulong WalkingToken { get; private set; }

        public LovePlusLoverOrdinaryEventSession(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusProgressionState progression, LovePlusPlayerProfile profile, LovePlusLoverDayState day,
            DateTime clock, Func<int, DateTime, bool> specialSpot = null)
            : this(runtime, commands, progression, profile, day, clock, specialSpot, false, false, null, null, null, null, null) { }

        public static LovePlusLoverOrdinaryEventSession CreateDeferred(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusProgressionState progression, LovePlusPlayerProfile profile, LovePlusLoverDayState currentDay,
            DateTime clock, byte? category, byte? grade, short? map, Func<int, DateTime, bool> specialSpot = null) =>
            new LovePlusLoverOrdinaryEventSession(runtime, commands, progression, profile, currentDay, clock,
                specialSpot, true, false, null, null, category, grade, map);

        public static LovePlusLoverOrdinaryEventSession CreateSkip(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusProgressionState progression, LovePlusPlayerProfile profile, LovePlusLoverDayState currentDay,
            DateTime clock, DateTime entryClock, byte weekday, byte? category, byte? grade, short? map,
            Func<int, DateTime, bool> specialSpot = null) =>
            new LovePlusLoverOrdinaryEventSession(runtime, commands, progression, profile, currentDay, clock,
                specialSpot, true, true, entryClock, weekday, category, grade, map);

        private LovePlusLoverOrdinaryEventSession(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusProgressionState progression, LovePlusPlayerProfile profile, LovePlusLoverDayState day,
            DateTime clock, Func<int, DateTime, bool> specialSpot, bool deferred, bool skipMode,
            DateTime? skipEntryClock, byte? skipWeekday, byte? category, byte? grade, short? map)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            if (commands == null || profile == null || day?.HasClockOwner != true ||
                !deferred && (day.Plan == null || day.Plan.ActiveSlot >= 4) ||
                progression.LoverMode?.IsActive != true || runtime.LoverScriptProcess == null ||
                runtime.LoverScriptProcess.Replay == 1 || runtime.LoverDateStageContext != null ||
                runtime.LoverOrdinaryEvents != null || runtime.Status != ScenarioRuntimeStatus.Idle)
                throw new ArgumentException("One unused live ordinary RTM process and its actual owners are required.");
            if (!deferred)
            {
                var action = day.Plan.Record(day.Plan.ActiveSlot);
                if (action.Event?.Type != 3 || action.Event.Date != clock || action.Grade >= 5)
                    throw new ArgumentException("Ordinary selectors require the actual selected action and script clock.");
                category = action.Category; grade = action.Grade;
                map = LovePlusLoverActionLocation.Resolve(action.Action);
            }
            LovePlusLoverHomeActionGrade.ConfigureQuery(commands, grade);
            state = runtime.GameState;
            process = runtime.LoverScriptProcess;
            this.clock = clock;
            this.specialSpot = specialSpot;
            // 3f1d9c copies Process+120 (Calendar, NULL in Skip 4c150c) and Process+e5 (+b5 = 0 in Skip 4c150c).
            var input = new LovePlusLoverDreamProgressionInput(progression, clock,
                dayKind: skipWeekday,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                scenarioState: runtime.GameState, playerProfile: profile, weatherAvailable: true,
                currentDay: day, calendarEnabled: !skipMode)
            {
                NativeClockTime = skipEntryClock ?? day.ObservedAt,
                IsFriendContext = false,
                IgnoreFixedStudySessionCapacity = !skipMode,
                CurrentActionCategory = category, CurrentActionGrade = grade, CurrentActionLocation = map
            };
            conditions = new LovePlusLoverCallingConditionContext(runtime.GameState, input,
                () => runtime.ScriptBackground, clock, profile, progression.LoverMode);
            runtime.LoverOrdinaryEvents = this;
            runtime.ExecutionStarted += OnStart;
            foreach (var id in new uint[] { 144, 145, 203, 206, 315 })
            {
                var native = id;
                Register(commands, native, c => Select(c, native));
            }
            Register(commands, 304, c =>
            {
                runtime.CommandTalkScriptToken = SelectedGirl < 3 ? PickCommandTalk(Database, SelectedGirl,
                    Evaluate, runtime.GameState) : 0;
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            });
            Register(commands, 305, _ => ScenarioCommandResult.Completed(
                LovePlusFriendModeNativeRules.CommandTalkGirl(runtime.CommandTalkScriptToken)));
            Register(commands, 306, c => LovePlusStoryTalkCommands.Call(c, runtime.CommandTalkScriptToken));
            Register(commands, 204, c => Call(CafeToken, c));
            Register(commands, 205, c => ScenarioCommandResult.Completed(LovePlusLoverCallingTalkResolver.IsNameChange(CafeToken) ? 1u : 0u));
            Register(commands, 207, c => Call(MoveToken, c));
            Register(commands, 208, c => ScenarioCommandResult.Completed(MoveToken == 0 ? 0u : 1u));
            Register(commands, 341, new LovePlusOutingEncounterQuery(clock, progression).Execute);
            Register(commands, 316, c => Call(WalkingToken, c));
            LovePlusSpotMoodCommands.BindHost(runtime, clock,
                new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, progression.LoverMode.GirlId), state);
            Register(commands, 859, LovePlusSpotMoodCommands.Execute);
        }

        private LovePlusFriendConditionDatabase Database => database ??= LovePlusFriendConditionDatabase.LoadFromResources();
        private LovePlusLoverCallingTalkResolver Talks => talks ??= LovePlusLoverCallingTalkResolver.LoadFromResources();
        private uint SelectedGirl => LovePlusLoverOrdinaryEventData.SelectedGirl(
            unchecked((byte)progression.LoverMode.NativeMode), unchecked((uint)progression.LoverMode.GirlId));

        private void Register(NativeCommandRegistry commands, uint native, NativeCommandHandler handler)
        {
            commands.Register(native, c =>
            {
                if (disposed || !ReferenceEquals(c.Runtime, runtime) || !ReferenceEquals(runtime.LoverOrdinaryEvents, this))
                    throw new ObjectDisposedException(nameof(LovePlusLoverOrdinaryEventSession));
                if (!ReferenceEquals(runtime.GameState, state) || !ReferenceEquals(runtime.LoverScriptProcess, process) ||
                    runtime.LoverDateStageContext != null)
                    throw new InvalidOperationException("Ordinary selection belongs to a replaced ScriptProcess.");
                return handler(c);
            }, replace: true);
        }

        private void OnStart(ScenarioObjectIr script, int entry, IReadOnlyList<uint> arguments)
        {
            if (disposed || started) throw new InvalidOperationException("Ordinary selectors belong to one root process.");
            started = true;
            //3f4180 clears process-local caches once, not at nested CALL.
            CafeToken = MoveToken = WalkingToken = runtime.CommandTalkScriptToken = 0;
            selectedNative = uint.MaxValue; selectedToken = 0;
        }

        private ScenarioCommandResult Select(NativeCommandContext c, uint native)
        {
            if (c.Arguments.Count == 0) return ScenarioCommandResult.Completed();
            var girl = c.RequireLastArgument();
            ulong token;
            switch (native)
            {
                case 145:
                    token = LovePlusLoverOrdinaryEventData.FixedToken(girl); break;
                case 144:
                    token = girl < 3 ? new LovePlusLoverDateEventResolver(Database, runtime.GameState.ReadBitFlag).Resolve(girl,
                        Evaluate, bound => (int)runtime.GameState.NextRandom((uint)bound))?.Token ?? 0 : 0;
                    break;
                case 203:
                    //3a6f18 precedes even an invalid girl's empty cafe query.
                    if (!LovePlusKissSessionCounters.TryConsumeCafeThreshold(runtime.GameState, out _))
                        throw new InvalidOperationException("Ordinary cafe pending kiss-start counter is unavailable.");
                    CafeToken = token = girl < 3 ? Talks.Resolve("cafe", (int)girl, Evaluate, runtime.GameState) : 0;
                    break;
                case 206:
                    MoveToken = token = girl < 3 ? Talks.Resolve("move", (int)girl, Evaluate, runtime.GameState) : 0;
                    break;
                case 315:
                    //Live mode0 bypasses collection for another girl. Preserve
                    //its fixed fallback and zero RNG use, not a filtered query.
                    WalkingToken = token = girl >= 3 ? 0 : girl != SelectedGirl
                        ? LovePlusLoverCallingTalkResolver.Fallback("walking", (int)girl)
                        : Talks.Resolve("walking", (int)girl, Evaluate, runtime.GameState);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(native));
            }
            selectedNative = native; selectedToken = token;
            return native == 144 || native == 145 ? Call(token, c) : ScenarioCommandResult.Completed((uint)c.Arguments.Count);
        }

        private static ScenarioCommandResult Call(ulong token, NativeCommandContext c) =>
            token == 0 ? ScenarioCommandResult.Completed((uint)c.Arguments.Count) :
                ScenarioCommandResult.CallingScript(token, (uint)c.Arguments.Count);

        public bool TryReadSelectedToken(uint native, out ulong token)
        {
            token = 0;
            if (disposed || selectedNative != native) return false;
            token = selectedToken; return true;
        }

        private bool Evaluate(LovePlusFriendConditionPredicate p)
        {
            switch (p.Selector)
            {
                case 55:
                    var weather = runtime.ScriptWeather ?? throw new InvalidOperationException("Ordinary process weather is unavailable.");
                    return (p.Argument == 4 ? weather <= 1 : p.Argument == 5 ? weather == 2 || weather == 3 :
                        weather == p.Argument) != (p.Operand != 0);
                case 161:
                    //3ae3b4 has the explicit absent-Date result -1.
                    return LovePlusLoverDateLocationConditionRules.MatchesSelectedMap(-1, p.Argument);
                case 198:
                    return LovePlusLoverDateLocationConditionRules.EvaluateSpecialSpot(p.Argument, p.Operand,
                        false, null, clock, specialSpot);
                default: return conditions.Evaluate(p);
            }
        }

        public static IReadOnlyList<LovePlusLoverDateEventResolver.Candidate> CollectCommandTalk(
            LovePlusFriendConditionDatabase database, uint girl, Func<LovePlusFriendConditionPredicate, bool> evaluate,
            Func<uint, uint> readResultFlag = null)
        {
            var names = LovePlusLoverOrdinaryEventData.CommandTalkQueries(girl);
            foreach (var name in names)
                if (!database.ContainsQuery(name)) throw new InvalidOperationException("Missing original Lover304 query: " + name);
            return LovePlusLoverDateEventResolver.MergeQualifiedQueries(
                names.Select(LovePlusFriendConditionDatabase.NameHash).ToArray(),
                hash => database.Evaluate(hash, evaluate, LovePlusFriendConditionDatabase.OriginalResultCount, readResultFlag));
        }

        private static ulong PickCommandTalk(LovePlusFriendConditionDatabase database, uint girl,
            Func<LovePlusFriendConditionPredicate, bool> evaluate, ScenarioGameState state) =>
            LovePlusLoverDateEventResolver.Pick(CollectCommandTalk(database, girl, evaluate, state.ReadBitFlag),
                bound => (int)state.NextRandom((uint)bound))?.Token ?? 0;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            runtime.ExecutionStarted -= OnStart;
            if (ReferenceEquals(runtime.LoverOrdinaryEvents, this)) runtime.LoverOrdinaryEvents = null;
        }
    }
}
