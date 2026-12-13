using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScriptCalendarSmokeTest
    {
        public static int Verify(string root)
        {
            var rows = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/script_calendar_native.json")))["rows"];
            foreach (var row in rows)
            {
                var actual = LovePlusScriptCalendarCommands.ReadByte((bool)row["present"] ? (byte?)(byte)row["value"] : null);
                if (actual != (uint)row["result"]) throw new InvalidOperationException("Original ScriptProcess signed calendar read diverged: " + row);
            }
            return rows.Count();
        }
        public static void RunFromCommandLine() => Debug.Log("SCRIPT_CALENDAR_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
    }
}
