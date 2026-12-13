namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverScriptProcessState
    {
        //3f0034 initializes this independent Process+320 u16. It is not
        //SelectedPresent(+31e), an inventory item or persistent player data.
        public ushort MemorialPresentId { get; private set; } = 464;
        private LovePlusLoverTravelInputRecorder travelInputArchive;

        public void SetMemorialPresent(uint item)
        {
            var value = unchecked((ushort)item);
            MemorialPresentId = value > 512 ? (ushort)464 : value;
        }

        //Context+90 -> Process+dc is the actual Trip script's 36-byte archive.
        //The enclosing owner attaches/detaches it; ordinary replay keeps null.
        public void BindTravelInputArchive(LovePlusLoverTravelInputRecorder archive) => travelInputArchive = archive;
        public void ReleaseTravelInputArchive(LovePlusLoverTravelInputRecorder archive)
        {
            if (ReferenceEquals(travelInputArchive, archive)) travelInputArchive = null;
        }

        // 3f3e20 preserves the full local result and records a separate boolean.
        internal uint ArchiveFoodTouchResult(uint result)
        {
            if (travelInputArchive == null) return result;
            if (replay == 1) return travelInputArchive.ReadByte();
            travelInputArchive.RecordBoolean(result != 0);
            return result;
        }

        public uint ReadMemorialPresent(int argumentCount)
        {
            uint result = MemorialPresentId;
            if (replay == 1 && archiveReplay != null && archiveReplay.RecordEnabled != 0)
                result = argumentCount > 0 ? ReadArchivedPresent() : 464u;
            //3f3ca0 is before404964's separate ordinary archive callback.
            //Its Trip record is one u16, not the ordinary two-word uint stream.
            if (travelInputArchive != null)
            {
                if (replay == 1) return travelInputArchive.ReadWord();
                travelInputArchive.RecordWord(unchecked((ushort)result));
            }
            return result;
        }
    }
}
