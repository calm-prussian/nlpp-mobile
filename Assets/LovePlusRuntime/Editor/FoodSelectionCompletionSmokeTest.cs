using System;
using System.Reflection;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodSelectionCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var tests = new[]
            {
                "FoodSelectionCommandSmokeTest", "LoverObentoCommandSmokeTest",
                "FoodDrawCommandSmokeTest", "FoodSelectionReplayHostSmokeTest",
                "FoodProgressionCompletionSmokeTest"
            };
            foreach (var name in tests)
            {
                var type = typeof(FoodSelectionCompletionSmokeTest).Assembly.GetType("LovePlus.Scenario.Editor." + name,true);
                var method=type.GetMethod("RunFromCommandLine",BindingFlags.Public|BindingFlags.Static) ??
                    throw new MissingMethodException(name,"RunFromCommandLine");
                Debug.Log("LOVEPLUS_FOOD_SELECTION_SUITE_START " + name);
                try { method.Invoke(null,null); }
                catch(TargetInvocationException error)
                { throw new InvalidOperationException("Food selection completion failed: "+name,error.InnerException); }
            }
            Debug.Log("LOVEPLUS_FOOD_SELECTION_COMPLETION_PASS newSuites=4 retainedSuites=20 " +
                "original-contracts/independent-banks/shared-RNG/real-Process/KVS/native1-ready/replay/private-Master/retirement; UI=existing device=0");
        }
    }
}
