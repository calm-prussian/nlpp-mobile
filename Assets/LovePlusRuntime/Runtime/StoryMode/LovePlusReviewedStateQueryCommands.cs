using System;
using System.Runtime.CompilerServices;
using LovePlus.Models;

namespace LovePlus.Scenario
{
    //The two independent fields written by3eab44 after BGParam resolution.
    //The effective logical ID alone cannot recover either original value.
    public interface IScenarioOriginalBackgroundIdentitySource
    {
        int CurrentRawBackground { get; }
        int CurrentBackgroundOverride { get; }
    }

    /// <summary>The actual ScriptContext owners captured by one VM launch.
    /// They are not save keys and must not borrow a later selected player.</summary>
    public static class LovePlusReviewedStateQueryCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public bool PlayerPresent = true;
            public byte Replay;
            public byte? CalendarMode;
            public Func<DateTime?> Clock;
            //The original fields are signed bytes. Explicit providers retain
            //raw ABI edges which cannot be represented by System.DateTime.
            public Func<sbyte?> Month;
            public Func<sbyte?> Hour;
            public Func<uint?> Weather;
            public Func<uint?> CourtRtcDays;
            public Func<byte?> Weekday;
            public Func<int> RawBackground;
            public Func<int> EffectiveBackground;
            //36285c's actual global Map root/category observation. Null
            //provider is an absent Map (category3); null result is unknown
            //legacy data and must retain the background owner's current key.
            public Func<int, int?> BackgroundImageCategory;
            public Func<byte?> ActionCategory;
            public LovePlusLoverCalendar Calendar;
            public Action Validate;
            public Action<uint, sbyte> FavoriteFashion;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Inputs> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Inputs>();

        private sealed class BackgroundState
        {
            //3efbec initializes both signed16 fields to-1. DatePlay's
            //3f4180 restarts share this owner; another VM gets fresh fields.
            public short Raw = -1;
            public short Override = -1;
            public bool Known = true;
            public bool Observed;
        }

        private static readonly ConditionalWeakTable<object, BackgroundState> backgrounds =
            new ConditionalWeakTable<object, BackgroundState>();

        private static BackgroundState Background(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            object owner = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            return backgrounds.GetValue(owner ?? runtime, _ => new BackgroundState());
        }

        public static void ObserveBackground(ScenarioRuntime runtime, int raw, int backgroundOverride)
        {
            var state = Background(runtime);
            state.Raw = unchecked((short)raw);
            state.Override = unchecked((short)backgroundOverride);
            state.Known = true;
            state.Observed = true;
        }

        public static void MarkBackgroundUnknown(ScenarioRuntime runtime) => Background(runtime).Known = false;

        public static int RawBackground(ScenarioRuntime runtime)
        {
            var state = Background(runtime);
            if (!state.Known) throw new NotSupportedException("The background command did not observe its actual raw resource ID.");
            return state.Raw;
        }

        public static int BackgroundOverride(ScenarioRuntime runtime)
        {
            var state = Background(runtime);
            if (!state.Known) throw new NotSupportedException("The background command did not observe its actual background override.");
            return state.Override;
        }

        public static int EffectiveBackground(ScenarioRuntime runtime)
            => EffectiveBackground(runtime, null);

