using System;
namespace LovePlus.Scenario
{
    //3fde68/native321 writes ScriptProcess+274. This instance belongs to one
    //ScriptProcess with no global DatePlay owner.
    public sealed class LovePlusSkipLocationChoice
    {
        private static readonly int[] TheaterChoices = { 6, 10, 6, 10, 7, 10, 7, 10, 7, 9, 7, 9, 8, 9, 8, 9, 8, 6, 8, 6, 9, 6, 9, 6, 9, 11, 9, 11, 10, 11, 10, 11, 10, 8, 10, 8, 11, 8, 11, 8, 11, 7, 11, 7, 6, 7, 6, 7, 6, 11, 6, 11, 8, 11, 8, 11, 8, 10, 8, 10, 9, 10, 9, 10, 9, 8, 9, 8, 7, 8, 7, 8, 7, 6, 7, 6, 11, 6, 11, 6, 11, 7, 11, 7, 10, 7, 10, 7, 10, 6, 10, 6, 7, 6, 7, 6, 7, 9, 7, 9, 6, 9, 6, 9 };
        private static readonly int[] TheaterMapping = { 0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5 };
        private ScenarioRuntime boundRuntime;
        private short? standaloneSelection;
        public short? SelectedLocation => boundRuntime == null
            ? standaloneSelection : LovePlusFriendSpotVisitCommands.ReadSelectedSpot(boundRuntime);
        public static short Resolve(uint background, uint argument, DateTime clock)
            => Resolve(background, argument, () => clock, () => 1u);

        internal static short Resolve(uint background, uint argument, Func<DateTime> clock, Func<uint> theaterSelection)
        {
            var map = LovePlusMapBackgroundRules.MainMap(background);
            switch (map)
            {
                case 3:
                    var selector = theaterSelection() == 0 ? 1u : 0u;
                    var program = ReadTheaterChoice(clock(), selector);
                    if (program < TheaterMapping.Length) map = 10201 + TheaterMapping[program];
                    break;
                case 103: if (argument >= 1 && argument <= 3) map = 10500 + (int)argument; break;
                case 105: if (argument >= 1 && argument <= 7) map = 10600 + (int)argument; break;
                case 205: if (argument >= 1 && argument <= 3) map = 10900 + (int)argument; break;
                case 301:
                    var movie = LovePlusFriendSpotVisitTable.Weeks[WeekIndex(clock()) * 2];
                    if (movie >= 0 && movie < 6) map = 11001 + movie;
                    break;
                case 302:
                    if (argument >= 1 && argument <= 6) map = 11100 + (int)argument + (argument >= 4 ? 1 : 0);
                    break;
                case 602: if (argument >= 1 && argument <= 6) map = 12000 + (int)argument; break;
            }
            return unchecked((short)map);
        }
        public static uint ReadTheaterChoice(DateTime clock, uint selector)
        {
            var week = WeekIndex(clock);
            return unchecked((uint)TheaterChoices[week * 2 + (selector == 1 ? 1 : 0)]);
        }
        private static int WeekIndex(DateTime clock)
        {
            var date = new LovePlusOriginalCalendarDate(clock.Year, clock.Month, clock.Day, LovePlusOriginalCalendarDateSeed.Id);
            return LovePlusFriendSpotVisitCommands.OriginalWeek(date) - 1;
        }

        // 401fb4 -> 3efb50: the alternate seaside background is seasonal
        // and only appears between the native dawn and night thresholds.
        internal static uint ResolveSeasidePark(DateTime clock)
        {
            if (clock.Month < 3 || (clock.Month >= 6 && clock.Month <= 9)) return 105;
            var season = clock.Month / 3 - 1;
            var hours = LovePlusLoverDateStageClockTables.SeasonalHourThresholds;
            return clock.Hour >= hours[season * 3] && clock.Hour < hours[season * 3 + 2] ? 107u : 105u;
        }

        public void Configure(NativeCommandRegistry commands, DateTime clock, Func<int> background)
        {
            ConfigureLocation(commands, clock, background);
            ConfigureVenueQueries(commands, isolatedClock: clock);
        }

        internal void ConfigureLocation(NativeCommandRegistry commands, DateTime clock, Func<int> background)
        {
            if (background == null) throw new ArgumentNullException(nameof(background));
            commands.Register(321, context =>
            {
                if (context.Arguments.Count > 0)
                {
                    if (LovePlusFriendSpotVisitCommands.HasBinding(context.Runtime))
                    {
                        var result = LovePlusFriendSpotVisitCommands.SetSelectedSpot(context);
                        boundRuntime = context.Runtime;
                        return result;
                    }
                    standaloneSelection = Resolve(unchecked((uint)background()), context.RequireLastArgument(), clock);
                }
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }

        internal static void ConfigureVenueQueries(NativeCommandRegistry commands,
            LovePlusScriptGlobalInputs globals = null, DateTime? isolatedClock = null)
        {
            foreach (var id in new uint[] { 373, 374, 375, 383, 1001, 1002, 1003 })
                commands.Register(id, command => ExecuteVenueQuery(command, globals, isolatedClock), replace: true);
        }

        private static ScenarioCommandResult ExecuteVenueQuery(NativeCommandContext command,
            LovePlusScriptGlobalInputs globals, DateTime? isolatedClock)
        {
            var id = command.Operation.function_id;
            var count = (uint)command.Arguments.Count;
            if (id == 1001 && count == 0) return ScenarioCommandResult.Completed();
            if (!isolatedClock.HasValue && LovePlusScriptProcessCommands.GetProcess(command.Runtime) == null)
                return ScenarioCommandResult.Completed(id == 383 ? 105u : id == 1003 ? count : 0u);

            var clock = isolatedClock ?? command.Runtime.ScriptInputClock;
            if (!clock.HasValue && LovePlusReviewedStateQueryCommands.TryGetInputs(command.Runtime, out var input))
                clock = input.Clock?.Invoke();
            var captured = clock ?? throw new NotSupportedException("The venue query has no captured Process calendar.");
            if (id == 383) return ScenarioCommandResult.Completed(ResolveSeasidePark(captured));
            if (id == 373 || id == 1001)
            {
                var selector = count != 0 ? command.RequireLastArgument() :
                    LovePlusCinemaDateCommands.ReadVenueSelection(command.Runtime, globals) == 0 ? 1u : 0u;
                var movie = ReadTheaterChoice(captured, selector);
                return ScenarioCommandResult.Completed(id == 373 ? movie : (uint)TheaterMapping[movie]);
            }

            //The programme and its category come from the same Process week.
            var week = WeekIndex(captured);
            var liveHouse = id == 374 || id == 1002;
            var programme = liveHouse ? LovePlusMovieEventTable.LiveHousePrograms[week] :
                LovePlusMovieEventTable.EventHallPrograms[week];
            if (id == 1002) return ScenarioCommandResult.Completed(LovePlusMovieEventTable.LiveHouseTypes[programme]);
            if (id == 1003) return ScenarioCommandResult.Completed(LovePlusMovieEventTable.EventHallTypes[programme]);
            return ScenarioCommandResult.Completed(programme);
        }
    }
}
