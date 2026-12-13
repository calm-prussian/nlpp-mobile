using System;
using System.IO;
using LovePlus.Scenario;

public static class FriendMailSenderHarness
{
    public static void Main(string[] args)
    {
        var bytes = File.ReadAllBytes(args[0]);
        for (var offset = 0; offset < bytes.Length; offset += 20)
        {
            var row = new byte[20];
            Array.Copy(bytes, offset, row, 0, row.Length);
            var condition = new LovePlusFriendMailConditionRecord(offset / 20 + 1, row);
            for (var girl = 0; girl < 3; girl++)
                Console.WriteLine(condition.SenderSelector(girl));
        }
    }
}
