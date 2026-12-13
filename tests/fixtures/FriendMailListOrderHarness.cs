using System;
using System.Globalization;
using System.Linq;
using LovePlus.Scenario;

public static class FriendMailListOrderHarness
{
    public static void Main(string[] args)
    {
        var factor = float.Parse(args[0], CultureInfo.InvariantCulture);
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            var entries = line.Length == 0 ? new string[0] : line.Split(',');
            var girls = entries.Select(value => int.Parse(value.Split(':')[0])).ToArray();
            var protection = entries.Select(value => value.Split(':')[1] == "1").ToArray();
            Console.WriteLine(string.Join(";", LovePlusFriendMailListOrder.Build(girls, protection, factor)
                .Select(table => string.Join(",", table.Select(value => value.ToString()).ToArray())).ToArray()));
        }
    }
}