        internal static int EffectiveBackground(ScenarioRuntime runtime, Func<int> explicitBackground)
        {
            var state = Background(runtime);
            if (!state.Known) throw new NotSupportedException("The background command did not observe its actual background fields.");
            if (!state.Observed && explicitBackground != null) return unchecked((short)explicitBackground());
            return state.Override != -1 ? state.Override : state.Raw;
        }

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime); bindings.Add(runtime, inputs);
        }

        private static Inputs Read(NativeCommandContext command)
        {
            if (!bindings.TryGetValue(command.Runtime, out var value)) return null;
            value.Validate?.Invoke();
            return value;
        }

        internal static bool TryGetInputs(ScenarioRuntime runtime, out Inputs inputs)
        {
            if (!bindings.TryGetValue(runtime, out inputs)) return false;
            inputs.Validate?.Invoke();
            return true;
        }

        public static int Period(DateTime clock)
        {
            var season = clock.Month / 3 % 4;
            var offset = (season == 0 ? 3 : season - 1) * 3;
            var table = LovePlusLoverDateStageClockTables.SeasonalHourThresholds;
            return clock.Hour < table[offset] ? 2 : clock.Hour < table[offset + 1] ? 0 :
                clock.Hour < table[offset + 2] ? 1 : 2;
        }

        public static uint Average(ScenarioGameState state)
        {
            var sum = 0;
            for (uint i = 0; i < 4; i++)
            {
                if (!state.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility(i), out var raw))
                    throw new NotSupportedException("Native99 requires the actual observed Player ability owner.");
                sum += unchecked((short)raw);
            }
            return unchecked((uint)(short)(sum >> 2));
        }

        public static bool IsPremiumTwilightMap(short map) => map == 1 || map == 2 || map == 303 ||
            map == 304 || map == 305 || map == 401 || map == 403 || map == 404 || map == 405 || map == 406 || map == 604;

        //3eab44's independent+25e: direct physical IDs use3624cc's reverse
        //lookup. An absent reverse row remains-1, not the raw resource ID.
        public static short RawBackgroundOverride(uint requested, uint resolved)
        {
            var table = LovePlusFriendSpotVisitTable.DirectBackgrounds;
            var direct = false;
            for (var i = 0; i < table.Length; i += 2)
                if (table[i] == unchecked((short)requested)) { direct = true; break; }
            if (!direct) return unchecked((short)requested);
            for (var i = 0; i < table.Length; i += 2)
                if (table[i] == unchecked((short)resolved)) return unchecked((short)table[i + 1]);
            return -1;
        }

        private static DateTime Clock(NativeCommandContext command, Inputs inputs) =>
            inputs.Clock?.Invoke() ?? command.Runtime.ScriptInputClock ??
            throw new NotSupportedException("This native query requires its captured ScriptProcess clock.");

        //56/128/129/130/1018 read the same ScriptProcess inputs. They have no
        //replay, arity, RNG or query-archive gate and never write save keys.
        public static ScenarioCommandResult ExecuteEnvironmentQuery(NativeCommandContext command, uint native)
        {
            var runtime = command.Runtime;
            var inputs = Read(command);
            var present = inputs?.ProcessPresent ?? (runtime.LoverScriptProcess != null ||
                runtime.LoverDateStageContext?.Process != null ||
                (native is not (616 or 663 or 746) && runtime.ScriptInputClock.HasValue));
            if (!present) return ScenarioCommandResult.Completed(native is 663 or 1018 ? 1u : 0u);
            if (runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("The environment query belongs to a retired Date Process.");
            uint result;
            switch (native)
            {
                case 56:
                    result = unchecked((uint)(short)(inputs?.EffectiveBackground != null
                        ? inputs.EffectiveBackground() : EffectiveBackground(runtime)));
                    break;
                case 128:
                case 663:
                    sbyte? month;
                    if (inputs?.Month != null) month = inputs.Month();
                    else
                    {
                        var capturedClock = inputs?.Clock != null ? inputs.Clock() : runtime.ScriptInputClock;
                        month = capturedClock.HasValue ? (sbyte?)capturedClock.Value.Month : null;
                    }
                    if (!month.HasValue) throw new NotSupportedException("The query requires its captured Process month.");
                    if (native == 663) { result = unchecked((uint)month.Value); break; }
                    result = month >= 3 && month <= 5 ? 0u : month >= 6 && month <= 8 ? 1u :
                        month >= 9 && month <= 11 ? 2u : month == 12 || month == 1 || month == 2 ? 3u : 4u;
                    break;
                case 129:
                case 130:
                    sbyte? hour;
                    if (inputs?.Hour != null) hour = inputs.Hour();
                    else if (inputs?.Clock != null)
                    {
                        var clock = inputs.Clock();
                        hour = clock.HasValue ? (sbyte?)clock.Value.Hour : null;
                    }
                    else hour = runtime.ScriptClockHour.HasValue ? unchecked((sbyte)runtime.ScriptClockHour.Value) :
                        (sbyte?)runtime.ScriptInputClock?.Hour;
                    if (!hour.HasValue) throw new NotSupportedException("The query requires its captured Process hour.");
                    var band = hour < 5 ? 0u : hour < 8 ? 1u : hour < 12 ? 2u :
                        hour < 15 ? 3u : hour < 18 ? 4u : hour < 21 ? 5u : 6u;
                    result = native == 129 ? band : band == 0 || band >= 5 ? 1u : 0u;
                    break;
                case 746:
                    var weekday = inputs?.Weekday != null ? inputs.Weekday() : runtime.LoverDateStageContext?.Clock.weekday ??
                        runtime.ScriptInputWeekday;
                    if (!weekday.HasValue) throw new NotSupportedException("Native746 requires its captured Process weekday.");
                    result = weekday.Value;
                    break;
                case 616:
                case 1018:
                    var weather = inputs?.Weather != null ? inputs.Weather() : runtime.ScriptWeather;
                    if (!weather.HasValue) throw new NotSupportedException("The query requires its captured Process weather.");
                    result = native == 616 ? weather.Value : weather.Value < 2 ? 1u : 0u;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(native));
            }
            return ScenarioCommandResult.Completed(result);
        }

        public static void ConfigureProcessQueries(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in new uint[] { 56, 128, 129, 130, 616, 663, 746, 1018 })
            {
                var id = native;
                commands.Register(id, c => ExecuteEnvironmentQuery(c, id), replace: true);
            }
        }

        public static void Configure(NativeCommandRegistry commands, IScenarioCameraSink camera)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            ConfigureProcessQueries(commands);
            commands.Register(29, command =>
            {
                var inputs = Read(command);
                if (inputs?.ProcessPresent != true) return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
                if (camera == null) return ScenarioCommandResult.Completed(uint.MaxValue);
                var source = camera as IScenarioCameraSelectorSource ??
                    throw new NotSupportedException("Native29 requires the actual active camera selector.");
                return ScenarioCommandResult.Completed(LovePlusRoomAuxiliaryData.CameraMode(unchecked((short)source.CurrentSelector)));
            }, replace: true);
            commands.Register(62, command =>
            {
                var inputs = Read(command);
                if (inputs?.ProcessPresent != true) return ScenarioCommandResult.Completed();
                var background = inputs.EffectiveBackground?.Invoke() ??
                    throw new NotSupportedException("Native62 requires the actual logical/background override.");
                background = unchecked((short)background);
                return ScenarioCommandResult.Completed(background == 151 || background == 152 || background == 153 || background == 164 ? 1u : 0u);
            }, replace: true);
            commands.Register(63, command =>
            {
                var inputs = Read(command);
                return ScenarioCommandResult.Completed(inputs?.ProcessPresent == true ? (uint)Period(Clock(command, inputs)) : 0u);
            }, replace: true);
            commands.Register(99, command =>
            {
                var inputs = Read(command);
                if (inputs?.ProcessPresent != true) return ScenarioCommandResult.Completed();
                if (inputs.Replay == 1) return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
                return ScenarioCommandResult.Completed(inputs.PlayerPresent ? Average(command.GameState) : 0u);
            }, replace: true);
            commands.Register(346, command =>
            {
                var inputs = Read(command);
                var arity = (uint)command.Arguments.Count;
                if (arity >= 2 && inputs?.ProcessPresent == true && inputs.Replay == 0)
                {
                    var girl = command.RequireLastArgument();
                    var rawPreference = command.RequireArgument(command.Arguments.Count - 2);
                    if (girl >= 3 || rawPreference == uint.MaxValue) return ScenarioCommandResult.Completed(arity);
                    if (inputs.FavoriteFashion == null) throw new NotSupportedException("Native346 requires its actual Fashion owner.");
                    inputs.FavoriteFashion(girl, unchecked((sbyte)rawPreference));
                }
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
            commands.Register(382, command =>
            {
                var inputs = Read(command);
                if (inputs?.ProcessPresent != true) return ScenarioCommandResult.Completed();
                if (inputs.Calendar == null || inputs.CalendarMode == 0)
                {
                    var weekday = inputs.Weekday?.Invoke() ?? (byte)Clock(command, inputs).DayOfWeek;
                    return ScenarioCommandResult.Completed(weekday % 7 == 0 ? 1u : 0u);
                }
                if (!inputs.CalendarMode.HasValue)
                    throw new NotSupportedException("Native382 requires its actual Context+99 calendar mode.");
                return ScenarioCommandResult.Completed(inputs.Calendar.IsSchoolHoliday(Clock(command, inputs)) ? 1u : 0u);
            }, replace: true);
            commands.Register(386, command =>
            {
                var inputs = Read(command);
                if (inputs?.ProcessPresent != true) return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
                if (inputs.Calendar == null) return ScenarioCommandResult.Completed();
                var selector = command.Arguments.Count == 0 ? 0u : command.RequireLastArgument();
                if (selector < 1 || selector > 7) return ScenarioCommandResult.Completed();
                return ScenarioCommandResult.Completed(inputs.Calendar.IsTodaySpecial(Clock(command, inputs), selector) ? 1u : 0u);
            }, replace: true);
            commands.Register(425, command =>
            {
                if (command.Arguments.Count == 0) return ScenarioCommandResult.Completed();
                var selector = command.RequireLastArgument();
                if (selector != 1 && selector != 3) return ScenarioCommandResult.Completed();
                var inputs = Read(command);
                if (inputs?.ProcessPresent != true || inputs.Calendar == null)
                    return ScenarioCommandResult.Completed();
                return ScenarioCommandResult.Completed(inputs.Calendar.IsTodaySpecial(Clock(command, inputs), selector) ? 1u : 0u);
            }, replace: true);
            commands.Register(395, command =>
            {
                var inputs = Read(command);
                if (command.Arguments.Count == 0 || inputs?.ProcessPresent != true) return ScenarioCommandResult.Completed();
                var girl = command.RequireLastArgument();
                if (girl >= 3) return ScenarioCommandResult.Completed();
                var category = inputs.ActionCategory?.Invoke() ??
                    throw new NotSupportedException("Native395 requires the actual Context+94 action category.");
                return ScenarioCommandResult.Completed(category == girl + 12 || category == girl + 15 ? 1u : 0u);
            }, replace: true);
            commands.Register(703, command => command.Arguments.Count == 3 && unchecked((byte)command.RequireLastArgument()) < 44
                ? LovePlusLoverScriptTextCommands.ExecuteBound(command)
                : ScenarioCommandResult.Completed((uint)command.Arguments.Count), replace: true);
            //A scene's actual516/517 snapshot binding replaces this absent
            //Camera owner result; it is not a remembered native815 save key.
            commands.Register(815, command => ScenarioCommandResult.Completed((uint)command.Arguments.Count), replace: true);
            commands.Register(852, command =>
            {
                var inputs = Read(command);
                if (command.Arguments.Count >= 2 && inputs?.ProcessPresent == true && inputs.PlayerPresent && inputs.Replay == 0)
                {
                    var girl = command.RequireLastArgument();
                    var kind = command.RequireArgument(command.Arguments.Count - 2) & 255u;
                    if (girl < 3 && kind < 8)
                        new LovePlusLoverEventDateHistory(command.GameState).Record(girl, kind, Clock(command, inputs));
                }
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            }, replace: true);
            commands.Register(1173, command =>
            {
                var inputs = Read(command);
                return ScenarioCommandResult.Completed(inputs?.ProcessPresent == true
                    ? unchecked((uint)(short)(inputs.RawBackground?.Invoke() ??
                        throw new NotSupportedException("Native1173 requires Process+25c's actual raw background."))) : 0u);
            }, replace: true);
            //3ad2d8/3ae99c use the global DatePlay owner. Actual date bindings
            //replace these absent-owner results, independently of Process.
            commands.Register(168, _ => ScenarioCommandResult.Completed(), replace: true);
            commands.Register(167, command => ScenarioCommandResult.Completed((uint)command.Arguments.Count), replace: true);
            commands.Register(1093, _ => ScenarioCommandResult.Completed(), replace: true);
        }
    }
}
