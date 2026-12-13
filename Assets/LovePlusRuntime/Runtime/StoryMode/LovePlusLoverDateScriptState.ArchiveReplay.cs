using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        internal static LovePlusLoverDateScriptState FromArchiveReplay(LovePlusLoverDateEntryContext entry,
            ushort[] head, byte[] records, ushort loadedCount, LovePlusLoverDatePowerRules.Result power)
        {
            var result = new LovePlusLoverDateScriptState(true);
            var state = result.state;
            for (var i = 0; i < 16; i++) state.flags[24 + i] = (byte)((head[16] >> i) & 1);
            state.flags[29] = 1; //3acbd4 recognizes the f002 head after the recorded flags were loaded.
            state.random_cache = head.Skip(34).Take(10).Select(v => unchecked((byte)v)).ToArray();
            state.feeling_cache = head.Skip(25).Take(9).Select(v => (uint)v).ToArray();
            state.byte_4ec = unchecked((byte)(head[28] >> 8));
            state.carried_present_484 = head[9]; state.context_umbrella = (byte)(head[6] & 1);
            state.choice_replay = new LovePlusLoverDateChoiceReplay.Snapshot
                { choices = head.Skip(44).Take(16).ToArray(), cursor = 0 };
            state.event_recording = new LovePlusLoverDateEventRecording.Snapshot
                { known = true, records = (byte[])records.Clone(), index = 0, pending = 0 };
            state.loaded_record_count_32a = loadedCount;
            result.SetActionPlan(power.Effects); result.SetSelectedSkills(power.Skills);
            result.InitializeEntryLocationAndHunger(entry.MainMap, entry.ExecutedAt);
            return result;
        }
    }
}
