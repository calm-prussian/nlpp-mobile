using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverAppointmentDreamSmokeTest
    {
        private sealed class Fixture { public Row[] rows; public ByteRow[] byte_rows, bit_rows; }
        private sealed class ByteRow { public short selector, operand; public uint flag, value, argument; public bool result; }
        private sealed class Row { public int slot, status, hour, day, argument, operand; public bool result; }
        public static void RunFromCommandLine()
        {
            var fixture = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_appointment_dream_native.json")));
            foreach (var row in fixture.rows)
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                var save = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 0);
                var record = save.progression.lover_mode.appointments.records[row.slot];
                record.date = new DateTime(2026, 10, row.day, 18, 0, 0).ToString("O"); record.native_empty_date_known=false;
                record.status = (byte)row.status;
                progression = LovePlusSaveCodec.Restore(save).Progression;
                var input = new LovePlusLoverDreamProgressionInput(progression,
                    new DateTime(2026, 10, 24, row.hour, 0, 0));
                var context = new LovePlusLoverDreamConditionContext(new ScenarioGameState(), input);
                var actual = context.Evaluate(154, (uint)row.argument, 77, (short)row.operand);
                if (actual != row.result) throw new InvalidOperationException("Dream154 native difference: " + JsonConvert.SerializeObject(row));
            }
            foreach (var row in fixture.byte_rows)
            {
                var state = new ScenarioGameState();
                state.WriteU8Flag(row.flag, row.value);
                var input = new LovePlusLoverDreamProgressionInput(new LovePlusProgressionState(),
                    new DateTime(2026, 10, 24), byteFlagsAvailable: true);
                var context = new LovePlusLoverDreamConditionContext(state, input);
                if (context.Evaluate(row.selector, row.argument, 77, row.operand) != row.result)
                    throw new InvalidOperationException("Dream byte reader difference: " + JsonConvert.SerializeObject(row));
            }
            foreach (var row in fixture.bit_rows)
            {
                var state = new ScenarioGameState();
                state.WriteBitFlag(row.flag, row.value);
                var context = new LovePlusLoverDreamConditionContext(state,
                    new LovePlusLoverDreamProgressionInput(new LovePlusProgressionState(),
                        new DateTime(2026, 10, 24), bitFlagsAvailable: true));
                if (context.Evaluate(row.selector, row.argument, 77, row.operand) != row.result)
                    throw new InvalidOperationException("Dream bit reader difference: " + JsonConvert.SerializeObject(row));
            }
            Debug.Log("LOVEPLUS_LOVER_APPOINTMENT_DREAM_OK nativeCases=" + fixture.rows.Length);
        }
    }
}
