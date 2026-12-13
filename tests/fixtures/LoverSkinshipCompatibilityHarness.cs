using System;
using System.IO;
using LovePlus.Scenario.Editor;

public static class LoverSkinshipCompatibilityHarness
{
    public static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "kiss")
        {
            LoverKissSaveCompatibilitySmokeTest.RunAll(Directory.GetCurrentDirectory());
            Console.WriteLine("LOVEPLUS_KISS_SAVE_COMPATIBILITY_OK");
        }
        else
        {
            LoverSkinshipCompatibilitySmokeTest.RunAll();
            Console.WriteLine("LOVEPLUS_SKINSHIP_COMPATIBILITY_OK");
        }
    }
}
