using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverCommonConditionSmokeTest
    {
        private sealed class Input : ILovePlusLoverDreamConditionInput
        {
            public readonly Dictionary<LovePlusLoverDreamField, long> Values = new Dictionary<LovePlusLoverDreamField, long>();
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value) => Values.TryGetValue(field, out value);
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value) => false;
        }

        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_common_condition_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                var input = new Input();
                input.Values[LovePlusLoverDreamField.U8FlagsAvailable] = 1;
                input.Values[LovePlusLoverDreamField.IsFriendContext] = (int?)row["friend"] ?? 0;
                input.Values[LovePlusLoverDreamField.CurrentDateTicks] = new DateTime(2026,
                    (short)row["selector"] == 36 ? (int)row["value"] : 1, 1).Ticks;
                input.Values[LovePlusLoverDreamField.RelationshipType] = (int)row["value"];
                input.Values[LovePlusLoverDreamField.Owner24Stat0Value] = (int)row["value"];
                input.Values[LovePlusLoverDreamField.LoverFriendship] = (int)row["value"];
                input.Values[LovePlusLoverDreamField.PlayerBiorhythmGrade] = (int)row["value"];
                input.Values[LovePlusLoverDreamField.HasDateAppointment] = (int)row["value"];
                input.Values[LovePlusLoverDreamField.HasStudyAppointment] = (int)row["value"];
                input.Values[LovePlusLoverDreamField.NormalRelationshipScore] = (int)row["value"];
                input.Values[LovePlusLoverDreamField.SelectedGirl] = (int?)row["selected"] ?? 0;
                if ((short)row["selector"] == 297) state.WriteU8Flag(0x04000885, (uint)row["kind"]);
                if ((short)row["selector"] == 214)
                {
                    var history = new LovePlusLoverEventDateHistory(state);
                    history.InitializeNewSave();
                    var argument = (uint)row["argument"];
                    if (argument < 18 && (int)row["recorded_day"] != 0)
                        history.Record(argument % 3, argument / 3, new DateTime(2026, 10, (int)row["recorded_day"]));
                }
                if (row["date"] != null)
                    input.Values[LovePlusLoverDreamField.CurrentDateTicks] = DateTime.Parse((string)row["date"],
                        System.Globalization.CultureInfo.InvariantCulture).Ticks;
                if ((short)row["selector"] == 20 || (short)row["selector"] == 24 ||
                    (short)row["selector"] == 28 || (short)row["selector"] == 32)
                    state.WriteU8Flag(0x0200000c, (uint)row["value"]);
                var context = new LovePlusLoverDreamConditionContext(state, input);
                Require(context.Evaluate((short)row["selector"], (uint)row["argument"],
                    (uint)row["auxiliary"], (short)row["operand"]) == (bool)row["result"],
                    "Original common selector differs: " + row);
            }
            var flags = new ScenarioGameState();
            const uint flag = 0x01000005;
            var conditions = new Input();
            conditions.Values[LovePlusLoverDreamField.CurrentRtcElapsedDays] = 9;
            conditions.Values[LovePlusLoverDreamField.CurrentHour] = 12;
            var current = new LovePlusLoverDreamConditionContext(flags, conditions);
            // Equal IDs in distinct native flag banks must never alias.
            flags.WriteBitFlag(flag, 1);
            Require(!current.Evaluate(33, flag, 1, 0), "Time query read a bit flag.");
            LovePlusFriendTimeFlags.SetDeadline(flags, flag, 9, 12, 0);
            Require(current.Evaluate(33, flag, 1, 5) && !current.Evaluate(33, flag, 0, 0),
                "RTC inclusive deadline or ignored operand changed.");
            conditions.Values[LovePlusLoverDreamField.CurrentHour] = 13;
            Require(!current.Evaluate(33, flag, 1, 0), "RTC deadline did not expire by query hour.");
            conditions.Values[LovePlusLoverDreamField.CurrentHour] = 12;
            LovePlusFriendTimeFlags.SetDeadline(flags, flag, 9, 12, 1);
            Require(!current.Evaluate(33, flag, 1, 0), "Friend deadline was imported into RTC.");
            Debug.Log("LOVEPLUS_LOVER_COMMON_CONDITIONS_OK original=" + ((JArray)proof["rows"]).Count + " rtc-time-bank-boundaries");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
