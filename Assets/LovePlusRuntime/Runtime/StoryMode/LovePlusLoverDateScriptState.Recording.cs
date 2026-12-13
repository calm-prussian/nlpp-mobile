using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        public bool RecordEvent(ulong token)
        {
            var stream = LovePlusLoverDateChoiceReplay.FromSnapshot(state.choice_replay);
            if (!stream.IsKnown) throw new InvalidOperationException("Date event has no known choice cursor.");
            var owner = LovePlusLoverDateEventRecording.FromSnapshot(state.event_recording);
            var wrote = owner.Record(token, stream.Cursor, IsReplay ? (byte)1 : (byte)0);
            state.event_recording = owner.CaptureSnapshot();
            return wrote;
        }

        // Call only at3e9af0's proven ScriptProcess+315/+310 gate, not for
        //every choice ticket in the date's preparation or stage scripts.
        public bool RecordEventChoice(ushort value)
        {
            var owner = LovePlusLoverDateEventRecording.FromSnapshot(state.event_recording);
            if (!owner.IsKnown) throw new InvalidOperationException("Date recording index is unknown.");
            var stream = LovePlusLoverDateChoiceReplay.FromSnapshot(state.choice_replay);
            var wrote = stream.Record(value, owner.Index, IsReplay ? (byte)1 : (byte)0);
            state.choice_replay = stream.CaptureSnapshot();
            return wrote;
        }

        internal uint?[] ReadRecordedWind() => state.event_recording?.wind;

        public bool CommitEventAppearance(short background, uint weather, uint lighting, byte[] visibleDescriptor,
            uint? wind = null)
        {
            var owner = LovePlusLoverDateEventRecording.FromSnapshot(state.event_recording);
            var wrote = owner.CommitAppearance(background, weather, lighting, visibleDescriptor,
                IsReplay ? (byte)1 : (byte)0, wind);
            state.event_recording = owner.CaptureSnapshot();
            return wrote;
        }
    }
}
