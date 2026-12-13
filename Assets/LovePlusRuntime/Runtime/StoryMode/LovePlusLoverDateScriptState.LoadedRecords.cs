using System;
namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        public byte ReadPhotographyLoadedRecordCount() => unchecked((byte)ReadLoadedRecordCount());

        internal uint ReadLoadedRecordCount()
        {
            if (!state.loaded_record_count_32a.HasValue) throw new InvalidOperationException("Original Date+32a loaded record count is unknown.");
            return state.loaded_record_count_32a.Value;
        }

        internal uint ReadRecordedBackground(uint index)
        {
            if (index >= LovePlusLoverDateEventRecording.RecordCapacity) return 489;
            if (state.event_recording?.known != true)
                throw new InvalidOperationException("The Date's recorded background is unavailable.");
            var offset = (int)index * LovePlusLoverDateEventRecording.RecordSize + 8;
            var records = state.event_recording.records;
            return unchecked((uint)(short)(records[offset] | records[offset + 1] << 8));
        }
    }
}
