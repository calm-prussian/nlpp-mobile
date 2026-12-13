using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        //3aff50 copies the low byte of the saved u16 to the signed Date+41e.
        //Only the recognized f002 format enables this seek.
        internal void SeekRecordedChoice(ushort cursor)
        {
            if (!IsReplay) throw new InvalidOperationException("Only an archived Date can seek recorded choices.");
            if (GetArchiveFlag(5) == 0) return;
            if (state.choice_replay?.choices?.Length != 16)
                throw new InvalidOperationException("Recorded Date choices are unavailable.");
            state.choice_replay.cursor = unchecked((sbyte)cursor);
        }

        internal ushort ReadRecordedChoice(byte contextReplay)
        {
            if (!IsReplay) throw new InvalidOperationException("A live Date cannot consume replay choices.");
            var stream = LovePlusLoverDateChoiceReplay.FromSnapshot(state.choice_replay);
            var value = stream.Read(contextReplay);
            state.choice_replay = stream.CaptureSnapshot();
            return value;
        }
    }
}
