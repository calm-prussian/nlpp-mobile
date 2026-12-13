using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLplusScriptState
    {
        private void ConfigureAstrology(NativeCommandRegistry commands, Action<NativeCommandContext> guard)
        {
            commands.Register(478, command =>
            {
                guard(command);
                var order = BuildAstrologyOrder();
                var rank = command.Arguments.Count == 0 ? 0u : command.RequireLastArgument();
                //A32(array+rank-1) wraps for the top three u32 values.
                //Those and rank0 read the four RNG-wrapper bytes which the
                //real6ebe58 destructor has just cleared before this load.
                if (rank == 0 || rank >= 0xfffffffdu) return ScenarioCommandResult.Completed(0);
                if (rank > 12)
                    throw new NotSupportedException("Native478 rank above12 reads beyond the original astrology stack array.");
                return ScenarioCommandResult.Completed(order[rank - 1]);
            }, replace: true);
            commands.Register(479, command =>
            {
                guard(command);
                var order = BuildAstrologyOrder();
                var astrology = command.Arguments.Count == 0 ? 0u : command.RequireLastArgument();
                for (var index = 0; index < order.Length; index++)
                    if (order[index] == astrology) return ScenarioCommandResult.Completed((uint)(index + 1));
                return ScenarioCommandResult.Completed(uint.MaxValue);
            }, replace: true);
            commands.Register(480, command =>
            {
                guard(command);
                if (profile == null)
                    throw new NotSupportedException("The actual L+ task Profile birthday is unavailable.");
                return ScenarioCommandResult.Completed(PlayerAstrology(profile.BirthMonth, profile.BirthDay));
            }, replace: true);
        }

        private uint[] BuildAstrologyOrder()
        {
            //The original calls1f4f30 twice, first for day and then month.
            //A month rollover between those reads deliberately mixes fields.
            var day = clock().Day;
            var month = clock().Month;
            var random = new ScenarioGameState();
            random.BindRandomStream(new ScenarioRandomStream(unchecked((uint)(day + month * 100))));
            var order = new uint[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
            for (var index = 0; index < order.Length; index++)
            {
                //1f5424 swaps with the entire array each time; this is not
                //the shrinking-range shuffle used by the blood-type web page.
                var selected = random.NextRandom(12);
                var previous = order[index];
                order[index] = order[selected];
                order[selected] = previous;
            }
            return order;
        }

        private static uint PlayerAstrology(int month, int day)
        {
            //7d92d0 stores(star,month,day). Each threshold is constructed in
            //the birthday's own year; Profile has a validated calendar month
            //and day, so this comparison preserves the exact original order.
            var thresholds = LovePlusLplusAstrologyRows.BirthdayThresholds;
            for (var index = 0; index < thresholds.Length; index += 3)
                if (month < thresholds[index + 1] ||
                    month == thresholds[index + 1] && day <= thresholds[index + 2])
                    return (uint)thresholds[index];
            return (uint)thresholds[0];
        }
    }
}
