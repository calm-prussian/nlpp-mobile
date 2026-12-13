using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendEncounterSituationNativeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Run(false);
        }

        public static void RunDayKindsFromCommandLine()
        {
            Run(true);
        }

        private static void Run(bool dayKinds)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "..", "build", dayKinds ? "friend-encounter-day-kind-cases.json" : "friend-encounter-situation-cases.json")));
            Require((string)document["code_sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "native image");
            var compared = 0;
            var differences = 0;
            var examples = new List<string>();
            foreach (var row in document["cases"])
            {
                // 2026-09-20 is Sunday. Dates are test inputs, not game rules.
                var date = new DateTime(2026, 9, 20).AddDays((int)(row["calendar_weekday"] ?? row["weekday"]));
                var progression = new LovePlusProgressionState(
                    originalDate: LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(date));
                var state = new ScenarioGameState();
                foreach (var flag in row["flags"]) state.WriteBitFlag((uint)flag, 1);
                var predicate = (LovePlusFriendConditionPredicate)Activator.CreateInstance(
                    typeof(LovePlusFriendConditionPredicate), BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new object[] { (ushort)0, (short)113, (short)0, (uint)row["girl"], 0u }, null);
                var context = new LovePlusFriendConditionContext(progression, state,
                    new LovePlusPlayerAbilityState(state),
                    (int)(row["day_kind"] ?? row["weekday"]),
                    (int)row["slot"], (byte)row["category"], -1);
                if (context.Evaluate(predicate) != (bool)row["expected"])
                {
                    differences++;
                    if (examples.Count < 8) examples.Add(row.ToString(Newtonsoft.Json.Formatting.None));
                }
                compared++;
            }
            Require(compared == (dayKinds ? 50688 : 32256), "all girls/routes/day-kinds/slots/categories");
            Require(differences == 0, "ARM differences=" + differences + " " + string.Join(";", examples));
            Debug.Log("LOVEPLUS_FRIEND_ENCOUNTER_SITUATION_NATIVE_OK cases=" + compared);
        }

        private static void Require(bool value, string detail)
        {
            if (!value) throw new InvalidOperationException("Encounter situation native parity: " + detail);
        }
    }
}
