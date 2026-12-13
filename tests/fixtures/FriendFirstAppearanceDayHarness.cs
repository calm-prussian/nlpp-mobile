using System;
using System.IO;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;

public static class FriendFirstAppearanceDayHarness
{
    public static void Main(string[] args)
    {
        FriendFirstAppearanceDaySmokeTest.Verify(
            LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(args[0])));
        Console.WriteLine("LOVEPLUS_FRIEND_FIRST_APPEARANCE_DAY_OK");
    }
}
