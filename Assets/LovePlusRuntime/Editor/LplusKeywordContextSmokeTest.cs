using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusKeywordContextSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_LPLUS_KEYWORD_CONTEXT_OK: " + Verify(Directory.GetCurrentDirectory()));
        public static int Verify(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lplus_keyword_context_native.json")));
            var checks = 0;
            //Native32's former fixture aliased the camera owner to L+ memory.
            //Only the independently executed1f4f1c predicate is evidence here.
            if (new LovePlusLplusKeywordContext().Channel != 0)
                throw new InvalidOperationException("Original L+ constructor channel must be zero.");
            checks++;
            foreach (var row in proof["masks"])
            {
                if (LovePlusLplusKeywordContext.Allows(unchecked((short)(int)row[1]), unchecked((sbyte)(int)row[0])) != ((int)row[2] != 0))
                    throw new InvalidOperationException("L+ mask predicate differs from actual ARM: " + row);
                checks++;
            }
            return checks;
        }
    }
}
