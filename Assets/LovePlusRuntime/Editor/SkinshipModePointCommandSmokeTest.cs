using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SkinshipModePointCommandSmokeTest
    {
        public static void RunFromCommandLine() => Verify();
        public static void Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/skinship_mode_point_command_native.json"));
            foreach (var row in proof["rows"])
                Check(row, (int)row["presence"] == 3, (sbyte)row["signed"], (int)row["presence"] != 0);
            foreach (var row in proof["vm_rows"])
                Check(row, (bool)row["present"], -60, true);
            foreach (var mode in new uint[] { 0, 3, 4, 5, 255 })
                new LovePlusLegacySkinshipPoints().ApplyWithSkillQuery(mode, 5,
                    () => throw new InvalidOperationException("Signed/invalid mode unexpectedly queried Date skills."));
            Debug.Log("LOVEPLUS_SKINSHIP_MODE_POINT_COMMAND_OK rows=" + proof["rows"].Count() + " vm=" + proof["vm_rows"].Count());
        }
        private static void Check(JToken row, bool present, sbyte signed, bool bindProcess)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var date = new LovePlusLoverDateScriptState();
            //Three explicit empty native slots (28), matching oracle without24.
            date.SetSelectedSkills(new[] { 28, 28, 28 });
            var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, date, _ => { });
            var points = control.LegacyPoints;
            foreach (var entry in new[] { ("First", (object)(short)50), ("Second", (object)(short)70), ("Signed", (object)signed), ("Reserve", (object)(short)20) })
                typeof(LovePlusLegacySkinshipPoints).GetProperty(entry.Item1).SetValue(points, entry.Item2);
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            if (bindProcess) new LovePlusLoverScriptProcessState(interaction: present ? control : null).Configure(commands);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var result = LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call((int)row["native"], row["arguments"].ToObject<uint[]>()));
            var expected = row["points"];
            if (result != (uint)row["result"] || points.First != (short)expected[0] || points.Second != (short)expected[1] || points.Signed != (sbyte)expected[2])
                throw new InvalidOperationException("Mode point native frame differs: " + row);
            if (row["reserve"] != null && (points.Reserve != (short)row["reserve"] ||
                points.FirstGrade != (byte)row["grades"][0] || points.SecondGrade != (byte)row["grades"][1] ||
                points.PreviousFirstGrade != (byte)row["grades"][2] || points.PreviousSecondGrade != (byte)row["grades"][3]))
                throw new InvalidOperationException("Mode point statement changed unrelated state: " + row);
            if (state.SnapshotNativeValues().Count != 0)
                throw new InvalidOperationException("Mode point statement wrote a compatibility save key.");
        }
    }
}
